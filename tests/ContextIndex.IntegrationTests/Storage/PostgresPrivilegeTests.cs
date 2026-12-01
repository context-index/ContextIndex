// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static ContextIndex.IntegrationTests.Storage.StorageTestSupport;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// PostgreSQL is not usable without CREATEDB: a connection whose provisioning role cannot create databases is not saved, not
/// the default for new projects and not the management database (service and HTTP API with RFC 7807 problems), and the
/// recurring check notifies administrators once when the right is revoked later and resolves the notification when it is back.
/// Runs against a real server (<see cref="PostgresConnectorServer"/>); the roles it creates are dropped afterwards.
/// </summary>
public sealed class PostgresPrivilegeTests(PostgresConnectorServer server) : IClassFixture<PostgresConnectorServer>
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private DatabaseConnectorRequest NoCreateProfile() => server.Profile(runtimeRole: false, username: server.NoCreate, password: server.NoCreatePassword);

    private string ManagementConnectionString(string role, string password, string database) =>
        new NpgsqlConnectionStringBuilder(PostgresConnectorServer.AdminConnectionString) { Username = role, Password = password, Database = database }.ConnectionString;

    [Fact]
    public void The_check_runs_hourly_by_default_never_more_often_than_every_five_minutes_and_zero_turns_it_off()
    {
        Assert.Equal(TimeSpan.FromHours(1), DatabaseConnectorHealthMonitor.Interval(new Infrastructure.Configuration.ProjectStorageOptions()));
        Assert.Equal(TimeSpan.FromMinutes(5), DatabaseConnectorHealthMonitor.Interval(new Infrastructure.Configuration.ProjectStorageOptions { ConnectorCheckIntervalMinutes = 1 }));
        Assert.Equal(TimeSpan.FromMinutes(90), DatabaseConnectorHealthMonitor.Interval(new Infrastructure.Configuration.ProjectStorageOptions { ConnectorCheckIntervalMinutes = 90 }));
        Assert.Null(DatabaseConnectorHealthMonitor.Interval(new Infrastructure.Configuration.ProjectStorageOptions { ConnectorCheckIntervalMinutes = 0 }));
    }

    [Fact]
    public async Task A_connection_whose_provisioning_role_cannot_create_databases_is_not_saved()
    {
        PostgresConnectorServer.SkipUnlessConfigured();
        await using var env = await TestEnvironment.CreateAsync();
        var error = await Assert.ThrowsAsync<CreateDatabasePrivilegeMissingException>(() => env.WithScopeAsync(sp =>
            sp.GetRequiredService<DatabaseConnectorService>().CreateAsync(Admin, ConnectorTypes.PostgreSql, NoCreateProfile(), Ct)));
        Assert.StartsWith("The PostgreSQL connection was not saved.", error.Message, StringComparison.Ordinal);
        Assert.Contains($"ALTER ROLE \"{server.NoCreate}\" CREATEDB;", error.Message, StringComparison.Ordinal);
        Assert.Equal(server.NoCreate, error.Role);
        Assert.Equal($"ALTER ROLE \"{server.NoCreate}\" CREATEDB;", error.Fix);
        Assert.Equal(CheckStatus.NotPermitted, error.Report!.Status(ConnectorCheckIds.CreateDatabase));
        Assert.Equal(0, await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().DatabaseConnectors.CountAsync()));
        var audit = await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == "database-connector.save-refused").ToListAsync());
        Assert.Single(audit);
        Assert.DoesNotContain(server.NoCreatePassword, audit[0].Details ?? "", StringComparison.Ordinal);

        // A role with CREATEDB is saved, with the test of the saved values as its last check.
        var saved = await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().CreateAsync(Admin, ConnectorTypes.PostgreSql, server.Profile(), Ct));
        Assert.True(saved.LastTestSucceeded);
        Assert.Equal(ConnectorTestTriggers.Save, saved.LastTest!.Trigger);

        // Editing it to the role without CREATEDB is refused as well (no project database uses it yet); the stored values stay.
        var update = await Assert.ThrowsAsync<CreateDatabasePrivilegeMissingException>(() => env.WithScopeAsync(sp =>
            sp.GetRequiredService<DatabaseConnectorService>().UpdateAsync(Admin, ConnectorTypes.PostgreSql, NoCreateProfile() with { Version = saved.Version }, Ct)));
        Assert.Contains("ALTER ROLE", update.Message, StringComparison.Ordinal);
        var after = (await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().GetAsync(Admin, ConnectorTypes.PostgreSql, Ct)))!;
        Assert.Equal(server.Owner, after.Username);
        Assert.Equal(saved.Version, after.Version);
    }

    [Fact]
    public async Task Postgresql_is_not_the_default_for_new_projects_without_a_connection_that_can_create_databases()
    {
        PostgresConnectorServer.SkipUnlessConfigured();
        await using var env = await TestEnvironment.CreateAsync();
        var connectors = (IServiceProvider sp) => sp.GetRequiredService<DatabaseConnectorService>();
        var none = await Assert.ThrowsAsync<InvalidOperationException>(() => env.WithScopeAsync(async sp =>
        {
            await connectors(sp).EnsureUsableForNewProjectsAsync(Admin, Ct);
            return true;
        }));
        Assert.Contains("No PostgreSQL connection is configured", none.Message, StringComparison.Ordinal);

        // The right was revoked after the profile was saved (simulated by storing the profile directly).
        await server.SeedProfileAsync(env, NoCreateProfile());
        var refused = await Assert.ThrowsAsync<CreateDatabasePrivilegeMissingException>(() => env.WithScopeAsync(async sp =>
        {
            await connectors(sp).EnsureUsableForNewProjectsAsync(Admin, Ct);
            return true;
        }));
        Assert.StartsWith("PostgreSQL cannot be the default for new projects.", refused.Message, StringComparison.Ordinal);
        // The check is stored as the profile's last check.
        var view = (await env.WithScopeAsync(sp => connectors(sp).GetAsync(Admin, ConnectorTypes.PostgreSql, Ct)))!;
        Assert.True(view.LastTest!.LacksCreateDatabase);
    }

    [Fact]
    public async Task The_management_database_refuses_a_postgresql_role_that_cannot_create_databases()
    {
        PostgresConnectorServer.SkipUnlessConfigured();
        await using var env = await TestEnvironment.CreateAsync();
        var database = "ci_t_mgmt_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        var service = (IServiceProvider sp) => sp.GetRequiredService<ManagementDatabaseService>();
        var noCreate = new ManagementDatabaseRequest
        {
            Provider = "postgresql", ConnectionString = ManagementConnectionString(server.NoCreate, server.NoCreatePassword, database),
        };

        var test = await env.WithScopeAsync(sp => service(sp).TestAsync(Admin, noCreate, Ct));
        Assert.False(test.Success);
        Assert.False(test.CanCreateDatabases);
        Assert.Contains("needs CREATEDB", test.Privilege, StringComparison.Ordinal);
        Assert.Contains($"ALTER ROLE \"{server.NoCreate}\" CREATEDB;", test.Privilege, StringComparison.Ordinal);

        var error = await Assert.ThrowsAsync<CreateDatabasePrivilegeMissingException>(() => env.WithScopeAsync(sp => service(sp).SaveAsync(Admin, noCreate, Ct)));
        Assert.StartsWith("The management database was not changed.", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(env.DataDirectory, "database.json")));

        // A role that can create databases (the server's administrator): the test reports it and the selection is saved (takes
        // effect after a restart).
        var owner = noCreate with
        {
            ConnectionString = new NpgsqlConnectionStringBuilder(PostgresConnectorServer.AdminConnectionString) { Database = database }.ConnectionString,
        };
        var ok = await env.WithScopeAsync(sp => service(sp).TestAsync(Admin, owner, Ct));
        Assert.True(ok.Success, ok.Message);
        Assert.True(ok.CanCreateDatabases);
        Assert.Contains("can create databases (CREATEDB)", ok.Privilege, StringComparison.Ordinal);
        var view = await env.WithScopeAsync(sp => service(sp).SaveAsync(Admin, owner, Ct));
        Assert.Equal("postgresql", view.PendingProvider);
        Assert.True(view.RestartRequired);
        Assert.Equal(Infrastructure.Configuration.DatabaseProvider.PostgreSql, DatabaseBootstrap.ReadSelection(new Infrastructure.Configuration.DataPaths(env.DataDirectory))!.Provider);
    }

    [Fact]
    public async Task The_recurring_check_notifies_once_when_createdb_is_revoked_and_resolves_when_it_is_back()
    {
        PostgresConnectorServer.SkipUnlessConfigured();
        var role = "ci_t_revoke_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        var password = "Rv-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        await server.ExecuteAsync($"CREATE ROLE {role} LOGIN CREATEDB PASSWORD '{password}'");
        try
        {
            await using var env = await TestEnvironment.CreateAsync();
            var monitor = env.Services.GetRequiredService<DatabaseConnectorHealthMonitor>();
            async Task<List<NotificationItem>> OpenAsync() => (await env.WithScopeAsync(sp => sp.GetRequiredService<NotificationService>().ListAsync(Admin, false, null, 100, Ct)))
                .Items.Where(n => n.Kind == NotificationKinds.DatabaseConnectorCheckFailed).ToList();

            // Without a profile nothing is checked.
            Assert.Null(await monitor.CheckAsync(Ct));

            await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().CreateAsync(Admin, ConnectorTypes.PostgreSql,
                server.Profile(runtimeRole: false, username: role, password: password), Ct));
            var passing = await monitor.CheckAsync(Ct);
            Assert.True(passing!.CanProvision, string.Join("; ", passing.Checks.Select(c => $"{c.Id}={c.Status}: {c.Message}")));
            Assert.Empty(await OpenAsync());

            await server.ExecuteAsync($"ALTER ROLE {role} NOCREATEDB");
            var failing = await monitor.CheckAsync(Ct);
            Assert.Equal(CheckStatus.NotPermitted, failing!.Status(ConnectorCheckIds.CreateDatabase));
            Assert.Equal(ConnectorTestTriggers.Scheduled, failing.Trigger);
            // A second failing check keeps the one notification (deduplicated by key) and counts the occurrence.
            var again = await monitor.CheckAsync(Ct);
            var open = Assert.Single(await OpenAsync());
            Assert.Equal("warning", open.Severity);
            Assert.Equal(2, open.Occurrences);
            Assert.Contains($"{server.Host}:{server.Port}", open.Title, StringComparison.Ordinal);
            Assert.Contains($"ALTER ROLE \"{role}\" CREATEDB;", open.Message, StringComparison.Ordinal);
            Assert.Equal("/admin/database-connections", NotificationService.LinkFor(open.Kind, null));
            // The page shows the last check: time, automatic trigger and result.
            var view = (await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().GetAsync(Admin, ConnectorTypes.PostgreSql, Ct)))!;
            Assert.False(view.LastTestSucceeded);
            Assert.Equal(ConnectorTestTriggers.Scheduled, view.LastTest!.Trigger);
            Assert.Equal(again!.TestedAt.ToUnixTimeMilliseconds(), view.LastTestedAt!.Value.ToUnixTimeMilliseconds());

            await server.ExecuteAsync($"ALTER ROLE {role} CREATEDB");
            Assert.True((await monitor.CheckAsync(Ct))!.CanProvision);
            Assert.Empty(await OpenAsync());
            var history = (await env.WithScopeAsync(sp => sp.GetRequiredService<NotificationService>().ListAsync(Admin, true, null, 100, Ct))).Items
                .Where(n => n.Kind == NotificationKinds.DatabaseConnectorCheckFailed).ToList();
            Assert.NotNull(Assert.Single(history).ResolvedAt);

            // A changed password is reported the same way (authentication), and removing the profile clears the notification.
            await server.ExecuteAsync($"ALTER ROLE {role} PASSWORD 'Changed-{password}'");
            var rejected = await monitor.CheckAsync(Ct);
            if (rejected!.Status(ConnectorCheckIds.Authentication) == CheckStatus.Failed)
            {
                Assert.Single(await OpenAsync());
            }
            await env.WithScopeAsync(async sp =>
            {
                await sp.GetRequiredService<DatabaseConnectorService>().DeleteAsync(Admin, ConnectorTypes.PostgreSql, Ct);
                return true;
            });
            Assert.Null(await monitor.CheckAsync(Ct));
            Assert.Empty(await OpenAsync());
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await server.ExecuteAsync($"DROP ROLE IF EXISTS {role}");
        }
    }

    [Fact]
    public async Task The_http_api_answers_a_missing_createdb_privilege_with_a_problem()
    {
        PostgresConnectorServer.SkipUnlessConfigured();
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);

        static async Task<JsonElement> ProblemAsync(HttpResponseMessage response)
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal(409, problem.GetProperty("status").GetInt32());
            Assert.Equal("create-database-privilege-missing", problem.GetProperty("code").GetString());
            Assert.False(problem.TryGetProperty("stackTrace", out _));
            return problem;
        }

        var profile = NoCreateProfile();
        var created = await ProblemAsync(await admin.PostAsJsonAsync("/api/v1/admin/database-connectors/postgresql", profile));
        Assert.Equal("Database creation privilege missing", created.GetProperty("title").GetString());
        Assert.Equal(server.NoCreate, created.GetProperty("role").GetString());
        Assert.Equal($"ALTER ROLE \"{server.NoCreate}\" CREATEDB;", created.GetProperty("fix").GetString());
        Assert.Contains(created.GetProperty("reasons").EnumerateArray(), r => r.GetString()!.Contains("cannot create databases", StringComparison.Ordinal));
        Assert.DoesNotContain(server.NoCreatePassword, created.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/v1/admin/database-connectors/postgresql")).StatusCode);

        // No saved connection: PostgreSQL cannot be the default for new projects.
        var noProfile = await admin.PutAsJsonAsync("/api/v1/admin/storage/defaults", new { defaultProvider = "postgresql" });
        Assert.Equal(HttpStatusCode.Conflict, noProfile.StatusCode);

        // The management database: the test reports the privilege, the selection is refused.
        var database = "ci_t_mgmt_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        var selection = new { provider = "postgresql", connectionString = ManagementConnectionString(server.NoCreate, server.NoCreatePassword, database) };
        var test = await admin.PostAsJsonAsync("/api/v1/admin/database/test", selection);
        Assert.Equal(HttpStatusCode.OK, test.StatusCode);
        var result = JsonDocument.Parse(await test.Content.ReadAsStringAsync()).RootElement;
        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.False(result.GetProperty("canCreateDatabases").GetBoolean());
        var refused = await ProblemAsync(await admin.PutAsJsonAsync("/api/v1/admin/database/selection", selection));
        Assert.Equal(server.NoCreate, refused.GetProperty("role").GetString());
        Assert.DoesNotContain(server.NoCreatePassword, refused.GetRawText(), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(factory.DataDirectory, "database.json")));
        var current = JsonDocument.Parse(await admin.GetStringAsync("/api/v1/admin/database")).RootElement;
        Assert.Equal("sqlite", current.GetProperty("provider").GetString());
        Assert.False(current.TryGetProperty("connectionString", out _));
    }
}
