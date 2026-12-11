// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// One-time enrollment codes: 12 Crockford base32 characters shown as <c>XXXX-XXXX-XXXX</c> (60 random bits). Input is forgiving (lower case,
/// spaces and dashes, I/L for 1 and O for 0); only the SHA-256 of the normalized code is stored.
/// </summary>
public static class EnrollmentCodes
{
    /// <summary>The Crockford base32 alphabet (no I, L, O, U).</summary>
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>The number of code characters (without the dashes).</summary>
    public const int Length = 12;

    /// <summary>The characters a throttle groups attempts by (the first group of the code).</summary>
    public const int PrefixLength = 4;

    /// <summary>A new random code in its display form (<c>XXXX-XXXX-XXXX</c>).</summary>
    public static string Generate()
    {
        Span<char> chars = stackalloc char[Length];
        for (var i = 0; i < Length; i++) chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return Display(new string(chars));
    }

    /// <summary>The 12 code characters of <paramref name="input"/> in upper case, or null when it is not a well-formed code.</summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 40) return null;
        var normalized = new StringBuilder(Length);
        foreach (var raw in input)
        {
            if (raw is '-' or ' ' or '\t') continue;
            var c = char.ToUpperInvariant(raw) switch
            {
                'I' or 'L' => '1',
                'O' => '0',
                var other => other,
            };
            if (Alphabet.IndexOf(c) < 0 || normalized.Length == Length) return null;
            normalized.Append(c);
        }
        return normalized.Length == Length ? normalized.ToString() : null;
    }

    /// <summary>The display form of normalized code characters (<c>XXXX-XXXX-XXXX</c>).</summary>
    public static string Display(string normalized) => $"{normalized[..4]}-{normalized[4..8]}-{normalized[8..]}";

    /// <summary>The stored hash of a normalized code (SHA-256, lower-case hex).</summary>
    public static string Hash(string normalized) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
}

/// <summary>
/// Device tokens: <c>cid_</c> followed by 32 random bytes in Base64url. Only the first <see cref="ClientAgentProtocol.DeviceTokenLookupLength"/>
/// characters (for the lookup) and the SHA-256 are stored, like API keys.
/// </summary>
public static class DeviceTokens
{
    public static string Generate() => ClientAgentProtocol.DeviceTokenPrefix + Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string Prefix(string token) => token[..ClientAgentProtocol.DeviceTokenLookupLength];

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Compares a presented token's hash with a stored hash in constant time.</summary>
    public static bool Matches(string storedHash, string presentedHash) =>
        storedHash.Length == presentedHash.Length && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(storedHash), Encoding.ASCII.GetBytes(presentedHash));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
