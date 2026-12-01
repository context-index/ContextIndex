// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;

namespace ContextIndex.Plugins.Signing;

/// <summary>
/// A publisher key pair. The private key never leaves the publisher's machine: it signs plugin packages and license files. The
/// public key (and its fingerprint) is what administrators trust and what licensed plugins embed.
/// </summary>
/// <param name="PrivateKeyPem">PKCS#8 PEM (encrypted with a password when one was given).</param>
/// <param name="PublicKey">Base64 of the DER-encoded SubjectPublicKeyInfo.</param>
/// <param name="Fingerprint">SHA-256 of the SubjectPublicKeyInfo (64 lower-case hex characters).</param>
public sealed record PublisherKeyPair(string PrivateKeyPem, string PublicKey, string Fingerprint, string Algorithm);

/// <summary>
/// Publisher keys: ECDSA over NIST P-256 (default) or P-384 with SHA-256/SHA-384, using only the cryptography built into .NET
/// (Windows CNG, OpenSSL on Linux, Apple Security on macOS). Signatures use the fixed-size IEEE P1363 encoding (r || s).
/// </summary>
public static class PublisherKeys
{
    public const string EcdsaP256 = "ECDSA-P256-SHA256";
    public const string EcdsaP384 = "ECDSA-P384-SHA384";

    /// <summary>Supported signature algorithms.</summary>
    public static IReadOnlyList<string> Algorithms { get; } = [EcdsaP256, EcdsaP384];

    /// <summary>Generates a new key pair. With a password the private key PEM is encrypted (PBES2, AES-256-CBC, 600 000 iterations).</summary>
    public static PublisherKeyPair Generate(string algorithm = EcdsaP256, string? password = null)
    {
        using var key = ECDsa.Create(algorithm switch
        {
            EcdsaP256 => ECCurve.NamedCurves.nistP256,
            EcdsaP384 => ECCurve.NamedCurves.nistP384,
            _ => throw new ArgumentException($"Unsupported algorithm '{algorithm}' (supported: {string.Join(", ", Algorithms)}).", nameof(algorithm)),
        });
        var spki = key.ExportSubjectPublicKeyInfo();
        var pem = string.IsNullOrEmpty(password)
            ? key.ExportPkcs8PrivateKeyPem()
            : key.ExportEncryptedPkcs8PrivateKeyPem(password, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000));
        return new PublisherKeyPair(pem, Convert.ToBase64String(spki), Fingerprint(spki), algorithm);
    }

    /// <summary>SHA-256 over the DER SubjectPublicKeyInfo, lower-case hex.</summary>
    public static string Fingerprint(ReadOnlySpan<byte> subjectPublicKeyInfo) => Convert.ToHexStringLower(SHA256.HashData(subjectPublicKeyInfo));

    /// <summary>Fingerprint of a public key given as PEM or Base64 SubjectPublicKeyInfo.</summary>
    public static string Fingerprint(string publicKey) => Fingerprint(ParsePublicKey(publicKey));

    /// <summary>Groups a fingerprint for display: <c>ab12 cd34 …</c> (16 groups of four).</summary>
    public static string FormatFingerprint(string fingerprint)
    {
        var builder = new StringBuilder(fingerprint.Length + fingerprint.Length / 4);
        for (var i = 0; i < fingerprint.Length; i++)
        {
            if (i > 0 && i % 4 == 0) builder.Append(' ');
            builder.Append(fingerprint[i]);
        }
        return builder.ToString();
    }

    /// <summary>Accepts a fingerprint typed with spaces, colons or upper-case letters; null when it is not 64 hex characters.</summary>
    public static string? NormalizeFingerprint(string? text)
    {
        if (text is null) return null;
        var builder = new StringBuilder(64);
        foreach (var c in text)
        {
            if (c is ' ' or ':' or '-' or '\t') continue;
            if (!Uri.IsHexDigit(c)) return null;
            builder.Append(char.ToLowerInvariant(c));
        }
        return builder.Length == 64 ? builder.ToString() : null;
    }

    /// <summary>
    /// Parses a public key (PEM <c>-----BEGIN PUBLIC KEY-----</c> or Base64 DER SubjectPublicKeyInfo) and returns the DER bytes.
    /// Only ECDSA P-256 and P-384 keys are accepted.
    /// </summary>
    public static byte[] ParsePublicKey(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.Trim();
        if (trimmed.Length is 0 or > 4096) throw new FormatException("A public key is required (PEM or Base64, at most 4096 characters).");
        byte[] der;
        if (trimmed.StartsWith("-----BEGIN", StringComparison.Ordinal))
        {
            if (!PemEncoding.TryFind(trimmed, out var fields) || trimmed[fields.Label] is not "PUBLIC KEY")
                throw new FormatException("Expected a PEM block '-----BEGIN PUBLIC KEY-----'.");
            der = Convert.FromBase64String(trimmed[fields.Base64Data].ToString());
        }
        else
        {
            try { der = Convert.FromBase64String(trimmed); }
            catch (FormatException) { throw new FormatException("The public key is neither PEM nor Base64."); }
        }
        using var key = ImportPublicKey(der);
        return der;
    }

    /// <summary>Imports a DER SubjectPublicKeyInfo; throws <see cref="FormatException"/> for other key types or curves.</summary>
    public static ECDsa ImportPublicKey(ReadOnlySpan<byte> subjectPublicKeyInfo)
    {
        var key = ECDsa.Create();
        try
        {
            key.ImportSubjectPublicKeyInfo(subjectPublicKeyInfo, out var read);
            if (read != subjectPublicKeyInfo.Length) throw new FormatException("Unexpected data after the public key.");
            _ = AlgorithmOf(key);
            return key;
        }
        catch (CryptographicException ex)
        {
            key.Dispose();
            throw new FormatException("The public key is not an ECDSA P-256 or P-384 SubjectPublicKeyInfo: " + ex.Message, ex);
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    /// <summary>Imports a PKCS#8 private key PEM (encrypted when a password is given).</summary>
    public static ECDsa ImportPrivateKey(string pem, string? password = null)
    {
        var key = ECDsa.Create();
        try
        {
            if (string.IsNullOrEmpty(password)) key.ImportFromPem(pem);
            else key.ImportFromEncryptedPem(pem, password);
            _ = AlgorithmOf(key);
            return key;
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            key.Dispose();
            throw new FormatException("The private key cannot be read (PKCS#8 PEM of an ECDSA P-256/P-384 key; encrypted keys need the password): " + ex.Message, ex);
        }
    }

    /// <summary>The signature algorithm for a key (by curve size).</summary>
    public static string AlgorithmOf(ECDsa key) => key.KeySize switch
    {
        256 => EcdsaP256,
        384 => EcdsaP384,
        _ => throw new FormatException($"Unsupported key size {key.KeySize} (ECDSA P-256 or P-384 required)."),
    };

    internal static HashAlgorithmName HashOf(string algorithm) => algorithm switch
    {
        EcdsaP256 => HashAlgorithmName.SHA256,
        EcdsaP384 => HashAlgorithmName.SHA384,
        _ => throw new FormatException($"Unsupported signature algorithm '{algorithm}'."),
    };

    /// <summary>Signs data (IEEE P1363 signature) and returns the algorithm name with the signature.</summary>
    public static (string Algorithm, byte[] Signature) Sign(ECDsa privateKey, ReadOnlySpan<byte> data)
    {
        var algorithm = AlgorithmOf(privateKey);
        return (algorithm, privateKey.SignData(data, HashOf(algorithm), DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    /// <summary>Verifies a signature; false for a wrong algorithm/key combination or a bad signature (never throws for bad input).</summary>
    public static bool Verify(ReadOnlySpan<byte> subjectPublicKeyInfo, string algorithm, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        try
        {
            using var key = ImportPublicKey(subjectPublicKeyInfo);
            if (!string.Equals(AlgorithmOf(key), algorithm, StringComparison.Ordinal)) return false;
            return key.VerifyData(data, signature, HashOf(algorithm), DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return false;
        }
    }
}
