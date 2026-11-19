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
    /// <summary>Called after a project was deleted: retires its storage assignments (databases are kept until an administrator removes them).</summary>
    Task OnProjectDeletedAsync(string projectId, string actor, CancellationToken cancellationToken);
}

public interface IProvisionedProjectStorage
{
    ProjectStorageInfo Info { get; }
    Task CommitAsync(CancellationToken cancellationToken);
    /// <summary>Removes the newly created, still empty database (the project was not created).</summary>
    Task AbortAsync(CancellationToken cancellationToken);
}
