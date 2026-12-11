// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Events;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>
/// After every indexing run: when a SQLite project has grown past a <see cref="LargeSqliteProject"/> tier, administrators get
/// one notification per project and tier (bell, linked to the project's database panel with the "Change database"
/// workflow). A tier is notified again only after <see cref="Cooldown"/>; a higher tier is a new notification. The
/// notification resolves itself when the project no longer qualifies (moved to PostgreSQL, or smaller). Cheap: the chunk
/// count comes from the cached statistics.
/// </summary>
public sealed class LargeSqliteProjectMonitor(IServiceScopeFactory scopeFactory, ILogger<LargeSqliteProjectMonitor> logger)
    : IDomainEventHandler<IndexRunCompleted>
{
    /// <summary>A tier that was notified (also when acknowledged or resolved since) is not notified again within this time.</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromDays(30);

    public static string KeyPrefix(string projectId) => $"project:{projectId}:{LargeSqliteProject.NotificationKind}:";

    public async Task HandleAsync(IndexRunCompleted domainEvent, CancellationToken cancellationToken)
    {
        try
        {
            await EvaluateAsync(domainEvent.Run.ProjectId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Large-project check of {Project} failed", domainEvent.Run.ProjectId);
        }
    }

    public async Task EvaluateAsync(string projectId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var status = scope.ServiceProvider.GetRequiredService<ProjectStorageStatusService>();
        var db = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
        var notifications = scope.ServiceProvider.GetRequiredService<NotificationService>();
        var (_, chunks, size, tier) = await status.AssessAsync(projectId, cancellationToken);
        var prefix = KeyPrefix(projectId);
        if (tier == 0)
        {
            await notifications.ResolveAsync(prefix, new HashSet<string>(StringComparer.Ordinal), cancellationToken);
            return;
        }
        var key = prefix + tier.ToString(CultureInfo.InvariantCulture);
        // Lower tiers are superseded by the higher one.
        await notifications.ResolveAsync(prefix, new HashSet<string>(StringComparer.Ordinal) { key }, cancellationToken);
        var since = DateTimeOffset.UtcNow - Cooldown;
        if (await db.Notifications.AnyAsync(n => n.Key == key && (n.ResolvedAt == null || n.CreatedAt >= since), cancellationToken)) return;
        var sizeText = size is { } bytes ? string.Create(CultureInfo.InvariantCulture, $", database {bytes / 1_048_576.0:0} MB") : "";
        await notifications.RaiseAsync(key, LargeSqliteProject.NotificationKind, tier == 2 ? "warning" : "info",
            $"Project {projectId} is large for SQLite",
            FormattableString.Invariant(
                $"{chunks:N0} chunks{sizeText}. SQLite loads a model's vectors into memory for semantic search and scores them without an index; ") +
                "PostgreSQL + pgvector keeps them in the database with an HNSW index. Use Change database on the project page to move it.",
            projectId, [projectId, chunks.ToString("N0", CultureInfo.InvariantCulture)], cancellationToken);
    }
}
