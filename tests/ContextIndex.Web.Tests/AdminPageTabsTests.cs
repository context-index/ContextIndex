using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

public sealed class AdminPageTabsTests
{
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
        var cut = context.Render<Tabs>(p => p
            .Add(t => t.PageId, "admin.settings")
            .Add(t => t.UserKey, "reader")
            .Add(t => t.Label, "الإعدادات")
            .AddChildContent<TabPanel>(c => c.Add(t => t.Key, "general").Add(t => t.UiId, "admin.settings.tab.general").Add(t => t.Title, "عام"))
            .AddChildContent<TabPanel>(c => c.Add(t => t.Key, "code-extensions").Add(t => t.UiId, "admin.settings.tab.code-extensions").Add(t => t.Title, "إضافات الكود البرمجي")));
        cut.WaitForAssertion(() =>
        {
            var tab = cut.Find("[role=tab][aria-selected=true]");
            Assert.Equal("admin.settings.tab." + expected, tab.GetAttribute("data-ui-id"));
            Assert.Equal("0", tab.GetAttribute("tabindex"));
            Assert.Equal(tab.GetAttribute("aria-controls"), cut.Find("[role=tabpanel]:not([hidden])").Id);
            Assert.Equal("horizontal", cut.Find("[role=tablist]").GetAttribute("data-ci-roving"));
            Assert.Equal(2, cut.FindAll("[data-ci-roving-item]").Count);
        });
        if (anchorTab is not null) Assert.Single(context.JSInterop.Invocations["ci.reveal"]);
    }
}
