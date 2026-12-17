// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;

namespace ContextIndex.Media.Screenshots;

/// <summary>The state of one language: what the registry holds and what the journal of the run in the work folder records.</summary>
public sealed record LanguageRunStatus(string Language, int Valid, int Outdated, int Missing, int ToRetake, int RunDone, int RunFailed, int RunStopped);

/// <summary>
/// What <c>media status --work &lt;dir&gt;</c> prints about a run: whether it is unfinished, and per language the images that are
/// missing, outdated or to retake (failed) next to what the run has done, so the owner sees how far a stopped run got.
/// </summary>
public static class RunStatusReport
{
    public static IReadOnlyList<LanguageRunStatus> ByLanguage(ScreenshotRegistry registry, IRunJournal journal)
    {
        var languages = registry.Languages.Select(l => l.Code).ToList();
        var rows = new List<LanguageRunStatus>();
        foreach (var language in languages)
        {
            var variants = registry.Shots.SelectMany(s => s.Variants).Where(v => RegistryBuilder.Split(v.Key).Language == language).Select(v => v.Value).ToList();
            var run = journal.Latest.Where(e => e.Language == language).ToList();
            rows.Add(new LanguageRunStatus(language,
                variants.Count(v => v.Status == Statuses.Valid), variants.Count(v => v.Status == Statuses.Outdated),
                variants.Count(v => v.Status == Statuses.Missing), variants.Count(v => v.Status == Statuses.Failed),
                run.Count(e => e.Status == JournalStatus.Ok), run.Count(e => e.Status == JournalStatus.Failed), run.Count(e => e.Status == JournalStatus.Skipped)));
        }
        return rows;
    }

    public static IReadOnlyList<string> Lines(string runDirectory, IRunJournal journal, IReadOnlyList<LanguageRunStatus> rows, bool all)
    {
        var lines = new List<string>();
        if (!journal.Exists)
        {
            lines.Add($"run: none in {runDirectory} (no unfinished run, nothing to retry)");
            return lines;
        }
        var failed = journal.Latest.Where(e => e.Status == JournalStatus.Failed).OrderBy(e => e.Id, StringComparer.Ordinal).ThenBy(e => e.Key, StringComparer.Ordinal).ToList();
        if (journal.Renderer != RenderModes.Software) lines.Add($"run: render mode {journal.Renderer}");
        lines.Add(journal.IsUnfinished
            ? $"run: UNFINISHED, started {Time(journal.StartedAt)} ({runDirectory}): stopped, crashed or interrupted; `media regenerate --resume --work <dir>` continues with what is not done"
            : $"run: finished, started {Time(journal.StartedAt)} ({runDirectory}); {failed.Count} failed" + (failed.Count > 0 ? ": `media regenerate --retry-failed --work <dir>` repeats only those" : ""));
        if (journal.LastRun is { } timing) lines.Add(Timing(timing));
        lines.Add($"  {"language",-9}{"valid",7}{"outdated",10}{"missing",9}{"to retake",11}{"run done",10}{"run failed",12}{"run stopped",13}");
        foreach (var row in rows)
            lines.Add($"  {row.Language,-9}{row.Valid,7}{row.Outdated,10}{row.Missing,9}{row.ToRetake,11}{row.RunDone,10}{row.RunFailed,12}{row.RunStopped,13}");
        lines.Add($"  {"all",-9}{rows.Sum(r => r.Valid),7}{rows.Sum(r => r.Outdated),10}{rows.Sum(r => r.Missing),9}{rows.Sum(r => r.ToRetake),11}"
                  + $"{rows.Sum(r => r.RunDone),10}{rows.Sum(r => r.RunFailed),12}{rows.Sum(r => r.RunStopped),13}");
        foreach (var entry in failed.Take(all ? int.MaxValue : 20)) lines.Add($"  failed {entry.Id} [{entry.Key}]: {entry.Error}");
        if (!all && failed.Count > 20) lines.Add($"  ... {failed.Count - 20} more failed (--all lists every one)");
        return lines;
    }

    /// <summary>The generator works per batch, so a variant's share is the average of the run, not a measurement of its own.</summary>
    private static string Timing(RunTiming t) =>
        $"  last run{(t.Finished ? "" : " so far")}: total {(int)t.Total.TotalHours}:{t.Total.Minutes:00}:{t.Total.Seconds:00}.{t.Total.Milliseconds:000}"
        + $" for {t.Variants} variant(s), average {t.AveragePerVariant.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s per variant";

    private static string Time(DateTimeOffset? at) => at?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "?";
}
