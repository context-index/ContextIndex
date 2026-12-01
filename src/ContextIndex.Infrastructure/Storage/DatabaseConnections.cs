// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Data;
using System.Data.Common;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>Kinds of connection pools a ContextIndex process holds.</summary>
public static class ConnectionPoolKinds
{
    /// <summary>The management database (EF Core: users, projects, settings, runs, audit log, ...).</summary>
    public const string Management = "management";
    /// <summary>The shared knowledge tables of the management database (projects without a database of their own).</summary>
    public const string SharedKnowledge = "shared-knowledge";
    /// <summary>The PostgreSQL project databases (one small pool per database).</summary>
    public const string ProjectDatabases = "project-databases";
    /// <summary>The schema owner's connection per project database (only with a separate runtime role; DDL only).</summary>
    public const string SchemaOwner = "schema-owner";
}

/// <summary>Effective pool settings of a connection string. Never contains the password or the connection string.</summary>
public sealed record PoolSettingsView
{
    public bool Pooling { get; init; } = true;
    public int MaxPoolSize { get; init; }
    public int MinPoolSize { get; init; }
    public int ConnectionTimeoutSeconds { get; init; }
    public int CommandTimeoutSeconds { get; init; }
    /// <summary>Idle connections above the minimum are closed after this many seconds.</summary>
    public int ConnectionIdleLifetimeSeconds { get; init; }
    /// <summary>Connections are closed after this many seconds in total (0: no limit).</summary>
    public int ConnectionLifetimeSeconds { get; init; }
    public bool Multiplexing { get; init; }
    public string? ApplicationName { get; init; }
}

/// <summary>One pool (or one kind of pool, for the project databases) and the connections it can hold.</summary>
public sealed record ConnectionPoolView
{
    public required string Kind { get; init; }
    /// <summary>Database name (management) or null for the project databases (several).</summary>
    public string? Database { get; init; }
    public required PoolSettingsView Settings { get; init; }
    /// <summary>Pools of this kind that can hold connections at the same time.</summary>
    public int Pools { get; init; } = 1;
    /// <summary>Most connections the pools of this kind can hold in one process.</summary>
    public int WorstCase => Pools * Math.Max(1, Settings.MaxPoolSize);
    /// <summary>Connections of these pools in use right now (Npgsql pool statistics of this process; null when unavailable).</summary>
    public int? InUse { get; init; }
    /// <summary>Idle connections kept open by these pools right now.</summary>
    public int? Idle { get; init; }
}

/// <summary>Server connections of one database, application and state (<c>pg_stat_activity</c>).</summary>
public sealed record ServerActivityRow(string Database, string ApplicationName, string State, int Connections);

/// <summary>What the server reports (one query per server).</summary>
public sealed record PostgresServerFacts
{
    public int MaxConnections { get; init; }
    public int SuperuserReservedConnections { get; init; }
    /// <summary>PostgreSQL 16+: connections reserved for roles with pg_use_reserved_connections (0 before 16).</summary>
    public int ReservedConnections { get; init; }
    /// <summary>All client connections of the server, of every application and database.</summary>
    public int ClientConnections { get; init; }
    public IReadOnlyList<ServerActivityRow> Activity { get; init; } = [];
    public string? Version { get; init; }
}

/// <summary>The worst case of all processes against the connections the server accepts.</summary>
public sealed record ConnectionBudget(int Processes, int WorstCasePerProcess, int WorstCase, int? Available, bool CanExceed);

/// <summary>One PostgreSQL server ContextIndex connects to, the pools it holds there and what the server reports.</summary>
public sealed record PostgresServerConnections
{
    /// <summary>host:port.</summary>
    public required string Server { get; init; }
    public IReadOnlyList<ConnectionPoolView> Pools { get; init; } = [];
    public PostgresServerFacts? Facts { get; init; }
    /// <summary>Why the server could not be queried (sanitized), or null.</summary>
    public string? Error { get; init; }
    /// <summary>Connections a non-administrative role can open: max_connections minus the reserved ones.</summary>
    public int? Available => Facts is { } f ? Math.Max(0, f.MaxConnections - f.SuperuserReservedConnections - f.ReservedConnections) : null;
    public int WorstCasePerProcess => Pools.Sum(p => p.WorstCase);
    /// <summary>ContextIndex connections on the server now (every process; from <c>pg_stat_activity</c>).</summary>
    public int? ContextIndexConnections => Facts?.Activity.Sum(a => a.Connections);
    /// <summary>True when the role cannot see the state of other sessions (no pg_read_all_stats): states are reported as unknown.</summary>
    public bool StatesHidden => Facts?.Activity.Any(a => a.State == PostgresActivityStates.Unknown) == true;

    public ConnectionBudget Assess(int processes)
    {
        processes = Math.Clamp(processes, 1, 1000);
        var worst = WorstCasePerProcess * processes;
        return new ConnectionBudget(processes, WorstCasePerProcess, worst, Available, Available is { } available && worst > available);
    }
}

public static class PostgresActivityStates
{
    /// <summary>State not visible to the inspecting role.</summary>
    public const string Unknown = "unknown";
}

/// <summary>The management database when it is SQLite.</summary>
public sealed record SqliteDatabaseView
{
    public string? File { get; init; }
    public long? SizeBytes { get; init; }
    public string? JournalMode { get; init; }
    public int? BusyTimeoutMilliseconds { get; init; }
    public int CommandTimeoutSeconds { get; init; }
    public int ProjectDatabases { get; init; }
    public string? ProjectDirectory { get; init; }
}

/// <summary>Administration → Database connections: pools, connections in use and the connection budget.</summary>
public sealed record DatabaseConnectionsReport
{
    public required string ManagementProvider { get; init; }
    public SqliteDatabaseView? Sqlite { get; init; }
    public IReadOnlyList<PostgresServerConnections> Servers { get; init; } = [];
    public int PostgresProjectDatabases { get; init; }
    public int PostgresMaxOpenDatabases { get; init; }
    public int PostgresMaxPoolSizePerDatabase { get; init; }
    /// <summary>False when the PostgreSQL provider of this build reports no pool statistics.</summary>
    public bool PoolStatisticsAvailable { get; init; }
    public DateTimeOffset GeneratedAt { get; init; }
}

/// <summary>Pool statistics of this process for one pool (Npgsql metrics).</summary>
public sealed record PoolUsage
{
    /// <summary>host:port, when the pool name tells it.</summary>
    public string? Server { get; init; }
    public string? Database { get; init; }
    /// <summary>A pool of a knowledge store (project database or the shared knowledge tables).</summary>
    public bool KnowledgeStore { get; init; }
    /// <summary>The DDL pool of the schema owner of a knowledge store.</summary>
    public bool SchemaOwner { get; init; }
    /// <summary>The Application Name Npgsql named the pool after (pools other than the knowledge stores).</summary>
    public string? ApplicationName { get; init; }
    public int InUse { get; init; }
    public int Idle { get; init; }
}

/// <summary>PostgreSQL specifics of the connections view (implemented by the PostgreSQL provider).</summary>
public interface IPostgresConnectionInspector
{
    /// <summary>The effective pool settings of a connection string (as Npgsql applies them).</summary>
    PoolSettingsView Settings(string connectionString);
    /// <summary>The pool settings a project database uses (the store's overrides of the runtime connection string applied).</summary>
    PoolSettingsView ProjectDatabaseSettings(string runtimeConnectionString, int maxPoolSize);
    /// <summary>host:port of a connection string.</summary>
    string Server(string connectionString);
    string? Database(string connectionString);
    /// <summary>The open pools of this process with their connections in use and idle.</summary>
    IReadOnlyList<PoolUsage> PoolUsage();
    /// <summary>max_connections, reserved connections and the sessions of <paramref name="databases"/> (one short, unpooled connection).</summary>
    Task<PostgresServerFacts> QueryServerAsync(string connectionString, IReadOnlyCollection<string> databases, CancellationToken cancellationToken);
}

/// <summary>Builds the <see cref="DatabaseConnectionsReport"/> (administrators only; never returns passwords or connection strings).</summary>
public sealed class DatabaseConnectionsService(EffectiveDatabase database, ContextIndexOptions options, IReadOnlyList<IDatabaseProviderModule> providers,
    ContextIndexDbContext db, DatabaseConnectorService connectors, ProjectDatabaseLocator locator, ILogger<DatabaseConnectionsService> logger,
    IEnumerable<IPostgresConnectionInspector> inspectors)
{
    private readonly IPostgresConnectionInspector? inspector = inspectors.FirstOrDefault();

    public async Task<DatabaseConnectionsReport> GetAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator || scope.IsReadOnlyApiKey) throw new AccessDeniedException(ServiceMessages.ConnectorAdministratorRequired);
        var storage = options.Storage;
        var maxPool = Math.Clamp(storage.PostgresMaxPoolSizePerDatabase, 1, 100);
        var maxOpen = Math.Clamp(storage.PostgresMaxOpenDatabases, 1, 1000);
        var active = await db.ProjectDatabases.AsNoTracking().Where(d => d.State == ProjectDatabaseStates.Active)
            .Select(d => new { d.Provider, d.Location }).ToListAsync(cancellationToken);
        var postgresDatabases = active.Where(d => d.Provider == StorageProviderKind.PostgreSql).Select(d => d.Location).Distinct(StringComparer.Ordinal).ToList();
        var usage = inspector?.PoolUsage() ?? [];

        // Pools per server: the management database (EF Core and the shared knowledge tables) and the project databases.
        var servers = new Dictionary<string, (List<ConnectionPoolView> Pools, string ConnectionString, HashSet<string> Databases)>(StringComparer.OrdinalIgnoreCase);
        void Add(string server, string connectionString, ConnectionPoolView pool, IEnumerable<string> names)
        {
            if (!servers.TryGetValue(server, out var entry)) servers[server] = entry = ([], connectionString, new HashSet<string>(StringComparer.Ordinal));
            entry.Pools.Add(pool);
            foreach (var name in names) entry.Databases.Add(name);
        }
        (int? InUse, int? Idle) Usage(Func<PoolUsage, bool> predicate)
        {
            if (inspector is null) return (null, null);
            var matching = usage.Where(predicate).ToList();
            return (matching.Sum(u => u.InUse), matching.Sum(u => u.Idle));
        }
        bool On(PoolUsage u, string server) => string.Equals(u.Server, server, StringComparison.OrdinalIgnoreCase);

        if (database.Provider == DatabaseProvider.PostgreSql && inspector is not null)
        {
            var server = inspector.Server(database.ConnectionString);
            var name = inspector.Database(database.ConnectionString) ?? "";
            var settings = inspector.Settings(database.ConnectionString);
            // EF Core and the shared knowledge tables use separate pools of the same connection string. Npgsql names the EF Core
            // pool after its Application Name (or its connection string without the password when there is none).
            var (inUse, idle) = Usage(u => !u.KnowledgeStore
                && ((On(u, server) && u.Database == name) || (u.Server is null && settings.ApplicationName is { } app && u.ApplicationName == app)));
            Add(server, database.ConnectionString, new ConnectionPoolView { Kind = ConnectionPoolKinds.Management, Database = name, Settings = settings, InUse = inUse, Idle = idle }, [name]);
            var (sharedInUse, sharedIdle) = Usage(u => u.KnowledgeStore && !u.SchemaOwner && On(u, server) && u.Database == name);
            Add(server, database.ConnectionString, new ConnectionPoolView
            {
                Kind = ConnectionPoolKinds.SharedKnowledge, Database = name, Settings = inspector.ProjectDatabaseSettings(database.ConnectionString, 0),
                InUse = sharedInUse, Idle = sharedIdle,
            }, [name]);
        }

        if (postgresDatabases.Count > 0 && inspector is not null && connectors.IsSupported(ConnectorTypes.PostgreSql)
            && await connectors.GetSettingsAsync(ConnectorTypes.PostgreSql, cancellationToken) is { } connector)
        {
            var driver = connectors.Driver(ConnectorTypes.PostgreSql);
            var runtime = driver.RuntimeConnectionString(connector, postgresDatabases[0]);
            var server = inspector.Server(runtime);
            var maintenance = driver.OwnerConnectionString(connector, connector.MaintenanceDatabase);
            var pools = Math.Min(postgresDatabases.Count, maxOpen);
            var (inUse, idle) = Usage(u => u.KnowledgeStore && !u.SchemaOwner && On(u, server) && postgresDatabases.Contains(u.Database!));
            Add(server, maintenance, new ConnectionPoolView
            {
                Kind = ConnectionPoolKinds.ProjectDatabases, Settings = inspector.ProjectDatabaseSettings(runtime, maxPool), Pools = pools, InUse = inUse, Idle = idle,
            }, postgresDatabases);
            if (connector.HasRuntimeRole)
            {
                var (ownerInUse, ownerIdle) = Usage(u => u.KnowledgeStore && u.SchemaOwner && On(u, server) && postgresDatabases.Contains(u.Database!));
                Add(server, maintenance, new ConnectionPoolView
                {
                    Kind = ConnectionPoolKinds.SchemaOwner, Settings = inspector.ProjectDatabaseSettings(driver.OwnerConnectionString(connector, postgresDatabases[0]), 1),
                    Pools = pools, InUse = ownerInUse, Idle = ownerIdle,
                }, []);
            }
        }

        var views = new List<PostgresServerConnections>();
        foreach (var (server, entry) in servers)
        {
            PostgresServerFacts? facts = null;
            string? error = null;
            try
            {
                facts = await inspector!.QueryServerAsync(entry.ConnectionString, entry.Databases, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Connection statistics of PostgreSQL server {Server} could not be read", server);
                error = SafeErrors.GenericMessage;
            }
            views.Add(new PostgresServerConnections { Server = server, Pools = entry.Pools, Facts = facts, Error = error });
        }

        return new DatabaseConnectionsReport
        {
            ManagementProvider = database.Provider == DatabaseProvider.PostgreSql ? ProjectStorageProviders.PostgreSql : ProjectStorageProviders.Sqlite,
            Sqlite = database.Provider == DatabaseProvider.Sqlite ? await SqliteAsync(active.Count(d => d.Provider == StorageProviderKind.Sqlite), cancellationToken) : null,
            Servers = views, PostgresProjectDatabases = postgresDatabases.Count, PostgresMaxOpenDatabases = maxOpen, PostgresMaxPoolSizePerDatabase = maxPool,
            PoolStatisticsAvailable = inspector is not null, GeneratedAt = DateTimeOffset.UtcNow,
        };
    }

    private async Task<SqliteDatabaseView> SqliteAsync(int projectDatabases, CancellationToken cancellationToken)
    {
        var file = DatabaseBootstrap.Module(providers, DatabaseProvider.Sqlite).DatabaseFile(database.ConnectionString);
        string? journal = null;
        int? busy = null;
        var commandTimeout = 30;
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        try
        {
            if (opened) await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            commandTimeout = command.CommandTimeout;
            journal = (await ScalarAsync(command, "PRAGMA journal_mode;", cancellationToken))?.ToString();
            busy = Convert.ToInt32(await ScalarAsync(command, "PRAGMA busy_timeout;", cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (DbException ex)
        {
            logger.LogWarning(ex, "SQLite settings of the management database could not be read");
        }
        finally
        {
            if (opened) await connection.CloseAsync();
        }
        return new SqliteDatabaseView
        {
            File = file, SizeBytes = file is not null && File.Exists(file) ? new FileInfo(file).Length : null, JournalMode = journal, BusyTimeoutMilliseconds = busy,
            CommandTimeoutSeconds = commandTimeout, ProjectDatabases = projectDatabases, ProjectDirectory = locator.SqliteDirectory,
        };
    }

    private static async Task<object?> ScalarAsync(DbCommand command, string sql, CancellationToken cancellationToken)
    {
        command.CommandText = sql;
        return await command.ExecuteScalarAsync(cancellationToken);
    }
}
