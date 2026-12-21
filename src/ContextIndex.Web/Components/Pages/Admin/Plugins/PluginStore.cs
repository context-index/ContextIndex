// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

/// <summary>The price models of the store's cards and the free/paid filter.</summary>
public static class PluginStorePrices
{
    /// <summary>Free (catalog <c>pricing.model</c> free).</summary>
    public const string Free = "free";
    /// <summary>Paid (catalog <c>pricing.model</c> paid, a premium entry, or for sale in the ContextIndex Cloud store).</summary>
    public const string Paid = "paid";
    /// <summary>The catalog does not say.</summary>
    public const string Unknown = "unknown";
}

/// <summary>
/// One plugin of the store's browse view: the entry of the signed plugin catalog and/or the entry of the ContextIndex Cloud store (only while
/// commerce is on) with the same plugin id, merged into one card. The catalog supplies the install, the texts, the images, the permissions and
/// the category; the cloud supplies the editions, the trial, the free Personal licence (never for a free plugin, which gets the free-plugin
/// licence automatically on install) and the purchase.
/// </summary>
public sealed record PluginStoreListing(string Id, PluginCatalogItem? Catalog, CloudStoreItem? Cloud)
{
    public string Builds => this.Catalog is { Installable: true } catalog ? catalog.Entry.Builds : this.Cloud?.Builds ?? this.Catalog?.Entry.Builds ?? "official";
    public string Name => Cloud?.Name ?? Catalog?.Entry.Name ?? Id;

    /// <summary>The version on offer: the catalog's when it can be installed here, else the cloud's (exactly this ContextIndex version), else the catalog's.</summary>
    public string Version => Catalog is { Installable: true } installable ? installable.Entry.Version : Cloud?.Version ?? Catalog?.Entry.Version ?? "";

    public string? Description => Catalog?.Entry.Description ?? Cloud?.Description;
    public string? LongDescription => Catalog?.Entry.LongDescription ?? Cloud?.LongDescription;
    public string? License => Catalog?.Entry.License ?? Cloud?.License;
    public string? Publisher => Catalog?.Entry.Publisher ?? Cloud?.Publisher;

    /// <summary>Published by ContextIndex: a cloud store entry, or a catalog signed with a first-party key.</summary>
    public bool FirstParty => Cloud is not null || Catalog?.FirstParty == true;

    /// <summary>The catalog's declared category, else the cloud's, else the catalog's capability fallback, else Appearance for cloud UI plugins, else Other.</summary>
    public string Category => PluginStoreCategories.Normalize(Catalog?.Entry.Category) ?? Cloud?.StoreCategory ?? Catalog?.Entry.StoreCategory
                              ?? (Cloud?.Category == "ui" ? PluginStoreCategories.Appearance : PluginStoreCategories.Other);

    /// <summary><see cref="PluginStorePrices"/>.</summary>
    public string Price =>
        Cloud is { ForSale: true } || Catalog?.Entry.Pricing?.Model == PluginPricingModels.Paid || (Catalog is { Entry: { Premium: true, Pricing: null } } && Cloud is null)
            ? PluginStorePrices.Paid
            : Catalog?.Entry.Pricing?.Model == PluginPricingModels.Free || Cloud is { FreeLicenseAvailable: true } or { PersonalAvailable: true } ? PluginStorePrices.Free
            : PluginStorePrices.Unknown;

    /// <summary>The days of a trial that can be started, null without one.</summary>
    public int? TrialDays => Cloud is { TrialAvailable: true } trial ? trial.TrialDays : null;

    /// <summary>A free Personal licence (non-commercial use) can be requested.</summary>
    public bool PersonalFree => Cloud?.PersonalAvailable == true;

    /// <summary>
    /// The plugin has a free basic level (the free licence carries its features) and an advanced level (licensing settings per plugin,
    /// catalog <c>licensingModel.levels</c>).
    /// </summary>
    public bool HasFreeLevel => Cloud is { FreeLicenseAvailable: true, LicensingModel.HasLevels: true };

    public PluginInfo? InstalledPlugin { get; init; }

    public string? InstalledVersion => this.InstalledPlugin?.Version ?? Catalog?.InstalledVersion ?? Cloud?.InstalledVersion;
    public PluginLifecycle Lifecycle => this.InstalledPlugin?.Lifecycle ?? (this.UpdateAvailable
        ? new("update-available", "update", [], this.Version)
        : this.InstalledVersion is not null ? new("installed", null, [], null) : PluginLifecycle.NotInstalled);

    public DateTimeOffset? PublishedAt => this.Catalog is { Installable: true } ? this.Catalog.Entry.PublishedAt ?? (this.Cloud?.Version == this.Version ? this.Cloud.PublishedAt : null) : this.Cloud?.PublishedAt ?? this.Catalog?.Entry.PublishedAt;

    public bool Installed => InstalledVersion is not null;

    /// <summary>Installed in an older version than the one on offer.</summary>
    public bool UpdateAvailable => InstalledVersion is { } installed && SemanticVersion.TryParse(installed, out var have) && SemanticVersion.TryParse(Version, out var offered)
                                   && offered > have;

    /// <summary>The verdict of the version on offer (version lockstep, plugin API, platform); null when nothing is known against it.</summary>
    public PluginCompatibilityInfo? Compatibility => Catalog is { Installable: true } ? Catalog.Compatibility : Cloud?.Compatibility ?? Catalog?.Compatibility;

    /// <summary>Usable with this ContextIndex on this computer (as far as the declarations tell).</summary>
    public bool Compatible => Compatibility?.Compatible ?? Catalog?.Platform.Compatible ?? true;

    /// <summary>Why not (English, from the server), null when compatible.</summary>
    public string? IncompatibleReason =>
        Compatible ? null
        : Compatibility is { Compatible: false, Code: not PluginCompatibilityCodes.Platform } verdict ? verdict.Message
        : Catalog?.Platform is { Compatible: false } platform ? string.Join(" ", platform.Reasons)
        : Compatibility?.Message;

    /// <summary>The requirements were declared (the "compatible" badge then means something; otherwise "not declared").</summary>
    public bool RequirementsDeclared => Catalog?.Platform.Declared == true || Cloud?.Compatibility is not null;

    /// <summary>The images come from the cloud store entry (the catalog entry has none): they are loaded from the cloud's host only.</summary>
    public bool ImagesFromCloud => Catalog?.Entry is not { Logo: not null } and not { Screenshots.Count: > 0 } && Cloud is { } cloud && (cloud.Logo is not null || cloud.Screenshots.Count > 0);
    public PluginCatalogImage? Logo => ImagesFromCloud ? Cloud!.Logo : Catalog?.Entry.Logo;
    public IReadOnlyList<PluginCatalogImage> Screenshots => ImagesFromCloud ? Cloud!.Screenshots : Catalog?.Entry.Screenshots ?? [];

    /// <summary>
    /// The screenshots of <paramref name="theme"/> (light or dark) with their index: those tagged with it and the untagged ones; when none
    /// matches (only the other theme's variants exist), every screenshot.
    /// </summary>
    public IReadOnlyList<(int Index, PluginCatalogImage Image)> ScreenshotsFor(string? theme)
    {
        var all = Screenshots.Select((image, index) => (index, image)).ToList();
        var matching = all.Where(s => s.image.Theme is null || s.image.Theme == theme).ToList();
        return matching.Count > 0 ? matching : all;
    }
    public IReadOnlyList<string> Capabilities => Catalog?.Entry.Capabilities ?? [];

    /// <summary>The texts the search matches: name, id, descriptions, publisher, capabilities.</summary>
    public bool Matches(string text) =>
        Contains(Name, text) || Contains(Id, text) || Contains(Description, text) || Contains(LongDescription, text) || Contains(Publisher, text)
        || Capabilities.Any(c => Contains(c, text));

    private static bool Contains(string? value, string text) => value?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true;
}

/// <summary>The filters of the browse view.</summary>
/// <param name="Text">The search text (name, id, description, publisher, capability).</param>
/// <param name="Category">One of <see cref="PluginStoreCategories.All"/>, null: every category.</param>
/// <param name="Price">"free", "paid", or null: both.</param>
/// <param name="CompatibleOnly">Only plugins compatible with this computer.</param>
/// <param name="FavoritesOnly">Only the caller's favourites (★).</param>
public sealed record PluginStoreQuery(string? Text = null, string? Category = null, string? Price = null, bool CompatibleOnly = false, bool FavoritesOnly = false)
{
    public bool IsEmpty => string.IsNullOrWhiteSpace(Text) && Category is null && Price is null && !CompatibleOnly && !FavoritesOnly;

    public IReadOnlyList<PluginStoreListing> Apply(IEnumerable<PluginStoreListing> listings, IReadOnlySet<string>? favorites = null) =>
        listings.Where(l => !FavoritesOnly || favorites?.Contains(l.Id) == true)
            .Where(l => string.IsNullOrWhiteSpace(Text) || l.Matches(Text.Trim()))
            .Where(l => Category is null || l.Category == Category)
            .Where(l => Price switch
            {
                PluginStorePrices.Free => l.Price == PluginStorePrices.Free,
                PluginStorePrices.Paid => l.Price == PluginStorePrices.Paid,
                _ => true,
            })
            .Where(l => !CompatibleOnly || l.Compatible)
            .ToList();
}

/// <summary>Builds the browse view's listings from both sources.</summary>
public static class PluginStoreListings
{
    /// <summary>The cards per page (a 3-column grid: three rows); "Show more" adds as many again.</summary>
    public const int PageSize = 9;

    /// <summary>
    /// One listing per plugin id (case-insensitive): a first-party catalog can list a plugin for several ContextIndex versions; the entry that
    /// can be installed here wins, then a compatible one, then the newest. Sorted by name (current culture).
    /// </summary>
    public static IReadOnlyList<PluginStoreListing> Merge(IEnumerable<PluginCatalogItem>? catalog, IEnumerable<CloudStoreItem>? cloud)
    {
        var fromCatalog = (catalog ?? []).GroupBy(i => i.Entry.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(i => i.Installable).ThenByDescending(i => i.Compatibility?.Compatible ?? i.Platform.Compatible)
                .ThenByDescending(i => SemanticVersion.TryParse(i.Entry.Version, out var v) ? v : null).First(), StringComparer.OrdinalIgnoreCase);
        var fromCloud = (cloud ?? []).GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        return fromCatalog.Keys.Union(fromCloud.Keys, StringComparer.OrdinalIgnoreCase)
            .Select(id => new PluginStoreListing(fromCloud.GetValueOrDefault(id)?.Id ?? fromCatalog[id].Entry.Id, fromCloud.GetValueOrDefault(id)?.IsTest == true ? null : fromCatalog.GetValueOrDefault(id), fromCloud.GetValueOrDefault(id)))
            .OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.Id, StringComparer.Ordinal)
            .ToList();
    }
}

/// <summary>A store action of the ContextIndex Cloud that the cloud section runs (it owns the dialogs): buy, trial, free-license, download, downloads, link.</summary>
public sealed record PluginStoreCloudRequest(CloudStoreItem Item, string Action);

/// <summary>What the cloud section knows that the browse view shows: the store of this version, the link and a running purchase.</summary>
/// <param name="Offline">The server could not reach the cloud at the last attempt (after the last successful contact).</param>
/// <param name="OfflineReason">What failed (the cloud's last error), for administrators.</param>
/// <param name="ManagedPayments">The cloud sells through Stripe Managed Payments: Link (Stripe) is the seller of record, its receipts and tax invoices
/// come from Link and the tax depends on the buyer's country.</param>
/// <param name="CanLink">A link to an account can be started now (not linked, none waiting, linking offered): the store's link hint offers it.</param>
/// <param name="LinkPending">A link to an account waits for its approval: the store's link hint points to the code.</param>
public sealed record PluginStoreCloudState(CloudStore? Store, bool Linked, bool PurchasePending, bool Offline = false, string? OfflineReason = null,
    bool ManagedPayments = false, bool CanLink = false, bool LinkPending = false);

/// <summary>
/// The cloud prices as the store shows them: the amounts in CHF and USD (smallest unit → two decimals, CHF first), per interval (in the page's
/// language), with "+ tax" when the cloud says the amounts exclude tax (<c>taxExclusive</c>): "CHF 10.00 · USD 11.00 per month + tax". Billing
/// periods of several intervals (owner decision 2026-11-29: Stripe <c>interval_count</c>) read "CHF 25.00 every 3 months + tax", with the plural
/// forms of the page's language (<c>CloudIntervalEvery_day|week|month|year</c>, ICU plural arguments). One localized format string each
/// (<c>CloudPricePer</c>, <c>CloudPricePerPlusTax</c>, <c>CloudPriceRecurring</c>, <c>CloudPriceRecurringPlusTax</c>, <c>CloudPricePlusTax</c>),
/// never concatenated.
/// </summary>
public static class CloudPriceText
{
    /// <summary>U+2068 FIRST STRONG ISOLATE and U+2069 POP DIRECTIONAL ISOLATE.</summary>
    internal const char FirstStrongIsolate = (char)0x2068, PopDirectionalIsolate = (char)0x2069;

    /// <summary>The amounts alone: "CHF 10.00 · USD 11.00" (<paramref name="quantity"/> seats).</summary>
    public static string Amounts(IReadOnlyDictionary<string, long> amounts, int quantity = 1) =>
        string.Join(" · ", amounts.OrderBy(a => a.Key == "chf" ? 0 : a.Key == "usd" ? 1 : 2).ThenBy(a => a.Key, StringComparer.Ordinal)
            .Select(a => $"{a.Key.ToUpperInvariant()} {((decimal)a.Value * quantity / 100m).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}"));

    /// <summary>
    /// The amounts with the interval and "+ tax" when <paramref name="taxExclusive"/>. In a right-to-left language the amounts are a first-strong
    /// isolate (U+2068 … U+2069), so "CHF 10.00 · USD 11.00" keeps its order inside the Arabic sentence.
    /// </summary>
    public static string Format(IStringLocalizer<SharedResource> L, IReadOnlyDictionary<string, long> amounts, string? interval, bool taxExclusive, int quantity = 1,
        int intervalCount = 1)
    {
        var text = Amounts(amounts, quantity);
        if (System.Globalization.CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft) text = FirstStrongIsolate + text + PopDirectionalIsolate;
        if (interval is { Length: > 0 })
        {
            var count = CloudBillingPeriod.Count(intervalCount);
            if (count > 1 && Every(L, interval, count) is { } every) return L[taxExclusive ? "CloudPriceRecurringPlusTax" : "CloudPriceRecurring", text, every].Value;
            var per = count > 1 ? $"{count} × {Interval(L, interval)}" : Interval(L, interval);
            return L[taxExclusive ? "CloudPricePerPlusTax" : "CloudPricePer", text, per].Value;
        }
        return taxExclusive ? L["CloudPricePlusTax", text].Value : text;
    }

    /// <summary>
    /// "every month" (<c>CloudIntervalEverySingle_&lt;interval&gt;</c>) or "every 3 months" in the page's language with its plural form
    /// (<c>CloudIntervalEvery_&lt;interval&gt;</c>; Arabic "كل شهرين", "كل 3 أشهر", "كل 11 شهرًا"); null for an interval Stripe does not have.
    /// </summary>
    public static string? Every(IStringLocalizer<SharedResource> L, string? interval, int count) => Localized(L, "CloudIntervalEvery", interval, count);

    /// <summary>
    /// The billing period as an option of the purchase dialog: "Monthly" (<c>CloudBillingPeriodSingle_&lt;interval&gt;</c>), "Every 3 months",
    /// "Every 6 months" (<c>CloudBillingPeriod_&lt;interval&gt;</c>, plural forms), "Yearly"; another interval as the cloud sends it.
    /// </summary>
    public static string Period(IStringLocalizer<SharedResource> L, string? interval, int count) =>
        CloudBillingPeriod.Interval(interval) is not { } i ? "–" : Localized(L, "CloudBillingPeriod", i, count) ?? $"{CloudBillingPeriod.Count(count)} × {i}";

    /// <summary>The text <c>&lt;prefix&gt;Single_&lt;interval&gt;</c> for one interval, else the plural message <c>&lt;prefix&gt;_&lt;interval&gt;</c> with the count.</summary>
    private static string? Localized(IStringLocalizer<SharedResource> L, string prefix, string? interval, int count)
    {
        if (CloudBillingPeriod.Interval(interval) is not { } i) return null;
        var n = CloudBillingPeriod.Count(count);
        var text = n == 1 ? L[prefix + "Single_" + i] : L[prefix + "_" + i, n];
        return text.ResourceNotFound ? null : text.Value;
    }

    /// <summary>
    /// The renewal line of a subscription: "Renews every 3 months; next renewal on 26 Feb 2027" (<c>CloudSubscriptionRenews</c>) or "Does not renew:
    /// ends on …" (<c>CloudSubscriptionEnds</c>); null when the cloud did not report the billing period (an older cloud).
    /// </summary>
    public static string? Renewal(IStringLocalizer<SharedResource> L, CloudSubscriptionInfo subscription, Func<DateTimeOffset, string> date)
    {
        if (subscription.Interval is null || subscription.Renews is null) return null;
        if (subscription.Renews == false)
            return subscription.ExpiresAt is { } ends ? L["CloudSubscriptionEnds", date(ends)].Value : null;
        var every = Every(L, subscription.Interval, subscription.IntervalCount) ?? Period(L, subscription.Interval, subscription.IntervalCount);
        var next = subscription.RenewsAt ?? subscription.ExpiresAt;
        return next is null ? null : L["CloudSubscriptionRenews", every, date(next.Value)].Value;
    }

    /// <summary>The billing interval in the page's language (<c>CloudInterval_day|week|month|year</c>, Stripe's intervals); another one as the cloud sends it.</summary>
    public static string Interval(IStringLocalizer<SharedResource> L, string interval) =>
        L["CloudInterval_" + interval] is { ResourceNotFound: false } known ? known.Value : interval;

    /// <summary>An edition's price (<paramref name="quantity"/> seats).</summary>
    public static string Format(IStringLocalizer<SharedResource> L, CloudStorePrice price, int quantity = 1) =>
        Format(L, price.Amounts, price.Interval, price.TaxExclusive, quantity, price.IntervalCount);

    /// <summary>
    /// The short note next to a cloud purchase (the buy dialog, the store's detail view, the download-credit packs): with Stripe Managed Payments
    /// Link (Stripe) is the seller, so the receipts and tax invoices come from Link and the tax depends on the buyer's country; without it, prices
    /// that exclude tax say that the tax is added at checkout; null for prices that include tax (an older cloud).
    /// </summary>
    public static string? Note(IStringLocalizer<SharedResource> L, bool managedPayments, bool taxExclusive) =>
        managedPayments ? L["CloudManagedPaymentsNote"].Value : taxExclusive ? L["CloudTaxAddedNote"].Value : null;

    /// <summary>A pack of download credit (no interval).</summary>
    public static string Format(IStringLocalizer<SharedResource> L, CloudTopUp pack) => Format(L, pack.Amounts, null, pack.TaxExclusive);
}

/// <summary>The ContextIndex Cloud store actions of the detail view (usage keys plugin-store.action.&lt;action&gt;).</summary>
public static class PluginStoreCloudActions
{
    public const string Buy = "buy";
    public const string Trial = "trial";
    public const string FreeLicense = "free-license";
    public const string Download = "download";
    public const string Downloads = "downloads";
    /// <summary>
    /// Link this server to an account (the store's link hint): the cloud section's device-flow link. Not a usage key of its own: the link is
    /// counted by the service (commerce.link.*).
    /// </summary>
    public const string Link = "link";
}
