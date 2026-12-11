// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Catalog;

/// <summary>How a settings key of the catalog was resolved, and the named parts its hash covers.</summary>
public sealed record SettingResolution(string Key, string How, IReadOnlyList<KeyValuePair<string, string>> Parts)
{
    public bool Resolved => How != "unresolved";
}

/// <summary>
/// The exact definition of each setting a feature lists, for its fingerprint. A key is resolved to what defines and reads that key,
/// never to every line that contains its last word (an unrelated <c>Enabled</c> property elsewhere changes nothing):
/// <list type="bullet">
/// <item>a configuration path (<c>ContextIndex:Monitoring:Enabled</c>) starts at the type bound to its longest bound section (a class with
/// <c>const string SectionName = "ContextIndex"</c>, or <c>GetSection("…").Get&lt;T&gt;()</c>) and follows the properties
/// (<c>ContextIndexOptions.Monitoring</c> → <c>MonitoringOptions.Enabled</c>); a section read key by key
/// (<c>GetSection("ContextIndex:RateLimiting")</c> + <c>GetValue&lt;int?&gt;("AuthPermitLimit")</c>) contributes the lines naming that key in
/// that file. The value at the path in the JSON files and the lines naming the full path (or its <c>ContextIndex__A__B</c> form) count too;</item>
/// <item>a runtime setting (<c>runtime:ChatSettings.Limits</c>, <c>runtime:NotificationSettings.Channels.&lt;channel&gt;.MinSeverity</c>)
/// starts at that class;</item>
/// <item>any other name (<c>OTEL_EXPORTER_OTLP_ENDPOINT</c>) is the lines naming exactly that name.</item>
/// </list>
/// A resolved property contributes its declaration (type, attributes, default value) and that of every property on the way, the
/// members of its own type when that type is declared in the sources (a nested settings object, an enum), the lines of its declaring
/// type that use it, and the lines reading it through its parent property (<c>Monitoring.Enabled</c>; a bare <c>.Enabled</c> is read
/// on any object, so it does not count). Comments never count; the code that uses a setting in a feature is one of its sources.
/// A section is bound by a constant whose name contains <c>Section</c> (<c>SectionName</c>), not by any constant of that value.
/// </summary>
public sealed partial class SettingsIndex(IRepoFiles files, string prefix = "src/")
{
    /// <summary>Marks the settings part of a fingerprint made by this rule; an older settings part is recorded again, not reported.</summary>
    public const string Version = "s2";

    private const string RuntimePrefix = "runtime:";
    private Model? model;
    private readonly Dictionary<string, SettingResolution> cache = new(StringComparer.Ordinal);

    public string HashOf(string key) => Hashing.Combine(Resolve(key).Parts);

    /// <summary>The keys of these features that do not resolve to any definition (a renamed property, a typo in the catalog).</summary>
    public IReadOnlyList<string> Unresolved(IEnumerable<string> keys) =>
        keys.Distinct(StringComparer.Ordinal).Where(k => !Resolve(k).Resolved).Order(StringComparer.Ordinal).ToList();

    public SettingResolution Resolve(string key)
    {
        if (cache.TryGetValue(key, out var known)) return known;
        model ??= new Model(files, prefix);
        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        string? how;
        if (key.StartsWith(RuntimePrefix, StringComparison.Ordinal))
        {
            var segments = key[RuntimePrefix.Length..].Split('.');
            how = model.Types(segments[0]) is { Count: > 0 } start && ResolvePath(start, segments[1..], null, parts) ? "runtime " + segments[0] : null;
        }
        else if (key.Contains(':', StringComparison.Ordinal))
        {
            how = ResolveConfiguration(key, parts);
            var env = key.Replace(":", "__", StringComparison.Ordinal);
            AddLines("path", model.CodeLinesMatching(PathPattern(key), key.Split(':')[^1]), parts);
            AddLines("env", model.CodeLinesMatching(new Regex(@"(?<![\w])" + Regex.Escape(env) + @"(?![\w])", RegexOptions.IgnoreCase), env), parts);
            AddJson(key, parts);
            // Read by its full path only (configuration.GetValue<TimeSpan?>("ContextIndex:Security:X")), or only given in a JSON file.
            if (how is null && parts.Count > 0) how = "path";
        }
        else
        {
            AddLines("name", model.CodeLinesMatching(new Regex(@"(?<![\w])" + Regex.Escape(key) + @"(?![\w])"), key), parts);
            how = parts.Count > 0 ? "name" : null;
        }
        var resolution = how is null
            ? new SettingResolution(key, "unresolved", [KeyValuePair.Create("unresolved", key)])
            : new SettingResolution(key, how, parts.OrderBy(p => p.Key, StringComparer.Ordinal).ToList());
        cache[key] = resolution;
        return resolution;
    }

    // ------------------------------------------------------------------ configuration paths

    private string? ResolveConfiguration(string key, Dictionary<string, string> parts)
    {
        var segments = key.Split(':');
        for (var length = segments.Length; length >= 1; length--)
        {
            var section = string.Join(':', segments[..length]);
            var rest = segments[length..];
            var (types, keyedFiles) = model!.Bindings(section);
            if (types.Count > 0)
            {
                var attempt = new Dictionary<string, string>(StringComparer.Ordinal);
                if (ResolvePath(types, rest, null, attempt))
                {
                    foreach (var p in attempt) parts[p.Key] = p.Value;
                    return "section " + section + " (" + string.Join(", ", types.Select(t => t.Name).Distinct()) + ")";
                }
            }
            if (rest.Length > 0 && keyedFiles.Count > 0)
            {
                // A section read key by key: GetValue<T>("Key"), section["Key"].
                var literal = new Regex("\"" + Regex.Escape(string.Join(':', rest)) + "\"", RegexOptions.IgnoreCase);
                var lines = keyedFiles.SelectMany(f => f.LinesMatching(literal)).ToList();
                if (lines.Count > 0)
                {
                    AddLines("keyed", lines, parts);
                    return "keyed reads of " + section;
                }
            }
        }
        return null;
    }

    private static Regex PathPattern(string key) => new(@"(?<![\w:])" + Regex.Escape(key) + @"(?![\w])", RegexOptions.IgnoreCase);

    private void AddJson(string key, Dictionary<string, string> parts)
    {
        var segments = key.Split(':');
        foreach (var (path, document) in model!.Json)
        {
            var element = document.RootElement;
            var found = true;
            foreach (var segment in segments)
            {
                if (element.ValueKind != JsonValueKind.Object) { found = false; break; }
                var next = element.EnumerateObject().FirstOrDefault(p => string.Equals(p.Name, segment, StringComparison.OrdinalIgnoreCase));
                if (next.Value.ValueKind == JsonValueKind.Undefined) { found = false; break; }
                element = next.Value;
            }
            if (found) parts["json:" + path] = JsonSerializer.Serialize(element);
        }
    }

    private static void AddLines(string kind, IEnumerable<(string Path, string Line)> lines, Dictionary<string, string> parts)
    {
        foreach (var group in lines.GroupBy(l => l.Path, StringComparer.Ordinal))
        {
            var i = 0;
            foreach (var (_, line) in group) parts[$"{kind}:{group.Key}#{i++}"] = line;
        }
    }

    // ------------------------------------------------------------------ properties

    /// <summary>Follows <paramref name="segments"/> through the properties of <paramref name="start"/>; false if one does not exist.</summary>
    private bool ResolvePath(IReadOnlyList<TypeDecl> start, IReadOnlyList<string> segments, string? parentName, Dictionary<string, string> parts)
    {
        var current = start;
        (TypeDecl Owner, Member Member)? last = null;
        var parent = parentName;
        foreach (var segment in segments)
        {
            if (segment.StartsWith('<')) continue; // a dictionary key or list item: the element type was entered with the property
            var found = current.SelectMany(t => model!.MembersWithBases(t)).Where(m => string.Equals(m.Member.Name, segment, StringComparison.OrdinalIgnoreCase)).ToList();
            if (found.Count == 0) return false;
            foreach (var (owner, member) in found) parts[$"decl:{owner.Name}.{member.Name}"] = member.Declaration;
            if (last is { } previous) parent = previous.Member.Name;
            last = found[0];
            current = found.SelectMany(f => model!.TypesIn(f.Member.Type)).Distinct().ToList();
        }
        if (last is { } final)
        {
            AddReaders(final.Owner, final.Member.Name, parent, parts);
            foreach (var type in current) Expand(type, parts, depth: 0, []);
        }
        else
        {
            // The key is the section itself: everything its type declares.
            foreach (var type in start) Expand(type, parts, depth: 0, []);
        }
        return true;
    }

    private void Expand(TypeDecl type, Dictionary<string, string> parts, int depth, HashSet<TypeDecl> seen)
    {
        if (depth > 3 || !seen.Add(type)) return;
        foreach (var member in type.Members)
        {
            parts[$"type:{type.Name}.{member.Name}"] = member.Declaration;
            foreach (var inner in model!.TypesIn(member.Type)) Expand(inner, parts, depth + 1, seen);
        }
    }

    private void AddReaders(TypeDecl owner, string property, string? parent, Dictionary<string, string> parts)
    {
        // Its own uses in the declaring type (Enabled, this.Enabled), not those of other objects (WebSearch.Enabled).
        var word = new Regex(@"(?<![\w.])" + Regex.Escape(property) + @"(?![\w])|\bthis\." + Regex.Escape(property) + @"(?![\w])");
        AddLines("use:" + owner.Name, owner.File.LinesMatching(word, owner.BodyStart, owner.BodyEnd), parts);
        // Read through its parent property (options.Monitoring.Enabled). A bare ".Enabled" is not enough: it is read on any object.
        if (parent is not null)
            AddLines("read", model!.CodeLinesMatching(new Regex(@"(?<![\w])" + Regex.Escape(parent) + @"\??\." + Regex.Escape(property) + @"(?![\w])"), property), parts);
    }

    // ------------------------------------------------------------------ the source model

    private sealed record Member(string Name, string Type, string Declaration);

    private sealed class TypeDecl(string name, SourceFile file, int bodyStart, int bodyEnd, bool isStatic, IReadOnlyList<string> bases)
    {
        public string Name { get; } = name;
        public SourceFile File { get; } = file;
        public int BodyStart { get; } = bodyStart;
        public int BodyEnd { get; } = bodyEnd;
        public bool IsStatic { get; } = isStatic;
        public IReadOnlyList<string> Bases { get; } = bases;
        public List<Member> Members { get; } = [];
    }

    private sealed partial class Model
    {
        private readonly Dictionary<string, (IReadOnlyList<TypeDecl>, IReadOnlyList<SourceFile>)> bindings = new(StringComparer.Ordinal);
        public List<SourceFile> Sources { get; } = [];
        public List<(string Path, JsonDocument Document)> Json { get; } = [];
        private readonly Dictionary<string, List<TypeDecl>> types = new(StringComparer.Ordinal);

        public Model(IRepoFiles files, string prefix)
        {
            foreach (var path in files.List(prefix))
            {
                if (path.EndsWith(".cs", StringComparison.Ordinal))
                {
                    var file = new SourceFile(path, IRepoFiles.Decode(files.ReadBytes(path) ?? []));
                    Sources.Add(file);
                    foreach (var type in file.ParseTypes())
                        (types.TryGetValue(type.Name, out var list) ? list : types[type.Name] = []).Add(type);
                }
                else if (path.EndsWith(".json", StringComparison.Ordinal))
                {
                    try
                    {
                        Json.Add((path, JsonDocument.Parse(IRepoFiles.Decode(files.ReadBytes(path) ?? []),
                            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })));
                    }
                    catch (JsonException)
                    {
                        // Not a configuration file the tool can read: it defines no setting.
                    }
                }
            }
        }

        public IReadOnlyList<TypeDecl> Types(string name) => types.TryGetValue(name, out var list) ? list : [];

        /// <summary>The types of the sources named in a type expression (<c>Dictionary&lt;string, ChannelSettings&gt;</c> → ChannelSettings).</summary>
        public IReadOnlyList<TypeDecl> TypesIn(string type) =>
            Identifier().Matches(type).Select(m => m.Value).Distinct().SelectMany(Types).ToList();

        public IEnumerable<(TypeDecl Owner, Member Member)> MembersWithBases(TypeDecl type, int depth = 0)
        {
            foreach (var m in type.Members) yield return (type, m);
            if (depth > 4) yield break;
            foreach (var b in type.Bases.SelectMany(Types).Where(b => b != type))
                foreach (var inherited in MembersWithBases(b, depth + 1))
                    yield return inherited;
        }

        /// <summary>The types bound to a configuration section, and the files that read it key by key.</summary>
        public (IReadOnlyList<TypeDecl> Types, IReadOnlyList<SourceFile> Keyed) Bindings(string section)
        {
            if (bindings.TryGetValue(section, out var known)) return known;
            var bound = new List<TypeDecl>();
            var keyed = new List<SourceFile>();
            var literal = "\"" + section + "\"";
            var constant = new Regex(@"\bconst\s+string\s+\w*Section\w*\s*=\s*" + Regex.Escape(literal) + @"\s*;");
            var getSection = new Regex(@"GetSection\(\s*" + Regex.Escape(literal) + @"\s*\)(?<typed>\s*\.\s*(?:Get|Bind)<\s*(?<type>[\w.]+)\s*>)?");
            var configure = new Regex(@"Configure<\s*(?<type>[\w.]+)\s*>\([^;]*GetSection\(\s*" + Regex.Escape(literal) + @"\s*\)");
            var last = section.Split(':')[^1];
            foreach (var file in Sources)
            {
                if (!file.Identifiers.Contains(last) || !file.Code.Contains(literal, StringComparison.Ordinal)) continue;
                foreach (Match m in constant.Matches(file.Code))
                {
                    if (file.TypeAt(m.Index) is not { } holder) continue;
                    if (!holder.IsStatic) bound.Add(holder);
                    else
                        foreach (Match g in GetTyped().Matches(file.Code[holder.BodyStart..holder.BodyEnd]))
                            bound.AddRange(Types(g.Groups["type"].Value.Split('.')[^1]));
                }
                foreach (Match m in getSection.Matches(file.Code))
                {
                    if (m.Groups["typed"].Success) bound.AddRange(Types(m.Groups["type"].Value.Split('.')[^1]));
                    else keyed.Add(file);
                }
                foreach (Match m in configure.Matches(file.Code)) bound.AddRange(Types(m.Groups["type"].Value.Split('.')[^1]));
            }
            return bindings[section] = (bound.Distinct().ToList(), keyed.Distinct().ToList());
        }

        /// <summary>Lines matching the pattern, in the files that contain the identifier the pattern needs.</summary>
        public IEnumerable<(string Path, string Line)> CodeLinesMatching(Regex pattern, string identifier) =>
            Sources.Where(f => f.Identifiers.Contains(identifier)).SelectMany(f => f.LinesMatching(pattern));

        [GeneratedRegex(@"[A-Za-z_]\w*")]
        private static partial Regex Identifier();

        [GeneratedRegex(@"\.\s*(?:Get|Bind)<\s*(?<type>[\w.]+)\s*>\s*\(")]
        private static partial Regex GetTyped();
    }

    /// <summary>A C# file with its comments blanked (<see cref="Code"/>) and with its comments and literals blanked (<see cref="Shape"/>),
    /// both of the original length, so that offsets agree.</summary>
    private sealed partial class SourceFile
    {
        public string Path { get; }
        public string Code { get; }
        public string Shape { get; }
        private readonly List<TypeDecl> declared = [];
        private HashSet<string>? identifiers;

        /// <summary>The identifiers of the code, string contents included (configuration keys are strings), comments not.</summary>
        public HashSet<string> Identifiers => identifiers ??= Identifier().Matches(Code).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);

        public SourceFile(string path, string text)
        {
            Path = path;
            (Code, Shape) = Blank(text.Replace("\r\n", "\n", StringComparison.Ordinal));
        }

        public TypeDecl? TypeAt(int offset) =>
            declared.Where(t => t.BodyStart <= offset && offset < t.BodyEnd).OrderBy(t => t.BodyEnd - t.BodyStart).FirstOrDefault();

        public IEnumerable<(string Path, string Line)> LinesMatching(Regex pattern) => LinesMatching(pattern, 0, Code.Length);

        public IEnumerable<(string Path, string Line)> LinesMatching(Regex pattern, int from, int to)
        {
            var start = from == 0 ? 0 : Code.LastIndexOf('\n', Math.Max(0, from - 1)) + 1;
            while (start < to)
            {
                var end = Code.IndexOf('\n', start);
                if (end < 0) end = Code.Length;
                var line = Code[start..end];
                if (pattern.IsMatch(line) && Collapse(line) is { Length: > 0 } text)
                    yield return (Path, text);
                start = end + 1;
            }
        }

        public IEnumerable<TypeDecl> ParseTypes()
        {
            foreach (Match m in TypeDeclaration().Matches(Shape))
            {
                var name = m.Groups["name"].Value;
                var p = m.Index + m.Length;
                p = SkipSpace(p);
                if (p < Shape.Length && Shape[p] == '<') p = SkipSpace(Matching(p, '<', '>') + 1);
                (int From, int To)? parameters = null;
                if (p < Shape.Length && Shape[p] == '(')
                {
                    var close = Matching(p, '(', ')');
                    parameters = (p + 1, close);
                    p = close + 1;
                }
                var body = p;
                var depth = 0;
                while (body < Shape.Length && !(depth == 0 && Shape[body] is '{' or ';'))
                {
                    if (Shape[body] is '(' or '[') depth++;
                    else if (Shape[body] is ')' or ']') depth--;
                    body++;
                }
                if (body >= Shape.Length) continue;
                var header = Shape[p..body];
                var colon = header.IndexOf(':', StringComparison.Ordinal);
                var bases = colon < 0 ? [] : Identifier().Matches(WhereClause().Replace(header[(colon + 1)..], "")).Select(x => x.Value).ToList();
                var lineStart = Shape.LastIndexOf('\n', Math.Max(0, m.Index - 1)) + 1;
                var isStatic = StaticModifier().IsMatch(Shape[lineStart..m.Index]);
                var bodyEnd = Shape[body] == '{' ? Matching(body, '{', '}') : body;
                var type = new TypeDecl(name, this, body, bodyEnd, isStatic, bases);
                if (parameters is { } ps) type.Members.AddRange(Parameters(ps.From, ps.To));
                if (Shape[body] == '{')
                {
                    if (m.Groups["kind"].Value == "enum") type.Members.Add(new Member("(values)", "", Collapse(Code[(body + 1)..bodyEnd])));
                    else type.Members.AddRange(Members(body + 1, bodyEnd));
                }
                declared.Add(type);
                yield return type;
            }
        }

        private IEnumerable<Member> Parameters(int from, int to)
        {
            var depth = 0;
            var start = from;
            for (var i = from; i <= to; i++)
            {
                if (i < to && Shape[i] is '(' or '[' or '<' or '{') depth++;
                else if (i < to && Shape[i] is ')' or ']' or '>' or '}') depth--;
                else if (i == to || depth == 0 && Shape[i] == ',')
                {
                    var shape = StripAttributes(Shape[start..i]);
                    var head = shape.Split('=')[0];
                    if (ParameterHead().Match(head.Trim()) is { Success: true } p)
                        yield return new Member(p.Groups["name"].Value, p.Groups["type"].Value, Collapse(Code[start..i]));
                    start = i + 1;
                }
            }
        }

        /// <summary>The fields and properties declared directly in a type body (not those of nested types, not methods).</summary>
        private IEnumerable<Member> Members(int from, int to)
        {
            var depth = 0;
            var start = from;
            for (var i = from; i < to; i++)
            {
                var c = Shape[i];
                if (c is '{' or '(' or '[') depth++;
                else if (c is ')' or ']') depth--;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        var next = SkipSpace(i + 1);
                        if (next < to && Shape[next] == '=' && (next + 1 >= to || Shape[next + 1] != '>')) continue; // an initializer follows
                        if (MemberAt(start, i + 1) is { } member) yield return member;
                        start = i + 1;
                    }
                }
                else if (c == ';' && depth == 0)
                {
                    if (MemberAt(start, i + 1) is { } member) yield return member;
                    start = i + 1;
                }
            }
        }

        private Member? MemberAt(int from, int to)
        {
            var shape = StripAttributes(Shape[from..to]);
            var stop = shape.Length;
            for (var i = 0; i < shape.Length; i++)
                if (shape[i] is '{' or '=' or ';' or '(') { stop = i; break; }
            if (stop < shape.Length && shape[stop] == '(') return null; // a method, constructor or delegate
            var head = shape[..stop].Trim();
            if (head.Length == 0 || NotAMember().IsMatch(head)) return null;
            var match = MemberHead().Match(head);
            if (!match.Success) return null;
            var type = Modifiers().Replace(match.Groups["type"].Value, "").Trim();
            var name = match.Groups["name"].Value;
            if (type.Length == 0 || name is "this" or "operator") return null;
            return new Member(name, type, Collapse(Code[from..to]));
        }

        private static string StripAttributes(string shape)
        {
            var s = shape.TrimStart();
            while (s.StartsWith('['))
            {
                var depth = 0;
                var i = 0;
                for (; i < s.Length; i++)
                {
                    if (s[i] == '[') depth++;
                    else if (s[i] == ']' && --depth == 0) break;
                }
                s = i + 1 < s.Length ? s[(i + 1)..].TrimStart() : "";
            }
            return s;
        }

        private int SkipSpace(int p)
        {
            while (p < Shape.Length && char.IsWhiteSpace(Shape[p])) p++;
            return p;
        }

        private int Matching(int open, char a, char b)
        {
            var depth = 0;
            for (var i = open; i < Shape.Length; i++)
            {
                if (Shape[i] == a) depth++;
                else if (Shape[i] == b && --depth == 0) return i;
            }
            return Shape.Length - 1;
        }

        private static string Collapse(string text) => Whitespace().Replace(text, " ").Trim();

        /// <summary>Blanks comments (both results) and the contents of string and character literals (the second), keeping newlines.</summary>
        internal static (string Code, string Shape) Blank(string text)
        {
            var code = new StringBuilder(text);
            var shape = new StringBuilder(text);
            void Clear(StringBuilder b, int from, int to)
            {
                for (var k = from; k < to && k < b.Length; k++)
                    if (b[k] != '\n') b[k] = ' ';
            }
            var i = 0;
            while (i < text.Length)
            {
                var c = text[i];
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    var end = text.IndexOf('\n', i);
                    if (end < 0) end = text.Length;
                    Clear(code, i, end); Clear(shape, i, end);
                    i = end;
                }
                else if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    var end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    end = end < 0 ? text.Length : end + 2;
                    Clear(code, i, end); Clear(shape, i, end);
                    i = end;
                }
                else if (c == '"')
                {
                    var p = i - 1;
                    while (p >= 0 && text[p] == '$') p--;
                    var verbatim = p >= 0 && text[p] == '@' || p >= 1 && text[p] == '$' && text[p - 1] == '@';
                    var quotes = 0;
                    while (i + quotes < text.Length && text[i + quotes] == '"') quotes++;
                    int end;
                    if (verbatim)
                    {
                        end = i + 1;
                        while (end < text.Length && !(text[end] == '"' && (end + 1 >= text.Length || text[end + 1] != '"'))) end += text[end] == '"' ? 2 : 1;
                        end = Math.Min(end + 1, text.Length);
                    }
                    else if (quotes >= 3)
                    {
                        var close = text.IndexOf(new string('"', quotes), i + quotes, StringComparison.Ordinal);
                        end = close < 0 ? text.Length : close + quotes;
                    }
                    else
                    {
                        end = i + 1;
                        while (end < text.Length && text[end] != '"' && text[end] != '\n') end += text[end] == '\\' ? 2 : 1;
                        end = Math.Min(end + 1, text.Length);
                    }
                    var q = quotes >= 3 && !verbatim ? quotes : 1;
                    Clear(shape, i + q, end - q);
                    i = end;
                }
                else if (c == '\'')
                {
                    var end = i + 1;
                    if (end < text.Length && text[end] == '\\') end += 2;
                    else end++;
                    while (end < text.Length && end - i < 12 && text[end] != '\'' && text[end] != '\n') end++;
                    if (end < text.Length && text[end] == '\'')
                    {
                        Clear(shape, i + 1, end);
                        i = end + 1;
                    }
                    else i++;
                }
                else i++;
            }
            return (code.ToString(), shape.ToString());
        }

        [GeneratedRegex(@"(?<![\w.@])(?<kind>class|struct|interface|enum|record(?:\s+(?:class|struct))?)\s+(?<name>[A-Za-z_]\w*)")]
        private static partial Regex TypeDeclaration();

        [GeneratedRegex(@"\bwhere\b.*", RegexOptions.Singleline)]
        private static partial Regex WhereClause();

        [GeneratedRegex(@"\bstatic\b")]
        private static partial Regex StaticModifier();

        [GeneratedRegex(@"[A-Za-z_]\w*")]
        private static partial Regex Identifier();

        [GeneratedRegex(@"^(?<type>.+?)\s+@?(?<name>[A-Za-z_]\w*)$", RegexOptions.Singleline)]
        private static partial Regex MemberHead();

        [GeneratedRegex(@"^(?<type>.+?)\s+@?(?<name>[A-Za-z_]\w*)$", RegexOptions.Singleline)]
        private static partial Regex ParameterHead();

        [GeneratedRegex(@"\b(?:class|struct|interface|enum|record|delegate|event|operator|implicit|explicit|using|namespace|return)\b")]
        private static partial Regex NotAMember();

        [GeneratedRegex(@"\b(?:public|private|protected|internal|static|readonly|const|required|virtual|override|abstract|sealed|new|volatile|unsafe|extern|partial|file|init)\b")]
        private static partial Regex Modifiers();

        [GeneratedRegex(@"\s+")]
        private static partial Regex Whitespace();
    }
}
