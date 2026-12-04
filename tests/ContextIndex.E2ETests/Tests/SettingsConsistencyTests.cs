// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

public sealed class SettingsConsistencyTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    [Fact]
    public async Task A_switch_of_the_resource_limits_shows_the_save_bar()
    {
        await this.GotoAsync("/admin/settings?tab=indexing-search");
        var bar = this.Page.Locator("[data-ui-id='admin.settings.save-bar']");
        var toggle = this.Page.Locator("#settings-background-priority");
        var before = await toggle.IsCheckedAsync();
        await Expect(bar).ToHaveCountAsync(0);
        await toggle.ClickAsync();
        await Expect(bar).ToBeVisibleAsync();
        await this.Page.Locator("[data-ui-id='admin.settings.discard-changes']").ClickAsync();
        await Expect(bar).ToHaveCountAsync(0);
        await Expect(toggle).ToBeCheckedAsync(new() { Checked = before });
    }

    [Theory]
    [InlineData("/admin/settings?tab=general", "admin.settings", "#settings-default-interval-minutes")]
    [InlineData("/admin/monitoring", "admin.monitoring", "#ms-stale-index-hours")]
    [InlineData("/admin/observability?tab=export", "admin.observability", "#obs-interval")]
    [InlineData("/admin/plugins/store", "admin.plugins.catalog", "#plugin-catalog-url")]
    [InlineData("/admin/database", "admin.database.change-database", "[data-ui-id='admin.database.change-database.connection-string']")]
    [InlineData("/admin/database-connections", "admin.database-connections.postgres-connection", "#pg-host")]
    [InlineData("/admin/sign-in", "admin.sign-in", "#sign-in-remember-days")]
    [InlineData("/admin/updates?tab=current", "admin.updates.settings", "[data-ui-id='admin.updates.settings.interval']")]
    [InlineData("/admin/notifications?tab=channels", "admin.notifications.channels", "#ntf-rate")]
    [InlineData("/projects/" + SeededServerFixture.ShopProject + "?tab=indexing", "projects.id", "#project-parse-workers")]
    [InlineData("/admin/plugins/settings", "admin.plugins.licenses.settings", "#plugin-license-warning-days")]
    [InlineData("/admin/ai-models?tab=settings", "admin.ai-models.settings", "[data-ui-id='admin.ai-models.settings.history-turns']")]
    public async Task Dirty_editor_guards_navigation_and_discards_by_keyboard(string route, string scope, string selector)
    {
        await this.GotoAsync(route);
        var bar = this.Page.Locator($"[data-ui-id='{scope}.save-bar']");
        var field = this.Page.Locator(selector);
        await Expect(field).ToBeVisibleAsync();
        await Expect(bar).ToHaveCountAsync(0);
        string original = await field.InputValueAsync();
        await field.FillAsync(original == "17" ? "18" : "17");
        await field.PressAsync("Tab");
        await Expect(bar).ToBeVisibleAsync();
        await this.Page.Locator("#ci-sidebar a[href='/projects']").ClickAsync();
        await Expect(this.Dialog).ToBeVisibleAsync();
        await this.Dialog.GetByRole(AriaRole.Button, new() { Name = "Stay on this page" }).ClickAsync();
        await Expect(this.Dialog).ToHaveCountAsync(0);
        var discard = bar.GetByRole(AriaRole.Button, new() { Name = "Discard changes" });
        await discard.FocusAsync();
        await discard.PressAsync("Enter");
        await Expect(bar).ToHaveCountAsync(0);
        await Expect(field).ToHaveValueAsync(original);
    }

    [Theory]
    [InlineData("/admin/ai-models?tab=loaded")]
    [InlineData("/admin/ai-models?tab=installed")]
    [InlineData("/admin/ai-models?tab=find")]
    [InlineData("/admin/ai-models?tab=settings")]
    [InlineData("/account/profile")]
    [InlineData("/admin/plugins/store")]
    [InlineData("/admin/database")]
    [InlineData("/admin/database-connections")]
    [InlineData("/admin/settings")]
    [InlineData("/admin/monitoring")]
    [InlineData("/admin/observability")]
    [InlineData("/admin/sign-in")]
    [InlineData("/admin/updates")]
    [InlineData("/admin/notifications")]
    [InlineData("/account/notifications")]
    [InlineData("/admin/plugins/settings")]
    [InlineData("/projects/" + SeededServerFixture.ShopProject + "?tab=settings")]
    [InlineData("/projects/" + SeededServerFixture.ShopProject + "?tab=sources")]
    [InlineData("/projects/" + SeededServerFixture.ShopProject + "?tab=indexing")]
    [InlineData("/projects/" + SeededServerFixture.ShopProject + "?tab=search")]
    public async Task Editable_controls_have_catalog_ids(string route)
    {
        await this.GotoAsync(route);
        var fields = this.Page.Locator("main :is(input:not([type=hidden]), select, textarea)");
        await fields.First.WaitForAsync(new() { State = WaitForSelectorState.Attached });
        var missing = await fields.EvaluateAllAsync<string[]>("fields => fields.filter(f => !f.dataset.uiId?.trim()).map(f => f.tagName + '#' + f.id + ' near ' + (f.closest('[data-ui-id]')?.dataset.uiId ?? f.parentElement.className))");
        Assert.True(missing.Length == 0, "Missing field IDs: " + string.Join(", ", missing));
    }

    [Fact]
    public async Task Arabic_settings_keep_discard_reachable_from_the_keyboard()
    {
        await this.GotoAsync("/culture/set?culture=ar&returnUrl=%2Faccount%2Fnotifications");
        var field = this.Page.Locator("[data-ui-id='account.notifications.quiet-hours.enabled']");
        var bar = this.Page.Locator("[data-ui-id='account.notifications.quiet-hours.save-bar']");
        var original = await field.IsCheckedAsync();
        await field.PressAsync("Space");
        await Expect(bar).ToBeVisibleAsync();
        Assert.Equal("rtl", await bar.EvaluateAsync<string>("e => getComputedStyle(e).direction"));
        var discard = bar.Locator("[data-ui-id$='.discard']");
        await discard.FocusAsync();
        await discard.PressAsync("Enter");
        await Expect(bar).ToHaveCountAsync(0);
        Assert.Equal(original, await field.IsCheckedAsync());
    }

    [Fact]
    public async Task Leaving_an_unmounted_settings_tab_requires_a_draft_decision()
    {
        await this.GotoAsync("/admin/ai-models?tab=settings");
        var field = this.Page.Locator("[data-ui-id='admin.ai-models.settings.history-turns']");
        var original = await field.InputValueAsync();
        await field.FillAsync(original == "17" ? "18" : "17");
        await Expect(this.Page.Locator("[data-ui-id='admin.ai-models.settings.save-bar']")).ToBeVisibleAsync();
        var loaded = this.Page.Locator("#ai-models-tab-loaded");
        await loaded.ClickAsync();
        await this.Dialog.GetByRole(AriaRole.Button, new() { Name = "Stay on this page" }).ClickAsync();
        await Expect(field).ToBeVisibleAsync();
        await loaded.ClickAsync();
        await this.Dialog.GetByRole(AriaRole.Button, new() { Name = "Leave without saving" }).ClickAsync();
        await this.Page.Locator("#ai-models-tab-settings").ClickAsync();
        await Expect(field).ToHaveValueAsync(original);
    }

    [Fact]
    public async Task Ai_settings_controls_have_catalog_ids()
    {
        await this.GotoAsync("/admin/ai-models?tab=settings");
        var form = this.Page.Locator("#ai-settings-form");
        await Expect(form).ToBeVisibleAsync();
        var missing = await form.Locator(":is(input, select, textarea):not([data-ui-id])").EvaluateAllAsync<string[]>(
            "fields => fields.map(f => f.id + ' ' + (f.getAttribute('data-testid') || f.getAttribute('aria-label') || f.className))");
        Assert.True(missing.Length == 0, "Missing field IDs: " + string.Join(", ", missing));
    }

    [Fact]
    public async Task Desktop_navigation_keeps_the_sidebar_nodes_scroll_focus_and_collapsed_state()
    {
        await this.Page.SetViewportSizeAsync(1280, 640);
        await this.GotoAsync("/");
        await this.Page.Locator(".ci-topbar-collapse").ClickAsync();
        await Expect(this.Page.Locator(".ci-shell")).ToHaveAttributeAsync("data-nav", "collapsed");
        await this.Page.EvaluateAsync("() => Promise.all(document.querySelector('.ci-shell').getAnimations().filter(a => Number.isFinite(a.effect.getComputedTiming().endTime)).map(a => a.finished.catch(() => {})))");
        var nav = this.Page.Locator("#ci-sidebar a[href='/admin/settings']");
        await nav.FocusAsync();
        var before = await nav.EvaluateAsync<double>("""
            link => {
                window.previousSide = document.querySelector('#ci-sidebar');
                window.previousTop = document.querySelector('.ci-topbar');
                window.previousLink = link;
                return link.closest('.ci-shell-sidebar-inner').scrollTop;
            }
            """);
        Assert.True(before > 0);
        await nav.PressAsync("Enter");
        await Expect(this.Page.Locator("main [data-ui-id='admin.settings']")).ToBeVisibleAsync();
        await Expect(nav).ToHaveAttributeAsync("aria-current", "page");
        await Expect(nav).ToBeFocusedAsync();
        await Expect(this.Page.Locator(".ci-shell")).ToHaveAttributeAsync("data-nav", "collapsed");
        Assert.True(await nav.EvaluateAsync<bool>("link => link === window.previousLink && document.querySelector('#ci-sidebar') === window.previousSide && document.querySelector('.ci-topbar') === window.previousTop"));
        Assert.Equal(before, await nav.EvaluateAsync<double>("link => link.closest('.ci-shell-sidebar-inner').scrollTop"));
    }
}
