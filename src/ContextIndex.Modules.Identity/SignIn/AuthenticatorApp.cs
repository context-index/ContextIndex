// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;
using OtpNet;

namespace ContextIndex.Modules.Identity.SignIn;

/// <summary>
/// Authenticator apps (TOTP, RFC 6238 with HMAC-SHA1, 6 digits, 30-second steps; what Google Authenticator, Microsoft Authenticator, Aegis,
/// 1Password and others support). Codes are computed with Otp.NET and compared in constant time for the previous, the current and the next
/// step (a clock drift of ±30 seconds); a step that was already accepted is refused (no replay). Works offline: nothing is sent anywhere.
/// </summary>
public static class AuthenticatorApp
{
    public const int KeyBytes = 20;
    public const int Digits = 6;
    public const int StepSeconds = 30;
    /// <summary>Accepted steps before and after the current one.</summary>
    public const int Drift = 1;

    /// <summary>A new random key (160 bits) in Base32 without padding (32 characters).</summary>
    public static string NewKey() => Base32Encoding.ToString(RandomNumberGenerator.GetBytes(KeyBytes)).TrimEnd('=');

    /// <summary>The key as shown for manual entry: lower case in groups of four ("abcd efgh …").</summary>
    public static string FormatKey(string key)
    {
        var text = new StringBuilder();
        for (var i = 0; i < key.Length; i++)
        {
            if (i > 0 && i % 4 == 0) text.Append(' ');
            text.Append(char.ToLowerInvariant(key[i]));
        }
        return text.ToString();
    }

    /// <summary>The <c>otpauth://</c> URI of the QR code (issuer and account in the label and as issuer parameter).</summary>
    public static string Uri(string issuer, string account, string key) =>
        $"otpauth://totp/{System.Uri.EscapeDataString(issuer)}:{System.Uri.EscapeDataString(account)}?secret={key}&issuer={System.Uri.EscapeDataString(issuer)}" +
        $"&algorithm=SHA1&digits={Digits}&period={StepSeconds}";

    /// <summary>The code with spaces and dashes removed, or null when it is not 6 digits.</summary>
    public static string? NormalizeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 20) return null;
        var digits = new string(code.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
        return digits.Length == Digits && digits.All(char.IsAsciiDigit) ? digits : null;
    }

    /// <summary>The time step of <paramref name="now"/>.</summary>
    public static long StepOf(DateTimeOffset now) => now.ToUnixTimeSeconds() / StepSeconds;

    /// <summary>The code of <paramref name="key"/> at <paramref name="time"/> (tests and the setup preview).</summary>
    public static string Code(string key, DateTimeOffset time) =>
        new Totp(Base32Encoding.ToBytes(key), StepSeconds, OtpHashMode.Sha1, Digits).ComputeTotp(time.UtcDateTime);

    /// <summary>
    /// The matching time step when <paramref name="code"/> is the code of the previous, current or next step and newer than
    /// <paramref name="lastStep"/>; otherwise null. All three candidates are always computed and compared in constant time.
    /// </summary>
    public static long? Verify(string key, string? code, long lastStep, DateTimeOffset now)
    {
        var normalized = NormalizeCode(code);
        byte[] secret;
        try
        {
            secret = Base32Encoding.ToBytes(key);
        }
        catch (ArgumentException)
        {
            return null;
        }
        var totp = new Totp(secret, StepSeconds, OtpHashMode.Sha1, Digits);
        var given = Encoding.ASCII.GetBytes(normalized ?? "------");
        var current = StepOf(now);
        long? matched = null;
        for (var offset = -Drift; offset <= Drift; offset++)
        {
            var step = current + offset;
            var expected = Encoding.ASCII.GetBytes(totp.ComputeTotp(DateTimeOffset.FromUnixTimeSeconds(step * StepSeconds).UtcDateTime));
            if (CryptographicOperations.FixedTimeEquals(expected, given) && normalized is not null && step > lastStep) matched ??= step;
        }
        CryptographicOperations.ZeroMemory(secret);
        return matched;
    }
}
