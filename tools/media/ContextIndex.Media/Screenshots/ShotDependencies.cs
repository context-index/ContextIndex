// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Screenshots;

/// <summary>What one screenshot is made of, in one state of the repository (<see cref="ShotResolver"/>).</summary>
public sealed class ShotDeps
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public required string Step { get; init; }
    public CaptureCall? Capture { get; init; }
    public List<UiUnit> Primary { get; } = [];
    public string? Layout { get; set; }
    public string Resolution { get; set; } = "unresolved";
    /// <summary>Components and type files in the picture (transitively).</summary>
    public HashSet<UiUnit> Units { get; } = [];
    /// <summary>Members of member-level types that are used (<c>Icons.Search</c>, <c>Icons.*</c>).</summary>
    public HashSet<string> Members { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Classes { get; } = new(StringComparer.Ordinal);
    public HashSet<string> ClassPrefixes { get; } = new(StringComparer.Ordinal);
    public HashSet<string> DataAttributes { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Interop { get; } = new(StringComparer.Ordinal);
    /// <summary>Stable catalog ids rendered in the picture (static: the components' <c>data-ui-id</c>; runtime: those really shown).</summary>
    public SortedSet<string> UiIds { get; } = new(StringComparer.Ordinal);
    public SortedSet<string> Keys { get; } = new(StringComparer.Ordinal);
    /// <summary>Static files of wwwroot the components reference (images, flags, script modules, extra style sheets).</summary>
    public SortedSet<string> Assets { get; } = new(StringComparer.Ordinal);
    public bool RuntimeEvidence { get; set; }
    /// <summary>Sources outside the web UI that render the picture (configured per screenshot: e-mail templates).</summary>
    public SortedSet<string> ExtraFiles { get; } = new(StringComparer.Ordinal);

    public IEnumerable<UiUnit> Components => Units.Where(u => u.IsComponent);
}

/// <summary>
/// Resolves a screenshot to its dependencies: the page component of a page view's address (with its layout) or the components whose
/// markup carries the detail view's selector tokens (test id, element id, classes; the regions' tokens add more roots), then the
/// transitive closure over rendered child components and used types, the document shell, and the classes, data attributes, script
/// APIs, resource keys and static files of that closure. Evidence recorded by the last capture (test ids, classes, texts) narrows the
/// resource keys and adds what static analysis cannot see. An unresolvable capture depends on every component (conservative).
/// </summary>
public static class ShotResolver
{
    public static ShotDeps Resolve(UiModel model, string id, CaptureCall? call, Evidence? evidence = null)
    {
        var kind = call?.Kind ?? "detail";
        var deps = new ShotDeps { Id = id, Kind = kind, Step = call?.Step ?? "unknown", Capture = call };
        var roots = new List<UiUnit>();
        if (call is not null)
        {
            if (kind == "page")
            {
                var pages = model.Graph.PagesFor(call.Target);
                if (pages.Count > 0)
                {
                    deps.Primary.AddRange(pages);
                    deps.Layout = model.Graph.LayoutOf(pages[0]);
                    deps.Resolution = "route";
                    roots.AddRange(pages);
                    if (model.Graph.Units.TryGetValue(deps.Layout, out var layout)) roots.Add(layout);
                }
            }
            else
            {
                var (found, how) = model.Graph.Resolve(call.Target);
                if (found.Count > 1 && call.Route is { } at && model.Graph.PagesFor(at) is { Count: > 0 } onPage)
                {
                    // A generic selector (.ci-page) matches many components: only those rendered on the page it was captured on.
                    var rendered = new HashSet<UiUnit>();
                    var queue = new Queue<UiUnit>(onPage);
                    while (queue.Count > 0)
                    {
                        var unit = queue.Dequeue();
                        if (!rendered.Add(unit)) continue;
                        foreach (var child in unit.Children)
                            if (model.Graph.Units.TryGetValue(child, out var c)) queue.Enqueue(c);
                    }
                    if (found.Where(rendered.Contains).ToList() is { Count: > 0 } narrowed) found = narrowed;
                }
                deps.Primary.AddRange(found);
                deps.Resolution = how;
                roots.AddRange(found);
                if (found.Count == 0 && call.Route is { } route && model.Graph.PagesFor(route) is { Count: > 0 } pages)
                {
                    // The element is not found in any markup (built by a script, or a generic selector): the page it was captured on.
                    deps.Primary.AddRange(pages);
                    deps.Resolution = "route";
                    roots.AddRange(pages);
                }
            }
            foreach (var (_, selector) in call.Regions)
            {
                var (found, how) = model.Graph.Resolve(selector);
                if (how is "testid" or "id") roots.AddRange(found);
            }
        }
        if (evidence is not null)
        {
            foreach (var testId in evidence.TestIds)
                roots.AddRange(model.Graph.Units.Values.Where(u => u.IsComponent && u.TestIds.Contains(testId)));
            deps.RuntimeEvidence = true;
        }
        var configured = model.Config.Capture.ShotSources.Any(p => id.StartsWith(p.Key, StringComparison.Ordinal));
        if (deps.Primary.Count == 0 && roots.Count == 0 && !configured)
        {
            // Nothing known: every component (a change anywhere in the UI re-captures it); listed by validate.
            deps.Resolution = "unresolved";
            roots.AddRange(model.Graph.Units.Values.Where(u => u.IsComponent));
        }
        Close(model, deps, roots);
        // The document shell (head, global style sheets and scripts, router) is part of every picture, but what it may render (the
        // layouts of the router) is not: only the shell's own files count.
        foreach (var shell in model.Shell) deps.Units.Add(shell);
        foreach (var source in model.Config.Capture.ShotSources.Where(p => id.StartsWith(p.Key, StringComparison.Ordinal)).SelectMany(p => p.Value))
            foreach (var file in model.Files.List(source)) deps.ExtraFiles.Add(file);
        if (deps.Resolution == "unresolved" && deps.ExtraFiles.Count > 0) deps.Resolution = "configured";

        foreach (var unit in deps.Units)
        {
            // A member-level type contributes only through its used members (no classes or keys of its own).
            if (unit.Members is not null) continue;
            deps.Classes.UnionWith(unit.Classes);
            deps.ClassPrefixes.UnionWith(unit.ClassPrefixes);
            deps.DataAttributes.UnionWith(unit.DataAttributes);
            deps.Interop.UnionWith(unit.InteropApis);
            if (evidence is not { UiIds.Count: > 0 }) deps.UiIds.UnionWith(unit.UiIds);
            foreach (var reference in unit.AssetRefs)
            {
                var path = model.Config.Web.WwwRoot + reference;
                if (model.Files.Exists(path)) deps.Assets.Add(path);
                else foreach (var file in model.Files.List(path.EndsWith('/') ? path : path + "/")) deps.Assets.Add(file);
            }
        }
        if (evidence is not null)
        {
            deps.UiIds.UnionWith(evidence.UiIds);
            deps.Classes.UnionWith(evidence.Classes);
            deps.DataAttributes.UnionWith(evidence.DataAttributes);
        }
        // The shell's own links (global style sheets and scripts) are not assets of the screenshot: they are hashed rule by rule.
        foreach (var shellRef in model.Shell.SelectMany(u => u.AssetRefs)) deps.Assets.Remove(model.Config.Web.WwwRoot + shellRef);

        if (evidence is { Keys.Count: > 0 })
            deps.Keys.UnionWith(evidence.Keys.Where(model.Resx.Keys.Contains));
        else
            foreach (var unit in deps.Units.Where(u => u.Members is null))
            {
                foreach (var literal in unit.Literals)
                    if (model.Resx.Keys.Contains(literal)) deps.Keys.Add(literal);
                foreach (var prefix in unit.LiteralPrefixes) deps.Keys.UnionWith(model.Resx.KeysWithPrefix(prefix));
            }
        return deps;
    }

    private static void Close(UiModel model, ShotDeps deps, IEnumerable<UiUnit> roots)
    {
        var queue = new Queue<UiUnit>(roots);
        while (queue.Count > 0)
        {
            var unit = queue.Dequeue();
            if (!deps.Units.Add(unit)) continue;
            foreach (var child in unit.Children)
                if (model.Graph.Units.TryGetValue(child, out var c)) queue.Enqueue(c);
            foreach (var typeName in unit.TypeRefs)
            {
                if (!model.Graph.TypesByName.TryGetValue(typeName, out var type)) continue;
                if (type.Members is not null)
                {
                    foreach (var member in unit.MemberRefs.Where(m => m.StartsWith(typeName + ".", StringComparison.Ordinal)))
                        deps.Members.Add(type.Name + "#" + member[(typeName.Length + 1)..]);
                    if (!unit.MemberRefs.Any(m => m.StartsWith(typeName + ".", StringComparison.Ordinal))) deps.Members.Add(type.Name + "#*");
                    deps.Units.Add(type);
                    continue;
                }
                queue.Enqueue(type);
            }
        }
    }
}

/// <summary>The dependency fingerprint of one variant: six short hashes, compared part by part.</summary>
public sealed record VariantFingerprint(string Code, string Style, string Text, string Data, string Capture, string Compose)
{
    public static readonly string[] PartNames = ["code", "style", "text", "data", "capture", "compose"];

    public override string ToString() => string.Join('.', Code, Style, Text, Data, Capture, Compose);

    public static VariantFingerprint? Parse(string? value) =>
        value?.Split('.') is { Length: 6 } p ? new VariantFingerprint(p[0], p[1], p[2], p[3], p[4], p[5]) : null;

    /// <summary>The parts that differ from another fingerprint (all of them when there is none).</summary>
    public IReadOnlyList<string> ChangedParts(VariantFingerprint? other)
    {
        if (other is null) return PartNames;
        var changed = new List<string>();
        if (Code != other.Code) changed.Add("code");
        if (Style != other.Style) changed.Add("style");
        if (Text != other.Text) changed.Add("text");
        if (Data != other.Data) changed.Add("data");
        if (Capture != other.Capture) changed.Add("capture");
        if (Compose != other.Compose) changed.Add("compose");
        return changed;
    }

    /// <summary>Only the composition changed: the published image is composed again from the existing capture.</summary>
    public static bool ComposeOnly(IReadOnlyList<string> changed) => changed.Count == 1 && changed[0] == "compose";
}

/// <summary>
/// Computes the fingerprint parts of a screenshot's variants from its <see cref="ShotDeps"/>:
/// <list type="bullet">
/// <item><b>code</b>: the markup and code of every component and type file in the picture (icon sets member by member), the document
/// shell, referenced static files, and the page-script blocks whose DOM hooks or APIs the components use (blocks without hooks: all).</item>
/// <item><b>style</b> (per theme and writing direction): the global rules whose selectors can match the picture's classes and data
/// attributes (element selectors: always), the scoped style sheets of its components, filtered by theme (<c>[data-theme]</c>,
/// <c>prefers-color-scheme</c>), direction (<c>[dir]</c>) and the desktop viewport (media queries), plus the effective values of every
/// design token they use (transitively, cascade order) and their keyframes.</item>
/// <item><b>text</b> (per language): the values of the resource keys in the picture, the direction, and the font faces whose unicode
/// range covers the language's characters (with the font files).</item>
/// <item><b>data</b>: the capture engine and the demo data and scenario inputs of the capture step.</item>
/// <item><b>capture</b>: the capture call and the helper code of its file.</item>
/// <item><b>compose</b>: the composition of the published image (templates, composer).</item>
/// </list>
/// </summary>
public sealed class Fingerprinter(UiModel model)
{
    private const int ViewportMin = 1200;
    private const int ViewportMax = 2000;
    private readonly Dictionary<(string, string), Dictionary<string, string>> rootTokens = [];
    private string? composeHash;
    private readonly Dictionary<string, string> dataHashes = new(StringComparer.Ordinal);

    public UiModel Model => model;

    public VariantFingerprint Compute(ShotDeps deps, string language, string theme)
    {
        var lang = model.Language(language);
        return new VariantFingerprint(Code(deps), Style(deps, theme, lang.Direction), Text(deps, language), Data(deps.Step), Capture(deps), Compose());
    }

    private readonly Dictionary<ShotDeps, string> codeCache = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(ShotDeps, string, string), string> styleCache = [];
    private readonly Dictionary<(ShotDeps, string), string> textCache = [];

    public string Code(ShotDeps deps)
    {
        if (codeCache.TryGetValue(deps, out var cached)) return cached;
        var parts = new List<KeyValuePair<string, string>>();
        foreach (var unit in deps.Units)
        {
            if (unit.Members is not null) continue;
            foreach (var file in unit.Files) parts.Add(KeyValuePair.Create(file, model.HashOf(file)));
        }
        foreach (var member in deps.Members)
        {
            var hash = member.IndexOf('#');
            var file = member[..hash];
            var name = member[(hash + 1)..];
            var type = model.Graph.Units.GetValueOrDefault(file);
            var text = type?.Members?.GetValueOrDefault(name) ?? (type is null ? "missing" : model.HashOf(file));
            parts.Add(KeyValuePair.Create(member, Hashing.Sha256(text)));
        }
        foreach (var asset in deps.Assets.Where(a => !a.EndsWith(".css", StringComparison.Ordinal))) parts.Add(KeyValuePair.Create(asset, model.HashOf(asset)));
        foreach (var file in deps.ExtraFiles) parts.Add(KeyValuePair.Create(file, model.HashOf(file)));
        // By content, not by line: a block that only moved (lines added above it) is the same block.
        foreach (var block in ScriptsFor(deps)) parts.Add(KeyValuePair.Create($"{block.File}#{Hashing.Sha256(block.Text)}", ""));
        foreach (var api in deps.Interop.Where(model.ExportedApis.Contains)) parts.Add(KeyValuePair.Create("export:" + api, "1"));
        return codeCache[deps] = Hashing.Combine(parts);
    }

    /// <summary>The global page-script blocks a screenshot depends on (hooks it renders, APIs it calls, or no hook at all).</summary>
    public IEnumerable<ScriptBlock> ScriptsFor(ShotDeps deps) =>
        model.GlobalScripts.Where(b =>
        {
            if (b.Text.Contains("window.ci", StringComparison.Ordinal) || b.Text.TrimStart().StartsWith("export {", StringComparison.Ordinal)) return false; // export lists: per API
            var apis = b.Apis.Where(model.ExportedApis.Contains).ToList();
            if (b.Hooks.Count == 0 && apis.Count == 0) return true;
            return b.Hooks.Any(h => deps.Classes.Contains(h) || deps.DataAttributes.Contains(h) || deps.ClassPrefixes.Any(p => h.StartsWith(p, StringComparison.Ordinal)))
                   || apis.Any(deps.Interop.Contains);
        });

    public string Style(ShotDeps deps, string theme, string direction)
    {
        if (styleCache.TryGetValue((deps, theme, direction), out var cached)) return cached;
        var (rules, tokens, keyframes) = StyleSet(deps, theme, direction);
        var parts = rules.Select(r => KeyValuePair.Create("r:" + r, ""))
            .Concat(tokens.Select(t => KeyValuePair.Create("t:" + t, "")))
            .Concat(keyframes.Select(k => KeyValuePair.Create("k:" + k, "")));
        return styleCache[(deps, theme, direction)] = Hashing.Combine(parts);
    }

    /// <summary>The style rules (as text), effective design tokens and keyframes of a screenshot in a theme and direction.</summary>
    public (SortedSet<string> Rules, SortedSet<string> Tokens, SortedSet<string> Keyframes) StyleSet(ShotDeps deps, string theme, string direction)
    {
        var themeScope = theme == "dark" ? Scope.Dark : Scope.Light;
        var dirScope = direction == "rtl" ? Scope.Rtl : Scope.Ltr;
        bool Applies(CssRule rule) => rule.AppliesToViewport(ViewportMin, ViewportMax) && (rule.MediaTheme == Scope.Any || rule.MediaTheme == themeScope);
        bool SelectorApplies(CssSelector s) => (s.Theme == Scope.Any || s.Theme == themeScope) && (s.Direction == Scope.Any || s.Direction == dirScope);

        var rules = new SortedSet<string>(StringComparer.Ordinal);
        var included = new List<CssRule>();
        var sheets = new List<(CssSheet Sheet, bool Scoped)>();
        sheets.AddRange(model.GlobalSheets.Select(s => (s, false)));
        foreach (var unit in deps.Components)
            if (model.ScopedSheets.TryGetValue(unit.Name, out var scoped)) sheets.Add((scoped, true));
        foreach (var asset in deps.Assets.Where(a => a.EndsWith(".css", StringComparison.Ordinal)))
            sheets.Add((new CssSheet(asset, model.Files.ReadText(asset) ?? ""), true));

        foreach (var (sheet, scoped) in sheets)
            foreach (var rule in sheet.Rules)
            {
                if (rule.AtBody is not null || !Applies(rule)) continue;
                var selectors = rule.Selectors.Where(SelectorApplies).Where(s => scoped || Matches(s, deps)).ToList();
                if (selectors.Count == 0) continue;
                // Rules that only define design tokens are hashed through the tokens that are used.
                if (rule.Declarations.Count > 0 && rule.Declarations.All(d => d.Key.StartsWith("--", StringComparison.Ordinal)) && selectors.All(s => s.IsRoot)) continue;
                included.Add(rule);
                rules.Add(sheet.File + "|" + rule.BodyText(selectors));
            }

        // Design tokens: the effective value at the root (cascade order) plus the definitions in the included rules, transitively.
        var root = RootTokens(theme, direction);
        var local = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        // Root rules (:root, [data-theme=…]) define the tokens by cascade (RootTokens); only other rules add local definitions.
        foreach (var rule in included.Where(r => !r.Selectors.All(s => s.IsRoot)))
            foreach (var (name, value) in rule.Declarations.Where(d => d.Key.StartsWith("--", StringComparison.Ordinal)))
            {
                if (!local.TryGetValue(name, out var list)) local[name] = list = [];
                list.Add(value);
            }
        var tokens = new SortedSet<string>(StringComparer.Ordinal);
        var pending = new Queue<string>(included.SelectMany(r => r.Uses));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (pending.Count > 0)
        {
            var name = pending.Dequeue();
            if (!seen.Add(name)) continue;
            var values = new List<string>();
            if (root.TryGetValue(name, out var rootValue)) values.Add(rootValue);
            if (local.TryGetValue(name, out var localValues)) values.AddRange(localValues);
            if (values.Count == 0) values.Add("(undefined)");
            foreach (var value in values)
            {
                tokens.Add(name + ":" + value);
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(value, @"var\(\s*(--[\w-]+)")) pending.Enqueue(m.Groups[1].Value);
            }
        }

        var animations = included.SelectMany(r => r.Animations).ToHashSet(StringComparer.Ordinal);
        var keyframes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (sheet, _) in sheets)
            foreach (var rule in sheet.Rules.Where(r => r.IsKeyframes && r.KeyframesName is { } n && animations.Contains(n)))
                keyframes.Add(rule.Prelude + "{" + rule.AtBody + "}");
        return (rules, tokens, keyframes);
    }

    private static bool Matches(CssSelector selector, ShotDeps deps)
    {
        if (selector.IsGlobal) return true;
        bool Known(string c) => deps.Classes.Contains(c) || deps.ClassPrefixes.Any(p => c.StartsWith(p, StringComparison.Ordinal));
        return selector.Classes.All(Known) && selector.DataAttributes.All(deps.DataAttributes.Contains) && selector.AnyOf.All(g => g.Any(Known));
    }

    /// <summary>The effective value of every design token defined at the document root in a theme and direction (last definition wins).</summary>
    private Dictionary<string, string> RootTokens(string theme, string direction)
    {
        if (rootTokens.TryGetValue((theme, direction), out var cached)) return cached;
        var themeScope = theme == "dark" ? Scope.Dark : Scope.Light;
        var dirScope = direction == "rtl" ? Scope.Rtl : Scope.Ltr;
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var sheet in model.GlobalSheets)
            foreach (var rule in sheet.Rules)
            {
                if (rule.AtBody is not null || !rule.AppliesToViewport(ViewportMin, ViewportMax)) continue;
                if (rule.MediaTheme != Scope.Any && rule.MediaTheme != themeScope) continue;
                var applies = rule.Selectors.Any(s => (s.IsRoot || s.IsGlobal && s.Text is "body" or "html")
                    && (s.Theme == Scope.Any || s.Theme == themeScope) && (s.Direction == Scope.Any || s.Direction == dirScope));
                if (!applies) continue;
                foreach (var (name, value) in rule.Declarations.Where(d => d.Key.StartsWith("--", StringComparison.Ordinal))) result[name] = value;
            }
        rootTokens[(theme, direction)] = result;
        return result;
    }

    public string Text(ShotDeps deps, string language)
    {
        if (textCache.TryGetValue((deps, language), out var cached)) return cached;
        var lang = model.Language(language);
        var parts = new List<KeyValuePair<string, string>>
        {
            KeyValuePair.Create("strings", model.Resx.HashOf(language, deps.Keys)),
            KeyValuePair.Create("direction", lang.Direction),
        };
        foreach (var face in FontsFor(deps, language))
        {
            parts.Add(KeyValuePair.Create("face:" + face.Rule.File + "#" + Hashing.Sha256(face.Rule.AtBody ?? ""), ""));
            foreach (var file in face.Files) parts.Add(KeyValuePair.Create(file, model.HashOf(file)));
        }
        return textCache[(deps, language)] = Hashing.Combine(parts);
    }

    /// <summary>The font faces a screenshot uses in a language: those covering the language's strings or plain ASCII (names, numbers, code).</summary>
    public IEnumerable<FontFace> FontsFor(ShotDeps deps, string language)
    {
        var characters = new HashSet<int>(model.Resx.CharactersOf(language, deps.Keys));
        for (var c = 0x20; c < 0x7F; c++) characters.Add(c);
        return model.Fonts.Where(f => f.Covers(characters));
    }

    public string Data(string step)
    {
        if (dataHashes.TryGetValue(step, out var cached)) return cached;
        var files = model.Config.Capture.Engine.Concat(model.Config.Capture.StepInputs.GetValueOrDefault(step) ?? []);
        return dataHashes[step] = model.HashOfAll(files);
    }

    public string Capture(ShotDeps deps) => deps.Capture is { } call
        ? Hashing.Combine([KeyValuePair.Create("call", call.Text), KeyValuePair.Create("file", model.Captures.Remainders.GetValueOrDefault(call.File) ?? "")])
        : "none";

    public string Compose() => composeHash ??= model.HashOfAll(model.Config.Capture.Compose);
}
