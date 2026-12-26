// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Media;
using ContextIndex.Media.Assets;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;
using ContextIndex.Media.Videos;
using static ContextIndex.UnitTests.Media.MediaFixture;

namespace ContextIndex.UnitTests.Media;

/// <summary>Registry, index, validation, status and the regeneration with staging (tools/media).</summary>
public sealed class MediaRegistryTests : IDisposable
{
    private readonly MemoryFiles repo = Repository();
    private readonly string temp = Directory.CreateTempSubdirectory("media-tests-").FullName;

    public void Dispose() => Directory.Delete(temp, recursive: true);

    [Fact]
    public void Ids_are_stable_and_a_second_scan_changes_nothing()
    {
        var registry = Registry(repo);
        var first = registry.ToJson();
        new RegistryBuilder(Config(), ".").Scan(registry, Model(repo, registry), []);
        registry.ScannedAt = ScreenshotRegistry.Parse(first).ScannedAt;
        Assert.Equal(first, registry.ToJson());
        // Round trip through the file format.
        Assert.Equal(first, ScreenshotRegistry.Parse(first).ToJson());
    }

    [Fact]
    public void Missing_outdated_and_valid_variants_are_told_apart()
    {
        var registry = Registry(repo);
        Assert.All(registry.Shots.SelectMany(s => s.Variants.Values), v => Assert.Equal(Statuses.Missing, v.Status));
        Generate(registry, repo);
        var after = Edit(repo, Resx + ".de.resx", "Statistik", "Statistiken");
        RegistryBuilder.UpdateStatus(registry, new ShotSet(Model(after, registry), registry));
        var outdated = registry.Shots.SelectMany(s => s.Variants.Where(v => v.Value.Status == Statuses.Outdated).Select(v => $"{s.Id} {v.Key}")).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["overview/page de.dark", "overview/page de.light", "overview/stats de.dark", "overview/stats de.light"], outdated);
        Assert.Equal("changed: text", registry.Find("overview/stats")!.Variants["de.dark"].Reason);
        Assert.Equal(20, registry.Shots.Sum(s => s.Variants.Values.Count(v => v.Status == Statuses.Valid)));
        // Cache invalidation is exact: back to the old text, valid again.
        RegistryBuilder.UpdateStatus(registry, new ShotSet(Model(repo, registry), registry));
        Assert.All(registry.Shots.SelectMany(s => s.Variants.Values), v => Assert.Equal(Statuses.Valid, v.Status));
    }

    [Fact]
    public void Confirm_binds_existing_images_only_when_every_changed_part_is_allowed()
    {
        var registry = Registry(repo);
        Generate(registry, repo);
        var after = Edit(repo, Resx + ".de.resx", "Statistik", "Statistiken");
        var set = new ShotSet(Model(after, registry), registry);
        RegistryBuilder.UpdateStatus(registry, set);
        var images = registry.Shots.SelectMany(s => s.Variants.Values).Select(v => v.Sha256).ToList();

        // Only the text changed: the default parts (capture, compose) do not cover it, so nothing is bound.
        Assert.Equal((0, 4), RegistryBuilder.Confirm(registry, set, ["capture", "compose"]));
        Assert.Equal(4, registry.Shots.Sum(s => s.Variants.Values.Count(v => v.Status == Statuses.Outdated)));

        // A selection: only the light variants, with the text allowed.
        Assert.Equal((2, 0), RegistryBuilder.Confirm(registry, set, ["text"], (_, key) => key.EndsWith(".light", StringComparison.Ordinal)));
        Assert.Equal("valid", registry.Find("overview/stats")!.Variants["de.light"].Status);
        Assert.Equal("outdated", registry.Find("overview/stats")!.Variants["de.dark"].Status);

        // The images are bound as they are: no file, no hash changes; a variant without an image is never confirmed.
        Assert.Equal(images, registry.Shots.SelectMany(s => s.Variants.Values).Select(v => v.Sha256).ToList());
        RegistryBuilder.UpdateStatus(registry, set);
        Assert.Equal(2, registry.Shots.Sum(s => s.Variants.Values.Count(v => v.Status == Statuses.Outdated)));
    }

    [Fact]
    public void Obsolete_screenshots_are_removed_and_new_ones_registered()
    {
        var registry = Registry(repo);
        var after = Edit(repo, Capture, "await shots.DetailAsync(page, variant, \"overview/activity\", \"[data-testid=activity]\");",
            "await shots.DetailAsync(page, variant, \"overview/recent\", \"[data-testid=activity]\");");
        var removed = new List<string>();
        new RegistryBuilder(Config(), ".").Scan(registry, Model(after, registry), removed);
        Assert.Equal(["overview/activity"], removed);
        Assert.Null(registry.Find("overview/activity"));
        Assert.All(registry.Find("overview/recent")!.Variants.Values, v => Assert.Equal(Statuses.Missing, v.Status));
    }

    [Fact]
    public void Validation_finds_inconsistencies_duplicates_and_a_stale_index()
    {
        var registry = Registry(repo);
        Generate(registry, repo);
        var model = Model(repo, registry);
        var builder = new RegistryBuilder(Config(), ".");
        var index = ScreenshotIndexWriter.Write(registry);
        Assert.DoesNotContain(RegistryValidator.Validate(registry, model, builder, index, null, null), f => f.Severity == "error");

        registry.Find("overview/stats")!.Variants["en.dark"].File = "img/docs/elsewhere.webp";
        registry.Find("overview/page")!.Variants["de.light"].Sha256 = registry.Find("settings/page")!.Variants["de.light"].Sha256;
        registry.Shots.Add(new ShotEntry { Id = "Overview/Bad Name" });
        var findings = RegistryValidator.Validate(registry, model, builder, index, ["img/docs/overview/stats.en.light.webp", "img/docs/old/gone.en.dark.webp"], new HashSet<string> { "missing/shot" });
        Assert.Contains(findings, f => f.Severity == "error" && f.Message.Contains("does not follow the storage pattern", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Severity == "error" && f.Message.Contains("not <area>/<name>", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Severity == "warning" && f.Message.StartsWith("identical images in different screenshots", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Severity == "warning" && f.Message.Contains("img/docs/old/gone.en.dark.webp", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Severity == "error" && f.Message.Contains("is not on the branch", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Severity == "error" && f.Message.Contains("unknown screenshot missing/shot", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Severity == "error" && f.Message.Contains("SCREENSHOT_INDEX.md is not up to date", StringComparison.Ordinal));
    }

    [Fact]
    public void The_markdown_index_lists_screenshots_by_area_and_by_component()
    {
        var registry = Registry(repo);
        Generate(registry, repo);
        var index = ScreenshotIndexWriter.Write(registry);
        Assert.Contains("4 screenshots, 24 variants (3 languages: en, de, ar (RTL)", index, StringComparison.Ordinal);
        Assert.Contains("### overview", index, StringComparison.Ordinal);
        Assert.Contains("| `overview/stats` | detail | `/` | StatsCard |", index, StringComparison.Ordinal);
        Assert.Contains("| StatsCard | `overview/stats` |", index, StringComparison.Ordinal);
        Assert.Contains("| valid | 24 |", index, StringComparison.Ordinal);
        Assert.Equal(index, ScreenshotIndexWriter.Write(registry));
    }

    [Fact]
    public void The_plan_covers_exactly_the_requested_variants()
    {
        var registry = Registry(repo);
        var variants = new[]
        {
            new PlannedVariant("overview/stats", "ar", "dark", "recapture", "r"), new PlannedVariant("overview/stats", "ar", "light", "recapture", "r"),
            new PlannedVariant("overview/page", "ar", "dark", "recapture", "r"), new PlannedVariant("overview/page", "ar", "light", "recapture", "r"),
            new PlannedVariant("settings/page", "en", "dark", "recapture", "r"), new PlannedVariant("settings/page", "de", "light", "recapture", "r"),
            new PlannedVariant("overview/activity", "de", "dark", "recompose", "r"),
        };
        var plan = RegenerationPlanner.Plan(registry, variants, Config());
        var covered = plan.Runs.SelectMany(r => from n in r.Names from l in r.Languages from t in r.Themes select (n, l, t, r.Action)).ToList();
        Assert.Equal(variants.Select(v => (v.Id, v.Language, v.Theme, v.Action)).Order(), covered.Order());
        Assert.Equal(covered.Count, covered.Distinct().Count());
        var ar = Assert.Single(plan.Runs, r => r.Languages.SequenceEqual(["ar"]) && r.Action == "recapture");
        Assert.Equal(["overview/page", "overview/stats"], ar.Names);
        Assert.Equal(["--scenario", "docs", "--docs-steps", "workspace", "--langs", "ar", "--themes", "dark,light", "--only", "overview/page,overview/stats", "--reuse-data"], ar.Arguments());
        Assert.Contains(plan.Runs, r => r.Action == "recompose" && r.Arguments().Contains("--compose-only"));
    }

    [Fact]
    public void Regeneration_keeps_unchanged_images_replaces_changed_ones_and_never_touches_the_rest()
    {
        var (registry, regenerator, target) = Setup(exit: 0, changed: ["overview/stats.en.dark"]);
        var before = Snapshot(target);
        var set = new ShotSet(Model(repo, registry), registry);
        var plan = RegenerationPlanner.Plan(registry, [new("overview/stats", "en", "dark", "recapture", "r"), new("overview/stats", "en", "light", "recapture", "r")], Config());
        var oldLight = registry.Find("overview/stats")!.Variants["en.light"].Sha256;
        var outcomes = regenerator.Run(plan, registry, set);
        Assert.Equal(VariantOutcome.Regenerated, outcomes.Single(o => o.Variant.Key == "en.dark").Result);
        Assert.Equal(VariantOutcome.Preserved, outcomes.Single(o => o.Variant.Key == "en.light").Result);
        var after = Snapshot(target);
        // Only the changed image was replaced; every other file is byte for byte the same.
        Assert.Equal(["img/docs/overview/stats.en.dark.webp"], after.Where(p => before[p.Key] != p.Value).Select(p => p.Key));
        Assert.Equal(oldLight, registry.Find("overview/stats")!.Variants["en.light"].Sha256);
        Assert.Equal(Hashing.Sha256File(Path.Combine(target, "img/docs/overview/stats.en.dark.webp")), registry.Find("overview/stats")!.Variants["en.dark"].Sha256);
        Assert.All(outcomes, o => Assert.Equal(Statuses.Valid, registry.Find(o.Variant.Id)!.Variants[o.Variant.Key].Status));
    }

    [Fact]
    public void A_failed_generation_never_destroys_valid_images()
    {
        var (registry, regenerator, target) = Setup(exit: 3, changed: ["overview/stats.en.dark"]);
        var before = Snapshot(target);
        var shas = registry.Shots.SelectMany(s => s.Variants.Select(v => (s.Id, v.Key, v.Value.Sha256))).ToList();
        var plan = RegenerationPlanner.Plan(registry, [new("overview/stats", "en", "dark", "recapture", "r")], Config());
        var outcomes = regenerator.Run(plan, registry, new ShotSet(Model(repo, registry), registry));
        Assert.Equal(VariantOutcome.Failed, Assert.Single(outcomes).Result);
        Assert.Equal(before, Snapshot(target));
        Assert.Equal(shas, registry.Shots.SelectMany(s => s.Variants.Select(v => (s.Id, v.Key, v.Value.Sha256))).ToList());
        Assert.Equal(Statuses.Failed, registry.Find("overview/stats")!.Variants["en.dark"].Status);
        Assert.StartsWith("last generation failed", registry.Find("overview/stats")!.Variants["en.dark"].Reason);
    }

    [Fact]
    public void A_refused_capture_fails_alone()
    {
        // The generator refused one capture (a table cut off at the side) and composed the others (exit 4): only the variant without
        // an image fails; the other one is taken as after a successful run.
        var (registry, regenerator, target) = Setup(exit: ScreenshotRegenerator.RefusedCapturesExitCode, changed: ["overview/stats.en.dark"], refused: ["overview/stats.en.light"]);
        var oldLight = registry.Find("overview/stats")!.Variants["en.light"].Sha256;
        // The capture of an earlier run is removed before the recapture: it is never composed in place of the refused one.
        var oldCapture = Path.Combine(temp, "work", "docs-captures", "overview", "stats.en.light.png");
        Directory.CreateDirectory(Path.GetDirectoryName(oldCapture)!);
        File.WriteAllText(oldCapture, "capture of an earlier run");
        var plan = RegenerationPlanner.Plan(registry, [new("overview/stats", "en", "dark", "recapture", "r"), new("overview/stats", "en", "light", "recapture", "r")], Config());
        var outcomes = regenerator.Run(plan, registry, new ShotSet(Model(repo, registry), registry));
        Assert.False(File.Exists(oldCapture));
        Assert.Equal(VariantOutcome.Regenerated, outcomes.Single(o => o.Variant.Key == "en.dark").Result);
        var light = outcomes.Single(o => o.Variant.Key == "en.light");
        Assert.Equal(VariantOutcome.Failed, light.Result);
        Assert.Contains("refused capture", light.Detail);
        Assert.Equal(Statuses.Valid, registry.Find("overview/stats")!.Variants["en.dark"].Status);
        Assert.Equal(Statuses.Failed, registry.Find("overview/stats")!.Variants["en.light"].Status);
        Assert.Equal(oldLight, registry.Find("overview/stats")!.Variants["en.light"].Sha256);
        Assert.Equal(oldLight, Hashing.Sha256File(Path.Combine(target, "img/docs/overview/stats.en.light.webp")));
    }

    [Fact]
    public void The_dry_run_plan_is_what_a_real_run_regenerates()
    {
        var (registry, regenerator, _) = Setup(exit: 0, changed: ["overview/stats.ar.dark", "overview/page.ar.light"]);
        var after = Edit(repo, Resx + ".ar.resx", "إحصاءات", "الإحصاءات");
        var report = Impact(registry, repo, after, Resx + ".ar.resx");
        var plan = RegenerationPlanner.Plan(registry, report.Variants.Select(v => new PlannedVariant(v.Id, v.Language, v.Theme, v.Action, v.Reason)), Config());
        var dry = plan.Variants.Select(v => $"{v.Id} {v.Key}").Order(StringComparer.Ordinal).ToList();
        var outcomes = regenerator.Run(plan, registry, new ShotSet(Model(after, registry), registry));
        Assert.Equal(dry, outcomes.Select(o => $"{o.Variant.Id} {o.Variant.Key}").Order(StringComparer.Ordinal));
        Assert.Equal(2, outcomes.Count(o => o.Result == VariantOutcome.Regenerated));
        Assert.Equal(2, outcomes.Count(o => o.Result == VariantOutcome.Preserved));
        // Every variant of the run is valid against the new state; nothing else was regenerated.
        RegistryBuilder.UpdateStatus(registry, new ShotSet(Model(after, registry), registry));
        Assert.All(registry.Shots.SelectMany(s => s.Variants.Values), v => Assert.Equal(Statuses.Valid, v.Status));
    }

    /// <summary>The images live in a clone of their own: an uncommitted file of an earlier batch is not what the new image is compared with.</summary>
    [Fact]
    public void The_new_image_is_compared_with_the_one_committed_in_the_clone_of_the_images_repository()
    {
        var (registry, _, target) = Setup(exit: 0, changed: []);
        var file = registry.Find("overview/stats")!.Variants["en.light"].File;
        var committed = File.ReadAllText(Path.Combine(target, file));
        Git.Run(target, "init", "--quiet");
        Git.Run(target, "add", "--all");
        Git.Run(target, "-c", "user.name=Media test", "-c", "user.email=media@example.invalid", "-c", "commit.gpgsign=false", "-c", "core.hooksPath=.none", "commit", "--quiet", "-m", "images");
        File.WriteAllText(Path.Combine(target, file), "an uncommitted image");
        string? previous = null;
        var regenerator = new ScreenshotRegenerator(Config(), temp, _ => { })
        {
            WorkDirectory = Path.Combine(temp, "work"), CacheDirectory = Path.Combine(temp, "cache"), StagingDirectory = Path.Combine(temp, "staging"),
            TargetDirectory = target, MetadataFile = Path.Combine(temp, "screenshots.json"),
            Generator = args =>
            {
                previous = File.ReadAllText(Path.Combine(args[args.ToList().IndexOf("--compare-with") + 1], file));
                return 1;
            },
        };
        var plan = RegenerationPlanner.Plan(registry, [new PlannedVariant("overview/stats", "en", "light", "recapture", "test")], Config());
        regenerator.Run(plan, registry, new ShotSet(Model(repo, registry), registry));
        // Git's objects are read-only: the temporary folder could not be deleted on Windows.
        foreach (var path in Directory.EnumerateFiles(Path.Combine(target, ".git"), "*", SearchOption.AllDirectories)) File.SetAttributes(path, FileAttributes.Normal);
        Assert.Equal(committed, previous);
    }

    [Fact]
    public void The_models_step_runs_first_and_a_run_without_it_names_what_is_missing()
    {
        var registry = new ScreenshotRegistry
        {
            Shots = [new() { Id = "a/admin", Step = "admin" }, new() { Id = "b/models", Step = "models" }, new() { Id = "c/setup", Step = "setup" }],
        };
        var config = new MediaConfig();
        var all = RegenerationPlanner.Plan(registry, registry.Shots.Select(s => new PlannedVariant(s.Id, "en", "dark", "recapture", "r")), config);
        Assert.Equal(["models", "admin", "setup"], all.Runs.Select(r => r.Step));
        var work = Directory.CreateTempSubdirectory("ci-media-preflight-").FullName;
        try
        {
            var cache = Path.Combine(work, "cache");
            // The models step is in the run: nothing needs to be there yet.
            Assert.Null(RegenerationPlanner.MissingModelsData(all, config, work, cache));
            var admin = RegenerationPlanner.Plan(registry, [new("a/admin", "en", "dark", "recapture", "r")], config);
            var problem = RegenerationPlanner.MissingModelsData(admin, config, work, cache);
            Assert.NotNull(problem);
            Assert.Contains(Path.Combine(work, "data"), problem);
            Assert.Contains("multilingual-e5-small", problem);
            Assert.Contains("chat-models", problem);
            Directory.CreateDirectory(Path.Combine(work, "data"));
            Directory.CreateDirectory(Path.Combine(cache, "chat-models", "some-model"));
            var embedding = Directory.CreateDirectory(Path.Combine(cache, "models", "multilingual-e5-small")).FullName;
            File.WriteAllText(Path.Combine(embedding, "model.onnx"), "");
            File.WriteAllText(Path.Combine(embedding, "tokenizer.json"), "");
            Assert.Null(RegenerationPlanner.MissingModelsData(admin, config, work, cache));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact]
    public void The_registry_and_its_index_name_the_images_repository_and_its_branch()
    {
        var registry = Registry(repo);
        Assert.Equal(("context-index/contextindex-docs-screenshots", "work"), (registry.Storage.Repository, registry.Storage.Branch));
        Assert.Contains("Images: repository `context-index/contextindex-docs-screenshots`, branch `work`, `img/docs/{name}.{lang}.{theme}.webp`;", ScreenshotIndexWriter.Write(registry), StringComparison.Ordinal);
    }

    [Fact]
    public void Png_images_compare_with_a_tolerance()
    {
        var pixels = new byte[4 * 4 * 4];
        Array.Fill(pixels, (byte)200);
        var a = new PngImage(4, 4, pixels);
        var decoded = PngImage.Decode(a.Encode());
        Assert.Equal(pixels, decoded.Rgba);
        var noise = (byte[])pixels.Clone();
        noise[0] = 205;
        Assert.True(ImageDifference.Compare(a, new PngImage(4, 4, noise), 10).Same(0));
        var changed = (byte[])pixels.Clone();
        changed[4] = 0;
        var difference = ImageDifference.Compare(a, new PngImage(4, 4, changed), 10);
        Assert.Equal(1, difference.DifferentPixels);
        Assert.False(difference.Same(0.01));
        Assert.False(ImageDifference.Compare(a, new PngImage(2, 8, new byte[64]), 10).SameSize);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>
    /// A registry generated from the fixture, a target checkout with an image per variant, the screenshot branch replaced by that
    /// checkout, and a fake generator that writes every planned image into the staging folder (the <paramref name="changed"/> ones with
    /// new content) and a compare.json like the real composer, then exits with <paramref name="exit"/>. The <paramref name="refused"/>
    /// captures get no image.
    /// </summary>
    private (ScreenshotRegistry, ScreenshotRegenerator, string) Setup(int exit, string[] changed, string[]? refused = null)
    {
        var registry = Registry(repo);
        Generate(registry, repo);
        var target = Path.Combine(temp, "target");
        foreach (var shot in registry.Shots)
            foreach (var (key, variant) in shot.Variants)
            {
                var path = Path.Combine(target, variant.File);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, $"image {shot.Id} {key} v1");
                variant.Sha256 = Hashing.Sha256File(path);
            }
        var config = Config();
        var regenerator = new ScreenshotRegenerator(config, temp, _ => { })
        {
            WorkDirectory = Path.Combine(temp, "work"),
            CacheDirectory = Path.Combine(temp, "cache"),
            StagingDirectory = Path.Combine(temp, "staging"),
            TargetDirectory = target,
            MetadataFile = Path.Combine(temp, "screenshots.json"),
            Generator = args =>
            {
                var names = args[args.ToList().IndexOf("--only") + 1].Split(',');
                var languages = args[args.ToList().IndexOf("--langs") + 1].Split(',');
                var themes = args[args.ToList().IndexOf("--themes") + 1].Split(',');
                var staged = args[args.ToList().IndexOf("--screenshots") + 1];
                var compare = new Dictionary<string, ScreenshotRegenerator.CompareEntry>();
                foreach (var name in names)
                    foreach (var language in languages)
                        foreach (var theme in themes)
                        {
                            if (refused?.Contains($"{name}.{language}.{theme}") == true) continue;
                            var file = $"img/docs/{name}.{language}.{theme}.webp";
                            var isChanged = changed.Contains($"{name}.{language}.{theme}");
                            var path = Path.Combine(staged, file);
                            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                            File.WriteAllText(path, $"image {name} {language}.{theme} {(isChanged ? "v2" : "v1 re-encoded")}");
                            compare[file] = new(true, true, isChanged ? 5000 : 0, 100_000);
                        }
                if (exit is 0 or ScreenshotRegenerator.RefusedCapturesExitCode)
                    File.WriteAllText(Path.Combine(staged, "compare.json"), System.Text.Json.JsonSerializer.Serialize(compare, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
                return exit;
            },
        };
        return (registry, regenerator, target);
    }

    private static Dictionary<string, string> Snapshot(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(root, f).Replace('\\', '/'), Hashing.Sha256File);
}

/// <summary>The video registry: dependency tracking from compositions to screenshots, sources and strings.</summary>
public sealed class VideoDependencyTests
{
    private readonly MemoryFiles repo = Repository();

    private static VideoRegistry Videos() => new()
    {
        Projects = [new VideoProject { Id = "remotion", Renderer = "remotion", Path = "tools/media/remotion/", Entry = "src/index.ts", SharedFiles = ["package.json"], RegistrationFiles = ["src/Root.tsx"] }],
        Compositions =
        [
            new VideoComposition
            {
                Id = "a", Project = "remotion", CompositionId = "A", Source = "tools/media/remotion/src/compositions/a/index.tsx", PublicDir = "public/a",
                Languages = ["en", "ar"], Width = 1920, Height = 1080, Fps = 30, Keys = ["StatsTitle"],
                Scenes = [new VideoScene { Id = "s1", Screenshots = [new SceneScreenshot { Id = "overview/stats", Variant = "{lang}.dark" }] }],
            },
            new VideoComposition
            {
                Id = "b", Project = "remotion", CompositionId = "B", Source = "tools/media/remotion/src/compositions/b/index.tsx", PublicDir = "public/b",
                Languages = ["en"], Width = 1920, Height = 1080, Fps = 30,
                Scenes = [new VideoScene { Id = "s1", Components = [new SceneComponent { Name = "ActivityList", Recreated = true, Files = [Components + "Shared/ActivityList.razor"] }] }],
            },
        ],
    };

    [Fact]
    public void A_composition_source_is_its_import_closure()
    {
        var videos = Videos();
        var analyzer = new VideoAnalyzer(repo, videos, Registry(repo), null);
        Assert.Equal(
            ["tools/media/remotion/package.json", "tools/media/remotion/src/compositions/a/Scene.tsx", "tools/media/remotion/src/compositions/a/index.tsx", "tools/media/remotion/src/shared/theme.ts"],
            analyzer.SourceFiles(videos.Find("a")!));
        Assert.Equal(["shots/overview.webp"], ImportGraph.StaticFiles(repo, analyzer.SourceFiles(videos.Find("a")!)));
    }

    [Fact]
    public void Changes_reach_only_the_compositions_and_languages_that_use_them()
    {
        var videos = Videos();
        var analyzer = new VideoAnalyzer(repo, videos, Registry(repo), null);
        string Of(IReadOnlyList<VideoImpact> impacts) => string.Join(" ", impacts.Select(i => i.Composition + "." + i.Language).Order(StringComparer.Ordinal));
        // An animation change in composition a: only a (both languages); never a screenshot (see ScreenshotDependencyTests).
        Assert.Equal("a.ar a.en", Of(analyzer.Affected(["tools/media/remotion/src/compositions/a/Scene.tsx"], [], null)));
        // Shared video code: both; registration only: none.
        Assert.Equal("a.ar a.en b.en", Of(analyzer.Affected(["tools/media/remotion/src/shared/theme.ts"], [], null)));
        Assert.Equal("", Of(analyzer.Affected(["tools/media/remotion/src/Root.tsx"], [], null)));
        // A changed screenshot variant: the videos (and only the languages) that show it.
        Assert.Equal("a.ar", Of(analyzer.Affected([], [("overview/stats", "ar.dark")], null)));
        Assert.Equal("", Of(analyzer.Affected([], [("overview/stats", "ar.light")], null)));
        // A recreated component's source, and a UI string of the video in one language.
        Assert.Equal("b.en", Of(analyzer.Affected([Components + "Shared/ActivityList.razor"], [], null)));
        Assert.Equal("a.ar", Of(analyzer.Affected([], [], new Dictionary<string, IReadOnlySet<string>> { ["ar"] = new HashSet<string> { "StatsTitle" } })));
    }

    [Fact]
    public void A_regenerated_screenshot_marks_the_rendered_video_outdated()
    {
        var videos = Videos();
        var registry = Registry(repo);
        Generate(registry, repo);
        var resx = new ContextIndex.Media.Analysis.ResxIndex(repo, Config(), ContextIndex.Media.Analysis.LanguageCatalog.Discover(repo, Config()));
        var analyzer = new VideoAnalyzer(repo, videos, registry, resx);
        foreach (var language in new[] { "en", "ar" })
            videos.Find("a")!.Outputs[language] = new VideoOutput { File = $"a.{language}.mp4", Sha256 = new string('0', 64), Fingerprint = analyzer.Fingerprint(videos.Find("a")!, language).ToString() };
        analyzer.UpdateStatus();
        Assert.Equal(Statuses.Valid, videos.Find("a")!.Outputs["ar"].Status);
        registry.Find("overview/stats")!.Variants["ar.dark"].Sha256 = new string('1', 64);
        analyzer.UpdateStatus();
        Assert.Equal(Statuses.Outdated, videos.Find("a")!.Outputs["ar"].Status);
        Assert.Equal("changed: inputs", videos.Find("a")!.Outputs["ar"].Reason);
        Assert.Equal(Statuses.Valid, videos.Find("a")!.Outputs["en"].Status);
        // An outdated screenshot blocks the video until it is regenerated.
        registry.Find("overview/stats")!.Variants["en.dark"].Status = Statuses.Outdated;
        analyzer.UpdateStatus();
        Assert.Contains("screenshots not valid: overview/stats en.dark", videos.Find("a")!.Outputs["en"].Reason);
    }

    [Fact]
    public void The_renderer_is_an_adapter_chosen_by_the_registry()
    {
        Assert.Equal("remotion", VideoRenderers.For(new VideoProject { Renderer = "remotion" }).Name);
        Assert.Throws<InvalidOperationException>(() => VideoRenderers.For(new VideoProject { Renderer = "revideo" }));
        VideoRenderers.Register(new FakeRenderer());
        Assert.Equal("fake", VideoRenderers.For(new VideoProject { Renderer = "fake" }).Name);
        var json = Videos().ToJson();
        Assert.Contains("\"renderer\": \"remotion\"", json, StringComparison.Ordinal);
        Assert.Equal(json, VideoRegistry.Parse(json).ToJson());
    }

    private sealed class FakeRenderer : IVideoRenderer
    {
        public string Name => "fake";
        public IReadOnlyList<string> ListCompositions(string repositoryRoot, VideoProject project, string? publicDir) => ["A"];
        public int Render(string repositoryRoot, RenderRequest request, Action<string> log) => 0;
        public System.Diagnostics.ProcessStartInfo Preview(string repositoryRoot, VideoProject project, VideoComposition? composition) => new("fake");
    }

    [Fact]
    public void Every_screenshot_is_taken_in_light_and_dark_except_the_ones_without_a_dark_theme()
    {
        var config = new MediaConfig();
        Assert.Equal(["light", "dark"], config.Screenshots.Themes);
        Assert.Equal(["light", "dark"], config.Screenshots.AllThemes);
        Assert.Null(config.Screenshots.ThemesOf("overview/page", "overview"));
        Assert.Null(config.Screenshots.ThemesOf("dark-mode/overview", "dark-mode"));
        Assert.All(ScreenshotThemes.LightOnly, id => Assert.Equal(["light"], config.Screenshots.ThemesOf(id, id.Split('/')[0])));
        Assert.Equal(["light"], ScreenshotThemes.Of("interface/theme-switch"));
        Assert.Equal(["light", "dark"], ScreenshotThemes.Of("overview/page"));
        var registry = new ScreenshotRegistry
        {
            Languages = [new LanguageInfo { Code = "en", Direction = "ltr" }, new LanguageInfo { Code = "ar", Direction = "rtl" }],
            Themes = config.Screenshots.AllThemes,
            DefaultThemes = [.. config.Screenshots.Themes],
        };
        var core = new ShotEntry { Id = "overview/page" };
        var withoutDark = new ShotEntry { Id = "interface/theme-switch", Themes = config.Screenshots.ThemesOf("interface/theme-switch", "interface") };
        Assert.Equal([("en", "light"), ("en", "dark"), ("ar", "light"), ("ar", "dark")], RegistryBuilder.NeededVariants(registry, core).ToList());
        Assert.Equal([("en", "light"), ("ar", "light")], RegistryBuilder.NeededVariants(registry, withoutDark).ToList());
        // A registry written before the default themes existed: every theme.
        Assert.Equal(4, RegistryBuilder.NeededVariants(new ScreenshotRegistry { Languages = registry.Languages, Themes = ["light", "dark"] }, core).Count());
    }

    [Fact]
    public void A_dark_variant_added_to_a_light_registry_is_missing_until_generated_and_validation_passes()
    {
        // The registry as it was before every screenshot had a dark variant: light only, every variant generated.
        var light = new MediaConfig { Screenshots = new ScreenshotStorageConfig { Themes = ["light"] } };
        var registry = new ScreenshotRegistry();
        new RegistryBuilder(light, ".").Scan(registry, new ContextIndex.Media.Analysis.UiModel(repo, light, null), []);
        Generate(registry, repo);
        Assert.All(registry.Shots, s => Assert.All(s.Variants.Keys, k => Assert.EndsWith(".light", k, StringComparison.Ordinal)));

        // Scanned with light and dark: the light variants stay valid, every dark variant is registered as missing.
        var builder = new RegistryBuilder(Config(), ".");
        builder.Scan(registry, Model(repo, registry), []);
        foreach (var shot in registry.Shots)
        {
            Assert.Equal(6, shot.Variants.Count);
            foreach (var (key, variant) in shot.Variants)
            {
                Assert.Equal(key.EndsWith(".dark", StringComparison.Ordinal) ? Statuses.Missing : Statuses.Valid, variant.Status);
                Assert.Equal(builder.FileOf(shot.Id, RegistryBuilder.Split(key).Language, RegistryBuilder.Split(key).Theme), variant.File);
            }
        }
        // Missing is not an error: validation passes.
        var findings = RegistryValidator.Validate(registry, Model(repo, registry), builder, ScreenshotIndexWriter.Write(registry), null, null);
        Assert.DoesNotContain(findings, f => f.Severity == "error");

        // Generating the missing variants plans dark-only generator runs (--themes dark), the light images stay as they are.
        var missing = registry.Shots.SelectMany(s => s.Variants.Where(v => v.Value.Status == Statuses.Missing).Select(v =>
            new PlannedVariant(s.Id, RegistryBuilder.Split(v.Key).Language, RegistryBuilder.Split(v.Key).Theme, "recapture", "not generated yet"))).ToList();
        var plan = RegenerationPlanner.Plan(registry, missing, Config());
        Assert.NotEmpty(plan.Runs);
        Assert.All(plan.Runs, run => Assert.Equal(["dark"], run.Themes));
        Assert.Equal(missing.Count, plan.Runs.Sum(run => run.Variants));
    }
}
