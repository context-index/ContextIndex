// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Text;
using System.Data;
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
        PostgresSetupFacts? facts = null;

        NpgsqlConnection? connection = null;
        try
        {
            connection = await OpenAsync(Build(settings, settings.MaintenanceDatabase, runtime: false, pooling: false), settings, cancellationToken);
            Set(ConnectorCheckIds.Connectivity, CheckStatus.Verified, ServiceMessages.Format(ServiceMessages.PgAccepted, $"{settings.Host}:{settings.Port}"));
            Set(ConnectorCheckIds.Authentication, CheckStatus.Verified, ServiceMessages.Format(ServiceMessages.PgSignedIn, settings.Username));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var (connectivity, authentication, tls, message) = Classify(ex, settings);
            Set(ConnectorCheckIds.Connectivity, connectivity, connectivity == CheckStatus.Verified ? ServiceMessages.Format(ServiceMessages.PgReachable, $"{settings.Host}:{settings.Port}") : message);
            // Not signed in: "could not be reached" only when the server was not reached; a TLS failure after reaching it is "no connection".
            Set(ConnectorCheckIds.Authentication, authentication, authentication != CheckStatus.Unknown ? message
                : connectivity == CheckStatus.Verified ? ServiceMessages.PgNotTestedNoConnection : ServiceMessages.PgNotTestedUnreachable);
            if (tls is { } tlsStatus) Set(ConnectorCheckIds.Tls, tlsStatus, message);
            // The log names the kind of failure, decided from the exception alone; the message (it names the role, the server and what the
            // server answered) goes only into the check report shown to administrators.
            logger.LogInformation("PostgreSQL connector test failed for {Server}: {Reason}", settings.ToString(), Failure(ex).Kind);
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
                        ServiceMessages.Format(ServiceMessages.PgVersionUnsupported, connection.ServerVersion, MinimumServerMajorVersion));

                await CheckTlsAsync(connection, settings, Set, cancellationToken);
                facts = await ReadSetupFactsAsync(connection, settings, cancellationToken);
                var role = await connection.QuerySingleAsync<(bool CreateDb, bool Super)>(new CommandDefinition(
                    "SELECT rolcreatedb, rolsuper FROM pg_roles WHERE rolname = current_user", cancellationToken: cancellationToken));
                var canCreate = role.CreateDb || role.Super;
                Set(ConnectorCheckIds.CreateDatabase, canCreate ? CheckStatus.Verified : CheckStatus.NotPermitted,
                    canCreate
                        ? role.Super ? ServiceMessages.Format(ServiceMessages.PgSuperuser, settings.Username) : ServiceMessages.Format(ServiceMessages.PgCreateDb, settings.Username)
                        : ServiceMessages.Format(ServiceMessages.PgNoCreateDb, settings.Username, QuoteIdentifier(settings.Username)));

                var available = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
                    "SELECT default_version FROM pg_available_extensions WHERE name = 'vector'", cancellationToken: cancellationToken));
                if (available is null)
                {
                    Set(ConnectorCheckIds.PgvectorAvailable, CheckStatus.Failed,
                        ServiceMessages.PgVectorMissing);
                    Set(ConnectorCheckIds.PgvectorInstallable, CheckStatus.Unknown, ServiceMessages.PgVectorNotTested);
                }
                else
                {
                    Set(ConnectorCheckIds.PgvectorAvailable, CheckStatus.Verified, ServiceMessages.Format(ServiceMessages.PgVectorAvailable, available));
                    var trusted = await connection.ExecuteScalarAsync<bool?>(new CommandDefinition(
                        "SELECT trusted FROM pg_available_extension_versions WHERE name = 'vector' AND version = @available",
                        new { available }, cancellationToken: cancellationToken));
                    if (role.Super)
                        Set(ConnectorCheckIds.PgvectorInstallable, CheckStatus.Verified, ServiceMessages.PgVectorSuperuser);
                    else if (trusted == true && canCreate)
                        Set(ConnectorCheckIds.PgvectorInstallable, CheckStatus.Verified,
                            ServiceMessages.PgVectorTrusted);
                    else if (canCreate && await VectorInTemplateAsync(settings, cancellationToken) is { } templateVersion)
                        Set(ConnectorCheckIds.PgvectorInstallable, CheckStatus.Verified,
                            ServiceMessages.Format(ServiceMessages.PgVectorTemplate, templateVersion));
                    else if (trusted == true)
                        Set(ConnectorCheckIds.PgvectorInstallable, CheckStatus.NotPermitted, ServiceMessages.PgVectorTrustedNoCreate);
                    else
                        Set(ConnectorCheckIds.PgvectorInstallable, CheckStatus.NotPermitted,
                            ServiceMessages.PgVectorUntrusted);
                }

                Set(ConnectorCheckIds.SchemaPrivileges, canCreate ? CheckStatus.Verified : CheckStatus.NotPermitted,
                    canCreate
                        ? ServiceMessages.PgSchemaOwner
                        : ServiceMessages.PgSchemaNoCreateDb);
            }
        }
        else
        {
            foreach (var id in new[] { ConnectorCheckIds.ServerVersion, ConnectorCheckIds.Tls, ConnectorCheckIds.CreateDatabase, ConnectorCheckIds.PgvectorAvailable,
                         ConnectorCheckIds.PgvectorInstallable, ConnectorCheckIds.SchemaPrivileges })
                if (!checks.ContainsKey(id)) Set(id, CheckStatus.Unknown, ServiceMessages.PgNotTestedNoConnection);
        }

        await CheckRuntimeRoleAsync(settings, connection is not null, Set, cancellationToken);
        await CheckProjectDatabasesAsync(settings, options, connection is not null, Set, cancellationToken);
        if (options.AllowProvisioningProbe && checks[ConnectorCheckIds.CreateDatabase].Status == CheckStatus.Verified)
            await ProbeProvisioningAsync(settings, Set, cancellationToken);
        else
            Set(ConnectorCheckIds.ProvisioningProbe, CheckStatus.Unknown, options.AllowProvisioningProbe
                ? ServiceMessages.PgProbeNoCreateDb
                : ServiceMessages.PgProbeNotAuthorized);

        return new ConnectorTestReport
        {
            Checks = ConnectorCheckIds.All.Where(checks.ContainsKey).Select(id => checks[id]).ToList(),
            ServerVersion = version,
            SetupFacts = facts,
            ElapsedMs = stopwatch.ElapsedMilliseconds,
        };
    }

    /// <summary>
    /// The facts of the pgvector setup guide (read-only). A failure to read them never fails the test: the guide then shows its
    /// generic steps.
    /// </summary>
    private async Task<PostgresSetupFacts?> ReadSetupFactsAsync(NpgsqlConnection connection, ConnectorSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            return await PostgresSetupFactsReader.ReadAsync(connection, settings.Host, settings.Port, async ct =>
            {
                await using var template = await OpenAsync(Build(settings, "template1", runtime: false, pooling: false), settings, ct);
                return await template.ExecuteScalarAsync<string?>(new CommandDefinition(
                    "SELECT extversion FROM pg_extension WHERE extname = 'vector'", cancellationToken: ct));
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException or InvalidOperationException or DataException)
        {
            logger.LogInformation("PostgreSQL setup facts could not be read for {Server}: {Reason}", settings.ToString(), ex.GetType().Name);
            return null;
        }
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
            throw new TimeoutException(ServiceMessages.Format(ServiceMessages.PgTimeoutPlain, settings.ConnectTimeoutSeconds));
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Why a connection failed (<see cref="Failure"/>): decided from the exception alone, so it may be written to logs.</summary>
    internal enum ConnectionFailure
    {
        SignInRejected,
        MaintenanceDatabaseMissing,
        TooManyClients,
        NotAcceptingConnections,
        ServerRejected,
        ListenTimeout,
        TlsHandshake,
        HostUnknown,
        Refused,
        TimedOut,
        ConnectTimeout,
        TlsNotNegotiated,
        CannotConnect,
    }

    /// <summary>
    /// The kind of a connection failure and the exception that shows it (the whole exception, or the inner one that was recognized). Reads
    /// no settings, so the kind contains nothing that was entered.
    /// </summary>
    internal static (ConnectionFailure Kind, Exception Cause) Failure(Exception ex)
    {
        switch (ex)
        {
            case PostgresException pg when pg.SqlState is PostgresErrorCodes.InvalidPassword or PostgresErrorCodes.InvalidAuthorizationSpecification:
                return (ConnectionFailure.SignInRejected, ex);
            case PostgresException pg when pg.SqlState == PostgresErrorCodes.InvalidCatalogName:
                return (ConnectionFailure.MaintenanceDatabaseMissing, ex);
            case PostgresException pg when pg.SqlState == PostgresErrorCodes.TooManyConnections:
                return (ConnectionFailure.TooManyClients, ex);
            case PostgresException pg when pg.SqlState == PostgresErrorCodes.CannotConnectNow:
                return (ConnectionFailure.NotAcceptingConnections, ex);
            case PostgresException:
                return (ConnectionFailure.ServerRejected, ex);
            case TimeoutException:
                return (ConnectionFailure.ListenTimeout, ex);
        }
        for (var inner = ex; inner is not null; inner = inner.InnerException)
        {
            switch (inner)
            {
                case AuthenticationException:
                    return (ConnectionFailure.TlsHandshake, inner);
                case SocketException socket when socket.SocketErrorCode == SocketError.HostNotFound || socket.SocketErrorCode == SocketError.NoData:
                    return (ConnectionFailure.HostUnknown, inner);
                case SocketException socket when socket.SocketErrorCode == SocketError.ConnectionRefused:
                    return (ConnectionFailure.Refused, inner);
                case SocketException socket when socket.SocketErrorCode == SocketError.TimedOut:
                    return (ConnectionFailure.TimedOut, inner);
                case TimeoutException:
                    return (ConnectionFailure.ConnectTimeout, inner);
            }
            if (inner is NpgsqlException && inner.Message.Contains("SSL", StringComparison.OrdinalIgnoreCase))
                return (ConnectionFailure.TlsNotNegotiated, inner);
        }
        return (ConnectionFailure.CannotConnect, ex);
    }

    /// <summary>Maps a connection failure to check statuses and an actionable message without secrets.</summary>
    internal static (CheckStatus Connectivity, CheckStatus Authentication, CheckStatus? Tls, string Message) Classify(Exception ex, ConnectorSettings settings)
    {
        var server = $"{settings.Host}:{settings.Port}";
        var (kind, cause) = Failure(ex);
        return kind switch
        {
            ConnectionFailure.SignInRejected => (CheckStatus.Verified, CheckStatus.Failed, null,
                ServiceMessages.Format(ServiceMessages.PgAuthFailed, settings.Username)),
            ConnectionFailure.MaintenanceDatabaseMissing => (CheckStatus.Verified, CheckStatus.Failed, null,
                ServiceMessages.Format(ServiceMessages.PgMaintenanceMissing, settings.MaintenanceDatabase, server)),
            // Reached, but no session: the sign-in fails (and blocks provisioning) with an explanation instead of the server's English text.
            ConnectionFailure.TooManyClients => (CheckStatus.Verified, CheckStatus.Failed, null, ServiceMessages.Format(ServiceMessages.PgTooManyClients, server)),
            ConnectionFailure.NotAcceptingConnections => (CheckStatus.Verified, CheckStatus.Failed, null,
                ServiceMessages.Format(ServiceMessages.PgNotAcceptingConnections, server)),
            ConnectionFailure.ServerRejected => (CheckStatus.Verified, CheckStatus.Failed, null,
                ServiceMessages.Format(ServiceMessages.PgRejected, ((PostgresException)cause).MessageText)),
            ConnectionFailure.ListenTimeout => (CheckStatus.Failed, CheckStatus.Unknown, null,
                ServiceMessages.Format(ServiceMessages.PgTimeoutListen, server, settings.ConnectTimeoutSeconds)),
            ConnectionFailure.TlsHandshake => (CheckStatus.Verified, CheckStatus.Unknown, CheckStatus.Failed,
                ServiceMessages.Format(ServiceMessages.PgTlsHandshake, server, settings.CertificateValidation)),
            ConnectionFailure.HostUnknown => (CheckStatus.Failed, CheckStatus.Unknown, null, ServiceMessages.Format(ServiceMessages.PgHostUnknown, settings.Host)),
            ConnectionFailure.Refused => (CheckStatus.Failed, CheckStatus.Unknown, null, ServiceMessages.Format(ServiceMessages.PgRefused, server)),
            ConnectionFailure.TimedOut => (CheckStatus.Failed, CheckStatus.Unknown, null, ServiceMessages.Format(ServiceMessages.PgTimedOut, server)),
            ConnectionFailure.ConnectTimeout => (CheckStatus.Failed, CheckStatus.Unknown, null,
                ServiceMessages.Format(ServiceMessages.PgTimeoutShort, server, settings.ConnectTimeoutSeconds)),
            ConnectionFailure.TlsNotNegotiated => (CheckStatus.Verified, CheckStatus.Unknown, CheckStatus.Failed,
                ServiceMessages.Format(ServiceMessages.PgTlsNotNegotiated, server, cause.Message)),
            _ => (CheckStatus.Failed, CheckStatus.Unknown, null, ServiceMessages.Format(ServiceMessages.PgCannotConnect, server)),
        };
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
                    ConnectorCertificateValidation.Full => ServiceMessages.PgTlsValidatedFull,
                    ConnectorCertificateValidation.CertificateAuthority => ServiceMessages.PgTlsValidatedCa,
                    _ => ServiceMessages.PgTlsNotValidated,
                }
                : ServiceMessages.PgTlsNotValidatedPrefer;
            set(ConnectorCheckIds.Tls, CheckStatus.Verified, ServiceMessages.Format(ServiceMessages.PgTlsVerified, info.Version, info.Cipher, validation), null);
        }
        else
        {
            set(ConnectorCheckIds.Tls, settings.SslMode == ConnectorSslModes.Disable ? CheckStatus.Unknown : CheckStatus.Failed,
                settings.SslMode == ConnectorSslModes.Disable
                    ? ServiceMessages.PgTlsDisabled
                    : ServiceMessages.PgTlsMissing, null);
        }
    }

    private static async Task CheckRuntimeRoleAsync(ConnectorSettings settings, bool serverReachable, Action<string, CheckStatus, string, string?> set,
        CancellationToken cancellationToken)
    {
        if (!settings.HasRuntimeRole)
        {
            set(ConnectorCheckIds.RuntimeRole, CheckStatus.Unknown,
                ServiceMessages.PgNoRuntimeRole, null);
            return;
        }
        if (!serverReachable)
        {
            set(ConnectorCheckIds.RuntimeRole, CheckStatus.Unknown, ServiceMessages.PgNotTestedNoConnection, null);
            return;
        }
        try
        {
            await using var runtime = await OpenAsync(Build(settings, settings.MaintenanceDatabase, runtime: true, pooling: false), settings, cancellationToken);
            var createDb = await runtime.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT rolcreatedb OR rolsuper FROM pg_roles WHERE rolname = current_user", cancellationToken: cancellationToken));
            set(ConnectorCheckIds.RuntimeRole, CheckStatus.Verified, createDb
                ? ServiceMessages.Format(ServiceMessages.PgRuntimeCanCreate, settings.RuntimeUsername)
                : ServiceMessages.Format(ServiceMessages.PgRuntimeLeastPrivilege, settings.RuntimeUsername), null);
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
            set(ConnectorCheckIds.ProjectDatabases, CheckStatus.Unknown, ServiceMessages.PgNoProjectDatabases, null);
            return;
        }
        if (!serverReachable)
        {
            set(ConnectorCheckIds.ProjectDatabases, CheckStatus.Unknown, ServiceMessages.PgNotTestedNoConnection, null);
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
                ? ServiceMessages.Format(ServiceMessages.PgProjectDatabasesOk, options.ProjectDatabases.Count)
                : ServiceMessages.Format(ServiceMessages.PgProjectDatabasesFailed, failed.Count, options.ProjectDatabases.Count, string.Join(", ", failed)), null);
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
                settings.HasRuntimeRole ? ServiceMessages.PgProbeOkRuntime : ServiceMessages.PgProbeOk, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            set(ConnectorCheckIds.ProvisioningProbe, CheckStatus.Failed, ex is PostgresException pg
                ? ServiceMessages.Format(ServiceMessages.PgProbeFailed, pg.MessageText) : ServiceMessages.Format(ServiceMessages.PgProbeFailed, Classify(ex, settings).Message), null);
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
        ProvisionCoreAsync(settings, databaseName, PostgresKnowledgeSchema.CreateCurrent, "SELECT COUNT(*) FROM kn_documents; " +
            "BEGIN; INSERT INTO kn_meta(key, value) VALUES ('ci-runtime-check', '1') ON CONFLICT (key) DO NOTHING; ROLLBACK;", cancellationToken);

    private async Task ProvisionCoreAsync(ConnectorSettings settings, string databaseName, string schemaSql, string runtimeCheckSql, CancellationToken cancellationToken)
    {
        if (!SafeDatabaseName().IsMatch(databaseName)) throw new ArgumentException("Invalid database name.", nameof(databaseName));
        // The runtime role goes into GRANT statements as an identifier: it is checked against the role names a connector accepts and
        // rebuilt from their characters before it is quoted, so stored text never reaches the SQL as it is. Checked before anything is created.
        var runtimeRole = settings.HasRuntimeRole
            ? PostgreSqlEnteredConnectionString.RoleName(settings.RuntimeUsername) ?? throw new ArgumentException(ServiceMessages.ConnectorRoleInvalid, nameof(settings))
            : null;
        await using (var admin = await OpenAsync(Build(settings, settings.MaintenanceDatabase, runtime: false, pooling: false), settings, cancellationToken))
        {
            var exists = await admin.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @databaseName)",
                new { databaseName }, cancellationToken: cancellationToken));
            if (exists) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.PgDatabaseExists, databaseName));
            await using var create = new NpgsqlCommand($"CREATE DATABASE {QuoteIdentifier(databaseName)}", admin);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }
        try
        {
            await using (var owner = await OpenAsync(Build(settings, databaseName, runtime: false, pooling: false), settings, cancellationToken))
            {
                await using (var command = new NpgsqlCommand("CREATE EXTENSION IF NOT EXISTS vector;\n" + schemaSql, owner) { CommandTimeout = 0 })
                    await command.ExecuteNonQueryAsync(cancellationToken);
                if (runtimeRole is not null)
                {
                    var role = QuoteIdentifier(runtimeRole);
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

    public async Task<IReadOnlyList<string>> ListDatabasesAsync(ConnectorSettings settings, string prefix, CancellationToken cancellationToken)
    {
        await using var admin = await OpenAsync(Build(settings, settings.MaintenanceDatabase, runtime: false, pooling: false), settings, cancellationToken);
        var names = await admin.QueryAsync<string>(new CommandDefinition(
            "SELECT datname FROM pg_database WHERE NOT datistemplate AND left(datname, length(@prefix)) = @prefix ORDER BY datname",
            new { prefix }, cancellationToken: cancellationToken));
        return names.ToList();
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

    /// <summary>
    /// Sizes of project databases (dashboard, project page, system monitor). Each query opens an unpooled connection to the
    /// maintenance database (tens of milliseconds, more with TLS), so measured sizes are reused for <see cref="DatabaseSizeMaxAge"/>.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, long>> GetDatabaseSizesAsync(ConnectorSettings settings, IReadOnlyCollection<string> databaseNames,
        CancellationToken cancellationToken)
    {
        if (databaseNames.Count == 0) return new Dictionary<string, long>();
        var server = settings.Host + ":" + settings.Port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/";
        var now = Environment.TickCount64;
        var cached = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var name in databaseNames)
        {
            if (!databaseSizes.TryGetValue(server + name, out var entry) || now - entry.At > (long)DatabaseSizeMaxAge.TotalMilliseconds) break;
            cached[name] = entry.Size;
        }
        if (cached.Count == databaseNames.Count) return cached;
        await using var admin = await OpenAsync(Build(settings, settings.MaintenanceDatabase, runtime: false, pooling: false), settings, cancellationToken);
        var rows = await admin.QueryAsync<(string Name, long Size)>(new CommandDefinition(
            "SELECT datname, pg_database_size(datname) FROM pg_database WHERE datname = ANY(@names)",
            new { names = databaseNames.ToArray() }, cancellationToken: cancellationToken));
        var sizes = rows.ToDictionary(r => r.Name, r => r.Size, StringComparer.Ordinal);
        if (databaseSizes.Count > 4096) databaseSizes.Clear();
        foreach (var (name, size) in sizes) databaseSizes[server + name] = (Environment.TickCount64, size);
        return sizes;
    }

    /// <summary>How long a measured database size is reused.</summary>
    internal static readonly TimeSpan DatabaseSizeMaxAge = TimeSpan.FromSeconds(30);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (long At, long Size)> databaseSizes = new(StringComparer.Ordinal);

    internal static string QuoteIdentifier(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
