// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Chat.Rag;
using ContextIndex.Modules.Indexing.FileSelection;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Chat.Tools;

/// <summary>A project of the conversation's (already authorized) scope with what the tools say about it.</summary>
public sealed record ProjectInScope(string Id, string Name, string? Description, ProjectKnowledgeStatistics? Statistics)
{
    public IReadOnlyList<SourceFolder> Folders { get; init; } = [];
}

/// <summary>The outcome of one tool call (converted into a <see cref="ChatProjectData"/> source by the chat service).</summary>
public sealed record ToolResult(string Tool, string Text)
{
    public string? ProjectId { get; init; }
    public string? ProjectName { get; init; }
    public string? Subject { get; init; }
    public string? Arguments { get; init; }
    /// <summary>Every project the result is about.</summary>
    public IReadOnlyList<string> ProjectIds { get; init; } = [];
    public int ResultCount { get; init; }
    public string? Error { get; init; }
    public int DurationMs { get; init; }
}

/// <summary>
/// Read-only project tools for the chat: the projects in scope, project statistics (files by type, entities by kind, relations, last index,
/// source folders and - when allowed - the files of all types on disk), entities by kind and name, files by name or glob and file excerpts.
/// <para>
/// Security: every call works only on the projects the chat service already authorized for the caller (<see cref="ProjectInScope"/>), and checks
/// <see cref="AccessScope.CanRead"/> again; unknown or unreadable projects are reported as "not in scope" (no information about their existence).
/// Folder paths are only shown to users who may manage the project. Disk access is read-only, limited to the registered local source folders
/// that pass the server's <see cref="SourcePathPolicy"/>, resolves links and refuses anything outside the folder, refuses secret-like files
/// (<see cref="SensitiveFiles"/>: keys, certificates, .env, cloud and cluster credentials), every file the folder's indexing settings exclude
/// (<see cref="FileFilter"/>: extensions or kind, exclusion patterns, global exclusions, excluded parent folders), files ignored by
/// <c>.gitignore</c> when the folder respects it, binary files and large files, and bounds enumeration by count and time.
/// A file read from disk is therefore always one an index run would index too (only not indexed yet). Excerpts are redacted
/// (<see cref="SecretRedactor"/>). Tool results are untrusted data for the model like every other source; tool arguments come from the user
/// or the model and are validated.
/// </para>
/// </summary>
public sealed partial class ProjectKnowledgeTools(IProjectsDb projectsDb, IKnowledgeIndexReader reader, ILogger<ProjectKnowledgeTools> logger,
    SourcePathPolicy? pathPolicy = null, ISettingsStore? settingsStore = null)
{
    public const int MaxListed = 25;
    public const int MaxExcerptLines = 200;
    public const int MaxExcerptChars = 12_000;
    public const long MaxDiskFileBytes = 1024 * 1024;
    public const int MaxDiskEntries = 200_000;
    private const int DocumentPage = 2000;
    private const int MaxDocumentsScanned = 200_000;
    private static readonly TimeSpan DiskTimeLimit = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Folders whose files are counted separately ("build or dependency folders"); also the package folders of a legacy NuGet
    /// <c>packages/</c> folder (<see cref="IsNuGetPackageFolder"/>), but not monorepo workspaces in <c>packages/*</c>.
    /// </summary>
    public static readonly IReadOnlySet<string> GeneratedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", "node_modules", ".vs", ".idea", "dist", "build", ".dart_tool", ".gradle", "target", "__pycache__", ".venv", "venv",
    };

    /// <summary>Names of files that are never read from disk (secrets and keys), whatever their content.</summary>
    private static readonly Regex SecretFileName = SecretFileNamePattern();

    /// <summary>The tool signatures offered to models that call tools themselves.</summary>
    public static IReadOnlyList<ChatToolDefinition> Definitions { get; } = BuildDefinitions();

    // ------------------------------------------------------------------ scope

    /// <summary>Names, descriptions, statistics and folders of the authorized projects (callers pass access-checked ids).</summary>
    public async Task<IReadOnlyList<ProjectInScope>> DescribeScopeAsync(AccessScope scope, IReadOnlyList<string> projectIds, CancellationToken cancellationToken)
    {
        var ids = projectIds.Where(scope.CanRead).Distinct(StringComparer.Ordinal).ToList();
        if (ids.Count == 0) return [];
        var projects = await projectsDb.Projects.AsNoTracking().Include(p => p.Folders).Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken);
        Dictionary<string, ProjectKnowledgeStatistics> stats;
        try
        {
            stats = (await reader.GetStatisticsAsync(ids, cancellationToken)).ToDictionary(s => s.ProjectId, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogInformation(ex, "Project statistics for the chat are unavailable");
            stats = [];
        }
        return projects.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(p => new ProjectInScope(p.Id, p.Name, p.Description, stats.GetValueOrDefault(p.Id)) { Folders = p.Folders.OrderBy(f => f.Name).ToList() })
            .ToList();
    }

    /// <summary>The projects in scope as compact text (for the "projects in scope" block and <see cref="ChatTools.ListProjects"/>).</summary>
    public static string ScopeText(IReadOnlyList<ProjectInScope> projects, int max = 30)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Projects the user can read in this conversation's scope: {projects.Count}\n");
        foreach (var project in projects.Take(max))
        {
            text.Append("- ").Append(project.Name).Append(" (id: ").Append(project.Id).Append(')');
            if (project.Statistics is { } s)
                text.Append(CultureInfo.InvariantCulture, $": {s.Documents} indexed files, {s.Entities} code and documentation entities")
                    .Append(s.LastIndexedAt is { } at ? ", last indexed " + Date(at) : ", not indexed yet");
            if (!string.IsNullOrWhiteSpace(project.Description)) text.Append(". ").Append(Shorten(OneLine(project.Description), 160));
            text.Append('\n');
        }
        if (projects.Count > max) text.Append(CultureInfo.InvariantCulture, $"... and {projects.Count - max} more projects.\n");
        return text.ToString().TrimEnd();
    }

    // ------------------------------------------------------------------ execution

    /// <summary>Runs a tool with JSON arguments. Never throws for bad input: the result carries the error (also given to the model).</summary>
    public async Task<ToolResult> ExecuteAsync(AccessScope scope, IReadOnlyList<ProjectInScope> projects, string tool, JsonObject? arguments,
        bool readDisk, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var args = arguments ?? new JsonObject();
        var json = args.ToJsonString();
        if (json.Length > 2000) json = json[..2000];
        ToolResult result;
        try
        {
            var readable = projects.Where(p => scope.CanRead(p.Id)).ToList();
            result = tool switch
            {
                ChatTools.ListProjects => new ToolResult(tool, ScopeText(readable)) { ResultCount = readable.Count, ProjectIds = readable.Select(p => p.Id).ToList() },
                ChatTools.ProjectStatistics => await StatisticsAsync(scope, readable, args, readDisk, cancellationToken),
                ChatTools.FindEntities => await FindEntitiesAsync(readable, args, cancellationToken),
                ChatTools.FindFiles => await FindFilesAsync(readable, args, cancellationToken),
                ChatTools.ReadFile => await ReadFileAsync(readable, args, readDisk, cancellationToken),
                ChatTools.ProjectStructure => await StructureAsync(scope, readable, args, cancellationToken),
                _ => Fail(tool, $"Unknown tool '{Shorten(tool, 60)}'. Available tools: {string.Join(", ", ChatTools.All)}."),
            };
        }
        catch (ToolException ex)
        {
            result = Fail(tool, ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Chat tool {Tool} failed", tool);
            result = Fail(tool, "The lookup failed: " + Shorten(ex.GetBaseException().Message, 200));
        }
        return result with { Arguments = json, DurationMs = (int)stopwatch.ElapsedMilliseconds };
    }

    private static ToolResult Fail(string tool, string error) => new(tool, "Error: " + error) { Error = error };

    /// <summary>The project named by the "project" argument (id or name, case-insensitive), within the authorized scope.</summary>
    private static ProjectInScope? ProjectArgument(IReadOnlyList<ProjectInScope> projects, JsonObject args, bool required)
    {
        var value = String(args, "project");
        if (string.IsNullOrWhiteSpace(value))
        {
            if (projects.Count == 1) return projects[0];
            if (required) throw new ToolException("The argument 'project' is required: one of " + string.Join(", ", projects.Take(20).Select(p => p.Id)) + ".");
            return null;
        }
        return Resolve(projects, value) ?? throw new ToolException(
            $"The project '{Shorten(value, 80)}' is not in this conversation's scope or you cannot read it. Projects in scope: {string.Join(", ", projects.Take(20).Select(p => p.Id))}.");
    }

    /// <summary>A project of the scope by id, name or a name without spaces/punctuation.</summary>
    public static ProjectInScope? Resolve(IReadOnlyList<ProjectInScope> projects, string value)
    {
        var wanted = value.Trim();
        return projects.FirstOrDefault(p => string.Equals(p.Id, wanted, StringComparison.OrdinalIgnoreCase))
               ?? projects.FirstOrDefault(p => string.Equals(p.Name, wanted, StringComparison.CurrentCultureIgnoreCase))
               ?? projects.FirstOrDefault(p => Compact(p.Name) == Compact(wanted) || Compact(p.Id) == Compact(wanted));
    }

    internal static string Compact(string value) => new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    // ------------------------------------------------------------------ statistics

    private async Task<ToolResult> StatisticsAsync(AccessScope scope, IReadOnlyList<ProjectInScope> projects, JsonObject args, bool readDisk,
        CancellationToken cancellationToken)
    {
        var project = ProjectArgument(projects, args, required: true)!;
        var stats = project.Statistics ?? (await reader.GetStatisticsAsync([project.Id], cancellationToken)).FirstOrDefault();
        var disk = readDisk ? DiskCounts(project.Folders) : null;
        var text = new StringBuilder();
        text.Append("Project: ").Append(project.Name).Append(" (id: ").Append(project.Id).Append(")\n");
        // A summary first: small models take the first matching number, so the answer to "how many classes / files" must come first.
        var summary = new List<string>();
        foreach (var kind in new[] { EntityKinds.Class, EntityKinds.Interface, EntityKinds.Record, EntityKinds.Enum, EntityKinds.Method, EntityKinds.Function,
                     EntityKinds.Table, EntityKinds.View, EntityKinds.Procedure, EntityKinds.Endpoint })
            if (stats?.EntitiesByKind.FirstOrDefault(k => k.Key == kind) is { Count: > 0 } found) summary.Add($"{Plural(kind)}: {found.Count}");
        if (disk is not null)
            summary.Add($"files of all types in the source folders on disk: {disk.Total}{(disk.Truncated ? "+" : "")}" +
                        (disk.Generated > 0 ? $" ({disk.Total - disk.Generated} without build and dependency folders)" : ""));
        summary.Add($"indexed files (text and code that the index reads): {stats?.Documents ?? 0}");
        text.Append("Summary: ").Append(string.Join("; ", summary)).Append('\n');
        if (!string.IsNullOrWhiteSpace(project.Description)) text.Append("Description: ").Append(Shorten(OneLine(project.Description), 300)).Append('\n');
        if (stats is null || stats.Documents == 0)
        {
            text.Append("The project has no indexed files yet.\n");
        }
        else
        {
            text.Append("Last indexed: ").Append(stats.LastIndexedAt is { } at ? Date(at) : "unknown").Append('\n');
            text.Append(CultureInfo.InvariantCulture, $"Indexed files: {stats.Documents} ({Bytes(stats.ContentBytes)} of text)\n");
            var extensions = await ExtensionCountsAsync(project.Id, cancellationToken);
            if (extensions.Counts.Count > 0)
                text.Append("Indexed files by type: ").Append(Join(extensions.Counts, 20)).Append(extensions.Truncated ? " (first " + MaxDocumentsScanned + " files)" : "").Append('\n');
            if (stats.DocumentsByKind.Count > 0)
                text.Append("Indexed files by kind: ").Append(string.Join(", ", stats.DocumentsByKind.Select(k => $"{k.Key} {k.Count}"))).Append('\n');
            text.Append(CultureInfo.InvariantCulture, $"Entities (code and documentation facts) in total: {stats.Entities}\n");
            if (stats.EntitiesByKind.Count > 0)
                text.Append("Entities by kind: ").Append(string.Join(", ", stats.EntitiesByKind.OrderByDescending(k => k.Count).Select(k => $"{k.Key} {k.Count}"))).Append('\n');
            text.Append(CultureInfo.InvariantCulture, $"Relations: {stats.Relations} ({stats.UnresolvedRelations} unresolved); text chunks: {stats.Chunks}, with embeddings: {stats.EmbeddedChunks}\n");
        }
        var paths = scope.CanManage(project.Id);
        if (project.Folders.Count > 0)
        {
            text.Append("Source folders:\n");
            foreach (var folder in project.Folders)
            {
                text.Append("- ").Append(folder.Name).Append(" (").Append(folder.Kind.ToString().ToLowerInvariant());
                if (!folder.Enabled) text.Append(", disabled");
                if (folder.GitMode is GitMode.Ref or GitMode.RemoteMirror) text.Append(", Git ref ").Append(folder.GitRef ?? "HEAD");
                if (paths) text.Append(", path ").Append(folder.GitMode == GitMode.RemoteMirror ? folder.RemoteUrl ?? folder.Path : folder.Path);
                text.Append(')').Append(folder.LastIndexedAt is { } indexed ? ", last indexed " + Date(indexed) : "").Append('\n');
            }
        }
        if (disk is not null) text.Append(disk.Text);
        return new ToolResult(ChatTools.ProjectStatistics, text.ToString().TrimEnd()) { ProjectId = project.Id, ProjectName = project.Name, ProjectIds = [project.Id] };
    }

    private async Task<(List<(string Key, long Count)> Counts, bool Truncated)> ExtensionCountsAsync(string projectId, CancellationToken cancellationToken)
    {
        var counts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var scanned = 0;
        await foreach (var document in DocumentsAsync(projectId, cancellationToken))
        {
            var extension = Path.GetExtension(document.Path);
            counts[extension.Length == 0 ? "(no extension)" : extension.ToLowerInvariant()] = counts.GetValueOrDefault(extension.Length == 0 ? "(no extension)" : extension.ToLowerInvariant()) + 1;
            if (++scanned >= MaxDocumentsScanned) return (Ordered(counts), true);
        }
        return (Ordered(counts), false);
    }

    private async IAsyncEnumerable<DocumentRecord> DocumentsAsync(string projectId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var offset = 0; offset < MaxDocumentsScanned; offset += DocumentPage)
        {
            var page = await reader.ListDocumentsAsync(new DocumentListQuery { ProjectIds = [projectId], Offset = offset, Limit = DocumentPage }, cancellationToken);
            foreach (var document in page)
                if (document.ProjectId == projectId) yield return document;
            if (page.Count < DocumentPage) yield break;
        }
    }

    private static string Plural(string kind) => kind switch
    {
        EntityKinds.Class => "classes",
        EntityKinds.Index => "indexes",
        _ => kind + "s",
    };

    /// <summary>Counted files on disk.</summary>
    internal sealed record DiskCount(string Text, long Total, long Generated, bool Truncated);

    /// <summary>Files of all types in the project's local source folders on disk (read-only, bounded), or null when no folder may be read.</summary>
    internal DiskCount? DiskCounts(IReadOnlyList<SourceFolder> folders)
    {
        var readable = folders.Where(f => f.Enabled && LocalRoot(f) is not null).ToList();
        if (readable.Count == 0) return null;
        var stopwatch = Stopwatch.StartNew();
        var counts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        long total = 0, generated = 0, bytes = 0;
        var truncated = false;
        foreach (var folder in readable)
        {
            var root = LocalRoot(folder)!;
            var pending = new Stack<(string Path, bool Generated)>();
            pending.Push((root, false));
            while (pending.Count > 0 && !truncated)
            {
                var (directory, inGenerated) = pending.Pop();
                IEnumerable<FileSystemInfo> entries;
                try { entries = new DirectoryInfo(directory).EnumerateFileSystemInfos(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { continue; }
                try
                {
                    foreach (var entry in entries)
                    {
                        if (total >= MaxDiskEntries || stopwatch.Elapsed > DiskTimeLimit) { truncated = true; break; }
                        // Links and junctions are not followed (they could lead outside the folder).
                        if (entry.LinkTarget is not null) continue;
                        if (entry is DirectoryInfo sub)
                        {
                            if (string.Equals(sub.Name, ".git", StringComparison.OrdinalIgnoreCase)) continue;
                            pending.Push((sub.FullName, inGenerated || GeneratedFolders.Contains(sub.Name) || IsNuGetPackageFolder(directory, sub.Name)));
                            continue;
                        }
                        var file = (FileInfo)entry;
                        total++;
                        if (inGenerated) generated++;
                        bytes += file.Length;
                        var extension = file.Extension.Length == 0 ? "(no extension)" : file.Extension.ToLowerInvariant();
                        counts[extension] = counts.GetValueOrDefault(extension) + 1;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            }
        }
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Files on disk in the source folders (all types, without the .git folder): {total} ({Bytes(bytes)})");
        if (truncated) text.Append(" - counting stopped early (limit reached), the real number is higher");
        text.Append('\n');
        text.Append("Files on disk by type: ").Append(Join(Ordered(counts), 20)).Append('\n');
        if (generated > 0)
            text.Append(CultureInfo.InvariantCulture, $"Of these, {generated} are in build or dependency folders (bin, obj, node_modules, ...); without them: {total - generated}\n");
        return new DiskCount(text.ToString(), total, generated, truncated);
    }

    /// <summary>The canonical root of a local source folder that the path policy allows, else null (remote mirrors, Git refs, denied paths).</summary>
    private string? LocalRoot(SourceFolder folder)
    {
        if (pathPolicy is null || folder.GitMode is GitMode.RemoteMirror or GitMode.Ref) return null;
        if (string.IsNullOrWhiteSpace(folder.Path) || !Path.IsPathFullyQualified(folder.Path)) return null;
        if (pathPolicy.Check(folder.Path) is not null) return null;
        try
        {
            var full = Path.GetFullPath(folder.Path);
            if (!Directory.Exists(full)) return null;
            return new DirectoryInfo(full).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? full;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ entities

    private async Task<ToolResult> FindEntitiesAsync(IReadOnlyList<ProjectInScope> projects, JsonObject args, CancellationToken cancellationToken)
    {
        var project = ProjectArgument(projects, args, required: false);
        var targets = project is null ? projects.Take(10).ToList() : [project];
        var kindText = String(args, "kind");
        var kinds = string.IsNullOrWhiteSpace(kindText) ? null : EntityKindsFor(kindText)
                    ?? throw new ToolException($"Unknown entity kind '{Shorten(kindText, 40)}'. Examples: class, interface, method, function, property, table, view, column, procedure, endpoint.");
        var name = String(args, "name");
        if (name is { Length: > 100 }) throw new ToolException("The name filter is too long (at most 100 characters).");
        if (kinds is null && string.IsNullOrWhiteSpace(name)) throw new ToolException("Give a kind (for example class or table) and/or a name.");
        var subject = string.Join("/", kinds ?? []) + (string.IsNullOrWhiteSpace(name) ? "" : $" \"{name}\"");
        var text = new StringBuilder();
        var found = 0;
        foreach (var target in targets)
        {
            long count;
            bool exact;
            IReadOnlyList<EntityRecord> items;
            if (string.IsNullOrWhiteSpace(name) && target.Statistics is { } stats)
            {
                count = stats.EntitiesByKind.Where(k => kinds!.Contains(k.Key, StringComparer.Ordinal)).Sum(k => k.Count);
                exact = true;
                items = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = [target.Id], Kinds = kinds, Limit = MaxListed }, cancellationToken);
            }
            else
            {
                items = await reader.FindEntitiesAsync(new EntityQuery
                {
                    ProjectIds = [target.Id], Kinds = kinds, NameContains = string.IsNullOrWhiteSpace(name) ? null : name.Trim(), NameContainsMatchesKeys = false, Limit = 1000,
                }, cancellationToken);
                count = items.Count;
                exact = items.Count < 1000;
            }
            items = items.Where(e => e.ProjectId == target.Id).ToList();
            found += (int)Math.Min(int.MaxValue, count);
            text.Append(target.Name).Append(" (id: ").Append(target.Id).Append("): ").Append(exact ? count.ToString(CultureInfo.InvariantCulture) : "more than 1000")
                .Append(' ').Append(kinds is null ? "entities" : string.Join("/", kinds) + " entities").Append(string.IsNullOrWhiteSpace(name) ? "" : $" whose name contains \"{name.Trim()}\"")
                .Append(" (exact count from the index)").Append('\n');
            foreach (var entity in items.Take(MaxListed))
                text.Append("  - ").Append(entity.Kind).Append(' ').Append(entity.QualifiedName ?? entity.Name).Append(" (").Append(entity.SourceName).Append('/')
                    .Append(entity.DocumentPath).Append(':').Append(entity.StartLine.ToString(CultureInfo.InvariantCulture)).Append(")\n");
            if (count > MaxListed) text.Append(CultureInfo.InvariantCulture, $"  ... {count - Math.Min(count, MaxListed)} more not listed\n");
        }
        if (project is null && projects.Count > targets.Count) text.Append(CultureInfo.InvariantCulture, $"(Only the first {targets.Count} of {projects.Count} projects were searched; name a project to search it.)\n");
        return new ToolResult(ChatTools.FindEntities, text.ToString().TrimEnd())
        {
            ProjectId = project?.Id, ProjectName = project?.Name, Subject = subject.Trim(), ResultCount = found, ProjectIds = targets.Select(t => t.Id).ToList(),
        };
    }

    /// <summary>Entity kinds for a word in any of the UI languages ("classes", "Klassen", "tablas", "كلاسات" → class).</summary>
    public static IReadOnlyList<string>? EntityKindsFor(string word, bool allowIdentifier = true)
    {
        var value = word.Trim().ToLowerInvariant();
        if (value.Length == 0) return null;
        foreach (var (kinds, pattern) in KindWords)
            if (pattern.IsMatch(value)) return kinds;
        // A kind as stored (also kinds of plugins: lowercase identifiers).
        return allowIdentifier && KindIdentifier().IsMatch(value) ? [value] : null;
    }

    private static readonly IReadOnlyList<(string[] Kinds, Regex Pattern)> KindWords =
    [
        ([EntityKinds.Class], KindRegex(@"class(es)?|klassen?|classes?|clases?|classi|classe|sınıf(lar)?|κλάσ(η|εις)|كلاس(ات)?|فئ(ة|ات)|صنف|أصناف")),
        ([EntityKinds.Interface], KindRegex(@"interfaces?|schnittstellen?|interfa(c|z)(e|es|ce|ces)|arayüz(ler)?|διεπαφ(ή|ές)|واجه(ة|ات)")),
        ([EntityKinds.Method, EntityKinds.Constructor], KindRegex(@"methods?|methoden?|méthodes?|métodos?|metodos?|metodi|metodo|metot(lar)?|μέθοδ(ος|οι)|ميثود|طرق|توابع")),
        ([EntityKinds.Function, EntityKinds.SqlFunction], KindRegex(@"functions?|funktion(en)?|fonctions?|funci(ó|o)n(es)?|funzion(e|i)|funç(ão|ões)|fonksiyon(lar)?|συναρτήσ(η|εις)|دال(ة|ات)|دوال")),
        ([EntityKinds.Property], KindRegex(@"propert(y|ies)|eigenschaft(en)?|propriétés?|propiedad(es)?|proprietà|propriedades?|özellik(ler)?")),
        ([EntityKinds.Field], KindRegex(@"fields?|felder|feld|champs?|campos?|campi|alan(lar)?")),
        ([EntityKinds.Enum], KindRegex(@"enums?|enumerations?|aufzählungen?")),
        ([EntityKinds.Struct], KindRegex(@"structs?|structures?|strukturen?")),
        ([EntityKinds.Record], KindRegex(@"records?")),
        ([.. EntityKinds.TypeKinds], KindRegex(@"types?|typen|tipos?|tipi|türler|τύποι|أنواع")),
        ([EntityKinds.Table], KindRegex(@"tables?|tabellen?|tablas?|tabelle|tabella|tabelas?|tablo(lar)?|πίνακ(ας|ες)|جدول|جداول")),
        ([EntityKinds.View], KindRegex(@"views?|sichten|ansichten|vues?|vistas?|viste")),
        ([EntityKinds.Column], KindRegex(@"columns?|spalten?|colonnes?|columnas?|colonne|colunas?|sütun(lar)?|أعمدة|عمود")),
        ([EntityKinds.Procedure], KindRegex(@"(stored[ _-]?)?procedures?|prozeduren?|procédures?|procedimientos?|procedure|prosedür(ler)?|إجراء(ات)?")),
        ([EntityKinds.Trigger], KindRegex(@"triggers?|déclencheurs?|disparadores?")),
        ([EntityKinds.Index], KindRegex(@"index(es)?|indices|indizes|índices?")),
        ([EntityKinds.Endpoint], KindRegex(@"endpoints?|routes?|api[ _-]?endpoints?")),
        ([EntityKinds.Namespace], KindRegex(@"namespaces?")),
        ([EntityKinds.Widget], KindRegex(@"widgets?")),
        ([EntityKinds.Section], KindRegex(@"sections?|abschnitte?|kapitel")),
    ];

    private static Regex KindRegex(string alternatives) =>
        new("^(?:" + alternatives + ")$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    // ------------------------------------------------------------------ files

    private async Task<ToolResult> FindFilesAsync(IReadOnlyList<ProjectInScope> projects, JsonObject args, CancellationToken cancellationToken)
    {
        var pattern = String(args, "pattern")?.Trim();
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > 200) throw new ToolException("Give a file name, part of a name or a glob pattern (for example *.cs or src/**/Order*).");
        var matcher = GlobMatcher(pattern);
        var project = ProjectArgument(projects, args, required: false);
        var targets = project is null ? projects.Take(10).ToList() : [project];
        var text = new StringBuilder();
        var total = 0;
        foreach (var target in targets)
        {
            var matches = new List<string>();
            var count = 0;
            await foreach (var document in DocumentsAsync(target.Id, cancellationToken))
            {
                var full = document.SourceName + "/" + document.Path;
                if (!matcher(document.Path) && !matcher(full)) continue;
                count++;
                if (matches.Count < MaxListed) matches.Add(full);
            }
            total += count;
            if (count == 0 && project is null) continue;
            text.Append(target.Name).Append(" (id: ").Append(target.Id).Append(CultureInfo.InvariantCulture, $"): {count} indexed files match \"{pattern}\"\n");
            foreach (var match in matches) text.Append("  - ").Append(match).Append('\n');
            if (count > matches.Count) text.Append(CultureInfo.InvariantCulture, $"  ... {count - matches.Count} more not listed\n");
        }
        if (total == 0) text.Append(CultureInfo.InvariantCulture, $"No indexed file matches \"{pattern}\" in {(project is null ? "the projects in scope" : project.Name)}.\n");
        return new ToolResult(ChatTools.FindFiles, text.ToString().TrimEnd())
        {
            ProjectId = project?.Id, ProjectName = project?.Name, Subject = pattern, ResultCount = total, ProjectIds = targets.Select(t => t.Id).ToList(),
        };
    }

    /// <summary>A matcher for a file name, part of a name or a glob (<c>*</c>, <c>?</c>, <c>**</c>); patterns without '/' match the file name.</summary>
    internal static Func<string, bool> GlobMatcher(string pattern)
    {
        var value = pattern.Replace('\\', '/').Trim('/');
        var wildcard = value.IndexOfAny(['*', '?']) >= 0;
        if (!wildcard)
            return path => path.Replace('\\', '/').Contains(value, StringComparison.OrdinalIgnoreCase);
        var regex = new StringBuilder("^");
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '*' && i + 1 < value.Length && value[i + 1] == '*')
            {
                regex.Append(".*");
                i++;
                if (i + 1 < value.Length && value[i + 1] == '/') i++;
            }
            else if (c == '*') regex.Append("[^/]*");
            else if (c == '?') regex.Append("[^/]");
            else regex.Append(Regex.Escape(c.ToString()));
        }
        regex.Append('$');
        var compiled = new Regex(regex.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
        var byName = !value.Contains('/');
        return path =>
        {
            var normalized = path.Replace('\\', '/');
            try { return compiled.IsMatch(byName ? normalized[(normalized.LastIndexOf('/') + 1)..] : normalized) || (!byName && compiled.IsMatch(normalized.TrimStart('/'))); }
            catch (RegexMatchTimeoutException) { return false; }
        };
    }

    // ------------------------------------------------------------------ excerpts

    private async Task<ToolResult> ReadFileAsync(IReadOnlyList<ProjectInScope> projects, JsonObject args, bool readDisk, CancellationToken cancellationToken)
    {
        var path = String(args, "path")?.Trim().Replace('\\', '/');
        if (string.IsNullOrWhiteSpace(path) || path.Length > 400) throw new ToolException("Give the path of a file of the project (as listed by find_files).");
        if (path.Contains('\0') || Path.IsPathRooted(path) || path.Split('/').Any(s => s is ".." or "."))
            throw new ToolException("Only relative paths inside the project's source folders can be read.");
        var startLine = Math.Max(1, Int(args, "start_line") ?? 1);
        var project = ProjectArgument(projects, args, required: false);
        var targets = project is null ? projects.ToList() : [project];

        // 1. The indexed content (what the index knows; no disk access).
        foreach (var target in targets)
        {
            var document = await reader.FindDocumentByPathAsync(target.Id, path, includeContent: true, cancellationToken);
            if (document is null)
            {
                // A unique file name or path suffix ("OrderService.cs", "Orders/OrderService.cs").
                var candidates = new List<DocumentRecord>();
                await foreach (var item in DocumentsAsync(target.Id, cancellationToken))
                {
                    var full = item.SourceName + "/" + item.Path;
                    if (full.EndsWith("/" + path, StringComparison.OrdinalIgnoreCase) || string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase))
                    {
                        candidates.Add(item);
                        if (candidates.Count > 5) break;
                    }
                }
                if (candidates.Count > 1)
                    throw new ToolException($"Several files match '{path}' in {target.Name}: {string.Join(", ", candidates.Take(5).Select(c => c.SourceName + "/" + c.Path))}. Give the full path.");
                if (candidates.Count == 1) document = await reader.GetDocumentAsync(candidates[0].Id, includeContent: true, cancellationToken);
            }
            if (document is { Content: "", SizeBytes: > 0, LineCount: > 0 } && document.ProjectId == target.Id)
            {
                // A streamed large file keeps its text in its chunks: only the requested lines are read from them.
                if (startLine > document.LineCount) throw new ToolException($"The file {document.SourceName}/{document.Path} has only {document.LineCount} lines.");
                var window = await ChunkLinesAsync(document.Id, startLine, MaxExcerptLines, cancellationToken);
                return Excerpt(target, document.SourceName + "/" + document.Path, window, startLine, document.LineCount, startLine, Int(args, "end_line"), "the index");
            }
            if (document is { Content: { } content } && document.ProjectId == target.Id)
                return Excerpt(target, document.SourceName + "/" + document.Path, content, startLine, Int(args, "end_line"), "the index");
        }

        // 2. A file of a local source folder that is not indexed (read-only, policy enforced).
        if (readDisk)
        {
            var settings = settingsStore is null ? new SystemSettings() : await settingsStore.GetAsync(cancellationToken);
            foreach (var target in targets)
            {
                foreach (var folder in target.Folders.Where(f => f.Enabled))
                {
                    var relative = path.StartsWith(folder.Name + "/", StringComparison.OrdinalIgnoreCase) ? path[(folder.Name.Length + 1)..] : path;
                    var file = DiskFile(folder, relative, settings);
                    if (file is null) continue;
                    var content = ReadText(file);
                    return Excerpt(target, folder.Name + "/" + relative, content, startLine, Int(args, "end_line"), "the source folder on disk (not indexed)");
                }
            }
        }
        throw new ToolException($"No file '{path}' was found in {(project is null ? "the projects in scope" : project.Name)}.");
    }

    private static ToolResult Excerpt(ProjectInScope project, string path, string content, int startLine, int? endLine, string origin)
    {
        var lines = content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if (startLine > lines.Length) throw new ToolException($"The file {path} has only {lines.Length} lines.");
        return Excerpt(project, path, lines, 1, lines.Length, startLine, endLine, origin);
    }

    /// <summary>The lines of a streamed large file from <paramref name="first"/> on (at most <paramref name="count"/>), rebuilt from its chunks.</summary>
    private async Task<IReadOnlyList<string>> ChunkLinesAsync(long documentId, int first, int count, CancellationToken cancellationToken)
    {
        var lines = new List<string>(count);
        var current = new StringBuilder();
        var line = 0;
        long after = 0;
        while (lines.Count < count)
        {
            var chunks = await reader.GetDocumentChunkPageAsync(documentId, first, after, 100, cancellationToken);
            if (chunks.Count == 0) break;
            foreach (var chunk in chunks)
            {
                if (line == 0) line = chunk.StartLine;
                foreach (var c in chunk.Text)
                {
                    if (c == '\n')
                    {
                        if (line >= first) lines.Add(current.ToString());
                        current.Clear();
                        line++;
                        if (lines.Count >= count) return lines;
                    }
                    else if (c != '\r' && line >= first && current.Length <= MaxExcerptChars) current.Append(c);
                }
                after = chunk.Id;
            }
        }
        if (current.Length > 0 && lines.Count < count) lines.Add(current.ToString());
        return lines;
    }

    /// <param name="lines">Lines of the file from line <paramref name="firstLine"/> on.</param>
    /// <param name="totalLines">The file's number of lines.</param>
    private static ToolResult Excerpt(ProjectInScope project, string path, IReadOnlyList<string> lines, int firstLine, int totalLines, int startLine, int? endLine, string origin)
    {
        var last = Math.Min(firstLine + lines.Count - 1, Math.Min(endLine is { } e && e >= startLine ? e : startLine + MaxExcerptLines - 1, startLine + MaxExcerptLines - 1));
        var text = new StringBuilder();
        var chars = 0;
        var shownTo = startLine - 1;
        for (var i = startLine; i <= last; i++)
        {
            var line = lines[i - firstLine];
            if (chars + line.Length > MaxExcerptChars) break;
            text.Append(i.ToString(CultureInfo.InvariantCulture)).Append(": ").Append(line).Append('\n');
            chars += line.Length + 8;
            shownTo = i;
        }
        var body = SecretRedactor.Redact(text.ToString(), out _);
        var header = $"File {path} of {project.Name} (id: {project.Id}), lines {startLine}-{shownTo} of {totalLines}, from {origin}:\n";
        var footer = shownTo < totalLines ? $"\n(The file continues; read more with start_line {shownTo + 1}.)" : "";
        return new ToolResult(ChatTools.ReadFile, header + body.TrimEnd() + footer)
        {
            ProjectId = project.Id, ProjectName = project.Name, Subject = path, ResultCount = 1, ProjectIds = [project.Id],
        };
    }

    /// <summary>
    /// A regular, small, non-secret text file inside a local source folder (canonical paths compared; links resolved) that the folder's
    /// indexing settings include (<see cref="FileFilter"/> with <paramref name="settings"/>) and <c>.gitignore</c> does not ignore (when the
    /// folder respects it), else null; refused files throw a <see cref="ToolException"/> with the reason.
    /// </summary>
    internal FileInfo? DiskFile(SourceFolder folder, string relative, SystemSettings settings)
    {
        var root = LocalRoot(folder);
        if (root is null) return null;
        // Alternate data streams ("file.md:stream") and 8.3 short names ("KUBE~1") would bypass the name-based checks below.
        if (relative.Contains(':', StringComparison.Ordinal)) throw new ToolException("Only plain relative paths inside the project's source folders can be read.");
        if (OperatingSystem.IsWindows() && relative.Split('/').Any(s => ShortNamePattern().IsMatch(s)))
            throw new ToolException("Give the full file and folder names (short 8.3 names are not accepted).");
        try
        {
            var candidate = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!IsUnder(candidate, root)) throw new ToolException("Only files inside the project's source folders can be read.");
            var info = new FileInfo(candidate);
            if (!info.Exists) return null;
            var target = info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? info.FullName;
            if (!IsUnder(target, root)) throw new ToolException("Only files inside the project's source folders can be read.");
            // Every directory on the way must be inside the folder too (junctions).
            for (var directory = info.Directory; directory is not null && !string.Equals(directory.FullName.TrimEnd(Path.DirectorySeparatorChar), root.TrimEnd(Path.DirectorySeparatorChar), PathComparison);
                 directory = directory.Parent)
            {
                if (directory.LinkTarget is not null) throw new ToolException("Only files inside the project's source folders can be read (links are not followed).");
                if (string.Equals(directory.Name, ".git", StringComparison.OrdinalIgnoreCase)) throw new ToolException("Files of the .git folder cannot be read.");
            }
            var relativeToRoot = Path.GetRelativePath(root, info.FullName).Replace('\\', '/');
            if (SecretFileName.IsMatch(info.Name) || SensitiveFiles.IsSensitive(relativeToRoot))
                throw new ToolException($"The file {info.Name} looks like a secret (key, certificate, credential or environment file) and is never read.");
            if (pathPolicy?.Check(info.DirectoryName ?? root) is not null) throw new ToolException("The file is outside the allowed source roots of this server.");
            if (!FileFilter.Create(folder, settings).IsIncluded(relativeToRoot))
                throw new ToolException("The file is excluded from indexing by the settings of its source folder (file types or exclusion patterns) and is not read.");
            if (folder.RespectGitIgnore && IsGitIgnored(root, relativeToRoot))
                throw new ToolException("The file is ignored by .gitignore and is not read.");
            if (info.Length > MaxDiskFileBytes) throw new ToolException($"The file is too large to read ({Bytes(info.Length)}; at most {Bytes(MaxDiskFileBytes)}).");
            return info;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>
    /// True when the <c>.gitignore</c> files from the folder root down to the file's directory (and <c>.git/info/exclude</c>) ignore the file
    /// or one of its parent directories: the same matcher and base directories as the file-system connector.
    /// </summary>
    internal static bool IsGitIgnored(string root, string relativePath)
    {
        var ignore = new IgnoreMatcher(ignoreCase: OperatingSystem.IsWindows());
        try
        {
            var exclude = Path.Combine(root, ".git", "info", "exclude");
            if (File.Exists(exclude)) ignore.Add(File.ReadAllLines(exclude));
            var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var directory = root;
            var relativeDirectory = "";
            for (var i = 0; i < segments.Length; i++)
            {
                var gitignore = Path.Combine(directory, ".gitignore");
                if (File.Exists(gitignore)) ignore.Add(File.ReadAllLines(gitignore), relativeDirectory);
                if (i == segments.Length - 1) break;
                directory = Path.Combine(directory, segments[i]);
                relativeDirectory = relativeDirectory.Length == 0 ? segments[i] : relativeDirectory + "/" + segments[i];
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An ignore file that cannot be read: refuse rather than guess.
            return true;
        }
        return ignore.IsIgnored(relativePath);
    }

    private static string ReadText(FileInfo file)
    {
        var bytes = File.ReadAllBytes(file.FullName);
        if (bytes.AsSpan(0, Math.Min(bytes.Length, 8192)).IndexOf((byte)0) >= 0) throw new ToolException($"The file {file.Name} is a binary file and cannot be shown.");
        return new UTF8Encoding(false, false).GetString(bytes);
    }

    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static bool IsUnder(string path, string root)
    {
        var normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return path.StartsWith(normalizedRoot, PathComparison);
    }

    // ------------------------------------------------------------------ helpers

    private static string? String(JsonObject args, string name) =>
        args.TryGetPropertyValue(name, out var node) && node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static int? Int(JsonObject args, string name)
    {
        if (!args.TryGetPropertyValue(name, out var node) || node is not JsonValue value) return null;
        if (value.TryGetValue<int>(out var number)) return number;
        if (value.TryGetValue<double>(out var real) && real is >= int.MinValue and <= int.MaxValue) return (int)real;
        return value.TryGetValue<string>(out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    }

    private static List<(string Key, long Count)> Ordered(Dictionary<string, long> counts) =>
        counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal).Select(c => (c.Key, c.Value)).ToList();

    private static string Join(IReadOnlyList<(string Key, long Count)> counts, int max) =>
        string.Join(", ", counts.Take(max).Select(c => $"{c.Key} {c.Count.ToString(CultureInfo.InvariantCulture)}"))
        + (counts.Count > max ? $", {counts.Count - max} more types with {counts.Skip(max).Sum(c => c.Count).ToString(CultureInfo.InvariantCulture)} files" : "");

    private static string Date(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

    private static string Bytes(long bytes) => bytes switch
    {
        >= 1024L * 1024 * 1024 => (bytes / 1024.0 / 1024 / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GB",
        >= 1024L * 1024 => (bytes / 1024.0 / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " MB",
        >= 1024 => (bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB",
        _ => bytes.ToString(CultureInfo.InvariantCulture) + " bytes",
    };

    private static string OneLine(string text) => string.Join(' ', text.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)].TrimEnd() + "…";

    private static IReadOnlyList<ChatToolDefinition> BuildDefinitions()
    {
        static ChatToolDefinition Define(string name, string description, JsonObject properties, params string[] required)
        {
            var json = new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = name, ["description"] = description,
                    ["parameters"] = new JsonObject { ["type"] = "object", ["properties"] = properties, ["required"] = new JsonArray(required.Select(r => (JsonNode)r).ToArray()) },
                },
            };
            return new ChatToolDefinition(name, json.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }
        static JsonObject Prop(string type, string description) => new() { ["type"] = type, ["description"] = description };
        const string ProjectHint = "Project id or name (one of the projects in scope); omit to use all projects in scope.";
        return
        [
            Define(ChatTools.ListProjects, "List the user's projects in this conversation's scope with descriptions and index statistics.", new JsonObject()),
            Define(ChatTools.ProjectStatistics, "Exact statistics of one project: indexed files by type, entities by kind (classes, methods, tables, ...), relations, last index, source folders and the files of all types on disk.",
                new JsonObject { ["project"] = Prop("string", "Project id or name.") }, "project"),
            Define(ChatTools.FindEntities, "Count and list code or database entities by kind and/or name (for example kind=class, name=Order).",
                new JsonObject { ["project"] = Prop("string", ProjectHint), ["kind"] = Prop("string", "class, interface, method, function, property, enum, table, view, column, procedure, endpoint, ..."), ["name"] = Prop("string", "Part of the name.") }),
            Define(ChatTools.FindFiles, "Find indexed files by name, part of a name or glob pattern (for example *.cs or src/**/Order*).",
                new JsonObject { ["project"] = Prop("string", ProjectHint), ["pattern"] = Prop("string", "File name, part of it or glob.") }, "pattern"),
            Define(ChatTools.ReadFile, "Read lines of a file of a project (read-only, at most 200 lines).",
                new JsonObject { ["project"] = Prop("string", ProjectHint), ["path"] = Prop("string", "Path as listed by find_files."), ["start_line"] = Prop("integer", "First line (default 1)."), ["end_line"] = Prop("integer", "Last line.") }, "path"),
            StructureDefinition(),
        ];
    }

    [GeneratedRegex(@"^(?:\.env(?:\..*)?|.*\.(?:pem|key|pfx|p12|jks|keystore|kdbx|ppk|asc|gpg|crt|cer|der)|id_(?:rsa|dsa|ecdsa|ed25519)(?:\.pub)?|\.npmrc|\.pypirc|\.netrc|_netrc|\.git-credentials|credentials(?:\.json)?|secrets?\.(?:json|ya?ml|xml)|.*\.secrets?\.(?:json|ya?ml))$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretFileNamePattern();

    /// <summary>A child of a <c>packages</c> folder named <c>&lt;Id&gt;.&lt;Version&gt;</c> (the default exclusion <c>**/packages/*.[0-9]*.[0-9]*/</c>).</summary>
    internal static bool IsNuGetPackageFolder(string parent, string name) =>
        string.Equals(Path.GetFileName(parent), "packages", StringComparison.OrdinalIgnoreCase) && NuGetPackageFolderPattern().IsMatch(name);

    [GeneratedRegex(@"\.[0-9].*\.[0-9]", RegexOptions.CultureInvariant)]
    private static partial Regex NuGetPackageFolderPattern();

    [GeneratedRegex(@"^[a-z][a-z0-9_]{1,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex KindIdentifier();

    /// <summary>A Windows 8.3 short name such as <c>KUBE~1</c> or <c>LOCALS~1.JSO</c>.</summary>
    [GeneratedRegex(@"^[^.~]{1,6}~[0-9]+(?:\.[^.]{0,3})?$", RegexOptions.CultureInvariant)]
    private static partial Regex ShortNamePattern();
}

/// <summary>A tool call that cannot be answered (bad arguments, not in scope, outside the folders); the message goes to the model.</summary>
public sealed class ToolException(string message) : Exception(message);
