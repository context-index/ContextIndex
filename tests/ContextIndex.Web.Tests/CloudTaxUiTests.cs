// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Cloud prices with "+ tax" (Stripe Managed Payments, 2026-11-28): one localized format string per case ("CHF 9.00 · USD 10.00 per month + tax",
/// "CHF 5.00 · USD 5.50 + tax", the interval in the page's language), nothing added when the cloud says the prices include tax or does not say; the note next to the purchase (receipts and
/// tax invoices from Link when Managed Payments is on, "the tax of your country is added at checkout" otherwise); the store's detail view with the
/// editions' prices; right to left in Arabic with the amounts isolated.
/// </summary>
public sealed class CloudTaxUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    public CloudTaxUiTests()
    {
        UseCulture("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton(new ContextIndexOptions());
        context.Services.AddSingleton(new FeatureUsageCounters());
        context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }

    private static void UseCulture(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(code);
    }

    /// <summary>U+2068 FIRST STRONG ISOLATE and U+2069 POP DIRECTIONAL ISOLATE around the amounts in right-to-left languages.</summary>
    private const char Fsi = (char)0x2068, Pdi = (char)0x2069;

    private IStringLocalizer<SharedResource> L => context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();

    private static CloudStorePrice Price(string edition, long chf, long usd, bool taxExclusive) =>
        new(edition, edition, "month", "device", 1, 10, new Dictionary<string, long> { ["usd"] = usd, ["chf"] = chf }, null, null, "plan_" + edition, taxExclusive);

    private static CloudStoreItem Cloud(bool taxExclusive) =>
        new("contextindex.parallel-indexing", "Parallel indexing", "2.0.0", "Parallel indexing.", "ContextIndex", null, "https://store.example.org/parallel", "feature", "all",
            "device", false, false, null, true, 14, true, [Price("Professional", 900, 1000, taxExclusive), Price("Business", 1900, 2100, taxExclusive)], 1000, null, null, null, null,
            false, null) { Downloadable = false, Purchasable = true };

    private IRenderedComponent<PluginStoreDetail> Detail(bool taxExclusive, bool managed) =>
        context.Render<PluginStoreDetail>(p => p.Add(c => c.Open, true).Add(c => c.CatalogEnabled, true).Add(c => c.ManagedPayments, managed)
            .Add(c => c.Listing, new PluginStoreListing("contextindex.parallel-indexing", null, Cloud(taxExclusive))));


    // ------------------------------------------------------------------------------------------------ the format strings

    [Theory]
    [InlineData(true, "CHF 9.00 · USD 10.00 per month + tax")]
    [InlineData(false, "CHF 9.00 · USD 10.00 per month")]
    public void An_edition_price_says_plus_tax_only_when_it_excludes_tax(bool taxExclusive, string expected)
    {
        Assert.Equal(expected, CloudPriceText.Format(L, Price("Business", 900, 1000, taxExclusive)));
        // Seats multiply the amounts; the tax stays in the same format string.
        Assert.Equal(taxExclusive ? "CHF 27.00 · USD 30.00 per month + tax" : "CHF 27.00 · USD 30.00 per month",
            CloudPriceText.Format(L, Price("Business", 900, 1000, taxExclusive), quantity: 3));
    }

    [Fact]
    public void The_interval_is_shown_in_the_pages_language_and_an_unknown_one_as_the_cloud_sends_it()
    {
        var amounts = new Dictionary<string, long> { ["chf"] = 9900 };
        Assert.Equal("CHF 99.00 per year + tax", CloudPriceText.Format(L, amounts, "year", taxExclusive: true));
        Assert.Equal("CHF 99.00 per fortnight", CloudPriceText.Format(L, amounts, "fortnight", taxExclusive: false));
        UseCulture("de");
        Assert.Equal("CHF 99.00 pro Jahr + Steuern", CloudPriceText.Format(L, amounts, "year", taxExclusive: true));
    }

    [Theory]
    [InlineData(true, "CHF 5.00 · USD 5.50 + tax")]
    [InlineData(false, "CHF 5.00 · USD 5.50")]
    public void A_download_credit_pack_says_plus_tax_only_when_it_excludes_tax(bool taxExclusive, string expected)
    {
        var pack = new CloudTopUp("topup_10gb", "10 GB download credit", 10_000_000_000, new Dictionary<string, long> { ["chf"] = 500, ["usd"] = 550 }, "https://cloud.example.test/buy",
            taxExclusive);
        Assert.Equal(expected, CloudPriceText.Format(L, pack));
    }

    [Fact]
    public void A_pack_of_an_older_cloud_without_taxExclusive_shows_no_tax()
    {
        var pack = new CloudTopUp("topup_10gb", null, 10_000_000_000, new Dictionary<string, long> { ["chf"] = 500 }, null);
        Assert.False(pack.TaxExclusive);
        Assert.Equal("CHF 5.00", CloudPriceText.Format(L, pack));
    }

    // ------------------------------------------------------------------------------------------------ the note next to the purchase

    [Fact]
    public void With_managed_payments_the_note_says_receipts_and_tax_invoices_come_from_link()
    {
        var note = CloudPriceText.Note(L, managedPayments: true, taxExclusive: true)!;
        Assert.Equal(note, CloudPriceText.Note(L, managedPayments: true, taxExclusive: false));
        Assert.Contains("Link (Stripe)", note, StringComparison.Ordinal);
        Assert.Contains("receipts and tax invoices come from Link", note, StringComparison.Ordinal);
        Assert.Contains("depends on your country", note, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_managed_payments_a_tax_exclusive_price_says_the_tax_is_added_at_checkout()
    {
        Assert.Equal("Prices exclude tax: the tax of your country is added at checkout.", CloudPriceText.Note(L, managedPayments: false, taxExclusive: true));
    }

    [Fact]
    public void Prices_with_tax_included_get_no_note()
    {
        Assert.Null(CloudPriceText.Note(L, managedPayments: false, taxExclusive: false));
    }

    [Fact]
    public void The_detail_view_of_a_cloud_without_managed_payments_says_the_tax_is_added_at_checkout()
    {
        var note = Dom.One(Detail(taxExclusive: true, managed: false), "[data-testid=plugin-store-detail-tax-note]");
        Assert.Equal("Prices exclude tax: the tax of your country is added at checkout.", note.TextContent);
    }

    // ------------------------------------------------------------------------------------------------ the store's detail view

    [Fact]
    public void The_detail_view_shows_the_editions_with_plus_tax_and_the_managed_payments_note()
    {
        var cut = Detail(taxExclusive: true, managed: true);
        var list = Dom.One(cut, "[data-testid=plugin-store-detail-prices]");
        Assert.Equal("admin.plugins.store.detail.prices", list.GetAttribute("data-ui-id"));
        var lines = Dom.All(cut, "[data-testid=plugin-store-detail-price-line]");
        Assert.Equal(["Professional: CHF 9.00 · USD 10.00 per month + tax", "Business: CHF 19.00 · USD 21.00 per month + tax"], lines.Select(l => l.TextContent));
        Assert.All(lines, l => Assert.Equal("true", l.GetAttribute("data-tax-exclusive")));
        var note = Dom.One(cut, "[data-testid=plugin-store-detail-tax-note]");
        Assert.Equal("admin.plugins.store.detail.tax-note", note.GetAttribute("data-ui-id"));
        Assert.Contains("Link (Stripe)", note.TextContent, StringComparison.Ordinal);
        // The buy action is right there in the footer.
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-store-detail-buy]"));
    }

    [Fact]
    public void An_older_cloud_shows_the_prices_as_before_without_a_note()
    {
        var cut = Detail(taxExclusive: false, managed: false);
        var lines = Dom.All(cut, "[data-testid=plugin-store-detail-price-line]");
        Assert.Equal(["Professional: CHF 9.00 · USD 10.00 per month", "Business: CHF 19.00 · USD 21.00 per month"], lines.Select(l => l.TextContent));
        Assert.DoesNotContain("+ tax", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-store-detail-tax-note]"));
    }

    [Fact]
    public void Right_to_left_in_arabic_with_the_amounts_isolated_and_the_note_in_arabic()
    {
        UseCulture("ar");
        var price = CloudPriceText.Format(L, Price("Business", 1900, 2100, taxExclusive: true));
        Assert.Equal($"{Fsi}CHF 19.00 · USD 21.00{Pdi} لكل شهر + الضريبة", price);

        var cut = Detail(taxExclusive: true, managed: true);
        var line = Dom.All(cut, "[data-testid=plugin-store-detail-price-line]")[1];
        Assert.Contains($"{Fsi}CHF 19.00 · USD 21.00{Pdi}", line.TextContent, StringComparison.Ordinal);
        Assert.Contains("الضريبة", line.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("+ tax", cut.Markup, StringComparison.Ordinal);
        var note = Dom.One(cut, "[data-testid=plugin-store-detail-tax-note]").TextContent;
        Assert.Matches(@"\p{IsArabic}", note);
        Assert.Contains("Link (Stripe)", note, StringComparison.Ordinal);
        Assert.DoesNotContain("receipts", note, StringComparison.Ordinal);
        // The list's padding is logical (padding-inline-start), so it sits on the right in right-to-left pages.
        Assert.Contains("ci-store-prices", Dom.One(cut, "[data-testid=plugin-store-detail-prices]").GetAttribute("class"), StringComparison.Ordinal);
    }
}
