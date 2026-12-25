// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Media.Assets;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Screenshots;

/// <summary>A variant to (re)generate and how: capture again, or only compose again from the existing capture.</summary>
public sealed record PlannedVariant(string Id, string Language, string Theme, string Action, string Reason)
{
    public string Key => Language + "." + Theme;

    /// <summary>The raw capture the generator takes for this variant: <c>&lt;work&gt;/docs-captures/&lt;name&gt;.&lt;lang&gt;.&lt;theme&gt;.png</c>.</summary>
    public string CapturePath(string workDirectory) =>
        Path.Combine(workDirectory, "docs-captures", $"{Id}.{Language}.{Theme}.png".Replace('/', Path.DirectorySeparatorChar));
}

/// <summary>One run of the screenshot generator (tools/showcase) for a set of screenshots of one capture step.</summary>
public sealed record GeneratorRun(string Step, string Action, IReadOnlyList<string> Names, IReadOnlyList<string> Languages, IReadOnlyList<string> Themes,
    bool NeedsModelsData, bool LoadsModels)
{
    public int Variants => Names.Count * Languages.Count * Themes.Count;

    /// <summary>The generator's arguments (without the work, cache and staging folders, which <see cref="ScreenshotRegenerator"/> adds).</summary>
    public IReadOnlyList<string> Arguments()
    {
        var args = new List<string> { "--scenario", "docs" };
        if (Action == "recompose") args.Add("--compose-only");
        else args.AddRange(["--docs-steps", Step]);
        args.AddRange(["--langs", string.Join(',', Languages), "--themes", string.Join(',', Themes), "--only", string.Join(',', Names)]);
        if (NeedsModelsData && Action != "recompose") args.Add("--reuse-data");
        return args;
    }
}

public sealed class RegenerationPlan
{
    public List<PlannedVariant> Variants { get; } = [];
    public List<GeneratorRun> Runs { get; } = [];
    public List<string> Notes { get; } = [];
}

/// <summary>
/// Turns a set of variants into the fewest generator runs that produce exactly them: grouped by capture step and action, screenshots
/// with the same languages and themes share a run; a run never covers a variant that was not asked for (no Cartesian product beyond
/// the request), so a set that is not a full language × theme product is split per language.
/// </summary>
public static class RegenerationPlanner
{
    /// <summary>The step that makes the working installation (<c>&lt;work&gt;/data</c>, clones, models) which the steps of
    /// <c>StepsNeedingModels</c> start from: its runs come first.</summary>
    public const string ModelsStep = "models";

    public static RegenerationPlan Plan(ScreenshotRegistry registry, IEnumerable<PlannedVariant> variants, MediaConfig config)
    {
        var plan = new RegenerationPlan();
        plan.Variants.AddRange(variants.DistinctBy(v => (v.Id, v.Key)).OrderBy(v => v.Id, StringComparer.Ordinal).ThenBy(v => v.Key, StringComparer.Ordinal));
        foreach (var group in plan.Variants.GroupBy(v => (registry.Find(v.Id)?.Step ?? "unknown", v.Action))
                     .OrderBy(g => g.Key.Item1 == ModelsStep ? 0 : 1).ThenBy(g => g.Key.Item1, StringComparer.Ordinal))
        {
            var (step, action) = group.Key;
            if (step == "unknown")
            {
                plan.Notes.Add($"no capture step known for {string.Join(", ", group.Select(v => v.Id).Distinct())}: not generated");
                continue;
            }
            var byName = group.GroupBy(v => v.Id).ToDictionary(g => g.Key, g => g.Select(v => v.Key).ToHashSet(StringComparer.Ordinal));
            foreach (var same in byName.GroupBy(p => string.Join(',', p.Value.Order(StringComparer.Ordinal))))
            {
                var keys = same.First().Value;
                var names = same.Select(p => p.Key).Order(StringComparer.Ordinal).ToList();
                var languages = keys.Select(k => RegistryBuilder.Split(k).Language).Distinct().ToList();
                var themes = keys.Select(k => RegistryBuilder.Split(k).Theme).Distinct().ToList();
                var needs = config.Capture.StepsNeedingModels.Contains(step);
                var loads = config.Capture.StepsLoadingModels.Contains(step);
                if (keys.Count == languages.Count * themes.Count)
                    plan.Runs.Add(new GeneratorRun(step, action, names, Order(registry, languages), themes.Order(StringComparer.Ordinal).ToList(), needs, loads));
                else
                    foreach (var language in Order(registry, languages))
                        plan.Runs.Add(new GeneratorRun(step, action, names, [language],
                            keys.Where(k => RegistryBuilder.Split(k).Language == language).Select(k => RegistryBuilder.Split(k).Theme).Order(StringComparer.Ordinal).ToList(), needs, loads));
            }
            if (config.Capture.StepsNeedingModels.Contains(step) && action == "recapture")
                plan.Notes.Add($"step {step} needs the working installation of the models step in the work folder (--work with data/, --cache with its models; run the models step once with the same --work and --cache)");
            if (config.Capture.StepsLoadingModels.Contains(step) && action == "recapture")
                plan.Notes.Add($"step {step} loads local chat models: the generator waits for the GpuLease (one process at a time)");
        }
        return plan;
    }

    /// <summary>
    /// Why this plan cannot work with these folders, or null. A run without the models step starts from what an earlier one left: the
    /// installation in the work folder and the downloaded models in the cache. Without them the generator only fails after its start, once
    /// per run, with an unhandled exception.
    /// </summary>
    public static string? MissingModelsData(RegenerationPlan plan, MediaConfig config, string workDirectory, string cacheDirectory)
    {
        var recaptured = plan.Runs.Where(r => r.Action == "recapture").Select(r => r.Step).ToHashSet(StringComparer.Ordinal);
        var needing = recaptured.Where(config.Capture.StepsNeedingModels.Contains).Order(StringComparer.Ordinal).ToList();
        if (needing.Count == 0 || recaptured.Contains(ModelsStep)) return null;
        var data = Path.Combine(workDirectory, "data");
        var embedding = Path.Combine(cacheDirectory, "models", "multilingual-e5-small");
        var chat = Path.Combine(cacheDirectory, "chat-models");
        var missing = new List<string>();
        if (!Directory.Exists(data)) missing.Add($"the installation {data}");
        if (!File.Exists(Path.Combine(embedding, "model.onnx")) || !File.Exists(Path.Combine(embedding, "tokenizer.json")))
            missing.Add($"the embedding model in {embedding}");
        if (!Directory.Exists(chat) || !Directory.EnumerateFileSystemEntries(chat).Any()) missing.Add($"the chat models in {chat}");
        return missing.Count == 0 ? null
            : $"step(s) {string.Join(", ", needing)} need what the models step leaves behind, and it is missing: {string.Join("; ", missing)}. "
              + "Pass the same --work and --cache as the run of the models step (--cache defaults to <work>/cache), or run that step first.";
    }

    private static List<string> Order(ScreenshotRegistry registry, IEnumerable<string> languages)
    {
        var order = registry.Languages.Select(l => l.Code).ToList();
        return languages.OrderBy(l => order.IndexOf(l) is var i && i < 0 ? int.MaxValue : i).ToList();
    }
}


/// <summary>What happened to one planned variant.</summary>
public sealed record VariantOutcome(PlannedVariant Variant, string Result, string? Detail)
{
    public const string Regenerated = "regenerated";
    public const string Preserved = "preserved";
    public const string Failed = "failed";
    /// <summary>Done in the earlier run this run continues (the journal): not repeated.</summary>
    public const string AlreadyDone = "already done";
    /// <summary>Not attempted: the run stopped before it (free disk space below the limit); a resumed run does it.</summary>
    public const string Stopped = "stopped";
}

/// <summary>
/// Runs the plan: every generator run writes into a staging folder (never into the published images); the previous image of every
/// variant of the run is taken from the screenshot branch for the comparison. A run that fails leaves every image and checksum as it
/// was and marks its variants failed. After a successful run, each variant whose new image shows no meaningful visual change keeps its
/// old file (and checksum); the others are copied into the target checkout (write to a temporary file, then rename). The registry gets
/// the new fingerprints, checksums, dates and commit; the site metadata gets the sizes and marks of the regenerated variants.
/// <para>
/// With a <see cref="Journal"/> the run survives a stop: each generator run is a batch that is committed (images, site metadata,
/// registry, journal) before the next one starts, a failure of one variant or one generator run is recorded and the others go on, and
/// the next start continues with what is not done (<see cref="ResumeSelection"/>). Temporary files are deleted as soon as a batch is
/// committed (<see cref="RunCleanup"/>) and the <see cref="DiskGuard"/> stops the run before the disk is full.
/// </para>
/// </summary>
public sealed class ScreenshotRegenerator(MediaConfig config, string repositoryRoot, Action<string> log)
{
    public required string WorkDirectory { get; init; }
    public required string CacheDirectory { get; init; }
    /// <summary>Checked before the first generator run: why the runs cannot work, or null.</summary>
    public Func<RegenerationPlan, string?>? Preflight { get; init; }
    public required string StagingDirectory { get; init; }
    /// <summary>The clone of the images repository the images go to (default docs-site/screenshots).</summary>
    public required string TargetDirectory { get; init; }
    /// <summary>The site metadata file to merge the regenerated entries into.</summary>
    public required string MetadataFile { get; init; }
    /// <summary>The admin connection string of a PostgreSQL server for the setup step's PostgreSQL screenshots (<c>--postgres-admin</c>
    /// of the generator); null leaves them out (the generator then writes no image for them).</summary>
    public string? PostgresAdmin { get; init; }
    /// <summary>The render mode of this run (<see cref="RenderModes"/>): set on the generator's process, recorded in registry and journal.</summary>
    public string RenderMode { get; init; } = RenderModes.Software;
    /// <summary>Runs the generator (arguments) and returns its exit code; replaced in tests.</summary>
    public Func<IReadOnlyList<string>, int>? Generator { get; init; }

    /// <summary>The record of the run; null: the run is not resumable (the staging folder is deleted at the start, as before).</summary>
    public IRunJournal? Journal { get; init; }
    /// <summary>What to do with the journal of an earlier run (<c>--resume</c>, <c>--restart</c>, <c>--retry-failed</c>).</summary>
    public ResumeOptions Resume { get; init; } = new();
    /// <summary>The lock file that keeps two runs off one work folder; null: no lock.</summary>
    public string? LockFile { get; init; }
    /// <summary>Writes the registry; called after every committed generator run, so a stop loses no finished variant. Null: not saved.</summary>
    public Action<ScreenshotRegistry>? SaveRegistry { get; init; }
    public DiskGuard? DiskGuard { get; init; }
    /// <summary>Keep the raw captures of committed variants (they are the input of <c>--compose-only</c>); by default they are deleted.</summary>
    public bool KeepCaptures { get; init; }
    /// <summary>Do not build tools/showcase: the caller built it (once per chain instead of once per run).</summary>
    public bool SkipBuild { get; init; }
    public TimeProvider Clock { get; init; } = TimeProvider.System;
    /// <summary>
    /// Keep the results aside (<c>--output-dir</c> with <see cref="Tag"/>): each finished image is copied to
    /// <c>&lt;id with / as -&gt;.&lt;lang&gt;.&lt;theme&gt;.&lt;tag&gt;.&lt;extension&gt;</c> in this folder, and the published images, the registry and
    /// the site metadata are not touched. The journal is the caller's (a separate one per tag), so the real run is not disturbed.
    /// </summary>
    public string? OutputDirectory { get; init; }
    public string Tag { get; init; } = "";

    private bool Aside => OutputDirectory is not null;

    private string OutputPath(PlannedVariant variant, string imageFile) =>
        Path.Combine(OutputDirectory!, $"{variant.Id.Replace('/', '-')}.{variant.Language}.{variant.Theme}.{Tag}{Path.GetExtension(imageFile)}");

    /// <summary>
    /// The generator's exit code when it refused some captures (a marked region not on its picture, a table cut off at the side) and
    /// composed all the others: only the variants without an image fail, the others are taken as after a successful run.
    /// </summary>
    public const int RefusedCapturesExitCode = 4;

    private int? showcaseBuildExit;

    private sealed record RunContext(ScreenshotRegistry Registry, ShotSet Current, RunCleanup Cleanup, string Staging)
    {
        public string StagedImages => Path.Combine(Staging, "screenshots");
        public string StagedSite => Path.Combine(Staging, "site");
        public string Previous => Path.Combine(Staging, "previous");
        public string StagedMetadata => Path.Combine(StagedSite, "src", "data", "screenshots.json");
    }

    public IReadOnlyList<VariantOutcome> Run(RegenerationPlan plan, ScreenshotRegistry registry, ShotSet current)
    {
        using var runLock = LockFile is null ? null : RunLock.Acquire(LockFile);
        var staging = Path.GetFullPath(StagingDirectory);
        var context = new RunContext(registry, current, new RunCleanup(WorkDirectory, staging, TargetDirectory, KeepCaptures, log), staging);
        var outcomes = new List<VariantOutcome>();
        var (selected, continued) = ContinueEarlierRun(plan, context, outcomes);
        if (!continued && Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        context.Cleanup.OwnTemporaryFiles();
        Directory.CreateDirectory(Path.GetDirectoryName(context.StagedMetadata)!);
        if (File.Exists(MetadataFile)) File.Copy(MetadataFile, context.StagedMetadata, overwrite: true);

        var runPlan = selected.Count == plan.Variants.Count ? plan : RegenerationPlanner.Plan(registry, selected, config);
        if (Preflight?.Invoke(runPlan) is { } problem) throw new InvalidOperationException(problem);
        Journal?.BeginRun(selected.Count, RenderMode);
        foreach (var run in runPlan.Runs)
        {
            if (!HasRoom(context))
            {
                outcomes.AddRange(StopRun(selected, outcomes, context));
                return outcomes;
            }
            outcomes.AddRange(RunOne(run, runPlan, context));
        }

        var uncovered = Remaining(selected, outcomes)
            .Select(v => new VariantOutcome(v, VariantOutcome.Failed, "not covered by a generator run (unknown capture step)")).ToList();
        foreach (var outcome in uncovered) MarkFailed(registry, outcome);
        var now = Clock.GetUtcNow();
        Journal?.Record(uncovered.Select(o => ToRecord(o, current, now, now)).ToList());
        outcomes.AddRange(uncovered);
        Journal?.EndRun();
        context.Cleanup.RunFinished();
        return outcomes;
    }

    /// <summary>With a journal of an unfinished run (or <c>--retry-failed</c>): which planned variants are still to do; the others get their outcome from the journal.</summary>
    private (IReadOnlyList<PlannedVariant> ToRun, bool Continued) ContinueEarlierRun(RegenerationPlan plan, RunContext context, List<VariantOutcome> outcomes)
    {
        if (Journal is null) return (plan.Variants, false);
        if (Resume.Restart) Journal.Discard();
        if (Resume.Require && !Journal.IsUnfinished)
            throw new InvalidOperationException("--resume: there is no unfinished run in this work folder (start it without --resume)");
        if (Resume.RetryFailed && !Journal.Exists)
            throw new InvalidOperationException("--retry-failed: there is no run journal in this work folder, so nothing is known to have failed");
        if (!Journal.IsUnfinished && !Resume.RetryFailed)
        {
            Journal.Discard();
            return (plan.Variants, false);
        }
        // A run in another render mode is not the same run: nothing it did or failed to do carries over.
        if (Journal.Renderer != RenderMode)
        {
            if (Resume.Require || Resume.RetryFailed)
                throw new InvalidOperationException($"{(Resume.Require ? "--resume" : "--retry-failed")}: the run in this work folder was made with "
                                                    + $"--render-mode {Journal.Renderer}; use that mode, or start a new run without this option");
            log($"the unfinished run in this work folder used --render-mode {Journal.Renderer}: starting a new {RenderMode} run");
            Journal.Discard();
            return (plan.Variants, false);
        }
        var decision = ResumeSelection.Decide(plan.Variants, Journal, v => SourceHash(context.Current, v), v => IsPublished(context, v), Resume.RetryFailed);
        outcomes.AddRange(decision.Done.Select(v => new VariantOutcome(v, VariantOutcome.AlreadyDone, "done in the earlier run")));
        foreach (var (variant, entry) in decision.Failed)
        {
            var outcome = new VariantOutcome(variant, VariantOutcome.Failed, $"failed in the earlier run: {entry.Error} (--retry-failed repeats it)");
            MarkFailed(context.Registry, outcome);
            outcomes.Add(outcome);
        }
        log($"continuing the earlier run: {decision.Done.Count} done, {decision.Failed.Count} failed (not repeated), {decision.ToRun.Count} to do");
        return (decision.ToRun, true);
    }

    private static string SourceHash(ShotSet current, PlannedVariant variant) => current.Fingerprint(variant.Id, variant.Language, variant.Theme).ToString();

    /// <summary>The registry says the variant is current for these sources and its image is in the target checkout.</summary>
    private bool IsPublished(RunContext context, PlannedVariant variant)
    {
        if (Aside) return context.Registry.Find(variant.Id)?.Variants.GetValueOrDefault(variant.Key) is { } kept && File.Exists(OutputPath(variant, kept.File));
        return context.Registry.Find(variant.Id)?.Variants.GetValueOrDefault(variant.Key) is { Status: Statuses.Valid } entry
               && entry.Fingerprint == SourceHash(context.Current, variant)
               && File.Exists(Path.Combine(TargetDirectory, entry.File.Replace('/', Path.DirectorySeparatorChar)));
    }

    private bool HasRoom(RunContext context) => DiskGuard is null || DiskGuard.EnsureRoom(context.Cleanup.OwnTemporaryFiles);

    /// <summary>The disk is too full to go on: the variants not yet done are recorded as not attempted, the journal stays unfinished.</summary>
    private List<VariantOutcome> StopRun(IReadOnlyList<PlannedVariant> selected, List<VariantOutcome> outcomes, RunContext context)
    {
        var stopped = Remaining(selected, outcomes)
            .Select(v => new VariantOutcome(v, VariantOutcome.Stopped, "stopped: free disk space below the limit; free some space and run again with --resume")).ToList();
        Journal?.Record(stopped.Select(o => new VariantRecord(o.Variant, SourceHash(context.Current, o.Variant), JournalStatus.Skipped, null, o.Detail)).ToList());
        log($"stopping: {stopped.Count} variant(s) not attempted; the journal keeps the run resumable (--resume)");
        return stopped;
    }

    private static List<PlannedVariant> Remaining(IReadOnlyList<PlannedVariant> selected, List<VariantOutcome> outcomes)
    {
        var handled = outcomes.Select(o => (o.Variant.Id, o.Variant.Key)).ToHashSet();
        return selected.Where(v => !handled.Contains((v.Id, v.Key))).ToList();
    }

    private static bool Covers(GeneratorRun run, PlannedVariant v) =>
        run.Names.Contains(v.Id) && run.Languages.Contains(v.Language) && run.Themes.Contains(v.Theme) && v.Action == run.Action;

    /// <summary>One generator run and everything that follows it: its variants published, recorded and cleaned up.</summary>
    private List<VariantOutcome> RunOne(GeneratorRun run, RegenerationPlan plan, RunContext context)
    {
        var variants = plan.Variants.Where(v => Covers(run, v)).ToList();
        var runStarted = Clock.GetUtcNow();
        ExtractPrevious(variants, context.Registry, context.Previous);
        // A recapture starts without the captures of earlier runs (<work>/docs-captures/<name>.<lang>.<theme>.png): a capture that
        // is refused or times out then has no file, so the composition writes no image for it and only that variant fails, instead
        // of the old capture being composed as if it were new.
        if (run.Action == "recapture")
            foreach (var variant in variants)
                if (File.Exists(variant.CapturePath(WorkDirectory))) File.Delete(variant.CapturePath(WorkDirectory));
        context.Cleanup.ForgetComparison();
        var args = GeneratorArguments(run, context);
        log($"generator: {string.Join(' ', PostgresAdmin is null ? args : args.Select(a => a == PostgresAdmin ? "<postgres-admin>" : a))}");
        var started = Clock.GetUtcNow().UtcDateTime;
        var (exit, error) = Generate(args);
        string? notTaken = null;
        if (exit is not (0 or RefusedCapturesExitCode) && run.Action == "recapture"
            && CaptureSalvage.ManifestSavedSince(Path.Combine(WorkDirectory, "docs-captures"), started))
        {
            // The generator failed after it took some captures and saved their manifest: compose those; only the others fail.
            log($"the generator exited with {exit}; composing the captures it took");
            if (Generate(GeneratorArguments(run with { Action = "recompose" }, context)).Exit is 0 or RefusedCapturesExitCode)
            {
                notTaken = $"the generator exited with {exit} before it took this capture";
                exit = RefusedCapturesExitCode;
            }
        }
        context.Cleanup.PruneStepData();

        var compare = LoadCompare(Path.Combine(context.StagedImages, "compare.json"));
        var ofRun = variants.Select(variant => exit is not (0 or RefusedCapturesExitCode)
            ? new VariantOutcome(variant, VariantOutcome.Failed, error ?? $"generator exited with {exit}")
            : SwapSafely(variant, context, compare, notTaken)).ToList();
        Commit(ofRun, context, runStarted);
        return ofRun;
    }

    private List<string> GeneratorArguments(GeneratorRun run, RunContext context)
    {
        var args = new List<string>(run.Arguments())
        {
            "--work", WorkDirectory, "--cache", CacheDirectory, "--screenshots", context.StagedImages, "--site", context.StagedSite, "--compare-with", context.Previous,
            "--docs-format", config.Screenshots.Format,
        };
        if (PostgresAdmin is not null && run.Action != "recompose") args.AddRange(["--postgres-admin", PostgresAdmin]);
        return args;
    }

    /// <summary>Runs the generator; a generator that cannot even start fails its run, not the whole command.</summary>
    private (int Exit, string? Error) Generate(IReadOnlyList<string> args)
    {
        try
        {
            return ((Generator ?? RunShowcase)(args), null);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            log($"the generator could not run: {ex.Message}");
            return (-1, $"the generator could not run: {ex.Message}");
        }
    }

    /// <summary>A variant that cannot be published (a file in use, a full disk) fails alone.</summary>
    private VariantOutcome SwapSafely(PlannedVariant variant, RunContext context, IReadOnlyDictionary<string, CompareEntry> compare, string? notTaken)
    {
        try
        {
            return Swap(variant, context.Registry, context.Current, context.StagedImages, compare, notTaken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new VariantOutcome(variant, VariantOutcome.Failed, $"publishing the image failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Makes a generator run's outcomes durable, in this order: the site metadata, the registry (failed variants marked), the journal, and
    /// last the deletion of the temporary files. A stop at any point repeats at most this one run.
    /// </summary>
    private void Commit(List<VariantOutcome> ofRun, RunContext context, DateTimeOffset runStarted)
    {
        if (!Aside)
        {
            // The metadata of this run's variants right after it: a later run of other themes rewrites the staged metadata of the same
            // screenshots for its own themes only (a light-only run after the Dark Mode page's light and dark run).
            MergeMetadata(ofRun.Where(o => o.Result != VariantOutcome.Failed).Select(o => o.Variant).ToList(), context.StagedMetadata);
            foreach (var outcome in ofRun.Where(o => o.Result == VariantOutcome.Failed)) MarkFailed(context.Registry, outcome);
            SaveRegistry?.Invoke(context.Registry);
        }
        var runEnded = Clock.GetUtcNow();
        Journal?.Record(ofRun.Select(o => ToRecord(o, context.Current, runStarted, runEnded)).ToList());
        // A failed variant keeps its capture: a retry that only composes again needs it.
        foreach (var outcome in ofRun.Where(o => o.Result != VariantOutcome.Failed))
            if (context.Registry.Find(outcome.Variant.Id)?.Variants.GetValueOrDefault(outcome.Variant.Key) is { } entry)
                context.Cleanup.VariantCommitted(outcome.Variant, entry.File);
    }

    private static VariantRecord ToRecord(VariantOutcome outcome, ShotSet current, DateTimeOffset started, DateTimeOffset ended) =>
        outcome.Result == VariantOutcome.Failed
            ? new VariantRecord(outcome.Variant, SourceHash(current, outcome.Variant), JournalStatus.Failed, null, outcome.Detail, started, ended)
            : new VariantRecord(outcome.Variant, SourceHash(current, outcome.Variant), JournalStatus.Ok, outcome.Result, null, started, ended);

    private void MarkFailed(ScreenshotRegistry registry, VariantOutcome outcome)
    {
        if (Aside) return;
        if (registry.Find(outcome.Variant.Id)?.Variants.GetValueOrDefault(outcome.Variant.Key) is not { } entry) return;
        entry.Status = Statuses.Failed;
        entry.Reason = "last generation failed: " + outcome.Detail;
    }

    private VariantOutcome Swap(PlannedVariant variant, ScreenshotRegistry registry, ShotSet current, string stagedImages, IReadOnlyDictionary<string, CompareEntry> compare,
        string? notTaken)
    {
        var shot = registry.Find(variant.Id);
        if (shot?.Variants.GetValueOrDefault(variant.Key) is not { } entry) return new(variant, VariantOutcome.Failed, "not in the registry");
        var staged = Path.Combine(stagedImages, entry.File.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(staged)) return new(variant, VariantOutcome.Failed, notTaken ?? "the generator wrote no image (refused capture, see its log)");
        if (Aside)
        {
            AtomicFile.Copy(staged, OutputPath(variant, entry.File));
            return new(variant, VariantOutcome.Regenerated, $"copied to {OutputDirectory}");
        }
        var target = Path.Combine(TargetDirectory, entry.File.Replace('/', Path.DirectorySeparatorChar));
        var same = compare.TryGetValue(entry.File, out var c) && c.Previous && c.SameSize && (double)c.Different / Math.Max(1, c.Pixels) <= config.DifferentPixelRatio;
        string result;
        if (same && entry.Sha256 is not null && File.Exists(target) && Hashing.Sha256File(target) == entry.Sha256)
        {
            result = VariantOutcome.Preserved;
        }
        else if (same && entry.Sha256 is not null && !File.Exists(target))
        {
            // The target checkout lacks the file but the published image is unchanged: restore the published one, not the new encoding.
            AtomicFile.Copy(Path.Combine(Path.GetDirectoryName(stagedImages)!, "previous", entry.File.Replace('/', Path.DirectorySeparatorChar)), target);
            result = VariantOutcome.Preserved;
        }
        else
        {
            AtomicFile.Copy(staged, target);
            entry.Sha256 = Hashing.Sha256File(target);
            entry.Bytes = new FileInfo(target).Length;
            // Only a replaced image changes it: a preserved one is still the file of its earlier renderer.
            entry.Renderer = RenderModes.Recorded(RenderMode);
            result = VariantOutcome.Regenerated;
        }
        entry.Fingerprint = SourceHash(current, variant);
        entry.Generated = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        entry.Commit = Git.CurrentCommit(repositoryRoot)?[..12];
        entry.Status = Statuses.Valid;
        entry.Reason = null;
        var detail = c is null ? "no previous image" : $"{c.Different} of {c.Pixels} pixels differ{(c.SameSize ? "" : ", size changed")}";
        return new(variant, result, detail);
    }

    private void ExtractPrevious(IEnumerable<PlannedVariant> variants, ScreenshotRegistry registry, string previous)
    {
        foreach (var variant in variants)
        {
            if (registry.Find(variant.Id)?.Variants.GetValueOrDefault(variant.Key) is not { Sha256: not null } entry) continue;
            var path = Path.Combine(previous, entry.File.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var bytes = CommittedImage(entry.File) ?? (File.Exists(Path.Combine(TargetDirectory, entry.File)) ? File.ReadAllBytes(Path.Combine(TargetDirectory, entry.File)) : null);
            if (bytes is not null) File.WriteAllBytes(path, bytes);
        }
    }

    /// <summary>The image as it is committed in the clone: an earlier batch of this run may have replaced the file. Null without a clone.</summary>
    private byte[]? CommittedImage(string file)
    {
        if (!Git.IsCheckout(TargetDirectory)) return null;
        var info = new ProcessStartInfo("git", ["-C", TargetDirectory, "show", $"HEAD:{file}"]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using var process = Process.Start(info);
        if (process is null) return null;
        using var memory = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(memory);
        process.WaitForExit();
        return process.ExitCode == 0 ? memory.ToArray() : null;
    }

    private int RunShowcase(IReadOnlyList<string> args)
    {
        var dll = Path.Combine(repositoryRoot, "tools", "showcase", "bin", "Release", "net11.0", "contextindex-showcase.dll");
        // Once per process, and not at all with --no-build (the caller built it once for a whole chain). An incremental build, but a
        // generator left over from an older checkout captured the old product (and the old release notes).
        if (SkipBuild)
        {
            if (!File.Exists(dll)) throw new InvalidOperationException($"--no-build: {dll} does not exist; build tools/showcase (Release) first");
        }
        else if ((showcaseBuildExit ??= BuildShowcase()) != 0)
        {
            return showcaseBuildExit.Value;
        }
        var info = new ProcessStartInfo("dotnet") { UseShellExecute = false, WorkingDirectory = repositoryRoot };
        info.ArgumentList.Add(dll);
        foreach (var a in args) info.ArgumentList.Add(a);
        foreach (var (name, value) in RenderModes.GeneratorEnvironment(RenderMode, OperatingSystem.IsWindows(), OperatingSystem.IsLinux()))
            if (value is null) info.Environment.Remove(name);
            else info.Environment[name] = value;
        using var process = Process.Start(info)!;
        process.WaitForExit();
        return process.ExitCode;
    }

    private int BuildShowcase()
    {
        log("building tools/showcase (Release)");
        var build = Process.Start(new ProcessStartInfo("dotnet", ["build", Path.Combine(repositoryRoot, "tools", "showcase"), "-c", "Release", "-v", "q", "-nologo"]) { UseShellExecute = false });
        build!.WaitForExit();
        return build.ExitCode;
    }

    private void MergeMetadata(IReadOnlyList<PlannedVariant> variants, string staged)
    {
        if (variants.Count == 0 || !File.Exists(staged)) return;
        var fresh = JsonNode.Parse(File.ReadAllText(staged))!.AsObject();
        var current = File.Exists(MetadataFile) ? JsonNode.Parse(File.ReadAllText(MetadataFile))!.AsObject() : new JsonObject();
        foreach (var v in variants)
        {
            if (fresh[v.Id]?[v.Language]?[v.Theme] is not JsonObject entry) continue;
            var byLanguage = current[v.Id] as JsonObject ?? new JsonObject();
            current[v.Id] = byLanguage;
            var byTheme = byLanguage[v.Language] as JsonObject ?? new JsonObject();
            byLanguage[v.Language] = byTheme;
            byTheme[v.Theme] = entry.DeepClone();
        }
        var sorted = new JsonObject(current.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone())));
        AtomicFile.WriteAllText(MetadataFile, sorted.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    public sealed record CompareEntry(bool Previous, bool SameSize, long Different, long Pixels);

    public static IReadOnlyDictionary<string, CompareEntry> LoadCompare(string path)
    {
        if (!File.Exists(path)) return new Dictionary<string, CompareEntry>();
        return JsonSerializer.Deserialize<Dictionary<string, CompareEntry>>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web))
               ?? new Dictionary<string, CompareEntry>();
    }
}
