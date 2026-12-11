// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using ContextIndex.Core.Indexing;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>
/// The readable multi-line view of a run's live progress for terminals (the CLI's run status; <c>--json</c> prints the
/// <see cref="IndexProgress"/> record itself): one total line with the run's ETA, one line for every stage of the pipeline in its order (also the
/// stages that have not started yet, were skipped or are done: the same list the web UI and the API show), and one indented line per worker of a
/// stage (parse workers, embedding sessions per device). Invariant culture, English (like the CLI's other output).
/// </summary>
public static class IndexProgressText
{
    public static string Format(IndexProgress progress, bool workers = true)
    {
        var text = new StringBuilder();
        var overall = progress.OverallPercent ?? progress.Percent;
        text.Append(CultureInfo.InvariantCulture, $"{progress.ProjectId}  {progress.Outcome?.ToLowerInvariant() ?? progress.Phase}  {overall,5:0.0} %");
        if (progress.Outcome is not null) text.Append("  finished");
        else if (progress.EtaSeconds is { } eta) text.Append("  ~").Append(Duration(eta)).Append(" left");
        else if (progress.Stages.Any(s => s.State is IndexStageStates.Running or IndexStageStates.Waiting)) text.Append("  estimating time left");
        text.Append(CultureInfo.InvariantCulture, $"  files {progress.FilesProcessed}/{progress.FilesTotal}");
        if (progress.EmbeddingsTotal > 0) text.Append(CultureInfo.InvariantCulture, $"  texts {progress.EmbeddingsDone}/{progress.EmbeddingsTotal}");
        if (progress.Errors > 0) text.Append(CultureInfo.InvariantCulture, $"  errors {progress.Errors}");
        text.AppendLine();
        text.Append("  ").Append(Bar(overall, 40)).AppendLine("  total");
        foreach (var stage in IndexStages.Complete(progress.Stages))
        {
            var percent = stage.Percent;
            var active = stage.State is IndexStageStates.Running or IndexStageStates.Waiting;
            var bar = stage.State switch
            {
                IndexStageStates.Pending or IndexStageStates.Skipped or IndexStageStates.NotRecorded => Bar(0, 40),
                _ when percent is { } p => Bar(p, 40),
                _ => Bar(null, 40),
            };
            text.Append("  ").Append(bar).Append("  ").Append(stage.Stage.PadRight(12)).Append(' ').Append(stage.State.PadRight(8));
            if (!IndexStageStates.HasResult(stage.State))
            {
                text.AppendLine();
                continue;
            }
            // A step without a count (finding mentions, building the vector index) shows no "0 references".
            if (stage.Total is not null || stage.Step is not (IndexStageSteps.Mentions or IndexStageSteps.BuildingIndex))
                text.Append(CultureInfo.InvariantCulture, $" {stage.Done}").Append(stage.Total is { } t ? "/" + t.ToString(CultureInfo.InvariantCulture) : "").Append(' ').Append(stage.Unit);
            // While earlier stages still find work: the total the stage will most likely reach.
            if (stage.EstimatedTotal is { } estimate && active) text.Append(CultureInfo.InvariantCulture, $" (~{estimate} expected)");
            if (percent is { } shown) text.Append(CultureInfo.InvariantCulture, $" ({shown:0.0} %)");
            if (stage.WorkerCount > 0) text.Append(CultureInfo.InvariantCulture, $"  {stage.WorkerCount} {(stage.WorkerCount == 1 ? "worker" : "workers")}");
            if (stage.Step is { } step) text.Append("  ").Append(StepText(step));
            // A rate and a time left only where they mean something: the stage works on a known total.
            if (stage.PerSecond is { } rate && active && stage.Total is > 0) text.Append(CultureInfo.InvariantCulture, $"  {rate:0.#}/s");
            if (stage.EtaSeconds is { } stageEta && active) text.Append("  ~").Append(Duration(stageEta)).Append(" left");
            else if (stage.Estimating) text.Append("  estimating time left");
            else if (IndexStageStates.IsFinal(stage.State) && stage.ElapsedSeconds is { } took) text.Append("  took ").Append(Duration(took));
            if (stage.QueueDepth > 0) text.Append("  ").Append(QueueText(stage));
            text.AppendLine();
            if (!workers || stage.Workers.Count == 0) continue;
            var most = Math.Max(1, stage.Workers.Max(w => w.Done));
            foreach (var worker in stage.Workers)
            {
                text.Append("      ").Append(Bar(100.0 * worker.Done / most, 20)).Append("  ").Append(worker.Label.PadRight(24))
                    .Append(CultureInfo.InvariantCulture, $" {worker.Done}");
                if (worker.PerSecond is { } workerRate) text.Append(CultureInfo.InvariantCulture, $"  {workerRate:0.#}/s");
                if (worker.Current is { } current) text.Append("  ").Append(current.Length > 60 ? "…" + current[^59..] : current);
                text.AppendLine();
            }
        }
        return text.ToString();
    }

    /// <summary>"4 batches (~768 texts) ready for the GPU": the batches prepared ahead of the stage's workers.</summary>
    public static string QueueText(IndexStageProgress stage)
    {
        var target = stage.QueueDevice switch
        {
            EmbeddingDeviceKinds.Gpu => "the GPU",
            EmbeddingDeviceKinds.Cpu => "the CPU",
            EmbeddingDeviceKinds.Remote => "the embedding server",
            _ => stage.Stage == IndexStages.Embed ? "the embedding model" : "the workers",
        };
        return string.Create(CultureInfo.InvariantCulture,
            $"{stage.QueueDepth} {(stage.QueueDepth == 1 ? "batch" : "batches")} (~{stage.QueuedItems} {(stage.QueuedItems == 1 ? "text" : "texts")}) ready for {target}");
    }

    /// <summary>What a stage with several steps does now (<see cref="IndexStageSteps"/>).</summary>
    public static string StepText(string step) => step switch
    {
        IndexStageSteps.Discovering => "still discovering files",
        IndexStageSteps.BetweenFolders => "next folder after the files of this one",
        IndexStageSteps.Mentions => "finding mentions in documents",
        IndexStageSteps.Resolving => "resolving references",
        IndexStageSteps.BuildingIndex => "building the approximate index (searches stay exact meanwhile)",
        _ => step,
    };

    /// <summary>"[#####.....]" (ASCII, so every terminal shows it); tildes only for an unknown share.</summary>
    public static string Bar(double? percent, int width)
    {
        if (percent is not { } p) return "[" + new string('~', width) + "]";
        var filled = (int)Math.Round(Math.Clamp(p, 0, 100) / 100 * width);
        return "[" + new string('#', filled) + new string('.', width - filled) + "]";
    }

    /// <summary>"1h 05m", "4m 12s", "38s".</summary>
    public static string Duration(double seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
        if (span.TotalHours >= 1) return string.Create(CultureInfo.InvariantCulture, $"{(long)span.TotalHours}h {span.Minutes:00}m");
        if (span.TotalMinutes >= 1) return string.Create(CultureInfo.InvariantCulture, $"{(long)span.TotalMinutes}m {span.Seconds:00}s");
        return string.Create(CultureInfo.InvariantCulture, $"{span.Seconds}s");
    }
}
