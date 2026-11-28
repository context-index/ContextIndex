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
    CloudFreeLicenseInfo? FreeLicense)
{
    /// <summary>
    /// Whether the plugin can be used with this ContextIndex and why not ("This plugin is not compatible: your ContextIndex version is X, the plugin
    /// requires version Y ..."). Incompatible plugins are listed with this reason; their download, trial and free licence stay blocked.
    /// </summary>
    public PluginCompatibilityInfo? Compatibility { get; init; }

    /// <summary>The package for this exact version can be downloaded and installed from the store (compatible, published, installation linked).</summary>
    public bool Downloadable { get; init; }

    /// <summary>
    /// The plugin can be bought in the store (for sale and compatible). A paid plugin that is not compatible keeps <see cref="ForSale"/> but is not
    /// purchasable: the reason (<see cref="Compatibility"/>) is shown before any purchase or trial.
    /// </summary>
    public bool Purchasable { get; init; }
}

/// <summary>A download and install from the cloud store (the package of exactly this ContextIndex version).</summary>
/// <param name="AcceptFreeTerms">The administrator confirmed the free-plugin terms (required for free plugins that may become paid, unless the
/// current terms were accepted for this plugin before).</param>
/// <param name="TermsVersion">The version of the free-plugin terms that were shown.</param>
public sealed record CloudPackageInstallRequest(bool AcceptFreeTerms = false, string? TermsVersion = null);

/// <summary>Body of <c>POST /api/v1/downloads/sessions</c>.</summary>
public sealed record CloudDownloadSessionRequest(string ArtifactId);

/// <summary>A download session (contract §11): the parts to download directly from storage, each with its size and SHA-256.</summary>
public sealed record CloudDownloadSession
{
    public string? SessionId { get; init; }
    public string? ArtifactId { get; init; }
    public long AuthorizedBytes { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
    public List<CloudDownloadPart>? Parts { get; init; }
}

public sealed record CloudDownloadPart(int Index, long Size, string? Sha256, string? Url, DateTimeOffset? ExpiresAt);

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
