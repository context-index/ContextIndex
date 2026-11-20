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
