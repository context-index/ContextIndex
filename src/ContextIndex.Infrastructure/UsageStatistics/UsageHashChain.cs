// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>
/// The hash chain of the stored hourly buckets.
/// <list type="bullet">
/// <item><b>Hash</b> (sent): lowercase hex SHA-256 of <see cref="Canonical"/>, which covers the sequence, the hour, the previous bucket's hash
/// and every counter. The receiver recomputes it and checks that a report continues the previous one (sequence and hash).</item>
/// <item><b>MAC</b> (local only): HMAC-SHA-256 of the hash with a random key that is encrypted with the installation's Data Protection key
/// ring. Changing a counter in the database without that key cannot produce a matching MAC, and a send refuses a broken chain.</item>
/// </list>
/// Honest limits: the client's source code is public. Whoever controls the machine (its key ring, its process or the source code) can
/// produce any counters with a valid chain, or simply send made-up reports. The chain makes edits of the stored rows evident and lets
/// the receiver detect rewritten or replayed history; the receiver's checks (signature per installation, idempotent batch ids,
/// continuity, plausibility limits, rate limits) are the real defence.
/// </summary>
public static partial class UsageHashChain
{
    public const string Version = "contextindex-usage-v1";
    /// <summary>The previous hash of the first bucket (and of the first bucket after the local statistics were deleted).</summary>
    public static readonly string Genesis = new('0', 64);

    public static string HourText(DateTimeOffset hour) => hour.ToUniversalTime().ToString("yyyy-MM-dd'T'HH':00:00Z'", CultureInfo.InvariantCulture);

    /// <summary>
    /// <c>contextindex-usage-v1\n{sequence}\n{hour}\n{previousHash}\n</c> followed by <c>{key}={value}\n</c> for every counter in ordinal key
    /// order (values in plain decimal).
    /// </summary>
    public static string Canonical(long sequence, string hour, string previousHash, IEnumerable<KeyValuePair<string, long>> counters)
    {
        var text = new StringBuilder(256);
        text.Append(Version).Append('\n').Append(sequence.ToString(CultureInfo.InvariantCulture)).Append('\n').Append(hour).Append('\n')
            .Append(previousHash).Append('\n');
        foreach (var (key, value) in counters.OrderBy(c => c.Key, StringComparer.Ordinal))
            text.Append(key).Append('=').Append(value.ToString(CultureInfo.InvariantCulture)).Append('\n');
        return text.ToString();
    }

    public static string Hash(long sequence, string hour, string previousHash, IEnumerable<KeyValuePair<string, long>> counters) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Canonical(sequence, hour, previousHash, counters))));

    public static string Mac(byte[] key, string hash) => Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes("mac-v1\n" + hash)));

    /// <summary>The stored counters (a JSON object, keys in ordinal order).</summary>
    public static string SerializeCounters(IReadOnlyDictionary<string, long> counters) =>
        JsonSerializer.Serialize(new SortedDictionary<string, long>(counters.ToDictionary(c => c.Key, c => c.Value), StringComparer.Ordinal));

    public static SortedDictionary<string, long> ParseCounters(string json) =>
        new(JsonSerializer.Deserialize<Dictionary<string, long>>(json) ?? [], StringComparer.Ordinal);

    /// <summary>Seals one bucket: computes its hash (over <paramref name="previousHash"/>) and its local MAC.</summary>
    public static UsageBucket Seal(byte[] key, long sequence, DateTimeOffset hour, string previousHash, IReadOnlyDictionary<string, long> counters,
        DateTimeOffset createdAt)
    {
        var hash = Hash(sequence, HourText(hour), previousHash, counters);
        return new UsageBucket
        {
            Sequence = sequence, HourStart = hour, CreatedAt = new DateTimeOffset(createdAt.UtcTicks - createdAt.UtcTicks % TimeSpan.TicksPerSecond, TimeSpan.Zero),
            Counters = SerializeCounters(counters), PreviousHash = previousHash, Hash = hash, Mac = Mac(key, hash),
        };
    }

    /// <summary>
    /// Checks the stored chain (all rows, ascending sequence): each row's hash matches its content, its MAC matches the key, its previous
    /// hash is the hash of the row before (the first row's is <paramref name="anchor"/>), and sequences have no holes.
    /// </summary>
    public static UsageChainCheck Verify(IReadOnlyList<UsageBucket> rows, string anchor, byte[] key)
    {
        var previous = anchor;
        long? previousSequence = null;
        foreach (var row in rows)
        {
            SortedDictionary<string, long> counters;
            try { counters = ParseCounters(row.Counters); }
            catch (JsonException) { return UsageChainCheck.Broken(row.Sequence, "counters"); }
            if (counters.Any(c => c.Value < 0 || !UsageMetrics.IsValidKey(c.Key))) return UsageChainCheck.Broken(row.Sequence, "counters");
            if (previousSequence is { } p && row.Sequence != p + 1) return UsageChainCheck.Broken(row.Sequence, "sequence");
            if (!string.Equals(row.PreviousHash, previous, StringComparison.Ordinal)) return UsageChainCheck.Broken(row.Sequence, "link");
            if (!string.Equals(Hash(row.Sequence, HourText(row.HourStart), row.PreviousHash, counters), row.Hash, StringComparison.Ordinal))
                return UsageChainCheck.Broken(row.Sequence, "hash");
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Mac(key, row.Hash)), Encoding.ASCII.GetBytes(row.Mac ?? "")))
                return UsageChainCheck.Broken(row.Sequence, "mac");
            previous = row.Hash;
            previousSequence = row.Sequence;
        }
        return UsageChainCheck.Ok;
    }

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    internal static partial Regex HexHash();
}

/// <summary>Result of <see cref="UsageHashChain.Verify"/>.</summary>
public sealed record UsageChainCheck(bool Verified, long? BrokenAtSequence, string? Reason)
{
    public static readonly UsageChainCheck Ok = new(true, null, null);
    public static UsageChainCheck Broken(long sequence, string reason) => new(false, sequence, reason);
}

/// <summary>Request signature of the reports (HMAC-SHA-256 with the installation's secret issued at registration).</summary>
public static class UsageReportSigner
{
    public const string InstallationHeader = "X-ContextIndex-Installation";
    public const string TimestampHeader = "X-ContextIndex-Timestamp";
    public const string SignatureHeader = "X-ContextIndex-Signature";

    /// <summary><c>v1=</c> + lowercase hex HMAC-SHA-256(UTF-8 secret, UTF-8 "{timestamp}." + body).</summary>
    public static string Sign(string secret, string timestamp, ReadOnlySpan<byte> body)
    {
        var prefix = Encoding.UTF8.GetBytes(timestamp + ".");
        var message = new byte[prefix.Length + body.Length];
        prefix.CopyTo(message, 0);
        body.CopyTo(message.AsSpan(prefix.Length));
        return "v1=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), message));
    }
}
