using System.Diagnostics;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ContextIndex.Infrastructure.Storage;
using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ContextIndex.Infrastructure.PostgreSql;

/// <summary>
/// The PostgreSQL connector: connection tests (connectivity, authentication, version, TLS, CREATEDB, pgvector, schema and
/// runtime privileges, existing project databases) and provisioning of project databases. Tests never modify the server
/// unless the administrator explicitly authorizes the provisioning probe (a temporary <c>ci_probe_*</c> database).
/// </summary>
public sealed partial class PostgreSqlServerConnector(ILogger<PostgreSqlServerConnector>? logger = null) : IDatabaseServerConnector
{
    private const int MinimumServerMajorVersion = 13;
    private readonly ILogger logger = (ILogger?)logger ?? NullLogger.Instance;

    public string ConnectorType => ConnectorTypes.PostgreSql;

    [GeneratedRegex("^[a-z0-9_]{1,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeDatabaseName();

    [GeneratedRegex("^ci_[a-z0-9_]{1,60}$", RegexOptions.CultureInvariant)]
    private static partial Regex ManagedDatabaseName();

    public string RuntimeConnectionString(ConnectorSettings settings, string databaseName) =>
        Build(settings, databaseName, runtime: settings.HasRuntimeRole).ConnectionString;

    public string OwnerConnectionString(ConnectorSettings settings, string databaseName) => Build(settings, databaseName, runtime: false).ConnectionString;

    internal static NpgsqlConnectionStringBuilder Build(ConnectorSettings settings, string database, bool runtime, bool pooling = true)
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = settings.Host,
            Port = settings.Port,
            Database = database,
            Username = runtime ? settings.RuntimeUsername : settings.Username,
            Password = runtime ? settings.RuntimePassword : settings.Password,
            Timeout = Math.Clamp(settings.ConnectTimeoutSeconds, 1, 300),
            CommandTimeout = Math.Clamp(settings.CommandTimeoutSeconds, 1, 3600),
            ApplicationName = "ContextIndex",
            Pooling = pooling,
            SslMode = (settings.SslMode, settings.CertificateValidation) switch
            {
                (ConnectorSslModes.Disable, _) => SslMode.Disable,
                (ConnectorSslModes.Require, ConnectorCertificateValidation.Full) => SslMode.VerifyFull,
                (ConnectorSslModes.Require, ConnectorCertificateValidation.CertificateAuthority) => SslMode.VerifyCA,
                (ConnectorSslModes.Require, _) => SslMode.Require,
                _ => SslMode.Prefer,
            },
        };
        if (!string.IsNullOrEmpty(settings.RootCertificatePath)) builder.RootCertificate = settings.RootCertificatePath;
        return builder;
    }

    public async Task<ConnectorTestReport> TestAsync(ConnectorSettings settings, ConnectorTestOptions options, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var checks = new Dictionary<string, ConnectorCheck>(StringComparer.Ordinal);
        void Set(string id, CheckStatus status, string message, string? detail = null) => checks[id] = new ConnectorCheck(id, status, message, detail);
        string? version = null;

        NpgsqlConnection? connection = null;
        try
        {
            connection = await OpenAsync(Build(settings, settings.MaintenanceDatabase, runtime: false, pooling: false), settings, cancellationToken);
            Set(ConnectorCheckIds.Connectivity, CheckStatus.Verified, $"The server {settings.Host}:{settings.Port} accepted the connection.");
            Set(ConnectorCheckIds.Authentication, CheckStatus.Verified, $"Signed in as '{settings.Username}'.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var (connectivity, authentication, tls, message) = Classify(ex, settings);
            Set(ConnectorCheckIds.Connectivity, connectivity, connectivity == CheckStatus.Verified ? $"The server {settings.Host}:{settings.Port} is reachable." : message);
            Set(ConnectorCheckIds.Authentication, authentication, authentication == CheckStatus.Unknown ? "Not tested (the server could not be reached)." : message);
            if (tls is { } tlsStatus) Set(ConnectorCheckIds.Tls, tlsStatus, message);
            logger.LogInformation("PostgreSQL connector test failed for {Server}: {Reason}", settings.ToString(), message);
        }

        if (connection is not null)
        {
            await using (connection)
            {
                version = connection.PostgreSqlVersion.ToString();
                if (connection.PostgreSqlVersion.Major >= MinimumServerMajorVersion)
                    Set(ConnectorCheckIds.ServerVersion, CheckStatus.Verified, $"PostgreSQL {connection.ServerVersion}.");
                else
                    Set(ConnectorCheckIds.ServerVersion, CheckStatus.Failed,
                        $"PostgreSQL {connection.ServerVersion} is not supported; version {MinimumServerMajorVersion} or later is required.");

                await CheckTlsAsync(connection, settings, Set, cancellationToken);
                var role = await connection.QuerySingleAsync<(bool CreateDb, bool Super)>(new CommandDefinition(
                    "SELECT rolcreatedb, rolsuper FROM pg_roles WHERE rolname = current_user", cancellationToken: cancellationToken));
                var canCreate = role.CreateDb || role.Super;
                Set(ConnectorCheckIds.CreateDatabase, canCreate ? CheckStatus.Verified : CheckStatus.NotPermitted,
                    canCreate
                        ? role.Super ? $"'{settings.Username}' is a superuser (a role with only CREATEDB is sufficient and safer)." : $"'{settings.Username}' has the CREATEDB privilege."
                        : $"'{settings.Username}' cannot create databases. Grant it with: ALTER ROLE {QuoteIdentifier(settings.Username)} CREATEDB;");

                var available = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
                    "SELECT default_version FROM pg_available_extensions WHERE name = 'vector'", cancellationToken: cancellationToken));
                if (available is null)
                {
                    Set(ConnectorCheckIds.PgvectorAvailable, CheckStatus.Failed,
                        "The pgvector extension is not installed on the server. Install the pgvector package for this PostgreSQL version.");
                    Set(ConnectorCheckIds.PgvectorInstallable, CheckStatus.Unknown, "Not tested (pgvector is not available).");
                }
                else
                {
                    Set(ConnectorCheckIds.PgvectorAvailable, CheckStatus.Verified, $"pgvector {available} is available.");
                    var trusted = await connection.ExecuteScalarAsync<bool?>(new CommandDefinition(
                        "SELECT trusted FROM pg_available_extension_versions WHERE name = 'vector' AND version = @available",
                        new { available }, cancellationToken: cancellationToken));
                    if (role.Super)
                        Set(ConnectorCheckIds.PgvectorInstallable, CheckStatus.Verified, "Superusers can enable pgvector in new databases.");
                    else if (trusted == true && canCreate)
                        Set(ConnectorCheckIds.PgvectorInstallable, CheckStatus.Verified,
                            "pgvector is a trusted extension: the owner of a new project database can enable it.");
                    else if (canCreate && await VectorInTemplateAsync(settings, cancellationToken) is { } templateVersion)
                        Set(ConnectorCheckIds.PgvectorInstallable, CheckStatus.Verified,
                            $"pgvector {templateVersion} is installed in template1: new project databases inherit it.");
                    else if (trusted == true)
                        Set(ConnectorCheckIds.PgvectorInstallable, CheckStatus.NotPermitted, "pgvector is trusted, but this role cannot create (and own) databases.");
                    else
                        Set(ConnectorCheckIds.PgvectorInstallable, CheckStatus.NotPermitted,
                            "pgvector is not a trusted extension on this server: only a superuser can enable it. Install it into template1 " +
                            "(new databases inherit it) or mark it trusted.");
                }

                Set(ConnectorCheckIds.SchemaPrivileges, canCreate ? CheckStatus.Verified : CheckStatus.NotPermitted,
                    canCreate
                        ? "Project databases are owned by this role, so it can create and migrate their schema."
                        : "Without CREATEDB this role cannot own project databases and their schema.");
            }
        }
        else
        {
            foreach (var id in new[] { ConnectorCheckIds.ServerVersion, ConnectorCheckIds.Tls, ConnectorCheckIds.CreateDatabase, ConnectorCheckIds.PgvectorAvailable,
                         ConnectorCheckIds.PgvectorInstallable, ConnectorCheckIds.SchemaPrivileges })
                if (!checks.ContainsKey(id)) Set(id, CheckStatus.Unknown, "Not tested (no connection).");
        }

        await CheckRuntimeRoleAsync(settings, connection is not null, Set, cancellationToken);
        await CheckProjectDatabasesAsync(settings, options, connection is not null, Set, cancellationToken);
        if (options.AllowProvisioningProbe && checks[ConnectorCheckIds.CreateDatabase].Status == CheckStatus.Verified)
            await ProbeProvisioningAsync(settings, Set, cancellationToken);
        else
            Set(ConnectorCheckIds.ProvisioningProbe, CheckStatus.Unknown, options.AllowProvisioningProbe
                ? "Not run (this role cannot create databases)."
                : "Not run. Authorize the provisioning test to create and remove a temporary database.");

        return new ConnectorTestReport
        {
            Checks = ConnectorCheckIds.All.Where(checks.ContainsKey).Select(id => checks[id]).ToList(),
            ServerVersion = version,
            ElapsedMs = stopwatch.ElapsedMilliseconds,
        };
    }

    /// <summary>The pgvector version installed in template1 (inherited by new databases), or null.</summary>
    private static async Task<string?> VectorInTemplateAsync(ConnectorSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            await using var template = await OpenAsync(Build(settings, "template1", runtime: false, pooling: false), settings, cancellationToken);
            return await template.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT extversion FROM pg_extension WHERE extname = 'vector'", cancellationToken: cancellationToken));
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
        {
            return null;
        }
    }

    private static async Task<NpgsqlConnection> OpenAsync(NpgsqlConnectionStringBuilder builder, ConnectorSettings settings, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(settings.ConnectTimeoutSeconds, 1, 300) + 2));
        var connection = new NpgsqlConnection(builder.ConnectionString);
        try
        {
            await connection.OpenAsync(timeout.Token);
            return connection;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await connection.DisposeAsync();
            throw new TimeoutException($"The server did not respond within {settings.ConnectTimeoutSeconds} seconds.");
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Maps a connection failure to check statuses and an actionable message without secrets.</summary>
    internal static (CheckStatus Connectivity, CheckStatus Authentication, CheckStatus? Tls, string Message) Classify(Exception ex, ConnectorSettings settings)
    {
        var server = $"{settings.Host}:{settings.Port}";
        switch (ex)
        {
            case PostgresException pg when pg.SqlState is PostgresErrorCodes.InvalidPassword or PostgresErrorCodes.InvalidAuthorizationSpecification:
                return (CheckStatus.Verified, CheckStatus.Failed, null,
                    $"Authentication failed for '{settings.Username}': check the user name and password (and pg_hba.conf for this client address).");
            case PostgresException pg when pg.SqlState == PostgresErrorCodes.InvalidCatalogName:
                return (CheckStatus.Verified, CheckStatus.Failed, null,
                    $"The maintenance database '{settings.MaintenanceDatabase}' does not exist on {server}.");
            case PostgresException pg when pg.SqlState is PostgresErrorCodes.TooManyConnections or PostgresErrorCodes.CannotConnectNow:
                return (CheckStatus.Verified, CheckStatus.Unknown, null, $"The server {server} refused new connections ({pg.MessageText}). Try again later.");
            case PostgresException pg:
                return (CheckStatus.Verified, CheckStatus.Failed, null, $"The server rejected the connection: {pg.MessageText}");
            case TimeoutException:
                return (CheckStatus.Failed, CheckStatus.Unknown, null,
                    $"{server} did not respond within {settings.ConnectTimeoutSeconds} seconds. Check host name, port, firewall and that PostgreSQL listens on this address.");
        }
        for (var inner = ex; inner is not null; inner = inner.InnerException)
        {
            switch (inner)
            {
                case AuthenticationException:
                    return (CheckStatus.Verified, CheckStatus.Unknown, CheckStatus.Failed,
                        $"The TLS handshake with {server} failed: the server certificate could not be validated ({settings.CertificateValidation}). " +
                        "Select the issuing root certificate, use a host name that matches the certificate, or relax the validation.");
                case SocketException socket when socket.SocketErrorCode == SocketError.HostNotFound || socket.SocketErrorCode == SocketError.NoData:
                    return (CheckStatus.Failed, CheckStatus.Unknown, null, $"The host name '{settings.Host}' could not be resolved.");
                case SocketException socket when socket.SocketErrorCode == SocketError.ConnectionRefused:
                    return (CheckStatus.Failed, CheckStatus.Unknown, null, $"Connection to {server} was refused: no PostgreSQL server listens on this port.");
                case SocketException socket when socket.SocketErrorCode == SocketError.TimedOut:
                    return (CheckStatus.Failed, CheckStatus.Unknown, null, $"Connection to {server} timed out. Check the firewall and network route.");
                case TimeoutException:
                    return (CheckStatus.Failed, CheckStatus.Unknown, null,
                        $"{server} did not respond within {settings.ConnectTimeoutSeconds} seconds. Check host name, port and firewall.");
            }
            if (inner is NpgsqlException && inner.Message.Contains("SSL", StringComparison.OrdinalIgnoreCase))
                return (CheckStatus.Verified, CheckStatus.Unknown, CheckStatus.Failed,
                    $"TLS could not be negotiated with {server}: {inner.Message} Choose a different TLS mode or enable SSL on the server.");
        }
        return (CheckStatus.Failed, CheckStatus.Unknown, null, $"Could not connect to {server}: {ex.GetType().Name}.");
    }

    private static async Task CheckTlsAsync(NpgsqlConnection connection, ConnectorSettings settings, Action<string, CheckStatus, string, string?> set,
        CancellationToken cancellationToken)
    {
        var info = await connection.QuerySingleOrDefaultAsync<(bool Ssl, string? Version, string? Cipher)>(new CommandDefinition(
            "SELECT ssl, version, cipher FROM pg_stat_ssl WHERE pid = pg_backend_pid()", cancellationToken: cancellationToken));
        if (info.Ssl)
        {
            var validation = settings.SslMode == ConnectorSslModes.Require
                ? settings.CertificateValidation switch
                {
                    ConnectorCertificateValidation.Full => "certificate and host name validated",
                    ConnectorCertificateValidation.CertificateAuthority => "certificate chain validated (host name not checked)",
                    _ => "encrypted, but the server certificate is NOT validated",
                }
                : "encrypted, but the server certificate is NOT validated (TLS mode prefer)";
            set(ConnectorCheckIds.Tls, CheckStatus.Verified, $"{info.Version} ({info.Cipher}); {validation}.", null);
        }
        else
        {
            set(ConnectorCheckIds.Tls, settings.SslMode == ConnectorSslModes.Disable ? CheckStatus.Unknown : CheckStatus.Failed,
                settings.SslMode == ConnectorSslModes.Disable
                    ? "TLS is disabled for this profile: credentials and data travel unencrypted."
                    : "The server did not negotiate TLS: the connection is unencrypted. Enable ssl on the server or use TLS mode require.", null);
        }
    }

    private static async Task CheckRuntimeRoleAsync(ConnectorSettings settings, bool serverReachable, Action<string, CheckStatus, string, string?> set,
        CancellationToken cancellationToken)
    {
        if (!settings.HasRuntimeRole)
        {
            set(ConnectorCheckIds.RuntimeRole, CheckStatus.Unknown,
                "No separate runtime role is configured: the provisioning role also reads and writes project databases.", null);
            return;
        }
        if (!serverReachable)
        {
            set(ConnectorCheckIds.RuntimeRole, CheckStatus.Unknown, "Not tested (no connection).", null);
            return;
        }
        try
        {
            await using var runtime = await OpenAsync(Build(settings, settings.MaintenanceDatabase, runtime: true, pooling: false), settings, cancellationToken);
            var createDb = await runtime.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT rolcreatedb OR rolsuper FROM pg_roles WHERE rolname = current_user", cancellationToken: cancellationToken));
            set(ConnectorCheckIds.RuntimeRole, CheckStatus.Verified, createDb
                ? $"'{settings.RuntimeUsername}' signed in, but it can create databases; a runtime role should not have CREATEDB or superuser."
                : $"'{settings.RuntimeUsername}' signed in and has no database creation privileges (least privilege).", null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var (_, _, _, message) = Classify(ex, settings with { Username = settings.RuntimeUsername! });
            set(ConnectorCheckIds.RuntimeRole, CheckStatus.Failed, message, null);
        }
    }

    private static async Task CheckProjectDatabasesAsync(ConnectorSettings settings, ConnectorTestOptions options, bool serverReachable,
        Action<string, CheckStatus, string, string?> set, CancellationToken cancellationToken)
    {
        if (options.ProjectDatabases.Count == 0)
        {
            set(ConnectorCheckIds.ProjectDatabases, CheckStatus.Unknown, "No project databases use this connector yet.", null);
            return;
        }
        if (!serverReachable)
        {
            set(ConnectorCheckIds.ProjectDatabases, CheckStatus.Unknown, "Not tested (no connection).", null);
            return;
        }
        var failed = new List<string>();
        foreach (var name in options.ProjectDatabases)
        {
            try
            {
                await using var connection = await OpenAsync(Build(settings, name, runtime: settings.HasRuntimeRole, pooling: false), settings, cancellationToken);
                await connection.ExecuteScalarAsync<long>(new CommandDefinition("SELECT COUNT(*) FROM kn_meta", cancellationToken: cancellationToken));
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                failed.Add(name);
            }
        }
        set(ConnectorCheckIds.ProjectDatabases, failed.Count == 0 ? CheckStatus.Verified : CheckStatus.Failed,
            failed.Count == 0
                ? $"All {options.ProjectDatabases.Count} project database(s) are accessible."
                : $"{failed.Count} of {options.ProjectDatabases.Count} project database(s) are not accessible: {string.Join(", ", failed)}.", null);
    }

    /// <summary>Creates a temporary database, enables pgvector, creates and uses a table as the runtime role, and drops it again.</summary>
    private async Task ProbeProvisioningAsync(ConnectorSettings settings, Action<string, CheckStatus, string, string?> set, CancellationToken cancellationToken)
    {
        var name = "ci_probe_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(5));
        try
        {
            await ProvisionCoreAsync(settings, name, "CREATE TABLE ci_probe (id bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, embedding vector(3));",
                "INSERT INTO ci_probe (embedding) VALUES ('[1,2,3]'); SELECT COUNT(*) FROM ci_probe;", cancellationToken);
            set(ConnectorCheckIds.ProvisioningProbe, CheckStatus.Verified,
                "A temporary database was created, pgvector enabled, a table created and used" +
                (settings.HasRuntimeRole ? " by the runtime role" : "") + ", and the database removed again.", null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            set(ConnectorCheckIds.ProvisioningProbe, CheckStatus.Failed, ex is PostgresException pg
                ? $"Provisioning failed: {pg.MessageText}" : $"Provisioning failed: {Classify(ex, settings).Message}", null);
        }
        finally
        {
            try
            {
                await DropDatabaseAsync(settings, name, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not remove the temporary database {Database}", name);
            }
        }
    }

    public Task ProvisionDatabaseAsync(ConnectorSettings settings, string databaseName, CancellationToken cancellationToken) =>
        ProvisionCoreAsync(settings, databaseName, PostgresKnowledgeSchema.V1, "SELECT COUNT(*) FROM kn_documents; " +
            "BEGIN; INSERT INTO kn_meta(key, value) VALUES ('ci-runtime-check', '1') ON CONFLICT (key) DO NOTHING; ROLLBACK;", cancellationToken);

    private async Task ProvisionCoreAsync(ConnectorSettings settings, string databaseName, string schemaSql, string runtimeCheckSql, CancellationToken cancellationToken)
    {
        if (!SafeDatabaseName().IsMatch(databaseName)) throw new ArgumentException("Invalid database name.", nameof(databaseName));
        await using (var admin = await OpenAsync(Build(settings, settings.MaintenanceDatabase, runtime: false, pooling: false), settings, cancellationToken))
        {
            var exists = await admin.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @databaseName)",
                new { databaseName }, cancellationToken: cancellationToken));
            if (exists) throw new InvalidOperationException($"A database named '{databaseName}' already exists on the server.");
            await using var create = new NpgsqlCommand($"CREATE DATABASE {QuoteIdentifier(databaseName)}", admin);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }
        try
        {
            await using (var owner = await OpenAsync(Build(settings, databaseName, runtime: false, pooling: false), settings, cancellationToken))
            {
                await using (var command = new NpgsqlCommand("CREATE EXTENSION IF NOT EXISTS vector;\n" + schemaSql, owner) { CommandTimeout = 0 })
                    await command.ExecuteNonQueryAsync(cancellationToken);
                if (settings.HasRuntimeRole)
                {
                    var role = QuoteIdentifier(settings.RuntimeUsername!);
                    var db = QuoteIdentifier(databaseName);
                    // Only the owner and the runtime role may connect; the runtime role gets data access, no DDL.
                    await using var grants = new NpgsqlCommand($"""
                        REVOKE CONNECT, TEMPORARY ON DATABASE {db} FROM PUBLIC;
                        GRANT CONNECT ON DATABASE {db} TO {role};
                        GRANT USAGE ON SCHEMA public TO {role};
                        GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {role};
                        GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO {role};
                        ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {role};
                        ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO {role};
                        """, owner);
                    await grants.ExecuteNonQueryAsync(cancellationToken);
                }
            }
            // Verify that the runtime connection can read and write.
            await using var runtime = await OpenAsync(Build(settings, databaseName, runtime: settings.HasRuntimeRole, pooling: false), settings, cancellationToken);
            await using var check = new NpgsqlCommand(runtimeCheckSql, runtime);
            await check.ExecuteNonQueryAsync(cancellationToken);
        }
        catch
        {
            try
            {
                await DropDatabaseAsync(settings, databaseName, CancellationToken.None);
            }
            catch (Exception dropError)
            {
                logger.LogWarning(dropError, "Could not remove the incompletely provisioned database {Database}", databaseName);
            }
            throw;
        }
    }

    public async Task<bool> DatabaseExistsAsync(ConnectorSettings settings, string databaseName, CancellationToken cancellationToken)
    {
        await using var admin = await OpenAsync(Build(settings, settings.MaintenanceDatabase, runtime: false, pooling: false), settings, cancellationToken);
        return await admin.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @databaseName)",
            new { databaseName }, cancellationToken: cancellationToken));
    }

    public async Task DropDatabaseAsync(ConnectorSettings settings, string databaseName, CancellationToken cancellationToken)
    {
        // Only databases that ContextIndex names itself can be dropped through the connector.
        if (!ManagedDatabaseName().IsMatch(databaseName)) throw new ArgumentException("Only ContextIndex project databases can be removed.", nameof(databaseName));
        NpgsqlConnection.ClearAllPools();
        await using var admin = await OpenAsync(Build(settings, settings.MaintenanceDatabase, runtime: false, pooling: false), settings, cancellationToken);
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS {QuoteIdentifier(databaseName)} WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, long>> GetDatabaseSizesAsync(ConnectorSettings settings, IReadOnlyCollection<string> databaseNames,
        CancellationToken cancellationToken)
    {
        if (databaseNames.Count == 0) return new Dictionary<string, long>();
        await using var admin = await OpenAsync(Build(settings, settings.MaintenanceDatabase, runtime: false, pooling: false), settings, cancellationToken);
        var rows = await admin.QueryAsync<(string Name, long Size)>(new CommandDefinition(
            "SELECT datname, pg_database_size(datname) FROM pg_database WHERE datname = ANY(@names)",
            new { names = databaseNames.ToArray() }, cancellationToken: cancellationToken));
        return rows.ToDictionary(r => r.Name, r => r.Size, StringComparer.Ordinal);
    }

    internal static string QuoteIdentifier(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
