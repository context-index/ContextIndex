// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Media.Screenshots;

/// <summary>What a start does with the journal of an earlier run (<c>media regenerate</c> options <c>--resume</c>, <c>--restart</c>, <c>--retry-failed</c>).</summary>
public sealed record ResumeOptions
{
    /// <summary><c>--resume</c>: there must be an unfinished run to continue; without one the command stops instead of starting over.</summary>
    public bool Require { get; init; }

    /// <summary><c>--restart</c>: forget the journal and start from the beginning.</summary>
    public bool Restart { get; init; }

    /// <summary><c>--retry-failed</c>: repeat only the variants the journal records as failed.</summary>
    public bool RetryFailed { get; init; }
}

/// <summary>The planned variants split by what the journal knows about them.</summary>
public sealed record ResumeDecision(IReadOnlyList<PlannedVariant> ToRun, IReadOnlyList<PlannedVariant> Done, IReadOnlyList<(PlannedVariant Variant, JournalEntry Entry)> Failed)
{
    /// <summary>Planned variants that stay as they are (for <c>--retry-failed</c>: those not recorded as failed).</summary>
    public IReadOnlyList<PlannedVariant> Left { get; init; } = [];
}

/// <summary>
/// Decides, for a run that continues an earlier one, which variants are still to do. A variant is done when the journal records it as
/// <c>ok</c> for the same sources and its image is published; one that failed for the same sources is not repeated unless asked for
/// (<c>--retry-failed</c>), so a resumed run neither redoes finished work nor hammers a capture that cannot work; everything else
/// (never attempted, stopped, failed for older sources, sources changed since) is done.
/// </summary>
public static class ResumeSelection
{
    /// <param name="sourceHash">The variant's fingerprint now.</param>
    /// <param name="isPublished">The registry and the published image agree with that fingerprint.</param>
    public static ResumeDecision Decide(IEnumerable<PlannedVariant> planned, IRunJournal journal, Func<PlannedVariant, string> sourceHash,
        Func<PlannedVariant, bool> isPublished, bool retryFailed)
    {
        List<PlannedVariant> toRun = [], done = [], left = [];
        List<(PlannedVariant, JournalEntry)> failed = [];
        foreach (var variant in planned)
        {
            var entry = journal.LatestOf(variant.Id, variant.Language, variant.Theme);
            var same = entry is not null && entry.SourceHash == sourceHash(variant);
            if (entry is { Status: JournalStatus.Ok } && same && isPublished(variant)) done.Add(variant);
            else if (retryFailed && entry is { Status: JournalStatus.Failed }) toRun.Add(variant);
            else if (retryFailed) left.Add(variant);
            else if (entry is { Status: JournalStatus.Failed } && same) failed.Add((variant, entry));
            else toRun.Add(variant);
        }
        return new ResumeDecision(toRun, done, failed) { Left = left };
    }
}
