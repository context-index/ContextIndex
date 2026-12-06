// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>A plugin's license as the administration page shows it.</summary>
/// <param name="Installed">A license file is uploaded.</param>
/// <param name="Licensed">The active plugin checks licenses (it registered a license check).</param>
/// <param name="Status">The status the plugin reported - the plugin, not the host, decides whether its license is valid.</param>
/// <param name="HostSignature">
/// What the host can tell about the file's signature: <c>trusted</c> (a trusted publisher key verifies it), <c>invalid</c> (the
/// key is trusted but the signature does not verify), or <c>unknown</c> (the key is not in the trust store).
/// </param>
/// <param name="Lifecycle">
/// The state the administration page shows: the plugin's reported state (else the host's own evaluation), with <c>expiring-soon</c>
/// for a valid license within <see cref="ExpiryWarningDays"/> of its expiry and <c>unchecked</c> before the first check.
/// </param>
/// <param name="DaysLeft">Whole days until the license expires (negative after the expiry); null for perpetual licenses.</param>
/// <param name="FormatVersion">License file format (1 or 2).</param>
/// <param name="Details">Format 2: customer, plugins, edition, lineage, seats and the account match.</param>
/// <param name="HostState">The host's own evaluation (<see cref="PluginLicenseStates"/>) when the publisher key is trusted; null otherwise.</param>
public sealed record PluginLicenseInfo(
    bool Installed,
    bool Licensed,
    string? FileName,
    string? Sha256,
    DateTimeOffset? UploadedAt,
    string? UploadedBy,
    string? LicenseId,
    string? Licensee,
    DateTimeOffset? ExpiresAt,
    string? BoundInstanceId,
    IReadOnlyList<string> Features,
    string? HostSignature,
    PluginLicenseStatus? Status,
    string? Lifecycle = null,
    int? DaysLeft = null,
    int ExpiryWarningDays = 30,
    int FormatVersion = 1,
    PluginLicenseDetails? Details = null,
    string? HostState = null,
    string? HostMessage = null);

/// <summary>Free device moves (hardware transfers and lost-device releases) of a seat, as the license service last reported them.</summary>
/// <param name="Remaining">Moves left in the current period (the ContextIndex Cloud allows 2 per seat per 12 months).</param>
public sealed record SeatTransferAllowance(int Remaining, DateTimeOffset? PeriodEndsAt, DateTimeOffset ReportedAt);

/// <summary>Lifecycle states shown on the administration page beyond <see cref="PluginLicenseStates"/>.</summary>
public static class PluginLicenseLifecycle
{
    /// <summary>Valid, and the expiry is within the configured warning period.</summary>
    public const string ExpiringSoon = "expiring-soon";
    /// <summary>A license file is installed but neither the plugin nor the host has evaluated it yet.</summary>
    public const string Unchecked = "unchecked";
}

/// <summary>The format-2 contents of a license and this installation's seat.</summary>
/// <param name="NonCommercial">The free Personal licence's non-commercial confirmation (confirmed at, terms version, re-confirmation after).</param>
/// <param name="UserSeats">Named user seats of the licence (plugins licensed per device and per user).</param>
/// <param name="AutoRenewed">The licence comes from the ContextIndex Cloud and is renewed automatically while online (its expiry warning is 7 days).</param>
public sealed record PluginLicenseDetails(
    LicenseCustomer Customer,
    IReadOnlyList<string> PluginIds,
    string? Edition,
    string SubscriptionId,
    string? PreviousLicenseId,
    DateTimeOffset IssuedAt,
    DateTimeOffset? NotBefore,
    int GraceDays,
    string? ServiceUrl,
    string? PublisherKeyFingerprint,
    PluginLicenseSeatsInfo Seats,
    PluginLicenseAccountInfo Account,
    PluginLicenseActivationInfo? Activation = null,
    PluginLicenseHardwareInfo? Hardware = null,
    LicenseNonCommercial? NonCommercial = null,
    int? UserSeats = null,
    bool AutoRenewed = false);

/// <summary>How seats of the license are activated on this installation.</summary>
/// <param name="ServiceHost">The host of the license's license service; null when the license names none (only seats assigned in the license work).</param>
/// <param name="OfflineAllowedByServer"><c>ContextIndex:Plugins:Licensing:AllowOfflineActivation</c> (off by default).</param>
/// <param name="OfflineAllowedByLicense">The publisher issued the license for offline activation.</param>
public sealed record PluginLicenseActivationInfo(string? ServiceHost, bool OfflineAllowedByServer, bool OfflineAllowedByLicense)
{
    /// <summary>Activation needs the internet (the offline path is not available).</summary>
    public bool OnlineRequired => !OfflineAvailable;
    /// <summary>Activation request and seat certificate files, and local activation of reserved seats, are available.</summary>
    public bool OfflineAvailable => OfflineAllowedByServer && OfflineAllowedByLicense;
}

/// <summary>The hardware binding of the license's seats on this machine (component names and counts only, never values or hashes).</summary>
/// <param name="Required">How many bound components must match (the license's <c>hardware.match</c>).</param>
/// <param name="Components">The components this machine provides.</param>
/// <param name="Matched">Components of this installation's seat that match (null when it holds no hardware-bound seat here).</param>
/// <param name="Bound">Components that seat is bound to.</param>
/// <param name="Changed">The seat is bound to other hardware (<c>hardware-changed</c>): transfer it online.</param>
/// <param name="ChangedSeat">The seat number bound to other hardware.</param>
public sealed record PluginLicenseHardwareInfo(int Required, IReadOnlyList<string> Components, bool Container, bool VirtualMachine, int? Matched, int? Bound,
    bool Changed, int? ChangedSeat);

/// <param name="HostFingerprint">This server's host fingerprint (server seats are bound to it).</param>
/// <param name="ThisSeat">The seat this installation (server) holds, or null (<c>seat-not-activated</c>).</param>
public sealed record PluginLicenseSeatsInfo(
    int Count,
    string Kind,
    string InstanceId,
    string HostFingerprint,
    PluginSeatInfo? ThisSeat,
    IReadOnlyList<PluginSeatAssignmentInfo> Assigned,
    IReadOnlyList<PluginSeatCertificateInfo> Certificates,
    IReadOnlyList<PluginSeatClaimInfo> Claims,
    IReadOnlyList<PluginSeatReceiptInfo> Receipts);

/// <param name="Source"><c>license</c>, <c>claim</c> or <c>certificate</c>.</param>
public sealed record PluginSeatInfo(int Seat, string Email, string Source, string? CertificateId, DateTimeOffset? Since);

/// <param name="Reserved">Assigned to an e-mail without an installation: an installation activates it locally.</param>
/// <param name="Released">This installation released the seat (deactivated it for use elsewhere).</param>
public sealed record PluginSeatAssignmentInfo(int Seat, string Email, string? InstanceId, bool ThisInstallation, bool Reserved, bool Released, DateTimeOffset AssignedAt);

/// <param name="Verification"><c>trusted</c>, <c>invalid</c> or <c>unknown</c> (publisher key not in the trust store).</param>
/// <param name="ThisMachine">Hardware-bound certificates: whether enough components match this machine; null when the certificate is not bound to hardware.</param>
public sealed record PluginSeatCertificateInfo(string CertificateId, int Seat, string Email, string InstanceId, string? HostFingerprint, string Source,
    DateTimeOffset ImportedAt, string ImportedBy, DateTimeOffset? DeactivatedAt, string? DeactivatedBy, string? DeactivationReason, string? ReceiptId,
    string Verification, bool ThisServer, bool? ThisMachine = null);

public sealed record PluginSeatClaimInfo(int Seat, string Email, DateTimeOffset ClaimedAt, string ClaimedBy, DateTimeOffset? ReleasedAt, string? ReceiptId);

/// <param name="Kind"><c>certificate</c>, <c>claim</c> or <c>license</c>: what was released.</param>
public sealed record PluginSeatReceiptInfo(string ReceiptId, int Seat, string Kind, DateTimeOffset ReleasedAt, string ReleasedBy);

public sealed record PluginLicenseAccountInfo(string Provider, string Rule, string CustomerEmail, bool CustomerMatched, string? CustomerAccount, string CustomerReason,
    IReadOnlyList<PluginSeatEmailInfo> SeatEmails);

public sealed record PluginSeatEmailInfo(string Email, bool Matched, string? Account, string Reason);

/// <summary>A file the host produced (activation request, deactivation receipt) with the license afterwards.</summary>
public sealed record PluginLicenseFileResult(string FileName, string ContentType, byte[] Content, string Message, PluginLicenseInfo License);

/// <summary>Body of a local seat activation (a reserved seat of the license).</summary>
public sealed record SeatClaimRequest(int Seat);

/// <summary>Body of an activation request (export or online).</summary>
/// <param name="Email">The e-mail of the person the seat is for (an enabled account of this installation).</param>
/// <param name="Seat">A seat number to ask for (a reserved seat or the seat being replaced); null = any free seat.</param>
/// <param name="ReplacesReceipt">Seat replacement: the Base64 deactivation receipt from the installation that released the seat.</param>
/// <param name="Transfer">Online only: move this installation's seat that is bound to other hardware (<c>hardware-changed</c>) to this machine.</param>
public sealed record SeatActivationBody(string Email, int? Seat = null, string? ReplacesReceipt = null, bool Transfer = false);

/// <param name="CertificateId">A specific seat certificate (server seats, or a certificate bound to old hardware); null = the seat this machine uses.</param>
/// <param name="Online">Report the release to the publisher's license service; null = when the license names one.</param>
public sealed record SeatDeactivationBody(string? CertificateId = null, string? Reason = null, bool? Online = null);

/// <summary>The license settings (<see cref="PluginLicenseOptions"/>) with the accounts the specific-user rule can choose from.</summary>
/// <param name="OfflineActivationAllowed">
/// The server setting <c>ContextIndex:Plugins:Licensing:AllowOfflineActivation</c> (read-only here; off by default, only by arrangement with the publisher).
/// </param>
public sealed record PluginLicenseSettings(PluginLicenseOptions Options, IReadOnlyList<PluginLicenseAccountChoice> Accounts, bool OfflineActivationAllowed = false);

public sealed record PluginLicenseAccountChoice(string UserId, string Name, string? Email, bool Administrator);

/// <summary>
/// License files of plugins: administrators upload, renew and remove them (audited); the host stores them in the management database
/// and hands them to the plugin (<see cref="IPluginHost.ReadLicenseFileAsync"/>), which verifies them with its embedded publisher key.
/// Format-2 licenses add seats (assigned in the license, reserved seats activated locally, or seat certificates the publisher signs
/// for an activation request), the account match of the license and seat e-mails, and renewals that apply without reinstalling.
/// After each change the plugins concerned are asked to re-evaluate their license.
/// </summary>
public sealed partial class PluginLicenseService(ContextIndexDbContext db, PluginRuntime runtime, PluginTrustStore trust, IAuditLog audit,
    InstanceIdentity identity, InstallationKey installationKey, ILicenseAccountProvider accounts, LicenseServiceClient? licenseService = null,
    FeatureUsageCounters? usage = null, TimeProvider? time = null, PluginOptions? pluginOptions = null, ILicenseMachine? machine = null,
    ContextIndexOptions? productOptions = null, HostBuildState? build = null, Cloud.CloudStateStore? cloudState = null)
{
    /// <summary>The expiry warning of licences the ContextIndex Cloud renews automatically while online (they run 30 days or a billing period).</summary>
    public const int AutoRenewedWarningDays = 7;

    /// <summary>
    /// A licence of the ContextIndex Cloud (its seats are activated against the cloud) while the release switch is on: the cloud client renews it
    /// automatically, so administrators are warned only in its last <see cref="AutoRenewedWarningDays"/> days (when the renewal did not arrive).
    /// </summary>
    private bool AutoRenewed(LicensePayload? payload) =>
        productOptions?.Commerce is { Enabled: true } commerce && payload?.ServiceUrl is { } service
        && Uri.TryCreate(service, UriKind.Absolute, out var serviceUri) && Uri.TryCreate(commerce.CloudUrl, UriKind.Absolute, out var cloudUri)
        && string.Equals(serviceUri.Host, cloudUri.Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The keys the host verifies licences and seat certificates with: the trusted publisher keys, plus - while the release switch is on - the
    /// ContextIndex Cloud's licence-signing keys (<c>ContextIndex:Commerce:LicenseKeys</c>), which sign the cloud's licences and seat certificates.
    /// </summary>
    private async Task<Func<string, TrustedPublisherKey?>> LicenseKeysAsync(CancellationToken cancellationToken)
    {
        var trusted = await trust.LookupAsync(cancellationToken);
        if (productOptions?.Commerce is not { Enabled: true } commerce || commerce.LicenseKeys.Count == 0) return trusted;
        var cloud = new Dictionary<string, TrustedPublisherKey>(StringComparer.Ordinal);
        foreach (var text in commerce.LicenseKeys.Where(k => !string.IsNullOrWhiteSpace(k)))
        {
            try
            {
                var spki = PublisherKeys.ParsePublicKey(text);
                cloud[PublisherKeys.Fingerprint(spki)] = new TrustedPublisherKey("ContextIndex Cloud", spki);
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException) { }
        }
        return fingerprint => trusted(fingerprint) ?? cloud.GetValueOrDefault(fingerprint);
    }

    private static readonly TimeSpan ClockTolerance = TimeSpan.FromHours(1);

    private DateTimeOffset Now => (time ?? TimeProvider.System).GetUtcNow();

    /// <summary>The installation's licensing settings (offline activation, service time limits).</summary>
    private PluginLicensingOptions Settings => pluginOptions?.Licensing ?? new PluginLicensingOptions();

    /// <summary>This machine's hardware identity (with the data folder's instance key).</summary>
    private MachineIdentity Machine => machine?.Identity ?? MachineIdentity.Local(null);

    /// <summary>The verification options of this server: host fingerprint and hardware.</summary>
    private LicenseVerificationOptions VerificationOptions(string hostFingerprint, bool requireAccountMatch = true) =>
        new() { HostFingerprint = hostFingerprint, RequireAccountMatch = requireAccountMatch, Machine = Machine };

    /// <summary>
    /// The offline path (activation request and seat certificate files, local activation of reserved seats) needs the installation's setting
    /// and a license the publisher issued for offline use; otherwise it is refused (and audited by the caller's endpoint).
    /// </summary>
    private void EnsureOfflineAllowed(LicensePayload payload, string field)
    {
        if (!Settings.AllowOfflineActivation)
        {
            Count("plugin-license.offline-refused");
            throw ValidationException.For(field, ServiceMessages.LicenseOfflineActivationOff);
        }
        if (!payload.AllowsOfflineActivation)
        {
            Count("plugin-license.offline-refused");
            throw ValidationException.For(field, ServiceMessages.Format(ServiceMessages.LicenseOfflineNotInLicense, Clip(payload.LicenseId)));
        }
    }

    // ------------------------------------------------------------------------------------------------ reading

    public async Task<PluginLicenseInfo> GetAsync(string pluginId, CancellationToken cancellationToken)
    {
        var rows = await db.PluginLicenses.AsNoTracking().Where(l => l.PluginId == pluginId && l.RemovedAt == null).ToListAsync(cancellationToken);
        return await DescribeAsync(pluginId, rows.OrderByDescending(r => r.UploadedAt).FirstOrDefault(), await LicenseSettingsStore.ReadOptionsAsync(db, cancellationToken), cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, PluginLicenseInfo>> GetAllAsync(IEnumerable<string> pluginIds, CancellationToken cancellationToken)
    {
        var ids = pluginIds.Distinct(StringComparer.Ordinal).ToList();
        var rows = (await db.PluginLicenses.AsNoTracking().Where(l => l.RemovedAt == null).ToListAsync(cancellationToken))
            .GroupBy(l => l.PluginId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.UploadedAt).First(), StringComparer.Ordinal);
        var options = await LicenseSettingsStore.ReadOptionsAsync(db, cancellationToken);
        var result = new Dictionary<string, PluginLicenseInfo>(StringComparer.Ordinal);
        foreach (var id in ids.Concat(rows.Keys).Distinct(StringComparer.Ordinal))
            result[id] = await DescribeAsync(id, rows.GetValueOrDefault(id), options, cancellationToken);
        return result;
    }

    /// <summary>Every installed license (one entry per plugin), for the Licenses section and the expiry notifications.</summary>
    public async Task<IReadOnlyList<PluginLicenseEntry>> ListAsync(CancellationToken cancellationToken)
    {
        var ids = await db.PluginLicenses.AsNoTracking().Where(l => l.RemovedAt == null).Select(l => l.PluginId).Distinct().ToListAsync(cancellationToken);
        var all = await GetAllAsync(ids, cancellationToken);
        return ids.OrderBy(i => i, StringComparer.Ordinal).Select(i => new PluginLicenseEntry(i, all[i])).ToList();
    }

    /// <summary>
    /// What <see cref="IPluginHost.ReadLicenseFileAsync"/> returns: the license file unchanged for format 1, the license bundle (license,
    /// seat certificates, local claims and releases, account confirmation) for format 2. Null without a license.
    /// </summary>
    public async Task<byte[]?> BuildPluginFileAsync(string pluginId, CancellationToken cancellationToken)
    {
        var row = await CurrentRowAsync(pluginId, cancellationToken);
        if (row is null) return null;
        var bytes = Encoding.UTF8.GetBytes(row.Content);
        var (_, payload) = LicenseVerifier.Peek(bytes);
        if (payload is not { IsFormat2: true, Seats: not null, Customer: not null }) return bytes;
        var state = await LicenseSettingsStore.ReadSeatsAsync(db, payload.Subscription, cancellationToken);
        var options = await LicenseSettingsStore.ReadOptionsAsync(db, cancellationToken);
        return (await BundleAsync(bytes, payload, state, options, cancellationToken)).Bundle.ToBytes();
    }

    // ------------------------------------------------------------------------------------------------ license files

    public async Task<PluginLicenseInfo> UploadAsync(AccessScope scope, string pluginId, byte[] content, string? fileName, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        ValidatePluginId(pluginId);
        using var notify = runtime.NotifyWhenDone(PluginChangeReasons.Licence, pluginId);
        if (content.Length == 0 || content.Length > LicenseIssuer.MaxLicenseBytes)
            throw ValidationException.For("license", "A license file has 1 byte to 64 KB.");
        string text;
        try { text = new UTF8Encoding(false, true).GetString(content); }
        catch (DecoderFallbackException) { throw ValidationException.For("license", "The license file is not UTF-8 text."); }
        if (LicenseBundle.TryRead(content) is not null) throw ValidationException.For("license", "This is a license bundle; upload the license file (.cilic) issued by the publisher.");
        var (document, payload) = LicenseVerifier.Peek(content);
        if (document is null || payload is null) throw ValidationException.For("license", "This is not a ContextIndex license file.");
        if (!payload.Covers(pluginId))
            throw ValidationException.For("license", $"The license is for the plugin '{Clip(string.Join(", ", payload.CoveredPluginIds))}', not for '{pluginId}'.");
        if (document.FormatVersion == 2 && LicenseVerifier.ValidatePayload(payload) is { } problem)
            throw ValidationException.For("license", "The license content is invalid: " + problem);
        // A bundle license applies to every plugin it covers (also plugins installed later).
        var targets = payload.IsFormat2 ? payload.CoveredPluginIds.Where(id => PluginIdPattern().IsMatch(id)).ToList() : [pluginId];
        var hash = Convert.ToHexStringLower(SHA256.HashData(content));
        var now = Now;
        var changes = new List<(string PluginId, PluginLicenseFile? Old, LicensePayload? OldPayload, bool Renewal)>();
        foreach (var target in targets)
        {
            var current = await db.PluginLicenses.Where(l => l.PluginId == target && l.RemovedAt == null).OrderByDescending(l => l.UploadedAt).ToListAsync(cancellationToken);
            var old = current.FirstOrDefault();
            var oldPayload = old is null ? null : LicenseVerifier.Peek(Encoding.UTF8.GetBytes(old.Content)).Payload;
            var renewal = oldPayload is not null && oldPayload.Subscription == payload.Subscription && oldPayload.LicenseId != payload.LicenseId;
            if (oldPayload is not null && oldPayload.Subscription == payload.Subscription && payload.IssuedAt < oldPayload.IssuedAt)
                throw ValidationException.For("license", $"The installed license {Clip(oldPayload.LicenseId)} of this subscription was issued later ({oldPayload.IssuedAt:u}) " +
                                                         $"than this one ({payload.IssuedAt:u}). Remove the installed license first if you really want to go back.");
            foreach (var row in current)
            {
                row.RemovedAt = now;
                row.RemovedBy = scope.DisplayName + (renewal ? " (renewed)" : " (replaced)");
            }
            db.PluginLicenses.Add(new PluginLicenseFile
            {
                PluginId = target, Content = text, Sha256 = hash, FileName = CleanName(fileName), LicenseId = Clip(payload.LicenseId), Licensee = Clip(payload.Licensee),
                ExpiresAt = payload.ExpiresAt, UploadedBy = scope.DisplayName, UploadedById = scope.UserId, UploadedAt = now,
            });
            changes.Add((target, old, oldPayload, renewal));
        }
        await db.SaveChangesAsync(cancellationToken);
        foreach (var (target, old, oldPayload, renewal) in changes)
        {
            var details = renewal
                ? $"renewed without reinstalling: {Describe(oldPayload!)} → {Describe(payload)}; sha256 {old!.Sha256} → {hash}"
                : $"{(oldPayload is null ? "" : "replaced " + Describe(oldPayload) + " → ")}{Describe(payload)}" +
                  (payload.IsFormat2 ? "" : payload.InstanceId is { } bound ? $", bound to {Clip(bound)}" : ", not bound to an installation") + $"; sha256 {hash}";
            await PluginAccess.AuditAsync(audit, scope, renewal ? "plugin.license.renewed" : "plugin.license.uploaded", target, true, details, cancellationToken);
            await runtime.RunLicenseCheckAsync(target, cancellationToken);
        }
        Count(changes.Any(c => c.Renewal) ? "plugin-license.renewed" : "plugin-license.applied");
        Count(payload.IsFormat2 ? "plugin-license.format-2" : "plugin-license.format-1");
        if (payload.Seats is { } seats) Count("plugin-license.seats-" + LicenseUsage.SeatsBucket(seats.Count));
        return await GetAsync(pluginId, cancellationToken);
    }

    public async Task<PluginLicenseInfo> RemoveAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        ValidatePluginId(pluginId);
        using var notify = runtime.NotifyWhenDone(PluginChangeReasons.Licence, pluginId);
        var rows = await db.PluginLicenses.Where(l => l.PluginId == pluginId && l.RemovedAt == null).ToListAsync(cancellationToken);
        if (rows.Count == 0) throw new NotFoundException("No license is installed for this plugin.");
        foreach (var row in rows)
        {
            row.RemovedAt = Now;
            row.RemovedBy = scope.DisplayName;
        }
        await db.SaveChangesAsync(cancellationToken);
        await PluginAccess.AuditAsync(audit, scope, "plugin.license.removed", pluginId, true,
            $"license {rows[0].LicenseId} for {rows[0].Licensee} (sha256 {rows[0].Sha256}); the plugin's data is kept", cancellationToken);
        Count("plugin-license.removed");
        await runtime.RunLicenseCheckAsync(pluginId, cancellationToken);
        return await GetAsync(pluginId, cancellationToken);
    }

    // ------------------------------------------------------------------------------------------------ seats

    /// <summary>Local activation: this installation takes a seat the license reserves for an e-mail (no publisher round trip).</summary>
    public async Task<PluginLicenseInfo> ClaimSeatAsync(AccessScope scope, string pluginId, SeatClaimRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var (_, payload) = await CurrentFormat2Async(pluginId, cancellationToken);
        if (cloudState is not null) await cloudState.EnsureActivationVisibleAsync(db, pluginId, payload.ServiceUrl, cancellationToken);
        if (!Settings.AllowOfflineActivation || !payload.AllowsOfflineActivation)
        {
            Count("plugin-license.offline-refused");
            throw ValidationException.For("seat", ServiceMessages.Format(ServiceMessages.LicenseReservedSeatOnlineOnly, request.Seat));
        }
        var reserved = payload.Seats!.Assigned.FirstOrDefault(s => s.Seat == request.Seat);
        if (reserved is null || reserved.InstanceId is not null)
            throw ValidationException.For("seat", $"Seat {request.Seat} is not a reserved seat of the license {payload.LicenseId} (only seats assigned to an e-mail without an installation can be activated locally).");
        var match = await accounts.MatchSeatAsync(reserved.Email, cancellationToken);
        if (!match.Matched) throw ValidationException.For("seat", $"The seat e-mail {reserved.Email} does not match an enabled account of this installation: {match.Reason}");
        var state = await LicenseSettingsStore.ReadSeatsAsync(db, payload.Subscription, cancellationToken);
        if (state.ActiveClaims.Any(c => c.Seat == request.Seat)) throw ValidationException.For("seat", $"Seat {request.Seat} is already activated on this installation.");
        if (!LicenseSeatKinds.IsPerServer(payload.Seats.Kind) && await HeldSeatAsync(payload, state, cancellationToken) is { } held)
            throw ValidationException.For("seat", $"This installation already holds seat {held.Seat} of the license (one seat per installation).");
        state.Claims.Add(new SeatClaimRecord(request.Seat, reserved.Email, Now, scope.DisplayName));
        await LicenseSettingsStore.WriteSeatsAsync(db, state, scope.DisplayName, cancellationToken);
        var instance = await identity.GetAsync(cancellationToken);
        await PluginAccess.AuditAsync(audit, scope, "plugin.license.seat-activated", pluginId, true,
            $"seat {request.Seat} of license {payload.LicenseId} (reserved for {reserved.Email}, account {match.Account}): not activated → activated locally on installation {instance}", cancellationToken);
        Count("plugin-license.activation.local");
        await RecheckAsync(payload, cancellationToken);
        return await GetAsync(pluginId, cancellationToken);
    }

    /// <summary>An activation request file for the publisher (offline installations send it by e-mail or upload it at the publisher).</summary>
    public async Task<PluginLicenseFileResult> CreateActivationRequestAsync(AccessScope scope, string pluginId, SeatActivationBody body, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var (_, payload) = await CurrentFormat2Async(pluginId, cancellationToken);
        if (cloudState is not null) await cloudState.EnsureActivationVisibleAsync(db, pluginId, payload.ServiceUrl, cancellationToken);
        EnsureOfflineAllowed(payload, "license");
        var (file, request) = await BuildRequestAsync(payload, body, SeatActivationPurposes.Activation, null, cancellationToken);
        await PluginAccess.AuditAsync(audit, scope, "plugin.license.seat-request-exported", pluginId, true,
            $"activation request {request.RequestId} for license {payload.LicenseId}, e-mail {request.Email}" + (request.Seat is { } s ? $", seat {s}" : ", any free seat") +
            (request.ReplacesReceipt is null ? "" : ", replacing a released seat (receipt attached)") +
            (request.InstallationKeyFingerprint is { } fp ? $"; signed with the installation key {PublisherKeys.FormatFingerprint(fp)}" : "; integrity hash only") +
            "; " + DescribeBinding(request.Machine, payload), cancellationToken);
        Count("plugin-license.seat-request-exported");
        if (request.ReplacesReceipt is not null) Count("plugin-license.seat-replaced");
        return new PluginLicenseFileResult($"seat-request-{Safe(payload.Subscription)}-{Safe(request.InstanceId)[..Math.Min(8, Safe(request.InstanceId).Length)]}.ciseatreq",
            "application/json", file, "Send this file to the publisher; import the seat certificate you receive.", await GetAsync(pluginId, cancellationToken));
    }

    /// <summary>Imports a seat certificate file from the publisher (offline activation only).</summary>
    public async Task<PluginLicenseInfo> ImportSeatCertificateAsync(AccessScope scope, string pluginId, byte[] content, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var (_, payload) = await CurrentFormat2Async(pluginId, cancellationToken);
        if (cloudState is not null) await cloudState.EnsureActivationVisibleAsync(db, pluginId, payload.ServiceUrl, cancellationToken);
        EnsureOfflineAllowed(payload, "certificate");
        var (info, _) = await ImportSeatCertificateAsync(scope, pluginId, content, "file", null, true, cancellationToken);
        return info;
    }

    /// <summary>
    /// Imports a seat certificate (a file, or the answer of the license service). A newer certificate replaces the older one of the same
    /// slot: the same server (server seats), the same machine (hardware-bound installation seats; other servers of the installation keep
    /// theirs), the old hardware of a transfer (<paramref name="transferredCertificate"/>), or every certificate (installation seats without
    /// hardware binding). Returns the license and the certificates it replaced.
    /// </summary>
    private async Task<(PluginLicenseInfo Info, IReadOnlyList<string> Superseded)> ImportSeatCertificateAsync(AccessScope scope, string pluginId, byte[] content, string source,
        string? transferredCertificate, bool audited, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (content.Length is 0 or > SeatFiles.MaxBytes) throw ValidationException.For("certificate", "A seat certificate has 1 byte to 16 KB.");
        var (_, payload) = await CurrentFormat2Async(pluginId, cancellationToken);
        var certificate = SeatFiles.PeekCertificate(content) ?? throw ValidationException.For("certificate", "This is not a seat certificate (.ciseat).");
        var instance = await identity.GetAsync(cancellationToken);
        var verification = await VerifyCertificateAsync(content, cancellationToken);
        if (verification == "invalid") throw ValidationException.For("certificate", "The seat certificate's signature is not valid: the file was modified.");
        if (certificate.SubscriptionId != payload.Subscription)
            throw ValidationException.For("certificate", $"The seat certificate is for the subscription {Clip(certificate.SubscriptionId)}, not for the installed license {payload.LicenseId} ({payload.Subscription}).");
        if (!certificate.PluginIds.Contains(pluginId, StringComparer.Ordinal)) throw ValidationException.For("certificate", $"The seat certificate does not cover the plugin '{pluginId}'.");
        if (!string.Equals(certificate.InstanceId, instance, StringComparison.OrdinalIgnoreCase))
            throw ValidationException.For("certificate", $"The seat certificate is for the installation {Clip(certificate.InstanceId)}; this installation is {instance}.");
        if (certificate.Seat > payload.Seats!.Count) throw ValidationException.For("certificate", $"Seat {certificate.Seat} exceeds the {payload.Seats.Count} seat(s) of the installed license.");
        if (payload.Seats.Revoked.Contains(certificate.CertificateId, StringComparer.Ordinal))
            throw ValidationException.For("certificate", "The installed license revokes this seat certificate.");
        var state = await LicenseSettingsStore.ReadSeatsAsync(db, payload.Subscription, cancellationToken);
        if (state.Certificates.Any(c => c.CertificateId == certificate.CertificateId))
        {
            if (state.ActiveCertificates.Any(c => c.CertificateId == certificate.CertificateId)) return (await GetAsync(pluginId, cancellationToken), []);
            throw ValidationException.For("certificate", "This seat certificate was deactivated on this installation; ask the publisher for a new one.");
        }
        var now = Now;
        var superseded = new List<string>();
        var hardwareBound = certificate.Machine is not null && payload.Hardware is not null;
        var here = hardwareBound ? Machine.Fingerprint(payload.Hardware!, instance) : null;
        var candidates = new List<int>();
        for (var index = 0; index < state.Certificates.Count; index++)
        {
            var record = state.Certificates[index];
            if (record.DeactivatedAt is not null || SeatFiles.PeekCertificate(Convert.FromBase64String(record.Content)) is not { } other) continue;
            var sameSlot = LicenseSeatKinds.IsPerServer(payload.Seats.Kind)
                ? other.HostFingerprint == certificate.HostFingerprint
                : !hardwareBound || other.Machine is null || other.CertificateId == transferredCertificate
                  || MachineFingerprint.Compare(other.Machine, here, payload.Hardware!.Match).Satisfied;
            if (sameSlot) candidates.Add(index);
        }
        foreach (var index in candidates)
        {
            var record = state.Certificates[index];
            state.Certificates[index] = record with { DeactivatedAt = now, DeactivatedBy = scope.DisplayName, DeactivationReason = "replaced by seat certificate " + certificate.CertificateId };
            superseded.Add(record.CertificateId);
        }
        // The seat count is enforced per installation (all its servers): never more seats in use here than the license grants.
        var inUse = state.ActiveCertificates.Select(c => SeatFiles.PeekCertificate(Convert.FromBase64String(c.Content))?.Seat ?? 0)
            .Concat(state.ActiveClaims.Select(c => c.Seat)).Append(certificate.Seat).Distinct().Count();
        if (inUse > payload.Seats.Count)
            throw ValidationException.For("certificate", $"All {payload.Seats.Count} seat(s) of the license are in use on this installation; deactivate one first.");
        state.Certificates.Add(new SeatCertificateRecord(certificate.CertificateId, Convert.ToBase64String(content), now, scope.DisplayName, source));
        await LicenseSettingsStore.WriteSeatsAsync(db, state, scope.DisplayName, cancellationToken);
        if (audited)
        {
            await PluginAccess.AuditAsync(audit, scope, "plugin.license.seat-certificate-imported", pluginId, true,
                $"seat certificate {certificate.CertificateId} ({source}): seat {certificate.Seat} of license {payload.LicenseId} for {certificate.Email} on installation {certificate.InstanceId}" +
                (certificate.HostFingerprint is { } host ? $", server {host}" : "") + $"; publisher signature {verification}; {DescribeBinding(certificate.Machine, payload)}" +
                (superseded.Count > 0 ? $"; replaces {string.Join(", ", superseded)}" : "; no seat before"), cancellationToken);
        }
        Count(source == "online" ? "plugin-license.activation.online" : "plugin-license.activation.offline");
        if (superseded.Count > 0) Count("plugin-license.seat-replaced");
        await RecheckAsync(payload, cancellationToken);
        return (await GetAsync(pluginId, cancellationToken), superseded);
    }

    /// <summary>
    /// Releases this machine's seat (or the certificate <see cref="SeatDeactivationBody.CertificateId"/>, for example one bound to old hardware),
    /// returns the signed deactivation receipt and reports it to the license service when the license names one (unless <c>online=false</c>).
    /// Releasing also works without a connection: the receipt is kept and can be sent again.
    /// </summary>
    public async Task<PluginLicenseFileResult> DeactivateSeatAsync(AccessScope scope, string pluginId, SeatDeactivationBody body, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (body.Reason is { Length: > 500 }) throw ValidationException.For("reason", "A reason has at most 500 characters.");
        var (_, payload) = await CurrentFormat2Async(pluginId, cancellationToken);
        var state = await LicenseSettingsStore.ReadSeatsAsync(db, payload.Subscription, cancellationToken);
        var instance = await identity.GetAsync(cancellationToken);
        var host = SeatBinding.CurrentHostFingerprint(instance);
        var now = Now;
        var reason = string.IsNullOrWhiteSpace(body.Reason) ? null : new string(body.Reason.Where(c => !char.IsControl(c)).ToArray()).Trim();
        // What this server holds, in the order the plugin uses it: the seat assigned in the license, a seat certificate, a local claim.
        // Releasing a seat releases every form of it on this server, so the plugin cannot fall back to another one.
        var policy = payload.Hardware;
        var here = policy is null ? null : Machine.Fingerprint(policy, instance);
        bool OnThisMachine(SeatCertificate c) => c.Machine is null || policy is null || MachineFingerprint.Compare(c.Machine, here, policy.Match).Satisfied;
        var certificates = state.Certificates.Select((c, i) => (Record: c, Index: i, File: SeatFiles.PeekCertificate(Convert.FromBase64String(c.Content))))
            .Where(x => x.Record.DeactivatedAt is null && x.File is not null && (x.File.HostFingerprint is null || x.File.HostFingerprint == host))
            .OrderByDescending(x => x.Record.ImportedAt).ToList();
        LicenseSeat? assigned = null;
        int seatNumber;
        string kind, email;
        string? certificateId = null, seatHost = null;
        if (body.CertificateId is { } wanted)
        {
            var chosen = certificates.FirstOrDefault(x => x.Record.CertificateId == wanted);
            if (chosen.File is null) throw new NotFoundException("No active seat certificate with this id is installed.");
            certificates = [chosen];
            (seatNumber, kind, email, certificateId, seatHost) = (chosen.File.Seat, "certificate", chosen.File.Email, wanted, chosen.File.HostFingerprint);
        }
        else
        {
            certificates = certificates.Where(x => OnThisMachine(x.File!)).ToList();
            assigned = payload.Seats!.Assigned.FirstOrDefault(s => string.Equals(s.InstanceId, instance, StringComparison.OrdinalIgnoreCase)
                && (s.HostFingerprint is null || s.HostFingerprint == host) && !IsReleased(state, payload, s.Seat)
                && (s.Machine is null || policy is null || MachineFingerprint.Compare(s.Machine, here, policy.Match).Satisfied));
            var claim = state.Claims.FirstOrDefault(c => c.ReleasedAt is null);
            if (assigned is not null) (seatNumber, kind, email, seatHost) = (assigned.Seat, "license", assigned.Email, assigned.HostFingerprint);
            else if (certificates.Count > 0) (seatNumber, kind, email, seatHost) = (certificates[0].File!.Seat, "certificate", certificates[0].File!.Email, certificates[0].File!.HostFingerprint);
            else if (claim is not null) (seatNumber, kind, email) = (claim.Seat, "claim", claim.Email);
            else throw ValidationException.For("seat", "This installation holds no seat of the license.");
            certificates = certificates.Where(x => x.File!.Seat == seatNumber).ToList();
            certificateId = certificates.FirstOrDefault().Record?.CertificateId;
        }
        var receiptId = "RCPT-" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant();
        var receipt = new SeatDeactivationReceipt
        {
            ReceiptId = receiptId, CertificateId = certificateId, LicenseId = payload.LicenseId, SubscriptionId = payload.Subscription, Seat = seatNumber, Email = email,
            InstanceId = instance, HostFingerprint = seatHost, DeactivatedAt = now, Reason = reason, Machine = here,
        };
        byte[] file;
        using (var key = await installationKey.LoadAsync(cancellationToken)) file = SeatFiles.CreateReceipt(receipt, key);
        var encoded = Convert.ToBase64String(file);
        foreach (var (record, index, _) in certificates)
            state.Certificates[index] = record with { DeactivatedAt = now, DeactivatedBy = scope.DisplayName, DeactivationReason = reason ?? "released", ReceiptId = receiptId, Receipt = encoded };
        if (body.CertificateId is null)
        {
            for (var i = 0; i < state.Claims.Count; i++)
                if (state.Claims[i].ReleasedAt is null && state.Claims[i].Seat == seatNumber)
                    state.Claims[i] = state.Claims[i] with { ReleasedAt = now, ReleasedBy = scope.DisplayName, ReceiptId = receiptId, Receipt = encoded };
            if (assigned is not null) state.Releases.Add(new SeatReleaseRecord(seatNumber, now, scope.DisplayName, receiptId, encoded));
        }
        await LicenseSettingsStore.WriteSeatsAsync(db, state, scope.DisplayName, cancellationToken);
        var online = body.Online ?? payload.ServiceUrl is not null;
        var message = online && payload.ServiceUrl is not null
            ? "Seat released; the seat can now be activated on another installation or machine."
            : "Seat released. Send the receipt to the publisher; the seat can then be activated on another installation.";
        if (online)
        {
            if (payload.ServiceUrl is null) message += " The license names no license service, so nothing was sent online.";
            else message += " " + await ReportReleaseOnlineAsync(payload.ServiceUrl, file, receiptId, cancellationToken);
        }
        await PluginAccess.AuditAsync(audit, scope, "plugin.license.seat-deactivated", pluginId, true,
            $"seat {receipt.Seat} of license {payload.LicenseId} ({receipt.Email}, {kind}" + (receipt.CertificateId is { } c ? $" {c}" : "") +
            $"): active → released on installation {instance}; receipt {receiptId}" + (reason is null ? "" : $"; reason: {reason}") + (online ? "; " + message : ""), cancellationToken);
        Count("plugin-license.seat-deactivated");
        await RecheckAsync(payload, cancellationToken);
        return new PluginLicenseFileResult($"seat-receipt-{receiptId}.ciseatrcpt", "application/json", file, message, await GetAsync(pluginId, cancellationToken));
    }

    /// <summary>A deactivation receipt created earlier (to send it again).</summary>
    public async Task<PluginLicenseFileResult> GetReceiptAsync(AccessScope scope, string pluginId, string receiptId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var (_, payload) = await CurrentFormat2Async(pluginId, cancellationToken);
        var state = await LicenseSettingsStore.ReadSeatsAsync(db, payload.Subscription, cancellationToken);
        var encoded = state.Certificates.FirstOrDefault(c => c.ReceiptId == receiptId)?.Receipt
                      ?? state.Claims.FirstOrDefault(c => c.ReceiptId == receiptId)?.Receipt
                      ?? state.Releases.FirstOrDefault(r => r.ReceiptId == receiptId)?.Receipt
                      ?? throw new NotFoundException("No deactivation receipt with this id exists for the installed license.");
        return new PluginLicenseFileResult($"seat-receipt-{Safe(receiptId)}.ciseatrcpt", "application/json", Convert.FromBase64String(encoded),
            "Send this receipt to the publisher.", await GetAsync(pluginId, cancellationToken));
    }

    /// <summary>
    /// Activates a seat online - the way seats are activated unless offline activation is arranged: the activation request, signed with the
    /// installation key and carrying this machine's hardware binding (component hashes only), goes to the license service the license names
    /// (<see cref="LicenseServiceClient"/>); the seat certificate that comes back is checked against the request and imported. A reserved seat is
    /// claimed by asking for its number. <see cref="SeatActivationBody.Transfer"/> moves this installation's seat that is bound to other
    /// hardware (<c>hardware-changed</c>) to this machine; the publisher counts it against the subscription's transfer limit. Every attempt is
    /// audited with its outcome (activated, refused with the service's code, no connection).
    /// </summary>
    public async Task<PluginLicenseInfo> ActivateOnlineAsync(AccessScope scope, string pluginId, SeatActivationBody body, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var (_, payload) = await CurrentFormat2Async(pluginId, cancellationToken);
        if (cloudState is not null) await cloudState.EnsureActivationVisibleAsync(db, pluginId, payload.ServiceUrl, cancellationToken);
        var action = body.Transfer ? "plugin.license.seat-transferred" : "plugin.license.seat-activated-online";
        if (payload.ServiceUrl is not { } service)
            throw ValidationException.For("license", ServiceMessages.Format(ServiceMessages.LicenseNoService, Clip(payload.LicenseId)));
        if (licenseService is null) throw ValidationException.For("license", ServiceMessages.LicenseOnlineUnavailable);
        string? previousCertificate = null;
        var seat = body.Seat;
        if (body.Transfer)
        {
            var source = await HardwareChangedSeatAsync(payload, cancellationToken)
                         ?? throw ValidationException.For("license", ServiceMessages.LicenseNoSeatToTransfer);
            (seat, previousCertificate) = (source.Seat, source.CertificateId);
        }
        var (file, request) = await BuildRequestAsync(payload, body with { Seat = seat, ReplacesReceipt = body.Transfer ? null : body.ReplacesReceipt },
            body.Transfer ? SeatActivationPurposes.HardwareTransfer : SeatActivationPurposes.Activation, previousCertificate, cancellationToken);
        var what = $"{(body.Transfer ? "hardware transfer" : "activation")} request {request.RequestId} for license {payload.LicenseId}, e-mail {request.Email}" +
                   (request.Seat is { } number ? $", seat {number}" : ", any free seat") +
                   (previousCertificate is null ? "" : $", from certificate {previousCertificate}") + $"; {DescribeBinding(request.Machine, payload)}";
        var result = await licenseService.ActivateAsync(service, file, request.RequestId, cancellationToken);
        if (result.Attempts > 1) Count("plugin-license.online.retried");
        if (result.Outcome != LicenseServiceOutcome.Succeeded)
        {
            Count(result.Outcome switch
            {
                LicenseServiceOutcome.Unreachable => "plugin-license.online.unreachable",
                LicenseServiceOutcome.Refused => "plugin-license.online.refused." + result.Code,
                _ => "plugin-license.online.invalid-answer",
            });
            await PluginAccess.AuditAsync(audit, scope, action, pluginId, false,
                $"{what}: not activated; license service {result.Host}: {result.Code}" + (result.HttpStatus is { } status ? $" (HTTP {status})" : "") +
                (result.Problem?.Detail is { } detail ? $" - {detail}" : "") + (result.Error is { } error ? $" - {error}" : "") + $"; {result.Attempts} attempt(s)",
                cancellationToken);
            throw ValidationException.For("license", OnlineFailure(result, payload));
        }
        byte[] certificate;
        try { certificate = Convert.FromBase64String(result.Value!.Certificate); }
        catch (FormatException) { certificate = []; }
        if (CertificateMismatch(certificate, request) is { } mismatch)
        {
            Count("plugin-license.online.invalid-answer");
            await PluginAccess.AuditAsync(audit, scope, action, pluginId, false,
                $"{what}: not activated; the license service {result.Host} answered with a certificate for {mismatch}", cancellationToken);
            throw ValidationException.For("license", ServiceMessages.Format(ServiceMessages.LicenseServiceInvalidAnswer, result.Host));
        }
        PluginLicenseInfo info;
        IReadOnlyList<string> superseded;
        try
        {
            (info, superseded) = await ImportSeatCertificateAsync(scope, pluginId, certificate, "online", previousCertificate, false, cancellationToken);
        }
        catch (ValidationException ex)
        {
            await PluginAccess.AuditAsync(audit, scope, action, pluginId, false,
                $"{what}: the certificate from {result.Host} was not imported: {string.Join(" ", ex.Errors.SelectMany(e => e.Value))}", cancellationToken);
            throw;
        }
        var issued = SeatFiles.PeekCertificate(certificate)!;
        if (body.Transfer) Count("plugin-license.hardware-transfer");
        CountHardware(request.Machine);
        await PluginAccess.AuditAsync(audit, scope, action, pluginId, true,
            $"{what}: {(previousCertificate is null ? (body.Transfer ? $"seat {seat} bound to other hardware" : "no seat") : $"certificate {previousCertificate} on other hardware")} → " +
            $"seat {issued.Seat} active on this machine (certificate {issued.CertificateId}, online via {result.Host}, {result.Attempts} attempt(s))" +
            (superseded.Count > 0 ? $"; replaces {string.Join(", ", superseded)}" : "") +
            (result.Value!.TransfersRemaining is { } left ? $"; {left} hardware transfer(s) left in this period" : ""), cancellationToken);
        if (result.Value.TransfersRemaining is { } remaining)
            await RecordTransfersAsync(payload.Subscription, new SeatTransferAllowance(remaining, result.Value.TransferPeriodEndsAt, Now), cancellationToken);
        return info;
    }

    /// <summary>ci_settings key of the free device moves the license service reported per subscription (<see cref="SeatTransferAllowance"/>).</summary>
    public const string TransfersKey = "plugin.license.transfers";

    /// <summary>The free device moves the license service last reported, per subscription (informational; the service decides).</summary>
    public async Task<IReadOnlyDictionary<string, SeatTransferAllowance>> GetTransfersAsync(CancellationToken cancellationToken)
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == TransfersKey, cancellationToken);
        if (row is null) return new Dictionary<string, SeatTransferAllowance>(StringComparer.Ordinal);
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, SeatTransferAllowance>>(row.Value, TransferJson)
                   ?? new Dictionary<string, SeatTransferAllowance>(StringComparer.Ordinal);
        }
        catch (System.Text.Json.JsonException) { return new Dictionary<string, SeatTransferAllowance>(StringComparer.Ordinal); }
    }

    private static readonly System.Text.Json.JsonSerializerOptions TransferJson = new(System.Text.Json.JsonSerializerDefaults.Web);

    private async Task RecordTransfersAsync(string subscription, SeatTransferAllowance allowance, CancellationToken cancellationToken)
    {
        var all = new Dictionary<string, SeatTransferAllowance>(await GetTransfersAsync(cancellationToken), StringComparer.Ordinal) { [subscription] = allowance };
        var text = System.Text.Json.JsonSerializer.Serialize(all.OrderByDescending(a => a.Value.ReportedAt).Take(200).ToDictionary(a => a.Key, a => a.Value), TransferJson);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == TransfersKey, cancellationToken);
        if (row is null) db.Settings.Add(new ContextIndex.Core.Settings.SettingEntry { Key = TransfersKey, Value = text, UpdatedBy = "system" });
        else row.Value = text;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The message of a failed online activation (localized by the UI through <see cref="ServiceMessages"/>).</summary>
    private static string OnlineFailure<T>(LicenseServiceResult<T> result, LicensePayload payload) => result.Outcome switch
    {
        LicenseServiceOutcome.Unreachable => ServiceMessages.Format(ServiceMessages.LicenseServiceUnreachable, result.Host),
        LicenseServiceOutcome.InvalidAnswer => ServiceMessages.Format(ServiceMessages.LicenseServiceInvalidAnswer, result.Host),
        _ => result.Code switch
        {
            LicenseServiceErrors.SeatUnavailable => ServiceMessages.Format(ServiceMessages.LicenseServiceSeatUnavailable, Clip(payload.LicenseId)),
            LicenseServiceErrors.TransferLimitReached => ServiceMessages.Format(ServiceMessages.LicenseServiceTransferLimit,
                result.Problem?.NextTransferAt is { } next ? next.ToString("yyyy-MM-dd HH:mm 'UTC'", System.Globalization.CultureInfo.InvariantCulture) : "later"),
            LicenseServiceErrors.LicenseRevoked or LicenseServiceErrors.LicenseExpired or LicenseServiceErrors.LicenseUnknown =>
                ServiceMessages.Format(ServiceMessages.LicenseServiceLicenseInvalid, result.Host, Clip(payload.LicenseId), result.Code),
            LicenseServiceErrors.RateLimited or LicenseServiceErrors.ServiceUnavailable or LicenseServiceErrors.InternalError =>
                ServiceMessages.Format(ServiceMessages.LicenseServiceUnavailable, result.Host, result.Code),
            _ => ServiceMessages.Format(ServiceMessages.LicenseServiceRefused, result.Host, result.Code, Clip(result.Problem?.Detail ?? result.Problem?.Title ?? result.Code)),
        },
    };

    /// <summary>Why a certificate from the license service does not answer <paramref name="request"/>, or null.</summary>
    internal static string? CertificateMismatch(byte[] certificate, SeatActivationRequest request)
    {
        var issued = certificate.Length == 0 ? null : SeatFiles.PeekCertificate(certificate);
        if (issued is null) return "nothing readable (not a seat certificate)";
        if (!string.Equals(issued.RequestId, request.RequestId, StringComparison.Ordinal)) return "another request";
        if (!string.Equals(issued.InstanceId, request.InstanceId, StringComparison.OrdinalIgnoreCase)) return "another installation";
        if (!string.Equals(issued.SubscriptionId, request.SubscriptionId, StringComparison.Ordinal)) return "another subscription";
        if (!string.Equals(issued.Email, request.Email, StringComparison.OrdinalIgnoreCase)) return "another e-mail";
        if (!string.Equals(issued.HostFingerprint, request.HostFingerprint, StringComparison.OrdinalIgnoreCase)) return "another server";
        if (!MachineFingerprint.SameBinding(issued.Machine, request.Machine)) return "another hardware binding";
        if (request.Seat is { } wanted && issued.Seat != wanted) return "another seat";
        return null;
    }

    /// <summary>
    /// The seat of this installation that is bound to other hardware (the newest such certificate, else a license-assigned seat), when this
    /// machine holds no hardware-matching seat; null otherwise.
    /// </summary>
    private async Task<(int Seat, string? CertificateId)?> HardwareChangedSeatAsync(LicensePayload payload, CancellationToken cancellationToken)
    {
        if (payload.Hardware is not { } policy) return null;
        var instance = await identity.GetAsync(cancellationToken);
        var host = SeatBinding.CurrentHostFingerprint(instance);
        var here = Machine.Fingerprint(policy, instance);
        var state = await LicenseSettingsStore.ReadSeatsAsync(db, payload.Subscription, cancellationToken);
        bool Mine(string? instanceId, string? hostFingerprint) =>
            string.Equals(instanceId, instance, StringComparison.OrdinalIgnoreCase) && (hostFingerprint is null || hostFingerprint == host);
        bool Here(IReadOnlyDictionary<string, string>? bound) => bound is null || MachineFingerprint.Compare(bound, here, policy.Match).Satisfied;
        var certificates = state.ActiveCertificates.OrderByDescending(c => c.ImportedAt).Select(c => SeatFiles.PeekCertificate(Convert.FromBase64String(c.Content)))
            .OfType<SeatCertificate>().Where(c => Mine(c.InstanceId, c.HostFingerprint) && !payload.Seats!.Revoked.Contains(c.CertificateId, StringComparer.Ordinal)).ToList();
        var assigned = payload.Seats!.Assigned.Where(s => Mine(s.InstanceId, s.HostFingerprint) && !IsReleased(state, payload, s.Seat)).ToList();
        if (certificates.Any(c => Here(c.Machine)) || assigned.Any(s => Here(s.Machine))) return null;
        if (certificates.FirstOrDefault(c => c.Machine is not null) is { } old) return (old.Seat, old.CertificateId);
        if (assigned.FirstOrDefault(s => s.Machine is not null) is { } licensed) return (licensed.Seat, null);
        return null;
    }

    /// <summary>The hardware binding for audit entries: component names and the k of k-of-n, never hashes or values.</summary>
    private static string DescribeBinding(IReadOnlyDictionary<string, string>? machine, LicensePayload payload) => machine is null
        ? "no hardware binding"
        : $"hardware binding: {machine.Count} component(s) ({string.Join(", ", machine.Keys.Order(StringComparer.Ordinal))}), {Math.Min(payload.Hardware?.Match ?? LicenseHardwarePolicy.DefaultMatch, machine.Count)} must match";

    /// <summary>Anonymous meters of the hardware binding: how many components, container, virtual machine.</summary>
    private void CountHardware(IReadOnlyDictionary<string, string>? binding)
    {
        if (binding is null) return;
        Count($"plugin-license.hardware.components-{Math.Clamp(binding.Count, 1, 4)}");
        var identityHere = Machine;
        if (identityHere.InContainer) Count("plugin-license.hardware.container");
        if (identityHere.IsVirtualMachine) Count("plugin-license.hardware.virtual-machine");
    }

    // ------------------------------------------------------------------------------------------------ settings

    public async Task<PluginLicenseSettings> GetSettingsAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var options = await LicenseSettingsStore.ReadOptionsAsync(db, cancellationToken);
        var admins = await (from ur in db.UserRoles.AsNoTracking() join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                            where r.Name == Roles.Administrator select ur.UserId).ToListAsync(cancellationToken);
        var users = await db.Users.AsNoTracking().Where(u => u.IsEnabled).OrderBy(u => u.UserName).Take(500).ToListAsync(cancellationToken);
        return new PluginLicenseSettings(options, users.Select(u => new PluginLicenseAccountChoice(u.Id,
            string.IsNullOrWhiteSpace(u.DisplayName) ? u.UserName ?? u.Id : u.DisplayName, u.Email, admins.Contains(u.Id))).ToList(), Settings.AllowOfflineActivation);
    }

    public async Task<PluginLicenseSettings> SetSettingsAsync(AccessScope scope, PluginLicenseOptions options, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (options.ExpiryWarningDays is < 1 or > 365) throw ValidationException.For("expiryWarningDays", "Between 1 and 365 days.");
        if (!LicenseEmailRules.All.Contains(options.EmailRule)) throw ValidationException.For("emailRule", "Use any-administrator or specific-user.");
        if (options.EmailRule == LicenseEmailRules.SpecificUser)
        {
            if (string.IsNullOrEmpty(options.UserId) || !await db.Users.AnyAsync(u => u.Id == options.UserId && u.IsEnabled, cancellationToken))
                throw ValidationException.For("userId", "Choose an enabled account.");
        }
        else options = options with { UserId = null };
        var old = await LicenseSettingsStore.ReadOptionsAsync(db, cancellationToken);
        if (old != options)
        {
            await LicenseSettingsStore.WriteOptionsAsync(db, options, scope.DisplayName, cancellationToken);
            await PluginAccess.AuditAsync(audit, scope, "plugin.license.settings-changed", "license settings", true,
                $"expiry warning {old.ExpiryWarningDays} → {options.ExpiryWarningDays} day(s); e-mail rule {old.EmailRule}{(old.UserId is null ? "" : " (" + old.UserId + ")")} → " +
                $"{options.EmailRule}{(options.UserId is null ? "" : " (" + options.UserId + ")")}", cancellationToken);
            Count("plugin-license.settings-changed");
            foreach (var id in await db.PluginLicenses.AsNoTracking().Where(l => l.RemovedAt == null).Select(l => l.PluginId).Distinct().ToListAsync(cancellationToken))
                await runtime.RunLicenseCheckAsync(id, cancellationToken);
        }
        return await GetSettingsAsync(scope, cancellationToken);
    }

    // ------------------------------------------------------------------------------------------------ evaluation

    /// <summary>
    /// The host's verdict on the installed licence of a free plugin (<see cref="PluginRuntime.FreeLicensesEnforced"/>): the full verification of
    /// the licence bundle - signature with the trusted and cloud keys, expiry plus grace, this machine's seat and hardware, the account match and
    /// the tamper-evident clock - the same rules a paid plugin's licence guard applies offline. Missing without a licence.
    /// </summary>
    public async Task<PluginLicenseStatus> EvaluateHostAsync(string pluginId, CancellationToken cancellationToken)
    {
        var info = await GetAsync(pluginId, cancellationToken);
        var now = Now;
        if (!info.Installed) return new PluginLicenseStatus(PluginLicenseStates.Missing, "No licence is installed for this free plugin.", now);
        var state = info.HostState ?? PluginLicenseStates.Invalid;
        var message = info.HostState is null ? "The licence is not signed by a trusted key (the ContextIndex Cloud's licence key or a trusted publisher key)." : info.HostMessage;
        var grace = info.Details?.GraceDays ?? 0;
        return new PluginLicenseStatus(state, message, now, info.LicenseId, info.Licensee, info.ExpiresAt,
            info.ExpiresAt is { } expires && grace > 0 ? expires.AddDays(grace) : null, info.BoundInstanceId, info.Features);
    }

    private async Task<PluginLicenseInfo> DescribeAsync(string pluginId, PluginLicenseFile? row, PluginLicenseOptions options, CancellationToken cancellationToken)
    {
        // What the plugin itself reported (the host's verdict on a free plugin's licence is HostState below).
        var status = runtime.ReportedLicenseStatus(pluginId);
        var licensed = runtime.HasLicenseCheck(pluginId);
        if (row is null)
            return new PluginLicenseInfo(false, licensed, null, null, null, null, null, null, null, null, [], null, status,
                status?.State ?? PluginLicenseStates.Missing, null, options.ExpiryWarningDays);
        var bytes = Encoding.UTF8.GetBytes(row.Content);
        var (document, payload) = LicenseVerifier.Peek(bytes);
        var now = Now;
        var recorded = await LatestRecordedTimeAsync(db, cancellationToken);
        var effective = recorded is { } mark && mark > now ? mark : now;
        var instance = await identity.GetAsync(cancellationToken);
        var hostFingerprint = SeatBinding.CurrentHostFingerprint(instance);
        string? hostSignature = null, hostState = null, hostMessage = null;
        LicenseVerifier? verifier = null;
        LicenseSeatState? seatState = null;
        LicenseBundle? bundle = null;
        PluginLicenseAccountInfo? account = null;
        if (payload is { IsFormat2: true, Seats: not null, Customer: not null })
        {
            seatState = await LicenseSettingsStore.ReadSeatsAsync(db, payload.Subscription, cancellationToken);
            (bundle, account) = await BundleAsync(bytes, payload, seatState, options, cancellationToken);
        }
        if (document is not null)
        {
            var lookup = await LicenseKeysAsync(cancellationToken);
            var key = lookup(document.KeyFingerprint ?? "");
            if (key is null) hostSignature = "unknown";
            else
            {
                verifier = new LicenseVerifier(Convert.ToBase64String(key.SubjectPublicKeyInfo));
                var signatureCheck = verifier.Verify(bytes, pluginId, payload?.InstanceId, now, new LicenseVerificationOptions { RequireAccountMatch = false });
                hostSignature = signatureCheck.State is PluginLicenseStates.Invalid or PluginLicenseStates.SignatureInvalid ? "invalid" : "trusted";
                var check = verifier.Verify(bundle?.ToBytes() ?? bytes, pluginId, instance, effective, VerificationOptions(hostFingerprint));
                (hostState, hostMessage) = (check.State, check.Message);
                if (recorded is { } evidence && now + ClockTolerance < evidence)
                    (hostState, hostMessage) = (PluginLicenseStates.TamperingSuspected,
                        $"The system clock ({now:u}) is behind the newest time ContextIndex recorded ({evidence:u}): the clock was turned back.");
            }
        }
        PluginLicenseDetails? details = null;
        if (payload is not null && seatState is not null && account is not null)
            details = await DetailsAsync(payload, seatState, account, instance, hostFingerprint, bundle, verifier, effective, cancellationToken);
        var state = status?.State ?? hostState ?? PluginLicenseLifecycle.Unchecked;
        int? daysLeft = payload?.ExpiresAt is { } expires ? (int)Math.Ceiling((expires - effective).TotalDays) : null;
        var warningDays = AutoRenewed(payload) ? Math.Min(AutoRenewedWarningDays, options.ExpiryWarningDays) : options.ExpiryWarningDays;
        var lifecycle = state == PluginLicenseStates.Valid && daysLeft is { } left && left <= warningDays ? PluginLicenseLifecycle.ExpiringSoon : state;
        var bound = payload?.InstanceId ?? (details?.Seats.ThisSeat is null ? null : instance);
        return new PluginLicenseInfo(true, licensed, row.FileName, row.Sha256, row.UploadedAt, row.UploadedBy, row.LicenseId, row.Licensee, row.ExpiresAt,
            bound, payload?.Features ?? [], hostSignature, status, lifecycle, daysLeft, warningDays, document?.FormatVersion ?? 1, details, hostState, hostMessage);
    }

    private async Task<PluginLicenseDetails> DetailsAsync(LicensePayload payload, LicenseSeatState state, PluginLicenseAccountInfo account, string instance, string hostFingerprint,
        LicenseBundle? bundle, LicenseVerifier? verifier, DateTimeOffset effective, CancellationToken cancellationToken)
    {
        var seats = payload.Seats!;
        var certificates = new List<PluginSeatCertificateInfo>();
        foreach (var record in state.Certificates.OrderByDescending(c => c.ImportedAt))
        {
            var bytes = Convert.FromBase64String(record.Content);
            var certificate = SeatFiles.PeekCertificate(bytes);
            if (certificate is null) continue;
            var verification = await VerifyCertificateAsync(bytes, cancellationToken);
            certificates.Add(new PluginSeatCertificateInfo(record.CertificateId, certificate.Seat, certificate.Email, certificate.InstanceId, certificate.HostFingerprint, record.Source,
                record.ImportedAt, record.ImportedBy, record.DeactivatedAt, record.DeactivatedBy, record.DeactivationReason, record.ReceiptId, verification,
                certificate.HostFingerprint is null || certificate.HostFingerprint == hostFingerprint,
                certificate.Machine is null || payload.Hardware is null ? null
                    : MachineFingerprint.Compare(certificate.Machine, Machine.Fingerprint(payload.Hardware, instance), payload.Hardware.Match).Satisfied));
        }
        var receipts = state.Certificates.Where(c => c.ReceiptId is not null).Select(c => new PluginSeatReceiptInfo(c.ReceiptId!, SeatOf(c), "certificate", c.DeactivatedAt!.Value, c.DeactivatedBy ?? ""))
            .Concat(state.Claims.Where(c => c.ReceiptId is not null).Select(c => new PluginSeatReceiptInfo(c.ReceiptId!, c.Seat, "claim", c.ReleasedAt!.Value, c.ReleasedBy ?? "")))
            .Concat(state.Releases.Select(r => new PluginSeatReceiptInfo(r.ReceiptId, r.Seat, "license", r.ReleasedAt, r.ReleasedBy)))
            .GroupBy(r => r.ReceiptId, StringComparer.Ordinal).Select(g => g.First())
            .OrderByDescending(r => r.ReleasedAt).ToList();
        PluginSeatInfo? thisSeat;
        PluginLicenseHardwareInfo? hardware = null;
        if (verifier is not null && bundle is not null)
        {
            var check = verifier.Verify(bundle.ToBytes(), payload.PluginId, instance, effective, VerificationOptions(hostFingerprint, requireAccountMatch: false));
            thisSeat = check.Seat is { } seat ? new PluginSeatInfo(seat.Seat, seat.Email, seat.Source, seat.CertificateId, seat.Since) : null;
            if (payload.Hardware is { } bound)
            {
                var match = check.Seat?.Hardware ?? check.Hardware;
                hardware = new PluginLicenseHardwareInfo(bound.Match, Machine.Components, Machine.InContainer, Machine.IsVirtualMachine, match?.Matched, match?.Bound,
                    check.State == PluginLicenseStates.HardwareChanged, check.HardwareSeat?.Seat);
            }
        }
        else
        {
            // Without a trusted publisher key the host cannot verify certificates; it shows what the files say.
            thisSeat = await HeldSeatAsync(payload, state, cancellationToken);
            if (payload.Hardware is { } bound)
            {
                var changed = await HardwareChangedSeatAsync(payload, cancellationToken);
                hardware = new PluginLicenseHardwareInfo(bound.Match, Machine.Components, Machine.InContainer, Machine.IsVirtualMachine, null, null, changed is not null, changed?.Seat);
            }
        }
        var assigned = seats.Assigned.OrderBy(s => s.Seat).Select(s => new PluginSeatAssignmentInfo(s.Seat, s.Email, s.InstanceId,
            string.Equals(s.InstanceId, instance, StringComparison.OrdinalIgnoreCase) || (s.InstanceId is null && state.ActiveClaims.Any(c => c.Seat == s.Seat)),
            s.InstanceId is null,
            s.InstanceId is not null ? string.Equals(s.InstanceId, instance, StringComparison.OrdinalIgnoreCase) && IsReleased(state, payload, s.Seat)
                : state.Claims.Any(c => c.Seat == s.Seat && c.ReleasedAt is not null) && !state.ActiveClaims.Any(c => c.Seat == s.Seat),
            s.AssignedAt)).ToList();
        return new PluginLicenseDetails(payload.Customer!, payload.CoveredPluginIds, payload.Edition, payload.Subscription, payload.PreviousLicenseId, payload.IssuedAt,
            payload.NotBefore, payload.GraceDays, payload.ServiceUrl, payload.PublisherKeyFingerprint,
            new PluginLicenseSeatsInfo(seats.Count, seats.Kind, instance, hostFingerprint, thisSeat, assigned, certificates,
                state.Claims.OrderByDescending(c => c.ClaimedAt).Select(c => new PluginSeatClaimInfo(c.Seat, c.Email, c.ClaimedAt, c.ClaimedBy, c.ReleasedAt, c.ReceiptId)).ToList(),
                receipts),
            account,
            new PluginLicenseActivationInfo(payload.ServiceUrl is null ? null : Host(payload.ServiceUrl), Settings.AllowOfflineActivation, payload.AllowsOfflineActivation),
            hardware, payload.NonCommercial, payload.UserSeats, AutoRenewed(payload));
    }

    private static int SeatOf(SeatCertificateRecord record) => SeatFiles.PeekCertificate(Convert.FromBase64String(record.Content))?.Seat ?? 0;

    /// <summary>The seat this installation holds according to the files (not verified): an assignment, an active certificate or an active claim.</summary>
    private async Task<PluginSeatInfo?> HeldSeatAsync(LicensePayload payload, LicenseSeatState state, CancellationToken cancellationToken)
    {
        var instance = await identity.GetAsync(cancellationToken);
        var host = SeatBinding.CurrentHostFingerprint(instance);
        var assigned = payload.Seats!.Assigned.FirstOrDefault(s => string.Equals(s.InstanceId, instance, StringComparison.OrdinalIgnoreCase)
            && (s.HostFingerprint is null || s.HostFingerprint == host) && !IsReleased(state, payload, s.Seat));
        if (assigned is not null) return new PluginSeatInfo(assigned.Seat, assigned.Email, "license", null, assigned.AssignedAt);
        foreach (var record in state.ActiveCertificates.OrderByDescending(c => c.ImportedAt))
            if (SeatFiles.PeekCertificate(Convert.FromBase64String(record.Content)) is { } c && string.Equals(c.InstanceId, instance, StringComparison.OrdinalIgnoreCase)
                && (c.HostFingerprint is null || c.HostFingerprint == host))
                return new PluginSeatInfo(c.Seat, c.Email, "certificate", c.CertificateId, c.IssuedAt);
        return state.ActiveClaims.FirstOrDefault() is { } claim ? new PluginSeatInfo(claim.Seat, claim.Email, "claim", null, claim.ClaimedAt) : null;
    }

    /// <summary>A seat the license assigns to this installation counts as released when a release was recorded after the license was issued.</summary>
    private static bool IsReleased(LicenseSeatState state, LicensePayload payload, int seat) =>
        state.Releases.Any(r => r.Seat == seat && r.ReleasedAt >= payload.IssuedAt);

    private async Task<(LicenseBundle Bundle, PluginLicenseAccountInfo Account)> BundleAsync(byte[] license, LicensePayload payload, LicenseSeatState state,
        PluginLicenseOptions options, CancellationToken cancellationToken)
    {
        var customer = await accounts.MatchCustomerAsync(payload.Customer!.Email, options, cancellationToken);
        var emails = payload.Seats!.Assigned.Select(s => s.Email)
            .Concat(state.ActiveCertificates.Select(c => SeatFiles.PeekCertificate(Convert.FromBase64String(c.Content))?.Email).OfType<string>())
            .Concat(state.ActiveClaims.Select(c => c.Email))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(200).ToList();
        var seatEmails = new List<PluginSeatEmailInfo>();
        foreach (var email in emails)
        {
            var match = await MatchSeatAsync(payload, email, cancellationToken);
            seatEmails.Add(new PluginSeatEmailInfo(email, match.Matched, match.Account, match.Reason));
        }
        var bundle = new LicenseBundle
        {
            LicenseBytes = license,
            SeatCertificateBytes = state.ActiveCertificates.Select(c => Convert.FromBase64String(c.Content)).Take(16).ToList(),
            Claims = state.ActiveClaims.Select(c => new LicenseSeatClaim(c.Seat, c.Email, c.ClaimedAt)).ToList(),
            ReleasedSeats = state.Releases.Where(r => r.ReleasedAt >= payload.IssuedAt).Select(r => r.Seat).Distinct().ToList(),
            ReleasedCertificates = state.Certificates.Where(c => c.DeactivatedAt is not null).Select(c => c.CertificateId).ToList(),
            Account = new LicenseAccountConfirmation(accounts.Id, payload.Customer.Email, customer.Matched,
                seatEmails.Where(e => e.Matched).Select(e => e.Email).ToList(), options.EmailRule),
            // The plugin reads the hardware itself; the host only adds the data folder's instance key (containers, virtual machines).
            MachineKey = payload.Hardware is null ? null : machine?.InstanceKey,
        };
        return (bundle, new PluginLicenseAccountInfo(accounts.Id, options.EmailRule, payload.Customer.Email, customer.Matched, customer.Account, customer.Reason, seatEmails));
    }

    /// <summary>
    /// Matches a seat e-mail: an enabled account of this installation. A free licence issued to this installation without an account (edition Free
    /// or Personal with the placeholder customer e-mail of the cloud contract) has its seat activated for that placeholder: it matches for this
    /// licence only, confirmed by the installation itself through its hardware-bound seat certificate (like the customer e-mail). A free-plugin
    /// licence (edition Free) issued to the account this installation is linked to may have its seat activated for that account's e-mail, also
    /// when no account of this installation has it (a linked installation always gets its free licence in the account's name).
    /// </summary>
    private async Task<LicenseAccountMatch> MatchSeatAsync(LicensePayload payload, string email, CancellationToken cancellationToken)
    {
        var customerEmail = string.Equals(email.Trim(), payload.Customer?.Email?.Trim(), StringComparison.OrdinalIgnoreCase);
        if (payload.Edition is LicenseEditions.Free or LicenseEditions.Personal && LicenseEditions.IsAnonymousPersonalEmail(email) && customerEmail)
            return new LicenseAccountMatch(true, "this installation",
                "The placeholder e-mail of a free licence issued to this installation without an account (confirmed by this installation's seat).");
        var match = await accounts.MatchSeatAsync(email, cancellationToken);
        if (match.Matched || payload.Edition != LicenseEditions.Free || !customerEmail) return match;
        var customer = await accounts.MatchCustomerAsync(email, await LicenseSettingsStore.ReadOptionsAsync(db, cancellationToken), cancellationToken);
        return customer.Matched ? customer : match;
    }

    private async Task<(byte[] File, SeatActivationRequest Request)> BuildRequestAsync(LicensePayload payload, SeatActivationBody body, string purpose,
        string? previousCertificateId, CancellationToken cancellationToken)
    {
        var email = body.Email?.Trim() ?? "";
        if (email.Length is 0 or > 254 || !email.Contains('@', StringComparison.Ordinal)) throw ValidationException.For("email", "Enter the e-mail of the person the seat is for.");
        var match = await MatchSeatAsync(payload, email, cancellationToken);
        if (!match.Matched) throw ValidationException.For("email", $"The e-mail {email} does not match an enabled account of this installation: {match.Reason}");
        if (body.Seat is { } seat && (seat < 1 || seat > payload.Seats!.Count)) throw ValidationException.For("seat", $"Choose a seat between 1 and {payload.Seats!.Count}.");
        if (body.ReplacesReceipt is { } attached)
        {
            byte[] receiptBytes;
            try { receiptBytes = Convert.FromBase64String(attached); }
            catch (FormatException) { throw ValidationException.For("replacesReceipt", "The receipt is not Base64."); }
            var receipt = SeatFiles.ReadReceipt(receiptBytes);
            if (!receipt.Valid || receipt.Payload is null) throw ValidationException.For("replacesReceipt", receipt.Message);
            if (receipt.Payload.SubscriptionId != payload.Subscription) throw ValidationException.For("replacesReceipt", "The receipt is for another license.");
        }
        var instance = await identity.GetAsync(cancellationToken);
        var request = new SeatActivationRequest
        {
            BuildAttestation = (build ?? runtime.Build).Attestation,
            RequestId = "REQ-" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
            LicenseId = payload.LicenseId,
            SubscriptionId = payload.Subscription,
            PluginIds = payload.CoveredPluginIds,
            InstanceId = instance,
            HostFingerprint = LicenseSeatKinds.IsPerServer(payload.Seats!.Kind) ? SeatBinding.CurrentHostFingerprint(instance) : null,
            Email = email,
            Seat = body.Seat,
            RequestedAt = Now,
            ProductVersion = PluginAccess.Limit(Clip(Core.Versioning.ProductInfo.Current.Version), 64),
            ReplacesReceipt = body.ReplacesReceipt,
            // Component hashes of this machine (salted per license and installation, slow to derive); never the hardware values.
            Machine = payload.Hardware is { } policy ? Machine.Fingerprint(policy, instance) : null,
            Purpose = purpose,
            PreviousCertificateId = previousCertificateId,
        };
        using var key = await installationKey.LoadAsync(cancellationToken);
        var file = SeatFiles.CreateRequest(request, key);
        return (file, SeatFiles.ReadRequest(file).Payload!);
    }

    private async Task<string> VerifyCertificateAsync(byte[] certificate, CancellationToken cancellationToken)
    {
        var lookup = await LicenseKeysAsync(cancellationToken);
        var check = SeatFiles.VerifyCertificate(certificate, fingerprint => lookup(fingerprint)?.SubjectPublicKeyInfo);
        if (check.Valid) return "trusted";
        var document = SeatFiles.PeekCertificate(certificate);
        return document is not null && check.Integrity == "none" && lookup(document.PublisherKeyFingerprint) is null && check.Message.Contains("not accepted", StringComparison.Ordinal)
            ? "unknown"
            : "invalid";
    }

    private async Task<string> ReportReleaseOnlineAsync(string service, byte[] receipt, string receiptId, CancellationToken cancellationToken)
    {
        if (licenseService is null) return "Online reporting is not available in this process; send the receipt yourself.";
        var result = await licenseService.DeactivateAsync(service, receipt, receiptId, cancellationToken);
        Count(result.Outcome == LicenseServiceOutcome.Succeeded ? "plugin-license.release.online" : "plugin-license.release.online-failed");
        return result.Outcome switch
        {
            LicenseServiceOutcome.Succeeded => $"The license service at {result.Host} confirmed the release.",
            LicenseServiceOutcome.Refused => $"The license service at {result.Host} refused the receipt ({result.Code}); send the receipt to the publisher yourself.",
            LicenseServiceOutcome.Unreachable => $"The license service at {result.Host} cannot be reached ({result.Error}); send the receipt to the publisher yourself.",
            _ => $"The license service at {result.Host} sent no valid answer; send the receipt to the publisher yourself.",
        };
    }

    private async Task RecheckAsync(LicensePayload payload, CancellationToken cancellationToken)
    {
        foreach (var id in payload.CoveredPluginIds) await runtime.RunLicenseCheckAsync(id, cancellationToken);
    }

    private async Task<PluginLicenseFile?> CurrentRowAsync(string pluginId, CancellationToken cancellationToken) =>
        await db.PluginLicenses.AsNoTracking().Where(l => l.PluginId == pluginId && l.RemovedAt == null).OrderByDescending(l => l.UploadedAt).FirstOrDefaultAsync(cancellationToken);

    private async Task<(PluginLicenseFile Row, LicensePayload Payload)> CurrentFormat2Async(string pluginId, CancellationToken cancellationToken)
    {
        ValidatePluginId(pluginId);
        var row = await CurrentRowAsync(pluginId, cancellationToken) ?? throw new NotFoundException("No license is installed for this plugin.");
        var (_, payload) = LicenseVerifier.Peek(Encoding.UTF8.GetBytes(row.Content));
        if (payload is not { IsFormat2: true, Seats: not null, Customer: not null })
            throw ValidationException.For("license", "Seats need a license in format 2; this plugin's license is in format 1 (bound to one installation).");
        return (row, payload);
    }

    /// <summary>The newest timestamp of the management database (audit log, index runs): evidence against a clock turned back.</summary>
    internal static async Task<DateTimeOffset?> LatestRecordedTimeAsync(ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        var audit = await db.AuditEvents.AsNoTracking().OrderByDescending(a => a.Timestamp).Select(a => (DateTimeOffset?)a.Timestamp).FirstOrDefaultAsync(cancellationToken);
        var run = await db.IndexRuns.AsNoTracking().OrderByDescending(r => r.QueuedAt).Select(r => (DateTimeOffset?)r.QueuedAt).FirstOrDefaultAsync(cancellationToken);
        var finished = await db.IndexRuns.AsNoTracking().Where(r => r.FinishedAt != null).OrderByDescending(r => r.FinishedAt).Select(r => r.FinishedAt).FirstOrDefaultAsync(cancellationToken);
        return new[] { audit, run, finished }.Max();
    }

    private static string Host(string service) => Uri.TryCreate(service, UriKind.Absolute, out var uri) ? uri.Host : "the license service";

    private void Count(string name) => usage?.Count(FeatureUsageKeys.Feature, name);

    private static string Describe(LicensePayload payload) =>
        $"license {Clip(payload.LicenseId)} for {Clip(payload.Licensee)}" + (payload.ExpiresAt is { } until ? $" (expires {until:u}" : " (perpetual") +
        (payload.Seats is { } seats ? $", {seats.Count} {seats.Kind} seat(s)" : "") + ")";

    private static string Safe(string value)
    {
        var text = new string(value.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_').ToArray());
        return text.Length == 0 ? "license" : text.Length > 40 ? text[..40] : text;
    }

    private static void ValidatePluginId(string pluginId)
    {
        if (pluginId is null || pluginId.Length > 100 || !PluginIdPattern().IsMatch(pluginId))
            throw ValidationException.For("pluginId", "A plugin id has 1-100 lower-case letters and digits separated by '.' or '-'.");
    }

    private static string? CleanName(string? fileName)
    {
        var name = new string(Path.GetFileName(fileName ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return name.Length == 0 ? null : name.Length > 256 ? name[..256] : name;
    }

    private static string Clip(string? value)
    {
        var text = new string((value ?? "").Where(c => !char.IsControl(c)).ToArray());
        return text.Length > 200 ? text[..200] : text;
    }

    [GeneratedRegex("^[a-z0-9]+([.-][a-z0-9]+)*$")]
    private static partial Regex PluginIdPattern();
}

/// <summary>One installed license (the Licenses section and the CLI list).</summary>
public sealed record PluginLicenseEntry(string PluginId, PluginLicenseInfo License);

/// <summary>
/// The anonymous usage meters of plugin licensing (feature keys <c>plugin-license.*</c>): counts and buckets only - never e-mails,
/// names, license, seat, certificate or installation ids.
/// </summary>
public static class LicenseUsage
{
    /// <summary>Seat count bucket: <c>1</c>, <c>2-5</c>, <c>6-20</c>, <c>21-plus</c>.</summary>
    public static string SeatsBucket(int seats) => seats switch { <= 1 => "1", <= 5 => "2-5", <= 20 => "6-20", _ => "21-plus" };

    /// <summary>Days-to-expiry bucket: <c>perpetual</c>, <c>expired</c>, <c>0-7</c>, <c>8-30</c>, <c>31-90</c>, <c>91-plus</c>.</summary>
    public static string ExpiryBucket(int? daysLeft) => daysLeft switch
    {
        null => "perpetual",
        < 0 => "expired",
        <= 7 => "0-7",
        <= 30 => "8-30",
        <= 90 => "31-90",
        _ => "91-plus",
    };

    /// <summary>State bucket of the daily snapshot: valid, expiring-soon, grace, expired, mismatch (seat or e-mail), hardware-changed, tampered, invalid, other.</summary>
    public static string StateBucket(string? lifecycle) => lifecycle switch
    {
        PluginLicenseStates.Valid => "valid",
        PluginLicenseLifecycle.ExpiringSoon => "expiring-soon",
        PluginLicenseStates.Grace => "grace",
        PluginLicenseStates.Expired => "expired",
        PluginLicenseStates.SeatNotActivated or PluginLicenseStates.EmailMismatch or PluginLicenseStates.WrongInstance => "mismatch",
        PluginLicenseStates.HardwareChanged => "hardware-changed",
        PluginLicenseStates.TamperingSuspected => "tampered",
        PluginLicenseStates.Invalid or PluginLicenseStates.SignatureInvalid => "invalid",
        _ => "other",
    };
}
