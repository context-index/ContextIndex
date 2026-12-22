// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The main developer-console journey on an empty instance: first run → a project with several source folders → indexing
/// → search → the cited source lines → impact analysis → the MCP configuration for a coding agent.
/// </summary>
public sealed class ConsoleFlowTests(ServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    [Fact]
    public async Task First_run_to_multi_folder_project_search_source_lines_impact_and_mcp_configuration()
    {
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        var code = Server.CopyExample("shop-system", "flow-code");
        var docs = Server.CopyExample("legacy-docs", "flow-docs");

        // First run: the overview invites the administrator to add a project.
        await GotoAsync("/");
        var firstRun = Page.GetByTestId("first-run");
        await Expect(firstRun).ToContainTextAsync("Add your first project");
        await firstRun.GetByRole(AriaRole.Link, new() { Name = "Add project" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/projects/new$"));

        // Details.
        await Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Flow shop");
        await Expect(Page.GetByLabel("Project id")).ToHaveValueAsync("flow-shop");
        var next = Page.GetByRole(AriaRole.Button, new() { Name = "Next", Exact = true });
        await next.ClickAsync();

        // Sources: one code and one documentation folder, each validated against the source policy while typing.
        var codePath = Page.GetByLabel("Code folder 1: server path", new() { Exact = true });
        await codePath.FillAsync(code);
        await codePath.PressAsync("Tab");
        var docsPath = Page.GetByLabel("Documentation folder 1: server path", new() { Exact = true });
        await docsPath.FillAsync(docs);
        await docsPath.PressAsync("Tab");
        var paths = Page.GetByTestId("path-input");
        await Expect(paths).ToHaveCountAsync(2);
        await Expect(paths.Nth(0)).ToHaveAttributeAsync("data-state", "ok");
        await Expect(paths.Nth(1)).ToHaveAttributeAsync("data-state", "ok");
        await Expect(next).ToBeEnabledAsync();
        await next.ClickAsync();

        // Schedule (server default), database (SQLite), embedding model (system default) and review.
        await Expect(Page.Locator("#wizard-step")).ToHaveAttributeAsync("data-step", "schedule");
        foreach (var step in new[] { "database", "embedding", "review" })
        {
            await next.ClickAsync();
            await Expect(Page.Locator("#wizard-step")).ToHaveAttributeAsync("data-step", step);
        }
        var summary = Page.GetByRole(AriaRole.Complementary, new() { Name = "Project summary" });
        await Expect(summary).ToContainTextAsync("flow-shop");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Create and start indexing" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/projects/flow-shop$"));
        await ExpectSnackbarAsync("Project created. Indexing has been queued.");
        await OpenTabAsync("projects.id", "sources");
        await Expect(Page.GetByTestId("folder-editor")).ToHaveCountAsync(2);

        // Indexing completes (live update of the run history, no reload).
        await OpenTabAsync("projects.id", "indexing");
        var runs = Page.GetByTestId("runs-table");
        await Expect(runs.Locator("tbody tr").First).ToContainTextAsync("Succeeded", new() { Timeout = 90_000 });

        // Search → open the cited lines.
        await GotoAsync("/search?q=usp_CloseOrder&mode=keyword");
        var result = Page.Locator(".ci-result").Filter(new() { HasText = "database/schema.sql" }).First;
        await Expect(result).ToBeVisibleAsync();
        var open = result.GetByRole(AriaRole.Link, new() { NameRegex = new Regex("^Open at line \\d+$") });
        var line = Regex.Match(await open.InnerTextAsync(), "\\d+").Value;
        await open.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex($"/documents/\\d+\\?line={line}$"));
        await Expect(Page.Locator(".ci-line-hl")).ToHaveAttributeAsync("data-line", line);

        // Impact analysis of the orders table: the stored procedure depends on it.
        await GotoAsync("/impact?key=" + Uri.EscapeDataString("table:sales.orders"));
        await Expect(Page.Locator("#ci-main")).ToContainTextAsync("usp_CloseOrder", new() { Timeout = 30_000 });

        // MCP configuration for a remote coding agent, copied to the clipboard.
        await GotoAsync("/developers");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Remote · HTTP" }).ClickAsync();
        var mcpUrl = Server.BaseUrl + "/mcp";
        await Expect(Page.GetByTestId("mcp-endpoint")).ToHaveTextAsync(mcpUrl);
        var config = Page.GetByRole(AriaRole.Tabpanel).Locator(".ci-codeblock").First;
        var copied = await CopyAndReadClipboardAsync(config.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^Copy") }),
            text => text.Contains(mcpUrl, StringComparison.Ordinal), "the MCP client configuration");
        Assert.Contains("contextindex", copied, StringComparison.Ordinal);
        await ExpectSnackbarAsync("Copied to the clipboard.");
        await AssertHealthyAsync();
    }
}

/// <summary>Phone-sized viewport: navigation drawer, no horizontal page scrolling, and basic accessibility checks per page.</summary>
public sealed class ResponsiveAndAccessibilityTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    public static TheoryData<string> Pages => new()
    {
        "/", "/search?q=orders", "/explore?q=Order", "/impact?key=table%3Asales.orders", "/projects", "/projects/shop", "/projects/new",
        "/indexing", "/developers", "/admin/settings", "/admin/users", "/admin/models",
        "/operations", "/monitoring/system", "/monitoring/api", "/monitoring/mcp", "/monitoring/search", "/monitoring/models", "/admin/monitoring",
        "/projects/shop/statistics", "/graph", "/graph/architecture", "/graph/files?project=shop", "/graph/knowledge?focus=table%3Asales.orders",
        "/graph/cross-project", "/chat", "/admin/ai-models", "/release-notes", "/license", "/admin/database-connections",
    };

    [Fact]
    public async Task Phone_viewport_uses_a_navigation_drawer()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync("/");
        var navigation = Page.GetByTestId("side-nav");
        await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = "Search", Exact = true })).Not.ToBeInViewportAsync();
        var open = Page.GetByRole(AriaRole.Button, new() { Name = "Open navigation" });
        await open.ClickAsync();
        await Expect(open).ToHaveAttributeAsync("aria-expanded", "true");
        await navigation.GetByRole(AriaRole.Link, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/search$"));
        await Expect(Page.Locator(".ci-shell")).ToHaveAttributeAsync("data-drawer", "closed");
        await AssertHealthyAsync();
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Page_fits_a_phone_viewport_and_passes_basic_accessibility_checks(string path)
    {
        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync(path);
        await WaitForLoadedAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveCountAsync(1);

        var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        if (overflow > 0)
        {
            // Name the widest offenders (outside horizontally scrolling regions) to make the failure actionable.
            var offenders = await Page.EvaluateAsync<string[]>(OverflowProbe);
            Assert.Fail($"{path}: the page scrolls horizontally by {overflow}px at 390px width:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
        }

        var problems = await Page.EvaluateAsync<string[]>(AccessibilityProbe);
        Assert.True(problems.Length == 0, $"{path}:{Environment.NewLine}{string.Join(Environment.NewLine, problems)}");
        await AssertHealthyAsync();
    }

    private const string OverflowProbe = """
        () => {
          const scrolls = el => { for (let p = el.parentElement; p; p = p.parentElement) { const o = getComputedStyle(p).overflowX; if (o === 'auto' || o === 'scroll' || o === 'hidden') return true; } return false; };
          return [...document.querySelectorAll('body *')]
            .filter(el => el.getBoundingClientRect().right > window.innerWidth + 1 && !scrolls(el))
            .slice(0, 8)
            .map(el => `${Math.round(el.getBoundingClientRect().right)}px ${el.tagName.toLowerCase()}.${[...el.classList].join('.')}`);
        }
        """;

    /// <summary>
    /// Structural checks in the spirit of axe-core's critical rules: document language, one main landmark, accessible names
    /// for interactive elements and form controls, alternative text for images, valid ARIA references and unique ids.
    /// </summary>
    private const string AccessibilityProbe = """
        () => {
          const problems = [];
          const visible = el => !!(el.offsetWidth || el.offsetHeight || el.getClientRects().length) && getComputedStyle(el).visibility !== 'hidden';
          const describe = el => el.outerHTML.slice(0, 140);
          const byIds = ids => ids.split(/\s+/).map(id => document.getElementById(id)).filter(Boolean);
          const name = el => {
            const labelledBy = el.getAttribute('aria-labelledby');
            if (labelledBy) { const text = byIds(labelledBy).map(e => e.textContent.trim()).join(' '); if (text) return text; }
            const aria = el.getAttribute('aria-label'); if (aria && aria.trim()) return aria.trim();
            if (el.labels && el.labels.length) { const text = [...el.labels].map(l => l.textContent.trim()).join(' '); if (text) return text; }
            const text = (el.innerText || el.textContent || '').trim(); if (text && !['INPUT', 'SELECT', 'TEXTAREA'].includes(el.tagName)) return text;
            const img = el.querySelector('img[alt]'); if (img && img.alt.trim()) return img.alt.trim();
            const title = el.getAttribute('title'); if (title && title.trim()) return title.trim();
            if (el.tagName === 'INPUT' && ['submit', 'button'].includes(el.type) && el.value) return el.value;
            return '';
          };
          if (!document.documentElement.lang) problems.push('html has no lang attribute');
          if (document.querySelectorAll('main').length !== 1) problems.push('expected exactly one main landmark');
          for (const el of document.querySelectorAll('a[href], button, [role=button], [role=tab], [role=radio], [role=switch], [role=menuitem], [role=checkbox]'))
            if (visible(el) && !name(el)) problems.push('no accessible name: ' + describe(el));
          for (const el of document.querySelectorAll('input:not([type=hidden]), select, textarea'))
            if (visible(el) && !name(el)) problems.push('form control without label: ' + describe(el));
          for (const img of document.querySelectorAll('img'))
            if (!img.hasAttribute('alt')) problems.push('img without alt: ' + describe(img));
          for (const el of document.querySelectorAll('[aria-labelledby], [aria-describedby], [aria-controls]'))
            for (const attr of ['aria-labelledby', 'aria-describedby'])
              if (el.hasAttribute(attr) && byIds(el.getAttribute(attr)).length === 0) problems.push(attr + ' points nowhere: ' + describe(el));
          const ids = [...document.querySelectorAll('[id]')].map(e => e.id).filter(Boolean);
          const duplicates = [...new Set(ids.filter((id, i) => ids.indexOf(id) !== i))];
          if (duplicates.length) problems.push('duplicate ids: ' + duplicates.join(', '));
          return problems;
        }
        """;
}
