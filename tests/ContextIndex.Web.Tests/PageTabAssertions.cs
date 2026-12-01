// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Bunit;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

internal static class PageTabAssertions
{
    internal static IRenderedComponent<PageTabs> Render(BunitContext context, string pageId, IReadOnlyList<PageTab> items,
        Action<ComponentParameterCollectionBuilder<PageTabs>>? configure = null, string? user = null, string? label = null)
    {
        context.JSInterop.Setup<bool>("ci.pageTabs.focus", _ => true).SetResult(true);
        return context.Render<PageTabs>(p =>
        {
            p.Add(c => c.PageId, pageId)
                .Add(c => c.Label, label ?? pageId)
                .Add(c => c.Items, items)
                .Add(c => c.ChildContent, key => builder => builder.AddContent(0, key));
            if (user is not null)
            {
                var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user)], "test");
                p.AddCascadingValue(Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity))));
            }
            configure?.Invoke(p);
        });
    }

    internal static async Task CheckAsync(string route, string pageId, IReadOnlyList<PageTab> items,
        string suffix, string expected, string? remembered)
    {
        await using var context = TestHost.Create();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        if (remembered is not null)
            context.JSInterop.Setup<string?>("ci.pageTabs.read", pageId, "reader").SetResult(remembered);
        navigation.NavigateTo(route + suffix);
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
            var cut = Render(context, pageId, items, user: "reader");
            cut.WaitForAssertion(() => Assert.Equal(expected, cut.Find("[role=tabpanel]").TextContent.Trim()));
            if (suffix.StartsWith('#'))
                Assert.Equal(suffix[1..], context.JSInterop.VerifyInvoke("ci.pageTabs.focus").Arguments[0]);
            var selected = cut.Find("[aria-selected=true]");
            Assert.Equal(pageId + ".tab." + expected, selected.GetAttribute("data-ui-id"));
            Assert.Equal("0", selected.GetAttribute("tabindex"));
            Assert.Equal("horizontal", cut.Find("[role=tablist]").GetAttribute("data-ci-roving"));
            Assert.Contains(selected.TextContent, c => c >= '؀' && c <= 'ۿ');
            Assert.Equal(expected, cut.Find("[role=tabpanel]").TextContent.Trim());
            var next = items.First(item => item.Key != expected);
            cut.Find($"[data-ui-id='{pageId}.tab.{next.Key}']").Click();
            Assert.Contains("tab=" + next.Key, navigation.Uri);
            if (suffix.Contains("range")) Assert.Contains("range=24h", navigation.Uri);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
