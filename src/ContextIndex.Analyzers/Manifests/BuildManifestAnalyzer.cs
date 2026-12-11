// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Analyzers.Manifests;

/// <summary>The build manifests the <see cref="BuildManifestAnalyzer"/> reads (by file name).</summary>
public static class BuildManifestFiles
{
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "Directory.Build.props", "Directory.Packages.props", "package.json", "pnpm-workspace.yaml", "pubspec.yaml", "melos.yaml",
        "go.mod", "go.work", "Cargo.toml", "pom.xml", "settings.gradle", "settings.gradle.kts", "build.gradle", "build.gradle.kts", "pyproject.toml",
    };

    /// <summary>True for a solution, an MSBuild project, a Directory.*.props file or a package/workspace manifest.</summary>
    public static bool IsManifest(string relativePath)
    {
        var name = ManifestPaths.FileName(relativePath);
        return Names.Contains(name) || DotNetManifests.IsSolution(name) || DotNetManifests.IsProject(name);
    }
}

/// <summary>
/// Sub-projects and their dependencies from build manifests, deterministically and without running any build tool or network
/// access: .NET solutions (with solution folders) and projects (SDK, output type, target frameworks, assembly name, test
/// projects, <c>ProjectReference</c>, <c>PackageReference</c> with central versions), npm/pnpm/yarn workspaces, Dart/Flutter
/// (pub workspaces, Melos, path dependencies), Go modules and workspaces, Cargo workspaces, Maven modules, Gradle includes and
/// project dependencies (best effort) and Python projects (PEP 621, Poetry, uv workspaces).
/// </summary>
/// <remarks>
/// <para>A corpus analyzer: it sees all manifests of a source folder at once, so member globs, relative project paths, workspace
/// dependencies and inherited <c>Directory.Build.props</c>/<c>Directory.Packages.props</c> values resolve exactly.</para>
/// <para>Graph model: every sub-project, solution and workspace is a <see cref="EntityKinds.Module"/> entity (key
/// <c>module:{name}</c>; containers without an own package name <c>module:{source}/{manifest path}</c>) with the properties
/// <c>ecosystem</c>, <c>moduleType</c> (solution, workspace, project), <c>projectType</c> (web, worker, console, desktop, app,
/// apphost, test, library, solution, workspace), <c>directory</c>, <c>manifest</c>, <c>source</c> and per ecosystem
/// <c>frameworks</c>, <c>sdk</c>, <c>outputType</c>, <c>assemblyName</c>, <c>version</c>, ... Relations: <c>contains</c>
/// (solution/workspace → project, with the solution <c>folder</c>), <c>depends_on</c> (project → project) and
/// <c>references</c> (project → <c>package:{nuget|npm|pub|go|rust|maven|python}/{name}</c>, with <c>version</c> and
/// <c>scope</c>). Only names, versions, paths and member lists are read; no other manifest value (credentials, scripts) is stored.</para>
/// </remarks>
public sealed class BuildManifestAnalyzer : ICorpusAnalyzer
{
    public const string AnalyzerId = "manifests";
    private const int MaxDescription = 300;

    public string Id => AnalyzerId;
    public string DisplayName => "Build manifests (solutions, projects, workspaces)";
    public string Version => "1.0.0";

    public bool CanAnalyze(SourceFileDescriptor file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return BuildManifestFiles.IsManifest(file.RelativePath);
    }

    public Task<IReadOnlyDictionary<string, DocumentAnalysis>> AnalyzeAsync(CorpusContext context, IReadOnlyList<SourceFile> files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(files);
        return Task.FromResult<IReadOnlyDictionary<string, DocumentAnalysis>>(Analyze(context.SourceName, context.FactCertainty, files, cancellationToken));
    }

    /// <summary>Analyzes the manifests of one source folder (one analysis per file that yields facts or problems).</summary>
    internal static Dictionary<string, DocumentAnalysis> Analyze(string sourceName, Certainty certainty, IReadOnlyList<SourceFile> files, CancellationToken cancellationToken)
    {
        var results = new Dictionary<string, DocumentAnalysis>(StringComparer.Ordinal);
        DocumentAnalysis For(string path)
        {
            if (!results.TryGetValue(path, out var analysis)) results[path] = analysis = new DocumentAnalysis();
            return analysis;
        }

        var parsed = new List<ParsedManifest>();
        var msbuild = new List<DotNetManifests.MsBuildFile>();
        var gradle = new List<PackageManifests.GradleBuild>();
        foreach (var file in files.OrderBy(f => f.RelativePath, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = file.RelativePath.Replace('\\', '/');
            var name = ManifestPaths.FileName(path);
            var text = file.Content.TrimStart('﻿');
            try
            {
                if (DotNetManifests.IsSolution(name)) parsed.Add(DotNetManifests.ParseSolution(path, text));
                else if (DotNetManifests.IsProject(name) || DotNetManifests.IsDirectoryProps(name))
                {
                    var read = DotNetManifests.ReadMsBuild(path, text);
                    msbuild.Add(read);
                    if (DotNetManifests.IsDirectoryProps(name))
                        foreach (var problem in read.Problems) For(path).Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, problem, null, AnalyzerId));
                }
                else if (PackageManifests.IsGradleBuild(name)) gradle.Add(PackageManifests.GradleBuildScript(path, text));
                else
                {
                    var manifest = name.ToLowerInvariant() switch
                    {
                        "package.json" => PackageManifests.PackageJson(path, text, sourceName),
                        "pnpm-workspace.yaml" => PackageManifests.PnpmWorkspace(path, text, sourceName),
                        "pubspec.yaml" => PackageManifests.Pubspec(path, text, sourceName),
                        "melos.yaml" => PackageManifests.Melos(path, text, sourceName),
                        "go.mod" or "go.work" => PackageManifests.GoMod(path, text, sourceName),
                        "cargo.toml" => PackageManifests.Cargo(path, text, sourceName),
                        "pom.xml" => PackageManifests.Pom(path, text, sourceName),
                        "settings.gradle" or "settings.gradle.kts" => PackageManifests.GradleSettings(path, text, sourceName),
                        "pyproject.toml" => PackageManifests.PyProject(path, text, sourceName),
                        _ => null,
                    };
                    if (manifest is not null) parsed.Add(manifest);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                For(path).Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, $"Build manifest not recognized: {ex.GetType().Name}: {ex.Message}", null, AnalyzerId));
            }
        }
        parsed.AddRange(DotNetManifests.BuildProjects(msbuild));
        MergeGradleBuilds(parsed, gradle, sourceName);
        MergeSiblingContainers(parsed);

        var units = parsed.SelectMany(p => p.Units).ToList();
        AssignKeys(units, sourceName);
        var byManifest = units.Where(u => !u.ContainerOnly || u.Ecosystem == Ecosystems.DotNet)
            .GroupBy(u => u.ManifestPath, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var byDirectory = units.Where(u => !u.ContainerOnly).GroupBy(u => (u.Ecosystem, u.Directory.ToLowerInvariant()))
            .ToDictionary(g => g.Key, g => g.OrderBy(u => u.ManifestPath, StringComparer.Ordinal).First());
        var byName = units.Where(u => u.MatchName is { Length: > 0 }).GroupBy(u => (Family(u.Ecosystem), NameKey(u.Ecosystem, u.MatchName!)))
            .ToDictionary(g => g.Key, g => g.First());

        // Entities.
        foreach (var manifest in parsed)
        {
            foreach (var problem in manifest.Problems) For(manifest.Path).Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, problem, null, AnalyzerId));
            foreach (var unit in manifest.Units) For(unit.ManifestPath).Entities.Add(Entity(unit, sourceName, certainty));
        }

        // Containment: solutions and workspaces → their members.
        foreach (var manifest in parsed)
        {
            foreach (var group in manifest.Members.GroupBy(m => m.Container))
            {
                var container = group.Key;
                var excluded = group.Where(m => m.Exclude).Select(m => ManifestPaths.Glob(m.BaseDirectory, m.Pattern)).ToList();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var member in group.Where(m => !m.Exclude))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var targets = new List<(string Key, ManifestUnit? Unit)>();
                    if (member.IsFile)
                    {
                        var target = ManifestPaths.Combine(member.BaseDirectory, member.Pattern);
                        if (target is not null && byManifest.TryGetValue(target, out var unit)) targets.Add((unit.Key, unit));
                        else targets.Add(("module:" + EntityKey.Normalize(DotNetManifests.Stem(member.Pattern)), null));
                    }
                    else
                    {
                        var matches = ManifestPaths.Glob(member.BaseDirectory, member.Pattern);
                        foreach (var unit in units.Where(u => !ReferenceEquals(u, container) && !u.ContainerOnly && (member.Ecosystem is null || u.Ecosystem == member.Ecosystem)
                                                               && matches(u.Directory) && !excluded.Any(x => x(u.Directory))))
                            targets.Add((unit.Key, unit));
                    }
                    foreach (var (key, _) in targets)
                    {
                        if (!seen.Add(key) || key == container.Key) continue;
                        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
                        if (member.Folder is { Length: > 0 } folder) properties["folder"] = folder;
                        For(manifest.Path).Relations.Add(new ExtractedRelation
                        {
                            FromKey = container.Key, ToKey = key, Kind = RelationKinds.Contains, Certainty = certainty, Line = member.Line,
                            Properties = properties.Count > 0 ? properties : null,
                        });
                    }
                }
            }
        }

        // Dependencies: on sibling sub-projects (depends_on) or on external packages (references).
        foreach (var dependency in parsed.SelectMany(p => p.Dependencies))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var from = dependency.From;
            var declaredIn = dependency.DeclaredIn ?? from.ManifestPath;
            var target = Target(dependency, declaredIn, byManifest, byDirectory, byName);
            var properties = new Dictionary<string, string>(StringComparer.Ordinal);
            if (dependency.Scope is { Length: > 0 } scope) properties["scope"] = scope;
            if (dependency.Version is { Length: > 0 } version) properties["version"] = version.Length > 80 ? version[..80] : version;
            if (dependency.VersionSource is { } source) properties["versionSource"] = source;
            string toKey;
            string kind;
            if (target is not null && !ReferenceEquals(target, from))
            {
                (toKey, kind) = (target.Key, RelationKinds.DependsOn);
                properties["via"] = dependency.Via is { Length: > 0 } via && from.Ecosystem != Ecosystems.Maven ? via : "name";
            }
            else if (target is null && dependency.FallbackKey is { } fallback) (toKey, kind) = (fallback, RelationKinds.DependsOn);
            else if (target is null && dependency.LocalPath is not null && from.Ecosystem == Ecosystems.DotNet)
                (toKey, kind) = ("module:" + EntityKey.Normalize(DotNetManifests.Stem(dependency.LocalPath)), RelationKinds.DependsOn);
            else if (target is not null) continue; // a self-reference
            else
            {
                kind = RelationKinds.References;
                var name = from.Ecosystem == Ecosystems.Maven ? PackageManifests.MavenCoordinates(dependency) : dependency.Name;
                if (from.Ecosystem == Ecosystems.Gradle && dependency.Via.Contains(':', StringComparison.Ordinal)) name = dependency.Via;
                if (name.StartsWith("projects.", StringComparison.Ordinal) || name.StartsWith(':')) continue; // an unknown Gradle project
                toKey = "package:" + Ecosystems.PackagePrefix(from.Ecosystem) + "/" + PackageName(from.Ecosystem, name);
            }
            For(declaredIn).Relations.Add(new ExtractedRelation
            {
                FromKey = from.Key, ToKey = toKey, Kind = kind, Certainty = certainty, Line = dependency.Line, Properties = properties.Count > 0 ? properties : null,
            });
        }
        foreach (var analysis in results.Values) analysis.Deduplicate();
        return results;
    }

    private static string Family(string ecosystem) => ecosystem;

    private static string NameKey(string ecosystem, string name) => ecosystem switch
    {
        Ecosystems.Python => PackageManifests.PythonName(name),
        Ecosystems.Gradle => name,
        _ => name.Trim().ToLowerInvariant(),
    };

    private static string PackageName(string ecosystem, string name) => ecosystem == Ecosystems.Python ? PackageManifests.PythonName(name) : name.Trim().ToLowerInvariant();

    /// <summary>The sub-project a dependency points to, or null for an external package.</summary>
    private static ManifestUnit? Target(ManifestDependency dependency, string declaredIn, Dictionary<string, ManifestUnit> byManifest,
        Dictionary<(string, string), ManifestUnit> byDirectory, Dictionary<(string, string), ManifestUnit> byName)
    {
        var from = dependency.From;
        if (dependency.LocalPath is { } local)
        {
            var path = ManifestPaths.Combine(ManifestPaths.DirectoryOf(declaredIn), local);
            if (path is null) return null;
            if (from.Ecosystem == Ecosystems.DotNet) return byManifest.GetValueOrDefault(path);
            return byDirectory.GetValueOrDefault((from.Ecosystem, path.ToLowerInvariant()));
        }
        if (from.Ecosystem == Ecosystems.DotNet && dependency.Via == "PackageReference") return null;
        if (from.Ecosystem == Ecosystems.Gradle)
        {
            if (dependency.Name.StartsWith("projects.", StringComparison.Ordinal))
            {
                var accessor = Compact(dependency.Name["projects.".Length..]);
                return byName.Where(n => n.Key.Item1 == Ecosystems.Gradle && Compact(n.Key.Item2) == accessor).Select(n => n.Value).FirstOrDefault();
            }
            return dependency.Name.StartsWith(':') ? byName.GetValueOrDefault((Ecosystems.Gradle, dependency.Name)) : null;
        }
        return byName.GetValueOrDefault((Family(from.Ecosystem), NameKey(from.Ecosystem, dependency.Name)));

        static string Compact(string value) => new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }

    /// <summary>Gradle build scripts: their dependencies and plugins belong to the project of their directory (from the settings file).</summary>
    private static void MergeGradleBuilds(List<ParsedManifest> parsed, List<PackageManifests.GradleBuild> builds, string sourceName)
    {
        var gradleUnits = parsed.SelectMany(p => p.Units).Where(u => u.Ecosystem == Ecosystems.Gradle).ToList();
        foreach (var build in builds)
        {
            var directory = ManifestPaths.DirectoryOf(build.Path);
            var unit = gradleUnits.Where(u => string.Equals(u.Directory, directory, StringComparison.OrdinalIgnoreCase)).OrderBy(u => u.IsContainer ? 0 : 1).FirstOrDefault();
            ParsedManifest owner;
            if (unit is null)
            {
                // A single-project build (no settings file includes it).
                owner = new ParsedManifest(build.Path) { LastLine = build.LastLine };
                var name = PackageManifests.FallbackName(directory, sourceName);
                unit = new ManifestUnit
                {
                    Ecosystem = Ecosystems.Gradle, Name = name, ManifestPath = build.Path, Directory = directory, EndLine = build.LastLine, MatchName = ":" + name, QualifiedName = build.Path,
                };
                owner.Units.Add(unit);
                parsed.Add(owner);
                gradleUnits.Add(unit);
            }
            else owner = parsed.First(p => p.Units.Contains(unit));
            unit.Properties["buildScript"] = build.Path;
            if (!unit.IsContainer) unit.ProjectType = PackageManifests.GradleType(build.Plugins, build.External.Select(e => e.Artifact));
            if (build.Plugins.Any(p => p.Contains("kotlin", StringComparison.OrdinalIgnoreCase))) unit.Properties["language"] = "kotlin";
            else if (build.Plugins.Any(p => p.StartsWith("java", StringComparison.Ordinal) || p == "application")) unit.Properties["language"] = "java";
            foreach (var (configuration, projectPath, line) in build.ProjectDependencies)
                owner.Dependencies.Add(new ManifestDependency(unit, projectPath, line) { DeclaredIn = build.Path, Via = "project()", Scope = GradleScope(configuration) });
            foreach (var (configuration, group, artifact, version, line) in build.External)
                owner.Dependencies.Add(new ManifestDependency(unit, artifact, line) { DeclaredIn = build.Path, Via = group + ":" + artifact, Version = version, Scope = GradleScope(configuration) });
        }
    }

    private static string? GradleScope(string configuration) =>
        configuration.StartsWith("test", StringComparison.OrdinalIgnoreCase) || configuration.StartsWith("androidTest", StringComparison.OrdinalIgnoreCase) ? "test"
        : configuration is "compileOnly" or "annotationProcessor" or "kapt" or "ksp" ? "build" : null;

    /// <summary><c>pnpm-workspace.yaml</c> and <c>melos.yaml</c> declare the members of the package next to them.</summary>
    private static void MergeSiblingContainers(List<ParsedManifest> parsed)
    {
        foreach (var manifest in parsed.ToList())
        {
            foreach (var unit in manifest.Units.Where(u => u.Properties.ContainsKey("mergeIntoSibling")).ToList())
            {
                var siblingPath = ManifestPaths.Combine(unit.Directory, unit.Properties["mergeIntoSibling"]);
                var sibling = parsed.SelectMany(p => p.Units).FirstOrDefault(u => string.Equals(u.ManifestPath, siblingPath, StringComparison.OrdinalIgnoreCase) && !ReferenceEquals(u, unit));
                unit.Properties.Remove("mergeIntoSibling");
                if (sibling is null) continue;
                sibling.IsContainer = true;
                if (sibling.ProjectType == ProjectTypes.Library) sibling.ProjectType = ProjectTypes.Workspace;
                if (unit.Properties.TryGetValue("tool", out var tool)) sibling.Properties["tool"] = tool;
                for (var i = 0; i < manifest.Members.Count; i++)
                    if (ReferenceEquals(manifest.Members[i].Container, unit)) manifest.Members[i] = manifest.Members[i] with { Container = sibling };
                manifest.Units.Remove(unit);
            }
        }
    }

    /// <summary>Keys: <c>module:{name}</c>, containers without a package name by path; equal keys of different units get their directory.</summary>
    private static void AssignKeys(List<ManifestUnit> units, string sourceName)
    {
        foreach (var unit in units)
            unit.Key = unit.ContainerOnly ? "module:" + EntityKey.Normalize(sourceName + "/" + unit.ManifestPath) : "module:" + EntityKey.Normalize(unit.Name);
        foreach (var group in units.GroupBy(u => u.Key, StringComparer.Ordinal).Where(g => g.Count() > 1))
            foreach (var unit in group)
                unit.Key += "@" + EntityKey.Normalize(unit.Directory.Length == 0 ? sourceName : unit.Directory);
    }

    private static ExtractedEntity Entity(ManifestUnit unit, string sourceName, Certainty certainty)
    {
        var properties = new Dictionary<string, string>(unit.Properties, StringComparer.Ordinal)
        {
            ["ecosystem"] = unit.Ecosystem,
            ["moduleType"] = unit.ProjectType == ProjectTypes.Solution ? "solution" : unit.IsContainer ? "workspace" : "project",
            ["projectType"] = unit.ProjectType,
            ["directory"] = unit.Directory,
            ["manifest"] = unit.ManifestPath,
            ["source"] = sourceName,
        };
        properties.TryAdd("isTest", unit.ProjectType == ProjectTypes.Test ? "true" : "false");
        if (unit.ContainerOnly) properties["containerOnly"] = "true";
        var signature = new List<string> { unit.Ecosystem, unit.ProjectType };
        if (unit.Properties.TryGetValue("frameworks", out var frameworks)) signature.Add(frameworks);
        if (unit.Properties.TryGetValue("sdk", out var sdk)) signature.Add(sdk);
        var description = unit.Description?.Trim();
        if (description is { Length: > MaxDescription }) description = description[..(MaxDescription - 1)] + "…";
        return new ExtractedEntity
        {
            Key = unit.Key, Kind = EntityKinds.Module, Name = unit.Name, QualifiedName = unit.QualifiedName ?? unit.ManifestPath,
            StartLine = Math.Max(1, unit.StartLine), EndLine = Math.Max(Math.Max(1, unit.StartLine), unit.EndLine), Certainty = certainty,
            Signature = string.Join(" · ", signature), Description = string.IsNullOrEmpty(description) ? null : description, Properties = properties,
        };
    }
}
