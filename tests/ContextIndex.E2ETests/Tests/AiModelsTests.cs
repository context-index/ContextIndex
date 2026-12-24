// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// A server whose chat model downloads come from a local, throttled mirror (no internet): the built-in catalog plus one operator catalog entry
/// (<c>e2e-tiny</c>) that the mirror serves as a small file with a GGUF header and its real SHA-256.
/// </summary>
public sealed class AiModelsServerFixture : ServerFixture
{
    public const string TinyId = "e2e-tiny";
    public const string Revision = "fedcba9876543210fedcba9876543210fedcba98";
    public const string FileName = "e2e-tiny-Q4_K_M.gguf";
    private string? folder;

    public ChatModelMirror? Mirror { get; private set; }
    public static string TinySha { get; private set; } = "";
    public static long TinySize { get; private set; }

    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services => services.AddSingleton<IChatBackend, FakeChatBackend>(),
        Settings = new Dictionary<string, string?>
        {
            ["ContextIndex:Chat:DownloadBaseUrl"] = Mirror!.BaseUrl,
            ["ContextIndex:Chat:AdditionalCatalog:0:Id"] = TinyId,
            ["ContextIndex:Chat:AdditionalCatalog:0:DisplayName"] = "E2E Tiny (Q4_K_M)",
            ["ContextIndex:Chat:AdditionalCatalog:0:Provider"] = "ContextIndex tests",
            ["ContextIndex:Chat:AdditionalCatalog:0:Parameters"] = "0.01B",
            ["ContextIndex:Chat:AdditionalCatalog:0:Quantization"] = "Q4_K_M",
            ["ContextIndex:Chat:AdditionalCatalog:0:Description"] = "A small file with a GGUF header served by the test mirror.",
            ["ContextIndex:Chat:AdditionalCatalog:0:Repository"] = "https://huggingface.co/e2e/tiny-GGUF",
            ["ContextIndex:Chat:AdditionalCatalog:0:Revision"] = Revision,
            ["ContextIndex:Chat:AdditionalCatalog:0:FileName"] = FileName,
            ["ContextIndex:Chat:AdditionalCatalog:0:Sha256"] = TinySha,
            ["ContextIndex:Chat:AdditionalCatalog:0:SizeBytes"] = TinySize.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["ContextIndex:Chat:AdditionalCatalog:0:ContextLength"] = "4096",
            ["ContextIndex:Chat:AdditionalCatalog:0:Languages"] = "English",
            ["ContextIndex:Chat:AdditionalCatalog:0:License"] = "Apache-2.0",
            ["ContextIndex:Chat:AdditionalCatalog:0:LicenseUrl"] = "https://www.apache.org/licenses/LICENSE-2.0",
            ["ContextIndex:Chat:AdditionalCatalog:0:Layers"] = "4",
            ["ContextIndex:Chat:AdditionalCatalog:0:KeyValueHeads"] = "2",
            ["ContextIndex:Chat:AdditionalCatalog:0:HeadDimension"] = "64",
        },
    };

    public override async ValueTask InitializeAsync()
    {
        folder = Path.Combine(Path.GetTempPath(), "ci-e2e-mirror-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        var bytes = new byte[6 * 1024 * 1024];
        new Random(7).NextBytes(bytes);
        "GGUF"u8.CopyTo(bytes);
        var file = Path.Combine(folder, FileName);
        await File.WriteAllBytesAsync(file, bytes);
        TinySha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        TinySize = bytes.Length;
        Mirror = await ChatModelMirror.StartAsync(new Dictionary<string, string> { [$"/e2e/tiny-GGUF/resolve/{Revision}/{FileName}"] = file }, bytesPerSecond: 2L * 1024 * 1024);
        await base.InitializeAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Mirror is not null) await Mirror.DisposeAsync();
        if (folder is not null) try { Directory.Delete(folder, true); } catch (IOException) { }
    }
}

/// <summary>Administration → Local AI models: catalog, license dialog, download with progress, default model, verify, delete, enabling the chat.</summary>
public sealed class AiModelsTests(AiModelsServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<AiModelsServerFixture>(fixture, playwright), IClassFixture<AiModelsServerFixture>
{
    private ILocator Entry(string id) => Page.GetByTestId("ai-catalog-entry").And(Page.Locator($"[data-model='{id}']"));

    [Fact]
    public async Task Legacy_catalog_link_and_keyboard_select_and_remember_the_tab()
    {
        await GotoAsync("/admin/ai-models#ai-catalog");
        var tabs = Page.GetByRole(AriaRole.Tab);
        await Expect(tabs.Nth(2)).ToHaveAttributeAsync("aria-selected", "true");
        await tabs.Nth(2).FocusAsync();
        await Page.Keyboard.PressAsync("Home");
        await Expect(tabs.First).ToBeFocusedAsync();
        await Page.EvaluateAsync("document.documentElement.dir = 'rtl'");
        await Page.Keyboard.PressAsync("ArrowLeft");
        await Expect(tabs.Nth(1)).ToHaveAttributeAsync("aria-selected", "true");
        await Page.Keyboard.PressAsync("End");
        await Expect(Page.GetByTestId("ai-settings")).ToBeVisibleAsync();
        await GotoAsync("/admin/ai-models");
        await Expect(Page.GetByTestId("ai-settings")).ToBeVisibleAsync();
    }

    /// <summary>
    /// The router moves the focus to the heading after the first interactive render (Routes.razor, FocusOnNavigate). On a slow connection or a
    /// busy server that call arrives after the user is already on a tab: it must not take the focus, or the next key does nothing.
    /// The test holds the call back until a tab has the focus.
    /// </summary>
    [Fact]
    public async Task A_late_navigation_focus_does_not_take_the_focus_from_a_tab()
    {
        await Page.AddInitScriptAsync("""
            document.addEventListener("DOMContentLoaded", () => {
                const dom = window.Blazor._internal.domWrapper;
                const focus = dom.focusBySelector;
                dom.focusBySelector = (...args) => { window.lateNavigationFocus = () => focus(...args); };
            });
            """);
        await GotoAsync("/admin/ai-models?tab=find");
        await Page.WaitForFunctionAsync("() => typeof window.lateNavigationFocus === 'function'");
        var tabs = Page.GetByRole(AriaRole.Tab);
        await Expect(tabs.Nth(2)).ToHaveAttributeAsync("aria-selected", "true");

        // Nothing in the page is in use yet: the heading gets the focus, as after every navigation.
        await Page.EvaluateAsync("window.lateNavigationFocus()");
        await Expect(Page.Locator("main h1")).ToBeFocusedAsync();

        await tabs.Nth(2).FocusAsync();
        await Page.EvaluateAsync("window.lateNavigationFocus()");
        await Expect(tabs.Nth(2)).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("End");
        await Expect(tabs.Nth(3)).ToHaveAttributeAsync("aria-selected", "true");
    }

    /// <summary>
    /// A link to a section focuses the section once the page has rendered it (ci.pageTabs.focus). When that call arrives after the user is
    /// already on a tab, also on the tab the link opened, the tab keeps the focus. The test holds the call back until a tab has the focus.
    /// </summary>
    [Fact]
    public async Task A_late_section_focus_does_not_take_the_focus_from_the_tab_the_link_opened()
    {
        await Page.AddInitScriptAsync("""
            document.addEventListener("DOMContentLoaded", () => {
                const focus = window.ci.pageTabs.focus;
                window.ci.pageTabs.focus = (...args) => { window.lateSectionFocus = () => focus(...args); return true; };
            });
            """);
        await GotoAsync("/admin/ai-models#ai-catalog");
        await Page.WaitForFunctionAsync("() => typeof window.lateSectionFocus === 'function'");
        var tabs = Page.GetByRole(AriaRole.Tab);
        await Expect(tabs.Nth(2)).ToHaveAttributeAsync("aria-selected", "true");

        // The user is not on a tab: the section gets the focus.
        await Expect(Page.Locator("main h1")).ToBeFocusedAsync();
        await Page.EvaluateAsync("window.lateSectionFocus()");
        await Expect(Page.Locator("#ai-catalog h2")).ToBeFocusedAsync();

        await tabs.Nth(2).FocusAsync();
        await Page.EvaluateAsync("window.lateSectionFocus()");
        await Expect(tabs.Nth(2)).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Home");
        await Expect(tabs.First).ToHaveAttributeAsync("aria-selected", "true");
    }

    [Fact]
    public async Task The_catalog_shows_pinned_models_with_licenses_sizes_and_compatibility()
    {
        await GotoAsync("/admin/ai-models?tab=find");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("Local AI models");
        foreach (var name in new[] { "Qwen3 4B (Q4_K_M)", "Gemma 3 4B IT (Q4_K_M)", "Phi-4-mini-instruct (Q4_K_M)", "IBM Granite 4.0 Micro 3B (Q4_K_M)", "IBM Granite 3.3 2B Instruct (Q4_K_M)" })
            await Expect(Page.GetByTestId("ai-catalog-entry").Filter(new() { HasText = name })).ToHaveCountAsync(1);
        var qwen = Entry("qwen3-4b-q4km");
        await Expect(qwen).ToContainTextAsync("Apache-2.0");
        await Expect(qwen).ToContainTextAsync("Qwen/Qwen3-4B-GGUF@bc640142c6");
        await Expect(qwen).ToContainTextAsync("2.3 GB");
        await Expect(qwen.GetByTestId("ai-compatibility")).ToBeVisibleAsync();
        await Expect(Entry("gemma-3-4b-it-q4km")).ToContainTextAsync("Gemma Terms of Use");
        await Page.Locator("[data-ui-id='admin.ai-models.tab.loaded']").ClickAsync();
        await Expect(Page.GetByTestId("ai-status")).ToContainTextAsync("not loaded");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Every_catalog_model_says_whether_it_can_think_and_the_filter_shows_the_thinking_models()
    {
        await GotoAsync("/admin/ai-models?tab=find");
        // The catalog renders after the page's first render: wait for it before counting.
        await Expect(Page.GetByTestId("ai-catalog-entry").Nth(8)).ToBeAttachedAsync();
        var all = await Page.GetByTestId("ai-catalog-entry").CountAsync();
        Assert.True(all >= 9);
        // Every entry carries its reasoning capability (a badge with a tooltip, never a control).
        await Expect(Page.GetByTestId("ai-catalog-entry").Locator("[data-testid=model-capability][data-capability=switchable], [data-testid=model-capability][data-capability=none]"))
            .ToHaveCountAsync(all);
        foreach (var id in new[] { "qwen3-4b-q4km", "qwen3-8b-q4km", "qwen3-1.7b-q8" })
        {
            var thinking = Entry(id).Locator("[data-capability=switchable]");
            await Expect(thinking).ToContainTextAsync("Can think (switchable)");
            await Expect(thinking).ToHaveAttributeAsync("title", new Regex("when Think is on"));
            await Expect(Entry(id).Locator("[data-capability=tools]")).ToContainTextAsync("Uses project tools");
        }
        await Expect(Entry("gemma-3-4b-it-q4km").Locator("[data-capability=none]")).ToContainTextAsync("No thinking");
        // The new Qwen3 entries fit an ordinary machine and are pinned to the official repositories.
        await Expect(Entry("qwen3-8b-q4km")).ToContainTextAsync("Qwen/Qwen3-8B-GGUF@7c41481f57");
        await Expect(Entry("qwen3-1.7b-q8")).ToContainTextAsync("Qwen/Qwen3-1.7B-GGUF@90862c4b9d");

        var filter = Page.GetByTestId("ai-filter-thinking");
        await Expect(filter).ToHaveAttributeAsync("aria-pressed", "false");
        await filter.ClickAsync();
        await Expect(filter).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Page.GetByTestId("ai-catalog-entry")).ToHaveCountAsync(3);
        await Expect(Page.GetByTestId("ai-catalog-count")).ToHaveTextAsync($"3 of {all} models");
        await Expect(Entry("gemma-3-4b-it-q4km")).ToHaveCountAsync(0);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory)
        {
            await Page.SetViewportSizeAsync(1280, 1000);
            await Page.GetByTestId("ai-catalog").ScrollIntoViewIfNeededAsync();
            foreach (var theme in new[] { "light", "dark" })
            {
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                await Page.WaitForTimeoutAsync(300);
                await Page.GetByTestId("ai-catalog").ScreenshotAsync(new() { Path = Path.Combine(directory, $"models-can-think-{theme}.png") });
            }
        }
        await filter.ClickAsync();
        await Expect(Page.GetByTestId("ai-catalog-entry")).ToHaveCountAsync(all);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_model_is_downloaded_after_accepting_its_license_then_used_verified_and_deleted()
    {
        await GotoAsync("/admin/ai-models?tab=find");
        var entry = Entry(AiModelsServerFixture.TinyId);
        await entry.GetByTestId("ai-download").ClickAsync();
        var dialog = Page.GetByTestId("ai-license-dialog");
        await Expect(dialog.GetByTestId("ai-license-sha")).ToHaveTextAsync(AiModelsServerFixture.TinySha);
        await Expect(dialog.GetByTestId("ai-license-link")).ToHaveTextAsync("Apache-2.0");
        var download = dialog.GetByTestId("ai-license-download");
        await Expect(download).ToBeDisabledAsync();
        await dialog.GetByTestId("ai-license-accept").CheckAsync();
        await download.ClickAsync();

        await Expect(entry.GetByTestId("ai-progress")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(entry.GetByTestId("ai-installed-badge")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await Expect(entry.GetByTestId("ai-installed-version")).ToContainTextAsync("fedcba9876");
        await Expect(entry.GetByTestId("ai-installed-version")).ToContainTextAsync("SHA-256 verified");

        // Actions are real buttons; "Default" is only a (non-interactive) badge on the default model.
        var setDefault = entry.GetByRole(AriaRole.Button, new() { Name = "Set as default", Exact = true });
        await Expect(setDefault).ToHaveAttributeAsync("data-testid", "ai-set-default");
        await Expect(entry.GetByTestId("ai-default-badge")).ToHaveCountAsync(0);
        await entry.GetByTestId("ai-activate").ClickAsync();
        await Expect(entry.GetByTestId("ai-active-badge")).ToHaveTextAsync("In chat");
        await Expect(entry.GetByTestId("ai-deactivate")).ToBeVisibleAsync();
        await setDefault.ClickAsync();
        await Page.Locator("[data-ui-id='admin.ai-models.tab.loaded']").ClickAsync();
        await Expect(Page.GetByTestId("ai-default-model")).ToHaveTextAsync("local:" + AiModelsServerFixture.TinyId);
        await Page.Locator("[data-ui-id='admin.ai-models.tab.find']").ClickAsync();
        var badge = entry.GetByTestId("ai-default-badge");
        await Expect(badge).ToHaveTextAsync("Default");
        Assert.Equal("span", await badge.EvaluateAsync<string>("e => e.tagName.toLowerCase()"));
        Assert.Null(await badge.GetAttributeAsync("tabindex"));
        await Expect(entry.GetByTestId("ai-set-default")).ToHaveCountAsync(0);
        await entry.GetByTestId("ai-verify").ClickAsync();
        await Expect(Page.GetByText(new Regex("SHA-256 verified: [0-9a-f]{64}"))).ToBeVisibleAsync();

        await entry.GetByTestId("ai-delete").ClickAsync();
        await ConfirmDialogAsync("Delete");
        await Expect(entry.GetByTestId("ai-installed-badge")).ToHaveCountAsync(0);
        await Expect(entry.GetByTestId("ai-download")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Enabling_the_chat_is_an_explicit_administrator_choice()
    {
        await GotoAsync("/admin/ai-models?tab=loaded");
        var toggle = Page.GetByTestId("ai-enable");
        // On by default.
        await Expect(toggle).ToBeCheckedAsync();
        await toggle.UncheckAsync();
        await Expect(Page.GetByText("The AI chat is disabled.")).ToBeVisibleAsync();
        await GotoAsync("/admin/ai-models?tab=loaded");
        await Expect(Page.GetByTestId("ai-enable")).Not.ToBeCheckedAsync();
        await Page.GetByTestId("ai-enable").CheckAsync();
        await Expect(Page.GetByText("The AI chat is enabled.")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Allowing_remote_endpoints_asks_for_consent()
    {
        await GotoAsync("/admin/ai-models?tab=settings");
        await Page.GetByTestId("ai-allow-remote").CheckAsync();
        var dialog = Page.GetByTestId("ai-remote-dialog");
        await Expect(dialog).ToContainTextAsync("source excerpts");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await Expect(Page.GetByTestId("ai-allow-remote")).Not.ToBeCheckedAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Enabling_web_search_asks_for_consent()
    {
        await GotoAsync("/admin/ai-models?tab=settings");
        var toggle = Page.GetByTestId("ai-web-enable");
        await toggle.CheckAsync();
        var dialog = Page.GetByTestId("ai-web-dialog");
        await Expect(dialog).ToContainTextAsync("Project content is never sent");
        await Expect(dialog.GetByTestId("ai-web-confirm")).ToBeDisabledAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await Expect(toggle).Not.ToBeCheckedAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Screenshots_of_the_models_page_in_light_and_dark_mode()
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        Assert.SkipWhen(string.IsNullOrEmpty(directory), "Set CONTEXTINDEX_E2E_SCREENSHOTS to a folder to capture screenshots.");
        await Page.SetViewportSizeAsync(1600, 1800);
        await GotoAsync("/admin/ai-models?tab=loaded");
        Directory.CreateDirectory(directory!);
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(400);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, $"models-{theme}.png") });
        }
    }
}
