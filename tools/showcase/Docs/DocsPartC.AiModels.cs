// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using Microsoft.Playwright;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Local AI models (/admin/ai-models) beyond the live runtime of the models step: the catalog's actions, the license step, the Hugging Face
/// search (answered by <see cref="DocsStandIns"/>, no network) and the sections of the Settings tab. Nothing is saved or downloaded: every
/// change is discarded again.
/// </summary>
public sealed partial class DocsPartC
{
    private async Task CaptureAiModelsAsync(IPage page, DocsVariant variant)
    {
        await GuardAsync($"ai-models catalog [{variant}]", () => CaptureAiModelCatalogAsync(page, variant));
        await GuardAsync($"ai-models search [{variant}]", () => CaptureAiModelSearchAsync(page, variant));
        await GuardAsync($"ai-models settings [{variant}]", () => CaptureAiModelSettingsAsync(page, variant));
    }

    private async Task CaptureAiModelCatalogAsync(IPage page, DocsVariant variant)
    {
        // An installed model that is not the default: "Activate for chat" or "Remove from chat".
        const string other = "[data-testid=ai-catalog-entry].ci-ai-installed:not(:has([data-testid=ai-default-badge]))";
        if (shots.Wanted("ai-models/catalog-activate"))
        {
            await GotoAsync(page, "/admin/ai-models?tab=installed");
            await page.Locator("[data-testid=ai-catalog-entry]").First.WaitForAsync();
            await DetailAsync(page, variant, "ai-models/catalog-activate", other, new Regions
            {
                { "default", "[data-testid=ai-set-default]" },
                { "activate", "[data-testid=ai-activate], [data-testid=ai-deactivate]" },
            });
        }
        // The license step of a catalog download; closed without accepting.
        if (shots.Wanted("ai-models/license-dialog"))
        {
            await GotoAsync(page, "/admin/ai-models?tab=find");
            await page.Locator("[data-testid=ai-download]").First.ClickAsync();
            await page.Locator("[data-testid=ai-license-accept]").WaitForAsync();
            await SettleAsync(page);
            await DetailAsync(page, variant, "ai-models/license-dialog", "[data-testid=ai-license-dialog]", new Regions
            {
                { "accept", "label:has([data-testid=ai-license-accept])" },
                { "download", "[data-testid=ai-license-download]" },
            });
            await page.Keyboard.PressAsync("Escape");
        }
    }

    private async Task CaptureAiModelSearchAsync(IPage page, DocsVariant variant)
    {
        if (!shots.Wanted("ai-models/search-filters") && !shots.Wanted("ai-models/hf-search") && !shots.Wanted("ai-models/hf-license")) return;
        await GotoAsync(page, "/admin/ai-models?tab=find");
        await page.Locator("[data-testid=ai-hf-open]").ClickAsync();
        var filters = page.Locator("[data-testid=ai-hf-filters]");
        await filters.Locator("summary").ClickAsync();
        await SettleAsync(page);
        await DetailAsync(page, variant, "ai-models/search-filters", "[data-testid=ai-hf-filters]", new Regions
        {
            { "params", "union:.ci-field:has([data-ui-id='admin.ai-models.hugging-face.find-model.filters.params.minimum']), .ci-field:has([data-ui-id='admin.ai-models.hugging-face.find-model.filters.params.maximum'])" },
            { "max-size", ".ci-field:has([data-ui-id='admin.ai-models.hugging-face.find-model.filters.max-size'])" },
            { "task", "[data-ui-id='admin.ai-models.hugging-face.find-model.filters.task']" },
            { "fits-memory", "label:has([data-ui-id='admin.ai-models.hugging-face.find-model.filters.fits-memory'])" },
            { "permissive", "label:has([data-ui-id='admin.ai-models.hugging-face.find-model.filters.permissive'])" },
        });
        await filters.Locator("summary").ClickAsync();

        await page.Locator("[data-testid=ai-hf-query]").FillAsync(DocsStandIns.ChatSearchQuery);
        await page.Locator("[data-testid=ai-hf-search]").ClickAsync();
        var hit = $"[data-testid=ai-hf-hit][data-repo='{DocsStandIns.ChatRepository}']";
        await page.Locator(hit).WaitForAsync(new() { Timeout = 60_000 });
        await page.Locator($"{hit} [data-testid=ai-hf-select]").ClickAsync();
        await page.Locator("[data-testid=ai-hf-repository]").WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);
        await DetailAsync(page, variant, "ai-models/hf-search", "[data-testid=ai-hf-dialog]", new Regions
        {
            { "download", $"{hit} [data-testid=ai-hf-download]" },
            { "files", "[data-testid=ai-hf-repository] .ci-hf-files" },
        });
        // The license step in the details pane; cancelled, so nothing is downloaded.
        await page.Locator($"{hit} [data-testid=ai-hf-download]").ClickAsync();
        await page.Locator("[data-testid=ai-license-accept]").WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);
        await DetailAsync(page, variant, "ai-models/hf-license", "[data-testid=ai-hf-dialog]", new Regions
        {
            { "accept", "label:has([data-testid=ai-license-accept])" },
            { "download", "[data-testid=ai-license-download]" },
        });
        await page.Locator("[data-testid=ai-license-cancel]").ClickAsync();
        await page.Keyboard.PressAsync("Escape");
    }

    private async Task CaptureAiModelSettingsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/ai-models?tab=settings");
        const string settings = "admin.ai-models.settings";
        await DetailAsync(page, variant, "ai-models/chat-defaults", $"[data-ui-id='{settings}.chat-defaults']", pad: 20);
        await DetailAsync(page, variant, "ai-models/memory-settings", $"[data-ui-id='{settings}.memory']", pad: 20);
        await DetailAsync(page, variant, "ai-models/project-models", $"[data-ui-id='{settings}.project-models']", pad: 20);
        await DetailAsync(page, variant, "ai-models/endpoints", $"[data-ui-id='{settings}.endpoints']", pad: 20);
        await DetailAsync(page, variant, "ai-models/offline", "[data-ui-id='admin.ai-models.offline']");

        // Web search with the setup guide closed (it is open while web search is off).
        await page.Locator("[data-testid=ai-web-guide]").EvaluateAsync("node => node.open = false");
        await DetailAsync(page, variant, "ai-models/web-search", $"[data-ui-id='{settings}.web-search']", pad: 20);

        // Energy saving with a schedule (added to the draft when the data has none).
        var schedules = page.Locator("[data-testid=ai-rt-schedule]");
        if (await schedules.CountAsync() == 0)
        {
            await page.Locator("[data-testid=ai-rt-add-nightly]").ClickAsync();
            await schedules.First.WaitForAsync();
        }
        await DetailAsync(page, variant, "ai-models/energy-schedules", $"[data-ui-id='{settings}.energy']", pad: 20);

        // The two consent dialogs; cancelled, so nothing is allowed.
        if (shots.Wanted("ai-models/web-consent"))
        {
            await OpenConsentAsync(page, "ai-web-enable", "ai-web-dialog");
            await DetailAsync(page, variant, "ai-models/web-consent", "[data-testid=ai-web-dialog]");
            await page.Keyboard.PressAsync("Escape");
        }
        if (shots.Wanted("ai-models/remote-consent"))
        {
            await OpenConsentAsync(page, "ai-allow-remote", "ai-remote-dialog");
            await DetailAsync(page, variant, "ai-models/remote-consent", "[data-testid=ai-remote-dialog]");
            await page.Keyboard.PressAsync("Escape");
        }
        // Plain HTTP in the private network: its switch is enabled once remote endpoints are allowed (in the draft only, never saved).
        if (shots.Wanted("ai-models/private-http-consent") || shots.Wanted("ai-models/endpoints-private-http"))
        {
            await OpenConsentAsync(page, "ai-allow-remote", "ai-remote-dialog");
            await page.Locator("[data-ui-id='admin.ai-models.remote-consent.acknowledge']").CheckAsync();
            await page.Locator("[data-testid=ai-remote-dialog] button").Last.ClickAsync();
            await page.Locator("[data-testid=ai-allow-private-http]").ClickAsync();
            await page.Locator("[data-testid=ai-private-http-dialog] .ci-dialog-body").WaitForAsync();
            await SettleAsync(page);
            await DetailAsync(page, variant, "ai-models/private-http-consent", "[data-testid=ai-private-http-dialog]");
            await page.Locator("[data-testid=ai-private-http-consent]").CheckAsync();
            await page.Locator("[data-testid=ai-private-http-confirm]").ClickAsync();
            await page.Locator("[data-ui-id='admin.ai-models.settings.endpoints.private-http-warning']").WaitForAsync();
            await SettleAsync(page);
            await DetailAsync(page, variant, "ai-models/endpoints-private-http", "[data-ui-id='admin.ai-models.settings.endpoints']", pad: 20);
        }
    }

    /// <summary>Opens a consent dialog of the Settings tab on a fresh page, so no earlier draft is in the form.</summary>
    private async Task OpenConsentAsync(IPage page, string toggle, string dialog)
    {
        await GotoAsync(page, "/admin/ai-models?tab=settings");
        await page.Locator($"[data-testid={toggle}]").ClickAsync();
        await page.Locator($"[data-testid={dialog}] .ci-dialog-body").WaitForAsync();
        await SettleAsync(page);
    }
}
