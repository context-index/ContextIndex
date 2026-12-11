// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

// Indexing jobs, reports, my usage, my notifications, models and embeddings, model performance.
public sealed partial class DocsPartC
{
    /// <summary>The project whose full rebuild is shown while it runs ("Indexing now") and afterwards on its run page.</summary>
    private const string LiveRebuildProject = "openiddict-core";

    /// <summary>The catalog model downloaded while the screenshot of a running download is taken (about 252 MB, once per run).</summary>
    private const string LiveDownloadModel = ModelCatalog.Fp16ModelId;

    /// <summary>The longest the running download is waited for (capture and completion together).</summary>
    private static readonly TimeSpan LiveDownloadLimit = TimeSpan.FromMinutes(10);

    private Guid userGuideRebuildRunId;
    private bool userGuideLiveCaptured;

    /// <summary>
    /// A second round of real runs (an incremental run of every project and a full rebuild of Spring PetClinic, requested by the
    /// administrator), a disabled Ollama profile next to the default profile, and the administrator's quiet hours.
    /// </summary>
    private async Task SeedUserGuideAsync()
    {
        var coordinator = host.Services.GetRequiredService<IIndexingCoordinator>();
        foreach (var repo in RealRepositories.All)
            await UserGuideRunAndWaitAsync(coordinator, repo.Id, fullRebuild: false);
        await UserGuideRunAndWaitAsync(coordinator, "spring-petclinic", fullRebuild: true);

        await host.WithScopeAsync(async sp =>
        {
            // A server-based profile as an administrator would add it for a GPU server; disabled, so nothing is ever sent to it.
            await sp.GetRequiredService<IEmbeddingProfileStore>().SaveAsync(new EmbeddingProfile
            {
                Id = "ollama-bge-m3", DisplayName = "Ollama · bge-m3 (GPU server)", Provider = "ollama", Model = "bge-m3", Dimensions = 0,
                Endpoint = "http://localhost:11434", MaxInputTokens = 8192, BatchSize = 16, Enabled = false,
            });
            await sp.GetRequiredService<MyNotificationsService>().SaveSettingsAsync(scope, new MySettingsUpdate
            {
                QuietHoursStart = 22 * 60, QuietHoursEnd = 7 * 60,
                TimeZoneId = OperatingSystem.IsWindows() ? "W. Europe Standard Time" : "Europe/Zurich",
            }, CancellationToken.None);
        });
        host.Services.GetRequiredService<IEmbeddingService>().Invalidate();
    }

    private async Task<Guid> UserGuideRunAndWaitAsync(IIndexingCoordinator coordinator, string projectId, bool fullRebuild)
    {
        var run = await coordinator.EnqueueAsync(projectId, IndexTrigger.Manual, fullRebuild, DocsScenario.AdminDisplayName);
        await UserGuideWaitForRunAsync(run.Id, TimeSpan.FromMinutes(30));
        return run.Id;
    }

    private async Task<IndexRun> UserGuideWaitForRunAsync(Guid runId, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var current = await host.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().FirstAsync(r => r.Id == runId));
            if (current.Status is not (IndexRunStatus.Queued or IndexRunStatus.Running))
            {
                log($"    run of {current.ProjectId}{(current.FullRebuild ? " (full rebuild)" : "")}: {current.Status}");
                return current;
            }
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Indexing run {runId} did not finish within {timeout}.");
            await Task.Delay(250);
        }
    }

    private async Task CaptureUserGuideAsync(IPage page, DocsVariant variant)
    {
        if (!userGuideLiveCaptured)
        {
            userGuideLiveCaptured = true;
            await CaptureUserGuideLiveStatesAsync(page);
        }
        await CaptureIndexingJobsAsync(page, variant);
        await CaptureReportsPageAsync(page, variant);
        await CaptureMyUsagePageAsync(page, variant);
        await CaptureMyNotificationsPageAsync(page, variant);
        await CaptureEmbeddingModelsAsync(page, variant);
        await CaptureModelPerformancePageAsync(page, variant);
    }

    /// <summary>
    /// States that last only a while, taken in all four variants at once: a running full rebuild ("Indexing now") and a running model
    /// download. The rebuild is awaited, the download at most ten minutes, before anything else is captured, so the variants show the same
    /// state afterwards.
    /// </summary>
    private async Task CaptureUserGuideLiveStatesAsync(IPage page)
    {
        var browser = page.Context.Browser ?? throw new InvalidOperationException("The page has no browser.");
        var state = await page.Context.StorageStateAsync();
        var pages = new Dictionary<DocsVariant, IPage>();
        var contexts = new List<IBrowserContext>();
        try
        {
            foreach (var variant in DocsVariant.All)
            {
                var context = await NewContextAsync(browser, variant, state);
                contexts.Add(context);
                pages[variant] = await context.NewPageAsync();
            }

            log("  full rebuild of OpenIddict (Indexing now)");
            var coordinator = host.Services.GetRequiredService<IIndexingCoordinator>();
            // A few files through, then the rebuild waits until every variant has its progress (released below).
            liveGate.HoldAfter(20);
            userGuideRebuildRunId = (await coordinator.EnqueueAsync(LiveRebuildProject, IndexTrigger.Manual, true, DocsScenario.AdminDisplayName)).Id;
            try
            {
                await Task.WhenAll(pages.Select(async p =>
                {
                    await GotoAsync(p.Value, "/indexing");
                    await p.Value.Locator("[data-testid=indexing-now] [data-testid=index-progress]").WaitForAsync(new() { Timeout = 120_000 });
                }));
                await Task.Delay(1500);
                // The progress of all four variants first, while the rebuild is surely running; the pages afterwards.
                foreach (var (variant, livePage) in pages)
                {
                    if (await livePage.Locator("[data-testid=indexing-now] [data-testid=index-progress]:not(.is-finished)").CountAsync() == 0)
                    {
                        log($"    indexing/now [{variant}]: the rebuild finished before this variant; its previous capture is kept");
                        continue;
                    }
                    // The summary of all runs beside its bar, as in English (Greek wraps it onto a line of its own, just above the run).
                    var window = await shots.FitRowAsync(livePage, "[data-testid=indexing-overall] .ci-lio-label", "[data-testid=indexing-overall-text]", "indexing/now");
                    await DetailAsync(livePage, variant, "indexing/now", "[data-testid=indexing-now]", new Regions
                    {
                        { "project", ".ci-progress-project" },
                        { "phase", ".ci-progress-line > .ci-progress-phase" },
                        { "counts", ".ci-progress-counts" },
                        { "percent", ".ci-progress-percent" },
                        { "cancel", "[data-ui-id='indexing.indexing-now.cancel']" },
                    });
                    await DocsShots.RestoreWindowAsync(livePage, window);
                }
                foreach (var (variant, livePage) in pages)
                {
                    await PageAsync(livePage, variant, "indexing/page", "/indexing", new Regions
                    {
                        { "now", "[data-testid=indexing-now]" },
                        { "status", "[data-testid=project-status-table]" },
                        { "history", "[data-testid=run-history]" },
                        { "diagnostics", "[data-testid=diagnostics-section]" },
                    });
                }
            }
            catch (TimeoutException)
            {
                log("    the rebuild finished before its progress could be captured");
            }
            finally
            {
                liveGate.Release();
            }
            await UserGuideWaitForRunAsync(userGuideRebuildRunId, TimeSpan.FromMinutes(30));

            await CaptureUserGuideDownloadAsync(pages);
        }
        finally
        {
            liveGate.Release();
            foreach (var context in contexts) await context.DisposeAsync();
        }
    }

    /// <summary>
    /// A running download of a catalog model (the progress on its card), in all four variants. Skipped with a log line when the model is
    /// already installed or the download cannot start or fails; never waits more than <see cref="LiveDownloadLimit"/> in total.
    /// </summary>
    private async Task CaptureUserGuideDownloadAsync(Dictionary<DocsVariant, IPage> pages)
    {
        log($"  downloading {LiveDownloadModel} (Models & Embeddings)");
        var downloads = host.Services.GetRequiredService<ModelDownloadService>();
        if (downloads.GetState(LiveDownloadModel).Installed)
        {
            log("    already installed: no screenshot of a running download");
            return;
        }
        var deadline = DateTime.UtcNow + LiveDownloadLimit;
        try
        {
            if (!downloads.StartDownload(LiveDownloadModel))
            {
                log("    the download did not start: no screenshot of a running download");
                return;
            }
            var card = $"[data-testid=model-entry][data-model='{LiveDownloadModel}']";
            try
            {
                await Task.WhenAll(pages.Select(async p =>
                {
                    await GotoAsync(p.Value, "/admin/models");
                    await p.Value.Locator($"{card} [role=progressbar]").WaitForAsync(new() { Timeout = 60_000 });
                }));
                await Task.Delay(1200);
                if (downloads.GetState(LiveDownloadModel) is { Downloading: true })
                    foreach (var (variant, livePage) in pages)
                        await DetailAsync(livePage, variant, "embeddings/downloading", card, new Regions
                        {
                            { "state", ".ci-cluster-end > .ci-status" },
                            { "progress", "[role=progressbar]" },
                        });
                else
                    log("    the download ended before its progress could be captured");
            }
            catch (TimeoutException)
            {
                log("    the download finished (or failed) before its progress could be captured");
            }
            while (downloads.GetState(LiveDownloadModel) is { Downloading: true } && DateTime.UtcNow < deadline) await Task.Delay(1000);
            var final = downloads.GetState(LiveDownloadModel);
            log(final.Installed ? "    download: installed"
                : final.Downloading ? $"    download: not finished after {LiveDownloadLimit.TotalMinutes:0} minutes; continuing (it goes on in the background)"
                : $"    download failed: {final.Error ?? "unknown error"}; continuing");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log($"    download skipped: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ indexing jobs

    private async Task CaptureIndexingJobsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/indexing");
        await DetailAsync(page, variant, "indexing/run-filters", "[data-testid=run-filters]", new Regions
        {
            { "status", ":scope > :nth-child(1)" },
            { "trigger", ":scope > :nth-child(2)" },
            { "kind", ":scope > :nth-child(3)" },
            { "from", ":scope > :nth-child(4)" },
            { "to", ":scope > :nth-child(5)" },
            { "file", ":scope > :nth-child(6)" },
            { "apply", ":scope > :nth-child(7)" },
        }, pad: PanelPad);
        await DetailAsync(page, variant, "indexing/runs", "[data-testid=runs-table]", new Regions
        {
            { "status", "tbody tr:first-child td:first-child" },
            { "counts", "tbody tr:first-child td:nth-child(6)" },
            { "log", "tbody tr:first-child [data-testid=run-log-link]" },
            { "diagnostics", "tbody tr:first-child button[aria-pressed]" },
        });

        // The diagnostics of one run: eShop's first run skipped generated files (recorded as Info).
        await GotoAsync(page, "/indexing?project=eshop");
        await page.Locator("[data-testid=runs-table] tbody tr:last-child button[aria-pressed]").ClickAsync();
        await page.Locator("[data-testid=diagnostics-table] tbody tr").First.WaitForAsync();
        await SettleAsync(page);
        await DetailAsync(page, variant, "indexing/diagnostics", "[data-testid=diagnostics-section]", new Regions
        {
            { "filters", ".ci-diag-filters" },
            { "run", ".ci-diag-run" },
            { "table", "[data-testid=diagnostics-table]" },
        });

        // The finished full rebuild of OpenIddict: the run page with its timings and its log.
        if (userGuideRebuildRunId != Guid.Empty)
        {
            await GotoAsync(page, $"/indexing/runs/{userGuideRebuildRunId:D}");
            await page.Locator("[data-testid=run-log-table] tbody tr").First.WaitForAsync();
            await SettleAsync(page);
            await PageAsync(page, variant, "indexing/run", "/indexing/runs/…", new Regions
            {
                { "header", ".ci-page-header-text .ci-cluster" },
                { "metrics", "[data-testid=run-metrics]" },
                { "timings", "[data-testid=phase-timings]" },
                { "results", "[data-testid=run-results]" },
                { "log", "[data-testid=log-filters]" },
            }, until: "[data-testid=log-filters]", below: 260, fade: true);
            await DetailAsync(page, variant, "indexing/run-log", "[data-testid=run-log]", new Regions
            {
                { "export", ".ci-section-actions" },
                { "level", "[data-testid=log-filters] > :nth-child(1)" },
                { "stage", "[data-testid=log-filters] > :nth-child(2)" },
                { "file", "[data-testid=log-filters] > :nth-child(3)" },
                { "text", "[data-testid=log-filters] > :nth-child(4)" },
                { "order", "[data-testid=log-filters] > :nth-child(5)" },
                { "entry", "[data-testid=run-log-table] tbody tr:first-child" },
            }, focus: true);
        }
    }

    // ------------------------------------------------------------------ reports

    private async Task CaptureReportsPageAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/reports?tab=search");
        await page.Locator("#searches").WaitForAsync();
        await PageAsync(page, variant, "reports/page", "/reports", new Regions
        {
            { "export", ".ci-page-header-actions" },
            { "filters", ".ci-page > .ci-card" },
            { "tiles", "#reports-panel .ci-grid" },
            { "searches", "#searches" },
        });
        await DetailAsync(page, variant, "reports/tiles", "#reports-panel .ci-grid", pad: PanelPad);
        await page.Locator("[data-ui-id='reports.tab.search']").ClickAsync();
        await DetailAsync(page, variant, "reports/tab-search", "[role=tabpanel][aria-labelledby='reports-search']");
        await page.Locator("[data-ui-id='reports.tab.indexing']").ClickAsync();
        await DetailAsync(page, variant, "reports/tab-indexing", "[role=tabpanel][aria-labelledby='reports-indexing']");
        await page.Locator("[data-ui-id='reports.tab.knowledge']").ClickAsync();
        await DetailAsync(page, variant, "reports/tab-knowledge", "[role=tabpanel][aria-labelledby='reports-knowledge']");
        await page.Locator("[data-ui-id='reports.tab.api-mcp']").ClickAsync();
        await DetailAsync(page, variant, "reports/tab-api-mcp", "[role=tabpanel][aria-labelledby='reports-api-mcp']");
    }

    // ------------------------------------------------------------------ my usage

    private async Task CaptureMyUsagePageAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/account/usage");
        await page.Locator("[data-testid=chat-usage-totals]").WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "my-usage/page", "/account/usage", new Regions
        {
            { "export", "[data-testid=my-usage-export]" },
            { "range", "[data-testid=my-usage-filters]" },
            { "tabs", ".ci-tabset > [role=tablist]" },
            { "totals", "[data-testid=chat-usage-totals]" },
            { "charts", "[data-testid=chat-usage-chart]" },
        }, until: "[data-testid=chat-usage-chart]", below: 340, fade: true);

        // The custom range of the time range picker.
        await page.Locator("[data-testid=time-range-presets] button").Last.ClickAsync();
        await page.Locator("[data-testid=time-range-custom]").WaitForAsync();
        await SettleAsync(page);
        await DetailAsync(page, variant, "my-usage/range", "[data-testid=my-usage-filters]", new Regions
        {
            { "presets", "[data-testid=time-range-presets]" },
            { "from", ".ci-field:has([data-testid=time-range-from])" },
            { "until", ".ci-field:has([data-testid=time-range-to])" },
            { "apply", ".ci-range-actions" },
        }, pad: PanelPad);

        await GotoAsync(page, "/account/usage");
        await page.Locator(".ci-tabset > [role=tablist] [role=tab]").Nth(1).ClickAsync();
        await page.Locator("[data-testid=my-mcp-usage]").WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "my-usage/mcp", "/account/usage", new Regions
        {
            { "totals", "[data-testid=my-mcp-usage] > .ci-kpis" },
            { "analytics", "[data-testid=request-analytics]" },
            { "clients", "[data-testid=my-mcp-by-client]" },
        });

        // The Tokens tab: the own token analytics.
        await page.Locator(".ci-tabset > [role=tablist] [role=tab]").Nth(2).ClickAsync();
        await page.Locator("[data-testid=my-token-usage]").WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "my-usage/tokens", "/account/usage", new Regions
        {
            { "totals", "[data-testid=my-tokens-totals]" },
            { "chart", "[data-ui-id='account.usage.tokens.summary.per-day']" },
            { "channels", "[data-testid=my-tokens-channels]" },
        });
    }

    // ------------------------------------------------------------------ my notifications

    private async Task CaptureMyNotificationsPageAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/account/notifications");
        await page.Locator("[data-testid=myntf-matrix]").WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "my-notifications/page", "/account/notifications", new Regions
        {
            { "targets", ".ci-page > section.ci-section >> nth=0" },
            { "subscriptions", ".ci-page > section.ci-section >> nth=1" },
            { "quiet", ".ci-page > section.ci-section >> nth=2" },
        });
        await DetailAsync(page, variant, "my-notifications/targets", ".ci-page > section.ci-section >> nth=0", new Regions
        {
            { "email", "[data-testid=myntf-email]" },
            { "telegram", "[data-testid=myntf-telegram]" },
            { "inapp", "[data-testid=myntf-inapp]" },
        });
        await page.Locator("[data-ui-id='account.notifications.subscriptions.matrix.cell']:enabled").First.ClickAsync();
        await DetailAsync(page, variant, "my-notifications/subscription-save-bar", "[data-ui-id='account.notifications.subscriptions.save-bar']");
        await page.Locator("[data-ui-id='account.notifications.subscriptions.save-bar.discard']").ClickAsync();
        await page.Locator("[data-ui-id='account.notifications.subscriptions.save-bar']").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await DetailAsync(page, variant, "my-notifications/matrix", ".ci-page > section.ci-section >> nth=1", new Regions
        {
            { "reset", ".ci-section-actions" },
            { "channels", "[data-testid=myntf-matrix] thead" },
            { "group", "[data-testid=myntf-matrix] tr.ci-myntf-group" },
            { "row", "[data-testid=myntf-row]" },
        }, focus: true);
        await page.Locator("[data-ui-id='account.notifications.quiet-hours.enabled']").ClickAsync();
        await DetailAsync(page, variant, "my-notifications/quiet-save-bar", "[data-ui-id='account.notifications.quiet-hours.save-bar']");
        await page.Locator("[data-ui-id='account.notifications.quiet-hours.save-bar.discard']").ClickAsync();
        await page.Locator("[data-ui-id='account.notifications.quiet-hours.save-bar']").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await DetailAsync(page, variant, "my-notifications/quiet-hours", ".ci-page > section.ci-section >> nth=2", new Regions
        {
            { "enabled", ".ci-form-grid > :nth-child(1)" },
            { "from", ".ci-form-grid > :nth-child(2)" },
            { "until", ".ci-form-grid > :nth-child(3)" },
            { "zone", ".ci-form-grid > :nth-child(4)" },
            { "language", ".ci-form-grid > :nth-child(5)" },
        });
    }

    // ------------------------------------------------------------------ models & embeddings

    private async Task CaptureEmbeddingModelsAsync(IPage page, DocsVariant variant)
    {
        const string defaultCard = $"[data-testid=model-entry][data-model='{ModelCatalog.DefaultModelId}']";
        await GotoAsync(page, "/admin/models?tab=providers");
        await PageAsync(page, variant, "embeddings/tab-providers", "/admin/models?tab=providers", new Regions
        {
            { "tab", "[data-ui-id='admin.models.tab.providers']" },
        }, until: "[role=tablist]", below: 520, fade: true);
        await GotoAsync(page, "/admin/models?tab=acceleration");
        await PageAsync(page, variant, "embeddings/tab-acceleration", "/admin/models?tab=acceleration", new Regions
        {
            { "tab", "[data-ui-id='admin.models.tab.acceleration']" },
        }, until: "[role=tablist]", below: 520, fade: true);
        await GotoAsync(page, "/admin/models?tab=vector-spaces");
        await PageAsync(page, variant, "embeddings/tab-vector-spaces", "/admin/models?tab=vector-spaces", new Regions
        {
            { "tab", "[data-ui-id='admin.models.tab.vector-spaces']" },
        }, until: "[role=tablist]", below: 520, fade: true);
        await GotoAsync(page, "/admin/models?tab=models");
        await PageAsync(page, variant, "embeddings/tab-models", "/admin/models?tab=models", new Regions
        {
            { "tab", "[data-ui-id='admin.models.tab.models']" },
        }, until: "[role=tablist]", below: 520, fade: true);

        await page.Locator("[data-testid=profile-table] tbody tr").First.WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "embeddings/page", "/admin/models", new Regions
        {
            { "new-profile", ".ci-page-header-actions" },
            { "tabs", ".ci-tabset > [role=tablist]" },
            { "hint", ".ci-tabpanel .ci-callout >> nth=0" },
            { "default-model", defaultCard },
        }, until: "[data-testid=model-entry] >> nth=1", below: 40, fade: true);
        // The card's facts, quality and offline installation are behind "Details": opened for the picture.
        await page.Locator($"{defaultCard} [data-testid=model-details-summary]").ClickAsync();
        await SettleAsync(page);
        await DetailAsync(page, variant, "embeddings/model-card", defaultCard, new Regions
        {
            { "name", "h3.ci-model-name" },
            { "badges", ".ci-model-body > .ci-cluster" },
            { "advice", "[data-testid=model-advice]" },
            { "facts", ".ci-model-details > p.ci-xs >> nth=0" },
            { "measured", "[data-testid=model-measured]" },
            { "actions", ".ci-model-entry > .ci-cluster-end" },
            { "manual", "[data-testid=model-offline-install]" },
        });
        await DetailAsync(page, variant, "embeddings/profiles", "[data-testid=profile-table]", new Regions
        {
            { "profile", "tbody tr:has([data-testid=profile-progress] .ci-stack-xs) td:first-child" },
            { "status", "tbody tr:has([data-testid=profile-progress] .ci-stack-xs) td:nth-child(5)" },
            { "progress", "tbody tr:has([data-testid=profile-progress] .ci-stack-xs) [data-testid=profile-progress]" },
            { "actions", "tbody tr:has([data-testid=profile-progress] .ci-stack-xs) .ci-actions" },
        });

        // The license dialog of a model that requires accepting its license (opened by Download; cancelled, nothing is downloaded).
        await page.Locator($"[data-testid=model-entry][data-model='{ModelCatalog.EmbeddingGemmaId}'] .ci-cluster-end button").First.ClickAsync();
        var license = page.Locator("[data-testid=license-dialog]");
        await license.WaitForAsync();
        await page.WaitForTimeoutAsync(400);
        await DetailAsync(page, variant, "embeddings/license", "[data-testid=license-dialog]", new Regions
        {
            { "terms", ".ci-dialog-body a" },
            { "accept", ".ci-dialog-body label.ci-check" },
            { "download", ".ci-dialog-foot" },
        });
        await license.Locator(".ci-dialog-foot button").First.ClickAsync();
        await license.WaitForAsync(new() { State = WaitForSelectorState.Hidden });

        // "Use this model" for Arctic Embed as the new default: the preview of the affected projects (cancelled, nothing changes).
        await page.Locator($"[data-testid=model-entry][data-model='{ModelCatalog.ArcticEmbedId}'] .ci-cluster-end button").Nth(1).ClickAsync();
        var use = page.Locator("[data-testid=use-model-dialog]");
        await use.WaitForAsync();
        await use.Locator("input[role=switch]").CheckAsync(new() { Force = true });
        await use.Locator("[data-testid=use-model-affected]").WaitForAsync();
        await page.WaitForTimeoutAsync(500);
        await DetailAsync(page, variant, "embeddings/use-model", "[data-testid=use-model-dialog]", new Regions
        {
            { "size", ".ci-field:has(select)" },
            { "default", "label.ci-check:has(input[role=switch])" },
            { "affected", "[data-testid=use-model-affected]" },
            { "estimate", ".ci-dialog-body .ci-callout >> nth=0" },
            { "reembed", "label.ci-check:has(input:not([role=switch]))" },
        });
        await use.Locator(".ci-dialog-foot button").First.ClickAsync();
        await use.WaitForAsync(new() { State = WaitForSelectorState.Hidden });

        // A new profile: the profile editor (cancelled).
        await page.Locator(".ci-page-header-actions button").First.ClickAsync();
        var editor = page.Locator("[data-testid=profile-dialog]");
        await editor.WaitForAsync();
        await page.WaitForTimeoutAsync(400);
        const string grid1 = ".ci-dialog-body .ci-stack > div:nth-of-type(1)";
        const string grid2 = ".ci-dialog-body .ci-stack > div:nth-of-type(2)";
        await DetailAsync(page, variant, "embeddings/profile-editor", "[data-testid=profile-dialog]", new Regions
        {
            { "id", $"{grid1} > :nth-child(1)" },
            { "name", $"{grid1} > :nth-child(2)" },
            { "provider", $"{grid1} > :nth-child(3)" },
            { "model", $"{grid1} > :nth-child(4)" },
            { "dimensions", $"{grid2} > :nth-child(1)" },
            { "tokens", $"{grid2} > :nth-child(2)" },
            { "batch", $"{grid2} > :nth-child(3)" },
            { "revision", $"{grid2} > :nth-child(4)" },
            { "prefixes", $"{grid2} > :nth-child(5)" },
            { "switches", ".ci-dialog-body .ci-cluster-lg" },
        });
        await editor.Locator(".ci-dialog-foot button").First.ClickAsync();
        await editor.WaitForAsync(new() { State = WaitForSelectorState.Hidden });

        // The Projects tab: the embedding model of every project, and the change dialog of one project (cancelled).
        await GotoAsync(page, "/admin/models?tab=projects");
        await page.Locator("[data-testid=project-embedding-row]").First.WaitForAsync();
        await SettleAsync(page);
        await DetailAsync(page, variant, "embeddings/projects", "[data-testid=project-embeddings]", new Regions
        {
            { "search", ".ci-pe-search" },
            { "filter", ".ci-pe-filter" },
            { "actions", ".ci-pe-actions" },
            { "model", "[data-testid=project-embedding-row] td:nth-child(3) >> nth=0" },
            { "progress", "[data-testid=project-embedding-progress] >> nth=0" },
        }, pad: PanelPad);
        await page.Locator("[data-testid=project-embedding-change]").First.ClickAsync();
        var change = page.Locator("[data-testid=project-embedding-dialog]");
        await change.WaitForAsync();
        await page.WaitForTimeoutAsync(400);
        await DetailAsync(page, variant, "embeddings/change-model", "[data-testid=project-embedding-dialog]");
        await change.Locator(".ci-dialog-foot button").First.ClickAsync();
        await change.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
    }

    // ------------------------------------------------------------------ model performance

    private async Task CaptureModelPerformancePageAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/monitoring/models");
        await page.Locator("[data-testid=model-table] tbody tr").First.WaitForAsync();
        await page.Locator("[data-testid=check-availability]").ClickAsync();
        await page.Locator("[data-testid=model-table] tbody tr .ci-status").First.WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);
        await PageAsync(page, variant, "model-performance/page", "/monitoring/models", new Regions
        {
            { "actions", ".ci-page-header-actions" },
            { "tiles", "[data-testid=model-kpis]" },
            { "profiles", "[data-testid=model-table]" },
            { "inactive", "[data-testid=inactive-vectors]" },
        });
    }
}
