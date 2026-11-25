using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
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

/// <summary>Lifecycle states shown on the administration page beyond <see cref="PluginLicenseStates"/>.</summary>
public static class PluginLicenseLifecycle
{
    /// <summary>Valid, and the expiry is within the configured warning period.</summary>
    public const string ExpiringSoon = "expiring-soon";
    /// <summary>A license file is installed but neither the plugin nor the host has evaluated it yet.</summary>
    public const string Unchecked = "unchecked";
}

/// <summary>The format-2 contents of a license and this installation's seat.</summary>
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
    PluginLicenseAccountInfo Account);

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
public sealed record PluginSeatCertificateInfo(string CertificateId, int Seat, string Email, string InstanceId, string? HostFingerprint, string Source,
    DateTimeOffset ImportedAt, string ImportedBy, DateTimeOffset? DeactivatedAt, string? DeactivatedBy, string? DeactivationReason, string? ReceiptId,
    string Verification, bool ThisServer);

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
public sealed record SeatActivationBody(string Email, int? Seat = null, string? ReplacesReceipt = null);

/// <param name="CertificateId">A specific seat certificate (server seats); null = the seat this server uses.</param>
/// <param name="Online">Also report the release to the publisher's license service (when the license names one).</param>
public sealed record SeatDeactivationBody(string? CertificateId = null, string? Reason = null, bool Online = false);

/// <summary>The license settings (<see cref="PluginLicenseOptions"/>) with the accounts the specific-user rule can choose from.</summary>
public sealed record PluginLicenseSettings(PluginLicenseOptions Options, IReadOnlyList<PluginLicenseAccountChoice> Accounts);

public sealed record PluginLicenseAccountChoice(string UserId, string Name, string? Email, bool Administrator);

/// <summary>
/// License files of plugins: administrators upload, renew and remove them (audited); the host stores them in the management database
/// and hands them to the plugin (<see cref="IPluginHost.ReadLicenseFileAsync"/>), which verifies them with its embedded publisher key.
/// Format-2 licenses add seats (assigned in the license, reserved seats activated locally, or seat certificates the publisher signs
/// for an activation request), the account match of the license and seat e-mails, and renewals that apply without reinstalling.
/// After each change the plugins concerned are asked to re-evaluate their license.
/// </summary>
public sealed partial class PluginLicenseService(ContextIndexDbContext db, PluginRuntime runtime, PluginTrustStore trust, IAuditLog audit,
    InstanceIdentity identity, InstallationKey installationKey, ILicenseAccountProvider accounts, IHttpClientFactory? httpClients = null,
    FeatureUsageCounters? usage = null, TimeProvider? time = null)
{
    /// <summary>Named HTTP client for the publisher's license service (explicit administrator actions only).</summary>
    public const string HttpClientName = "plugin-license-service";
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromHours(1);

    private DateTimeOffset Now => (time ?? TimeProvider.System).GetUtcNow();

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
        var reserved = payload.Seats!.Assigned.FirstOrDefault(s => s.Seat == request.Seat);
        if (reserved is null || reserved.InstanceId is not null)
            throw ValidationException.For("seat", $"Seat {request.Seat} is not a reserved seat of the license {payload.LicenseId} (only seats assigned to an e-mail without an installation can be activated locally).");
        var match = await accounts.MatchSeatAsync(reserved.Email, cancellationToken);
        if (!match.Matched) throw ValidationException.For("seat", $"The seat e-mail {reserved.Email} does not match an enabled account of this installation: {match.Reason}");
        var state = await LicenseSettingsStore.ReadSeatsAsync(db, payload.Subscription, cancellationToken);
        if (state.ActiveClaims.Any(c => c.Seat == request.Seat)) throw ValidationException.For("seat", $"Seat {request.Seat} is already activated on this installation.");
        if (payload.Seats.Kind == LicenseSeatKinds.Installation && await HeldSeatAsync(payload, state, cancellationToken) is { } held)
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
        var (file, request) = await BuildRequestAsync(payload, body, cancellationToken);
        await PluginAccess.AuditAsync(audit, scope, "plugin.license.seat-request-exported", pluginId, true,
            $"activation request {request.RequestId} for license {payload.LicenseId}, e-mail {request.Email}" + (request.Seat is { } s ? $", seat {s}" : ", any free seat") +
            (request.ReplacesReceipt is null ? "" : ", replacing a released seat (receipt attached)") +
            (request.InstallationKeyFingerprint is { } fp ? $"; signed with the installation key {PublisherKeys.FormatFingerprint(fp)}" : "; integrity hash only"), cancellationToken);
        Count("plugin-license.seat-request-exported");
        if (request.ReplacesReceipt is not null) Count("plugin-license.seat-replaced");
        return new PluginLicenseFileResult($"seat-request-{Safe(payload.Subscription)}-{Safe(request.InstanceId)[..Math.Min(8, Safe(request.InstanceId).Length)]}.ciseatreq",
            "application/json", file, "Send this file to the publisher; import the seat certificate you receive.", await GetAsync(pluginId, cancellationToken));
    }

    /// <summary>Imports a seat certificate from the publisher (file, or the answer of the license service).</summary>
    public Task<PluginLicenseInfo> ImportSeatCertificateAsync(AccessScope scope, string pluginId, byte[] content, CancellationToken cancellationToken) =>
        ImportSeatCertificateAsync(scope, pluginId, content, "file", cancellationToken);

    private async Task<PluginLicenseInfo> ImportSeatCertificateAsync(AccessScope scope, string pluginId, byte[] content, string source, CancellationToken cancellationToken)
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
            if (state.ActiveCertificates.Any(c => c.CertificateId == certificate.CertificateId)) return await GetAsync(pluginId, cancellationToken);
            throw ValidationException.For("certificate", "This seat certificate was deactivated on this installation; ask the publisher for a new one.");
        }
        var now = Now;
        var superseded = new List<string>();
        for (var index = 0; index < state.Certificates.Count; index++)
        {
            var record = state.Certificates[index];
            if (record.DeactivatedAt is not null || SeatFiles.PeekCertificate(Convert.FromBase64String(record.Content)) is not { } other) continue;
            var sameSlot = payload.Seats.Kind == LicenseSeatKinds.Installation || other.HostFingerprint == certificate.HostFingerprint;
            if (!sameSlot) continue;
            state.Certificates[index] = record with { DeactivatedAt = now, DeactivatedBy = scope.DisplayName, DeactivationReason = "replaced by seat certificate " + certificate.CertificateId };
            superseded.Add(record.CertificateId);
        }
        // The seat count is enforced per installation (all its servers): never more active seats here than the license grants.
        var active = state.ActiveCertificates.Count() + state.ActiveClaims.Count();
        if (active + 1 > payload.Seats.Count)
            throw ValidationException.For("certificate", $"All {payload.Seats.Count} seat(s) of the license are in use on this installation; deactivate one first.");
        state.Certificates.Add(new SeatCertificateRecord(certificate.CertificateId, Convert.ToBase64String(content), now, scope.DisplayName, source));
        await LicenseSettingsStore.WriteSeatsAsync(db, state, scope.DisplayName, cancellationToken);
        await PluginAccess.AuditAsync(audit, scope, "plugin.license.seat-certificate-imported", pluginId, true,
            $"seat certificate {certificate.CertificateId} ({source}): seat {certificate.Seat} of license {payload.LicenseId} for {certificate.Email} on installation {certificate.InstanceId}" +
            (certificate.HostFingerprint is { } host ? $", server {host}" : "") + $"; publisher signature {verification}" +
            (superseded.Count > 0 ? $"; replaces {string.Join(", ", superseded)}" : "; no seat before"), cancellationToken);
        Count(source == "online" ? "plugin-license.activation.online" : "plugin-license.activation.offline");
        if (superseded.Count > 0) Count("plugin-license.seat-replaced");
        await RecheckAsync(payload, cancellationToken);
        return await GetAsync(pluginId, cancellationToken);
    }

    /// <summary>Releases this installation's seat and returns the signed deactivation receipt for the publisher.</summary>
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
            assigned = payload.Seats!.Assigned.FirstOrDefault(s => string.Equals(s.InstanceId, instance, StringComparison.OrdinalIgnoreCase)
                && (s.HostFingerprint is null || s.HostFingerprint == host) && !IsReleased(state, payload, s.Seat));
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
            InstanceId = instance, HostFingerprint = seatHost, DeactivatedAt = now, Reason = reason,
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
        var message = "Seat released. Send the receipt to the publisher; the seat can then be activated on another installation.";
        if (body.Online)
        {
            if (payload.ServiceUrl is null) message += " The license names no license service, so nothing was sent online.";
            else message += " " + await ReportReleaseOnlineAsync(payload.ServiceUrl, file, cancellationToken);
        }
        await PluginAccess.AuditAsync(audit, scope, "plugin.license.seat-deactivated", pluginId, true,
            $"seat {receipt.Seat} of license {payload.LicenseId} ({receipt.Email}, {kind}" + (receipt.CertificateId is { } c ? $" {c}" : "") +
            $"): active → released on installation {instance}; receipt {receiptId}" + (reason is null ? "" : $"; reason: {reason}") + (body.Online ? "; " + message : ""), cancellationToken);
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

    /// <summary>Activates a seat through the publisher's license service (licenses with a <c>serviceUrl</c>): request out, certificate back.</summary>
    public async Task<PluginLicenseInfo> ActivateOnlineAsync(AccessScope scope, string pluginId, SeatActivationBody body, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var (_, payload) = await CurrentFormat2Async(pluginId, cancellationToken);
        if (payload.ServiceUrl is not { } service) throw ValidationException.For("license", "The license names no license service; export an activation request instead.");
        if (httpClients is null) throw ValidationException.For("license", "Online activation is not available in this process.");
        var (file, request) = await BuildRequestAsync(payload, body, cancellationToken);
        await PluginAccess.AuditAsync(audit, scope, "plugin.license.seat-request-exported", pluginId, true,
            $"activation request {request.RequestId} for license {payload.LicenseId}, e-mail {request.Email} sent online to {Host(service)}", cancellationToken);
        byte[] certificate;
        try
        {
            using var content = new ByteArrayContent(file);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await httpClients.CreateClient(HttpClientName).PostAsync(Endpoint(service, "seat-activations"), content, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw ValidationException.For("license", $"The license service answered {(int)response.StatusCode}: {Clip(await ReadSmallAsync(response, cancellationToken))}");
            certificate = await ReadBoundedAsync(response, SeatFiles.MaxBytes, cancellationToken)
                          ?? throw ValidationException.For("license", "The license service answered with more than 16 KB.");
        }
        catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) && !cancellationToken.IsCancellationRequested)
        {
            throw ValidationException.For("license", $"The license service cannot be reached ({ex.Message}); export an activation request instead.");
        }
        return await ImportSeatCertificateAsync(scope, pluginId, certificate, "online", cancellationToken);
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
            string.IsNullOrWhiteSpace(u.DisplayName) ? u.UserName ?? u.Id : u.DisplayName, u.Email, admins.Contains(u.Id))).ToList());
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

    private async Task<PluginLicenseInfo> DescribeAsync(string pluginId, PluginLicenseFile? row, PluginLicenseOptions options, CancellationToken cancellationToken)
    {
        var status = runtime.LicenseStatus(pluginId);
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
            var lookup = await trust.LookupAsync(cancellationToken);
            var key = lookup(document.KeyFingerprint ?? "");
            if (key is null) hostSignature = "unknown";
            else
            {
                verifier = new LicenseVerifier(Convert.ToBase64String(key.SubjectPublicKeyInfo));
                var signatureCheck = verifier.Verify(bytes, pluginId, payload?.InstanceId, now, new LicenseVerificationOptions { RequireAccountMatch = false });
                hostSignature = signatureCheck.State is PluginLicenseStates.Invalid or PluginLicenseStates.SignatureInvalid ? "invalid" : "trusted";
                var check = verifier.Verify(bundle?.ToBytes() ?? bytes, pluginId, instance, effective, new LicenseVerificationOptions { HostFingerprint = hostFingerprint });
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
        var lifecycle = state == PluginLicenseStates.Valid && daysLeft is { } left && left <= options.ExpiryWarningDays ? PluginLicenseLifecycle.ExpiringSoon : state;
        var bound = payload?.InstanceId ?? (details?.Seats.ThisSeat is null ? null : instance);
        return new PluginLicenseInfo(true, licensed, row.FileName, row.Sha256, row.UploadedAt, row.UploadedBy, row.LicenseId, row.Licensee, row.ExpiresAt,
            bound, payload?.Features ?? [], hostSignature, status, lifecycle, daysLeft, options.ExpiryWarningDays, document?.FormatVersion ?? 1, details, hostState, hostMessage);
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
                certificate.HostFingerprint is null || certificate.HostFingerprint == hostFingerprint));
        }
        var receipts = state.Certificates.Where(c => c.ReceiptId is not null).Select(c => new PluginSeatReceiptInfo(c.ReceiptId!, SeatOf(c), "certificate", c.DeactivatedAt!.Value, c.DeactivatedBy ?? ""))
            .Concat(state.Claims.Where(c => c.ReceiptId is not null).Select(c => new PluginSeatReceiptInfo(c.ReceiptId!, c.Seat, "claim", c.ReleasedAt!.Value, c.ReleasedBy ?? "")))
            .Concat(state.Releases.Select(r => new PluginSeatReceiptInfo(r.ReceiptId, r.Seat, "license", r.ReleasedAt, r.ReleasedBy)))
            .GroupBy(r => r.ReceiptId, StringComparer.Ordinal).Select(g => g.First())
            .OrderByDescending(r => r.ReleasedAt).ToList();
        PluginSeatInfo? thisSeat;
        if (verifier is not null && bundle is not null)
        {
            var check = verifier.Verify(bundle.ToBytes(), payload.PluginId, instance, effective, new LicenseVerificationOptions { HostFingerprint = hostFingerprint, RequireAccountMatch = false });
            thisSeat = check.Seat is { } seat ? new PluginSeatInfo(seat.Seat, seat.Email, seat.Source, seat.CertificateId, seat.Since) : null;
        }
        else
        {
            // Without a trusted publisher key the host cannot verify certificates; it shows what the files say.
            thisSeat = await HeldSeatAsync(payload, state, cancellationToken);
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
            account);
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
            var match = await accounts.MatchSeatAsync(email, cancellationToken);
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
        };
        return (bundle, new PluginLicenseAccountInfo(accounts.Id, options.EmailRule, payload.Customer.Email, customer.Matched, customer.Account, customer.Reason, seatEmails));
    }

    private async Task<(byte[] File, SeatActivationRequest Request)> BuildRequestAsync(LicensePayload payload, SeatActivationBody body, CancellationToken cancellationToken)
    {
        var email = body.Email?.Trim() ?? "";
        if (email.Length is 0 or > 254 || !email.Contains('@', StringComparison.Ordinal)) throw ValidationException.For("email", "Enter the e-mail of the person the seat is for.");
        var match = await accounts.MatchSeatAsync(email, cancellationToken);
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
            RequestId = "REQ-" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
            LicenseId = payload.LicenseId,
            SubscriptionId = payload.Subscription,
            PluginIds = payload.CoveredPluginIds,
            InstanceId = instance,
            HostFingerprint = payload.Seats!.Kind == LicenseSeatKinds.Server ? SeatBinding.CurrentHostFingerprint(instance) : null,
            Email = email,
            Seat = body.Seat,
            RequestedAt = Now,
            ProductVersion = PluginAccess.Limit(Clip(Core.Versioning.ProductInfo.Current.Version), 64),
            ReplacesReceipt = body.ReplacesReceipt,
        };
        using var key = await installationKey.LoadAsync(cancellationToken);
        var file = SeatFiles.CreateRequest(request, key);
        return (file, SeatFiles.ReadRequest(file).Payload!);
    }

    private async Task<string> VerifyCertificateAsync(byte[] certificate, CancellationToken cancellationToken)
    {
        var lookup = await trust.LookupAsync(cancellationToken);
        var check = SeatFiles.VerifyCertificate(certificate, fingerprint => lookup(fingerprint)?.SubjectPublicKeyInfo);
        if (check.Valid) return "trusted";
        var document = SeatFiles.PeekCertificate(certificate);
        return document is not null && check.Integrity == "none" && lookup(document.PublisherKeyFingerprint) is null && check.Message.Contains("not accepted", StringComparison.Ordinal)
            ? "unknown"
            : "invalid";
    }

    private async Task<string> ReportReleaseOnlineAsync(string service, byte[] receipt, CancellationToken cancellationToken)
    {
        if (httpClients is null) return "Online reporting is not available in this process; send the receipt yourself.";
        try
        {
            using var content = new ByteArrayContent(receipt);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await httpClients.CreateClient(HttpClientName).PostAsync(Endpoint(service, "seat-deactivations"), content, cancellationToken);
            return response.IsSuccessStatusCode
                ? $"The license service at {Host(service)} confirmed the release."
                : $"The license service answered {(int)response.StatusCode}; send the receipt yourself.";
        }
        catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) && !cancellationToken.IsCancellationRequested)
        {
            return $"The license service cannot be reached ({ex.Message}); send the receipt yourself.";
        }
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

    private static Uri Endpoint(string service, string path) => new(service.TrimEnd('/') + "/" + path);

    private static string Host(string service) => Uri.TryCreate(service, UriKind.Absolute, out var uri) ? uri.Host : "the license service";

    private static async Task<string> ReadSmallAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var bytes = await ReadBoundedAsync(response, 2048, cancellationToken);
        return bytes is null ? "(answer too long)" : Encoding.UTF8.GetString(bytes);
    }

    private static async Task<byte[]?> ReadBoundedAsync(HttpResponseMessage response, int max, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > max) return null;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > max) return null;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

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

    /// <summary>State bucket of the daily snapshot: valid, expiring-soon, grace, expired, mismatch (seat or e-mail), tampered, invalid, other.</summary>
    public static string StateBucket(string? lifecycle) => lifecycle switch
    {
        PluginLicenseStates.Valid => "valid",
        PluginLicenseLifecycle.ExpiringSoon => "expiring-soon",
        PluginLicenseStates.Grace => "grace",
        PluginLicenseStates.Expired => "expired",
        PluginLicenseStates.SeatNotActivated or PluginLicenseStates.EmailMismatch or PluginLicenseStates.WrongInstance => "mismatch",
        PluginLicenseStates.TamperingSuspected => "tampered",
        PluginLicenseStates.Invalid or PluginLicenseStates.SignatureInvalid => "invalid",
        _ => "other",
    };
}
