// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// The wire format of the ContextIndex Cloud client contract (docs/CLIENT-CONTRACT.md of the cloud repository): JSON with camelCase
/// members, problem details (RFC 9457) with a machine-readable <c>code</c>, and the RFC 8628 device authorization with snake_case members.
/// Unknown members are ignored, so the cloud can add fields without breaking this client.
/// </summary>
public static class CloudProtocol
{
    /// <summary>The <c>ContextIndex-Version</c> header (the exact host version) of version-bound calls (catalog, downloads).</summary>
    public const string VersionHeader = "ContextIndex-Version";
    public const string ClientId = "contextindex";
    /// <summary>The scopes asked for when linking (all of the contract's scopes).</summary>
    public const string Scopes = "licenses trials downloads purchases devices";
    /// <summary>
    /// The scopes an older cloud granted without ever naming them (the device-flow token answer omitted <c>scope</c>): used only as the
    /// fallback when the cloud's own answer is silent about scopes. Deliberately does NOT include a scope added after this constant was
    /// introduced (such as <c>devices</c>): a cloud too old to name its scopes cannot have granted one it does not know about either, so a
    /// missing answer must never be read as consent for a new, more sensitive capability.
    /// </summary>
    public const string LegacyDefaultScopes = "licenses trials downloads purchases";
    public const string DeviceGrantType = "urn:ietf:params:oauth:grant-type:device_code";
    public const int MaxAnswerBytes = 2 * 1024 * 1024;
    public const string CatalogId = "contextindex.plugin-catalog";
    public const string CatalogFormat = "contextindex-plugin-catalog";
    /// <summary>The kind of the licence-terms document (<c>GET /api/v1/documents</c>) linked from the non-commercial confirmation.</summary>
    public const string LicenseTermsKind = "licence-terms";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };
}

/// <summary>Problem codes of the contract the client reacts to.</summary>
public static class CloudErrors
{
    public const string AccountRequired = "account-required";
    public const string SalesClosed = "sales-closed";
    public const string TrialsClosed = "trials-closed";
    public const string TrialUnavailable = "trial-unavailable";
    public const string TrialAlreadyUsed = "trial-already-used";
    public const string TrialRefused = "trial-refused";
    public const string TrialRateLimited = "trial-rate-limited";
    public const string PaymentMethodRequired = "payment-method-required";
    public const string EmailDomainBlocked = "email-domain-blocked";
    public const string HardwareInvalid = "hardware-invalid";
    public const string NonCommercialConfirmationRequired = "non-commercial-confirmation-required";
    public const string TermsOutdated = "terms-outdated";
    public const string FreeLicenseOwned = "free-license-owned";
    public const string PluginBecamePaid = "plugin-became-paid";
    public const string HostVersionRequired = "host-version-required";
    public const string InsufficientScope = "insufficient-scope";
    public const string Unauthorized = "unauthorized";
    public const string NotFound = "not-found";
    public const string RateLimited = "rate-limited";
    public const string PlanUnavailable = "plan-unavailable";
    public const string DocumentsMissing = "documents-missing";
    public const string ProfessionalSeatLimit = "professional-seat-limit";
    public const string UserSeatsRequired = "user-seats-required";
    public const string CurrencyUnavailable = "currency-unavailable";
    public const string LicenceKeyUnknown = "licence-key-unknown";
    public const string RefundUnavailable = "refund-unavailable";
    public const string RefundAlreadyRequested = "refund-already-requested";
    public const string UserSeatsExhausted = "user-seats-exhausted";
    public const string LicenseExpired = "license-expired";
    public const string SessionTakenOver = "session-taken-over";
    public const string SessionExpired = "session-expired";
    public const string SessionForeign = "session-foreign";
    public const string VersionMismatch = "version-mismatch";
    public const string NotEntitled = "not-entitled";
    public const string QuotaExceeded = "quota-exceeded";
    public const string ArtifactUnknown = "artifact-unknown";
}

/// <summary><c>GET /api/v1/status</c>: the cloud's remote release switch and modes.</summary>
public sealed record CloudStatus
{
    public bool SalesOpen { get; init; }
    public bool TrialsOpen { get; init; }
    public bool SignupOpen { get; init; }
    /// <summary>The deployment: null or <c>production</c> for the production cloud, <c>staging</c> for the test deployment (test items, Stripe test mode).</summary>
    public string? Deployment { get; init; }
    /// <summary><c>accounts</c> (passwordless accounts, device flow; the default) or <c>none</c>.</summary>
    public string? AccountMode { get; init; }
    public string? CatalogSource { get; init; }
    public string? LicenseProtocol { get; init; }
    public bool DeviceFlow { get; init; }
    public bool PurchaseNeedsAccount { get; init; }
    public bool FreeLicenseNeedsAccount { get; init; }
    /// <summary>
    /// Stripe Managed Payments (2026-11-28): Stripe / Link is the seller of record, so receipts and tax invoices come from Link and the tax depends on the
    /// buyer's country. False when an older cloud does not send it.
    /// </summary>
    public bool ManagedPayments { get; init; }
    /// <summary>The listed prices exclude tax: the tax of the buyer's country is added at checkout ("CHF 10 per month + tax"). False when an older cloud does not send it.</summary>
    public bool PricesExcludeTax { get; init; }
}

/// <summary>The <c>commerce</c> object of the signed catalog (the same switch as the status).</summary>
public sealed record CloudCommerce(bool SalesOpen, bool TrialsOpen, bool SignupOpen);

/// <summary>RFC 8628 device authorization answer (<c>POST /api/v1/device/code</c>).</summary>
public sealed record CloudDeviceCode
{
    [JsonPropertyName("device_code")] public string DeviceCode { get; init; } = "";
    [JsonPropertyName("user_code")] public string UserCode { get; init; } = "";
    [JsonPropertyName("verification_uri")] public string VerificationUri { get; init; } = "";
    [JsonPropertyName("verification_uri_complete")] public string? VerificationUriComplete { get; init; }
    [JsonPropertyName("expires_in")] public int ExpiresIn { get; init; }
    [JsonPropertyName("interval")] public int Interval { get; init; } = 5;
}

/// <summary>The RFC 8628 error answer of the device and poll endpoints.</summary>
public sealed record CloudOAuthError
{
    [JsonPropertyName("error")] public string Error { get; init; } = "";
    [JsonPropertyName("error_description")] public string? Description { get; init; }
    [JsonPropertyName("interval")] public int? Interval { get; init; }
}

public sealed record CloudInstance(string? Id, string? Name);

public sealed record CloudAccount(string? Email, string? Name = null);

/// <summary>The instance token answer of the device flow (once, after the user approved).</summary>
public sealed record CloudDeviceToken
{
    [JsonPropertyName("access_token")] public string AccessToken { get; init; } = "";
    [JsonPropertyName("token_type")] public string TokenType { get; init; } = "";
    [JsonPropertyName("scope")] public string? Scope { get; init; }
    [JsonPropertyName("instance")] public CloudInstance? Instance { get; init; }
    [JsonPropertyName("account")] public CloudAccount? Account { get; init; }
}

/// <summary><c>GET /api/v1/me</c>.</summary>
public sealed record CloudMe
{
    public CloudAccount? Account { get; init; }
    public string? Email { get; init; }
    public CloudMeInstance? Instance { get; init; }
}

public sealed record CloudMeInstance(string? Id, string? Name, IReadOnlyList<string>? Scopes);

/// <summary>One licence of <c>GET /api/v1/licenses</c> (<c>file</c> = Base64 of the <c>.cilic</c>).</summary>
public sealed record CloudLicense
{
    public string LicenseId { get; init; } = "";
    public string SubscriptionId { get; init; } = "";
    public IReadOnlyList<string> PluginIds { get; init; } = [];
    public bool Trial { get; init; }
    public DateTimeOffset? IssuedAt { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
    public string? Status { get; init; }
    public string File { get; init; } = "";
    /// <summary>The subscription's billing period (2026-11-29): <c>month</c> | <c>year</c>; null for trials, free licences and older clouds.</summary>
    public string? Interval { get; init; }
    /// <summary>Intervals per billing period (1, 3, 6); null from an older cloud = 1.</summary>
    public int? IntervalCount { get; init; }
    /// <summary>The subscription renews at the end of the period (<see cref="RenewsAt"/>); false when it ends then; null from an older cloud.</summary>
    public bool? Renews { get; init; }
    public DateTimeOffset? RenewsAt { get; init; }
}

public sealed record CloudLicenses(IReadOnlyList<CloudLicense>? Licenses);

/// <summary><c>GET /api/v1/subscriptions/{id}/seats</c>: the seat chooser.</summary>
public sealed record CloudSeats(string SubscriptionId, IReadOnlyList<CloudSeat> Seats, int? UserSeats);

public sealed record CloudSeat(int Seat, bool Free, bool ThisInstance, DateTimeOffset? Since);

/// <summary><c>GET /api/v1/trials/policy</c>.</summary>
public sealed record CloudTrialPolicy(string PluginId, int Days, CloudHardwarePolicy Hardware);

public sealed record CloudHardwarePolicy(int Match, string Salt, int Iterations);

/// <summary><c>GET /api/v1/device-policy</c>: the deployment-wide salt of the device fingerprint.</summary>
public sealed record CloudDevicePolicy(string Salt, int Iterations, int Match, string? Derivation);

/// <summary>The answer of a trial (<c>POST /api/v1/trials</c>).</summary>
public sealed record CloudTrialLicense(string LicenseId, string SubscriptionId, DateTimeOffset ExpiresAt, string File);

/// <summary>The answer of a free Personal licence (<c>POST /api/v1/free-licenses</c>).</summary>
public sealed record CloudFreeLicense
{
    public string LicenseId { get; init; } = "";
    public string SubscriptionId { get; init; } = "";
    public string? Edition { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RenewAfter { get; init; }
    public bool Renewed { get; init; }
    public CloudNonCommercial? NonCommercial { get; init; }
    public CloudRenewal? Renewal { get; init; }
    public string File { get; init; } = "";
    /// <summary>The free-plugin licence (<c>POST /api/v1/free-plugin-licenses</c>): <c>free</c>; null for the Personal licence.</summary>
    public string? Kind { get; init; }
    /// <summary>The free-plugin licence: the offline days after the expiry (the paid licences' grace).</summary>
    public int? GraceDays { get; init; }
    /// <summary>The free-plugin licence: the kind of the installation's record before (<c>personal</c> when a Personal licence was turned into it).</summary>
    public string? PreviousKind { get; init; }
    /// <summary>The free-licence declaration the cloud recorded with the licence (contract §8b); null from a cloud before it.</summary>
    public CloudDeclarationAnswer? Declaration { get; init; }
}

public sealed record CloudNonCommercial(DateTimeOffset ConfirmedAt, string TermsVersion, DateTimeOffset ReconfirmAfter);

public sealed record CloudRenewal(bool Automatic, bool NeedsInternet);

/// <summary>A legal document of <c>GET /api/v1/documents</c>.</summary>
public sealed record CloudDocument(string Kind, string Version, string? Title, string? Sha256, string? Url);

public sealed record CloudDocuments(IReadOnlyList<CloudDocument>? Documents);

/// <summary>The signed catalog index for one host version (<c>/catalog/v1/hosts/{version}/index.json</c>).</summary>
public sealed record CloudCatalogIndex
{
    public string? Deployment { get; init; }
    public string? Format { get; init; }
    public int FormatVersion { get; init; }
    public string? Version { get; init; }
    public string? HostVersion { get; init; }
    public DateTimeOffset? GeneratedAt { get; init; }
    public CloudCommerce? Commerce { get; init; }
    public List<CloudCatalogPlugin>? Plugins { get; init; }
}

/// <summary>A plugin of the cloud catalog (the fields of the plugin catalog plus the store's additions).</summary>
public sealed record CloudCatalogPlugin
{
    public CloudPluginTeaser? Teaser { get; init; }
    public ContextIndex.Core.Plugins.PluginRequirements? Requirements { get; init; }
    public string? Id { get; init; }
    public string? Name { get; init; }
    public string? Version { get; init; }
    public string? Description { get; init; }
    public string? Publisher { get; init; }
    public string? Url { get; init; }
    public string? Sha256 { get; init; }
    public List<string>? Capabilities { get; init; }
    public string? Builds { get; init; }
    public string? PluginApi { get; init; }
    public string? HostMinVersion { get; init; }
    public bool Premium { get; init; }
    /// <summary><c>active</c> or <c>retired</c> (no longer sold; subscriptions end with the paid period).</summary>
    public string? State { get; init; }
    public bool Test { get; init; }
    public CloudVersionStatus? LatestVersion { get; init; }
    [JsonIgnore]
    public bool IsTest => Test || State == "test" || LatestVersion?.Status == "test" || Package?.Status == "test";
    /// <summary><c>all</c> or <c>business</c> (business-only: no Professional, no Personal).</summary>
    public string? Audience { get; init; }
    /// <summary><c>device</c> or <c>device+users</c> (named user seats).</summary>
    public string? Licensing { get; init; }
    /// <summary><c>feature</c> or <c>ui</c> (paid UI plugins have 30-day trials).</summary>
    public string? Category { get; init; }
    public bool ForSale { get; init; }
    public DateTimeOffset? PublishedAt { get; init; }
    public CloudCatalogTrial? Trial { get; init; }
    public CloudCatalogPersonal? Personal { get; init; }
    /// <summary>The free-plugin licence (<c>POST /api/v1/free-plugin-licenses</c>); null from a cloud without it.</summary>
    public CloudCatalogFreeLicense? FreeLicense { get; init; }
    /// <summary>
    /// The plugin's licensing settings (2026-12-11: licensing configurable per plugin); null from an older cloud, which keeps the behaviour
    /// of the members above.
    /// </summary>
    public CloudCatalogLicensingModel? LicensingModel { get; init; }
    public JsonElement? Compatibility { get; init; }
    public List<CloudCatalogPrice>? Prices { get; init; }
    public string? StoreUrl { get; init; }
    public CloudCatalogPackage? Package { get; init; }
    /// <summary>The lowest version that may run (a security fix); older installed versions are blocked. Null: no minimum.</summary>
    public string? MinimumVersion { get; init; }
    /// <summary>
    /// The plugin's versions with the ContextIndex versions each was verified with by the release job and their status (active, revoked,
    /// withdrawn). Trusted because the catalog is signed, never taken from a package.
    /// </summary>
    public List<Plugins.PluginVersionRecord>? Versions { get; init; }

    // Store browse additions (optional; an older cloud omits them and nothing changes). The images are the Stripe product images (at most 8:
    // the first is the logo, then the screenshots) mirrored by the cloud on its own origin, each with its SHA-256 in the signed catalog.
    /// <summary>The store category of the browse view (<c>PluginStoreCategories</c>); <see cref="Category"/> stays the licensing category.</summary>
    public string? StoreCategory { get; init; }
    public string? LongDescription { get; init; }
    public string? License { get; init; }
    public Extensions.PluginCatalogImages.CatalogImage? Logo { get; init; }
    public List<Extensions.PluginCatalogImages.CatalogImage>? Screenshots { get; init; }
}

public sealed record CloudCatalogTrial(bool Available, int? Days);

public sealed record CloudCatalogPersonal(bool Available, bool NonCommercialOnly, int LicenseDays);

/// <summary>The free-plugin licence of a free plugin (licence kind <c>free</c>: commercial use included, no confirmation; offline: days plus grace).</summary>
/// <param name="Features">The licence features of a free basic level (a plugin with a free basic and an advanced level); null: every feature.</param>
public sealed record CloudCatalogFreeLicense(bool Available, bool CommercialUse, int LicenseDays, int GraceDays, List<string>? Features = null);

/// <summary>
/// The licensing settings of a plugin in the signed catalog (2026-12-11). The store and the plugin pages show only what they offer: no
/// Personal UI when <see cref="Personal"/> is <c>none</c>, a Personal price only when it is <c>paid</c>, the licence level when
/// <see cref="Levels"/> is set.
/// </summary>
public sealed record CloudCatalogLicensingModel
{
    /// <summary><see cref="CloudLicensingScenarios"/>: derived from the settings by the cloud; informational.</summary>
    public string? Scenario { get; init; }
    /// <summary><c>none</c>, <c>free</c> (the free non-commercial Personal licence) or <c>paid</c> (a Personal price).</summary>
    public string? Personal { get; init; }
    /// <summary><c>device</c> or <c>user</c> (device seats plus named user seats).</summary>
    public string? SeatModel { get; init; }
    /// <summary>Validity in days of the plugin's free licences before their automatic renewal.</summary>
    public int? FreeLicenseDays { get; init; }
    /// <summary>The announced date the plugin's licensing settings change; null: no date.</summary>
    public DateTimeOffset? LicensingChangesAt { get; init; }
    /// <summary>A free basic level and a paid advanced level, separated by the licence's features; null: one level.</summary>
    public CloudCatalogLevels? Levels { get; init; }
    /// <summary>Trial days per edition (<c>personal</c>, <c>professional</c>, <c>business</c>); null without a trial.</summary>
    public Dictionary<string, int>? TrialDays { get; init; }
}

/// <summary>The licence features of the basic (free) and the advanced level of a plugin.</summary>
public sealed record CloudCatalogLevels(List<string>? Basic, List<string>? Advanced);

/// <summary>The licensing scenarios of the catalog's <see cref="CloudCatalogLicensingModel.Scenario"/>.</summary>
public static class CloudLicensingScenarios
{
    /// <summary>Free for everyone.</summary>
    public const string Free = "A";
    /// <summary>Paid, with a trial when it is on.</summary>
    public const string Paid = "B";
    /// <summary>Paid for companies, the free non-commercial Personal licence for individuals.</summary>
    public const string PaidWithFreePersonal = "C";
    /// <summary>Paid with the editions Personal, Professional and Business.</summary>
    public const string Editions = "D";
    /// <summary>Business only.</summary>
    public const string BusinessOnly = "E";
    /// <summary>A licensing change on an announced date.</summary>
    public const string ScheduledChange = "F";
    /// <summary>A free basic level and a paid advanced level.</summary>
    public const string Levels = "G";
}

/// <summary>A price of an edition: amounts in the smallest unit per currency (<c>chf</c>, <c>usd</c>).</summary>
public sealed record CloudCatalogPrice
{
    public string? PlanId { get; init; }
    public string? Name { get; init; }
    public string? Edition { get; init; }
    public string? Audience { get; init; }
    public string? SeatType { get; init; }
    public string? Interval { get; init; }
    /// <summary>Intervals per billing period (Stripe <c>recurring.interval_count</c>, 2026-11-29): 3 = every 3 months; null from an older cloud = 1.</summary>
    public int? IntervalCount { get; init; }
    public long Amount { get; init; }
    public string? Currency { get; init; }
    public Dictionary<string, long>? Amounts { get; init; }
    public long? SaleAmount { get; init; }
    public Dictionary<string, long>? SaleAmounts { get; init; }
    public DateTimeOffset? SaleEndsAt { get; init; }
    public int Seats { get; init; } = 1;
    public int MaxQuantity { get; init; } = 1;
    /// <summary>The amounts exclude tax, which is added at checkout (2026-11-28); null when an older cloud does not send it (the status's <c>pricesExcludeTax</c> decides).</summary>
    public bool? TaxExclusive { get; init; }
    /// <summary>Trial days of this edition (2026-12-11); null: no trial or an older cloud.</summary>
    public int? TrialDays { get; init; }
}

public sealed record CloudCatalogPackage(string? ArtifactId, string? Version, long SizeBytes, IReadOnlyList<CloudCatalogPart>? Parts, string? Status = null);

public sealed record CloudCatalogPart(long Size, string? Sha256);

/// <summary><c>POST /api/v1/purchases</c>: the Stripe Checkout of an in-app purchase and the token to poll it with.</summary>
public sealed record CloudPurchaseStart
{
    [JsonPropertyName("purchase_id")] public string PurchaseId { get; init; } = "";
    [JsonPropertyName("poll_token")] public string PollToken { get; init; } = "";
    [JsonPropertyName("checkout_url")] public string CheckoutUrl { get; init; } = "";
    [JsonPropertyName("interval")] public int Interval { get; init; } = 5;
    [JsonPropertyName("expires_in")] public int ExpiresIn { get; init; } = 86400;
    /// <summary>This installation already holds a seat of the plugin: the new seat is for another device.</summary>
    [JsonPropertyName("deviceAlreadyLicensed")] public bool DeviceAlreadyLicensed { get; init; }
}

/// <summary><c>POST /api/v1/purchases/token</c> after the payment (once): the instance token, the licence key and the account's licences.</summary>
public sealed record CloudPurchaseToken
{
    [JsonPropertyName("access_token")] public string AccessToken { get; init; } = "";
    [JsonPropertyName("token_type")] public string TokenType { get; init; } = "";
    [JsonPropertyName("instance")] public CloudInstance? Instance { get; init; }
    [JsonPropertyName("licence_key")] public string? LicenceKey { get; init; }
    [JsonPropertyName("licenses")] public List<CloudLicense>? Licenses { get; init; }
}

/// <summary><c>POST /api/v1/instances/recover</c>: linked again with the licence key and the checkout e-mail.</summary>
public sealed record CloudRecovery
{
    [JsonPropertyName("access_token")] public string AccessToken { get; init; } = "";
    [JsonPropertyName("token_type")] public string TokenType { get; init; } = "";
    [JsonPropertyName("instance")] public CloudInstance? Instance { get; init; }
    [JsonPropertyName("licenses")] public List<CloudLicense>? Licenses { get; init; }
}

/// <summary><c>POST /api/v1/refunds</c>: 202 <c>pending-review</c> (the default) or 200 <c>refunded</c> (automatic refunds on).</summary>
public sealed record CloudRefundAnswer(string? RefundId, string? Status, bool WithinWindow, DateTimeOffset? WindowEndsAt, string? ReviewId);

/// <summary>
/// One client agent device of <c>POST /api/v1/instances/devices</c> (scope <c>devices</c>): the cloud dashboard's "view first" mirror of
/// the devices enrolled on this server's own "Client agent" administration page. Only these four fields ever cross this boundary --
/// never a file name, content or user name.
/// </summary>
public sealed record CloudDeviceReportItem(string Id, string Name, string? OperatingSystem, DateTimeOffset LastSeenAt, bool Online, DateTimeOffset EnrolledAt, bool Revoked);

/// <summary>Body of <c>POST /api/v1/instances/devices</c>: this server's current client agent device list.</summary>
public sealed record CloudDeviceReportRequest(IReadOnlyList<CloudDeviceReportItem> Devices);

/// <summary>A management action the cloud dashboard queued (owner or an account's admin member) for this server to carry out.</summary>
public sealed record CloudPendingDeviceAction(string Id, Guid DeviceId, string Action, string? Name);

/// <summary>Answer of <c>POST /api/v1/instances/devices</c>: the actions still queued for this server.</summary>
public sealed record CloudDeviceReportAnswer(IReadOnlyList<CloudPendingDeviceAction>? Actions);

/// <summary>One result of <c>POST /api/v1/instances/devices/ack</c>.</summary>
public sealed record CloudDeviceActionResult(string ActionId, string Result, string? Detail = null);

/// <summary>Body of <c>POST /api/v1/instances/devices/ack</c>.</summary>
public sealed record CloudDeviceAckRequest(IReadOnlyList<CloudDeviceActionResult> Results);
