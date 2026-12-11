// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;

namespace ContextIndex.Infrastructure.LiveUsage;

/// <summary>
/// The indexing runs of a moment taken together (all of them, or those of one embedding model): how many, which projects, the combined percent
/// and the estimated time until all are done. Each run's percent and time left are the ones the indexing page shows (the whole run weighted
/// over its stages, <see cref="IndexProgress.OverallPercent"/>, and its ETA from the smoothed stage rates); runs without stage progress fall
/// back to files and embeddings done of all known, at their pace so far. The combined percent weights each run by the work it really takes
/// (its time so far plus its time left), so a run with hours of embedding left keeps the bar low however many short runs finish; the slowest
/// run decides the time left (runs proceed side by side). Unknown while a run has no estimate yet (still scanning, just started).
/// </summary>
public sealed record LiveIndexing
{
    /// <summary>A run needs this long and some work done before its pace is used for an estimate.</summary>
    public static readonly TimeSpan MinElapsed = TimeSpan.FromSeconds(3);

    public static LiveIndexing None { get; } = new();

    public int Runs { get; init; }
    public IReadOnlyList<string> ProjectIds { get; init; } = [];
    /// <summary>Files and embeddings done, of all known (the units of <see cref="IndexProgress.Percent"/>).</summary>
    public long Done { get; init; }
    public long Total { get; init; }
    /// <summary>The combined percent (each run weighted by its real work, see the type); without it, files and embeddings done of all known.</summary>
    public double Percent => WeightedPercent is { } weighted ? Math.Clamp(weighted, 0, 100) : Total == 0 ? 0 : Math.Clamp(100.0 * Done / Total, 0, 100);
    /// <summary>The runs' own percents weighted by their work (null: no run reported a percent; then <see cref="Done"/> of <see cref="Total"/>).</summary>
    public double? WeightedPercent { get; init; }
    /// <summary>Estimated time until the slowest run is done; null while unknown.</summary>
    public TimeSpan? Remaining { get; init; }
    /// <summary>Files of all runs: processed and in all (found so far while a run still scans).</summary>
    public long FilesDone { get; init; }
    public long FilesTotal { get; init; }
    /// <summary>Texts of all runs: embedded and to embed (a run's estimate of its final total while it still finds texts).</summary>
    public long EmbeddingsDone { get; init; }
    public long EmbeddingsTotal { get; init; }
    /// <summary>The workers of the stages working now in all runs (parse workers, embedding sessions), and how many of them are busy.</summary>
    public int Workers { get; init; }
    public int BusyWorkers { get; init; }

    public bool Running => Runs > 0;

    public static LiveIndexing Of(IEnumerable<IndexProgress> runs, DateTimeOffset now)
    {
        var list = runs.Where(r => r.Phase is not (IndexPhases.Completed or IndexPhases.Failed)).ToList();
        if (list.Count == 0) return None;
        long done = 0, total = 0, filesDone = 0, filesTotal = 0, textsDone = 0, textsTotal = 0;
        int workers = 0, busy = 0;
        TimeSpan? remaining = TimeSpan.Zero;
        var weights = new List<(double Percent, double? Seconds, long Units)>();
        foreach (var run in list)
        {
            var runDone = (long)run.FilesProcessed + run.EmbeddingsDone;
            var runTotal = (long)run.FilesTotal + run.EmbeddingsTotal;
            done += Math.Min(runDone, runTotal);
            total += runTotal;
            filesDone += run.FilesProcessed;
            filesTotal += run.FilesTotal;
            var embed = run.Stages.FirstOrDefault(s => s.Stage == IndexStages.Embed);
            textsDone += run.EmbeddingsDone;
            textsTotal += Math.Max(run.EmbeddingsTotal, embed?.ExpectedTotal ?? 0);
            foreach (var stage in run.Stages.Where(s => s.State is IndexStageStates.Running or IndexStageStates.Waiting))
            {
                workers += stage.WorkerCount;
                busy += stage.BusyWorkers;
            }
            var elapsed = now - run.StartedAt;
            // The run's own estimate (smoothed stage rates over its real totals); a run with stage progress but no estimate yet is still
            // estimating (unknown, like on its page); runs without stage progress at their pace so far.
            var left = run.EtaSeconds is { } eta ? TimeSpan.FromSeconds(Math.Ceiling(eta))
                : run.Stages.Count > 0 ? null
                : RemainingOf(runDone, runTotal, elapsed);
            remaining = Max(remaining, left);
            weights.Add((run.OverallPercent ?? run.Percent, left is { } l ? Math.Max(1, elapsed.TotalSeconds + l.TotalSeconds) : null, runTotal));
        }
        return new LiveIndexing
        {
            Runs = list.Count, ProjectIds = list.Select(r => r.ProjectId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
            Done = done, Total = total, Remaining = remaining, WeightedPercent = Weighted(weights),
            FilesDone = filesDone, FilesTotal = filesTotal, EmbeddingsDone = textsDone, EmbeddingsTotal = textsTotal, Workers = workers, BusyWorkers = busy,
        };
    }

    /// <summary>One run's time left at its pace so far; null when it cannot be told yet.</summary>
    public static TimeSpan? RemainingOf(long done, long total, TimeSpan elapsed)
    {
        if (total <= 0 || done <= 0 || elapsed < MinElapsed) return null;
        if (done >= total) return TimeSpan.Zero;
        var seconds = (total - done) * elapsed.TotalSeconds / done;
        return seconds > TimeSpan.FromDays(30).TotalSeconds ? null : TimeSpan.FromSeconds(Math.Ceiling(seconds));
    }

    /// <summary>
    /// The runs' percents weighted by the seconds each takes in all (time so far + time left); while a run has no estimate, by the files and
    /// embeddings each run knows (null when no run knows any).
    /// </summary>
    private static double? Weighted(IReadOnlyList<(double Percent, double? Seconds, long Units)> runs)
    {
        if (runs.All(r => r.Seconds is not null))
            return runs.Sum(r => r.Percent * r.Seconds!.Value) / runs.Sum(r => r.Seconds!.Value);
        var units = runs.Sum(r => r.Units);
        return units <= 0 ? null : runs.Sum(r => r.Percent * r.Units) / units;
    }

    private static TimeSpan? Max(TimeSpan? a, TimeSpan? b) => a is null || b is null ? null : a > b ? a : b;
}
