// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static ContextIndex.IntegrationTests.Storage.StorageTestSupport;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// The PostgreSQL connector against a real server with password authentication, TLS and separate roles: connection
/// checks, provisioning with a restricted runtime role, the SQLite fallback, mixed-provider search and migrations.
/// </summary>
public sealed class PostgresConnectorTests(PostgresConnectorServer server) : IClassFixture<PostgresConnectorServer>
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private async Task<TestEnvironment> CreateEnvironmentAsync(DatabaseConnectorRequest? profile = null, Dictionary<string, string?>? settings = null)
    {
        PostgresConnectorServer.SkipUnlessConfigured();
        var env = await TestEnvironment.CreateAsync(settingsOverrides: settings);
        server.InstallRootCertificate(env);
        await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().CreateAsync(Admin, ConnectorTypes.PostgreSql,
            profile ?? server.Profile(), Ct));
        return env;
    }

    private static Task<ConnectorTestReport> TestAsync(TestEnvironment env, DatabaseConnectorRequest? draft = null, bool probe = false) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().TestAsync(Admin, ConnectorTypes.PostgreSql,
            new DatabaseConnectorTestRequest { Draft = draft, AllowProvisioningProbe = probe }, Ct));

    [Fact]
    public async Task The_owner_and_runtime_roles_pass_every_check_without_changing_the_server()
    {
        await using var env = await CreateEnvironmentAsync();
        // The server is shared with other tests and processes: a database the test created would be owned by this fixture's owner role.
        var databasesBefore = await server.DatabasesOwnedByOwnerAsync();
        var report = await TestAsync(env);
        Assert.True(report.CanProvision, string.Join("; ", report.Checks.Select(c => $"{c.Id}={c.Status}: {c.Message}")));
        foreach (var id in new[] { ConnectorCheckIds.Connectivity, ConnectorCheckIds.Authentication, ConnectorCheckIds.ServerVersion, ConnectorCheckIds.CreateDatabase,
                     ConnectorCheckIds.PgvectorAvailable, ConnectorCheckIds.PgvectorInstallable, ConnectorCheckIds.SchemaPrivileges, ConnectorCheckIds.RuntimeRole })
            Assert.Equal(CheckStatus.Verified, report.Status(id));
        Assert.Equal(server.TlsAvailable ? CheckStatus.Verified : CheckStatus.Failed, report.Status(ConnectorCheckIds.Tls));
        if (PostgresConnectorServer.RootCertificate is not null)
            Assert.Contains("certificate and host name validated", report.Checks.Single(c => c.Id == ConnectorCheckIds.Tls).Message);
        Assert.Contains("least privilege", report.Checks.Single(c => c.Id == ConnectorCheckIds.RuntimeRole).Message);
        Assert.Equal(CheckStatus.Unknown, report.Status(ConnectorCheckIds.ProvisioningProbe));
        Assert.Equal(databasesBefore, await server.DatabasesOwnedByOwnerAsync());
        Assert.NotNull(report.ServerVersion);
        // The stored status reflects the last test of the saved profile.
        var view = (await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().GetAsync(Admin, ConnectorTypes.PostgreSql, Ct)))!;
        Assert.True(view.LastTestSucceeded);
        Assert.NotNull(view.LastTest);
    }

    [Fact]
    public async Task The_provisioning_probe_runs_only_when_authorized_and_cleans_up()
    {
        await using var env = await CreateEnvironmentAsync();
        var report = await TestAsync(env, probe: true);
        Assert.Equal(CheckStatus.Verified, report.Status(ConnectorCheckIds.ProvisioningProbe));
        // Only this fixture's probe databases (owned by its owner role): other processes may be probing the same server right now.
        Assert.DoesNotContain(await server.DatabasesOwnedByOwnerAsync(), d => d.StartsWith("ci_probe_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Failures_are_classified_with_actionable_messages()
    {
        await using var env = await CreateEnvironmentAsync();
        // Trust authentication accepts any password for an existing role. Unknown credentials
        // are rejected by PostgreSQL under both trust and password authentication.
        var absentRole = "ci_absent_" + Guid.NewGuid().ToString("N");
        var wrongPassword = await TestAsync(env, server.Profile() with { Username = absentRole, Password = "wrong-password" });
        Assert.Equal(CheckStatus.Verified, wrongPassword.Status(ConnectorCheckIds.Connectivity));
        Assert.Equal(CheckStatus.Failed, wrongPassword.Status(ConnectorCheckIds.Authentication));
        Assert.Contains("check the user name and password", wrongPassword.Checks.Single(c => c.Id == ConnectorCheckIds.Authentication).Message);
        Assert.False(wrongPassword.CanProvision);

        using var unusedEndpoint = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork,
            System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
        unusedEndpoint.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        var port = ((System.Net.IPEndPoint)unusedEndpoint.LocalEndPoint!).Port;
        var refused = await TestAsync(env, server.Profile() with { Host = "127.0.0.1", Port = port });
        Assert.Equal(CheckStatus.Failed, refused.Status(ConnectorCheckIds.Connectivity));
        Assert.Equal(CheckStatus.Unknown, refused.Status(ConnectorCheckIds.Authentication));
        Assert.Matches("refused|did not respond|timed out", refused.Checks.Single(c => c.Id == ConnectorCheckIds.Connectivity).Message);

        var noCreate = await TestAsync(env, server.Profile(runtimeRole: false, username: server.NoCreate, password: server.NoCreatePassword));
        Assert.Equal(CheckStatus.Verified, noCreate.Status(ConnectorCheckIds.Authentication));
        Assert.Equal(CheckStatus.NotPermitted, noCreate.Status(ConnectorCheckIds.CreateDatabase));
        Assert.Contains("ALTER ROLE", noCreate.Checks.Single(c => c.Id == ConnectorCheckIds.CreateDatabase).Message);
        Assert.Equal(CheckStatus.Unknown, noCreate.Status(ConnectorCheckIds.RuntimeRole));
        Assert.False(noCreate.CanProvision);

        var badRuntime = await TestAsync(env, server.Profile() with { RuntimeUsername = absentRole, RuntimePassword = "wrong" });
        Assert.Equal(CheckStatus.Failed, badRuntime.Status(ConnectorCheckIds.RuntimeRole));
        Assert.False(badRuntime.CanProvision);
    }

    [Fact]
    public async Task Without_create_database_privilege_new_postgresql_projects_offer_the_sqlite_fallback()
    {
        // Such a profile is not saved any more; the role lost CREATEDB after it was saved (stored directly).
        PostgresConnectorServer.SkipUnlessConfigured();
        await using var env = await TestEnvironment.CreateAsync();
        server.InstallRootCertificate(env);
        await server.SeedProfileAsync(env, server.Profile(runtimeRole: false, username: server.NoCreate, password: server.NoCreatePassword));
        var error = await Assert.ThrowsAsync<StorageProvisioningUnavailableException>(() => CreateAsync(env, "billing", new ProjectStorageRequest { Provider = "postgresql" }));
        Assert.Contains(error.Reasons, r => r.Contains("cannot create databases", StringComparison.Ordinal));
        Assert.Empty(await DatabasesAsync(env, "billing"));
        await CreateAndIndexAsync(env, "billing", new ProjectStorageRequest { Provider = "sqlite", FallbackConfirmed = true, FallbackReason = error.Reasons[0] });
        Assert.Equal(ProjectStorageLabels.Sqlite, (await StorageOf(env, "billing")).Label);
    }

    [Fact]
    public async Task A_postgresql_project_gets_its_own_database_with_a_restricted_runtime_role()
    {
        await using var env = await CreateEnvironmentAsync();
        await CreateAndIndexAsync(env, "orders", new ProjectStorageRequest { Provider = "postgresql" });
        var database = Assert.Single(await DatabasesAsync(env, "orders"));
        Assert.Equal(StorageProviderKind.PostgreSql, database.Provider);
        Assert.Matches("^ci_orders_[0-9a-f]{10}$", database.Location);
        Assert.Equal(server.Owner, await server.ScalarAsync<string>($"SELECT pg_get_userbyid(datdba) FROM pg_database WHERE datname = '{database.Location}'"));
        Assert.True(await server.ScalarAsync<long>("SELECT COUNT(*) FROM kn_documents WHERE project_id = 'orders'", database.Location) > 0);
        // pgvector 0.8 or newer (the floating CI image moves to new releases, 1.0 since 2026-12-08).
        var pgvector = await server.ScalarAsync<string>("SELECT extversion FROM pg_extension WHERE extname = 'vector'", database.Location);
        Assert.True(Version.Parse(pgvector) >= new Version(0, 8), $"pgvector {pgvector}");

        // The runtime role reads and writes but cannot change the schema or create databases.
        await using (var runtime = server.Connect(server.Runtime, server.RuntimePassword, database.Location))
        {
            await runtime.OpenAsync();
            await using (var read = new NpgsqlCommand("SELECT COUNT(*) FROM kn_chunks", runtime)) Assert.True((long)(await read.ExecuteScalarAsync())! > 0);
            await using var ddl = new NpgsqlCommand("CREATE TABLE intruder (id int)", runtime);
            var denied = await Assert.ThrowsAsync<PostgresException>(() => ddl.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        }
        // Other roles cannot connect to the project database.
        await using (var other = server.Connect(server.NoCreate, server.NoCreatePassword, database.Location))
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => other.OpenAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }

        var status = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageStatusService>().GetAsync(Admin, "orders", true, Ct));
        Assert.True(status.Healthy, status.HealthMessage);
        Assert.Equal("postgresql", status.Storage);
        Assert.True(status.SizeBytes > 0);
        var search = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
            new SearchRequest { Query = "orderszeta1", Projects = ["orders"] }, Ct));
        Assert.Equal("postgresql", Assert.Single(search.Results.Take(1)).Storage);

        // The profile cannot be removed while projects use the server.
        await Assert.ThrowsAsync<InvalidOperationException>(() => env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<DatabaseConnectorService>().DeleteAsync(Admin, ConnectorTypes.PostgreSql, Ct);
            return true;
        }));
        var connectorTest = await TestAsync(env);
        Assert.True(connectorTest.Status(ConnectorCheckIds.ProjectDatabases) == CheckStatus.Verified,
            string.Join("; ", connectorTest.Checks.Select(check => $"{check.Id}={check.Status}: {check.Message}")));
    }

    [Fact]
    public async Task Federated_search_combines_sqlite_and_postgresql_projects_with_attribution()
    {
        await using var env = await CreateEnvironmentAsync();
        const string shared = "# Vendored\n\nThe vendored retry helper backs off exponentially before calling the payment gateway.\n";
        await CreateAndIndexAsync(env, "lite", new ProjectStorageRequest { Provider = "sqlite" }, WriteDocs(env, "lite", sharedText: shared));
        await CreateAndIndexAsync(env, "pg", new ProjectStorageRequest { Provider = "postgresql" }, WriteDocs(env, "pg", sharedText: shared));

        foreach (var mode in new[] { SearchModes.Keyword, SearchModes.Semantic, SearchModes.Hybrid })
        {
            var response = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
                new SearchRequest { Query = "warehouse ledger courier parcels", Mode = mode, Projects = ["lite", "pg"], PageSize = 20 }, Ct));
            Assert.Equal(mode, response.ModeUsed);
            Assert.Empty(response.FailedProjects);
            Assert.Equal(["lite", "pg"], response.Results.Select(r => r.ProjectId).Distinct().Order());
            Assert.Contains(response.Results, r => r.Storage == "sqlite");
            Assert.Contains(response.Results, r => r.Storage == "postgresql");
            Assert.All(response.Results, r => Assert.StartsWith($"{r.ProjectId}/docs/{r.Path}:", r.Citation));
            Assert.Equal(["postgresql", "sqlite"], response.Projects.Select(p => p.Storage).Order());
        }
        // The identical passage of both projects is collapsed into one result that names the other location.
        var vendored = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
            new SearchRequest { Query = "vendored retry helper exponentially", Mode = SearchModes.Keyword, Projects = ["lite", "pg"], CollapseDuplicates = true }, Ct));
        var top = vendored.Results.First();
        Assert.Equal("shared.md", top.Path);
        Assert.Single(top.AlsoFoundIn);
        Assert.NotEqual(top.ProjectId, top.AlsoFoundIn[0].ProjectId);
        Assert.DoesNotContain(vendored.Results.Skip(1), r => r.Path == "shared.md");
    }

    [Fact]
    public async Task Projects_move_between_sqlite_and_postgresql_with_validation()
    {
        await using var env = await CreateEnvironmentAsync();
        await CreateAndIndexAsync(env, "moving", new ProjectStorageRequest { Provider = "sqlite" });
        var before = (await env.Services.GetRequiredService<IKnowledgeIndexReader>().GetStatisticsAsync(["moving"], Ct))[0];

        var toPostgres = await ChangeAsync(env, "moving", "postgresql", StorageJobMethods.Copy);
        Assert.True(toPostgres.Status == StorageJobStatuses.Succeeded, $"{toPostgres.Status}: {toPostgres.Error}");
        Assert.True(toPostgres.Validation!.Passed);
        Assert.Equal(ProjectStorageLabels.PostgreSql, (await StorageOf(env, "moving")).Label);
        var afterCopy = (await env.Services.GetRequiredService<IKnowledgeIndexReader>().GetStatisticsAsync(["moving"], Ct))[0];
        Assert.Equal(before.Documents, afterCopy.Documents);
        Assert.Equal(before.Chunks, afterCopy.Chunks);
        Assert.Equal(before.Relations, afterCopy.Relations);
        Assert.Equal(before.EmbeddedChunks, afterCopy.EmbeddedChunks);
        // Vectors were copied: semantic search works on PostgreSQL without re-embedding.
        var semantic = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
            new SearchRequest { Query = "movingzeta2 component", Mode = SearchModes.Semantic, Projects = ["moving"] }, Ct));
        Assert.Equal(SearchModes.Semantic, semantic.ModeUsed);
        Assert.NotEmpty(semantic.Results);
        // New identities continue after the copied ones (identity sequences moved past the imported ids).
        Assert.Equal(IndexRunStatusSucceeded, (await env.IndexAsync("moving", full: true)).Status);

        var toSqlite = await ChangeAsync(env, "moving", "sqlite", StorageJobMethods.Reindex);
        Assert.True(toSqlite.Status == StorageJobStatuses.Succeeded, $"{toSqlite.Status}: {toSqlite.Error}");
        Assert.Equal(ProjectStorageLabels.Sqlite, (await StorageOf(env, "moving")).Label);
        var databases = await DatabasesAsync(env, "moving");
        Assert.Equal(3, databases.Count);
        Assert.Equal(2, databases.Count(d => d.State == Infrastructure.Storage.ProjectDatabaseStates.Retired));
        // The PostgreSQL database is kept (not deleted automatically).
        var postgres = databases.Single(d => d.Provider == StorageProviderKind.PostgreSql);
        Assert.Equal(1L, await server.ScalarAsync<long>($"SELECT COUNT(*) FROM pg_database WHERE datname = '{postgres.Location}'"));
    }

    [Fact]
    public async Task Postgresql_project_databases_stay_within_the_connection_budget()
    {
        await using var env = await CreateEnvironmentAsync(settings: new() { ["ContextIndex:Storage:PostgresMaxOpenDatabases"] = "2" });
        var ids = new[] { "bud-a", "bud-b", "bud-c", "bud-d" };
        foreach (var id in ids) await CreateAndIndexAsync(env, id, new ProjectStorageRequest { Provider = "postgresql" });
        var pool = env.Services.GetRequiredService<KnowledgeStorePool>();
        for (var i = 0; i < 3; i++)
        {
            var response = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
                new SearchRequest { Query = "warehouse ledger courier", Projects = ids, PageSize = 20 }, Ct));
            Assert.Empty(response.FailedProjects);
            Assert.Equal(ids.Order(), response.Results.Select(r => r.ProjectId).Distinct().Order());
            Assert.InRange(pool.Snapshot().Count(d => d.Provider == StorageProviderKind.PostgreSql && d.Connected), 0, 2);
        }
        var projectDatabases = (await Task.WhenAll(ids.Select(id => DatabasesAsync(env, id)))).SelectMany(d => d).ToList();
        var databases = projectDatabases.Select(d => d.Location).ToList();
        // Every project database pool is bounded by PostgresMaxPoolSizePerDatabase (default 5).
        var poolSize = new Infrastructure.Configuration.ProjectStorageOptions().PostgresMaxPoolSizePerDatabase;
        Assert.Equal(5, poolSize);
        using (var lease = await pool.AcquireAsync(projectDatabases.First(d => d.Provider == StorageProviderKind.PostgreSql), Ct))
            Assert.Equal(poolSize, new NpgsqlConnectionStringBuilder(((Infrastructure.PostgreSql.PostgresKnowledgeStore)lease.Store).DataSource.ConnectionString).MaxPoolSize);
        var connections = await server.ScalarAsync<long>(
            $"SELECT COUNT(*) FROM pg_stat_activity WHERE datname IN ({string.Join(",", databases.Select(d => "'" + d + "'"))})");
        // Connection budget (docs/DATABASE.md): PostgresMaxOpenDatabases × (pool size + 1 schema owner connection).
        Assert.InRange(connections, 0, 2 * (poolSize + 1));
    }

    private const Core.Indexing.IndexRunStatus IndexRunStatusSucceeded = Core.Indexing.IndexRunStatus.Succeeded;
}
