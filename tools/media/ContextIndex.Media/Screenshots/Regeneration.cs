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
    public static RegenerationPlan Plan(ScreenshotRegistry registry, IEnumerable<PlannedVariant> variants, MediaConfig config)
    {
        var plan = new RegenerationPlan();
        plan.Variants.AddRange(variants.DistinctBy(v => (v.Id, v.Key)).OrderBy(v => v.Id, StringComparer.Ordinal).ThenBy(v => v.Key, StringComparer.Ordinal));
        foreach (var group in plan.Variants.GroupBy(v => (registry.Find(v.Id)?.Step ?? "unknown", v.Action)).OrderBy(g => g.Key.Item1, StringComparer.Ordinal))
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
                plan.Notes.Add($"step {step} needs the working installation of the models step in the work folder (--work with data/; run the models step once with the same --work)");
            if (config.Capture.StepsLoadingModels.Contains(step) && action == "recapture")
                plan.Notes.Add($"step {step} loads local chat models: the generator waits for the GpuLease (one process at a time)");
        }
        return plan;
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
}

/// <summary>
/// Runs the plan: every generator run writes into a staging folder (never into the published images); the previous image of every
/// planned variant is taken from the screenshot branch for the comparison. A run that fails leaves every image and checksum as it was
/// and marks its variants failed. After a successful run, each variant whose new image shows no meaningful visual change keeps its old
/// file (and checksum); the others are copied into the target checkout (write to a temporary file, then rename). The registry gets the
/// new fingerprints, checksums, dates and commit; the site metadata gets the sizes and marks of the regenerated variants.
/// </summary>
public sealed class ScreenshotRegenerator(MediaConfig config, string repositoryRoot, Action<string> log)
{
    public required string WorkDirectory { get; init; }
    public required string CacheDirectory { get; init; }
    public required string StagingDirectory { get; init; }
    /// <summary>The checkout of the screenshot branch the images go to (default docs-site/screenshots).</summary>
    public required string TargetDirectory { get; init; }
    /// <summary>The site metadata file to merge the regenerated entries into.</summary>
    public required string MetadataFile { get; init; }
    /// <summary>The admin connection string of a PostgreSQL server for the setup step's PostgreSQL screenshots (<c>--postgres-admin</c>
    /// of the generator); null leaves them out (the generator then writes no image for them).</summary>
    public string? PostgresAdmin { get; init; }
    /// <summary>Runs the generator (arguments) and returns its exit code; replaced in tests.</summary>
    public Func<IReadOnlyList<string>, int>? Generator { get; init; }

    /// <summary>
    /// The generator's exit code when it refused some captures (a marked region not on its picture, a table cut off at the side) and
    /// composed all the others: only the variants without an image fail, the others are taken as after a successful run.
    /// </summary>
    public const int RefusedCapturesExitCode = 4;

    public IReadOnlyList<VariantOutcome> Run(RegenerationPlan plan, ScreenshotRegistry registry, ShotSet current)
    {
        var outcomes = new List<VariantOutcome>();
        var staging = Path.GetFullPath(StagingDirectory);
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        var previous = Path.Combine(staging, "previous");
        var stagedImages = Path.Combine(staging, "screenshots");
        var stagedSite = Path.Combine(staging, "site");
        Directory.CreateDirectory(Path.Combine(stagedSite, "src", "data"));
        if (File.Exists(MetadataFile)) File.Copy(MetadataFile, Path.Combine(stagedSite, "src", "data", "screenshots.json"));
        ExtractPrevious(plan.Variants, registry, previous);

        foreach (var run in plan.Runs)
        {
            var args = new List<string>(run.Arguments())
            {
                "--work", WorkDirectory, "--cache", CacheDirectory, "--screenshots", stagedImages, "--site", stagedSite, "--compare-with", previous,
                "--docs-format", config.Screenshots.Format,
            };
            if (PostgresAdmin is not null && run.Action != "recompose") args.AddRange(["--postgres-admin", PostgresAdmin]);
            // A recapture starts without the captures of earlier runs (<work>/docs-captures/<name>.<lang>.<theme>.png): a capture that
            // is refused or times out then has no file, so the composition writes no image for it and only that variant fails, instead
            // of the old capture being composed as if it were new.
            if (run.Action == "recapture")
                foreach (var variant in plan.Variants.Where(v => run.Names.Contains(v.Id) && run.Languages.Contains(v.Language) && run.Themes.Contains(v.Theme) && v.Action == run.Action))
                {
                    var capture = Path.Combine(WorkDirectory, "docs-captures", $"{variant.Id}.{variant.Language}.{variant.Theme}.png".Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(capture)) File.Delete(capture);
                }
            log($"generator: {string.Join(' ', PostgresAdmin is null ? args : args.Select(a => a == PostgresAdmin ? "<postgres-admin>" : a))}");
            var exit = (Generator ?? RunShowcase)(args);
            var compare = LoadCompare(Path.Combine(stagedImages, "compare.json"));
            var ofRun = new List<VariantOutcome>();
            foreach (var variant in plan.Variants.Where(v => run.Names.Contains(v.Id) && run.Languages.Contains(v.Language) && run.Themes.Contains(v.Theme) && v.Action == run.Action))
                ofRun.Add(exit != 0 && exit != RefusedCapturesExitCode
                    ? new VariantOutcome(variant, VariantOutcome.Failed, $"generator exited with {exit}")
                    : Swap(variant, registry, current, stagedImages, compare));
            outcomes.AddRange(ofRun);
            // The metadata of this run's variants right after it: a later run of other themes rewrites the staged metadata of the same
            // screenshots for its own themes only (a light-only run after the Dark Mode page's light and dark run).
            MergeMetadata(ofRun.Where(o => o.Result != VariantOutcome.Failed).Select(o => o.Variant).ToList(), Path.Combine(stagedSite, "src", "data", "screenshots.json"));
        }
        foreach (var variant in plan.Variants.Where(v => outcomes.All(o => o.Variant != v)))
            outcomes.Add(new VariantOutcome(variant, VariantOutcome.Failed, "not covered by a generator run (unknown capture step)"));

        foreach (var outcome in outcomes.Where(o => o.Result == VariantOutcome.Failed))
            if (registry.Find(outcome.Variant.Id)?.Variants.GetValueOrDefault(outcome.Variant.Key) is { } entry)
            {
                entry.Status = Statuses.Failed;
                entry.Reason = "last generation failed: " + outcome.Detail;
            }
        return outcomes;
    }

    private VariantOutcome Swap(PlannedVariant variant, ScreenshotRegistry registry, ShotSet current, string stagedImages, IReadOnlyDictionary<string, CompareEntry> compare)
    {
        var shot = registry.Find(variant.Id);
        if (shot?.Variants.GetValueOrDefault(variant.Key) is not { } entry) return new(variant, VariantOutcome.Failed, "not in the registry");
        var staged = Path.Combine(stagedImages, entry.File.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(staged)) return new(variant, VariantOutcome.Failed, "the generator wrote no image (refused capture, see its log)");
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
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(Path.GetDirectoryName(stagedImages)!, "previous", entry.File.Replace('/', Path.DirectorySeparatorChar)), target, overwrite: true);
            result = VariantOutcome.Preserved;
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temp = target + ".tmp";
            File.Copy(staged, temp, overwrite: true);
            File.Move(temp, target, overwrite: true);
            entry.Sha256 = Hashing.Sha256File(target);
            entry.Bytes = new FileInfo(target).Length;
            result = VariantOutcome.Regenerated;
        }
        entry.Fingerprint = current.Fingerprint(variant.Id, variant.Language, variant.Theme).ToString();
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
            var bytes = GitBlob(config.Screenshots.Branch, entry.File) ?? (File.Exists(Path.Combine(TargetDirectory, entry.File)) ? File.ReadAllBytes(Path.Combine(TargetDirectory, entry.File)) : null);
            if (bytes is not null) File.WriteAllBytes(path, bytes);
        }
    }

    private byte[]? GitBlob(string branch, string file)
    {
        var info = new ProcessStartInfo("git", ["-C", repositoryRoot, "show", $"{branch}:{file}"]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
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
        // Always (incremental): a generator left over from an older checkout captured the old product (and the old release notes).
        log("building tools/showcase (Release)");
        var build = Process.Start(new ProcessStartInfo("dotnet", ["build", Path.Combine(repositoryRoot, "tools", "showcase"), "-c", "Release", "-v", "q", "-nologo"]) { UseShellExecute = false });
        build!.WaitForExit();
        if (build.ExitCode != 0) return build.ExitCode;
        var info = new ProcessStartInfo("dotnet") { UseShellExecute = false, WorkingDirectory = repositoryRoot };
        info.ArgumentList.Add(dll);
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        process.WaitForExit();
        return process.ExitCode;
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
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(MetadataFile))!);
        File.WriteAllText(MetadataFile, sorted.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    public sealed record CompareEntry(bool Previous, bool SameSize, long Different, long Pixels);

    public static IReadOnlyDictionary<string, CompareEntry> LoadCompare(string path)
    {
        if (!File.Exists(path)) return new Dictionary<string, CompareEntry>();
        return JsonSerializer.Deserialize<Dictionary<string, CompareEntry>>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web))
               ?? new Dictionary<string, CompareEntry>();
    }
}
