// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;

namespace ContextIndex.Media.Videos;

/// <summary>Writes <c>VIDEO_INDEX.md</c> from the video registry (never edited by hand).</summary>
public static class VideoIndexWriter
{
    public static string Write(VideoRegistry registry, Func<VideoComposition, IReadOnlyList<string>> sources)
    {
        var b = new StringBuilder();
        b.AppendLine("# Video index");
        b.AppendLine();
        b.AppendLine("<!-- Generated from videos.registry.json by `dotnet run --project tools/media/ContextIndex.Media -- index`. Do not edit. -->");
        b.AppendLine();
        var outputs = registry.Compositions.SelectMany(c => c.Outputs.Values).ToList();
        b.AppendLine($"{registry.Compositions.Count} compositions in {registry.Projects.Count} project(s), {outputs.Count} language outputs "
                     + $"({outputs.Count(o => o.Status == "valid")} valid, {outputs.Count(o => o.Status == "outdated")} outdated, {outputs.Count(o => o.Status == "missing")} missing).");
        b.AppendLine();
        foreach (var p in registry.Projects)
            b.AppendLine($"- Project `{p.Id}`: renderer `{p.Renderer}` {p.Version}, `{p.Path}` (entry `{p.Entry}`). {p.Licence}");
        b.AppendLine();
        b.AppendLine("| Id | Title | Kind | Languages | Size | Duration | Screenshots | Recreated components | Outputs |");
        b.AppendLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var c in registry.Compositions)
        {
            var shots = c.Scenes.SelectMany(s => s.Screenshots.Select(x => x.Id)).Distinct().ToList();
            var recreated = c.Scenes.SelectMany(s => s.Components.Where(x => x.Recreated).Select(x => x.Name)).Distinct().ToList();
            b.AppendLine($"| `{c.Id}` | {c.Title} | {c.Kind} | {string.Join(", ", c.Languages)} | {c.Width}×{c.Height} @ {c.Fps} | {c.DurationSeconds:0.#} s | "
                         + $"{(shots.Count == 0 ? "–" : string.Join(", ", shots.Select(s => $"`{s}`")))} | {(recreated.Count == 0 ? "–" : string.Join(", ", recreated))} | "
                         + string.Join(", ", c.Outputs.Select(o => $"{o.Key}: {o.Value.Status}")) + " |");
        }
        foreach (var c in registry.Compositions)
        {
            b.AppendLine();
            b.AppendLine($"## {c.Id}: {c.Title}");
            b.AppendLine();
            b.AppendLine(c.Description);
            b.AppendLine();
            b.AppendLine($"- Composition `{c.CompositionId}` of project `{c.Project}`, entry `{c.Source}`, inputs in `{c.PublicDir}`.");
            b.AppendLine($"- Render: {c.Render.Codec} CRF {c.Render.Crf}{(c.Render.MuxAudio is null ? "" : $", voice `{c.Render.MuxAudio}` muxed after a muted render")}; output `{c.Render.Output}`.");
            b.AppendLine($"- Source files ({sources(c).Count}): {string.Join(", ", sources(c).Select(s => $"`{s}`"))}.");
            if (c.Keys.Count > 0) b.AppendLine($"- UI strings: {string.Join(", ", c.Keys.Select(k => $"`{k}`"))}.");
            if (c.Narration is { } n) b.AppendLine($"- Narration: {n.Voice}; text {string.Join(", ", n.Text.Select(t => $"`{t}`"))}{(n.Reference is null ? "" : "; " + n.Reference)}.");
            if (c.Notes is not null) b.AppendLine($"- Notes: {c.Notes}");
            b.AppendLine();
            b.AppendLine("| Scene | Screenshots | Footage / audio | Components |");
            b.AppendLine("|---|---|---|---|");
            foreach (var s in c.Scenes)
                b.AppendLine($"| {s.Id}: {s.Title} | {string.Join(", ", s.Screenshots.Select(x => $"`{x.Id}` ({x.Variant}, {x.Use})"))} | "
                             + $"{string.Join(", ", s.Footage.Concat(s.Audio).Select(x => $"`{x}`"))} | "
                             + string.Join(", ", s.Components.Select(x => x.Recreated ? x.Name + " (recreated)" : x.Name)) + " |");
            b.AppendLine();
            b.AppendLine("| Language | File | Status | SHA-256 | Rendered | Location |");
            b.AppendLine("|---|---|---|---|---|---|");
            foreach (var (language, o) in c.Outputs)
                b.AppendLine($"| {language} | `{o.File}` | {o.Status}{(o.Reason is null ? "" : $" ({o.Reason})")} | {(o.Sha256 is null ? "–" : $"`{o.Sha256[..12]}…`")} | {o.Rendered ?? "–"} | {o.Location ?? "–"} |");
        }
        return b.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
