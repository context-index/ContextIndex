// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("data-theme", Themes.Effective(theme));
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
    /// The page has no horizontal scrolling and the QR cards are equal: the same size, and the same icon slot, QR frame, caption
    /// and button row at the same place inside every card (side by side in one row when wide, stacked when narrow). The direct
    /// buttons share one row of equal widths on the same column track as the cards.
    /// </summary>
    protected async Task AssertLayoutAsync(bool wide, int directCount)
    {
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1"),
            "The support page scrolls horizontally.");
        var cards = new List<LocatorBoundingBoxResult>();
        foreach (var card in await QrCards.AllAsync()) cards.Add(await BoxAsync(card));
        Assert.True(cards.Count >= 2);
        var first = cards[0];
        Assert.All(cards, c => Assert.Equal(first.Width, c.Width, 1.0));
        Assert.All(cards, c => Assert.Equal(first.Height, c.Height, 1.0));
        if (wide)
        {
            // One row; the cards touch neither each other nor the edges of the grid.
            Assert.All(cards, c => Assert.Equal(first.Y, c.Y, 1.0));
        }
        else
        {
            for (var i = 1; i < cards.Count; i++)
            {
                Assert.True(cards[i].Y >= cards[i - 1].Y + cards[i - 1].Height, "The QR cards are not stacked on a narrow screen.");
                Assert.Equal(first.X, cards[i].X, 1.0);
            }
        }
        // Inside every card the parts sit at the same place (measured from the card's start edge; centred parts by their centre), also
        // when a header wraps to two lines.
        var rtl = await Page.EvaluateAsync<bool>("() => document.documentElement.dir === 'rtl'");
        foreach (var (part, centred) in new[] { (".ci-support-icon", false), (".ci-support-name", false), (".ci-support-qr-shell", true), ("figcaption", true), (".ci-support-action", false) })
        {
            var offsets = new List<(double X, double Y, double W, double H)>();
            for (var i = 0; i < cards.Count; i++)
            {
                var box = await BoxAsync(QrCards.Nth(i).Locator(part).First);
                var start = rtl ? cards[i].X + cards[i].Width - (box.X + box.Width) : box.X - cards[i].X;
                offsets.Add((centred ? start + box.Width / 2 : start, box.Y - cards[i].Y, box.Width, box.Height));
            }
            foreach (var o in offsets)
            {
                Assert.True(Math.Abs(offsets[0].X - o.X) <= 1 && Math.Abs(offsets[0].Y - o.Y) <= 1, $"{part} is not at the same place in every card: {string.Join(", ", offsets)}");
                if (part is not ".ci-support-name" and not "figcaption")
                    Assert.True(Math.Abs(offsets[0].W - o.W) <= 1 && Math.Abs(offsets[0].H - o.H) <= 1, $"{part} has not the same size in every card: {string.Join(", ", offsets)}");
            }
        }
        // Every QR code is 185 px, the generated SVGs and the bundled PayPal image alike.
        foreach (var code in await Page.Locator("[data-testid=support-qr] :is(svg[data-testid=qr-code], .ci-support-qr-image)").AllAsync())
        {
            var box = await BoxAsync(code);
            Assert.Equal(185, box.Width, 0.5);
            Assert.Equal(185, box.Height, 0.5);
        }
        var grid = await BoxAsync(Page.GetByTestId("support-qr-channels"));
        var boxes = new List<LocatorBoundingBoxResult>();
        for (var i = 0; i < directCount; i++) boxes.Add(await BoxAsync(DirectLinks.Nth(i)));
        Assert.All(boxes, b => Assert.Equal(boxes[0].Height, b.Height, 1.0));
        if (wide && directCount == 2)
        {
            Assert.Equal(boxes[0].Y, boxes[1].Y, 1.0);
            Assert.Equal(boxes[0].Width, boxes[1].Width, 1.0);
            if (cards.Count == 2) Assert.Equal(first.Width, boxes[0].Width, 1.0); // same column track as the QR cards
        }
        else if (directCount == 1) Assert.Equal(grid.Width, boxes[0].Width, 1.0);
    }

    protected async Task AssertCleanAsync()
    {
        CspViolations.AssertNone(violations);
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Draws the QR code the browser rendered into a canvas (a generated code's own SVG markup, or the bundled image) and decodes the
    /// pixels with ZXing, like a phone camera.
    /// </summary>
    protected async Task<string> ScanAsync(ILocator code)
    {
        const int size = 336;
        var gray = await code.EvaluateAsync<int[]>("""
            async (code, size) => {
                let image = code;
                if (code.tagName.toLowerCase() === 'svg') {
                    image = new Image();
                    image.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(new XMLSerializer().serializeToString(code));
                }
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
/// <i>Support ContextIndex</i> with the maintainer's default links: Buy Me a Coffee, Stripe and the PayPal QR code (no link) as three
/// equal QR cards, <i>Sponsor on GitHub</i> as a native button (no GitHub iframe), in English and Arabic (right to left), light and
/// dark, at 1440, 1200 and 390 px, without Content-Security-Policy violations.
/// </summary>
public sealed class SupportPageE2ETests(ServerFixture fixture, PlaywrightFixture playwright)
    : SupportPageBrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    [Theory]
    [InlineData("en", 1440, 1000)]
    [InlineData("en", 1200, 900)]
    [InlineData("en", 390, 844)]
    [InlineData("ar", 1440, 1000)]
    [InlineData("ar", 1200, 900)]
    [InlineData("ar", 390, 844)]
    public async Task Three_equal_qr_cards_in_light_and_dark(string culture, int width, int height)
    {
        await Page.SetViewportSizeAsync(width, height);
        await OpenAsync(culture);
        var wide = width >= 1200;
        await Expect(QrCards).ToHaveCountAsync(3);
        Assert.Equal(["BuyMeACoffee", "Stripe", "PayPalQr"], await QrCards.EvaluateAllAsync<string[]>("cards => cards.map(c => c.dataset.kind)"));
        // Buy Me a Coffee and Stripe have their button; the PayPal card is a QR code only: no button, no link.
        Assert.Equal([BuyMeACoffee, Stripe], await QrCards.Locator("a").EvaluateAllAsync<string[]>("links => links.map(a => a.href)"));
        await Expect(QrCards.Nth(2).Locator("a, button")).ToHaveCountAsync(0);
        await Expect(QrCards.Nth(2).Locator("img")).ToHaveAttributeAsync("src", "img/support/paypal-qr.png");
        await Expect(DirectLinks).ToHaveCountAsync(1);
        await Expect(DirectLinks.First).ToHaveAttributeAsync("href", GitHubSponsors);
        await Expect(Page.Locator("[data-kind=PayPal]")).ToHaveCountAsync(0);
        await Expect(Page.Locator("iframe")).ToHaveCountAsync(0);
        await AssertExternalLinksAsync(3);
        if (culture == "ar")
        {
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
            await Expect(DirectLinks.First).ToContainTextAsync("كن راعيًا على GitHub");
            await Expect(QrCards.Nth(1).Locator("a")).ToContainTextAsync("تبرّع بالبطاقة");
        }
        else
        {
            await Expect(DirectLinks.First).ToContainTextAsync("Sponsor on GitHub");
            await Expect(QrCards.Nth(2)).ToContainTextAsync("Scan with the PayPal app on your phone");
        }

        foreach (var theme in new[] { "light", "dark" })
        {
            await SetThemeAsync(theme);
            await ShootAsync($"support-{culture}-{width}-{theme}");
            await AssertLayoutAsync(wide, directCount: 1);
            if (wide && culture == "ar")
            {
                // The first channel (Buy Me a Coffee) is on the right, where Arabic reading starts.
                Assert.True((await BoxAsync(QrCards.Nth(0))).X > (await BoxAsync(QrCards.Nth(2))).X, "Buy Me a Coffee is not on the right.");
            }
            // The QR plates stay white in both themes (scanners need dark modules on a light field).
            Assert.All(await Page.Locator(".ci-support-qr-plate").EvaluateAllAsync<string[]>("plates => plates.map(e => getComputedStyle(e).backgroundColor)"),
                color => Assert.Equal("rgb(255, 255, 255)", color));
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
        // The bundled PayPal code is a valid QR code that leads to PayPal over https.
        var payPal = new Uri(await ScanAsync(Page.Locator("[data-kind=PayPalQr] img")));
        Assert.Equal(Uri.UriSchemeHttps, payPal.Scheme);
        Assert.True(payPal.Host == "paypal.com" || payPal.Host.EndsWith(".paypal.com", StringComparison.Ordinal) || payPal.Host == "paypal.me",
            payPal.AbsoluteUri);
        await AssertCleanAsync();
    }
}

/// <summary>
/// A configured PayPal link becomes a second button of equal width next to <i>Sponsor on GitHub</i> and replaces the PayPal QR card.
/// </summary>
public sealed class SupportPagePayPalE2ETests(SupportWithPayPalFixture fixture, PlaywrightFixture playwright)
    : SupportPageBrowserTest<SupportWithPayPalFixture>(fixture, playwright), IClassFixture<SupportWithPayPalFixture>
{
    [Fact]
    public async Task Two_qr_cards_and_two_equal_buttons()
    {
        await OpenAsync();
        await Expect(QrCards).ToHaveCountAsync(2);
        await Expect(Page.Locator("[data-kind=PayPalQr]")).ToHaveCountAsync(0);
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
