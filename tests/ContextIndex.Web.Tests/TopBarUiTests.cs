// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using static ContextIndex.Web.Tests.Dom;
using System.Globalization;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The top bar's support heart (a link to the support page between the notifications and the language picker, shown while the support
/// page is) and the closing of its popups: the user menu closes on Escape (focus back on its button), on a press or focus outside and
/// Escape elsewhere (<c>ci.popup</c> in js/ci.js, which calls <see cref="Menu.CloseFromOutside"/>), after choosing an item and on navigation.
/// </summary>
public sealed class TopBarUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    public TopBarUiTests()
    {
        UseCulture("en");
        context.Renderer.SetRendererInfo(new RendererInfo("Server", isInteractive: true));
    }

    private static void UseCulture(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(code);
    }

    private IRenderedComponent<TopBar> RenderTopBar(bool showSupport) => context.Render<TopBar>(p => p
        .Add(c => c.Crumbs, [new Crumb("Workspace"), new Crumb("Projects")])
        .Add(c => c.UserName, "alice")
        .Add(c => c.ShowSupport, showSupport)
        .Add(c => c.Status, "<button type=\"button\" data-testid=\"notification-bell\"></button>"));

    private static string Source(params string[] path) => File.ReadAllText(Path.Combine([TestHost.RepositoryRoot(), "src", "ContextIndex.Web", .. path]));

    // ------------------------------------------------------------------ the support heart

    [Fact]
    public void The_heart_sits_between_the_notifications_and_the_language_picker_and_opens_the_support_page()
    {
        var cut = RenderTopBar(showSupport: true);

        var tools = One(cut, ".ci-topbar-tools").Children.Select(e => e.GetAttribute("data-testid") ?? e.ClassName).ToList();
        var heart = tools.IndexOf("support-heart");
        Assert.True(heart > 0, string.Join(", ", tools));
        Assert.Equal("notification-bell", tools[heart - 1]);
        Assert.Equal("language-picker", tools[heart + 1]);

        var link = One(cut, "[data-testid=support-heart]");
        Assert.Equal("a", link.LocalName);
        Assert.Equal("/support", link.GetAttribute("href"));
        // An in-app link: no new tab.
        Assert.Null(link.GetAttribute("target"));
        Assert.Equal("Do you like ContextIndex? Support the project", link.GetAttribute("aria-label"));
        Assert.Equal(link.GetAttribute("aria-label"), link.GetAttribute("title"));
        // The same secondary icon button as the help icon of the top bar.
        Assert.Contains("ci-btn-secondary", link.ClassList);
        Assert.Contains("ci-btn-icon", link.ClassList);
        Assert.Contains("ci-topbar-support", link.ClassList);
        Assert.NotNull(link.QuerySelector("svg.ci-icon"));
    }

    [Fact]
    public void Without_the_support_page_there_is_no_heart()
    {
        var cut = RenderTopBar(showSupport: false);
        Assert.Empty(All(cut, "[data-testid=support-heart]"));
        Assert.DoesNotContain("/support", cut.Markup, StringComparison.Ordinal);
        Assert.NotNull(One(cut, "[data-testid=language-picker]"));
    }

    /// <summary>The heart and the navigation entry follow the same switch (ContextIndex:Support:Enabled), so neither leads to a hidden page.</summary>
    [Fact]
    public void The_heart_follows_the_same_option_as_the_support_page_entry()
    {
        var top = Source("Components", "Layout", "ShellTopBar.razor");
        var sidebar = Source("Components", "Layout", "ShellSidebar.razor");
        Assert.Contains("ShowSupport=\"@Options.Support.Enabled\"", top, StringComparison.Ordinal);
        // The client agent gates (NavGates) add to the hidden entries; the support entry still follows the option.
        Assert.Contains("(Options.Support.Enabled ? null : SupportHidden)", sidebar, StringComparison.Ordinal);
    }

    /// <summary>
    /// Only that switch hides the heart: no window width does (TopBarLayoutTests measures 320, 360 and 430 px). Small phones make room with
    /// a flag-only language picker and, below 360 px, without the help icon (the user menu keeps Documentation).
    /// </summary>
    [Fact]
    public void No_window_width_hides_the_heart()
    {
        var css = Source("Components", "UI", "TopBar.razor.css");
        // The innermost rules (also inside @media) whose declarations hide something.
        var hidden = System.Text.RegularExpressions.Regex.Matches(css, @"([^{}]+)\{([^{}]*)\}")
            .Where(m => System.Text.RegularExpressions.Regex.IsMatch(m.Groups[2].Value, @"display:\s*none"))
            .Select(m => m.Groups[1].Value.Trim()).ToList();
        Assert.DoesNotContain(hidden, selector => selector.Contains("ci-topbar-support", StringComparison.Ordinal));
        Assert.Contains(hidden, selector => selector.Contains(".ci-topbar-help", StringComparison.Ordinal));
        Assert.Contains("<HelpLink BaseUrl=\"@DocumentationBaseUrl\" Version=\"@DocumentationVersion\" Class=\"ci-topbar-help\" />", Source("Components", "UI", "TopBar.razor"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Do you like ContextIndex? Support the project")]
    [InlineData("de", "Gefällt dir ContextIndex? Unterstütze das Projekt")]
    [InlineData("ar", "هل أعجبك ContextIndex؟ ادعم المشروع")]
    [InlineData("fr", "Vous aimez ContextIndex ? Soutenez le projet")]
    [InlineData("it", "Ti piace ContextIndex? Sostieni il progetto")]
    [InlineData("es", "¿Le gusta ContextIndex? Apoye el proyecto")]
    [InlineData("pt", "Gosta do ContextIndex? Apoie o projeto")]
    [InlineData("el", "Σας αρέσει το ContextIndex; Υποστηρίξτε το έργο")]
    [InlineData("tr", "ContextIndex'i beğendiniz mi? Projeyi destekleyin")]
    public void The_heart_is_named_in_every_ui_language(string culture, string label)
    {
        UseCulture(culture);
        var link = One(RenderTopBar(showSupport: true), "[data-testid=support-heart]");
        Assert.Equal(label, link.GetAttribute("aria-label"));
        Assert.Equal(label, link.GetAttribute("title"));
    }

    // ------------------------------------------------------------------ closing the user menu

    private IRenderedComponent<UserMenu> OpenUserMenu()
    {
        var cut = context.Render<UserMenu>(p => p.Add(c => c.UserName, "admin").Add(c => c.Role, "Administrator"));
        One(cut, "[data-testid=user-menu]").Click();
        Assert.Equal("true", One(cut, "[data-testid=user-menu]").GetAttribute("aria-expanded"));
        Assert.NotNull(One(cut, "[role=menu]"));
        return cut;
    }

    private static void AssertClosed(IRenderedComponent<UserMenu> cut)
    {
        cut.WaitForAssertion(() =>
        {
            Assert.Equal("false", One(cut, "[data-testid=user-menu]").GetAttribute("aria-expanded"));
            Assert.Empty(All(cut, "[role=menu]"));
        }, TestHost.Wait);
    }

    [Fact]
    public void The_open_menu_registers_with_the_shared_popup_closing_and_has_no_backdrop()
    {
        var cut = OpenUserMenu();

        var bind = Assert.Single(context.JSInterop.Invocations, i => i.Identifier == "ci.popup.bind");
        Assert.Equal(3, bind.Arguments.Count);
        // The former position: fixed backdrop only covered the top bar (its backdrop filter is the containing block of fixed elements).
        Assert.Empty(All(cut, ".ci-menu-backdrop"));
        Assert.DoesNotContain("position: fixed", Source("Components", "UI", "Menu.razor.css"), StringComparison.Ordinal);
    }

    [Fact]
    public void Escape_closes_the_menu_and_returns_the_focus_to_its_button()
    {
        var cut = OpenUserMenu();
        var focusesBefore = context.JSInterop.Invocations.Count(i => i.Identifier == "Blazor._internal.domWrapper.focus");

        One(cut, "[role=menuitem]").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        AssertClosed(cut);
        var focus = context.JSInterop.Invocations.Where(i => i.Identifier == "Blazor._internal.domWrapper.focus").ToList();
        Assert.Equal(focusesBefore + 1, focus.Count);
        // The focus goes to the menu's button: the element the menu registered as its trigger (ci.popup.bind(root, owner, trigger)).
        var trigger = Assert.IsType<ElementReference>(context.JSInterop.Invocations.Single(i => i.Identifier == "ci.popup.bind").Arguments[2]);
        var focused = Assert.IsType<ElementReference>(focus[^1].Arguments[0]);
        Assert.Equal(trigger.Id, focused.Id);
        Assert.Single(context.JSInterop.Invocations, i => i.Identifier == "ci.popup.unbind");
    }

    [Fact]
    public async Task A_press_outside_closes_the_menu()
    {
        var cut = OpenUserMenu();

        // What js/ci.js calls for a pointer press, a focus or Escape outside the menu.
        await cut.FindComponent<Menu>().Instance.CloseFromOutside();

        AssertClosed(cut);
        // The script already dropped the registration: no second unbind.
        Assert.DoesNotContain(context.JSInterop.Invocations, i => i.Identifier == "ci.popup.unbind");
        // The menu opens again afterwards (and registers again).
        One(cut, "[data-testid=user-menu]").Click();
        Assert.Equal("true", One(cut, "[data-testid=user-menu]").GetAttribute("aria-expanded"));
        Assert.Equal(2, context.JSInterop.Invocations.Count(i => i.Identifier == "ci.popup.bind"));
    }

    [Theory]
    [InlineData("/account/profile")]
    [InlineData("/account/api-keys")]
    [InlineData("/developers")]
    [InlineData("/release-notes")]
    public void Choosing_an_item_closes_the_menu(string href)
    {
        var cut = OpenUserMenu();

        One(cut, $"a[role=menuitem][href='{href}']").Click();

        AssertClosed(cut);
    }

    [Fact]
    public void A_navigation_closes_the_open_menu()
    {
        var cut = OpenUserMenu();

        cut.InvokeAsync(() => context.Services.GetRequiredService<NavigationManager>().NavigateTo("/projects"));

        AssertClosed(cut);
    }

    [Fact]
    public void The_trigger_still_toggles_the_menu()
    {
        var cut = OpenUserMenu();
        One(cut, "[data-testid=user-menu]").Click();
        AssertClosed(cut);
    }

    // ------------------------------------------------------------------ the notifications sheet

    [Fact]
    public void The_notifications_sheet_closes_on_a_click_on_its_scrim()
    {
        var light = context.Render<Drawer>(p => p.Add(c => c.Title, "Notifications").Add(c => c.LightDismiss, true).Add(c => c.Open, true));
        Assert.Equal("true", One(light, "dialog").GetAttribute("data-ci-light-dismiss"));
        var plain = context.Render<Drawer>(p => p.Add(c => c.Title, "Options").Add(c => c.Open, true));
        Assert.Null(One(plain, "dialog").GetAttribute("data-ci-light-dismiss"));

        Assert.Contains("TestId=\"notification-drawer\" LightDismiss=\"true\"", Source("Components", "Shared", "NotificationBell.razor"), StringComparison.Ordinal);
        var script = Source("wwwroot", "js", "ci.js");
        Assert.Contains("element.dataset.ciLightDismiss !== \"true\"", script, StringComparison.Ordinal);
        Assert.Contains("window.ci.popup = popup;", script, StringComparison.Ordinal);
    }

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }
}
