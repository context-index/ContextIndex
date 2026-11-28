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
    /// <summary>Free now, may become paid later (the free-plugin terms are confirmed on install).</summary>
    public const string FreeMayBecomePaid = "free-may-become-paid";
    /// <summary>Paid (catalog <c>pricing.model</c> paid, a premium entry, or for sale in the ContextIndex Cloud store).</summary>
    public const string Paid = "paid";
    /// <summary>The catalog does not say.</summary>
    public const string Unknown = "unknown";
}

/// <summary>
/// One plugin of the store's browse view: the entry of the signed plugin catalog and/or the entry of the ContextIndex Cloud store (only while
/// commerce is on) with the same plugin id, merged into one card. The catalog supplies the install, the texts, the images, the permissions and
/// the category; the cloud supplies the editions, the trial, the free Personal licence and the purchase.
/// </summary>
public sealed record PluginStoreListing(string Id, PluginCatalogItem? Catalog, CloudStoreItem? Cloud)
{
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
            : Catalog?.Entry.Pricing is { Model: PluginPricingModels.Free, MayBecomePaid: true } ? PluginStorePrices.FreeMayBecomePaid
            : Catalog?.Entry.Pricing?.Model == PluginPricingModels.Free || Cloud is { PersonalAvailable: true } ? PluginStorePrices.Free
            : PluginStorePrices.Unknown;

    /// <summary>The days of a trial that can be started, null without one.</summary>
    public int? TrialDays => Cloud is { TrialAvailable: true } trial ? trial.TrialDays : null;

    /// <summary>A free Personal licence (non-commercial use) can be requested.</summary>
    public bool PersonalFree => Cloud?.PersonalAvailable == true;

    public string? InstalledVersion => Catalog?.InstalledVersion ?? Cloud?.InstalledVersion;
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
/// <param name="Price">"free" (free and free-may-become-paid), "paid", or null: both.</param>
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
                PluginStorePrices.Free => l.Price is PluginStorePrices.Free or PluginStorePrices.FreeMayBecomePaid,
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
            .Select(id => new PluginStoreListing(fromCloud.GetValueOrDefault(id)?.Id ?? fromCatalog[id].Entry.Id, fromCatalog.GetValueOrDefault(id), fromCloud.GetValueOrDefault(id)))
            .OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.Id, StringComparer.Ordinal)
            .ToList();
    }
}

/// <summary>A store action of the ContextIndex Cloud that the cloud section runs (it owns the dialogs): buy, trial, free-license, download, downloads.</summary>
public sealed record PluginStoreCloudRequest(CloudStoreItem Item, string Action);

/// <summary>What the cloud section knows that the browse view shows: the store of this version, the link and a running purchase.</summary>
/// <param name="Offline">The server could not reach the cloud at the last attempt (after the last successful contact).</param>
/// <param name="OfflineReason">What failed (the cloud's last error), for administrators.</param>
/// <param name="ManagedPayments">The cloud sells through Stripe Managed Payments: Link (Stripe) is the seller of record, its receipts and tax invoices
/// come from Link and the tax depends on the buyer's country.</param>
public sealed record PluginStoreCloudState(CloudStore? Store, bool Linked, bool PurchasePending, bool Offline = false, string? OfflineReason = null,
    bool ManagedPayments = false);

/// <summary>
/// The cloud prices as the store shows them: the amounts in CHF and USD (smallest unit → two decimals, CHF first), per interval (in the page's
/// language), with "+ tax" when the cloud says the amounts exclude tax (<c>taxExclusive</c>): "CHF 10.00 · USD 11.00 per month + tax". One
/// localized format string each (<c>CloudPricePer</c>, <c>CloudPricePerPlusTax</c>, <c>CloudPricePlusTax</c>), never concatenated.
/// </summary>
public static class CloudPriceText
{
    /// <summary>U+2068 FIRST STRONG ISOLATE and U+2069 POP DIRECTIONAL ISOLATE.</summary>
    internal const char FirstStrongIsolate = (char)0x2068, PopDirectionalIsolate = (char)0x2069;

    /// <summary>The amounts alone: "CHF 10.00 · USD 11.00" (<paramref name="quantity"/> seats).</summary>
    public static string Amounts(IReadOnlyDictionary<string, long> amounts, int quantity = 1) =>
        string.Join(" · ", amounts.OrderBy(a => a.Key == "chf" ? 0 : a.Key == "usd" ? 1 : 2).ThenBy(a => a.Key, StringComparer.Ordinal)
            .Select(a => $"{a.Key.ToUpperInvariant()} {(a.Value * quantity / 100m).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}"));

    /// <summary>
    /// The amounts with the interval and "+ tax" when <paramref name="taxExclusive"/>. In a right-to-left language the amounts are a first-strong
    /// isolate (U+2068 … U+2069), so "CHF 10.00 · USD 11.00" keeps its order inside the Arabic sentence.
    /// </summary>
    public static string Format(IStringLocalizer<SharedResource> L, IReadOnlyDictionary<string, long> amounts, string? interval, bool taxExclusive, int quantity = 1)
    {
        var text = Amounts(amounts, quantity);
        if (System.Globalization.CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft) text = FirstStrongIsolate + text + PopDirectionalIsolate;
        if (interval is { Length: > 0 }) return L[taxExclusive ? "CloudPricePerPlusTax" : "CloudPricePer", text, Interval(L, interval)].Value;
        return taxExclusive ? L["CloudPricePlusTax", text].Value : text;
    }

    /// <summary>The billing interval in the page's language (<c>CloudInterval_day|week|month|year</c>, Stripe's intervals); another one as the cloud sends it.</summary>
    public static string Interval(IStringLocalizer<SharedResource> L, string interval) =>
        L["CloudInterval_" + interval] is { ResourceNotFound: false } known ? known.Value : interval;

    /// <summary>An edition's price (<paramref name="quantity"/> seats).</summary>
    public static string Format(IStringLocalizer<SharedResource> L, CloudStorePrice price, int quantity = 1) =>
        Format(L, price.Amounts, price.Interval, price.TaxExclusive, quantity);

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
}
