// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Knowledge.Explorer;

public sealed partial class GraphExplorerService
{
    private const int AutoOpenBudget = 40;

    /// <summary>A directory (or source folder) of the indexed file tree.</summary>
    private sealed class TreeDir(string id, string name, string source, string path, TreeDir? parent)
    {
        public string Id { get; } = id;
        public string Name { get; } = name;
        public string Source { get; } = source;
        public string Path { get; } = path;
        public TreeDir? Parent { get; } = parent;
        public SortedDictionary<string, TreeDir> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<DocumentRecord> Files { get; } = [];
        public int FileCount { get; set; }
        public Dictionary<string, int> Kinds { get; } = new(StringComparer.Ordinal);
        public bool Open { get; set; }
        public bool IsSource => Parent is null;

        public IEnumerable<TreeDir> Ancestors()
        {
            for (var current = Parent; current is not null; current = current.Parent) yield return current;
        }
    }

    /// <summary>A file-level dependency: the file whose content contains the reference and what it points to.</summary>
    private sealed record FileDependency(long SourceDocument, RelationRecord Relation, Certainty Certainty, string TargetProject,
        long? TargetDocument, string? DatabaseKey, string? DatabaseKind, string? DatabaseName, EntityLocation? DatabaseLocation);

    /// <summary>
    /// File graph of one project: source folders and directories (groups) with their files, and the dependencies between
    /// files derived from the relations of the entities they define (imports, references, calls, inheritance, mappings,
    /// documentation links), plus database objects they read or write. Directories open lazily; edges of collapsed
    /// directories are summarized on the directory. A focused file shows its outgoing and incoming dependencies.
    /// </summary>
    private async Task<ExplorerGraph> BuildFileGraphAsync(ExplorerContext context, CancellationToken cancellationToken)
    {
        var request = context.Request;
        if (context.ProjectIds.Count != 1) throw new ArgumentException(ServiceMessages.ExplorerProjectRequired);
        var project = context.ProjectIds[0];
        var builder = new ExplorerGraphBuilder(ExplorerViews.Files, context.MaxNodes, context.MaxEdges);

        var listed = await reader.ListDocumentsAsync(new DocumentListQuery { ProjectIds = [project], Limit = ExplorerLimits.MaxFilesScanned + 1 }, cancellationToken);
        if (listed.Count > ExplorerLimits.MaxFilesScanned)
        {
            builder.ScanLimitReached = true;
            builder.Notes.Add($"The project has more than {ExplorerLimits.MaxFilesScanned} indexed files; only the first {ExplorerLimits.MaxFilesScanned} (by path) are shown.");
            listed = listed.Take(ExplorerLimits.MaxFilesScanned).ToList();
        }
        var documents = listed.Where(d => PassesEvidence(d, context.Evidence)).ToList();
        var byId = documents.ToDictionary(d => d.Id);
        var (sources, fileDirs) = BuildTree(project, documents);
        var folders = await projectsDb.Projects.AsNoTracking().Where(p => p.Id == project).SelectMany(p => p.Folders).ToListAsync(cancellationToken);

        // Root of the view: a directory path ("source/dir" or, with one source folder, "dir").
        TreeDir? root = null;
        if (!string.IsNullOrWhiteSpace(request.Path))
        {
            root = FindDirectory(sources, request.Path) ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ExplorerFileNotFound, request.Path.Trim()));
            root.Open = true;
        }
        var region = root is null ? documents : documents.Where(d => IsInside(fileDirs[d.Id], root)).ToList();

        // Explicitly expanded directories, focus files and files whose dependencies were expanded.
        var focusDocs = new List<DocumentRecord>();
        if (!string.IsNullOrWhiteSpace(request.Focus))
            focusDocs.Add(FindDocument(documents, project, request.Focus) ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ExplorerFileNotFound, request.Focus.Trim())));
        var dirsById = sources.Values.SelectMany(Flatten).ToDictionary(d => d.Id, StringComparer.Ordinal);
        foreach (var item in request.Expand ?? [])
        {
            var id = item.Trim();
            if (dirsById.TryGetValue(id, out var dir)) dir.Open = true;
            else if (id.StartsWith("f:", StringComparison.Ordinal) && FindDocument(documents, project, id) is { } doc && !focusDocs.Contains(doc)) focusDocs.Add(doc);
        }
        var focusIds = focusDocs.Select(d => d.Id).ToHashSet();

        // Dependencies of the focus files (both directions): their neighbours are shown as files ("pinned").
        var pinned = new HashSet<long>(focusIds);
        var dependencies = new List<FileDependency>();
        if (focusDocs.Count > 0)
        {
            if (context.Direction is RelationDirection.Outgoing or RelationDirection.Both)
                dependencies.AddRange(await FileDependenciesAsync(context, builder, project, focusDocs, cancellationToken));
            if (context.Direction is RelationDirection.Incoming or RelationDirection.Both)
                dependencies.AddRange(await IncomingFileDependenciesAsync(context, builder, project, focusDocs, byId, cancellationToken));
            foreach (var dependency in dependencies
                         .OrderBy(d => (int)d.Certainty).ThenBy(d => d.SourceDocument).ThenBy(d => d.TargetDocument ?? 0))
            {
                if (pinned.Count >= context.MaxNodes / 2) break;
                if (dependency.TargetDocument is { } target && byId.ContainsKey(target) && focusIds.Contains(dependency.SourceDocument)) pinned.Add(target);
                if (byId.ContainsKey(dependency.SourceDocument) && dependency.TargetDocument is { } t && focusIds.Contains(t)) pinned.Add(dependency.SourceDocument);
            }
        }

        // Open small directories automatically (breadth first) so the first view is informative but bounded.
        var topLevel = root is null ? sources.Values.ToList() : [root];
        if (focusDocs.Count == 0) AutoOpen(topLevel, root is null && sources.Count == 1);
        var partial = new HashSet<string>(StringComparer.Ordinal);
        foreach (var docId in pinned)
            if (fileDirs.TryGetValue(docId, out var dir))
                foreach (var d in new[] { dir }.Concat(dir.Ancestors())) partial.Add(d.Id);
        if (root is not null) foreach (var a in root.Ancestors()) partial.Add(a.Id);

        // Which tree nodes are displayed: children of open directories, the path to pinned files, the root's ancestors.
        var displayed = new HashSet<string>(StringComparer.Ordinal);
        bool Visible(TreeDir d) => d.Parent is null
            ? root is null || partial.Contains(d.Id) || d == root
            : displayed.Contains(d.Parent.Id) && (d.Parent.Open || partial.Contains(d.Id) || d == root);
        foreach (var dir in sources.Values.SelectMany(Flatten))
            if (Visible(dir)) displayed.Add(dir.Id);
        bool FileVisible(DocumentRecord doc)
        {
            var dir = fileDirs[doc.Id];
            if (!displayed.Contains(dir.Id)) return false;
            if (!pinned.Contains(doc.Id) && !dir.Open) return false;
            if (context.NodeKinds is { } kinds && !kinds.Contains(doc.Kind) && !focusIds.Contains(doc.Id)) return false;
            return true;
        }

        // Dependencies of the region (or of the visible files when the region is too large for one request).
        var analyzed = region.Count <= ExplorerLimits.MaxFilesAnalyzed
            ? region
            : documents.Where(d => FileVisible(d) || focusIds.Contains(d.Id)).Take(ExplorerLimits.MaxFilesAnalyzed).ToList();
        if (region.Count > ExplorerLimits.MaxFilesAnalyzed)
        {
            builder.ScanLimitReached = true;
            builder.Notes.Add($"The folder contains {region.Count} files; dependencies are computed for the {analyzed.Count} visible ones. Open a directory or focus a file to see more.");
        }
        var remaining = analyzed.Where(d => !focusIds.Contains(d.Id)).ToList();
        if (remaining.Count > 0) dependencies.AddRange(await FileDependenciesAsync(context, builder, project, remaining, cancellationToken));
        if (context.NodeKinds is { } nodeKinds) builder.FilteredNodes += documents.Count(d => !nodeKinds.Contains(d.Kind) && FileVisibleIgnoringKind(d));

        bool FileVisibleIgnoringKind(DocumentRecord doc)
        {
            var dir = fileDirs[doc.Id];
            return displayed.Contains(dir.Id) && (pinned.Contains(doc.Id) || dir.Open) && !focusIds.Contains(doc.Id);
        }

        // The node that represents a file: the file itself, or its deepest displayed directory. Targets in a part of the
        // tree that is not displayed get a collapsed context directory below their deepest displayed (partial) ancestor.
        string? Representative(long docId)
        {
            if (!byId.TryGetValue(docId, out var doc)) return null;
            if (context.NodeKinds is { } kinds && !kinds.Contains(doc.Kind) && !focusIds.Contains(docId)) return null;
            if (FileVisible(doc)) return FileId(project, doc);
            var chain = new[] { fileDirs[docId] }.Concat(fileDirs[docId].Ancestors()).Reverse().ToList();
            for (var i = 0; i < chain.Count; i++)
            {
                if (displayed.Contains(chain[i].Id)) continue;
                // Below a collapsed directory, the directory itself represents its contents.
                if (i > 0 && !chain[i - 1].Open && !partial.Contains(chain[i - 1].Id)) return chain[i - 1].Id;
                displayed.Add(chain[i].Id);
                return chain[i].Id;
            }
            return chain[^1].Id;
        }

        // Edges: file → file (or directory), file → database object, file → other project.
        var cross = new HashSet<string>(StringComparer.Ordinal);
        var databaseNodes = new Dictionary<string, FileDependency>(StringComparer.Ordinal);
        var edges = new List<(string Source, string Target, FileDependency Dependency)>();
        foreach (var dependency in dependencies)
        {
            var source = dependency.SourceDocument == -1 ? ProjectNodeId(dependency.Relation.ProjectId) : Representative(dependency.SourceDocument);
            if (source is null) continue;
            string? target;
            if (dependency.DatabaseKey is not null)
            {
                target = EntityId(dependency.TargetProject, dependency.DatabaseKey);
                databaseNodes.TryAdd(target, dependency);
            }
            else if (!string.Equals(dependency.TargetProject, project, StringComparison.Ordinal))
            {
                target = ProjectNodeId(dependency.TargetProject);
                cross.Add(dependency.TargetProject);
            }
            else
            {
                target = dependency.TargetDocument is { } t ? Representative(t) : null;
            }
            if (source.StartsWith("p:", StringComparison.Ordinal)) cross.Add(dependency.Relation.ProjectId);
            if (target is null || source == target) continue;
            edges.Add((source, target, dependency));
        }

        // Nodes: source folders and directories (groups), files, database objects, other projects.
        var folderInfo = folders.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var dir in sources.Values.SelectMany(Flatten))
        {
            if (!displayed.Contains(dir.Id)) continue;
            builder.TryAdd(DirectoryNode(project, dir, folderInfo.GetValueOrDefault(dir.Source), partial.Contains(dir.Id)));
        }
        foreach (var doc in documents.Where(FileVisible).OrderBy(d => focusIds.Contains(d.Id) ? 0 : pinned.Contains(d.Id) ? 1 : 2)
                     .ThenBy(d => d.SourceName, StringComparer.Ordinal).ThenBy(d => d.Path, StringComparer.Ordinal))
        {
            builder.TryAdd(FileNode(project, doc, fileDirs[doc.Id], focusIds.Contains(doc.Id), pinned.Contains(doc.Id) && !focusIds.Contains(doc.Id)));
        }
        if (databaseNodes.Count > 0)
        {
            builder.TryAdd(new ExplorerNode
            {
                Id = "g:" + project + "/database", Kind = "database", Category = ExplorerCategories.Module, Label = "Database objects", ProjectId = project, IsGroup = true,
                MemberCount = databaseNodes.Count, Role = ExplorerRoles.Database,
            });
            foreach (var (id, dependency) in databaseNodes.OrderBy(d => d.Value.DatabaseName, StringComparer.OrdinalIgnoreCase))
            {
                builder.TryAdd(new ExplorerNode
                {
                    Id = id, Kind = dependency.DatabaseKind ?? EntityKinds.Table, Category = ExplorerCategories.Entity, Label = dependency.DatabaseName ?? LabelOfKey(dependency.DatabaseKey!),
                    Key = dependency.DatabaseKey, ProjectId = dependency.TargetProject, Location = dependency.DatabaseLocation, Role = ExplorerRoles.Database,
                    Parent = "g:" + project + "/database", Certainty = dependency.DatabaseLocation?.Certainty,
                });
            }
        }
        foreach (var other in cross.Where(c => c != project).Order(StringComparer.Ordinal))
        {
            builder.TryAdd(new ExplorerNode
            {
                Id = ProjectNodeId(other), Kind = "project", Category = ExplorerCategories.Project, Label = context.ProjectName(other), ProjectId = other,
                IsGroup = true, Collapsed = true, Key = EntityKey.Application(other),
            });
        }
        foreach (var (source, target, dependency) in edges)
        {
            var aggregated = !(dependency.Relation.FromKey.StartsWith("document:", StringComparison.Ordinal) && dependency.Relation.TargetKey.StartsWith("document:", StringComparison.Ordinal));
            builder.AddRelation(source, target, dependency.Relation, dependency.Certainty, aggregated || source.StartsWith("d:", StringComparison.Ordinal) || target.StartsWith("d:", StringComparison.Ordinal));
        }
        if (focusDocs.Count > 0) builder.FocusId = FileId(project, focusDocs[0]);
        context.Projects = await DescribeProjectsAsync(context, [project], cancellationToken);
        return builder.Build(context);
    }

    // ------------------------------------------------------------------ dependencies

    /// <summary>Outgoing dependencies of files: relations of the file's entities whose evidence is in the file.</summary>
    private async Task<List<FileDependency>> FileDependenciesAsync(ExplorerContext context, ExplorerGraphBuilder builder, string project,
        IReadOnlyList<DocumentRecord> files, CancellationToken cancellationToken)
    {
        var docIds = files.Select(d => d.Id).ToHashSet();
        var keys = await FileKeysAsync(context, builder, project, files, cancellationToken);
        var kinds = context.RelationKinds is { } k ? k.ToList() : null;
        var rows = await RelationsBatchedAsync(context, [project], keys, RelationDirection.Outgoing, kinds, Certainty.Unknown, ExplorerLimits.MaxRelationsScanned, builder, cancellationToken);
        var candidates = new List<(RelationRecord Relation, Certainty Certainty, string TargetProject)>();
        foreach (var relation in rows)
        {
            if (relation.Kind == RelationKinds.Contains || !docIds.Contains(relation.DocumentId)) continue;
            if (IsUnresolved(relation))
            {
                if (relation.Resolution != "external") builder.UnresolvedReferences++;
                continue;
            }
            var certainty = EffectiveCertainty(relation);
            if (certainty > context.MaxCertainty)
            {
                if (certainty == Certainty.Inferred) builder.ExcludedInferred++;
                continue;
            }
            var targetProject = relation.ResolvedProjectId ?? relation.ProjectId;
            if (!context.Scope.CanRead(targetProject)) continue;
            candidates.Add((relation, certainty, targetProject));
        }

        // Where the targets are defined (primary definition, in the target's own project database).
        var definitions = new Dictionary<(string Project, string Key), EntitySummary>();
        foreach (var group in candidates.GroupBy(c => c.TargetProject, StringComparer.Ordinal))
        {
            var summaries = await ForProjectAsync(context, group.Key, () => SummariesAsync([group.Key], group.Select(c => c.Relation.TargetKey), null, cancellationToken), cancellationToken) ?? [];
            foreach (var (key, summary) in summaries) definitions[(group.Key, key)] = summary;
        }
        var result = new List<FileDependency>();
        foreach (var (relation, certainty, targetProject) in candidates)
        {
            if (!definitions.TryGetValue((targetProject, relation.TargetKey), out var target))
            {
                builder.UnresolvedReferences++;
                continue;
            }
            // References to what the file defines itself are internal (a schema's foreign keys between its own tables).
            if (target.PrimaryLocation.DocumentId == relation.DocumentId && targetProject == relation.ProjectId) continue;
            // Database usage: tables, views, procedures, functions and triggers are shown as database objects; their parts
            // (columns, keys, indexes) and all other entities are represented by the file that defines them.
            if (EntityKinds.DatabaseKinds.Contains(target.Kind) && target.Kind is not (EntityKinds.Column or EntityKinds.Index or EntityKinds.PrimaryKey or EntityKinds.ForeignKey))
                result.Add(new FileDependency(relation.DocumentId, relation, certainty, targetProject, null, target.Key, target.Kind, target.Name, target.PrimaryLocation));
            else
                result.Add(new FileDependency(relation.DocumentId, relation, certainty, targetProject, target.PrimaryLocation.DocumentId, null, null, null, null));
        }
        return result;
    }

    /// <summary>Incoming dependencies of focus files: relations of other files (and of linked projects) that point at their entities.</summary>
    private async Task<List<FileDependency>> IncomingFileDependenciesAsync(ExplorerContext context, ExplorerGraphBuilder builder, string project,
        IReadOnlyList<DocumentRecord> files, IReadOnlyDictionary<long, DocumentRecord> byId, CancellationToken cancellationToken)
    {
        var result = new List<FileDependency>();
        var others = (await projectScope.ResolveAsync(context.Scope, null, false, cancellationToken)).Where(p => p != project).ToList();
        foreach (var file in files)
        {
            var keys = (await FileKeysAsync(context, builder, project, [file], cancellationToken)).ToHashSet(StringComparer.Ordinal);
            var kinds = context.RelationKinds is { } k ? k.ToList() : null;
            var rows = await RelationsBatchedAsync(context, [project], keys, RelationDirection.Incoming, kinds, Certainty.Unknown, ExplorerLimits.MaxRelationsScanned, builder, cancellationToken);
            foreach (var relation in rows)
            {
                if (relation.Kind == RelationKinds.Contains || relation.DocumentId == file.Id || !keys.Contains(relation.TargetKey)) continue;
                if ((relation.ResolvedProjectId ?? relation.ProjectId) != project) continue;
                var certainty = EffectiveCertainty(relation);
                if (certainty > context.MaxCertainty)
                {
                    if (certainty == Certainty.Inferred) builder.ExcludedInferred++;
                    continue;
                }
                if (!byId.ContainsKey(relation.DocumentId)) continue;
                result.Add(new FileDependency(relation.DocumentId, relation, certainty, project, file.Id, null, null, null, null));
            }
            // Relations of other readable projects resolved into this file's entities (through their project links).
            if (others.Count == 0) continue;
            var crossRows = await reader.GetCrossProjectRelationsAsync(new CrossProjectRelationQuery
            {
                ProjectIds = others, TargetProjectIds = [project], Kinds = kinds, MaxCertainty = Certainty.Unknown, Evidence = context.Evidence,
                Limit = ExplorerLimits.MaxRelationsScanned, Failures = context.Failures,
            }, cancellationToken);
            foreach (var relation in Graph.RelationVisibility.Redact(crossRows, context.Scope).Where(r => keys.Contains(r.TargetKey)))
            {
                var certainty = EffectiveCertainty(relation);
                if (certainty > context.MaxCertainty) continue;
                // Source -1: the relation lives in another project (represented by that project's node).
                result.Add(new FileDependency(-1, relation, certainty, project, file.Id, null, null, null, null));
            }
        }
        return result;
    }

    /// <summary>Keys of the entities a set of files defines: the document entities and their (nested) members.</summary>
    private async Task<List<string>> FileKeysAsync(ExplorerContext context, ExplorerGraphBuilder builder, string project, IReadOnlyList<DocumentRecord> files,
        CancellationToken cancellationToken)
    {
        var docIds = files.Select(d => d.Id).ToHashSet();
        var keys = new HashSet<string>(files.Select(d => d.DocumentKey), StringComparer.Ordinal);
        var frontier = keys.ToList();
        for (var level = 0; level < 3 && frontier.Count > 0; level++)
        {
            var rows = await RelationsBatchedAsync(context, [project], frontier, RelationDirection.Outgoing, [RelationKinds.Contains], Certainty.Unknown,
                ExplorerLimits.MaxKeysScanned, builder, cancellationToken);
            frontier = [];
            foreach (var relation in rows)
            {
                if (!docIds.Contains(relation.DocumentId)) continue;
                if (keys.Count >= ExplorerLimits.MaxKeysScanned)
                {
                    builder.ScanLimitReached = true;
                    break;
                }
                // Sections carry their own relations (documentation links) but are not traversed further.
                if (keys.Add(relation.TargetKey) && EntityKey.KindPrefix(relation.TargetKey) != "section") frontier.Add(relation.TargetKey);
            }
        }
        return keys.ToList();
    }

    // ------------------------------------------------------------------ tree

    private static (SortedDictionary<string, TreeDir> Sources, Dictionary<long, TreeDir> FileDirs) BuildTree(string project, IReadOnlyList<DocumentRecord> documents)
    {
        var sources = new SortedDictionary<string, TreeDir>(StringComparer.OrdinalIgnoreCase);
        var fileDirs = new Dictionary<long, TreeDir>();
        foreach (var doc in documents)
        {
            if (!sources.TryGetValue(doc.SourceName, out var current))
                sources[doc.SourceName] = current = new TreeDir($"s:{project}/{doc.SourceName}", doc.SourceName, doc.SourceName, "", null);
            var segments = doc.Path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            var path = "";
            for (var i = 0; i < segments.Length - 1; i++)
            {
                path = path.Length == 0 ? segments[i] : path + "/" + segments[i];
                if (!current.Children.TryGetValue(segments[i], out var child))
                    current.Children[segments[i]] = child = new TreeDir($"d:{project}/{doc.SourceName}/{path}", segments[i], doc.SourceName, path, current);
                current = child;
            }
            current.Files.Add(doc);
            fileDirs[doc.Id] = current;
            for (var dir = current; dir is not null; dir = dir.Parent)
            {
                dir.FileCount++;
                dir.Kinds[doc.Kind] = dir.Kinds.GetValueOrDefault(doc.Kind) + 1;
            }
        }
        return (sources, fileDirs);
    }

    private static IEnumerable<TreeDir> Flatten(TreeDir dir)
    {
        yield return dir;
        foreach (var child in dir.Children.Values)
            foreach (var d in Flatten(child)) yield return d;
    }

    private static bool IsInside(TreeDir dir, TreeDir root)
    {
        for (var current = dir; current is not null; current = current.Parent)
            if (current == root) return true;
        return false;
    }

    /// <summary>Opens directories breadth first while the number of shown children stays within <see cref="AutoOpenBudget"/>.</summary>
    private static void AutoOpen(IReadOnlyList<TreeDir> topLevel, bool openFirst)
    {
        var shown = topLevel.Count;
        var queue = new Queue<TreeDir>(topLevel);
        if (openFirst && topLevel.Count == 1) topLevel[0].Open = true;
        while (queue.Count > 0)
        {
            var dir = queue.Dequeue();
            var children = dir.Children.Count + dir.Files.Count;
            if (!dir.Open)
            {
                if (shown + children > AutoOpenBudget) continue;
                dir.Open = true;
            }
            shown += children;
            foreach (var child in dir.Children.Values) queue.Enqueue(child);
        }
    }

    private static TreeDir? FindDirectory(SortedDictionary<string, TreeDir> sources, string value)
    {
        var path = value.Trim();
        if (path.StartsWith("s:", StringComparison.Ordinal) || path.StartsWith("d:", StringComparison.Ordinal))
            return sources.Values.SelectMany(Flatten).FirstOrDefault(d => string.Equals(d.Id, path, StringComparison.Ordinal));
        var segments = path.Replace('\\', '/').Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return null;
        TreeDir? current;
        var start = 0;
        if (sources.TryGetValue(segments[0], out current)) start = 1;
        else if (sources.Count == 1) current = sources.Values.First();
        else return null;
        for (var i = start; i < segments.Length && current is not null; i++)
            current = current.Children.GetValueOrDefault(segments[i]);
        return current;
    }

    /// <summary>A document by node id (<c>f:project/source/path</c>), document key, <c>source/path</c> or (unique) path.</summary>
    private static DocumentRecord? FindDocument(IReadOnlyList<DocumentRecord> documents, string project, string value)
    {
        var input = value.Trim().Replace('\\', '/');
        if (input.StartsWith("f:", StringComparison.Ordinal))
            return documents.FirstOrDefault(d => string.Equals(FileId(project, d), input, StringComparison.Ordinal));
        if (input.StartsWith("document:", StringComparison.OrdinalIgnoreCase))
            return documents.FirstOrDefault(d => string.Equals(d.DocumentKey, input, StringComparison.OrdinalIgnoreCase));
        var trimmed = input.TrimStart('/');
        var exact = documents.FirstOrDefault(d => string.Equals(d.SourceName + "/" + d.Path, trimmed, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        var byPath = documents.Where(d => string.Equals(d.Path, trimmed, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        return byPath.Count == 1 ? byPath[0] : null;
    }

    private static string FileId(string project, DocumentRecord doc) => $"f:{project}/{doc.SourceName}/{doc.Path}";

    private static bool PassesEvidence(DocumentRecord doc, EvidenceFilter? evidence) => evidence is null
        || ((evidence.Branch is null || string.Equals(doc.GitBranch, evidence.Branch, StringComparison.Ordinal))
            && (!evidence.ApprovedOnly || doc.Scope == KnowledgeScope.Approved)
            && (!evidence.CommittedOnly || !doc.Uncommitted));

    private static ExplorerNode DirectoryNode(string project, TreeDir dir, SourceFolder? folder, bool partial)
    {
        var properties = new Dictionary<string, string>(StringComparer.Ordinal) { ["path"] = dir.Source + (dir.Path.Length == 0 ? "" : "/" + dir.Path) };
        if (dir.IsSource && folder is not null)
        {
            properties["gitMode"] = folder.GitMode.ToString();
            if (!string.IsNullOrEmpty(folder.GitRef)) properties["gitRef"] = folder.GitRef;
            if (!string.IsNullOrEmpty(folder.LastIndexedBranch)) properties["branch"] = folder.LastIndexedBranch;
            if (!string.IsNullOrEmpty(folder.LastIndexedCommit)) properties["commit"] = folder.LastIndexedCommit;
            properties["scope"] = folder.Scope == KnowledgeScope.Approved ? "approved" : "local";
            properties["sourceKind"] = folder.Kind.ToString();
        }
        return new ExplorerNode
        {
            Id = dir.Id, Kind = dir.IsSource ? "source" : "directory", Category = dir.IsSource ? ExplorerCategories.Source : ExplorerCategories.Directory,
            Label = dir.Name, ProjectId = project, Parent = dir.Parent?.Id, IsGroup = true, Collapsed = !dir.Open, Expandable = !dir.Open,
            MemberCount = dir.FileCount, Counts = dir.Kinds.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => k.Value),
            Summary = partial && !dir.Open ? "partial" : null, Properties = properties,
        };
    }

    private static ExplorerNode FileNode(string project, DocumentRecord doc, TreeDir dir, bool focus, bool neighbour)
    {
        var scope = doc.Scope == KnowledgeScope.Approved ? "approved" : "local";
        return new ExplorerNode
        {
            Id = FileId(project, doc), Kind = doc.Kind, Category = ExplorerCategories.File, Label = System.IO.Path.GetFileName(doc.Path), Key = doc.DocumentKey,
            ProjectId = project, Parent = dir.Id, Certainty = "verified", Focus = focus, Distance = focus ? 0 : neighbour ? 1 : 0, Expandable = !focus,
            Location = new EntityLocation(doc.Id, project, doc.SourceName, doc.Path, 1, Math.Max(1, doc.LineCount), "verified", scope, doc.GitBranch, doc.GitCommit, doc.Uncommitted),
            Summary = doc.Title, UncommittedOnly = doc.Uncommitted, LocalOnly = doc.Scope != KnowledgeScope.Approved,
            Properties = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["path"] = doc.SourceName + "/" + doc.Path, ["lines"] = doc.LineCount.ToString(CultureInfo.InvariantCulture), ["title"] = doc.Title,
            },
        };
    }
}
