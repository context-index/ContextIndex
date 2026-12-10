// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Core.Text;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// A PostgreSQL connector that reports what a Windows PostgreSQL 18 from the EDB installer without pgvector reports (the server the
/// guide was written for), without a server. Only connection tests are supported.
/// </summary>
internal sealed class WindowsWithoutPgvectorConnector : IDatabaseServerConnector
{
    public string ConnectorType => ConnectorTypes.PostgreSql;

    public Task<ConnectorTestReport> TestAsync(ConnectorSettings settings, ConnectorTestOptions options, CancellationToken cancellationToken) =>
        Task.FromResult(new ConnectorTestReport
        {
            Checks =
            [
                new ConnectorCheck(ConnectorCheckIds.Connectivity, CheckStatus.Verified, ServiceMessages.Format(ServiceMessages.PgAccepted, $"{settings.Host}:{settings.Port}")),
                new ConnectorCheck(ConnectorCheckIds.Authentication, CheckStatus.Verified, ServiceMessages.Format(ServiceMessages.PgSignedIn, settings.Username)),
                new ConnectorCheck(ConnectorCheckIds.ServerVersion, CheckStatus.Verified, "PostgreSQL 18.1."),
                new ConnectorCheck(ConnectorCheckIds.CreateDatabase, CheckStatus.Verified, ServiceMessages.Format(ServiceMessages.PgSuperuser, settings.Username)),
                new ConnectorCheck(ConnectorCheckIds.PgvectorAvailable, CheckStatus.Failed, ServiceMessages.PgVectorMissing),
                new ConnectorCheck(ConnectorCheckIds.PgvectorInstallable, CheckStatus.Unknown, ServiceMessages.PgVectorNotTested),
            ],
            ServerVersion = "18.1",
            ElapsedMs = 42,
            SetupFacts = new PostgresSetupFacts
            {
                MajorVersion = 18, Version = "18.1", VersionText = "PostgreSQL 18.1 on x86_64-windows, compiled by msvc-19.44.35217, 64-bit",
                Platform = "x86_64-windows", OperatingSystem = ServerOperatingSystems.Windows, Role = settings.Username, Superuser = true,
                PgvectorStatus = PgvectorStatuses.Missing, PgvectorInTemplate1 = false, Host = settings.Host, Port = settings.Port,
            },
        });

    public Task ProvisionDatabaseAsync(ConnectorSettings settings, string databaseName, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<bool> DatabaseExistsAsync(ConnectorSettings settings, string databaseName, CancellationToken cancellationToken) => Task.FromResult(false);
    public Task DropDatabaseAsync(ConnectorSettings settings, string databaseName, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IReadOnlyDictionary<string, long>> GetDatabaseSizesAsync(ConnectorSettings settings, IReadOnlyCollection<string> databaseNames, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, long>>(new Dictionary<string, long>());
    public string RuntimeConnectionString(ConnectorSettings settings, string databaseName) => throw new NotSupportedException();
    public string OwnerConnectionString(ConnectorSettings settings, string databaseName) => throw new NotSupportedException();

    public static void Register(IServiceCollection services)
    {
        services.RemoveAll<IDatabaseServerConnector>();
        services.AddSingleton<IDatabaseServerConnector, WindowsWithoutPgvectorConnector>();
    }
}

public sealed class PgvectorGuideServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new() { ConfigureServices = WindowsWithoutPgvectorConnector.Register };
}

public sealed class PgvectorGuideSetupFixture : ServerFixture
{
    protected override AppServerOptions Options => new() { SeedAdministrator = false, ConfigureServices = WindowsWithoutPgvectorConnector.Register };
}

/// <summary>Shared by the guide tests: screenshots (light and dark) when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> names a folder.</summary>
internal static class PgvectorGuideScreenshots
{
    public static string? Directory => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    public static async Task ShootAsync(IPage page, ILocator element, string name)
    {
        if (Directory is not { } directory) return;
        System.IO.Directory.CreateDirectory(directory);
        foreach (var theme in new[] { "light", "dark" })
        {
            await page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await page.WaitForTimeoutAsync(300);
            await element.ScreenshotAsync(new() { Path = Path.Combine(directory, $"{name}-{theme}.png") });
        }
        await page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
    }
}

/// <summary>
/// Administration → Database connections and Database: the "How to fix" guide for a server without pgvector (Windows first, the
/// major version in the commands, the AI prompt, test again), in English and Arabic.
/// </summary>
public sealed class PgvectorGuideTests(PgvectorGuideServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PgvectorGuideServerFixture>(fixture, playwright), IClassFixture<PgvectorGuideServerFixture>
{
    private ILocator Guide => Page.GetByTestId("pgvector-guide");

    private async Task TestDraftAsync(string testButton)
    {
        await Page.Locator("#pg-host").FillAsync("127.0.0.1");
        await Page.Locator("#pg-username").FillAsync("postgres");
        await Page.Locator("#pg-password").FillAsync("E2e-Guide-Secret-19!");
        await Page.GetByRole(AriaRole.Button, new() { Name = testButton, Exact = true }).ClickAsync();
        await Expect(Guide).ToBeVisibleAsync();
    }

    [Fact]
    public async Task A_windows_server_without_pgvector_gets_the_windows_steps_first_and_an_ai_prompt()
    {
        await GotoAsync("/admin/database-connections");
        await TestDraftAsync("Test connection");
        await Expect(Page.Locator("[data-check=pgvector-available]")).ToContainTextAsync("The pgvector extension is not installed on the server.");
        await Expect(Guide).ToHaveAttributeAsync("data-os", "windows");
        await Guide.Locator("summary").First.ClickAsync();
        var tabs = Guide.GetByRole(AriaRole.Tab);
        await Expect(tabs.First).ToHaveTextAsync("Windows (EDB installer)");
        await Expect(tabs.First).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(Page.GetByTestId("pgvector-windows-commands")).ToContainTextAsync(@"set ""PGROOT=C:\Program Files\PostgreSQL\18""");
        await Expect(Page.GetByTestId("pgvector-windows-commands")).ToContainTextAsync("nmake /F Makefile.win install");
        await Expect(Page.GetByTestId("pgvector-psql")).ToContainTextAsync(@"""C:\Program Files\PostgreSQL\18\bin\psql.exe"" -h 127.0.0.1 -p 5432 -U postgres -d template1");
        await Page.SetViewportSizeAsync(1280, 1000);
        await PgvectorGuideScreenshots.ShootAsync(Page, Page.GetByTestId("connector-checks"), "pgvector-guide-windows");

        // The AI prompt: the facts and the goal, never the password that was entered.
        await tabs.Filter(new() { HasText = "Ask an AI assistant" }).ClickAsync();
        var prompt = Page.GetByTestId("pgvector-ai-prompt");
        await Expect(prompt).ToContainTextAsync("PostgreSQL 18.1 on x86_64-windows");
        await Expect(prompt).ToContainTextAsync("- The role postgres is a superuser: Yes");
        await Expect(prompt).ToContainTextAsync("Goal: install pgvector and enable it in template1 so new databases inherit it.");
        await Expect(prompt).ToContainTextAsync("SELECT extversion FROM pg_extension WHERE extname='vector';");
        Assert.DoesNotContain("E2e-Guide-Secret-19!", await Page.ContentAsync(), StringComparison.Ordinal);
        await PgvectorGuideScreenshots.ShootAsync(Page, Guide, "pgvector-guide-ai");

        // Test again runs the test with the form's values.
        await Page.GetByTestId("pgvector-retest").ClickAsync();
        await Expect(Guide).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_guide_is_shown_in_arabic_with_the_commands_untranslated()
    {
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fadmin%2Fdatabase-connections");
        await WaitForInteractiveAsync();
        try
        {
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
            await TestDraftAsync("اختبار الاتصال");
            await Guide.Locator("summary").First.ClickAsync();
            await Expect(Guide.Locator("summary").First).ToHaveTextAsync("طريقة الإصلاح");
            await Expect(Guide.GetByRole(AriaRole.Tab).First).ToHaveTextAsync("Windows (مثبّت EDB)");
            await Expect(Page.GetByTestId("pgvector-windows-commands")).ToContainTextAsync(@"set ""PGROOT=C:\Program Files\PostgreSQL\18""");
            await Page.SetViewportSizeAsync(1280, 1000);
            await PgvectorGuideScreenshots.ShootAsync(Page, Page.GetByTestId("connector-checks"), "pgvector-guide-windows-ar");
            await AssertHealthyAsync();
        }
        finally
        {
            await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        }
    }

    [Fact]
    public async Task The_database_page_shows_the_guide_when_the_role_cannot_enable_pgvector()
    {
        var configured = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_POSTGRES");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(configured), "Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL superuser connection string.");
        var admin = new NpgsqlConnectionStringBuilder(configured);
        // A fresh role without superuser: pgvector is installed on the test server but not trusted, so the role cannot enable it.
        var (role, password) = await TestPostgresRoles.CreateWithoutCreateDbAsync();
        try
        {
            await using (var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(configured) { Database = "postgres", Pooling = false }.ConnectionString))
            {
                await connection.OpenAsync();
                await using var command = new NpgsqlCommand(
                    "SELECT (SELECT COUNT(*) FROM pg_extension WHERE extname = 'vector') > 0 OR COALESCE((SELECT bool_or(trusted) FROM pg_available_extension_versions WHERE name = 'vector'), false)", connection);
                Assert.SkipWhen((bool)(await command.ExecuteScalarAsync())!, "pgvector is enabled in the postgres database or trusted on this server.");
            }
            await GotoAsync("/admin/database");
            await Page.GetByTestId("change-database").GetByText("PostgreSQL + pgvector", new() { Exact = true }).ClickAsync();
            await Page.GetByLabel("Connection string", new() { Exact = true })
                .FillAsync($"Host={admin.Host};Port={admin.Port};Username={role};Password={password};Database=ci_e2e_absent_mgmt");
            await Page.GetByRole(AriaRole.Button, new() { Name = "Test connection" }).ClickAsync();
            await Expect(Guide).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await Expect(Guide).ToHaveAttributeAsync("data-issue", PgvectorIssues.NotInstallable);
            await Guide.Locator("summary").First.ClickAsync();
            await Expect(Page.GetByTestId("pgvector-enable-step")).ToHaveTextAsync("Enable pgvector for new project databases");
            await Expect(Guide).ToContainTextAsync($"The role {role} is not a superuser");
            await Expect(Page.GetByTestId("pgvector-psql")).ToContainTextAsync($"-h {admin.Host} -p {admin.Port} -U postgres -d template1");
            await Expect(Page.GetByTestId("pgvector-methods")).ToHaveCountAsync(0);
            Assert.DoesNotContain(password, await Page.ContentAsync(), StringComparison.Ordinal);
            await AssertHealthyAsync();
        }
        finally
        {
            await TestPostgresRoles.DropAsync(role);
        }
    }
}

/// <summary>First-run setup, database step: the guide works on the statically rendered page (accordion, script copy, test again).</summary>
public sealed class PgvectorGuideSetupTests(PgvectorGuideSetupFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PgvectorGuideSetupFixture>(fixture, playwright), IClassFixture<PgvectorGuideSetupFixture>
{
    protected override (string User, string Password)? DefaultUser => null;

    private async Task FillAndTestAsync()
    {
        await Page.GetByLabel("Host name or IP address").FillAsync("127.0.0.1");
        await Page.GetByLabel("Provisioning user").FillAsync("postgres");
        await Page.GetByLabel("Password", new() { Exact = true }).FillAsync("E2e-Setup-Secret-23!");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Test connection" }).ClickAsync();
    }

    [Fact]
    public async Task The_setup_database_step_shows_the_guide_without_a_circuit()
    {
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await Page.GotoAsync("/account/setup");
        await AcceptSetupTokenAsync(Server.IssueSetupToken());
        await Page.GotoAsync("/account/setup?database=postgresql");
        await FillAndTestAsync();
        var guide = Page.GetByTestId("pgvector-guide");
        await Expect(guide).ToBeVisibleAsync();
        await guide.Locator("summary").First.ClickAsync();
        var methods = Page.GetByTestId("pgvector-methods").Locator(":scope > details");
        await Expect(methods.First).ToHaveAttributeAsync("data-method", "windows");
        await Expect(methods.First).ToHaveAttributeAsync("open", "");
        await Expect(Page.GetByTestId("pgvector-windows-commands")).ToBeVisibleAsync();
        await PgvectorGuideScreenshots.ShootAsync(Page, guide, "pgvector-guide-setup");

        // Exclusive accordion: opening another method closes Windows.
        await methods.Nth(4).Locator("summary").ClickAsync();
        await Expect(methods.Nth(4)).ToHaveAttributeAsync("open", "");
        await Expect(methods.First).Not.ToHaveAttributeAsync("open", new Regex(".*"));

        // The copy buttons work without Blazor (js/ci.js).
        await methods.First.Locator("summary").ClickAsync();
        await Expect(methods.First).ToHaveAttributeAsync("open", "");
        var copied = await CopyAndReadClipboardAsync(Page.GetByTestId("pgvector-windows-commands").Locator("[data-ci-copy-from]"),
            text => text.Contains("nmake /F Makefile.win install", StringComparison.Ordinal), "the Windows commands");
        Assert.StartsWith(@"set ""PGROOT=C:\Program Files\PostgreSQL\18""", copied, StringComparison.Ordinal);
        Assert.DoesNotContain("E2e-Setup-Secret-23!", await Page.ContentAsync(), StringComparison.Ordinal);

        // Test again submits the setup form (the password entered before is kept on the server; typing it again replaces it).
        await Page.GetByLabel("Password", new() { Exact = true }).FillAsync("E2e-Setup-Secret-23!");
        await Page.GetByTestId("pgvector-retest").ClickAsync();
        await Expect(Page.GetByTestId("pgvector-guide")).ToBeVisibleAsync();
        await Expect(Page.GetByLabel("Provisioning user")).ToHaveValueAsync("postgres");
        await AssertHealthyAsync();
    }
}
