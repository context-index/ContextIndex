using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Core.Plugins;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.Plugins.Licensing;

/// <summary>What a license grants (the signed payload of a license file).</summary>
public sealed record LicensePayload
{
    public string LicenseId { get; init; } = "";
    /// <summary>The plugin id (manifest id) the license is for.</summary>
    public string PluginId { get; init; } = "";
    public string Licensee { get; init; } = "";
    /// <summary>The ContextIndex installation the license is bound to (<see cref="IPluginHost.GetInstanceIdAsync"/>); null = not bound.</summary>
    public string? InstanceId { get; init; }
    public DateTimeOffset IssuedAt { get; init; }
    public DateTimeOffset? NotBefore { get; init; }
    /// <summary>End of the license; null = perpetual.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }
    /// <summary>Days after <see cref="ExpiresAt"/> in which the plugin keeps working and warns (0-365).</summary>
    public int GraceDays { get; init; }
    public IReadOnlyList<string> Features { get; init; } = [];
    /// <summary>Optional online refresh: the license must be renewed within <see cref="LicenseRefreshTerms.MaxOfflineDays"/> of its issue date.</summary>
    public LicenseRefreshTerms? Refresh { get; init; }
}

/// <param name="Url">HTTPS endpoint of the publisher's license service (contract: docs/LICENSING.md).</param>
/// <param name="MaxOfflineDays">Days the license stays usable without a successful refresh (1-3650).</param>
public sealed record LicenseRefreshTerms(string Url, int MaxOfflineDays);

/// <summary>The license file (<c>.cilic</c>, JSON): the Base64 payload and the publisher's signature over it.</summary>
public sealed record LicenseDocument
{
    public const string FormatName = "contextindex-license";
    public string Format { get; init; } = FormatName;
    public int FormatVersion { get; init; } = 1;
    public string Algorithm { get; init; } = "";
    public string KeyFingerprint { get; init; } = "";
    /// <summary>Base64 of the UTF-8 JSON <see cref="LicensePayload"/> (signed as is: no canonicalization needed).</summary>
    public string Payload { get; init; } = "";
    public string Signature { get; init; } = "";
}

/// <summary>Result of a license verification.</summary>
/// <param name="State">One of <see cref="PluginLicenseStates"/>.</param>
public sealed record LicenseCheck(string State, string Message, LicensePayload? License, DateTimeOffset? ValidUntil, DateTimeOffset? GraceUntil)
{
    public bool IsUsable => PluginLicenseStates.IsUsable(State);

    public bool HasFeature(string feature) => License?.Features.Contains(feature, StringComparer.Ordinal) == true;
}

/// <summary>Issues license files. Runs on the publisher's machine only (it needs the publisher's private key).</summary>
public static class LicenseIssuer
{
    public const int MaxLicenseBytes = 64 * 1024;

    public static byte[] Issue(LicensePayload payload, string privateKeyPem, string? password = null)
    {
        var problems = LicenseVerifier.ValidatePayload(payload);
        if (problems is not null) throw new ArgumentException(problems, nameof(payload));
        using var key = PublisherKeys.ImportPrivateKey(privateKeyPem, password);
        var payloadBase64 = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(payload, LicensingJson.Default.LicensePayload));
        var (algorithm, signature) = PublisherKeys.Sign(key, LicenseVerifier.SignedBytes(payloadBase64));
        var document = new LicenseDocument
        {
            Algorithm = algorithm,
            KeyFingerprint = PublisherKeys.Fingerprint(key.ExportSubjectPublicKeyInfo()),
            Payload = payloadBase64,
            Signature = Convert.ToBase64String(signature),
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document, LicensingJson.Default.LicenseDocument);
        if (bytes.Length > MaxLicenseBytes) throw new ArgumentException("The license is larger than 64 KB.", nameof(payload));
        return bytes;
    }
}

/// <summary>
/// Verifies license files with the publisher public key(s) embedded in the plugin. Checks, in this order: format and signature,
/// plugin id, instance binding, validity period (not before, expiry, grace period) and the offline period of refreshable
/// licenses. The time used is the caller's <em>effective</em> time - see <see cref="TamperEvidentClock"/>, which never lets it go
/// backwards.
/// </summary>
public sealed class LicenseVerifier
{
    private const string Header = "contextindex-license/1\n";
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

    /// <summary>Reads a license without verifying it (for display); null when unreadable.</summary>
    public static (LicenseDocument? Document, LicensePayload? Payload) Peek(byte[] licenseFile)
    {
        try
        {
            if (licenseFile.Length > LicenseIssuer.MaxLicenseBytes) return (null, null);
            var document = JsonSerializer.Deserialize(licenseFile, LicensingJson.Default.LicenseDocument);
            if (document is null || document.Format != LicenseDocument.FormatName) return (null, null);
            var payload = JsonSerializer.Deserialize(Convert.FromBase64String(document.Payload), LicensingJson.Default.LicensePayload);
            return (document, payload);
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            return (null, null);
        }
    }

    public LicenseCheck Verify(byte[]? licenseFile, string pluginId, string? instanceId, DateTimeOffset effectiveNow)
    {
        if (licenseFile is null || licenseFile.Length == 0) return new(PluginLicenseStates.Missing, "No license file is installed for this plugin.", null, null, null);
        if (!HasKeys) return Invalid("The plugin has no publisher key to verify licenses with.");
        var (document, _) = Peek(licenseFile);
        if (document is null) return Invalid("The license file cannot be read.");
        if (document.FormatVersion != 1) return Invalid("The license file has an unsupported format version.");
        if (!keys.TryGetValue(document.KeyFingerprint ?? "", out var spki)) return Invalid("The license is signed by a key this plugin does not accept.");
        byte[] signature;
        try { signature = Convert.FromBase64String(document.Signature); }
        catch (FormatException) { return Invalid("The license signature is malformed."); }
        if (!PublisherKeys.Verify(spki, document.Algorithm, SignedBytes(document.Payload), signature))
            return Invalid("The license signature is not valid: the license was modified or not issued by the publisher.");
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
        var graceUntil = payload.ExpiresAt?.AddDays(payload.GraceDays);
        if (!string.Equals(payload.PluginId, pluginId, StringComparison.Ordinal))
            return new(PluginLicenseStates.Invalid, $"The license is for the plugin '{payload.PluginId}', not for '{pluginId}'.", payload, payload.ExpiresAt, graceUntil);
        if (payload.InstanceId is { } bound && !string.Equals(bound, instanceId, StringComparison.OrdinalIgnoreCase))
            return new(PluginLicenseStates.WrongInstance, $"The license is bound to the ContextIndex installation {bound}; this installation is {instanceId ?? "unknown"}.",
                payload, payload.ExpiresAt, graceUntil);
        var start = payload.NotBefore ?? payload.IssuedAt;
        if (effectiveNow + IssueSkew < start)
            return new(PluginLicenseStates.NotYetValid, $"The license is valid from {start:u}.", payload, payload.ExpiresAt, graceUntil);
        if (payload.ExpiresAt is { } expires && effectiveNow > expires)
        {
            return effectiveNow <= graceUntil
                ? new(PluginLicenseStates.Grace, $"The license expired on {expires:u}; the grace period ends on {graceUntil:u}.", payload, expires, graceUntil)
                : new(PluginLicenseStates.Expired, $"The license expired on {expires:u}.", payload, expires, graceUntil);
        }
        if (payload.Refresh is { } refresh && effectiveNow > payload.IssuedAt.AddDays(refresh.MaxOfflineDays))
            return new(PluginLicenseStates.RefreshRequired,
                $"The license has to be refreshed online every {refresh.MaxOfflineDays} day(s); it was issued on {payload.IssuedAt:u}.", payload, payload.ExpiresAt, graceUntil);
        return new(PluginLicenseStates.Valid, payload.ExpiresAt is { } until ? $"Licensed to {payload.Licensee} until {until:u}." : $"Licensed to {payload.Licensee} (perpetual).",
            payload, payload.ExpiresAt, graceUntil);
    }

    internal static byte[] SignedBytes(string payloadBase64) => Encoding.ASCII.GetBytes(Header + payloadBase64);

    internal static string? ValidatePayload(LicensePayload payload)
    {
        if (string.IsNullOrWhiteSpace(payload.LicenseId) || payload.LicenseId.Length > 100) return "licenseId is required (at most 100 characters).";
        if (string.IsNullOrWhiteSpace(payload.PluginId) || payload.PluginId.Length > 100) return "pluginId is required.";
        if (string.IsNullOrWhiteSpace(payload.Licensee) || payload.Licensee.Length > 200) return "licensee is required (at most 200 characters).";
        if (payload.InstanceId is { Length: 0 or > 100 }) return "instanceId must be 1-100 characters when present.";
        if (payload.IssuedAt == default) return "issuedAt is required.";
        if (payload.ExpiresAt is { } expires && expires <= (payload.NotBefore ?? payload.IssuedAt)) return "expiresAt must be after notBefore/issuedAt.";
        if (payload.GraceDays is < 0 or > 365) return "graceDays must be between 0 and 365.";
        if (payload.Features.Count > 100 || payload.Features.Any(f => string.IsNullOrWhiteSpace(f) || f.Length > 100)) return "features: at most 100 non-empty names.";
        if (payload.Refresh is { } refresh &&
            (refresh.MaxOfflineDays is < 1 or > 3650 || !Uri.TryCreate(refresh.Url, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps))
            return "refresh needs an https url and maxOfflineDays between 1 and 3650.";
        var text = string.Concat(payload.LicenseId, payload.PluginId, payload.Licensee, payload.InstanceId);
        return text.Any(char.IsControl) ? "Control characters are not allowed." : null;
    }

    private static LicenseCheck Invalid(string message) => new(PluginLicenseStates.Invalid, message, null, null, null);
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(LicenseDocument))]
[JsonSerializable(typeof(LicensePayload))]
[JsonSerializable(typeof(LicenseRefreshRequest))]
internal sealed partial class LicensingJson : JsonSerializerContext;
