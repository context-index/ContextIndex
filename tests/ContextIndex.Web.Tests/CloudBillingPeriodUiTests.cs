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
/// Billing periods of 3 and 6 months (owner decision 2026-11-29): "CHF 25.00 every 3 months + tax" with the plural forms of each language (one
/// localized format string per case, the period phrase a plural message: Arabic dual "كل شهرين", "كل 3 أشهر", "كل 11 شهرًا"), "per month" unchanged
/// for a count of 1 and for an older cloud without the count, the billing period options of the purchase dialog, the renewal line of the
/// subscriptions list and the store's detail view, also right to left in Arabic with the amounts isolated.
/// </summary>
public sealed class CloudBillingPeriodUiTests : IAsyncDisposable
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

    public CloudBillingPeriodUiTests()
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

    private const char Fsi = (char)0x2068, Pdi = (char)0x2069;

    private IStringLocalizer<SharedResource> L => context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();

    private static readonly Dictionary<string, long> Amounts = new() { ["chf"] = 2500, ["usd"] = 2700 };

    private static CloudStorePrice Price(string edition, int count, long chf, long usd, bool taxExclusive = true, string interval = "month") =>
        new(edition, edition, interval, "device", 1, 10, new Dictionary<string, long> { ["chf"] = chf, ["usd"] = usd }, null, null, $"plan_{edition}_{count}", taxExclusive, count);

    private static CloudStoreItem Cloud() =>
        new("contextindex.parallel-indexing", "Parallel indexing", "2.0.0", "Parallel indexing.", "ContextIndex", null, "https://store.example.org/parallel", "feature", "all",
            "device", false, false, null, true, 14, true,
            [Price("Business", 1, 1900, 2100), Price("Business", 3, 5100, 5600), Price("Business", 6, 9000, 9900), Price("Professional", 3, 2500, 2700)], 1000, null, null, null, null,
            false, null) { Downloadable = false, Purchasable = true };

    private static CloudSubscriptionInfo Subscription(string? interval, int count, bool? renews) =>
        new("contextindex.parallel-indexing", "Parallel indexing", "sub_1", "lic_1", "Business", 2, null, new DateTimeOffset(2027, 5, 26, 12, 0, 0, TimeSpan.Zero), 7,
            null, false, 2, null, null, true, null, interval, count, renews, renews == true ? new DateTimeOffset(2027, 5, 26, 12, 0, 0, TimeSpan.Zero) : null);

    // ------------------------------------------------------------------------------------------------ the format strings

    [Theory]
    [InlineData(3, true, "CHF 25.00 · USD 27.00 every 3 months + tax")]
    [InlineData(6, true, "CHF 25.00 · USD 27.00 every 6 months + tax")]
    [InlineData(6, false, "CHF 25.00 · USD 27.00 every 6 months")]
    [InlineData(1, true, "CHF 25.00 · USD 27.00 per month + tax")]
    [InlineData(0, false, "CHF 25.00 · USD 27.00 per month")]
    public void Prices_name_the_billing_period_in_english(int count, bool taxExclusive, string expected) =>
        Assert.Equal(expected, CloudPriceText.Format(L, Amounts, "month", taxExclusive, intervalCount: count));

    [Fact]
    public void An_older_cloud_without_the_count_and_one_time_packs_read_as_before()
    {
        var older = new CloudStorePrice("Business", "Business", "month", "device", 1, 10, Amounts, null, null, "plan_b", TaxExclusive: true);
        Assert.Equal(1, older.IntervalCount);
        Assert.Equal("CHF 25.00 · USD 27.00 per month + tax", CloudPriceText.Format(L, older));
        Assert.Equal("CHF 25.00 · USD 27.00 + tax", CloudPriceText.Format(L, Amounts, null, taxExclusive: true, intervalCount: 3));
        // Seats multiply the amounts; the period stays.
        Assert.Equal("CHF 75.00 · USD 81.00 every 3 months + tax", CloudPriceText.Format(L, Price("Business", 3, 2500, 2700), quantity: 3));
        // An interval Stripe does not have keeps its count.
        Assert.Equal("CHF 25.00 · USD 27.00 per 2 × fortnight", CloudPriceText.Format(L, Amounts, "fortnight", taxExclusive: false, intervalCount: 2));
    }

    [Theory]
    [InlineData("de", 3, "CHF 25.00 · USD 27.00 alle 3 Monate + Steuern")]
    [InlineData("de", 1, "CHF 25.00 · USD 27.00 pro Monat + Steuern")]
    [InlineData("fr", 3, "CHF 25.00 · USD 27.00 tous les 3 mois + taxes")]
    [InlineData("es", 6, "CHF 25.00 · USD 27.00 cada 6 meses + impuestos")]
    [InlineData("it", 6, "CHF 25.00 · USD 27.00 ogni 6 mesi + imposte")]
    [InlineData("pt", 3, "CHF 25.00 · USD 27.00 a cada 3 meses + impostos")]
    [InlineData("el", 3, "CHF 25.00 · USD 27.00 κάθε 3 μήνες + φόρος")]
    [InlineData("tr", 3, "3 ayda bir CHF 25.00 · USD 27.00 + vergi")]
    public void Prices_name_the_billing_period_in_every_language(string language, int count, string expected)
    {
        UseCulture(language);
        Assert.Equal(expected, CloudPriceText.Format(L, Amounts, "month", taxExclusive: true, intervalCount: count));
    }

    [Theory]
    [InlineData(2, "كل شهرين")]
    [InlineData(3, "كل 3 أشهر")]
    [InlineData(6, "كل 6 أشهر")]
    [InlineData(11, "كل 11 شهرًا")]
    [InlineData(1, "كل شهر")]
    public void Arabic_uses_its_plural_forms_and_isolates_the_amounts(int count, string period)
    {
        UseCulture("ar");
        Assert.Equal(period, CloudPriceText.Every(L, "month", count));
        var text = CloudPriceText.Format(L, Amounts, "month", taxExclusive: true, intervalCount: count);
        Assert.StartsWith($"{Fsi}CHF 25.00 · USD 27.00{Pdi} ", text, StringComparison.Ordinal);
        Assert.EndsWith("+ الضريبة", text, StringComparison.Ordinal);
        if (count > 1) Assert.Contains(period, text, StringComparison.Ordinal);
        else Assert.Contains("لكل شهر", text, StringComparison.Ordinal);
        Assert.DoesNotContain("month", text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_billing_period_options_of_the_purchase_dialog_are_localized()
    {
        Assert.Equal(["Monthly", "Every 3 months", "Every 6 months", "Yearly"],
            new[] { ("month", 1), ("month", 3), ("month", 6), ("year", 1) }.Select(p => CloudPriceText.Period(L, p.Item1, p.Item2)));
        UseCulture("de");
        Assert.Equal(["Monatlich", "Alle 3 Monate", "Jährlich"], new[] { ("month", 1), ("month", 3), ("year", 1) }.Select(p => CloudPriceText.Period(L, p.Item1, p.Item2)));
        UseCulture("ar");
        Assert.Equal(["شهريًا", "كل شهرين", "كل 6 أشهر", "سنويًا"], new[] { ("month", 1), ("month", 2), ("month", 6), ("year", 1) }.Select(p => CloudPriceText.Period(L, p.Item1, p.Item2)));
    }

    // ------------------------------------------------------------------------------------------------ the subscriptions list

    [Fact]
    public void The_renewal_line_names_the_period_and_the_renewal_date()
    {
        static string Date(DateTimeOffset d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Assert.Equal("Renews every 6 months; next renewal on 2027-05-26", CloudPriceText.Renewal(L, Subscription("month", 6, true), Date));
        Assert.Equal("Renews every month; next renewal on 2027-05-26", CloudPriceText.Renewal(L, Subscription("month", 1, true), Date));
        Assert.Equal("Does not renew: ends on 2027-05-26", CloudPriceText.Renewal(L, Subscription("month", 3, false), Date));
        // An older cloud does not report the period: no line.
        Assert.Null(CloudPriceText.Renewal(L, Subscription(null, 1, null), Date));
        UseCulture("ar");
        var arabic = CloudPriceText.Renewal(L, Subscription("month", 3, true), Date)!;
        Assert.Equal("يتجدد الاشتراك كل 3 أشهر، والتجديد القادم في 2027-05-26", arabic);
        UseCulture("de");
        Assert.Equal("Verlängert sich alle 3 Monate; nächste Verlängerung am 2027-05-26", CloudPriceText.Renewal(L, Subscription("month", 3, true), Date));
    }

    // ------------------------------------------------------------------------------------------------ the store's detail view

    private IRenderedComponent<PluginStoreDetail> Detail() =>
        context.Render<PluginStoreDetail>(p => p.Add(c => c.Open, true).Add(c => c.CatalogEnabled, true).Add(c => c.ManagedPayments, true)
            .Add(c => c.Listing, new PluginStoreListing("contextindex.parallel-indexing", null, Cloud())));

    [Fact]
    public void The_detail_view_lists_every_billing_period_of_the_editions()
    {
        var lines = Dom.All(Detail(), "[data-testid=plugin-store-detail-price-line]");
        Assert.Equal(["Business: CHF 19.00 · USD 21.00 per month + tax", "Business: CHF 51.00 · USD 56.00 every 3 months + tax",
            "Business: CHF 90.00 · USD 99.00 every 6 months + tax", "Professional: CHF 25.00 · USD 27.00 every 3 months + tax"], lines.Select(l => l.TextContent));
    }

    [Fact]
    public void The_detail_view_right_to_left_in_arabic()
    {
        UseCulture("ar");
        var lines = Dom.All(Detail(), "[data-testid=plugin-store-detail-price-line]").Select(l => l.TextContent).ToList();
        Assert.Contains(lines, l => l.Contains($"{Fsi}CHF 51.00 · USD 56.00{Pdi} كل 3 أشهر + الضريبة", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains($"{Fsi}CHF 90.00 · USD 99.00{Pdi} كل 6 أشهر + الضريبة", StringComparison.Ordinal));
        Assert.All(lines, l => Assert.DoesNotContain("months", l, StringComparison.Ordinal));
    }
}
