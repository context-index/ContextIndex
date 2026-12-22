// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;

namespace ContextIndex.Media.Screenshots;

/// <summary>Writes <c>SCREENSHOT_INDEX.md</c> from the registry (never edited by hand).</summary>
public static class ScreenshotIndexWriter
{
    public static string Write(ScreenshotRegistry registry)
    {
        var b = new StringBuilder();
        var variants = registry.Shots.SelectMany(s => s.Variants.Values).ToList();
        int Count(string status) => variants.Count(v => v.Status == status);
        b.AppendLine("# Screenshot index");
        b.AppendLine();
        b.AppendLine("<!-- Generated from screenshots.registry.json by `dotnet run --project tools/media/ContextIndex.Media -- index`. Do not edit. -->");
        b.AppendLine();
        b.AppendLine($"{registry.Shots.Count} screenshots, {variants.Count} variants ({registry.Languages.Count} languages: "
                     + string.Join(", ", registry.Languages.Select(l => l.Direction == "rtl" ? l.Code + " (RTL)" : l.Code))
                     + $"; themes: {string.Join(", ", registry.DefaultThemes ?? registry.Themes)}"
                     + (registry.DefaultThemes is { } defaults && registry.Themes.Except(defaults).Any() ? $", {string.Join(", ", registry.Themes.Except(defaults))} on the pages that need it" : "")
                     + $"). Images: repository `{registry.Storage.Repository}`, branch `{registry.Storage.Branch}`, `{registry.Storage.Pattern}`; "
                     + $"metadata: `{registry.Storage.Metadata}`. Sources scanned at `{registry.ScannedAt?[..Math.Min(8, registry.ScannedAt.Length)] ?? "?"}`.");
        b.AppendLine();
        b.AppendLine($"| Status | Variants |");
        b.AppendLine("|---|---|");
        foreach (var status in new[] { Statuses.Valid, Statuses.Outdated, Statuses.Missing, Statuses.Failed })
            b.AppendLine($"| {status} | {Count(status)} |");
        b.AppendLine();
        b.AppendLine("How to read this: every screenshot has a stable id `<area>/<name>` (the site's `<Screenshot name>` and the image file stem). "
                     + "*Primary* are the components the capture target resolves to; *in picture* counts every component rendered in it, shared ones "
                     + "included. A change to any of them, to the style rules and design tokens they use, or to their strings in a language, marks "
                     + "exactly the affected variants outdated (`media status`, `media affected`). Details per screenshot: `media deps <id>`.");
        b.AppendLine();

        b.AppendLine("## Screenshots by area");
        foreach (var area in registry.Shots.GroupBy(s => s.Area).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            b.AppendLine();
            b.AppendLine($"### {area.Key}");
            b.AppendLine();
            b.AppendLine("| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |");
            b.AppendLine("|---|---|---|---|---|---|---|---|---|");
            foreach (var s in area.OrderBy(s => s.Id, StringComparer.Ordinal))
            {
                var valid = s.Variants.Values.Count(v => v.Status == Statuses.Valid);
                var docs = string.Join(", ", s.Docs.Select(d => d.Replace("docs-site/docs/", "", StringComparison.Ordinal)));
                var primary = s.Components.Primary.Count > 4 ? string.Join(", ", s.Components.Primary.Take(4)) + $" +{s.Components.Primary.Count - 4}" : string.Join(", ", s.Components.Primary);
                b.AppendLine($"| `{s.Id}` | {s.Kind} | {Code(s.Route)} | {Escape(primary)}{(s.SelectorKind is "unresolved" ? " (unresolved)" : "")} | {s.Components.All.Count} | "
                             + $"{s.Dependencies.ResourceKeys} | {s.Step} | {valid}/{s.Variants.Count} | {Escape(docs)} |");
            }
        }

        b.AppendLine();
        b.AppendLine("## Screenshots by component");
        b.AppendLine();
        b.AppendLine("Components that a screenshot shows as its subject (primary), with the screenshots.");
        b.AppendLine();
        b.AppendLine("| Component | Screenshots |");
        b.AppendLine("|---|---|");
        foreach (var group in registry.Shots.SelectMany(s => s.Components.Primary.Select(c => (c, s.Id))).GroupBy(p => p.c).OrderBy(g => g.Key, StringComparer.Ordinal))
            b.AppendLine($"| {Escape(group.Key)} | {string.Join(", ", group.Select(p => $"`{p.Id}`").Distinct())} |");

        b.AppendLine();
        b.AppendLine("## Shared components");
        b.AppendLine();
        b.AppendLine("Components rendered in many screenshots: a change to one of them propagates to all of these (the number of screenshots).");
        b.AppendLine();
        b.AppendLine("| Component | Screenshots |");
        b.AppendLine("|---|---|");
        foreach (var group in registry.Shots.SelectMany(s => s.Components.All.Select(c => (c, s.Id))).GroupBy(p => p.c)
                     .Where(g => g.Count() >= 10).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
            b.AppendLine($"| {Escape(group.Key)} | {group.Count()} |");

        var outdated = registry.Shots.SelectMany(s => s.Variants.Where(v => v.Value.Status != Statuses.Valid).Select(v => (s.Id, v.Key, v.Value))).ToList();
        if (outdated.Count > 0)
        {
            b.AppendLine();
            b.AppendLine("## Not valid");
            b.AppendLine();
            b.AppendLine("| Screenshot | Variants | Status | Reason |");
            b.AppendLine("|---|---|---|---|");
            foreach (var group in outdated.GroupBy(o => (o.Id, o.Value.Status, o.Value.Reason)).OrderBy(g => g.Key.Id, StringComparer.Ordinal))
            {
                var keys = group.Select(g => g.Key).ToList();
                var shown = keys.Count == registry.Languages.Count * (registry.DefaultThemes ?? registry.Themes).Count
                            && keys.All(k => (registry.DefaultThemes ?? registry.Themes).Contains(RegistryBuilder.Split(k).Theme)) ? "all" : string.Join(", ", keys);
                b.AppendLine($"| `{group.Key.Id}` | {shown} | {group.Key.Status} | {Escape(group.Key.Reason ?? "")} |");
            }
        }
        return b.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static string Code(string? value) => string.IsNullOrEmpty(value) ? "" : $"`{value.Replace("|", "\\|", StringComparison.Ordinal)}`";

    private static string Escape(string value) => value.Replace("|", "\\|", StringComparison.Ordinal);
}
