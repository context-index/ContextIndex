// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Media.Analysis;

namespace ContextIndex.Media.Screenshots;

public sealed record Finding(string Severity, string Message)
{
    public override string ToString() => $"{Severity}: {Message}";
}

/// <summary>
/// Consistency checks of the screenshot registry: stable and unique ids, every registered screenshot captured by the generator, the
/// site's metadata and documentation pages agreeing with it, well-formed variants (file path, checksum, fingerprint, status), duplicate
/// images, capture targets that could not be mapped to components, images on the branch that no screenshot owns, and an index that is
/// up to date. Errors fail <c>media validate</c>; warnings are listed.
/// </summary>
public static partial class RegistryValidator
{
    public static List<Finding> Validate(ScreenshotRegistry registry, UiModel model, RegistryBuilder builder, string? indexText,
        IReadOnlyCollection<string>? branchFiles, IReadOnlySet<string>? videoShotRefs)
    {
        var findings = new List<Finding>();
        void Error(string m) => findings.Add(new("error", m));
        void Warn(string m) => findings.Add(new("warning", m));

        foreach (var group in registry.Shots.GroupBy(s => s.Id).Where(g => g.Count() > 1)) Error($"duplicate screenshot id {group.Key}");
        var languages = registry.Languages.Select(l => l.Code).ToHashSet(StringComparer.Ordinal);
        var discovered = model.Languages.Select(l => l.Code).ToHashSet(StringComparer.Ordinal);
        if (!languages.SetEquals(discovered))
            Error($"registry languages ({string.Join(",", languages)}) differ from the application's ({string.Join(",", discovered)}): run scan");
        foreach (var shot in registry.Shots)
        {
            if (!IdPattern().IsMatch(shot.Id)) Error($"{shot.Id}: id is not <area>/<name> in lower case");
            if (!model.Captures.Calls.ContainsKey(shot.Id)) Error($"{shot.Id}: no capture call in the generator (obsolete screenshot? run scan)");
            if (shot.SelectorKind == "unresolved") Warn($"{shot.Id}: capture target '{shot.Target}' maps to no component (it depends on every component)");
            if (shot.Capture.Dynamic) Warn($"{shot.Id}: the capture name is not a literal of its capture call ({shot.Capture.File}:{shot.Capture.Line}); its capture fingerprint covers the whole method");
            foreach (var (language, theme) in RegistryBuilder.NeededVariants(registry, shot))
                if (!shot.Variants.ContainsKey(language + "." + theme)) Error($"{shot.Id}: variant {language}.{theme} is not registered");
            // A warning, not an error: regenerating one language or theme with --render-mode gpu is allowed and leaves the set mixed.
            var renderers = RenderModes.Count(shot.Variants.Values);
            if (renderers.Count > 1)
                Warn($"{shot.Id}: images mix renderers ({string.Join(", ", renderers.Select(r => $"{r.Value} {r.Key}"))}): regenerate every variant with one --render-mode");
            foreach (var (key, variant) in shot.Variants)
            {
                var (language, theme) = RegistryBuilder.Split(key);
                if (!languages.Contains(language) || !registry.Themes.Contains(theme)) Error($"{shot.Id}: variant {key} is not a registered language and theme");
                if (variant.File != builder.FileOf(shot.Id, language, theme)) Error($"{shot.Id} {key}: file {variant.File} does not follow the storage pattern");
                if (variant.Status is not (Statuses.Valid or Statuses.Outdated or Statuses.Missing or Statuses.Failed)) Error($"{shot.Id} {key}: unknown status {variant.Status}");
                if (variant.Sha256 is { } sha && !Sha().IsMatch(sha)) Error($"{shot.Id} {key}: checksum is not SHA-256");
                if (variant.Sha256 is not null && VariantFingerprint.Parse(variant.Fingerprint) is null) Error($"{shot.Id} {key}: generated variant without a fingerprint");
                if (variant.Sha256 is null && variant.Status == Statuses.Valid) Error($"{shot.Id} {key}: valid without an image");
                if (branchFiles is not null && variant.Sha256 is not null && !branchFiles.Contains(variant.File)) Error($"{shot.Id} {key}: {variant.File} is not on the branch");
            }
        }
        // Byte-identical images of different screenshots (copy and paste of a capture call, or a state that did not change).
        foreach (var group in registry.Shots.SelectMany(s => s.Variants.Where(v => v.Value.Sha256 is not null).Select(v => (s.Id, v.Key, v.Value.Sha256)))
                     .GroupBy(x => x.Sha256).Where(g => g.Select(x => x.Id).Distinct().Count() > 1))
            Warn($"identical images in different screenshots: {string.Join(", ", group.Select(x => x.Id + " " + x.Key))}");

        var metadata = builder.SiteMetadata(model.Files);
        foreach (var name in metadata.Keys.Where(n => registry.Find(n) is null)) Error($"site metadata has {name}, the registry does not");
        foreach (var shot in registry.Shots)
            if (metadata.GetValueOrDefault(shot.Id) is { } meta && meta.Marks.Count > 0 && !meta.Marks.SequenceEqual(shot.Marks))
                Error($"{shot.Id}: marks differ from the site metadata");
        foreach (var (name, uses) in builder.DocumentationUses(model.Files))
            if (registry.Find(name) is null) Error($"{string.Join(", ", uses.Select(u => u.File).Distinct())}: shows unknown screenshot {name}");
        foreach (var reference in videoShotRefs ?? new HashSet<string>())
            if (registry.Find(reference) is null) Error($"a video uses unknown screenshot {reference}");

        if (branchFiles is not null)
        {
            var owned = registry.Shots.SelectMany(s => s.Variants.Values.Select(v => v.File)).ToHashSet(StringComparer.Ordinal);
            var prefix = registry.Storage.Pattern.Split('{')[0];
            foreach (var file in branchFiles.Where(f => f.StartsWith(prefix, StringComparison.Ordinal) && !owned.Contains(f)))
                Warn($"{file} on the branch belongs to no registered variant (obsolete: remove it with the next regeneration)");
        }
        if (indexText is not null && indexText != ScreenshotIndexWriter.Write(registry)) Error("SCREENSHOT_INDEX.md is not up to date: run index");
        return findings;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*/[a-z0-9][a-z0-9-]*$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha();
}
