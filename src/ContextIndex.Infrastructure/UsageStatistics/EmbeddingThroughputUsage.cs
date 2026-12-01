// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>
/// The measured indexing throughput of local embedding models as hourly counters (<see cref="UsageMetrics.EmbeddingThroughput"/>): from the
/// hours <see cref="EmbeddingSpeedRecorder"/> stores while the statistics are on, already reduced to classes (catalog id or <c>custom</c>,
/// device class, precision). Each hour, model, device class and precision with enough chunks adds one count to its chunks-per-second class.
/// </summary>
public static class EmbeddingThroughputUsage
{
    /// <summary>Hours with fewer embedded chunks (of one model and device class) are not counted: too little to tell the throughput.</summary>
    public const double MinChunks = 64;

    public static async Task AddAsync(ContextIndexDbContext db, DateTimeOffset from, DateTimeOffset to, Func<DateTimeOffset, UsageCounterSet> hour,
        CancellationToken cancellationToken)
    {
        var json = await db.Settings.AsNoTracking().Where(s => s.Key == EmbeddingSpeedRecorder.Key).Select(s => s.Value).FirstOrDefaultAsync(cancellationToken);
        var hours = EmbeddingSpeedRecorder.Read(json).Hours;
        foreach (var h in hours)
        {
            if (h.Hour < from || h.Hour >= to || h.Chunks < MinChunks || h.Seconds <= 0) continue;
            hour(h.Hour).Add(UsageMetrics.EmbeddingThroughput, 1,
                ("device", Device(h.Device)), ("le", UsageClasses.Le(h.Chunks / h.Seconds, UsageClasses.ChunksPerSecondBounds)),
                ("model", Model(h.Model)), ("precision", EmbeddingPrecisions.All.Contains(h.Precision) ? h.Precision : "other"));
        }
        // The time spent embedding for indexing per device class (GPU vs CPU share), from the same sums: every hour counts, also small ones.
        foreach (var (at, device, seconds) in hours
                     .Where(h => h.Hour >= from && h.Hour < to && h.Seconds > 0)
                     .GroupBy(h => (h.Hour, Device(h.Device)))
                     .Select(g => (g.Key.Hour, g.Key.Item2, g.Sum(h => h.Seconds))))
        {
            var rounded = (long)Math.Round(seconds);
            if (rounded > 0) hour(at).Add(UsageMetrics.EmbeddingIndexingSeconds, rounded, ("device", device));
        }
    }

    /// <summary>A device class of the built-in list (a hand-edited value becomes <c>other</c>).</summary>
    private static string Device(string device) => EmbeddingHardwareUsage.DeviceClasses.Contains(device) ? device : "other";

    /// <summary>
    /// A built-in catalog id, <c>huggingface</c> or <c>custom</c> (checked again when stored and when read: never a model name or repository).
    /// </summary>
    public static string Model(string? model) =>
        model is "custom" or "huggingface" ? model : model is not null && ModelCatalog.Models.Any(m => m.Id == model) ? model : "custom";
}
