using ContextIndex.Core.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>Installation-wide defaults for new project databases (administrator setting).</summary>
public sealed record ProjectStorageDefaults
{
    /// <summary>sqlite, postgresql or shared (compatibility mode, requires <see cref="ProjectStorageOptions.AllowSharedStorage"/>).</summary>
    public string DefaultProvider { get; init; } = ProjectStorageProviders.Sqlite;
}

public static class ProjectStorageProviders
{
    public const string Sqlite = "sqlite";
    public const string PostgreSql = "postgresql";
    public const string Shared = "shared";

    public static readonly IReadOnlyList<string> All = [Sqlite, PostgreSql, Shared];

    public static string? Normalize(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" => null,
        "sqlite" => Sqlite,
        "postgresql" or "postgres" or "pgsql" => PostgreSql,
        "shared" => Shared,
        _ => throw new ArgumentException(ServiceMessages.StorageProviderInvalid),
    };

    public static string For(StorageProviderKind provider) => provider == StorageProviderKind.PostgreSql ? PostgreSql : Sqlite;
}

/// <summary>Reads and writes the storage defaults and the installation id (management database settings).</summary>
public sealed class ProjectStorageSettings(ContextIndexDbContext db)
{
    private const string DefaultsKey = "storage.defaults";
    private const string InstallationKey = "storage.installation-id";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ProjectStorageDefaults> GetDefaultsAsync(CancellationToken cancellationToken)
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == DefaultsKey, cancellationToken);
        return row is null ? new ProjectStorageDefaults() : JsonSerializer.Deserialize<ProjectStorageDefaults>(row.Value, Json) ?? new ProjectStorageDefaults();
    }

    public async Task SaveDefaultsAsync(ProjectStorageDefaults defaults, string actor, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(defaults, Json);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == DefaultsKey, cancellationToken);
        if (row is null) db.Settings.Add(new SettingEntry { Key = DefaultsKey, Value = json, UpdatedBy = actor });
        else
        {
            row.Value = json;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = actor;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>A random id of this installation; part of generated database names, so installations sharing a server never collide.</summary>
    public async Task<string> GetInstallationIdAsync(CancellationToken cancellationToken)
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == InstallationKey, cancellationToken);
        if (row is not null) return row.Value;
        var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        db.Settings.Add(new SettingEntry { Key = InstallationKey, Value = id, UpdatedBy = "system" });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return id;
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return (await db.Settings.AsNoTracking().FirstAsync(s => s.Key == InstallationKey, cancellationToken)).Value;
        }
    }
}

/// <summary>
/// Creates the knowledge database of new projects: a managed SQLite file, or a database on the PostgreSQL connector. When
/// PostgreSQL cannot provision (no profile, server unreachable, authentication, CREATEDB, pgvector, schema privileges) the
/// project is not created; the caller may repeat the request with SQLite after an explicit confirmation, which is audited
/// and recorded on the project. Nothing ever switches databases silently.
/// </summary>
public sealed class ProjectStorageProvisioner(
    ContextIndexDbContext db,
    ContextIndexOptions options,
    ProjectStorageSettings settings,
    DatabaseConnectorService connectors,
    ProjectDatabaseLocator locator,
    StorageCatalog catalog,
    KnowledgeStorePool pool,
    IAuditLog audit,
    ILogger<ProjectStorageProvisioner> logger) : IProjectStorageProvisioner
{
    public async Task<IProvisionedProjectStorage> PrepareAsync(string projectId, string actor, string? actorId, ProjectStorageRequest? request,
        CancellationToken cancellationToken)
    {
        var defaults = await settings.GetDefaultsAsync(cancellationToken);
        var provider = ProjectStorageProviders.Normalize(request?.Provider) ?? defaults.DefaultProvider;
        if (request?.FallbackConfirmed == true && provider != ProjectStorageProviders.Sqlite)
            throw new ArgumentException(ServiceMessages.StorageFallbackSqliteOnly);
        switch (provider)
        {
            case ProjectStorageProviders.Shared:
                if (!options.Storage.AllowSharedStorage)
                    throw new ArgumentException(ServiceMessages.StorageSharedNotAllowed);
                return new SharedStorage(projectId, catalog.SharedProvider, this, actor, actorId);
            case ProjectStorageProviders.PostgreSql:
                return await PreparePostgresAsync(projectId, actor, cancellationToken);
            default:
                return await PrepareSqliteAsync(projectId, actor, request?.FallbackConfirmed == true ? Clip(request.FallbackReason, 1000) ?? "PostgreSQL was unavailable." : null,
                    cancellationToken);
        }
    }

    private async Task<IProvisionedProjectStorage> PrepareSqliteAsync(string projectId, string actor, string? fallbackReason, CancellationToken cancellationToken)
    {
        var installation = await settings.GetInstallationIdAsync(cancellationToken);
        var generation = await db.ProjectDatabases.CountAsync(d => d.ProjectId == projectId, cancellationToken) + 1;
        var row = new ProjectDatabase
        {
            ProjectId = projectId, Provider = StorageProviderKind.Sqlite, CreatedBy = actor, FallbackReason = fallbackReason,
            Location = DatabaseNames.SqliteFile(installation, projectId, generation),
        };
        await AddWithSlotAsync(row, cancellationToken);
        try
        {
            await using var store = await locator.CreateStoreAsync(row, cancellationToken);
            await store.InitializeAsync(cancellationToken);
            row.SchemaVersion = KnowledgeSchemaVersion.Current;
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await MarkFailedAsync(row, ex);
            throw new InvalidOperationException(ServiceMessages.StorageSqliteCreateFailed);
        }
        return new DedicatedStorage(row, this);
    }

    private async Task<IProvisionedProjectStorage> PreparePostgresAsync(string projectId, string actor, CancellationToken cancellationToken)
    {
        if (!locator.IsAvailable(StorageProviderKind.PostgreSql) || !connectors.IsSupported(ConnectorTypes.PostgreSql))
            throw Unavailable([ServiceMessages.StoragePostgresNotInBuild]);
        var profile = await db.DatabaseConnectors.AsNoTracking().FirstOrDefaultAsync(c => c.ConnectorType == ConnectorTypes.PostgreSql, cancellationToken);
        if (profile is null) throw Unavailable([ServiceMessages.StoragePostgresNotConfigured]);
        var connector = connectors.ToSettings(profile);
        var driver = connectors.Driver(ConnectorTypes.PostgreSql);
        var report = await driver.TestAsync(connector, new ConnectorTestOptions(), cancellationToken);
        if (!report.CanProvision)
        {
            var problems = report.BlockingProblems();
            throw Unavailable(problems.Count > 0 ? problems : [ServiceMessages.StoragePostgresNotVerified]);
        }
        var installation = await settings.GetInstallationIdAsync(cancellationToken);
        var generation = await db.ProjectDatabases.CountAsync(d => d.ProjectId == projectId, cancellationToken) + 1;
        string name;
        for (var attempt = 0; ; attempt++)
        {
            name = DatabaseNames.PostgresDatabase(installation, projectId, generation + attempt);
            if (!await db.ProjectDatabases.AnyAsync(d => d.Provider == StorageProviderKind.PostgreSql && d.Location == name, cancellationToken)
                && !await driver.DatabaseExistsAsync(connector, name, cancellationToken)) break;
            if (attempt > 20) throw Unavailable([ServiceMessages.StorageNoFreeName]);
        }
        var row = new ProjectDatabase
        {
            ProjectId = projectId, Provider = StorageProviderKind.PostgreSql, ConnectorId = profile.Id, Location = name, CreatedBy = actor,
        };
        await AddWithSlotAsync(row, cancellationToken);
        try
        {
            await driver.ProvisionDatabaseAsync(connector, name, cancellationToken);
            row.SchemaVersion = KnowledgeSchemaVersion.Current;
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await MarkFailedAsync(row, ex);
            var reason = ex is System.Data.Common.DbException or InvalidOperationException or ArgumentException ? ex.Message : ex.GetType().Name;
            throw Unavailable([ServiceMessages.Format(ServiceMessages.StorageProvisioningFailed, reason)]);
        }
        return new DedicatedStorage(row, this);
    }

    private static StorageProvisioningUnavailableException Unavailable(IReadOnlyList<string> reasons) =>
        new(ServiceMessages.StorageProvisioningUnavailable, reasons, StorageProviderKind.Sqlite);

    /// <summary>Inserts the row with the next free slot (unique index; retried when another request took the slot).</summary>
    internal async Task AddWithSlotAsync(ProjectDatabase row, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var max = await db.ProjectDatabases.Select(d => (int?)d.Slot).MaxAsync(cancellationToken) ?? 0;
            row.Slot = max + 1;
            if (row.Slot > KnowledgeIds.MaxSlot) throw new InvalidOperationException(ServiceMessages.StorageMaxDatabases);
            db.ProjectDatabases.Add(row);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateException) when (attempt < 5)
            {
                db.Entry(row).State = EntityState.Detached;
            }
        }
    }

    private async Task MarkFailedAsync(ProjectDatabase row, Exception ex)
    {
        logger.LogWarning(ex, "Provisioning the {Provider} database of project {Project} failed", row.Provider, row.ProjectId);
        row.State = ProjectDatabaseStates.Failed;
        row.RetiredAt = DateTimeOffset.UtcNow;
        row.RetiredReason = "Provisioning failed.";
        await db.SaveChangesAsync(CancellationToken.None);
        if (row.Provider == StorageProviderKind.Sqlite) TryDeleteSqlite(locator.SqliteFile(row));
        catalog.Invalidate();
    }

    internal static void TryDeleteSqlite(string file)
    {
        foreach (var path in new[] { file, file + "-wal", file + "-shm" })
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    public async Task OnProjectDeletedAsync(string projectId, string actor, CancellationToken cancellationToken)
    {
        var rows = await db.ProjectDatabases.Where(d => d.ProjectId == projectId &&
                (d.State == ProjectDatabaseStates.Active || d.State == ProjectDatabaseStates.Provisioning || d.State == ProjectDatabaseStates.Preparing))
            .ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            row.State = ProjectDatabaseStates.Retired;
            row.RetiredAt = DateTimeOffset.UtcNow;
            row.RetiredReason = "The project was deleted.";
            await pool.CloseAsync(row.Id);
        }
        if (rows.Count == 0) return;
        await db.SaveChangesAsync(cancellationToken);
        catalog.Invalidate();
        await audit.WriteAsync(new AuditEvent
        {
            Actor = actor, Action = "project.storage.retired", Target = projectId,
            Details = $"{rows.Count} project database(s) retired after the project was deleted; they are kept until an administrator removes them.",
        }, cancellationToken);
    }

    private IAuditLog Audit => audit;

    private static string? Clip(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().Length <= max ? value.Trim() : value.Trim()[..max];

    private async Task ActivateAsync(ProjectDatabase row, CancellationToken cancellationToken)
    {
        row.State = ProjectDatabaseStates.Active;
        row.ActivatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        catalog.Invalidate();
        await audit.WriteAsync(new AuditEvent
        {
            Actor = row.CreatedBy ?? "system", Action = "project.storage.provisioned", Target = row.ProjectId,
            Details = $"{ProjectStorageProviders.For(row.Provider)} database {row.Location} (slot {row.Slot})" +
                      (row.FallbackReason is null ? "" : "; SQLite chosen after an explicitly confirmed fallback from PostgreSQL: " + row.FallbackReason),
        }, cancellationToken);
        if (row.FallbackReason is not null)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = row.CreatedBy ?? "system", Action = "project.storage.fallback-confirmed", Target = row.ProjectId, Details = Clip(row.FallbackReason, 2000),
            }, cancellationToken);
        }
    }

    private async Task AbortAsync(ProjectDatabase row)
    {
        try
        {
            await pool.CloseAsync(row.Id);
            if (row.Provider == StorageProviderKind.Sqlite) TryDeleteSqlite(locator.SqliteFile(row));
            else
            {
                var (connector, driver) = await locator.ConnectorAsync(row, CancellationToken.None);
                await driver.DropDatabaseAsync(connector, row.Location, CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Removing the unused database of project {Project} failed", row.ProjectId);
        }
        row.State = ProjectDatabaseStates.Failed;
        row.RetiredAt = DateTimeOffset.UtcNow;
        row.RetiredReason = "The project was not created.";
        await db.SaveChangesAsync(CancellationToken.None);
        catalog.Invalidate();
    }

    private sealed class DedicatedStorage(ProjectDatabase row, ProjectStorageProvisioner owner) : IProvisionedProjectStorage
    {
        public ProjectStorageInfo Info => new()
        {
            ProjectId = row.ProjectId, Provider = row.Provider, Layout = StorageLayout.Dedicated, StorageId = row.Id, FallbackReason = row.FallbackReason,
        };

        public Task CommitAsync(CancellationToken cancellationToken) => owner.ActivateAsync(row, cancellationToken);

        public Task AbortAsync(CancellationToken cancellationToken) => owner.AbortAsync(row);
    }

    private sealed class SharedStorage(string projectId, StorageProviderKind provider, ProjectStorageProvisioner owner, string actor, string? actorId)
        : IProvisionedProjectStorage
    {
        public ProjectStorageInfo Info => new() { ProjectId = projectId, Provider = provider, Layout = StorageLayout.Shared };

        public Task CommitAsync(CancellationToken cancellationToken) => owner.Audit.WriteAsync(new AuditEvent
        {
            Actor = actor, ActorId = actorId, Action = "project.storage.shared", Target = projectId,
            Details = "Created in the shared knowledge database (compatibility mode).",
        }, cancellationToken);

        public Task AbortAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

/// <summary>
/// Version of the knowledge schema created in project databases (kn_meta schema_version). Raise it together with a new step in
/// <c>SqliteKnowledgeSchema.Steps</c> AND <c>PostgresKnowledgeSchema.Steps</c> (tests check that all three agree); never edit the frozen
/// version-1 DDL (docs/UPGRADING.md, "Adding a schema change").
/// </summary>
public static class KnowledgeSchemaVersion
{
    /// <summary>
    /// 2: PostgreSQL keyword search with the SQLite store's tokenization and BM25 (<c>kn_chunks.search_vector</c>).
    /// 3: covering indexes for the project statistics (documents per kind, relations per certainty).
    /// </summary>
    public const int Current = 3;
}

/// <summary>One knowledge schema upgrade: SQL that turns version <see cref="FromVersion"/> into <c>FromVersion + 1</c> (run in a transaction).</summary>
/// <param name="RequiresBackup">
/// False for a step that cannot lose data: it records a new version or only adds derived structures (indexes). SQLite then upgrades
/// without the copy of the database it makes before other upgrades, and PostgreSQL without the operator-confirmed backup.
/// </param>
public sealed record KnowledgeSchemaStep(int FromVersion, string Sql, bool RequiresBackup = true);

public static class KnowledgeSchemaMessages
{
    public static string Newer(string database, int found, int supported) =>
        $"The knowledge database {database} has schema version {found}, written by a newer ContextIndex version; this version supports up to " +
        $"{supported}. Downgrading is not supported: install the newer version again or restore the backup made before the upgrade (docs/UPGRADING.md).";

    public static string Invalid(string database, string? value) =>
        $"The knowledge database {database} has invalid schema version metadata (kn_meta.schema_version = '{value ?? "missing"}'). " +
        "It was not modified. Restore it from a backup or rebuild the project's knowledge (Change database → Reindex).";

    public static string UpgradeNotAllowed(string database, int found, int current) =>
        $"The knowledge database {database} has schema version {found} and needs an upgrade to version {current}. This process does not upgrade " +
        "databases: start the web host or run 'contextindex migrate'.";

    public static string UpgradeNeedsBackup(string database, int found, int current) =>
        $"The PostgreSQL knowledge database {database} needs an upgrade from schema version {found} to {current}. ContextIndex cannot back up " +
        "PostgreSQL databases: back it up (pg_dump -Fc) and run 'contextindex migrate --confirm-backup'.";
}

/// <summary>Deterministic, collision-resistant names for project databases (never derived from unchecked user input).</summary>
public static class DatabaseNames
{
    public static string Slug(string projectId, int max)
    {
        var builder = new StringBuilder();
        foreach (var c in projectId.ToLowerInvariant())
        {
            if (builder.Length >= max) break;
            builder.Append(c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '_');
        }
        return builder.Length == 0 ? "project" : builder.ToString().Trim('_') is { Length: > 0 } trimmed ? trimmed : "project";
    }

    private static string Hash(string installationId, string projectId, int generation, int length) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{installationId}:{projectId}:{generation}")))[..length];

    /// <summary>e.g. <c>orders-api-3f2a9c1b.db</c>.</summary>
    public static string SqliteFile(string installationId, string projectId, int generation) =>
        $"{Slug(projectId, 40).Replace('_', '-')}-{Hash(installationId, projectId, generation, 8)}.db";

    /// <summary>e.g. <c>ci_orders_api_3f2a9c1b07</c> (at most 63 characters, only <c>[a-z0-9_]</c>).</summary>
    public static string PostgresDatabase(string installationId, string projectId, int generation) =>
        $"ci_{Slug(projectId, 40)}_{Hash(installationId, projectId, generation, 10)}";
}
