// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Media;
using ContextIndex.Media.Assets;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;
using static ContextIndex.UnitTests.Media.MediaFixture;

namespace ContextIndex.UnitTests.Media;

/// <summary>The fakes of the resumable-run tests: the journal's store, a clock, the free disk space and the generator.</summary>
internal static class ResumeFakes
{
    public sealed class MemoryStore : IJournalStore
    {
        public List<string> Lines { get; } = [];
        public int Writes { get; private set; }
        public int Deletes { get; private set; }

        public IReadOnlyList<string> ReadLines() => Lines.ToList();

        public void WriteLines(IReadOnlyList<string> lines)
        {
            Lines.Clear();
            Lines.AddRange(lines);
            Writes++;
        }

        public void Delete()
        {
            Lines.Clear();
            Deletes++;
        }
    }

    public sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>A clock the test moves.</summary>
    public sealed class StepClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    public sealed class FakeSpace : IDiskSpace
    {
        public long Free { get; set; } = long.MaxValue;

        public long FreeBytes(string path) => Free;
    }

    public static PlannedVariant Variant(string id, string language = "en", string theme = "dark") => new(id, language, theme, "recapture", "r");

    public static VariantRecord Record(string id, string status, string hash = "h1", string language = "en", string theme = "dark", string? error = null) =>
        new(Variant(id, language, theme), hash, status, status == JournalStatus.Ok ? VariantOutcome.Regenerated : null, error);

    /// <summary>A stand-in for the process that stops a run: it is not one of the exceptions the regenerator isolates, so it ends the run like a kill.</summary>
    public sealed class SimulatedStop : Exception
    {
    }

    /// <summary>
    /// A generator that behaves like the real one on disk: a raw capture per variant in &lt;work&gt;/docs-captures, the composed images
    /// and compare.json in the staging folder, a step data folder next to the models installation, and a capture manifest when it
    /// fails. <see cref="Before"/> runs at the start of the n-th invocation and may throw <see cref="SimulatedStop"/>.
    /// </summary>
    public sealed class FakeGenerator
    {
        public int Invocations { get; private set; }
        /// <summary>The variants ("id lang.theme") of every capturing invocation, in order.</summary>
        public List<string> Covered { get; } = [];
        /// <summary>The variants of the invocations that only composed again.</summary>
        public List<string> Composed { get; } = [];
        public HashSet<string> Refuse { get; } = [];
        /// <summary>On a failing invocation: the captures it took before it failed.</summary>
        public HashSet<string> TakenBeforeFailure { get; } = [];
        /// <summary>Changed pixels of 100,000 against the previous image; 0: no visual change.</summary>
        public long Different { get; init; } = 5000;
        public Func<int, int> ExitFor { get; set; } = _ => 0;
        public Action<int>? Before { get; set; }

        public int Invoke(IReadOnlyList<string> args)
        {
            var n = ++Invocations;
            Before?.Invoke(n);
            var composeOnly = args.Contains("--compose-only");
            var exit = composeOnly ? 0 : ExitFor(n);
            var work = Value(args, "--work");
            var staged = Value(args, "--screenshots");
            var composes = exit is 0 or ScreenshotRegenerator.RefusedCapturesExitCode;
            var compare = new Dictionary<string, ScreenshotRegenerator.CompareEntry>();
            Directory.CreateDirectory(staged);
            Directory.CreateDirectory(Path.Combine(work, "docs-captures"));
            Directory.CreateDirectory(Path.Combine(work, "data-setup"));
            File.WriteAllText(Path.Combine(work, "data-setup", "scratch.bin"), "per-step data");
            foreach (var name in Value(args, "--only").Split(','))
                foreach (var language in Value(args, "--langs").Split(','))
                    foreach (var theme in Value(args, "--themes").Split(','))
                    {
                        var key = $"{name} {language}.{theme}";
                        (composeOnly ? Composed : Covered).Add(key);
                        var capture = Path.Combine(work, "docs-captures", $"{name}.{language}.{theme}.png".Replace('/', Path.DirectorySeparatorChar));
                        if (!composeOnly && !Refuse.Contains(key) && (composes || TakenBeforeFailure.Contains(key)))
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(capture)!);
                            File.WriteAllText(capture, "raw capture");
                        }
                        if (!composes || Refuse.Contains(key) || !File.Exists(capture)) continue;
                        var file = $"img/docs/{name}.{language}.{theme}.webp";
                        var path = Path.Combine(staged, file);
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        File.WriteAllText(path, $"image {name} {language}.{theme} v2 (invocation {n})");
                        compare[file] = new(true, true, Different, 100_000);
                    }
            if (!composes) File.WriteAllText(Path.Combine(work, "docs-captures", "manifest.json"), "{}");
            else File.WriteAllText(Path.Combine(staged, "compare.json"), JsonSerializer.Serialize(compare, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            return exit;
        }

        private static string Value(IReadOnlyList<string> args, string name) => args[args.ToList().IndexOf(name) + 1];
    }
}

/// <summary>The run journal: what it records, what survives a restart, what a damaged line does.</summary>
public sealed class RunJournalTests : IDisposable
{
    private readonly string temp = Directory.CreateTempSubdirectory("media-journal-tests-").FullName;

    public void Dispose() => Directory.Delete(temp, recursive: true);

    [Fact]
    public void A_run_is_unfinished_until_it_ends_and_the_journal_survives_a_reload()
    {
        var store = new ResumeFakes.MemoryStore();
        var journal = new RunJournal(store);
        Assert.False(journal.Exists);
        Assert.False(journal.IsUnfinished);
        journal.BeginRun(3);
        journal.Record([ResumeFakes.Record("a", JournalStatus.Ok), ResumeFakes.Record("b", JournalStatus.Failed, error: "boom")]);
        var reloaded = new RunJournal(store);
        Assert.True(reloaded.IsUnfinished);
        Assert.Equal(JournalStatus.Ok, reloaded.LatestOf("a", "en", "dark")!.Status);
        Assert.Equal("boom", reloaded.LatestOf("b", "en", "dark")!.Error);
        Assert.Null(reloaded.LatestOf("c", "en", "dark"));
        journal.EndRun();
        Assert.False(new RunJournal(store).IsUnfinished);
        Assert.True(new RunJournal(store).Exists);
    }

    [Fact]
    public void The_latest_entry_of_a_variant_wins_and_the_clock_is_injected()
    {
        var at = new DateTimeOffset(2026, 12, 15, 8, 30, 0, TimeSpan.Zero);
        var journal = new RunJournal(new ResumeFakes.MemoryStore(), new ResumeFakes.FixedClock(at));
        journal.BeginRun(1);
        journal.Record([ResumeFakes.Record("a", JournalStatus.Failed, error: "first")]);
        journal.Record([ResumeFakes.Record("a", JournalStatus.Ok)]);
        Assert.Equal(at, journal.StartedAt!.Value);
        Assert.Equal(JournalStatus.Ok, journal.LatestOf("a", "en", "dark")!.Status);
        Assert.Equal(at, journal.LatestOf("a", "en", "dark")!.At);
        Assert.Single(journal.Latest);
    }

    [Fact]
    public void The_last_run_is_timed_from_its_start_to_its_end_in_milliseconds()
    {
        var t0 = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var clock = new ResumeFakes.StepClock(t0);
        var store = new ResumeFakes.MemoryStore();
        var journal = new RunJournal(store, clock);
        Assert.Null(journal.LastRun);
        journal.BeginRun(4);
        clock.Now = t0.AddSeconds(4);
        journal.Record([Timed("a", t0, clock.Now), Timed("b", t0, clock.Now)]);
        clock.Now = t0.AddSeconds(10);
        journal.Record([Timed("c", t0.AddSeconds(4), clock.Now), Timed("d", t0.AddSeconds(4), clock.Now)]);
        var running = journal.LastRun!;
        Assert.False(running.Finished);
        Assert.Equal(TimeSpan.FromSeconds(10), running.Total);
        journal.EndRun();
        var finished = new RunJournal(store, clock).LastRun!;
        Assert.True(finished.Finished);
        Assert.Equal(4, finished.Variants);
        Assert.Equal(TimeSpan.FromSeconds(10), finished.Total);
        Assert.Equal(TimeSpan.FromSeconds(2.5), finished.AveragePerVariant);
        // Milliseconds, not ticks.
        var item = journal.LatestOf("a", "en", "dark")!;
        Assert.Equal(0L, item.Started!.Value.Ticks % TimeSpan.TicksPerMillisecond);
        Assert.Equal(t0.AddSeconds(4), item.Ended!.Value);
    }

    [Fact]
    public void Only_the_last_run_counts_and_skipped_variants_are_not_averaged()
    {
        var t0 = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var clock = new ResumeFakes.StepClock(t0);
        var journal = new RunJournal(new ResumeFakes.MemoryStore(), clock);
        journal.BeginRun(1);
        clock.Now = t0.AddSeconds(100);
        journal.Record([Timed("a", t0, clock.Now)]);
        journal.EndRun();
        clock.Now = t0.AddSeconds(200);
        journal.BeginRun(3);
        clock.Now = t0.AddSeconds(206);
        journal.Record([Timed("b", t0.AddSeconds(200), clock.Now)]);
        journal.Record([ResumeFakes.Record("c", JournalStatus.Skipped), ResumeFakes.Record("d", JournalStatus.Skipped)]);
        var last = journal.LastRun!;
        Assert.Equal(1, last.Variants);
        Assert.Equal(TimeSpan.FromSeconds(6), last.Total);
        var lines = string.Join('\n', RunStatusReport.Lines("run-dir", journal, [], all: false));
        Assert.Contains("last run so far: total 0:00:06.000 for 1 variant(s), average 6.0 s per variant", lines);
    }

    private static VariantRecord Timed(string id, DateTimeOffset started, DateTimeOffset ended) =>
        new(ResumeFakes.Variant(id), "h1", JournalStatus.Ok, VariantOutcome.Regenerated, null, started.AddTicks(1234), ended);

    [Fact]
    public void Every_change_is_written_in_one_step_and_an_empty_batch_writes_nothing()
    {
        var store = new ResumeFakes.MemoryStore();
        var journal = new RunJournal(store);
        journal.BeginRun(2);
        journal.Record([]);
        Assert.Equal(1, store.Writes);
        journal.Record([ResumeFakes.Record("a", JournalStatus.Ok), ResumeFakes.Record("b", JournalStatus.Ok)]);
        journal.EndRun();
        Assert.Equal(3, store.Writes);
        Assert.Equal(4, store.Lines.Count);
    }

    [Fact]
    public void Damaged_lines_are_skipped_and_counted_and_their_variants_are_simply_done_again()
    {
        var store = new ResumeFakes.MemoryStore();
        var seed = new RunJournal(store);
        seed.BeginRun(2);
        seed.Record([ResumeFakes.Record("a", JournalStatus.Ok)]);
        store.Lines.Insert(1, "{\"kind\":\"item\",\"id\":");
        store.Lines.Add("garbage");
        store.Lines.Add("{\"kind\":\"mystery\"}");
        store.Lines.Add("");
        var journal = new RunJournal(store);
        Assert.Equal(3, journal.Damaged);
        Assert.True(journal.IsUnfinished);
        Assert.Equal(JournalStatus.Ok, journal.LatestOf("a", "en", "dark")!.Status);
    }

    [Fact]
    public void Discard_forgets_the_run()
    {
        var store = new ResumeFakes.MemoryStore();
        var journal = new RunJournal(store);
        journal.BeginRun(1);
        journal.Discard();
        Assert.Equal(1, store.Deletes);
        Assert.False(journal.Exists);
        Assert.False(new RunJournal(store).Exists);
    }

    [Fact]
    public void The_file_store_writes_atomically_and_leaves_no_temporary_file()
    {
        var path = Path.Combine(temp, "media-run", "run-journal.jsonl");
        var journal = new RunJournal(new FileJournalStore(path));
        journal.BeginRun(1);
        journal.Record([ResumeFakes.Record("a", JournalStatus.Ok)]);
        Assert.Equal(2, File.ReadAllLines(path).Length);
        Assert.False(File.Exists(path + AtomicFile.TemporarySuffix));
        Assert.True(new RunJournal(new FileJournalStore(path)).IsUnfinished);
        new FileJournalStore(path).Delete();
        Assert.False(File.Exists(path));
        Assert.Empty(new FileJournalStore(path).ReadLines());
    }
}

/// <summary>Which planned variants a resumed run still has to do.</summary>
public sealed class ResumeSelectionTests
{
    private static RunJournal Journal()
    {
        var journal = new RunJournal(new ResumeFakes.MemoryStore());
        journal.BeginRun(7);
        journal.Record(
        [
            ResumeFakes.Record("a", JournalStatus.Ok), ResumeFakes.Record("b", JournalStatus.Ok), ResumeFakes.Record("c", JournalStatus.Ok, "old"),
            ResumeFakes.Record("d", JournalStatus.Failed, error: "x"), ResumeFakes.Record("e", JournalStatus.Failed, "old", error: "y"),
            ResumeFakes.Record("g", JournalStatus.Skipped),
        ]);
        return journal;
    }

    private static readonly PlannedVariant[] Planned = new[] { "a", "b", "c", "d", "e", "f", "g" }.Select(id => ResumeFakes.Variant(id)).ToArray();

    [Fact]
    public void A_variant_is_done_only_when_it_is_ok_for_the_same_sources_and_published()
    {
        var decision = ResumeSelection.Decide(Planned, Journal(), _ => "h1", v => v.Id != "b", retryFailed: false);
        Assert.Equal(["a"], decision.Done.Select(v => v.Id));
        // Failed for the same sources: not repeated. Failed for older sources, stopped, never tried, changed sources, not published: done.
        Assert.Equal(["d"], decision.Failed.Select(f => f.Variant.Id));
        Assert.Equal(["b", "c", "e", "f", "g"], decision.ToRun.Select(v => v.Id));
    }

    [Fact]
    public void Retry_failed_repeats_only_the_failed_variants()
    {
        var decision = ResumeSelection.Decide(Planned, Journal(), _ => "h1", _ => true, retryFailed: true);
        Assert.Equal(["a", "b"], decision.Done.Select(v => v.Id));
        Assert.Equal(["d", "e"], decision.ToRun.Select(v => v.Id));
        Assert.Equal(["c", "f", "g"], decision.Left.Select(v => v.Id));
        Assert.Empty(decision.Failed);
    }

    [Fact]
    public void A_variant_whose_sources_changed_since_is_done_again()
    {
        var decision = ResumeSelection.Decide(Planned.Take(1), Journal(), _ => "h2", _ => true, retryFailed: false);
        Assert.Empty(decision.Done);
        Assert.Equal(["a"], decision.ToRun.Select(v => v.Id));
    }
}

/// <summary>The lock, the atomic file, the disk guard, the clean-up and the capture salvage.</summary>
public sealed class RunSafetyTests : IDisposable
{
    private readonly string temp = Directory.CreateTempSubdirectory("media-safety-tests-").FullName;

    public void Dispose() => Directory.Delete(temp, recursive: true);

    [Fact]
    public void A_second_run_on_the_same_work_folder_is_refused_until_the_first_ends()
    {
        var path = Path.Combine(temp, "media-run", "run.lock");
        using (RunLock.Acquire(path))
        {
            var error = Assert.Throws<InvalidOperationException>(() => RunLock.Acquire(path));
            Assert.Contains("another media run", error.Message);
        }
        using (RunLock.Acquire(path)) Assert.True(File.Exists(path));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void An_atomic_write_replaces_the_file_and_leaves_no_temporary_file()
    {
        var path = Path.Combine(temp, "a", "b", "file.json");
        AtomicFile.WriteAllText(path, "one");
        AtomicFile.WriteAllText(path, "two");
        Assert.Equal("two", File.ReadAllText(path));
        var copy = Path.Combine(temp, "copy.bin");
        AtomicFile.Copy(path, copy);
        Assert.Equal("two", File.ReadAllText(copy));
        Assert.Empty(Directory.EnumerateFiles(temp, "*" + AtomicFile.TemporarySuffix, SearchOption.AllDirectories));
    }

    [Fact]
    public void The_disk_guard_does_nothing_with_room_or_without_a_limit()
    {
        var space = new ResumeFakes.FakeSpace { Free = 5 };
        var cleaned = 0;
        Assert.True(new DiskGuard(space, ["w"], 0, TimeSpan.Zero, _ => { }, _ => { }).EnsureRoom(() => cleaned++));
        space.Free = 50;
        Assert.True(new DiskGuard(space, ["w"], 10, TimeSpan.Zero, _ => { }, _ => { }).EnsureRoom(() => cleaned++));
        Assert.Equal(0, cleaned);
    }

    [Fact]
    public void The_disk_guard_cleans_its_own_files_first_and_goes_on_when_that_is_enough()
    {
        var space = new ResumeFakes.FakeSpace { Free = 5 };
        var slept = 0;
        var guard = new DiskGuard(space, ["w"], 10, TimeSpan.FromMinutes(30), _ => { }, _ => slept++);
        Assert.True(guard.EnsureRoom(() => space.Free = 50));
        Assert.Equal(0, slept);
    }

    [Fact]
    public void The_disk_guard_waits_for_space_and_gives_up_after_the_maximum_wait()
    {
        var space = new ResumeFakes.FakeSpace { Free = 5 };
        var slept = 0;
        var recovers = new DiskGuard(space, ["w"], 10, TimeSpan.FromMinutes(30), _ => { }, _ => { if (++slept == 2) space.Free = 50; });
        Assert.True(recovers.EnsureRoom(() => { }));
        Assert.Equal(2, slept);

        space.Free = 5;
        slept = 0;
        var givesUp = new DiskGuard(space, ["w"], 10, TimeSpan.FromSeconds(90), _ => { }, _ => slept++);
        Assert.False(givesUp.EnsureRoom(() => { }));
        Assert.Equal(3, slept);
    }

    [Fact]
    public void Every_drive_the_run_writes_to_needs_room()
    {
        var space = new SelectiveSpace();
        Assert.False(new DiskGuard(space, ["work", "target"], 10, TimeSpan.Zero, _ => { }, _ => { }).HasRoom());
        Assert.True(new DiskGuard(space, ["work"], 10, TimeSpan.Zero, _ => { }, _ => { }).HasRoom());
    }

    private sealed class SelectiveSpace : IDiskSpace
    {
        public long FreeBytes(string path) => path == "work" ? 50 : 5;
    }

    [Fact]
    public void A_committed_variant_loses_its_staged_previous_and_capture_files_and_nothing_else()
    {
        var (work, staging, target) = Folders();
        var staged = Touch(staging, "screenshots", "img", "docs", "a.en.dark.webp");
        var previous = Touch(staging, "previous", "img", "docs", "a.en.dark.webp");
        var capture = Touch(work, "docs-captures", "a.en.dark.png");
        var other = Touch(work, "docs-captures", "b.en.dark.png");
        var published = Touch(target, "img", "docs", "a.en.dark.webp");
        new RunCleanup(work, staging, target, keepCaptures: false, _ => { }).VariantCommitted(ResumeFakes.Variant("a"), "img/docs/a.en.dark.webp");
        Assert.All(new[] { staged, previous, capture }, p => Assert.False(File.Exists(p)));
        Assert.All(new[] { other, published }, p => Assert.True(File.Exists(p)));
    }

    [Fact]
    public void Captures_are_kept_on_request()
    {
        var (work, staging, target) = Folders();
        var capture = Touch(work, "docs-captures", "a.en.dark.png");
        new RunCleanup(work, staging, target, keepCaptures: true, _ => { }).VariantCommitted(ResumeFakes.Variant("a"), "img/docs/a.en.dark.webp");
        Assert.True(File.Exists(capture));
    }

    [Fact]
    public void Step_data_folders_go_but_the_models_installation_and_the_clones_stay()
    {
        var (work, staging, target) = Folders();
        var setup = Touch(work, "data-setup", "x.bin");
        var admin = Touch(work, "data-admin", "y.bin");
        var models = Touch(work, "data", "models.bin");
        var repos = Touch(work, "repos", "clone", "HEAD");
        new RunCleanup(work, staging, target, keepCaptures: false, _ => { }).PruneStepData();
        Assert.False(File.Exists(setup));
        Assert.False(File.Exists(admin));
        Assert.True(File.Exists(models));
        Assert.True(File.Exists(repos));
    }

    [Fact]
    public void The_emergency_clean_up_removes_staged_files_and_half_written_publishes_but_not_published_images()
    {
        var (work, staging, target) = Folders();
        var staged = Touch(staging, "screenshots", "img", "docs", "a.en.dark.webp");
        var previous = Touch(staging, "previous", "img", "docs", "a.en.dark.webp");
        var metadata = Touch(staging, "site", "src", "data", "screenshots.json");
        var half = Touch(target, "img", "docs", "a.en.dark.webp" + AtomicFile.TemporarySuffix);
        var published = Touch(target, "img", "docs", "a.en.dark.webp");
        var cleanup = new RunCleanup(work, staging, target, keepCaptures: false, _ => { });
        cleanup.OwnTemporaryFiles();
        Assert.False(File.Exists(staged));
        Assert.False(File.Exists(previous));
        Assert.False(File.Exists(half));
        Assert.True(File.Exists(published));
        Assert.True(File.Exists(metadata));
        cleanup.RunFinished();
        Assert.False(Directory.Exists(staging));
        Assert.True(File.Exists(published));
    }

    [Fact]
    public void A_manifest_is_salvaged_only_when_it_was_saved_by_the_run_that_just_failed()
    {
        var captures = Path.Combine(temp, "docs-captures");
        var started = new DateTime(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);
        Assert.False(CaptureSalvage.ManifestSavedSince(captures, started));
        var manifest = Touch(temp, "docs-captures", "manifest.json");
        File.SetLastWriteTimeUtc(manifest, started.AddMinutes(-1));
        Assert.False(CaptureSalvage.ManifestSavedSince(captures, started));
        File.SetLastWriteTimeUtc(manifest, started.AddSeconds(5));
        Assert.True(CaptureSalvage.ManifestSavedSince(captures, started));
    }

    private (string Work, string Staging, string Target) Folders() => (Path.Combine(temp, "work"), Path.Combine(temp, "staging"), Path.Combine(temp, "target"));

    private static string Touch(params string[] parts)
    {
        var path = Path.Combine(parts);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }
}

/// <summary>The regenerator with a journal: commit per generator run, resume, retry, failure isolation, clean-up, disk guard, salvage.</summary>
public sealed class ResumableRegenerationTests : IDisposable
{
    private readonly MemoryFiles repo = Repository();
    private readonly string temp = Directory.CreateTempSubdirectory("media-resume-tests-").FullName;

    public void Dispose() => Directory.Delete(temp, recursive: true);

    private string Work => Path.Combine(temp, "work");
    private string Target => Path.Combine(temp, "target");
    private string RegistryFile => Path.Combine(temp, "registry.json");
    private string JournalFile => Path.Combine(Work, "media-run", "run-journal.jsonl");
    private string LockFile => Path.Combine(Work, "media-run", "run.lock");

    /// <summary>Three generator runs of two variants each (one language, both themes of three screenshots).</summary>
    private static readonly string[] AllVariants =
    [
        "overview/page ar.dark", "overview/page ar.light", "overview/stats en.dark", "overview/stats en.light", "settings/page de.dark", "settings/page de.light",
    ];

    [Fact]
    public void Each_generator_run_is_committed_before_the_next_one_starts()
    {
        var registry = PublishedRegistry();
        var original = Checksums(registry);
        string? journalAtSecondRun = null;
        string? registryAtSecondRun = null;
        var generator = new ResumeFakes.FakeGenerator
        {
            Before = n =>
            {
                if (n != 2) return;
                journalAtSecondRun = File.ReadAllText(JournalFile);
                registryAtSecondRun = File.ReadAllText(RegistryFile);
            },
        };
        var outcomes = Run(registry, generator, new RunJournal(new FileJournalStore(JournalFile)));
        Assert.Equal(6, outcomes.Count(o => o.Result == VariantOutcome.Regenerated));
        // Before the second run the first one's two variants were in the journal and in the saved registry already, and nothing else.
        Assert.Equal(2, journalAtSecondRun!.Split('\n', StringSplitOptions.RemoveEmptyEntries).Count(l => l.Contains("\"kind\":\"item\"")));
        Assert.Equal(2, Checksums(ScreenshotRegistry.Parse(registryAtSecondRun!)).Count(c => original[c.Key] != c.Value));
        Assert.False(new RunJournal(new FileJournalStore(JournalFile)).IsUnfinished);
    }

    [Fact]
    public void A_stop_in_the_middle_continues_where_it_stopped_and_repeats_nothing()
    {
        var registry = PublishedRegistry();
        var first = new ResumeFakes.FakeGenerator { Before = n => { if (n == 2) throw new ResumeFakes.SimulatedStop(); } };
        Assert.Throws<ResumeFakes.SimulatedStop>(() => { Run(registry, first, new RunJournal(new FileJournalStore(JournalFile))); });
        Assert.Equal(2, first.Covered.Count);
        Assert.True(new RunJournal(new FileJournalStore(JournalFile)).IsUnfinished);

        // A new process: the registry and the journal come from the disk; the dead process's lock is gone.
        var reloaded = ScreenshotRegistry.Load(RegistryFile);
        var second = new ResumeFakes.FakeGenerator();
        var outcomes = Run(reloaded, second, new RunJournal(new FileJournalStore(JournalFile)), new ResumeOptions { Require = true });
        Assert.Equal(4, second.Covered.Count);
        Assert.Empty(second.Covered.Intersect(first.Covered));
        Assert.Equal(AllVariants.Order(), first.Covered.Concat(second.Covered).Order());
        Assert.Equal(2, outcomes.Count(o => o.Result == VariantOutcome.AlreadyDone));
        Assert.Equal(4, outcomes.Count(o => o.Result == VariantOutcome.Regenerated));
        Assert.False(new RunJournal(new FileJournalStore(JournalFile)).IsUnfinished);
        Assert.All(reloaded.Shots.SelectMany(s => s.Variants.Values), v => Assert.Equal(Statuses.Valid, v.Status));
    }

    [Fact]
    public void Restart_forgets_the_unfinished_run_and_does_everything_again()
    {
        var registry = PublishedRegistry();
        var first = new ResumeFakes.FakeGenerator { Before = n => { if (n == 2) throw new ResumeFakes.SimulatedStop(); } };
        Assert.Throws<ResumeFakes.SimulatedStop>(() => { Run(registry, first, new RunJournal(new FileJournalStore(JournalFile))); });
        var second = new ResumeFakes.FakeGenerator();
        Run(ScreenshotRegistry.Load(RegistryFile), second, new RunJournal(new FileJournalStore(JournalFile)), new ResumeOptions { Restart = true });
        Assert.Equal(6, second.Covered.Count);
    }

    [Fact]
    public void A_plain_run_after_a_finished_run_starts_over()
    {
        var registry = PublishedRegistry();
        Run(registry, new ResumeFakes.FakeGenerator(), new RunJournal(new FileJournalStore(JournalFile)));
        var again = new ResumeFakes.FakeGenerator();
        Run(registry, again, new RunJournal(new FileJournalStore(JournalFile)));
        Assert.Equal(6, again.Covered.Count);
    }

    [Fact]
    public void Resume_and_retry_failed_stop_when_there_is_nothing_to_continue()
    {
        var registry = PublishedRegistry();
        var resume = Assert.Throws<InvalidOperationException>(() =>
            Run(registry, new ResumeFakes.FakeGenerator(), new RunJournal(new FileJournalStore(JournalFile)), new ResumeOptions { Require = true }));
        Assert.Contains("--resume", resume.Message);
        var retry = Assert.Throws<InvalidOperationException>(() =>
            Run(registry, new ResumeFakes.FakeGenerator(), new RunJournal(new FileJournalStore(JournalFile)), new ResumeOptions { RetryFailed = true }));
        Assert.Contains("--retry-failed", retry.Message);
    }

    [Fact]
    public void One_refused_capture_fails_alone_and_retry_failed_repeats_only_it()
    {
        var registry = PublishedRegistry();
        var oldSha = registry.Find("overview/page")!.Variants["ar.light"].Sha256;
        var first = new ResumeFakes.FakeGenerator { ExitFor = _ => ScreenshotRegenerator.RefusedCapturesExitCode };
        first.Refuse.Add("overview/page ar.light");
        var outcomes = Run(registry, first, new RunJournal(new FileJournalStore(JournalFile)));
        Assert.Equal(5, outcomes.Count(o => o.Result == VariantOutcome.Regenerated));
        Assert.Equal("overview/page", Assert.Single(outcomes, o => o.Result == VariantOutcome.Failed).Variant.Id);
        var saved = ScreenshotRegistry.Load(RegistryFile);
        Assert.Equal(Statuses.Failed, saved.Find("overview/page")!.Variants["ar.light"].Status);
        Assert.Equal(oldSha, saved.Find("overview/page")!.Variants["ar.light"].Sha256);
        var journal = new RunJournal(new FileJournalStore(JournalFile));
        Assert.Equal(JournalStatus.Failed, journal.LatestOf("overview/page", "ar", "light")!.Status);
        Assert.False(journal.IsUnfinished);

        var retry = new ResumeFakes.FakeGenerator();
        var retried = Run(saved, retry, new RunJournal(new FileJournalStore(JournalFile)), new ResumeOptions { RetryFailed = true });
        Assert.Equal(["overview/page ar.light"], retry.Covered);
        Assert.Equal(5, retried.Count(o => o.Result == VariantOutcome.AlreadyDone));
        Assert.Equal(VariantOutcome.Regenerated, Assert.Single(retried, o => o.Result == VariantOutcome.Regenerated).Result);
        Assert.Equal(Statuses.Valid, saved.Find("overview/page")!.Variants["ar.light"].Status);
        Assert.Equal(JournalStatus.Ok, new RunJournal(new FileJournalStore(JournalFile)).LatestOf("overview/page", "ar", "light")!.Status);
    }

    [Fact]
    public void A_generator_run_that_fails_fails_only_its_own_variants()
    {
        var registry = PublishedRegistry();
        var before = registry.Shots.ToDictionary(s => s.Id, s => s.Variants.ToDictionary(v => v.Key, v => v.Value.Sha256));
        var generator = new ResumeFakes.FakeGenerator { ExitFor = n => n == 2 ? 3 : 0 };
        var outcomes = Run(registry, generator, new RunJournal(new FileJournalStore(JournalFile)));
        Assert.Equal(4, outcomes.Count(o => o.Result == VariantOutcome.Regenerated));
        var failed = outcomes.Where(o => o.Result == VariantOutcome.Failed).ToList();
        Assert.Equal(2, failed.Count);
        Assert.All(failed, o => Assert.Contains("generator exited with 3", o.Detail));
        // The images of the failed run are as they were, in the registry and in the checkout.
        Assert.All(failed, o => Assert.Equal(before[o.Variant.Id][o.Variant.Key], registry.Find(o.Variant.Id)!.Variants[o.Variant.Key].Sha256));
        Assert.All(failed, o => Assert.Equal(Statuses.Failed, ScreenshotRegistry.Load(RegistryFile).Find(o.Variant.Id)!.Variants[o.Variant.Key].Status));
        var journal = new RunJournal(new FileJournalStore(JournalFile));
        Assert.Equal(2, journal.Latest.Count(e => e.Status == JournalStatus.Failed));
        Assert.Equal(4, journal.Latest.Count(e => e.Status == JournalStatus.Ok));
    }

    [Fact]
    public void A_generator_that_cannot_start_fails_its_run_not_the_command()
    {
        var registry = PublishedRegistry();
        var generator = new ResumeFakes.FakeGenerator { Before = n => { if (n == 1) throw new IOException("disk error"); } };
        var outcomes = Run(registry, generator, new RunJournal(new FileJournalStore(JournalFile)));
        Assert.Equal(2, outcomes.Count(o => o.Result == VariantOutcome.Failed));
        Assert.Equal(4, outcomes.Count(o => o.Result == VariantOutcome.Regenerated));
        Assert.Contains("disk error", outcomes.First(o => o.Result == VariantOutcome.Failed).Detail);
    }

    [Fact]
    public void Temporary_files_are_gone_when_the_run_ends_but_the_models_installation_stays()
    {
        var registry = PublishedRegistry();
        Directory.CreateDirectory(Path.Combine(Work, "data"));
        File.WriteAllText(Path.Combine(Work, "data", "models.bin"), "models");
        Run(registry, new ResumeFakes.FakeGenerator(), new RunJournal(new FileJournalStore(JournalFile)));
        Assert.False(Directory.Exists(Path.Combine(temp, "staging")));
        Assert.False(Directory.Exists(Path.Combine(Work, "data-setup")));
        Assert.True(File.Exists(Path.Combine(Work, "data", "models.bin")));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(Work, "docs-captures"), "*.png", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(Target, "*" + AtomicFile.TemporarySuffix, SearchOption.AllDirectories));
    }

    [Fact]
    public void Captures_are_kept_on_request_and_for_failed_variants()
    {
        var kept = Run(PublishedRegistry(), new ResumeFakes.FakeGenerator(), new RunJournal(new FileJournalStore(JournalFile)), keepCaptures: true);
        Assert.Equal(6, kept.Count);
        Assert.Equal(6, Directory.EnumerateFiles(Path.Combine(Work, "docs-captures"), "*.png", SearchOption.AllDirectories).Count());
    }

    [Fact]
    public void A_failed_variant_keeps_the_capture_a_retry_that_only_composes_needs()
    {
        var generator = new ResumeFakes.FakeGenerator { ExitFor = n => n == 1 ? 3 : 0 };
        generator.TakenBeforeFailure.Add("overview/page ar.dark");
        var clock = new ResumeFakes.FixedClock(DateTimeOffset.UtcNow.AddHours(1));
        var outcomes = Run(PublishedRegistry(), generator, new RunJournal(new FileJournalStore(JournalFile)), clock: clock);
        Assert.Equal(2, outcomes.Count(o => o.Result == VariantOutcome.Failed));
        Assert.True(File.Exists(Path.Combine(Work, "docs-captures", "overview", "page.ar.dark.png")));
    }

    [Fact]
    public void The_captures_a_failed_generator_took_are_composed_and_kept()
    {
        var generator = new ResumeFakes.FakeGenerator { ExitFor = n => n == 1 ? 3 : 0 };
        generator.TakenBeforeFailure.Add("overview/page ar.dark");
        var clock = new ResumeFakes.FixedClock(DateTimeOffset.UtcNow.AddHours(-1));
        var outcomes = Run(PublishedRegistry(), generator, new RunJournal(new FileJournalStore(JournalFile)), clock: clock);
        Assert.Equal(["overview/page ar.dark", "overview/page ar.light"], generator.Composed);
        Assert.Equal(VariantOutcome.Regenerated, outcomes.Single(o => o.Variant.Id == "overview/page" && o.Variant.Key == "ar.dark").Result);
        var light = outcomes.Single(o => o.Variant.Id == "overview/page" && o.Variant.Key == "ar.light");
        Assert.Equal(VariantOutcome.Failed, light.Result);
        Assert.Contains("before it took this capture", light.Detail);
        Assert.Equal(5, outcomes.Count(o => o.Result == VariantOutcome.Regenerated));
    }

    [Fact]
    public void A_full_disk_stops_the_run_between_generator_runs_and_resume_does_the_rest()
    {
        var space = new ResumeFakes.FakeSpace();
        var guard = new DiskGuard(space, [Work], 10, TimeSpan.Zero, _ => { }, _ => { });
        var first = new ResumeFakes.FakeGenerator { Before = n => { if (n == 1) space.Free = 1; } };
        var registry = PublishedRegistry();
        var outcomes = Run(registry, first, new RunJournal(new FileJournalStore(JournalFile)), guard: guard);
        Assert.Equal(2, first.Covered.Count);
        Assert.Equal(2, outcomes.Count(o => o.Result == VariantOutcome.Regenerated));
        Assert.Equal(4, outcomes.Count(o => o.Result == VariantOutcome.Stopped));
        var journal = new RunJournal(new FileJournalStore(JournalFile));
        Assert.True(journal.IsUnfinished);
        Assert.Equal(4, journal.Latest.Count(e => e.Status == JournalStatus.Skipped));

        space.Free = long.MaxValue;
        var second = new ResumeFakes.FakeGenerator();
        var resumed = Run(ScreenshotRegistry.Load(RegistryFile), second, new RunJournal(new FileJournalStore(JournalFile)), new ResumeOptions { Require = true }, guard: guard);
        Assert.Equal(4, second.Covered.Count);
        Assert.Empty(second.Covered.Intersect(first.Covered));
        Assert.Equal(2, resumed.Count(o => o.Result == VariantOutcome.AlreadyDone));
        Assert.False(new RunJournal(new FileJournalStore(JournalFile)).IsUnfinished);
    }

    [Fact]
    public void A_run_kept_aside_copies_the_images_under_their_tag_and_changes_nothing_published()
    {
        var registry = PublishedRegistry();
        var published = Directory.EnumerateFiles(Target, "*", SearchOption.AllDirectories).ToDictionary(f => f, Hashing.Sha256File);
        var shas = Checksums(registry);
        var aside = Path.Combine(temp, "aside");
        var outcomes = Run(registry, new ResumeFakes.FakeGenerator(), new RunJournal(new FileJournalStore(JournalFile)), aside: aside);
        Assert.Equal(6, outcomes.Count(o => o.Result == VariantOutcome.Regenerated));
        Assert.Equal(["overview-page.ar.dark.A.webp", "overview-page.ar.light.A.webp", "overview-stats.en.dark.A.webp", "overview-stats.en.light.A.webp",
            "settings-page.de.dark.A.webp", "settings-page.de.light.A.webp"],
            Directory.EnumerateFiles(aside).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal));
        Assert.Contains("v2", File.ReadAllText(Path.Combine(aside, "overview-page.ar.dark.A.webp")));
        Assert.Equal(published, Directory.EnumerateFiles(Target, "*", SearchOption.AllDirectories).ToDictionary(f => f, Hashing.Sha256File));
        Assert.Equal(shas, Checksums(registry));
        Assert.False(File.Exists(RegistryFile));
        Assert.False(File.Exists(Path.Combine(temp, "screenshots.json")));
        Assert.Equal(6, new RunJournal(new FileJournalStore(JournalFile)).Latest.Count(e => e.Status == JournalStatus.Ok));
    }

    [Fact]
    public void A_gpu_run_records_its_renderer_on_replaced_images_only()
    {
        var registry = PublishedRegistry();
        Run(registry, new ResumeFakes.FakeGenerator { Different = 0 }, new RunJournal(new FileJournalStore(JournalFile)), renderMode: RenderModes.Gpu);
        // Preserved images are still the software files.
        Assert.All(registry.Shots.SelectMany(s => s.Variants.Values), v => Assert.Null(v.Renderer));
        Assert.DoesNotContain("\"renderer\"", registry.ToJson());

        Run(registry, new ResumeFakes.FakeGenerator(), new RunJournal(new FileJournalStore(JournalFile)), renderMode: RenderModes.Gpu);
        var saved = ScreenshotRegistry.Load(RegistryFile);
        Assert.Equal(6, saved.Shots.SelectMany(s => s.Variants.Values).Count(v => v.Renderer == RenderModes.Gpu));

        Run(saved, new ResumeFakes.FakeGenerator(), new RunJournal(new FileJournalStore(JournalFile)));
        Assert.DoesNotContain("\"renderer\"", ScreenshotRegistry.Load(RegistryFile).ToJson());
    }

    [Fact]
    public void An_unfinished_run_of_another_render_mode_is_not_continued()
    {
        var registry = PublishedRegistry();
        var first = new ResumeFakes.FakeGenerator { Before = n => { if (n == 2) throw new ResumeFakes.SimulatedStop(); } };
        Assert.Throws<ResumeFakes.SimulatedStop>(() => { Run(registry, first, new RunJournal(new FileJournalStore(JournalFile))); });

        foreach (var options in new[] { new ResumeOptions { Require = true }, new ResumeOptions { RetryFailed = true } })
        {
            var error = Assert.Throws<InvalidOperationException>(() => Run(ScreenshotRegistry.Load(RegistryFile), new ResumeFakes.FakeGenerator(),
                new RunJournal(new FileJournalStore(JournalFile)), options, renderMode: RenderModes.Gpu));
            Assert.Contains("--render-mode software", error.Message);
        }

        var gpu = new ResumeFakes.FakeGenerator();
        var outcomes = Run(ScreenshotRegistry.Load(RegistryFile), gpu, new RunJournal(new FileJournalStore(JournalFile)), renderMode: RenderModes.Gpu);
        Assert.Equal(6, gpu.Covered.Count);
        Assert.DoesNotContain(outcomes, o => o.Result == VariantOutcome.AlreadyDone);
        Assert.Equal(RenderModes.Gpu, new RunJournal(new FileJournalStore(JournalFile)).Renderer);
    }

    [Fact]
    public void A_gpu_run_that_stopped_is_continued_in_gpu_mode()
    {
        var registry = PublishedRegistry();
        var first = new ResumeFakes.FakeGenerator { Before = n => { if (n == 2) throw new ResumeFakes.SimulatedStop(); } };
        Assert.Throws<ResumeFakes.SimulatedStop>(() => { Run(registry, first, new RunJournal(new FileJournalStore(JournalFile)), renderMode: RenderModes.Gpu); });
        var second = new ResumeFakes.FakeGenerator();
        Run(ScreenshotRegistry.Load(RegistryFile), second, new RunJournal(new FileJournalStore(JournalFile)), new ResumeOptions { Require = true }, renderMode: RenderModes.Gpu);
        Assert.Equal(4, second.Covered.Count);
    }

    [Fact]
    public void Another_run_on_the_same_work_folder_is_refused()
    {
        using var held = RunLock.Acquire(LockFile);
        var generator = new ResumeFakes.FakeGenerator();
        Assert.Throws<InvalidOperationException>(() => Run(PublishedRegistry(), generator, new RunJournal(new FileJournalStore(JournalFile))));
        Assert.Equal(0, generator.Invocations);
    }

    [Fact]
    public void The_status_report_counts_the_registry_and_the_run_per_language()
    {
        var registry = Registry(repo);
        registry.Find("overview/stats")!.Variants["en.dark"].Status = Statuses.Valid;
        registry.Find("overview/stats")!.Variants["en.light"].Status = Statuses.Failed;
        registry.Find("overview/stats")!.Variants["de.dark"].Status = Statuses.Outdated;
        var journal = new RunJournal(new ResumeFakes.MemoryStore());
        journal.BeginRun(3);
        journal.Record(
        [
            ResumeFakes.Record("overview/stats", JournalStatus.Ok), ResumeFakes.Record("overview/stats", JournalStatus.Failed, theme: "light", error: "boom"),
            ResumeFakes.Record("overview/stats", JournalStatus.Skipped, language: "de"),
        ]);
        var rows = RunStatusReport.ByLanguage(registry, journal);
        var en = Assert.Single(rows, r => r.Language == "en");
        Assert.Equal(1, en.Valid);
        Assert.Equal(1, en.ToRetake);
        Assert.Equal((1, 1, 0), (en.RunDone, en.RunFailed, en.RunStopped));
        var de = Assert.Single(rows, r => r.Language == "de");
        Assert.Equal(1, de.Outdated);
        Assert.Equal(1, de.RunStopped);

        var unfinished = string.Join('\n', RunStatusReport.Lines("run-dir", journal, rows, all: false));
        Assert.Contains("UNFINISHED", unfinished);
        Assert.Contains("failed overview/stats [en.light]: boom", unfinished);
        journal.EndRun();
        var finished = string.Join('\n', RunStatusReport.Lines("run-dir", journal, rows, all: false));
        Assert.Contains("finished", finished);
        Assert.Contains("--retry-failed", finished);
        Assert.Contains("run: none", RunStatusReport.Lines("run-dir", new RunJournal(new ResumeFakes.MemoryStore()), rows, all: false)[0]);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>A registry generated from the fixture and a checkout with an image per variant ("v1" content).</summary>
    private ScreenshotRegistry PublishedRegistry()
    {
        var registry = Registry(repo);
        Generate(registry, repo);
        foreach (var shot in registry.Shots)
            foreach (var (key, variant) in shot.Variants)
            {
                var path = Path.Combine(Target, variant.File);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, $"image {shot.Id} {key} v1");
                variant.Sha256 = Hashing.Sha256File(path);
            }
        return registry;
    }

    private static Dictionary<(string Id, string Key), string?> Checksums(ScreenshotRegistry registry) =>
        registry.Shots.SelectMany(s => s.Variants.Select(v => (s.Id, v.Key, v.Value.Sha256))).ToDictionary(t => (t.Id, t.Key), t => t.Sha256);

    private IReadOnlyList<VariantOutcome> Run(ScreenshotRegistry registry, ResumeFakes.FakeGenerator generator, IRunJournal journal, ResumeOptions? resume = null,
        DiskGuard? guard = null, bool keepCaptures = false, TimeProvider? clock = null, string? aside = null, string renderMode = RenderModes.Software)
    {
        var plan = RegenerationPlanner.Plan(registry, AllVariants.Select(Parse), Config());
        var regenerator = new ScreenshotRegenerator(Config(), temp, _ => { })
        {
            WorkDirectory = Work,
            CacheDirectory = Path.Combine(temp, "cache"),
            StagingDirectory = Path.Combine(temp, "staging"),
            TargetDirectory = Target,
            MetadataFile = Path.Combine(temp, "screenshots.json"),
            Generator = generator.Invoke,
            RenderMode = renderMode,
            Journal = journal,
            Resume = resume ?? new ResumeOptions(),
            LockFile = LockFile,
            SaveRegistry = saved => saved.Save(RegistryFile),
            DiskGuard = guard,
            KeepCaptures = keepCaptures,
            Clock = clock ?? TimeProvider.System,
            OutputDirectory = aside,
            Tag = "A",
        };
        return regenerator.Run(plan, registry, new ShotSet(Model(repo, registry), registry));
    }

    private static PlannedVariant Parse(string variant)
    {
        var parts = variant.Split(' ');
        var key = RegistryBuilder.Split(parts[1]);
        return new PlannedVariant(parts[0], key.Language, key.Theme, "recapture", "r");
    }
}
