// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Plugins.Licensing;

/// <param name="Now">The host clock.</param>
/// <param name="HighWaterMark">The newest time seen before (stored marks and the host's recorded timestamps), if any.</param>
/// <param name="Effective">The time licenses are evaluated with: never earlier than the high-water mark.</param>
/// <param name="Notes">Repairs made (for example a deleted or unreadable location that was rewritten).</param>
public sealed record ClockReading(DateTimeOffset Now, DateTimeOffset? HighWaterMark, DateTimeOffset Effective, bool TamperingSuspected, string? Reason,
    IReadOnlyList<string> Notes);

/// <summary>
/// Clock-rollback detection for licensed plugins. A monotonic "last seen" high-water mark is kept, authenticated with an HMAC
/// (key derived from a plugin-embedded secret, bound to the plugin id and the installation id) and encrypted by the host, in
/// every location of the plugin's protected store (a file and the management database). The host's newest recorded timestamps
/// (audit log, indexing runs) serve as further evidence. When the clock is more than the tolerance behind the high-water mark,
/// tampering is suspected; the effective time used for license checks never goes backwards.
/// <para>
/// This raises the bar, it does not make rollback impossible: someone who controls the machine can delete every location and
/// the database evidence, or patch the plugin. See docs/LICENSING.md.
/// </para>
/// </summary>
public sealed class TamperEvidentClock
{
    public const string StoreKey = "license.clock";
    private const string Version = "1";
    private static readonly TimeSpan WriteInterval = TimeSpan.FromMinutes(1);

    private readonly IPluginHost host;
    private readonly byte[] key;

    /// <param name="secret">A plugin-specific secret (at least 16 bytes) compiled into the plugin; obfuscate release builds.</param>
    /// <param name="tolerance">How far the clock may be behind the high-water mark (time zone/NTP corrections); default 1 hour.</param>
    public TamperEvidentClock(IPluginHost host, ReadOnlySpan<byte> secret, TimeSpan? tolerance = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (secret.Length < 16) throw new ArgumentException("The clock secret must have at least 16 bytes.", nameof(secret));
        this.host = host;
        key = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret.ToArray(), 32, Encoding.UTF8.GetBytes("contextindex-license-clock"), Encoding.UTF8.GetBytes(host.PluginId));
        Tolerance = tolerance ?? TimeSpan.FromHours(1);
    }

    public TimeSpan Tolerance { get; }

    public Task<ClockReading> ReadAsync(CancellationToken cancellationToken = default) => ReadAsync(null, cancellationToken);

    /// <summary>
    /// Reads the clock. <paramref name="signedEvidence"/> is a time the publisher signed (the issue date of the license or of a seat
    /// certificate, minus the tolerated skew): the real time cannot be earlier, so it raises the high-water mark like the stored marks.
    /// </summary>
    public async Task<ClockReading> ReadAsync(DateTimeOffset? signedEvidence, CancellationToken cancellationToken = default)
    {
        var now = host.Time.GetUtcNow();
        var instance = await host.GetInstanceIdAsync(cancellationToken).ConfigureAwait(false);
        var stored = await host.ProtectedStore.ReadAsync(StoreKey, cancellationToken).ConfigureAwait(false);
        var notes = new List<string>();
        var marks = new List<DateTimeOffset>();
        var damaged = new List<string>();
        var missing = new List<string>();
        foreach (var location in stored)
        {
            if (location.Unreadable) damaged.Add(location.Location);
            else if (location.Value is null) missing.Add(location.Location);
            else if (Parse(location.Value, instance) is { } parsed) marks.Add(parsed);
            else damaged.Add(location.Location);
        }
        var evidence = await host.GetLatestRecordedTimeAsync(cancellationToken).ConfigureAwait(false);
        DateTimeOffset? newest = marks.Count == 0 ? null : marks.Max();
        var highWaterMark = newest is null ? evidence : evidence is { } recorded && recorded > newest ? recorded : newest;
        if (signedEvidence is { } signed && (highWaterMark is null || signed > highWaterMark)) highWaterMark = signed;

        if (damaged.Count > 0 && marks.Count == 0)
        {
            // Nothing trustworthy is left: every location that holds data was modified (or encrypted with another key ring).
            return new ClockReading(now, highWaterMark, Max(now, highWaterMark), true,
                $"The protected license state was modified ({string.Join(", ", damaged)}).", notes);
        }
        if (highWaterMark is { } mark && now + Tolerance < mark)
        {
            var source = newest >= mark ? "the last time this plugin ran"
                : evidence >= mark ? "the newest time recorded by ContextIndex"
                : "the issue date the publisher signed in the license";
            return new ClockReading(now, highWaterMark, mark, true,
                $"The system clock ({now:u}) is {Describe(mark - now)} behind {source} ({mark:u}): the clock was turned back.", notes);
        }

        var effective = Max(now, highWaterMark);
        if (damaged.Count > 0 || missing.Count > 0 || newest is null || effective - newest.Value >= WriteInterval)
        {
            var failed = await host.ProtectedStore.WriteAsync(StoreKey, Format(effective, instance), cancellationToken).ConfigureAwait(false);
            if (damaged.Count > 0) notes.Add($"Repaired the modified license state in {string.Join(", ", damaged)}.");
            if (missing.Count > 0 && newest is not null) notes.Add($"Restored the missing license state in {string.Join(", ", missing)}.");
            if (failed.Count > 0) notes.Add($"Could not write the license state to {string.Join(", ", failed)}.");
        }
        return new ClockReading(now, highWaterMark, effective, false, null, notes);
    }

    private byte[] Format(DateTimeOffset value, string instance)
    {
        var ticks = value.UtcTicks.ToString(CultureInfo.InvariantCulture);
        var mac = Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(Signed(ticks, instance))));
        return Encoding.UTF8.GetBytes($"{Version}|{ticks}|{mac}");
    }

    private DateTimeOffset? Parse(byte[] value, string instance)
    {
        var parts = Encoding.UTF8.GetString(value).Split('|');
        if (parts.Length != 3 || parts[0] != Version || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)) return null;
        byte[] mac;
        try { mac = Convert.FromBase64String(parts[2]); }
        catch (FormatException) { return null; }
        var expected = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(Signed(parts[1], instance)));
        if (!CryptographicOperations.FixedTimeEquals(mac, expected)) return null;
        return ticks is < 0 || ticks > DateTimeOffset.MaxValue.UtcTicks ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
    }

    private string Signed(string ticks, string instance) => $"{Version}|{host.PluginId}|{instance}|{ticks}";

    private static DateTimeOffset Max(DateTimeOffset now, DateTimeOffset? mark) => mark is { } m && m > now ? m : now;

    private static string Describe(TimeSpan span) => span.TotalDays >= 1
        ? $"{span.TotalDays:0.#} day(s)"
        : span.TotalHours >= 1 ? $"{span.TotalHours:0.#} hour(s)" : $"{Math.Ceiling(span.TotalMinutes)} minute(s)";
}
