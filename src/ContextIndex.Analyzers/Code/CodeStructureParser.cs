// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Code;

/// <summary>A declaration found by <see cref="CodeStructureParser"/>. Lines are 1-based.</summary>
internal sealed class CodeDeclaration
{
    public required string Kind { get; set; }
    public required string Name { get; set; }
    /// <summary>First line including annotations, attributes and decorators (not comments).</summary>
    public required int StartLine { get; set; }
    /// <summary>Line of the declaration keyword.</summary>
    public required int DeclarationLine { get; init; }
    public required int EndLine { get; set; }
    /// <summary>First line of the comments/doc comments directly above the declaration (chunk boundary).</summary>
    public int LeadingLine { get; set; }
    public required string Header { get; init; }
    public CodeDeclaration? Parent { get; init; }
    /// <summary>Receiver or out-of-line owner type (Go methods, <c>Foo::bar</c>, Kotlin extension functions, Rust impl target).</summary>
    public string? Owner { get; init; }
    /// <summary>The receiver as written (also for Kotlin extension functions, which stay top-level functions).</summary>
    public string? Receiver { get; init; }
    public string? Keyword { get; init; }
    public string? Declaration { get; init; }
    public string? Trait { get; init; }
    public List<(string Name, string Kind)> Bases { get; } = [];
    public bool HasBody { get; set; }
    public List<CodeDeclaration> Children { get; } = [];

    /// <summary>impl blocks, extensions and companion objects: their members belong to a type but they are not entities.</summary>
    public bool IsTransparent => Kind is "impl" or "extension" or "companion";
    public bool IsBlock => Kind == "block";
    public bool IsCallable => Kind is EntityKinds.Function or EntityKinds.Method or EntityKinds.Constructor;
    public bool IsTypeLike => EntityKinds.TypeKinds.Contains(Kind) || Kind == LanguageProfiles.Typedef || IsTransparent;
    public bool IsNamespace => Kind == EntityKinds.Namespace;

    /// <summary>The type whose members this declaration contains (itself, or the target type of an impl/extension).</summary>
    public string? TypeName => IsTransparent ? Owner ?? Name : IsTypeLike ? Name : null;
}

/// <summary>
/// Finds declarations and their line ranges with the patterns of a <see cref="LanguageProfile"/>. Declarations nested in
/// function bodies are skipped (local functions, lambdas), so method calls can never be mistaken for declarations.
/// </summary>
internal static class CodeStructureParser
{
    private const int MaxLineLength = 1000;
    private const int MaxHeaderLines = 60;
    /// <summary>Words that start statements, never a return type (`return foo(x);`, `else if (y)`).</summary>
    private static readonly HashSet<string> StatementKeywords = new(StringComparer.Ordinal)
    {
        "return", "new", "else", "throw", "case", "yield", "await", "goto", "delete", "typedef", "using", "co_return", "co_await",
        "sizeof", "if", "while", "for", "foreach", "switch", "do", "static_assert", "assert", "import", "package", "break", "continue",
    };

    private static readonly Regex Identifier = new(@"[A-Za-z_$][\w$]*", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    public static List<CodeDeclaration> Parse(ScannedSource source, LanguageProfile profile, int firstLine, int lastLine, CancellationToken cancellationToken)
    {
        var all = new List<CodeDeclaration>();
        var stack = new List<CodeDeclaration>();
        var lastMatchOfRule = new Dictionary<DeclarationRule, CodeDeclaration>();
        for (var line = firstLine; line <= lastLine; line++)
        {
            if ((line & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            while (stack.Count > 0 && stack[^1].EndLine < line) stack.RemoveAt(stack.Count - 1);
            var code = source.Code[line - 1];
            if (code.Length > MaxLineLength || string.IsNullOrWhiteSpace(code)) continue;
            var top = stack.Count > 0 ? stack[^1] : null;
            if (top is not null && (top.IsCallable || top.IsBlock)) continue; // inside a function body or a block
            var inType = top is not null && top.IsTypeLike;

            foreach (var rule in profile.Declarations)
            {
                if (rule.Scope == RuleScope.TopLevel && inType) continue;
                if (rule.Scope == RuleScope.Member && !inType) continue;
                var match = rule.Pattern.Match(code);
                if (!match.Success) continue;
                var declaration = Create(source, profile, rule, match, line, lastLine, top);
                if (declaration is null) continue;
                if (rule.EndAtNextMatch)
                {
                    if (lastMatchOfRule.TryGetValue(rule, out var previous)) previous.EndLine = Math.Max(previous.StartLine, LastCodeLine(source, previous.DeclarationLine, line - 1));
                    declaration.EndLine = LastCodeLine(source, line, lastLine);
                    lastMatchOfRule[rule] = declaration;
                }
                all.Add(declaration);
                top?.Children.Add(declaration);
                if (declaration.EndLine > line && !rule.EndAtNextMatch) stack.Add(declaration);
                break;
            }
        }
        foreach (var declaration in all) declaration.LeadingLine = LeadingLine(source, declaration.StartLine, firstLine);
        return all;
    }

    private static CodeDeclaration? Create(ScannedSource source, LanguageProfile profile, DeclarationRule rule, Match match, int line, int lastLine, CodeDeclaration? container)
    {
        var name = Group(match, "name");
        var keyword = Group(match, "kw");
        var kind = rule.Kind;
        if (kind == "$kw")
        {
            if (keyword is null) return null;
            var normalizedKeyword = Regex.Replace(keyword.Trim(), @"\s+", " ");
            if (!LanguageProfiles.KeywordKinds.TryGetValue(normalizedKeyword, out var mapped)) return null;
            kind = mapped;
            keyword = normalizedKeyword;
            var mods = Group(match, "mods") ?? "";
            if (Regex.IsMatch(mods, @"\benum\b")) kind = EntityKinds.Enum;
            if (profile.Id == "php" && normalizedKeyword == "trait") kind = EntityKinds.Mixin; // PHP traits are mixed into classes
        }
        if (name is null && !rule.NameFromClosingLine && kind is not ("companion" or EntityKinds.Constructor)) return null;
        if (name is not null)
        {
            name = name.Trim().Trim('`');
            if (name.Length == 0 || profile.Reserved.Contains(name)) return null;
        }
        if (Group(match, "type") is { } returnType && StatementKeywords.Contains(returnType.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0])) return null;

        var containerType = container?.TypeName;
        if (rule.NameMustMatchContainer)
        {
            var bare = name!.TrimStart('~');
            if (containerType is null || !string.Equals(LastSegment(containerType, profile), bare, StringComparison.Ordinal)) return null;
            kind = name.StartsWith('~') ? EntityKinds.Method : EntityKinds.Constructor;
        }
        var receiver = Group(match, "owner");
        if (receiver is "self") receiver = null;
        // Kotlin extension functions (`fun String.slug()`) are top-level functions with a receiver, not members.
        var ownerMakesMember = receiver is not null && profile.Id != "kotlin";
        if (kind == "function")
        {
            var typeName = containerType ?? (ownerMakesMember ? receiver : null);
            var bare = name?.TrimStart('~');
            if (typeName is not null && bare is not null && string.Equals(LastSegment(typeName, profile), bare, StringComparison.Ordinal) && profile.Id is not ("python" or "ruby"))
                kind = name!.StartsWith('~') ? EntityKinds.Method : EntityKinds.Constructor; // `Foo(int)`, `explicit Foo(int)`, `Foo::Foo()`
            else if (containerType is not null && name is "constructor" or "__init__" or "initialize" or "__construct" or "new" && profile.Id is not "rust")
                kind = EntityKinds.Constructor; // JavaScript, Python, Ruby, PHP, Perl/Lua `new`
            else kind = containerType is not null || ownerMakesMember ? EntityKinds.Method : EntityKinds.Function;
        }
        if (kind == EntityKinds.Constructor && name is null) name = containerType is null ? "constructor" : LastSegment(containerType, profile);

        // Scan for the body from the end of the name: patterns may consume the rest of the line (base lists).
        var nameGroup = match.Groups["name"];
        var column = nameGroup.Success ? nameGroup.Index + nameGroup.Length : match.Index;
        var (end, hasBody) = rule.EndAtNextMatch ? (line, true) : FindEnd(source, profile, line, column, lastLine);
        if (rule.RequireBody && !hasBody) return null;
        if (rule.NameFromClosingLine)
        {
            name = ClosingLineName(source.Code[end - 1]);
            if (name is null) return null;
        }
        if (kind == "companion") name = container?.Name ?? "companion";

        var owner = ownerMakesMember ? receiver : null;
        if (kind == "impl") owner = name;
        if (kind == "extension") owner = name;
        if (kind == "companion") owner = containerType;
        var header = source.Lines[line - 1].Trim();
        var declaration = new CodeDeclaration
        {
            Kind = kind,
            Name = name!,
            StartLine = AttributeStart(source, line),
            DeclarationLine = line,
            EndLine = end,
            Header = header.Length > 300 ? header[..300] : header,
            Parent = container,
            Owner = owner,
            Receiver = receiver,
            Keyword = keyword,
            Declaration = rule.Declaration ?? DeclarationOf(keyword, kind),
            Trait = Group(match, "trait")?.TrimStart('!'),
            HasBody = hasBody,
        };
        if (rule.Kind == "block") declaration.Name = BlockLabel(source.NoComments[line - 1], match);
        AddBases(declaration, match, profile);
        return declaration;
    }

    private static string? DeclarationOf(string? keyword, string kind) => keyword switch
    {
        null => null,
        "trait" or "protocol" or "object" or "actor" or "record" or "union" or "module" or "mod" or "service" or "message" or "input" or "scalar"
            or "@interface" or "fun interface" or "enum class" or "enum struct" or "typealias" or "mixin" => keyword,
        _ when kind == LanguageProfiles.Typedef => "type alias",
        _ => null,
    };

    private static string BlockLabel(string headerText, Match match)
    {
        var text = headerText.Trim();
        var brace = text.LastIndexOf('{');
        if (brace > 0) text = text[..brace];
        text = text.Replace("\"", "", StringComparison.Ordinal).Replace("'", "", StringComparison.Ordinal).TrimStart(':');
        text = Regex.Replace(text, @"\s+", " ").Trim();
        if (text.Length == 0) text = Group(match, "name") ?? "block";
        return text.Length > 120 ? text[..120] : text;
    }

    private static void AddBases(CodeDeclaration declaration, Match match, LanguageProfile profile)
    {
        if (declaration.Kind == "impl")
        {
            if (declaration.Trait is { Length: > 0 } trait) declaration.Bases.Add((trait, RelationKinds.Implements));
            return;
        }
        var bases = Group(match, "bases");
        var rest = Group(match, "rest");
        var isInterface = declaration.Kind == EntityKinds.Interface;
        if (bases is not null)
        {
            var first = true;
            foreach (var name in SplitTypeList(bases))
            {
                if (name is "object" or "Object" || name.Contains('=')) continue;
                declaration.Bases.Add((name, first || isInterface || profile.Id is "python" or "ruby" or "cpp" or "c" ? RelationKinds.Inherits : RelationKinds.Implements));
                first = false;
            }
            return;
        }
        if (rest is null) return;
        var body = rest;
        var brace = body.IndexOf('{');
        if (brace >= 0) body = body[..brace];
        if (profile.Id != "python") body = WithoutAngleBrackets(body); // <T extends Base> is no base list
        switch (profile.Id)
        {
            case "python":
                var open = body.IndexOf('(');
                var close = body.LastIndexOf(')');
                if (open >= 0 && close > open)
                    foreach (var name in SplitTypeList(body[(open + 1)..close]))
                        if (name is not ("object" or "ABC" or "Generic") && !name.Contains('=')) declaration.Bases.Add((name, RelationKinds.Inherits));
                return;
            case "kotlin" or "swift" or "cpp" or "c" or "csharp-script":
            {
                var colon = ColonAtDepthZero(body); // not the ':' of a primary constructor parameter
                if (colon < 0) return;
                var list = body[(colon + 1)..];
                var whereIndex = Regex.Match(list, @"\bwhere\b");
                if (whereIndex.Success) list = list[..whereIndex.Index];
                var first = true;
                foreach (var raw in SplitTypeList(list))
                {
                    var name = Regex.Replace(raw, @"^(?:public|private|protected|virtual)\s+", "");
                    var relation = profile.Id is "cpp" or "c" || isInterface
                                   || first && (raw.Contains('(') || profile.Id == "swift" && declaration.Kind == EntityKinds.Class
                                                || profile.Id == "csharp-script" && declaration.Kind == EntityKinds.Class && !LooksLikeInterfaceName(name))
                        ? RelationKinds.Inherits : RelationKinds.Implements;
                    if (declaration.Kind is "extension") relation = RelationKinds.Implements;
                    declaration.Bases.Add((StripArguments(name), relation));
                    first = false;
                }
                return;
            }
            default:
            {
                // extends A, B / implements C, D / with E (Java, TypeScript, PHP, Scala, Groovy)
                foreach (Match clause in Regex.Matches(body, @"\b(?<kw>extends|implements|with)\b(?<list>.*?)(?=\b(?:extends|implements|with|permits|where)\b|$)", RegexOptions.ExplicitCapture))
                {
                    var keyword = clause.Groups["kw"].Value;
                    var relation = keyword == "extends" ? RelationKinds.Inherits : isInterface ? RelationKinds.Inherits : RelationKinds.Implements;
                    foreach (var name in SplitTypeList(clause.Groups["list"].Value)) declaration.Bases.Add((StripArguments(name), relation));
                }
                return;
            }
        }
    }

    /// <summary>Splits "A&lt;T, U&gt;, B, C(1)" into ["A", "B", "C(1)"] (generic arguments removed, nesting respected).</summary>
    internal static IEnumerable<string> SplitTypeList(string list)
    {
        var depth = 0;
        var current = new System.Text.StringBuilder();
        foreach (var c in list)
        {
            if (c is '<' or '(' or '[') { depth++; if (c == '(' && depth == 1) current.Append('('); continue; }
            if (c is '>' or ')' or ']') { depth = Math.Max(0, depth - 1); continue; }
            if (depth > 0) continue;
            if (c == ',')
            {
                if (Clean(current.ToString()) is { } item) yield return item;
                current.Clear();
                continue;
            }
            current.Append(c);
        }
        if (Clean(current.ToString()) is { } last) yield return last;

        static string? Clean(string value)
        {
            var trimmed = value.Trim().TrimEnd(':', '{').Trim();
            var space = trimmed.LastIndexOf(' ');
            if (space >= 0 && !trimmed.EndsWith('(')) trimmed = trimmed[(space + 1)..];
            if (trimmed.Length == 0) return null;
            var identifier = Identifier.Match(trimmed.TrimStart('\\', ':'));
            return identifier.Success ? trimmed.TrimStart('\\', ':') : null;
        }
    }

    private static int ColonAtDepthZero(string text)
    {
        var depth = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is '(' or '[') depth++;
            else if (c is ')' or ']') depth = Math.Max(0, depth - 1);
            else if (c == ':' && depth == 0) return i;
        }
        return -1;
    }

    private static bool LooksLikeInterfaceName(string name) => name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]);

    private static string WithoutAngleBrackets(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length);
        var depth = 0;
        foreach (var c in text)
        {
            if (c == '<') { depth++; continue; }
            if (c == '>' && depth > 0) { depth--; continue; }
            if (depth == 0) sb.Append(c);
        }
        return sb.ToString();
    }

    private static string StripArguments(string name)
    {
        var paren = name.IndexOf('(');
        return (paren >= 0 ? name[..paren] : name).Trim();
    }

    private static string LastSegment(string name, LanguageProfile profile)
    {
        var result = name;
        foreach (var separator in profile.NameSeparators.Append("."))
        {
            var index = result.LastIndexOf(separator, StringComparison.Ordinal);
            if (index >= 0) result = result[(index + separator.Length)..];
        }
        return result;
    }

    private static string? Group(Match match, string name)
    {
        var group = match.Groups[name];
        return group.Success && group.Length > 0 ? group.Value : null;
    }

    // ───────────────────────── ends ─────────────────────────

    private static (int End, bool HasBody) FindEnd(ScannedSource source, LanguageProfile profile, int line, int column, int lastLine) => profile.Blocks switch
    {
        BlockStyle.Indentation => IndentationEnd(source, line, lastLine),
        BlockStyle.KeywordEnd => KeywordEnd(source, profile, line, lastLine),
        _ => BraceEnd(source, profile, line, column, lastLine),
    };

    /// <summary>
    /// Scans from the end of the match: the first <c>{</c> at bracket depth 0 opens the body (its matching <c>}</c> is the end);
    /// a <c>;</c> at depth 0, or a newline where the statement cannot continue, ends a declaration without a body.
    /// </summary>
    private static (int End, bool HasBody) BraceEnd(ScannedSource source, LanguageProfile profile, int line, int column, int lastLine)
    {
        var depth = 0;
        var headerLimit = Math.Min(lastLine, line + MaxHeaderLines);
        for (var l = line; l <= headerLimit; l++)
        {
            var text = source.Code[l - 1];
            for (var c = l == line ? Math.Min(column, text.Length) : 0; c < text.Length; c++)
            {
                var ch = text[c];
                if (ch is '(' or '[') depth++;
                else if (ch is ')' or ']') depth = Math.Max(0, depth - 1);
                else if (depth == 0 && ch == '{') return (MatchingBrace(source, l, c, lastLine), true);
                else if (depth == 0 && ch == ';') return (l, false);
            }
            if (depth == 0 && profile.NewlineEndsStatements && !Continues(source, l, lastLine)) return (l, false);
            if (depth == 0 && !profile.NewlineEndsStatements && l > line && l - line > 20) return (line, false);
        }
        return (line, false);
    }

    /// <summary>True when the statement continues on the next code line (open operator at the end, or a continuation at the start).</summary>
    private static bool Continues(ScannedSource source, int line, int lastLine)
    {
        var text = source.Code[line - 1].TrimEnd();
        if (text.Length == 0) return true;
        if (text.EndsWith(',') || text.EndsWith('(') || text.EndsWith('=') || text.EndsWith(':') || text.EndsWith("->", StringComparison.Ordinal)
            || text.EndsWith("=>", StringComparison.Ordinal) || text.EndsWith('|') || text.EndsWith('&') || text.EndsWith('+') || text.EndsWith('.')
            || text.EndsWith('<') || text.EndsWith('\\') || text.EndsWith('?')) return true;
        for (var next = line + 1; next <= lastLine && next <= line + 3; next++)
        {
            var following = source.Code[next - 1].Trim();
            if (following.Length == 0) continue;
            return following[0] is '{' or '.' or ':' or '|' or '&' or '?' or '=' or ','
                   || following.StartsWith("where", StringComparison.Ordinal) || following.StartsWith("throws", StringComparison.Ordinal)
                   || following.StartsWith("extends", StringComparison.Ordinal) || following.StartsWith("implements", StringComparison.Ordinal)
                   || following.StartsWith("->", StringComparison.Ordinal) || following.StartsWith("=>", StringComparison.Ordinal);
        }
        return false;
    }

    private static int MatchingBrace(ScannedSource source, int line, int column, int lastLine)
    {
        var depth = 0;
        for (var l = line; l <= lastLine; l++)
        {
            var text = source.Code[l - 1];
            for (var c = l == line ? column : 0; c < text.Length; c++)
            {
                if (text[c] == '{') depth++;
                else if (text[c] == '}' && --depth == 0) return l;
            }
        }
        return LastCodeLine(source, line, lastLine);
    }

    /// <summary>
    /// Python: the header ends where the brackets close and a ':' ends the line; the body is every following line indented
    /// deeper than the header (blank lines and lines inside multi-line strings do not end it).
    /// </summary>
    private static (int End, bool HasBody) IndentationEnd(ScannedSource source, int line, int lastLine)
    {
        var indent = Indentation(source.Lines[line - 1]);
        var depth = 0;
        var headerEnd = line;
        for (var l = line; l <= Math.Min(lastLine, line + MaxHeaderLines); l++)
        {
            foreach (var ch in source.Code[l - 1])
            {
                if (ch is '(' or '[' or '{') depth++;
                else if (ch is ')' or ']' or '}') depth = Math.Max(0, depth - 1);
            }
            headerEnd = l;
            if (depth == 0) break;
        }
        var header = source.Code[headerEnd - 1].TrimEnd();
        var colon = header.LastIndexOf(':');
        if (colon >= 0 && colon < header.Length - 1) return (headerEnd, true); // def f(): return 1
        if (!header.EndsWith(':') && headerEnd == line) return (headerEnd, false);
        var end = headerEnd;
        for (var l = headerEnd + 1; l <= lastLine; l++)
        {
            if (source.IsCodeBlank(l) || source.StartsInLiteral[l - 1]) { if (!source.IsBlank(l) && Indentation(source.Lines[l - 1]) > indent) end = l; continue; }
            if (Indentation(source.Lines[l - 1]) <= indent) break;
            end = l;
        }
        return (end, end > headerEnd);
    }

    /// <summary>Counts opening and closing keywords (Ruby <c>def</c>/<c>do</c>/<c>if</c> … <c>end</c>, Lua, CMake).</summary>
    private static (int End, bool HasBody) KeywordEnd(ScannedSource source, LanguageProfile profile, int line, int lastLine)
    {
        if (profile.RubyKeywordRules && EndlessDef.IsMatch(source.Code[line - 1]))
            return (line, false); // endless method: def area = width * height
        var depth = 0;
        var opened = false;
        var pattern = KeywordPattern(profile);
        for (var l = line; l <= lastLine; l++)
        {
            var text = source.Code[l - 1];
            var loopOpenedOnLine = false;
            foreach (Match match in pattern.Matches(text))
            {
                var word = match.Value;
                var index = match.Index;
                if (index > 0 && text[index - 1] is '.' or ':' or '$' or '@') continue;
                if (index + word.Length < text.Length && text[index + word.Length] is '?' or '!' or ':' && !(word == "end")) continue;
                if (profile.RubyKeywordRules && word == "def" && EndlessDef.IsMatch(text)) continue; // def area = w * h
                if (Array.IndexOf(profile.CloseKeywords, word) >= 0)
                {
                    depth--;
                    if (opened && depth <= 0) return (l, true);
                    continue;
                }
                if (profile.RubyKeywordRules)
                {
                    if (word is "if" or "unless" or "while" or "until" or "for" or "rescue")
                    {
                        if (!StartsStatement(text, index)) continue; // modifier form: `return x if y`
                        if (word is "while" or "until" or "for") loopOpenedOnLine = true;
                    }
                    else if (word == "do" && loopOpenedOnLine)
                    {
                        loopOpenedOnLine = false;
                        continue; // `while x do`: one block
                    }
                }
                depth++;
                opened = true;
            }
            if (!opened && l > line) return (line, false);
        }
        return (LastCodeLine(source, line, lastLine), opened);
    }

    private static readonly Regex EndlessDef = new(@"^\s*def\s+[\w.?!\[\]+\-*/%<>~^&|]+(?:\s*\([^)]*\))?\s*=(?![=~>])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    private static readonly Dictionary<LanguageProfile, Regex> KeywordPatterns = new(ReferenceEqualityComparer.Instance);
    private static readonly Lock KeywordLock = new();

    private static Regex KeywordPattern(LanguageProfile profile)
    {
        lock (KeywordLock)
        {
            if (KeywordPatterns.TryGetValue(profile, out var cached)) return cached;
            var words = profile.OpenKeywords.Concat(profile.CloseKeywords).Distinct().OrderByDescending(w => w.Length).Select(Regex.Escape);
            var options = RegexOptions.CultureInvariant | (profile.Id == "cmake" ? RegexOptions.IgnoreCase : RegexOptions.None);
            var regex = new Regex(@"\b(?:" + string.Join('|', words) + @")\b", options, TimeSpan.FromSeconds(2));
            KeywordPatterns[profile] = regex;
            return regex;
        }
    }

    private static bool StartsStatement(string text, int index)
    {
        for (var k = index - 1; k >= 0; k--)
        {
            var ch = text[k];
            if (ch is ' ' or '\t') continue;
            return ch is '=' or '(' or ';' or ',' or '|' or '&' or '!' or '[' or '{';
        }
        return true;
    }

    // ───────────────────────── helpers ─────────────────────────

    private static int Indentation(string line)
    {
        var width = 0;
        foreach (var c in line)
        {
            if (c == ' ') width++;
            else if (c == '\t') width += 4;
            else break;
        }
        return width;
    }

    /// <summary>The last line in [from, to] that contains code (at least <paramref name="from"/>).</summary>
    internal static int LastCodeLine(ScannedSource source, int from, int to)
    {
        for (var l = Math.Min(to, source.LineCount); l > from; l--)
        {
            if (!source.IsBlank(l)) return l;
        }
        return from;
    }

    /// <summary>Includes annotations/decorators/attributes on the lines above (<c>@Override</c>, <c>#[derive]</c>, <c>[Fact]</c>).</summary>
    private static int AttributeStart(ScannedSource source, int line)
    {
        var start = line;
        for (var l = line - 1; l >= 1 && line - l <= 20; l--)
        {
            var code = source.Code[l - 1].Trim();
            if (code.Length == 0) break;
            if (code.StartsWith('@') || code.StartsWith("#[", StringComparison.Ordinal) || code.StartsWith('[') && code.EndsWith(']')) start = l;
            else if (ParenthesisBalance(code) < 0 && MultiLineAttributeStart(source, l) is { } opening)
            {
                // The last line of an annotation whose arguments span several lines (@Suppress(, "x", ) on three lines).
                start = opening;
                l = opening;
            }
            else break;
        }
        return start;
    }

    /// <summary>The first line of an annotation/attribute whose argument list ends on <paramref name="closingLine"/>, or null.</summary>
    private static int? MultiLineAttributeStart(ScannedSource source, int closingLine)
    {
        var balance = 0;
        for (var l = closingLine; l >= 1 && closingLine - l <= 15; l--)
        {
            var code = source.Code[l - 1].Trim();
            balance += ParenthesisBalance(code);
            if (balance < 0) continue;
            return balance == 0 && (code.StartsWith('@') || code.StartsWith("#[", StringComparison.Ordinal)) ? l : null;
        }
        return null;
    }

    private static int ParenthesisBalance(string code)
    {
        var balance = 0;
        foreach (var c in code)
        {
            if (c == '(') balance++;
            else if (c == ')') balance--;
        }
        return balance;
    }

    /// <summary>Includes the comment and doc-comment lines directly above (stops at a blank line or code).</summary>
    internal static int LeadingLine(ScannedSource source, int start, int firstLine)
    {
        var leading = start;
        for (var l = start - 1; l >= firstLine; l--)
        {
            if (source.IsBlank(l)) break;
            if (!source.IsCodeBlank(l)) break;
            leading = l;
        }
        return leading;
    }

    private static string? ClosingLineName(string closingLine)
    {
        var brace = closingLine.LastIndexOf('}');
        if (brace < 0) return null;
        var match = Identifier.Match(closingLine, brace + 1);
        return match.Success ? match.Value : null;
    }
}
