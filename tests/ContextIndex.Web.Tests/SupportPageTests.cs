using static ContextIndex.Web.Tests.Dom;
using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Web.Components.Pages;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace ContextIndex.Web.Tests;

public sealed partial class SupportPageTests : IAsyncDisposable
{
    private const string BuyMeACoffee = "https://buymeacoffee.com/Husam";
    private const string Stripe = "https://buy.stripe.com/00wbIU2k696t9nB3XM4Vy00";
    private const string GitHubSponsors = "https://github.com/sponsors/husam-ebish";

    private readonly BunitContext context = TestHost.Create();

    public SupportPageTests() => UseCulture("en");

    public ValueTask DisposeAsync() => context.DisposeAsync();

    private static void UseCulture(string name)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
    }

    /// <summary>The maintainer's channels as configured in appsettings.json (no PayPal link yet).</summary>
    private static ContextIndexOptions MaintainerOptions(Action<SupportOptions>? change = null)
    {
        var options = new ContextIndexOptions();
        options.Support.BuyMeACoffee = "Husam";
        options.Support.Stripe = Stripe;
        options.Support.GitHubSponsors = "husam-ebish";
        change?.Invoke(options.Support);
        return options;
    }

    private IRenderedComponent<SupportPage> Render(ContextIndexOptions options)
    {
        context.Services.AddSingleton(options);
        return context.Render<SupportPage>();
    }

    private static IEnumerable<string?> Kinds(IEnumerable<IElement> elements) => elements.Select(e => e.GetAttribute("data-kind"));

    /// <summary>Rasterizes the rendered SVG (its dark-module runs) and decodes it like a phone camera would, with ZXing's reader.</summary>
    private static string DecodeQr(IElement svg)
    {
        var size = int.Parse(svg.GetAttribute("viewBox")!.Split(' ')[2], CultureInfo.InvariantCulture);
        const int scale = 4;
        var width = size * scale;
        var pixels = Enumerable.Repeat((byte)255, width * width).ToArray();
        var runs = ModuleRun().Matches(svg.QuerySelector("path")!.GetAttribute("d")!);
        Assert.NotEmpty(runs);
        foreach (Match run in runs)
        {
            var x = int.Parse(run.Groups[1].Value, CultureInfo.InvariantCulture);
            var y = int.Parse(run.Groups[2].Value, CultureInfo.InvariantCulture);
            var length = int.Parse(run.Groups[3].Value, CultureInfo.InvariantCulture);
            for (var py = y * scale; py < (y + 1) * scale; py++)
                for (var px = x * scale; px < (x + length) * scale; px++)
                    pixels[py * width + px] = 0;
        }
        var bitmap = new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(pixels, width, width, RGBLuminanceSource.BitmapFormat.Gray8)));
        var result = new QRCodeReader().decode(bitmap) ?? throw new InvalidOperationException("The QR code could not be decoded.");
        return result.Text;
    }

    [GeneratedRegex(@"M(\d+) (\d+)h(\d+)v1h-\d+z")]
    private static partial Regex ModuleRun();

    [Fact]
    public void Without_links_the_page_says_they_will_follow_and_lists_no_sponsors()
    {
        var cut = Render(new ContextIndexOptions());
        Assert.NotNull(One(cut, "[data-testid=support-no-links]"));
        Assert.Empty(All(cut, "[data-testid=support-link]"));
        Assert.Empty(All(cut, "[data-testid=support-qr-channels]"));
        Assert.Empty(All(cut, "[data-testid=support-direct]"));
        Assert.NotNull(One(cut, "[data-testid=sponsors-empty]"));
    }

    [Fact]
    public void The_maintainer_channels_render_two_qr_cards_and_the_github_button_with_their_links()
    {
        var cut = Render(MaintainerOptions());

        var qrCards = All(cut, "[data-testid=support-qr-channels] [data-testid=support-link]");
        Assert.Equal(["BuyMeACoffee", "Stripe"], Kinds(qrCards));
        Assert.Equal([BuyMeACoffee, Stripe], qrCards.Select(c => c.QuerySelector("a")!.GetAttribute("href")));
        Assert.Equal(["Buy me a coffee (opens in a new tab)", "Donate by card (opens in a new tab)"],
            qrCards.Select(c => Regex.Replace(c.QuerySelector("a")!.TextContent, @"\s+", " ").Trim()));
        // Both QR cards are equal: the same primary action and the same QR frame.
        Assert.All(qrCards, c => Assert.Contains("ci-btn-primary", c.QuerySelector("a")!.ClassName, StringComparison.Ordinal));
        Assert.All(qrCards, c => Assert.NotNull(c.QuerySelector(".ci-support-qr-shell .ci-support-qr-plate svg[data-testid=qr-code]")));

        var direct = All(cut, "[data-testid=support-direct] [data-testid=support-link]");
        Assert.Equal(["GitHubSponsors"], Kinds(direct));
        Assert.Equal(GitHubSponsors, direct[0].GetAttribute("href"));
        Assert.Contains("Sponsor on GitHub", direct[0].TextContent, StringComparison.Ordinal);
        Assert.NotNull(direct[0].QuerySelector(".ci-support-icon-githubsponsors svg"));
        Assert.Empty(direct[0].QuerySelectorAll("[data-testid=qr-code]"));
        Assert.Empty(All(cut, "[data-kind=PayPal], [data-kind=PayPalQr]"));
        // No third-party frames or images: everything is rendered by the app.
        Assert.Empty(All(cut, "iframe"));
        Assert.DoesNotContain("github.com/sponsors/husam-ebish/button", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_external_link_opens_in_a_new_tab_without_an_opener()
    {
        var cut = Render(MaintainerOptions(s => s.PayPal = "https://paypal.me/someone"));

        var anchors = All(cut, "[data-testid=support-link] a, a[data-testid=support-link]");
        Assert.Equal(4, anchors.Count);
        Assert.All(anchors, a =>
        {
            Assert.Equal("_blank", a.GetAttribute("target"));
            Assert.Equal("noopener noreferrer", a.GetAttribute("rel"));
        });
    }

    [Fact]
    public void The_qr_codes_decode_to_the_exact_configured_links()
    {
        var cut = Render(MaintainerOptions());

        var codes = All(cut, "[data-testid=support-qr] svg[data-testid=qr-code]");
        Assert.Equal([BuyMeACoffee, Stripe], codes.Select(DecodeQr));
        Assert.Equal(["QR code for Buy Me a Coffee", "QR code for Card payment (Stripe)"], codes.Select(c => c.GetAttribute("aria-label")));
        Assert.All(codes, c => Assert.Equal("img", c.GetAttribute("role")));
        // Same size and frame for every code.
        Assert.All(codes, c => Assert.Equal("185", c.GetAttribute("width"))); // version 4 + quiet zone, 5 px per module
    }

    [Fact]
    public void A_changed_link_gets_its_own_qr_code()
    {
        var cut = Render(MaintainerOptions(s =>
        {
            s.BuyMeACoffee = "someone-else";
            s.Stripe = "https://donate.stripe.com/test_other";
        }));

        Assert.Equal(["https://buymeacoffee.com/someone-else", "https://donate.stripe.com/test_other"],
            All(cut, "[data-testid=support-qr] svg").Select(DecodeQr));
    }

    [Fact]
    public void A_configured_paypal_link_becomes_the_second_button_next_to_github()
    {
        var cut = Render(MaintainerOptions(s => s.PayPal = "https://paypal.me/someone"));

        var direct = All(cut, "[data-testid=support-direct] [data-testid=support-link]");
        Assert.Equal(["GitHubSponsors", "PayPal"], Kinds(direct));
        Assert.Equal("https://paypal.me/someone", direct[1].GetAttribute("href"));
        Assert.Contains("Donate with PayPal", direct[1].TextContent, StringComparison.Ordinal);
        Assert.Equal(2, All(cut, "[data-testid=support-qr] svg").Count);
    }

    [Fact]
    public void Hidden_channels_do_not_render()
    {
        var cut = Render(MaintainerOptions(s =>
        {
            s.Stripe = "";
            s.GitHubSponsors = " ";
        }));
        Assert.Equal(["BuyMeACoffee"], Kinds(All(cut, "[data-testid=support-link]")));
        Assert.Empty(All(cut, "[data-testid=support-direct]"));
        Assert.DoesNotContain("stripe", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("github.com", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_direct_channels_render_without_the_qr_grid()
    {
        var cut = Render(MaintainerOptions(s =>
        {
            s.BuyMeACoffee = null;
            s.Stripe = null;
        }));
        Assert.Empty(All(cut, "[data-testid=support-qr-channels]"));
        Assert.Empty(All(cut, "[data-testid=qr-code]"));
        Assert.Equal(["GitHubSponsors"], Kinds(All(cut, "[data-testid=support-link]")));
    }

    [Fact]
    public void Invalid_links_are_hidden_and_sponsors_are_listed_by_tier()
    {
        var cut = Render(MaintainerOptions(s =>
        {
            s.PayPal = "https://evil.example/paypal"; // dropped
            s.Stripe = "https://buy.stripe.com.evil.example/x"; // dropped
            s.Sponsors = [new SponsorEntry { Name = "Acme", Tier = "gold", Url = "https://acme.example" }, new SponsorEntry { Name = "Jo" }];
        }));

        Assert.Equal(["BuyMeACoffee", "GitHubSponsors"], Kinds(All(cut, "[data-testid=support-link]")));
        Assert.DoesNotContain("evil.example", cut.Markup, StringComparison.Ordinal);
        var tiers = All(cut, "[data-testid=sponsor-tier]");
        Assert.Equal(["gold", "backer"], tiers.Select(t => t.GetAttribute("data-tier")));
        Assert.Contains("Gold sponsors", tiers[0].TextContent, StringComparison.Ordinal);
        Assert.Equal("https://acme.example/", One(cut, "[data-testid=sponsor] a").GetAttribute("href"));
    }

    [Fact]
    public void Disabled_support_renders_no_channel()
    {
        var cut = Render(MaintainerOptions(s =>
        {
            s.Enabled = false;
            s.PayPal = "https://paypal.me/someone";
            s.PayPalQrCode = true;
        }));
        Assert.Empty(All(cut, "[data-testid=support-link]"));
        Assert.Empty(All(cut, "[data-testid=qr-code], [data-testid=support-qr], [data-testid=support-direct]"));
        Assert.Empty(All(cut, "a[target=_blank]"));
        Assert.DoesNotContain("stripe", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Arabic_keeps_the_logical_channel_order_with_arabic_labels()
    {
        UseCulture("ar");
        var cut = Render(MaintainerOptions(s => s.PayPal = "https://paypal.me/someone"));

        // DOM order is the reading order; the right-to-left page (html dir="rtl") puts the first card on the right through the grid.
        Assert.Equal(["BuyMeACoffee", "Stripe"], Kinds(All(cut, "[data-testid=support-qr-channels] [data-testid=support-link]")));
        Assert.Equal(["GitHubSponsors", "PayPal"], Kinds(All(cut, "[data-testid=support-direct] [data-testid=support-link]")));
        Assert.Contains("طرق أخرى للدعم", One(cut, "[data-testid=support-direct] h3").TextContent, StringComparison.Ordinal);
        Assert.Contains("كن راعيًا على GitHub", One(cut, "a[data-kind=GitHubSponsors]").TextContent, StringComparison.Ordinal);
        Assert.Contains("تبرّع عبر PayPal", One(cut, "a[data-kind=PayPal]").TextContent, StringComparison.Ordinal);
        Assert.Contains("تبرّع بالبطاقة", One(cut, "[data-kind=Stripe] a").TextContent, StringComparison.Ordinal);
        Assert.Equal("رمز QR لـ Buy Me a Coffee", One(cut, "[data-kind=BuyMeACoffee] svg[data-testid=qr-code]").GetAttribute("aria-label"));
        // The links themselves stay unchanged.
        Assert.Equal(Stripe, DecodeQr(One(cut, "[data-kind=Stripe] svg[data-testid=qr-code]")));
    }

    [Fact]
    public void The_support_styles_use_logical_directions_only()
    {
        var css = File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Components", "Pages", "SupportPage.razor.css"));
        Assert.DoesNotMatch(new Regex(@"(margin|padding|border)-(left|right)|\b(left|right)\s*:|text-align:\s*(left|right)"), css);
    }

    [Fact]
    public void The_bundled_paypal_qr_card_is_available_but_off_by_default()
    {
        Assert.False(new SupportOptions().PayPalQrCode);
        var cut = Render(MaintainerOptions(s => s.PayPalQrCode = true));

        var card = One(cut, "[data-testid=support-qr-channels] [data-testid=support-link][data-kind=PayPalQr]");
        Assert.Empty(card.QuerySelectorAll("a"));
        Assert.Equal("img/support/paypal-qr.png", card.QuerySelector("img")!.GetAttribute("src"));
        Assert.Contains("Scan with the PayPal app", card.TextContent, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "wwwroot", "img", "support", "paypal-qr.png")));
    }

    [Fact]
    public void A_paypal_link_replaces_the_qr_only_card()
    {
        var cut = Render(MaintainerOptions(s =>
        {
            s.PayPal = "https://paypal.me/someone";
            s.PayPalQrCode = true;
        }));
        Assert.Empty(All(cut, "[data-kind=PayPalQr]"));
        Assert.Single(All(cut, "[data-testid=support-direct] [data-kind=PayPal]"));
    }

    [Fact]
    public void The_default_configuration_has_the_maintainer_links_and_an_empty_value_hides_a_channel()
    {
        var appSettings = Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "appsettings.json");
        var defaults = new SupportOptions();
        new ConfigurationBuilder().AddJsonFile(appSettings).Build().GetSection("ContextIndex:Support").Bind(defaults);
        Assert.True(defaults.Enabled);
        Assert.False(defaults.PayPalQrCode);
        Assert.Equal([GitHubSponsors, BuyMeACoffee, Stripe], SupportLinks.Resolve(defaults).Select(l => l.Url.AbsoluteUri));

        var hidden = new SupportOptions();
        new ConfigurationBuilder().AddJsonFile(appSettings)
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ContextIndex:Support:Stripe"] = "", ["ContextIndex:Support:GitHubSponsors"] = "" })
            .Build().GetSection("ContextIndex:Support").Bind(hidden);
        Assert.Equal([SupportLinkKind.BuyMeACoffee], SupportLinks.Resolve(hidden).Select(l => l.Kind));
    }

    /// <summary>ContextIndex is source-available (CISAL 1.0, LICENSE.md), not open source: no UI language may claim otherwise.</summary>
    [Fact]
    public void No_language_calls_contextindex_open_source()
    {
        var resources = new System.Resources.ResourceManager("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);
        string[] claims = ["open source", "open-source", "quelloffen", "código abierto", "código aberto", "açık kaynak", "ανοιχτού κώδικα", "مفتوح المصدر"];
        foreach (var language in UiLanguages.All)
        {
            var culture = CultureInfo.GetCultureInfo(language.Code);
            foreach (var key in new[] { "SupportSubtitle", "UsageStatsHonesty" })
            {
                var text = resources.GetString(key, culture)!;
                Assert.DoesNotContain(claims, claim => text.Contains(claim, StringComparison.OrdinalIgnoreCase));
            }
        }
        UseCulture("en");
        var cut = Render(MaintainerOptions());
        Assert.Contains("ContextIndex is free to use and source-available.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void The_funding_file_lists_github_sponsors_and_the_custom_links()
    {
        var funding = File.ReadAllLines(Path.Combine(TestHost.RepositoryRoot(), ".github", "FUNDING.yml"));
        Assert.Contains("github: husam-ebish", funding);
        Assert.Contains($"custom: [\"{BuyMeACoffee}\", \"{Stripe}\"]", funding);
    }
}
