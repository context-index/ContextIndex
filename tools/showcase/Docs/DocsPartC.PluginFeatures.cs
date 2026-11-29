using Microsoft.Playwright;

namespace ContextIndex.Showcase.Docs;

public sealed partial class DocsPartC
{
    private async Task CapturePluginFeaturesAsync(IPage page, DocsVariant variant)
    {
        await page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync(page, "/admin/plugins/features?point=vector-search");
        await page.Locator("[data-ui-id='admin.plugins.features.pending']").First.WaitForAsync(new() { Timeout = 60_000 });
        await DetailAsync(page, variant, "plugins/extension-points-pending", "[data-ui-id='admin.plugins.features.pending']", new Regions
        {
            { "open", "[data-testid=extension-pending-open]" },
        }, pad: PanelPad);
        await PageAsync(page, variant, "plugins/features", "/admin/plugins/features", new Regions
        {
            { "search", "[data-ui-id='admin.plugins.features.search']" },
            { "group", "[data-ui-id='admin.plugins.features.group']" },
            { "point", "[data-ui-id='admin.plugins.features.point'][data-ui-key='vector-search']" },
        });
        await page.Locator("[data-ui-id='admin.plugins.features.approve']").First.ClickAsync();
        await page.Locator("[data-ui-id='admin.plugins.approve-dialog']").WaitForAsync();
        await DetailAsync(page, variant, "plugins/features-review", "dialog:has([data-ui-id='admin.plugins.approve-dialog'])");
        await page.Keyboard.PressAsync("Escape");
        await page.Locator("[data-ui-id='admin.plugins.features.licence']").First.ClickAsync();
        await page.Locator("[data-ui-id='admin.plugins.features.licence-dialog']").WaitForAsync();
        await DetailAsync(page, variant, "plugins/features-licence", "dialog:has([data-ui-id='admin.plugins.features.licence-dialog'])");
        await page.Keyboard.PressAsync("Escape");
        await page.Locator("#plugin-feature-search").FillAsync("vector-search");
        await page.Locator("[data-ui-id='admin.plugins.features.point']").First.WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "plugins/features-search", "/admin/plugins/features");
        await page.SetViewportSizeAsync(390, 844);
        await SettleAsync(page);
        await PageAsync(page, variant, "plugins/features-search-phone", "/admin/plugins/features");
        await page.Locator("#plugin-feature-search").FillAsync("");
        await SettleAsync(page);
        await PageAsync(page, variant, "plugins/features-phone", "/admin/plugins/features");
    }
}
