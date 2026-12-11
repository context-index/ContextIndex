// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;

namespace ContextIndex.Media.Videos;

/// <summary>Consistency checks of the video registry against the repository, the screenshot registry and the assets branch.</summary>
public static class VideoValidator
{
    public static List<Finding> Validate(VideoRegistry videos, ScreenshotRegistry screenshots, IRepoFiles files, string repositoryRoot, MediaConfig config)
    {
        var findings = new List<Finding>();
        void Error(string m) => findings.Add(new("error", m));
        void Warn(string m) => findings.Add(new("warning", m));
        foreach (var group in videos.Compositions.GroupBy(c => c.Id).Where(g => g.Count() > 1)) Error($"duplicate video composition id {group.Key}");
        foreach (var group in videos.Compositions.GroupBy(c => (c.Project, c.CompositionId)).Where(g => g.Count() > 1)) Error($"two registry entries render {group.Key.Project}/{group.Key.CompositionId}");
        var languages = LanguageCatalog.Discover(files, config).Select(l => l.Code).ToHashSet(StringComparer.Ordinal);
        var resx = new Lazy<ResxIndex>(() => new ResxIndex(files, config, LanguageCatalog.Discover(files, config)));
        HashSet<string>? branch = Git.TryRun(repositoryRoot, out var listing, "ls-tree", "-r", "--name-only", "-z", config.Videos.AssetsBranch)
            ? listing.Split('\0', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal) : null;
        if (branch is null && videos.Compositions.Any(c => c.Inputs.Any(i => i.Source == "assets-branch"))) Warn($"branch {config.Videos.AssetsBranch} is not available locally: the binary inputs are not checked");
        foreach (var p in videos.Projects)
        {
            try { VideoRenderers.For(p); }
            catch (InvalidOperationException ex) { Error(ex.Message); }
            if (!files.Exists(p.Path + p.Entry)) Error($"project {p.Id}: entry {p.Path}{p.Entry} does not exist");
        }
        foreach (var c in videos.Compositions)
        {
            if (videos.Project(c.Project) is not { } project) { Error($"{c.Id}: unknown project {c.Project}"); continue; }
            if (!files.Exists(c.Source)) Error($"{c.Id}: source {c.Source} does not exist");
            if (!c.Source.StartsWith(project.Path, StringComparison.Ordinal)) Error($"{c.Id}: source {c.Source} is outside its project {project.Path}");
            foreach (var language in c.Languages.Where(l => !languages.Contains(l))) Error($"{c.Id}: language {language} is not a UI language");
            if (c.Width <= 0 || c.Height <= 0 || c.Fps <= 0) Error($"{c.Id}: size and frame rate must be set");
            foreach (var shot in c.Scenes.SelectMany(s => s.Screenshots))
            {
                if (screenshots.Find(shot.Id) is not { } entry) { Error($"{c.Id}: unknown screenshot {shot.Id}"); continue; }
                foreach (var language in c.Languages)
                    if (!entry.Variants.ContainsKey(shot.Variant.Replace("{lang}", language, StringComparison.Ordinal)))
                        Error($"{c.Id}: screenshot {shot.Id} has no variant {shot.Variant.Replace("{lang}", language, StringComparison.Ordinal)}");
            }
            foreach (var file in c.Scenes.SelectMany(s => s.Components).SelectMany(x => x.Files).Distinct().Where(f => !files.Exists(f)))
                Error($"{c.Id}: recreated component file {file} does not exist");
            foreach (var key in c.Keys.Where(k => !resx.Value.Keys.Contains(k)))
                Error($"{c.Id}: UI string {key} does not exist");
            foreach (var input in c.Inputs)
            {
                if (input.Source == "assets-branch" && branch is not null)
                {
                    var path = input.From ?? $"{c.Id}/{input.Path}";
                    if (!path.Contains("{lang}", StringComparison.Ordinal) && !branch.Contains(path)) Error($"{c.Id}: input {path} is not on {config.Videos.AssetsBranch}");
                }
                if (input.Source == "repository" && input.From is { } from && !files.Exists(from)) Error($"{c.Id}: input source {from} does not exist");
                if (input.Sha256 is null && input.Sha256ByLanguage is null && input.Source != "generated") Warn($"{c.Id}: input {input.Path} has no checksum");
            }
            foreach (var (language, output) in c.Outputs)
            {
                if (!c.Languages.Contains(language)) Error($"{c.Id}: output for {language}, which is not a language of the composition");
                if (output.Sha256 is not null && output.Fingerprint is null) Error($"{c.Id}.{language}: rendered output without a fingerprint");
            }
        }
        var indexPath = Path.Combine(repositoryRoot, config.Videos.Index);
        if (videos.Compositions.Count > 0 && File.Exists(indexPath))
        {
            var analyzer = new VideoAnalyzer(files, videos, screenshots, null);
            if (File.ReadAllText(indexPath).Replace("\r\n", "\n", StringComparison.Ordinal) != VideoIndexWriter.Write(videos, analyzer.SourceFiles))
                Error("VIDEO_INDEX.md is not up to date: run index");
        }
        return findings;
    }
}
