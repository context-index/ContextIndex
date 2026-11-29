using System.Globalization;
using ContextIndex.Web;
using ContextIndex.Web.Components.Pages;
using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

public sealed class PageTabNavigationTests
{
    [Theory]
    [InlineData("", "search")]
    [InlineData("?tab=indexing", "indexing")]
    [InlineData("?tab=unknown", "search")]
    [InlineData("#per-project", "indexing")]
    public async Task Resolves_links_and_exposes_one_keyboard_stop(string suffix, string expected)
    {
        await using var context = TestHost.Create();
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var localizer = context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/reports" + suffix);
        var cut = context.Render<LinkedTabs>(p => p
            .Add(c => c.PageId, "reports")
            .Add(c => c.Label, localizer["Reports"].Value)
            .Add(c => c.Items, ReportsPage.ReportTabs(localizer))
            .Add(c => c.Anchors, ReportsPage.ReportAnchors)
            .Add(c => c.ChildContent, key => builder => builder.AddContent(0, key)));
        Assert.Equal(expected, cut.Find("[role=tabpanel]").TextContent);
        Assert.Equal("reports.tab." + expected, cut.Find("[role=tab][tabindex='0']").GetAttribute("data-ui-id"));
        Assert.Equal("horizontal", cut.Find("[role=tablist]").GetAttribute("data-ci-roving"));
        Assert.Equal(localizer["Search"].Value, cut.Find("#reports-search").TextContent.Trim());
        cut.Find("#reports-indexing").Click();
        cut.WaitForAssertion(() => Assert.Equal("indexing", cut.Find("[role=tabpanel]").TextContent));
    }
}
