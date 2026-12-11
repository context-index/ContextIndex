// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// Reads the links of the one project a plugin UI callback runs for (plugin API 1.8), bound to one viewer and one callback. It never reads
/// another project's links: only rows that have the current project at one end, and only when the viewer may read the project and the project
/// at the other end.
/// </summary>
internal sealed class UiProjectLinkReader : IDisposable
{
    private readonly IServiceScopeFactory scopes;
    private readonly AccessScope viewer;
    private readonly string? projectId;
    private readonly Func<bool> isCurrent;
    private readonly CancellationTokenSource lifetime;
    private readonly CancellationToken lifetimeToken;
    private volatile bool wasRead;
    private readonly HostReadClock? hostReads;

    public UiProjectLinkReader(IServiceScopeFactory scopes, AccessScope viewer, string? projectId, Func<bool> isCurrent, CancellationToken cancellationToken,
        HostReadClock? hostReads = null)
    {
        this.scopes = scopes;
        this.viewer = viewer;
        this.projectId = projectId;
        this.isCurrent = isCurrent;
        this.hostReads = hostReads;
        this.lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        this.lifetimeToken = this.lifetime.Token;
    }

    /// <summary>True once the plugin asked for the links: the answer then depends on the live links and must not be cached.</summary>
    public bool WasRead => this.wasRead;

    public async Task<IReadOnlyList<PluginProjectLink>> ReadAsync(CancellationToken cancellationToken)
    {
        if (this.lifetimeToken.IsCancellationRequested) return [];
        this.wasRead = true;
        using var measured = this.hostReads?.Measure();
        var current = this.projectId;
        if (current is null || !this.viewer.IsAuthenticated || !this.viewer.CanRead(current) || !this.isCurrent()) return [];
        using var read = CancellationTokenSource.CreateLinkedTokenSource(this.lifetimeToken, cancellationToken);
        await using var services = this.scopes.CreateAsyncScope();
        var rows = await services.ServiceProvider.GetRequiredService<IProjectsDb>().ProjectLinks.AsNoTracking()
            .Where(l => l.ProjectId == current || l.LinkedProjectId == current).ToListAsync(read.Token);
        read.Token.ThrowIfCancellationRequested();
        if (!this.isCurrent()) return [];
        return LinkedProjectsAccess.ToPluginLinks(current, rows).Where(l => this.viewer.CanRead(l.ProjectId))
            .OrderBy(l => l.ProjectId, StringComparer.Ordinal).ThenBy(l => l.Direction).ThenBy(l => l.Kind).ToList().AsReadOnly();
    }

    public void Dispose()
    {
        this.lifetime.Cancel();
        this.lifetime.Dispose();
    }
}
