// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.ReleaseNotes;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Modules.Indexing.Coordination;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The newer feature pages: embedding hardware (Hardware tab), a catalog card's compatibility and expected speed, Hugging Face embedding
/// models (search, check of a compatible and of an incompatible repository, an installed model), live usage on the model card while an
/// indexing run embeds, all running indexing on the Indexing page, a security release on the Updates page, and the release notes with
/// "New since your last visit". Hugging Face and the release feed come from <see cref="DocsStandIns"/> (no network); the indexing run, the
/// download, the trial inference, the update check and the release notes state are the product's real services.
/// </summary>
public sealed partial class DocsPartC
{
    /// <summary>A project whose full rebuild embeds long enough for the live states (about 10,000 chunks).</summary>
    private const string FeaturesRebuildProject = "mudblazor";

    /// <summary>A second project rebuilt right after it, so the indexing runs last long enough for all four variants.</summary>
    private const string FeaturesSecondProject = "openiddict-core";

    /// <summary>The catalog model whose card shows compatibility, speed and live usage (the default model of the installation).</summary>
    private const string FeaturesCatalogModel = "multilingual-e5-small";

    /// <summary>The version the administrator saw last, for "New since your last visit" (older than the installed one).</summary>
    private const string FeaturesSeenVersion = "0.8.0";

    private DocsStandIns? standIns;
    private bool featuresLiveCaptured;

    /// <summary>The stand-ins for Hugging Face and the release feed; register them in the admin host's services (see the report).</summary>
    public DocsStandIns StandIns => standIns ??= new DocsStandIns(options.CacheDirectory);

    /// <summary>The update check against the local release feed, and the Hugging Face model installed from the local Hub (real download).</summary>
    private async Task SeedFeaturesAsync()
    {
        log("  features: update check (local release feed), a Hugging Face embedding model (local Hub)");
        try
        {
            var status = await host.Services.GetRequiredService<UpdateService>().CheckNowAsync(DocsScenario.AdminDisplayName, scope.UserId, CancellationToken.None);
            log($"    update check: latest {status.Latest?.Version ?? "-"}, security update {status.SecurityUpdate}");
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException)
        {
            log($"    update check failed: {ex.Message}");
        }

        if (!StandIns.Available)
        {
            log("    the model cache has no multilingual-e5-small files: the Hugging Face shots are skipped");
            return;
        }
        var downloads = host.Services.GetRequiredService<HfEmbeddingDownloadService>();
        if (downloads.Installed().Any(m => string.Equals(m.Repository, DocsStandIns.CompatibleRepository, StringComparison.OrdinalIgnoreCase))) return;
        try
        {
            var started = await downloads.StartAsync(new HfEmbeddingDownloadRequest
            {
                Repository = DocsStandIns.CompatibleRepository, File = DocsStandIns.CompatibleFile, LicenseAccepted = true,
            }, DocsScenario.AdminDisplayName, scope.UserId, CancellationToken.None);
            var deadline = DateTime.UtcNow.AddMinutes(10);
            while (DateTime.UtcNow < deadline)
            {
                var progress = downloads.Get(started.ModelId);
                if (downloads.Installed().Any(m => m.Id == started.ModelId) || progress?.State == HfEmbeddingDownloadStates.Completed) break;
                if (progress?.State is HfEmbeddingDownloadStates.Failed or HfEmbeddingDownloadStates.Paused)
                {
                    log($"    the Hugging Face model could not be installed: {progress.Error}");
                    break;
                }
                await Task.Delay(1000);
            }
            log($"    Hugging Face model {started.ModelId}: {downloads.Get(started.ModelId)?.State ?? "installed"}");
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException)
        {
            log($"    the Hugging Face model could not be installed: {ex.Message}");
        }
    }

    private async Task CaptureFeaturesAsync(IPage page, DocsVariant variant)
    {
        if (!featuresLiveCaptured)
        {
            featuresLiveCaptured = true;
            await CaptureFeaturesLiveAsync(page);
        }
        // Both wait up to a minute for their card: skipped when --only asks for neither (a run of other screenshots lost four minutes
        // per language to them).
        if (shots.Wanted("embeddings/catalog-compatibility"))
            await GuardAsync($"embeddings/catalog-compatibility [{variant}]", () => CaptureCatalogCompatibilityAsync(page, variant));
        string[] huggingFace = ["embeddings/hf-installed", "embeddings/hf-search", "embeddings/hf-check-ok", "embeddings/hf-check-incompatible", "embeddings/hf-unusable"];
        if (StandIns.Available && huggingFace.Any(shots.Wanted)) await CaptureHuggingFaceAsync(page, variant);
        await CaptureSecurityReleaseAsync(page, variant);
        await CaptureNewForYouAsync(page, variant);
        // One variant at a time, outside the live states captured in all four variants at once (the stand-ins are global), and last: a
        // state that does not appear costs nothing else.
        if (HardwareHints.Any(h => shots.Wanted(h.Name)))
            await GuardAsync($"embeddings hardware hints [{variant}]", () => CaptureHardwareHintsAsync(page, variant));
    }

    // ------------------------------------------------------------------ live states (one indexing run, all four variants)

    /// <summary>
    /// A full rebuild of <see cref="FeaturesRebuildProject"/>, captured in all four variants while it embeds: the Hardware tab with its live
    /// usage, the catalog card's live usage and the Indexing page's "All running indexing". A variant whose state is gone keeps its previous
    /// captures. The run is awaited before anything else is captured.
    /// </summary>
    private async Task CaptureFeaturesLiveAsync(IPage page)
    {
        var browser = page.Context.Browser ?? throw new InvalidOperationException("The page has no browser.");
        var state = await page.Context.StorageStateAsync();
        var pages = new Dictionary<DocsVariant, IPage>();
        var contexts = new List<IBrowserContext>();
        Guid runId = default, secondRunId = default;
        try
        {
            foreach (var variant in DocsVariant.All)
            {
                var context = await NewContextAsync(browser, variant, state);
                contexts.Add(context);
                pages[variant] = await context.NewPageAsync();
            }
            log($"  full rebuilds of {FeaturesRebuildProject} and {FeaturesSecondProject} (live usage)");
            var coordinator = host.Services.GetRequiredService<IIndexingCoordinator>();
            runId = (await coordinator.EnqueueAsync(FeaturesRebuildProject, IndexTrigger.Manual, true, DocsScenario.AdminDisplayName)).Id;
            secondRunId = (await coordinator.EnqueueAsync(FeaturesSecondProject, IndexTrigger.Manual, true, DocsScenario.AdminDisplayName)).Id;
            var card = $"[data-testid=model-entry][data-model='{FeaturesCatalogModel}']";

            // All four variants at once, the short-lived states first: all running indexing, the card's live usage, then the Hardware tab.
            await Task.WhenAll(pages.Select(async p =>
            {
                var (variant, live) = (p.Key, p.Value);
                try
                {
                    await GotoAsync(live, "/indexing");
                    await live.Locator("[data-testid=indexing-overall][data-running=true]").WaitForAsync(new() { Timeout = 120_000 });
                    await live.WaitForTimeoutAsync(1200);
                    await DetailAsync(live, variant, "indexing/all-running", "[data-testid=indexing-now]", new Regions
                    {
                        { "overall", "[data-testid=indexing-overall] .ci-lio-bar" },
                        { "overall-text", "[data-testid=indexing-overall-text]" },
                        { "run", "[data-testid=index-progress] .ci-progress-line" },
                    });
                }
                catch (TimeoutException) { log($"    indexing/all-running [{variant}]: no run in progress; the previous capture is kept"); }

                try
                {
                    // The full live block is on the Hardware tab (the catalog card shows one live line and links there).
                    await GotoAsync(live, "/admin/models?tab=hardware");
                    const string block = "[data-testid=embedding-live-usage] [data-testid=live-usage][data-state=indexing]";
                    await live.Locator($"{block} [data-testid=live-usage-progress][data-running=true]").First.WaitForAsync(new() { Timeout = 120_000 });
                    await SettleAsync(live);
                    await DetailAsync(live, variant, "embeddings/live-usage", $"{block} >> nth=0", new Regions
                    {
                        { "activity", "[data-testid=live-usage-activity]" },
                        { "device", "union:[data-testid=live-usage-gpu], [data-testid=live-usage-cpu]" },
                        { "memory", "[data-testid=live-usage-memory]" },
                        { "projects", "[data-testid=live-usage-projects]" },
                        { "progress", "[data-testid=live-usage-progress]" },
                    }, pad: PanelPad);
                }
                catch (TimeoutException) { log($"    embeddings/live-usage [{variant}]: nothing embedding; the previous capture is kept"); }

                try
                {
                    await GotoAsync(live, "/admin/models?tab=hardware");
                    await live.Locator("[data-testid=embedding-live-usage] [data-testid=live-usage-progress][data-running=true]").First
                        .WaitForAsync(new() { Timeout = 120_000 });
                    await SettleAsync(live);
                    await PageAsync(live, variant, "embeddings/hardware", "/admin/models?tab=hardware", new Regions
                    {
                        { "gpus", "[data-ui-id='admin.models.hardware-tab.gpus']" },
                        { "default", "[data-testid=embedding-default-device]" },
                        { "profiles", "[data-testid=embedding-hardware-profiles]" },
                        { "live", "[data-testid=embedding-live-usage]" },
                        { "speeds", "[data-testid=embedding-speed-profiles]" },
                    }, until: "[data-testid=embedding-speed-profiles]", below: 40);
                }
                catch (TimeoutException) { log($"    embeddings/hardware [{variant}]: nothing embedding; the previous capture is kept"); }
            }));
        }
        catch (TimeoutException)
        {
            log("    the rebuild ended before its live usage could be captured; the previous captures are kept");
        }
        finally
        {
            foreach (var context in contexts) await context.DisposeAsync();
        }
        if (runId != default) await UserGuideWaitForRunAsync(runId, TimeSpan.FromMinutes(30));
        if (secondRunId != default) await UserGuideWaitForRunAsync(secondRunId, TimeSpan.FromMinutes(30));
    }

    // ------------------------------------------------------------------ hardware hints of the Hardware tab (stand-in hardware)

    /// <summary>The hints of the Hardware tab that depend on the machine: each screenshot with its own state of <see cref="DocsAcceleratorHints"/>.</summary>
    private static readonly (DocsAcceleratorHints.Hint Hint, string Name, string Id)[] HardwareHints =
    [
        (DocsAcceleratorHints.Hint.VulkanDriver, "embeddings/vulkan-driver", "vulkan-driver"),
        (DocsAcceleratorHints.Hint.NvidiaVulkan, "embeddings/nvidia-vulkan", "vulkan-driver.nvidia"),
        (DocsAcceleratorHints.Hint.AccelerationPack, "embeddings/accelerators", "accelerators"),
        (DocsAcceleratorHints.Hint.Calibration, "embeddings/calibration", "calibration"),
    ];

    /// <summary>
    /// The Vulkan driver instructions, the NVIDIA diagnosis, the acceleration pack suggestion and the automatic placement's measurement of the
    /// Hardware tab, one state at a time (<see cref="DocsAcceleratorHints"/>, read when the tab loads its overview). A state that does not
    /// appear fails its screenshot.
    /// </summary>
    private async Task CaptureHardwareHintsAsync(IPage page, DocsVariant variant)
    {
        try
        {
            foreach (var (hint, name, id) in HardwareHints)
            {
                if (!shots.Wanted(name) || !variant.Takes(name)) continue;
                // The measurement belongs to a loaded model.
                if (hint == DocsAcceleratorHints.Hint.Calibration) await LoadDefaultEmbeddingModelAsync();
                DocsAcceleratorHints.Shown = hint;
                await GotoAsync(page, "/admin/models?tab=hardware");
                var selector = $"[data-ui-id='admin.models.hardware-tab.{id}'] >> nth=0";
                await page.Locator(selector).WaitForAsync();
                await DetailAsync(page, variant, name, selector);
            }
        }
        finally
        {
            DocsAcceleratorHints.Shown = DocsAcceleratorHints.Hint.None;
        }
        await GotoAsync(page, "/admin/models?tab=hardware");
    }

    /// <summary>Loads the default embedding profile's model as "Load now" does (a short test embedding).</summary>
    private Task LoadDefaultEmbeddingModelAsync() => host.WithScopeAsync(async sp =>
    {
        var profile = await sp.GetRequiredService<ContextIndex.Core.Settings.IEmbeddingProfileStore>().GetDefaultAsync()
                      ?? throw new InvalidOperationException("The installation has no default embedding profile.");
        var provider = await sp.GetRequiredService<EmbeddingService>().GetProviderAsync(profile.Id, CancellationToken.None)
                       ?? throw new InvalidOperationException($"The embedding profile {profile.Id} is disabled or missing.");
        await provider.EmbedAsync(["ContextIndex embedding test"], ContextIndex.Core.Plugins.EmbeddingPurpose.Query, CancellationToken.None);
    });

    // ------------------------------------------------------------------ catalog card: compatibility and expected speed

    private async Task CaptureCatalogCompatibilityAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/models?tab=models");
        var card = $"[data-testid=model-entry][data-model='{FeaturesCatalogModel}']";
        await page.Locator($"{card} [data-testid=model-compatibility]").WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);
        await DetailAsync(page, variant, "embeddings/catalog-compatibility", card, new Regions
        {
            { "cpu", $"[data-testid=model-compatibility-cpu]" },
            { "gpu", $"union:[data-testid=model-compatibility-gpu], [data-testid=model-compatibility-no-gpu]" },
            { "default", "[data-testid=model-compatibility-default]" },
            { "speed", "[data-testid=model-speed-summary]" },
            { "confidence", "[data-testid=model-speed-summary-confidence]" },
        }, focus: true);
    }

    // ------------------------------------------------------------------ Hugging Face embedding models

    private async Task CaptureHuggingFaceAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/models?tab=models");
        var section = page.Locator("[data-testid=hf-emb]");
        await section.WaitForAsync(new() { Timeout = 60_000 });

        // The installed model (the section, before the search opens).
        if (await page.Locator("[data-testid=hf-emb-installed-model]").CountAsync() > 0)
        {
            await SettleAsync(page);
            await DetailAsync(page, variant, "embeddings/hf-installed", "[data-testid=hf-emb]", new Regions
            {
                { "model", "[data-testid=hf-emb-installed-model] .ci-hfe-model-name" },
                { "facts", "[data-testid=hf-emb-installed-facts]" },
                { "use", "[data-testid=hf-emb-use]" },
                { "delete", "[data-testid=hf-emb-delete]" },
                { "search", "[data-testid=hf-emb-open]" },
            });
        }
        else
        {
            log($"    embeddings/hf-installed [{variant}]: no Hugging Face model is installed; the previous capture is kept");
        }

        // The search with its results.
        await page.Locator("[data-testid=hf-emb-open]").ClickAsync();
        var dialog = page.Locator("[data-testid=hf-emb-dialog]");
        await dialog.WaitForAsync();
        await page.Locator("[data-testid=hf-emb-query]").FillAsync(DocsStandIns.SearchQuery);
        await page.Locator("[data-testid=hf-emb-search]").ClickAsync();
        await page.Locator("[data-testid=hf-emb-hit]").First.WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);
        await DetailAsync(page, variant, "embeddings/hf-search", "[data-testid=hf-emb-dialog]", new Regions
        {
            { "query", "[data-testid=hf-emb-form] .ci-cluster:has([data-testid=hf-emb-search]), [data-testid=hf-emb-query]" },
            { "filters", "[data-testid=hf-emb-filters] > summary" },
            { "count", "[data-testid=hf-emb-count]" },
            { "hit", $"[data-testid=hf-emb-hit][data-repo='{DocsStandIns.CompatibleRepository}']" },
            { "check", $"[data-testid=hf-emb-hit][data-repo='{DocsStandIns.CompatibleRepository}'] [data-testid=hf-emb-check-button]" },
        });

        await page.Locator("[data-testid=hf-emb-filters] > summary").ClickAsync();
        var unusableFilter = page.Locator("[data-ui-id='admin.models.models-tab.huggingface.search-dialog.show-unusable']");
        await unusableFilter.CheckAsync();
        var unusable = page.Locator($"[data-testid=hf-emb-hit][data-repo='{DocsStandIns.BaseRepository}']");
        await unusable.WaitForAsync();
        await SettleAsync(page);
        await DetailAsync(page, variant, "embeddings/hf-unusable", "[data-testid=hf-emb-dialog]", new Regions
        {
            { "filter", "[data-ui-id='admin.models.models-tab.huggingface.search-dialog.show-unusable']" },
            { "reason", "[data-ui-id='admin.models.models-tab.huggingface.search-dialog.unusable-reason']" },
            { "request", "[data-ui-id='admin.models.models-tab.huggingface.support-request']" },
        });
        await unusableFilter.UncheckAsync();
        await unusable.WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await page.Locator("[data-testid=hf-emb-filters] > summary").ClickAsync();

        // The check of the compatible repository, then of the incompatible one (each capture call names its screenshot literally, so
        // the media tool maps the call to it).
        var checkRegions = new Regions
        {
            { "facts", "[data-testid=hf-emb-facts]" },
            { "file", "[data-testid=hf-emb-file]" },
            { "verdict", "[data-testid=hf-emb-verdict]" },
            { "checks", "[data-testid=hf-emb-checks]" },
            { "download", "[data-testid=hf-emb-download-button]" },
        };
        async Task<bool> OpenCheckAsync(string repository, string shot)
        {
            var hit = page.Locator($"[data-testid=hf-emb-hit][data-repo='{repository}']");
            if (await hit.CountAsync() == 0)
            {
                log($"    {shot} [{variant}]: {repository} is not among the results; the previous capture is kept");
                return false;
            }
            await hit.Locator("[data-testid=hf-emb-check-button]").ClickAsync();
            await page.Locator("[data-testid=hf-emb-verdict]").WaitForAsync(new() { Timeout = 120_000 });
            await SettleAsync(page);
            return true;
        }
        async Task BackToResultsAsync()
        {
            await page.Locator("[data-testid=hf-emb-back]").ClickAsync();
            await page.Locator("[data-testid=hf-emb-hit]").First.WaitForAsync();
        }
        if (await OpenCheckAsync(DocsStandIns.CompatibleRepository, "embeddings/hf-check-ok"))
        {
            await DetailAsync(page, variant, "embeddings/hf-check-ok", "[data-testid=hf-emb-dialog]", checkRegions, focus: true);
            await BackToResultsAsync();
        }
        if (await OpenCheckAsync(DocsStandIns.IncompatibleRepository, "embeddings/hf-check-incompatible"))
        {
            checkRegions.Add("request", "[data-ui-id='admin.models.models-tab.huggingface.support-request']");
            await DetailAsync(page, variant, "embeddings/hf-check-incompatible", "[data-testid=hf-emb-dialog]", checkRegions, focus: true);
            await BackToResultsAsync();
        }
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForTimeoutAsync(300);
    }

    // ------------------------------------------------------------------ Updates: a security release

    /// <summary>
    /// The update notification in the bell with "Turn off update notifications" and the line on how to turn them on again
    /// (docs-site/docs/administration/updates.mdx, "Turning off update notifications"). Only looked at: the button is not pressed.
    /// </summary>
    private async Task CaptureUpdateNotificationTurnOffAsync(IPage page, DocsVariant variant)
    {
        await page.Locator("[data-testid=notification-bell]").ClickAsync();
        var drawer = page.Locator("[data-testid=notification-drawer]");
        var item = drawer.Locator("[data-testid=notification-item]:has([data-ui-id='layout.top-bar.notifications.panel.update-turn-off'])").First;
        try
        {
            await item.WaitForAsync(new() { Timeout = 10_000 });
        }
        catch (TimeoutException)
        {
            log($"    updates/notification-turn-off [{variant}]: no update notification in the bell; the previous capture is kept");
            await page.Keyboard.PressAsync("Escape");
            return;
        }
        await page.WaitForTimeoutAsync(500);
        await DetailAsync(page, variant, "updates/notification-turn-off",
            "[data-testid=notification-item]:has([data-ui-id='layout.top-bar.notifications.panel.update-turn-off'])", new Regions
            {
                { "turn-off", "[data-ui-id='layout.top-bar.notifications.panel.update-turn-off']" },
                { "hint", "[data-testid=notification-update-turn-off-hint]" },
            });
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForTimeoutAsync(300);
    }

    private async Task CaptureSecurityReleaseAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/updates?tab=available");
        if (await page.Locator("[data-testid=update-security]").CountAsync() == 0)
        {
            log($"    updates/security-release [{variant}]: no security release (the update check against the local feed failed); the previous capture is kept");
            return;
        }
        await SettleAsync(page);
        await PageAsync(page, variant, "updates/security-release", "/admin/updates", new Regions
        {
            { "bell", "[data-testid=notification-bell]" },
            { "security", "[data-testid=update-security]" },
            { "latest", "[data-testid=update-latest]" },
            { "installed", "[data-ui-id='admin.updates.tab.current']" },
        }, until: "section:has([data-testid=update-check])", below: 40, fade: true);
        await CaptureUpdateNotificationTurnOffAsync(page, variant);
        // "Install from the application" (docs-site/docs/administration/updates.mdx, "When a server cannot install by itself"): the showcase runs
        // from a build output, so the panel shows why this server cannot install the release itself and the manual commands.
        if (await page.Locator("[data-ui-id='admin.updates.upgrade.install']").CountAsync() > 0)
            await DetailAsync(page, variant, "updates/install", "[data-ui-id='admin.updates.upgrade.install']", new Regions
            {
                { "reasons", "[data-ui-id='admin.updates.upgrade.install.blocked']" },
                { "commands", "[data-ui-id='admin.updates.upgrade.manual-commands']" },
            });
        await CaptureContainerUpgradeAsync(page, variant);
        await CapturePackageUpgradeAsync(page, variant);
    }

    /// <summary>
    /// The same section in a container ("Updating a container" of docs-site/docs/administration/updates.mdx): the Compose and docker commands
    /// and the downgrade warning. The showcase runs from a build output, so this process reads as a container (DOTNET_RUNNING_IN_CONTAINER,
    /// evaluated on every status read) for this one page load only.
    /// </summary>
    private async Task CaptureContainerUpgradeAsync(IPage page, DocsVariant variant)
    {
        const string containerVariable = "DOTNET_RUNNING_IN_CONTAINER";
        var before = Environment.GetEnvironmentVariable(containerVariable);
        Environment.SetEnvironmentVariable(containerVariable, "true");
        try
        {
            await GotoAsync(page, "/admin/updates?tab=available");
            if (await page.Locator("[data-ui-id='admin.updates.upgrade.container']").CountAsync() == 0)
            {
                log($"    updates/container [{variant}]: no newer release in the last check; the previous capture is kept");
                return;
            }
            await SettleAsync(page);
            await DetailAsync(page, variant, "updates/container", "[data-ui-id='admin.updates.upgrade.container']", new Regions
            {
                { "compose", "[data-testid=update-command-compose]" },
                { "downgrade", "[data-testid=update-container-downgrade]" },
                { "docs", "[data-testid=update-container-docs]" },
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable(containerVariable, before);
        }
    }

    /// <summary>
    /// The same section in an installation made by an installer package ("Upgrading" of docs-site/docs/administration/updates.mdx): the package
    /// manager's commands. The showcase is no package installation, so the marker is set for this one page load only.
    /// </summary>
    private async Task CapturePackageUpgradeAsync(IPage page, DocsVariant variant)
    {
        var before = ContextIndex.Infrastructure.Updates.PackageInstall.Current;
        ContextIndex.Infrastructure.Updates.PackageInstall.Current = ContextIndex.Infrastructure.Updates.PackageInstall.Deb;
        try
        {
            await GotoAsync(page, "/admin/updates?tab=available");
            if (await page.Locator("[data-ui-id='admin.updates.upgrade.package']").CountAsync() == 0)
            {
                log($"    updates/package [{variant}]: no newer release in the last check; the previous capture is kept");
                return;
            }
            await SettleAsync(page);
            await DetailAsync(page, variant, "updates/package", "[data-ui-id='admin.updates.upgrade.package']", new Regions
            {
                { "release", "[data-testid=update-package-release]" },
                { "commands", "[data-testid=update-command-deb]" },
                { "docs", "[data-testid=update-package-docs]" },
            });
        }
        finally
        {
            ContextIndex.Infrastructure.Updates.PackageInstall.Current = before;
        }
    }

    // ------------------------------------------------------------------ release notes: new since the last visit

    /// <summary>
    /// The administrator last saw the notes of <see cref="FeaturesSeenVersion"/> (stored through the product's release notes store): the page
    /// then marks what is new since. Opening the page records the installed version again, so the state is set before every variant.
    /// </summary>
    private async Task CaptureNewForYouAsync(IPage page, DocsVariant variant)
    {
        await host.WithScopeAsync(async sp =>
            await sp.GetRequiredService<IReleaseNotesSeenStore>().MarkSeenAsync(scope.UserId!, FeaturesSeenVersion, CancellationToken.None));
        await GotoAsync(page, "/release-notes");
        if (await page.Locator("[data-testid=rn-new-since]").CountAsync() == 0)
        {
            log($"    release-notes/new-for-you [{variant}]: nothing is new since {FeaturesSeenVersion}; the previous capture is kept");
            return;
        }
        await SettleAsync(page);
        await PageAsync(page, variant, "release-notes/new-for-you", "/release-notes", new Regions
        {
            { "new-since", "[data-testid=rn-new-since]" },
            { "installed", "[data-testid=rn-installed]" },
            { "filters", "[data-testid=rn-filters]" },
            { "new-for-you", "[data-testid=rn-new-for-you] >> nth=0" },
        }, until: "[data-testid=rn-highlights] >> nth=0", below: 40, fade: true);
    }
}
