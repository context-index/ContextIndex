// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Administration → Plugins without plugins of these extension points: the sections Vector spaces and Project compositions say which plugin they need, keep
/// the actions that need it disabled, list the projects, keep the card padding and never scroll sideways (left to right and right to left,
/// desktop and phone width). The tab title ends in the product name. Screenshots of both themes with CONTEXTINDEX_E2E_SCREENSHOTS.
/// </summary>
public sealed class ExtensionPointSectionsTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Without_plugins_the_vector_space_and_composition_sections_explain_what_they_need(string culture)
    {
        await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fprojects%2Fshop");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/projects/shop$"));
        await OpenTabAsync("projects.id", "search");
        var spaces = Page.Locator("[data-ui-id='projects.id.vector-spaces']");
        var compositions = Page.Locator("[data-ui-id='projects.id.compositions']");
        await Expect(spaces.GetByTestId("vector-spaces-no-builder")).ToBeVisibleAsync();
        await Expect(spaces.Locator("[data-ui-id='projects.id.vector-spaces.build']")).ToBeDisabledAsync();
        await Expect(spaces.Locator("[data-ui-id='projects.id.vector-spaces.rollback']")).ToBeDisabledAsync();
        await Expect(spaces.Locator("#vector-space-project option[value='shop']")).ToHaveCountAsync(1);
        await Expect(spaces.GetByTestId("vector-spaces-empty")).ToBeVisibleAsync();
        // The built-in backend stays visible. Without a plugin the project can only inherit that default.
        var backend = spaces.Locator("[data-ui-id='projects.id.vector-spaces.search-backend']");
        await Expect(backend).ToBeVisibleAsync();
        await Expect(backend).ToHaveValueAsync("");
        await Expect(backend.Locator("option")).ToHaveCountAsync(1);
        await Expect(compositions.GetByTestId("compositions-no-plugin")).ToBeVisibleAsync();
        await Expect(compositions.Locator("[data-ui-id='projects.id.compositions.new']")).ToBeDisabledAsync();
        await Expect(compositions.GetByTestId("compositions-empty")).ToBeVisibleAsync();
        if (culture == "en")
        {
            await Expect(spaces).ToContainTextAsync("needs a vector space builder plugin");
            await Expect(compositions).ToContainTextAsync("need a project partitioning plugin");
        }
        else
        {
            await Expect(spaces).ToContainTextAsync("نقاط التوسعة");
        }

        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        foreach (var width in new[] { 1200, 390 })
        {
            await Page.SetViewportSizeAsync(width, 1800);
            await spaces.ScrollIntoViewIfNeededAsync();
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
                foreach (var theme in new[] { "light", "dark" })
                {
                    await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                    await Page.WaitForTimeoutAsync(400);
                    var top = (await spaces.BoundingBoxAsync())!;
                    var bottom = (await compositions.BoundingBoxAsync())!;
                    var scroll = await Page.EvaluateAsync<float>("() => window.scrollY");
                    await Page.ScreenshotAsync(new PageScreenshotOptions
                    {
                        Path = Path.Combine(directory, $"extension-sections-{culture}-{width}-{theme}.png"), FullPage = true,
                        Clip = new Clip { X = Math.Max(0, top.X - 8), Y = scroll + top.Y - 8, Width = Math.Min(width, top.Width + 16), Height = bottom.Y + bottom.Height - top.Y + 16 },
                    });
                }
            }

            var layout = await Page.EvaluateAsync<SectionsLayout>("""
                () => {
                  const inset = el => {
                    const card = el.closest('.ci-section').getBoundingClientRect(), r = (el.closest('.ci-field') ?? el).getBoundingClientRect();
                    return Math.min(r.left - card.left, card.right - r.right);
                  };
                  const blocks = ['[data-testid=vector-spaces-no-builder]', "[data-ui-id='projects.id.vector-spaces.project']",
                    "[data-ui-id='projects.id.vector-spaces.build']", '[data-testid=compositions-no-plugin]'].map(s => document.querySelector(s));
                  return { insets: blocks.map(inset), overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth };
                }
                """);
            Assert.All(layout.Insets, inset => Assert.True(inset >= 12, $"A block of the sections is {inset:0.#} px from the card edge at {width} px ({culture})."));
            Assert.True(layout.Overflow <= 0, $"The page scrolls sideways by {layout.Overflow} px at {width} px ({culture}).");
        }
        await GotoAsync("/culture/set?culture=en&returnUrl=%2Fprojects%2Fshop");
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Stored versions and compositions are listed without their plugins (they were made while one was selected): the states, the
    /// progress, the actions that need no plugin, the member badges. Both layouts and themes, left to right and right to left.
    /// </summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Stored_versions_and_compositions_are_listed_with_their_states_and_actions(string culture)
    {
        var store = Server.Services.GetRequiredService<ExtensionStateStore>();
        var now = DateTimeOffset.UtcNow;
        await store.UpdateAsync<VectorSpaceDocument>(VectorSpaceService.Document, "e2e", document =>
        {
            document.Versions.Clear();
            document.Versions.Add(new("e2e-v1", SeededServerFixture.ShopProject, 1, "default", "onnx:all-minilm-l6-v2@default", VectorSpaceStates.Retired, now.AddDays(-9), now.AddDays(-9), now.AddDays(-9), now.AddDays(-2), 1200, 1200, null));
            document.Versions.Add(new("e2e-v2", SeededServerFixture.ShopProject, 2, "default", "onnx:bge-small-en-v1.5@default", VectorSpaceStates.Active, now.AddDays(-3), now.AddDays(-2), now.AddDays(-2), null, 1200, 1200, null));
            document.Versions.Add(new("e2e-v3", SeededServerFixture.ShopProject, 3, "default", "onnx:multilingual-e5-small@default", VectorSpaceStates.Building, now.AddHours(-1), null, null, null, 480, 1200, null));
            return document;
        }, CancellationToken.None);
        await store.UpdateAsync<ProjectCompositionDocument>(ProjectCompositionService.Document, "e2e", document =>
        {
            document.Compositions.Clear();
            document.Compositions.Add(new("shop-all", "Shop (all partitions)", [SeededServerFixture.ShopProject, "legacy"], "acme.partitions/partitions", now.AddHours(-5), "admin"));
            return document;
        }, CancellationToken.None);
        try
        {
            await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fprojects%2Fshop");
            await OpenTabAsync("projects.id", "search");
            var spaces = Page.Locator("[data-ui-id='projects.id.vector-spaces']");
            var compositions = Page.Locator("[data-ui-id='projects.id.compositions']");
            await Expect(spaces.Locator("#vector-space-project")).ToHaveValueAsync(SeededServerFixture.ShopProject);
            await Expect(spaces.Locator("[data-ui-id='projects.id.vector-spaces.version']")).ToHaveCountAsync(3);
            await Expect(spaces.Locator("[data-ui-id='projects.id.vector-spaces.version.cancel'][data-ui-key='3']")).ToHaveCountAsync(1);
            await Expect(spaces.Locator("[data-ui-id='projects.id.vector-spaces.version.remove'][data-ui-key='1']")).ToHaveCountAsync(1);
            await Expect(spaces.Locator("[data-ui-id='projects.id.vector-spaces.rollback']")).ToBeEnabledAsync();
            await Expect(compositions.Locator("[data-ui-id='projects.id.compositions.composition'][data-ui-key='shop-all']")).ToHaveCountAsync(1);
            if (culture == "en")
            {
                await Expect(spaces).ToContainTextAsync("480 of 1,200 (40%)");
                await Expect(spaces.GetByTestId("vector-space-state").First).ToHaveTextAsync("Building");
            }

            var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
            foreach (var width in new[] { 1200, 390 })
            {
                await Page.SetViewportSizeAsync(width, 2000);
                await spaces.ScrollIntoViewIfNeededAsync();
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                    foreach (var theme in new[] { "light", "dark" })
                    {
                        await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                        await Page.WaitForTimeoutAsync(400);
                        var top = (await spaces.BoundingBoxAsync())!;
                        var bottom = (await compositions.BoundingBoxAsync())!;
                        var scroll = await Page.EvaluateAsync<float>("() => window.scrollY");
                        await Page.ScreenshotAsync(new PageScreenshotOptions
                        {
                            Path = Path.Combine(directory, $"extension-sections-data-{culture}-{width}-{theme}.png"), FullPage = true,
                            Clip = new Clip { X = Math.Max(0, top.X - 8), Y = scroll + top.Y - 8, Width = Math.Min(width, top.Width + 16), Height = bottom.Y + bottom.Height - top.Y + 16 },
                        });
                    }
                }
                var overflow = await Page.EvaluateAsync<double>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
                Assert.True(overflow <= 0, $"The page scrolls sideways by {overflow} px at {width} px ({culture}).");
                // The tables fit their box: less important columns move under the first one instead of scrolling.
                var tableOverflow = await Page.EvaluateAsync<double>("""
                    () => Math.max(...[...document.querySelectorAll("[data-ui-id='projects.id.vector-spaces'] .ci-table-scroll, [data-ui-id='projects.id.compositions'] .ci-table-scroll")]
                      .map(e => e.scrollWidth - e.clientWidth))
                    """);
                Assert.True(tableOverflow <= 1, $"A table of the sections scrolls sideways by {tableOverflow} px at {width} px ({culture}).");
            }
            await GotoAsync("/culture/set?culture=en&returnUrl=%2Fprojects%2Fshop");
            await AssertHealthyAsync();
        }
        finally
        {
            await store.UpdateAsync<VectorSpaceDocument>(VectorSpaceService.Document, "e2e", document => { document.Versions.Clear(); return document; }, CancellationToken.None);
            await store.UpdateAsync<ProjectCompositionDocument>(ProjectCompositionService.Document, "e2e", document => { document.Compositions.Clear(); return document; }, CancellationToken.None);
        }
    }

    private sealed class SectionsLayout
    {
        public double[] Insets { get; set; } = [];
        public double Overflow { get; set; }
    }
}
