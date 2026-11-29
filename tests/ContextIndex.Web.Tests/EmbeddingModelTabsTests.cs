using System.Globalization;
using ContextIndex.Web.Components.Pages.Admin;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Tests;

public sealed class EmbeddingModelTabsTests
{
    [Theory]
    [InlineData(null, "", "models")]
    [InlineData("vector-spaces", "", "vector-spaces")]
    [InlineData(null, "#projects", "vector-spaces")]
    [InlineData("unknown", "", "models")]
    public async Task Page_selects_the_addressed_panel(string? query, string fragment, string expected)
    {
        await using var context = TestHost.Create();
        var page = new PageNavigation(context, query, fragment);
        var tabs = context.Render<TabBar>(p => p.Add(t => t.Items, page.Items).Add(t => t.Active, page.Selected)
            .Add(t => t.ActiveChanged, (string key) => page.Open(key)).Add(t => t.PanelId, "panel").Add(t => t.UiIdPrefix, "admin.models.tab."));
        Assert.Equal("admin.models.tab." + expected, tabs.Find("[aria-selected=true]").GetAttribute("data-ui-id"));
        Assert.Single(tabs.FindAll("[role=tab][tabindex='0']"));
        Assert.Equal("horizontal", tabs.Find("[role=tablist]").GetAttribute("data-ci-roving"));
        Assert.Equal(4, tabs.FindAll("[data-ci-roving-item][aria-controls=panel]").Count);
        var next = expected == "vector-spaces" ? "models" : "vector-spaces";
        tabs.Find($"[data-ui-id='admin.models.tab.{next}']").Click();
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
            var page = new PageNavigation(context, null, "");
            var tabs = context.Render<TabBar>(p => p.Add(t => t.Items, page.Items).Add(t => t.Active, page.Selected)
                .AddUnmatched("dir", "rtl"));
            Assert.Equal("rtl", tabs.Find("[role=tablist]").GetAttribute("dir"));
            Assert.Equal("نماذج التضمين", tabs.Find("[aria-selected=true]").TextContent.Trim());
        }
        finally
        {
            CultureInfo.CurrentUICulture = old;
        }
    }

    private sealed class PageNavigation : ModelsPage
    {
        public PageNavigation(BunitContext context, string? tab, string fragment)
        {
            this.L = context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();
            this.Navigation = context.Services.GetRequiredService<NavigationManager>();
            this.Navigation.NavigateTo("/admin/models" + (tab is null ? "" : "?tab=" + tab) + fragment);
            this.RequestedTab = tab;
        }

        public TabItem[] Items => this.PageTabs;
        public string Selected => this.ActiveTab;
        public void Open(string tab) => SelectTab(tab);
    }
}
