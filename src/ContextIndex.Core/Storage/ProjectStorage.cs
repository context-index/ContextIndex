// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Storage;

/// <summary>Database engine that holds a project's knowledge.</summary>
public enum StorageProviderKind { Sqlite = 0, PostgreSql = 1 }

/// <summary>
/// <see cref="Shared"/>: the knowledge tables of the management database, shared by every project without a dedicated
/// database (installations created before per-project databases, or the optional compatibility mode).
/// <see cref="Dedicated"/>: an independent database per project (managed SQLite file or PostgreSQL database).
/// </summary>
public enum StorageLayout { Shared = 0, Dedicated = 1 }

/// <summary>Where a project's knowledge lives. Safe to show to every reader of the project (no paths, hosts or credentials).</summary>
public sealed record ProjectStorageInfo
{
    public required string ProjectId { get; init; }
    public StorageProviderKind Provider { get; init; }
    public StorageLayout Layout { get; init; }
    /// <summary>The dedicated database assignment; null for the shared database.</summary>
    public Guid? StorageId { get; init; }
    /// <summary>active | provisioning | unavailable.</summary>
    public string State { get; init; } = ProjectStorageStates.Active;
    /// <summary>Set when the project was placed on SQLite after an explicitly confirmed fallback from PostgreSQL.</summary>
    public string? FallbackReason { get; init; }

    /// <summary>Stable machine-readable label: sqlite, postgresql, shared-sqlite or shared-postgresql.</summary>
    public string Label => ProjectStorageLabels.For(Provider, Layout);
}

public static class ProjectStorageStates
{
    public const string Active = "active";
    public const string Provisioning = "provisioning";
    public const string Unavailable = "unavailable";
}

public static class ProjectStorageLabels
{
    public const string Sqlite = "sqlite";
    public const string PostgreSql = "postgresql";
    public const string SharedSqlite = "shared-sqlite";
    public const string SharedPostgreSql = "shared-postgresql";

    public static string For(StorageProviderKind provider, StorageLayout layout) => (provider, layout) switch
    {
        (StorageProviderKind.PostgreSql, StorageLayout.Dedicated) => PostgreSql,
        (StorageProviderKind.PostgreSql, StorageLayout.Shared) => SharedPostgreSql,
        (StorageProviderKind.Sqlite, StorageLayout.Shared) => SharedSqlite,
        _ => Sqlite,
    };
}

/// <summary>Resolves the storage of projects (cached; reflects assignment changes immediately in this process).</summary>
public interface IProjectStorageDirectory
{
    Task<ProjectStorageInfo> GetAsync(string projectId, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<string, ProjectStorageInfo>> GetManyAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken);
}

/// <summary>A physical knowledge database (the shared tables of the management database, or one project database).</summary>
public interface IKnowledgeStore : IKnowledgeIndexWriter, IKnowledgeIndexReader, IKnowledgeSchemaInitializer, IKnowledgeTransfer, IAsyncDisposable
{
    /// <summary>
    /// All entity keys, relation endpoint keys and lower-cased entity names of the database, or null when there are more than
    /// <paramref name="maxKeys"/> (federated lookups skip databases that cannot contain a requested key or name).
    /// </summary>
    Task<KnowledgeKeyDigest?> GetKeyDigestAsync(int maxKeys, CancellationToken cancellationToken);

    /// <summary>Closes idle pooled connections (server-side connection budget); the store stays usable.</summary>
    ValueTask ReleaseIdleConnectionsAsync() => ValueTask.CompletedTask;
}

/// <param name="Generation">The database's change counter when the digest was read.</param>
public sealed record KnowledgeKeyDigest(long Generation, IReadOnlySet<string> Keys, IReadOnlySet<string> Names);

/// <summary>A project that could not be queried during a federated read, with a message that is safe to show to the caller.</summary>
public sealed record ProjectFailure(string ProjectId, string Reason);

/// <summary>
/// Opt-in partial-result mode for federated reads: when a request carries a collector, projects whose database fails or
/// times out are recorded here and the remaining projects still answer. Without a collector the first failure is thrown.
/// </summary>
public sealed class PartialFailureCollector
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, string> failures = new(StringComparer.Ordinal);

    public void Add(IEnumerable<string> projectIds, string reason)
    {
        lock (gate)
        {
            foreach (var id in projectIds) failures.TryAdd(id, reason);
        }
    }

    public IReadOnlyList<ProjectFailure> Failures
    {
        get
        {
            lock (gate) return failures.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => new ProjectFailure(f.Key, f.Value)).ToList();
        }
    }

    public bool Contains(string projectId)
    {
        lock (gate) return failures.ContainsKey(projectId);
    }
}

/// <summary>
/// A project's database cannot be used right now (not provisioned yet, server unreachable, authentication failed, …).
/// Never answered by silently switching to another database: an explicit, audited decision is required.
/// </summary>
public sealed class ProjectStorageUnavailableException(string message, string? projectId = null) : InvalidOperationException(message)
{
    public string? ProjectId { get; } = projectId;
}

/// <summary>
/// The requested database provider cannot provision a new project database. The project was not created; the caller may
/// repeat the request with SQLite after an explicit confirmation (<see cref="FallbackProvider"/>).
/// </summary>
public sealed class StorageProvisioningUnavailableException(string message, IReadOnlyList<string> reasons, StorageProviderKind? fallbackProvider)
    : InvalidOperationException(message)
{
    public IReadOnlyList<string> Reasons { get; } = reasons;
    public StorageProviderKind? FallbackProvider { get; } = fallbackProvider;
}

/// <summary>How a new project's knowledge database is chosen. Null fields use the installation defaults.</summary>
public sealed record ProjectStorageRequest
{
    /// <summary>sqlite or postgresql (dedicated databases), or shared (compatibility mode, when enabled).</summary>
    public string? Provider { get; init; }
    /// <summary>True when the administrator explicitly accepted SQLite after PostgreSQL provisioning was unavailable.</summary>
    public bool FallbackConfirmed { get; init; }
    /// <summary>The problem that made the fallback necessary (recorded in the audit trail and on the project).</summary>
    public string? FallbackReason { get; init; }
}

/// <summary>
/// Provisions the knowledge database of a new project before the project row is committed. Implemented by the
/// infrastructure; <see cref="IProvisionedProjectStorage.CommitAsync"/> activates the assignment once the project exists.
/// </summary>
public interface IProjectStorageProvisioner
{
    Task<IProvisionedProjectStorage> PrepareAsync(string projectId, string actor, string? actorId, ProjectStorageRequest? request, CancellationToken cancellationToken);

    /// <summary>
    /// A step of a project deletion: retires every database of the project (it is no longer routed to), then removes them (SQLite files with
    /// their -wal, -shm and .schema.lock files; PostgreSQL databases) and marks them deleted. Idempotent: a database that was already removed is
    /// skipped, so an interrupted deletion can run this again. Throws when a database cannot be removed (it stays retired and is retried).
    /// </summary>
    Task<ProjectStorageRemoval> RemoveProjectStorageAsync(string projectId, CancellationToken cancellationToken);
}

/// <summary>The databases a project deletion removed.</summary>
public sealed record ProjectStorageRemoval(IReadOnlyList<RemovedProjectDatabase> Databases)
{
    public static readonly ProjectStorageRemoval None = new([]);

    /// <summary>"sqlite alpha-3f2a9c1b.db (5.8 GB), postgresql ci_alpha_0a1b2c3d4e" or "no dedicated database".</summary>
    public string Describe() => Databases.Count == 0 ? "no dedicated database"
        : string.Join(", ", Databases.Select(d => $"{d.Provider} {d.Location}" + (d.SizeBytes is { } size ? $" ({FormatSize(size)})" : "") +
                                                  (d.DeletionPending ? " (still in use: deleted at the next start)" : "")));

    public static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 30):0.0} GB"),
        >= 1L << 20 => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 20):0.0} MB"),
        >= 1L << 10 => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 10):0.0} KB"),
        _ => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{bytes} bytes"),
    };
}

/// <param name="Provider">sqlite or postgresql.</param>
/// <param name="Location">The file name or database name.</param>
/// <param name="SizeBytes">The size before removal, when known.</param>
/// <param name="DeletionPending">The file was still in use: it is marked and deleted at the next start of the server.</param>
public sealed record RemovedProjectDatabase(string Provider, string Location, long? SizeBytes, bool DeletionPending = false);

public interface IProvisionedProjectStorage
{
    ProjectStorageInfo Info { get; }
    Task CommitAsync(CancellationToken cancellationToken);
    /// <summary>Removes the newly created, still empty database (the project was not created).</summary>
    Task AbortAsync(CancellationToken cancellationToken);
}
