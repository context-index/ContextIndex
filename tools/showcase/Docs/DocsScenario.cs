// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// <c>--scenario docs</c>: the screenshots of the documentation site (docs-site/), taken from the real application in light and dark (the dark
/// theme is the Dark Mode plugin's, <see cref="DocsDarkModePlugin"/>),
/// in the nine UI languages (<see cref="DocsVariant.Languages"/>; <c>--langs</c> limits a run to some of them). Three isolated hosts run one after the other, each with a fresh SQLite data directory in the work folder:
/// <list type="number">
/// <item>First-run setup (no user yet): the database step with SQLite and, with <c>--postgres-admin</c>, PostgreSQL attempts that fail
/// the CREATEDB and the pgvector checks (temporary roles, see <see cref="PostgresFixtures"/>); every step of the page, one at a time, with its refused states.</item>
/// <item>First-run setup in Central mode with the database set by configuration: the read-only database step (after the setup token).</item>
/// <item>First-run setup in a container: the localhost hint and the open Docker notes of the PostgreSQL form.</item>
/// <item>The working installation: the public example projects (<see cref="RealRepositories"/>) indexed with the real embedding
/// model, real local chat models (downloaded once into the cache) loaded on this machine's GPUs, real chats, and the Local AI models
/// page in its states: loading, answering with a queue, idle with the energy-saving countdown, the per-model editor, the events.</item>
/// </list>
/// </summary>
public sealed partial class DocsScenario(ShowcaseOptions options, Action<string> log)
{
    public const string AdminUserName = "admin";
    public const string AdminDisplayName = "Administrator";

    /// <summary>Default chat models: small catalog models (IBM Granite 4.0 Micro 3B, 2.1 GB, as the default: owner decision 2026-12-16, it answers in
    /// every UI language; Qwen2.5 0.5B, 0.5 GB, pinned to an iGPU).</summary>
    public static readonly string[] DefaultChatModels = ["granite-4.0-micro-q4km", "qwen2.5-0.5b-instruct-q4km"];

    private static readonly string[] Questions =
    [
        "Explain in detail how Gin matches a request path to a route with path parameters and wildcards. Cite the files.",
        "Describe step by step how the OpenIddict server validates a token request with an authorization code. Cite the files.",
        "How does MudBlazor's MudDataGrid sort and filter its rows? Name the classes involved and cite the files.",
    ];

    private DocsShots shots = default!;
    private string reposRoot = default!;

    private bool Runs(string step) => options.DocsSteps is null || options.DocsSteps.Contains(step);

    public async Task RunAsync()
    {
        reposRoot = Path.Combine(options.WorkDirectory, "repos");
        // The checkout too: a stack trace or a source link would show where it lies. The machine name in every step (the admin step refuses
        // it already).
        // The user name alone only where it can identify the person (UserNameGuard): on a machine whose user is called "worker" the word is
        // ordinary page text ("Cloudflare Worker").
        var forbidden = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), options.WorkDirectory, Path.GetFullPath(options.RepositoryRoot),
            Environment.MachineName,
        };
        forbidden.AddRange(UserNameGuard.ForbiddenTexts(Environment.UserName));
        var captures = Path.Combine(options.WorkDirectory, "docs-captures");
        if (options.Languages is { } languages) DocsVariant.Limit(languages);
        if (options.Themes is { } themes) DocsVariant.LimitThemes(themes);
        // Every screenshot in the light and the dark theme (owner decision 2026-12-04): every host of the run offers the Dark Mode plugin's
        // stand-in to the dark variants' browsers; the light variants see ContextIndex without a dark theme, as before. --themes light: no
        // stand-in outside the Dark Mode page, exactly the light run of before.
        DocsDarkModePlugin.DarkVariants = DocsVariant.AnyDark;
        DemoHost.ConfigureEvery = DocsVariant.AnyDark ? DocsDarkModePlugin.Register : null;
        log($"Themes: {string.Join(", ", DocsVariant.All.Select(v => v.Theme).Distinct())}");
        // The generating machine's own disk, CPU and memory raise no alerts in the documented installation (QuietResourceAlerts).
        DemoHost.AfterStart = QuietResourceAlerts.For(log);
        log($"Languages: {string.Join(", ", DocsVariant.All.Select(v => v.Language).Distinct())}");
        if (options.ComposeOnly || options.CheckMarkers)
        {
            await new DocsComposer(options, captures, log).RunAsync();
            return;
        }
        // Every step's captures show the data directories and the clones as ShownPaths' neutral paths; the forbidden texts catch the rest.
        shots = new DocsShots(captures, log, new ShownPaths(options.WorkDirectory, options.RepositoryRoot, options.CacheDirectory), forbidden)
        {
            Only = options.Only?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        };

        log("Installing Chromium for Playwright (no-op when present)");
        if (Microsoft.Playwright.Program.Main(["install", "chromium"]) != 0) throw new InvalidOperationException("playwright install chromium failed");
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(Capture.LaunchOptions());
        await Capture.ReportRendererAsync(browser, log);

        try
        {
            if (Runs("setup")) await SetupAsync(browser);
            if (Runs("setup")) await CentralSetupAsync(browser);
            if (Runs("setup")) await ContainerSetupAsync(browser);
            if (Runs("models")) await InstallationAsync(browser);
            // admin works on a copy of the models step's data as that step left it; workspace changes that data in place.
            if (Runs(DocsPartC.Step)) await new DocsPartC(options, log, shots).RunAsync(browser);
            if (Runs("workspace")) await WorkspaceAsync(browser);
            if (Runs("troubleshooting")) await TroubleshootingAsync(browser);
        }
        finally
        {
            shots.Save();
        }
        // A marked region that is not on its picture, or a table cut off at the side: the capture was refused and kept its old version.
        if (shots.Problems.Count > 0)
            throw new InvalidOperationException($"{shots.Problems.Count} capture(s) refused:\n  " + string.Join("\n  ", shots.Problems));
        await new DocsComposer(options, captures, log).RunAsync();
    }

    // ------------------------------------------------------------------ 1. first-run setup (local mode)

    private async Task SetupAsync(IBrowser browser)
    {
        log("First-run setup (local mode, SQLite)");
        // The chosen models' downloads go to a closed port: a capture never downloads gigabytes.
        await using var host = await StartAsync("data-setup", new Dictionary<string, string>
        {
            ["ContextIndex:Models:DownloadBaseUrl"] = "http://127.0.0.1:9", ["ContextIndex:Chat:DownloadBaseUrl"] = "http://127.0.0.1:9",
        });
        await using var postgres = options.PostgresAdmin is { } admin
            ? await PostgresFixtures.CreateAsync(admin, ShownPaths.RunSuffix(options.WorkDirectory), log)
            : null;
        foreach (var (actual, shown) in postgres?.Names ?? []) shots.Paths.ShowAs(actual, shown);
        // Every first-run setup needs the one-time token of the console banner, also on this machine: its step comes first.
        var tokens = host.Services.GetRequiredService<ISetupTokenStore>();
        var token = ((tokens as ContextIndex.Infrastructure.Setup.SetupTokenFile)?.ReusableFromThisProcess() ?? tokens.Issue()).Value;
        foreach (var variant in DocsVariant.All)
        {
            await using var context = await NewContextAsync(browser, host, variant, storageState: null);
            var page = await context.NewPageAsync();
            // 1. The setup token: the whole page in a desktop window (the setup card centred, down to the footer line), then the step with
            // "More help" open (the places of the token and "Request a new token"), then a wrong token.
            await GotoStaticAsync(page, "/account/setup");
            await shots.PageAsync(page, variant, "setup/page", "/account/setup", new Regions
            {
                { "steps", "[data-testid=setup-steps]" },
                { "token", ".ci-field:has(#setupToken)" },
                { "continue", "[data-testid=setup-token-continue]" },
            });
            await page.Locator("[data-testid=setup-token-help-summary]").ClickAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "setup/token", "[data-testid=setup-token]", new Regions
            {
                { "validity", "[data-testid=setup-token-valid-until]" },
                { "field", ".ci-field:has(#setupToken)" },
                { "help", "[data-testid=setup-token-places]" },
                { "request", "[data-testid=setup-token-request]" },
            }, pad: CardPad);
            await page.Locator("#setupToken").FillAsync("AAAAA-BBBBB-CCCCC-DDDDD");
            await SubmitStepAsync(page, "[data-testid=setup-token-continue]", "[data-testid=validation-summary]");
            await shots.DetailAsync(page, variant, "setup/token-error", "[data-testid=setup-token]", new Regions
            {
                { "summary", "[data-testid=validation-summary]" },
                { "field", ".ci-field:has(#setupToken)" },
            }, pad: CardPad);

            // 2. The database step with SQLite (after the right token).
            await AcceptTokenAsync(page, token);
            await shots.DetailAsync(page, variant, "setup/database-sqlite", "[data-testid=setup-database]", new Regions
            {
                { "current", "[data-testid=setup-database-current]" },
                { "continue", "[data-testid=setup-database-continue]" },
                { "use-postgres", "[data-testid=setup-use-postgres]" },
            }, pad: CardPad);

            // 3. The usage statistics step.
            await GotoStaticAsync(page, "/account/setup?step=usage");
            await shots.DetailAsync(page, variant, "setup/usage", "[data-testid=setup-usage]", new Regions
            {
                { "choice", "union:[data-testid=setup-usage-statistics] label.ci-check" },
                { "help", "[data-testid=setup-usage-help-summary]" },
                { "continue", "[data-testid=setup-usage-continue]" },
            }, pad: CardPad);
            // The preview link (under "More help") opens the real next usage statistics report (only while the setup is required).
            await GotoStaticAsync(page, "/account/setup/usage-statistics");
            await page.Locator("[data-testid=setup-usage-preview-json]").WaitForAsync();
            await shots.PageAsync(page, variant, "setup/usage-statistics-preview", "/account/setup/usage-statistics", new Regions
            {
                { "report", "[data-testid=setup-usage-preview-json]" },
                { "back", "[data-testid=setup-usage-preview] a[href='/account/setup']" },
            });

            // 4. The models step (the recommendation is this machine's), then on to the administrator.
            await GotoStaticAsync(page, "/account/setup?step=models");
            await shots.DetailAsync(page, variant, "setup/models", "[data-testid=setup-models]", new Regions
            {
                { "hardware", "[data-testid=setup-models-hardware]" },
                { "embedding", "#embeddingModel" },
                { "chat", "#chatModel" },
                { "accept", "[data-testid=setup-models-accept]" },
                { "continue", "[data-testid=setup-models-continue]" },
            }, pad: CardPad);
            await ChooseModelsAsync(page);

            // 5. The administrator step, then a refused form (the passwords differ; nothing is created).
            await GotoStaticAsync(page, "/account/setup?step=administrator");
            await shots.DetailAsync(page, variant, "setup/administrator", "[data-testid=setup-administrator]", new Regions
            {
                { "user-name", ".ci-field:has(#userName)" },
                { "display-name", ".ci-field:has(#displayName)" },
                { "password", ".ci-field:has(#password)" },
                { "confirm", ".ci-field:has(#confirmPassword)" },
                { "create", "[data-testid=setup-administrator-create]" },
            }, pad: CardPad);
            await page.Locator("#password").FillAsync(DemoHost.AdminPassword);
            await page.Locator("#confirmPassword").FillAsync(DemoHost.AdminPassword + "-other");
            await SubmitStepAsync(page, "[data-testid=setup-administrator-create]", "[data-testid=validation-summary]");
            await shots.DetailAsync(page, variant, "setup/administrator-error", "[data-testid=setup-administrator]", new Regions
            {
                { "summary", "[data-testid=validation-summary]" },
                { "confirm", ".ci-field:has(#confirmPassword)" },
            }, pad: CardPad, focus: true);

            // The PostgreSQL form of the database step, with the closed notes on the host.
            await GotoStaticAsync(page, "/account/setup?database=postgresql");
            await shots.DetailAsync(page, variant, "setup/postgres-form", "[data-testid=setup-postgres]", new Regions
            {
                { "host", ".ci-field:has(#pgHost)" },
                { "port", ".ci-field:has(#pgPort)" },
                { "user", ".ci-field:has(#pgUser)" },
                { "password", ".ci-field:has(#pgPassword)" },
                { "database", ".ci-field:has(#pgDatabase)" },
                { "tls", ".ci-field:has(#pgSsl)" },
                { "notes", "[data-testid=setup-host-notes]" },
                { "test", "[data-testid=setup-postgres-test]" },
                { "use", "[data-testid=setup-postgres-use]" },
                { "back", "[data-testid=setup-postgres-back]" },
            }, pad: CardPad);

            // Validation: a database name with a space is refused before anything is tested (the summary at the top, the field's message).
            await FillPostgresAsync(page, "127.0.0.1", 5432, "postgres", "contextindex docs", token);
            await SubmitAsync(page, "test");
            await shots.DetailAsync(page, variant, "setup/postgres-invalid-name", "[data-testid=setup-postgres]", new Regions
            {
                { "summary", "[data-testid=validation-summary]" },
                { "field", ".ci-field:has(#pgDatabase)" },
            }, pad: CardPad, focus: true);

            // A host that does not exist: the reason below the buttons and in the summary, the values kept.
            await FillPostgresAsync(page, "db.example.invalid", 5432, "contextindex", "contextindex", token);
            await SubmitAsync(page, "test");
            await page.Locator("[data-testid=setup-test-result]").WaitForAsync(new LocatorWaitForOptions { Timeout = 60_000 });
            await shots.DetailAsync(page, variant, "setup/postgres-test-failed", "[data-testid=setup-postgres]", new Regions
            {
                { "summary", "[data-testid=validation-summary]" },
                { "values", "union:.ci-field:has(#pgHost), .ci-field:has(#pgPort), .ci-field:has(#pgUser)" },
                { "result", "[data-testid=setup-test-result]" },
            }, pad: CardPad);

            if (postgres is null) continue;
            // CREATEDB missing: the test lists the checks (open: the server answered); "Test and use PostgreSQL" is refused.
            await FillPostgresAsync(page, postgres.Host, postgres.Port, postgres.NoCreateDbRole, "contextindex", token);
            await SubmitAsync(page, "test");
            await page.Locator("[data-testid=connector-checks]").WaitForAsync();
            await shots.DetailAsync(page, variant, "setup/checks-no-createdb", "[data-testid=connector-checks]", pad: CardPad);
            await FillPostgresAsync(page, postgres.Host, postgres.Port, postgres.NoCreateDbRole, "contextindex", token);
            await SubmitAsync(page, "postgresql");
            await page.Locator("[data-testid=setup-postgres-refused]").WaitForAsync();
            await shots.DetailAsync(page, variant, "setup/postgres-refused", "[data-testid=setup-postgres]", new Regions
            {
                { "password-again", ".ci-field:has(#pgPassword)" },
                { "refused", "[data-testid=setup-postgres-refused]" },
                { "createdb", "[data-check=create-database]" },
            }, pad: CardPad, focus: true);

            // pgvector missing (hidden from this role only): the troubleshooting page.
            await FillPostgresAsync(page, postgres.Host, postgres.Port, postgres.NoPgvectorRole, "contextindex", token);
            await SubmitAsync(page, "test");
            await page.Locator("[data-testid=connector-checks]").WaitForAsync();
            await shots.DetailAsync(page, variant, "setup/checks-no-pgvector", "[data-testid=connector-checks]", new Regions
            {
                { "available", "[data-check=pgvector-available]" },
                { "installable", "[data-check=pgvector-installable]" },
            }, pad: CardPad);
        }
        await AfterSetupAsync(browser, host, token);
    }

    /// <summary>
    /// Steps 2 and 3 of the first-run setup, after the administrator was created with the form: the recovery codes (every visit shows a
    /// new set, so all four variants are captured before the last one confirms) and the e-mail step, filled in for a local development
    /// mail server (MailDev's SMTP port; nothing is sent).
    /// </summary>
    private async Task AfterSetupAsync(IBrowser browser, DemoHost host, string token)
    {
        var contexts = new List<IBrowserContext>();
        try
        {
            var pages = new Dictionary<DocsVariant, IPage>();
            foreach (var variant in DocsVariant.All)
            {
                var context = await NewContextAsync(browser, host, variant, storageState: null);
                contexts.Add(context);
                var page = await context.NewPageAsync();
                if (pages.Count == 0)
                {
                    // The steps of the setup page: the token, the models as recommended, then the administrator (SQLite and the usage choice as they are).
                    await GotoStaticAsync(page, "/account/setup");
                    await AcceptTokenAsync(page, token);
                    await GotoStaticAsync(page, "/account/setup?step=models");
                    await ChooseModelsAsync(page);
                    await page.Locator("#password").FillAsync(DemoHost.AdminPassword);
                    await page.Locator("#confirmPassword").FillAsync(DemoHost.AdminPassword);
                    await page.Locator("[data-testid=setup-administrator-create]").ClickAsync();
                    await page.WaitForURLAsync(url => url.Contains("/account/recovery-codes", StringComparison.Ordinal));
                }
                else
                {
                    await page.GotoAsync("/account/login");
                    await page.Locator("#userName").FillAsync(AdminUserName);
                    await page.Locator("#password").FillAsync(DemoHost.AdminPassword);
                    await page.Locator("form[action='/account/login'] button[type=submit]").ClickAsync();
                    await page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
                }
                pages[variant] = page;
            }
            foreach (var (variant, page) in pages)
            {
                await GotoStaticAsync(page, "/account/recovery-codes?setup=1");
                await shots.PageAsync(page, variant, "setup/recovery-codes", "/account/recovery-codes?setup=1", RecoveryCodeRegions,
                    ["codes", "actions", "confirm", "continue"]);
            }
            // The last set shown is the valid one: confirm it, then the e-mail step opens for every variant.
            var last = pages[DocsVariant.All[^1]];
            await last.Locator("[data-testid=recovery-codes-saved-check]").CheckAsync();
            await last.Locator("[data-testid=recovery-codes-continue]").ClickAsync();
            await last.WaitForURLAsync(url => url.Contains("/account/setup/email", StringComparison.Ordinal));
            foreach (var (variant, page) in pages)
            {
                await GotoStaticAsync(page, "/account/setup/email");
                await page.Locator("#smtpHost").FillAsync("localhost");
                await page.Locator("#smtpPort").FillAsync("1025");
                await page.Locator("#smtpSecurity").SelectOptionAsync(ContextIndex.Modules.Notifications.SmtpSecurityModes.None);
                await page.Locator("#smtpFrom").FillAsync("contextindex@example.test");
                await page.Locator("#smtpFromName").FillAsync("ContextIndex");
                await page.Locator("#testTo").FillAsync("admin@example.test");
                await SettleAsync(page);
                await shots.PageAsync(page, variant, "setup/email", "/account/setup/email", new Regions
                {
                    { "server", "union:.ci-field:has(#smtpHost), .ci-field:has(#smtpPort), .ci-field:has(#smtpSecurity)" },
                    { "credentials", "union:.ci-field:has(#smtpUser), .ci-field:has(#smtpPassword)" },
                    { "sender", "union:.ci-field:has(#smtpFrom), .ci-field:has(#smtpFromName)" },
                    { "test-to", ".ci-field:has(#testTo)" },
                    { "test", "[data-testid=setup-email-test]" },
                    { "skip", "[data-testid=setup-email-skip]" },
                });
            }
        }
        finally
        {
            foreach (var context in contexts) await context.DisposeAsync();
        }
    }

    /// <summary>The recovery codes page (first-run setup and the first sign-in of a new account).</summary>
    public static readonly Regions RecoveryCodeRegions = new()
    {
        { "explanation", "[data-testid=recovery-codes-explanation]" },
        { "codes", "[data-testid=recovery-codes]" },
        { "actions", ".ci-recovery-actions" },
        { "confirm", "label.ci-check:has([data-testid=recovery-codes-saved-check])" },
        { "continue", "[data-testid=recovery-codes-continue]" },
    };

    private static async Task FillPostgresAsync(IPage page, string host, int port, string user, string database, string token)
    {
        // The token was accepted in the token step: this browser keeps the proof, the PostgreSQL form has no token field.
        await page.Locator("#pgHost").FillAsync(host);
        await page.Locator("#pgPort").FillAsync(port.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await page.Locator("#pgUser").FillAsync(user);
        // Any value: the local test server uses trust authentication; the field is masked in the screenshots anyway.
        await page.Locator("#pgPassword").FillAsync("example-password");
        await page.Locator("#pgDatabase").FillAsync(database);
        await page.Locator("#pgSsl").SelectOptionAsync("prefer");
    }

    private static async Task SubmitAsync(IPage page, string intent)
    {
        // The form's own button: the pgvector guide below a failed check has a second "test" button (Test again). The form posts with
        // enhanced form handling (no page load): wait for the network, then for the patched page.
        await page.Locator($"button[name=intent][value={intent}]:not([data-testid=pgvector-retest])").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await SettleAsync(page);
    }

    /// <summary>Submits a step's form (enhanced form handling, no page load) and waits until <paramref name="arrived"/> is on the patched page.</summary>
    private static async Task SubmitStepAsync(IPage page, string button, string arrived)
    {
        await page.Locator(button).ClickAsync();
        await page.Locator(arrived).First.WaitForAsync(new LocatorWaitForOptions { Timeout = 60_000 });
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await SettleAsync(page);
    }

    /// <summary>The models step: the recommended models, their licenses accepted; the administrator step opens.</summary>
    private static async Task ChooseModelsAsync(IPage page)
    {
        await page.Locator("[data-testid=setup-models-accept]").CheckAsync();
        await SubmitStepAsync(page, "[data-testid=setup-models-continue]", "[data-testid=setup-administrator]");
    }

    /// <summary>The token step with the right token: this browser keeps the proof and the database step opens.</summary>
    private static async Task AcceptTokenAsync(IPage page, string token)
    {
        if (await page.Locator("#setupToken").CountAsync() == 0) await GotoStaticAsync(page, "/account/setup?step=token");
        await page.Locator("#setupToken").FillAsync(token);
        await SubmitStepAsync(page, "[data-testid=setup-token-continue]", "[data-testid=setup-database]");
    }

    // ------------------------------------------------------------------ 2. first-run setup (central mode, database by configuration)

    private async Task CentralSetupAsync(IBrowser browser)
    {
        log("First-run setup (central mode, database set by configuration)");
        await using var host = await StartAsync("data-central", new Dictionary<string, string>
        {
            ["ContextIndex:DeploymentMode"] = "Central",
            ["ContextIndex:AllowInsecureHttp"] = "true",
            ["ContextIndex:Database:Provider"] = "Sqlite",
        });
        var tokens = host.Services.GetRequiredService<ISetupTokenStore>();
        var token = ((tokens as ContextIndex.Infrastructure.Setup.SetupTokenFile)?.ReusableFromThisProcess() ?? tokens.Issue()).Value;
        foreach (var variant in DocsVariant.All)
        {
            await using var context = await NewContextAsync(browser, host, variant, storageState: null);
            var page = await context.NewPageAsync();
            await GotoStaticAsync(page, "/account/setup");
            await AcceptTokenAsync(page, token);
            await shots.DetailAsync(page, variant, "setup/central-database", "[data-testid=setup-database]", new Regions
            {
                { "configured", "[data-testid=setup-database-configured]" },
                { "continue", "[data-testid=setup-database-continue]" },
            }, pad: CardPad);
        }
    }

    // ------------------------------------------------------------------ 2b. first-run setup in a container (localhost is the container)

    /// <summary>
    /// ContextIndex in a container (<c>DOTNET_RUNNING_IN_CONTAINER=true</c>, as the official image sets it): the PostgreSQL form warns while
    /// localhost is typed as the host and opens the two Docker notes on the host. Nothing is tested.
    /// </summary>
    private async Task ContainerSetupAsync(IBrowser browser)
    {
        log("First-run setup (in a container, localhost as the PostgreSQL host)");
        await using var host = await StartAsync("data-container", new Dictionary<string, string>
        {
            ["DOTNET_RUNNING_IN_CONTAINER"] = "true",
        });
        var tokens = host.Services.GetRequiredService<ISetupTokenStore>();
        var token = ((tokens as ContextIndex.Infrastructure.Setup.SetupTokenFile)?.ReusableFromThisProcess() ?? tokens.Issue()).Value;
        foreach (var variant in DocsVariant.All)
        {
            await using var context = await NewContextAsync(browser, host, variant, storageState: null);
            var page = await context.NewPageAsync();
            await GotoStaticAsync(page, "/account/setup");
            await AcceptTokenAsync(page, token);
            await GotoStaticAsync(page, "/account/setup?database=postgresql");
            await page.Locator("#pgHost").FillAsync("localhost");
            await page.Locator("[data-testid=setup-docker-hint]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "setup/postgres-docker-hint", "[data-testid=setup-postgres]", new Regions
            {
                { "hint", "#setup-docker-hint" },
                { "notes", "[data-testid=setup-host-notes]" },
            }, pad: CardPad);
        }
    }

    // ------------------------------------------------------------------ 3. the working installation

    private async Task InstallationAsync(IBrowser browser)
    {
        var chatModels = options.ChatModels ?? DefaultChatModels;
        var modelsDirectory = Path.Combine(options.CacheDirectory, "chat-models");
        Directory.CreateDirectory(modelsDirectory);

        log("Example projects (public repositories at pinned commits)");
        RealRepositories.EnsureCloned(reposRoot, log);

        log("Working installation");
        // --reuse-data: keep the indexed projects of the previous run (template and capture work); otherwise everything is fresh.
        var reuse = options.ReuseData && Directory.Exists(Path.Combine(options.WorkDirectory, "data"));
        var settings = new Dictionary<string, string>
        {
            // The downloaded GGUF files stay in the cache between runs (the data directory is always fresh).
            ["ContextIndex:Chat:ModelsDirectory"] = modelsDirectory,
        };
        // The indexing on a host of its own: it stops before the chat models are waited for (GpuLease), so a process that waits holds
        // no running app and its memory.
        await using (var indexing = await StartAsync("data", settings, reuse))
        {
            await indexing.EnsureAdministratorAsync(AdminUserName, AdminDisplayName, null);
            if (!reuse) await new DemoSeeder(indexing, options, log).InstallEmbeddingModelAsync();
            if (!reuse)
                foreach (var repo in RealRepositories.All) await indexing.CreateProjectAsync(RealRepositories.ToProject(repo, reposRoot));
            foreach (var repo in reuse ? Array.Empty<RealRepository>() : RealRepositories.All)
            {
                var stopwatch = Stopwatch.StartNew();
                var run = await indexing.IndexAndWaitAsync(repo.Id, TimeSpan.FromMinutes(60));
                log($"  {repo.Name}: {run.Status}, {run.FilesAdded + run.FilesChanged} files, {run.ChunksEmbedded} chunks embedded in {stopwatch.Elapsed:mm\\:ss}");
                if (run.Status is not (IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors))
                    throw new InvalidOperationException($"Indexing {repo.Id} ended with {run.Status}: {run.Error}");
            }
        }

        // The chat models, one generator process at a time; released after the host (declared before it).
        await using var gpu = new GpuLease(options.CacheDirectory, log, "models");
        await gpu.AcquireAsync();
        // The GPU self-test is remembered next to the models: start without it, so the first load tests the GPU as on a new machine
        // (under the lease: the model cache is shared by the generator processes).
        File.Delete(Path.Combine(modelsDirectory, ".gpu-selftest.json"));
        await using var host = await StartAsync("data", settings, reuse: true);
        var user = await host.EnsureAdministratorAsync(AdminUserName, AdminDisplayName, null);
        var scope = DemoHost.AdminScope with { UserId = user.Id, DisplayName = AdminDisplayName };
        await DownloadChatModelsAsync(host, scope, chatModels);
        await ConfigureChatAsync(host, scope, chatModels);
        await AcknowledgeAlertsAsync(host, scope);

        var state = await SignInAsync(browser, host);
        await CaptureModelsAsync(browser, host, scope, state, chatModels);
    }

    private async Task DownloadChatModelsAsync(DemoHost host, AccessScope scope, IReadOnlyList<string> models)
    {
        var admin = host.Services.GetRequiredService<ChatAdministrationService>();
        var store = host.Services.GetRequiredService<IChatModelStore>();
        foreach (var id in models)
        {
            var catalog = ChatModelCatalog.Find(id) ?? throw new InvalidOperationException($"{id} is not in the chat model catalog.");
            if (store.List().Any(m => m.Id == id && m.Verified))
            {
                log($"  chat model {catalog.DisplayName}: in the cache");
                continue;
            }
            log($"  chat model {catalog.DisplayName}: downloading {catalog.SizeBytes / 1_000_000} MB (license {catalog.License}, accepted for the screenshots)");
            await admin.StartDownloadAsync(scope, new ChatModelDownloadRequest { CatalogId = id, LicenseAccepted = true }, CancellationToken.None);
            var deadline = DateTime.UtcNow.AddHours(2);
            while (!store.List().Any(m => m.Id == id))
            {
                var progress = host.Services.GetRequiredService<ChatModelDownloadService>().List().FirstOrDefault(p => p.ModelId == id);
                if (progress is { State: ChatDownloadStates.Failed }) throw new InvalidOperationException($"Download of {id} failed: {progress.Error}");
                if (DateTime.UtcNow > deadline) throw new TimeoutException($"Download of {id} did not finish.");
                await Task.Delay(1000);
            }
        }
    }

    private static async Task ConfigureChatAsync(DemoHost host, AccessScope scope, IReadOnlyList<string> models)
    {
        var admin = host.Services.GetRequiredService<ChatAdministrationService>();
        var settings = (await admin.GetOverviewAsync(scope, CancellationToken.None)).Settings;
        var defaultRef = "local:" + models[0];
        settings = settings with
        {
            Enabled = true,
            DefaultModel = defaultRef,
            ActiveModels = models.Select(m => "local:" + m).ToList(),
            DefaultProjectSearch = true,
            Runtime = settings.Runtime with
            {
                // Two parallel chats for the default model: the card then shows two answers at once and a waiting question.
                Models = new Dictionary<string, ModelRuntimeOverride>(StringComparer.Ordinal) { [defaultRef] = new() { MaxParallelChats = 2 } },
                Schedules =
                [
                    new EnergySchedule
                    {
                        Name = "Nightly", Days = Enum.GetValues<DayOfWeek>(), From = "20:00", To = "06:00", MinIdleMinutes = 5, Enabled = true,
                    },
                ],
            },
        };
        await admin.SaveSettingsAsync(scope, new SaveChatSettingsRequest { Settings = settings }, CancellationToken.None);
    }

    private async Task CaptureModelsAsync(IBrowser browser, DemoHost host, AccessScope scope, string state, IReadOnlyList<string> models)
    {
        var admin = host.Services.GetRequiredService<ChatAdministrationService>();
        var defaultRef = "local:" + models[0];
        var secondRef = models.Count > 1 ? "local:" + models[1] : null;
        var card = $"[data-testid=runtime-model][data-model='{defaultRef}']";
        // --only chat/warmup (with --reuse-data): only the warm-up meter, after one load that tells the layer count.
        var only = options.Only?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (only is not null && only.Any(o => "chat/warmup".StartsWith(o, StringComparison.Ordinal)) && !only.Any(o => o.StartsWith("ai-models", StringComparison.Ordinal)))
        {
            await admin.LoadAsync(scope, defaultRef, CancellationToken.None);
            await CaptureWarmupAsync(browser, host, scope, state, defaultRef);
            return;
        }

        var pages = new Dictionary<DocsVariant, IPage>();
        var contexts = new List<IBrowserContext>();
        try
        {
            foreach (var variant in DocsVariant.All)
            {
                var context = await NewContextAsync(browser, host, variant, state);
                contexts.Add(context);
                var page = await context.NewPageAsync();
                await GotoAsync(page, "/admin/ai-models?tab=loaded");
                await page.Locator("[data-testid=ai-status]").WaitForAsync();
                pages[variant] = page;
            }

            // Loading: the card shows the progress bar and the phase while the default model loads (first load: GPU self-test).
            log("  loading the default model");
            var load = Task.Run(() => admin.LoadAsync(scope, defaultRef, CancellationToken.None));
            var first = pages[DocsVariant.All[0]];
            try
            {
                await first.Locator($"{card} [data-testid=runtime-load-progress]").WaitForAsync(new() { Timeout = 60_000 });
                await first.WaitForTimeoutAsync(700);
                await ForAllAsync(pages, (page, variant) => shots.DetailAsync(page, variant, "ai-models/card-loading", card, new Regions
                {
                    { "progress", "[data-testid=runtime-load-progress-bar]" },
                    { "phase", "[data-testid=runtime-load-progress-phase]" },
                }));
            }
            catch (TimeoutException)
            {
                log("    the load finished before the progress bar could be captured");
            }
            await load;

            // A second model, pinned to the integrated GPU when there is one (else to the CPU): the Pinned badge and a second card.
            if (secondRef is not null)
            {
                var overview = await admin.GetOverviewAsync(scope, CancellationToken.None);
                var igpu = overview.Acceleration?.Devices.FirstOrDefault(d => d.Kind == GpuDeviceKind.Integrated && d.Supported);
                var device = igpu is null ? ModelDevicePins.Cpu : ModelDevicePins.Gpu(igpu);
                log($"  {secondRef}: pinned to {(igpu?.Name ?? "the CPU")}");
                await admin.SetModelDeviceAsync(scope, secondRef, new SetModelDeviceRequest(device), CancellationToken.None);
                await admin.LoadAsync(scope, secondRef, CancellationToken.None);
            }

            // Answering: three questions at once for a model with two parallel chats: two run, one waits.
            log("  asking three questions at once");
            await using var chatContext = await NewContextAsync(browser, host, DocsVariant.English, state);
            // A first, short chat creates the user's chat settings. (Three first conversations started at the same moment by a new user
            // collide on creating them: UNIQUE constraint on ci_chat_user_settings.UserId.)
            var warmUp = await chatContext.NewPageAsync();
            await GotoAsync(warmUp, "/chat");
            await warmUp.GetByTestId("chat-input").FillAsync("Which web frameworks do the example projects use? Answer in one sentence.");
            await warmUp.GetByTestId("chat-send").ClickAsync();
            await warmUp.Locator("[data-testid=chat-answer][data-status=complete]").Last.WaitForAsync(new() { Timeout = 300_000 });
            await warmUp.CloseAsync();
            var chats = new List<IPage>();
            foreach (var question in Questions)
            {
                var chat = await chatContext.NewPageAsync();
                await GotoAsync(chat, "/chat");
                await chat.GetByTestId("chat-input").FillAsync(question);
                chats.Add(chat);
            }
            foreach (var chat in chats) await chat.GetByTestId("chat-send").ClickAsync();
            if (await WaitForAsync(admin, scope, defaultRef, s => s.Running >= 2 && s.Queued >= 1, TimeSpan.FromSeconds(90)))
            {
                await first.WaitForTimeoutAsync(2300);
                await ForAllAsync(pages, (page, variant) =>
                    shots.DetailAsync(page, variant, "ai-models/card-generating", card, CardRegions, ["chip", "activity", "chats", "speed"]));
            }
            else
            {
                log("    the answers did not overlap: no screenshot of the answering state");
            }
            foreach (var chat in chats)
                await chat.Locator("[data-testid=chat-answer][data-status=complete]").Last.WaitForAsync(new() { Timeout = 300_000 });
            await WaitForAsync(admin, scope, defaultRef, s => s.Running == 0 && s.Queued == 0, TimeSpan.FromSeconds(60));

            // Idle: the energy-saving countdown, the recent events (expanded), the second card and the whole status section.
            await first.WaitForTimeoutAsync(4000);
            await ForAllAsync(pages, async (page, variant) =>
            {
                await page.Locator($"{card} [data-testid=runtime-events] > summary").ClickAsync();
                await page.WaitForTimeoutAsync(300);
                await shots.DetailAsync(page, variant, "ai-models/card-idle", card, CardRegions, CardRegions.Select(r => r.Key).Where(r => r != "energy-link").ToArray());
                if (secondRef is not null)
                    await shots.DetailAsync(page, variant, "ai-models/card-pinned", $"[data-testid=runtime-model][data-model='{secondRef}']", new Regions
                    {
                        { "pinned", "[data-testid=runtime-pinned]" },
                        { "pin-fallback", "[data-testid=runtime-pin-fallback]" },
                        { "device", "[data-testid=model-device]" },
                        { "one-slot", "[data-testid=runtime-one-slot]" },
                    });
                await shots.DetailAsync(page, variant, "ai-models/totals", "[data-testid=runtime-totals]", new Regions
                {
                    { "generations", ".ci-rt-total:has([data-testid=runtime-running])" },
                    { "loaded", ".ci-rt-total:has([data-testid=runtime-loaded])" },
                    { "memory", ".ci-rt-total:has([data-testid=runtime-memory])" },
                    { "energy", "[data-testid=runtime-energy]" },
                    { "machine", "[data-testid=runtime-system]" },
                }, pad: PanelPad);
            });

            // The GPU panel with the detected GPUs, after a refresh of the overview (it is not live-polled).
            await ForAllAsync(pages, async (page, variant) =>
            {
                await GotoAsync(page, "/admin/ai-models?tab=loaded");
                await page.Locator("[data-testid=gpu-status]").WaitForAsync();
                await page.Locator("[data-testid=gpu-devices] > summary").ClickAsync();
                await SettleAsync(page);
                await shots.DetailAsync(page, variant, "ai-models/gpu-panel", "[data-testid=gpu-status]", new Regions
                {
                    { "backend", "[data-testid=gpu-backend]" },
                    { "device", "div:has(> [data-testid=gpu-device])" },
                    { "layers", "div:has(> [data-testid=gpu-layers])" },
                    { "vram", "div:has(> [data-testid=gpu-vram])" },
                    { "threads", "div:has(> [data-testid=gpu-threads])" },
                    { "selftest", "div:has(> [data-testid=gpu-selftest])" },
                    { "devices", "[data-testid=gpu-devices]" },
                }, pad: PanelPad);
                // The page in a desktop window, from the top bar down into the first model card (faded out there).
                await shots.PageAsync(page, variant, "ai-models/status", "/admin/ai-models", new Regions
                {
                    { "enable", "[data-ui-id='admin.ai-models.status.enable-chat']" },
                    { "facts", ".ci-ai-facts" },
                    { "gpu", "[data-testid=gpu-status]" },
                    { "panel", "[data-testid=runtime-panel]" },
                }, until: "[data-testid=runtime-totals]", below: 150, fade: true);
                await GotoAsync(page, "/admin/ai-models?tab=loaded");
                await shots.PageAsync(page, variant, "ai-models/tab-loaded", "/admin/ai-models?tab=loaded", new Regions
                {
                    { "tab", "[data-ui-id='admin.ai-models.tab.loaded']" },
                }, until: "[role=tablist]", below: 520, fade: true);
                await GotoAsync(page, "/admin/ai-models?tab=settings");
                await shots.PageAsync(page, variant, "ai-models/tab-settings", "/admin/ai-models?tab=settings", new Regions
                {
                    { "tab", "[data-ui-id='admin.ai-models.tab.settings']" },
                }, until: "[role=tablist]", below: 520, fade: true);
                var history = page.Locator("[data-ui-id='admin.ai-models.settings.history-turns']");
                await history.FillAsync(await history.InputValueAsync() == "7" ? "8" : "7");
                await history.BlurAsync();
                await shots.DetailAsync(page, variant, "ai-models/settings-save-bar", "[data-ui-id='admin.ai-models.settings.save-bar']");
                await page.Locator("[data-ui-id='admin.ai-models.settings.reset']").ClickAsync();
                await page.Locator("[data-ui-id='admin.ai-models.settings.save-bar']").WaitForAsync(new() { State = WaitForSelectorState.Detached });
                if (await page.Locator("[data-ui-id='admin.ai-models.installed-licences']").CountAsync() > 0)
                {
                    await page.Locator("[data-ui-id='admin.ai-models.installed-licences'] summary").ClickAsync();
                    await shots.DetailAsync(page, variant, "ai-models/installed-licences", "[data-ui-id='admin.ai-models.installed-licences']");
                }
                await GotoAsync(page, "/admin/ai-models?tab=installed");
                await shots.PageAsync(page, variant, "ai-models/tab-installed", "/admin/ai-models?tab=installed", new Regions
                {
                    // The tab row as a whole: beside the Installed tab (between two others, under the subtitle) a longer translation
                    // (es, fr, tr) leaves no free place for the number.
                    { "tabs", "[role=tablist]:has([data-ui-id='admin.ai-models.tab.installed'])" },
                }, until: "[role=tablist]", below: 520, fade: true);
                await GotoAsync(page, "/admin/ai-models?tab=find");
                await shots.PageAsync(page, variant, "ai-models/tab-find", "/admin/ai-models?tab=find", new Regions
                {
                    { "tab", "[data-ui-id='admin.ai-models.tab.find']" },
                }, until: "[role=tablist]", below: 520, fade: true);
                // The catalog card of the installed default model: its badges, the compatibility with this machine and the installed version.
                const string entry = "[data-testid=ai-catalog-entry].ci-ai-installed:has([data-testid=ai-default-badge])";
                await page.Locator(entry).First.WaitForAsync();
                await shots.DetailAsync(page, variant, "ai-models/catalog-entry", entry, new Regions
                {
                    { "installed", "[data-testid=ai-installed-badge]" },
                    { "compatibility", "[data-testid=ai-compatibility]" },
                    { "version", "[data-testid=ai-installed-version]" },
                });
                // The catalog filtered to models that read images: the filter chip, the counter and a card with "Reads images" (Gemma 3: the
                // catalog says so; its tooltip names the source and the projector file). The filter is switched off again afterwards.
                await page.Locator("[data-testid=ai-filter-vision]").ClickAsync();
                const string visionEntry = "[data-testid=ai-catalog-entry]:has([data-capability=vision], [data-capability=vision-needs-projector])";
                await page.Locator(visionEntry).First.WaitForAsync();
                await SettleAsync(page);
                await shots.DetailAsync(page, variant, "ai-models/catalog-vision", "[data-testid=ai-catalog]", new Regions
                {
                    { "filter", "[data-testid=ai-filter-vision]" },
                    { "count", "[data-testid=ai-catalog-count]" },
                    { "badge", $"{visionEntry} [data-ui-id='admin.ai-models.capabilities.vision']" },
                });
                await page.Locator("[data-testid=ai-filter-vision]").ClickAsync();
            });

            // The per-model editor, opened from "Change for this model".
            await ForAllAsync(pages, async (page, variant) =>
            {
                await GotoAsync(page, "/admin/ai-models?tab=loaded");
                await page.Locator($"{card} [data-testid=runtime-energy-model-link]").ClickAsync();
                var dialog = page.Locator("[data-testid=ai-rt-model-dialog]");
                await dialog.WaitForAsync();
                await page.WaitForTimeoutAsync(400);
                await shots.DetailAsync(page, variant, "ai-models/model-editor", "[data-testid=ai-rt-model-dialog]", new Regions
                {
                    { "cost", "[data-testid=ai-rt-model-cost]" },
                    { "parallel", ".ci-field:has([data-testid=ai-rt-model-parallel])" },
                    { "auto-load", ".ci-field:has([data-testid=ai-rt-model-auto-load])" },
                    { "idle", ".ci-field:has([data-testid=ai-rt-model-idle])" },
                    { "never", "label:has([data-testid=ai-rt-model-never])" },
                    { "schedules", "label:has([data-testid=ai-rt-model-ignore-schedules])" },
                    { "device", ".ci-field:has([data-testid=ai-rt-model-device])" },
                });
                await page.Locator("[data-testid=ai-rt-model-cancel]").ClickAsync();
            });

            // The events page of the default model.
            await ForAllAsync(pages, async (page, variant) =>
            {
                await GotoAsync(page, "/admin/ai-models/events?model=" + Uri.EscapeDataString(defaultRef));
                await page.Locator("[data-testid=model-event]").First.WaitForAsync();
                await SettleAsync(page);
                // The first five events (fewer when the model has fewer); the rest fades out.
                var shown = Math.Min(await page.Locator("[data-testid=model-event]").CountAsync(), 5);
                await shots.PageAsync(page, variant, "ai-models/events", "/admin/ai-models/events", new Regions
                {
                    { "range", "[data-testid=model-events-range]" },
                    { "model", ".ci-field:has([data-testid=model-events-model])" },
                    { "kind", ".ci-field:has([data-testid=model-events-kind])" },
                    { "table", "[data-testid=model-events-table]" },
                }, until: $"[data-testid=model-event] >> nth={shown - 1}", below: 40, fade: true);
            });

            // The chat while the model loads again: the warm-up meter with the GPU/CPU split.
            await CaptureWarmupAsync(browser, host, scope, state, defaultRef);

            // The hardware hints of the settings tab, one variant at a time (the stand-ins are global: no other capture may run meanwhile),
            // last so that a hint that does not appear stops nothing else.
            if (SettingsHints.Any(h => shots.Wanted(h.Name)))
                foreach (var (variant, page) in pages) await CaptureHardwareHintsAsync(page, variant);
        }
        finally
        {
            foreach (var context in contexts) await context.DisposeAsync();
        }
    }

    /// <summary>The hints of the AI models settings that depend on the machine: each screenshot with its own state of <see cref="DocsAcceleratorHints"/>.</summary>
    private static readonly (DocsAcceleratorHints.Hint Hint, string Name, string Id)[] SettingsHints =
    [
        (DocsAcceleratorHints.Hint.VulkanDriver, "ai-models/vulkan-driver", "vulkan-driver"),
        (DocsAcceleratorHints.Hint.NvidiaVulkan, "ai-models/nvidia-vulkan", "vulkan-driver.nvidia"),
        (DocsAcceleratorHints.Hint.AccelerationPack, "ai-models/accelerators", "accelerators"),
    ];

    /// <summary>
    /// The Vulkan driver instructions, the NVIDIA diagnosis and the acceleration pack suggestion of the AI models settings, one state at a
    /// time (<see cref="DocsAcceleratorHints"/>, read when the page loads); a hint that does not appear fails the step.
    /// </summary>
    private async Task CaptureHardwareHintsAsync(IPage page, DocsVariant variant)
    {
        try
        {
            foreach (var (hint, name, id) in SettingsHints)
            {
                if (!shots.Wanted(name) || !variant.Takes(name)) continue;
                DocsAcceleratorHints.Shown = hint;
                await GotoAsync(page, "/admin/ai-models?tab=settings");
                var selector = $"[data-ui-id='admin.ai-models.settings.{id}']";
                await page.Locator(selector).WaitForAsync();
                await shots.DetailAsync(page, variant, name, selector);
            }
        }
        finally
        {
            DocsAcceleratorHints.Shown = DocsAcceleratorHints.Hint.None;
        }
        // The page as this machine shows it again.
        await GotoAsync(page, "/admin/ai-models?tab=settings");
    }

    /// <summary>Surface around a section of the setup card in its detail view (the card's own padding).</summary>
    private const double CardPad = 32;

    /// <summary>Surface around a panel of the AI models page in its detail view.</summary>
    private const double PanelPad = 20;

    /// <summary>Named regions of a model card for the numbered callouts of the AI models page.</summary>
    private static readonly Regions CardRegions = new()
    {
        { "name", ".ci-rt-card-head h3, .ci-rt-card-head .ci-rt-name" },
        { "chip", "[data-testid=model-state-chip]" },
        { "default", "[data-testid=runtime-default-badge]" },
        { "device-select", "[data-testid=model-device]" },
        { "activity", "[data-testid=runtime-activity]" },
        { "chats", "div:has(> dd [data-testid=runtime-chats]), div:has(> [data-testid=runtime-chats])" },
        { "speed", "div:has(> [data-testid=runtime-speed])" },
        { "uptime", "div:has(> [data-testid=runtime-uptime])" },
        { "per-chat", "div:has(> [data-testid=runtime-per-chat])" },
        { "device", "div:has(> [data-testid=runtime-device])" },
        { "memory", "div:has(> [data-testid=runtime-memory-model])" },
        { "unload", "div:has(> [data-testid=runtime-unload])" },
        { "energy-rule", "div:has(> [data-testid=runtime-energy-model])" },
        { "energy-link", "[data-testid=runtime-energy-model-link]" },
        { "instances", "[data-testid=runtime-instances]" },
        { "events", "[data-testid=runtime-events]" },
        { "actions", ".ci-rt-actions" },
    };

    private static async Task<bool> WaitForAsync(ChatAdministrationService admin, AccessScope scope, string model, Func<ModelRuntimeStatus, bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var status = await admin.GetRuntimeStatusAsync(scope, CancellationToken.None);
            if (status.Models.FirstOrDefault(m => m.Ref == model) is { } current && condition(current)) return true;
            await Task.Delay(150);
        }
        return false;
    }

    private static Task ForAllAsync(Dictionary<DocsVariant, IPage> pages, Func<IPage, DocsVariant, Task> action) =>
        Task.WhenAll(pages.Select(p => action(p.Value, p.Key)));

    // ------------------------------------------------------------------ hosts, browser contexts, navigation

    private async Task<DemoHost> StartAsync(string dataName, IReadOnlyDictionary<string, string>? settings = null, bool reuse = false)
    {
        var data = Path.Combine(options.WorkDirectory, dataName);
        if (!reuse && Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        // The setup forms are posted many times in a row (four variants): lift the sign-in rate limit (10 per 5 minutes) for this host.
        var all = new Dictionary<string, string>(settings ?? new Dictionary<string, string>()) { ["ContextIndex:RateLimiting:AuthPermitLimit"] = "1000" };
        var host = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), data, services =>
        {
            DocsResourceProbe.Register(services);
            // The GPU hints (Vulkan driver, acceleration pack) of an example machine, offered only during their own captures (ai-models/*).
            DocsAcceleratorHints.Register(services);
            if (options.HashEmbeddings) services.AddSingleton<ContextIndex.Core.Plugins.IEmbeddingProviderFactory, HashEmbeddingProviderFactory>();
        }, all);
        log($"  app running at {host.BaseUrl} (data: {dataName})");
        return host;
    }

    private static async Task<string> SignInAsync(IBrowser browser, DemoHost host)
    {
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = host.BaseUrl, Locale = "en-US" });
        var page = await context.NewPageAsync();
        await page.GotoAsync("/account/login");
        await page.GetByLabel("User name").FillAsync(AdminUserName);
        await page.GetByLabel("Password").FillAsync(DemoHost.AdminPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
        return await context.StorageStateAsync();
    }

    private static async Task<IBrowserContext> NewContextAsync(IBrowser browser, DemoHost host, DocsVariant variant, string? storageState)
    {
        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = host.BaseUrl,
            StorageState = storageState,
            Locale = variant.Locale,
            TimezoneId = "Europe/Zurich",
            ColorScheme = variant.Theme == "dark" ? ColorScheme.Dark : ColorScheme.Light,
            // Narrower than the README captures: wide panels stay readable in the documentation's text column.
            ViewportSize = new ViewportSize { Width = 1200, Height = 900 },
            DeviceScaleFactor = Capture.Scale,
            ReducedMotion = ReducedMotion.Reduce,
        });
        context.SetDefaultTimeout(30_000);
        await variant.PrepareAsync(context, host.BaseUrl);
        return context;
    }

    private static async Task GotoAsync(IPage page, string path)
    {
        await page.GotoAsync(path);
        await page.Locator("#ci-interactive[data-interactive='true']").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Attached });
        await SettleAsync(page);
    }

    /// <summary>Static server-rendered pages (the setup page is excluded from interactive routing).</summary>
    private static async Task GotoStaticAsync(IPage page, string path)
    {
        await page.GotoAsync(path);
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await SettleAsync(page);
    }

    private static async Task SettleAsync(IPage page, int delay = 400)
    {
        // With the page's CSP nonce (PageStyles): the app's policy refuses Playwright's AddStyleTagAsync.
        await PageStyles.AddAsync(page, PageStyles.Capture);
        await page.EvaluateAsync("() => document.fonts.ready");
        await page.WaitForTimeoutAsync(delay);
    }

    /// <summary>Acknowledges open alerts (resource alerts of the machine running the generator, setup notices) before capturing.</summary>
    private async Task AcknowledgeAlertsAsync(DemoHost host, AccessScope scope)
    {
        await host.WithScopeAsync(async sp =>
        {
            var service = sp.GetRequiredService<ContextIndex.Modules.Monitoring.Notifications.NotificationService>();
            var list = await service.ListAsync(scope, false, null, 500, CancellationToken.None);
            foreach (var item in list.Items.Where(n => n.AcknowledgedAt is null && n.Id != 0))
            {
                log($"  acknowledging alert: {item.Kind}: {item.Title}");
                await service.AcknowledgeAsync(scope, item.Id, CancellationToken.None);
            }
        });
    }
}
