// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Media.Screenshots;

namespace ContextIndex.Media.Changes;

/// <summary>One screenshot variant that a change affects, with the fingerprint parts that changed and the changed files behind them.</summary>
public sealed record AffectedVariant(string Id, string Language, string Theme, IReadOnlyList<string> Parts, string Action, IReadOnlyList<string> Files, string Reason)
{
    public string Key => Language + "." + Theme;
}

public sealed class ImpactReport
{
    public required IReadOnlyList<FileClass> ChangedFiles { get; init; }
    public List<AffectedVariant> Variants { get; } = [];
    /// <summary>Screenshots captured in the new state that are not in the registry yet.</summary>
    public List<string> NewShots { get; } = [];
    /// <summary>Screenshots of the registry that are no longer captured (their images are obsolete).</summary>
    public List<string> RemovedShots { get; } = [];
    /// <summary>Changed files that cannot be mapped (kind <c>global</c>), which made every variant affected.</summary>
    public List<FileClass> Conservative { get; } = [];
    /// <summary>Changed UI files that no screenshot depends on.</summary>
    public List<string> UnusedUiFiles { get; } = [];
    public int RegisteredVariants { get; set; }

    public IEnumerable<IGrouping<string, AffectedVariant>> ByShot => Variants.GroupBy(v => v.Id).OrderBy(g => g.Key, StringComparer.Ordinal);
}

/// <summary>
/// Which screenshot variants a change affects: the changed files (Git) are classified; when any of them can reach a screenshot, the
/// fingerprints of every registered variant are computed in the old and the new state and compared part by part (the dependencies of
/// both states are resolved separately, so a component that was added to or removed from a page counts). Unmappable files add every
/// variant with their reason; backend and documentation changes need no media work and compute nothing.
/// </summary>
public static class ImpactAnalyzer
{
    public static ImpactReport Analyze(ScreenshotRegistry registry, IReadOnlyList<string> changedFiles, Func<ShotSet> before, Func<ShotSet> after, FileClassifier classifier)
    {
        var classes = changedFiles.Select(classifier.Classify).ToList();
        var report = new ImpactReport { ChangedFiles = classes };
        var variants = registry.Shots.SelectMany(s => RegistryBuilder.NeededVariants(registry, s).Select(v => (s.Id, v.Language, v.Theme))).ToList();
        report.RegisteredVariants = variants.Count;
        report.Conservative.AddRange(classes.Where(c => c.Kind == "global"));
        var relevant = classes.Where(c => c.Kind is "ui" or "capture" or "scenario" or "engine" or "compose").ToList();
        if (relevant.Count == 0 && report.Conservative.Count == 0) return report;

        var old = before();
        var @new = after();
        var changed = changedFiles.ToHashSet(StringComparer.Ordinal);
        var usedChanged = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (id, language, theme) in variants)
        {
            var inOld = old.Deps.ContainsKey(id);
            var inNew = @new.Deps.ContainsKey(id);
            if (!inNew)
            {
                if (!report.RemovedShots.Contains(id)) report.RemovedShots.Add(id);
                continue;
            }
            var parts = inOld ? @new.Fingerprint(id, language, theme).ChangedParts(old.Fingerprint(id, language, theme)) : VariantFingerprint.PartNames;
            var files = (inOld ? old.FilesOf(id, language).Union(@new.FilesOf(id, language)) : @new.FilesOf(id, language))
                .Where(changed.Contains).Order(StringComparer.Ordinal).ToList();
            if (parts.Count > 0)
            {
                usedChanged.UnionWith(files);
                report.Variants.Add(new AffectedVariant(id, language, theme, parts, VariantFingerprint.ComposeOnly(parts) ? "recompose" : "recapture", files,
                    "changed: " + string.Join(", ", parts)));
            }
            else if (report.Conservative.Count > 0)
            {
                report.Variants.Add(new AffectedVariant(id, language, theme, [], "recapture", report.Conservative.Select(c => c.Path).ToList(),
                    "conservative: " + string.Join("; ", report.Conservative.Select(c => $"{c.Path} ({c.Reason})"))));
            }
        }
        var registered = registry.Shots.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        report.NewShots.AddRange(@new.Model.Captures.Calls.Keys.Where(k => !registered.Contains(k)).Order(StringComparer.Ordinal));
        report.UnusedUiFiles.AddRange(relevant.Where(c => c.Kind == "ui" && !usedChanged.Contains(c.Path)).Select(c => c.Path));
        return report;
    }
}
