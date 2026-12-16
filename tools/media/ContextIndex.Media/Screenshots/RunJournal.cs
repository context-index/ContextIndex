// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Screenshots;

/// <summary>How a variant ended in a run: published (<c>ok</c>), not produced (<c>failed</c>) or left undone on purpose (<c>skipped</c>).</summary>
public static class JournalStatus
{
    public const string Ok = "ok";
    public const string Failed = "failed";
    /// <summary>Not attempted because the run stopped (free disk space below the limit); a resumed run does it.</summary>
    public const string Skipped = "skipped";
}

/// <summary>One line of the run journal: the start or the end of a run, or the outcome of one variant.</summary>
public sealed record JournalEntry
{
    public const string RunStart = "run";
    public const string Item = "item";
    public const string RunEnd = "end";

    public string Kind { get; init; } = Item;
    public DateTimeOffset At { get; init; }
    /// <summary>Run start: how many variants the run planned.</summary>
    public int? Planned { get; init; }
    /// <summary>Run start: the render mode of the run (<see cref="RenderModes"/>); null: software.</summary>
    public string? Renderer { get; init; }
    public string? Id { get; init; }
    public string? Language { get; init; }
    public string? Theme { get; init; }
    /// <summary>The dependency fingerprint of the variant's sources when the entry was written (<see cref="VariantEntry.Fingerprint"/>).</summary>
    public string? SourceHash { get; init; }
    public string? Status { get; init; }
    /// <summary><c>regenerated</c> or <c>preserved</c> (see <see cref="VariantOutcome"/>) of an <c>ok</c> variant.</summary>
    public string? Result { get; init; }
    public string? Error { get; init; }
    /// <summary>Item: when its generator run started and when its outcome was ready (milliseconds); the variants of one run share both.</summary>
    public DateTimeOffset? Started { get; init; }
    public DateTimeOffset? Ended { get; init; }

    [JsonIgnore]
    public string Key => $"{Language}.{Theme}";
}

/// <summary>What the regenerator tells the journal about one variant.</summary>
public sealed record VariantRecord(PlannedVariant Variant, string SourceHash, string Status, string? Result = null, string? Error = null,
    DateTimeOffset? Started = null, DateTimeOffset? Ended = null);

/// <summary>
/// How long the last run took: from its start to its end (or, while it is unfinished, to its last committed variant). The generator works
/// per batch, so the time of one variant is its batch's and the average is the total over the variants that were attempted.
/// </summary>
public sealed record RunTiming(DateTimeOffset Started, bool Finished, int Variants, TimeSpan Total)
{
    public TimeSpan AveragePerVariant => Variants == 0 ? TimeSpan.Zero : Total / Variants;
}

/// <summary>Where the journal's lines live. Replaced in tests.</summary>
public interface IJournalStore
{
    /// <summary>Every line, in order; empty when there is no journal yet.</summary>
    IReadOnlyList<string> ReadLines();

    /// <summary>Replaces all lines at once: afterwards the store holds the old lines or the new ones, never a mixture.</summary>
    void WriteLines(IReadOnlyList<string> lines);

    void Delete();
}

public sealed class FileJournalStore(string path) : IJournalStore
{
    public IReadOnlyList<string> ReadLines() => File.Exists(path) ? File.ReadAllLines(path) : [];

    public void WriteLines(IReadOnlyList<string> lines) => AtomicFile.WriteAllText(path, string.Join('\n', lines) + "\n");

    public void Delete()
    {
        if (File.Exists(path)) File.Delete(path);
    }
}

/// <summary>
/// The record of a screenshot run that survives a crash: what was published and what failed, per variant. The regenerator commits a
/// batch (one generator run) at a time, so a restart finds exactly the variants that are done and repeats nothing else.
/// </summary>
public interface IRunJournal
{
    /// <summary>The journal holds a run that started and did not end: a stop, a crash, a blue screen or a reboot interrupted it.</summary>
    bool IsUnfinished { get; }

    /// <summary>There is anything in the journal (a finished run included, which <c>--retry-failed</c> still needs).</summary>
    bool Exists { get; }

    /// <summary>When the first run record was written; null without one.</summary>
    DateTimeOffset? StartedAt { get; }

    /// <summary>The render mode of the last run (<see cref="RenderModes"/>).</summary>
    string Renderer { get; }

    /// <summary>The latest entry of every variant that has one.</summary>
    IReadOnlyCollection<JournalEntry> Latest { get; }

    /// <summary>The timing of the last run (since its last start record); null without a run.</summary>
    RunTiming? LastRun { get; }

    JournalEntry? LatestOf(string id, string language, string theme);

    void BeginRun(int planned, string renderer = RenderModes.Software);

    /// <summary>Writes the outcomes of a batch of variants in one atomic step.</summary>
    void Record(IReadOnlyList<VariantRecord> records);

    void EndRun();

    /// <summary>Forgets everything (a new run, or <c>--restart</c>).</summary>
    void Discard();
}

public sealed class RunJournal : IRunJournal
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly IJournalStore store;
    private readonly TimeProvider clock;
    private readonly List<JournalEntry> entries = [];
    private readonly Dictionary<(string Id, string Key), JournalEntry> latest = [];

    public RunJournal(IJournalStore store, TimeProvider? clock = null)
    {
        this.store = store;
        this.clock = clock ?? TimeProvider.System;
        foreach (var line in store.ReadLines().Where(l => !string.IsNullOrWhiteSpace(l)))
            if (TryParse(line) is { } entry) Add(entry);
            else Damaged++;
    }

    /// <summary>Lines that could not be read (a write the machine lost); the variants they described are simply done again.</summary>
    public int Damaged { get; private set; }

    public bool Exists => entries.Count > 0;

    public DateTimeOffset? StartedAt => entries.FirstOrDefault(e => e.Kind == JournalEntry.RunStart)?.At;

    public IReadOnlyCollection<JournalEntry> Latest => latest.Values;

    public string Renderer => entries.LastOrDefault(e => e.Kind == JournalEntry.RunStart)?.Renderer ?? RenderModes.Software;

    public RunTiming? LastRun
    {
        get
        {
            var start = entries.FindLastIndex(e => e.Kind == JournalEntry.RunStart);
            if (start < 0) return null;
            var after = entries.Skip(start + 1).ToList();
            var end = after.FirstOrDefault(e => e.Kind == JournalEntry.RunEnd);
            var attempted = after.Where(e => e.Kind == JournalEntry.Item && e.Status != JournalStatus.Skipped).ToList();
            var last = end?.At ?? attempted.Select(e => e.Ended ?? e.At).DefaultIfEmpty(entries[start].At).Max();
            return new RunTiming(entries[start].At, end is not null, attempted.Count, last - entries[start].At);
        }
    }

    public bool IsUnfinished
    {
        get
        {
            var marker = entries.LastOrDefault(e => e.Kind is JournalEntry.RunStart or JournalEntry.RunEnd);
            return marker is null ? entries.Count > 0 : marker.Kind == JournalEntry.RunStart;
        }
    }

    public JournalEntry? LatestOf(string id, string language, string theme) => latest.GetValueOrDefault((id, $"{language}.{theme}"));

    public void BeginRun(int planned, string renderer = RenderModes.Software)
    {
        Add(new JournalEntry { Kind = JournalEntry.RunStart, At = Now(), Planned = planned, Renderer = RenderModes.Recorded(renderer) });
        Persist();
    }

    public void Record(IReadOnlyList<VariantRecord> records)
    {
        if (records.Count == 0) return;
        var now = Now();
        foreach (var r in records)
            Add(new JournalEntry
            {
                Kind = JournalEntry.Item, At = now, Id = r.Variant.Id, Language = r.Variant.Language, Theme = r.Variant.Theme,
                SourceHash = r.SourceHash, Status = r.Status, Result = r.Result, Error = r.Error,
                Started = r.Started is { } s ? Milliseconds(s) : null, Ended = r.Ended is { } e ? Milliseconds(e) : null,
            });
        Persist();
    }

    public void EndRun()
    {
        Add(new JournalEntry { Kind = JournalEntry.RunEnd, At = Now() });
        Persist();
    }

    private DateTimeOffset Now() => Milliseconds(clock.GetUtcNow());

    private static DateTimeOffset Milliseconds(DateTimeOffset time) => new(time.Ticks - time.Ticks % TimeSpan.TicksPerMillisecond, time.Offset);

    public void Discard()
    {
        store.Delete();
        entries.Clear();
        latest.Clear();
        Damaged = 0;
    }

    private void Add(JournalEntry entry)
    {
        entries.Add(entry);
        if (entry is { Kind: JournalEntry.Item, Id: not null }) latest[(entry.Id, entry.Key)] = entry;
    }

    private void Persist() => store.WriteLines(entries.Select(e => JsonSerializer.Serialize(e, Json)).ToList());

    private static JournalEntry? TryParse(string line)
    {
        try
        {
            var entry = JsonSerializer.Deserialize<JournalEntry>(line, Json);
            return entry is { Kind: JournalEntry.RunStart or JournalEntry.RunEnd or JournalEntry.Item } ? entry : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
