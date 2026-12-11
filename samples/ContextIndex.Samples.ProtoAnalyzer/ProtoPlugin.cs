// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

namespace ContextIndex.Samples.ProtoAnalyzer;

/// <summary>Plugin entry point. ContextIndex discovers it in an approved assembly under data/plugins/&lt;name&gt;/.</summary>
public sealed class ProtoPlugin : IContextIndexPlugin
{
    public string Id => "sample-proto";
    public string DisplayName => "Protocol Buffers (sample plugin)";
    public string Version => "1.0.0";

    public void Register(IPluginRegistration registration) => registration.AddContentAnalyzer(new ProtoAnalyzer());
}

/// <summary>
/// Extracts packages, messages, enums, services and RPCs from .proto files, with "uses" relations from RPCs to their
/// request/response messages and from message fields to referenced message types. Deliberately small and
/// line-based to serve as a readable example; real plugins should use a proper parser.
/// </summary>
public sealed partial class ProtoAnalyzer : IContentAnalyzer
{
    [GeneratedRegex(@"^\s*package\s+([\w.]+)\s*;")] private static partial Regex PackageRegex();
    [GeneratedRegex(@"^\s*(message|enum|service)\s+(\w+)\s*\{?")] private static partial Regex BlockRegex();
    [GeneratedRegex(@"^\s*rpc\s+(\w+)\s*\(\s*(stream\s+)?([\w.]+)\s*\)\s*returns\s*\(\s*(stream\s+)?([\w.]+)\s*\)")] private static partial Regex RpcRegex();
    [GeneratedRegex(@"^\s*(?:repeated\s+|optional\s+)?([A-Z][\w.]*)\s+\w+\s*=\s*\d+")] private static partial Regex FieldRegex();

    public string Id => "proto";
    public string DisplayName => "Protocol Buffers";
    public string Version => "1.0.0";
    public int Priority => 100;

    public bool CanAnalyze(SourceFileDescriptor file) => file.Extension.Equals(".proto", StringComparison.OrdinalIgnoreCase);

    public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        var analysis = new DocumentAnalysis { Title = Path.GetFileName(file.RelativePath) };
        var lines = TextUtilities.SplitLines(file.Content);
        var package = "";
        var stack = new Stack<(string Key, string Name, int Depth)>();
        var depth = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = lines[i];
            var lineNumber = i + 1;
            if (PackageRegex().Match(line) is { Success: true } p) package = p.Groups[1].Value;

            if (BlockRegex().Match(line) is { Success: true } block)
            {
                var name = block.Groups[2].Value;
                var qualified = string.IsNullOrEmpty(package) ? name : package + "." + name;
                var kind = block.Groups[1].Value switch { "service" => EntityKinds.Service, "enum" => EntityKinds.Enum, _ => EntityKinds.Class };
                var key = kind == EntityKinds.Service ? "service:" + EntityKey.Normalize(qualified) : EntityKey.Type("proto." + qualified);
                analysis.Entities.Add(new ExtractedEntity
                {
                    Key = key, Kind = kind, Name = name, QualifiedName = qualified, StartLine = lineNumber, EndLine = lineNumber,
                    Certainty = context.FactCertainty, ContainerKey = stack.Count > 0 ? stack.Peek().Key : null,
                    Properties = new Dictionary<string, string> { ["protoKind"] = block.Groups[1].Value },
                });
                stack.Push((key, qualified, depth));
            }
            else if (RpcRegex().Match(line) is { Success: true } rpc && stack.Count > 0)
            {
                var service = stack.Peek();
                var key = EntityKey.Member("method", service.Name + "." + rpc.Groups[1].Value);
                analysis.Entities.Add(new ExtractedEntity
                {
                    Key = key, Kind = EntityKinds.Method, Name = rpc.Groups[1].Value, StartLine = lineNumber, EndLine = lineNumber,
                    Certainty = context.FactCertainty, ContainerKey = service.Key, Signature = line.Trim().TrimEnd(';', '{').Trim(),
                });
                foreach (var type in new[] { rpc.Groups[3].Value, rpc.Groups[5].Value })
                    analysis.Relations.Add(new ExtractedRelation { FromKey = key, ToKey = TypeKey(type, package), Kind = RelationKinds.Uses, Certainty = context.FactCertainty, Line = lineNumber });
            }
            else if (FieldRegex().Match(line) is { Success: true } field && stack.Count > 0)
            {
                analysis.Relations.Add(new ExtractedRelation
                {
                    FromKey = stack.Peek().Key, ToKey = TypeKey(field.Groups[1].Value, package), Kind = RelationKinds.Uses,
                    Certainty = context.FactCertainty, Line = lineNumber,
                });
            }

            depth += line.Count(c => c == '{') - line.Count(c => c == '}');
            while (stack.Count > 0 && depth <= stack.Peek().Depth) stack.Pop();
        }
        analysis.Chunks = ChunkBuilder.ByParagraphs(lines, null, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
        return Task.FromResult(analysis);
    }

    private static string TypeKey(string type, string package) =>
        EntityKey.Type("proto." + (type.Contains('.', StringComparison.Ordinal) || string.IsNullOrEmpty(package) ? type : package + "." + type));
}
