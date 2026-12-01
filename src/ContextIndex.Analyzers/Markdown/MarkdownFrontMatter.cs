// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Common;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace ContextIndex.Analyzers.Markdown;

/// <summary>
/// YAML front matter of a Markdown document. Keys are matched case-insensitively and ignoring <c>-</c>/<c>_</c>,
/// so <c>depends_on</c>, <c>dependsOn</c> and <c>depends-on</c> are the same key.
/// </summary>
/// <remarks>
/// Recognized keys: title, type|kind, name, application|app, module, feature, service, tags, tables,
/// depends_on, uses, reads, writes, calls, owner, description, aliases. All scalar values (and lists of scalars,
/// comma-joined) are copied to <see cref="DocumentAnalysis.Metadata"/>.
/// </remarks>
internal sealed class MarkdownFrontMatter
{
    private const int MaxYamlCharacters = 64 * 1024;
    private const int MaxFlowCollections = 256;

    private static readonly HashSet<string> TypedKinds = new(StringComparer.OrdinalIgnoreCase)
    { "feature", "service", "module", "application", "component" };

    private readonly List<Entry> entries = [];
    private readonly int firstContentLine;

    private MarkdownFrontMatter(int startLine, int firstContentLine, int endLine)
    {
        StartLine = startLine;
        this.firstContentLine = firstContentLine;
        EndLine = endLine;
    }

    /// <summary>Line of the opening delimiter.</summary>
    public int StartLine { get; }

    /// <summary>Line of the closing delimiter.</summary>
    public int EndLine { get; }

    public string? Title => Scalar("title");

    private sealed record Entry(string Key, string CanonicalKey, YamlNode Node, int Line);

    /// <summary>
    /// Parses the YAML text. Invalid YAML yields a front matter without entries and a warning diagnostic.
    /// </summary>
    /// <param name="yaml">Front matter content without the delimiters.</param>
    /// <param name="startLine">Line of the opening delimiter.</param>
    /// <param name="firstContentLine">Line of the first YAML content line.</param>
    /// <param name="endLine">Line of the closing delimiter.</param>
    /// <param name="diagnostics">Receives warnings.</param>
    /// <param name="analyzerId">Analyzer id used for diagnostics.</param>
    public static MarkdownFrontMatter Parse(string yaml, int startLine, int firstContentLine, int endLine, List<AnalysisDiagnostic> diagnostics, string analyzerId)
    {
        var frontMatter = new MarkdownFrontMatter(startLine, firstContentLine, endLine);
        if (string.IsNullOrWhiteSpace(yaml)) return frontMatter;
        // Guard against pathological input: the YAML parser recurses per nesting level.
        if (yaml.Length > MaxYamlCharacters || yaml.Count(c => c is '[' or '{') > MaxFlowCollections)
        {
            diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                "YAML front matter is too large or too deeply nested and was ignored.", startLine, analyzerId));
            return frontMatter;
        }
        try
        {
            var stream = new YamlStream();
            stream.Load(new StringReader(yaml));
            if (stream.Documents.Count == 0) return frontMatter;
            if (stream.Documents[0].RootNode is not YamlMappingNode root)
            {
                diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, "YAML front matter is not a mapping and was ignored.", startLine, analyzerId));
                return frontMatter;
            }
            foreach (var (keyNode, valueNode) in root.Children)
            {
                if (keyNode is not YamlScalarNode { Value: { } key } || string.IsNullOrWhiteSpace(key)) continue;
                frontMatter.entries.Add(new Entry(key.Trim(), Canonical(key), valueNode, frontMatter.FileLine(keyNode.Start)));
            }
        }
        catch (YamlException ex)
        {
            diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                "Invalid YAML front matter: " + ex.Message, frontMatter.FileLine(ex.Start), analyzerId));
            frontMatter.entries.Clear();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, "Invalid YAML front matter: " + ex.Message, startLine, analyzerId));
            frontMatter.entries.Clear();
        }
        return frontMatter;
    }

    /// <summary>Canonical key: lowercase without separators; aliases mapped to their primary name.</summary>
    public static string Canonical(string key)
    {
        var compact = new string(key.Where(c => c is not ('_' or '-' or ' ')).ToArray()).ToLowerInvariant();
        return compact switch
        {
            "kind" => "type",
            "app" => "application",
            "depends" => "dependson",
            "tag" => "tags",
            "alias" => "aliases",
            "table" => "tables",
            _ => compact,
        };
    }

    /// <summary>First non-empty scalar value of a canonical key.</summary>
    public string? Scalar(string canonicalKey)
    {
        foreach (var entry in entries)
        {
            if (entry.CanonicalKey == canonicalKey && entry.Node is YamlScalarNode { Value: { } value } && !string.IsNullOrWhiteSpace(value))
                return value.Trim();
        }
        return null;
    }

    /// <summary>
    /// Values of a canonical key with their lines: list items, or a scalar split at commas/semicolons.
    /// </summary>
    public IEnumerable<(string Value, int Line)> Values(string canonicalKey)
    {
        foreach (var entry in entries.Where(e => e.CanonicalKey == canonicalKey))
        {
            switch (entry.Node)
            {
                case YamlScalarNode { Value: { } scalar }:
                    foreach (var part in SplitScalar(scalar)) yield return (part, entry.Line);
                    break;
                case YamlSequenceNode sequence:
                    foreach (var item in sequence.Children.OfType<YamlScalarNode>())
                    {
                        if (string.IsNullOrWhiteSpace(item.Value)) continue;
                        // Items keep their own line (block lists put each item on its own line).
                        foreach (var part in SplitScalar(item.Value)) yield return (part, FileLine(item.Start));
                    }
                    break;
            }
        }
    }

    private int FileLine(Mark mark) => firstContentLine + Math.Max(0, (int)mark.Line - 1);

    /// <summary>Copies scalars (and comma-joined scalar lists) to the analysis metadata.</summary>
    public void AddMetadata(DocumentAnalysis analysis)
    {
        foreach (var entry in entries)
        {
            var value = entry.Node switch
            {
                YamlScalarNode scalar => scalar.Value?.Trim(),
                YamlSequenceNode sequence when sequence.Children.All(c => c is YamlScalarNode) =>
                    string.Join(", ", sequence.Children.OfType<YamlScalarNode>().Select(s => s.Value?.Trim()).Where(v => !string.IsNullOrEmpty(v))),
                _ => null,
            };
            if (string.IsNullOrEmpty(value)) continue;
            analysis.Metadata.TryAdd(entry.Key, value);
            if (!string.Equals(entry.Key, entry.CanonicalKey, StringComparison.OrdinalIgnoreCase) && IsAliasOf(entry))
                analysis.Metadata.TryAdd(entry.CanonicalKey == "dependson" ? "depends_on" : entry.CanonicalKey, value);
        }

        static bool IsAliasOf(Entry entry) => entry.CanonicalKey is "type" or "application" or "dependson" or "tags" or "aliases" or "tables";
    }

    /// <summary>
    /// Adds the typed entity (feature/service/module/application/component) and the documented relations.
    /// </summary>
    /// <param name="analysis">Target analysis.</param>
    /// <param name="context">Analysis context (document key, fact certainty).</param>
    /// <param name="documentTitle">Fallback name for the typed entity.</param>
    public void AddFacts(DocumentAnalysis analysis, AnalysisContext context, string? documentTitle)
    {
        var certainty = context.FactCertainty;
        var type = Scalar("type")?.ToLowerInvariant();
        string? typedKey = null;
        if (type is not null && TypedKinds.Contains(type))
        {
            var name = Scalar("name") ?? Scalar(type) ?? Title ?? documentTitle;
            if (!string.IsNullOrWhiteSpace(name))
            {
                var (kind, key) = type switch
                {
                    "application" => (EntityKinds.Application, EntityKey.Application(name)),
                    "feature" => (EntityKinds.Feature, EntityKey.Feature(name)),
                    "service" => (EntityKinds.Service, EntityKey.For(EntityKinds.Service, name)),
                    _ => (EntityKinds.Module, EntityKey.For(EntityKinds.Module, name)),
                };
                typedKey = key;
                analysis.Entities.Add(new ExtractedEntity
                {
                    Key = key,
                    Kind = kind,
                    Name = name.Trim(),
                    StartLine = 1,
                    EndLine = EndLine,
                    Certainty = certainty,
                    Description = Scalar("description"),
                    Properties = AnalysisFactory.Props(
                        ("owner", Scalar("owner")),
                        ("tags", JoinValues("tags")),
                        ("aliases", JoinValues("aliases")),
                        ("declaredType", type == "component" ? "component" : null)),
                });
                analysis.Relations.Add(new ExtractedRelation
                {
                    FromKey = context.DocumentKey,
                    ToKey = key,
                    Kind = RelationKinds.Describes,
                    Certainty = certainty,
                    Line = LineOfKey("type"),
                });
            }
        }

        var source = typedKey ?? context.DocumentKey;
        foreach (var (value, line) in Values("tables"))
            Add(source, TableKey(value), RelationKinds.Reads, line);
        foreach (var (value, line) in Values("reads"))
            Add(source, ReferenceKeys.Parse(value), RelationKinds.Reads, line);
        foreach (var (value, line) in Values("writes"))
            Add(source, ReferenceKeys.Parse(value), RelationKinds.Writes, line);
        foreach (var (value, line) in Values("uses"))
            Add(source, ReferenceKeys.Parse(value), RelationKinds.Uses, line);
        foreach (var (value, line) in Values("calls"))
            Add(source, ReferenceKeys.Parse(value), RelationKinds.Calls, line);
        foreach (var (value, line) in Values("dependson"))
            Add(source, ReferenceKeys.Parse(value), RelationKinds.DependsOn, line);

        if (Scalar("application") is { } application)
            Add(source, EntityKey.Application(application), RelationKinds.PartOf, LineOfKey("application"));
        if (Scalar("module") is { } module)
            Add(source, EntityKey.For(EntityKinds.Module, module), RelationKinds.PartOf, LineOfKey("module"));
        if (Scalar("feature") is { } feature)
            Add(context.DocumentKey, EntityKey.Feature(feature), RelationKinds.Describes, LineOfKey("feature"));
        if (Scalar("service") is { } service)
            Add(context.DocumentKey, EntityKey.For(EntityKinds.Service, service), RelationKinds.Describes, LineOfKey("service"));

        void Add(string from, string? to, string kind, int line)
        {
            if (to is null || string.Equals(from, to, StringComparison.Ordinal)) return;
            if (analysis.Relations.Any(r => r.FromKey == from && r.ToKey == to && r.Kind == kind)) return;
            analysis.Relations.Add(new ExtractedRelation { FromKey = from, ToKey = to, Kind = kind, Certainty = certainty, Line = line });
        }
    }

    /// <summary>Table key for a <c>tables</c> entry; an explicit <c>kind:</c> prefix (e.g. <c>view:</c>) is honored.</summary>
    private static string? TableKey(string value)
    {
        var cleaned = ReferenceKeys.Clean(value);
        if (cleaned.Length == 0) return null;
        if (ReferenceKeys.TrySplitKind(cleaned, out var kind, out var name))
            return kind == "any" ? EntityKey.Table(name) : ReferenceKeys.ForKind(kind, name);
        return EntityKey.Table(cleaned);
    }

    private string? JoinValues(string canonicalKey)
    {
        var values = Values(canonicalKey).Select(v => v.Value).ToList();
        return values.Count == 0 ? null : string.Join(", ", values);
    }

    private int LineOfKey(string canonicalKey) => entries.FirstOrDefault(e => e.CanonicalKey == canonicalKey)?.Line ?? StartLine;

    private static IEnumerable<string> SplitScalar(string value) =>
        value.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
