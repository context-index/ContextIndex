// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// <c>--docs-steps admin</c>: the screenshots of the rest of the user guide (indexing jobs, monitoring, reports, the account pages,
/// models and embeddings, model performance, the developer pages) and of the administration pages. It runs on a copy of the working
/// installation of the <c>models</c> step (<c>&lt;work&gt;/data</c>: the example projects indexed with the real embedding model), so
/// that step must have run once in the same work folder. The copy (<c>&lt;work&gt;/data-admin</c>) is made fresh on every run, so the
/// state seeded here (usage, users, alerts, notification channels, OAuth clients, audit entries) never accumulates.
/// <para>
/// The areas live in their own files (<c>DocsPartC.*.cs</c>): each has a <c>Seed…Async</c> step that creates the state its screens
/// need through the real services, and a <c>Capture…Async</c> step that takes its screenshots in one language and theme.
/// </para>
/// <para>
/// Privacy: the instance name is set by configuration, the machine name is refused like the user name, and the data directory and the
/// clones (which lie in the work folder, under the user profile) are shown as <see cref="ShownPaths.DataDirectory"/> and
/// <see cref="ShownPaths.SourcesRoot"/>, as in every step: <see cref="DocsShots"/> replaces them before every capture.
/// </para>
/// </summary>
public sealed partial class DocsPartC(ShowcaseOptions options, Action<string> log, DocsShots shots)
{
    /// <summary>The value of <c>--docs-steps</c> that runs this part.</summary>
    public const string Step = "admin";

    /// <summary>Instance name of the documentation host (<c>ContextIndex:Monitoring:InstanceName</c>), instead of the machine name.</summary>
    public const string InstanceName = "contextindex-docs";

    private DemoHost host = default!;
    private readonly LiveIndexingGate liveGate = new();
    private AccessScope scope = default!;
    private string dataDirectory = default!;
    private string reposRoot = default!;

    public async Task RunAsync(IBrowser browser)
    {
        if (Area("main") || Area("dark-mode") || Area("theme-notice"))
            await CaptureMainHostAsync(browser);

        await CaptureIndependentHostsAsync(browser);
    }

    private async Task CaptureMainHostAsync(IBrowser browser)
    {
        var source = Path.Combine(options.WorkDirectory, "data");
        if (!Directory.Exists(source))
            throw new InvalidOperationException($"--docs-steps {Step} needs the working installation of the models step in {source}: run --docs-steps models first.");
        reposRoot = Path.Combine(options.WorkDirectory, "repos");
        RealRepositories.EnsureCloned(reposRoot, log);
        dataDirectory = Path.Combine(options.WorkDirectory, "data-admin");
        if (Directory.Exists(dataDirectory)) DemoSeeder.DeleteDirectory(dataDirectory);
        log($"Administration and the rest of the user guide (a copy of {Path.GetFileName(source)})");
        DemoSeeder.CopyDirectory(source, dataDirectory);

        var modelsDirectory = Path.Combine(options.CacheDirectory, "chat-models");
        Directory.CreateDirectory(modelsDirectory);
        host = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), dataDirectory, services =>
        {
            DocsResourceProbe.Register(services);
            // Hugging Face and the release feed answer from local stand-ins (no network).
            StandIns.Register(services);
            // The plugin UI contribution points: an example plugin, offered only during its own captures (plugin-ui/*).
            DocsUiPlugin.Register(services);
            DocsUiContributions.Register(services);
            // Embedding device pools: an example scheduler, offered only during its own captures (ai-models/device-pool*).
            DocsDevicePool.Register(services);
            // The hardware hints (Vulkan driver, acceleration pack, calibration) of an example machine, only during their own captures (embeddings/*).
            DocsAcceleratorHints.Register(services);
            // Holds the live rebuild while its progress is captured (indexing/now), so a fast machine cannot finish it first.
            services.AddSingleton<ContextIndex.Modules.Indexing.Pipeline.IIndexingThrottle>(liveGate);
            if (options.HashEmbeddings) services.AddSingleton<ContextIndex.Core.Plugins.IEmbeddingProviderFactory, HashEmbeddingProviderFactory>();
        }, new Dictionary<string, string>
        {
            // No raised rate limits: the pages show the configured limits (Diagnostics, budgets), and the seeding stays well below them.
            ["ContextIndex:Monitoring:InstanceName"] = InstanceName,
            ["ContextIndex:Updates:Repository"] = DocsStandIns.ReleaseRepository,
            ["ContextIndex:Chat:ModelsDirectory"] = modelsDirectory,
        });
        try
        {
            log($"  app running at {host.BaseUrl} (data: data-admin)");
            var user = await host.EnsureAdministratorAsync(DocsScenario.AdminUserName, DocsScenario.AdminDisplayName, null);
            scope = DemoHost.AdminScope with { UserId = user.Id, DisplayName = DocsScenario.AdminDisplayName };
            await RepointProjectsAsync();

            // State first (in this order: later areas may rely on the usage and the users of earlier ones), then the captures.
            log("  seeding");
            await SeedUsageAsync();
            await SeedUserGuideAsync();
            await SeedMonitoringAsync();
            await SeedDevelopersAsync();
            await SeedAdministrationAsync();
            await SeedObservabilityAsync();
            await SeedFeaturesAsync();
            await SeedSettingsAsync();

            await AcknowledgeResourceAlertsAsync();

            var state = await SignInAsync(browser);
            // CONTEXTINDEX_DOCS_VARIANTS=ar.light,ar.dark,central limits a run to some variants and the Central-mode host (the captures of
            // the others are kept).
            var only = Environment.GetEnvironmentVariable("CONTEXTINDEX_DOCS_VARIANTS")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var variant in DocsVariant.All.Where(v => only is null || only.Contains(v.ToString())).Where(_ => Area("main")))
            {
                log($"  capturing {variant}");
                await using var context = await NewContextAsync(browser, variant, state);
                var page = await context.NewPageAsync();
                foreach (var (area, capture) in new (string, Func<IPage, DocsVariant, Task>)[]
                         {
                             ("user guide", CaptureUserGuideAsync), ("monitoring", CaptureMonitoringAsync), ("developers", CaptureDevelopersAsync),
                             ("administration", CaptureAdministrationAsync), ("settings", CaptureSettingsAsync),
                             ("observability", CaptureObservabilityAsync), ("features", CaptureFeaturesAsync),
                         })
                {
                    if (!Area(area)) continue;
                    // One failing area (a selector that changed, a state that did not appear) does not stop the others; the run
                    // lists every failure at the end.
                    try { await capture(page, variant); }
                    catch (Exception ex) when (ex is PlaywrightException or TimeoutException or InvalidOperationException)
                    {
                        Fail($"{area} [{variant}]", ex);
                        await page.CloseAsync();
                        page = await context.NewPageAsync();
                    }
                }
                // Saved after every variant: a run that is stopped keeps what it captured (compose it with --compose-only).
                shots.Save();
            }
            // Themes: the Dark Mode page in the light and the dark theme (the plugin's stand-in), the one-time notice of the migration.
            if (Area("dark-mode")) await CaptureDarkModeAsync(browser, state, only);
            if (Area("theme-notice")) await CaptureThemeNoticeAsync(browser, state, only);
        }
        finally
        {
            try { await StopObservabilityAsync(); }
            finally
            {
                try { await host.DisposeAsync(); }
                finally { await CleanupAdministrationAsync(); }
            }
        }
    }

    private async Task CaptureIndependentHostsAsync(IBrowser browser)
    {
        // Hosts of their own, one after the other: Central mode with single sign-on (the login page, the brand and system facts), the
        // sign-in pages and second factors (a local instance opened as localhost, so passkeys are offered), a notification e-mail, the
        // ContextIndex Cloud section (the release switch on, a local fake cloud) and the declared permissions of a stand-in plugin (plugin
        // loading enabled).
        foreach (var (area, capture) in new (string, Func<IBrowser, Task>)[]
                 {
                     ("central", CaptureCentralAsync), ("sign-in", CaptureSignInAsync), ("mail", CaptureEmailLayoutAsync),
                     ("offline", CaptureLogEntryAsync), ("cloud", CaptureCloudAsync), ("plugin-permissions", CapturePluginPermissionsAsync),
                 })
        {
            if (!Area(area) || Environment.GetEnvironmentVariable("CONTEXTINDEX_DOCS_VARIANTS") is { } selected && !selected.Contains(area, StringComparison.Ordinal))
                continue;
            try { await capture(browser); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Fail(area, ex); }
            shots.Save();
        }
        // The link and the downloads of the ContextIndex Cloud: a host of its own (DocsPartC.CloudCommerce.cs;
        // CONTEXTINDEX_DOCS_AREAS=cloud-commerce runs only this host).
        if (Area("cloud-commerce") && Environment.GetEnvironmentVariable("CONTEXTINDEX_DOCS_VARIANTS") is var onlyVariants
            && (onlyVariants is null || onlyVariants.Contains("cloud-commerce", StringComparison.Ordinal)))
        {
            try { await CaptureCloudCommerceAsync(browser); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Fail("cloud-commerce", ex); }
            shots.Save();
        }
        // The project compositions section (DocsPartC.Compositions.cs; CONTEXTINDEX_DOCS_AREAS=compositions runs only this host).
        if (Area("compositions") && Environment.GetEnvironmentVariable("CONTEXTINDEX_DOCS_VARIANTS") is var compositionVariants
            && (compositionVariants is null || compositionVariants.Contains("compositions", StringComparison.Ordinal)))
        {
            try { await CaptureCompositionsAsync(browser); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Fail("compositions", ex); }
            shots.Save();
        }
        // The client agent pages in Central mode (DocsPartC.ClientAgent.cs; CONTEXTINDEX_DOCS_AREAS=client-agent runs only this host).
        if (Area("client-agent") && Environment.GetEnvironmentVariable("CONTEXTINDEX_DOCS_VARIANTS") is var agentVariants
            && (agentVariants is null || agentVariants.Contains("client-agent", StringComparison.Ordinal)))
        {
            try { await CaptureClientAgentAsync(browser); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Fail("client-agent", ex); }
            shots.Save();
        }
        if (failures.Count > 0)
        {
            log($"  {failures.Count} capture(s) failed:");
            foreach (var failure in failures) log("    " + failure);
        }
    }

    private readonly List<string> failures = [];

    private static readonly string[] MainAreas = ["user guide", "monitoring", "developers", "administration", "settings", "observability", "features"];

    /// <summary>
    /// The capture methods of each area (the <c>capture.method</c> the registry records for every screenshot, tools/media/screenshots):
    /// with <c>--only</c> an area runs only for its own screenshots, so a run of two screenshots no longer walks every page of every
    /// language and starts every host. A selected screenshot of this step whose method is in no list (a new capture method) runs every
    /// area, as before.
    /// </summary>
    private static readonly Dictionary<string, string[]> AreaMethods = new()
    {
        ["user guide"] = ["CaptureEmbeddingModelsAsync", "CaptureIndexingJobsAsync", "CaptureModelPerformancePageAsync", "CaptureMyNotificationsPageAsync",
            "CaptureMyUsagePageAsync", "CaptureReportsPageAsync", "CaptureUserGuideDownloadAsync", "CaptureUserGuideLiveStatesAsync"],
        ["monitoring"] = ["CaptureApiAnalyticsAsync", "CaptureChatAnalyticsAsync", "CaptureMcpAnalyticsAsync", "CaptureOperationsAsync", "CaptureSearchQualityAsync",
            "CaptureSystemMonitorAsync", "CaptureTokenAnalyticsAsync"],
        ["developers"] = ["CaptureApiAccessAsync", "CaptureApiDocsAsync", "CaptureIntegrationsAsync", "CaptureLicenseAsync", "CaptureOAuthClientsAsync",
            "CapturePluginCatalogLockedAsync", "CapturePluginDataAsync", "CapturePluginVersionLockstepAsync", "CapturePluginsAsync", "CaptureUpdatesAsync",
            "CaptureUsageStatisticsAsync", "CaptureAiModelCatalogAsync", "CaptureAiModelSearchAsync", "CaptureAiModelSettingsAsync", "CapturePluginStoreAsync",
            "CapturePluginUiAsync"],
        ["administration"] = ["AdminCaptureAuditAsync", "AdminCaptureDatabaseAsync", "AdminCaptureDatabaseConnectionsAsync", "AdminCaptureDiagnosticsAsync",
            "AdminCaptureMonitoringSettingsPagesAsync", "AdminCaptureNotificationsAsync", "AdminCaptureUsersAsync"],
        ["settings"] = ["CaptureSettingsAsync"],
        ["observability"] = ["CaptureFeatureUsageAsync", "CaptureLogsAsync", "CaptureObservabilityPageAsync", "CapturePluginMetersAsync", "CaptureSupportedLanguagesAsync"],
        ["features"] = ["BackToResultsAsync", "CaptureCatalogCompatibilityAsync", "CaptureContainerUpgradeAsync", "CaptureFeaturesLiveAsync", "CaptureHuggingFaceAsync",
            "CaptureNewForYouAsync", "CapturePackageUpgradeAsync", "CaptureSecurityReleaseAsync"],
        ["dark-mode"] = ["CaptureDarkModeAsync"],
        ["theme-notice"] = ["CaptureThemeNoticeAsync", "CaptureThemeSwitchAsync"],
        ["central"] = ["CaptureCentralAsync"],
        ["sign-in"] = ["CaptureSignInAsync", "SignInLinkFormAsync", "SignInLinkPagesAsync"],
        ["mail"] = ["CaptureEmailLayoutAsync"],
        ["offline"] = ["CaptureLogEntryAsync"],
        ["cloud"] = ["CaptureCloudAsync", "CaptureCloudStoreAsync"],
        ["plugin-permissions"] = ["CapturePluginPermissionsAsync", "CapturePluginFeaturesAsync"],
        ["cloud-commerce"] = ["CaptureCloudCommerceAsync"],
        ["compositions"] = ["CaptureCompositionsAsync"],
        ["client-agent"] = ["CaptureClientAgentAsync"],
    };

    private HashSet<string>? selectedMethods;
    private bool selectedMethodsRead;

    /// <summary>
    /// Whether the run takes the screenshots of <paramref name="area"/>: <see cref="AreaOfEnvironment"/>, and with <c>--only</c> at
    /// least one selected screenshot of the area (<see cref="AreaMethods"/>).
    /// </summary>
    private bool Area(string area)
    {
        if (!AreaOfEnvironment(area)) return false;
        if (!selectedMethodsRead)
        {
            selectedMethods = shots.SelectedMethods(Path.Combine(options.RepositoryRoot, "tools", "media", "screenshots", "screenshots.registry.json"), Step);
            selectedMethodsRead = true;
            if (selectedMethods is { } read)
            {
                var unknown = read.Where(m => !AreaMethods.Values.Any(own => own.Contains(m))).ToList();
                log(unknown.Count > 0
                    ? $"  capture methods in no area of AreaMethods (every area runs): {string.Join(", ", unknown)}"
                    : $"  areas of this selection: {string.Join(", ", AreaMethods.Keys.Where(a => AreaMethods[a].Any(read.Contains)))}");
            }
        }
        if (selectedMethods is not { } methods || methods.Any(m => !AreaMethods.Values.Any(own => own.Contains(m)))) return true;
        return (area == "main" ? MainAreas : [area]).Any(a => !AreaMethods.TryGetValue(a, out var own) || own.Any(methods.Contains));
    }

    /// <summary>
    /// CONTEXTINDEX_DOCS_AREAS=sign-in,observability limits a run to some areas (for work on their captures; the others keep their
    /// captures): the areas of the main host (user guide, monitoring, developers, administration, settings, observability; "main" for all
    /// of them) and the hosts of their own (central, sign-in, mail, offline, cloud).
    /// </summary>
    private static bool AreaOfEnvironment(string area)
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_DOCS_AREAS") is not { Length: > 0 } value) return true;
        var areas = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var main = area is "user guide" or "monitoring" or "developers" or "administration" or "settings" or "observability" or "features";
        return areas.Contains(area) || area == "main" && areas.Any(a => a is "main" or "user guide" or "monitoring" or "developers" or "administration" or "settings" or "observability" or "features")
               || main && areas.Contains("main");
    }

    /// <summary>Runs a group of capture actions; a timeout in it is recorded as a failure and the captures after it go on.</summary>
    private async Task GuardAsync(string what, Func<Task> actions)
    {
        try { await actions(); }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException) { Fail(what, ex); }
    }

    private void Fail(string what, Exception ex)
    {
        // The first lines name what was waited for (Playwright's call log).
        var message = $"{what}: {ex.GetType().Name}: {string.Join(' ', ex.Message.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(3))}";
        failures.Add(message);
        log("    FAILED " + message);
    }

    /// <summary>
    /// Resource alerts describe the machine running the generator (its memory, disks, temperatures), not the documented installation:
    /// they are acknowledged before capturing, as in the other steps. Everything else stays as the seeding left it.
    /// </summary>
    private Task AcknowledgeResourceAlertsAsync() => host.WithScopeAsync(async sp =>
    {
        var service = sp.GetRequiredService<ContextIndex.Modules.Monitoring.Notifications.NotificationService>();
        var list = await service.ListAsync(scope, false, null, 500, CancellationToken.None);
        foreach (var item in list.Items.Where(n => n.AcknowledgedAt is null && n.Id != 0 && n.Kind.StartsWith("resource.", StringComparison.Ordinal)))
            await service.AcknowledgeAsync(scope, item.Id, CancellationToken.None);
    });

    /// <summary>The copied database still points at the clones of the work folder it was made in: point the folders at this one's.</summary>
    private async Task RepointProjectsAsync()
    {
        await host.WithScopeAsync(async sp =>
        {
            var projects = sp.GetRequiredService<ProjectService>();
            foreach (var project in await projects.ListAsync(scope))
            {
                var repo = RealRepositories.All.FirstOrDefault(r => r.Id == project.Id);
                if (repo is null) continue;
                var target = RealRepositories.ToProject(repo, reposRoot);
                var changed = false;
                foreach (var folder in project.Folders)
                {
                    var path = target.Folders.FirstOrDefault(f => f.Name == folder.Name)?.Path;
                    if (path is null || string.Equals(folder.Path, path, StringComparison.OrdinalIgnoreCase)) continue;
                    folder.Path = path;
                    changed = true;
                }
                if (changed) await projects.UpdateAsync(scope, project);
            }
        });
    }

    // ------------------------------------------------------------------ captures

    /// <summary>Page view (see <see cref="DocsShots.PageAsync"/>), with the machine name refused.</summary>
    private async Task PageAsync(IPage page, DocsVariant variant, string name, string url, Regions? regions = null, string[]? marks = null,
        string? until = null, double below = 0, bool fade = false, bool hidePciAddresses = false)
    {
        if (!shots.Wanted(name) || !variant.Takes(name)) return;
        try
        {
            await PrepareAsync(page, name);
            if (hidePciAddresses) await HidePciAddressesAsync(page);
            await shots.PageAsync(page, variant, name, url, regions, marks, until, below, fade);
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException or InvalidOperationException) { Fail($"{name} [{variant}]", ex); }
    }

    /// <summary>Detail view (see <see cref="DocsShots.DetailAsync"/>), with the machine name refused.</summary>
    private async Task DetailAsync(IPage page, DocsVariant variant, string name, string selector, Regions? regions = null, string[]? marks = null,
        double pad = 0, bool focus = false, bool hidePciAddresses = false)
    {
        if (!shots.Wanted(name) || !variant.Takes(name)) return;
        var resized = false;
        try
        {
            await PrepareAsync(page, name);
            if (hidePciAddresses) await HidePciAddressesAsync(page);
            // A component that is nearly as tall as the window would be cut at the window's bottom once it is scrolled into view:
            // the window is made tall enough to show all of it (only its height changes, so the layout stays the same).
            var height = await page.Locator(selector).First.EvaluateAsync<double>("e => e.getBoundingClientRect().height");
            if (height > DocsShots.ViewportHeight - 300 && height < 5800)
            {
                await page.SetViewportSizeAsync(DocsShots.ViewportWidth, (int)Math.Ceiling(height + 300));
                resized = true;
                await page.WaitForTimeoutAsync(300);
            }
            await shots.DetailAsync(page, variant, name, selector, regions, marks, pad, focus);
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException or InvalidOperationException) { Fail($"{name} [{variant}]", ex); }
        finally
        {
            if (resized) await page.SetViewportSizeAsync(DocsShots.ViewportWidth, DocsShots.ViewportHeight);
        }
    }

    /// <summary>The PCI address every graphics device is shown with: the form the product prints, all digits zero.</summary>
    private const string ShownPciAddress = "pci:0000:00:00.0";

    /// <summary>The id of an integrated graphics device whose UUID holds only its PCI bus number, all digits zero.</summary>
    private static readonly string ShownPciUuid = "uuid:" + new string('0', 32);

    /// <summary>
    /// The PCI addresses of this computer's graphics devices (<c>pci:&lt;domain&gt;:&lt;bus&gt;:&lt;device&gt;.&lt;function&gt;</c>, the key below a device's
    /// name) are shown as <see cref="ShownPciAddress"/>, and the UUIDs that hold only the PCI bus number (<see cref="ShownPaths"/> leaves them) as
    /// <see cref="ShownPciUuid"/>. <see cref="DocsShots"/> replaces them before every capture, also after the window was
    /// resized; they stay replaced for the rest of the run, because the variants of a language share the list.
    /// </summary>
    private async Task HidePciAddressesAsync(IPage page)
    {
        var found = await page.EvaluateAsync<string[]>(
            @"() => [...new Set(document.body.textContent.match(/pci:[0-9a-f]{4,8}:[0-9a-f]{2}:[0-9a-f]{2}\.[0-7]|uuid:0{8}[0-9a-f]{2}0{22}(?![0-9a-f])/gi) ?? [])]");
        foreach (var address in found)
            shots.Paths.ShowAs(address, address.StartsWith("uuid:", StringComparison.OrdinalIgnoreCase) ? ShownPciUuid : ShownPciAddress);
    }

    /// <summary>Refuses a capture whose page shows the machine name (the local paths are replaced by <see cref="DocsShots"/>).</summary>
    private static async Task PrepareAsync(IPage page, string name)
    {
        var text = await page.EvaluateAsync<string>("() => document.body.innerText");
        if (Environment.MachineName.Length >= 4 && text.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Screenshot {name} would show the machine name.");
    }

    /// <summary>Opens a page of the interactive app and waits until it is interactive and settled.</summary>
    private static async Task GotoAsync(IPage page, string path, int delay = 400, float? interactiveTimeoutMs = null)
    {
        await page.GotoAsync(path);
        await page.Locator("#ci-interactive[data-interactive='true']").WaitForAsync(
            new LocatorWaitForOptions { State = WaitForSelectorState.Attached, Timeout = interactiveTimeoutMs });
        await SettleAsync(page, delay);
    }

    private static async Task SettleAsync(IPage page, int delay = 400)
    {
        await PageStyles.AddAsync(page, PageStyles.Capture);
        await page.EvaluateAsync("() => document.fonts.ready");
        await page.WaitForTimeoutAsync(delay);
    }

    /// <summary>
    /// Clicks the <paramref name="index"/>-th action of a table row (RowActions): its button in the row while the table has room for
    /// them, else the item of the row's Actions menu.
    /// </summary>
    private static async Task ClickRowActionAsync(ILocator row, int index)
    {
        var inline = row.Locator(".ci-row-actions-inline button");
        if (await inline.CountAsync() > index && await inline.Nth(index).IsVisibleAsync())
        {
            await inline.Nth(index).ClickAsync();
            return;
        }
        await row.Locator(".ci-row-actions .ci-menu-trigger").ClickAsync();
        await row.Locator("[role=menu] [role=menuitem]").Nth(index).ClickAsync();
    }

    /// <summary>A style sheet for the capture, with the page's CSP nonce (see <see cref="PageStyles"/>).</summary>
    private static Task AddStyleAsync(IPage page, string css) => PageStyles.AddAsync(page, css);

    private async Task<string> SignInAsync(IBrowser browser)
    {
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = host.BaseUrl, Locale = "en-US" });
        var page = await context.NewPageAsync();
        await page.GotoAsync("/account/login");
        await page.GetByLabel("User name").FillAsync(DocsScenario.AdminUserName);
        await page.GetByLabel("Password").FillAsync(DemoHost.AdminPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
        return await context.StorageStateAsync();
    }

    private async Task<IBrowserContext> NewContextAsync(IBrowser browser, DocsVariant variant, string? storageState)
    {
        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = host.BaseUrl,
            StorageState = storageState,
            Locale = variant.Locale,
            TimezoneId = "Europe/Zurich",
            ColorScheme = variant.Theme == "dark" ? ColorScheme.Dark : ColorScheme.Light,
            ViewportSize = new ViewportSize { Width = DocsShots.ViewportWidth, Height = DocsShots.ViewportHeight },
            DeviceScaleFactor = Capture.Scale,
            ReducedMotion = ReducedMotion.Reduce,
        });
        context.SetDefaultTimeout(30_000);
        await variant.PrepareAsync(context, host.BaseUrl);
        return context;
    }

    /// <summary>Surface padding of a section that is part of a larger card (as the setup card's sections).</summary>
    private const double CardPad = 32;

    /// <summary>Surface padding of a panel of a page.</summary>
    private const double PanelPad = 20;
}
