// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.Plugins.Licensing;

/// <summary>Binding of a seat to a server: a fingerprint of the host name, salted with the installation id (the name itself is never stored).</summary>
public static class SeatBinding
{
    /// <summary>32 lower-case hex characters: SHA-256 of <c>contextindex-seat-host/1|instance|HOSTNAME</c>, truncated.</summary>
    public static string HostFingerprint(string instanceId, string machineName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(machineName);
        var text = $"contextindex-seat-host/1|{instanceId.Trim().ToLowerInvariant()}|{machineName.Trim().ToUpperInvariant()}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
    }

    /// <summary>The fingerprint of the machine this code runs on.</summary>
    public static string CurrentHostFingerprint(string instanceId) => HostFingerprint(instanceId, Environment.MachineName);

    public static bool IsHostFingerprint(string? value) => value is { Length: 32 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}

/// <summary>The envelope of the seat files: a signed (or, without an installation key, hashed) Base64 payload.</summary>
public sealed record SignedSeatDocument
{
    public string Format { get; init; } = "";
    public int FormatVersion { get; init; } = 1;
    /// <summary><c>ECDSA-P256-SHA256</c>, <c>ECDSA-P384-SHA384</c>, or <c>SHA-256</c> for an integrity hash without a key.</summary>
    public string Algorithm { get; init; } = "";
    /// <summary>Fingerprint of the signing key (empty for <c>SHA-256</c>).</summary>
    public string KeyFingerprint { get; init; } = "";
    /// <summary>Installation-signed files carry the installation's public key (Base64 SubjectPublicKeyInfo); null for publisher-signed files.</summary>
    public string? PublicKey { get; init; }
    public string Payload { get; init; } = "";
    public string Signature { get; init; } = "";
}

/// <summary>Why an installation asks for a seat (<see cref="SeatActivationRequest.Purpose"/>).</summary>
public static class SeatActivationPurposes
{
    /// <summary>A seat for this installation (or another server of it): a free seat, or the reserved seat <see cref="SeatActivationRequest.Seat"/>.</summary>
    public const string Activation = "activation";
    /// <summary>
    /// The installation's seat moves to new hardware (<see cref="SeatActivationRequest.PreviousCertificateId"/> or the seat number names it): the
    /// publisher revokes the old binding and counts the transfer against the transfer limit of the subscription.
    /// </summary>
    public const string HardwareTransfer = "hardware-transfer";

    public static bool IsValid(string? purpose) => purpose is Activation or HardwareTransfer;
}

/// <summary>An installation asks the publisher for a seat (<c>.ciseatreq</c>, signed with the installation key).</summary>
public sealed record SeatActivationRequest
{
    public BuildAttestation? BuildAttestation { get; init; }
    public string RequestId { get; init; } = "";
    public string LicenseId { get; init; } = "";
    public string SubscriptionId { get; init; } = "";
    public IReadOnlyList<string> PluginIds { get; init; } = [];
    public string InstanceId { get; init; } = "";
    /// <summary>Server seats: the fingerprint of the requesting server.</summary>
    public string? HostFingerprint { get; init; }
    /// <summary>The e-mail of the person the seat is for (an account of the installation).</summary>
    public string Email { get; init; } = "";
    /// <summary>A seat number the installation asks for (a reserved seat, or the seat it replaces); null = any free seat.</summary>
    public int? Seat { get; init; }
    public DateTimeOffset RequestedAt { get; init; }
    public string? InstallationKeyFingerprint { get; init; }
    public string? ProductVersion { get; init; }
    /// <summary>Seat replacement: the Base64 deactivation receipt of the seat this activation replaces.</summary>
    public string? ReplacesReceipt { get; init; }
    /// <summary>The hardware binding of the requesting machine (<see cref="MachineIdentity.Fingerprint"/>: salted hashes, never the identifiers).</summary>
    public IReadOnlyDictionary<string, string>? Machine { get; init; }
    /// <summary><see cref="SeatActivationPurposes"/> (default <c>activation</c>).</summary>
    public string Purpose { get; init; } = SeatActivationPurposes.Activation;
    /// <summary>Hardware transfer: the seat certificate bound to the old hardware (null when the seat is assigned in the license).</summary>
    public string? PreviousCertificateId { get; init; }
}

/// <summary>The publisher grants a seat to one installation (<c>.ciseat</c>, signed with the publisher key).</summary>
public sealed record SeatCertificate
{
    public string CertificateId { get; init; } = "";
    /// <summary>The license the seat was granted against (the certificate is valid for every license of <see cref="SubscriptionId"/>).</summary>
    public string LicenseId { get; init; } = "";
    public string SubscriptionId { get; init; } = "";
    public IReadOnlyList<string> PluginIds { get; init; } = [];
    public int Seat { get; init; }
    public string Email { get; init; } = "";
    public string InstanceId { get; init; } = "";
    public string? HostFingerprint { get; init; }
    public string? InstallationKeyFingerprint { get; init; }
    public string? RequestId { get; init; }
    public DateTimeOffset IssuedAt { get; init; }
    /// <summary>Optional end of the certificate (normally the license term decides).</summary>
    public DateTimeOffset? ValidUntil { get; init; }
    public string PublisherKeyFingerprint { get; init; } = "";
    /// <summary>The hardware the seat is bound to (component hashes of the request); checked on every license check (k of n must match).</summary>
    public IReadOnlyDictionary<string, string>? Machine { get; init; }
}

/// <summary>An installation confirms that it released a seat (<c>.ciseatrcpt</c>, signed with the installation key).</summary>
public sealed record SeatDeactivationReceipt
{
    public string ReceiptId { get; init; } = "";
    /// <summary>The released seat certificate; null for a seat assigned in the license or claimed locally.</summary>
    public string? CertificateId { get; init; }
    public string LicenseId { get; init; } = "";
    public string SubscriptionId { get; init; } = "";
    public int Seat { get; init; }
    public string Email { get; init; } = "";
    public string InstanceId { get; init; } = "";
    public string? HostFingerprint { get; init; }
    public DateTimeOffset DeactivatedAt { get; init; }
    public string? Reason { get; init; }
    public string? InstallationKeyFingerprint { get; init; }
    /// <summary>The machine that released the seat.</summary>
    public IReadOnlyDictionary<string, string>? Machine { get; init; }
}

/// <summary>Result of reading a seat file.</summary>
/// <param name="Integrity"><c>publisher</c> (a trusted publisher signature), <c>installation</c> (signed by the installation key it carries), <c>hash-only</c> (integrity hash, no key) or <c>none</c>.</param>
public sealed record SeatFileCheck<T>(T? Payload, bool Valid, string Integrity, string? KeyFingerprint, string Message) where T : class;

/// <summary>
/// Creates and verifies the seat files exchanged between an installation and the publisher (by hand for offline installations, or
/// through the publisher's license service): activation requests and deactivation receipts are signed by the installation key
/// (proof that the file comes from that installation and was not edited), seat certificates by the publisher key.
/// </summary>
public static class SeatFiles
{
    public const string RequestFormat = "contextindex-seat-request";
    public const string CertificateFormat = "contextindex-seat-certificate";
    public const string ReceiptFormat = "contextindex-seat-receipt";
    /// <summary>Integrity hash without a key (an installation without a key of its own).</summary>
    public const string HashOnly = "SHA-256";
    public const int MaxBytes = 16 * 1024;
    private const int MaxRequestBytes = 128 * 1024;

    /// <summary>The format name of a seat file, a license (<c>contextindex-license</c>), a bundle, or null.</summary>
    public static string? DetectFormat(byte[] file)
    {
        if (file.Length is 0 or > LicenseBundle.MaxBytes) return null;
        try
        {
            using var json = JsonDocument.Parse(file);
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("format", out var format) && format.ValueKind == JsonValueKind.String
                ? format.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static byte[] CreateRequest(SeatActivationRequest request, ECDsa? installationKey)
    {
        if (installationKey is not null)
            request = request with { InstallationKeyFingerprint = PublisherKeys.Fingerprint(installationKey.ExportSubjectPublicKeyInfo()) };
        if (ValidateRequest(request) is { } problem) throw new ArgumentException(problem, nameof(request));
        return Sign(RequestFormat, JsonSerializer.SerializeToUtf8Bytes(request, LicensingJson.Default.SeatActivationRequest), installationKey);
    }

    public static SeatFileCheck<SeatActivationRequest> ReadRequest(byte[] file)
    {
        var (document, payloadBytes, integrity, fingerprint, message) = Open(file, RequestFormat, null);
        if (document is null || payloadBytes is null) return new(null, false, integrity, fingerprint, message);
        var request = Deserialize(payloadBytes, LicensingJson.Default.SeatActivationRequest);
        if (request is null) return new(null, false, integrity, fingerprint, "The activation request content cannot be read.");
        if (ValidateRequest(request) is { } problem) return new(request, false, integrity, fingerprint, "The activation request is invalid: " + problem);
        if (integrity == "installation" && request.InstallationKeyFingerprint != fingerprint)
            return new(request, false, integrity, fingerprint, "The activation request names another installation key than the one that signed it.");
        return new(request, true, integrity, fingerprint, integrity == "installation"
            ? "Signed by the installation key " + PublisherKeys.FormatFingerprint(fingerprint!) + "."
            : "Integrity hash only (the installation has no key of its own): the file was not edited, but its origin is not proven.");
    }

    public static byte[] IssueCertificate(SeatCertificate certificate, string privateKeyPem, string? password = null)
    {
        using var key = PublisherKeys.ImportPrivateKey(privateKeyPem, password);
        certificate = certificate with { PublisherKeyFingerprint = PublisherKeys.Fingerprint(key.ExportSubjectPublicKeyInfo()) };
        if (ValidateCertificate(certificate) is { } problem) throw new ArgumentException(problem, nameof(certificate));
        return Sign(CertificateFormat, JsonSerializer.SerializeToUtf8Bytes(certificate, LicensingJson.Default.SeatCertificate), key, embedPublicKey: false);
    }

    /// <summary>Verifies a seat certificate with the publisher key <paramref name="publisherKey"/> returns for its fingerprint (null = not accepted).</summary>
    public static SeatFileCheck<SeatCertificate> VerifyCertificate(byte[] file, Func<string, byte[]?> publisherKey)
    {
        var (document, payloadBytes, integrity, fingerprint, message) = Open(file, CertificateFormat, publisherKey);
        if (document is null || payloadBytes is null) return new(PeekCertificate(file), false, integrity, fingerprint, message);
        var certificate = Deserialize(payloadBytes, LicensingJson.Default.SeatCertificate);
        if (certificate is null) return new(null, false, integrity, fingerprint, "The seat certificate content cannot be read.");
        if (ValidateCertificate(certificate) is { } problem) return new(certificate, false, integrity, fingerprint, "The seat certificate is invalid: " + problem);
        if (certificate.PublisherKeyFingerprint != fingerprint)
            return new(certificate, false, integrity, fingerprint, "The seat certificate names another publisher key than the one that signed it.");
        return new(certificate, true, integrity, fingerprint, $"Seat {certificate.Seat} for {certificate.InstanceId}, signed by the publisher key {PublisherKeys.FormatFingerprint(fingerprint!)}.");
    }

    /// <summary>Reads a seat certificate without verifying it (for display), or null.</summary>
    public static SeatCertificate? PeekCertificate(byte[] file)
    {
        var document = ReadDocument(file);
        if (document?.Format != CertificateFormat) return null;
        try { return Deserialize(Convert.FromBase64String(document.Payload), LicensingJson.Default.SeatCertificate); }
        catch (FormatException) { return null; }
    }

    public static byte[] CreateReceipt(SeatDeactivationReceipt receipt, ECDsa? installationKey)
    {
        if (installationKey is not null)
            receipt = receipt with { InstallationKeyFingerprint = PublisherKeys.Fingerprint(installationKey.ExportSubjectPublicKeyInfo()) };
        if (ValidateReceipt(receipt) is { } problem) throw new ArgumentException(problem, nameof(receipt));
        return Sign(ReceiptFormat, JsonSerializer.SerializeToUtf8Bytes(receipt, LicensingJson.Default.SeatDeactivationReceipt), installationKey);
    }

    public static SeatFileCheck<SeatDeactivationReceipt> ReadReceipt(byte[] file)
    {
        var (document, payloadBytes, integrity, fingerprint, message) = Open(file, ReceiptFormat, null);
        if (document is null || payloadBytes is null) return new(null, false, integrity, fingerprint, message);
        var receipt = Deserialize(payloadBytes, LicensingJson.Default.SeatDeactivationReceipt);
        if (receipt is null) return new(null, false, integrity, fingerprint, "The receipt content cannot be read.");
        if (ValidateReceipt(receipt) is { } problem) return new(receipt, false, integrity, fingerprint, "The receipt is invalid: " + problem);
        if (integrity == "installation" && receipt.InstallationKeyFingerprint != fingerprint)
            return new(receipt, false, integrity, fingerprint, "The receipt names another installation key than the one that signed it.");
        return new(receipt, true, integrity, fingerprint, integrity == "installation"
            ? "Signed by the installation key " + PublisherKeys.FormatFingerprint(fingerprint!) + "."
            : "Integrity hash only (the installation has no key of its own).");
    }

    private static byte[] Header(string format) => Encoding.ASCII.GetBytes(format + "/1\n");

    private static byte[] SignedBytes(string format, string payloadBase64) => [.. Header(format), .. Encoding.ASCII.GetBytes(payloadBase64)];

    private static byte[] Sign(string format, byte[] payload, ECDsa? key, bool embedPublicKey = true)
    {
        var payloadBase64 = Convert.ToBase64String(payload);
        var data = SignedBytes(format, payloadBase64);
        SignedSeatDocument document;
        if (key is null)
        {
            document = new SignedSeatDocument { Format = format, Algorithm = HashOnly, Payload = payloadBase64, Signature = Convert.ToBase64String(SHA256.HashData(data)) };
        }
        else
        {
            var spki = key.ExportSubjectPublicKeyInfo();
            var (algorithm, signature) = PublisherKeys.Sign(key, data);
            document = new SignedSeatDocument
            {
                Format = format, Algorithm = algorithm, KeyFingerprint = PublisherKeys.Fingerprint(spki), PublicKey = embedPublicKey ? Convert.ToBase64String(spki) : null,
                Payload = payloadBase64, Signature = Convert.ToBase64String(signature),
            };
        }
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document, LicensingJson.Default.SignedSeatDocument);
        if (bytes.Length > (format == RequestFormat ? MaxRequestBytes : MaxBytes)) throw new ArgumentException("The seat file exceeds its size limit.");
        return bytes;
    }

    private static SignedSeatDocument? ReadDocument(byte[] file, int limit = MaxBytes)
    {
        if (file.Length == 0 || file.Length > limit) return null;
        try { return JsonSerializer.Deserialize(file, LicensingJson.Default.SignedSeatDocument); }
        catch (JsonException) { return null; }
    }

    /// <summary>Checks the envelope: format, then the publisher signature (when <paramref name="publisherKey"/> is given), the embedded installation key, or the hash.</summary>
    private static (SignedSeatDocument? Document, byte[]? Payload, string Integrity, string? Fingerprint, string Message) Open(byte[] file, string format,
        Func<string, byte[]?>? publisherKey)
    {
        var document = ReadDocument(file, format == RequestFormat ? MaxRequestBytes : MaxBytes);
        if (document is null || document.Format != format) return (null, null, "none", null, $"This is not a {Describe(format)} (or it exceeds the size limit).");
        if (document.FormatVersion != 1) return (null, null, "none", null, $"The {Describe(format)} has an unsupported format version.");
        byte[] signature, payload;
        try
        {
            signature = Convert.FromBase64String(document.Signature);
            payload = Convert.FromBase64String(document.Payload);
        }
        catch (FormatException)
        {
            return (null, null, "none", null, $"The {Describe(format)} is malformed.");
        }
        var data = SignedBytes(format, document.Payload);
        if (publisherKey is not null)
        {
            var spki = publisherKey(document.KeyFingerprint ?? "");
            if (spki is null) return (null, null, "none", document.KeyFingerprint, $"The {Describe(format)} is signed by a publisher key that is not accepted.");
            return PublisherKeys.Verify(spki, document.Algorithm, data, signature)
                ? (document, payload, "publisher", document.KeyFingerprint, "")
                : (null, null, "none", document.KeyFingerprint, $"The signature of the {Describe(format)} is not valid: the file was modified.");
        }
        if (document.Algorithm == HashOnly)
        {
            return CryptographicOperations.FixedTimeEquals(SHA256.HashData(data), signature)
                ? (document, payload, "hash-only", null, "")
                : (null, null, "none", null, $"The {Describe(format)} was modified (its integrity hash does not match).");
        }
        if (document.PublicKey is null) return (null, null, "none", null, $"The {Describe(format)} carries no key to verify it with.");
        byte[] embedded;
        try { embedded = PublisherKeys.ParsePublicKey(document.PublicKey); }
        catch (FormatException) { return (null, null, "none", null, $"The key of the {Describe(format)} cannot be read."); }
        var fingerprint = PublisherKeys.Fingerprint(embedded);
        if (fingerprint != document.KeyFingerprint) return (null, null, "none", fingerprint, $"The key fingerprint of the {Describe(format)} does not match its key.");
        return PublisherKeys.Verify(embedded, document.Algorithm, data, signature)
            ? (document, payload, "installation", fingerprint, "")
            : (null, null, "none", fingerprint, $"The signature of the {Describe(format)} is not valid: the file was modified.");
    }

    private static string Describe(string format) => format switch
    {
        RequestFormat => "seat activation request",
        CertificateFormat => "seat certificate",
        ReceiptFormat => "seat deactivation receipt",
        _ => format,
    };

    private static T? Deserialize<T>(byte[] payload, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type) where T : class
    {
        try { return JsonSerializer.Deserialize(payload, type); }
        catch (JsonException) { return null; }
    }

    private static string? Common(string id, string idName, string licenseId, string subscriptionId, string instanceId, string email, string? hostFingerprint)
    {
        if (id is not { Length: >= 1 and <= 100 } || LicenseText.HasControl(id)) return $"{idName}: 1-100 characters.";
        if (licenseId is not { Length: >= 1 and <= 100 } || subscriptionId is not { Length: >= 1 and <= 100 } || LicenseText.HasControl(licenseId, subscriptionId))
            return "licenseId and subscriptionId: 1-100 characters.";
        if (instanceId is not { Length: >= 1 and <= 100 } || LicenseText.HasControl(instanceId)) return "instanceId: 1-100 characters.";
        if (!LicenseText.IsEmail(email)) return "A valid e-mail is required.";
        if (hostFingerprint is not null && !SeatBinding.IsHostFingerprint(hostFingerprint)) return "hostFingerprint: 32 lower-case hex characters.";
        return null;
    }

    private static string? Plugins(IReadOnlyList<string> pluginIds) =>
        pluginIds is { Count: >= 1 and <= 50 } && pluginIds.All(LicenseText.IsPluginId) ? null : "pluginIds: 1-50 plugin ids.";

    internal static string? ValidateRequest(SeatActivationRequest r) =>
        Common(r.RequestId, "requestId", r.LicenseId, r.SubscriptionId, r.InstanceId, r.Email, r.HostFingerprint) ?? Plugins(r.PluginIds)
        ?? (r.Seat is < 1 or > 10000 ? "seat: 1-10000 when present." : null)
        ?? (r.RequestedAt == default ? "requestedAt is required." : null)
        ?? (r.ProductVersion is { Length: > 64 } ? "productVersion: at most 64 characters." : null)
        ?? (r.ReplacesReceipt is { Length: > 12 * 1024 } ? "The attached receipt is too large." : null)
        ?? (SeatActivationPurposes.IsValid(r.Purpose) ? null : "purpose: activation or hardware-transfer.")
        ?? (r.PreviousCertificateId is { Length: 0 or > 100 } || LicenseText.HasControl(r.PreviousCertificateId) ? "previousCertificateId: 1-100 characters when present." : null)
        ?? (r.Purpose == SeatActivationPurposes.HardwareTransfer && r.PreviousCertificateId is null && r.Seat is null
            ? "A hardware transfer names the previous seat certificate or the seat number." : null)
        ?? MachineFingerprint.Validate(r.Machine);

    internal static string? ValidateCertificate(SeatCertificate c) =>
        Common(c.CertificateId, "certificateId", c.LicenseId, c.SubscriptionId, c.InstanceId, c.Email, c.HostFingerprint) ?? Plugins(c.PluginIds)
        ?? (c.Seat is < 1 or > 10000 ? "seat: 1-10000." : null)
        ?? (c.IssuedAt == default ? "issuedAt is required." : null)
        ?? (c.ValidUntil is { } until && until <= c.IssuedAt ? "validUntil must be after issuedAt." : null)
        ?? (PublisherKeys.NormalizeFingerprint(c.PublisherKeyFingerprint) != c.PublisherKeyFingerprint ? "publisherKeyFingerprint: 64 lower-case hex characters." : null)
        ?? MachineFingerprint.Validate(c.Machine);

    internal static string? ValidateReceipt(SeatDeactivationReceipt r) =>
        Common(r.ReceiptId, "receiptId", r.LicenseId, r.SubscriptionId, r.InstanceId, r.Email, r.HostFingerprint)
        ?? (r.Seat is < 1 or > 10000 ? "seat: 1-10000." : null)
        ?? (r.CertificateId is { Length: 0 or > 100 } ? "certificateId: 1-100 characters when present." : null)
        ?? (r.DeactivatedAt == default ? "deactivatedAt is required." : null)
        ?? (r.Reason is { Length: > 500 } || LicenseText.HasControl(r.Reason) ? "reason: at most 500 characters." : null)
        ?? MachineFingerprint.Validate(r.Machine);
}
