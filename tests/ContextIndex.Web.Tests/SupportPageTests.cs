// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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

    /// <summary>The maintainer's channels as configured in appsettings.json (no PayPal link yet, the bundled PayPal QR code).</summary>
    private static ContextIndexOptions MaintainerOptions(Action<SupportOptions>? change = null)
    {
        var options = new ContextIndexOptions();
        options.Support.BuyMeACoffee = "Husam";
        options.Support.Stripe = Stripe;
        options.Support.GitHubSponsors = "husam-ebish";
        options.Support.PayPalQrCode = true;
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
    public void The_maintainer_channels_render_three_qr_cards_and_the_github_button_with_their_links()
    {
        var cut = Render(MaintainerOptions());

        Assert.Equal(["BuyMeACoffee", "Stripe", "PayPalQr"], Kinds(All(cut, "[data-testid=support-qr-channels] [data-testid=support-link]")));
        Assert.Equal("3", One(cut, "[data-testid=support-qr-channels]").GetAttribute("data-count"));
        var qrCards = All(cut, "[data-testid=support-qr-channels] [data-testid=support-link]:not([data-kind=PayPalQr])");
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
        Assert.Empty(All(cut, "[data-kind=PayPal]"));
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
        Assert.Equal(["BuyMeACoffee", "PayPalQr"], Kinds(All(cut, "[data-testid=support-link]")));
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
            s.PayPalQrCode = false;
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

        // The dropped PayPal link does not hide the PayPal QR card.
        Assert.Equal(["BuyMeACoffee", "PayPalQr", "GitHubSponsors"], Kinds(All(cut, "[data-testid=support-link]")));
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
    public void The_paypal_qr_card_is_a_qr_code_only_with_the_layout_of_the_other_cards()
    {
        var cut = Render(MaintainerOptions());

        var card = One(cut, "[data-testid=support-qr-channels] [data-testid=support-link][data-kind=PayPalQr]");
        var coffee = One(cut, "[data-testid=support-qr-channels] [data-testid=support-link][data-kind=BuyMeACoffee]");
        // No button and no link: PayPal's QR link only works in the PayPal app.
        Assert.Empty(card.QuerySelectorAll("a, button"));
        Assert.Equal("img/support/paypal-qr.png", card.QuerySelector("img")!.GetAttribute("src"));
        Assert.Equal("QR code for PayPal", card.QuerySelector("img")!.GetAttribute("alt"));
        Assert.Contains("Scan with the PayPal app", card.QuerySelector("figcaption")!.TextContent, StringComparison.Ordinal);
        // The same parts as the other cards: icon slot, name and text, QR shell and plate, caption, and the (empty) action row.
        foreach (var part in new[] { ".ci-support-card-body > .ci-support-icon", ".ci-support-name", ".ci-support-card-body p",
                     "figure.ci-support-qr .ci-support-qr-shell > .ci-support-qr-plate", "figure.ci-support-qr > figcaption", ".ci-support-action" })
        {
            Assert.NotNull(coffee.QuerySelector(part));
            Assert.NotNull(card.QuerySelector(part));
        }
        Assert.Equal("true", card.QuerySelector(".ci-support-action")!.GetAttribute("aria-hidden"));
        Assert.Empty(card.QuerySelector(".ci-support-action")!.Children);
        Assert.True(File.Exists(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "wwwroot", "img", "support", "paypal-qr.png")));
    }

    [Fact]
    public void The_paypal_qr_card_needs_its_option()
    {
        // Off unless configured (appsettings.json turns it on for the maintainer's links).
        Assert.False(new SupportOptions().PayPalQrCode);
        var cut = Render(MaintainerOptions(s => s.PayPalQrCode = false));
        Assert.Equal(["BuyMeACoffee", "Stripe"], Kinds(All(cut, "[data-testid=support-qr-channels] [data-testid=support-link]")));
        Assert.Equal("2", One(cut, "[data-testid=support-qr-channels]").GetAttribute("data-count"));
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
        Assert.True(defaults.PayPalQrCode); // the PayPal QR card is shown by default
        Assert.Equal([GitHubSponsors, BuyMeACoffee, Stripe], SupportLinks.Resolve(defaults).Select(l => l.Url.AbsoluteUri));

        var hidden = new SupportOptions();
        new ConfigurationBuilder().AddJsonFile(appSettings)
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ContextIndex:Support:Stripe"] = "", ["ContextIndex:Support:GitHubSponsors"] = "" })
            .Build().GetSection("ContextIndex:Support").Bind(hidden);
        Assert.Equal([SupportLinkKind.BuyMeACoffee], SupportLinks.Resolve(hidden).Select(l => l.Kind));
    }

    /// <summary>
    /// The phrase "open source" in the nine UI languages (case-insensitive). ContextIndex is source-available (CISAL 1.0,
    /// LICENSE.md); our own wording never uses the phrase, not even for third-party tools or model licenses.
    /// </summary>
    private static readonly string[] OpenSourceClaims =
    [
        "open source", "open-source", "opensource",                       // en, and the loanword in de/fr/it/pt
        "quelloffen", "offener Quellcode", "offenem Quellcode",          // de
        "code source ouvert", "source ouverte", "logiciel libre",        // fr
        "codice aperto", "sorgente aperto",                              // it
        "código abierto", "fuente abierta",                              // es
        "código aberto", "código-fonte aberto", "fonte aberta",          // pt
        "açık kaynak",                                                   // tr
        "ανοιχτού κώδικα", "ανοικτού κώδικα", "ανοιχτό κώδικα", "ανοιχτός κώδικας", "ανοικτός κώδικας", // el
        "مفتوح المصدر", "مفتوحة المصدر", "المصدر المفتوح", "مصدر مفتوح",   // ar
    ];

    /// <summary>ContextIndex is source-available (CISAL 1.0, LICENSE.md), not open source: no UI text in any language uses the phrase.</summary>
    [Fact]
    public void No_language_calls_contextindex_open_source()
    {
        var resourceFiles = Directory.EnumerateFiles(Path.Combine(TestHost.RepositoryRoot(), "src"), "*.resx", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();
        // Every UI language has its resource file among the scanned ones.
        foreach (var language in UiLanguages.All)
        {
            var name = language.Code == UiLanguages.DefaultCode ? "SharedResource.resx" : $"SharedResource.{language.Code}.resx";
            Assert.Contains(resourceFiles, f => Path.GetFileName(f) == name);
        }
        var hits = new List<string>();
        foreach (var file in resourceFiles)
        {
            foreach (var data in System.Xml.Linq.XDocument.Load(file).Root!.Elements("data"))
            {
                var text = (string?)data.Element("value") ?? "";
                hits.AddRange(OpenSourceClaims.Where(claim => text.Contains(claim, StringComparison.OrdinalIgnoreCase))
                    .Select(claim => $"{Path.GetFileName(file)} {(string?)data.Attribute("name")}: \"{claim}\""));
            }
        }
        Assert.True(hits.Count == 0, "Resource values using the phrase open source: " + string.Join("; ", hits));

        // The compiled resources the UI actually reads, in every language.
        var resources = new System.Resources.ResourceManager("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);
        foreach (var language in UiLanguages.All)
        {
            var culture = CultureInfo.GetCultureInfo(language.Code);
            foreach (var key in new[] { "SupportSubtitle", "UsageStatsHonesty", "AiSpecialTerms", "OpenSourceFile" })
            {
                var text = resources.GetString(key, culture)!;
                Assert.DoesNotContain(OpenSourceClaims, claim => text.Contains(claim, StringComparison.OrdinalIgnoreCase));
            }
        }
        UseCulture("en");
        var cut = Render(MaintainerOptions());
        Assert.Contains("ContextIndex is free to use and source-available.", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// Repository hygiene: README, LICENSE, CONTRIBUTING, the changelog and the documentation never use the phrase "open source" (also not
    /// across a line break): ContextIndex is source-available and its license is "not an OSI-approved license".
    /// </summary>
    [Fact]
    public void The_readme_license_contributing_and_docs_do_not_use_the_phrase_open_source()
    {
        var root = TestHost.RepositoryRoot();
        var files = new[] { "README.md", "LICENSE.md", "CONTRIBUTING.md", "CHANGELOG.md" }.Select(f => Path.Combine(root, f))
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "docs"), "*.md", SearchOption.AllDirectories))
            .ToList();
        Assert.True(files.Count > 3);
        var phrase = OpenSourcePhrase();
        var hits = files.Where(f => phrase.IsMatch(File.ReadAllText(f))).Select(f => Path.GetRelativePath(root, f)).ToList();
        Assert.True(hits.Count == 0, "Files using the phrase open source: " + string.Join(", ", hits));
        Assert.Contains("Not an OSI-approved license.", File.ReadAllText(Path.Combine(root, "LICENSE.md")), StringComparison.Ordinal);
    }

    [GeneratedRegex(@"open[\s-]+source", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OpenSourcePhrase();

    [Fact]
    public void The_funding_file_lists_github_sponsors_and_the_custom_links()
    {
        var funding = File.ReadAllLines(Path.Combine(TestHost.RepositoryRoot(), ".github", "FUNDING.yml"));
        Assert.Contains("github: husam-ebish", funding);
        Assert.Contains($"custom: [\"{BuyMeACoffee}\", \"{Stripe}\"]", funding);
    }
}
