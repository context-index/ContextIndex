// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ContextIndex.TestSupport;
using Npgsql;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Administration → Database: connection tests, saving a selection, PostgreSQL (optional) and the locked state.</summary>
public sealed class DatabaseTests(ServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    private ILocator ConnectionString => Page.GetByLabel("Connection string", new() { Exact = true });
    private ILocator TestButton => Page.GetByRole(AriaRole.Button, new() { Name = "Test connection" });

    [Fact]
    public async Task Sqlite_connection_can_be_tested_and_invalid_strings_are_reported()
    {
        await GotoAsync("/admin/database");
        await Expect(Page.Locator(".ci-db-facts")).ToContainTextAsync("SQLite (local file)");
        await Expect(Page.Locator(".ci-db-facts")).ToContainTextAsync(Server.DataDirectory);

        // Default SQLite file of the data directory.
        await TestButton.ClickAsync();
        await Expect(Page.Locator(".ci-callout-success").Filter(new() { HasTextRegex = new Regex("SQLite [0-9.]+ with FTS5\\.") })).ToBeVisibleAsync();

        // Malformed and unusable connection strings.
        await ConnectionString.FillAsync("Data Source=x.db;Bogus Keyword=1");
        await TestButton.ClickAsync();
        await Expect(Page.Locator(".ci-callout").Filter(new() { HasText = "Bogus Keyword" })).ToBeVisibleAsync();
        // Refused before SQLite sees them: a setting the product does not allow, and a file outside the data directory.
        await ConnectionString.FillAsync("Data Source=x.db;Mode=ReadOnly");
        await TestButton.ClickAsync();
        await Expect(Page.Locator(".ci-callout-error").Filter(new() { HasText = "is not allowed here" })).ToBeVisibleAsync();
        await ConnectionString.FillAsync($"Data Source={Path.Combine(Server.Root, "missing", "dir", "x.db")}");
        await TestButton.ClickAsync();
        await Expect(Page.Locator(".ci-callout-error").Filter(new() { HasText = "directly in the data directory" })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Saving_a_selection_warns_that_a_restart_and_reindex_are_needed()
    {
        await GotoAsync("/admin/database");
        await Page.GetByLabel("Connection string", new() { Exact = true }).FillAsync("Data Source=management-test.db");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save selection" }).ClickAsync();
        await ConfirmDialogAsync("Save selection");
        await Expect(Page.GetByText("Selection saved. Restart ContextIndex, then re-index all projects – existing data is not migrated.").First).ToBeVisibleAsync();
        await Expect(Page.GetByText(new Regex("SQLite \\(local file\\) was selected on .* by Administrator; it takes effect after a restart\\."))).ToBeVisibleAsync();
        Assert.True(File.Exists(Path.Combine(Server.DataDirectory, "database.json")));
        // The class shares one server: the other tests expect no saved selection.
        File.Delete(Path.Combine(Server.DataDirectory, "database.json"));

        await GotoAsync("/admin/audit");
        await Expect(Page.Locator(".ci-table tbody tr").Filter(new() { HasText = "database.selection-saved" }).First).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_saved_postgresql_connection_can_be_used_without_revealing_its_password()
    {
        const string secret = "E2e-Saved-Connection-Secret-41!";
        // A real server when configured (the test then succeeds), otherwise an unreachable one (the test reports the failure).
        var configured = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_POSTGRES");
        var real = string.IsNullOrWhiteSpace(configured) ? null : new NpgsqlConnectionStringBuilder(configured);
        var source = Page.GetByTestId("connection-source");
        var databaseName = Page.GetByLabel("Management database name");

        // Without a saved connection the page points to Database connections and keeps the manual connection string.
        await GotoAsync("/admin/database");
        await Page.GetByTestId("change-database").GetByText("PostgreSQL + pgvector", new() { Exact = true }).ClickAsync();
        var none = Page.GetByTestId("no-saved-connection");
        await Expect(none).ToContainTextAsync("No saved PostgreSQL connection");
        await Expect(none.GetByRole(AriaRole.Link, new() { Name = "Create a saved connection" })).ToHaveAttributeAsync("href", "/admin/database-connections");
        await Expect(ConnectionString).ToBeVisibleAsync();

        await Server.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().CreateAsync(AppServer.AdminScope, ConnectorTypes.PostgreSql,
            new DatabaseConnectorRequest
            {
                Host = real?.Host ?? "127.0.0.1", Port = real?.Port ?? 1, Username = real?.Username ?? "ci_owner",
                Password = string.IsNullOrEmpty(real?.Password) ? secret : real.Password, SslMode = ConnectorSslModes.Disable,
                CertificateValidation = ConnectorCertificateValidation.None, ConnectTimeoutSeconds = 3,
            }, CancellationToken.None));
        var name = TestPostgresDatabases.NewName("browser");
        try
        {
            await GotoAsync("/admin/database");
            await Page.GetByTestId("change-database").GetByText("PostgreSQL + pgvector", new() { Exact = true }).ClickAsync();
            // The saved connection is the default source: host and port are shown, the password is not.
            var saved = source.GetByRole(AriaRole.Radio, new() { NameRegex = new Regex("^Use saved connection: ") });
            await Expect(saved).ToBeCheckedAsync();
            await Expect(source).ToContainTextAsync($"Use saved connection: {real?.Host ?? "127.0.0.1"}:{real?.Port ?? 1}");
            await Expect(databaseName).ToHaveValueAsync("contextindex");
            await Expect(ConnectionString).ToHaveCountAsync(0);
            await Expect(Page.GetByTestId("change-database")).ToContainTextAsync("A switch is a migration, not a hot swap");

            await databaseName.FillAsync(name);
            await TestButton.ClickAsync();
            if (real is null)
            {
                await Expect(Page.Locator(".ci-callout-error").First).ToBeVisibleAsync(new() { Timeout = 30_000 });
            }
            else
            {
                var success = Page.Locator(".ci-callout-success").Filter(new() { HasTextRegex = new Regex("PostgreSQL [0-9.]+") });
                await Expect(success).ToContainTextAsync("does not exist yet and will be created", new() { Timeout = 30_000 });
            }
            Assert.DoesNotContain(secret, await Page.ContentAsync(), StringComparison.Ordinal);

            // The manual connection string stays available.
            await source.GetByText("Enter connection string manually", new() { Exact = true }).ClickAsync();
            await Expect(ConnectionString).ToBeVisibleAsync();
            await Expect(databaseName).ToHaveCountAsync(0);
            await source.GetByText(new Regex("^Use saved connection: ")).ClickAsync();
            await Expect(databaseName).ToHaveValueAsync(name);

            // Saving stores the connection built on the server, encrypted (the restart and migration warnings stay).
            await Page.GetByRole(AriaRole.Button, new() { Name = "Save selection" }).ClickAsync();
            await ConfirmDialogAsync("Save selection");
            await Expect(Page.GetByText(new Regex("PostgreSQL \\+ pgvector was selected on .* it takes effect after a restart\\."))).ToBeVisibleAsync();
            var json = await File.ReadAllTextAsync(Path.Combine(Server.DataDirectory, "database.json"));
            Assert.DoesNotContain(secret, json, StringComparison.Ordinal);
            Assert.DoesNotContain(name, json, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, await Page.ContentAsync(), StringComparison.Ordinal);
            await AssertHealthyAsync();
        }
        finally
        {
            File.Delete(Path.Combine(Server.DataDirectory, "database.json"));
            await Server.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().DeleteAsync(AppServer.AdminScope, ConnectorTypes.PostgreSql,
                CancellationToken.None));
        }
    }

    [Fact]
    public async Task Postgresql_connection_can_be_tested_and_selected()
    {
        var connection = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_POSTGRES");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL (with pgvector) connection string to run this test.");
        var builder = new NpgsqlConnectionStringBuilder(connection) { Database = TestPostgresDatabases.NewName("browser") };

        await GotoAsync("/admin/database");
        await Page.GetByTestId("change-database").GetByText("PostgreSQL + pgvector", new() { Exact = true }).ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Radio, new() { Name = "PostgreSQL + pgvector" })).ToBeCheckedAsync();

        // Unreachable server.
        await ConnectionString.FillAsync("Host=127.0.0.1;Port=1;Database=x;Username=postgres;Timeout=3");
        await TestButton.ClickAsync();
        await Expect(Page.Locator(".ci-callout-error").First).ToBeVisibleAsync(new() { Timeout = 30_000 });

        // Reachable server, database not created yet.
        await ConnectionString.FillAsync(builder.ConnectionString);
        await TestButton.ClickAsync();
        var success = Page.Locator(".ci-callout-success").Filter(new() { HasTextRegex = new Regex("PostgreSQL [0-9.]+") });
        await Expect(success).ToContainTextAsync("does not exist yet and will be created", new() { Timeout = 30_000 });

        await Page.GetByRole(AriaRole.Button, new() { Name = "Save selection" }).ClickAsync();
        await ConfirmDialogAsync("Save selection");
        await Expect(Page.GetByText(new Regex("PostgreSQL \\+ pgvector was selected on .* it takes effect after a restart\\."))).ToBeVisibleAsync();
        await AssertHealthyAsync();

        // After a restart the selection is in effect (database created by the migrations).
        try
        {
            await Page.GotoAsync("about:blank"); // leave the circuit before the server stops
            await Fixture.RestartAsync(new Dictionary<string, string?>());
            var database = Server.Services.GetRequiredService<EffectiveDatabase>();
            Assert.Equal(DatabaseProvider.PostgreSql, database.Provider);
            await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
            await GotoAsync("/admin/database");
            await Expect(Page.Locator(".ci-db-facts")).ToContainTextAsync("PostgreSQL + pgvector");
            await AssertHealthyAsync();
        }
        finally
        {
            // Back to SQLite; drop the temporary PostgreSQL database while no server uses it.
            await Page.GotoAsync("about:blank");
            await Fixture.RestartAsync(new Dictionary<string, string?>(), whileStopped: async () =>
            {
                File.Delete(Path.Combine(Server.DataDirectory, "database.json"));
                NpgsqlConnection.ClearAllPools();
                await using var admin = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connection) { Database = "postgres" }.ConnectionString);
                await admin.OpenAsync();
                await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{builder.Database}\" WITH (FORCE)", admin);
                await drop.ExecuteNonQueryAsync();
            });
        }
    }

    [Fact]
    public async Task The_switch_warning_the_migration_placeholder_and_the_createdb_rule_are_shown()
    {
        await GotoAsync("/admin/database");
        var warning = Page.GetByTestId("management-database-warning");
        await Expect(warning).ToContainTextAsync("does not move users, settings, API keys, projects, history or other management data");
        await Expect(warning).ToContainTextAsync("each project can be moved between SQLite and PostgreSQL later");
        // SQLite to SQLite: no migration option.
        var migrate = Page.GetByTestId("migrate-management-data");
        await Expect(migrate).ToHaveCountAsync(0);

        await Page.GetByTestId("change-database").GetByText("PostgreSQL + pgvector", new() { Exact = true }).ClickAsync();
        await Expect(migrate).ToContainTextAsync("Migrate existing data from SQLite to PostgreSQL");
        await Expect(migrate).ToContainTextAsync("This feature is currently not available.");
        await Expect(migrate.GetByRole(AriaRole.Checkbox)).ToBeDisabledAsync();
        await Expect(migrate.GetByRole(AriaRole.Checkbox)).Not.ToBeCheckedAsync();
        await Expect(Page.GetByTestId("createdb-hint")).ToContainTextAsync("The PostgreSQL role needs CREATEDB");
        await Page.GetByTestId("change-database").GetByText("SQLite (local file)", new() { Exact = true }).ClickAsync();
        await Expect(migrate).ToHaveCountAsync(0);

        if (TestPostgresRoles.AdminConnectionString is null) return;
        var (role, password) = await TestPostgresRoles.CreateWithoutCreateDbAsync();
        try
        {
            // The management database: Test reports the missing privilege with the fix, Save is refused.
            var connection = new NpgsqlConnectionStringBuilder(TestPostgresRoles.AdminConnectionString)
            {
                Username = role, Password = password, Database = TestPostgresDatabases.NewName("browser"), Timeout = 5,
            };
            await Page.GetByTestId("change-database").GetByText("PostgreSQL + pgvector", new() { Exact = true }).ClickAsync();
            await ConnectionString.FillAsync(connection.ConnectionString);
            await TestButton.ClickAsync();
            await Expect(Page.GetByTestId("database-privilege")).ToContainTextAsync($"ALTER ROLE \"{role}\" CREATEDB;", new() { Timeout = 30_000 });
            await Expect(Page.GetByTestId("database-test-result")).ToHaveClassAsync(new Regex("ci-callout-error"));
            await Page.GetByRole(AriaRole.Button, new() { Name = "Save selection" }).ClickAsync();
            await ConfirmDialogAsync("Save selection");
            await Expect(Page.GetByTestId("database-save-refused")).ToContainTextAsync("The management database was not changed.", new() { Timeout = 30_000 });
            Assert.False(File.Exists(Path.Combine(Server.DataDirectory, "database.json")));

            // Database connections: the profile is not saved; the checks show the fix.
            await GotoAsync("/admin/database-connections");
            var admin = TestPostgresRoles.Admin;
            await Page.GetByLabel("Host name or IP address").FillAsync(admin.Host!);
            await Page.GetByLabel("Port", new() { Exact = true }).FillAsync(admin.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await Page.GetByLabel("Provisioning user").FillAsync(role);
            await Page.GetByLabel("Password", new() { Exact = true }).FillAsync(password);
            await Page.GetByLabel("Connection timeout").FillAsync("5");
            await Page.GetByLabel("TLS mode").SelectOptionAsync("prefer");
            await Page.GetByRole(AriaRole.Button, new() { Name = "Save changes" }).ClickAsync();
            var checks = Page.GetByTestId("connector-checks");
            await Expect(checks.Locator("[data-check=create-database]")).ToContainTextAsync($"ALTER ROLE \"{role}\" CREATEDB;", new() { Timeout = 30_000 });
            await Expect(Page.GetByTestId("createdb-required")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("postgres-connector").GetByText("Not configured")).ToBeVisibleAsync();
            Assert.Equal(0, await Server.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().DatabaseConnectors.CountAsync()));
            Assert.DoesNotContain(password, await Page.ContentAsync(), StringComparison.Ordinal);
            await AssertHealthyAsync();
        }
        finally
        {
            await TestPostgresRoles.DropAsync(role);
        }
    }

    [Fact]
    public async Task Screenshots_in_light_and_dark_mode()
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        Assert.SkipWhen(string.IsNullOrEmpty(directory), "Set CONTEXTINDEX_E2E_SCREENSHOTS to a folder to capture screenshots.");
        Directory.CreateDirectory(directory!);
        await Page.SetViewportSizeAsync(1440, 1000);
        async Task CaptureAsync(string name)
        {
            foreach (var theme in new[] { "light", "dark" })
            {
                await GotoAsync("/admin/database");
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                await Page.GetByTestId("change-database").GetByText("PostgreSQL + pgvector", new() { Exact = true }).ClickAsync();
                await Page.WaitForTimeoutAsync(400);
                await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, $"database-{name}-{theme}.png"), FullPage = true });
            }
        }

        await CaptureAsync("no-saved-connection");
        await Server.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().CreateAsync(AppServer.AdminScope, ConnectorTypes.PostgreSql,
            new DatabaseConnectorRequest { Host = "db.example.internal", Port = 5432, Username = "ci_owner", Password = "x", ConnectTimeoutSeconds = 2 },
            CancellationToken.None));
        try
        {
            await CaptureAsync("saved-connection");
        }
        finally
        {
            await Server.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().DeleteAsync(AppServer.AdminScope, ConnectorTypes.PostgreSql,
                CancellationToken.None));
        }
    }
}

/// <summary>A server whose database provider is fixed by configuration.</summary>
public sealed class LockedDatabaseServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new() { Settings = new Dictionary<string, string?> { ["ContextIndex:Database:Provider"] = "Sqlite" } };
}

public sealed class LockedDatabaseTests(LockedDatabaseServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<LockedDatabaseServerFixture>(fixture, playwright), IClassFixture<LockedDatabaseServerFixture>
{
    [Fact]
    public async Task Database_set_by_configuration_cannot_be_changed_in_the_ui()
    {
        await GotoAsync("/admin/database");
        await Expect(Page.GetByText("The database is set by configuration (appsettings or environment variables) and cannot be changed here.")).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Test connection" })).ToBeDisabledAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Save selection" })).ToHaveCountAsync(0);
        await Expect(Page.GetByLabel("Connection string")).ToBeDisabledAsync();
        await AssertHealthyAsync();
    }
}
