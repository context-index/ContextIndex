// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Screenshots;

/// <summary>The screenshots of one repository state with their dependencies (registry entries + capture calls + evidence).</summary>
public sealed class ShotSet
{
    public ShotSet(UiModel model, ScreenshotRegistry registry)
    {
        Model = model;
        Fingerprinter = new Fingerprinter(model);
        foreach (var shot in registry.Shots)
        {
            var call = model.Captures.Calls.GetValueOrDefault(shot.Id);
            Deps[shot.Id] = ShotResolver.Resolve(model, shot.Id, call, shot.Evidence);
        }
        // Captured in this state but not registered yet (a new screenshot).
        foreach (var (name, call) in model.Captures.Calls)
            if (!Deps.ContainsKey(name)) Deps[name] = ShotResolver.Resolve(model, name, call);
    }

    public UiModel Model { get; }
    public Fingerprinter Fingerprinter { get; }
    public Dictionary<string, ShotDeps> Deps { get; } = new(StringComparer.Ordinal);

    public VariantFingerprint Fingerprint(string id, string language, string theme) => Fingerprinter.Compute(Deps[id], language, theme);

    /// <summary>Every file a screenshot's variant depends on (for explanations and <c>find-by-source</c>).</summary>
    public IReadOnlySet<string> FilesOf(string id, string? language = null)
    {
        var deps = Deps[id];
        var files = new HashSet<string>(StringComparer.Ordinal);
        foreach (var unit in deps.Units)
        {
            files.UnionWith(unit.Files);
            if (unit.ScopedCss is not null) files.Add(unit.ScopedCss);
        }
        files.UnionWith(deps.Assets);
        files.UnionWith(deps.ExtraFiles);
        files.UnionWith(Model.GlobalSheets.Select(s => s.File));
        files.UnionWith(Fingerprinter.ScriptsFor(deps).Select(b => b.File));
        foreach (var lang in language is null ? Model.Languages.Select(l => l.Code) : [language])
        {
            files.UnionWith(Model.Resx.FilesByLanguage.GetValueOrDefault(lang) ?? []);
            foreach (var face in Fingerprinter.FontsFor(deps, lang)) files.UnionWith(face.Files);
        }
        if (Model.Resx.FilesByLanguage.GetValueOrDefault(Model.Resx.Neutral) is { } neutral) files.UnionWith(neutral);
        files.Add(Model.Config.Web.Languages);
        if (deps.Capture is { } call) files.Add(call.File);
        files.UnionWith(Model.Config.Capture.Engine);
        files.UnionWith(Model.Config.Capture.StepInputs.GetValueOrDefault(deps.Step) ?? []);
        foreach (var prefix in Model.Config.Capture.Compose) files.UnionWith(Model.Files.List(prefix));
        return files;
    }
}

/// <summary>
/// Builds and refreshes the screenshot registry (<c>scan</c>): one entry per screenshot that is captured (capture code) or published
/// (site metadata), with its description (the documentation's alt text, else the capture comment), capture call, route, step, marks,
/// documentation pages, components and dependency sizes; one variant per needed language and theme. Checksums and generation data of
/// existing variants are kept; the validity of every variant is recomputed from its stored fingerprint.
/// </summary>
public sealed partial class RegistryBuilder(MediaConfig config, string repositoryRoot)
{
    public ScreenshotRegistry Scan(ScreenshotRegistry registry, UiModel model, List<string> removed)
    {
        var metadata = SiteMetadata(model.Files);
        var docs = DocumentationUses(model.Files);
        var names = new SortedSet<string>(model.Captures.Calls.Keys, StringComparer.Ordinal);
        names.UnionWith(metadata.Select(p => p.Key));

        registry.Languages = model.Languages.Select(l => new LanguageInfo { Code = l.Code, Direction = l.Direction }).ToList();
        registry.Themes = config.Screenshots.AllThemes;
        registry.DefaultThemes = [.. config.Screenshots.Themes];
        registry.Storage = new StorageInfo
        {
            Repository = config.Screenshots.Repository,
            Branch = config.Screenshots.Branch,
            Pattern = config.Screenshots.Pattern.Replace("{ext}", config.Screenshots.Format, StringComparison.Ordinal),
            Metadata = config.Screenshots.SiteMetadata,
        };
        registry.Capture = new CaptureSettings
        {
            Browser = "Chromium of Microsoft.Playwright (version pinned in Directory.Packages.props), headless",
            Viewport = "1200 x 900 CSS px (a page view grows to its content, a wide table widens it up to 2000 px)",
            DeviceScaleFactor = 2,
            TimeZone = "Europe/Zurich; browser locale of the language (pt-PT for pt)",
            Motion = "reduced motion; animations disabled in the screenshot; readiness: interactive marker, document.fonts.ready, settle delay",
            Fonts = "the product's self-hosted fonts (src/ContextIndex.Web/wwwroot/fonts), no system fonts in the UI",
            Data = "fresh data directories, public example repositories at pinned commits, local chat models from the catalog",
            Format = "WebP quality 0.80, composed with frame and numbered marks (tools/showcase/templates/docs)",
        };

        var byId = registry.Shots.ToDictionary(s => s.Id, StringComparer.Ordinal);
        foreach (var id in byId.Keys.Where(k => !names.Contains(k)).ToList())
        {
            removed.Add(id);
            registry.Shots.Remove(byId[id]);
            byId.Remove(id);
        }
        var set = new ShotSet(model, registry);
        foreach (var id in names)
        {
            if (!byId.TryGetValue(id, out var shot))
            {
                shot = new ShotEntry { Id = id };
                registry.Shots.Add(shot);
                byId[id] = shot;
            }
            var call = model.Captures.Calls.GetValueOrDefault(id);
            var deps = set.Deps.TryGetValue(id, out var d) ? d : ShotResolver.Resolve(model, id, call, shot.Evidence);
            var meta = metadata.GetValueOrDefault(id);
            shot.Area = id.Split('/')[0];
            // Light and dark, except the screenshots of ContextIndex without a dark theme (light only); a dropped theme's variants are
            // removed below, a new theme's variants are added as missing until they are generated.
            shot.Themes = config.Screenshots.ThemesOf(shot.Id, shot.Area);
            shot.Kind = call?.Kind ?? meta?.Kind ?? "detail";
            shot.Route = call?.Route;
            shot.Target = call?.Target ?? "";
            shot.SelectorKind = deps.Resolution;
            shot.Step = call?.Step ?? "unknown";
            shot.Capture = new CaptureRef { File = call?.File ?? "", Line = call?.Line ?? 0, Method = call?.Method ?? "", Dynamic = call?.Dynamic ?? false };
            shot.State = call?.Comment;
            shot.DemoData = DemoDataOf(shot.Step);
            shot.Marks = meta?.Marks ?? call?.Regions.Select(r => r.Key).ToList() ?? [];
            var uses = docs.GetValueOrDefault(id);
            shot.Docs = uses?.Select(u => u.File).Distinct().Order(StringComparer.Ordinal).ToList() ?? [];
            shot.Description = uses?.Select(u => u.Alt).FirstOrDefault(a => !string.IsNullOrWhiteSpace(a))
                               ?? call?.Comment ?? $"{(shot.Kind == "page" ? "Page view" : "Detail view")} {id}";
            shot.Command = $"dotnet run --project tools/media/ContextIndex.Media -- regenerate --id {id}";
            shot.Components = new ComponentDeps
            {
                Primary = deps.Primary.Select(u => u.Name).Distinct().Order(StringComparer.Ordinal).ToList(),
                Layout = deps.Layout,
                All = deps.Components.Select(u => u.Name).Order(StringComparer.Ordinal).ToList(),
                Sources = deps.Primary.SelectMany(u => u.ScopedCss is null ? u.Files : [.. u.Files, u.ScopedCss]).Distinct().Order(StringComparer.Ordinal).ToList(),
            };
            shot.UiIds = deps.UiIds.ToList();
            var (rules, tokens, _) = set.Fingerprinter.StyleSet(deps, "light", "ltr");
            shot.Dependencies = new DependencySummary
            {
                Components = deps.Components.Count(),
                TypeFiles = deps.Units.Count(u => !u.IsComponent),
                ResourceKeys = deps.Keys.Count,
                StyleRules = rules.Count,
                DesignTokens = tokens.Count,
                ScriptBlocks = set.Fingerprinter.ScriptsFor(deps).Count(),
                Fonts = model.Languages.SelectMany(l => set.Fingerprinter.FontsFor(deps, l.Code)).SelectMany(f => f.Files)
                    .Distinct().Select(f => f[(f.LastIndexOf('/') + 1)..]).Order(StringComparer.Ordinal).ToList(),
                Assets = deps.Assets.Select(a => a.StartsWith(config.Web.WwwRoot, StringComparison.Ordinal) ? a[config.Web.WwwRoot.Length..] : a).ToList(),
                Evidence = deps.RuntimeEvidence ? "runtime" : "static",
            };
            foreach (var (language, theme) in NeededVariants(registry, shot))
            {
                var key = language + "." + theme;
                if (!shot.Variants.TryGetValue(key, out var variant)) shot.Variants[key] = variant = new VariantEntry();
                variant.File = FileOf(id, language, theme);
                variant.Direction = model.Language(language).Direction;
                if (meta?.Sizes.GetValueOrDefault(key) is { } size) (variant.Width, variant.Height) = size;
            }
            foreach (var key in shot.Variants.Keys.Where(k => !NeededVariants(registry, shot).Any(v => v.Language + "." + v.Theme == k)).ToList())
                shot.Variants.Remove(key);
        }
        UpdateStatus(registry, set);
        registry.ScannedAt = Git.CurrentCommit(repositoryRoot);
        return registry;
    }

    /// <summary>Recomputes the validity of every variant: missing (no image), failed (kept), outdated (fingerprint parts changed), valid.</summary>
    public static void UpdateStatus(ScreenshotRegistry registry, ShotSet set)
    {
        foreach (var shot in registry.Shots)
            foreach (var (key, variant) in shot.Variants)
            {
                if (variant.Sha256 is null)
                {
                    variant.Status = Statuses.Missing;
                    variant.Reason = "not generated yet";
                    continue;
                }
                if (!set.Deps.ContainsKey(shot.Id)) continue;
                var (language, theme) = Split(key);
                var current = set.Fingerprint(shot.Id, language, theme);
                var changed = current.ChangedParts(VariantFingerprint.Parse(variant.Fingerprint));
                if (variant.Status == Statuses.Failed && changed.Count > 0) continue;
                variant.Status = changed.Count == 0 ? Statuses.Valid : Statuses.Outdated;
                variant.Reason = changed.Count == 0 ? null : "changed: " + string.Join(", ", changed);
            }
    }

    /// <summary>
    /// Binds existing images to the current sources without a new capture (owner 2026-12-05): an outdated variant whose image exists and
    /// whose changed fingerprint parts are all in <paramref name="allowedParts"/> gets the current fingerprint and is valid again, so the
    /// documentation shows it. Meant for changes that do not alter the picture (capture code, composer, markup attributes), after a
    /// regenerated sample showed no visual change. Returns the confirmed variants and the selected ones that stay outdated.
    /// </summary>
    public static (int Confirmed, int Kept) Confirm(ScreenshotRegistry registry, ShotSet set, IReadOnlyCollection<string> allowedParts,
        Func<ShotEntry, string, bool>? include = null)
    {
        int confirmed = 0, kept = 0;
        foreach (var shot in registry.Shots)
            foreach (var (key, variant) in shot.Variants)
            {
                if (variant.Status != Statuses.Outdated || variant.Sha256 is null || !set.Deps.ContainsKey(shot.Id)) continue;
                if (include is not null && !include(shot, key)) continue;
                var (language, theme) = Split(key);
                var current = set.Fingerprint(shot.Id, language, theme);
                if (current.ChangedParts(VariantFingerprint.Parse(variant.Fingerprint)).Any(part => !allowedParts.Contains(part)))
                {
                    kept++;
                    continue;
                }
                variant.Fingerprint = current.ToString();
                confirmed++;
            }
        UpdateStatus(registry, set);
        return (confirmed, kept);
    }

    public static (string Language, string Theme) Split(string key)
    {
        var dot = key.IndexOf('.');
        return (key[..dot], key[(dot + 1)..]);
    }

    public static IEnumerable<(string Language, string Theme)> NeededVariants(ScreenshotRegistry registry, ShotEntry shot) =>
        from l in shot.Languages ?? registry.Languages.Select(l => l.Code).ToList()
        from t in shot.Themes ?? registry.DefaultThemes ?? registry.Themes
        select (l, t);

    public string FileOf(string id, string language, string theme) =>
        config.Screenshots.Pattern.Replace("{name}", id, StringComparison.Ordinal).Replace("{lang}", language, StringComparison.Ordinal)
            .Replace("{theme}", theme, StringComparison.Ordinal).Replace("{ext}", config.Screenshots.Format, StringComparison.Ordinal);

    private string DemoDataOf(string step) => step switch
    {
        "setup" => "a fresh installation without users (first-run setup); PostgreSQL failures need --postgres-admin",
        "models" => "public example projects at pinned commits, indexed with the real embedding model; local chat models from the catalog",
        "admin" => "a copy of the models step's installation; local stand-ins for mail, PostgreSQL, OpenTelemetry and single sign-on",
        "workspace" => "the models step's installation with real chats against the local chat models",
        "troubleshooting" => "the models step's installation in failure states",
        _ => "",
    };

    public sealed record MetadataEntry(string Kind, List<string> Marks, Dictionary<string, (double, double)> Sizes);

    /// <summary>The site's metadata of the published images (<c>docs-site/src/data/screenshots.json</c>).</summary>
    public Dictionary<string, MetadataEntry> SiteMetadata(IRepoFiles files)
    {
        var result = new Dictionary<string, MetadataEntry>(StringComparer.Ordinal);
        if (files.ReadText(config.Screenshots.SiteMetadata) is not { } text || JsonNode.Parse(text) is not JsonObject root) return result;
        foreach (var (name, byLanguage) in root)
        {
            string kind = "detail";
            List<string> marks = [];
            var sizes = new Dictionary<string, (double, double)>(StringComparer.Ordinal);
            foreach (var (language, byTheme) in byLanguage?.AsObject() ?? [])
                foreach (var (theme, entry) in byTheme?.AsObject() ?? [])
                {
                    if (entry is not JsonObject e) continue;
                    kind = e["kind"]?.GetValue<string>() ?? kind;
                    if (e["marks"] is JsonArray m && marks.Count == 0) marks = m.Select(x => x!.GetValue<string>()).ToList();
                    sizes[language + "." + theme] = (e["width"]?.GetValue<double>() ?? 0, e["height"]?.GetValue<double>() ?? 0);
                }
            result[name] = new MetadataEntry(kind, marks, sizes);
        }
        return result;
    }

    public sealed record DocUse(string File, string? Alt);

    /// <summary>The documentation pages (English sources) that show each screenshot, with the alt text there.</summary>
    public Dictionary<string, List<DocUse>> DocumentationUses(IRepoFiles files)
    {
        var result = new Dictionary<string, List<DocUse>>(StringComparer.Ordinal);
        foreach (var file in files.List(config.Screenshots.Docs).Where(f => f.EndsWith(".md", StringComparison.Ordinal) || f.EndsWith(".mdx", StringComparison.Ordinal)))
        {
            var text = files.ReadText(file) ?? "";
            foreach (Match m in ScreenshotTag().Matches(text))
            {
                var name = m.Groups["name"].Value;
                if (name.Contains('<', StringComparison.Ordinal)) continue; // a placeholder in a how-to (<area>/<shot>)
                var alt = AltAttribute().Match(m.Value) is { Success: true } a ? a.Groups[1].Value : null;
                if (!result.TryGetValue(name, out var list)) result[name] = list = [];
                list.Add(new DocUse(file, alt));
            }
        }
        return result;
    }

    [GeneratedRegex(@"<Screenshot\b[^>]*?\bname=""(?<name>[^""]+)""[^>]*?/>", RegexOptions.Singleline)]
    private static partial Regex ScreenshotTag();

    [GeneratedRegex(@"\balt=""([^""]*)""")]
    private static partial Regex AltAttribute();
}
