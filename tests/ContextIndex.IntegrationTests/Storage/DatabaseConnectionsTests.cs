using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Storage.StorageTestSupport;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// Administration → Database connections: effective pool settings, connections in use (Npgsql pool statistics and
/// pg_stat_activity), the server's limits and the worst-case budget; SQLite facts for SQLite installations. PostgreSQL tests are
/// skipped unless CONTEXTINDEX_TEST_POSTGRES is set.
/// </summary>
public sealed class DatabaseConnectionsTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static Task<DatabaseConnectionsReport> ReportAsync(TestEnvironment env, AccessScope? scope = null) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectionsService>().GetAsync(scope ?? Admin, Ct));

    private static void AssertNoSecrets(DatabaseConnectionsReport report, params string?[] secrets)
    {
        var json = JsonSerializer.Serialize(report);
        Assert.DoesNotContain("Password", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Host=", json, StringComparison.OrdinalIgnoreCase);
        foreach (var secret in secrets.Where(s => !string.IsNullOrEmpty(s))) Assert.DoesNotContain(secret!, json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sqlite_installations_report_the_file_journal_mode_and_timeouts()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "lite", new ProjectStorageRequest { Provider = ProjectStorageProviders.Sqlite });
        var report = await ReportAsync(env);
        Assert.Equal(ProjectStorageProviders.Sqlite, report.ManagementProvider);
        Assert.Empty(report.Servers);
        var sqlite = Assert.IsType<SqliteDatabaseView>(report.Sqlite);
        Assert.EndsWith("contextindex.db", sqlite.File, StringComparison.OrdinalIgnoreCase);
        Assert.True(sqlite.SizeBytes > 0);
        Assert.False(string.IsNullOrEmpty(sqlite.JournalMode));
        Assert.NotNull(sqlite.BusyTimeoutMilliseconds);
        Assert.True(sqlite.CommandTimeoutSeconds > 0);
        Assert.Equal(1, sqlite.ProjectDatabases);
        Assert.False(string.IsNullOrEmpty(sqlite.ProjectDirectory));
    }

    [Fact]
    public async Task Only_administrators_see_the_connections()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await Assert.ThrowsAsync<AccessDeniedException>(() => ReportAsync(env, Reader("lite")));
    }

    [PostgresFact]
    public async Task A_postgresql_management_database_reports_its_pools_the_server_limits_and_the_budget()
    {
        var server = PostgresTestDatabase.ServerConnectionString!;
        await using var env = await TestEnvironment.CreateAsync(database: TestDatabase.PostgreSql);
        var connectionString = env.Services.GetRequiredService<EffectiveDatabase>().ConnectionString;
        await using var scope = env.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        // A connection of the management pool held open while the report is built.
        await db.Database.OpenConnectionAsync(Ct);
        await db.Database.ExecuteSqlRawAsync("SELECT 1", Ct);
        var report = await scope.ServiceProvider.GetRequiredService<DatabaseConnectionsService>().GetAsync(Admin, Ct);
        await db.Database.CloseConnectionAsync();

        Assert.Equal(ProjectStorageProviders.PostgreSql, report.ManagementProvider);
        Assert.Null(report.Sqlite);
        Assert.True(report.PoolStatisticsAvailable);
        var connections = Assert.Single(report.Servers);
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(connectionString);
        Assert.Equal($"{builder.Host}:{builder.Port}", connections.Server);
        Assert.Null(connections.Error);
        var management = connections.Pools.Single(p => p.Kind == ConnectionPoolKinds.Management);
        Assert.Equal(builder.Database, management.Database);
        Assert.Equal(builder.MaxPoolSize, management.Settings.MaxPoolSize);
        Assert.Equal(builder.Timeout, management.Settings.ConnectionTimeoutSeconds);
        Assert.Equal(builder.CommandTimeout, management.Settings.CommandTimeoutSeconds);
        Assert.False(management.Settings.Multiplexing);
        Assert.True(management.InUse >= 1, $"in use: {management.InUse}");
        Assert.Contains(connections.Pools, p => p.Kind == ConnectionPoolKinds.SharedKnowledge);

        var facts = Assert.IsType<PostgresServerFacts>(connections.Facts);
        Assert.True(facts.MaxConnections > 0);
        Assert.True(facts.SuperuserReservedConnections >= 0);
        Assert.Equal(facts.MaxConnections - facts.SuperuserReservedConnections - facts.ReservedConnections, connections.Available);
        Assert.True(facts.ClientConnections >= 1);
        Assert.Contains(facts.Activity, a => a.Database == builder.Database && a.Connections >= 1);
        Assert.True(connections.ContextIndexConnections >= 1);

        // Defaults (Max Pool Size 100 for EF Core and the shared tables): two processes can need far more than a default server has.
        var budget = connections.Assess(2);
        Assert.Equal(2 * connections.WorstCasePerProcess, budget.WorstCase);
        Assert.Equal(management.WorstCase * 2 * 2, budget.WorstCase);
        Assert.Equal(budget.WorstCase > connections.Available, budget.CanExceed);
        AssertNoSecrets(report, new Npgsql.NpgsqlConnectionStringBuilder(server).Password);
    }

    [PostgresFact]
    public async Task Explicit_pool_settings_of_the_connection_string_are_shown_and_lower_the_worst_case()
    {
        var server = PostgresTestDatabase.ServerConnectionString!;
        var database = "ci_conn_" + Guid.NewGuid().ToString("N")[..10];
        await using (var admin = new Npgsql.NpgsqlConnection(server))
        {
            await admin.OpenAsync(Ct);
            await using var create = new Npgsql.NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin);
            await create.ExecuteNonQueryAsync(Ct);
        }
        try
        {
            var connectionString = new Npgsql.NpgsqlConnectionStringBuilder(server)
            {
                Database = database, MaxPoolSize = 7, MinPoolSize = 1, Timeout = 9, CommandTimeout = 45, ApplicationName = "ContextIndex-test",
            }.ToString();
            await using var env = await TestEnvironment.CreateAsync(settingsOverrides: new Dictionary<string, string?>
            {
                ["ContextIndex:Database:Provider"] = "PostgreSql", ["ContextIndex:Database:ConnectionString"] = connectionString,
            });
            var report = await ReportAsync(env);
            var connections = Assert.Single(report.Servers);
            var management = connections.Pools.Single(p => p.Kind == ConnectionPoolKinds.Management);
            Assert.Equal(new PoolSettingsView
            {
                Pooling = true, MaxPoolSize = 7, MinPoolSize = 1, ConnectionTimeoutSeconds = 9, CommandTimeoutSeconds = 45,
                ConnectionIdleLifetimeSeconds = management.Settings.ConnectionIdleLifetimeSeconds, ConnectionLifetimeSeconds = management.Settings.ConnectionLifetimeSeconds,
                ApplicationName = "ContextIndex-test",
            }, management.Settings);
            // The EF Core pool is named after its Application Name by Npgsql; its connections are still attributed to it.
            Assert.True(management.InUse + management.Idle >= 1, $"in use {management.InUse}, idle {management.Idle}");
            Assert.Equal(14, connections.WorstCasePerProcess);
            Assert.False(connections.Assess(2).CanExceed);
            Assert.Contains(connections.Facts!.Activity, a => a.Database == database && a.ApplicationName == "ContextIndex-test");
            AssertNoSecrets(report);
        }
        finally
        {
            Npgsql.NpgsqlConnection.ClearAllPools();
            await using var admin = new Npgsql.NpgsqlConnection(server);
            await admin.OpenAsync(Ct);
            await using var drop = new Npgsql.NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync(Ct);
        }
    }

    [PostgresFact]
    public async Task Postgresql_project_databases_count_one_pool_per_open_database_with_their_connections()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: new Dictionary<string, string?>
        {
            ["ContextIndex:Storage:PostgresMaxPoolSizePerDatabase"] = "3", ["ContextIndex:Storage:PostgresMaxOpenDatabases"] = "4",
        });
        await Performance.MultiProjectBenchmark.UsePostgresProjectStorageAsync(env, PostgresTestDatabase.ServerConnectionString!);
        await CreateAndIndexAsync(env, "pg-conn-a", new ProjectStorageRequest { Provider = ProjectStorageProviders.PostgreSql });
        await CreateAndIndexAsync(env, "pg-conn-b", new ProjectStorageRequest { Provider = ProjectStorageProviders.PostgreSql });
        try
        {
            await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
                new SearchRequest { Query = "documentation", Mode = SearchModes.Keyword }, Ct));
            var report = await ReportAsync(env);
            Assert.Equal(ProjectStorageProviders.Sqlite, report.ManagementProvider);
            Assert.Equal(2, report.PostgresProjectDatabases);
            Assert.Equal(3, report.PostgresMaxPoolSizePerDatabase);
            var connections = Assert.Single(report.Servers);
            var projects = connections.Pools.Single(p => p.Kind == ConnectionPoolKinds.ProjectDatabases);
            Assert.Equal(2, projects.Pools);
            Assert.Equal(3, projects.Settings.MaxPoolSize);
            Assert.Equal(0, projects.Settings.MinPoolSize);
            Assert.Equal(15, projects.Settings.ConnectionIdleLifetimeSeconds);
            Assert.Equal("ContextIndex", projects.Settings.ApplicationName);
            Assert.True(projects.InUse + projects.Idle >= 1, $"in use {projects.InUse}, idle {projects.Idle}");
            Assert.DoesNotContain(connections.Pools, p => p.Kind == ConnectionPoolKinds.SchemaOwner);
            Assert.Equal(6, connections.WorstCasePerProcess);
            var names = (await DatabasesAsync(env, "pg-conn-a")).Concat(await DatabasesAsync(env, "pg-conn-b")).Select(d => d.Location).ToList();
            Assert.Contains(connections.Facts!.Activity, a => names.Contains(a.Database) && a.ApplicationName == "ContextIndex");
            AssertNoSecrets(report);
        }
        finally
        {
            var created = (await DatabasesAsync(env, "pg-conn-a")).Concat(await DatabasesAsync(env, "pg-conn-b")).Select(d => d.Location).ToList();
            foreach (var id in new[] { "pg-conn-a", "pg-conn-b" })
                await env.WithScopeAsync(async sp =>
                {
                    await sp.GetRequiredService<ProjectService>().DeleteAsync(Admin, id, Ct);
                    return true;
                });
            // Deleting a project retires its database; the test drops them so nothing is left on the shared test server.
            Npgsql.NpgsqlConnection.ClearAllPools();
            await using var admin = new Npgsql.NpgsqlConnection(PostgresTestDatabase.ServerConnectionString);
            await admin.OpenAsync(Ct);
            foreach (var name in created)
            {
                await using var drop = new Npgsql.NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", admin);
                await drop.ExecuteNonQueryAsync(Ct);
            }
        }
    }
}

/// <summary>GET /api/v1/admin/storage/connections: administrator sessions only, budgets per server, no connection strings.</summary>
public sealed class DatabaseConnectionsApiTests(OpenApi.DevelopmentApiProblemFixture fixture) : IClassFixture<OpenApi.DevelopmentApiProblemFixture>
{
    [Fact]
    public async Task Administrators_get_the_report_and_api_keys_are_rejected()
    {
        var response = await fixture.Session.GetAsync("/api/v1/admin/storage/connections?processes=3", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == System.Net.HttpStatusCode.OK, body);
        using var json = JsonDocument.Parse(body);
        var connections = json.RootElement.GetProperty("connections");
        Assert.Equal("sqlite", connections.GetProperty("managementProvider").GetString());
        Assert.Equal("wal", connections.GetProperty("sqlite").GetProperty("journalMode").GetString(), ignoreCase: true);
        Assert.Equal(JsonValueKind.Object, json.RootElement.GetProperty("budgets").ValueKind);
        Assert.DoesNotContain("Data Source=", body, StringComparison.OrdinalIgnoreCase);

        var key = fixture.CreateKeyClient(fixture.AdminKey);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await key.GetAsync("/api/v1/admin/storage/connections", TestContext.Current.CancellationToken)).StatusCode);
        var invalid = await fixture.Session.GetAsync("/api/v1/admin/storage/connections?processes=0", TestContext.Current.CancellationToken);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Contains("\"processes\"", await invalid.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }
}
