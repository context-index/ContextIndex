// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Catalog;
using ContextIndex.Media.Changes;
using ContextIndex.Media.Documentation;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;
using ContextIndex.Media.Translations;
using ContextIndex.Media.Videos;

namespace ContextIndex.Media.Cli;

/// <summary>
/// The commands of the media tool (tools/media/README.md):
/// <c>scan</c>, <c>status</c>, <c>affected</c>, <c>regenerate</c>, <c>find-by-source</c>, <c>deps</c>, <c>validate</c>, <c>index</c>,
/// <c>ingest</c>, <c>baseline</c>, <c>video list|status|affected|render|preview|inputs</c>, <c>catalog â€¦</c>, <c>sync</c> and
/// <c>translations â€¦</c> (Cli/TranslationsCommand.cs).
/// </summary>
public sealed partial class MediaCli
{
    private readonly string[] args;
    private readonly string root;
    private readonly MediaConfig config;
    private readonly Action<string> output;

    public MediaCli(string[] args, string? repositoryRoot = null, Action<string>? output = null)
    {
        this.args = args;
        this.output = output ?? Console.WriteLine;
        root = Path.GetFullPath(Value("--repo") ?? repositoryRoot ?? FindRoot());
        config = MediaConfig.LoadFrom(root);
    }

    public static int Execute(string[] args)
    {
        try
        {
            return new MediaCli(args).Run();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException && Environment.GetEnvironmentVariable("MEDIA_DEBUG") is null)
        {
            Console.Error.WriteLine("error: " + ex.Message);
            return 2;
        }
    }

    private string RegistryPath => Path.GetFullPath(Value("--registry") ?? Path.Combine(root, config.Screenshots.Registry));
    private string VideoRegistryPath => Path.GetFullPath(Value("--video-registry") ?? Path.Combine(root, config.Videos.Registry));
    private bool DryRun => Has("--dry-run");
    private string? HeadWorktree => Value("--head-worktree") is { } dir ? Path.GetFullPath(dir) : null;

    public int Run()
    {
        var command = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? "help";
        var result = Dispatch(command);
        // Every write keeps the committed forms in step: the database and the Markdown follow the text (CatalogSync).
        // Not for a scratch registry (--registry): the committed indexes and database describe the committed registries.
        if (!DryRun && Writes(command) && Value("--registry") is null && File.Exists(RegistryPath))
        {
            WriteIndexes(ScreenshotRegistry.Load(RegistryPath), VideoRegistry.Load(VideoRegistryPath), new WorkingTreeFiles(root));
            foreach (var written in CatalogSync.Write(root, config)) output("synced " + written);
        }
        return result;
    }

    private bool Writes(string command)
    {
        var sub = args.SkipWhile(a => a != command).Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        return command switch
        {
            "scan" or "regenerate" or "baseline" or "ingest" or "index" or "sync" or "confirm" => true,
            "status" => Has("--write"),
            "catalog" => sub is "build" or "export" or "import-features" or "import-tutorials" or "link" or "check" or "confirm",
            "translations" => sub is "check" or "confirm" or "note" or "import",
            _ => false,
        };
    }

    private int Dispatch(string command)
    {
        return command switch
        {
            "scan" => Scan(),
            "status" => Status(),
            "confirm" => Confirm(),
            "affected" => Affected(),
            "regenerate" => Regenerate(),
            "find-by-source" => FindBySource(),
            "deps" => Deps(),
            "validate" => Validate(),
            "index" => Index(),
            "ingest" => Ingest(),
            "baseline" => Baseline(),
            "config" => Config(),
            "catalog" => Catalog(),
            "sync" => Sync(),
            "translations" => Translations(),
            "docs" => Docs(),
            _ => Help(),
        };
    }

    private int Help()
    {
        output("""
            ContextIndex media tool (tools/media/README.md)
              scan                         refresh the screenshot registry, dependency graph and indexes from the working tree
              status [--id x] [--lang l]   validity of every variant (fingerprints vs. the working tree); --write stores it;
                     [--work dir]          also the run in that work folder: done, failed, stopped, missing, outdated per language,
                     [--tag name]          the total and the average per variant of the last run (--tag: the run kept aside under that tag)
              confirm --reason "<why>" [--parts capture,compose,..] [--id a,b] [--lang l,..] [--theme t,..] [--dry-run]
                                           bind the existing images of outdated variants without a new capture, when only the named
                                           fingerprint parts changed (check a regenerated sample first)
              affected [--base rev] [--head rev | --head-worktree dir] [--assume-neutral f,..] [--json-out file]
                                           dry run: what a change affects (default: HEAD vs. the working tree)
              regenerate (--affected [--base rev] | --outdated | --missing | --id a,b | --component C | --force-all)
                         [--lang l,..] [--theme t,..] [--dry-run] --work dir --cache dir [--target dir] [--metadata file]
                         [--postgres-admin "<connection string>"] (the setup step's PostgreSQL screenshots)
                         [--compose-only] (compose again from the captures in the work folder)
                         [--render-mode software|gpu] (default software; gpu fails when Chromium cannot draw on the GPU)
                         [--resume | --restart | --retry-failed] (a stopped run continues where it stopped by itself; --resume insists on
                           an unfinished run and, alone, selects every outdated and missing variant; --restart forgets the run journal in
                           <work>/media-run; --retry-failed repeats only the variants the journal records as failed)
                         [--min-free-gb 10] [--disk-wait-minutes 30] (stop, after cleaning its temporary files and waiting, below this much
                           free space on the work and repository drives; 0 turns the guard off) [--keep-captures] [--no-build]
                         [--output-dir dir --tag name] (keep the results aside as <id with - for />.<lang>.<theme>.<tag>.<ext>; the published
                           images, the registry and the indexes stay unchanged; the run has its own journal run-journal.<tag>.jsonl)
              find-by-source <file>...     screenshots and videos that depend on a file
              deps <id>                    the full dependencies of one screenshot
              validate [--published]       registry consistency (with --published: against the clone of the images
                                           repository, --target dir, default docs-site/screenshots)
              index                        rebuild SCREENSHOT_INDEX.md and VIDEO_INDEX.md
              config                       the effective configuration (tools/media/media.config.json over the defaults)
              sync [--base rev] [--strict]  after every product change: statuses, catalog fingerprints and flags, links, translation
                                           state (stale translations) and context, gaps (uncatalogued data-ui-id, uncatalogued
                                           components, pending and stale translations, docs quotes), Markdown; --strict fails on the
                                           catalog gaps and docs quotes, CONTEXTINDEX_STRICT_TRANSLATIONS=1 on pending/stale translations
              catalog build [--db f] | export [--db f] | validate | import-features <jsonl> | import-tutorials <jsonl> | link --auto | check
                      | confirm <asset> [--feature f]
                      | coverage [--type tutorial] | query "<SELECT ...>"   the feature catalog (tools/media/catalog)
              catalog view [--port 5317] [--open] [--images dir | --images-ref rev | --no-images] [--no-strings] [--db f] | --out <file.html>
                                           read-only viewer of the catalog database: features, assets, flags, coverage, translations
              translations status [--strict] | stale [--lang l,..] | context <key> | check | confirm <key|Prefix*> [--lang l,..]
                      | note <key> "<text>" [--clear] | export [--lang l,..] [--pending] [--stale] [--keys Prefix*] [--out f] | import <f>
                      | docs [annotate [--write]] [--lang l,..] | glossary [--lang l,..]   the translation catalog (tools/media/catalog)
              docs coverage [--kind page,setting,..] [--area id] [--all] [--out file.md] [--fail-on-missing] [--fail-on-stale]
                                           features without a documentation page, pages whose features changed since their last edit,
                                           missing language pages (read only; sync records them in the catalog)
              ingest --captures <dir>      take the runtime evidence of a capture run into the registry
              baseline --commit rev [--branch b] [--target dir] [--generator current]  record the published images' checksums with the fingerprints of rev
            """);
        return 0;
    }

    // ------------------------------------------------------------------ screenshots

    private UiModel Model(IRepoFiles files, ScreenshotRegistry? registry = null) =>
        new(files, config, (registry?.Shots.Select(s => s.Id) ?? []).Concat(new RegistryBuilder(config, root).SiteMetadata(files).Keys).Distinct());

    private int Scan()
    {
        var files = new WorkingTreeFiles(root);
        var registry = ScreenshotRegistry.Load(RegistryPath);
        var model = Model(files, registry);
        var removed = new List<string>();
        new RegistryBuilder(config, root).Scan(registry, model, removed);
        var videos = VideoRegistry.Load(VideoRegistryPath);
        LinkVideos(registry, videos);
        var analyzer = new VideoAnalyzer(files, videos, registry, model.Resx);
        analyzer.UpdateStatus();
        output($"{registry.Shots.Count} screenshots, {registry.Shots.Sum(s => s.Variants.Count)} variants; {videos.Compositions.Count} video compositions");
        if (removed.Count > 0) output("no longer captured (removed from the registry): " + string.Join(", ", removed));
        PrintStatusCounts(registry);
        if (DryRun) return 0;
        registry.Save(RegistryPath);
        if (File.Exists(VideoRegistryPath)) videos.Save(VideoRegistryPath);
        WriteComponents(model, registry);
        WriteIndexes(registry, videos, files);
        output($"written {Rel(RegistryPath)}, {config.Screenshots.Components}, the indexes");
        return 0;
    }

    private static void LinkVideos(ScreenshotRegistry registry, VideoRegistry videos)
    {
        foreach (var shot in registry.Shots)
            shot.Videos = videos.Compositions.Where(c => c.Scenes.Any(s => s.Screenshots.Any(x => x.Id == shot.Id))).Select(c => c.Id).Order(StringComparer.Ordinal).ToList();
    }

    private void WriteIndexes(ScreenshotRegistry registry, VideoRegistry videos, IRepoFiles files)
    {
        WriteText(Path.Combine(root, config.Screenshots.Index), ScreenshotIndexWriter.Write(registry));
        if (videos.Compositions.Count > 0)
        {
            var analyzer = new VideoAnalyzer(files, videos, registry, null);
            WriteText(Path.Combine(root, config.Videos.Index), VideoIndexWriter.Write(videos, analyzer.SourceFiles));
        }
    }

    private void WriteComponents(UiModel model, ScreenshotRegistry registry)
    {
        var byComponent = registry.Shots.SelectMany(s => s.Components.All.Select(c => (c, s.Id))).GroupBy(p => p.c)
            .ToDictionary(g => g.Key, g => g.Select(p => p.Id).Order(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
        var components = new JsonObject();
        foreach (var unit in model.Graph.Units.Values.Where(u => u.IsComponent).OrderBy(u => u.Name, StringComparer.Ordinal))
        {
            var keys = unit.Literals.Where(model.Resx.Keys.Contains).Concat(unit.LiteralPrefixes.SelectMany(model.Resx.KeysWithPrefix)).Distinct().Order(StringComparer.Ordinal).ToList();
            components[unit.Name] = new JsonObject
            {
                ["files"] = Array(unit.Files),
                ["css"] = unit.ScopedCss,
                ["routes"] = unit.Routes.Count > 0 ? Array(unit.Routes) : null,
                ["layout"] = unit.Routes.Count > 0 ? model.Graph.LayoutOf(unit) : null,
                ["children"] = Array(unit.Children.Order(StringComparer.Ordinal)),
                ["types"] = Array(unit.TypeRefs.Where(model.Graph.TypesByName.ContainsKey).Select(t => model.Graph.TypesByName[t].Name).Distinct().Order(StringComparer.Ordinal)),
                ["icons"] = unit.MemberRefs.Count > 0 ? Array(unit.MemberRefs.Order(StringComparer.Ordinal)) : null,
                ["testIds"] = Array(unit.TestIds.Order(StringComparer.Ordinal)),
                ["keys"] = Array(keys),
                ["screenshots"] = Array(byComponent.GetValueOrDefault(unit.Name) ?? []),
            };
        }
        var types = new JsonObject();
        foreach (var unit in model.Graph.Units.Values.Where(u => !u.IsComponent).OrderBy(u => u.Name, StringComparer.Ordinal))
            types[unit.Name] = new JsonObject { ["declares"] = Array(unit.Declares.Order(StringComparer.Ordinal)), ["memberLevel"] = unit.Members is not null };
        var document = new JsonObject
        {
            ["about"] = "Generated by `media scan` from the Razor components (static analysis); see tools/media/README.md, \"Dependency tracking\".",
            ["languages"] = Array(model.Languages.Select(l => l.Code + (l.RightToLeft ? " (rtl)" : ""))),
            ["globalStyleSheets"] = Array(model.GlobalSheets.Select(s => s.File)),
            ["globalScripts"] = Array(model.GlobalScripts.Select(b => b.File).Distinct()),
            ["fonts"] = Array(model.Fonts.SelectMany(f => f.Files).Distinct()),
            ["components"] = components,
            ["types"] = types,
        };
        WriteText(Path.Combine(root, config.Screenshots.Components), JsonFormat.Write(document));
    }

    private static JsonArray Array(IEnumerable<string> values) => new(values.Select(v => (JsonNode)JsonValue.Create(v)!).ToArray());

    private int Status()
    {
        var registry = ScreenshotRegistry.Load(RegistryPath);
        var files = new WorkingTreeFiles(root);
        var model = Model(files, registry);
        var set = new ShotSet(model, registry);
        RegistryBuilder.UpdateStatus(registry, set);
        var videos = VideoRegistry.Load(VideoRegistryPath);
        new VideoAnalyzer(files, videos, registry, model.Resx).UpdateStatus();
        PrintStatusCounts(registry);
        var renderers = RenderModes.Count(Select(registry).Select(v => v.Entry));
        if (renderers.Count > 0) output("renderers: " + string.Join(", ", renderers.Select(r => $"{r.Value} {r.Key}")));
        foreach (var shot in Select(registry).Select(v => v.Shot).Distinct().Where(s => RenderModes.Count(s.Variants.Values).Count > 1))
            output($"  mixed renderers: {shot.Id} ({string.Join(", ", RenderModes.Count(shot.Variants.Values).Select(r => $"{r.Value} {r.Key}"))})");
        var selected = Select(registry).Where(v => v.Entry.Status != Statuses.Valid).ToList();
        foreach (var group in selected.GroupBy(v => (v.Shot.Id, v.Entry.Status, v.Entry.Reason)).OrderBy(g => g.Key.Id, StringComparer.Ordinal).Take(Has("--all") ? int.MaxValue : 60))
            output($"  {group.Key.Status,-8} {group.Key.Id} [{Keys(registry, group.Select(g => g.Key))}] {group.Key.Reason}");
        if (!Has("--all") && selected.GroupBy(v => (v.Shot.Id, v.Entry.Status, v.Entry.Reason)).Count() > 60) output("  â€¦ (--all lists every one)");
        var newShots = model.Captures.Calls.Keys.Where(k => registry.Find(k) is null).ToList();
        if (newShots.Count > 0) output("captured but not registered (run scan): " + string.Join(", ", newShots));
        PrintRunState(registry);
        output($"videos: {string.Join(", ", videos.Compositions.SelectMany(c => c.Outputs.Select(o => $"{c.Id}.{o.Key} {o.Value.Status}")))}");
        if (Has("--write") && !DryRun)
        {
            registry.Save(RegistryPath);
            if (File.Exists(VideoRegistryPath)) videos.Save(VideoRegistryPath);
            WriteIndexes(registry, videos, files);
        }
        return 0;
    }

    private const string RunFolder = "media-run";

    /// <summary>A run that keeps its results aside (<c>--output-dir</c> with <c>--tag</c>) has its own journal, so the real run's is left alone.</summary>
    private static string JournalPath(string work, string? tag = null) =>
        Path.Combine(Path.GetFullPath(work), RunFolder, tag is null ? "run-journal.jsonl" : $"run-journal.{tag}.jsonl");

    /// <summary>With <c>--work</c>: the run in that work folder, per language (see <see cref="RunStatusReport"/>); without it a hint.</summary>
    private void PrintRunState(ScreenshotRegistry registry)
    {
        if (Value("--work") is not { } work)
        {
            output("run: pass --work <dir> to see an unfinished run in that work folder (done, failed, stopped per language)");
            return;
        }
        var journal = new RunJournal(new FileJournalStore(JournalPath(work, Value("--tag"))));
        if (journal.Damaged > 0) output($"run: {journal.Damaged} unreadable journal line(s) ignored (those variants are done again)");
        foreach (var line in RunStatusReport.Lines(Path.Combine(Path.GetFullPath(work), RunFolder), journal, RunStatusReport.ByLanguage(registry, journal), Has("--all")))
            output(line);
    }

    /// <summary>
    /// media confirm: binds the existing images of outdated variants to the current sources without a new capture, when only the named
    /// fingerprint parts changed (default: capture, compose). Check a regenerated sample first; the reason is required.
    /// </summary>
    private int Confirm()
    {
        var reason = Value("--reason")
            ?? throw new ArgumentException("confirm --reason \"<why the change does not show>\" [--parts capture,compose,..] [--id a,b] [--lang l,..] [--theme t,..] [--dry-run]");
        var parts = List("--parts") ?? ["capture", "compose"];
        var registry = ScreenshotRegistry.Load(RegistryPath);
        var files = new WorkingTreeFiles(root);
        var set = new ShotSet(Model(files, registry), registry);
        RegistryBuilder.UpdateStatus(registry, set);
        var selected = Select(registry).Select(v => (v.Shot.Id, v.Key)).ToHashSet();
        var (confirmed, kept) = RegistryBuilder.Confirm(registry, set, parts, (shot, key) => selected.Contains((shot.Id, key)));
        output($"confirmed {confirmed} outdated variant(s) without a new capture (parts {string.Join(", ", parts)}): {reason}");
        if (kept > 0) output($"{kept} selected variant(s) stay outdated: other parts changed (name them in --parts only after checking a sample)");
        PrintStatusCounts(registry);
        if (!DryRun)
        {
            registry.Save(RegistryPath);
            WriteIndexes(registry, VideoRegistry.Load(VideoRegistryPath), files);
        }
        return 0;
    }

    private void PrintStatusCounts(ScreenshotRegistry registry)
    {
        var all = registry.Shots.SelectMany(s => s.Variants.Values).ToList();
        output($"variants: {all.Count(v => v.Status == Statuses.Valid)} valid, {all.Count(v => v.Status == Statuses.Outdated)} outdated, "
               + $"{all.Count(v => v.Status == Statuses.Missing)} missing, {all.Count(v => v.Status == Statuses.Failed)} failed");
    }

    private static string Keys(ScreenshotRegistry registry, IEnumerable<string> keys)
    {
        var list = keys.ToList();
        var themes = list.Select(k => RegistryBuilder.Split(k).Theme).Distinct().ToList();
        var languages = list.Select(k => RegistryBuilder.Split(k).Language).Distinct().ToList();
        var defaults = registry.DefaultThemes ?? registry.Themes;
        if (list.Count == languages.Count * themes.Count && languages.Count == registry.Languages.Count && themes.Order().SequenceEqual(defaults.Order())) return "all";
        if (list.Count == languages.Count * themes.Count)
            return (languages.Count == registry.Languages.Count ? "all languages" : string.Join(",", languages)) + " Ã— " + (themes.Count == registry.Themes.Count ? "every theme" : string.Join(",", themes));
        return string.Join(",", list);
    }

    private IEnumerable<(ShotEntry Shot, string Key, VariantEntry Entry)> Select(ScreenshotRegistry registry)
    {
        var ids = List("--id");
        var languages = List("--lang");
        var themes = List("--theme");
        var component = Value("--component");
        foreach (var shot in registry.Shots)
        {
            if (ids is not null && !ids.Any(i => shot.Id == i || i.EndsWith('/') && shot.Id.StartsWith(i, StringComparison.Ordinal))) continue;
            if (component is not null && !(Has("--primary") ? shot.Components.Primary : shot.Components.All).Contains(component)) continue;
            foreach (var (key, entry) in shot.Variants)
            {
                var (language, theme) = RegistryBuilder.Split(key);
                if (languages is not null && !languages.Contains(language)) continue;
                if (themes is not null && !themes.Contains(theme)) continue;
                yield return (shot, key, entry);
            }
        }
    }

    private (string? Base, string? Head, IReadOnlyList<string> Changed) ChangeRange(ScreenshotRegistry registry)
    {
        var @base = Value("--base") ?? "HEAD";
        var head = Value("--head");
        // --head-worktree <dir>: the uncommitted state of another checkout of this repository (read only).
        var changed = (HeadWorktree is { } other ? Git.ChangedFiles(other, @base, null) : Git.ChangedFiles(root, @base, head)).ToList();
        var neutral = List("--assume-neutral");
        if (neutral is not null) changed.RemoveAll(neutral.Contains);
        _ = registry;
        return (@base, head, changed);
    }

    private ImpactReport Impact(ScreenshotRegistry registry, string @base, string? head, IReadOnlyList<string> changed)
    {
        var classifier = new FileClassifier(config);
        return ImpactAnalyzer.Analyze(registry, changed,
            () => new ShotSet(Model(new GitTreeFiles(root, @base), registry), registry),
            () => new ShotSet(Model(HeadWorktree is { } other ? new WorkingTreeFiles(other) : head is null ? new WorkingTreeFiles(root) : new GitTreeFiles(root, head), registry), registry),
            classifier);
    }

    private int Affected()
    {
        var registry = ScreenshotRegistry.Load(RegistryPath);
        var (@base, head, changed) = ChangeRange(registry);
        output($"changes {@base}..{(HeadWorktree is { } w ? "worktree " + w : head ?? "working tree")}: {changed.Count} file(s)");
        var report = Impact(registry, @base!, head, changed);
        PrintImpact(registry, report);
        var plan = RegenerationPlanner.Plan(registry, report.Variants.Select(v => new PlannedVariant(v.Id, v.Language, v.Theme, v.Action, v.Reason)), config);
        PrintPlan(plan);
        PrintVideoImpact(registry, changed, report, @base!, head);
        return 0;
    }

    private void PrintImpact(ScreenshotRegistry registry, ImpactReport report)
    {
        foreach (var kind in report.ChangedFiles.GroupBy(c => c.Kind).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            output($"  {kind.Key}: {kind.Count()} file(s)");
            foreach (var c in kind.Take(Has("--all") ? int.MaxValue : 12)) output($"    {c.Path}  ({c.Reason})");
            if (!Has("--all") && kind.Count() > 12) output($"    â€¦ {kind.Count() - 12} more");
        }
        if (report.UnusedUiFiles.Count > 0) output("  UI files no screenshot depends on: " + string.Join(", ", report.UnusedUiFiles));
        var shots = report.ByShot.ToList();
        output($"affected: {report.Variants.Count} of {report.RegisteredVariants} variants in {shots.Count} screenshot(s)"
               + $" ({report.Variants.Count(v => v.Action == "recapture")} recapture, {report.Variants.Count(v => v.Action == "recompose")} recompose)");
        if (report.Conservative.Count > 0) output("  conservative scope because of: " + string.Join("; ", report.Conservative.Select(c => $"{c.Path} ({c.Reason})")));
        foreach (var shot in shots.Take(Has("--all") ? int.MaxValue : 80))
        {
            var parts = shot.SelectMany(v => v.Parts).Distinct().ToList();
            var files = shot.SelectMany(v => v.Files).Distinct().ToList();
            output($"  {shot.Key} [{Keys(registry, shot.Select(v => v.Key))}] {(parts.Count > 0 ? string.Join(",", parts) : "conservative")}"
                   + (files.Count > 0 ? " <- " + string.Join(", ", files.Take(4)) + (files.Count > 4 ? $" +{files.Count - 4}" : "") : ""));
        }
        if (!Has("--all") && shots.Count > 80) output($"  â€¦ {shots.Count - 80} more screenshots (--all)");
        if (report.NewShots.Count > 0) output("new screenshots (not registered; scan, then regenerate --missing): " + string.Join(", ", report.NewShots));
        if (report.RemovedShots.Count > 0) output("no longer captured (obsolete; scan removes them, the next regeneration deletes their images): " + string.Join(", ", report.RemovedShots));
        if (Value("--json-out") is { } json)
            WriteText(Path.GetFullPath(json), JsonSerializer.Serialize(new
            {
                changed = report.ChangedFiles,
                conservative = report.Conservative,
                variants = report.Variants,
                newShots = report.NewShots,
                removedShots = report.RemovedShots,
            }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private void PrintPlan(RegenerationPlan plan)
    {
        output($"plan: {plan.Variants.Count} variant(s) in {plan.Runs.Count} generator run(s)");
        foreach (var run in plan.Runs)
            output($"  step {run.Step} ({run.Action}): {run.Names.Count} screenshot(s) Ã— {string.Join(",", run.Languages)} Ã— {string.Join(",", run.Themes)} = {run.Variants} variants"
                   + $"\n    showcase {string.Join(' ', run.Arguments().Select(a => a.Contains(' ') ? $"\"{a}\"" : a)).Replace(string.Join(',', run.Names), run.Names.Count > 6 ? $"<{run.Names.Count} names>" : string.Join(',', run.Names), StringComparison.Ordinal)}");
        foreach (var note in plan.Notes.Distinct()) output("  note: " + note);
    }

    private int Regenerate()
    {
        var registry = ScreenshotRegistry.Load(RegistryPath);
        var files = new WorkingTreeFiles(root);
        var model = Model(files, registry);
        var set = new ShotSet(model, registry);
        RegistryBuilder.UpdateStatus(registry, set);
        var variants = new List<PlannedVariant>();
        if (Has("--force-all"))
        {
            variants.AddRange(Select(registry).Select(v => Planned(v.Shot.Id, v.Key, "recapture", "forced (--force-all)")));
        }
        else
        {
            if (Has("--affected"))
            {
                var (@base, head, changed) = ChangeRange(registry);
                var report = Impact(registry, @base!, head, changed);
                var allowed = Select(registry).Select(v => (v.Shot.Id, v.Key)).ToHashSet();
                variants.AddRange(report.Variants.Where(v => allowed.Contains((v.Id, v.Key))).Select(v => new PlannedVariant(v.Id, v.Language, v.Theme, v.Action, v.Reason)));
            }
            // --resume alone continues a stopped run: everything that is still outdated, failed or missing.
            var resumeAll = Has("--resume") && !Has("--affected") && !Has("--outdated") && !Has("--missing") && !Has("--retry-failed")
                            && List("--id") is null && Value("--component") is null;
            if (Has("--outdated") || resumeAll)
                variants.AddRange(Select(registry).Where(v => v.Entry.Status is Statuses.Outdated or Statuses.Failed)
                    .Select(v => Planned(v.Shot.Id, v.Key, ActionOf(v.Entry, set, v.Shot.Id, v.Key), v.Entry.Reason ?? v.Entry.Status)));
            if (Has("--missing") || resumeAll)
                variants.AddRange(Select(registry).Where(v => v.Entry.Status == Statuses.Missing).Select(v => Planned(v.Shot.Id, v.Key, "recapture", "missing")));
            if (Has("--retry-failed"))
                variants.AddRange(FailedInJournal(registry, set));
            if ((List("--id") is not null || Value("--component") is not null) && !Has("--affected") && !Has("--outdated") && !Has("--missing"))
                variants.AddRange(Select(registry).Select(v => Planned(v.Shot.Id, v.Key, "recapture", "requested")));
            if (variants.Count == 0 && !Has("--affected") && !Has("--outdated") && !Has("--missing") && !Has("--retry-failed") && !resumeAll
                && List("--id") is null && Value("--component") is null)
            {
                output("nothing selected: use --affected, --outdated, --missing, --id, --component, --resume, --retry-failed or (explicitly) --force-all");
                return 1;
            }
        }
        // --compose-only: compose every selected variant again from the captures already in the work folder (for example after a run whose
        // captures were taken but whose generator stopped before composing them); a variant without a capture there fails.
        if (Has("--compose-only")) variants = variants.Select(v => v with { Action = "recompose" }).ToList();
        var renderMode = RenderModes.Parse(Value("--render-mode"));
        // Fails here, not per generator run, on a platform without a GPU mode.
        RenderModes.GeneratorEnvironment(renderMode, OperatingSystem.IsWindows(), OperatingSystem.IsLinux());
        var plan = RegenerationPlanner.Plan(registry, variants, config);
        PrintPlan(plan);
        if (renderMode != RenderModes.Software) output($"render mode: {renderMode}");
        if (plan.Variants.Count == 0)
        {
            output("nothing to regenerate");
            return 0;
        }
        if (DryRun) return 0;
        var work = Value("--work") ?? throw new ArgumentException("--work <dir> is required (the generator's work folder)");
        if (Has("--resume") && Has("--restart")) throw new ArgumentException("--resume continues the earlier run, --restart forgets it: use one of them");
        var (outputDirectory, tag) = AsideOptions();
        var workPath = Path.GetFullPath(work);
        var runFolder = Path.Combine(workPath, RunFolder);
        var minimumFree = (long)(Number("--min-free-gb", 10) * 1024 * 1024 * 1024);
        var cachePath = Path.GetFullPath(Value("--cache") ?? Path.Combine(work, "cache"));
        var regenerator = new ScreenshotRegenerator(config, root, output)
        {
            WorkDirectory = workPath,
            CacheDirectory = cachePath,
            Preflight = runs => RegenerationPlanner.MissingModelsData(runs, config, workPath, cachePath),
            StagingDirectory = Path.GetFullPath(Value("--staging") ?? Path.Combine(work, "media-staging")),
            TargetDirectory = Path.GetFullPath(Value("--target") ?? Path.Combine(root, config.Screenshots.Checkout)),
            MetadataFile = Path.GetFullPath(Value("--metadata") ?? Path.Combine(root, config.Screenshots.SiteMetadata)),
            PostgresAdmin = Value("--postgres-admin") ?? Environment.GetEnvironmentVariable("CONTEXTINDEX_DOCS_POSTGRES_ADMIN"),
            Journal = new RunJournal(new FileJournalStore(JournalPath(work, tag))),
            OutputDirectory = outputDirectory,
            Tag = tag ?? "",
            Resume = new ResumeOptions { Require = Has("--resume"), Restart = Has("--restart"), RetryFailed = Has("--retry-failed") },
            LockFile = Path.Combine(runFolder, "run.lock"),
            SaveRegistry = saved => saved.Save(RegistryPath),
            DiskGuard = new DiskGuard(new DriveDiskSpace(), [workPath, root], minimumFree, TimeSpan.FromMinutes(Number("--disk-wait-minutes", 30)), output),
            KeepCaptures = Has("--keep-captures"),
            SkipBuild = Has("--no-build"),
            RenderMode = renderMode,
        };
        var outcomes = regenerator.Run(plan, registry, set);
        foreach (var group in outcomes.GroupBy(o => o.Result))
            output($"{group.Key}: {group.Count()}  " + string.Join(", ", group.Take(group.Key == VariantOutcome.Failed ? 0 : 20).Select(o => $"{o.Variant.Id} {o.Variant.Key}" + (o.Detail is null ? "" : $" ({o.Detail})"))));
        var failed = outcomes.Where(o => o.Result == VariantOutcome.Failed).ToList();
        foreach (var outcome in failed) output($"  FAILED {outcome.Variant.Id} [{outcome.Variant.Key}]: {outcome.Detail}");
        if (failed.Count > 0) output($"{failed.Count} variant(s) failed and are recorded in {runFolder}: `media regenerate --retry-failed --work {work} --cache {cachePath}` repeats only them");
        var skipped = registry.Shots.Sum(s => s.Variants.Count) - outcomes.Count;
        output($"skipped (not affected): {skipped}");
        if (outputDirectory is not null)
        {
            output($"results kept aside in {outputDirectory} (tag {tag}); the published images, the registry and the indexes are unchanged");
            return outcomes.Any(o => o.Result is VariantOutcome.Failed or VariantOutcome.Stopped) ? 1 : 0;
        }
        RegistryBuilder.UpdateStatus(registry, set);
        registry.Save(RegistryPath);
        if (Value("--registry") is null)
        {
            var videos = VideoRegistry.Load(VideoRegistryPath);
            new VideoAnalyzer(files, videos, registry, model.Resx).UpdateStatus();
            if (File.Exists(VideoRegistryPath)) videos.Save(VideoRegistryPath);
            WriteIndexes(registry, videos, files);
        }
        return outcomes.Any(o => o.Result is VariantOutcome.Failed or VariantOutcome.Stopped) ? 1 : 0;
    }

    /// <summary>The variants the run journal in <c>--work</c> records as failed (for <c>--retry-failed</c>), within the <c>--id/--lang/--theme</c> filters.</summary>
    private IEnumerable<PlannedVariant> FailedInJournal(ScreenshotRegistry registry, ShotSet set)
    {
        var work = Value("--work") ?? throw new ArgumentException("--retry-failed needs --work <dir>: the run journal is kept there");
        var allowed = Select(registry).Select(v => (v.Shot.Id, v.Key)).ToHashSet();
        foreach (var entry in new RunJournal(new FileJournalStore(JournalPath(work, AsideOptions().Tag))).Latest.Where(e => e.Status == JournalStatus.Failed && e.Id is not null))
            if (allowed.Contains((entry.Id!, entry.Key)) && registry.Find(entry.Id!)?.Variants.GetValueOrDefault(entry.Key) is { } variant)
                yield return Planned(entry.Id!, entry.Key, ActionOf(variant, set, entry.Id!, entry.Key), entry.Error ?? "failed in the earlier run");
    }

    /// <summary><c>--output-dir &lt;dir&gt; --tag &lt;name&gt;</c>: keep the results aside (both or neither); the tag names the files and the journal.</summary>
    private (string? OutputDirectory, string? Tag) AsideOptions()
    {
        var directory = Value("--output-dir");
        var tag = Value("--tag");
        if (directory is null && tag is null) return (null, null);
        if (directory is null || tag is null) throw new ArgumentException("--output-dir <dir> and --tag <name> go together");
        if (tag.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new ArgumentException($"--tag '{tag}' is not usable in a file name");
        return (Path.GetFullPath(directory), tag);
    }

    private double Number(string name, double fallback)
    {
        if (Value(name) is not { } text) return fallback;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number >= 0
            ? number
            : throw new ArgumentException($"{name} <number>: '{text}' is not a number of 0 or more");
    }

    private static PlannedVariant Planned(string id, string key, string action, string reason)
    {
        var (language, theme) = RegistryBuilder.Split(key);
        return new PlannedVariant(id, language, theme, action, reason);
    }

    private static string ActionOf(VariantEntry entry, ShotSet set, string id, string key)
    {
        var (language, theme) = RegistryBuilder.Split(key);
        return set.Deps.ContainsKey(id) && VariantFingerprint.ComposeOnly(set.Fingerprint(id, language, theme).ChangedParts(VariantFingerprint.Parse(entry.Fingerprint)))
            ? "recompose" : "recapture";
    }

    private int FindBySource()
    {
        var paths = args.SkipWhile(a => a != "find-by-source").Skip(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal))
            .Select(p => RepoPaths.Normalize(Path.IsPathRooted(p) ? Path.GetRelativePath(root, p) : p)).ToList();
        var registry = ScreenshotRegistry.Load(RegistryPath);
        var files = new WorkingTreeFiles(root);
        var model = Model(files, registry);
        var set = new ShotSet(model, registry);
        var classifier = new FileClassifier(config);
        var videos = VideoRegistry.Load(VideoRegistryPath);
        var analyzer = new VideoAnalyzer(files, videos, registry, model.Resx);
        foreach (var path in paths)
        {
            var c = classifier.Classify(path);
            output($"{path} ({c.Kind}: {c.Reason})");
            var shots = registry.Shots.Where(s => set.Deps.ContainsKey(s.Id) && set.FilesOf(s.Id).Contains(path)).Select(s => s.Id).ToList();
            output($"  screenshots ({shots.Count}): {string.Join(", ", shots.Take(Has("--all") ? int.MaxValue : 50))}{(shots.Count > 50 && !Has("--all") ? " â€¦" : "")}");
            var vids = videos.Compositions.Where(v => analyzer.SourceFiles(v).Contains(path)
                || v.Scenes.SelectMany(s => s.Components).Any(x => x.Files.Contains(path))
                || v.Scenes.SelectMany(s => s.Screenshots).Any(x => shots.Contains(x.Id))).Select(v => v.Id).ToList();
            output($"  videos ({vids.Count}): {string.Join(", ", vids)}");
        }
        return 0;
    }

    private int Deps()
    {
        var id = args.SkipWhile(a => a != "deps").Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? throw new ArgumentException("deps <id>");
        var registry = ScreenshotRegistry.Load(RegistryPath);
        var model = Model(new WorkingTreeFiles(root), registry);
        var set = new ShotSet(model, registry);
        if (!set.Deps.TryGetValue(id, out var deps)) throw new ArgumentException("unknown screenshot " + id);
        output($"{id}: {deps.Kind}, step {deps.Step}, resolved by {deps.Resolution}{(deps.RuntimeEvidence ? " + runtime evidence" : "")}");
        if (deps.Capture is { } call) output($"  capture: {call.File}:{call.Line} ({call.Method}) target {call.Target} route {call.Route}");
        output($"  primary: {string.Join(", ", deps.Primary.Select(u => u.Name))}; layout {deps.Layout ?? "-"}");
        output($"  components ({deps.Components.Count()}): {string.Join(", ", deps.Components.Select(u => u.Name).Order(StringComparer.Ordinal))}");
        output($"  types: {string.Join(", ", deps.Units.Where(u => !u.IsComponent && u.Members is null).Select(u => u.Name))}");
        output($"  members: {string.Join(", ", deps.Members)}");
        output($"  keys ({deps.Keys.Count}): {string.Join(", ", deps.Keys.Take(Has("--all") ? int.MaxValue : 40))}{(deps.Keys.Count > 40 && !Has("--all") ? " â€¦" : "")}");
        output($"  assets: {string.Join(", ", deps.Assets)}");
        foreach (var theme in config.Screenshots.Themes)
            foreach (var dir in new[] { "ltr", "rtl" })
            {
                var (rules, tokens, keyframes) = set.Fingerprinter.StyleSet(deps, theme, dir);
                output($"  style {theme}/{dir}: {rules.Count} rules, {tokens.Count} token values, {keyframes.Count} keyframes");
            }
        output($"  scripts: {string.Join(", ", set.Fingerprinter.ScriptsFor(deps).Select(b => $"{b.File}:{b.Line}"))}");
        foreach (var language in model.Languages)
            output($"  {language.Code}: fonts {string.Join(", ", set.Fingerprinter.FontsFor(deps, language.Code).SelectMany(f => f.Files).Select(Path.GetFileName))}; fingerprint {set.Fingerprint(id, language.Code, "light")} (light)");
        return 0;
    }

    private int Validate()
    {
        var registry = ScreenshotRegistry.Load(RegistryPath);
        var files = new WorkingTreeFiles(root);
        var model = Model(files, registry);
        var builder = new RegistryBuilder(config, root);
        IReadOnlyCollection<string>? branch = null;
        if (Has("--published"))
            branch = Git.Run(ImagesCheckout(), "ls-tree", "-r", "--name-only", "-z", "HEAD").Split('\0', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var videos = VideoRegistry.Load(VideoRegistryPath);
        var videoRefs = videos.Compositions.SelectMany(c => c.Scenes.SelectMany(s => s.Screenshots.Select(x => x.Id))).ToHashSet(StringComparer.Ordinal);
        var indexPath = Path.Combine(root, config.Screenshots.Index);
        var findings = RegistryValidator.Validate(registry, model, builder, File.Exists(indexPath) ? File.ReadAllText(indexPath).Replace("\r\n", "\n", StringComparison.Ordinal) : null, branch, videoRefs);
        findings.AddRange(VideoValidator.Validate(videos, registry, files, root, config));
        // The feature catalog (lossless text and database round trip, references, links, flags).
        var catalog = CatalogSet.Load(root, config);
        findings.AddRange(CatalogValidator.Validate(catalog, files));
        findings.AddRange(CatalogSync.Check(root, config, catalog));
        findings.AddRange(CatalogCoverage.UncataloguedUiIds(catalog, files, config));
        findings.AddRange(TranslationFindings(catalog, files));
        findings.AddRange(DocsFindings(catalog, files));
        foreach (var finding in findings.Where(f => f.Severity == "error")) output(finding.ToString());
        var warnings = findings.Where(f => f.Severity == "warning").ToList();
        foreach (var finding in warnings.Take(Has("--all") ? int.MaxValue : 25)) output(finding.ToString());
        if (warnings.Count > 25 && !Has("--all")) output($"â€¦ {warnings.Count - 25} more warnings (--all)");
        var errors = findings.Count(f => f.Severity == "error");
        output($"validate: {errors} error(s), {warnings.Count} warning(s); {registry.Shots.Count} screenshots, {registry.Shots.Sum(s => s.Variants.Count)} variants, {videos.Compositions.Count} video compositions");
        return errors > 0 ? 1 : 0;
    }

    /// <summary>The clone of the images repository (<c>--target</c>, default docs-site/screenshots).</summary>
    private string ImagesCheckout()
    {
        var directory = Path.GetFullPath(Value("--target") ?? Path.Combine(root, config.Screenshots.Checkout));
        return Git.IsCheckout(directory) ? directory
            : throw new ArgumentException($"{directory} is not a clone of {config.Screenshots.Repository}: npm run fetch-screenshots in docs-site/, or --target <clone>");
    }

    private int Index()
    {
        var registry = ScreenshotRegistry.Load(RegistryPath);
        var videos = VideoRegistry.Load(VideoRegistryPath);
        WriteIndexes(registry, videos, new WorkingTreeFiles(root));
        output($"written {config.Screenshots.Index} and {config.Videos.Index}");
        return 0;
    }

    /// <summary>Runtime evidence of a capture run: the test ids, classes, data attributes and texts recorded in the picture.</summary>
    private int Ingest()
    {
        var captures = Value("--captures") ?? throw new ArgumentException("--captures <work>/docs-captures");
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(captures, "manifest.json")))!.AsObject();
        var registry = ScreenshotRegistry.Load(RegistryPath);
        var model = Model(new WorkingTreeFiles(root), registry);
        var count = 0;
        foreach (var group in manifest.Select(p => p.Value!.AsObject()).Where(e => e["evidence"] is JsonObject).GroupBy(e => e["name"]!.GetValue<string>()))
        {
            if (registry.Find(group.Key) is not { } shot) continue;
            var evidence = new Evidence { CapturedAt = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };
            var keys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var entry in group)
            {
                var e = entry["evidence"]!.AsObject();
                var language = entry["language"]!.GetValue<string>();
                evidence.Variants.Add(language + "." + entry["theme"]!.GetValue<string>());
                evidence.TestIds = evidence.TestIds.Union(Strings(e["testIds"])).Order(StringComparer.Ordinal).ToList();
                evidence.UiIds = evidence.UiIds.Union(Strings(e["uiIds"])).Order(StringComparer.Ordinal).ToList();
                evidence.Classes = evidence.Classes.Union(Strings(e["classes"])).Order(StringComparer.Ordinal).ToList();
                evidence.DataAttributes = evidence.DataAttributes.Union(Strings(e["dataAttributes"])).Order(StringComparer.Ordinal).ToList();
                keys.UnionWith(model.Resx.MatchTexts(language, Strings(e["texts"])));
            }
            evidence.Keys = keys.ToList();
            shot.Evidence = evidence;
            count++;
            output($"{shot.Id}: {evidence.TestIds.Count} test ids, {evidence.Classes.Count} classes, {evidence.Keys.Count} keys from {string.Join(",", evidence.Variants)}");
        }
        if (!DryRun) registry.Save(RegistryPath);
        output($"evidence of {count} screenshot(s) {(DryRun ? "found (dry run)" : "stored")}");
        return 0;
    }

    private static IEnumerable<string> Strings(JsonNode? node) => node is JsonArray a ? a.Select(x => x!.GetValue<string>()) : [];

    /// <summary>
    /// Records the published state: the checksum of every image in the clone of the images repository and the dependency fingerprint of the commit
    /// whose sources it was generated from. Used once to take over existing images, and after importing images made outside the tool.
    /// </summary>
    private int Baseline()
    {
        var commit = Value("--commit") ?? throw new ArgumentException("--commit <rev>: the commit the published images were generated from");
        var branch = Value("--branch") ?? "HEAD";
        var images = ImagesCheckout();
        var registry = ScreenshotRegistry.Load(RegistryPath);
        using var at = new GitTreeFiles(root, commit);
        var model = Model(at, registry);
        var set = new ShotSet(model, registry);
        // --generator current: the generator's parts (capture engine, scenario data, capture calls, composition) are taken from the
        // working tree, for generator changes that are known not to change any pixel (stated in the commit that runs this).
        var generator = Value("--generator") == "current" ? new ShotSet(Model(new WorkingTreeFiles(root), registry), registry) : null;
        using var published = new GitTreeFiles(images, branch);
        var dates = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var language in registry.Languages)
            dates[language.Code] = Git.Run(images, "log", "-1", "--format=%cs", branch, "--", $"img/docs/*.{language.Code}.*").Trim();
        var recorded = 0;
        foreach (var shot in registry.Shots)
            foreach (var (key, variant) in shot.Variants)
            {
                var bytes = published.ReadBytes(variant.File);
                if (bytes is null) continue;
                var (language, theme) = RegistryBuilder.Split(key);
                variant.Sha256 = Hashing.Sha256(bytes);
                variant.Bytes = bytes.Length;
                var fingerprint = set.Deps.ContainsKey(shot.Id) ? set.Fingerprint(shot.Id, language, theme) : null;
                if (fingerprint is not null && generator is not null && generator.Deps.ContainsKey(shot.Id))
                {
                    var now = generator.Fingerprint(shot.Id, language, theme);
                    fingerprint = fingerprint with { Data = now.Data, Capture = now.Capture, Compose = now.Compose };
                }
                variant.Fingerprint = fingerprint?.ToString();
                variant.Generated = dates.GetValueOrDefault(language);
                variant.Commit = at.Revision[..12];
                variant.Status = Statuses.Valid;
                recorded++;
            }
        foreach (var shot in registry.Shots)
        {
            var first = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (key, variant) in shot.Variants)
            {
                variant.SameAs = null;
                if (variant.Sha256 is null) continue;
                if (first.TryGetValue(variant.Sha256, out var other)) variant.SameAs = other;
                else first[variant.Sha256] = key;
            }
        }
        output($"baseline: {recorded} published variants recorded with the fingerprints of {at.Revision[..12]} ({images}, {branch})");
        if (!DryRun) registry.Save(RegistryPath);
        return 0;
    }

    /// <summary>The effective configuration (defaults merged with tools/media/media.config.json), with the default file rules.</summary>
    private int Config()
    {
        var effective = JsonSerializer.SerializeToNode(config, MediaConfig.Json)!.AsObject();
        if (config.Rules.Count == 0) effective["rules"] = JsonSerializer.SerializeToNode(FileClassifier.DefaultRules, MediaConfig.Json);
        output(JsonFormat.Write(effective));
        return 0;
    }

    // ------------------------------------------------------------------ sync

    /// <summary>
    /// The one command to run after (and before committing) every change of the product: the changed files since <c>--base</c> (default
    /// <c>HEAD</c>, working tree included); every screenshot variant's and video's status against the working tree; the catalog's
    /// automatic links, feature fingerprints and flags (with reason chains) for every screenshot, video and tutorial that covers a
    /// changed feature; the gaps (<c>data-ui-id</c> without a catalog entry, changed components without a feature or without a ui id,
    /// pending translations); then the registries, the database, CATALOG.md and the indexes are written. Exit code 1 when a ui id has no
    /// catalog entry (with <c>--strict</c> also for the other catalog gaps and docs quotes; pending and stale translations only with
    /// <c>CONTEXTINDEX_STRICT_TRANSLATIONS=1</c>, the gate of the pre-public translation pass: <see cref="PendingWork"/>).
    /// </summary>
    private int Sync()
    {
        var files = new WorkingTreeFiles(root);
        var @base = Value("--base") ?? "HEAD";
        var changed = Git.ChangedFiles(root, @base, null);
        var classifier = new FileClassifier(config);
        output($"changes {@base}..working tree: {changed.Count} file(s) ({string.Join(", ", changed.Select(classifier.Classify).GroupBy(c => c.Kind).Select(g => $"{g.Count()} {g.Key}"))})");

        var registry = ScreenshotRegistry.Load(RegistryPath);
        var model = Model(files, registry);
        var shots = new ShotSet(model, registry);
        RegistryBuilder.UpdateStatus(registry, shots);
        var videos = VideoRegistry.Load(VideoRegistryPath);
        new VideoAnalyzer(files, videos, registry, model.Resx).UpdateStatus();
        PrintStatusCounts(registry);
        output("videos: " + string.Join(", ", videos.Compositions.SelectMany(c => c.Outputs.Select(o => $"{c.Id}.{o.Key} {o.Value.Status}"))));
        var newShots = model.Captures.Calls.Keys.Where(k => registry.Find(k) is null).ToList();
        if (newShots.Count > 0) output("captured but not registered (run media scan): " + string.Join(", ", newShots));

        var set = CatalogSet.Load(root, config);
        set.Screenshots = registry;
        set.Videos = videos;
        CatalogPropagation.LinkAutomatically(set, id => shots.Deps.TryGetValue(id, out var d) ? d.Keys : new SortedSet<string>());
        var settings = new SettingsIndex(files);
        var report = CatalogPropagation.Check(set, files, model.Resx, model.Languages.Select(l => l.Code).ToList(), settings,
            Git.CurrentCommit(root)?[..12], DateTime.UtcNow);
        output($"catalog: {report.Changed.Count} feature(s) changed, {report.New.Count} new, {report.Unchanged} unchanged; flags raised {report.Raised.Count}, open {set.Flags.Count}");
        ReportUnresolvedSettings(set, settings);
        foreach (var c in report.Changed.Take(Has("--all") ? int.MaxValue : 30)) output($"  changed {c.Feature}: {string.Join(", ", c.Parts)}");
        foreach (var asset in report.Raised.GroupBy(f => f.Asset).Take(Has("--all") ? int.MaxValue : 30))
            output($"  needs regeneration: {asset.Key} ({asset.Count()} feature(s); {asset.First().Chain})");

        var (strings, translationReport, quotes) = UpdateTranslations(set, files, model, shots);
        PrintTranslationReport(translationReport, set, strings);
        var (mapping, _) = UpdateDocsCoverage(set, files, strings, model.Languages, quotes);
        PrintDocsSummary(set);
        foreach (var problem in mapping.Problems) output("  error: " + problem);

        var gaps = CatalogCoverage.Find(set, files, config, changed);
        foreach (var id in gaps.UiIdsWithoutEntry) output($"  error: data-ui-id \"{id}\" has no catalog entry");
        foreach (var file in gaps.ComponentsWithoutFeature) output($"  not catalogued: {file} (no feature lists it as a source)");
        foreach (var file in gaps.ComponentsWithoutUiId) output($"  no data-ui-id yet: {file}");
        // Pending translations: keys only English has (tickets write English only; the UI shows the English text). Not an error: they are
        // translated in the pre-public translation pass (media translations export --pending), whose gate sets CONTEXTINDEX_STRICT_TRANSLATIONS=1.
        foreach (var (language, keys) in gaps.MissingTranslations)
            output($"  pending translations ({language}): {keys.Count} key(s): {string.Join(", ", keys.Take(10))}{(keys.Count > 10 ? " ..." : "")} (English is shown)");
        // Stale translations: made for an older English text (re-translate, or confirm after checking: media translations confirm).
        var stale = set.Translations.SelectMany(e => e.Stale.Keys.Select(l => (Language: l, e.Key))).GroupBy(p => p.Language).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
        foreach (var group in stale)
            output($"  stale translations ({group.Key}): {group.Count()} key(s): {string.Join(", ", group.Select(p => p.Key).Take(10))}{(group.Count() > 10 ? " ..." : "")} (media translations stale)");
        // Pending and stale translations wait for the pre-public translation pass; only its gate fails on them.
        var translationsFail = PendingWork.Strict && (gaps.MissingTranslations.Count > 0 || stale.Count > 0);
        if (gaps.MissingTranslations.Count > 0 || stale.Count > 0)
            output(translationsFail
                ? $"  error: pending or stale translations ({PendingWork.StrictVariable}=1, the pre-public gate)"
                : $"  translations: pending and stale ones are no error until the pre-public translation pass ({PendingWork.StrictVariable}=1 makes them fail)");
        var quoteFindings = DocsQuotes.Check(quotes, strings);
        foreach (var f in quoteFindings.Take(Has("--all") ? int.MaxValue : 20))
            output($"  error: docs quote {f.Quote.File}:{f.Quote.Line} of {f.Quote.Key} {f.Problem}{(f.Expected is null ? "" : $" (the {f.Quote.Language} text is \"{f.Expected}\")")}");
        if (DryRun) return gaps.UiIdsWithoutEntry.Count > 0 || translationsFail || mapping.Problems.Count > 0 ? 1 : 0;
        registry.Save(RegistryPath);
        if (File.Exists(VideoRegistryPath)) videos.Save(VideoRegistryPath);
        set.Save(root, config);
        var failing = gaps.UiIdsWithoutEntry.Count > 0 || mapping.Problems.Count > 0
                      || Has("--strict") && (gaps.ComponentsWithoutFeature.Count > 0 || gaps.ComponentsWithoutUiId.Count > 0 || quoteFindings.Count > 0)
                      || translationsFail;
        output(failing ? "sync: gaps to fix (see above)" : "sync: done");
        return failing ? 1 : 0;
    }

    /// <summary>The translation catalog's findings: structure and references, the state against the resource files, the keyed docs quotes.</summary>
    private IEnumerable<Finding> TranslationFindings(CatalogSet set, IRepoFiles files)
    {
        var strings = new ResourceStrings(files, config, LanguageCatalog.Discover(files, config));
        return TranslationCatalog.Validate(set).Concat(TranslationCatalog.Check(set, strings, DocsQuotes.Scan(files, config.Translations, strings.Languages)));
    }

    /// <summary>Settings keys of the catalog that name no definition: their changes cannot be detected (a renamed property, a typo).</summary>
    private void ReportUnresolvedSettings(CatalogSet set, SettingsIndex settings)
    {
        var unresolved = settings.Unresolved(set.Features.SelectMany(f => f.Settings));
        if (unresolved.Count > 0)
            output($"  warning: {unresolved.Count} settings key(s) without a definition in src/: {string.Join(", ", unresolved.Take(Has("--all") ? int.MaxValue : 10))}{(unresolved.Count > 10 && !Has("--all") ? " ..." : "")}");
    }

    // ------------------------------------------------------------------ catalog

    private string DatabasePath => Path.GetFullPath(Value("--db") ?? Path.Combine(root, config.Catalog.Database));

    private int Catalog()
    {
        var sub = args.SkipWhile(a => a != "catalog").Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? "validate";
        if (sub == "view") return CatalogView();
        var argument = args.SkipWhile(a => a != sub).Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        var set = CatalogSet.Load(root, config);
        var files = new WorkingTreeFiles(root);
        switch (sub)
        {
            case "build":
            {
                // Also the way back after a merge conflict: resolve the text (JSONL, registries), then build the database from it.
                if (Value("--db") is not null)
                {
                    CatalogSync.Build(DatabasePath, set);
                    output($"built {Rel(DatabasePath)}");
                }
                output($"{set.Features.Count} features, {set.Assets().Count()} assets, {set.AllLinks().Count()} links, {set.Flags.Count} flags");
                return 0;
            }
            case "export":
            {
                if (!File.Exists(DatabasePath)) throw new InvalidOperationException($"{Rel(DatabasePath)} does not exist: run catalog build");
                var exported = CatalogSync.Read(DatabasePath) ?? throw new InvalidOperationException($"{Rel(DatabasePath)} cannot be read");
                if (DryRun)
                {
                    output("export (dry run): " + string.Join(", ", exported.Texts().Keys));
                    return 0;
                }
                exported.Save(root, config);
                exported.Screenshots.Save(RegistryPath);
                exported.Videos.Save(VideoRegistryPath);
                output($"exported {Rel(DatabasePath)} to {config.Catalog.Directory} and the registries");
                return 0;
            }
            case "validate":
            {
                var committed = Path.Combine(root, config.Catalog.Directory, CatalogSet.FeaturesFile);
                var findings = CatalogValidator.Validate(set, files, File.Exists(committed) ? File.ReadAllText(committed).Replace("\r\n", "\n", StringComparison.Ordinal) : null);
                findings.AddRange(CatalogSync.Check(root, config, set));
                findings.AddRange(TranslationFindings(set, files));
                findings.AddRange(DocsFindings(set, files));
                foreach (var f in findings.Take(Has("--all") ? int.MaxValue : 60)) output(f.ToString());
                output($"catalog validate: {findings.Count(f => f.Severity == "error")} error(s), {findings.Count(f => f.Severity == "warning")} warning(s); {set.Features.Count} features, {set.Tutorials.Count} tutorials");
                return findings.Any(f => f.Severity == "error") ? 1 : 0;
            }
            case "import-features":
            {
                var path = Path.GetFullPath(argument ?? throw new ArgumentException("catalog import-features <features.jsonl>"));
                var imported = CatalogText.ReadLines(File.ReadAllText(path), Path.GetFileName(path)).Select(CatalogText.ToFeature).ToList();
                var next = CatalogSet.Load(root, config);
                next.Features = imported;
                var findings = CatalogValidator.Validate(next, files);
                foreach (var f in findings.Take(Has("--all") ? int.MaxValue : 60)) output(f.ToString());
                var errors = findings.Count(f => f.Severity == "error");
                output($"import: {imported.Count} features ({string.Join(", ", imported.GroupBy(f => f.Kind).Select(g => $"{g.Count()} {g.Key}"))}), {errors} error(s)");
                if (errors > 0 || DryRun) return errors > 0 ? 1 : 0;
                next.Save(root, config);
                output($"written {config.Catalog.Directory}{CatalogSet.FeaturesFile} (canonical form)");
                return 0;
            }
            case "import-tutorials":
            {
                // The tutorial plan (tutorials.jsonl: id, title, covers, status, steps â€¦; further fields are kept). Replaces the tutorials.
                var path = Path.GetFullPath(argument ?? throw new ArgumentException("catalog import-tutorials <tutorials.jsonl>"));
                var imported = CatalogText.ReadLines(File.ReadAllText(path), Path.GetFileName(path)).Select(CatalogText.ToTutorial).ToList();
                var next = CatalogSet.Load(root, config);
                // A tutorial that is already made keeps its video composition and recording commit.
                imported = imported.Select(t => next.Tutorials.FirstOrDefault(o => o.Id == t.Id) is { } old
                    ? t with { Composition = t.Composition ?? old.Composition, RecordedCommit = t.RecordedCommit ?? old.RecordedCommit, Languages = t.Languages.Count > 0 ? t.Languages : old.Languages }
                    : t).ToList();
                next.Tutorials = imported;
                var findings = CatalogValidator.Validate(next, files);
                foreach (var f in findings.Take(Has("--all") ? int.MaxValue : 60)) output(f.ToString());
                var errors = findings.Count(f => f.Severity == "error");
                output($"import: {imported.Count} tutorials ({string.Join(", ", imported.GroupBy(t => t.Status).Select(g => $"{g.Count()} {g.Key}"))}), "
                       + $"{imported.SelectMany(t => t.Features).Distinct().Count()} features covered, {errors} error(s)");
                if (errors > 0 || DryRun) return errors > 0 ? 1 : 0;
                next.Save(root, config);
                output($"written {config.Catalog.Directory}{CatalogSet.TutorialsFile} (canonical form)");
                return 0;
            }
            case "link":
            {
                var before = set.Links.Count(l => l.Origin == "auto");
                // The resource keys of every screenshot (runtime evidence where recorded, else the static set) link it to features.
                var shots = new ShotSet(Model(files, set.Screenshots), set.Screenshots);
                CatalogPropagation.LinkAutomatically(set, id => shots.Deps.TryGetValue(id, out var d) ? d.Keys : new SortedSet<string>());
                output($"automatic links: {before} before, {set.Links.Count(l => l.Origin == "auto")} now; manual: {set.Links.Count(l => l.Origin == "manual")}");
                if (!DryRun) set.Save(root, config);
                return 0;
            }
            case "check":
            {
                var languages = LanguageCatalog.Discover(files, config);
                var settings = new SettingsIndex(files);
                var report = CatalogPropagation.Check(set, files, new ResxIndex(files, config, languages), languages.Select(l => l.Code).ToList(), settings,
                    Git.CurrentCommit(root)?[..12], DateTime.UtcNow);
                output($"features: {report.Changed.Count} changed, {report.New.Count} new (fingerprint recorded), {report.Unchanged} unchanged");
                ReportUnresolvedSettings(set, settings);
                foreach (var c in report.Changed) output($"  changed {c.Feature}: {string.Join(", ", c.Parts)}");
                output($"flags raised: {report.Raised.Count}; open flags: {set.Flags.Count}");
                foreach (var f in report.Raised.Take(Has("--all") ? int.MaxValue : 40)) output($"  {f.Asset}: {f.Chain}");
                if (!DryRun) set.Save(root, config);
                return 0;
            }
            case "confirm":
            {
                var asset = argument ?? throw new ArgumentException("catalog confirm <asset> [--feature id]");
                var removed = CatalogPropagation.Confirm(set, asset, Value("--feature"));
                output($"{asset}: {removed} flag(s) cleared");
                if (!DryRun) set.Save(root, config);
                return 0;
            }
            case "coverage":
            case "query":
            {
                using var connection = CatalogStore.Open(null);
                CatalogStore.Build(connection, set);
                var sql = sub == "query" ? argument ?? throw new ArgumentException("catalog query \"SELECT ...\"")
                    : Value("--type") is { } type ? $"SELECT id, kind, title FROM feature_coverage WHERE {type}s = 0 ORDER BY id"
                    : "SELECT id, kind, screenshots, videos, tutorials FROM feature_coverage ORDER BY id";
                var (columns, rows) = CatalogStore.Select(connection, sql);
                output(string.Join("\t", columns));
                foreach (var row in rows) output(string.Join("\t", row.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture))));
                output($"({rows.Count} rows)");
                return 0;
            }
            default:
                return Help();
        }
    }

    // ------------------------------------------------------------------ videos

    private void PrintVideoImpact(ScreenshotRegistry registry, IReadOnlyList<string> changed, ImpactReport report, string @base, string? head)
    {
        var videos = VideoRegistry.Load(VideoRegistryPath);
        if (videos.Compositions.Count == 0) return;
        var files = new WorkingTreeFiles(root);
        IReadOnlyDictionary<string, IReadOnlySet<string>>? keys = null;
        if (changed.Any(f => f.StartsWith(config.Web.Resources, StringComparison.Ordinal)))
        {
            using var before = new GitTreeFiles(root, @base);
            IRepoFiles after = head is null ? files : new GitTreeFiles(root, head);
            var languages = LanguageCatalog.Discover(files, config);
            keys = ResxIndex.ChangedKeys(new ResxIndex(before, config, languages), new ResxIndex(after, config, languages), languages.Select(l => l.Code));
        }
        var analyzer = new VideoAnalyzer(files, videos, registry, null);
        var impacts = analyzer.Affected(changed, report.Variants.Select(v => (v.Id, v.Key)), keys);
        output($"videos affected: {impacts.Count} output(s)");
        foreach (var impact in impacts) output($"  {impact.Composition}.{impact.Language}: {string.Join("; ", impact.Reasons.Take(5))}");
    }

    private string? Value(string name)
    {
        var i = System.Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private bool Has(string name) => args.Contains(name);

    private List<string>? List(string name) =>
        Value(name)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private string Rel(string path) => RepoPaths.Normalize(Path.GetRelativePath(root, path));

    private static void WriteText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "ContextIndex.sln"))) return dir.FullName;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "ContextIndex.sln"))) return dir.FullName;
        throw new InvalidOperationException("repository root (ContextIndex.sln) not found; pass --repo <dir>");
    }
}
