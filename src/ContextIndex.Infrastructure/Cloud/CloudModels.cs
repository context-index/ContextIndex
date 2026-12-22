// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Plugins;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>The ContextIndex Cloud is switched off (release switch) or not usable for the request: HTTP 409.</summary>
public sealed class CloudUnavailableException(string message) : InvalidOperationException(message);

/// <summary>The cloud connection as the administration page, the API and the CLI show it (never the instance token).</summary>
/// <param name="Enabled">The release switch <c>ContextIndex:Commerce:Enabled</c>; false: nothing else is filled and no request is made.</param>
/// <param name="Status">The cloud's remote switch and modes from the last status check.</param>
/// <param name="LinkingAvailable">Linking (device flow) is offered: the build switch is on and the cloud runs in accounts mode.</param>
/// <param name="FreeLicensesAvailable">Free Personal licences can be requested (no account needed).</param>
/// <param name="TrialsAvailable">The cloud's remote switch opened trials.</param>
/// <param name="SalesAvailable">The cloud's remote switch opened sales (in-app purchases).</param>
/// <param name="CatalogKeysConfigured">A cloud licence key is configured, so the signed catalog can be verified.</param>
/// <param name="TokenUnreadable">A link is stored but its token cannot be decrypted any more (link again).</param>
/// <param name="PendingPurchase">A purchase waiting for the payment in Stripe Checkout.</param>
/// <param name="CompletedPurchase">The last completed purchase with its licence key, shown until it is dismissed.</param>
/// <param name="SuggestedEmail">The e-mail Checkout is prefilled with (the licence e-mail or the acting administrator's); the administrator confirms it.</param>
/// <param name="PurchaseNeedsLink">The cloud runs in accounts mode: paid plugins need a linked account before the purchase.</param>
/// <param name="CatalogAutoCheck">The signed catalog is checked automatically (when the store opens and daily); false: only on request.</param>
public sealed record CloudOverview(
    bool Enabled,
    string? CloudHost,
    string HostVersion,
    CloudStatus? Status,
    DateTimeOffset? StatusAt,
    bool Linked,
    string? AccountEmail,
    string? InstanceName,
    DateTimeOffset? LinkedAt,
    string? LinkedBy,
    IReadOnlyList<string> Scopes,
    string? LicenseEmail,
    CloudPendingLink? PendingLink,
    DateTimeOffset? LastContactAt,
    DateTimeOffset? LastFailureAt,
    string? LastError,
    DateTimeOffset? LastLicenseSyncAt,
    string? LastLicenseSyncResult,
    bool LinkingAvailable,
    bool FreeLicensesAvailable,
    bool TrialsAvailable,
    bool SalesAvailable,
    bool CatalogKeysConfigured,
    bool TokenUnreadable,
    IReadOnlyList<CloudFreeLicenseInfo> FreeLicenses,
    CloudPendingPurchase? PendingPurchase = null,
    CloudCompletedPurchase? CompletedPurchase = null,
    string? SuggestedEmail = null,
    bool PurchaseNeedsLink = false,
    bool CatalogAutoCheck = true)
{
    /// <summary>The overview while the release switch is off.</summary>
    public static CloudOverview Disabled(string hostVersion) =>
        new(false, null, hostVersion, null, null, false, null, null, null, null, [], null, null, null, null, null, null, null, false, false, false, false, false, false, []);
}

/// <summary>A purchase waiting for the payment: open <see cref="CheckoutUrl"/> in the browser; the server polls until it is paid.</summary>
/// <param name="DeviceAlreadyLicensed">This installation already holds a seat of the plugin: the new seat is for another device.</param>
public sealed record CloudPendingPurchase(string PluginId, string? PluginName, string Edition, int Seats, int? UserSeats, string? Currency, string? Email, string CheckoutUrl,
    DateTimeOffset StartedAt, string StartedBy, DateTimeOffset ExpiresAt, int Interval, bool DeviceAlreadyLicensed);

/// <summary>A completed purchase. <see cref="LicenceKey"/> is shown until the administrator dismisses it: keep it (it is also on the receipts).</summary>
public sealed record CloudCompletedPurchase(string PluginId, string? PluginName, string Edition, int Seats, DateTimeOffset CompletedAt, string? LicenceKey, string? Licenses);

/// <summary>Body of an in-app purchase.</summary>
/// <param name="Edition"><c>Business</c> (the default), <c>Professional</c> (one person working commercially, one seat) or <c>Personal</c> (one person,
/// non-commercial use, one seat; only when the plugin's Personal edition has a price).</param>
/// <param name="Seats">Device seats (Business; Professional always 1).</param>
/// <param name="UserSeats">Named user seats; required for plugins licensed per device and per user.</param>
/// <param name="Currency"><c>chf</c> or <c>usd</c>; null: Checkout picks it from the buyer's location.</param>
/// <param name="Email">The e-mail of the licence (Checkout is prefilled with it).</param>
/// <param name="EmailConfirmed">The administrator confirmed that <see cref="Email"/> is the e-mail of the licence (required).</param>
/// <param name="Interval">The billing period's interval (<c>month</c> or <c>year</c>) when the edition is sold for several periods; null: the
/// shortest period (monthly).</param>
/// <param name="IntervalCount">Intervals per billing period: 1 (monthly, yearly), 3 (every 3 months) or 6 (every 6 months); null: 1 with
/// <see cref="Interval"/>, else the shortest period.</param>
/// <param name="NonCommercial">The administrator confirmed the non-commercial use (required for the <c>Personal</c> edition).</param>
public sealed record CloudPurchaseRequest(string? Edition = null, int Seats = 1, int? UserSeats = null, string? Currency = null, string? Email = null, bool EmailConfirmed = false,
    string? Interval = null, int? IntervalCount = null, bool NonCommercial = false);

/// <summary>Body of the licence-key recovery: links this installation again with the licence key and the e-mail used at checkout.</summary>
public sealed record CloudRecoverRequest(string? LicenceKey, string? Email);

/// <summary>The result of polling a purchase or of the licence-key recovery.</summary>
/// <param name="Completed">The payment arrived: the installation is linked, the licences are installed.</param>
/// <param name="LicenceKey">The licence key (once; also shown in the overview until dismissed).</param>
public sealed record CloudPurchaseResult(bool Completed, CloudPendingPurchase? Pending, string? LicenceKey, CloudLicenseSync? Licenses, CloudOverview Overview);

/// <summary>A device-flow link waiting for the approval in the browser.</summary>
public sealed record CloudPendingLink(string UserCode, string VerificationUri, string? VerificationUriComplete, DateTimeOffset ExpiresAt, int Interval,
    DateTimeOffset StartedAt, string StartedBy);

/// <summary>A free Personal licence that renews automatically while online.</summary>
/// <param name="DaysLeft">Whole days until the licence expires (the plugin stops new work then; its data stays).</param>
/// <param name="ReconfirmSoon">The yearly non-commercial confirmation is due within 30 days (or due now).</param>
public sealed record CloudFreeLicenseInfo(string PluginId, string LicenseId, DateTimeOffset ExpiresAt, DateTimeOffset? RenewAfter, int DaysLeft,
    DateTimeOffset? ConfirmedAt, string? TermsVersion, DateTimeOffset? ReconfirmAfter, bool ReconfirmSoon, DateTimeOffset? LastRenewalAt, DateTimeOffset? LastAttemptAt,
    string? LastError, bool ConfirmationRequired, bool BecamePaid, string? StoreUrl, string? PromotionCode)
{
    /// <summary><see cref="CloudFreeLicenseKinds"/>: <c>personal</c> (non-commercial, yearly confirmation) or <c>free</c> (free-plugin licence, commercial use included).</summary>
    public string Kind { get; init; } = CloudFreeLicenseKinds.Personal;
}

/// <summary>What the licence panel of a free plugin shows about its free licence (read without asking for a licence).</summary>
/// <param name="Enabled">The release switch of the ContextIndex Cloud is on; off (offline installations): no free licence is requested or renewed.</param>
/// <param name="Offered">Whether the catalog of this version offers a free licence for the plugin (the free-plugin licence, else the Personal one); null while no catalog was loaded.</param>
/// <param name="License">The free licence this installation renews automatically, null when none was obtained.</param>
public sealed record CloudFreeLicenseStatus(bool Enabled, bool? Offered, CloudFreeLicenseInfo? License)
{
    public static readonly CloudFreeLicenseStatus Off = new(false, null, null);

    /// <summary>The last failed automatic request of the first free-plugin licence (retried automatically); null when none failed.</summary>
    public CloudFreePluginAttempt? Attempt { get; init; }
}

/// <summary>A plugin of the cloud store for this ContextIndex version, with what is installed and licensed here.</summary>
/// <param name="Retired">No longer sold; subscriptions end with the paid period, downloads stay available until then.</param>
/// <param name="PersonalAvailable">A free Personal licence (non-commercial) can be requested; never for a plugin that gets the free-plugin licence
/// (<see cref="FreeLicenseAvailable"/>).</param>
/// <param name="TrialAvailable">A trial can be started (<see cref="TrialDays"/> days).</param>
/// <param name="ForSale">The plugin is for sale (the editions in <see cref="Prices"/>, bought in the app with Stripe Checkout).</param>
/// <param name="LicenseState">The installed licence's lifecycle state (<c>valid</c>, <c>expiring-soon</c>, <c>grace</c>, ...), null without a licence.</param>
public sealed record CloudStoreItem(
    string Id,
    string Name,
    string Version,
    string? Description,
    string? Publisher,
    string? Url,
    string? StoreUrl,
    string Category,
    string Audience,
    string Licensing,
    bool Retired,
    bool PersonalAvailable,
    int? PersonalLicenseDays,
    bool TrialAvailable,
    int? TrialDays,
    bool ForSale,
    IReadOnlyList<CloudStorePrice> Prices,
    long? PackageSizeBytes,
    string? InstalledVersion,
    string? LicenseState,
    string? LicenseEdition,
    DateTimeOffset? LicenseExpiresAt,
    bool LicenseNonCommercial,
    CloudFreeLicenseInfo? FreeLicense)
{
    public bool IsTest { get; init; }

    /// <summary>
    /// A free plugin that gets the free-plugin licence (catalog <c>freeLicense</c>): ContextIndex requests it when the plugin is installed and
    /// renews it while online, so the store offers its install only, never the Personal licence.
    /// </summary>
    public bool FreeLicenseAvailable { get; init; }

    public string Builds { get; init; } = "official";
    /// <summary>
    /// Whether the plugin can be used with this ContextIndex and why not ("This plugin is not compatible: your ContextIndex version is X, the plugin
    /// requires version Y ..."). Incompatible plugins are listed with this reason; their download, trial and free licence stay blocked.
    /// </summary>
    public PluginCompatibilityInfo? Compatibility { get; init; }

    public DateTimeOffset? PublishedAt { get; init; }

    /// <summary>The package for this exact version can be downloaded and installed from the store (compatible, published, installation linked).</summary>
    public bool Downloadable { get; init; }

    /// <summary>
    /// The package for this exact version would be downloadable (compatible, published, not retired), but this installation is not linked to a
    /// ContextIndex Cloud account: downloads need the link, so the store says so and offers the link.
    /// </summary>
    public bool DownloadNeedsLink { get; init; }

    /// <summary>
    /// The plugin can be bought in the store (for sale and compatible). A paid plugin that is not compatible keeps <see cref="ForSale"/> but is not
    /// purchasable: the reason (<see cref="Compatibility"/>) is shown before any purchase or trial.
    /// </summary>
    public bool Purchasable { get; init; }

    /// <summary>The store category of the browse view (a known <c>PluginStoreCategories</c> value), null when the cloud names none.</summary>
    public string? StoreCategory { get; init; }
    public string? LongDescription { get; init; }
    public string? License { get; init; }
    /// <summary>The logo (the first Stripe product image, mirrored on the cloud's origin), null without one.</summary>
    public Extensions.PluginCatalogImage? Logo { get; init; }
    /// <summary>The screenshots (the other Stripe product images; with the logo at most 8).</summary>
    public IReadOnlyList<Extensions.PluginCatalogImage> Screenshots { get; init; } = [];
    /// <summary>The host the images may be loaded from: the cloud's own host.</summary>
    public string? ImageHost { get; init; }

    /// <summary>The plugin's licensing settings from the signed catalog (2026-12-11); null from an older cloud.</summary>
    public CloudStoreLicensing? LicensingModel { get; init; }

    /// <summary>
    /// The level of the installed licence of a plugin with a free basic and an advanced level (<see cref="CloudLicenseLevels"/>): <c>basic</c> or
    /// <c>advanced</c>; null for a plugin with one level or without a licence.
    /// </summary>
    public string? LicenseLevel { get; init; }
}

/// <summary>The licensing settings of a store plugin (catalog <c>licensingModel</c>).</summary>
/// <param name="Scenario">A to G (<see cref="CloudLicensingScenarios"/>).</param>
/// <param name="Personal"><c>none</c>, <c>free</c> or <c>paid</c>.</param>
/// <param name="SeatModel"><c>device</c> or <c>user</c>.</param>
/// <param name="FreeLicenseDays">Validity in days of the plugin's free licences before the automatic renewal.</param>
/// <param name="LicensingChangesAt">The announced date the plugin's licensing settings change (catalog field <c>licensingChangesAt</c>); null: none.</param>
/// <param name="BasicFeatures">The features of the free basic level; null: the plugin has one level.</param>
/// <param name="AdvancedFeatures">The features only the advanced level has; null: one level.</param>
public sealed record CloudStoreLicensing(string Scenario, string Personal, string SeatModel, int? FreeLicenseDays, DateTimeOffset? LicensingChangesAt,
    IReadOnlyList<string>? BasicFeatures, IReadOnlyList<string>? AdvancedFeatures)
{
    /// <summary>The plugin has a free basic level and an advanced level.</summary>
    public bool HasLevels => BasicFeatures is not null && AdvancedFeatures is { Count: > 0 };
}

/// <summary>The licence levels of a plugin with a free basic level and an advanced level (separated by the licence's features).</summary>
public static class CloudLicenseLevels
{
    public const string Basic = "basic";
    public const string Advanced = "advanced";

    /// <summary>
    /// The level a licence with <paramref name="features"/> grants: <see cref="Advanced"/> when it holds every advanced feature, else
    /// <see cref="Basic"/>; null when the plugin has one level.
    /// </summary>
    public static string? Of(IReadOnlyCollection<string>? features, CloudStoreLicensing? licensing) =>
        licensing is not { HasLevels: true } ? null
        : licensing.AdvancedFeatures!.All(f => features?.Contains(f, StringComparer.Ordinal) == true) ? Advanced : Basic;
}

/// <summary>A download and install from the cloud store (the package of exactly this ContextIndex version).</summary>
/// <param name="AcceptFreeTerms">The administrator confirmed the free-plugin terms (required for free plugins with free-plugin terms, unless the
/// current terms were accepted for this plugin before).</param>
/// <param name="TermsVersion">The version of the free-plugin terms that were shown.</param>
/// <param name="LicenseTermsVersion">The version of the ContextIndex Cloud's licence terms the free-plugin terms linked (recorded with the acceptance).</param>
public sealed record CloudPackageInstallRequest(bool AcceptFreeTerms = false, string? TermsVersion = null, string? LicenseTermsVersion = null);

/// <summary>One edition's price: amounts in the smallest currency unit (CHF and USD).</summary>
/// <param name="PlanId">The cloud's plan of this price (sent with the purchase).</param>
/// <param name="TaxExclusive">The amounts exclude tax: the tax of the buyer's country is added at checkout (shown as "CHF 10.00 per month + tax").</param>
/// <param name="IntervalCount">Intervals per billing period (Stripe <c>interval_count</c>): the price renews every <see cref="IntervalCount"/> ×
/// <see cref="Interval"/>, so month × 3 is "CHF 25.00 every 3 months"; 1 for monthly and yearly prices and from an older cloud.</param>
/// <param name="TrialDays">Trial days of this edition; null: no trial (or an older cloud).</param>
public sealed record CloudStorePrice(string Edition, string? Name, string? Interval, string SeatType, int Seats, int MaxQuantity,
    IReadOnlyDictionary<string, long> Amounts, IReadOnlyDictionary<string, long>? SaleAmounts, DateTimeOffset? SaleEndsAt, string? PlanId = null, bool TaxExclusive = false,
    int IntervalCount = 1, int? TrialDays = null);

/// <summary>The cloud store: the verified catalog of this ContextIndex version and its plugins.</summary>
public sealed record CloudStore(string HostVersion, string? CatalogVersion, DateTimeOffset? FetchedAt, string? Fingerprint, string? Error, CloudCommerce? Commerce,
    IReadOnlyList<CloudStoreItem> Plugins);

/// <summary>The current licence terms (linked from the non-commercial confirmation).</summary>
public sealed record CloudTerms(string Version, string? Title, string? Url, string? Sha256);

/// <summary>Body of a free Personal licence request.</summary>
/// <param name="NonCommercial">The administrator confirmed "I use the plugin for non-commercial purposes only" (required).</param>
/// <param name="TermsVersion">The version of the licence terms that were shown (<see cref="CloudTerms.Version"/>).</param>
/// <param name="Email">Optional: an e-mail the licence belongs to (otherwise the installation; never needed for the free licence).</param>
/// <param name="Use">The free-licence statement (<see cref="CloudFreeLicenseUses"/>), required unless one is stored for the current licence terms.</param>
public sealed record CloudFreeLicenseRequest(bool NonCommercial, string? TermsVersion, string? Email = null, string? Use = null);

/// <summary>Body of a trial request; the e-mail is needed only when this installation is not linked to an account.</summary>
public sealed record CloudTrialRequest(string? Email = null);

/// <summary>The cloud settings of this installation.</summary>
/// <param name="LicenseEmail">The e-mail seats are activated for (an enabled account of this installation); null = the acting administrator's.</param>
/// <param name="CatalogAutoCheck">Check the signed catalog automatically (when the store opens and daily; default on); null keeps the current value.</param>
public sealed record CloudSettingsRequest(string? LicenseEmail, bool? CatalogAutoCheck = null);

/// <summary>A licence the cloud issued (free licence, trial) and how its seat was activated.</summary>
/// <param name="Activation">What happened to the seat: <c>activated</c>, or the reason it was not.</param>
public sealed record CloudLicenseResult(string PluginId, string LicenseId, string SubscriptionId, string? Edition, DateTimeOffset? ExpiresAt, DateTimeOffset? RenewAfter,
    bool Renewed, string Activation, PluginLicenseInfo License);

/// <summary>One licence of a licence check.</summary>
/// <param name="Outcome"><c>installed</c>, <c>renewed</c>, <c>unchanged</c>, <c>skipped</c> or <c>failed</c>.</param>
public sealed record CloudLicenseSyncItem(string LicenseId, string SubscriptionId, IReadOnlyList<string> PluginIds, string? Edition, DateTimeOffset? ExpiresAt, string Outcome,
    string? Message);

/// <summary>The result of fetching the licences of the linked account.</summary>
public sealed record CloudLicenseSync(DateTimeOffset At, int Received, int Installed, int Renewed, int Unchanged, int Skipped, int Failed, IReadOnlyList<CloudLicenseSyncItem> Items);

/// <summary>The seats of the installed cloud licence of a plugin (the seat chooser on activation).</summary>
/// <param name="TransfersNote">"Each device can be moved twice a year for free."</param>
public sealed record CloudSeatChoice(string PluginId, string SubscriptionId, IReadOnlyList<CloudSeat> Seats, int? UserSeats, string TransfersNote);

/// <summary>What one maintenance pass of the background service did.</summary>
/// <param name="NewPlugins">New plugins of the store announced with the notification <c>plugin.new</c> by this pass.</param>
/// <param name="LicensingChanges">Notices of announced licensing changes of free plugins raised by this pass (<c>plugin.licensing_change</c>).</param>
public sealed record CloudMaintenance(int FreeRenewed, int FreeFailed, bool LicensesSynced, bool StatusRefreshed, int NewPlugins = 0, int LicensingChanges = 0);

/// <summary>A paid subscription of this server (a ContextIndex Cloud licence that is not Personal or a trial).</summary>
/// <param name="GraceEndsAt">The licence keeps working until then while the renewal is fetched (expiry + grace days).</param>
/// <param name="TransfersRemaining">Free device moves of this device's seat left in the current period, as the cloud last reported (null: not reported yet).</param>
/// <param name="RefundWindowEndsAt">The end of the voluntary refund window (3 days after the first payment), when this server knows the first licence.</param>
/// <param name="RefundAvailable">A refund can be requested (linked, none requested yet).</param>
/// <param name="Interval">The billing period's interval (<c>month</c> | <c>year</c>) as the cloud last reported it with the licences; null: not reported.</param>
/// <param name="IntervalCount">Intervals per billing period (1, 3, 6): renews every <see cref="IntervalCount"/> × <see cref="Interval"/>.</param>
/// <param name="Renews">The subscription renews at <see cref="RenewsAt"/> (the end of the period); false: it ends then; null: not reported.</param>
/// <param name="RenewsAt">The renewal date (the end of the current billing period) when <see cref="Renews"/>.</param>
public sealed record CloudSubscriptionInfo(string PluginId, string? PluginName, string SubscriptionId, string LicenseId, string? Edition, int Seats, int? UserSeats,
    DateTimeOffset? ExpiresAt, int GraceDays, DateTimeOffset? GraceEndsAt, bool InGrace, int? TransfersRemaining, DateTimeOffset? TransfersPeriodEndsAt,
    DateTimeOffset? RefundWindowEndsAt, bool RefundAvailable, CloudRefundInfo? Refund, string? Interval = null, int IntervalCount = 1, bool? Renews = null,
    DateTimeOffset? RenewsAt = null);

/// <summary>A refund request: <c>pending-review</c> (every refund is reviewed; the answer comes by e-mail) or <c>refunded</c>.</summary>
public sealed record CloudRefundInfo(string RefundId, string Status, bool WithinWindow, DateTimeOffset? WindowEndsAt, DateTimeOffset RequestedAt, string RequestedBy);

/// <summary>The paid subscriptions of this server with the refund window, the grace period and the free device moves.</summary>
public sealed record CloudSubscriptions(IReadOnlyList<CloudSubscriptionInfo> Subscriptions, int RefundWindowDays, int GraceDays, int FreeMovesPerYear, string TransfersNote);

/// <summary>Body of a refund request (the reason is optional and goes to the reviewer).</summary>
public sealed record CloudRefundRequest(string? Reason = null);
