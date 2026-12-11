// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Analysis;

/// <summary>
/// One unit of UI source: a Razor component (its <c>.razor</c>, code-behind <c>.razor.cs</c> and scoped <c>.razor.css</c>) or a C# type
/// file that components use (helpers, icon sets, formatting). What it renders and needs, found by static analysis of the text.
/// </summary>
public sealed class UiUnit
{
    public required string Name { get; init; }
    public required bool IsComponent { get; init; }
    /// <summary>The markup and code files (not the scoped style sheet).</summary>
    public required List<string> Files { get; init; }
    public string? ScopedCss { get; init; }
    public required string Text { get; init; }
    public List<string> Routes { get; } = [];
    public string? Layout { get; set; }
    public HashSet<string> Children { get; } = new(StringComparer.Ordinal);
    public HashSet<string> TypeRefs { get; } = new(StringComparer.Ordinal);
    /// <summary>References to members of member-level types (<c>Icons.Search</c>).</summary>
    public HashSet<string> MemberRefs { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Literals { get; } = new(StringComparer.Ordinal);
    public HashSet<string> LiteralPrefixes { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Classes { get; } = new(StringComparer.Ordinal);
    public HashSet<string> ClassPrefixes { get; } = new(StringComparer.Ordinal);
    public HashSet<string> DataAttributes { get; } = new(StringComparer.Ordinal);
    public HashSet<string> TestIds { get; } = new(StringComparer.Ordinal);
    /// <summary>Stable catalog ids the component renders (<c>data-ui-id="…"</c>, AGENTS.md "Stable UI ids").</summary>
    public HashSet<string> UiIds { get; } = new(StringComparer.Ordinal);
    public HashSet<string> TestIdPrefixes { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Ids { get; } = new(StringComparer.Ordinal);
    public HashSet<string> InteropApis { get; } = new(StringComparer.Ordinal);
    public HashSet<string> AssetRefs { get; } = new(StringComparer.Ordinal);
    /// <summary>Types declared in a type file.</summary>
    public HashSet<string> Declares { get; } = new(StringComparer.Ordinal);
    /// <summary>Member-level type: <c>public const string X = …</c> members by name (their text); the rest of the file is member <c>*</c>.</summary>
    public Dictionary<string, string>? Members { get; set; }
}

/// <summary>
/// The component graph of the web UI: every component with the components it renders, the types and icon members it uses, its routes
/// and layout, and the classes, data attributes, test ids, element ids, script APIs and static files it renders or references.
/// </summary>
public sealed partial class RazorGraph
{
    public IReadOnlyDictionary<string, UiUnit> Units { get; }
    public IReadOnlyDictionary<string, UiUnit> TypesByName { get; }
    public string DefaultLayout { get; }

    public RazorGraph(IRepoFiles files, MediaConfig config)
    {
        DefaultLayout = config.Web.DefaultLayout;
        var units = new Dictionary<string, UiUnit>(StringComparer.Ordinal);
        var components = files.List(config.Web.Components);
        var all = new HashSet<string>(components, StringComparer.Ordinal);
        foreach (var razor in components.Where(f => f.EndsWith(".razor", StringComparison.Ordinal)))
        {
            var name = Path.GetFileNameWithoutExtension(razor);
            var unitFiles = new List<string> { razor };
            if (all.Contains(razor + ".cs")) unitFiles.Add(razor + ".cs");
            var css = all.Contains(razor + ".css") ? razor + ".css" : null;
            var text = string.Join("\n", unitFiles.Select(f => files.ReadText(f) ?? ""));
            // Two components of the same name in different folders: the second gets its folder as a prefix.
            var key = units.ContainsKey(name) ? Path.GetFileName(Path.GetDirectoryName(razor)) + "/" + name : name;
            units[key] = new UiUnit { Name = key, IsComponent = true, Files = unitFiles, ScopedCss = css, Text = text };
        }
        var typeFiles = config.Web.TypeSources.SelectMany(p => files.List(p))
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) && !f.EndsWith(".razor.cs", StringComparison.Ordinal))
            .Where(f => !f.Contains("/Properties/", StringComparison.Ordinal))
            .Distinct().ToList();
        var types = new Dictionary<string, UiUnit>(StringComparer.Ordinal);
        foreach (var file in typeFiles)
        {
            var text = files.ReadText(file) ?? "";
            var unit = new UiUnit { Name = file, IsComponent = false, Files = [file], Text = text };
            foreach (Match m in TypeDeclaration().Matches(text))
            {
                var typeName = m.Groups["n"].Value;
                if (config.Web.IgnoredTypes.Contains(typeName) || units.ContainsKey(typeName)) continue;
                unit.Declares.Add(typeName);
                types.TryAdd(typeName, unit);
            }
            if (unit.Declares.Count == 0) continue;
            var consts = ConstMember().Matches(text);
            if (consts.Count >= 5 && StaticClass().IsMatch(text))
            {
                unit.Members = new Dictionary<string, string>(StringComparer.Ordinal);
                var rest = text;
                foreach (Match m in consts)
                {
                    unit.Members[m.Groups["n"].Value] = m.Value;
                    rest = rest.Replace(m.Value, "", StringComparison.Ordinal);
                }
                unit.Members["*"] = rest;
            }
            units[file] = unit;
        }
        Units = units;
        TypesByName = types;
        var componentNames = units.Values.Where(u => u.IsComponent).Select(u => u.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var unit in units.Values) Analyze(unit, componentNames, types);
    }

    private static void Analyze(UiUnit unit, HashSet<string> components, Dictionary<string, UiUnit> types)
    {
        var text = unit.Text;
        if (unit.IsComponent)
        {
            foreach (Match m in PageDirective().Matches(text)) unit.Routes.Add(m.Groups[1].Value);
            if (LayoutDirective().Match(text) is { Success: true } layout) unit.Layout = layout.Groups[1].Value.Split('.')[^1];
            foreach (Match m in ChildTag().Matches(text))
                if (components.Contains(m.Groups[1].Value) && m.Groups[1].Value != unit.Name) unit.Children.Add(m.Groups[1].Value);
            if (InheritsDirective().Match(text) is { Success: true } inherits) unit.TypeRefs.Add(inherits.Groups[1].Value.Split('.')[^1].Split('<')[0]);
        }
        foreach (Match m in Identifier().Matches(text))
        {
            var word = m.Value;
            if (word == unit.Name) continue;
            if (components.Contains(word))
            {
                // A component named in code: typeof(X), a generic argument (Show<X>), a static member (X.Something).
                var before = m.Index > 0 ? text[Math.Max(0, m.Index - 7)..m.Index] : "";
                var after = m.Index + word.Length < text.Length ? text[m.Index + word.Length] : ' ';
                if (before.EndsWith("typeof(", StringComparison.Ordinal) || (before.EndsWith('<') && after is '>' or ',') || after == '.')
                    unit.Children.Add(word);
            }
            else if (types.TryGetValue(word, out var type) && !ReferenceEquals(type, unit))
            {
                unit.TypeRefs.Add(word);
                if (type.Members is not null)
                {
                    // Type.Member: only these members (a member that is not a constant: the rest of the file).
                    var after = text.AsSpan(m.Index + word.Length);
                    if (after.Length > 1 && after[0] == '.')
                    {
                        var member = MemberName().Match(text, m.Index + word.Length + 1);
                        if (member.Success && member.Index == m.Index + word.Length + 1)
                            unit.MemberRefs.Add(word + "." + (type.Members.ContainsKey(member.Value) ? member.Value : "*"));
                    }
                    else unit.MemberRefs.Add(word + ".*");
                }
            }
        }
        foreach (Match m in Literal().Matches(text)) unit.Literals.Add(m.Groups[1].Value);
        foreach (Match m in InterpolatedPrefix().Matches(text)) unit.LiteralPrefixes.Add(m.Groups[1].Value);
        foreach (Match m in CiClass().Matches(text))
        {
            var end = m.Index + m.Length;
            if (end < text.Length && text[end] is '@' or '{') unit.ClassPrefixes.Add(m.Value);
            else unit.Classes.Add(m.Value.TrimEnd('-'));
        }
        foreach (Match m in ClassAttribute().Matches(text))
            foreach (var word in m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (PlainClass().IsMatch(word)) unit.Classes.Add(word);
        foreach (Match m in DataAttribute().Matches(text)) unit.DataAttributes.Add(m.Value.TrimEnd('-'));
        foreach (Match m in TestId().Matches(text))
        {
            var value = m.Groups[1].Value;
            var at = value.IndexOfAny(['@', '{']);
            if (at < 0) unit.TestIds.Add(value);
            else if (at > 0) unit.TestIdPrefixes.Add(value[..at]);
        }
        // Test ids passed as a parameter (TestId="x") or built in code ("data-testid", "x").
        foreach (Match m in TestIdParameter().Matches(text)) unit.TestIds.Add(m.Groups[1].Value);
        foreach (Match m in ElementId().Matches(text)) unit.Ids.Add(m.Groups[1].Value);
        foreach (Match m in UiIdAttribute().Matches(text)) unit.UiIds.Add(m.Groups[1].Value);
        foreach (Match m in Interop().Matches(text)) unit.InteropApis.Add(m.Groups[1].Value);
        // A path at the end of a sentence in a comment ("… js/passkeys.js.") without its full stop.
        foreach (Match m in AssetRef().Matches(text)) unit.AssetRefs.Add(m.Value.TrimEnd('.'));
    }

    /// <summary>The page components of a route (<c>/admin/ai-models</c>; parameters and the query are ignored).</summary>
    public IReadOnlyList<UiUnit> PagesFor(string url)
    {
        var path = url.Split('?', '#')[0].TrimEnd('/');
        if (path.Length == 0) path = "/";
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var exact = new List<UiUnit>();
        var templated = new List<UiUnit>();
        foreach (var unit in Units.Values.Where(u => u.Routes.Count > 0))
            foreach (var route in unit.Routes)
            {
                var parts = route.Split('?')[0].Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0 && segments.Length == 0) { exact.Add(unit); continue; }
                var optional = parts.Count(p => p.EndsWith("?}", StringComparison.Ordinal));
                if (segments.Length > parts.Length || segments.Length < parts.Length - optional) continue;
                var ok = true;
                var literal = true;
                for (var i = 0; i < segments.Length; i++)
                {
                    if (parts[i].StartsWith('{')) { literal = false; continue; }
                    if (!string.Equals(parts[i], segments[i], StringComparison.OrdinalIgnoreCase)) { ok = false; break; }
                }
                if (ok) (literal && parts.Length == segments.Length ? exact : templated).Add(unit);
            }
        if (exact.Count > 0 || templated.Count > 0) return (exact.Count > 0 ? exact : templated).Distinct().ToList();
        // The capture names a page without its parameters (/documents for /documents/{Id}): the routes that start with it.
        return Units.Values.Where(u => u.Routes.Any(r =>
        {
            var parts = r.Split('?')[0].Split('/', StringSplitOptions.RemoveEmptyEntries);
            return segments.Length > 0 && parts.Length > segments.Length && parts.Skip(segments.Length).All(p => p.StartsWith('{'))
                   && parts.Take(segments.Length).Zip(segments).All(p => string.Equals(p.First, p.Second, StringComparison.OrdinalIgnoreCase));
        })).ToList();
    }

    public string LayoutOf(UiUnit page) => page.Layout ?? DefaultLayout;

    /// <summary>
    /// The components whose markup carries a token of a CSS selector: test ids, element ids (also behind <c>aria-labelledby</c>),
    /// classes. The most specific kind found wins (test id, then id, then all classes of the first compound selector).
    /// </summary>
    public (IReadOnlyList<UiUnit> Units, string Resolution) Resolve(string selector)
    {
        var plain = selector.StartsWith("union:", StringComparison.Ordinal) ? selector[6..] : selector;
        var uiIds = UiIdSelector().Matches(plain).Select(m => m.Groups[1].Value.Trim('"', '\'')).ToList();
        if (uiIds.Count > 0)
        {
            var found = Units.Values.Where(u => u.IsComponent && uiIds.Any(u.UiIds.Contains)).ToList();
            if (found.Count > 0) return (found, "ui-id");
        }
        var testIds = TestIdSelector().Matches(plain).Select(m => m.Groups[1].Value.Trim('"', '\'')).ToList();
        if (testIds.Count > 0)
        {
            var found = Units.Values.Where(u => u.IsComponent && testIds.Any(t => u.TestIds.Contains(t) || u.TestIdPrefixes.Any(p => t.StartsWith(p, StringComparison.Ordinal)))).ToList();
            if (found.Count > 0) return (found, "testid");
        }
        var ids = IdSelector().Matches(plain).Select(m => m.Groups[1].Value)
            .Concat(LabelledBy().Matches(plain).Select(m => m.Groups[1].Value.Trim('"', '\''))).ToList();
        if (ids.Count > 0)
        {
            var found = Units.Values.Where(u => u.IsComponent && ids.Any(u.Ids.Contains)).ToList();
            if (found.Count > 0) return (found, "id");
        }
        var first = CssSheet.SplitOutside(plain, ',').FirstOrDefault() ?? "";
        var classes = ClassSelector().Matches(first).Select(m => m.Groups[1].Value).ToList();
        if (classes.Count > 0)
        {
            // The component that has the last compound's classes (the element itself).
            var compounds = first.Split([' ', '>', '+', '~'], StringSplitOptions.RemoveEmptyEntries);
            for (var i = compounds.Length - 1; i >= 0; i--)
            {
                // Classes no markup names literally (state classes set in code) do not narrow the search.
                var own = ClassSelector().Matches(compounds[i]).Select(m => m.Groups[1].Value)
                    .Where(c => Units.Values.Any(u => u.Classes.Contains(c) || u.ClassPrefixes.Any(p => c.StartsWith(p, StringComparison.Ordinal)))).ToList();
                if (own.Count == 0) continue;
                var found = Units.Values.Where(u => u.IsComponent && own.All(c => u.Classes.Contains(c) || u.ClassPrefixes.Any(p => c.StartsWith(p, StringComparison.Ordinal)))).ToList();
                if (found.Count > 0) return (found, "class");
            }
        }
        return ([], "unresolved");
    }

    [GeneratedRegex(@"(?:public|internal|private|protected)?\s*(?:static\s+|sealed\s+|abstract\s+|partial\s+|readonly\s+)*(?:class|record(?:\s+struct)?|struct|enum|interface)\s+(?<n>[A-Z]\w*)")]
    private static partial Regex TypeDeclaration();

    [GeneratedRegex(@"(?m)^\s*public\s+const\s+string\s+(?<n>\w+)\s*=\s*""[^""]*"";[^\n]*$")]
    private static partial Regex ConstMember();

    [GeneratedRegex(@"\bstatic\s+(?:partial\s+)?class\b")]
    private static partial Regex StaticClass();

    [GeneratedRegex(@"(?m)^@page\s+""([^""]+)""")]
    private static partial Regex PageDirective();

    [GeneratedRegex(@"(?m)^@layout\s+([\w.]+)")]
    private static partial Regex LayoutDirective();

    [GeneratedRegex(@"(?m)^@inherits\s+([\w.<>]+)")]
    private static partial Regex InheritsDirective();

    [GeneratedRegex(@"<([A-Z][A-Za-z0-9]*)[\s/>]")]
    private static partial Regex ChildTag();

    [GeneratedRegex(@"\b[A-Z][A-Za-z0-9]*\b")]
    private static partial Regex Identifier();

    [GeneratedRegex(@"\G[A-Za-z_]\w*")]
    private static partial Regex MemberName();

    [GeneratedRegex(@"""([A-Za-z][A-Za-z0-9_.:]{1,120})""")]
    private static partial Regex Literal();

    [GeneratedRegex(@"\$@?""([A-Za-z][A-Za-z0-9_.]{2,80})\{")]
    private static partial Regex InterpolatedPrefix();

    [GeneratedRegex(@"\bci-[a-z0-9][a-z0-9-]*")]
    private static partial Regex CiClass();

    [GeneratedRegex(@"\bclass=""([^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex ClassAttribute();

    [GeneratedRegex(@"^[a-z][a-z0-9_-]*$")]
    private static partial Regex PlainClass();

    [GeneratedRegex(@"\bdata-[a-z0-9][a-z0-9-]*")]
    private static partial Regex DataAttribute();

    [GeneratedRegex(@"data-testid=""([^""]+)""")]
    private static partial Regex TestId();

    [GeneratedRegex(@"(?:TestId|data-testid""\s*,)\s*=?\s*""([a-z0-9][a-z0-9-]*)""")]
    private static partial Regex TestIdParameter();

    [GeneratedRegex(@"\b(?:id|Id)=""([A-Za-z][\w-]*)""")]
    private static partial Regex ElementId();

    [GeneratedRegex(@"""ci\.([a-zA-Z]+)")]
    private static partial Regex Interop();

    [GeneratedRegex(@"(?<![\w/])(?:img|lib|js|css|fonts)/[\w./@-]+")]
    private static partial Regex AssetRef();

    [GeneratedRegex(@"\bdata-ui-id=""([a-z0-9][a-z0-9.-]*)""")]
    private static partial Regex UiIdAttribute();

    [GeneratedRegex(@"\[data-ui-id=([^\]\s]+)\]")]
    private static partial Regex UiIdSelector();

    [GeneratedRegex(@"\[data-testid=([^\]\s]+)\]")]
    private static partial Regex TestIdSelector();

    [GeneratedRegex(@"#([A-Za-z][\w-]*)")]
    private static partial Regex IdSelector();

    [GeneratedRegex(@"\[aria-labelledby=([^\]\s]+)\]")]
    private static partial Regex LabelledBy();

    [GeneratedRegex(@"\.([A-Za-z_][\w-]*)")]
    private static partial Regex ClassSelector();
}
