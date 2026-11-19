using ContextIndex.Core.Text;
using System.Diagnostics;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Indexing.Coordination;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>The database panel of a project. Location and the shared-copy size are only filled for administrators.</summary>
public sealed record ProjectStorageStatus
{
    public required string ProjectId { get; init; }
    /// <summary>sqlite, postgresql, shared-sqlite or shared-postgresql.</summary>
    public required string Storage { get; init; }
    public required string Provider { get; init; }
    public required string Layout { get; init; }
    public required string State { get; init; }
    public bool? Healthy { get; init; }
    public string? HealthMessage { get; init; }
    public DateTimeOffset? LastCheckedAt { get; init; }
    /// <summary>Size of the project database; for the shared database the size of the whole shared database.</summary>
    public long? SizeBytes { get; init; }
    /// <summary>File name or database name (administrators only).</summary>
    public string? Location { get; init; }
    public Guid? DatabaseId { get; init; }
    public string? FallbackReason { get; init; }
    public DateTimeOffset? ActivatedAt { get; init; }
    public int SchemaVersion { get; init; }
    public bool IndexingRunning { get; init; }
    public string? LastIndexStatus { get; init; }
    public DateTimeOffset? LastIndexedAt { get; init; }
    /// <summary>The running or most recent database change.</summary>
    public StorageJobView? Migration { get; init; }
    /// <summary>Documents the project left in the shared tables after it moved to its own database (administrators only).</summary>
    public long? SharedCopyDocuments { get; init; }
}

/// <summary>Health, size and migration status of project databases.</summary>
public sealed class ProjectStorageStatusService(
    ContextIndexDbContext db,
    StorageCatalog catalog,
    SharedKnowledgeStore shared,
    KnowledgeStorePool pool,
    ProjectDatabaseLocator locator,
    IServiceProvider services,
    ILogger<ProjectStorageStatusService> logger)
{
    public async Task<ProjectStorageStatus> GetAsync(AccessScope scope, string projectId, bool check, CancellationToken cancellationToken)
    {
        if (!scope.CanManage(projectId) || !await db.Projects.AnyAsync(p => p.Id == projectId, cancellationToken))
            throw new NotFoundException(ServiceMessages.Format(ServiceMessages.StorageProjectNotManageable, projectId));
        var admin = scope.IsAdministrator && scope.ApiKeyId is null;
        var route = await catalog.RouteAsync(projectId, cancellationToken);
        var info = catalog.Describe(route);
        var row = route.Database is { } active ? await db.ProjectDatabases.FirstOrDefaultAsync(d => d.Id == active.Id, cancellationToken) : null;

        bool? healthy = row?.LastCheckHealthy;
        var message = row?.LastCheckMessage;
        var checkedAt = row?.LastCheckedAt;
        if (check)
        {
            (healthy, message) = await CheckAsync(route, cancellationToken);
            checkedAt = DateTimeOffset.UtcNow;
            if (row is not null)
            {
                row.LastCheckedAt = checkedAt;
                row.LastCheckHealthy = healthy;
                row.LastCheckMessage = message;
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        var job = await db.StorageJobs.AsNoTracking().Where(j => j.ProjectId == projectId).OrderByDescending(j => j.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        var lastRun = await db.IndexRuns.AsNoTracking().Where(r => r.ProjectId == projectId && r.FinishedAt != null)
            .OrderByDescending(r => r.FinishedAt).Select(r => new { r.Status, r.FinishedAt }).FirstOrDefaultAsync(cancellationToken);
        var running = services.GetService<IIndexingCoordinator>()?.IsRunning(projectId) == true
                      || await db.IndexRuns.AnyAsync(r => r.ProjectId == projectId && r.Status == IndexRunStatus.Running, cancellationToken);
        long? sharedCopy = null;
        if (admin && !route.IsShared)
        {
            try
            {
                sharedCopy = (await shared.Store.CountProjectAsync(projectId, cancellationToken)).Documents;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogDebug(ex, "Counting the shared copy of {Project} failed", projectId);
            }
        }
        return new ProjectStorageStatus
        {
            ProjectId = projectId, Storage = info.Label, Provider = ProjectStorageProviders.For(info.Provider), Layout = info.Layout.ToString().ToLowerInvariant(),
            State = info.State, Healthy = healthy, HealthMessage = message, LastCheckedAt = checkedAt,
            SizeBytes = await SizeAsync(route, cancellationToken), Location = admin ? row?.Location : null, DatabaseId = row?.Id,
            FallbackReason = row?.FallbackReason, ActivatedAt = row?.ActivatedAt, SchemaVersion = row?.SchemaVersion ?? KnowledgeSchemaVersion.Current,
            IndexingRunning = running, LastIndexStatus = lastRun?.Status.ToString(), LastIndexedAt = lastRun?.FinishedAt,
            Migration = job is null ? null : StorageJobView.From(job), SharedCopyDocuments = sharedCopy,
        };
    }

    /// <summary>Opens the database and reads it (connection, schema and data access).</summary>
    private async Task<(bool Healthy, string Message)> CheckAsync(StorageRoute route, CancellationToken cancellationToken)
    {
        if (route.UnavailableReason is { } reason) return (false, reason);
        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            if (route.Database is null)
            {
                await shared.Store.GetGenerationAsync(timeout.Token);
            }
            else
            {
                using var lease = await pool.AcquireAsync(route.Database, timeout.Token);
                await lease.Store.GetGenerationAsync(timeout.Token);
            }
            return (true, ServiceMessages.Format(ServiceMessages.StorageHealthy, stopwatch.ElapsedMilliseconds));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (false, ServiceMessages.StorageHealthTimeout);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Health check of the database of {Project} failed", route.ProjectId);
            return (false, ex is ProjectStorageUnavailableException ? ex.Message : ServiceMessages.StorageHealthError);
        }
    }

    private async Task<long?> SizeAsync(StorageRoute route, CancellationToken cancellationToken)
    {
        try
        {
            if (route.Database is null) return (await shared.Store.GetStorageInfoAsync(cancellationToken)).DatabaseSizeBytes;
            if (route.Database.Provider == StorageProviderKind.Sqlite)
            {
                var file = locator.SqliteFile(route.Database);
                if (!File.Exists(file)) return null;
                return new FileInfo(file).Length + (File.Exists(file + "-wal") ? new FileInfo(file + "-wal").Length : 0);
            }
            var (connector, driver) = await locator.ConnectorAsync(route.Database, cancellationToken);
            var sizes = await driver.GetDatabaseSizesAsync(connector, [route.Database.Location], cancellationToken);
            return sizes.TryGetValue(route.Database.Location, out var size) ? size : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Size of the database of {Project} is unavailable", route.ProjectId);
            return null;
        }
    }
}
