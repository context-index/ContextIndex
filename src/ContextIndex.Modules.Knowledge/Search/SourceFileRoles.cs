// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.Knowledge.Search;

/// <summary>What a file is for, as far as its path tells: ranks definitions of the same symbol (implementation first).</summary>
public enum SourceFileRole
{
    /// <summary>The real source of a symbol (anything not recognized as one of the other roles).</summary>
    Implementation = 0,
    /// <summary>Generated code (<c>*.g.cs</c>, <c>*.Designer.cs</c>, <c>*.pb.go</c>, <c>generated/</c> folders, ...).</summary>
    Generated = 1,
    /// <summary>Reference-assembly sources: public API surface without implementation (a <c>ref/</c> folder, as .NET libraries use it).</summary>
    ReferenceAssembly = 2,
    /// <summary>Samples, examples, demos and benchmarks.</summary>
    Sample = 3,
    /// <summary>Tests (see <see cref="TestFiles.IsTestPath"/>).</summary>
    Test = 4,
    /// <summary>Documentation formats (Markdown, text, HTML, diagrams).</summary>
    Documentation = 5,
}

/// <summary>
/// Classifies files by path conventions that hold across repositories, languages and build systems. Used by entity lookups to rank the
/// implementation of a symbol above its reference-assembly declaration, generated copies, samples and tests, and to choose the primary
/// location of an entity that is defined in several files. A ranking signal only: nothing is hidden.
/// </summary>
public static class SourceFileRoles
{
    private static readonly HashSet<string> GeneratedFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "generated", "__generated__", "_generated", "obj", "autogen", "auto-generated",
    };

    private static readonly string[] GeneratedSuffixes =
    [
        ".g.cs", ".g.i.cs", ".designer.cs", ".generated.cs", ".generated.ts", ".generated.js", ".gen.go", ".pb.go", ".pb.cc", ".pb.h",
        "_pb2.py", "_pb2_grpc.py", ".pb.dart", ".pbgrpc.dart", ".freezed.dart", ".g.dart", "_generated.go", "_generated.rs",
    ];

    /// <summary>Folders of reference-assembly sources (declarations whose bodies only throw, compiled into reference assemblies).</summary>
    private static readonly HashSet<string> ReferenceFolders = new(StringComparer.OrdinalIgnoreCase) { "ref", "refs-src", "reference-assemblies", "referenceassemblies" };

    private static readonly HashSet<string> SampleFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "sample", "samples", "example", "examples", "demo", "demos", "benchmark", "benchmarks", "playground",
    };

    /// <summary>The role of a file from its ('/'-separated, relative) path and, when known, its document kind.</summary>
    public static SourceFileRole Classify(string? path, string? documentKind = null)
    {
        if (documentKind is not null && TestFiles.IsProseKind(documentKind)) return SourceFileRole.Documentation;
        if (string.IsNullOrWhiteSpace(path)) return SourceFileRole.Implementation;
        var segments = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return SourceFileRole.Implementation;
        if (TestFiles.IsTestPath(path)) return SourceFileRole.Test;
        var name = segments[^1];
        foreach (var suffix in GeneratedSuffixes)
        {
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return SourceFileRole.Generated;
        }
        var folders = segments.AsSpan(0, segments.Length - 1);
        foreach (var folder in folders)
        {
            if (GeneratedFolders.Contains(folder)) return SourceFileRole.Generated;
        }
        foreach (var folder in folders)
        {
            if (ReferenceFolders.Contains(folder)) return SourceFileRole.ReferenceAssembly;
        }
        foreach (var folder in folders)
        {
            if (SampleFolders.Contains(folder)) return SourceFileRole.Sample;
        }
        return SourceFileRole.Implementation;
    }

    /// <summary>The wire name of a role (camel case): implementation, generated, referenceAssembly, sample, test, documentation.</summary>
    public static string Name(SourceFileRole role) => role switch
    {
        SourceFileRole.Generated => "generated",
        SourceFileRole.ReferenceAssembly => "referenceAssembly",
        SourceFileRole.Sample => "sample",
        SourceFileRole.Test => "test",
        SourceFileRole.Documentation => "documentation",
        _ => "implementation",
    };
}
