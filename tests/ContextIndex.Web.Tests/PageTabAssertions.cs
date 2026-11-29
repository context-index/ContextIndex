using System.Globalization;
using Bunit;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

internal static class PageTabAssertions
{
    internal static async Task CheckAsync(string route, string pageId, IReadOnlyList<PageTab> items,
        string suffix, string expected, string? remembered)
    {
        await using var context = TestHost.Create();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        if (remembered is not null)
            context.JSInterop.Setup<string?>("ci.pageTabs.read", _ => true).SetResult(remembered);
        navigation.NavigateTo(route + suffix);
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
            var cut = context.Render<PageTabs>(parameters => parameters
                .Add(p => p.Items, items)
                .Add(p => p.PageId, pageId)
                .Add(p => p.Label, "عرض")
                .Add(p => p.ChildContent, key => builder => builder.AddContent(0, key)));
            cut.WaitForAssertion(() => Assert.Equal(expected, cut.Find("[role=tabpanel]").TextContent.Trim()));
            if (suffix.StartsWith('#'))
                Assert.Equal(suffix[1..], context.JSInterop.VerifyInvoke("ci.reveal").Arguments[0]);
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
