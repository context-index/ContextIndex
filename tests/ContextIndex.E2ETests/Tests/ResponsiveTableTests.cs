// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Core.Projects;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Monitoring.Telemetry;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Tables fit their pages (wwwroot/css/tables.css): at 1200 px (the narrowest common desktop window) and at 1440 px, no table on the
/// pages with tables (every tab included) is wider than its container and no page scrolls sideways. Less important columns give way,
/// long values are cut off with the full text in a tooltip and row actions shrink to icons or a menu. The same holds in Arabic (right
/// to left), and on a phone the page itself never scrolls sideways (a table may scroll inside its own box there, as the last resort).
/// The system monitor shows the long volume, disk, interface and sensor names of other machines (<see cref="LongHostNamesProbe"/>).
/// </summary>
public sealed class ResponsiveTableTests(ResponsiveTableTests.TablesServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ResponsiveTableTests.TablesServerFixture>(fixture, playwright), IClassFixture<ResponsiveTableTests.TablesServerFixture>
{
    /// <summary>
    /// The seeded server whose resource probe adds long host-provided names to the real samples, with a project whose description
    /// contains a long URL (unbreakable text in a cell's secondary line used to set the column's minimum width: the projects list
    /// needed a 1298 px window at 1200 px).
    /// </summary>
    public sealed class TablesServerFixture : SeededServerFixture
    {
        public const string LongDescriptionProject = "long-description";

        protected override AppServerOptions Options => new()
        {
            ConfigureServices = services => services.AddSingleton<IResourceProbe>(sp =>
                new LongHostNamesProbe(new ResourceProbe(sp.GetRequiredService<MonitoringOptions>().SystemMonitor))),
        };

        protected override async Task SeedAsync(AppServer app)
        {
            await base.SeedAsync(app);
            var folder = Directory.CreateDirectory(Path.Combine(app.Root, "sources", LongDescriptionProject)).FullName;
            // 135 characters (the list shows up to 140), most of them one token without a break opportunity.
            var token = string.Concat(Enumerable.Repeat("0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ", 2))[..111];
            await app.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(AppServer.AdminScope, new Project
            {
                Id = LongDescriptionProject, Name = "Long description", Description = "See https://example.com/" + token,
                IndexingMode = IndexingMode.Manual,
                Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
            }));
        }
    }

    /// <summary>The pages with tables; {run}, {entity} are replaced with the seeded index run and the sales.Orders table entity.</summary>
    public static TheoryData<string> Pages => new()
    {
        "/",
        "/projects",
        "/projects/shop",
        "/projects/shop/statistics",
        "/indexing",
        "/indexing/runs/{run}",
        "/admin/diagnostics",
        "/admin/logs",
        "/account/api-keys",
        "/account/usage",
        "/admin/oauth-clients",
        "/admin/users",
        "/monitoring/api",
        "/monitoring/mcp",
        "/monitoring/chat",
        "/monitoring/search",
        "/monitoring/models",
        "/monitoring/system",
        "/operations",
        "/reports",
        "/admin/audit",
        "/admin/models",
        "/admin/database-connections",
        "/admin/monitoring",
        "/admin/notifications",
        "/admin/plugins",
        "/admin/plugins/settings",
        "/admin/settings#code-extensions",
        "/admin/ai-models#hardware",
        "/projects/shop#vector-spaces",
        "/impact?key=table%3Asales.orders",
        "/explore?q=Order",
        "/explore/entity?key={entity}",
        "/explore/table?name=sales.Orders",
        "/graph/knowledge?focus=table%3Asales.orders",
    };

    /// <summary>Every visible table that is wider than its container, and the page's own sideways overflow.</summary>
    private const string MeasureScript = """
        () => {
          const offenders = [];
          for (const table of document.querySelectorAll('main table, [role=main] table, .ci-shell-content table')) {
            if (!table.getClientRects().length || table.closest('.visually-hidden, .ci-sr-only')) continue;
            const box = table.closest('.ci-table-scroll') ?? table.parentElement;
            const width = table.getBoundingClientRect().width;
            if (width > box.clientWidth + 1) {
              const block = table.closest('[data-testid]');
              const name = table.querySelector('caption')?.textContent?.trim() || block?.getAttribute('data-testid') || table.className;
              offenders.push(`${name}: ${Math.round(width)}px in ${box.clientWidth}px`);
            }
          }
          const overflow = document.documentElement.scrollWidth - window.innerWidth;
          // What sticks out of the window (left of it on right-to-left pages): the outermost such elements, to name the cause.
          const sticksOut = el => {
            const r = el.getBoundingClientRect();
            return r.width > 0 && (r.right > window.innerWidth + 1 || r.left < -1);
          };
          const outside = overflow <= 0 ? [] : [...document.querySelectorAll('body *')]
            .filter(el => sticksOut(el) && !(el.parentElement && sticksOut(el.parentElement)) && !el.closest('.ci-table-scroll'))
            .slice(0, 6).map(el => `${el.tagName.toLowerCase()}.${[...el.classList].join('.')} (${Math.round(el.getBoundingClientRect().left)}..${Math.round(el.getBoundingClientRect().right)}px)`);
          return { offenders: [...new Set(offenders)], overflow, outside };
        }
        """;

    private sealed class Measurement
    {
        public string[] Offenders { get; set; } = [];
        public int Overflow { get; set; }
        public string[] Outside { get; set; } = [];
    }

    private static readonly SemaphoreSlim SeedGate = new(1, 1);
    private static bool seeded;

    /// <summary>
    /// Data for the analytics tables: real API requests of this session, and MCP tool calls with a long self-reported client label
    /// (minute and hourly buckets of the last hour, so the default range shows them whichever tier it reads).
    /// </summary>
    private async Task SeedAsync()
    {
        for (var i = 0; i < 3; i++) Assert.True((await Page.APIRequest.GetAsync("/api/v1/projects")).Ok);
        await SeedGate.WaitAsync();
        try
        {
            if (seeded) return;
            var instance = Server.Services.GetRequiredService<MonitoringInstance>().Name;
            await Server.WithScopeAsync(async sp =>
            {
                var db = sp.GetRequiredService<IMonitoringDb>();
                var admin = (await sp.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(AppServer.AdminUser))!.Id;
                var now = DateTimeOffset.UtcNow.AddMinutes(-2);
                foreach (var resolution in new[] { Resolution.Minute, Resolution.Hour })
                foreach (var tool in new[] { "search_knowledge", "get_entity_relationships", "analyze_change_impact" })
                    db.RequestMetrics.Add(new RequestMetric
                    {
                        ResolutionMinutes = resolution, BucketStart = Resolution.Floor(now, resolution), Instance = instance, Channel = RequestChannels.Mcp,
                        Transport = "http", Operation = tool, StatusCode = 200, ProjectId = SeededServerFixture.ShopProject, UserId = admin,
                        ClientLabel = "Visual Studio Code Insiders with a very long extension name (e2e)", AuthMethod = "cookie",
                        Count = 12, DurationSumMs = 12 * 35, DurationMaxMs = 80, Histogram = "0,0,0,12",
                    });
                await db.SaveChangesAsync();
            });
            seeded = true;
        }
        finally
        {
            SeedGate.Release();
        }
    }

    private async Task<string> ResolveAsync(string path)
    {
        if (path.Contains("{entity}", StringComparison.Ordinal))
        {
            var entity = (await Fixture.FindEntitiesAsync("Orders", "table")).First();
            path = path.Replace("{entity}", Uri.EscapeDataString(entity.Key), StringComparison.Ordinal);
        }
        return path.Replace("{run}", Fixture.ShopRun.Id.ToString("D"), StringComparison.Ordinal);
    }

    private async Task<Measurement> MeasureAsync()
    {
        await WaitForLoadedAsync();
        // Font substitution can change the intrinsic widths even after Blazor removed the skeleton.
        await Page.EvaluateAsync("() => document.fonts.ready.then(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))))");
        return await Page.EvaluateAsync<Measurement>(MeasureScript);
    }

    /// <summary>Measures the page and each of its tabs; returns the problems found ("" when everything fits).</summary>
    private async Task<List<string>> CheckPageAndTabsAsync(string path)
    {
        var problems = new List<string>();
        await GotoAsync(await ResolveAsync(path));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 }).First).ToBeVisibleAsync();
        void Collect(string where, Measurement m)
        {
            problems.AddRange(m.Offenders.Select(o => $"{where}: {o}"));
            if (m.Overflow > 0) problems.Add($"{where}: the page scrolls sideways by {m.Overflow}px: {string.Join(", ", m.Outside)}");
        }
        Collect(path, await MeasureAsync());
        var tabs = Page.Locator(".ci-shell-content [role=tablist] [role=tab]");
        var count = await tabs.CountAsync();
        for (var i = 0; i < count; i++)
        {
            var tab = tabs.Nth(i);
            if (!await tab.IsVisibleAsync() || await tab.GetAttributeAsync("aria-selected") == "true") continue;
            var name = (await tab.TextContentAsync())?.Trim();
            await tab.ClickAsync();
            await Expect(tab).ToHaveAttributeAsync("aria-selected", "true");
            Collect($"{path} [{name}]", await MeasureAsync());
            // A tab may add further tab lists (nested tabs): only the ones of the page itself are visited.
            count = Math.Min(count, await tabs.CountAsync());
        }
        return problems;
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Tables_fit_their_containers_at_1200_and_1440_px(string path)
    {
        await SeedAsync();
        var problems = new List<string>();
        foreach (var width in new[] { 1200, 1440 })
        {
            await Page.SetViewportSizeAsync(width, 900);
            problems.AddRange((await CheckPageAndTabsAsync(path)).Select(p => $"{width} px {p}"));
        }
        Assert.True(problems.Count == 0, "Tables wider than their container:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
        await AssertHealthyAsync();
    }

    /// <summary>
    /// The notification event type matrix in the languages with the longest channel names ("Correo electrónico", "Dans l'application",
    /// "Εντός εφαρμογής"): its headers wrap between words, so it fits its box at 1200 px (it was 864 px in a box of 846 px in Spanish).
    /// </summary>
    [Theory]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("el")]
    [InlineData("pt")]
    [InlineData("it")]
    public async Task The_notification_matrices_fit_in_long_languages(string language)
    {
        await Page.SetViewportSizeAsync(1200, 900);
        await GotoAsync("/");
        await SwitchLanguageAsync(language);
        await GotoAsync("/admin/notifications?tab=types");
        await Expect(Page.GetByTestId("ntf-type-matrix")).ToBeVisibleAsync();
        var problems = await CheckPageAndTabsAsync("/admin/notifications?tab=types");
        Assert.True(problems.Count == 0, $"Tables wider than their container at 1200 px in {language}:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_widest_tables_fit_in_arabic_and_the_pages_do_not_scroll_sideways_on_a_phone()
    {
        await Page.SetViewportSizeAsync(1200, 900);
        await SeedAsync();
        await GotoAsync("/");
        await SwitchLanguageAsync("ar");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        var problems = new List<string>();
        foreach (var path in new[] { "/projects", "/indexing", "/indexing/runs/{run}", "/admin/users", "/monitoring/api", "/monitoring/system", "/reports", "/admin/audit" })
            problems.AddRange(await CheckPageAndTabsAsync(path));
        Assert.True(problems.Count == 0, "Tables wider than their container at 1200 px in Arabic:" + Environment.NewLine + string.Join(Environment.NewLine, problems));

        await Page.SetViewportSizeAsync(390, 844);
        foreach (var path in new[] { "/projects", "/indexing", "/indexing/runs/{run}", "/admin/users", "/monitoring/api", "/monitoring/system", "/admin/audit" })
        {
            await GotoAsync(await ResolveAsync(path));
            var measurement = await MeasureAsync();
            Assert.True(measurement.Overflow <= 0, $"{path} scrolls sideways by {measurement.Overflow}px at 390 px in Arabic: {string.Join(", ", measurement.Outside)}");
        }

        // On a phone the projects list fits, and the row actions are one menu that opens over the table instead of being cut off.
        await GotoAsync("/projects");
        await WaitForLoadedAsync();
        var row = Page.Locator("tbody tr").Filter(new() { HasText = "Shop system" });
        await Expect(row.Locator(".ci-row-actions-inline")).ToBeHiddenAsync();
        var trigger = row.Locator(".ci-row-actions-menu [aria-haspopup=menu]");
        await Expect(trigger).ToBeVisibleAsync();
        Assert.True((await Page.EvaluateAsync<Measurement>(MeasureScript)).Offenders.Length == 0, "The projects list is wider than its box at 390 px.");
        await trigger.ClickAsync();
        var items = row.GetByRole(AriaRole.Menuitem);
        await Expect(items).ToHaveCountAsync(3);
        foreach (var item in await items.AllAsync()) await Expect(item).ToBeInViewportAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(items).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }
}
