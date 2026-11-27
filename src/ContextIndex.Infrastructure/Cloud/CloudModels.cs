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
/// <param name="SalesAvailable">The cloud's remote switch opened sales (the purchase UI follows in a later version).</param>
/// <param name="CatalogKeysConfigured">A cloud licence key is configured, so the signed catalog can be verified.</param>
/// <param name="TokenUnreadable">A link is stored but its token cannot be decrypted any more (link again).</param>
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
    IReadOnlyList<CloudFreeLicenseInfo> FreeLicenses)
{
    /// <summary>The overview while the release switch is off.</summary>
    public static CloudOverview Disabled(string hostVersion) =>
        new(false, null, hostVersion, null, null, false, null, null, null, null, [], null, null, null, null, null, null, null, false, false, false, false, false, false, []);
}

/// <summary>A device-flow link waiting for the approval in the browser.</summary>
public sealed record CloudPendingLink(string UserCode, string VerificationUri, string? VerificationUriComplete, DateTimeOffset ExpiresAt, int Interval,
    DateTimeOffset StartedAt, string StartedBy);

/// <summary>A free Personal licence that renews automatically while online.</summary>
/// <param name="DaysLeft">Whole days until the licence expires (the plugin stops new work then; its data stays).</param>
/// <param name="ReconfirmSoon">The yearly non-commercial confirmation is due within 30 days (or due now).</param>
public sealed record CloudFreeLicenseInfo(string PluginId, string LicenseId, DateTimeOffset ExpiresAt, DateTimeOffset? RenewAfter, int DaysLeft,
    DateTimeOffset? ConfirmedAt, string? TermsVersion, DateTimeOffset? ReconfirmAfter, bool ReconfirmSoon, DateTimeOffset? LastRenewalAt, DateTimeOffset? LastAttemptAt,
    string? LastError, bool ConfirmationRequired, bool BecamePaid, string? StoreUrl, string? PromotionCode);

/// <summary>A plugin of the cloud store for this ContextIndex version, with what is installed and licensed here.</summary>
/// <param name="Retired">No longer sold; subscriptions end with the paid period, downloads stay available until then.</param>
/// <param name="PersonalAvailable">A free Personal licence (non-commercial) can be requested.</param>
/// <param name="TrialAvailable">A trial can be started (<see cref="TrialDays"/> days).</param>
/// <param name="ForSale">The plugin is for sale (the editions in <see cref="Prices"/>; buying in the app follows in a later version).</param>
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
    CloudFreeLicenseInfo? FreeLicense);

/// <summary>One edition's price: amounts in the smallest currency unit (CHF and USD).</summary>
public sealed record CloudStorePrice(string Edition, string? Name, string? Interval, string SeatType, int Seats, int MaxQuantity,
    IReadOnlyDictionary<string, long> Amounts, IReadOnlyDictionary<string, long>? SaleAmounts, DateTimeOffset? SaleEndsAt);

/// <summary>The cloud store: the verified catalog of this ContextIndex version and its plugins.</summary>
public sealed record CloudStore(string HostVersion, string? CatalogVersion, DateTimeOffset? FetchedAt, string? Fingerprint, string? Error, CloudCommerce? Commerce,
    IReadOnlyList<CloudStoreItem> Plugins);

/// <summary>The current licence terms (linked from the non-commercial confirmation).</summary>
public sealed record CloudTerms(string Version, string? Title, string? Url, string? Sha256);

/// <summary>Body of a free Personal licence request.</summary>
/// <param name="NonCommercial">The administrator confirmed "I use the plugin for non-commercial purposes only" (required).</param>
/// <param name="TermsVersion">The version of the licence terms that were shown (<see cref="CloudTerms.Version"/>).</param>
/// <param name="Email">Optional: an e-mail the licence belongs to (otherwise the installation; never needed for the free licence).</param>
public sealed record CloudFreeLicenseRequest(bool NonCommercial, string? TermsVersion, string? Email = null);

/// <summary>Body of a trial request; the e-mail is needed only when this installation is not linked to an account.</summary>
public sealed record CloudTrialRequest(string? Email = null);

/// <summary>The cloud settings of this installation.</summary>
/// <param name="LicenseEmail">The e-mail seats are activated for (an enabled account of this installation); null = the acting administrator's.</param>
public sealed record CloudSettingsRequest(string? LicenseEmail);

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
public sealed record CloudMaintenance(int FreeRenewed, int FreeFailed, bool LicensesSynced, bool StatusRefreshed);
