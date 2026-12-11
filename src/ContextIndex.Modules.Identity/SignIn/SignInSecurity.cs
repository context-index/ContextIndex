// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace ContextIndex.Modules.Identity.SignIn;

/// <summary>Why a one-time code was not sent.</summary>
public enum CodeIssueOutcome
{
    Issued,
    /// <summary>The previous code was sent less than <see cref="OneTimeCodeStore.ResendInterval"/> ago.</summary>
    TooSoon,
    /// <summary>More than <see cref="OneTimeCodeStore.MaxSendsPerWindow"/> codes in <see cref="OneTimeCodeStore.SendWindow"/>.</summary>
    TooMany,
}

/// <summary>A code to send, or why none is sent.</summary>
public sealed record CodeIssue(CodeIssueOutcome Outcome, string? Code, TimeSpan RetryAfter);

/// <summary>
/// One-time codes sent by e-mail or SMS (sign-in step and verification of a new address or phone number): 6 random digits, valid
/// <see cref="Lifetime"/>, accepted once, at most <see cref="MaxAttempts"/> guesses per code; only a salted SHA-256 hash is kept, in memory.
/// Sending is limited per key: one code per <see cref="ResendInterval"/>, at most <see cref="MaxSendsPerWindow"/> per <see cref="SendWindow"/>.
/// A new code replaces the previous one.
/// </summary>
public sealed class OneTimeCodeStore(TimeProvider? clock = null)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendInterval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan SendWindow = TimeSpan.FromMinutes(15);
    public const int MaxSendsPerWindow = 5;
    public const int MaxAttempts = 5;
    private const int MaxEntries = 10_000;

    private sealed class Entry
    {
        public byte[] Salt = [];
        public byte[] Hash = [];
        public string Target = "";
        public DateTimeOffset Expires;
        public int AttemptsLeft;
        public readonly List<DateTimeOffset> Sends = [];
    }

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, Entry> entries = new(StringComparer.Ordinal);

    public static string Key(string purpose, string userId, string kind) => purpose + "|" + userId + "|" + kind;

    /// <summary>A new code for <paramref name="key"/> sent to <paramref name="target"/>, unless the send limits refuse it.</summary>
    public CodeIssue Issue(string key, string target)
    {
        var now = time.GetUtcNow();
        Prune(now);
        var entry = entries.GetOrAdd(key, _ => new Entry());
        lock (entry)
        {
            entry.Sends.RemoveAll(t => now - t >= SendWindow);
            if (entry.Sends.Count > 0 && now - entry.Sends[^1] < ResendInterval)
                return new CodeIssue(CodeIssueOutcome.TooSoon, null, ResendInterval - (now - entry.Sends[^1]));
            if (entry.Sends.Count >= MaxSendsPerWindow)
                return new CodeIssue(CodeIssueOutcome.TooMany, null, SendWindow - (now - entry.Sends[0]));
            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
            entry.Salt = RandomNumberGenerator.GetBytes(16);
            entry.Hash = HashOf(entry.Salt, code);
            entry.Target = target;
            entry.Expires = now + Lifetime;
            entry.AttemptsLeft = MaxAttempts;
            entry.Sends.Add(now);
            return new CodeIssue(CodeIssueOutcome.Issued, code, TimeSpan.Zero);
        }
    }

    /// <summary>The target of the pending code (null: no valid code).</summary>
    public string? PendingTarget(string key)
    {
        if (!entries.TryGetValue(key, out var entry)) return null;
        lock (entry) return entry.Hash.Length > 0 && entry.Expires > time.GetUtcNow() ? entry.Target : null;
    }

    /// <summary>
    /// True when <paramref name="code"/> is the valid code of <paramref name="key"/> (it is used up). A wrong code counts against the code's
    /// attempts; after the last one the code stops working. The comparison takes the same time for every input.
    /// </summary>
    public bool Verify(string key, string? code, out string? target)
    {
        target = null;
        var normalized = AuthenticatorApp.NormalizeCode(code);
        if (!entries.TryGetValue(key, out var entry))
        {
            HashOf(RandomNumberGenerator.GetBytes(16), normalized ?? "-");
            return false;
        }
        lock (entry)
        {
            var now = time.GetUtcNow();
            var valid = entry.Hash.Length > 0 && entry.Expires > now && entry.AttemptsLeft > 0;
            var matches = CryptographicOperations.FixedTimeEquals(HashOf(entry.Salt, normalized ?? "-"), entry.Hash.Length > 0 ? entry.Hash : new byte[32]);
            if (valid && matches && normalized is not null)
            {
                target = entry.Target;
                entry.Hash = [];
                return true;
            }
            if (valid && --entry.AttemptsLeft <= 0) entry.Hash = [];
            return false;
        }
    }

    /// <summary>Forgets the pending code of <paramref name="key"/> (the send history stays, so limits still apply).</summary>
    public void Cancel(string key)
    {
        if (entries.TryGetValue(key, out var entry)) lock (entry) entry.Hash = [];
    }

    private static byte[] HashOf(byte[] salt, string code) => SHA256.HashData([.. salt, .. Encoding.ASCII.GetBytes(code)]);

    private void Prune(DateTimeOffset now)
    {
        if (entries.Count < MaxEntries) return;
        foreach (var (key, entry) in entries)
            lock (entry)
                if (entry.Expires <= now && (entry.Sends.Count == 0 || now - entry.Sends[^1] >= SendWindow)) entries.TryRemove(key, out _);
    }
}

/// <summary>
/// Proof that the signed-in user confirmed their identity for a change of their sign-in methods: a sign-in within the last
/// <see cref="ReauthenticationTokens.RecentSignIn"/>, or a token issued after the current password or a passkey was confirmed.
/// </summary>
public sealed record SignInProof(string? Token, DateTimeOffset? AuthenticatedAt)
{
    public static readonly SignInProof None = new(null, null);
}

/// <summary>
/// Short-lived confirmations of identity for changes of sign-in methods ("sudo mode"): after the current password or a passkey, a random token
/// valid <see cref="Lifetime"/>, bound to the user; only its hash is kept, in memory. A sign-in within <see cref="RecentSignIn"/> counts as
/// confirmed too.
/// </summary>
public sealed class ReauthenticationTokens(TimeProvider? clock = null)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan RecentSignIn = TimeSpan.FromMinutes(10);

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, List<(byte[] Hash, DateTimeOffset Expires)>> tokens = new(StringComparer.Ordinal);

    public DateTimeOffset Now => time.GetUtcNow();

    public string Issue(string userId)
    {
        var token = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var list = tokens.GetOrAdd(userId, _ => []);
        lock (list)
        {
            var now = time.GetUtcNow();
            list.RemoveAll(t => t.Expires <= now);
            if (list.Count >= 8) list.RemoveAt(0);
            list.Add((SHA256.HashData(Encoding.ASCII.GetBytes(token)), now + Lifetime));
        }
        return token;
    }

    /// <summary>Until when the proof is valid (null: not valid).</summary>
    public DateTimeOffset? ValidUntil(string userId, SignInProof? proof)
    {
        if (proof is null) return null;
        var now = time.GetUtcNow();
        DateTimeOffset? until = proof.AuthenticatedAt is { } at && now - at < RecentSignIn && at <= now + TimeSpan.FromMinutes(1) ? at + RecentSignIn : null;
        if (proof.Token is { Length: > 0 and <= 128 } token && tokens.TryGetValue(userId, out var list))
        {
            var hash = SHA256.HashData(Encoding.ASCII.GetBytes(token));
            lock (list)
                foreach (var (stored, expires) in list)
                    if (expires > now && CryptographicOperations.FixedTimeEquals(stored, hash) && (until is null || expires > until)) until = expires;
        }
        return until;
    }

    public bool IsValid(string userId, SignInProof? proof) => ValidUntil(userId, proof) is not null;

    /// <summary>Ends every confirmation of the user (an administrator reset the sign-in methods).</summary>
    public void Revoke(string userId) => tokens.TryRemove(userId, out _);

    internal static string Base64UrlEncode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>
/// Sign-in methods being set up: the new authenticator key until its first code is confirmed (per user, <see cref="Lifetime"/>), kept in
/// memory only.
/// </summary>
public sealed class PendingAuthenticatorKeys(TimeProvider? clock = null)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, (string Key, DateTimeOffset Expires)> keys = new(StringComparer.Ordinal);

    /// <summary>The pending key of the user, or a new one (a key stays the same while the setup is open, so a reload shows the same QR code).</summary>
    public string GetOrCreate(string userId)
    {
        var now = time.GetUtcNow();
        if (keys.Count > 10_000)
            foreach (var (id, value) in keys)
                if (value.Expires <= now) keys.TryRemove(id, out _);
        return keys.AddOrUpdate(userId, _ => (AuthenticatorApp.NewKey(), now + Lifetime),
            (_, existing) => existing.Expires > now ? (existing.Key, now + Lifetime) : (AuthenticatorApp.NewKey(), now + Lifetime)).Key;
    }

    public string? Get(string userId) => keys.TryGetValue(userId, out var value) && value.Expires > time.GetUtcNow() ? value.Key : null;

    public void Remove(string userId) => keys.TryRemove(userId, out _);
}
