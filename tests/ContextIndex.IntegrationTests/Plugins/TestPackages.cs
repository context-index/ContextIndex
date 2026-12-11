// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Signing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>Builds plugin packages (.cipkg) from Roslyn-compiled test plugins; keys are generated at runtime, nothing is stored.</summary>
internal static class TestPackages
{
    /// <summary>A content analyzer for <c>.lines</c> files: one entity per non-empty line, named "&lt;prefix&gt;&lt;line&gt;".</summary>
    public static string LinesPlugin(string id, string version, string prefix, string extra = "") => $$"""
        using System.Linq;
        using System.Threading;
        using System.Threading.Tasks;
        using ContextIndex.Core.Knowledge;
        using ContextIndex.Core.Plugins;

        namespace Acme;

        public sealed class LinesPlugin : IContextIndexPlugin
        {
            public string Id => "{{id}}";
            public string DisplayName => "Lines {{version}}";
            public string Version => "{{version}}";
            public void Register(IPluginRegistration registration)
            {
                {{extra}}
                registration.AddContentAnalyzer(new LinesAnalyzer());
            }
        }

        public sealed class LinesAnalyzer : IContentAnalyzer
        {
            public string Id => "lines";
            public string DisplayName => "Lines";
            public string Version => "{{version}}";
            public int Priority => 100;
            public bool CanAnalyze(SourceFileDescriptor file) => file.Extension == ".lines";
            public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
            {
                var analysis = new DocumentAnalysis();
                var lines = file.Content.Split('\n');
                for (var i = 0; i < lines.Length; i++)
                {
                    var text = lines[i].Trim();
                    if (text.Length == 0) continue;
                    analysis.Entities.Add(new ExtractedEntity
                    {
                        Key = "line:" + EntityKey.Normalize(text), Kind = "class", Name = "{{prefix}}" + text, StartLine = i + 1, EndLine = i + 1,
                        Certainty = context.FactCertainty,
                    });
                }
                return Task.FromResult(analysis);
            }
        }
        """;

    public static string Manifest(string id, string version, string min = "0.9.0") => $$"""
        {
          "schemaVersion": 1, "id": "{{id}}", "name": "Lines", "version": "{{version}}", "publisher": { "name": "Acme Ltd" }, "license": "MIT",
          "pluginApiVersion": 1, "host": { "minVersion": "{{min}}" }, "capabilities": [ "content-analyzer" ], "activation": { "requiresRestart": false }
        }
        """;

    public static byte[] Compile(string assemblyName, string source, params string[] extraReferences)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .Append(typeof(IContextIndexPlugin).Assembly.Location)
            .Concat(extraReferences)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create(assemblyName,
            [CSharpSyntaxTree.ParseText(source), CSharpSyntaxTree.ParseText("global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic; global using System.Threading; global using System.Threading.Tasks;")],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, deterministic: true));
        using var output = new MemoryStream();
        var result = compilation.Emit(output);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return output.ToArray();
    }

    internal static byte[] PackForCurrentHost(Dictionary<string, byte[]> files, PackageSigningKey key)
    {
        var manifest = System.Text.Json.Nodes.JsonNode.Parse(files[PluginPackageArchive.ManifestFileName])!.AsObject();
        manifest["hostVersion"] = PluginCompatibility.CurrentHostVersion;
        files[PluginPackageArchive.ManifestFileName] = JsonSerializer.SerializeToUtf8Bytes(manifest);
        return Pack(files, key);
    }

    /// <summary>Packs the given files (path → content) into a .cipkg, signed when a key is given.</summary>
    public static byte[] Pack(IReadOnlyDictionary<string, byte[]> files, PackageSigningKey? key = null)
    {
        var folder = Path.Combine(Path.GetTempPath(), "ci-pkg-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var (path, content) in files)
            {
                var target = Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllBytes(target, content);
            }
            using var output = new MemoryStream();
            PluginPackageBuilder.Create(folder, output, key);
            return output.ToArray();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    public static byte[] LinesPackage(string id, string version, string prefix, PackageSigningKey? key = null, string extra = "", string? manifest = null) => Pack(
        new Dictionary<string, byte[]>
        {
            ["Acme.Lines.dll"] = Compile("Acme.Lines", LinesPlugin(id, version, prefix, extra)),
            [PluginPackageArchive.ManifestFileName] = Encoding.UTF8.GetBytes(manifest ?? Manifest(id, version)),
            ["data/readme.txt"] = Encoding.UTF8.GetBytes("Lines plugin " + version),
        }, key);

    /// <summary>Rewrites one entry of a package (after signing) - what an attacker modifying a signed package would do.</summary>
    public static byte[] Modify(byte[] package, string path, byte[] content)
    {
        using var input = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in input.Entries)
            {
                var copy = archive.CreateEntry(entry.FullName);
                using var target = copy.Open();
                if (entry.FullName == path) target.Write(content);
                else entry.Open().CopyTo(target);
            }
        }
        return output.ToArray();
    }

    /// <summary>A package whose single extra entry has the given raw name (bypassing the builder's checks).</summary>
    public static byte[] WithRawEntry(byte[] package, string name, byte[] content)
    {
        var output = new MemoryStream();
        output.Write(package);
        output.Position = 0;
        using (var archive = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            using var stream = archive.CreateEntry(name).Open();
            stream.Write(content);
        }
        return output.ToArray();
    }
}
