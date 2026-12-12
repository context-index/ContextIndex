// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Core.Plugins;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.Plugins.Licensing;

/// <summary>
/// What a license grants (the signed payload of a license file). Format 1 binds one plugin to one installation
/// (<see cref="InstanceId"/>); format 2 (<see cref="FormatVersion"/> = 2) adds the customer, plugin bundles, an edition, seats,
/// the renewal lineage and the publisher key fingerprint inside the signed payload. Format-2 fields are null in format-1 files.
/// </summary>
public sealed record LicensePayload
{
    public string LicenseId { get; init; } = "";
    /// <summary>The plugin id (manifest id) the license is for; in format 2 the first of <see cref="PluginIds"/>.</summary>
    public string PluginId { get; init; } = "";
    /// <summary>The name shown to administrators; in format 2 the organization, the customer name or the e-mail.</summary>
    public string Licensee { get; init; } = "";
    /// <summary>Format 1: the ContextIndex installation the license is bound to (<see cref="IPluginHost.GetInstanceIdAsync"/>); null = not bound. Format 2 uses <see cref="Seats"/>.</summary>
    public string? InstanceId { get; init; }
    public DateTimeOffset IssuedAt { get; init; }
    public DateTimeOffset? NotBefore { get; init; }
    /// <summary>End of the license; null = perpetual.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }
    /// <summary>Days after <see cref="ExpiresAt"/> in which the plugin keeps working and warns (0-365). Never for a trial.</summary>
    public int GraceDays { get; init; }
    /// <summary>
    /// A time-limited trial (signed): works fully until <see cref="ExpiresAt"/> (required), then ends without a grace period
    /// (<see cref="PluginLicenseStates.TrialEnded"/>). The licence service issues one trial per account and hardware; its length is the
    /// service's (default <see cref="LicenseTrials.DefaultDays"/> days) and applies to trials started after a change.
    /// </summary>
    public bool? Trial { get; init; }
    public IReadOnlyList<string> Features { get; init; } = [];
    /// <summary>Optional online refresh: the license must be renewed within <see cref="LicenseRefreshTerms.MaxOfflineDays"/> of its issue date.</summary>
    public LicenseRefreshTerms? Refresh { get; init; }

    // ------------------------------------------------------------------ format 2

    /// <summary>2 for format-2 payloads (signed, so a format-2 payload cannot be presented as format 1); null in format 1.</summary>
    public int? FormatVersion { get; init; }
    /// <summary>Format 2: the buyer. Its e-mail must match a ContextIndex account (local accounts now, a ContextIndex cloud account later).</summary>
    public LicenseCustomer? Customer { get; init; }
    /// <summary>Format 2: every plugin the license covers (a bundle has several).</summary>
    public IReadOnlyList<string>? PluginIds { get; init; }
    /// <summary>Format 2: the edition name shown to administrators (for example "Professional").</summary>
    public string? Edition { get; init; }
    /// <summary>Format 2: how many seats (installations or servers) the license grants and which are assigned.</summary>
    public LicenseSeats? Seats { get; init; }
    /// <summary>Format 2: the id shared by a license and all its renewals and seat changes (default: the first license id).</summary>
    public string? SubscriptionId { get; init; }
    /// <summary>Format 2: the license this one renews or replaces (renewal lineage).</summary>
    public string? PreviousLicenseId { get; init; }
    /// <summary>Format 2: the fingerprint of the publisher key that signed the license (also signed, must equal the document's).</summary>
    public string? PublisherKeyFingerprint { get; init; }
    /// <summary>
    /// Format 2: HTTPS base address of the publisher's license service. Seats are activated online against it (contract:
    /// <see cref="LicenseServiceProtocol"/>); without it, only seats the license assigns to an installation can be used.
    /// </summary>
    public string? ServiceUrl { get; init; }
    /// <summary>
    /// Format 2: the hardware binding of seats (the k of the k-of-n match and the hash parameters, <see cref="MachineIdentity"/>); null = seats
    /// are not bound to hardware. Renewals keep the policy of the subscription.
    /// </summary>
    public LicenseHardwarePolicy? Hardware { get; init; }
    /// <summary>
    /// Format 2: true when the publisher allows offline activation for this license (activation request and seat certificate files,
    /// local activation of reserved seats). Only by arrangement with the publisher, for installations without internet access; the
    /// installation must also allow it (<c>ContextIndex:Plugins:Licensing:AllowOfflineActivation</c>). Null or false: online activation only.
    /// </summary>
    public bool? OfflineActivation { get; init; }
    /// <summary>
    /// Format 2: the number of named user seats (plugins licensed per device and per user, <c>licensing = device+users</c>; one active
    /// session per seat user). Null = no user seats. Added 2026-11 (N04); older hosts and plugins ignore the member and still verify the licence.
    /// </summary>
    public int? UserSeats { get; init; }
    /// <summary>
    /// Format 2: the free Personal licence's non-commercial confirmation (free for individuals with non-commercial use only; it does not
    /// cover commercial use). The user confirmed it at <see cref="LicenseNonCommercial.ConfirmedAt"/> for the licence terms
    /// <see cref="LicenseNonCommercial.TermsVersion"/> and is asked again after <see cref="LicenseNonCommercial.ReconfirmAfter"/> (yearly).
    /// Null = not restricted to non-commercial use. Added 2026-11 (N04); ignored by older hosts and plugins.
    /// </summary>
    public LicenseNonCommercial? NonCommercial { get; init; }

    [JsonIgnore] public bool IsFormat2 => FormatVersion >= 2;
    /// <summary>The free Personal edition (<see cref="LicenseEditions.Personal"/>; a bought Personal edition is <see cref="LicenseEditions.PersonalPlus"/>).</summary>
    [JsonIgnore] public bool IsPersonal => string.Equals(Edition, LicenseEditions.Personal, StringComparison.OrdinalIgnoreCase);
    /// <summary>A bought Personal edition (<see cref="LicenseEditions.PersonalPlus"/>): a paid licence like Professional and Business.</summary>
    [JsonIgnore] public bool IsPersonalPlus => string.Equals(Edition, LicenseEditions.PersonalPlus, StringComparison.OrdinalIgnoreCase);
    /// <summary>The free-plugin licence of a free plugin (<see cref="LicenseEditions.Free"/>; commercial use included).</summary>
    [JsonIgnore] public bool IsFreePlugin => string.Equals(Edition, LicenseEditions.Free, StringComparison.OrdinalIgnoreCase);
    /// <summary>A licence that costs nothing (Personal or free-plugin): a paid licence of the plugin replaces it.</summary>
    [JsonIgnore] public bool IsFreeOfCharge => IsPersonal || IsFreePlugin;
    /// <summary>The licence may be used for non-commercial purposes only (<see cref="NonCommercial"/>).</summary>
    [JsonIgnore] public bool IsNonCommercial => NonCommercial is not null;
    /// <summary>A trial licence (<see cref="Trial"/>).</summary>
    [JsonIgnore] public bool IsTrial => Trial == true;
    /// <summary>The plugins this license covers (format 1: <see cref="PluginId"/> only).</summary>
    [JsonIgnore] public IReadOnlyList<string> CoveredPluginIds => PluginIds is { Count: > 0 } ids ? ids : [PluginId];
    /// <summary>The subscription (lineage) id: <see cref="SubscriptionId"/> or, for the first license and format 1, the license id.</summary>
    [JsonIgnore] public string Subscription => string.IsNullOrEmpty(SubscriptionId) ? LicenseId : SubscriptionId;
    /// <summary>The publisher allows offline activation (<see cref="OfflineActivation"/>).</summary>
    [JsonIgnore] public bool AllowsOfflineActivation => OfflineActivation == true;

    public bool Covers(string pluginId) => CoveredPluginIds.Contains(pluginId, StringComparer.Ordinal);
}

/// <param name="Email">The licence holder's e-mail (required): matched against the ContextIndex accounts of the installation.</param>
public sealed record LicenseCustomer(string Email, string? Name = null, string? Organization = null)
{
    /// <summary>What administrators see as the licensee.</summary>
    [JsonIgnore] public string DisplayName => !string.IsNullOrWhiteSpace(Organization) ? Organization! : !string.IsNullOrWhiteSpace(Name) ? Name! : Email;
}

/// <summary>
/// Seat kinds: one seat per installation (all servers sharing one management database), one seat per server, one seat per worker
/// (a server that runs indexing or embedding work for the installation: bound like a server seat), or a user seat (a device seat whose
/// paid feature is used by named seat users; <see cref="LicensePayload.UserSeats"/>, one active session per seat user).
/// </summary>
public static class LicenseSeatKinds
{
    /// <summary>A seat is consumed by an installation (instance id); every server of the installation shares it.</summary>
    public const string Installation = "installation";
    /// <summary>A seat is consumed by one server of an installation (instance id and host fingerprint).</summary>
    public const string Server = "server";
    /// <summary>A seat is consumed by one worker server (instance id and host fingerprint, like <see cref="Server"/>).</summary>
    public const string Worker = "worker";
    /// <summary>A device seat of the installation whose paid feature is used by named seat users (activated like <see cref="Installation"/>).</summary>
    public const string User = "user";

    public static bool IsValid(string? kind) => kind is Installation or Server or Worker or User;

    /// <summary>Seats bound to one server (host fingerprint): <see cref="Server"/> and <see cref="Worker"/>.</summary>
    public static bool IsPerServer(string? kind) => kind is Server or Worker;
}

/// <summary>The editions of the licences of the ContextIndex cloud (<see cref="LicensePayload.Edition"/>; other publishers may name their own).</summary>
public static class LicenseEditions
{
    /// <summary>Free, for individuals with non-commercial use only (<see cref="LicensePayload.NonCommercial"/>); renewed automatically while online.</summary>
    public const string Personal = "Personal";
    /// <summary>
    /// The free-plugin licence (owner decision 2026-12-03): free plugins only, commercial and non-commercial use, no confirmation; requested
    /// and renewed automatically while online, with the offline rules of paid licences (expiry plus grace).
    /// </summary>
    public const string Free = "Free";
    /// <summary>
    /// A bought Personal edition (one person, non-commercial use, one seat): a paid licence. It is not <see cref="Personal"/>, which every host
    /// treats as the free licence (hosts up to 0.9.0-beta.5 treat an edition they do not know as a paid one).
    /// </summary>
    public const string PersonalPlus = "Personal Plus";
    /// <summary>One person using the plugin commercially (one seat).</summary>
    public const string Professional = "Professional";
    /// <summary>Companies: device seats as a quantity, optional user seats.</summary>
    public const string Business = "Business";
    /// <summary>A time-limited trial (<see cref="LicensePayload.Trial"/>).</summary>
    public const string Trial = "Trial";

    /// <summary>The placeholder customer domain of a free Personal licence issued without an account (confirmed by the installation itself).</summary>
    public const string AnonymousPersonalDomain = "personal.contextindex.invalid";

    /// <summary>True for the placeholder e-mail <c>installation-&lt;id&gt;@personal.contextindex.invalid</c> of an anonymous Personal licence.</summary>
    public static bool IsAnonymousPersonalEmail(string? email) =>
        email is { Length: > 0 } e && e.StartsWith("installation-", StringComparison.OrdinalIgnoreCase)
                                   && e.EndsWith("@" + AnonymousPersonalDomain, StringComparison.OrdinalIgnoreCase);
}

/// <summary>The non-commercial confirmation of a free Personal licence.</summary>
/// <param name="ConfirmedAt">When the user confirmed the non-commercial use.</param>
/// <param name="TermsVersion">The version of the licence terms shown with the confirmation.</param>
/// <param name="ReconfirmAfter">After this time the confirmation must be repeated (yearly).</param>
public sealed record LicenseNonCommercial(DateTimeOffset ConfirmedAt, string TermsVersion, DateTimeOffset ReconfirmAfter);

/// <summary>The seats of a format-2 license.</summary>
public sealed record LicenseSeats
{
    /// <summary>Number of seats purchased (1-10000).</summary>
    public int Count { get; init; } = 1;
    /// <summary><see cref="LicenseSeatKinds"/>.</summary>
    public string Kind { get; init; } = LicenseSeatKinds.Installation;
    /// <summary>Seats assigned by the publisher (an installation listed here needs no seat certificate).</summary>
    public IReadOnlyList<LicenseSeat> Assigned { get; init; } = [];
    /// <summary>Seat certificate ids the publisher revoked (a replaced seat whose installation did not return a receipt).</summary>
    public IReadOnlyList<string> Revoked { get; init; } = [];
}

/// <summary>One assigned seat.</summary>
/// <param name="Seat">Seat number, 1 to <see cref="LicenseSeats.Count"/>.</param>
/// <param name="Email">The e-mail of the person the seat is for (must match an account of the installation).</param>
/// <param name="InstanceId">The installation bound to the seat; null = reserved for <paramref name="Email"/> and activated locally by the first installation that claims it.</param>
/// <param name="HostFingerprint">Server seats: <see cref="SeatBinding.HostFingerprint"/> of the server; null = any server of the installation.</param>
/// <param name="Machine">The hardware binding (<see cref="MachineFingerprint"/>) of the machine that activated the seat; null = not bound to hardware.</param>
public sealed record LicenseSeat(int Seat, string Email, string? InstanceId, string? HostFingerprint, DateTimeOffset AssignedAt,
    IReadOnlyDictionary<string, string>? Machine = null);

/// <param name="Url">HTTPS endpoint of the publisher's license service (contract: docs/LICENSING.md).</param>
/// <param name="MaxOfflineDays">Days the license stays usable without a successful refresh (1-3650).</param>
public sealed record LicenseRefreshTerms(string Url, int MaxOfflineDays);

/// <summary>The license file (<c>.cilic</c>, JSON): the Base64 payload and the publisher's signature over it.</summary>
public sealed record LicenseDocument
{
    public const string FormatName = "contextindex-license";
    public string Format { get; init; } = FormatName;
    /// <summary>1 or 2 (the signed header and the payload format follow it).</summary>
    public int FormatVersion { get; init; } = 1;
    public string Algorithm { get; init; } = "";
    public string KeyFingerprint { get; init; } = "";
    /// <summary>Base64 of the UTF-8 JSON <see cref="LicensePayload"/> (signed as is: no canonicalization needed).</summary>
    public string Payload { get; init; } = "";
    public string Signature { get; init; } = "";
}

/// <summary>How this installation holds its seat of a format-2 license.</summary>
/// <param name="Source"><c>license</c> (assigned to this installation in the license), <c>claim</c> (a reserved seat activated locally) or <c>certificate</c> (a seat certificate from the publisher).</param>
/// <param name="Hardware">How the seat's hardware binding matches this machine; null when the seat is not bound to hardware.</param>
public sealed record LicenseSeatCheck(int Seat, string Email, string Source, string? CertificateId, string? InstanceId, string? HostFingerprint, DateTimeOffset? Since,
    LicenseHardwareMatch? Hardware = null);

/// <summary>Result of a license verification.</summary>
/// <param name="State">One of <see cref="PluginLicenseStates"/>.</param>
/// <param name="Hardware"><see cref="PluginLicenseStates.HardwareChanged"/>: the best match of a seat bound to other hardware (seat number in <paramref name="HardwareSeat"/>).</param>
public sealed record LicenseCheck(string State, string Message, LicensePayload? License, DateTimeOffset? ValidUntil, DateTimeOffset? GraceUntil, LicenseSeatCheck? Seat = null,
    LicenseHardwareMatch? Hardware = null, LicenseSeatCheck? HardwareSeat = null)
{
    public bool IsUsable => PluginLicenseStates.IsUsable(State);

    public bool HasFeature(string feature) => License?.Features.Contains(feature, StringComparer.Ordinal) == true;
}

/// <summary>Options of a verification that depend on where it runs.</summary>
public sealed record LicenseVerificationOptions
{
    /// <summary>This server's <see cref="SeatBinding.HostFingerprint"/>; server seats bound to another server are not used.</summary>
    public string? HostFingerprint { get; init; }
    /// <summary>Format 2: require the host's confirmation that the customer and seat e-mails match accounts (default true).</summary>
    public bool RequireAccountMatch { get; init; } = true;
    /// <summary>This machine (<see cref="MachineIdentity"/>); seats bound to other hardware are not used. Null = no machine (bound seats do not match).</summary>
    public MachineIdentity? Machine { get; init; }
}

/// <summary>Trial licences (the licence service issues them; tests use <see cref="Payload"/> with a test key).</summary>
public static class LicenseTrials
{
    /// <summary>The trial length when the licence service does not set another (the owner changes it there for later trials).</summary>
    public const int DefaultDays = 3;

    /// <summary>The payload of a trial of <paramref name="pluginId"/> for one installation, starting at <paramref name="startedAt"/>.</summary>
    public static LicensePayload Payload(string pluginId, string licensee, string? instanceId, DateTimeOffset startedAt, int days = DefaultDays, IReadOnlyList<string>? features = null) => new()
    {
        LicenseId = "TRIAL-" + Guid.NewGuid().ToString("N")[..12], PluginId = pluginId, Licensee = licensee, InstanceId = instanceId, IssuedAt = startedAt,
        ExpiresAt = startedAt.AddDays(Math.Max(1, days)), GraceDays = 0, Features = features ?? [], Trial = true,
    };
}

/// <summary>Issues license files. Runs on the publisher's machine only (it needs the publisher's private key).</summary>
public static class LicenseIssuer
{
    public const int MaxLicenseBytes = 64 * 1024;

    /// <summary>
    /// Signs a license. A payload with <see cref="LicensePayload.FormatVersion"/> 2 (or a <see cref="LicensePayload.Customer"/> or
    /// <see cref="LicensePayload.Seats"/>) is issued in format 2: the plugin id, licensee, subscription id and publisher key fingerprint
    /// are filled in when missing.
    /// </summary>
    public static byte[] Issue(LicensePayload payload, string privateKeyPem, string? password = null)
    {
        using var key = PublisherKeys.ImportPrivateKey(privateKeyPem, password);
        var fingerprint = PublisherKeys.Fingerprint(key.ExportSubjectPublicKeyInfo());
        var format2 = payload.IsFormat2 || payload.Customer is not null || payload.Seats is not null;
        if (format2) payload = Normalize(payload, fingerprint);
        var problems = LicenseVerifier.ValidatePayload(payload);
        if (problems is not null) throw new ArgumentException(problems, nameof(payload));
        var payloadBase64 = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(payload, LicensingJson.Default.LicensePayload));
        var version = format2 ? 2 : 1;
        var (algorithm, signature) = PublisherKeys.Sign(key, LicenseVerifier.SignedBytes(payloadBase64, version));
        var document = new LicenseDocument
        {
            FormatVersion = version,
            Algorithm = algorithm,
            KeyFingerprint = fingerprint,
            Payload = payloadBase64,
            Signature = Convert.ToBase64String(signature),
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document, LicensingJson.Default.LicenseDocument);
        if (bytes.Length > MaxLicenseBytes) throw new ArgumentException("The license is larger than 64 KB.", nameof(payload));
        return bytes;
    }

    /// <summary>Fills the derived format-2 fields (plugin id, licensee, subscription, key fingerprint) of a payload.</summary>
    public static LicensePayload Normalize(LicensePayload payload, string publisherKeyFingerprint)
    {
        var pluginIds = payload.PluginIds is { Count: > 0 } ids ? ids : string.IsNullOrEmpty(payload.PluginId) ? [] : [payload.PluginId];
        return payload with
        {
            FormatVersion = 2,
            PluginIds = pluginIds,
            PluginId = string.IsNullOrEmpty(payload.PluginId) && pluginIds.Count > 0 ? pluginIds[0] : payload.PluginId,
            Licensee = string.IsNullOrWhiteSpace(payload.Licensee) ? payload.Customer?.DisplayName ?? "" : payload.Licensee,
            SubscriptionId = string.IsNullOrEmpty(payload.SubscriptionId) ? payload.LicenseId : payload.SubscriptionId,
            PublisherKeyFingerprint = publisherKeyFingerprint,
            Seats = payload.Seats ?? new LicenseSeats(),
        };
    }
}

/// <summary>
/// Verifies license files with the publisher public key(s) embedded in the plugin. Format 1 checks, in this order: format and
/// signature, plugin id, instance binding, validity period (not before, expiry, grace period) and the offline period of refreshable
/// licenses. Format 2 checks format and signature, plugin coverage, the validity period, this installation's seat (assigned in the
/// license, claimed locally, or a seat certificate), the account match the host confirmed, then grace and refresh. The time used is
/// the caller's <em>effective</em> time - see <see cref="TamperEvidentClock"/>, which never lets it go backwards.
/// <para>
/// The input is a license file or the license bundle the host hands to plugins (<see cref="LicenseBundle"/>: the license, the seat
/// certificates imported for it and the host's account confirmation).
/// </para>
/// </summary>
public sealed class LicenseVerifier
{
    /// <summary>Clock differences between the publisher and the customer tolerated for <c>notBefore</c>/<c>issuedAt</c>.</summary>
    public static readonly TimeSpan IssueSkew = TimeSpan.FromMinutes(10);

    private readonly Dictionary<string, byte[]> keys = new(StringComparer.Ordinal);

    /// <param name="publisherPublicKeys">Base64 SubjectPublicKeyInfo or PEM of every publisher key the plugin accepts.</param>
    public LicenseVerifier(params string[] publisherPublicKeys)
    {
        foreach (var text in publisherPublicKeys.Where(k => !string.IsNullOrWhiteSpace(k)))
        {
            var spki = PublisherKeys.ParsePublicKey(text);
            keys[PublisherKeys.Fingerprint(spki)] = spki;
        }
    }

    /// <summary>False when no publisher key is configured (every license is then invalid).</summary>
    public bool HasKeys => keys.Count > 0;

    internal byte[]? KeyFor(string fingerprint) => keys.GetValueOrDefault(fingerprint);

    /// <summary>Reads a license (or the license inside a bundle) without verifying it (for display); null when unreadable.</summary>
    public static (LicenseDocument? Document, LicensePayload? Payload) Peek(byte[] licenseFile)
    {
        try
        {
            if (licenseFile.Length > LicenseBundle.MaxBytes) return (null, null);
            if (LicenseBundle.TryRead(licenseFile) is { } bundle) licenseFile = bundle.LicenseBytes;
            if (licenseFile.Length > LicenseIssuer.MaxLicenseBytes) return (null, null);
            var document = JsonSerializer.Deserialize(licenseFile, LicensingJson.Default.LicenseDocument);
            if (document is null || document.Format != LicenseDocument.FormatName) return (null, null);
            var payload = JsonSerializer.Deserialize(Convert.FromBase64String(document.Payload), LicensingJson.Default.LicensePayload);
            return (document, payload);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException)
        {
            return (null, null);
        }
    }

    public LicenseCheck Verify(byte[]? licenseFile, string pluginId, string? instanceId, DateTimeOffset effectiveNow) =>
        Verify(licenseFile, pluginId, instanceId, effectiveNow, null);

    public LicenseCheck Verify(byte[]? licenseFile, string pluginId, string? instanceId, DateTimeOffset effectiveNow, LicenseVerificationOptions? options)
    {
        options ??= new LicenseVerificationOptions();
        if (licenseFile is null || licenseFile.Length == 0) return new(PluginLicenseStates.Missing, "No license file is installed for this plugin.", null, null, null);
        if (!HasKeys) return Invalid("The plugin has no publisher key to verify licenses with.");
        if (licenseFile.Length > LicenseBundle.MaxBytes) return Invalid("The license file is too large.");
        var bundle = LicenseBundle.TryRead(licenseFile);
        var bytes = bundle?.LicenseBytes ?? licenseFile;
        var (document, _) = Peek(bytes);
        if (document is null) return Invalid("The license file cannot be read.");
        if (document.FormatVersion is not (1 or 2)) return Invalid("The license file has an unsupported format version.");
        if (!keys.TryGetValue(document.KeyFingerprint ?? "", out var spki)) return Invalid("The license is signed by a key this plugin does not accept.");
        byte[] signature;
        try { signature = Convert.FromBase64String(document.Signature); }
        catch (FormatException) { return Invalid("The license signature is malformed."); }
        if (!PublisherKeys.Verify(spki, document.Algorithm, SignedBytes(document.Payload, document.FormatVersion), signature))
            return new(PluginLicenseStates.SignatureInvalid, "The license signature is not valid: the license was modified or not issued by the publisher.", null, null, null);
        LicensePayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize(Convert.FromBase64String(document.Payload), LicensingJson.Default.LicensePayload);
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            return Invalid("The license content cannot be read.");
        }
        if (payload is null) return Invalid("The license content is empty.");
        if (ValidatePayload(payload) is { } problem) return Invalid("The license content is invalid: " + problem);
        if (payload.IsFormat2 != (document.FormatVersion == 2)) return Invalid("The license content does not match its format version.");
        if (payload.IsFormat2 && !string.Equals(payload.PublisherKeyFingerprint, document.KeyFingerprint, StringComparison.Ordinal))
            return Invalid("The license names another publisher key than the one that signed it.");
        return payload.IsFormat2
            ? VerifyFormat2(payload, bundle, pluginId, instanceId, effectiveNow, options)
            : VerifyFormat1(payload, pluginId, instanceId, effectiveNow);
    }

    private static LicenseCheck VerifyFormat1(LicensePayload payload, string pluginId, string? instanceId, DateTimeOffset effectiveNow)
    {
        var graceUntil = payload.ExpiresAt?.AddDays(payload.GraceDays);
        if (!string.Equals(payload.PluginId, pluginId, StringComparison.Ordinal))
            return new(PluginLicenseStates.Invalid, $"The license is for the plugin '{payload.PluginId}', not for '{pluginId}'.", payload, payload.ExpiresAt, graceUntil);
        if (payload.InstanceId is { } bound && !string.Equals(bound, instanceId, StringComparison.OrdinalIgnoreCase))
            return new(PluginLicenseStates.WrongInstance, $"The license is bound to the ContextIndex installation {bound}; this installation is {instanceId ?? "unknown"}.",
                payload, payload.ExpiresAt, graceUntil);
        if (Term(payload, effectiveNow, graceUntil) is { } term) return term;
        return GraceOrValid(payload, effectiveNow, graceUntil, null);
    }

    private LicenseCheck VerifyFormat2(LicensePayload payload, LicenseBundle? bundle, string pluginId, string? instanceId, DateTimeOffset effectiveNow,
        LicenseVerificationOptions options)
    {
        var graceUntil = payload.ExpiresAt?.AddDays(payload.GraceDays);
        if (!payload.Covers(pluginId))
            return new(PluginLicenseStates.Invalid, $"The license covers {string.Join(", ", payload.CoveredPluginIds)}, not the plugin '{pluginId}'.", payload, payload.ExpiresAt, graceUntil);
        if (Term(payload, effectiveNow, graceUntil) is { } term) return term;
        var seat = FindSeat(payload, bundle, pluginId, instanceId, options.HostFingerprint, options.Machine, effectiveNow, out var otherHardware);
        if (seat is null)
        {
            var seats = payload.Seats!;
            if (otherHardware is { Hardware: { } changed })
                return new(PluginLicenseStates.HardwareChanged,
                    $"Seat {otherHardware.Seat} of this installation is bound to other hardware: {changed.Matched} of {changed.Bound} hardware component(s) match, " +
                    $"{changed.Required} needed. Transfer the seat to this hardware online (it needs an internet connection).",
                    payload, payload.ExpiresAt, graceUntil, null, changed, otherHardware);
            return new(PluginLicenseStates.SeatNotActivated,
                $"This installation ({instanceId ?? "unknown"}) has no seat of the license {payload.LicenseId} ({seats.Count} {seats.Kind} seat(s)). " +
                (payload.AllowsOfflineActivation
                    ? "Activate a seat online, or offline with an activation request."
                    : "Activate a seat online (it needs an internet connection)."), payload, payload.ExpiresAt, graceUntil);
        }
        if (options.RequireAccountMatch && AccountProblem(payload, seat, bundle?.Account) is { } mismatch)
            return new(PluginLicenseStates.EmailMismatch, mismatch, payload, payload.ExpiresAt, graceUntil, seat);
        return GraceOrValid(payload, effectiveNow, graceUntil, seat);
    }

    private static LicenseCheck? Term(LicensePayload payload, DateTimeOffset effectiveNow, DateTimeOffset? graceUntil)
    {
        var start = payload.NotBefore ?? payload.IssuedAt;
        if (effectiveNow + IssueSkew < start)
            return new(PluginLicenseStates.NotYetValid, $"The license is valid from {start:u}.", payload, payload.ExpiresAt, graceUntil);
        // A trial ends at its expiry: no grace period, and a state of its own (the UI offers to buy the plugin).
        if (payload.IsTrial && (payload.ExpiresAt is not { } trialEnd || effectiveNow > trialEnd))
            return new(PluginLicenseStates.TrialEnded, payload.ExpiresAt is { } ended ? $"The trial ended on {ended:u}." : "The trial licence has no end date.",
                payload, payload.ExpiresAt, payload.ExpiresAt);
        if (payload.ExpiresAt is { } expires && effectiveNow > graceUntil)
            return new(PluginLicenseStates.Expired, $"The license expired on {expires:u}." + (payload.GraceDays > 0 ? $" The grace period ended on {graceUntil:u}." : ""),
                payload, expires, graceUntil);
        return null;
    }

    private static LicenseCheck GraceOrValid(LicensePayload payload, DateTimeOffset effectiveNow, DateTimeOffset? graceUntil, LicenseSeatCheck? seat)
    {
        if (payload.ExpiresAt is { } expires && effectiveNow > expires)
            return new(PluginLicenseStates.Grace, $"The license expired on {expires:u}; the grace period ends on {graceUntil:u}.", payload, expires, graceUntil, seat);
        if (payload.Refresh is { } refresh && effectiveNow > payload.IssuedAt.AddDays(refresh.MaxOfflineDays))
            return new(PluginLicenseStates.RefreshRequired,
                $"The license has to be refreshed online every {refresh.MaxOfflineDays} day(s); it was issued on {payload.IssuedAt:u}.", payload, payload.ExpiresAt, graceUntil, seat);
        var seatText = seat is null ? "" : $" Seat {seat.Seat} of {payload.Seats!.Count}.";
        return new(PluginLicenseStates.Valid, (payload.ExpiresAt is { } until ? $"Licensed to {payload.Licensee} until {until:u}." : $"Licensed to {payload.Licensee} (perpetual).") + seatText,
            payload, payload.ExpiresAt, graceUntil, seat, seat?.Hardware);
    }

    /// <summary>
    /// The seat this installation (and server) holds: assigned in the license, a valid seat certificate, or - only for licenses that allow
    /// offline activation - a local claim of a reserved seat. A seat bound to hardware counts only when at least <c>k</c> of its components
    /// match this machine (<see cref="LicensePayload.Hardware"/>); the best seat that failed only on its hardware is returned in
    /// <paramref name="otherHardware"/> (state <see cref="PluginLicenseStates.HardwareChanged"/>).
    /// </summary>
    private LicenseSeatCheck? FindSeat(LicensePayload payload, LicenseBundle? bundle, string pluginId, string? instanceId, string? hostFingerprint,
        MachineIdentity? machine, DateTimeOffset effectiveNow, out LicenseSeatCheck? otherHardware)
    {
        otherHardware = null;
        if (string.IsNullOrEmpty(instanceId)) return null;
        var seats = payload.Seats!;
        var released = bundle?.ReleasedSeats ?? [];
        LicenseSeatCheck? mismatch = null;
        IReadOnlyDictionary<string, string>? current = null;
        var computed = false;
        bool HostMatches(string? bound) => bound is null || string.Equals(bound, hostFingerprint, StringComparison.OrdinalIgnoreCase);
        // Without a hardware policy in the license, seats are not bound to hardware (bindings in seat files are ignored).
        LicenseSeatCheck? Checked(LicenseSeatCheck candidate, IReadOnlyDictionary<string, string>? bound)
        {
            if (bound is null || payload.Hardware is not { } policy) return candidate;
            if (!computed)
            {
                computed = true;
                current = machine?.Fingerprint(policy, instanceId);
            }
            var hardware = MachineFingerprint.Compare(bound, current, policy.Match);
            candidate = candidate with { Hardware = hardware };
            if (hardware.Satisfied) return candidate;
            if (mismatch?.Hardware is not { } best || hardware.Matched > best.Matched) mismatch = candidate;
            return null;
        }

        foreach (var assigned in seats.Assigned.Where(s => s.InstanceId is not null && string.Equals(s.InstanceId, instanceId, StringComparison.OrdinalIgnoreCase)
                                                             && HostMatches(s.HostFingerprint) && !released.Contains(s.Seat)))
        {
            if (Checked(new(assigned.Seat, assigned.Email, "license", null, assigned.InstanceId, assigned.HostFingerprint, assigned.AssignedAt), assigned.Machine) is { } seat)
                return seat;
        }

        LicenseSeatCheck? newest = null;
        foreach (var certificate in bundle?.SeatCertificateBytes ?? [])
        {
            var check = SeatFiles.VerifyCertificate(certificate, KeyFor);
            if (check.Payload is not { } seat || !check.Valid) continue;
            if (!string.Equals(seat.SubscriptionId, payload.Subscription, StringComparison.Ordinal) || !seat.PluginIds.Contains(pluginId, StringComparer.Ordinal)) continue;
            if (!string.Equals(seat.InstanceId, instanceId, StringComparison.OrdinalIgnoreCase) || !HostMatches(seat.HostFingerprint)) continue;
            if (seat.Seat < 1 || seat.Seat > seats.Count || seats.Revoked.Contains(seat.CertificateId, StringComparer.Ordinal)) continue;
            if (bundle!.ReleasedCertificates.Contains(seat.CertificateId, StringComparer.Ordinal)) continue;
            if (effectiveNow + IssueSkew < seat.IssuedAt || (seat.ValidUntil is { } until && effectiveNow > until)) continue;
            // A license that assigns the seat number to another installation later supersedes an older certificate for it.
            if (seats.Assigned.Any(s => s.Seat == seat.Seat && s.InstanceId is not null && !string.Equals(s.InstanceId, instanceId, StringComparison.OrdinalIgnoreCase)
                                        && s.AssignedAt >= seat.IssuedAt)) continue;
            var candidate = Checked(new(seat.Seat, seat.Email, "certificate", seat.CertificateId, seat.InstanceId, seat.HostFingerprint, seat.IssuedAt), seat.Machine);
            if (candidate is not null && (newest is null || candidate.Since > newest.Since)) newest = candidate;
        }
        if (newest is not null) return newest;

        // Reserved seats are claimed locally (unsigned, honour-based) only when the publisher allows offline activation for the license;
        // otherwise a reserved seat is activated online and held through its seat certificate.
        if (payload.AllowsOfflineActivation)
        {
            foreach (var claim in bundle?.Claims ?? [])
            {
                var reserved = seats.Assigned.FirstOrDefault(s => s.Seat == claim.Seat && s.InstanceId is null);
                if (reserved is null || released.Contains(claim.Seat) || !string.Equals(reserved.Email, claim.Email, StringComparison.OrdinalIgnoreCase)) continue;
                return new(reserved.Seat, reserved.Email, "claim", null, instanceId, null, claim.ClaimedAt);
            }
        }
        otherHardware = mismatch;
        return null;
    }

    private static string? AccountProblem(LicensePayload payload, LicenseSeatCheck seat, LicenseAccountConfirmation? account)
    {
        var customer = payload.Customer!.Email;
        if (account is null)
            return $"ContextIndex has not confirmed that the license e-mail {customer} belongs to an account of this installation (this needs ContextIndex with license format 2 support).";
        if (!account.CustomerMatched || !string.Equals(account.CustomerEmail, customer, StringComparison.OrdinalIgnoreCase))
            return $"The license e-mail {customer} does not match an account of this installation (rule {account.Rule ?? "unknown"}, provider {account.Provider}).";
        if (!account.MatchedSeatEmails.Contains(seat.Email, StringComparer.OrdinalIgnoreCase))
            return $"The e-mail {seat.Email} of seat {seat.Seat} does not match an active account of this installation.";
        return null;
    }

    internal static byte[] SignedBytes(string payloadBase64, int formatVersion = 1) =>
        Encoding.ASCII.GetBytes($"contextindex-license/{formatVersion}\n" + payloadBase64);

    /// <summary>Why a payload is not a valid license (format 1 or 2), or null.</summary>
    public static string? ValidatePayload(LicensePayload payload)
    {
        if (string.IsNullOrWhiteSpace(payload.LicenseId) || payload.LicenseId.Length > 100) return "licenseId is required (at most 100 characters).";
        if (string.IsNullOrWhiteSpace(payload.PluginId) || payload.PluginId.Length > 100) return "pluginId is required.";
        if (string.IsNullOrWhiteSpace(payload.Licensee) || payload.Licensee.Length > 200) return "licensee is required (at most 200 characters).";
        if (payload.InstanceId is { Length: 0 or > 100 }) return "instanceId must be 1-100 characters when present.";
        if (payload.IssuedAt == default) return "issuedAt is required.";
        if (payload.ExpiresAt is { } expires && expires <= (payload.NotBefore ?? payload.IssuedAt)) return "expiresAt must be after notBefore/issuedAt.";
        if (payload.GraceDays is < 0 or > 365) return "graceDays must be between 0 and 365.";
        if (payload.IsTrial && (payload.ExpiresAt is null || payload.GraceDays != 0)) return "A trial licence needs expiresAt and no grace days.";
        if (payload.Features.Count > 100 || payload.Features.Any(f => string.IsNullOrWhiteSpace(f) || f.Length > 100)) return "features: at most 100 non-empty names.";
        if (payload.Refresh is { } refresh &&
            (refresh.MaxOfflineDays is < 1 or > 3650 || !Uri.TryCreate(refresh.Url, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps))
            return "refresh needs an https url and maxOfflineDays between 1 and 3650.";
        var text = string.Concat(payload.LicenseId, payload.PluginId, payload.Licensee, payload.InstanceId);
        if (text.Any(char.IsControl)) return "Control characters are not allowed.";
        if (payload.FormatVersion is null)
        {
            return payload.Customer is null && payload.PluginIds is null && payload.Seats is null && payload.SubscriptionId is null && payload.PreviousLicenseId is null
                   && payload.Edition is null && payload.PublisherKeyFingerprint is null && payload.ServiceUrl is null && payload.Hardware is null
                   && payload.OfflineActivation is null && payload.UserSeats is null && payload.NonCommercial is null
                ? null
                : "Format-2 fields need formatVersion 2.";
        }
        return payload.FormatVersion == 2 ? ValidateFormat2(payload) : "formatVersion must be 2 (or absent for format 1).";
    }

    private static string? ValidateFormat2(LicensePayload payload)
    {
        if (payload.InstanceId is not null) return "Format 2 binds installations with seats, not instanceId.";
        if (payload.Customer is not { } customer || !LicenseText.IsEmail(customer.Email)) return "customer.email is required (a valid e-mail address).";
        if (customer.Name is { Length: > 200 } || customer.Organization is { Length: > 200 } || LicenseText.HasControl(customer.Name, customer.Organization))
            return "customer name and organization: at most 200 characters, no control characters.";
        if (payload.PluginIds is not { Count: >= 1 and <= 50 } ids || ids.Any(id => !LicenseText.IsPluginId(id)) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count)
            return "pluginIds: 1-50 distinct plugin ids.";
        if (!ids.Contains(payload.PluginId, StringComparer.Ordinal)) return "pluginId must be one of pluginIds.";
        if (payload.Edition is { Length: 0 or > 100 } || LicenseText.HasControl(payload.Edition)) return "edition: 1-100 characters when present.";
        if (payload.SubscriptionId is not { Length: >= 1 and <= 100 } || LicenseText.HasControl(payload.SubscriptionId)) return "subscriptionId: 1-100 characters.";
        if (payload.PreviousLicenseId is { Length: 0 or > 100 } || LicenseText.HasControl(payload.PreviousLicenseId)) return "previousLicenseId: 1-100 characters when present.";
        if (payload.PreviousLicenseId == payload.LicenseId) return "previousLicenseId must differ from licenseId.";
        if (payload.PublisherKeyFingerprint is null || PublisherKeys.NormalizeFingerprint(payload.PublisherKeyFingerprint) != payload.PublisherKeyFingerprint)
            return "publisherKeyFingerprint: 64 lower-case hex characters.";
        if (payload.ServiceUrl is { } service && (!Uri.TryCreate(service, UriKind.Absolute, out var serviceUri) || serviceUri.Scheme != Uri.UriSchemeHttps || service.Length > 500))
            return "serviceUrl must be an https address.";
        if (payload.Hardware?.Validate() is { } hardwareProblem) return hardwareProblem;
        if (payload.Seats is not { } seats) return "seats are required.";
        if (seats.Count is < 1 or > 10000) return "seats.count must be between 1 and 10000.";
        if (!LicenseSeatKinds.IsValid(seats.Kind)) return "seats.kind must be 'installation', 'server', 'worker' or 'user'.";
        if (payload.UserSeats is < 1 or > 100_000) return "userSeats must be between 1 and 100000 when present.";
        if (payload.NonCommercial is { } nonCommercial
            && (nonCommercial.TermsVersion is not { Length: >= 1 and <= 40 } || LicenseText.HasControl(nonCommercial.TermsVersion)
                || nonCommercial.ConfirmedAt == default || nonCommercial.ReconfirmAfter <= nonCommercial.ConfirmedAt))
            return "nonCommercial needs confirmedAt, a termsVersion of 1-40 characters and reconfirmAfter after confirmedAt.";
        if (seats.Assigned.Select(s => s.Seat).Distinct().Count() > seats.Count) return "More seats are assigned than the license grants.";
        // A seat number may be listed once per machine of the same installation (installation seats on a cluster), never for two installations.
        if (seats.Assigned.GroupBy(s => s.Seat).Any(g => g.Select(s => s.InstanceId?.ToLowerInvariant()).Distinct().Count() > 1 || g.Count(s => s.Machine is null) > 1))
            return "A seat number is assigned twice.";
        foreach (var seat in seats.Assigned)
        {
            if (seat.Seat < 1 || seat.Seat > seats.Count) return $"Seat {seat.Seat} is outside 1-{seats.Count}.";
            if (!LicenseText.IsEmail(seat.Email)) return $"Seat {seat.Seat} needs a valid e-mail.";
            if (seat.InstanceId is { Length: 0 or > 100 } || LicenseText.HasControl(seat.InstanceId)) return $"Seat {seat.Seat}: instanceId 1-100 characters when present.";
            if (seat.HostFingerprint is not null && !SeatBinding.IsHostFingerprint(seat.HostFingerprint)) return $"Seat {seat.Seat}: hostFingerprint must be 32 lower-case hex characters.";
            if (seat.HostFingerprint is not null && seat.InstanceId is null) return $"Seat {seat.Seat}: a host fingerprint needs an instanceId.";
            if (MachineFingerprint.Validate(seat.Machine) is { } machineProblem) return $"Seat {seat.Seat}: {machineProblem}";
            if (seat.Machine is not null && seat.InstanceId is null) return $"Seat {seat.Seat}: a machine binding needs an instanceId.";
        }
        var bound = seats.Assigned.Where(s => s.InstanceId is not null).ToList();
        if (!LicenseSeatKinds.IsPerServer(seats.Kind)
            && bound.GroupBy(s => s.InstanceId!.ToLowerInvariant()).Any(g => g.Select(s => s.Seat).Distinct().Count() > 1))
            return "An installation holds at most one seat of an installation license.";
        if (seats.Revoked.Count > 1000 || seats.Revoked.Any(r => r is not { Length: >= 1 and <= 100 })) return "seats.revoked: at most 1000 certificate ids.";
        return null;
    }

    private static LicenseCheck Invalid(string message) => new(PluginLicenseStates.Invalid, message, null, null, null);
}

/// <summary>Small text checks shared by the license formats.</summary>
internal static class LicenseText
{
    public static bool IsEmail(string? email)
    {
        if (email is not { Length: >= 3 and <= 254 } || email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return false;
        var at = email.IndexOf('@');
        return at > 0 && at < email.Length - 1 && email.IndexOf('@', at + 1) < 0;
    }

    public static bool HasControl(params string?[] values) => values.Any(v => v is not null && v.Any(char.IsControl));

    public static bool IsPluginId(string? id) =>
        id is { Length: >= 1 and <= 100 } && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-')
        && id[0] is not ('.' or '-') && id[^1] is not ('.' or '-') && !id.Contains("..", StringComparison.Ordinal) && !id.Contains("--", StringComparison.Ordinal)
        && !id.Contains(".-", StringComparison.Ordinal) && !id.Contains("-.", StringComparison.Ordinal);
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(LicenseDocument))]
[JsonSerializable(typeof(LicensePayload))]
[JsonSerializable(typeof(LicenseRefreshRequest))]
[JsonSerializable(typeof(LicenseBundleDocument))]
[JsonSerializable(typeof(SignedSeatDocument))]
[JsonSerializable(typeof(SeatActivationRequest))]
[JsonSerializable(typeof(SeatCertificate))]
[JsonSerializable(typeof(SeatDeactivationReceipt))]
internal sealed partial class LicensingJson : JsonSerializerContext;
