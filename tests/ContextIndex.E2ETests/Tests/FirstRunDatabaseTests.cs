// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Web;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A server without any user, for the database step of the first-run setup (one test per server).</summary>
public class FirstRunDatabaseServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new() { SeedAdministrator = false };
}

/// <summary>A first-run server whose database provider is fixed by configuration.</summary>
public sealed class FirstRunConfiguredDatabaseServerFixture : FirstRunDatabaseServerFixture
{
    protected override AppServerOptions Options => new() { SeedAdministrator = false, Settings = new Dictionary<string, string?> { ["ContextIndex:Database:Provider"] = "Sqlite" } };
}

/// <summary>Creates and drops PostgreSQL roles for the browser tests (CONTEXTINDEX_TEST_POSTGRES: a superuser connection string).</summary>
internal static class TestPostgresRoles
{
    public static string? AdminConnectionString => Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_POSTGRES") is { Length: > 0 } value ? value : null;

    public static NpgsqlConnectionStringBuilder Admin => new(AdminConnectionString);

    public static async Task<(string Role, string Password)> CreateWithoutCreateDbAsync()
    {
        var role = "ci_e2e_nocreate_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        var password = "Nc-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(10));
        await ExecuteAsync($"CREATE ROLE {role} LOGIN NOCREATEDB PASSWORD '{password}'");
        return (role, password);
    }

    public static Task DropAsync(string role)
    {
        NpgsqlConnection.ClearAllPools();
        return ExecuteAsync($"DROP ROLE IF EXISTS {role}");
    }

    public static async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(AdminConnectionString) { Database = "postgres", Pooling = false }.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

/// <summary>First-run setup, database step: SQLite is the default and needs no input.</summary>
public sealed class FirstRunSqliteDatabaseTests(FirstRunDatabaseServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<FirstRunDatabaseServerFixture>(fixture, playwright), IClassFixture<FirstRunDatabaseServerFixture>
{
    protected override (string User, string Password)? DefaultUser => null;

    [Fact]
    public async Task Sqlite_needs_no_input_and_the_administrator_is_created_in_it()
    {
        await Page.GotoAsync("/account/setup");
        var step = Page.GetByTestId("setup-database");
        await Expect(step).ToContainTextAsync("1 · Database");
        await Expect(Page.GetByTestId("setup-database-current")).ToHaveTextAsync("Users, settings and projects are stored in SQLite (local file).");
        await Expect(step).ToContainTextAsync("changing the management database later starts with an empty database");
        await Expect(step.GetByRole(AriaRole.Link, new() { Name = "Use PostgreSQL instead" })).ToHaveAttributeAsync("href", "/account/setup?database=postgresql");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "2 · Administrator" })).ToBeVisibleAsync();

        await Page.Locator("#setupToken").FillAsync(Server.IssueSetupToken());
        await Page.GetByLabel("User name").FillAsync("admin");
        await Page.GetByLabel("Password", new() { Exact = true }).FillAsync(AppServer.AdminPassword);
        await Page.GetByLabel("Confirm password").FillAsync(AppServer.AdminPassword);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Create administrator" }).ClickAsync();
        await CompleteSetupAfterAdministratorAsync();
        Assert.Equal(DatabaseProvider.Sqlite, Server.Services.GetRequiredService<EffectiveDatabase>().Provider);
        Assert.False(File.Exists(Path.Combine(Server.DataDirectory, "database.json")));
        Assert.False(Server.Services.GetRequiredService<HostRestart>().Requested);
        await AssertHealthyAsync();
    }
}

/// <summary>First-run setup, database step: a database set by configuration is shown read-only.</summary>
public sealed class FirstRunConfiguredDatabaseTests(FirstRunConfiguredDatabaseServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<FirstRunConfiguredDatabaseServerFixture>(fixture, playwright), IClassFixture<FirstRunConfiguredDatabaseServerFixture>
{
    protected override (string User, string Password)? DefaultUser => null;

    [Fact]
    public async Task A_configured_database_is_shown_read_only()
    {
        await Page.GotoAsync("/account/setup?database=postgresql");
        await Expect(Page.GetByTestId("setup-database-configured"))
            .ToHaveTextAsync("The database is set by configuration (appsettings or environment variables): SQLite (local file).");
        await Expect(Page.GetByTestId("setup-postgres-form")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("setup-use-postgres")).ToHaveCountAsync(0);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Create administrator" })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }
}

/// <summary>
/// First-run setup, database step with PostgreSQL (CONTEXTINDEX_TEST_POSTGRES): a role without CREATEDB is refused with the fix;
/// a role that passes every check is saved, the host restarts with the new database, the connection is stored under Database
/// connections and the administrator is created in PostgreSQL.
/// </summary>
public sealed class FirstRunPostgresDatabaseTests(FirstRunDatabaseServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<FirstRunDatabaseServerFixture>(fixture, playwright), IClassFixture<FirstRunDatabaseServerFixture>
{
    protected override (string User, string Password)? DefaultUser => null;

    private ILocator Check(string id) => Page.GetByTestId("connector-checks").Locator($"[data-check={id}]");

    private async Task FillAsync(string user, string password, string database)
    {
        var admin = TestPostgresRoles.Admin;
        await Page.GetByLabel("Host name or IP address").FillAsync(admin.Host!);
        await Page.GetByLabel("Port", new() { Exact = true }).FillAsync(admin.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await Page.GetByLabel("Provisioning user").FillAsync(user);
        await Page.GetByLabel("Password", new() { Exact = true }).FillAsync(password);
        await Page.GetByLabel("Management database name").FillAsync(database);
        await Page.GetByLabel("TLS mode").SelectOptionAsync(ConnectorSslModes.Prefer);
    }

    [Fact]
    public async Task Postgresql_is_used_only_when_every_check_passes_and_the_host_restarts_with_it()
    {
        Assert.SkipWhen(TestPostgresRoles.AdminConnectionString is null,
            "Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL superuser connection string (with pgvector) to run this test.");
        var database = "contextindex_e2e_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        var (role, rolePassword) = await TestPostgresRoles.CreateWithoutCreateDbAsync();
        var restarted = false;
        try
        {
            var setupToken = Server.IssueSetupToken();
            await Page.GotoAsync("/account/setup");
            await Page.GetByTestId("setup-use-postgres").ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex("/account/setup\\?database=postgresql$"));
            await Expect(Page.GetByTestId("setup-database")).ToContainTextAsync("The user needs CREATEDB");
            // The administrator form follows once the database is chosen.
            await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Create administrator" })).ToHaveCountAsync(0);

            // A role without CREATEDB: refused with the fix, nothing saved, the password is not sent back. The setup token is entered once
            // (this browser does not need it again).
            await FillAsync(role, rolePassword, database);
            await Page.Locator("#pgSetupToken").FillAsync(setupToken);
            await Page.GetByRole(AriaRole.Button, new() { Name = "Test and use PostgreSQL" }).ClickAsync();
            await Expect(Page.GetByTestId("setup-postgres-refused")).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await Expect(Check("create-database")).ToContainTextAsync("Not permitted");
            await Expect(Check("create-database")).ToContainTextAsync($"ALTER ROLE \"{role}\" CREATEDB;");
            await Expect(Page.GetByTestId("createdb-required")).ToBeVisibleAsync();
            await Expect(Page.GetByLabel("Provisioning user")).ToHaveValueAsync(role);
            await Expect(Page.GetByLabel("Password", new() { Exact = true })).ToHaveValueAsync("");
            Assert.DoesNotContain(rolePassword, await Page.ContentAsync(), StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(Server.DataDirectory, "database.json")));
            Assert.False(Server.Services.GetRequiredService<HostRestart>().Requested);

            // Test connection with a role that can create databases: every requirement verified, still nothing saved.
            var admin = TestPostgresRoles.Admin;
            var password = string.IsNullOrEmpty(admin.Password) ? "unused-with-trust-auth" : admin.Password;
            await FillAsync(admin.Username!, password, database);
            await Page.GetByRole(AriaRole.Button, new() { Name = "Test connection" }).ClickAsync();
            await Expect(Page.GetByTestId("connector-checks")).ToContainTextAsync("Ready to provision project databases", new() { Timeout = 30_000 });
            await Expect(Check("create-database")).ToContainTextAsync("Verified");
            Assert.False(File.Exists(Path.Combine(Server.DataDirectory, "database.json")));

            // Test and use: saved (encrypted) and the host restarts with PostgreSQL.
            await FillAsync(admin.Username!, password, database);
            await Page.GetByRole(AriaRole.Button, new() { Name = "Test and use PostgreSQL" }).ClickAsync();
            await Expect(Page.GetByTestId("setup-restarting")).ToContainTextAsync("Restarting with the new database", new() { Timeout = 30_000 });
            Assert.True(Server.Services.GetRequiredService<HostRestart>().Requested);
            var selection = await File.ReadAllTextAsync(Path.Combine(Server.DataDirectory, "database.json"));
            Assert.DoesNotContain(database, selection, StringComparison.Ordinal);
            Assert.DoesNotContain("Password", selection, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(Server.DataDirectory, "setup-connector.json")));

            // The host of the browser tests is not started by Program: the fixture restarts it as Program would.
            await Page.GotoAsync("about:blank");
            await Fixture.RestartAsync(new Dictionary<string, string?>(), seedAdministrator: false);
            restarted = true;
            Assert.Equal(DatabaseProvider.PostgreSql, Server.Services.GetRequiredService<EffectiveDatabase>().Provider);
            // The connection was saved under Database connections from the same values (file removed afterwards).
            var profile = await Server.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().GetSettingsAsync(ConnectorTypes.PostgreSql, CancellationToken.None));
            Assert.NotNull(profile);
            Assert.Equal(admin.Username, profile!.Username);
            Assert.False(File.Exists(Path.Combine(Server.DataDirectory, "setup-connector.json")));

            await Page.GotoAsync(Server.BaseUrl + "/account/setup");
            await Expect(Page.GetByTestId("setup-database-current")).ToHaveTextAsync("Users, settings and projects are stored in PostgreSQL + pgvector.");
            await Page.GetByLabel("User name").FillAsync("admin");
            await Page.GetByLabel("Password", new() { Exact = true }).FillAsync(AppServer.AdminPassword);
            await Page.GetByLabel("Confirm password").FillAsync(AppServer.AdminPassword);
            await Page.GetByRole(AriaRole.Button, new() { Name = "Create administrator" }).ClickAsync();
            await CompleteSetupAfterAdministratorAsync();
            Assert.True(await Server.WithScopeAsync(async sp => !await sp.GetRequiredService<ContextIndex.Modules.Identity.SetupService>().IsSetupRequiredAsync()));
            await AssertHealthyAsync();
        }
        finally
        {
            await TestPostgresRoles.DropAsync(role);
            if (restarted)
            {
                // Back to SQLite; drop the temporary PostgreSQL database while no server uses it.
                await Page.GotoAsync("about:blank");
                await Fixture.RestartAsync(new Dictionary<string, string?>(), seedAdministrator: false, whileStopped: async () =>
                {
                    File.Delete(Path.Combine(Server.DataDirectory, "database.json"));
                    NpgsqlConnection.ClearAllPools();
                    await TestPostgresRoles.ExecuteAsync($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)");
                });
            }
            else
            {
                File.Delete(Path.Combine(Server.DataDirectory, "database.json"));
                File.Delete(Path.Combine(Server.DataDirectory, "setup-connector.json"));
            }
        }
    }
}
