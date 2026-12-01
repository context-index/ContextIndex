// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics.Metrics;
using ContextIndex.Infrastructure.Storage;
using Dapper;
using Npgsql;

namespace ContextIndex.Infrastructure.PostgreSql;

/// <summary>
/// Pool settings, pool statistics and server connection facts for Administration → Database connections. Pool statistics come
/// from Npgsql's metrics (meter <c>Npgsql</c>: <c>db.client.connection.count</c> by pool and state), read on demand with a
/// short-lived <see cref="MeterListener"/>; server facts from <c>max_connections</c>, the reserved connections and
/// <c>pg_stat_activity</c>, through one unpooled connection.
/// </summary>
public sealed class PostgresConnectionInspector : IPostgresConnectionInspector
{
    private const string MeterName = "Npgsql";
    private const string ConnectionCount = "db.client.connection.count";
    private const string PoolNameTag = "db.client.connection.pool.name";
    private const string StateTag = "db.client.connection.state";

    public PoolSettingsView Settings(string connectionString) => View(new NpgsqlConnectionStringBuilder(connectionString));

    public PoolSettingsView ProjectDatabaseSettings(string runtimeConnectionString, int maxPoolSize) =>
        View(PostgresKnowledgeStore.EffectiveSettings(runtimeConnectionString, maxPoolSize));

    private static PoolSettingsView View(NpgsqlConnectionStringBuilder builder) => new()
    {
        Pooling = builder.Pooling, MaxPoolSize = builder.MaxPoolSize, MinPoolSize = builder.MinPoolSize, ConnectionTimeoutSeconds = builder.Timeout,
        CommandTimeoutSeconds = builder.CommandTimeout, ConnectionIdleLifetimeSeconds = builder.ConnectionIdleLifetime, ConnectionLifetimeSeconds = builder.ConnectionLifetime,
        // Npgsql 11 has no multiplexing mode any more: every command uses a connection of its own from the pool.
        Multiplexing = false, ApplicationName = string.IsNullOrEmpty(builder.ApplicationName) ? null : builder.ApplicationName,
    };

    public string Server(string connectionString) => Server(new NpgsqlConnectionStringBuilder(connectionString));

    private static string Server(NpgsqlConnectionStringBuilder builder) => $"{builder.Host ?? "localhost"}:{builder.Port}";

    public string? Database(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        return builder.Database ?? builder.Username;
    }

    public IReadOnlyList<PoolUsage> PoolUsage()
    {
        // Pool name: the data source name, by default its connection string without the password.
        var counts = new Dictionary<(string Pool, string State), long>();
        using (var listener = new MeterListener())
        {
            listener.InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == MeterName && instrument.Name == ConnectionCount) l.EnableMeasurementEvents(instrument);
            };
            void Record(ReadOnlySpan<KeyValuePair<string, object?>> tags, long value)
            {
                string? pool = null, state = null;
                foreach (var tag in tags)
                {
                    if (tag.Key == PoolNameTag) pool = tag.Value?.ToString();
                    else if (tag.Key == StateTag) state = tag.Value?.ToString();
                }
                if (pool is null || state is null) return;
                counts[(pool, state)] = counts.GetValueOrDefault((pool, state)) + value;
            }
            listener.SetMeasurementEventCallback<int>((_, value, tags, _) => Record(tags, value));
            listener.SetMeasurementEventCallback<long>((_, value, tags, _) => Record(tags, value));
            listener.Start();
            listener.RecordObservableInstruments();
        }
        var usage = new List<PoolUsage>();
        foreach (var pool in counts.Keys.Select(k => k.Pool).Distinct(StringComparer.Ordinal))
        {
            var inUse = (int)counts.GetValueOrDefault((pool, "used"));
            var idle = (int)counts.GetValueOrDefault((pool, "idle"));
            if (pool.StartsWith(PostgresKnowledgeStore.PoolNamePrefix, StringComparison.Ordinal))
            {
                // "ContextIndex knowledge host:port/database", with " (schema owner)" for the DDL pool.
                var rest = pool[PostgresKnowledgeStore.PoolNamePrefix.Length..];
                var owner = rest.EndsWith(PostgresKnowledgeStore.SchemaOwnerSuffix, StringComparison.Ordinal);
                if (owner) rest = rest[..^PostgresKnowledgeStore.SchemaOwnerSuffix.Length];
                var slash = rest.IndexOf('/', StringComparison.Ordinal);
                if (slash > 0)
                    usage.Add(new PoolUsage { Server = rest[..slash], Database = rest[(slash + 1)..], KnowledgeStore = true, SchemaOwner = owner, InUse = inUse, Idle = idle });
                continue;
            }
            // Other pools (EF Core) are named after their Application Name, or their connection string without the password.
            NpgsqlConnectionStringBuilder? builder = null;
            try
            {
                if (pool.Contains('=', StringComparison.Ordinal)) builder = new NpgsqlConnectionStringBuilder(pool);
            }
            catch (ArgumentException)
            {
            }
            usage.Add(builder is null
                ? new PoolUsage { ApplicationName = pool, InUse = inUse, Idle = idle }
                : new PoolUsage { Server = Server(builder), Database = builder.Database ?? builder.Username, ApplicationName = builder.ApplicationName, InUse = inUse, Idle = idle });
        }
        return usage;
    }

    public async Task<PostgresServerFacts> QueryServerAsync(string connectionString, IReadOnlyCollection<string> databases, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        var limits = await connection.QuerySingleAsync<(int MaxConnections, int Superuser, int Reserved, string Version)>(new CommandDefinition("""
            SELECT current_setting('max_connections')::int, current_setting('superuser_reserved_connections')::int,
                   coalesce(nullif(current_setting('reserved_connections', true), ''), '0')::int, current_setting('server_version')
            """, cancellationToken: cancellationToken));
        var clients = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*)::int FROM pg_stat_activity WHERE backend_type = 'client backend' AND pid <> pg_backend_pid()", cancellationToken: cancellationToken));
        // Sessions of ContextIndex's databases by application and state; without pg_read_all_stats the state of other roles' sessions is hidden.
        var rows = (await connection.QueryAsync<(string Database, string Application, string? State, int Connections)>(new CommandDefinition("""
            SELECT datname, coalesce(application_name, ''), state, count(*)::int
            FROM pg_stat_activity
            WHERE backend_type = 'client backend' AND pid <> pg_backend_pid() AND datname = ANY(@databases)
            GROUP BY 1, 2, 3
            ORDER BY 1, 2, 3
            """, new { databases = databases.ToArray() }, cancellationToken: cancellationToken)))
            .Select(r => new ServerActivityRow(r.Database, r.Application, string.IsNullOrEmpty(r.State) ? PostgresActivityStates.Unknown : r.State, r.Connections))
            .ToList();
        return new PostgresServerFacts
        {
            MaxConnections = limits.MaxConnections, SuperuserReservedConnections = limits.Superuser, ReservedConnections = limits.Reserved,
            ClientConnections = clients, Activity = rows, Version = limits.Version,
        };
    }
}
