// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Configuration;

namespace ContextIndex.IntegrationTests;

/// <summary>Support (donation) links are only rendered for https URLs on the provider's own hosts.</summary>
public sealed class SupportLinksTests
{
    [Fact]
    public void Account_names_expand_to_the_provider_urls()
    {
        var links = SupportLinks.Resolve(new SupportOptions
        {
            GitHubSponsors = "octo-cat", PayPal = "octocat", BuyMeACoffee = "octo.cat", Stripe = "https://buy.stripe.com/test_abc123",
        });
        Assert.Equal(
        [
            "https://github.com/sponsors/octo-cat", "https://paypal.me/octocat", "https://buymeacoffee.com/octo.cat",
            "https://buy.stripe.com/test_abc123",
        ], links.Select(l => l.Url.AbsoluteUri));
        Assert.Equal([SupportLinkKind.GitHubSponsors, SupportLinkKind.PayPal, SupportLinkKind.BuyMeACoffee, SupportLinkKind.Stripe],
            links.Select(l => l.Kind));
    }

    [Fact]
    public void Empty_settings_render_no_links()
    {
        Assert.Empty(SupportLinks.Resolve(new SupportOptions()));
        Assert.Empty(SupportLinks.Resolve(new SupportOptions { GitHubSponsors = " ", PayPal = "", Stripe = null }));
    }

    [Theory]
    [InlineData("http://paypal.me/octocat")] // not https
    [InlineData("https://paypal.me.evil.example/octocat")] // foreign host
    [InlineData("https://evil.example/paypal.me")]
    [InlineData("https://user:pass@paypal.me/octocat")] // credentials
    [InlineData("https://paypal.me:8443/octocat")] // non-default port
    [InlineData("javascript:alert(1)")]
    [InlineData("octo cat")] // not an account name
    [InlineData("../../admin")]
    public void Invalid_paypal_values_are_dropped(string value) =>
        Assert.Empty(SupportLinks.Resolve(new SupportOptions { PayPal = value }));

    [Theory]
    [InlineData("acct_123")] // a Stripe link must be a full payment link URL
    [InlineData("https://stripe.com/payments")]
    [InlineData("https://buy.stripe.com.evil.example/x")]
    public void Stripe_accepts_only_payment_link_hosts(string value) =>
        Assert.Empty(SupportLinks.Resolve(new SupportOptions { Stripe = value }));

    [Theory]
    [InlineData("https://github.com/octocat")] // not a sponsors page
    [InlineData("https://github.com/sponsors/")]
    public void GitHub_urls_must_point_to_a_sponsors_page(string value) =>
        Assert.Empty(SupportLinks.Resolve(new SupportOptions { GitHubSponsors = value }));

    [Fact]
    public void Full_provider_urls_are_accepted()
    {
        var links = SupportLinks.Resolve(new SupportOptions
        {
            GitHubSponsors = "https://github.com/sponsors/octocat", PayPal = "https://www.paypal.com/donate/?hosted_button_id=ABC",
            BuyMeACoffee = "https://www.buymeacoffee.com/octocat", Stripe = "https://donate.stripe.com/abc",
        });
        Assert.Equal(4, links.Count);
    }

    [Fact]
    public void Sponsors_are_ordered_by_tier_and_name_and_only_https_links_are_kept()
    {
        var sponsors = SupportLinks.Sponsors(new SupportOptions
        {
            Sponsors =
            [
                new SponsorEntry { Name = "Zeta", Tier = "backer" },
                new SponsorEntry { Name = "Acme", Tier = "GOLD", Url = "https://acme.example" },
                new SponsorEntry { Name = "Beta", Tier = "silver", Url = "http://beta.example" },
                new SponsorEntry { Name = "Alpha", Tier = "unknown-tier" },
                new SponsorEntry { Name = "  " },
            ],
        });
        Assert.Equal(["Acme", "Beta", "Alpha", "Zeta"], sponsors.Select(s => s.Name));
        Assert.Equal(["gold", "silver", "backer", "backer"], sponsors.Select(s => s.Tier));
        Assert.Equal("https://acme.example/", sponsors[0].Url?.AbsoluteUri);
        Assert.Null(sponsors[1].Url); // http is not linked
    }
}
