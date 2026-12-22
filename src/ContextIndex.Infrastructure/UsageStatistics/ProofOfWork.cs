// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>
/// The proof of work of a registration with the receiver: thousands of made-up registrations cost something, one real registration costs a
/// fraction of a second, once. The client looks for a counter so that SHA-256 of the ASCII text <c>{challenge}:{counter}</c> starts with the
/// number of zero bits the receiver asks for. Nothing about the computer or the user goes into it.
/// </summary>
public static partial class ProofOfWork
{
    /// <summary>The most leading zero bits the client works for; the receiver never asks for more.</summary>
    public const int MaxBits = 26;

    /// <summary>The client gives up after this time: half of the ten minutes a challenge is valid.</summary>
    public static readonly TimeSpan TimeLimit = TimeSpan.FromMinutes(5);

    /// <summary>How many counters are tried between two looks at the clock and the cancellation token.</summary>
    private const int CheckInterval = 1024;

    /// <summary>A challenge is opaque text for the client: letters, digits, dash, underscore and dot, at most 200 characters.</summary>
    [GeneratedRegex(@"\A[A-Za-z0-9._-]{1,200}\z")]
    private static partial Regex ChallengeText();

    public static bool IsChallenge(string? challenge) => challenge is not null && ChallengeText().IsMatch(challenge);

    /// <summary>The zero bits at the start of a SHA-256 hash, the most significant bit of the first byte first.</summary>
    public static int LeadingZeroBits(ReadOnlySpan<byte> hash)
    {
        if (hash.Length != SHA256.HashSizeInBytes) throw new ArgumentException("A SHA-256 hash has 32 bytes.", nameof(hash));
        var bits = 0;
        for (var offset = 0; offset < hash.Length; offset += sizeof(ulong))
        {
            var zeros = BitOperations.LeadingZeroCount(BinaryPrimitives.ReadUInt64BigEndian(hash[offset..]));
            bits += zeros;
            if (zeros < 64) break;
        }
        return bits;
    }

    /// <summary>Whether <paramref name="counter"/> solves the challenge, as the receiver checks it.</summary>
    public static bool IsSolution(string challenge, long counter, int bits) =>
        IsChallenge(challenge) && counter >= 0
        && LeadingZeroBits(SHA256.HashData(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{challenge}:{counter}")))) >= bits;

    /// <summary>
    /// The smallest counter that solves the challenge (2^<paramref name="bits"/> hashes on average), or <see langword="null"/> when
    /// <paramref name="limit"/> is over first. Works on the calling thread; see <see cref="SolveAsync"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The text is not a challenge, or the bits are not 0 to <see cref="MaxBits"/>.</exception>
    public static long? Solve(string challenge, int bits, TimeSpan limit, CancellationToken cancellationToken)
    {
        if (!IsChallenge(challenge)) throw new ArgumentException("Not a challenge.", nameof(challenge));
        ArgumentOutOfRangeException.ThrowIfNegative(bits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bits, MaxBits);

        const int maxDigits = 19; // of a long
        var message = new byte[challenge.Length + 1 + maxDigits];
        var prefix = Encoding.ASCII.GetBytes(challenge, message);
        message[prefix++] = (byte)':';
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        var started = Stopwatch.GetTimestamp();
        for (long counter = 0; ; counter++)
        {
            if (counter % CheckInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Stopwatch.GetElapsedTime(started) >= limit) return null;
            }
            counter.TryFormat(message.AsSpan(prefix), out var digits, default, CultureInfo.InvariantCulture);
            SHA256.HashData(message.AsSpan(0, prefix + digits), hash);
            if (LeadingZeroBits(hash) >= bits) return counter;
        }
    }

    /// <summary><see cref="Solve"/> on a pool thread, at most <see cref="TimeLimit"/>.</summary>
    public static Task<long?> SolveAsync(string challenge, int bits, CancellationToken cancellationToken) =>
        Task.Run(() => Solve(challenge, bits, TimeLimit, cancellationToken), cancellationToken);
}
