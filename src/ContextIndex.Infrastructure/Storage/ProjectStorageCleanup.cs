// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Monitoring.Notifications;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>Kinds of <see cref="StorageOrphan"/>.</summary>
public static class StorageOrphanKinds
{
    /// <summary>A row of <c>ci_project_databases</c> whose project no longer exists (and is not being deleted); its file or database may still exist.</summary>
    public const string RowWithoutProject = "row-without-project";
    /// <summary>A SQLite file of this installation in the project database directory that no row names.</summary>
    public const string FileWithoutRow = "file-without-row";
    /// <summary>A PostgreSQL database of this installation (ci_ prefix, hash of the installation id) that no row names.</summary>
    public const string DatabaseWithoutRow = "database-without-row";
}

/// <summary>A leftover project database (storage cleanup).</summary>
public sealed record StorageOrphan
{
    /// <summary>Stable key for the removal: <c>row:&lt;id&gt;</c>, <c>sqlite:&lt;file&gt;</c> or <c>postgresql:&lt;database&gt;</c>.</summary>
    public required string Key { get; init; }
    /// <summary><see cref="StorageOrphanKinds"/>.</summary>
    public required string Kind { get; init; }
    /// <summary>sqlite or postgresql.</summary>
    public required string Provider { get; init; }
    /// <summary>File name (SQLite) or database name (PostgreSQL); never a path or connection string.</summary>
    public required string Location { get; init; }
    /// <summary>The project the database belonged to (from its row, or proven from the name).</summary>
    public string? ProjectId { get; init; }
    /// <summary>The state of its row (rows only).</summary>
    public string? State { get; init; }
    /// <summary>Whether the file or database still exists (a row whose file is gone only needs its row closed).</summary>
    public bool Exists { get; init; }
    public long? SizeBytes { get; init; }
    /// <summary>When the row was created or the file last written.</summary>
    public DateTimeOffset? CreatedAt { get; init; }
    /// <summary>A file was still in use when it was removed: it is marked and deleted at the next start of the server (SQLite only).</summary>
    public bool DeletionPending { get; init; }
}

/// <summary>Leftovers of project deletions: unfinished deletions and orphaned databases.</summary>
/// <param name="Unrecognized">Files or databases that look like project databases but were not made by this installation (never touched).</param>
/// <param name="Warnings">Parts that could not be checked (for example the PostgreSQL server is unreachable).</param>
public sealed record StorageCleanupReport(IReadOnlyList<ProjectDeletionStatus> UnfinishedDeletions, IReadOnlyList<StorageOrphan> Orphans, int Unrecognized,
    IReadOnlyList<string> Warnings, DateTimeOffset CheckedAt);

/// <summary>Removal request: the keys of <see cref="StorageCleanupReport.Orphans"/> (or all of them) and the typed confirmation REMOVE.</summary>
public sealed record StorageCleanupRequest(IReadOnlyList<string>? Keys, bool All, string? Confirmation);

/// <summary>Outcomes of <see cref="StorageCleanupOutcome"/>.</summary>
public static class StorageCleanupOutcomes
{
    public const string Removed = "removed";
    /// <summary>A file is still in use: it is marked and deleted at the next start of the server.</summary>
    public const string Scheduled = "scheduled";
    public const string Failed = "failed";
}

/// <param name="Outcome">removed, scheduled (deleted at the next start: a file is still in use) or failed (<see cref="StorageCleanupOutcomes"/>).</param>
public sealed record StorageCleanupOutcome(string Key, string Location, string Outcome, string? Error);

public sealed record StorageCleanupResult(IReadOnlyList<StorageCleanupOutcome> Outcomes)
{
    public int Removed => Outcomes.Count(o => o.Outcome == StorageCleanupOutcomes.Removed);
    /// <summary>Deleted at the next start of the server (a file was still in use).</summary>
    public int Scheduled => Outcomes.Count(o => o.Outcome == StorageCleanupOutcomes.Scheduled);
    public int Failed => Outcomes.Count(o => o.Outcome == StorageCleanupOutcomes.Failed);
}

/// <summary>What the startup check did with the databases marked for deletion.</summary>
public sealed record PendingDeletionResult(int Removed, int StillInUse, int Stale);

/// <summary>
/// Finds and removes what interrupted project deletions of earlier versions left behind: rows of <c>ci_project_databases</c> without a project,
/// SQLite files in the project database directory and PostgreSQL databases (ci_ prefix) without a row. Only names this installation generates
/// are considered: a file or database counts as an orphan when its name is exactly the name this installation derives for a known project id and
/// generation (the hash includes the installation id), so files of other installations or of other programs are never listed or touched.
/// Removal is an explicit administrator action (typed confirmation REMOVE), audited per database.
/// </summary>
public sealed class ProjectStorageCleanupService(
    ContextIndexDbContext db,
    ProjectStorageSettings settings,
    ProjectDatabaseLocator locator,
    KnowledgeStorePool pool,
    StorageCatalog catalog,
    DatabaseConnectorService connectors,
    IAuditLog audit,
    ILogger<ProjectStorageCleanupService> logger,
    Core.Usage.FeatureUsageCounters? usage = null)
{
    public const string Confirmation = "REMOVE";
    /// <summary>Audit action: a database file still in use was marked for deletion at the next start.</summary>
    public const string DeletionScheduledAction = "project.storage.deletion-scheduled";
    /// <summary>Audit action: the startup check deleted (or could not yet delete) a database marked for deletion.</summary>
    public const string PendingDeletionAction = "project.storage.pending-deletion-completed";
    /// <summary>Feature usage key (category feature): a file was marked for deletion at the next start.</summary>
    public const string ScheduledUsageKey = "storage-cleanup.scheduled";
    /// <summary>Feature usage key (category feature): the startup check deleted a database marked for deletion.</summary>
    public const string PendingRemovedUsageKey = "storage-cleanup.pending-removed";
    private const int ExtraGenerations = 64;
    private static readonly IReadOnlyList<string> SqliteCompanions = SqliteDatabaseFiles.Companions;

    public async Task<StorageCleanupReport> ListAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        StorageJobService.RequireAdministrator(scope);
        return await InspectAsync(cancellationToken);
    }

    /// <summary>The report without a permission check (the startup self-check).</summary>
    public async Task<StorageCleanupReport> InspectAsync(CancellationToken cancellationToken)
    {
        var warnings = new List<string>();
        var projects = (await db.Projects.AsNoTracking().Select(p => p.Id).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var deletions = await db.ProjectDeletions.AsNoTracking().ToListAsync(cancellationToken);
        var deleting = deletions.Where(d => ProjectDeletionStates.IsUnfinished(d.State)).Select(d => d.ProjectId).ToHashSet(StringComparer.Ordinal);
        var rows = await db.ProjectDatabases.AsNoTracking().ToListAsync(cancellationToken);
        var installation = await settings.GetInstallationIdAsync(cancellationToken);
        var orphans = new List<StorageOrphan>();

        // Rows whose project is gone (and not being deleted: the deletion removes those itself).
        foreach (var row in rows.Where(r => r.State != ProjectDatabaseStates.Deleted && !projects.Contains(r.ProjectId) && !deleting.Contains(r.ProjectId)))
        {
            var (exists, size) = await ProbeAsync(row, warnings, cancellationToken);
            orphans.Add(new StorageOrphan
            {
                Key = "row:" + row.Id.ToString("D"), Kind = StorageOrphanKinds.RowWithoutProject, Provider = ProjectStorageProviders.For(row.Provider),
                Location = row.Location, ProjectId = row.ProjectId, State = row.State, Exists = exists, SizeBytes = size, CreatedAt = row.CreatedAt,
                DeletionPending = row.Provider == StorageProviderKind.Sqlite && SqliteDatabaseFiles.IsPending(locator.SqliteFile(row)),
            });
        }

        // Candidates for names without a row: every project id this installation knows (rows in any state, projects, deletions).
        var known = rows.Where(r => r.State != ProjectDatabaseStates.Deleted).Select(r => r.Location).ToHashSet(StringComparer.Ordinal);
        var candidates = rows.Select(r => r.ProjectId).Concat(projects).Concat(deletions.Select(d => d.ProjectId)).ToHashSet(StringComparer.Ordinal);
        var maxGeneration = rows.GroupBy(r => r.ProjectId).Select(g => g.Count()).DefaultIfEmpty(0).Max() + ExtraGenerations;
        var unrecognized = 0;

        foreach (var file in SqliteGroups())
        {
            if (known.Contains(file)) continue;
            var owner = DatabaseNames.Owner(installation, file, StorageProviderKind.Sqlite,
                candidates.Concat(DatabaseNames.GuessProjectIds(file, StorageProviderKind.Sqlite)), maxGeneration);
            if (owner is null)
            {
                unrecognized++;
                continue;
            }
            var path = Path.Combine(locator.SqliteDirectory, file);
            // A file written in the last minutes may belong to a project being created right now (unless it was marked for deletion); a project
            // being deleted removes its own files.
            var pending = SqliteDatabaseFiles.IsPending(path);
            if ((!pending && IsRecent(file)) || deleting.Contains(owner.Value.ProjectId)) continue;
            // Only the marker is left (the files were deleted, the marker could not be): the next start removes it.
            if (pending && SqliteDatabaseFiles.Existing(path).Count == 0) continue;
            orphans.Add(new StorageOrphan
            {
                Key = "sqlite:" + file, Kind = StorageOrphanKinds.FileWithoutRow, Provider = ProjectStorageProviders.Sqlite, Location = file,
                ProjectId = owner.Value.ProjectId, Exists = File.Exists(path), SizeBytes = SqliteSize(path), CreatedAt = LastWrite(path), DeletionPending = pending,
            });
        }

        if (connectors.IsSupported(ConnectorTypes.PostgreSql) && locator.IsAvailable(StorageProviderKind.PostgreSql))
        {
            try
            {
                if (await connectors.GetSettingsAsync(ConnectorTypes.PostgreSql, cancellationToken) is { } connector)
                {
                    var driver = connectors.Driver(ConnectorTypes.PostgreSql);
                    var names = await driver.ListDatabasesAsync(connector, "ci_", cancellationToken);
                    var found = new List<(string Name, string ProjectId)>();
                    foreach (var name in names.Where(n => !known.Contains(n)))
                    {
                        var owner = DatabaseNames.Owner(installation, name, StorageProviderKind.PostgreSql,
                            candidates.Concat(DatabaseNames.GuessProjectIds(name, StorageProviderKind.PostgreSql)), maxGeneration);
                        if (owner is null)
                        {
                            if (DatabaseNames.PostgresPattern.IsMatch(name)) unrecognized++;
                            continue;
                        }
                        if (deleting.Contains(owner.Value.ProjectId)) continue;
                        found.Add((name, owner.Value.ProjectId));
                    }
                    var sizes = found.Count == 0 ? new Dictionary<string, long>()
                        : await driver.GetDatabaseSizesAsync(connector, found.Select(f => f.Name).ToList(), cancellationToken);
                    orphans.AddRange(found.Select(f => new StorageOrphan
                    {
                        Key = "postgresql:" + f.Name, Kind = StorageOrphanKinds.DatabaseWithoutRow, Provider = ProjectStorageProviders.PostgreSql, Location = f.Name,
                        ProjectId = f.ProjectId, Exists = true, SizeBytes = sizes.TryGetValue(f.Name, out var size) ? size : null,
                    }));
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "The PostgreSQL server could not be checked for leftover project databases");
                warnings.Add(ServiceMessages.StorageCleanupPostgresUnchecked);
            }
        }

        // A database provisioned while this check ran has a row by now (rows are written before files and databases are created).
        var current = (await db.ProjectDatabases.AsNoTracking().Where(d => d.State != ProjectDatabaseStates.Deleted).Select(d => d.Location).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);
        orphans.RemoveAll(o => o.Kind != StorageOrphanKinds.RowWithoutProject && current.Contains(o.Location));
        var unfinished = deletions.Where(d => ProjectDeletionStates.IsUnfinished(d.State)).OrderBy(d => d.RequestedAt).Select(ProjectDeletionStatus.From).ToList();
        return new StorageCleanupReport(unfinished, orphans.OrderBy(o => o.ProjectId, StringComparer.Ordinal).ThenBy(o => o.Location, StringComparer.Ordinal).ToList(),
            unrecognized, warnings, DateTimeOffset.UtcNow);
    }

    /// <summary>Removes the selected orphans (typed confirmation REMOVE); each removal is audited (<c>project.storage.orphan-removed</c>).</summary>
    public async Task<StorageCleanupResult> RemoveAsync(AccessScope scope, StorageCleanupRequest request, CancellationToken cancellationToken)
    {
        StorageJobService.RequireAdministrator(scope);
        if (!string.Equals(request.Confirmation?.Trim(), Confirmation, StringComparison.Ordinal)) throw new ArgumentException(ServiceMessages.StorageCleanupConfirm);
        var report = await InspectAsync(cancellationToken);
        var selected = request.All ? report.Orphans.ToList() : [];
        if (!request.All)
        {
            foreach (var key in (request.Keys ?? []).Select(k => k.Trim()).Where(k => k.Length > 0).Distinct(StringComparer.Ordinal))
                selected.Add(report.Orphans.FirstOrDefault(o => o.Key == key) ?? throw new ArgumentException(ServiceMessages.Format(ServiceMessages.StorageCleanupUnknown, key)));
        }
        if (selected.Count == 0)
        {
            if (request.All) return new StorageCleanupResult([]);
            throw new ArgumentException(ServiceMessages.StorageCleanupNothingSelected);
        }
        var outcomes = new List<StorageCleanupOutcome>();
        foreach (var orphan in selected)
        {
            try
            {
                if (await RemoveOneAsync(orphan, scope, cancellationToken) == DatabaseRemovalOutcome.Scheduled)
                {
                    var path = Path.Combine(locator.SqliteDirectory, Path.GetFileName(orphan.Location));
                    var held = string.Join(", ", SqliteDatabaseFiles.Existing(path).Select(Path.GetFileName));
                    outcomes.Add(new StorageCleanupOutcome(orphan.Key, orphan.Location, StorageCleanupOutcomes.Scheduled, ServiceMessages.StorageCleanupScheduled));
                    await audit.WriteAsync(new AuditEvent
                    {
                        Actor = scope.DisplayName, ActorId = scope.UserId, Action = DeletionScheduledAction, Target = orphan.ProjectId ?? orphan.Location,
                        Details = $"{orphan.Provider} {orphan.Location}" + (orphan.SizeBytes is { } bytes ? $" ({ProjectStorageRemoval.FormatSize(bytes)})" : "") +
                                  $" ({orphan.Kind}{(orphan.State is null ? "" : ", row " + orphan.State + " → deleted")}): present → deleted at the next start (still in use: {held})",
                    }, CancellationToken.None);
                    usage?.Count("feature", ScheduledUsageKey);
                    continue;
                }
                outcomes.Add(new StorageCleanupOutcome(orphan.Key, orphan.Location, StorageCleanupOutcomes.Removed, null));
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.storage.orphan-removed", Target = orphan.ProjectId ?? orphan.Location,
                    Details = $"{orphan.Provider} {orphan.Location}" + (orphan.SizeBytes is { } size ? $" ({ProjectStorageRemoval.FormatSize(size)})" : "") +
                              $" ({orphan.Kind}{(orphan.State is null ? "" : ", row " + orphan.State)}): {(orphan.Exists ? "present" : "missing")} → removed",
                }, CancellationToken.None);
                usage?.Count("feature", "storage-cleanup.removed");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Removing the leftover database {Location} failed", orphan.Location);
                var reason = ex is IOException or UnauthorizedAccessException ? "the file is in use or not writable" : SafeErrors.MessageFor(ex);
                outcomes.Add(new StorageCleanupOutcome(orphan.Key, orphan.Location, StorageCleanupOutcomes.Failed, reason));
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.storage.orphan-removed", Target = orphan.ProjectId ?? orphan.Location,
                    Success = false, Details = $"{orphan.Provider} {orphan.Location} ({orphan.Kind}) could not be removed: {reason}",
                }, CancellationToken.None);
            }
        }
        catalog.Invalidate();
        return new StorageCleanupResult(outcomes);
    }

    private async Task<DatabaseRemovalOutcome> RemoveOneAsync(StorageOrphan orphan, AccessScope scope, CancellationToken cancellationToken)
    {
        // A SQLite file this process (or another one) still holds open after its handles were released is marked and deleted at the next start.
        var schedule = new SqliteDeletionRequest(scope.DisplayName, $"Removed by the storage cleanup ({orphan.Kind}).");
        switch (orphan.Kind)
        {
            case StorageOrphanKinds.RowWithoutProject:
            {
                var id = Guid.Parse(orphan.Key["row:".Length..]);
                var row = await db.ProjectDatabases.FirstAsync(d => d.Id == id, cancellationToken);
                var outcome = DatabaseRemovalOutcome.Removed;
                if (orphan.Exists || (row.Provider == StorageProviderKind.Sqlite && SqliteDatabaseFiles.Existing(locator.SqliteFile(row)).Count > 0))
                    outcome = await StorageJobRunner.DropAsync(row, pool, locator, logger, schedule, throwOnError: true) ?? DatabaseRemovalOutcome.Removed;
                if (row.Provider == StorageProviderKind.Sqlite) ProjectStorageProvisioner.DeleteSchemaLock(locator.SqliteFile(row));
                row.State = ProjectDatabaseStates.Deleted;
                row.RetiredAt ??= DateTimeOffset.UtcNow;
                row.RetiredReason = outcome == DatabaseRemovalOutcome.Scheduled
                    ? "Removed by the storage cleanup: the project no longer exists; its file was still in use and is deleted at the next start."
                    : "Removed by the storage cleanup: the project no longer exists.";
                await db.SaveChangesAsync(CancellationToken.None);
                return outcome;
            }
            case StorageOrphanKinds.FileWithoutRow:
            {
                // The name was proven to be this installation's; it is resolved inside the project database directory only. Its row may have been
                // closed while this process still holds the database open: the removal releases it by file, not by row.
                var path = Path.Combine(locator.SqliteDirectory, Path.GetFileName(orphan.Location));
                return await SqliteDatabaseFiles.RemoveAsync(path, pool, locator, logger, schedule);
            }
            case StorageOrphanKinds.DatabaseWithoutRow:
            {
                var connector = await connectors.GetSettingsAsync(ConnectorTypes.PostgreSql, cancellationToken)
                                ?? throw new InvalidOperationException(ServiceMessages.StoragePostgresNotConfigured);
                // A store this process still has open on it (its row was closed) is closed first: its pool would only hold dead connections.
                await pool.ClosePostgresDatabaseAsync(orphan.Location);
                await connectors.Driver(ConnectorTypes.PostgreSql).DropDatabaseAsync(connector, orphan.Location, CancellationToken.None);
                return DatabaseRemovalOutcome.Removed;
            }
            default:
                throw new ArgumentException(ServiceMessages.Format(ServiceMessages.StorageCleanupUnknown, orphan.Key));
        }
    }

    /// <summary>
    /// At startup: deletes the SQLite databases marked for deletion (<see cref="SqliteDatabaseFiles.PendingSuffix"/>: a file that was still in
    /// use when the storage cleanup or a project deletion removed it, or a removal that was interrupted); nothing has opened them yet. A marker
    /// next to a database an existing project still uses is stale: only the marker is removed. Each deletion is audited
    /// (<see cref="PendingDeletionAction"/>); a file still in use stays marked for the next start.
    /// </summary>
    public async Task<PendingDeletionResult> CompletePendingDeletionsAsync(CancellationToken cancellationToken)
    {
        var directory = locator.SqliteDirectory;
        if (!Directory.Exists(directory)) return new PendingDeletionResult(0, 0, 0);
        if (EngineIndex.EngineIndexFiles.DeleteOrphans(directory) is > 0 and var indexes)
            logger.LogInformation("{Count} search index file(s) of deleted project databases removed at startup", indexes);
        var markers = new DirectoryInfo(directory).EnumerateFiles("*" + SqliteDatabaseFiles.PendingSuffix)
            .Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint)).Select(f => f.Name[..^SqliteDatabaseFiles.PendingSuffix.Length])
            .Where(name => DatabaseNames.SqlitePattern.IsMatch(name)).ToList();
        if (markers.Count == 0) return new PendingDeletionResult(0, 0, 0);
        var projects = (await db.Projects.AsNoTracking().Select(p => p.Id).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var deleting = (await db.ProjectDeletions.AsNoTracking().Where(d => ProjectDeletionStates.Unfinished.Contains(d.State)).Select(d => d.ProjectId)
            .ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        int removed = 0, inUse = 0, stale = 0;
        foreach (var name in markers)
        {
            var path = Path.Combine(directory, name);
            var marker = SqliteDatabaseFiles.ReadPending(path);
            // Never delete a database an existing project still uses (a stale marker): only the marker goes.
            var users = await db.ProjectDatabases.AsNoTracking().Where(d => d.Location == name && d.State != ProjectDatabaseStates.Deleted)
                .Select(d => d.ProjectId).ToListAsync(cancellationToken);
            if (users.Any(p => projects.Contains(p) && !deleting.Contains(p)))
            {
                logger.LogWarning("The deletion mark of {Location} is stale (an existing project uses the database); the database is kept", name);
                SqliteDatabaseFiles.DeletePending(path);
                stale++;
                continue;
            }
            var size = SqliteSize(path);
            var outcome = await SqliteDatabaseFiles.RemoveAsync(path, pool, locator, logger,
                new SqliteDeletionRequest(marker?.RequestedBy ?? "system", marker?.Reason ?? "marked for deletion"));
            var target = users.FirstOrDefault() ?? DatabaseNames.GuessProjectIds(name, StorageProviderKind.Sqlite).FirstOrDefault() ?? name;
            var requested = marker is null ? "" : $" (marked {marker.RequestedAt:u} by {marker.RequestedBy}: {marker.Reason})";
            if (outcome == DatabaseRemovalOutcome.Removed)
            {
                removed++;
                await audit.WriteAsync(new AuditEvent
                {
                    Action = PendingDeletionAction, Target = target,
                    Details = $"sqlite {name}" + (size is { } bytes ? $" ({ProjectStorageRemoval.FormatSize(bytes)})" : "") + $": marked for deletion → removed at startup{requested}",
                }, CancellationToken.None);
                usage?.Count("feature", PendingRemovedUsageKey);
            }
            else
            {
                inUse++;
                await audit.WriteAsync(new AuditEvent
                {
                    Action = PendingDeletionAction, Target = target, Success = false,
                    Details = $"sqlite {name}: still in use at startup ({string.Join(", ", SqliteDatabaseFiles.Existing(path).Select(Path.GetFileName))}); " +
                              $"it stays marked for the next start{requested}",
                }, CancellationToken.None);
            }
        }
        if (removed + inUse + stale > 0) catalog.Invalidate();
        return new PendingDeletionResult(removed, inUse, stale);
    }

    /// <summary>SQLite database file names in the project database directory (a .db file, or the companions of a .db file that is gone).</summary>
    private IEnumerable<string> SqliteGroups()
    {
        var directory = locator.SqliteDirectory;
        if (!Directory.Exists(directory)) return [];
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var info in new DirectoryInfo(directory).EnumerateFiles())
        {
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            var name = info.Name;
            foreach (var suffix in SqliteDatabaseFiles.GroupSuffixes)
                if (name.EndsWith(suffix, StringComparison.Ordinal)) name = name[..^suffix.Length];
            if (DatabaseNames.SqlitePattern.IsMatch(name)) names.Add(name);
        }
        return names;
    }

    /// <summary>Files written within this time are not reported (a project may be being created).</summary>
    public static TimeSpan RecentFileGrace { get; set; } = TimeSpan.FromMinutes(10);

    private bool IsRecent(string file) => LastWrite(Path.Combine(locator.SqliteDirectory, file)) is { } written && DateTimeOffset.UtcNow - written < RecentFileGrace;

    private async Task<(bool Exists, long? Size)> ProbeAsync(ProjectDatabase row, List<string> warnings, CancellationToken cancellationToken)
    {
        if (row.Provider == StorageProviderKind.Sqlite)
        {
            var path = locator.SqliteFile(row);
            return (new[] { path }.Concat(SqliteCompanions.Select(s => path + s)).Any(File.Exists), SqliteSize(path));
        }
        try
        {
            var (connector, driver) = await locator.ConnectorAsync(row, cancellationToken);
            if (!await driver.DatabaseExistsAsync(connector, row.Location, cancellationToken)) return (false, null);
            var sizes = await driver.GetDatabaseSizesAsync(connector, [row.Location], cancellationToken);
            return (true, sizes.TryGetValue(row.Location, out var size) ? size : null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "The PostgreSQL database {Location} could not be checked", row.Location);
            if (!warnings.Contains(ServiceMessages.StorageCleanupPostgresPartial)) warnings.Add(ServiceMessages.StorageCleanupPostgresPartial);
            return (true, null);
        }
    }

    private static long? SqliteSize(string path)
    {
        long total = 0;
        var any = false;
        foreach (var file in new[] { path, path + "-wal" }.Where(File.Exists))
        {
            total += new FileInfo(file).Length;
            any = true;
        }
        return any ? total : null;
    }

    private static DateTimeOffset? LastWrite(string path) =>
        File.Exists(path) ? new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero)
        : SqliteCompanions.Select(s => path + s).Where(File.Exists).Select(f => (DateTimeOffset?)new DateTimeOffset(File.GetLastWriteTimeUtc(f), TimeSpan.Zero)).Max();
}

/// <summary>
/// At startup (web host): resumes project deletions that a stop interrupted, then checks for leftover project databases. Leftovers are logged
/// and raised as one administrator notification (<c>storage.cleanup_needed</c>, linked to Administration → Database connections), which
/// resolves itself when a later check finds nothing.
/// </summary>
public sealed class StorageSelfCheckService(IServiceScopeFactory scopeFactory, ILogger<StorageSelfCheckService> logger) : BackgroundService
{
    public const string NotificationKey = "system:" + NotificationKinds.StorageCleanupNeeded;

    /// <summary>Delay after the start (the server answers first).</summary>
    public static TimeSpan StartDelay { get; set; } = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartDelay, stoppingToken);
            await RunAsync(scopeFactory, logger, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The storage self-check failed");
        }
    }

    /// <summary>Resumes unfinished deletions and evaluates the leftovers; returns the report.</summary>
    public static async Task<StorageCleanupReport> RunAsync(IServiceScopeFactory scopeFactory, ILogger logger, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        // Files that were still in use when they were removed (or whose removal was interrupted) go first: nothing has opened them yet.
        var pending = await scope.ServiceProvider.GetRequiredService<ProjectStorageCleanupService>().CompletePendingDeletionsAsync(cancellationToken);
        if (pending.Removed + pending.StillInUse > 0)
            logger.LogWarning("{Removed} project database(s) marked for deletion removed at startup, {InUse} still in use (retried at the next start)",
                pending.Removed, pending.StillInUse);
        var resumed = await scope.ServiceProvider.GetRequiredService<ProjectService>().ResumeDeletionsAsync(cancellationToken);
        if (resumed > 0) logger.LogWarning("{Count} unfinished project deletion(s) resumed", resumed);
        var report = await scope.ServiceProvider.GetRequiredService<ProjectStorageCleanupService>().InspectAsync(cancellationToken);
        await NotifyAsync(scope.ServiceProvider, report, logger, cancellationToken);
        return report;
    }

    /// <summary>Raises (or resolves) the cleanup notification for a report.</summary>
    public static async Task NotifyAsync(IServiceProvider services, StorageCleanupReport report, ILogger logger, CancellationToken cancellationToken)
    {
        var notifications = services.GetRequiredService<NotificationService>();
        var failed = report.UnfinishedDeletions.Where(d => d.State == ProjectDeletionStates.Failed).ToList();
        if (report.Orphans.Count == 0 && failed.Count == 0)
        {
            await notifications.ResolveAsync(NotificationKey, new HashSet<string>(StringComparer.Ordinal), cancellationToken);
            return;
        }
        var bytes = report.Orphans.Sum(o => o.SizeBytes ?? 0);
        logger.LogWarning("Storage self-check: {Orphans} leftover project database(s) ({Size}): {Locations}; {Failed} failed project deletion(s). " +
                          "Remove them under Administration → Database connections → Storage cleanup or with 'contextindex storage orphans-remove'.",
            report.Orphans.Count, ProjectStorageRemoval.FormatSize(bytes), string.Join(", ", report.Orphans.Select(o => $"{o.Provider} {o.Location}")), failed.Count);
        var count = (report.Orphans.Count + failed.Count).ToString(System.Globalization.CultureInfo.InvariantCulture);
        await notifications.RaiseAsync(NotificationKey, NotificationKinds.StorageCleanupNeeded, "warning", "Leftover project databases need a cleanup",
            $"{count} leftover project database(s) or unfinished project deletion(s) ({ProjectStorageRemoval.FormatSize(bytes)}). Review them under Administration → " +
            "Database connections → Storage cleanup.", null, [count, ProjectStorageRemoval.FormatSize(bytes)], cancellationToken);
    }
}
