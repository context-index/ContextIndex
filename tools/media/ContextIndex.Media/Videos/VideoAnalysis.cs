// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;

namespace ContextIndex.Media.Videos;

/// <summary>The local import closure of a TypeScript/JavaScript entry file (relative imports, JSON included; packages are not followed).</summary>
public static partial class ImportGraph
{
    public static IReadOnlyList<string> Closure(IRepoFiles files, string entry)
    {
        var seen = new SortedSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>([entry]);
        while (queue.Count > 0)
        {
            var file = queue.Dequeue();
            if (!seen.Add(file)) continue;
            if (files.ReadText(file) is not { } text) continue;
            var folder = file.Contains('/') ? file[..file.LastIndexOf('/')] : "";
            foreach (Match m in Import().Matches(text))
            {
                var spec = m.Groups["s"].Value;
                if (!spec.StartsWith('.')) continue;
                if (Resolve(files, Combine(folder, spec)) is { } resolved) queue.Enqueue(resolved);
            }
        }
        return seen.ToList();
    }

    /// <summary>The static files the sources reference (<c>staticFile('shots/x.webp')</c>).</summary>
    public static IReadOnlySet<string> StaticFiles(IRepoFiles files, IEnumerable<string> sources)
    {
        var result = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in sources)
            foreach (Match m in StaticFile().Matches(files.ReadText(file) ?? "")) result.Add(m.Groups[1].Value);
        return result;
    }

    private static string? Resolve(IRepoFiles files, string path)
    {
        foreach (var candidate in new[] { path, path + ".ts", path + ".tsx", path + ".js", path + ".mjs", path + ".json", path + "/index.ts", path + "/index.tsx" })
            if (files.Exists(candidate)) return candidate;
        return null;
    }

    private static string Combine(string folder, string relative)
    {
        var parts = (folder.Length > 0 ? folder.Split('/') : []).ToList();
        foreach (var segment in relative.Split('/'))
        {
            if (segment == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (segment != "." && segment.Length > 0) parts.Add(segment);
        }
        return string.Join('/', parts);
    }

    [GeneratedRegex(@"(?:import\s+(?:[^'""]*?\s+from\s+)?|export\s+[^'""]*?\s+from\s+|import\(\s*|require\(\s*)['""](?<s>[^'""]+)['""]")]
    private static partial Regex Import();

    [GeneratedRegex(@"staticFile\(\s*['""`]([^'""`$]+)['""`]")]
    private static partial Regex StaticFile();
}

/// <summary>The fingerprint of a rendered video: source, inputs (per language), recreated UI, render settings.</summary>
public sealed record VideoFingerprint(string Source, string Inputs, string Ui, string Render)
{
    public override string ToString() => string.Join('.', Source, Inputs, Ui, Render);

    public static VideoFingerprint? Parse(string? value) => value?.Split('.') is { Length: 4 } p ? new(p[0], p[1], p[2], p[3]) : null;

    public IReadOnlyList<string> ChangedParts(VideoFingerprint? other)
    {
        if (other is null) return ["source", "inputs", "ui", "render"];
        var changed = new List<string>();
        if (Source != other.Source) changed.Add("source");
        if (Inputs != other.Inputs) changed.Add("inputs");
        if (Ui != other.Ui) changed.Add("ui");
        if (Render != other.Render) changed.Add("render");
        return changed;
    }
}

public sealed record VideoImpact(string Composition, string Language, IReadOnlyList<string> Reasons);

/// <summary>
/// Dependency tracking of the videos: a composition's source is the import closure of its entry file (other compositions' files, and
/// files that only register compositions, do not count); its inputs are the binary inputs' checksums, the checksums and fingerprints of
/// the screenshot variants its scenes use and the values of its UI strings in the language; its UI part the source files of the
/// components it recreates. A changed screenshot therefore marks only the videos (and languages) that use it outdated, a changed
/// composition source only that composition, and nothing in a video project ever marks a screenshot outdated.
/// </summary>
public sealed class VideoAnalyzer(IRepoFiles files, VideoRegistry videos, ScreenshotRegistry screenshots, ResxIndex? resx)
{
    public IReadOnlyList<string> SourceFiles(VideoComposition composition)
    {
        var project = videos.Project(composition.Project);
        var closure = ImportGraph.Closure(files, composition.Source).ToList();
        if (project is not null)
            closure.AddRange(project.SharedFiles.Select(f => project.Path + f).Where(files.Exists));
        return closure.Distinct().Order(StringComparer.Ordinal).ToList();
    }

    /// <param name="uiFiles">The state the recorded or recreated UI is taken from (default: the analyzer's files).</param>
    public VideoFingerprint Fingerprint(VideoComposition composition, string language, IRepoFiles? uiFiles = null)
    {
        var source = Hashing.Combine(SourceFiles(composition).Select(f => KeyValuePair.Create(f, Hashing.Sha256(files.ReadText(f) ?? ""))));
        var inputs = new List<KeyValuePair<string, string>>();
        foreach (var input in composition.Inputs)
        {
            var sha = input.Sha256ByLanguage?.GetValueOrDefault(language) ?? input.Sha256 ?? "unknown";
            inputs.Add(KeyValuePair.Create("input:" + input.Path, sha));
        }
        foreach (var (id, variant) in ScreenshotRefs(composition, language))
        {
            var entry = screenshots.Find(id)?.Variants.GetValueOrDefault(variant);
            inputs.Add(KeyValuePair.Create($"shot:{id}:{variant}", (entry?.Sha256 ?? "missing") + "/" + (entry?.Fingerprint ?? "")));
        }
        if (resx is not null && composition.Keys.Count > 0) inputs.Add(KeyValuePair.Create("strings", resx.HashOf(language, composition.Keys)));
        var ui = Hashing.Combine(UiFiles(composition)
            .Select(f => KeyValuePair.Create(f, Hashing.Sha256((uiFiles ?? files).ReadText(f) ?? "missing"))));
        var render = Hashing.Short(JsonSerializer.Serialize(composition.Render, VideoRegistry.Json) + $"{composition.Width}x{composition.Height}@{composition.Fps}");
        return new VideoFingerprint(source, Hashing.Combine(inputs), ui, render);
    }

    /// <summary>
    /// UI sources the video depends on directly: components it recreates (drawn in the video) or shows in recorded footage. Components
    /// shown through screenshots are tracked through the screenshots and list no files here.
    /// </summary>
    public static IEnumerable<string> UiFiles(VideoComposition composition) =>
        composition.Scenes.SelectMany(s => s.Components).SelectMany(c => c.Files).Distinct();

    /// <summary>The screenshot variants a composition uses in a language.</summary>
    public static IEnumerable<(string Id, string Variant)> ScreenshotRefs(VideoComposition composition, string language) =>
        composition.Scenes.SelectMany(s => s.Screenshots).Select(s => (s.Id, s.Variant.Replace("{lang}", language, StringComparison.Ordinal))).Distinct();

    /// <summary>Recomputes the status of every output: missing, outdated (changed parts), blocked by an outdated screenshot, valid.</summary>
    public void UpdateStatus()
    {
        foreach (var composition in videos.Compositions)
            foreach (var language in composition.Languages)
            {
                if (!composition.Outputs.TryGetValue(language, out var output))
                    composition.Outputs[language] = output = new VideoOutput { File = composition.Render.Output.Replace("{lang}", language, StringComparison.Ordinal) };
                var blocked = ScreenshotRefs(composition, language)
                    .Where(r => screenshots.Find(r.Id)?.Variants.GetValueOrDefault(r.Variant) is not { Status: Statuses.Valid })
                    .Select(r => r.Id + " " + r.Variant).ToList();
                if (output.Sha256 is null)
                {
                    output.Status = Statuses.Missing;
                    output.Reason = "not rendered yet" + (blocked.Count > 0 ? "; screenshots not valid: " + string.Join(", ", blocked) : "");
                    continue;
                }
                var changed = Fingerprint(composition, language).ChangedParts(VideoFingerprint.Parse(output.Fingerprint));
                output.Status = changed.Count == 0 && blocked.Count == 0 ? Statuses.Valid : Statuses.Outdated;
                output.Reason = changed.Count == 0 && blocked.Count == 0 ? null
                    : string.Join("; ", new[] { changed.Count > 0 ? "changed: " + string.Join(", ", changed) : null, blocked.Count > 0 ? "screenshots not valid: " + string.Join(", ", blocked) : null }.OfType<string>());
            }
    }

    /// <summary>The video outputs a change affects: changed source files, changed screenshot variants, changed strings.</summary>
    public IReadOnlyList<VideoImpact> Affected(IReadOnlyCollection<string> changedFiles, IEnumerable<(string Id, string Variant)> changedShots,
        IReadOnlyDictionary<string, IReadOnlySet<string>>? changedKeys)
    {
        var shots = changedShots.ToHashSet();
        var result = new List<VideoImpact>();
        foreach (var composition in videos.Compositions)
        {
            var project = videos.Project(composition.Project);
            var sources = SourceFiles(composition).ToHashSet(StringComparer.Ordinal);
            var recreated = UiFiles(composition).ToHashSet(StringComparer.Ordinal);
            var publicDir = project is null ? null : project.Path + composition.PublicDir;
            foreach (var language in composition.Languages)
            {
                var reasons = new List<string>();
                reasons.AddRange(changedFiles.Where(sources.Contains).Select(f => "source " + f));
                reasons.AddRange(changedFiles.Where(recreated.Contains).Select(f => "UI shown or recreated " + f));
                if (publicDir is not null) reasons.AddRange(changedFiles.Where(f => f.StartsWith(publicDir, StringComparison.Ordinal)).Select(f => "input " + f));
                reasons.AddRange(ScreenshotRefs(composition, language).Where(shots.Contains).Select(r => $"screenshot {r.Id} {r.Variant}"));
                if (changedKeys?.GetValueOrDefault(language) is { } keys && composition.Keys.Any(keys.Contains))
                    reasons.Add("strings " + string.Join(", ", composition.Keys.Where(keys.Contains)));
                if (reasons.Count > 0) result.Add(new VideoImpact(composition.Id, language, reasons));
            }
        }
        return result;
    }
}
