namespace ContextIndex.Infrastructure.Storage;

/// <summary>
/// Decrypted connector settings. Lives only in server memory for the duration of an operation; never serialized into
/// responses, logs or telemetry (<see cref="ToString"/> is redacted).
/// </summary>
public sealed record ConnectorSettings
{
    public required string Host { get; init; }
    public int Port { get; init; } = 5432;
    public required string Username { get; init; }
    public required string Password { get; init; }
    public string? RuntimeUsername { get; init; }
    public string? RuntimePassword { get; init; }
    public string SslMode { get; init; } = ConnectorSslModes.Prefer;
    public string CertificateValidation { get; init; } = ConnectorCertificateValidation.Full;
    /// <summary>Absolute path of the trusted root certificate (resolved from the certificates directory), or null.</summary>
    public string? RootCertificatePath { get; init; }
    public int ConnectTimeoutSeconds { get; init; } = 15;
    public int CommandTimeoutSeconds { get; init; } = 120;
    public string MaintenanceDatabase { get; init; } = "postgres";

    public bool HasRuntimeRole => !string.IsNullOrWhiteSpace(RuntimeUsername);

    public override string ToString() => $"{Username}@{Host}:{Port} (ssl={SslMode}, validation={CertificateValidation})";
}

/// <summary>Outcome of one connection check.</summary>
public enum CheckStatus
{
    /// <summary>The capability was verified against the server.</summary>
    Verified,
    /// <summary>The server works, but the role lacks the permission.</summary>
    NotPermitted,
    /// <summary>Not tested (an earlier check failed, or the test requires an explicit authorization).</summary>
    Unknown,
    /// <summary>The check failed (unreachable, rejected, unsupported).</summary>
    Failed,
}

public static class ConnectorCheckIds
{
    public const string Connectivity = "connectivity";
    public const string Authentication = "authentication";
    public const string ServerVersion = "server-version";
    public const string Tls = "tls";
    public const string CreateDatabase = "create-database";
    public const string PgvectorAvailable = "pgvector-available";
    public const string PgvectorInstallable = "pgvector-installable";
    public const string SchemaPrivileges = "schema-privileges";
    public const string RuntimeRole = "runtime-role";
    public const string ProjectDatabases = "project-databases";
    public const string ProvisioningProbe = "provisioning-probe";

    public static readonly IReadOnlyList<string> All =
        [Connectivity, Authentication, ServerVersion, Tls, CreateDatabase, PgvectorAvailable, PgvectorInstallable, SchemaPrivileges, RuntimeRole,
         ProjectDatabases, ProvisioningProbe];
}

public sealed record ConnectorCheck(string Id, CheckStatus Status, string Message, string? Detail = null);

/// <summary>Result of a connection test. Contains no secrets and may be returned to administrators and stored.</summary>
public sealed record ConnectorTestReport
{
    public required IReadOnlyList<ConnectorCheck> Checks { get; init; }
    public string? ServerVersion { get; init; }
    public long ElapsedMs { get; init; }
    public DateTimeOffset TestedAt { get; init; } = DateTimeOffset.UtcNow;
    /// <summary>What ran the test (<see cref="ConnectorTestTriggers"/>); null for reports stored before it was recorded.</summary>
    public string? Trigger { get; init; }

    /// <summary>
    /// The provisioning role was signed in and lacks CREATEDB (and superuser). Every project can get its own PostgreSQL database,
    /// so such a profile is never saved for first use, never the default for new projects and never used for provisioning.
    /// </summary>
    public bool LacksCreateDatabase => Status(ConnectorCheckIds.CreateDatabase) == CheckStatus.NotPermitted;

    /// <summary>Everything required to provision new project databases was verified.</summary>
    public bool CanProvision => Status(ConnectorCheckIds.Authentication) == CheckStatus.Verified
                                && Status(ConnectorCheckIds.CreateDatabase) == CheckStatus.Verified
                                && Status(ConnectorCheckIds.PgvectorAvailable) == CheckStatus.Verified
                                && Status(ConnectorCheckIds.PgvectorInstallable) is CheckStatus.Verified
                                && Status(ConnectorCheckIds.ServerVersion) == CheckStatus.Verified
                                && Status(ConnectorCheckIds.RuntimeRole) is not CheckStatus.Failed;

    public bool Reachable => Status(ConnectorCheckIds.Authentication) == CheckStatus.Verified;

    public CheckStatus Status(string id) => Checks.FirstOrDefault(c => c.Id == id)?.Status ?? CheckStatus.Unknown;

    /// <summary>Messages of the checks that block provisioning (for the SQLite fallback explanation).</summary>
    public IReadOnlyList<string> BlockingProblems() => Checks
        .Where(c => c.Status is CheckStatus.Failed or CheckStatus.NotPermitted && c.Id is not ConnectorCheckIds.ProjectDatabases and not ConnectorCheckIds.ProvisioningProbe)
        .Select(c => c.Message).ToList();
}

/// <summary>What ran a connection test (stored with the report as the profile's last check).</summary>
public static class ConnectorTestTriggers
{
    /// <summary>An administrator pressed Test or Re-test.</summary>
    public const string Manual = "manual";
    /// <summary>Saving the profile tested the values before storing them.</summary>
    public const string Save = "save";
    /// <summary>The recurring privilege check (<see cref="DatabaseConnectorHealthMonitor"/>).</summary>
    public const string Scheduled = "scheduled";
}

public sealed record ConnectorTestOptions
{
    /// <summary>
    /// Explicit administrator authorization to create and drop a temporary database (<c>ci_probe_*</c>) to prove that
    /// provisioning, pgvector installation and schema creation work end to end. Without it the server is never modified.
    /// </summary>
    public bool AllowProvisioningProbe { get; init; }
    /// <summary>Existing project databases on this connector to connect to (check 9).</summary>
    public IReadOnlyList<string> ProjectDatabases { get; init; } = [];
}

/// <summary>Driver of an external database server type (implemented by the PostgreSQL provider assembly).</summary>
public interface IDatabaseServerConnector
{
    string ConnectorType { get; }
    Task<ConnectorTestReport> TestAsync(ConnectorSettings settings, ConnectorTestOptions options, CancellationToken cancellationToken);
    /// <summary>Creates the database, enables pgvector, creates the knowledge schema and grants the runtime role data access.</summary>
    Task ProvisionDatabaseAsync(ConnectorSettings settings, string databaseName, CancellationToken cancellationToken);
    Task<bool> DatabaseExistsAsync(ConnectorSettings settings, string databaseName, CancellationToken cancellationToken);
    /// <summary>Drops a database (only used for databases ContextIndex created; never for the management database).</summary>
    Task DropDatabaseAsync(ConnectorSettings settings, string databaseName, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<string, long>> GetDatabaseSizesAsync(ConnectorSettings settings, IReadOnlyCollection<string> databaseNames, CancellationToken cancellationToken);
    /// <summary>Connection string of a project database for the runtime role (or the provisioning role when no runtime role is configured).</summary>
    string RuntimeConnectionString(ConnectorSettings settings, string databaseName);
    /// <summary>Connection string of the schema owner (provisioning role), for DDL.</summary>
    string OwnerConnectionString(ConnectorSettings settings, string databaseName);
}
