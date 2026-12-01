// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Web.Components.Pages.Admin;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Tests;

public sealed class LocalModelTabsTests
{
    [Theory]
    [InlineData(null, "", "loaded")]
    [InlineData("find", "", "find")]
    [InlineData(null, "#ai-catalog", "find")]
    [InlineData("unknown", "", "loaded")]
    public async Task Page_selects_the_addressed_panel(string? query, string fragment, string expected)
    {
        await using var context = TestHost.Create();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(
            "/admin/ai-models" + (query is null ? "" : "?tab=" + query) + fragment);
        var tabs = PageTabAssertions.Render(context, "admin.ai-models", AiModelsPage.Views,
            p => p.Add(t => t.LegacyTab, AiModelsPage.LegacyTab).Add(t => t.PanelId, "panel"));
        Assert.Equal("admin.ai-models.tab." + expected, tabs.Find("[aria-selected=true]").GetAttribute("data-ui-id"));
        Assert.Single(tabs.FindAll("[role=tab][tabindex='0']"));
        Assert.Equal("horizontal", tabs.Find("[role=tablist]").GetAttribute("data-ci-roving"));
        Assert.Equal(4, tabs.FindAll("[data-ci-roving-item][aria-controls=panel]").Count);
        var next = expected == "find" ? "loaded" : "find";
        tabs.Find($"[data-ui-id='admin.ai-models.tab.{next}']").Click();
        Assert.EndsWith("?tab=" + next, context.Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task Arabic_preserves_the_reading_order_and_localizes_the_default_tab()
    {
        await using var context = TestHost.Create();
        var old = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
            var tabs = PageTabAssertions.Render(context, "admin.ai-models", AiModelsPage.Views,
                p => p.AddUnmatched("dir", "rtl"));
            Assert.Equal("rtl", tabs.Find("[role=tablist]").GetAttribute("dir"));
            Assert.Equal("المحمّلة", tabs.Find("[aria-selected=true]").TextContent.Trim());
        }
        finally
        {
            CultureInfo.CurrentUICulture = old;
        }
    }
}
