using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>What changing a project's database involves, shown before the confirmations.</summary>
public sealed record StorageChangePlan
{
    public required string ProjectId { get; init; }
    public required string ProjectName { get; init; }
    public required ProjectStorageInfo Current { get; init; }
    public required string TargetProvider { get; init; }
    public required string Method { get; init; }
    /// <summary>True when nothing blocks the change.</summary>
    public bool CanStart => Blockers.Count == 0;
    public IReadOnlyList<string> Blockers { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public required KnowledgeCounts Source { get; init; }
    /// <summary>Estimated size of the new database in bytes.</summary>
    public long EstimatedBytes { get; init; }
    /// <summary>Free space where the new SQLite database would be created (null for PostgreSQL).</summary>
    public long? FreeBytes { get; init; }
    /// <summary>Estimated duration; searches keep using the current database meanwhile, indexing of the project waits.</summary>
    public int EstimatedSeconds { get; init; }
    /// <summary>Embedding models whose vectors are carried over (Method B) or recomputed (Method A).</summary>
    public IReadOnlyList<string> EmbeddingModels { get; init; } = [];
}

/// <summary>Starts a migration or reindexing. Both confirmations are required: <see cref="Confirmed"/> and the exact project name.</summary>
public sealed record StorageChangeRequest
{
    /// <summary>sqlite or postgresql (a new dedicated database).</summary>
    public string? TargetProvider { get; init; }
    /// <summary>copy (Method B: migrate existing data) or reindex (Method A: rebuild from the source folders).</summary>
    public string? Method { get; init; }
    /// <summary>First confirmation: the warning was read.</summary>
    public bool Confirmed { get; init; }
    /// <summary>Second confirmation: the project's name, typed by the administrator.</summary>
    public string? ConfirmProjectName { get; init; }
}

public sealed record StorageJobView
{
    public required Guid Id { get; init; }
    public required string ProjectId { get; init; }
    public required string Method { get; init; }
    public required string Status { get; init; }
    public required string TargetProvider { get; init; }
    public Guid? SourceStorageId { get; init; }
    public Guid TargetStorageId { get; init; }
    public int Progress { get; init; }
    public string? Phase { get; init; }
    public string? Message { get; init; }
    public string? Error { get; init; }
    public required string RequestedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }
    public StorageValidationReport? Validation { get; init; }

    public static StorageJobView From(StorageJob job) => new()
    {
        Id = job.Id, ProjectId = job.ProjectId, Method = job.Method, Status = job.Status, TargetProvider = ProjectStorageProviders.For(job.TargetProvider),
        SourceStorageId = job.SourceStorageId, TargetStorageId = job.TargetStorageId, Progress = job.Progress, Phase = job.Phase, Message = job.Message,
        Error = job.Error, RequestedBy = job.RequestedBy, CreatedAt = job.CreatedAt, StartedAt = job.StartedAt, FinishedAt = job.FinishedAt,
        Validation = job.ValidationJson is { Length: > 0 } json ? JsonSerializer.Deserialize<StorageValidationReport>(json, StorageJsonOptions.Default) : null,
    };
}

public sealed record StorageValidationCheck(string Name, bool Passed, string Detail);

public sealed record StorageValidationReport
{
    public required KnowledgeCounts Source { get; init; }
    public required KnowledgeCounts Target { get; init; }
    public IReadOnlyList<StorageValidationCheck> Checks { get; init; } = [];
    public bool Passed => Checks.All(c => c.Passed);
}

/// <summary>One database of a project (current, retired after a migration, or failed), for administrators.</summary>
public sealed record ProjectDatabaseView
{
    public required Guid Id { get; init; }
    public required string ProjectId { get; init; }
    public required string Provider { get; init; }
    public required string State { get; init; }
    /// <summary>File name (SQLite) or database name (PostgreSQL); administrators only.</summary>
    public required string Location { get; init; }
    public int Slot { get; init; }
    public string? FallbackReason { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ActivatedAt { get; init; }
    public DateTimeOffset? RetiredAt { get; init; }
    public string? RetiredReason { get; init; }
    public DateTimeOffset? LastCheckedAt { get; init; }
    public bool? LastCheckHealthy { get; init; }
    public string? LastCheckMessage { get; init; }

    public static ProjectDatabaseView From(ProjectDatabase d) => new()
    {
        Id = d.Id, ProjectId = d.ProjectId, Provider = ProjectStorageProviders.For(d.Provider), State = d.State, Location = d.Location, Slot = d.Slot,
        FallbackReason = d.FallbackReason, CreatedAt = d.CreatedAt, ActivatedAt = d.ActivatedAt, RetiredAt = d.RetiredAt, RetiredReason = d.RetiredReason,
        LastCheckedAt = d.LastCheckedAt, LastCheckHealthy = d.LastCheckHealthy, LastCheckMessage = d.LastCheckMessage,
    };
}

internal static class StorageJsonOptions
{
    public static readonly JsonSerializerOptions Default = new(JsonSerializerDefaults.Web);
}

/// <summary>
/// Changing the database of a project (administrators only): plan with estimates, two confirmations, a new database created
/// next to the current one, a background job (<see cref="StorageJobRunner"/>) that copies or rebuilds the knowledge, validation,
/// an atomic switch and automatic rollback on failure. The original database is never deleted automatically.
/// </summary>
public sealed class StorageJobService(
    ContextIndexDbContext db,
    IProjectsDb projects,
    StorageCatalog catalog,
    SharedKnowledgeStore shared,
    KnowledgeStorePool pool,
    ProjectDatabaseLocator locator,
    DatabaseConnectorService connectors,
    ProjectStorageSettings settings,
    IServiceProvider services,
    IAuditLog audit,
    ILogger<StorageJobService> logger)
{
    private static readonly string[] Targets = [ProjectStorageProviders.Sqlite, ProjectStorageProviders.PostgreSql];

    public async Task<StorageChangePlan> PlanAsync(AccessScope scope, string projectId, string? targetProvider, string? method, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var project = await projects.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken)
            ?? throw new NotFoundException($"Project '{projectId}' was not found.");
        var target = ProjectStorageProviders.Normalize(targetProvider) ?? throw new ArgumentException("Choose the target database provider.");
        if (!Targets.Contains(target)) throw new ArgumentException("The target must be a dedicated SQLite or PostgreSQL database.");
        var chosen = method?.Trim().ToLowerInvariant() ?? StorageJobMethods.Copy;
        if (!StorageJobMethods.All.Contains(chosen)) throw new ArgumentException("The method must be copy (migrate data) or reindex (rebuild from sources).");

        var route = await catalog.RouteAsync(projectId, cancellationToken);
        var current = catalog.Describe(route);
        var blockers = new List<string>();
        var warnings = new List<string>();
        if (route.UnavailableReason is { } unavailable) blockers.Add(unavailable);
        if (await db.StorageJobs.AnyAsync(j => j.ProjectId == projectId && StorageJobStatuses.Open.Contains(j.Status), cancellationToken))
            blockers.Add("Another database change of this project is already running.");

        KnowledgeCounts counts = new();
        long estimated = 0;
        if (route.UnavailableReason is null)
        {
            try
            {
                using var source = await OpenAsync(route.Database, cancellationToken);
                counts = await source.Store.CountProjectAsync(projectId, cancellationToken);
                estimated = await source.Store.EstimateProjectBytesAsync(projectId, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Reading the current database of {Project} failed", projectId);
                if (chosen == StorageJobMethods.Copy) blockers.Add("The current database cannot be read, so its data cannot be copied. Use reindex instead.");
                else warnings.Add("The current database cannot be read; the project will be rebuilt from its source folders.");
            }
        }
        // A conservative estimate: data plus full-text and vector indexes, with headroom.
        estimated = Math.Max(estimated * 2 + 4 * 1024 * 1024, 4 * 1024 * 1024);

        long? free = null;
        if (target == ProjectStorageProviders.Sqlite)
        {
            try
            {
                Directory.CreateDirectory(locator.SqliteDirectory);
                free = new DriveInfo(Path.GetPathRoot(locator.SqliteDirectory)!).AvailableFreeSpace;
                if (free < estimated) blockers.Add($"Not enough free disk space for the new SQLite database (about {Mb(estimated)} MB needed, {Mb(free.Value)} MB free).");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                warnings.Add("The free disk space could not be determined.");
            }
            if (current.Provider == StorageProviderKind.Sqlite && current.Layout == StorageLayout.Dedicated)
                warnings.Add("The project already uses a dedicated SQLite database; the change rebuilds it into a new SQLite file.");
        }
        else
        {
            var report = await connectors.PreflightAsync(ConnectorTypes.PostgreSql, cancellationToken);
            if (report is null) blockers.Add("No PostgreSQL connection is configured (Administration → Database connections).");
            else if (!report.CanProvision) blockers.AddRange(report.BlockingProblems().Select(p => "PostgreSQL: " + p));
            else if (report.Status(ConnectorCheckIds.Tls) != CheckStatus.Verified) warnings.Add("The PostgreSQL connection is not encrypted with TLS.");
        }

        if (chosen == StorageJobMethods.Reindex)
        {
            warnings.Add("Reindexing rebuilds documents, chunks, embeddings and relationships from the source folders. Knowledge that cannot be " +
                         "reproduced from the current sources (files deleted or changed since the last run, history of earlier runs, analyzer state) is not carried over.");
            var folders = await projects.SourceFolders.AsNoTracking().Where(f => f.ProjectId == projectId && f.Enabled).ToListAsync(cancellationToken);
            if (folders.Count == 0) blockers.Add("The project has no enabled source folders to rebuild from.");
        }
        else
        {
            warnings.Add("Copying keeps documents, chunks, facts, relationships, analyzer state and vectors with their identifiers inside the new database. " +
                         "Knowledge ids shown in links or bookmarks change because they include the database slot.");
            if (counts.EmbeddingsByModel.Count > 1)
                warnings.Add($"Vectors of {counts.EmbeddingsByModel.Count} embedding models are copied; vectors of models no longer in use are pruned later.");
        }
        warnings.Add("The current database is kept unchanged until the new one is validated, and is not deleted automatically afterwards.");

        var rows = counts.Documents + counts.Chunks + counts.Sections + counts.Entities + counts.Relations + counts.EmbeddingsByModel.Values.Sum();
        var seconds = chosen == StorageJobMethods.Copy
            ? (int)Math.Max(5, rows / 4000 + 5)
            : await EstimateReindexSecondsAsync(projectId, counts, cancellationToken);
        return new StorageChangePlan
        {
            ProjectId = projectId, ProjectName = project.Name, Current = current, TargetProvider = target, Method = chosen, Blockers = blockers, Warnings = warnings,
            Source = counts, EstimatedBytes = estimated, FreeBytes = free, EstimatedSeconds = seconds, EmbeddingModels = counts.EmbeddingsByModel.Keys.Order().ToList(),
        };
    }

    private async Task<int> EstimateReindexSecondsAsync(string projectId, KnowledgeCounts counts, CancellationToken cancellationToken)
    {
        var last = await services.GetRequiredService<Modules.Indexing.IIndexingDb>().IndexRuns.AsNoTracking()
            .Where(r => r.ProjectId == projectId && r.FullRebuild && r.StartedAt != null && r.FinishedAt != null
                        && (r.Status == IndexRunStatus.Succeeded || r.Status == IndexRunStatus.CompletedWithErrors))
            .OrderByDescending(r => r.QueuedAt).Select(r => new { r.StartedAt, r.FinishedAt }).FirstOrDefaultAsync(cancellationToken);
        if (last is not null) return (int)Math.Max(10, (last.FinishedAt!.Value - last.StartedAt!.Value).TotalSeconds * 1.2);
        return (int)Math.Max(10, counts.Documents / 20 + counts.Chunks / 200);
    }

    /// <summary>Validates both confirmations, creates the new database next to the current one and queues the job.</summary>
    public async Task<StorageJobView> StartAsync(AccessScope scope, string projectId, StorageChangeRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var project = await projects.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken)
            ?? throw new NotFoundException($"Project '{projectId}' was not found.");
        if (!request.Confirmed) throw new ArgumentException("Confirm the warning before changing the database.");
        if (!string.Equals(request.ConfirmProjectName?.Trim(), project.Name, StringComparison.Ordinal))
            throw new ArgumentException("Type the project name exactly to confirm the database change.");
        var plan = await PlanAsync(scope, projectId, request.TargetProvider, request.Method, cancellationToken);
        if (!plan.CanStart) throw new InvalidOperationException("The database cannot be changed: " + string.Join(" ", plan.Blockers));

        var route = await catalog.RouteAsync(projectId, cancellationToken);
        var provider = plan.TargetProvider == ProjectStorageProviders.PostgreSql ? StorageProviderKind.PostgreSql : StorageProviderKind.Sqlite;
        var target = await CreateTargetAsync(projectId, provider, scope.DisplayName, cancellationToken);
        var job = new StorageJob
        {
            ProjectId = projectId, Method = plan.Method, SourceStorageId = route.Database?.Id, TargetStorageId = target.Id, TargetProvider = provider,
            RequestedBy = scope.DisplayName, RequestedById = scope.UserId, Phase = "queued",
            Message = "Waiting to start.", EstimateJson = JsonSerializer.Serialize(plan, StorageJsonOptions.Default),
        };
        db.StorageJobs.Add(job);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The filtered unique index allows one open job per project (also across concurrent requests).
            db.ChangeTracker.Clear();
            await DiscardTargetAsync(target);
            throw new InvalidOperationException("Another database change of this project is already running.");
        }
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.storage.change-started", Target = projectId,
            Details = $"job {job.Id}: {plan.Method} from {plan.Current.Label} to {plan.TargetProvider} ({target.Location}); both confirmations given.",
        }, cancellationToken);
        services.GetService<StorageJobRunner>()?.Enqueue(job.Id);
        return StorageJobView.From(job);
    }

    /// <summary>Creates the destination database (state preparing: not used until the switch).</summary>
    private async Task<ProjectDatabase> CreateTargetAsync(string projectId, StorageProviderKind provider, string actor, CancellationToken cancellationToken)
    {
        var installation = await settings.GetInstallationIdAsync(cancellationToken);
        var generation = await db.ProjectDatabases.CountAsync(d => d.ProjectId == projectId, cancellationToken) + 1;
        var row = new ProjectDatabase { ProjectId = projectId, Provider = provider, State = ProjectDatabaseStates.Preparing, CreatedBy = actor };
        if (provider == StorageProviderKind.Sqlite)
        {
            row.Location = DatabaseNames.SqliteFile(installation, projectId, generation);
            while (File.Exists(locator.SqliteFile(row)) || await db.ProjectDatabases.AnyAsync(d => d.Location == row.Location, cancellationToken))
                row.Location = DatabaseNames.SqliteFile(installation, projectId, ++generation);
        }
        else
        {
            var profile = await db.DatabaseConnectors.AsNoTracking().FirstAsync(c => c.ConnectorType == ConnectorTypes.PostgreSql, cancellationToken);
            row.ConnectorId = profile.Id;
            var connector = connectors.ToSettings(profile);
            var driver = connectors.Driver(ConnectorTypes.PostgreSql);
            row.Location = DatabaseNames.PostgresDatabase(installation, projectId, generation);
            while (await db.ProjectDatabases.AnyAsync(d => d.Location == row.Location, cancellationToken) || await driver.DatabaseExistsAsync(connector, row.Location, cancellationToken))
                row.Location = DatabaseNames.PostgresDatabase(installation, projectId, ++generation);
        }
        var provisioner = services.GetRequiredService<ProjectStorageProvisioner>();
        await provisioner.AddWithSlotAsync(row, cancellationToken);
        try
        {
            if (provider == StorageProviderKind.Sqlite)
            {
                await using var store = await locator.CreateStoreAsync(row, cancellationToken);
                await store.InitializeAsync(cancellationToken);
            }
            else
            {
                var (connector, driver) = await locator.ConnectorAsync(row, cancellationToken);
                await driver.ProvisionDatabaseAsync(connector, row.Location, cancellationToken);
            }
            row.SchemaVersion = KnowledgeSchemaVersion.Current;
            await db.SaveChangesAsync(cancellationToken);
            return row;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Creating the new database of {Project} failed", projectId);
            await DiscardTargetAsync(row);
            throw new InvalidOperationException($"The new {ProjectStorageProviders.For(provider)} database could not be created: " +
                                                (ex is System.Data.Common.DbException or InvalidOperationException ? ex.Message : ex.GetType().Name));
        }
    }

    private async Task DiscardTargetAsync(ProjectDatabase row)
    {
        await StorageJobRunner.DropAsync(row, pool, locator, logger);
        var tracked = await db.ProjectDatabases.FirstOrDefaultAsync(d => d.Id == row.Id, CancellationToken.None);
        if (tracked is null) return;
        tracked.State = ProjectDatabaseStates.Failed;
        tracked.RetiredAt = DateTimeOffset.UtcNow;
        tracked.RetiredReason = "Discarded before the change started.";
        await db.SaveChangesAsync(CancellationToken.None);
    }

    public async Task<IReadOnlyList<StorageJobView>> ListJobsAsync(AccessScope scope, string? projectId, int limit, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var query = db.StorageJobs.AsNoTracking();
        if (!string.IsNullOrEmpty(projectId)) query = query.Where(j => j.ProjectId == projectId);
        var jobs = await query.OrderByDescending(j => j.CreatedAt).Take(Math.Clamp(limit, 1, 200)).ToListAsync(cancellationToken);
        return jobs.Select(StorageJobView.From).ToList();
    }

    public async Task<StorageJobView> GetJobAsync(AccessScope scope, Guid jobId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var job = await db.StorageJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken)
            ?? throw new NotFoundException("The database change was not found.");
        return StorageJobView.From(job);
    }

    /// <summary>All databases of a project (active, retired, failed) for the project's database panel.</summary>
    public async Task<IReadOnlyList<ProjectDatabaseView>> ListDatabasesAsync(AccessScope scope, string? projectId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var query = db.ProjectDatabases.AsNoTracking().Where(d => d.State != ProjectDatabaseStates.Deleted);
        if (!string.IsNullOrEmpty(projectId)) query = query.Where(d => d.ProjectId == projectId);
        return (await query.OrderBy(d => d.ProjectId).ThenByDescending(d => d.CreatedAt).ToListAsync(cancellationToken)).Select(ProjectDatabaseView.From).ToList();
    }

    /// <summary>
    /// Rollback after a completed change: makes a retired database of the project active again (or returns the project to the
    /// shared database when <paramref name="storageId"/> is null). Knowledge indexed since the switch is rebuilt by an indexing run.
    /// </summary>
    public async Task RevertAsync(AccessScope scope, string projectId, Guid? storageId, string? confirmProjectName, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var project = await projects.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken)
            ?? throw new NotFoundException($"Project '{projectId}' was not found.");
        if (!string.Equals(confirmProjectName?.Trim(), project.Name, StringComparison.Ordinal))
            throw new ArgumentException("Type the project name exactly to confirm.");
        if (await db.StorageJobs.AnyAsync(j => j.ProjectId == projectId && StorageJobStatuses.Open.Contains(j.Status), cancellationToken))
            throw new InvalidOperationException("A database change of this project is running.");
        var active = await db.ProjectDatabases.FirstOrDefaultAsync(d => d.ProjectId == projectId && d.State == ProjectDatabaseStates.Active, cancellationToken);
        ProjectDatabase? previous = null;
        if (storageId is { } id)
        {
            previous = await db.ProjectDatabases.FirstOrDefaultAsync(d => d.Id == id && d.ProjectId == projectId, cancellationToken)
                       ?? throw new NotFoundException("The database was not found.");
            if (previous.State != ProjectDatabaseStates.Retired) throw new InvalidOperationException("Only a retired database of the project can be reactivated.");
            if (!await ExistsAsync(previous, cancellationToken)) throw new InvalidOperationException("The retired database no longer exists.");
        }
        else if (active is null) throw new InvalidOperationException("The project already uses the shared database.");

        using var lease = ProjectIndexLease.TryAcquire(services.GetRequiredService<Core.Settings.IDataPaths>(), projectId)
            ?? throw new InvalidOperationException("The project is being indexed; try again when the run has finished.");
        if (active is not null)
        {
            active.State = ProjectDatabaseStates.Retired;
            active.RetiredAt = DateTimeOffset.UtcNow;
            active.RetiredReason = "Replaced by a rollback to an earlier database.";
        }
        // Both rows change in one SaveChanges (one transaction): retire first so the "one active database" index holds.
        await db.SaveChangesAsync(cancellationToken);
        if (previous is not null)
        {
            previous.State = ProjectDatabaseStates.Active;
            previous.ActivatedAt = DateTimeOffset.UtcNow;
            previous.RetiredAt = null;
            previous.RetiredReason = null;
            await db.SaveChangesAsync(cancellationToken);
        }
        catalog.Invalidate();
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.storage.reverted", Target = projectId,
            Details = previous is null ? "Returned to the shared database." : $"Reactivated {ProjectStorageProviders.For(previous.Provider)} database {previous.Location}.",
        }, cancellationToken);
        if (services.GetService<IIndexingCoordinator>() is { } coordinator)
            await coordinator.EnqueueAsync(projectId, IndexTrigger.StorageMigration, false, scope.DisplayName, cancellationToken);
    }

    /// <summary>Permanently removes a retired or failed database (explicit administrator action, confirmed with the project name).</summary>
    public async Task DeleteDatabaseAsync(AccessScope scope, Guid storageId, string? confirmProjectName, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var row = await db.ProjectDatabases.FirstOrDefaultAsync(d => d.Id == storageId, cancellationToken)
                  ?? throw new NotFoundException("The database was not found.");
        if (row.State is not (ProjectDatabaseStates.Retired or ProjectDatabaseStates.Failed))
            throw new InvalidOperationException("Only retired or failed databases can be removed; the active database of a project cannot be deleted.");
        var name = await projects.Projects.AsNoTracking().Where(p => p.Id == row.ProjectId).Select(p => p.Name).FirstOrDefaultAsync(cancellationToken) ?? row.ProjectId;
        if (!string.Equals(confirmProjectName?.Trim(), name, StringComparison.Ordinal)) throw new ArgumentException("Type the project name exactly to confirm.");
        await StorageJobRunner.DropAsync(row, pool, locator, logger, throwOnError: true);
        row.State = ProjectDatabaseStates.Deleted;
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.storage.database-deleted", Target = row.ProjectId,
            Details = $"{ProjectStorageProviders.For(row.Provider)} database {row.Location} removed.",
        }, cancellationToken);
    }

    /// <summary>Removes the rows a project left in the shared tables after it moved to a dedicated database.</summary>
    public async Task PurgeSharedCopyAsync(AccessScope scope, string projectId, string? confirmProjectName, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var project = await projects.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken)
            ?? throw new NotFoundException($"Project '{projectId}' was not found.");
        if (!string.Equals(confirmProjectName?.Trim(), project.Name, StringComparison.Ordinal)) throw new ArgumentException("Type the project name exactly to confirm.");
        var route = await catalog.RouteAsync(projectId, cancellationToken);
        if (route.IsShared) throw new InvalidOperationException("The project still uses the shared database.");
        await shared.Store.DeleteProjectAsync(projectId, cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.storage.shared-copy-removed", Target = projectId,
            Details = "Rows left in the shared knowledge tables after the move to a dedicated database were removed.",
        }, cancellationToken);
    }

    /// <summary>Rows the project still has in the shared tables although it uses a dedicated database (kept after a migration).</summary>
    public async Task<long> CountSharedCopyAsync(string projectId, CancellationToken cancellationToken)
    {
        var route = await catalog.RouteAsync(projectId, cancellationToken);
        if (route.IsShared) return 0;
        return (await shared.Store.CountProjectAsync(projectId, cancellationToken)).Documents;
    }

    private async Task<bool> ExistsAsync(ProjectDatabase row, CancellationToken cancellationToken)
    {
        if (row.Provider == StorageProviderKind.Sqlite) return File.Exists(locator.SqliteFile(row));
        var (connector, driver) = await locator.ConnectorAsync(row, cancellationToken);
        return await driver.DatabaseExistsAsync(connector, row.Location, cancellationToken);
    }

    private async Task<StoreHandle> OpenAsync(ProjectDatabase? database, CancellationToken cancellationToken) =>
        database is null ? new StoreHandle(shared.Store, null) : new StoreHandle(null, await pool.AcquireAsync(database, cancellationToken));

    private static long Mb(long bytes) => bytes / (1024 * 1024);

    internal static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAdministrator || scope.ApiKeyId is not null)
            throw new AccessDeniedException("Administrator permission is required to change project databases.");
    }
}

internal sealed class StoreHandle(IKnowledgeStore? store, StoreLease? lease) : IDisposable
{
    public IKnowledgeStore Store => store ?? lease!.Store;
    public void Dispose() => lease?.Dispose();
}
