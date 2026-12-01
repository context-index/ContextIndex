// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Knowledge.Projects;

/// <summary>Read-only project overview for agents and the UI. Absolute folder paths are only shown to project managers.</summary>
public sealed class ProjectInfoService(IProjectsDb projectsDb, IIndexingDb indexingDb, IKnowledgeIndexReader reader, IEmbeddingService embeddings,
    IProjectStorageDirectory? storageDirectory = null)
{
    public async Task<IReadOnlyList<ProjectInformation>> ListAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var projects = await projectsDb.NotBeingDeleted().AsNoTracking().Include(p => p.Folders).Include(p => p.Links).AsSplitQuery().OrderBy(p => p.Name).ToListAsync(cancellationToken);
        var readable = projects.Where(p => scope.CanRead(p.Id)).ToList();
        var stats = (await reader.GetStatisticsAsync(readable.Select(p => p.Id).ToList(), cancellationToken)).ToDictionary(s => s.ProjectId);
        var lastRuns = await LastRunsAsync(readable.Select(p => p.Id).ToList(), cancellationToken);
        var list = new List<ProjectInformation>();
        foreach (var project in readable)
            list.Add(await MapAsync(scope, project, stats.GetValueOrDefault(project.Id), lastRuns.GetValueOrDefault(project.Id), false, cancellationToken));
        return list;
    }

    public async Task<ProjectInformation> GetAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        var id = projectId.Trim().ToLowerInvariant();
        var project = await projectsDb.NotBeingDeleted().AsNoTracking().Include(p => p.Folders).Include(p => p.Links).AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (project is null || !scope.CanRead(project.Id)) throw new NotFoundException($"Project '{projectId}' was not found or you do not have access to it.");
        var stats = (await reader.GetStatisticsAsync([project.Id], cancellationToken)).FirstOrDefault();
        var lastRun = (await LastRunsAsync([project.Id], cancellationToken)).GetValueOrDefault(project.Id);
        var information = await MapAsync(scope, project, stats, lastRun, true, cancellationToken);
        return information with { SubProjects = await ProjectStructureService.SummaryAsync(reader, project.Id, cancellationToken) };
    }

    private async Task<Dictionary<string, IndexRun>> LastRunsAsync(IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        var runs = await indexingDb.IndexRuns.AsNoTracking()
            .Where(r => ids.Contains(r.ProjectId) && r.Status != IndexRunStatus.Queued && r.Status != IndexRunStatus.Running)
            .ToListAsync(cancellationToken);
        return runs.GroupBy(r => r.ProjectId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.FinishedAt ?? r.QueuedAt).First());
    }

    private async Task<ProjectInformation> MapAsync(AccessScope scope, Core.Projects.Project project, ProjectKnowledgeStatistics? stats,
        IndexRun? lastRun, bool includeModel, CancellationToken cancellationToken)
    {
        var showPaths = scope.CanManage(project.Id);
        var storage = storageDirectory is null ? null : (await storageDirectory.GetAsync(project.Id, cancellationToken)).Label;
        string? model = null;
        if (includeModel)
        {
            var provider = await embeddings.GetProviderForProjectAsync(project.Id, cancellationToken);
            model = provider?.ModelKey;
        }
        return new ProjectInformation
        {
            Id = project.Id, Name = project.Name, Description = project.Description, Enabled = project.Enabled,
            IndexingMode = project.IndexingMode.ToString().ToLowerInvariant(),
            Folders = project.Folders.OrderBy(f => f.Name).Select(f => new ProjectFolderInfo
            {
                Id = f.Id, Name = f.Name, Kind = f.Kind.ToString().ToLowerInvariant(), Enabled = f.Enabled, Path = showPaths ? f.Path : null,
                GitMode = f.GitMode.ToString().ToLowerInvariant(), GitRef = f.GitRef, Scope = Mapping.ScopeName(f.Scope),
                LastIndexedAt = f.LastIndexedAt, LastIndexedBranch = f.LastIndexedBranch, LastIndexedCommit = f.LastIndexedCommit,
            }).ToList(),
            LinkedProjects = project.Links.Select(l => l.LinkedProjectId).Where(scope.CanRead).Distinct().ToList(),
            Documents = stats?.Documents ?? 0, Chunks = stats?.Chunks ?? 0, Entities = stats?.Entities ?? 0, Relations = stats?.Relations ?? 0,
            UnresolvedRelations = stats?.UnresolvedRelations ?? 0, EmbeddedChunks = stats?.EmbeddedChunks ?? 0,
            DocumentsByKind = stats?.DocumentsByKind.ToDictionary(c => c.Key, c => c.Count) ?? [],
            EntitiesByKind = stats?.EntitiesByKind.ToDictionary(c => c.Key, c => c.Count) ?? [],
            RelationsByCertainty = stats?.RelationsByCertainty.ToDictionary(c => c.Key, c => c.Count) ?? [],
            LastIndexedAt = stats?.LastIndexedAt ?? lastRun?.FinishedAt,
            LastRunStatus = lastRun?.Status.ToString(),
            EmbeddingModel = model,
            Storage = storage,
        };
    }
}
