// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;

namespace ContextIndex.Infrastructure.ClientAgents;

/// <summary>
/// The owner's signature of a release's <c>SHA256SUMS.txt</c> (<c>SHA256SUMS.txt.sig</c>, docs: installation/verify-download): ECDSA P-256 over
/// SHA-256, DER encoded, made offline with the release signing key the release pipeline never has. The public key is the one published as
/// <c>keys/release-signing.pub</c>; it is built in here (with its SPKI SHA-256 pinned by a test), so a changed key file on the server cannot
/// make a forged checksum list pass.
/// </summary>
public static class ReleaseSignature
{
    /// <summary>The signature file of the checksum list.</summary>
    public const string FileName = "SHA256SUMS.txt.sig";

    /// <summary>The SHA-256 of the public key's SubjectPublicKeyInfo (as <c>scripts/release/verify-owner-signature.sh</c> pins it).</summary>
    public const string PinnedFingerprint = "8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40";

    /// <summary>The largest signature file that is read (a DER ECDSA P-256 signature has at most 72 bytes).</summary>
    public const int MaxSignatureBytes = 1024;

    /// <summary>The owner's release signing public key (<c>keys/release-signing.pub</c>).</summary>
    public const string PublicKeyPem = """
        -----BEGIN PUBLIC KEY-----
        MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjfqGYChp+AyFZyQQQSelBZzZnffs
        ftAYlAurTDpGVdFdrriDUV+aCvSPig/zlZK6/Yi8QhPnziqjeRIPn8/1Dw==
        -----END PUBLIC KEY-----
        """;

    /// <summary>The SHA-256 of the SubjectPublicKeyInfo of <paramref name="pem"/>, lower-case hex.</summary>
    public static string Fingerprint(string pem)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(pem);
        return Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo()));
    }

    /// <summary>True when <paramref name="signature"/> is the owner's signature of <paramref name="checksums"/> (by default with the built-in key).</summary>
    public static bool Verify(ReadOnlySpan<byte> checksums, ReadOnlySpan<byte> signature, string? publicKeyPem = null)
    {
        if (signature.Length is 0 or > MaxSignatureBytes) return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKeyPem ?? PublicKeyPem);
            return key.VerifyData(checksums, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
