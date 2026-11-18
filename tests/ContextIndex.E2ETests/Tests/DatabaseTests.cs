using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Administration → Database: connection tests, saving a selection, PostgreSQL (optional) and the locked state.</summary>
public sealed class DatabaseTests(ServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    private ILocator ConnectionString => Page.GetByLabel("Connection string");
    private ILocator TestButton => Page.GetByRole(AriaRole.Button, new() { Name = "Test connection" });
    private ILocator ResultAlert => Page.Locator(".mud-alert").Filter(new() { HasNot = Page.GetByText("Switching the database", new() { Exact = false }) });

    [Fact]
    public async Task Sqlite_connection_can_be_tested_and_invalid_strings_are_reported()
    {
        await GotoAsync("/admin/database");
        await Expect(Page.Locator("table").First).ToContainTextAsync("SQLite (local file)");
        await Expect(Page.Locator("table").First).ToContainTextAsync(Server.DataDirectory);

        // Default SQLite file of the data directory.
        await TestButton.ClickAsync();
        await Expect(Page.Locator(".mud-alert-filled-success, .mud-alert-text-success").Filter(new() { HasTextRegex = new Regex("SQLite [0-9.]+ with FTS5\\.") })).ToBeVisibleAsync();

        // Malformed and unusable connection strings.
        await ConnectionString.FillAsync("Data Source=x.db;Bogus Keyword=1");
        await TestButton.ClickAsync();
        await Expect(Page.Locator(".mud-alert").Filter(new() { HasText = "Bogus Keyword" })).ToBeVisibleAsync();
        await ConnectionString.FillAsync($"Data Source={Path.Combine(Server.Root, "missing", "dir", "x.db")};Mode=ReadOnly");
        await TestButton.ClickAsync();
        await Expect(Page.Locator(".mud-alert-text-error").Or(Page.Locator(".mud-alert-filled-error")).Filter(new() { HasText = "SQLite Error" })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Saving_a_selection_warns_that_a_restart_and_reindex_are_needed()
    {
        await GotoAsync("/admin/database");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save selection" }).ClickAsync();
        await Expect(Page.GetByText("Selection saved. Restart ContextIndex, then re-index all projects – existing data is not migrated.").First).ToBeVisibleAsync();
        await Expect(Page.GetByText(new Regex("SQLite \\(local file\\) was selected on .* by Administrator; it takes effect after a restart\\."))).ToBeVisibleAsync();
        Assert.True(File.Exists(Path.Combine(Server.DataDirectory, "database.json")));

        await GotoAsync("/admin/audit");
        await Expect(Page.Locator(".mud-table tbody tr").Filter(new() { HasText = "database.selection-saved" }).First).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Postgresql_connection_can_be_tested_and_selected()
    {
        var connection = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_POSTGRES");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL (with pgvector) connection string to run this test.");
        var builder = new NpgsqlConnectionStringBuilder(connection) { Database = "contextindex_e2e_" + Guid.NewGuid().ToString("N")[..8] };

        await GotoAsync("/admin/database");
        await SelectAsync("Provider", "PostgreSQL + pgvector");

        // Unreachable server.
        await ConnectionString.FillAsync("Host=127.0.0.1;Port=1;Database=x;Username=postgres;Timeout=3");
        await TestButton.ClickAsync();
        await Expect(Page.Locator(".mud-alert-text-error, .mud-alert-filled-error").First).ToBeVisibleAsync(new() { Timeout = 30_000 });

        // Reachable server, database not created yet.
        await ConnectionString.FillAsync(builder.ConnectionString);
        await TestButton.ClickAsync();
        var success = Page.Locator(".mud-alert-text-success, .mud-alert-filled-success").Filter(new() { HasTextRegex = new Regex("PostgreSQL [0-9.]+") });
        await Expect(success).ToContainTextAsync("does not exist yet and will be created", new() { Timeout = 30_000 });

        await Page.GetByRole(AriaRole.Button, new() { Name = "Save selection" }).ClickAsync();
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
            await Expect(Page.Locator("table").First).ToContainTextAsync("PostgreSQL + pgvector");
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
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Save selection" })).ToBeDisabledAsync();
        await Expect(Page.GetByLabel("Connection string")).ToBeDisabledAsync();
        await AssertHealthyAsync();
    }
}
