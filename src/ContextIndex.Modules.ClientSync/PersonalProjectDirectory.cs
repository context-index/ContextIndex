// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// The owners of the personal projects (<c>ci_personal_projects</c>), cached for every request of the process. Changes of ownership in this
/// process invalidate it at once; the short expiry covers other processes on the same database (the local CLI). A project being created is
/// announced before its rows are saved and stays in the map until the database has it, so a reload in between never shows it as a company project.
/// </summary>
public sealed class PersonalProjectDirectory(IServiceScopeFactory scopes, TimeProvider clock) : IPersonalProjectDirectory
{
    /// <summary>How long a loaded map is used without a change in this process.</summary>
    public static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    /// <summary>How long an announced project stays in the map without its row (a creation that failed is forgotten afterwards).</summary>
    private static readonly TimeSpan AnnouncementLifetime = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim loading = new(1, 1);
    private readonly Lock gate = new();
    private readonly Dictionary<string, (string Owner, DateTimeOffset At)> announced = new(StringComparer.OrdinalIgnoreCase);
    private Snapshot? current;
    private long generation;

    private sealed record Snapshot(PersonalProjectMap Map, DateTimeOffset LoadedAt, long Generation);

    public async Task<PersonalProjectMap> GetAsync(CancellationToken cancellationToken)
    {
        if (Fresh() is { } map) return map;
        await loading.WaitAsync(cancellationToken);
        try
        {
            if (Fresh() is { } loaded) return loaded;
            long startedAt;
            lock (gate) startedAt = generation;
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<IClientSyncDb>();
            var rows = await db.PersonalProjects.AsNoTracking().Select(p => new { p.ProjectId, p.OwnerUserId }).ToListAsync(cancellationToken);
            lock (gate)
            {
                var now = clock.GetUtcNow();
                foreach (var row in rows) announced.Remove(row.ProjectId);
                foreach (var stale in announced.Where(a => now - a.Value.At > AnnouncementLifetime).Select(a => a.Key).ToList()) announced.Remove(stale);
                var owners = rows.Select(r => new KeyValuePair<string, string>(r.ProjectId, r.OwnerUserId))
                    .Concat(announced.Select(a => new KeyValuePair<string, string>(a.Key, a.Value.Owner)));
                var snapshot = new Snapshot(new PersonalProjectMap(owners), now, startedAt);
                // A change during the load is not in the rows read: the snapshot is used once, and the next call loads again.
                if (startedAt == generation) current = snapshot;
                return snapshot.Map;
            }
        }
        finally
        {
            loading.Release();
        }
    }

    public void Announce(string projectId, string ownerUserId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectId);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerUserId);
        lock (gate)
        {
            announced[projectId] = (ownerUserId, clock.GetUtcNow());
            if (current is not null) current = current with { Map = current.Map.With(projectId, ownerUserId) };
            generation++;
        }
    }

    public void Invalidate()
    {
        lock (gate)
        {
            current = null;
            generation++;
        }
    }

    private PersonalProjectMap? Fresh()
    {
        lock (gate)
            return current is { } snapshot && clock.GetUtcNow() - snapshot.LoadedAt < CacheDuration ? snapshot.Map : null;
    }
}
