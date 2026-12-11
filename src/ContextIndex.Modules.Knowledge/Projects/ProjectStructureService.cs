// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Knowledge.Projects;

/// <summary>What <see cref="ProjectStructureService.GetAsync"/> returns for one or more projects.</summary>
public sealed record ProjectStructureRequest
{
    /// <summary>One project (id or name); null for every readable project.</summary>
    public string? ProjectId { get; init; }
    /// <summary>Depth of the folder tree (default 2, 0 to omit it, at most 4).</summary>
    public int? Depth { get; init; }
    /// <summary>List the external packages each sub-project references (default false: counts only).</summary>
    public bool IncludePackages { get; init; }
    /// <summary>Maximum sub-projects and folder-tree nodes per project (default 200, at most 1000).</summary>
    public int? MaxNodes { get; init; }
}

public sealed record ProjectStructureResponse
{
    public required IReadOnlyList<ProjectStructure> Projects { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = [];
}

/// <summary>The structure of one project: sub-projects, their dependencies, entry points, tests, a folder tree and the source folders.</summary>
public sealed record ProjectStructure
{
    public required string ProjectId { get; init; }
    public required string ProjectName { get; init; }
    /// <summary>Sub-projects (projects, packages, modules, crates) found in build manifests; solutions and workspaces are counted separately.</summary>
    public int SubProjectCount { get; init; }
    /// <summary>Solutions and workspaces with their members.</summary>
    public IReadOnlyList<StructureContainer> Solutions { get; init; } = [];
    public IReadOnlyList<SubProjectInfo> SubProjects { get; init; } = [];
    /// <summary>Project-to-project dependencies (by sub-project name).</summary>
    public IReadOnlyList<StructureDependency> Dependencies { get; init; } = [];
    public IReadOnlyList<StructureEntryPoint> EntryPoints { get; init; } = [];
    public IReadOnlyList<string> TestProjects { get; init; } = [];
    /// <summary>Directories down to the requested depth with their indexed files by kind.</summary>
    public IReadOnlyList<StructureFolder> FolderTree { get; init; } = [];
    /// <summary>The source folders configured in ContextIndex for the project.</summary>
    public IReadOnlyList<StructureSourceFolder> SourceFolders { get; init; } = [];
    public long IndexedFiles { get; init; }
    public bool Truncated { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = [];
}

public sealed record StructureContainer
{
    public required string Key { get; init; }
    public required string Name { get; init; }
    /// <summary>solution or workspace.</summary>
    public required string Kind { get; init; }
    public required string Ecosystem { get; init; }
    public required string Manifest { get; init; }
    /// <summary>Member names; solution members as <c>folder/name</c> when they sit in a solution folder.</summary>
    public IReadOnlyList<string> Members { get; init; } = [];
}

public sealed record SubProjectInfo
{
    public required string Key { get; init; }
    public required string Name { get; init; }
    public required string Ecosystem { get; init; }
    /// <summary>web, worker, console, desktop, app, apphost, test, library or workspace.</summary>
    public required string Type { get; init; }
    public string? Frameworks { get; init; }
    public string? Sdk { get; init; }
    public string? OutputType { get; init; }
    public string? AssemblyName { get; init; }
    public string? Language { get; init; }
    public string? Version { get; init; }
    public string? Description { get; init; }
    /// <summary>Directory of the sub-project (<c>source/path</c>): every indexed file below it belongs to it.</summary>
    public required string Path { get; init; }
    public required string Manifest { get; init; }
    public int ManifestLine { get; init; } = 1;
    public string Certainty { get; init; } = "verified";
    /// <summary>Indexed files below <see cref="Path"/> that no nested sub-project claims.</summary>
    public int Files { get; init; }
    public IReadOnlyDictionary<string, int>? FilesByKind { get; init; }
    public IReadOnlyList<string> DependsOn { get; init; } = [];
    public IReadOnlyList<string> UsedBy { get; init; } = [];
    public int PackageCount { get; init; }
    /// <summary>External packages (only with includePackages).</summary>
    public IReadOnlyList<StructurePackage>? Packages { get; init; }
}

public sealed record StructurePackage(string Name, string? Version, string? Scope);

public sealed record StructureDependency(string From, string To)
{
    /// <summary>The target is not a sub-project of the indexed files (for example a project file outside the source folders).</summary>
    public bool External { get; init; }
}

/// <summary>A sub-project that starts a process. Certainty: verified (manifest type), inferred (a <c>main</c> function or <c>Program</c> class in its folder).</summary>
public sealed record StructureEntryPoint(string Name, string Type, string Certainty)
{
    public string? Location { get; init; }
}

public sealed record StructureFolder(string Path, int Depth, int Files)
{
    public IReadOnlyDictionary<string, int> Kinds { get; init; } = new Dictionary<string, int>();
    /// <summary>The sub-project whose directory this is.</summary>
    public string? SubProject { get; init; }
}

public sealed record StructureSourceFolder(string Name, string Kind, bool Enabled, string GitMode)
{
    public string? GitRef { get; init; }
    /// <summary>Only for callers who may manage the project.</summary>
    public string? Path { get; init; }
    public DateTimeOffset? LastIndexedAt { get; init; }
}

/// <summary>The short sub-project summary of <c>get_project_information</c>.</summary>
public sealed record SubProjectsSummary
{
    public int Count { get; init; }
    public IReadOnlyList<SubProjectBrief> Items { get; init; } = [];
    public string Hint { get; init; } = ProjectStructureService.StructureHint;
}

public sealed record SubProjectBrief(string Name, string Type, string Ecosystem);

/// <summary>
/// The structure of indexed projects for agents, the chat and the UI: the sub-projects, solutions and workspaces that the build
/// manifest analyzer found (<see cref="EntityKinds.Module"/> entities with an <c>ecosystem</c> property), their project-to-project
/// dependencies, entry points, test projects, a bounded folder tree with indexed files by kind, and the configured source folders.
/// Read-only; every project is authorized individually (unknown or unreadable projects are not found), folder paths only for managers.
/// </summary>
public sealed class ProjectStructureService(IProjectsDb projectsDb, IKnowledgeIndexReader reader, ILogger<ProjectStructureService>? logger = null)
{
    public const string StructureHint = "Call get_project_structure for the sub-projects' dependencies, entry points, test projects and the folder tree.";
    private const int MaxProjects = 10;
    private const int MaxModules = 5000;
    private const int MaxDocuments = 50_000;
    private const int DocumentPage = 2000;
    private const int DefaultNodes = 200;
    private const int MaxNodesLimit = 1000;

    public async Task<ProjectStructureResponse> GetAsync(AccessScope scope, ProjectStructureRequest request, CancellationToken cancellationToken)
    {
        var depth = Math.Clamp(request.Depth ?? 2, 0, 4);
        var maxNodes = Math.Clamp(request.MaxNodes ?? DefaultNodes, 1, MaxNodesLimit);
        var projects = await projectsDb.Projects.AsNoTracking().Include(p => p.Folders).AsSplitQuery().OrderBy(p => p.Name).ToListAsync(cancellationToken);
        var notes = new List<string>();
        List<Core.Projects.Project> targets;
        if (!string.IsNullOrWhiteSpace(request.ProjectId))
        {
            var wanted = request.ProjectId.Trim();
            var project = projects.FirstOrDefault(p => string.Equals(p.Id, wanted, StringComparison.OrdinalIgnoreCase))
                          ?? projects.FirstOrDefault(p => string.Equals(p.Name, wanted, StringComparison.OrdinalIgnoreCase));
            if (project is null || !scope.CanRead(project.Id)) throw new NotFoundException($"Project '{request.ProjectId}' was not found or you do not have access to it.");
            targets = [project];
        }
        else
        {
            targets = projects.Where(p => scope.CanRead(p.Id)).ToList();
            if (targets.Count > MaxProjects)
            {
                notes.Add($"Only the first {MaxProjects} of {targets.Count} readable projects are described; pass projectId for another one.");
                targets = targets.Take(MaxProjects).ToList();
            }
        }
        var result = new List<ProjectStructure>();
        foreach (var project in targets)
        {
            try
            {
                result.Add(await DescribeAsync(scope, project, depth, request.IncludePackages, maxNodes, cancellationToken));
            }
            catch (Exception ex) when (ex is not OperationCanceledException && targets.Count > 1)
            {
                logger?.LogWarning(ex, "Project structure of {Project} is unavailable", project.Id);
                notes.Add($"The structure of project '{project.Id}' could not be read (its knowledge database is unavailable).");
            }
        }
        return new ProjectStructureResponse { Projects = result, Notes = notes };
    }

    /// <summary>Names and types of a project's sub-projects (at most <paramref name="max"/>) for the project overview.</summary>
    public static async Task<SubProjectsSummary> SummaryAsync(IKnowledgeIndexReader reader, string projectId, CancellationToken cancellationToken, int max = 30)
    {
        var modules = await ModulesAsync(reader, projectId, cancellationToken);
        var projects = modules.Where(m => !m.ContainerOnly && m.Type != "workspace").OrderBy(m => TypeOrder(m.Type)).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return new SubProjectsSummary
        {
            Count = projects.Count,
            Items = projects.Take(max).Select(p => new SubProjectBrief(p.Name, p.Type, p.Ecosystem)).ToList(),
            Hint = projects.Count == 0
                ? "No build manifests (solutions, project or package files) are indexed: the project's sub-projects are unknown. Call get_project_structure for the folder tree."
                : StructureHint,
        };
    }

    private sealed record Module(string Key, string Name, string Ecosystem, string ModuleType, string Type, string Source, string Directory, string Manifest,
        int Line, string Certainty, IReadOnlyDictionary<string, string> Properties, string? Description)
    {
        /// <summary>A solution or a workspace without an own package (it groups sub-projects but is none).</summary>
        public bool ContainerOnly => ModuleType == "solution" || Properties.GetValueOrDefault("containerOnly") == "true";
        public string PathText => Directory.Length == 0 ? Source : Source + "/" + Directory;
    }

    private static async Task<List<Module>> ModulesAsync(IKnowledgeIndexReader reader, string projectId, CancellationToken cancellationToken)
    {
        var records = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = [projectId], Kinds = [EntityKinds.Module], Limit = MaxModules }, cancellationToken);
        var modules = new List<Module>();
        foreach (var group in records.Where(r => r.ProjectId == projectId).GroupBy(r => r.Key, StringComparer.Ordinal))
        {
            var record = group.OrderBy(r => r.Certainty).ThenBy(r => r.DocumentPath, StringComparer.Ordinal).First();
            var properties = Mapping.Properties(record.PropertiesJson);
            // Documented modules (front matter) have no ecosystem: they are not build sub-projects.
            if (properties is null || !properties.TryGetValue("ecosystem", out var ecosystem)) continue;
            modules.Add(new Module(record.Key, record.Name, ecosystem, properties.GetValueOrDefault("moduleType") ?? "project", properties.GetValueOrDefault("projectType") ?? "library",
                properties.GetValueOrDefault("source") ?? record.SourceName, properties.GetValueOrDefault("directory") ?? "", properties.GetValueOrDefault("manifest") ?? record.DocumentPath,
                record.StartLine, record.Certainty.ToWire(), properties, record.Description));
        }
        return modules;
    }

    private async Task<ProjectStructure> DescribeAsync(AccessScope scope, Core.Projects.Project project, int depth, bool includePackages, int maxNodes, CancellationToken cancellationToken)
    {
        var notes = new List<string>();
        var truncated = false;
        var modules = await ModulesAsync(reader, project.Id, cancellationToken);
        var byKey = modules.ToDictionary(m => m.Key, StringComparer.Ordinal);
        var relations = modules.Count == 0 ? [] : await reader.GetRelationsAsync(new RelationQuery
        {
            ProjectIds = [project.Id], Keys = modules.Select(m => m.Key).ToList(), Direction = RelationDirection.Outgoing,
            Kinds = [RelationKinds.Contains, RelationKinds.DependsOn, RelationKinds.References], MaxCertainty = Certainty.Documented, Limit = 50_000,
        }, cancellationToken);
        relations = relations.Where(r => r.ProjectId == project.Id && byKey.ContainsKey(r.FromKey)).ToList();

        // Files per sub-project (deepest directory wins) and the folder tree.
        var owners = modules.Where(m => !m.ContainerOnly).OrderByDescending(m => m.Directory.Length).ToList();
        var files = new Dictionary<string, int>(StringComparer.Ordinal);
        var kindsByModule = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        var folders = new Dictionary<string, (int Depth, int Files, Dictionary<string, int> Kinds)>(StringComparer.Ordinal);
        long indexed = 0;
        for (var offset = 0; offset < MaxDocuments; offset += DocumentPage)
        {
            var page = await reader.ListDocumentsAsync(new DocumentListQuery { ProjectIds = [project.Id], Offset = offset, Limit = DocumentPage }, cancellationToken);
            foreach (var document in page.Where(d => d.ProjectId == project.Id))
            {
                indexed++;
                var directory = Directory(document.Path);
                var owner = owners.FirstOrDefault(m => string.Equals(m.Source, document.SourceName, StringComparison.Ordinal) && IsUnder(directory, m.Directory));
                if (owner is not null)
                {
                    files[owner.Key] = files.GetValueOrDefault(owner.Key) + 1;
                    if (!kindsByModule.TryGetValue(owner.Key, out var kinds)) kindsByModule[owner.Key] = kinds = new Dictionary<string, int>(StringComparer.Ordinal);
                    kinds[document.Kind] = kinds.GetValueOrDefault(document.Kind) + 1;
                }
                if (depth == 0) continue;
                var segments = (document.SourceName + "/" + directory).TrimEnd('/').Split('/');
                for (var level = 1; level <= Math.Min(depth, segments.Length); level++)
                {
                    var path = string.Join('/', segments.Take(level));
                    var entry = folders.TryGetValue(path, out var existing) ? existing : (Depth: level - 1, Files: 0, Kinds: new Dictionary<string, int>(StringComparer.Ordinal));
                    entry.Kinds[document.Kind] = entry.Kinds.GetValueOrDefault(document.Kind) + 1;
                    folders[path] = (entry.Depth, entry.Files + 1, entry.Kinds);
                }
            }
            if (page.Count < DocumentPage) break;
            if (offset + DocumentPage >= MaxDocuments)
            {
                truncated = true;
                notes.Add($"Only the first {MaxDocuments} indexed files were counted.");
            }
        }

        string NameOf(string key) => byKey.TryGetValue(key, out var module) ? module.Name : ShortName(key);
        var dependencies = relations.Where(r => r.Kind == RelationKinds.DependsOn)
            .Select(r => (From: r.FromKey, To: r.TargetKey)).Distinct().Where(d => d.From != d.To).ToList();
        var packages = relations.Where(r => r.Kind == RelationKinds.References && r.TargetKey.StartsWith("package:", StringComparison.Ordinal)).ToList();
        var members = relations.Where(r => r.Kind == RelationKinds.Contains && r.TargetKey.StartsWith("module:", StringComparison.Ordinal)).ToList();

        // Entry points: the manifest types (verified) and main functions / Program classes in otherwise unclassified projects (inferred).
        var entryPoints = modules.Where(m => m.ModuleType == "project" && EntryTypes.Contains(m.Type))
            .Select(m => new StructureEntryPoint(m.Name, m.Type, m.Certainty) { Location = m.Source + "/" + m.Manifest }).ToList();
        var mains = new List<EntityRecord>();
        foreach (var (name, kinds) in new[] { ("main", new[] { EntityKinds.Function, EntityKinds.Method }), ("Program", new[] { EntityKinds.Class }) })
            mains.AddRange(await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = [project.Id], ExactName = name, Kinds = kinds, Limit = 200 }, cancellationToken));
        foreach (var main in mains.Where(e => e.ProjectId == project.Id).OrderBy(e => e.DocumentPath, StringComparer.Ordinal))
        {
            var owner = owners.FirstOrDefault(m => string.Equals(m.Source, main.SourceName, StringComparison.Ordinal) && IsUnder(Directory(main.DocumentPath), m.Directory));
            if (owner is null || owner.ModuleType != "project" || EntryTypes.Contains(owner.Type) || owner.Type == "test" || entryPoints.Any(e => e.Name == owner.Name)) continue;
            entryPoints.Add(new StructureEntryPoint(owner.Name, owner.Type, "inferred") { Location = $"{main.SourceName}/{main.DocumentPath}:{main.StartLine}" });
        }

        var projectModules = modules.Where(m => !m.ContainerOnly).OrderBy(m => TypeOrder(m.Type)).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (projectModules.Count > maxNodes)
        {
            truncated = true;
            notes.Add($"{projectModules.Count} sub-projects; the first {maxNodes} are listed (raise maxNodes for more).");
        }
        var subProjects = projectModules.Take(maxNodes).Select(m =>
        {
            var own = packages.Where(p => p.FromKey == m.Key).GroupBy(p => p.TargetKey, StringComparer.Ordinal).Select(g => g.First()).ToList();
            return new SubProjectInfo
            {
                Key = m.Key, Name = m.Name, Ecosystem = m.Ecosystem, Type = m.Type, Frameworks = m.Properties.GetValueOrDefault("frameworks"),
                Sdk = m.Properties.GetValueOrDefault("sdk"), OutputType = m.Properties.GetValueOrDefault("outputType"), AssemblyName = m.Properties.GetValueOrDefault("assemblyName"),
                Language = m.Properties.GetValueOrDefault("language"), Version = m.Properties.GetValueOrDefault("version"), Description = m.Description,
                Path = m.PathText, Manifest = m.Source + "/" + m.Manifest, ManifestLine = m.Line, Certainty = m.Certainty,
                Files = files.GetValueOrDefault(m.Key), FilesByKind = kindsByModule.TryGetValue(m.Key, out var kinds) ? Top(kinds, 6) : null,
                DependsOn = dependencies.Where(d => d.From == m.Key).Select(d => NameOf(d.To)).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ToList(),
                UsedBy = dependencies.Where(d => d.To == m.Key).Select(d => NameOf(d.From)).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ToList(),
                PackageCount = own.Count,
                Packages = includePackages
                    ? own.Take(200).Select(p =>
                    {
                        var properties = Mapping.Properties(p.PropertiesJson);
                        return new StructurePackage(p.TargetKey["package:".Length..], properties?.GetValueOrDefault("version"), properties?.GetValueOrDefault("scope"));
                    }).OrderBy(p => p.Name, StringComparer.Ordinal).ToList()
                    : null,
            };
        }).ToList();

        var containers = modules.Where(m => m.ModuleType is "solution" or "workspace").OrderBy(m => m.ModuleType == "solution" ? 0 : 1).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .Select(m => new StructureContainer
            {
                Key = m.Key, Name = m.Name, Kind = m.ModuleType, Ecosystem = m.Ecosystem, Manifest = m.Source + "/" + m.Manifest,
                Members = members.Where(r => r.FromKey == m.Key).OrderBy(r => r.Line)
                    .Select(r => Mapping.Properties(r.PropertiesJson)?.GetValueOrDefault("folder") is { Length: > 0 } folder ? folder + "/" + NameOf(r.TargetKey) : NameOf(r.TargetKey))
                    .Distinct(StringComparer.Ordinal).Take(maxNodes).ToList(),
            }).ToList();

        var moduleDirectories = projectModules.GroupBy(m => m.PathText, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Name, StringComparer.Ordinal);
        var tree = folders.OrderBy(f => f.Key, StringComparer.Ordinal).Take(maxNodes)
            .Select(f => new StructureFolder(f.Key, f.Value.Depth, f.Value.Files) { Kinds = Top(f.Value.Kinds, 5), SubProject = moduleDirectories.GetValueOrDefault(f.Key) }).ToList();
        if (folders.Count > maxNodes)
        {
            truncated = true;
            notes.Add($"The folder tree has {folders.Count} directories down to depth {depth}; the first {maxNodes} are listed.");
        }
        if (modules.Count == 0)
            notes.Add("No build manifests (solution, project or package files such as .sln, .csproj, package.json, pubspec.yaml, go.mod, Cargo.toml, pom.xml, " +
                      "settings.gradle, pyproject.toml) are indexed for this project, so its sub-projects are unknown; the folder tree shows how the files are organized. " +
                      "Re-index the project after an upgrade to analyze its manifests.");
        var external = dependencies.Where(d => !byKey.ContainsKey(d.To)).Select(d => ShortName(d.To)).Distinct(StringComparer.Ordinal).ToList();
        if (external.Count > 0) notes.Add("Referenced projects that are not indexed: " + string.Join(", ", external.Take(20)) + ".");

        var manage = scope.CanManage(project.Id);
        return new ProjectStructure
        {
            ProjectId = project.Id, ProjectName = project.Name,
            SubProjectCount = projectModules.Count(m => m.Type != "workspace"),
            Solutions = containers, SubProjects = subProjects,
            Dependencies = dependencies.Select(d => new StructureDependency(NameOf(d.From), NameOf(d.To)) { External = !byKey.ContainsKey(d.To) })
                .OrderBy(d => d.From, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.To, StringComparer.OrdinalIgnoreCase).Take(maxNodes * 4).ToList(),
            EntryPoints = entryPoints.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            TestProjects = projectModules.Where(m => m.Type == "test").Select(m => m.Name).Order(StringComparer.OrdinalIgnoreCase).ToList(),
            FolderTree = tree,
            SourceFolders = project.Folders.OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => new StructureSourceFolder(f.Name, f.Kind.ToString().ToLowerInvariant(), f.Enabled,
                f.GitMode.ToString().ToLowerInvariant()) { GitRef = f.GitRef, Path = manage ? f.Path : null, LastIndexedAt = f.LastIndexedAt }).ToList(),
            IndexedFiles = indexed, Truncated = truncated, Notes = notes,
        };
    }

    private static readonly HashSet<string> EntryTypes = new(StringComparer.Ordinal) { "web", "worker", "console", "desktop", "app", "apphost" };

    private static int TypeOrder(string type) => type switch
    {
        "web" => 0, "apphost" => 1, "worker" => 2, "console" => 3, "desktop" => 4, "app" => 5, "workspace" => 6, "library" => 7, "test" => 8, _ => 9,
    };

    private static Dictionary<string, int> Top(Dictionary<string, int> counts, int max) =>
        counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal).Take(max).ToDictionary(c => c.Key, c => c.Value, StringComparer.Ordinal);

    private static string Directory(string path)
    {
        var normalized = path.Replace('\\', '/');
        var slash = normalized.LastIndexOf('/');
        return slash < 0 ? "" : normalized[..slash];
    }

    private static bool IsUnder(string path, string directory) =>
        directory.Length == 0 || string.Equals(path, directory, StringComparison.OrdinalIgnoreCase) || path.StartsWith(directory + "/", StringComparison.OrdinalIgnoreCase);

    private static string ShortName(string key)
    {
        var colon = key.IndexOf(':');
        return colon < 0 ? key : key[(colon + 1)..];
    }
}
