using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The plugin store in the browser: the "Dark Mode is a plugin" dialog has two real buttons of one height on one line (left to right and
/// right to left, desktop and phone), its primary button closes the dialog and lands on the plugin store with the plugin asked for, and the
/// store page renders with its empty state when no catalog is set up.
/// </summary>
public sealed class PluginStoreUiTests(PluginUiServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PluginUiServerFixture>(fixture, playwright), IClassFixture<PluginUiServerFixture>
{
    [Theory]
    [InlineData("en", 1280)]
    [InlineData("en", 390)]
    [InlineData("ar", 1280)]
    [InlineData("ar", 390)]
    public async Task The_dark_mode_dialog_has_two_buttons_on_one_line_and_lands_on_the_plugin_in_the_store(string culture, int width)
    {
        await Page.SetViewportSizeAsync(width, 900);
        await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fprojects");
        await Page.GetByTestId("theme-toggle").ClickAsync();
        await Page.GetByTestId("theme-dark-mode").ClickAsync();
        var cancel = Page.GetByTestId("dark-mode-dialog-cancel");
        var open = Page.GetByTestId("dark-mode-dialog-open");
        await Expect(open).ToBeVisibleAsync();
        var a = (await cancel.BoundingBoxAsync())!;
        var b = (await open.BoundingBoxAsync())!;
        Assert.True(Math.Abs(a.Height - b.Height) < 1, $"Cancel is {a.Height} px high, the primary button {b.Height} px.");
        Assert.True(Math.Abs(a.Y - b.Y) < 1, $"The buttons are not on one line ({a.Y} / {b.Y}).");
        // The icon sits inline next to the label (not above it), and the label does not wrap.
        var icon = (await open.Locator("svg").BoundingBoxAsync())!;
        var label = (await open.Locator(".ci-btn-label").BoundingBoxAsync())!;
        Assert.True(Math.Abs(icon.Y + icon.Height / 2 - (label.Y + label.Height / 2)) < 3, "The icon is not on the label's line.");
        Assert.True(culture == "ar" ? icon.X > label.X : icon.X < label.X, "The icon is not before the label in the reading direction.");
        Assert.True(b.Height < 48, $"The primary button wraps ({b.Height} px).");
        Assert.Equal("button", await open.EvaluateAsync<string>("e => e.tagName.toLowerCase()"));

        await cancel.FocusAsync();
        await Page.Keyboard.PressAsync("Tab");
        await Expect(open).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page.GetByTestId("dark-mode-dialog-text")).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/admin/plugins/store\?plugin=contextindex\.dark-mode$"), new() { Timeout = 30_000 });
        await WaitForInteractiveAsync();
        await Expect(Page.GetByTestId("plugin-catalog-filter")).ToHaveAttributeAsync("data-plugin", "contextindex.dark-mode");
    }

    [Fact]
    public async Task The_store_page_renders_its_empty_state_and_links_to_catalog_source()
    {
        await GotoAsync("/admin/plugins/store");
        await Expect(Page.Locator("[data-ui-id='admin.plugins.store']")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("plugin-store-empty")).ToHaveAttributeAsync("data-reason", "catalog-off");
        await Expect(Page.GetByTestId("plugin-store-open-source")).ToHaveAttributeAsync("href", "admin/plugins#plugin-catalog-source");
        await Page.GetByTestId("plugin-store-installed-link").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/admin/plugins$"), new() { Timeout = 30_000 });
        await Expect(Page.GetByTestId("plugins-open-store")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }
}
