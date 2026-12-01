// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Mermaid;

/// <summary>
/// Parser for <c>classDiagram</c>. Classes become diagram nodes (<c>umlClass=true</c>) with their members; UML relations
/// map to <c>inherits</c>, <c>implements</c>, <c>uses</c> and <c>depends_on</c>. Each class also gets an inferred
/// <c>depicts</c> link to a same-named code entity (<c>any:</c> reference resolved by the central linker).
/// </summary>
internal sealed class ClassDiagramParser
{
    private static readonly HashSet<string> IgnoredKeywords = new(StringComparer.Ordinal)
    {
        "direction", "note", "click", "link", "callback", "cssClass", "style", "classDef", "accTitle", "accDescr", "title",
    };

    private readonly MermaidDiagramBuilder builder;
    private readonly DiagramNodeRegistry classes = new();
    private readonly Dictionary<string, List<string>> members = new(StringComparer.Ordinal);
    private readonly Stack<DiagramNodeState> namespaces = new();
    private DiagramNodeState? body;
    private int bodyLine;

    public ClassDiagramParser(MermaidDiagramBuilder builder) => this.builder = builder;

    private sealed record Operator(string Token, string? LeftHead, string? RightHead, bool Dotted);

    public void Parse()
    {
        var document = builder.Document;
        foreach (var (text, index) in document.BodyLines())
        {
            var line = document.DocLine(index);
            var t = text.Trim();
            if (body is not null) ParseBodyLine(t, line);
            else ParseStatement(t, line);
        }
        if (body is not null)
        {
            builder.Warn($"body of class '{body.Id}' is not closed with '}}'", bodyLine);
            body.EndLine = document.LastContentLine;
            body = null;
        }
        while (namespaces.Count > 0)
        {
            var ns = namespaces.Pop();
            builder.Warn($"namespace '{ns.Id}' is not closed with '}}'", ns.Line);
            ns.EndLine = document.LastContentLine;
        }

        foreach (var node in classes.Nodes)
        {
            if (members.TryGetValue(node.Key, out var list) && list.Count > 0) node.Properties["members"] = string.Join(";", list);
        }
        classes.Emit(builder);
        foreach (var node in classes.Nodes.Where(n => n.Properties.ContainsKey("umlClass")))
        {
            builder.Analysis.Relations.Add(new ExtractedRelation
            {
                FromKey = node.Key,
                ToKey = DiagramKeys.AnyName(node.Id),
                Kind = RelationKinds.Depicts,
                Certainty = Certainty.Inferred,
                Line = node.Line,
                Properties = new Dictionary<string, string>(StringComparer.Ordinal) { ["match"] = "name" },
            });
        }
    }

    private void ParseStatement(string text, int line)
    {
        if (text == "}")
        {
            if (namespaces.Count > 0) namespaces.Pop().EndLine = line;
            else builder.Warn("unexpected '}'", line);
            return;
        }
        if (MermaidText.StartsWithKeyword(text, "class"))
        {
            ParseClassDeclaration(text[5..], line);
            return;
        }
        if (MermaidText.StartsWithKeyword(text, "namespace"))
        {
            ParseNamespace(text[9..], line);
            return;
        }
        var word = MermaidText.LeadingWord(text);
        if (IgnoredKeywords.Contains(word) && MermaidText.StartsWithKeyword(text, word)) return;
        if (text.StartsWith("<<", StringComparison.Ordinal))
        {
            ParseAnnotation(text, line);
            return;
        }
        ParseRelationOrMember(text, line);
    }

    private void ParseClassDeclaration(string rest, int line)
    {
        var s = new MermaidScanner(rest);
        s.SkipWhitespace();
        var (name, generic) = ReadClassName(s);
        if (name is null)
        {
            builder.Warn($"class declaration without a valid name '{MermaidText.Truncate(rest)}'", line);
            return;
        }
        var state = TouchClass(name, generic, line, declaration: true);
        s.SkipWhitespace();
        if (s.Peek() == '[')
        {
            s.Advance();
            var label = s.ReadUntil(']') ?? s.Rest;
            state.Label = MermaidText.CleanLabel(label);
            s.SkipWhitespace();
        }
        if (s.TryConsume(":::")) s.ReadWhile(c => MermaidText.IsIdentifierChar(c) || c == '-');
        s.SkipWhitespace();
        if (s.StartsWith("<<"))
        {
            var end = s.Text.IndexOf(">>", s.Position, StringComparison.Ordinal);
            if (end > s.Position)
            {
                state.Properties["stereotype"] = s.Text[(s.Position + 2)..end].Trim();
                s.Position = end + 2;
            }
            s.SkipWhitespace();
        }
        if (s.Peek() == '{')
        {
            s.Advance();
            body = state;
            bodyLine = line;
            var content = s.Rest.Trim();
            if (content.Length > 0) ParseBodyLine(content, line);
            return;
        }
        if (!s.AtEnd) builder.Warn($"unexpected text '{MermaidText.Truncate(s.Rest)}' in class declaration", line);
    }

    private void ParseBodyLine(string text, int line)
    {
        var close = text.IndexOf('}', StringComparison.Ordinal);
        var content = close >= 0 ? text[..close] : text;
        foreach (var member in SplitMembers(content))
        {
            if (member.StartsWith("<<", StringComparison.Ordinal) && member.EndsWith(">>", StringComparison.Ordinal))
                body!.Properties["stereotype"] = member[2..^2].Trim();
            else AddMember(body!, member);
        }
        if (close < 0) return;
        body!.EndLine = line;
        body = null;
        var after = text[(close + 1)..].Trim();
        if (after.Length > 0) ParseStatement(after, line);
    }

    /// <summary>Splits members written on one line (<c>+int id +save() bool</c>) before each visibility marker.</summary>
    private static IEnumerable<string> SplitMembers(string text)
    {
        var start = 0;
        for (var i = 1; i < text.Length - 1; i++)
        {
            if (!char.IsWhiteSpace(text[i - 1]) || text[i] is not ('+' or '-' or '#' or '~')) continue;
            if (!char.IsLetter(text[i + 1]) && text[i + 1] != '_') continue;
            var part = text[start..i].Trim();
            if (part.Length > 0) yield return part;
            start = i;
        }
        var last = text[start..].Trim();
        if (last.Length > 0) yield return last;
    }

    private void ParseNamespace(string rest, int line)
    {
        var brace = rest.IndexOf('{', StringComparison.Ordinal);
        var name = (brace >= 0 ? rest[..brace] : rest).Trim();
        if (name.Length == 0)
        {
            builder.Warn("namespace without a name", line);
            return;
        }
        var state = classes.GetOrAdd(builder.NodeKey(name), name, line, out _);
        state.Defined = true;
        state.Line = line;
        state.Properties["namespace"] = "true";
        if (namespaces.Count > 0) state.ContainerKey ??= namespaces.Peek().Key;
        if (brace < 0)
        {
            builder.Warn($"namespace '{name}' is not followed by '{{'", line);
            return;
        }
        if (rest.IndexOf('}', brace) > brace)
        {
            state.EndLine = line;
            return;
        }
        namespaces.Push(state);
    }

    private void ParseAnnotation(string text, int line)
    {
        var end = text.IndexOf(">>", 2, StringComparison.Ordinal);
        if (end < 0)
        {
            builder.Warn($"annotation '{MermaidText.Truncate(text)}' is not closed with '>>'", line);
            return;
        }
        var stereotype = text[2..end].Trim();
        var s = new MermaidScanner(text[(end + 2)..]);
        s.SkipWhitespace();
        var (name, generic) = ReadClassName(s);
        if (name is null)
        {
            builder.Warn($"annotation '<<{stereotype}>>' without a class name", line);
            return;
        }
        TouchClass(name, generic, line, declaration: false).Properties["stereotype"] = stereotype;
    }

    private void ParseRelationOrMember(string text, int line)
    {
        var s = new MermaidScanner(text);
        var (left, leftGeneric) = ReadClassName(s);
        if (left is null)
        {
            builder.Warn($"unrecognized class diagram statement '{MermaidText.Truncate(text)}'", line);
            return;
        }
        s.SkipWhitespace();
        if (s.AtEnd)
        {
            TouchClass(left, leftGeneric, line, declaration: true);
            return;
        }
        if (s.Peek() == ':')
        {
            s.Advance();
            var member = s.Rest.Trim();
            var owner = TouchClass(left, leftGeneric, line, declaration: false);
            if (member.StartsWith("<<", StringComparison.Ordinal) && member.EndsWith(">>", StringComparison.Ordinal))
                owner.Properties["stereotype"] = member[2..^2].Trim();
            else if (member.Length > 0) AddMember(owner, member);
            return;
        }

        string? leftCardinality = null;
        if (s.Peek() == '"')
        {
            leftCardinality = s.ReadQuoted();
            s.SkipWhitespace();
        }
        var op = ReadOperator(s);
        if (op is null)
        {
            builder.Warn($"unrecognized class diagram statement '{MermaidText.Truncate(text)}'", line);
            return;
        }
        s.SkipWhitespace();
        string? rightCardinality = null;
        if (s.Peek() == '"')
        {
            rightCardinality = s.ReadQuoted();
            s.SkipWhitespace();
        }
        var (right, rightGeneric) = ReadClassName(s);
        if (right is null)
        {
            builder.Warn($"class relation '{op.Token}' has no target class", line);
            return;
        }
        s.SkipWhitespace();
        string? label = null;
        if (s.Peek() == ':')
        {
            s.Advance();
            label = MermaidText.CleanLabel(s.Rest);
            if (label.Length == 0) label = null;
        }
        else if (!s.AtEnd)
        {
            builder.Warn($"unexpected text '{MermaidText.Truncate(s.Rest)}' after class relation", line);
        }

        var l = TouchClass(left, leftGeneric, line, declaration: false);
        var r = TouchClass(right, rightGeneric, line, declaration: false);
        AddRelations(l, r, op, leftCardinality, rightCardinality, label, line);
    }

    private static (string? Name, string? Generic) ReadClassName(MermaidScanner s)
    {
        string name;
        if (s.Peek() == '`')
        {
            var end = s.Text.IndexOf('`', s.Position + 1);
            if (end < 0) return (null, null);
            name = s.Text[(s.Position + 1)..end].Trim();
            s.Position = end + 1;
        }
        else
        {
            var start = s.Position;
            while (!s.AtEnd)
            {
                var c = s.Peek();
                if (MermaidText.IsIdentifierChar(c)) { s.Advance(); continue; }
                if (c == '.' && s.Position > start && MermaidText.IsIdentifierChar(s.Peek(1))) { s.Advance(); continue; }
                break;
            }
            name = s.Text[start..s.Position];
        }
        if (name.Length == 0) return (null, null);

        string? generic = null;
        if (s.Peek() == '~')
        {
            var start = s.Position;
            var end = start + 1;
            var last = -1;
            while (end < s.Text.Length && (MermaidText.IsIdentifierChar(s.Text[end]) || s.Text[end] is '~' or ',' or '[' or ']' or '.'))
            {
                if (s.Text[end] == '~') last = end;
                end++;
            }
            if (last > start)
            {
                generic = s.Text[(start + 1)..last];
                s.Position = last + 1;
            }
        }
        return (name, generic);
    }

    /// <summary>Reads <c>[&lt;|, *, o, &lt;, ()] (--|..) [|&gt;, *, o, &gt;, ()]</c>.</summary>
    private static Operator? ReadOperator(MermaidScanner s)
    {
        var start = s.Position;
        string? leftHead = null;
        if (s.TryConsume("<|")) leftHead = "<|";
        else if (s.TryConsume("()")) leftHead = "()";
        else if (s.Peek() is '*' or 'o' or '<' && s.Peek(1) is '-' or '.')
        {
            leftHead = s.Peek().ToString();
            s.Advance();
        }
        var lineChar = s.Peek();
        if (lineChar is not ('-' or '.') || s.Peek(1) != lineChar)
        {
            s.Position = start;
            return null;
        }
        s.Advance(s.CountRun(lineChar));
        string? rightHead = null;
        if (s.TryConsume("|>")) rightHead = "|>";
        else if (s.TryConsume("()")) rightHead = "()";
        else if (s.Peek() is '*' or '>')
        {
            rightHead = s.Peek().ToString();
            s.Advance();
        }
        else if (s.Peek() == 'o' && (s.Peek(1) == '\0' || char.IsWhiteSpace(s.Peek(1)) || s.Peek(1) == '"'))
        {
            rightHead = "o";
            s.Advance();
        }
        return new Operator(s.Text[start..s.Position], leftHead, rightHead, lineChar == '.');
    }

    private void AddRelations(DiagramNodeState left, DiagramNodeState right, Operator op, string? leftCardinality,
        string? rightCardinality, string? label, int line)
    {
        var emitted = false;
        if (op.RightHead is not null)
        {
            var (from, to, kind, uml) = op.RightHead switch
            {
                "|>" => (left, right, op.Dotted ? RelationKinds.Implements : RelationKinds.Inherits, op.Dotted ? "realization" : "inheritance"),
                ">" => (left, right, op.Dotted ? RelationKinds.DependsOn : RelationKinds.Uses, op.Dotted ? "dependency" : "association"),
                "*" => (right, left, RelationKinds.Uses, "composition"),
                "o" => (right, left, RelationKinds.Uses, "aggregation"),
                _ => (left, right, RelationKinds.Implements, "lollipop"),
            };
            Emit(from, to, kind, uml, null);
            emitted = true;
        }
        if (op.LeftHead is not null)
        {
            var (from, to, kind, uml) = op.LeftHead switch
            {
                "<|" => (right, left, op.Dotted ? RelationKinds.Implements : RelationKinds.Inherits, op.Dotted ? "realization" : "inheritance"),
                "<" => (right, left, op.Dotted ? RelationKinds.DependsOn : RelationKinds.Uses, op.Dotted ? "dependency" : "association"),
                "*" => (left, right, RelationKinds.Uses, "composition"),
                "o" => (left, right, RelationKinds.Uses, "aggregation"),
                _ => (right, left, RelationKinds.Implements, "lollipop"),
            };
            Emit(from, to, kind, uml, null);
            emitted = true;
        }
        if (!emitted)
        {
            Emit(left, right, op.Dotted ? RelationKinds.DependsOn : RelationKinds.Uses, op.Dotted ? "dashed-link" : "link", "unknown");
        }

        void Emit(DiagramNodeState from, DiagramNodeState to, string kind, string uml, string? direction)
        {
            var fromIsLeft = ReferenceEquals(from, left);
            builder.AddRelation(from.Key, to.Key, kind, line, label,
                ("uml", uml),
                ("arrow", op.Token),
                ("label", label),
                ("fromCardinality", fromIsLeft ? leftCardinality : rightCardinality),
                ("toCardinality", fromIsLeft ? rightCardinality : leftCardinality),
                ("direction", direction));
        }
    }

    private DiagramNodeState TouchClass(string name, string? generic, int line, bool declaration)
    {
        var state = classes.GetOrAdd(builder.NodeKey(name), name, line, out var created);
        if (declaration && !state.Defined)
        {
            state.Defined = true;
            state.Line = line;
            state.EndLine = line;
        }
        if (!state.Properties.ContainsKey("namespace")) state.Properties["umlClass"] = "true";
        if (!string.IsNullOrEmpty(generic)) state.Properties.TryAdd("generic", generic);
        if ((created || declaration) && namespaces.Count > 0 && state.ContainerKey is null
            && !ReferenceEquals(namespaces.Peek(), state))
        {
            state.ContainerKey = namespaces.Peek().Key;
        }
        return state;
    }

    private void AddMember(DiagramNodeState owner, string member)
    {
        if (!members.TryGetValue(owner.Key, out var list))
        {
            list = [];
            members.Add(owner.Key, list);
        }
        list.Add(member.Trim());
    }
}
