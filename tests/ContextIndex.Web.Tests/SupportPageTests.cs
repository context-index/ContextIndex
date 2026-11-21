using static ContextIndex.Web.Tests.Dom;
using System.Globalization;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Web.Components.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

public sealed class SupportPageTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public SupportPageTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public ValueTask DisposeAsync() => context.DisposeAsync();

    [Fact]
    public void Without_links_the_page_says_they_will_follow_and_lists_no_sponsors()
    {
        context.Services.AddSingleton(new ContextIndexOptions());
        var cut = context.Render<SupportPage>();
        Assert.NotNull(One(cut, "[data-testid=support-no-links]"));
        Assert.Empty(All(cut, "[data-testid=support-link]"));
        Assert.NotNull(One(cut, "[data-testid=sponsors-empty]"));
    }

    [Fact]
    public void Configured_links_open_the_provider_in_a_new_tab_and_invalid_ones_are_hidden()
    {
        var options = new ContextIndexOptions();
        options.Support.GitHubSponsors = "octocat";
        options.Support.PayPal = "https://evil.example/paypal"; // dropped
        options.Support.BuyMeACoffee = "octocat";
        options.Support.Sponsors = [new SponsorEntry { Name = "Acme", Tier = "gold", Url = "https://acme.example" }, new SponsorEntry { Name = "Jo" }];
        context.Services.AddSingleton(options);

        var cut = context.Render<SupportPage>();

        var links = All(cut, "[data-testid=support-link]");
        Assert.Equal(["GitHubSponsors", "BuyMeACoffee"], links.Select(l => l.GetAttribute("data-kind")));
        var anchors = All(cut, "[data-testid=support-link] a");
        Assert.Equal(["https://github.com/sponsors/octocat", "https://buymeacoffee.com/octocat"], anchors.Select(a => a.GetAttribute("href")));
        Assert.All(anchors, a =>
        {
            Assert.Equal("_blank", a.GetAttribute("target"));
            Assert.Equal("noopener noreferrer", a.GetAttribute("rel"));
        });
        Assert.DoesNotContain("evil.example", cut.Markup, StringComparison.Ordinal);

        var tiers = All(cut, "[data-testid=sponsor-tier]");
        Assert.Equal(["gold", "backer"], tiers.Select(t => t.GetAttribute("data-tier")));
        Assert.Contains("Gold sponsors", tiers[0].TextContent, StringComparison.Ordinal);
        Assert.Equal("https://acme.example/", One(cut, "[data-testid=sponsor] a").GetAttribute("href"));
    }

    [Fact]
    public void Maintainer_links_show_their_qr_codes_and_the_first_link_is_the_primary_action()
    {
        var options = new ContextIndexOptions();
        options.Support.BuyMeACoffee = "Husam";
        options.Support.PayPal = "https://paypal.me/someone"; // no bundled QR code for PayPal
        context.Services.AddSingleton(options);

        var cut = context.Render<SupportPage>();

        var cards = All(cut, "[data-testid=support-link]");
        Assert.Equal(["PayPal", "BuyMeACoffee"], cards.Select(c => c.GetAttribute("data-kind")));
        var images = All(cut, "[data-testid=support-qr] img");
        Assert.Equal(["img/support/buymeacoffee-qr.png"], images.Select(i => i.GetAttribute("src")));
        Assert.Equal("QR code for Buy Me a Coffee", images[0].GetAttribute("alt"));
        Assert.Contains("Scan with your phone", cards[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("ci-btn-primary", cards[0].QuerySelector("a")!.ClassName, StringComparison.Ordinal);
        Assert.DoesNotContain("ci-btn-primary", cards[1].QuerySelector("a")!.ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public void A_changed_link_never_shows_a_qr_code_for_another_target()
    {
        var options = new ContextIndexOptions();
        options.Support.PayPal = "https://paypal.me/someone-else";
        options.Support.BuyMeACoffee = "someone-else";
        context.Services.AddSingleton(options);

        var cut = context.Render<SupportPage>();

        Assert.Equal(2, All(cut, "[data-testid=support-link]").Count);
        Assert.Empty(All(cut, "[data-testid=support-qr]"));
    }

    [Fact]
    public void The_bundled_qr_images_exist()
    {
        var root = Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "wwwroot");
        Assert.True(File.Exists(Path.Combine(root, "img", "support", "buymeacoffee-qr.png")), root);
        Assert.True(File.Exists(Path.Combine(root, "img", "support", "paypal-qr.png")), root);
    }

    [Fact]
    public void The_paypal_qr_code_is_shown_without_a_link_when_no_paypal_link_is_set()
    {
        var options = new ContextIndexOptions();
        options.Support.BuyMeACoffee = "Husam";
        options.Support.PayPalQrCode = true;
        context.Services.AddSingleton(options);

        var cut = context.Render<SupportPage>();

        var card = One(cut, "[data-testid=support-link][data-kind=PayPalQr]");
        Assert.Empty(card.QuerySelectorAll("a"));
        Assert.Equal("img/support/paypal-qr.png", card.QuerySelector("img")!.GetAttribute("src"));
        Assert.Contains("Scan with the PayPal app", card.TextContent, StringComparison.Ordinal);
        Assert.Contains("ci-btn-primary", One(cut, "[data-testid=support-link][data-kind=BuyMeACoffee] a").ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public void A_paypal_link_replaces_the_qr_only_card()
    {
        var options = new ContextIndexOptions();
        options.Support.PayPal = "https://paypal.me/someone";
        options.Support.PayPalQrCode = true;
        context.Services.AddSingleton(options);

        var cut = context.Render<SupportPage>();

        Assert.Empty(All(cut, "[data-kind=PayPalQr]"));
        Assert.Single(All(cut, "[data-testid=support-link][data-kind=PayPal]"));
    }

    [Fact]
    public void Disabled_support_shows_no_links()
    {
        var options = new ContextIndexOptions();
        options.Support.Enabled = false;
        options.Support.GitHubSponsors = "octocat";
        context.Services.AddSingleton(options);
        var cut = context.Render<SupportPage>();
        Assert.Empty(All(cut, "[data-testid=support-link]"));
    }
}
