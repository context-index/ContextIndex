// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Analyzers.Manifests;

/// <summary>Ecosystem ids of build manifests (the <c>ecosystem</c> property of sub-project entities).</summary>
internal static class Ecosystems
{
    public const string DotNet = "dotnet";
    public const string Npm = "npm";
    public const string Dart = "dart";
    public const string Go = "go";
    public const string Rust = "rust";
    public const string Maven = "maven";
    public const string Gradle = "gradle";
    public const string Python = "python";

    /// <summary>The <c>package:{prefix}/</c> of the external packages an ecosystem references (see <c>CodeModules.ExternalPrefixes</c>).</summary>
    public static string PackagePrefix(string ecosystem) => ecosystem switch
    {
        DotNet => "nuget",
        Npm => "npm",
        Dart => "pub",
        Go => "go",
        Rust => "rust",
        Maven or Gradle => "maven",
        Python => "python",
        _ => ecosystem,
    };
}

/// <summary>Values of the <c>projectType</c> property (what a sub-project is).</summary>
internal static class ProjectTypes
{
    public const string Solution = "solution";
    public const string Workspace = "workspace";
    public const string Web = "web";
    public const string Worker = "worker";
    public const string Console = "console";
    public const string Desktop = "desktop";
    public const string App = "app";
    public const string AppHost = "apphost";
    public const string Test = "test";
    public const string Library = "library";

    /// <summary>Types that start a process (entry points).</summary>
    public static readonly IReadOnlySet<string> EntryPoints = new HashSet<string>(StringComparer.Ordinal) { Web, Worker, Console, Desktop, App, AppHost };
}

/// <summary>A sub-project or a container (solution, workspace) declared by a manifest file.</summary>
internal sealed class ManifestUnit
{
    public required string Ecosystem { get; init; }
    /// <summary>Display name: the project file name without extension, the package/crate/module/artifact name.</summary>
    public required string Name { get; set; }
    /// <summary>Relative path of the manifest that defines the unit.</summary>
    public required string ManifestPath { get; init; }
    /// <summary>Directory of the unit (the manifest's directory, or the directory a Gradle settings file includes).</summary>
    public required string Directory { get; init; }
    public string ProjectType { get; set; } = ProjectTypes.Library;
    /// <summary>A solution or workspace (it contains other units); npm, Cargo, Maven and Gradle roots can also be projects.</summary>
    public bool IsContainer { get; set; }
    /// <summary>The container has no own package (a virtual Cargo workspace, go.work, a solution): its key is path-based.</summary>
    public bool ContainerOnly { get; set; }
    public string? QualifiedName { get; set; }
    public string? Description { get; set; }
    public int StartLine { get; set; } = 1;
    public int EndLine { get; set; } = 1;
    /// <summary>Name used to match dependencies by name (npm/pub/crate/Python name, Go module path, Maven artifactId, Gradle path).</summary>
    public string? MatchName { get; set; }
    public Dictionary<string, string> Properties { get; } = new(StringComparer.Ordinal);
    /// <summary>Assigned during resolution.</summary>
    public string Key { get; set; } = "";
}

/// <summary>A container's member declaration: a path or glob relative to <see cref="BaseDirectory"/>, or a manifest file path.</summary>
internal sealed record ManifestMember(ManifestUnit Container, string Pattern, int Line)
{
    public string BaseDirectory { get; init; } = "";
    /// <summary>A solution folder (<c>src/tests</c>).</summary>
    public string? Folder { get; init; }
    /// <summary>Excludes matching units (Cargo <c>exclude</c>, npm <c>!pattern</c>).</summary>
    public bool Exclude { get; init; }
    /// <summary>The pattern is a manifest file path (solutions), not a directory.</summary>
    public bool IsFile { get; init; }
    /// <summary>Only units of this ecosystem match (null: any).</summary>
    public string? Ecosystem { get; init; }
}

/// <summary>A dependency declaration: on a local path, a sibling unit by name, or an external package.</summary>
internal sealed record ManifestDependency(ManifestUnit From, string Name, int Line)
{
    public string? Version { get; init; }
    /// <summary>Local path relative to the declaring file's directory (a project file or a directory).</summary>
    public string? LocalPath { get; init; }
    public string? Scope { get; init; }
    /// <summary>Declared as a workspace dependency (<c>workspace:*</c>, <c>{ workspace = true }</c>, uv sources).</summary>
    public bool Workspace { get; init; }
    /// <summary>How the dependency was declared (ProjectReference, PackageReference, path, workspace, name, project()).</summary>
    public string Via { get; init; } = "name";
    /// <summary>Path of the file that declares the dependency (the relation is stored there); defaults to the unit's manifest.</summary>
    public string? DeclaredIn { get; init; }
    /// <summary>Where the version came from (central: Directory.Packages.props).</summary>
    public string? VersionSource { get; init; }
    /// <summary>The dependency names a project by its key only (a project file outside the corpus).</summary>
    public string? FallbackKey { get; init; }
}

/// <summary>What one manifest file declares.</summary>
internal sealed class ParsedManifest(string path)
{
    public string Path { get; } = path;
    public string Directory { get; } = ManifestPaths.DirectoryOf(path);
    public List<ManifestUnit> Units { get; } = [];
    public List<ManifestMember> Members { get; } = [];
    public List<ManifestDependency> Dependencies { get; } = [];
    public List<string> Problems { get; } = [];
    public int LastLine { get; set; } = 1;
}
