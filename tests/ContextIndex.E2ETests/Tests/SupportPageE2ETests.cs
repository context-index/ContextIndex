using System.Text.Json;
using ContextIndex.E2ETests.Infrastructure;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A server with the maintainer's support links of appsettings.json plus a PayPal link (the fourth, optional channel).</summary>
public sealed class SupportWithPayPalFixture : ServerFixture
{
    public const string PayPal = "https://paypal.me/contextindex-e2e";

    protected override AppServerOptions Options => new() { Settings = new Dictionary<string, string?> { ["ContextIndex:Support:PayPal"] = PayPal } };
}

/// <summary>Shared checks of the <i>Support ContextIndex</i> page: layout per width, links, Content-Security-Policy and screenshots.</summary>
public abstract class SupportPageBrowserTest<TFixture>(TFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<TFixture>(fixture, playwright) where TFixture : ServerFixture
{
    public const string BuyMeACoffee = "https://buymeacoffee.com/Husam";
    public const string Stripe = "https://buy.stripe.com/00wbIU2k696t9nB3XM4Vy00";
    public const string GitHubSponsors = "https://github.com/sponsors/husam-ebish";

    /// <summary>Screenshots for review when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> names a directory.</summary>
    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private List<string> violations = [];

    protected ILocator QrCards => Page.Locator("[data-testid=support-qr-channels] [data-testid=support-link]");
    protected ILocator DirectLinks => Page.Locator("[data-testid=support-direct] a[data-testid=support-link]");

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        violations = await CspViolations.AttachAsync(Context);
    }

    protected async Task OpenAsync(string culture = "en")
    {
        await Page.GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fsupport");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", culture);
        await Expect(Page.GetByTestId("support-page")).ToBeVisibleAsync();
    }

    protected async Task SetThemeAsync(string theme)
    {
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("data-theme", theme);
        await Page.WaitForTimeoutAsync(250);
    }

    protected async Task ShootAsync(string name)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        await Page.EvaluateAsync("() => window.scrollTo(0, 0)");
        await Page.ScreenshotAsync(new() { Path = Path.Combine(directory, name + ".png"), FullPage = true });
    }

    protected static async Task<LocatorBoundingBoxResult> BoxAsync(ILocator locator) =>
        await locator.BoundingBoxAsync() ?? throw new InvalidOperationException("The element has no layout box.");

    /// <summary>Every link of the page that leaves the app opens a new tab without access to the opener.</summary>
    protected async Task AssertExternalLinksAsync(int expected)
    {
        var links = Page.Locator("[data-testid=support-page] a[href^='https://']:not([data-testid=sponsor] a)");
        Assert.Equal(expected, await links.CountAsync());
        foreach (var link in await links.AllAsync())
        {
            Assert.Equal("_blank", await link.GetAttributeAsync("target"));
            Assert.Contains("noopener", (await link.GetAttributeAsync("rel"))!.Split(' '));
        }
    }

    /// <summary>
    /// The page has no horizontal scrolling, the QR cards are equal (side by side when wide, stacked when narrow) and the direct
    /// buttons share one row of equal widths on the same column track as the cards.
    /// </summary>
    protected async Task AssertLayoutAsync(bool wide, int directCount)
    {
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1"),
            "The support page scrolls horizontally.");
        var first = await BoxAsync(QrCards.Nth(0));
        var second = await BoxAsync(QrCards.Nth(1));
        Assert.Equal(first.Width, second.Width, 1.0);
        if (wide)
        {
            Assert.Equal(first.Y, second.Y, 1.0);
            Assert.Equal(first.Height, second.Height, 1.0);
            // The QR codes and the buttons of the two cards are level, also when one header wraps to two lines.
            var codes = Page.Locator("[data-testid=support-qr-channels] [data-testid=qr-code]");
            Assert.Equal((await BoxAsync(codes.Nth(0))).Y, (await BoxAsync(codes.Nth(1))).Y, 1.0);
            Assert.Equal((await BoxAsync(QrCards.Nth(0).Locator("a"))).Y, (await BoxAsync(QrCards.Nth(1).Locator("a"))).Y, 1.0);
        }
        else
        {
            Assert.True(second.Y >= first.Y + first.Height, "The QR cards are not stacked on a narrow screen.");
            Assert.Equal(first.X, second.X, 1.0);
        }
        var grid = await BoxAsync(Page.GetByTestId("support-qr-channels"));
        var boxes = new List<LocatorBoundingBoxResult>();
        for (var i = 0; i < directCount; i++) boxes.Add(await BoxAsync(DirectLinks.Nth(i)));
        Assert.All(boxes, b => Assert.Equal(boxes[0].Height, b.Height, 1.0));
        if (wide && directCount == 2)
        {
            Assert.Equal(boxes[0].Y, boxes[1].Y, 1.0);
            Assert.Equal(boxes[0].Width, boxes[1].Width, 1.0);
            Assert.Equal(first.Width, boxes[0].Width, 1.0); // same column track as the QR cards
        }
        else if (directCount == 1) Assert.Equal(grid.Width, boxes[0].Width, 1.0);
        foreach (var code in await Page.Locator("[data-testid=support-qr] svg[data-testid=qr-code]").AllAsync())
        {
            var box = await BoxAsync(code);
            Assert.Equal(185, box.Width, 0.5);
            Assert.Equal(185, box.Height, 0.5);
        }
    }

    protected async Task AssertCleanAsync()
    {
        CspViolations.AssertNone(violations);
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Draws the QR code the browser rendered into a canvas (its own SVG markup as an image, 2× scale) and decodes the pixels with
    /// ZXing, like a phone camera.
    /// </summary>
    protected async Task<string> ScanAsync(ILocator svg)
    {
        const int size = 336;
        var gray = await svg.EvaluateAsync<int[]>("""
            async (svg, size) => {
                const markup = new XMLSerializer().serializeToString(svg);
                const image = new Image();
                image.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(markup);
                await image.decode();
                const canvas = document.createElement('canvas');
                canvas.width = canvas.height = size;
                const context = canvas.getContext('2d');
                context.drawImage(image, 0, 0, size, size);
                const rgba = context.getImageData(0, 0, size, size).data;
                const gray = new Array(size * size);
                for (let i = 0; i < gray.length; i++) gray[i] = Math.round((rgba[i * 4] + rgba[i * 4 + 1] + rgba[i * 4 + 2]) / 3);
                return gray;
            }
            """, size);
        var pixels = gray.Select(v => (byte)v).ToArray();
        var bitmap = new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(pixels, size, size, RGBLuminanceSource.BitmapFormat.Gray8)));
        return new QRCodeReader().decode(bitmap)?.Text ?? throw new InvalidOperationException("The rendered QR code could not be decoded.");
    }
}

/// <summary>
/// <i>Support ContextIndex</i> with the maintainer's default links: Buy Me a Coffee and Stripe as equal QR cards, <i>Sponsor on GitHub</i>
/// as a native button (no GitHub iframe), in light and dark at desktop and phone width and in Arabic (right to left), without
/// Content-Security-Policy violations.
/// </summary>
public sealed class SupportPageE2ETests(ServerFixture fixture, PlaywrightFixture playwright)
    : SupportPageBrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    [Theory]
    [InlineData("desktop", 1440, 1000)]
    [InlineData("phone", 390, 844)]
    public async Task The_channels_render_in_light_and_dark(string device, int width, int height)
    {
        await Page.SetViewportSizeAsync(width, height);
        await OpenAsync();
        await Expect(QrCards).ToHaveCountAsync(2);
        Assert.Equal(["BuyMeACoffee", "Stripe"], await QrCards.EvaluateAllAsync<string[]>("cards => cards.map(c => c.dataset.kind)"));
        Assert.Equal([BuyMeACoffee, Stripe], await QrCards.Locator("a").EvaluateAllAsync<string[]>("links => links.map(a => a.href)"));
        await Expect(DirectLinks).ToHaveCountAsync(1);
        await Expect(DirectLinks.First).ToHaveAttributeAsync("href", GitHubSponsors);
        await Expect(DirectLinks.First).ToContainTextAsync("Sponsor on GitHub");
        await Expect(Page.Locator("[data-kind=PayPal], [data-kind=PayPalQr]")).ToHaveCountAsync(0);
        await Expect(Page.Locator("iframe")).ToHaveCountAsync(0);
        await AssertExternalLinksAsync(3);

        foreach (var theme in new[] { "light", "dark" })
        {
            await SetThemeAsync(theme);
            await AssertLayoutAsync(wide: device == "desktop", directCount: 1);
            // The QR plate stays white in both themes (scanners need dark modules on a light field).
            Assert.Equal("rgb(255, 255, 255)", await Page.Locator(".ci-support-qr-plate").First.EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor"));
            await ShootAsync($"support-{device}-{theme}");
        }
        await AssertCleanAsync();
    }

    [Fact]
    public async Task The_rendered_qr_codes_scan_to_the_exact_links()
    {
        await OpenAsync();
        var codes = Page.Locator("[data-testid=support-qr] svg[data-testid=qr-code]");
        await Expect(codes).ToHaveCountAsync(2);
        Assert.Equal(BuyMeACoffee, await ScanAsync(codes.Nth(0)));
        Assert.Equal(Stripe, await ScanAsync(codes.Nth(1)));
        await AssertCleanAsync();
    }

    [Fact]
    public async Task Arabic_lays_the_cards_out_right_to_left()
    {
        await OpenAsync("ar");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Expect(QrCards).ToHaveCountAsync(2);
        await Expect(DirectLinks.First).ToContainTextAsync("كن راعيًا على GitHub");
        await Expect(QrCards.Nth(1).Locator("a")).ToContainTextAsync("تبرّع بالبطاقة");
        foreach (var theme in new[] { "light", "dark" })
        {
            await SetThemeAsync(theme);
            await AssertLayoutAsync(wide: true, directCount: 1);
            // The first channel (Buy Me a Coffee) is on the right, where Arabic reading starts.
            Assert.True((await BoxAsync(QrCards.Nth(0))).X > (await BoxAsync(QrCards.Nth(1))).X, "Buy Me a Coffee is not on the right.");
            await ShootAsync($"support-ar-desktop-{theme}");
        }
        await Page.SetViewportSizeAsync(390, 844);
        await AssertLayoutAsync(wide: false, directCount: 1);
        await ShootAsync("support-ar-phone-light");
        await AssertCleanAsync();
    }
}

/// <summary>The fourth channel: a configured PayPal link becomes a second button of equal width next to <i>Sponsor on GitHub</i>.</summary>
public sealed class SupportPagePayPalE2ETests(SupportWithPayPalFixture fixture, PlaywrightFixture playwright)
    : SupportPageBrowserTest<SupportWithPayPalFixture>(fixture, playwright), IClassFixture<SupportWithPayPalFixture>
{
    [Fact]
    public async Task Two_qr_cards_and_two_equal_buttons()
    {
        await OpenAsync();
        await Expect(QrCards).ToHaveCountAsync(2);
        await Expect(DirectLinks).ToHaveCountAsync(2);
        Assert.Equal([GitHubSponsors, SupportWithPayPalFixture.PayPal],
            await DirectLinks.EvaluateAllAsync<string[]>("links => links.map(a => a.getAttribute('href'))"));
        await Expect(DirectLinks.Nth(1)).ToContainTextAsync("Donate with PayPal");
        await AssertExternalLinksAsync(4);
        foreach (var theme in new[] { "light", "dark" })
        {
            await SetThemeAsync(theme);
            await AssertLayoutAsync(wide: true, directCount: 2);
            await ShootAsync($"support-four-channels-desktop-{theme}");
        }

        await OpenAsync("ar");
        await SetThemeAsync("light");
        await AssertLayoutAsync(wide: true, directCount: 2);
        Assert.True((await BoxAsync(DirectLinks.Nth(0))).X > (await BoxAsync(DirectLinks.Nth(1))).X, "Sponsor on GitHub is not on the right.");
        await ShootAsync("support-four-channels-ar-light");

        await OpenAsync();
        await Page.SetViewportSizeAsync(390, 844);
        await AssertLayoutAsync(wide: false, directCount: 2);
        await ShootAsync("support-four-channels-phone-light");
        await AssertCleanAsync();
    }
}
