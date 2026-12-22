// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using ContextIndex.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>A device-flow link in progress (the device code is encrypted; the user code is shown to the administrator).</summary>
public sealed record CloudPendingLinkState
{
    public string ProtectedDeviceCode { get; init; } = "";
    public string UserCode { get; init; } = "";
    public string VerificationUri { get; init; } = "";
    public string? VerificationUriComplete { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public string StartedBy { get; init; } = "";
    public DateTimeOffset ExpiresAt { get; init; }
    public int Interval { get; init; } = 5;
    public DateTimeOffset? NextPollAt { get; init; }
}

/// <summary>A free Personal licence this installation renews automatically while online.</summary>
/// <param name="SeatEmail">The e-mail the seat is activated for (an account of this installation).</param>
public sealed record CloudFreeLicenseState
{
    /// <summary><see cref="CloudFreeLicenseKinds"/>: the Personal licence (non-commercial) or the free-plugin licence of a free plugin.</summary>
    public string Kind { get; init; } = CloudFreeLicenseKinds.Personal;
    public string PluginId { get; init; } = "";
    public string SubscriptionId { get; init; } = "";
    public string LicenseId { get; init; } = "";
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RenewAfter { get; init; }
    public DateTimeOffset? ConfirmedAt { get; init; }
    public string? TermsVersion { get; init; }
    public DateTimeOffset? ReconfirmAfter { get; init; }
    public string? SeatEmail { get; init; }
    public DateTimeOffset? LastRenewalAt { get; init; }
    public DateTimeOffset? LastAttemptAt { get; init; }
    /// <summary>The code of the last failed renewal (<c>unreachable</c>, a problem code), null after a success.</summary>
    public string? LastError { get; init; }
    /// <summary>The cloud asks for the (yearly) non-commercial confirmation again or for new licence terms: the administrator must confirm.</summary>
    public bool ConfirmationRequired { get; init; }
    /// <summary>The plugin no longer offers a free Personal licence (<c>plugin-became-paid</c>): the current licence runs until its expiry.</summary>
    public bool BecamePaid { get; init; }
    public string? StoreUrl { get; init; }
    public string? PromotionCode { get; init; }
    /// <summary>The free-licence declaration (use and terms version) this licence was last requested with; null = none (not stated).</summary>
    public string? DeclarationSent { get; init; }
}

/// <summary>An in-app purchase waiting for the payment in Stripe Checkout (the poll token is encrypted).</summary>
public sealed record CloudPendingPurchaseState
{
    public string ProtectedPollToken { get; init; } = "";
    public string PurchaseId { get; init; } = "";
    public string PluginId { get; init; } = "";
    public string? PluginName { get; init; }
    public string Edition { get; init; } = "";
    public string PlanId { get; init; } = "";
    public int Seats { get; init; } = 1;
    public int? UserSeats { get; init; }
    public string? Currency { get; init; }
    public string? Email { get; init; }
    public string CheckoutUrl { get; init; } = "";
    public DateTimeOffset StartedAt { get; init; }
    public string StartedBy { get; init; } = "";
    public DateTimeOffset ExpiresAt { get; init; }
    public int Interval { get; init; } = 5;
    public DateTimeOffset? NextPollAt { get; init; }
    public bool DeviceAlreadyLicensed { get; init; }
}

/// <summary>A completed purchase; the licence key (encrypted) is shown until the administrator dismisses it.</summary>
public sealed record CloudCompletedPurchaseState
{
    public string PluginId { get; init; } = "";
    public string? PluginName { get; init; }
    public string Edition { get; init; } = "";
    public int Seats { get; init; } = 1;
    public DateTimeOffset CompletedAt { get; init; }
    public string? ProtectedLicenceKey { get; init; }
    public string? Licenses { get; init; }
}

/// <summary>
/// The billing period of a subscription as the cloud reported it with the licences (<c>GET /api/v1/licenses</c>, 2026-11-29): interval × count,
/// whether it renews and when. Shown in the subscriptions list ("Renews every 3 months on …").
/// </summary>
public sealed record CloudBillingState
{
    public string? Interval { get; init; }
    public int IntervalCount { get; init; } = 1;
    public bool? Renews { get; init; }
    public DateTimeOffset? RenewsAt { get; init; }
    public DateTimeOffset ReportedAt { get; init; }
}

/// <summary>A refund request of a subscription.</summary>
public sealed record CloudRefundState
{
    public string RefundId { get; init; } = "";
    public string PluginId { get; init; } = "";
    public string Status { get; init; } = "pending-review";
    public bool WithinWindow { get; init; }
    public DateTimeOffset? WindowEndsAt { get; init; }
    public DateTimeOffset RequestedAt { get; init; }
    public string RequestedBy { get; init; } = "";
}

/// <summary>The cloud connection of this installation (ci_settings key <c>cloud.connection</c>). The instance token is encrypted with Data Protection.</summary>
public sealed record CloudConnectionState
{
    public string? ProtectedToken { get; init; }
    public string? Scope { get; init; }
    public string? AccountEmail { get; init; }
    public string? InstanceName { get; init; }
    public DateTimeOffset? LinkedAt { get; init; }
    public string? LinkedBy { get; init; }
    /// <summary>The e-mail seats are activated for and that is sent with trials (an account of this installation); null = the acting administrator's.</summary>
    public string? LicenseEmail { get; init; }
    /// <summary>
    /// The administrator switched the automatic catalog check off (default: on): neither opening the store nor the maintenance pass fetches the
    /// signed catalog; Check the catalog and Retry still do. Stored inverted so that states saved before the setting existed keep the default.
    /// </summary>
    public bool CatalogAutoCheckOff { get; init; }
    public CloudPendingLinkState? PendingLink { get; init; }
    public CloudStatus? Status { get; init; }
    public string? StatusSource { get; init; }
    public DateTimeOffset? StatusAt { get; init; }
    public DateTimeOffset? LastContactAt { get; init; }
    public DateTimeOffset? LastFailureAt { get; init; }
    public string? LastError { get; init; }
    public DateTimeOffset? LastLicenseSyncAt { get; init; }
    public string? LastLicenseSyncResult { get; init; }
    public DateTimeOffset? LastReconnectAt { get; init; }
    public Dictionary<string, CloudFreeLicenseState> FreeLicenses { get; init; } = new(StringComparer.Ordinal);
    /// <summary>Free plugins whose first free-plugin licence could not be obtained yet (the last attempt and its error code); retried automatically.</summary>
    public Dictionary<string, CloudFreePluginAttempt> FreePluginAttempts { get; init; } = new(StringComparer.Ordinal);
    public CloudPendingPurchaseState? PendingPurchase { get; init; }
    public CloudCompletedPurchaseState? CompletedPurchase { get; init; }
    /// <summary>Refund requests per subscription id.</summary>
    public Dictionary<string, CloudRefundState> Refunds { get; init; } = new(StringComparer.Ordinal);
    /// <summary>The billing period of each subscription (by subscription id) from the last licence list of the cloud.</summary>
    public Dictionary<string, CloudBillingState> Billing { get; init; } = new(StringComparer.Ordinal);
    /// <summary>The last successful check for new plugins (<c>GET /api/v1/catalog/new?since=</c>); null = never (the first check only sets the mark).</summary>
    public DateTimeOffset? NewPluginsCheckedAt { get; init; }
    /// <summary>
    /// The announced licensing changes this installation was told about (plugin id → the announced date and the last stage raised, notification
    /// <c>plugin.licensing_change</c>): a date that disappears from the catalog before it is reached raises the "no longer applies" notice.
    /// </summary>
    public Dictionary<string, CloudLicensingChangeNotified> LicensingChangesNotified { get; init; } = new(StringComparer.Ordinal);
    /// The free-licence declaration of this installation (person or company, private use or project; owner decisions 2026-12-12): sent with
    /// every free licence request, renewals included; null = not made yet (no NEW free licence is requested; renewals of licences requested
    /// before go without it and are recorded as not stated).
    /// </summary>
    public CloudFreeLicenseDeclarationState? FreeLicenseDeclaration { get; init; }
    /// <summary>The licence-terms version the cloud reported as current with the last free licence (asks for the declaration again when it changes).</summary>
    public string? DeclarationTermsVersionNow { get; init; }
    /// <summary>
    /// The licence-terms version the notification "state who uses ContextIndex" was sent for (free licences but no statement, after an update
    /// from 0.9.0-beta.5; once per licence-terms version, "" when none are known).
    /// </summary>
    public string? DeclarationNotifiedFor { get; init; }

    [JsonIgnore] public bool Linked => ProtectedToken is not null;
}

/// <summary>The last verified catalog of the cloud for this host version (ci_settings key <c>cloud.catalog</c>).</summary>
public sealed record CloudCatalogState
{
    [JsonIgnore]
    internal bool AccountScoped { get; init; }

    public string? Deployment { get; init; }
    public string? Source { get; init; }
    public string? HostVersion { get; init; }
    public string? CatalogVersion { get; init; }
    public DateTimeOffset? FetchedAt { get; init; }
    public DateTimeOffset? GeneratedAt { get; init; }
    public string? Fingerprint { get; init; }
    public string? Error { get; init; }
    public CloudCommerce? Commerce { get; init; }
    public List<CloudCatalogPlugin> Plugins { get; init; } = [];
}

/// <summary>Reads and writes the cloud state in <c>ci_settings</c>; encrypts and decrypts the instance token and the device code.</summary>
public sealed class CloudStateStore(IServiceProvider services)
{
    public const string ConnectionKey = "cloud.connection";
    public const string CatalogKey = "cloud.catalog";
    private const string Purpose = "ContextIndex.Cloud.InstanceToken.v1";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    // Resolved on first use: reading the state needs no key ring (hosts without Data Protection can still read whether a link exists).
    private IDataProtector Protector => services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);

    public string Protect(string secret) => Protector.Protect(secret);

    /// <summary>The secret, or null when it cannot be decrypted any more (the key ring changed: the instance must be linked again).</summary>
    public string? Unprotect(string? protectedSecret)
    {
        if (protectedSecret is null) return null;
        try { return Protector.Unprotect(protectedSecret); }
        catch (CryptographicException) { return null; }
    }

    public Task<CloudConnectionState> ReadConnectionAsync(ContextIndexDbContext db, CancellationToken cancellationToken) =>
        ReadAsync<CloudConnectionState>(db, ConnectionKey, cancellationToken);

    public Task WriteConnectionAsync(ContextIndexDbContext db, CloudConnectionState state, string actor, CancellationToken cancellationToken) =>
        WriteAsync(db, ConnectionKey, state, actor, cancellationToken);

    // ponytail: one gate per process; several server processes on one database would need a row version.
    private static readonly SemaphoreSlim ConnectionGate = new(1, 1);

    /// <summary>Reads, changes and writes the connection state (the change sees the newest state). Serialized: the page, the link poll
    /// and the background worker save the same row, and an unserialized write would undo the others (a link lost its token).</summary>
    public async Task<CloudConnectionState> UpdateConnectionAsync(ContextIndexDbContext db, string actor, Func<CloudConnectionState, CloudConnectionState> change,
        CancellationToken cancellationToken)
    {
        await ConnectionGate.WaitAsync(cancellationToken);
        try
        {
            var updated = change(await ReadConnectionAsync(db, cancellationToken));
            await WriteConnectionAsync(db, updated, actor, cancellationToken);
            return updated;
        }
        finally
        {
            ConnectionGate.Release();
        }
    }

    public const string DownloadsKey = "cloud.downloads";
    private static readonly SemaphoreSlim DownloadsGate = new(1, 1);

    public Task<CloudDownloadsState> ReadDownloadsAsync(ContextIndexDbContext db, CancellationToken cancellationToken) =>
        ReadAsync<CloudDownloadsState>(db, DownloadsKey, cancellationToken);

    /// <summary>Changes one download (serialized: several downloads run at once); null from <paramref name="change"/> removes it.</summary>
    public async Task<CloudDownloadState?> UpdateDownloadAsync(ContextIndexDbContext db, string id, Func<CloudDownloadState?, CloudDownloadState?> change, CancellationToken cancellationToken)
    {
        await DownloadsGate.WaitAsync(cancellationToken);
        try
        {
            var state = await ReadDownloadsAsync(db, cancellationToken);
            var updated = change(state.Downloads.GetValueOrDefault(id));
            var all = new Dictionary<string, CloudDownloadState>(state.Downloads, StringComparer.Ordinal);
            if (updated is null) all.Remove(id);
            else all[id] = updated;
            // Keep the newest 50 downloads.
            var kept = all.Values.OrderByDescending(d => d.StartedAt).Take(50).ToDictionary(d => d.Id, StringComparer.Ordinal);
            await WriteAsync(db, DownloadsKey, new CloudDownloadsState { Downloads = kept }, "system", cancellationToken);
            return updated;
        }
        finally
        {
            DownloadsGate.Release();
        }
    }

    public Task<CloudCatalogState> ReadCatalogAsync(ContextIndexDbContext db, CancellationToken cancellationToken) =>
        ReadAsync<CloudCatalogState>(db, CatalogKey, cancellationToken);

    // Keep the origin of locally installed test packages even when their download history is cleared.
    internal async Task RememberTestPackageAsync(ContextIndexDbContext db, string id, string assemblyHash, string artifactId, string actor, CancellationToken ct)
    {
        var link = (await ReadConnectionAsync(db, ct)).ProtectedToken;
        if (link is null || await CurrentPackageAsync(id, artifactId, ct) is null ||
            (await ReadConnectionAsync(db, ct)).ProtectedToken != link)
            throw Modules.Projects.ValidationException.For("pluginId", Core.Text.ServiceMessages.CloudDownloadUnknown);
        await WriteAsync(db, TestPackageKey(id, assemblyHash), new[] { artifactId, CloudService.LinkFingerprint(link) }, actor, ct);
    }

    internal static string TestPackageKey(string id, string assemblyHash) => "cloud.test-package." + id + "/" + assemblyHash.ToLowerInvariant();

    internal async Task<Dictionary<string, string>> TestPackagesAsync(ContextIndexDbContext db, CancellationToken ct)
    {
        var rows = await db.Settings.AsNoTracking().Where(row => row.Key.StartsWith("cloud.test-package."))
            .Select(row => new { row.Key, row.Value }).ToListAsync(ct);
        return rows.ToDictionary(row => row.Key, row => JsonSerializer.Deserialize<string[]>(row.Value, Json)![0], StringComparer.Ordinal);
    }

    internal async Task<string?> TestPackageAsync(ContextIndexDbContext db, string id, string assemblyHash, CancellationToken ct) =>
        (await ReadAsync<List<string>>(db, TestPackageKey(id, assemblyHash), ct)).FirstOrDefault();

    internal async Task<CloudCatalogPlugin?> CurrentPackageAsync(string pluginId, string artifactId, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var cloud = scope.ServiceProvider.GetRequiredService<CloudService>();
        if (!cloud.Enabled) return null;
        var catalog = await cloud.VisibleCatalogAsync(ct);
        return catalog.HostVersion == CloudClient.HostVersion ? catalog.Plugins.FirstOrDefault(p =>
            p.Id == pluginId && p.Package?.ArtifactId == artifactId) : null;
    }

    internal async Task EnsureActivationVisibleAsync(ContextIndexDbContext db, string pluginId, string? serviceUrl, CancellationToken ct)
    {
        if (!Uri.TryCreate(serviceUrl, UriKind.Absolute, out var address)) return;
        var connection = await ReadConnectionAsync(db, ct);
        var staging = connection.Status?.Deployment == "staging" && Uri.TryCreate(connection.StatusSource, UriKind.Absolute, out var origin)
            && origin.Authority == address.Authority;
        if (!staging && address.IdnHost != "account-staging.contextindex.ch") return;
        using var scope = services.CreateScope();
        var cloud = scope.ServiceProvider.GetRequiredService<CloudService>();
        if (cloud.Enabled && cloud.IsCatalogAuthority(address))
        {
            var visible = await cloud.VisibleCatalogAsync(ct);
            if (visible.HostVersion == CloudClient.HostVersion && visible.Plugins.Any(p => p.Id == pluginId)) return;
        }
        throw Modules.Projects.ValidationException.For("pluginId", Core.Text.ServiceMessages.CloudDownloadUnknown);
    }

    public Task WriteCatalogAsync(ContextIndexDbContext db, CloudCatalogState state, string actor, CancellationToken cancellationToken) =>
        WriteAsync(db, CatalogKey, state, actor, cancellationToken);

    private static async Task<T> ReadAsync<T>(ContextIndexDbContext db, string key, CancellationToken cancellationToken) where T : new()
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (row is null) return new T();
        try { return JsonSerializer.Deserialize<T>(row.Value, Json) ?? new T(); }
        catch (JsonException) { return new T(); }
    }

    private static async Task WriteAsync<T>(ContextIndexDbContext db, string key, T value, string actor, CancellationToken cancellationToken)
    {
        var text = JsonSerializer.Serialize(value, Json);
        var by = actor.Length > 256 ? actor[..256] : actor;
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (row is null) db.Settings.Add(new SettingEntry { Key = key, Value = text, UpdatedBy = by });
        else
        {
            row.Value = text;
            row.UpdatedBy = by;
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>The kinds of free licences the cloud client requests and renews.</summary>
public static class CloudFreeLicenseKinds
{
    /// <summary>The free Personal licence (non-commercial use only, <c>POST /api/v1/free-licenses</c>; also offered by paid plugins).</summary>
    public const string Personal = "personal";
    /// <summary>The free-plugin licence of a free plugin (commercial use included, no confirmation, <c>POST /api/v1/free-plugin-licenses</c>).</summary>
    public const string Free = "free";
}

/// <summary>A failed automatic request of a free plugin's first free-plugin licence (retried at the next maintenance pass after the interval).</summary>
public sealed record CloudFreePluginAttempt(DateTimeOffset At, string Error, string Trigger);

/// <summary>An announced licensing change this installation was told about: the date and the last stage raised (<see cref="LicensingChangeStages"/>).</summary>
public sealed record CloudLicensingChangeNotified(DateTimeOffset Date, string Stage);
