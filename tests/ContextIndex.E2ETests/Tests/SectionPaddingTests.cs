// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// A flush section (Section Flush="true") lets a table touch the card's edges; everything else in it (description, fields, switches,
/// buttons, notes, empty states) keeps the section's inner padding (ci-section-inset). Checked on every administration, account and
/// monitoring page at desktop and phone width, the Plugins page also right to left — the family of the Licenses and Plugin catalog bugs.
/// </summary>
public sealed class SectionPaddingTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private static readonly string[] TabbedPages =
    [
        "/admin/settings", "/admin/models", "/admin/ai-models", "/admin/notifications", "/admin/observability", "/admin/updates",
        "/projects/shop", "/projects/shop/statistics", "/explore/entity?key=table%3Asales.orders", "/explore/table?name=sales.Orders",
        "/reports", "/monitoring/system", "/developers",
    ];

    private static readonly string[] OtherPages =
    [
        "/admin/plugins", "/admin/plugins/store", "/admin/plugins/features", "/admin/plugins/settings", "/admin/ai-models/events",
        "/admin/audit", "/admin/database", "/admin/database-connections", "/admin/diagnostics", "/admin/logs", "/admin/monitoring",
        "/admin/oauth-clients", "/admin/sign-in", "/admin/usage-statistics", "/admin/users", "/account/api-keys", "/account/notifications",
        "/account/profile", "/account/usage", "/monitoring/api", "/monitoring/chat", "/monitoring/mcp", "/monitoring/models",
        "/monitoring/search", "/operations", "/indexing", "/projects",
    ];

    /// <summary>
    /// Text, controls and blocks of a flush section that sit closer than 8 px to the card's start or end edge (outside tables, which pad
    /// their cells, and outside nested sections, which have their own padding).
    /// </summary>
    private const string FlushViolations = """
        () => {
          const found = [];
          for (const body of document.querySelectorAll('.ci-section-flush > .ci-section-body')) {
            const section = body.closest('.ci-section');
            const sectionBounds = section.getBoundingClientRect();
            const blocks = body.querySelectorAll("p, label, input:not([type=hidden]), select, textarea, button, .ci-callout, .ci-empty, h3, h4, dl, .ci-field");
            for (const el of blocks) {
              if (el.closest('.ci-table-block, table, .ci-table-scroll, [role=tablist], .ci-tabs') || el.closest('.ci-section') !== section) continue;
              const r = el.getBoundingClientRect(), style = getComputedStyle(el);
              if (r.width === 0 || r.height === 0 || style.visibility === 'hidden') continue;
              // The content box: a block's own padding counts as inset (a padded note), its border does not.
              const pad = el.matches('input, select, textarea, button, .ci-callout, .ci-empty') ? 0 : 1;
              // Graph nodes pan within their own canvas. Its edges define their padding at every scroll position.
              const card = el.closest('.ci-dgraph-stage')?.getBoundingClientRect() ?? sectionBounds;
              const inset = Math.min(r.left + pad * parseFloat(style.paddingLeft) - card.left, card.right - r.right + pad * parseFloat(style.paddingRight));
              if (inset < 8) {
                const id = section.getAttribute('data-ui-id') ?? section.getAttribute('data-testid') ?? section.id ?? '?';
                found.push(`${id}: <${el.tagName.toLowerCase()}> "${(el.textContent ?? '').trim().slice(0, 40)}" ${inset.toFixed(1)} px`);
              }
            }
          }
          return [...new Set(found)];
        }
        """;

    [Fact]
    public async Task Every_flush_section_keeps_the_card_padding_outside_its_tables()
    {
        var problems = new List<string>();
        foreach (var width in new[] { 1200, 390 })
        {
            await Page.SetViewportSizeAsync(width, 1000);
            foreach (var path in TabbedPages)
            {
                await GotoAsync(path);
                var tabs = this.Page.Locator("[data-ci-page-tabs]").GetByRole(AriaRole.Tab);
                await Expect(tabs.First).ToBeVisibleAsync();
                foreach (var tab in await tabs.AllAsync())
                {
                    await OpenTabAsync(tab);
                    await CheckSectionsAsync();
                }
            }
            foreach (var path in OtherPages)
            {
                await GotoAsync(path);
                await CheckSectionsAsync();
            }

            async Task CheckSectionsAsync()
            {
                await WaitForLoadedAsync();
                await MeasureAsync();
                var tabs = this.Page.Locator("main [role=tablist]:not([data-ci-page-tabs])").GetByRole(AriaRole.Tab);
                foreach (var tab in await tabs.AllAsync())
                {
                    await OpenTabAsync(tab);
                    await WaitForLoadedAsync();
                    await MeasureAsync();
                }
            }

            async Task MeasureAsync()
            {
                var violations = await this.Page.EvaluateAsync<string[]>(FlushViolations);
                problems.AddRange(violations.Select(p => $"{this.CurrentPath} at {width} px: {p}"));
            }
        }
        Assert.True(problems.Count == 0, "Blocks touch the card edge:\n" + string.Join("\n", problems));
    }

    /// <summary>The Plugin catalog's description, switch, address field and Save button keep the card padding (both directions, desktop and phone).</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task The_plugin_catalog_keeps_the_card_padding(string culture)
    {
        await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fadmin%2Fplugins%2Fsettings");
        var catalog = Page.Locator("[data-ui-id='admin.plugins.catalog']");
        await catalog.Locator("#plugin-catalog-url").FillAsync("https://catalog.example.test/");
        await Expect(catalog.GetByTestId("plugin-catalog-save")).ToBeVisibleAsync();
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        foreach (var width in new[] { 1280, 390 })
        {
            await Page.SetViewportSizeAsync(width, 1000);
            await catalog.ScrollIntoViewIfNeededAsync();
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
                foreach (var theme in new[] { "light", "dark" })
                {
                    await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                    await Page.WaitForTimeoutAsync(300);
                    await catalog.ScreenshotAsync(new() { Path = Path.Combine(directory, $"plugin-catalog-{culture}-{width}-{theme}.png") });
                }
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
            }
            var insets = await catalog.EvaluateAsync<double[]>("""
                section => {
                  const card = section.getBoundingClientRect();
                  const box = el => (el.closest('.ci-field, .ci-check') ?? el).getBoundingClientRect();
                  return ['.ci-help', "[data-ui-id='admin.plugins.catalog.enabled']", "[data-ui-id='admin.plugins.catalog.url']", "[data-ui-id='admin.plugins.catalog.save']"]
                    .map(s => section.querySelector(s)).map(el => { const r = box(el); return Math.min(r.left - card.left, card.right - r.right); });
                }
                """);
            Assert.All(insets, inset => Assert.True(inset >= 12, $"A block of the plugin catalog is {inset:0.#} px from the card edge at {width} px ({culture})."));
            var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
            Assert.True(overflow <= 0, $"/admin/plugins scrolls sideways by {overflow} px at {width} px ({culture}).");
        }
        await GotoAsync("/culture/set?culture=en&returnUrl=%2Fadmin%2Fplugins%2Fsettings");
        await AssertHealthyAsync();
    }
}
