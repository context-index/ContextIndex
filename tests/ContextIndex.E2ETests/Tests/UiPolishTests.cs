// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Text;
using ContextIndex.Core.Projects;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The indexed example corpora plus a Git project whose working tree is on a detached HEAD (when the git CLI is installed).
/// </summary>
public sealed class UiPolishFixture : SeededServerFixture
{
    public const string DetachedProject = "detached";

    public bool GitAvailable { get; private set; }

    protected override async Task SeedAsync(AppServer app)
    {
        await base.SeedAsync(app);
        GitAvailable = GitCli.Available;
        if (!GitAvailable) return;
        var repository = Path.Combine(app.Root, "git-detached");
        Directory.CreateDirectory(repository);
        GitCli.Run(repository, "init", "-q", "-b", "main");
        var file = Path.Combine(repository, "docs", "readme.md");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "# Readme\n\nCommitted text.\n", new UTF8Encoding(false));
        GitCli.Run(repository, "add", "-A");
        GitCli.Run(repository, "commit", "-q", "-m", "initial");
        GitCli.Run(repository, "checkout", "-q", "--detach");
        await app.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(AppServer.AdminScope, new Project
        {
            Id = DetachedProject, Name = "Detached checkout", IndexingMode = IndexingMode.Manual,
            Folders = [new SourceFolder { Name = "docs", Path = repository, Kind = SourceKind.Documentation, GitMode = GitMode.Auto }],
        }));
        await app.IndexAndWaitAsync(DetachedProject);
    }
}

/// <summary>Runs the git CLI with a fixed identity (tests only).</summary>
internal static class GitCli
{
    public static bool Available { get; } = Probe();

    public static string Run(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var setting in new[] { "user.name=ContextIndex Tests", "user.email=tests@example.invalid", "commit.gpgsign=false", "core.autocrlf=false" })
        {
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(setting);
        }
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {error}");
        return output.Result;
    }

    private static bool Probe()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("git", "--version") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            process!.WaitForExit(10_000);
            return process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}

/// <summary>
/// Layout and text details found while taking documentation screenshots, in English and Arabic (right to left), light and dark:
/// the support page at 1200 px, the project count in the project switcher, impact graph labels with underscores, compact graph
/// explorer table rows, the wizard's path field, the detached HEAD label and paths in the Knowledge Explorer. With
/// <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> set, screenshots are written to that directory.
/// </summary>
public sealed class UiPolishTests(UiPolishFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<UiPolishFixture>(fixture, playwright), IClassFixture<UiPolishFixture>
{
    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private async Task OpenAsync(string path, string culture = "en")
    {
        await Page.GotoAsync($"/culture/set?culture={culture}&returnUrl={Uri.EscapeDataString(path)}");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", culture);
    }

    private async Task SetThemeAsync(string theme)
    {
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("data-theme", ContextIndex.E2ETests.Infrastructure.Themes.Effective(theme));
        await Page.WaitForTimeoutAsync(200);
    }

    private async Task ShootAsync(string name, ILocator? element = null, bool fullPage = false)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name + ".png");
        if (element is null) await Page.ScreenshotAsync(new() { Path = path, FullPage = fullPage });
        else await element.ScreenshotAsync(new() { Path = path });
    }

    private static readonly string[] Themes = ["light", "dark"];

    private static async Task<LocatorBoundingBoxResult> BoxAsync(ILocator locator) =>
        await locator.BoundingBoxAsync() ?? throw new InvalidOperationException("The element has no layout box.");

    private async Task AssertNoHorizontalScrollAsync() =>
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1"),
            "The page scrolls horizontally.");

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    [InlineData("de")]
    [InlineData("el")]
    public async Task Support_page_buttons_stay_inside_their_cards_at_1200_px(string culture)
    {
        await Page.SetViewportSizeAsync(1200, 900);
        await OpenAsync("/support", culture);
        await Expect(Page.GetByTestId("support-page")).ToBeVisibleAsync();
        foreach (var theme in Themes)
        {
            await SetThemeAsync(theme);
            var overflowing = await Page.EvaluateAsync<string[]>("""
                () => [...document.querySelectorAll('[data-testid=support-page] :is(.ci-card, .ci-support-direct-link)')].flatMap(card => {
                    const c = card.getBoundingClientRect();
                    return [...card.querySelectorAll('a, button, .ci-btn-label')].filter(b => {
                        const r = b.getBoundingClientRect();
                        return r.left < c.left - 0.5 || r.right > c.right + 0.5 || r.bottom > c.bottom + 0.5 || b.scrollWidth > b.clientWidth + 1;
                    }).map(b => b.textContent.trim());
                })
                """);
            Assert.Empty(overflowing);
            await AssertNoHorizontalScrollAsync();
            if (culture is "en" or "ar") await ShootAsync($"support-1200-{culture}-{theme}", fullPage: true);
        }
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task The_project_count_in_the_switcher_is_text_in_the_ui_font_with_the_right_plural(string culture)
    {
        await OpenAsync("/projects", culture);
        var count = Page.GetByTestId("project-count");
        var projects = Fixture.GitAvailable ? 3 : 2;
        await Expect(count).ToHaveTextAsync((culture, projects) switch
        {
            ("en", _) => $"{projects} projects",
            ("ar", 2) => "مشروعان",
            _ => $"{projects} مشاريع",
        });
        // Not monospace: Arabic letters must join (the monospace fallback fonts break the joining); digits stay tabular.
        var font = await count.EvaluateAsync<string>("e => getComputedStyle(e).fontFamily");
        Assert.StartsWith("Inter", font.Trim('"', ' '), StringComparison.Ordinal);
        Assert.Equal("tabular-nums", await count.EvaluateAsync<string>("e => getComputedStyle(e).fontVariantNumeric"));
        // Arabic text inside other monospace elements is drawn with Noto Sans Arabic as well.
        Assert.Contains("Noto Sans Arabic", await Page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).getPropertyValue('--ci-font-mono')"),
            StringComparison.Ordinal);
        foreach (var theme in Themes)
        {
            await SetThemeAsync(theme);
            await ShootAsync($"switcher-{culture}-{theme}", Page.Locator(".ci-switcher-wrap"));
        }
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Impact_graph_labels_show_underscores_and_descenders(string culture)
    {
        await Page.SetViewportSizeAsync(1200, 900);
        await OpenAsync("/impact?key=" + Uri.EscapeDataString("table:sales.orders"), culture);
        var names = Page.Locator(".ci-dnode-name");
        await Expect(names.First).ToBeVisibleAsync();
        Assert.Contains(await names.AllInnerTextsAsync(), n => n.Contains('_', StringComparison.Ordinal));
        // Every line of a node keeps its full line box (nothing is squeezed or cut at the bottom) and stays inside the node.
        var clipped = await Page.EvaluateAsync<string[]>("""
            () => [...document.querySelectorAll('.ci-dnode')].flatMap(node => {
                const n = node.getBoundingClientRect();
                return [...node.querySelectorAll(':scope > span')].filter(line => {
                    const r = line.getBoundingClientRect();
                    const lineHeight = parseFloat(getComputedStyle(line).lineHeight);
                    return r.height + 0.5 < lineHeight || r.bottom > n.bottom - 1 || line.scrollHeight > line.clientHeight + 1;
                }).map(line => node.dataset.key + ': ' + line.className);
            })
            """);
        Assert.Empty(clipped);
        foreach (var theme in Themes)
        {
            await SetThemeAsync(theme);
            await ShootAsync($"impact-graph-{culture}-{theme}", Page.Locator(".ci-dgraph-viewport"));
        }
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Graph_explorer_table_rows_are_one_line_with_the_full_text_in_the_tooltip(string culture)
    {
        await Page.SetViewportSizeAsync(1200, 900);
        await OpenAsync("/graph/knowledge?project=shop&focus=" + Uri.EscapeDataString("table:sales.orders"), culture);
        await Page.Locator("[role=tab]").Nth(1).ClickAsync();
        var nodes = Page.GetByTestId("graph-node-table");
        await Expect(nodes).ToBeVisibleAsync();
        foreach (var table in new[] { nodes, Page.GetByTestId("graph-edge-table") })
        {
            var heights = await table.Locator("tbody tr").EvaluateAllAsync<double[]>("rows => rows.map(r => r.getBoundingClientRect().height)");
            Assert.NotEmpty(heights);
            Assert.All(heights, h => Assert.True(h <= 44, $"A row is {h:0} px high (compact rows are one line)."));
        }
        // Elided names keep the full text in their tooltip.
        var titled = await nodes.Locator(".gx-cell-text").EvaluateAllAsync<bool[]>("cells => cells.map(c => !c.textContent.trim() || c.title === c.textContent.trim())");
        Assert.All(titled, Assert.True);
        foreach (var theme in Themes)
        {
            await SetThemeAsync(theme);
            await nodes.ScrollIntoViewIfNeededAsync();
            await ShootAsync($"graph-table-{culture}-{theme}");
        }
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task The_wizard_gives_the_folder_path_the_width_of_the_step(string culture)
    {
        await Page.SetViewportSizeAsync(1200, 900);
        await OpenAsync("/projects/new", culture);
        await Page.Locator("#wizard-step input").First.FillAsync("Billing service");
        await Page.Locator("#wizard-step input").First.PressAsync("Tab");
        await Page.Locator(".ci-wizard-footer .ci-btn-primary").First.ClickAsync();
        var row = Page.GetByTestId("source-folder-row").First;
        await Expect(row).ToBeVisibleAsync();
        await row.Locator(".ci-path-input").FillAsync(Path.Combine(Server.Root, "sources", "shop-system", "backend"));
        await row.Locator(".ci-path-input").PressAsync("Tab");
        await Expect(row.GetByTestId("path-input")).ToHaveAttributeAsync("data-state", "ok");
        // Before: about 170 px, next to the folder name and with the check state on the same line. The field now takes the line of its
        // box next to the remove button; the state and the folder name follow below.
        var control = await BoxAsync(row.Locator(".ci-path-control"));
        var box = await BoxAsync(row.GetByTestId("path-input"));
        Assert.True(control.Width >= 300, $"The path field is {control.Width:0} px wide.");
        Assert.True(control.Width >= box.Width * 0.75, $"The path field uses {control.Width:0} of {box.Width:0} px.");
        Assert.True((await BoxAsync(row.Locator(".ci-path-state"))).Y > control.Y + control.Height - 1, "The check state is not below the field.");
        await AssertNoHorizontalScrollAsync();
        foreach (var theme in Themes)
        {
            await SetThemeAsync(theme);
            await ShootAsync($"wizard-{culture}-{theme}", Page.Locator("#wizard-step"));
        }
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("en", "detached HEAD", "1 local branch · 0 remotes")]
    [InlineData("ar", "HEAD منفصل", "فرع محلي واحد · 0 مستودع بعيد")]
    public async Task A_detached_head_is_named_in_the_ui_language(string culture, string detached, string counts)
    {
        Assert.SkipUnless(Fixture.GitAvailable, "The git CLI is not installed.");
        await OpenAsync("/projects/" + UiPolishFixture.DetachedProject, culture);
        await OpenTabAsync("projects.id", "sources");
        var folder = Page.GetByTestId("folder-editor").First;
        // Repository inspection runs after the first interactive render and invokes several git commands.
        var git = folder.GetByTestId("git-info");
        await Expect(git.GetByText(counts, new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 60_000 });
        await Expect(folder).ToContainTextAsync(detached);
        await Expect(folder).Not.ToContainTextAsync("(detached)");
        await Expect(Page.Locator(".ci-switcher-branch")).ToContainTextAsync(detached);
        foreach (var theme in Themes)
        {
            await SetThemeAsync(theme);
            await ShootAsync($"detached-{culture}-{theme}", folder);
        }
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Knowledge_explorer_paths_stay_on_one_line_left_to_right_with_the_full_path_in_the_tooltip(string culture)
    {
        await Page.SetViewportSizeAsync(1200, 900);
        await OpenAsync("/explore?q=Order", culture);
        var table = Page.GetByTestId("entity-table");
        var paths = table.GetByTestId("location-path");
        await Expect(paths.First).ToBeVisibleAsync();
        var wrapped = await paths.EvaluateAllAsync<string[]>("""
            paths => paths.filter(p => {
                const style = getComputedStyle(p);
                return p.getBoundingClientRect().height > parseFloat(style.lineHeight) * 1.5 || style.direction !== 'ltr'
                    || !p.title.startsWith(p.textContent.trim()) || !(p.querySelector('.ci-loc-tail')?.textContent ?? '').includes(':');
            }).map(p => p.title)
            """);
        Assert.Empty(wrapped);
        // Qualified names keep their end ("…OrderRepository.CloseAsync(int)") on one line, with the full name in the tooltip.
        var names = await table.Locator(".ci-ellipsis-start").EvaluateAllAsync<string[]>("""
            names => names.filter(n => n.getBoundingClientRect().height > parseFloat(getComputedStyle(n).lineHeight) * 1.5 || n.title !== n.textContent.trim())
                .map(n => n.title)
            """);
        Assert.Empty(names);
        // The table fits the page at 1200 px: the path column narrows (middle ellipsis) instead of widening the table.
        Assert.True(await table.Locator(".ci-table-scroll").EvaluateAsync<bool>("s => s.scrollWidth <= s.clientWidth + 1"), "The results table scrolls horizontally.");
        await AssertNoHorizontalScrollAsync();
        foreach (var theme in Themes)
        {
            await SetThemeAsync(theme);
            await table.ScrollIntoViewIfNeededAsync();
            await ShootAsync($"explore-{culture}-{theme}");
        }
        await AssertHealthyAsync();
    }
}
