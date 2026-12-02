// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Accessibility;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Accessibility audit against WCAG 2.1 AA (eCH-0059; docs/ACCESSIBILITY-AUDIT.md, website page "Accessibility statement"). Every page
/// and the main dialogs are checked with axe-core in English and in Arabic (right to left) in the light theme (the dark theme is the Dark
/// Mode plugin's, which the test host does not install): a new serious or critical violation fails, known ones are in the reviewed
/// baseline (Accessibility/axe-baseline.json). The checks axe cannot make are automated where a browser can decide them: the language
/// and direction of the page, the skip link and the landmarks, a visible focus, Escape and the focus return of dialogs, and reflow at
/// 320 CSS pixels (WCAG 1.4.10, which also covers 200 % and 400 % zoom of a 1280 px window).
/// </summary>
public sealed class AccessibilityTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    /// <summary>The audited pages of a signed-in administrator (route templates; the placeholders are filled from the seeded data).</summary>
    public static readonly IReadOnlyList<string> SignedInPages =
    [
        "/", "/search", "/search?q=orders", "/documents/{document}", "/explore", "/explore?q=Orders", "/explore/entity?key={entity}",
        "/explore/table?name=sales.Orders", "/explore/hierarchy?project=shop", "/impact?key={entity}", "/graph", "/graph/architecture",
        "/graph/files?project=shop", "/graph/knowledge?focus=table%3Asales.orders", "/graph/cross-project", "/projects", "/projects/new",
        "/projects/shop", "/projects/shop/features", "/projects/shop/statistics", "/indexing", "/indexing/runs/{run}", "/reports",
        "/developers", "/chat", "/support", "/release-notes", "/license", "/account/api-keys", "/account/profile",
        "/account/notifications", "/account/usage", "/admin/settings", "/admin/database", "/admin/database-connections", "/admin/models",
        "/admin/ai-models", "/admin/ai-models/events", "/admin/users", "/admin/sign-in", "/admin/plugins", "/admin/plugins/store",
        "/admin/audit", "/admin/logs", "/admin/diagnostics", "/admin/notifications", "/admin/observability", "/admin/oauth-clients",
        "/admin/updates", "/admin/usage-statistics", "/admin/monitoring", "/operations", "/monitoring/system", "/monitoring/api",
        "/monitoring/mcp", "/monitoring/search", "/monitoring/models", "/monitoring/chat", "/monitoring/tokens", "/ui-kit",
    ];

    /// <summary>The audited pages without a sign-in (static server-rendered account pages and the error page).</summary>
    public static readonly IReadOnlyList<string> AnonymousPages =
        ["/account/login", "/account/forgot-password", "/account/recover", "/account/sign-in-link", "/error"];

    public static readonly IReadOnlyList<string> Languages = ["en", "ar"];

    public static TheoryData<string, string> SignedInCases => Cases(SignedInPages);

    public static TheoryData<string, string> AnonymousCases => Cases(AnonymousPages);

    private static TheoryData<string, string> Cases(IEnumerable<string> pages)
    {
        var data = new TheoryData<string, string>();
        foreach (var language in Languages)
        foreach (var page in pages)
            data.Add(page, language);
        return data;
    }

    [Theory]
    [MemberData(nameof(SignedInCases))]
    public async Task Signed_in_page_has_no_new_serious_or_critical_violations(string page, string language)
    {
        await OpenAsync(page, language);
        await AssertPageLanguageAsync(language);
        await AssertNoNewViolationsAsync(page, language);
    }

    [Theory]
    [MemberData(nameof(AnonymousCases))]
    public async Task Anonymous_page_has_no_new_serious_or_critical_violations(string page, string language)
    {
        await SwitchUserAsync(null, null);
        await Page.GotoAsync($"/culture/set?culture={language}&returnUrl={Uri.EscapeDataString(page)}");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", language);
        await AssertPageLanguageAsync(language);
        await AssertNoNewViolationsAsync(page, language);
    }

    /// <summary>The main dialogs and popups, each audited while open; Escape closes it and the focus goes back to the control that opened it.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Dialogs_have_no_new_violations_close_with_escape_and_return_the_focus(string language)
    {
        // A modal dialog (native <dialog>, showModal): the new user form.
        await OpenAsync("/admin/users", language);
        await AuditPopupAsync("dialog:user", language, Page.Locator("main .ci-page-header button.ci-btn-primary").First, Page.GetByTestId("user-dialog"));

        // A modal dialog with a form of several fields: the new embedding profile.
        await OpenAsync("/admin/models", language);
        await AuditPopupAsync("dialog:embedding-profile", language, Page.Locator("main .ci-page-header button.ci-btn-primary").First, Page.GetByTestId("profile-dialog"));

        // The side sheet of the notifications (Drawer: a native <dialog> as well).
        await OpenAsync("/", language);
        await AuditPopupAsync("drawer:notifications", language, Page.GetByTestId("notification-bell"), Page.GetByTestId("notification-drawer"));

        // The global search: a combobox with its listbox.
        await OpenAsync("/", language);
        var search = Page.Locator("[data-testid=global-search] input");
        await search.FocusAsync();
        await search.FillAsync("order");
        await Expect(Page.GetByTestId("gs-listbox")).ToBeVisibleAsync();
        await AuditOpenAsync("popup:global-search", language);
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.GetByTestId("gs-panel")).ToHaveCountAsync(0);
        Assert.True(await search.EvaluateAsync<bool>("e => e === document.activeElement"), "The focus stays in the search field after Escape.");

        // The user menu (a menu button with menuitems).
        await OpenAsync("/", language);
        var menu = Page.GetByTestId("user-menu");
        await menu.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page.GetByRole(AriaRole.Menu)).ToBeVisibleAsync();
        await AuditOpenAsync("popup:user-menu", language);
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.GetByRole(AriaRole.Menu)).ToHaveCountAsync(0);
        Assert.True(await menu.EvaluateAsync<bool>("e => e === document.activeElement || e.contains(document.activeElement)"),
            "The focus goes back to the user menu button after Escape.");
        await AssertHealthyAsync();
    }

    /// <summary>
    /// After a navigation the focus is on the page's level-1 heading (Routes.razor, FocusOnNavigate: screen readers announce the new page).
    /// From the top of the page (as after the address bar) the first Tab reaches the skip link; it is visible while focused and moves the
    /// focus to the main landmark.
    /// </summary>
    [Theory]
    [InlineData("/", "en")]
    [InlineData("/admin/settings", "en")]
    [InlineData("/", "ar")]
    public async Task Skip_link_is_the_first_stop_and_moves_the_focus_to_the_main_content(string page, string language)
    {
        await OpenAsync(page, language);
        await Expect(Page.Locator("main h1").First).ToBeFocusedAsync();
        await StartFromTheTopAsync();
        await Page.Keyboard.PressAsync("Tab");
        var skip = Page.Locator(".ci-skip-link");
        Assert.True(await skip.EvaluateAsync<bool>("e => e === document.activeElement"), "The skip link is the first Tab stop.");
        await Expect(skip).ToBeVisibleAsync();
        var box = await skip.BoundingBoxAsync();
        Assert.True(box is { Width: > 1, Height: > 1 } && box.Y >= 0, $"The focused skip link is on screen ({box?.X},{box?.Y} {box?.Width}x{box?.Height}).");
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page.Locator("#ci-main")).ToBeFocusedAsync();

        // Landmarks: one main, one banner (the top bar), the navigation and the complementary sidebar; one level-1 heading.
        await Expect(Page.Locator("main")).ToHaveCountAsync(1);
        await Expect(Page.GetByRole(AriaRole.Navigation).First).ToBeAttachedAsync();
        await Expect(Page.Locator("main h1")).ToHaveCountAsync(1);
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Every control the keyboard reaches in the first 40 Tab stops shows a focus indicator (an outline or a box shadow that differs from the
    /// unfocused state), and the focus never gets stuck (no keyboard trap: each Tab moves it).
    /// </summary>
    [Theory]
    [InlineData("/", "en")]
    [InlineData("/admin/settings", "en")]
    [InlineData("/search?q=orders", "ar")]
    public async Task Keyboard_focus_is_always_visible_and_never_trapped(string page, string language)
    {
        await OpenAsync(page, language);
        await StartFromTheTopAsync();
        var seen = new List<string>();
        var invisible = new List<string>();
        string? previous = null;
        var stuck = 0;
        for (var i = 0; i < 40; i++)
        {
            await Page.Keyboard.PressAsync("Tab");
            var state = await Page.EvaluateAsync<FocusState>(FocusProbe);
            if (state.Path == previous)
            {
                if (++stuck >= 3) Assert.Fail($"The focus is stuck on {state.Path} on {page}.");
                continue;
            }
            stuck = 0;
            previous = state.Path;
            seen.Add(state.Path);
            if (!state.Visible) invisible.Add(state.Path);
        }
        Assert.True(seen.Count > 5, $"Tab reached only {seen.Count} controls on {page}.");
        Assert.True(invisible.Count == 0, $"Focus without a visible indicator on {page} ({language}): {string.Join(", ", invisible)}");
    }

    /// <summary>WCAG 1.4.10 reflow: at 320 CSS pixels (a 1280 px window at 400 % zoom) no page scrolls horizontally; wide tables and code scroll inside their own box.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Pages_reflow_at_320_css_pixels(string language)
    {
        await Page.SetViewportSizeAsync(320, 640);
        var overflowing = new List<string>();
        foreach (var page in new[]
                 {
                     "/", "/search?q=orders", "/projects", "/projects/shop", "/indexing", "/chat", "/admin/settings", "/admin/users",
                     "/admin/models", "/admin/ai-models", "/admin/plugins", "/admin/diagnostics", "/admin/audit", "/monitoring/system", "/account/profile",
                 })
        {
            await OpenAsync(page, language);
            var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
            if (overflow > 1)
                overflowing.Add($"{page} (+{overflow} px: {await Page.EvaluateAsync<string>(WidestElement)})");
        }
        Assert.True(overflowing.Count == 0, $"Pages that scroll horizontally at 320 px ({language}): {string.Join(", ", overflowing)}");
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("en")]
    public async Task Model_catalog_directory_wraps_at_phone_width(string language)
    {
        await Page.SetViewportSizeAsync(320, 640);
        await OpenAsync("/admin/models", language);
        var description = Page.Locator("#catalog .ci-section-desc");
        // The runner's temporary directory can have a much longer component than the local path.
        var directory = Path.Combine(this.Server.DataDirectory, "models");
        await Expect(description).ToContainTextAsync(directory);
        var overflow = await description.EvaluateAsync<int>("""
            (el, directory) => {
                el.textContent = el.textContent.replace(directory, '/var/folders/q2/p1t6rgxj5fj32g1dc7dmd49r0000gn/T/ci-e2e-example/data/models');
                return el.scrollWidth - el.clientWidth;
            }
            """, directory);
        Assert.InRange(overflow, 0, 1);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Moves the sequential focus starting point to the top of the document (as when the focus comes from the address bar).</summary>
    private Task StartFromTheTopAsync() => Page.EvaluateAsync("""
        () => {
          document.body.setAttribute('tabindex', '-1');
          document.body.focus();
          document.body.removeAttribute('tabindex');
        }
        """);

    private async Task OpenAsync(string template, string language)
    {
        var path = await FillAsync(template);
        // Set the language and open the requested route in one navigation, including for a fresh page.
        var target = await IsCultureAsync(language) ? path : $"/culture/set?culture={language}&returnUrl={Uri.EscapeDataString(path)}";
        await GotoAsync(target);
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", language);
        await Expect(Page.Locator("main").First).ToBeVisibleAsync();
        // The component gallery shows the loading skeletons on purpose.
        if (template != "/ui-kit") await WaitForLoadedAsync();
    }

    private async Task<bool> IsCultureAsync(string language)
    {
        var cookie = (await Context.CookiesAsync()).FirstOrDefault(c => c.Name == ".AspNetCore.Culture")?.Value;
        return cookie is null ? language == "en" : Uri.UnescapeDataString(cookie).Contains("uic=" + language, StringComparison.Ordinal);
    }

    private async Task<string> FillAsync(string template)
    {
        if (!template.Contains('{', StringComparison.Ordinal)) return template;
        var hit = await Fixture.FirstHitAsync("usp_CloseOrder", SeededServerFixture.ShopProject);
        var entity = (await Fixture.FindEntitiesAsync("Orders", "table")).First();
        return template.Replace("{document}", hit.DocumentId.ToString(), StringComparison.Ordinal)
            .Replace("{entity}", Uri.EscapeDataString(entity.Key), StringComparison.Ordinal)
            .Replace("{run}", Fixture.ShopRun.Id.ToString("D"), StringComparison.Ordinal);
    }

    /// <summary>WCAG 3.1.1 and the right-to-left layout: the page's language and writing direction are those of the UI language.</summary>
    private async Task AssertPageLanguageAsync(string language)
    {
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", language);
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", language == "ar" ? "rtl" : "ltr");
    }

    private async Task AssertNoNewViolationsAsync(string page, string language)
    {
        var findings = await AxeAudit.RunAsync(Page);
        AxeAudit.Save(page, language, "light", findings);
        var fresh = AxeAudit.NewBlocking(findings, page, language);
        Assert.True(fresh.Count == 0, AxeAudit.Describe(page, language, fresh));
    }

    private async Task AuditOpenAsync(string name, string language)
    {
        var findings = await AxeAudit.RunAsync(Page);
        AxeAudit.Save(name, language, "light", findings);
        var fresh = AxeAudit.NewBlocking(findings, name, language);
        Assert.True(fresh.Count == 0, AxeAudit.Describe(name, language, fresh));
    }

    private async Task AuditPopupAsync(string name, string language, ILocator opener, ILocator popup)
    {
        await opener.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(popup).ToBeVisibleAsync();
        Assert.True(await popup.EvaluateAsync<bool>("e => e.contains(document.activeElement)"), $"{name}: the focus moves into the dialog when it opens.");
        await AuditOpenAsync(name, language);
        await Page.Keyboard.PressAsync("Escape");
        await Expect(popup).ToBeHiddenAsync();
        Assert.True(await opener.EvaluateAsync<bool>("e => e === document.activeElement || e.contains(document.activeElement)"),
            $"{name}: the focus goes back to the control that opened it.");
    }

    /// <summary>The innermost elements that reach past the window's edge (for the failure message of the reflow test).</summary>
    private const string WidestElement = """
        () => {
          const width = window.innerWidth, rtl = document.documentElement.dir === 'rtl';
          const beyond = e => { const r = e.getBoundingClientRect(); return r.width > 0 && (rtl ? r.left < -1 : r.right > width + 1); };
          // Inside a box that scrolls or clips sideways (a table's scroll box) an element may reach past the edge without widening the page.
          const clipped = e => { for (let n = e.parentElement; n && n !== document.body; n = n.parentElement) {
              if (['auto', 'scroll', 'hidden', 'clip'].includes(getComputedStyle(n).overflowX)) return true; } return false; };
          const out = [...document.querySelectorAll('body *')].filter(e => beyond(e) && !clipped(e) && ![...e.children].some(beyond));
          return out.slice(0, 3).map(e => {
            const named = e.closest('[data-ui-id], [data-testid]');
            const where = named ? ` in [${named.getAttribute('data-ui-id') || named.getAttribute('data-testid')}]` : '';
            return e.tagName.toLowerCase() + (e.classList.length ? '.' + [...e.classList].slice(0, 2).join('.') : '') + where;
          }).join(', ');
        }
        """;

    private sealed class FocusState
    {
        public string Path { get; set; } = "";
        public bool Visible { get; set; }
    }

    /// <summary>
    /// The focused element (a short CSS path) and whether it shows a focus indicator: a visible outline on it, or a box shadow, border or
    /// background on it or on one of its three closest ancestors (<c>:focus-within</c>, e.g. the frame of a text field) that differs from the
    /// unfocused look. The unfocused look is measured on a shallow, unfocused copy of the element placed next to it.
    /// </summary>
    private const string FocusProbe = """
        () => {
          const e = document.activeElement;
          if (!e || e === document.body) return { path: 'body', visible: true };
          // A number per element, so that two links with the same structure (the entries of the sidebar) are told apart.
          const ids = window.__ciFocusIds || (window.__ciFocusIds = new WeakMap());
          if (!ids.has(e)) ids.set(e, window.__ciFocusSeq = (window.__ciFocusSeq || 0) + 1);
          const path = '#' + ids.get(e) + ' ' + (el => { const parts = []; for (let n = el; n && n.nodeType === 1 && parts.length < 4; n = n.parentElement) {
              let p = n.tagName.toLowerCase(); if (n.id) { p += '#' + n.id; parts.unshift(p); break; }
              const t = n.getAttribute('data-testid') || n.getAttribute('data-ui-id'); if (t) p += `[${t}]`;
              else if (n.classList.length) p += '.' + [...n.classList].slice(0, 2).join('.');
              parts.unshift(p); } return parts.join(' > '); })(e);
          const style = getComputedStyle(e);
          if (style.outlineStyle !== 'none' && parseFloat(style.outlineWidth) > 0) return { path, visible: true };
          const look = s => [s.boxShadow, s.borderTopColor, s.borderBottomColor, s.borderTopWidth, s.backgroundColor, s.outlineStyle, s.textDecorationLine].join('|');
          for (let n = e, depth = 0; n && n !== document.body && depth < 4; n = n.parentElement, depth++) {
            const focused = look(getComputedStyle(n));
            const copy = n.cloneNode(false);
            copy.removeAttribute('id'); copy.removeAttribute('autofocus'); copy.setAttribute('tabindex', '-1'); copy.setAttribute('aria-hidden', 'true');
            copy.style.position = 'absolute'; copy.style.insetInlineStart = '-9999px'; copy.style.top = '0';
            (n.parentElement || document.body).appendChild(copy);
            const plain = look(getComputedStyle(copy));
            copy.remove();
            if (plain !== focused) return { path, visible: true };
          }
          return { path, visible: false };
        }
        """;
}
