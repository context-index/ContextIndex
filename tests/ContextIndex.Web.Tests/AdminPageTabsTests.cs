// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Usage;
using ContextIndex.Web.Components.Pages.Admin;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

public sealed class AdminPageTabsTests
{
    [Theory]
    [InlineData("observability", "status", "grafana")]
    [InlineData("updates", "current", "history")]
    [InlineData("settings", "general", "code-extensions")]
    [InlineData("notifications", "channels", "templates")]
    public async Task Selecting_another_panel_preserves_route_parameters_and_replaces_the_anchor(string page, string first, string last)
    {
        await using var context = TestHost.Create();
        var nav = context.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"/admin/{page}?source=docs#old");
        var pageId = "admin." + page;
        var items = page switch
        {
            "settings" => SettingsPage.Views,
            "updates" => UpdatesPage.Views,
            "observability" => ObservabilityPage.Views,
            _ => NotificationsPage.Views
        };
        var cut = PageTabAssertions.Render(context, pageId, items, p => p.Add(t => t.KeepMounted, true));
        Assert.EndsWith(first, cut.Find("[aria-selected=true]").GetAttribute("data-ui-id"));
        cut.Find("[data-ui-id='" + pageId + ".tab." + last + "']").Click();
        cut.WaitForAssertion(() =>
        {
            Assert.Equal("?source=docs&tab=" + last, new Uri(nav.Uri).Query);
            Assert.Empty(new Uri(nav.Uri).Fragment);
            Assert.Equal(last, cut.Find("[role=tabpanel]:not([hidden])").GetAttribute("data-page-tab"));
        });
    }

    [Theory]
    [InlineData("", null, null, "general")]
    [InlineData("?tab=code-extensions", null, null, "code-extensions")]
    [InlineData("?tab=missing", null, "code-extensions", "general")]
    [InlineData("", null, "code-extensions", "code-extensions")]
    [InlineData("?tab=general#supported-languages", "code-extensions", null, "code-extensions")]
    public async Task Opens_requested_panel_and_exposes_keyboard_navigation(
        string url, string? anchorTab, string? remembered, string expected)
    {
        await using var context = TestHost.Create();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/admin/settings" + url);
        context.JSInterop.Setup<string?>("ci.pageTabs.anchorTab", "supported-languages").SetResult(anchorTab);
        context.JSInterop.Setup<string?>("ci.pageTabs.read", "admin.settings", "reader").SetResult(remembered);
        var cut = PageTabAssertions.Render(context, "admin.settings", [SettingsPage.Views[0], SettingsPage.Views[^1]],
            p => p.Add(t => t.KeepMounted, true), "reader", "الإعدادات");
        cut.WaitForAssertion(() =>
        {
            var tab = cut.Find("[role=tab][aria-selected=true]");
            Assert.Equal("admin.settings.tab." + expected, tab.GetAttribute("data-ui-id"));
            Assert.Equal("0", tab.GetAttribute("tabindex"));
            Assert.Equal(tab.GetAttribute("aria-controls"), cut.Find("[role=tabpanel]:not([hidden])").Id);
            Assert.Equal("horizontal", cut.Find("[role=tablist]").GetAttribute("data-ci-roving"));
            Assert.Equal(2, cut.FindAll("[data-ci-roving-item]").Count);
        });
        if (anchorTab is not null) Assert.Single(context.JSInterop.Invocations["ci.pageTabs.focus"]);
    }

    [Fact]
    public async Task Anonymous_views_count_once_per_switch_without_accessing_storage()
    {
        await using var context = TestHost.Create();
        var counters = new FeatureUsageCounters();
        context.Services.AddSingleton(counters);
        var viewed = new List<string>();
        var cut = PageTabAssertions.Render(context, "admin.models", ModelsPage.Views,
            p => p.Add(t => t.UsagePrefix, "models.tabs.").Add(t => t.Viewed, (string key) => viewed.Add(key)));
        cut.Find("[data-ui-id='admin.models.tab.providers']").Click();
        cut.Find("[data-ui-id='admin.models.tab.models']").Click();
        cut.WaitForAssertion(() => Assert.Equal(["models", "providers", "models"], viewed));
        Assert.Equal(2L, counters.Snapshot()["feature:models.tabs.models"]);
        Assert.Equal(1L, counters.Snapshot()["feature:models.tabs.providers"]);
        Assert.Empty(context.JSInterop.Invocations["ci.pageTabs.read"]);
        Assert.Empty(context.JSInterop.Invocations["ci.pageTabs.write"]);
    }
}
