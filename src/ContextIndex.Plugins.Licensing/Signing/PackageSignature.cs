// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContextIndex.Plugins.Signing;

/// <summary>Verification state of a plugin package signature.</summary>
public enum PackageSignatureState
{
    /// <summary>The package has no signature file.</summary>
    Unsigned,
    /// <summary>Signed by a key the administrator (or the configuration) trusts, and every file matches.</summary>
    Trusted,
    /// <summary>Correctly signed, but by a key that is not trusted here: the publisher is unverified.</summary>
    Untrusted,
    /// <summary>The signature does not verify, does not cover exactly the package files, or is malformed: the package was modified.</summary>
    Invalid,
}

/// <param name="Publisher">Publisher name: from the trust store when trusted, else as declared in the signature (unverified).</param>
/// <param name="Fingerprint">SHA-256 fingerprint of the signing key.</param>
public sealed record PackageSignatureVerification(
    PackageSignatureState State,
    string? Publisher,
    string? Fingerprint,
    string? Algorithm,
    DateTimeOffset? SignedAt,
    string Detail);

/// <summary>A publisher key the verifier trusts.</summary>
public sealed record TrustedPublisherKey(string Name, byte[] SubjectPublicKeyInfo);

/// <summary>The <c>signature</c> file of a package (JSON).</summary>
public sealed record PackageSignatureDocument
{
    public const string FormatName = "contextindex-package-signature";

    public string Format { get; init; } = FormatName;
    public int FormatVersion { get; init; } = 1;
    public string Algorithm { get; init; } = "";
    public string KeyFingerprint { get; init; } = "";
    /// <summary>The signing key (Base64 SubjectPublicKeyInfo); only used to describe untrusted signatures - trust comes from the trust store.</summary>
    public string PublicKey { get; init; } = "";
    public string Publisher { get; init; } = "";
    public string PluginId { get; init; } = "";
    public string PluginVersion { get; init; } = "";
    public DateTimeOffset SignedAt { get; init; }
    public IReadOnlyList<PackageSignatureFile> Files { get; init; } = [];
    public string Signature { get; init; } = "";
}

public sealed record PackageSignatureFile(string Path, string Sha256);

/// <summary>
/// Publisher signatures of plugin packages. The signature covers a canonical text: format, algorithm, key fingerprint, publisher,
/// plugin id and version, signing time and one line "sha256 path" per package file (every file except the signature itself,
/// ordered by path). Adding, removing or changing any file - including the manifest - invalidates it.
/// </summary>
public static class PackageSigner
{
    private const string Header = "contextindex-package-signature/1";

    /// <summary>Creates the signature file for the given package files.</summary>
    public static byte[] Sign(IReadOnlyDictionary<string, string> files, string pluginId, string pluginVersion, string publisher,
        string privateKeyPem, string? password = null, DateTimeOffset? signedAt = null)
    {
        if (string.IsNullOrWhiteSpace(publisher) || publisher.Length > 200 || publisher.Any(char.IsControl))
            throw new ArgumentException("The publisher name is required (at most 200 characters, no control characters).", nameof(publisher));
        foreach (var path in files.Keys) PluginPackageArchive.ValidatePath(path);
        using var key = PublisherKeys.ImportPrivateKey(privateKeyPem, password);
        var spki = key.ExportSubjectPublicKeyInfo();
        var document = new PackageSignatureDocument
        {
            Algorithm = PublisherKeys.AlgorithmOf(key),
            KeyFingerprint = PublisherKeys.Fingerprint(spki),
            PublicKey = Convert.ToBase64String(spki),
            Publisher = publisher.Trim(),
            PluginId = pluginId,
            PluginVersion = pluginVersion,
            SignedAt = TruncateToSeconds(signedAt ?? DateTimeOffset.UtcNow),
            Files = files.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => new PackageSignatureFile(f.Key, f.Value.ToLowerInvariant())).ToList(),
        };
        var (_, signature) = PublisherKeys.Sign(key, Canonical(document));
        return JsonSerializer.SerializeToUtf8Bytes(document with { Signature = Convert.ToBase64String(signature) }, SigningJson.Default.PackageSignatureDocument);
    }

    /// <summary>
    /// Verifies a signature file against the package's files (path → SHA-256, without the signature) and the manifest's id and
    /// version. A trusted key verifies with the trusted public key; any other key yields <see cref="PackageSignatureState.Untrusted"/>
    /// at best. Never throws for malformed input.
    /// </summary>
    public static PackageSignatureVerification Verify(byte[]? signatureFile, IReadOnlyDictionary<string, string> files, string? pluginId,
        string? pluginVersion, Func<string, TrustedPublisherKey?> trustedKey)
    {
        if (signatureFile is null) return new(PackageSignatureState.Unsigned, null, null, null, null, "The package is not signed.");
        PackageSignatureDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(signatureFile, SigningJson.Default.PackageSignatureDocument);
        }
        catch (JsonException ex)
        {
            return Invalid(null, "The signature file is not valid JSON: " + ex.Message);
        }
        if (document is null || document.Format != PackageSignatureDocument.FormatName || document.FormatVersion != 1)
            return Invalid(document, "The signature file has an unknown format.");
        if (!PublisherKeys.Algorithms.Contains(document.Algorithm)) return Invalid(document, $"Unsupported signature algorithm '{Clip(document.Algorithm)}'.");
        byte[] embedded;
        byte[] signature;
        try
        {
            embedded = Convert.FromBase64String(document.PublicKey);
            signature = Convert.FromBase64String(document.Signature);
        }
        catch (FormatException)
        {
            return Invalid(document, "The signature or the public key is not Base64.");
        }
        if (!string.Equals(PublisherKeys.Fingerprint(embedded), document.KeyFingerprint, StringComparison.Ordinal))
            return Invalid(document, "The key fingerprint does not match the embedded public key.");
        if (!string.Equals(document.PluginId, pluginId, StringComparison.Ordinal) || !string.Equals(document.PluginVersion, pluginVersion, StringComparison.Ordinal))
            return Invalid(document, $"The signature is for {Clip(document.PluginId)} {Clip(document.PluginVersion)}, the manifest declares {Clip(pluginId)} {Clip(pluginVersion)}.");
        var difference = Difference(document.Files, files);
        if (difference is not null) return Invalid(document, "The package files differ from the signed files: " + difference);
        string canonical;
        try
        {
            foreach (var file in document.Files) PluginPackageArchive.ValidatePath(file.Path);
            if (document.Publisher.Any(char.IsControl)) return Invalid(document, "The publisher name contains control characters.");
            canonical = Encoding.UTF8.GetString(Canonical(document));
        }
        catch (PluginPackageException ex)
        {
            return Invalid(document, ex.Message);
        }
        var data = Encoding.UTF8.GetBytes(canonical);
        var trusted = trustedKey(document.KeyFingerprint);
        if (trusted is not null)
        {
            return PublisherKeys.Verify(trusted.SubjectPublicKeyInfo, document.Algorithm, data, signature)
                ? new(PackageSignatureState.Trusted, trusted.Name, document.KeyFingerprint, document.Algorithm, document.SignedAt,
                    $"Signed by the trusted publisher '{trusted.Name}'.")
                : Invalid(document, "The signature does not verify with the trusted publisher key.");
        }
        return PublisherKeys.Verify(embedded, document.Algorithm, data, signature)
            ? new(PackageSignatureState.Untrusted, Clip(document.Publisher), document.KeyFingerprint, document.Algorithm, document.SignedAt,
                "The signature is intact, but its key is not trusted here: the publisher is unverified.")
            : Invalid(document, "The signature does not verify: the package or its signature was modified.");
    }

    internal static byte[] Canonical(PackageSignatureDocument document)
    {
        var text = new StringBuilder();
        text.Append(Header).Append('\n')
            .Append("algorithm:").Append(document.Algorithm).Append('\n')
            .Append("key:").Append(document.KeyFingerprint).Append('\n')
            .Append("publisher:").Append(document.Publisher).Append('\n')
            .Append("plugin:").Append(document.PluginId).Append('\n')
            .Append("version:").Append(document.PluginVersion).Append('\n')
            .Append("signed-at:").Append(document.SignedAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)).Append('\n');
        foreach (var file in document.Files.OrderBy(f => f.Path, StringComparer.Ordinal))
            text.Append(file.Sha256).Append(' ').Append(file.Path).Append('\n');
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private static string? Difference(IReadOnlyList<PackageSignatureFile> signed, IReadOnlyDictionary<string, string> actual)
    {
        var expected = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in signed)
            if (!expected.TryAdd(file.Path ?? "", file.Sha256 ?? "")) return $"'{Clip(file.Path)}' is listed twice.";
        var changes = new List<string>();
        changes.AddRange(actual.Keys.Where(p => !expected.ContainsKey(p)).Order(StringComparer.Ordinal).Select(p => "added " + Clip(p)));
        changes.AddRange(actual.Where(a => expected.TryGetValue(a.Key, out var hash) && !string.Equals(hash, a.Value, StringComparison.OrdinalIgnoreCase))
            .Select(a => "changed " + Clip(a.Key)));
        changes.AddRange(expected.Keys.Where(p => !actual.ContainsKey(p)).Order(StringComparer.Ordinal).Select(p => "missing " + Clip(p)));
        return changes.Count == 0 ? null : string.Join(", ", changes.Take(10)) + (changes.Count > 10 ? ", …" : "") + ".";
    }

    private static PackageSignatureVerification Invalid(PackageSignatureDocument? document, string detail) =>
        new(PackageSignatureState.Invalid, document is null ? null : Clip(document.Publisher), document?.KeyFingerprint is { Length: 64 } f ? f : null,
            document?.Algorithm is { } a && PublisherKeys.Algorithms.Contains(a) ? a : null, document?.SignedAt, detail);

    private static DateTimeOffset TruncateToSeconds(DateTimeOffset value) =>
        new(value.UtcDateTime.Ticks - value.UtcDateTime.Ticks % TimeSpan.TicksPerSecond, TimeSpan.Zero);

    private static string Clip(string? value)
    {
        var clean = new string((value ?? "").Where(c => !char.IsControl(c)).ToArray());
        return clean.Length > 120 ? clean[..120] : clean;
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PackageSignatureDocument))]
internal sealed partial class SigningJson : JsonSerializerContext;
