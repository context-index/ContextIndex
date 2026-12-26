// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Threading.Channels;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.TokenAnalytics;

/// <summary>
/// The request side of the token analytics: turns a measured call into a <see cref="TokenUsageRecord"/> and queues it in memory (a bounded
/// channel; recording never waits and never touches the database). <see cref="TokenAnalyticsWriterService"/> writes the queue in batches.
/// Only counts are kept: the operation (search mode, tool name, route template), the ids of project, user and client, token counts, results
/// and duration; the client's self-reported name is reduced to printable ASCII.
/// </summary>
public sealed class TokenAnalyticsRecorder(IServiceScopeFactory scopes, ILogger<TokenAnalyticsRecorder> logger, FeatureUsageCounters? counters = null,
    TimeProvider? time = null)
{
    /// <summary>Records waiting for the writer at most; further calls are dropped (and counted) until it caught up.</summary>
    public const int Capacity = 20_000;

    /// <summary>Records written in one database round trip at most.</summary>
    public const int BatchSize = 500;

    private readonly Channel<TokenUsageRecord> queue = Channel.CreateBounded<TokenUsageRecord>(new BoundedChannelOptions(Capacity)
    {
        FullMode = BoundedChannelFullMode.Wait, SingleReader = true, SingleWriter = false,
    });
    private readonly SemaphoreSlim flushGate = new(1, 1);
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private volatile bool enabled = true;
    private long dropped;
    private long written;
    private long recorded;
    private long recordTicks;
    private long batches;
    private long batchTicks;

    /// <summary>Whether new calls are recorded (the administrator's <see cref="SystemSettings.TokenAnalyticsEnabled"/>, refreshed by the writer).</summary>
    public bool Enabled
    {
        get => enabled;
        set => enabled = value;
    }

    /// <summary>Records dropped because the queue was full (since start).</summary>
    public long Dropped => Interlocked.Read(ref dropped);

    /// <summary>Records written to the database (since start).</summary>
    public long Written => Interlocked.Read(ref written);

    /// <summary>Records waiting for the writer.</summary>
    public int Pending => queue.Reader.CanCount ? queue.Reader.Count : 0;

    /// <summary>
    /// The measured overhead since start: the calls recorded and the time they spent in <see cref="Record"/> (on the request path), the batches
    /// written and the time the database writes took (off the request path).
    /// </summary>
    public TokenAnalyticsOverhead Overhead
    {
        get
        {
            var calls = Interlocked.Read(ref recorded);
            var batchCount = Interlocked.Read(ref batches);
            return new TokenAnalyticsOverhead(calls, Written, Dropped, Pending, batchCount,
                calls == 0 ? 0 : Math.Round(Stopwatch.GetElapsedTime(0, Interlocked.Read(ref recordTicks)).TotalMicroseconds / calls, 2),
                batchCount == 0 ? 0 : Math.Round(Stopwatch.GetElapsedTime(0, Interlocked.Read(ref batchTicks)).TotalMilliseconds / batchCount, 2));
        }
    }

    /// <summary>Completes when records wait for the writer.</summary>
    internal ValueTask<bool> WaitToReadAsync(CancellationToken cancellationToken) => queue.Reader.WaitToReadAsync(cancellationToken);

    /// <summary>Queues one measured call (no-op while the collection is off).</summary>
    public void Record(SavingsObservation observation, TokenUsageClient client)
    {
        if (!enabled) return;
        var started = Stopwatch.GetTimestamp();
        var now = clock.GetUtcNow();
        var naive = observation.NaiveTokens is { } n ? Math.Max(0, n) : (long?)null;
        var record = new TokenUsageRecord
        {
            Timestamp = now,
            Day = DateOnly.FromDateTime(now.UtcDateTime).DayNumber,
            Channel = Clip(observation.Channel, TokenUsageRecord.ChannelLength) ?? "",
            Operation = Clip(observation.Operation, TokenUsageRecord.OperationLength) ?? "",
            ProjectId = Clip(observation.ProjectId, TokenUsageRecord.ProjectLength),
            UserId = Clip(observation.UserId, TokenUsageRecord.UserLength),
            ClientKind = Clip(client.Kind, TokenUsageRecord.ClientKindLength) ?? TokenClientKinds.Anonymous,
            ClientId = Clip(client.Id, TokenUsageRecord.ClientIdLength),
            ClientName = Label(client.Name),
            ReturnedTokens = Math.Max(0, observation.ContextTokens),
            NaiveTokens = naive,
            NaiveCountedTokens = Math.Clamp(observation.NaiveCountedTokens, 0, naive ?? 0),
            EstimationMethod = naive is null ? TokenEstimationMethods.None : TokenEstimationMethods.WholeFiles,
            EstimationVersion = naive is null ? 0 : TokenEstimationMethods.WholeFilesVersion,
            CountingMethod = TokenCountingMethods.All.Contains(observation.CountingMethod) ? observation.CountingMethod : TokenCountingMethods.Chars4,
            ResultCount = Math.Max(0, observation.ResultCount),
            DurationMs = (int)Math.Clamp(observation.DurationMs, 0, int.MaxValue),
        };
        if (!queue.Writer.TryWrite(record) && Interlocked.Increment(ref dropped) == 1)
            logger.LogWarning("The token analytics queue is full ({Capacity} records); further calls are not recorded until the writer caught up", Capacity);
        Interlocked.Increment(ref recorded);
        Interlocked.Add(ref recordTicks, Stopwatch.GetTimestamp() - started);
    }

    /// <summary>
    /// Writes every queued record in batches (the writer calls it about every second, and at shutdown). While the collection is off the queue
    /// is discarded. A failed batch is dropped and logged (the queue must not grow without bound).
    /// </summary>
    public async Task<int> FlushAsync(CancellationToken cancellationToken)
    {
        await flushGate.WaitAsync(cancellationToken);
        try
        {
            var total = 0;
            var batch = new List<TokenUsageRecord>(BatchSize);
            while (true)
            {
                batch.Clear();
                while (batch.Count < BatchSize && queue.Reader.TryRead(out var record)) batch.Add(record);
                if (batch.Count == 0) return total;
                using var scope = scopes.CreateScope();
                var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken);
                enabled = settings.TokenAnalyticsEnabled;
                if (!settings.TokenAnalyticsEnabled) continue;
                try
                {
                    var started = Stopwatch.GetTimestamp();
                    var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
                    db.TokenUsage.AddRange(batch);
                    await db.SaveChangesAsync(cancellationToken);
                    total += batch.Count;
                    Interlocked.Add(ref written, batch.Count);
                    Interlocked.Increment(ref batches);
                    Interlocked.Add(ref batchTicks, Stopwatch.GetTimestamp() - started);
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    logger.LogWarning(ex, "Writing {Count} token analytics records failed; they are dropped", batch.Count);
                    Interlocked.Add(ref dropped, batch.Count);
                    counters?.Count(FeatureUsageKeys.Feature, "token-analytics.write-failed");
                }
            }
        }
        finally
        {
            flushGate.Release();
        }
    }

    /// <summary>Printable ASCII only, at most 64 characters (the MCP client's name is reported by the client and untrusted).</summary>
    internal static string? Label(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var cleaned = new string(name.Where(c => c is >= ' ' and <= '~').Take(TokenUsageRecord.ClientNameLength).ToArray()).Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    private static string? Clip(string? value, int max) => value is null ? null : value.Length <= max ? value : value[..max];
}

/// <summary>The measured overhead of the token analytics since the start of the process.</summary>
/// <param name="Recorded">Calls handed to the recorder.</param>
/// <param name="Written">Records written to the database.</param>
/// <param name="Dropped">Records dropped (queue full, or a failed batch).</param>
/// <param name="Pending">Records waiting for the writer.</param>
/// <param name="Batches">Batches written.</param>
/// <param name="RecordMicroseconds">The mean time one call spent on the request path (building and queueing its record), in microseconds.</param>
/// <param name="BatchMilliseconds">The mean time of one batch write, in milliseconds (off the request path).</param>
public sealed record TokenAnalyticsOverhead(long Recorded, long Written, long Dropped, int Pending, long Batches, double RecordMicroseconds, double BatchMilliseconds);
