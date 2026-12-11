// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>A reader bound to one viewer and one plugin callback.</summary>
internal sealed class UiProjectStateReader : IDisposable
{
    private readonly IServiceScopeFactory scopes;
    private readonly AccessScope viewer;
    private readonly Func<bool> isCurrent;
    private readonly CancellationTokenSource lifetime;
    private readonly CancellationToken lifetimeToken;
    private volatile bool wasRead;
    private readonly HostReadClock? hostReads;

    public UiProjectStateReader(IServiceScopeFactory scopes, AccessScope viewer, Func<bool> isCurrent, CancellationToken cancellationToken,
        HostReadClock? hostReads = null)
    {
        this.scopes = scopes;
        this.viewer = viewer;
        this.isCurrent = isCurrent;
        this.hostReads = hostReads;
        this.lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        this.lifetimeToken = this.lifetime.Token;
    }

    public bool WasRead => this.wasRead;

    public async Task<IReadOnlyList<UiProjectState>> ReadAsync(CancellationToken cancellationToken)
    {
        if (this.lifetimeToken.IsCancellationRequested) return [];
        this.wasRead = true;
        using var measured = this.hostReads?.Measure();
        if (!this.viewer.IsAuthenticated || this.viewer.ReadableProjects is { Count: 0 } || !this.isCurrent()) return [];
        using var read = CancellationTokenSource.CreateLinkedTokenSource(this.lifetimeToken, cancellationToken);
        var ct = read.Token;
        await using var services = this.scopes.CreateAsyncScope();
        var projects = services.ServiceProvider.GetRequiredService<IProjectsDb>().Projects.AsNoTracking();
        if (this.viewer.ReadableProjects is { } allowed)
        {
            var projectIds = allowed.ToArray();
            projects = projects.Where(p => projectIds.Contains(p.Id));
        }
        var rows = (await projects.OrderBy(p => p.Id).Select(p => new { p.Id, p.Name, p.Enabled, p.IndexingMode }).ToListAsync(ct))
            .Where(p => this.viewer.CanRead(p.Id)).ToList();
        if (rows.Count == 0) return [];

        var ids = rows.Select(p => p.Id).ToArray();
        var runs = services.ServiceProvider.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId));
        var lastSuccessful = await runs.Where(r => r.FinishedAt != null &&
                (r.Status == IndexRunStatus.Succeeded || r.Status == IndexRunStatus.CompletedWithErrors))
            .GroupBy(r => r.ProjectId).Select(g => new { Id = g.Key, At = g.Max(r => r.FinishedAt) }).ToDictionaryAsync(r => r.Id, r => r.At, ct);
        var active = (await runs.Where(r => r.Status == IndexRunStatus.Running || r.Status == IndexRunStatus.Paused || r.Status == IndexRunStatus.Queued)
            .Select(r => new { r.ProjectId, r.Status }).Distinct().ToListAsync(ct)).ToLookup(r => r.ProjectId, r => r.Status);
        var counts = await services.ServiceProvider.GetRequiredService<IKnowledgeIndexReader>().GetDocumentCountsAsync(ids, ct);
        var coordinator = services.ServiceProvider.GetService<IIndexingCoordinator>();
        ct.ThrowIfCancellationRequested();
        if (!this.isCurrent()) return [];

        return rows.Select(p => new UiProjectState(p.Id, p.Name, p.Enabled, Mode(p.IndexingMode), lastSuccessful.GetValueOrDefault(p.Id),
            State(active[p.Id], coordinator?.IsRunning(p.Id) == true), counts.TryGetValue(p.Id, out var count) ? count : null)).ToList().AsReadOnly();
    }

    private static UiProjectIndexingMode Mode(IndexingMode mode) => mode switch
    {
        IndexingMode.Manual => UiProjectIndexingMode.Manual,
        IndexingMode.Interval => UiProjectIndexingMode.Interval,
        IndexingMode.Watch => UiProjectIndexingMode.Watch,
        _ => UiProjectIndexingMode.Inherit,
    };

    private static UiProjectIndexingState State(IEnumerable<IndexRunStatus> active, bool running) =>
        (running, active.Contains(IndexRunStatus.Running), active.Contains(IndexRunStatus.Paused), active.Contains(IndexRunStatus.Queued)) switch
        {
            (true, _, _, _) or (_, true, _, _) => UiProjectIndexingState.Running,
            (_, _, true, _) => UiProjectIndexingState.Paused,
            (_, _, _, true) => UiProjectIndexingState.Queued,
            _ => UiProjectIndexingState.Idle,
        };

    public void Dispose()
    {
        this.lifetime.Cancel();
        this.lifetime.Dispose();
    }
}
