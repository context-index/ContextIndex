using ContextIndex.E2ETests.Infrastructure;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

public sealed class AdminPageTabTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    [Theory]
    [InlineData("notifications", "channels", "templates")]
    [InlineData("settings", "general", "code-extensions")]
    public async Task Keyboard_changes_the_URL_and_the_page_remembers_the_tab(string page, string first, string last)
    {
        await Page.SetViewportSizeAsync(320, 800);
        await GotoAsync("/admin/" + page + "?tab=" + first);
        var tabs = Page.GetByRole(AriaRole.Tablist);
        var selected = tabs.Locator("[aria-selected=true]");
        await Expect(selected).ToHaveAttributeAsync("data-ui-id", $"admin.{page}.tab.{first}");
        await Page.EvaluateAsync("document.documentElement.dir = 'rtl'");
        await selected.PressAsync("ArrowRight");
        await Expect(selected).ToHaveAttributeAsync("data-ui-id", $"admin.{page}.tab.{last}");
        Assert.Contains("tab=" + last, Page.Url);
        await GotoAsync("/admin/" + page);
        await Expect(selected).ToHaveAttributeAsync("data-ui-id", $"admin.{page}.tab.{last}");
        await selected.PressAsync("Home");
        await Expect(selected).ToHaveAttributeAsync("data-ui-id", $"admin.{page}.tab.{first}");
        await selected.PressAsync("End");
        await Expect(selected).ToHaveAttributeAsync("data-ui-id", $"admin.{page}.tab.{last}");
    }

    [Fact]
    public async Task Legacy_language_anchor_opens_and_focuses_the_registry()
    {
        await GotoAsync("/admin/settings#supported-languages");
        await Expect(Page.Locator("[data-ui-id='admin.settings.tab.code-extensions']")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(Page.Locator("#supported-languages")).ToBeFocusedAsync();
    }
}
