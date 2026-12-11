// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Mermaid;

/// <summary>
/// Parser for <c>flowchart</c>/<c>graph</c> diagrams: node shapes, labelled links, chains, <c>&amp;</c> groups and subgraphs.
/// Statements are split on <c>;</c> and parsed with a character scanner (node → link → node …).
/// </summary>
internal sealed class FlowchartParser
{
    private const int MaxContinuationLines = 50;

    private static readonly HashSet<string> IgnoredKeywords = new(StringComparer.Ordinal)
    {
        "classDef", "class", "style", "linkStyle", "click", "direction", "accTitle", "accDescr", "callback",
    };

    private static readonly HashSet<string> Directions = new(StringComparer.OrdinalIgnoreCase) { "TD", "TB", "BT", "RL", "LR" };

    /// <summary>Shape openers, longest first. An empty closer marks the slanted shapes that accept <c>/]</c> or <c>\]</c>.</summary>
    private static readonly (string Open, string Close, string Shape)[] Shapes =
    [
        ("(((", ")))", "double-circle"),
        ("((", "))", "circle"),
        ("([", "])", "stadium"),
        ("(", ")", "rounded"),
        ("[[", "]]", "subroutine"),
        ("[(", ")]", "database"),
        ("[/", "", "slanted"),
        ("[\\", "", "slanted"),
        ("[", "]", "rect"),
        ("{{", "}}", "hexagon"),
        ("{", "}", "diamond"),
        (">", "]", "asymmetric"),
    ];

    private readonly MermaidDiagramBuilder builder;
    private readonly DiagramNodeRegistry nodes = new();
    private readonly Stack<DiagramNodeState> subgraphs = new();
    private int anonymousSubgraphs;

    public FlowchartParser(MermaidDiagramBuilder builder) => this.builder = builder;

    private sealed record FlowLink(string Arrow, string? Label, bool Bidirectional, bool Reversed, bool Invisible);

    public void Parse()
    {
        var document = builder.Document;
        var headerRest = document.HeaderRest;
        var scanner = new MermaidScanner(headerRest);
        var direction = scanner.ReadWhile(char.IsLetter);
        if (Directions.Contains(direction))
        {
            builder.DiagramProperties["direction"] = direction.ToUpperInvariant();
            headerRest = scanner.Rest;
        }
        headerRest = headerRest.Trim().TrimStart(';');

        foreach (var (statement, index) in ReadStatements(headerRest))
            ParseStatement(statement, document.DocLine(index));

        while (subgraphs.Count > 0)
        {
            var open = subgraphs.Pop();
            builder.Warn($"subgraph '{open.Id}' is not closed with 'end'", open.Line);
            open.EndLine = document.LastContentLine;
        }

        foreach (var node in nodes.Nodes)
        {
            if (!node.Properties.ContainsKey("subgraph")) node.Properties.TryAdd("shape", "rect");
        }
        nodes.Emit(builder);
    }

    /// <summary>Logical statements with their line index: lines are joined while a quote is open, then split on <c>;</c>.</summary>
    private IEnumerable<(string Text, int Index)> ReadStatements(string headerRest)
    {
        var document = builder.Document;
        var sources = new List<(string Text, int Index)>();
        if (!string.IsNullOrWhiteSpace(headerRest)) sources.Add((headerRest, document.HeaderIndex));
        sources.AddRange(document.BodyLines());

        string? pending = null;
        var pendingIndex = 0;
        var joined = 0;
        foreach (var (text, index) in sources)
        {
            var current = pending is null ? text : pending + "\n" + text;
            var start = pending is null ? index : pendingIndex;
            if (HasOpenQuote(current) && joined < MaxContinuationLines)
            {
                pending = current;
                pendingIndex = start;
                joined++;
                continue;
            }
            pending = null;
            joined = 0;
            foreach (var part in SplitStatements(current)) yield return (part, start);
        }
        if (pending is not null)
        {
            builder.Warn("unterminated string in flowchart statement", document.DocLine(pendingIndex));
            foreach (var part in SplitStatements(pending)) yield return (part, pendingIndex);
        }
    }

    private static bool HasOpenQuote(string text) => text.Count(c => c == '"') % 2 == 1;

    private static List<string> SplitStatements(string text)
    {
        var parts = new List<string>();
        var depth = 0;
        var quote = false;
        var pipe = false;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"') { quote = !quote; continue; }
            if (quote) continue;
            switch (c)
            {
                case '(' or '[' or '{': depth++; break;
                case ')' or ']' or '}': depth = Math.Max(0, depth - 1); break;
                case '|' when depth == 0: pipe = !pipe; break;
                case ';' when depth == 0 && !pipe:
                    parts.Add(text[start..i]);
                    start = i + 1;
                    break;
            }
        }
        parts.Add(text[start..]);
        return parts;
    }

    private void ParseStatement(string statement, int line)
    {
        var text = statement.Trim();
        if (text.Length == 0) return;
        if (MermaidText.StartsWithKeyword(text, "subgraph"))
        {
            BeginSubgraph(text[8..].Trim(), line);
            return;
        }
        if (text == "end")
        {
            EndSubgraph(line);
            return;
        }
        var word = MermaidText.LeadingWord(text);
        if (IgnoredKeywords.Contains(word) && MermaidText.StartsWithKeyword(text, word)) return;
        ParseChain(text, line);
    }

    private void BeginSubgraph(string rest, int line)
    {
        string id;
        string? title = null;
        if (rest.Length == 0)
        {
            id = "subGraph" + anonymousSubgraphs++;
        }
        else if (rest[0] == '"')
        {
            title = MermaidText.CleanLabel(rest);
            id = title;
        }
        else
        {
            var s = new MermaidScanner(rest);
            id = s.ReadWhile(c => !char.IsWhiteSpace(c) && c != '[');
            s.SkipWhitespace();
            if (s.Peek() == '[')
            {
                var close = rest.LastIndexOf(']');
                var raw = close > s.Position ? rest[(s.Position + 1)..close] : rest[(s.Position + 1)..];
                title = MermaidText.CleanLabel(raw);
            }
            else if (!s.AtEnd)
            {
                id = rest.Trim();
                title = MermaidText.CleanLabel(id);
            }
        }
        if (string.IsNullOrWhiteSpace(id)) id = string.IsNullOrWhiteSpace(title) ? "subGraph" + anonymousSubgraphs++ : title;

        var state = Touch(id, null, null, line);
        state.Properties["subgraph"] = "true";
        state.Properties.Remove("shape");
        state.Defined = true;
        state.Line = line;
        if (!string.IsNullOrWhiteSpace(title)) state.Label = title;
        subgraphs.Push(state);
    }

    private void EndSubgraph(int line)
    {
        if (subgraphs.Count == 0)
        {
            builder.Warn("'end' without an open subgraph", line);
            return;
        }
        subgraphs.Pop().EndLine = line;
    }

    private DiagramNodeState Touch(string id, string? label, string? shape, int line)
    {
        var key = builder.NodeKey(id);
        var state = nodes.GetOrAdd(key, id, line, out _);
        if (!string.IsNullOrEmpty(label) && !state.Defined)
        {
            state.Label = label;
            state.Defined = true;
            state.Line = line;
            state.EndLine = line;
            if (shape is not null) state.Properties["shape"] = shape;
        }
        else if (shape is not null && !state.Properties.ContainsKey("subgraph"))
        {
            state.Properties.TryAdd("shape", shape);
        }
        if (subgraphs.Count > 0 && state.ContainerKey is null)
        {
            var top = subgraphs.Peek();
            if (!string.Equals(top.Key, key, StringComparison.Ordinal)) state.ContainerKey = top.Key;
        }
        return state;
    }

    private void ParseChain(string text, int line)
    {
        var s = new MermaidScanner(text);
        var left = ParseNodeGroup(s, line);
        if (left is null)
        {
            builder.Warn($"unrecognized flowchart statement '{MermaidText.Truncate(text)}'", line);
            return;
        }
        while (true)
        {
            s.SkipWhitespace();
            if (s.AtEnd) return;
            var link = ScanLink(s, line);
            if (link is null)
            {
                builder.Warn($"unexpected text '{MermaidText.Truncate(s.Rest)}' in flowchart statement", line);
                return;
            }
            var right = ParseNodeGroup(s, line);
            if (right is null)
            {
                builder.Warn($"flowchart link '{link.Arrow}' has no target node", line);
                return;
            }
            if (!link.Invisible)
            {
                foreach (var from in left)
                foreach (var to in right)
                    AddEdge(from, to, link, line);
            }
            left = right;
        }
    }

    private void AddEdge(string from, string to, FlowLink link, int line)
    {
        if (link.Reversed) (from, to) = (to, from);
        builder.AddRelation(builder.NodeKey(from), builder.NodeKey(to), RelationKinds.FlowsTo, line, link.Label,
            ("label", link.Label), ("arrow", link.Arrow), ("bidirectional", link.Bidirectional ? "true" : null));
    }

    private List<string>? ParseNodeGroup(MermaidScanner s, int line)
    {
        var first = ParseNode(s, line);
        if (first is null) return null;
        var group = new List<string> { first };
        while (true)
        {
            var save = s.Position;
            s.SkipWhitespace();
            if (s.Peek() != '&')
            {
                s.Position = save;
                return group;
            }
            s.Advance();
            var next = ParseNode(s, line);
            if (next is null)
            {
                builder.Warn("'&' is not followed by a node", line);
                return group;
            }
            group.Add(next);
        }
    }

    private string? ParseNode(MermaidScanner s, int line)
    {
        s.SkipWhitespace();
        var id = ReadNodeId(s);
        if (id.Length == 0) return null;
        string? label = null;
        string? shape = null;
        if (s.Peek() == '@' && s.Peek(1) == '{') ReadShapeData(s, line, out label, out shape);
        else ReadShape(s, line, out label, out shape);
        if (s.TryConsume(":::")) s.ReadWhile(c => MermaidText.IsIdentifierChar(c) || c == '-');
        Touch(id, label, shape, line);
        return id;
    }

    private static string ReadNodeId(MermaidScanner s)
    {
        var start = s.Position;
        while (!s.AtEnd)
        {
            var c = s.Peek();
            if (MermaidText.IsIdentifierChar(c))
            {
                s.Advance();
                continue;
            }
            // Hyphens and dots inside ids ("order-service", "v1.2") but never the start of a link ("--", "-.").
            if (c is '-' or '.' && s.Position > start && MermaidText.IsIdentifierChar(s.Peek(1)))
            {
                s.Advance();
                continue;
            }
            break;
        }
        return s.Text[start..s.Position];
    }

    private void ReadShape(MermaidScanner s, int line, out string? label, out string? shape)
    {
        label = null;
        shape = null;
        foreach (var (open, close, name) in Shapes)
        {
            if (!s.StartsWith(open)) continue;
            s.Advance(open.Length);
            string[] closers = close.Length == 0 ? ["/]", "\\]"] : [close];
            string? usedCloser = null;
            string? raw = null;

            var save = s.Position;
            s.SkipWhitespace();
            if (s.Peek() == '"')
            {
                var quoted = s.ReadQuoted();
                if (quoted is not null)
                {
                    s.SkipWhitespace();
                    usedCloser = closers.FirstOrDefault(s.StartsWith);
                    if (usedCloser is not null)
                    {
                        s.Advance(usedCloser.Length);
                        raw = quoted;
                    }
                }
            }
            if (raw is null)
            {
                s.Position = save;
                var end = -1;
                foreach (var candidate in closers)
                {
                    var idx = s.Text.IndexOf(candidate, s.Position, StringComparison.Ordinal);
                    if (idx >= 0 && (end < 0 || idx < end))
                    {
                        end = idx;
                        usedCloser = candidate;
                    }
                }
                if (end < 0 || usedCloser is null)
                {
                    builder.Warn($"node shape '{open}' is not closed", line);
                    raw = s.Rest;
                    s.Position = s.Text.Length;
                }
                else
                {
                    raw = s.Text[s.Position..end];
                    s.Position = end + usedCloser.Length;
                }
            }
            label = MermaidText.CleanLabel(raw);
            shape = name == "slanted" ? SlantedShape(open, usedCloser) : name;
            return;
        }
    }

    private static string SlantedShape(string open, string? closer) => (open, closer) switch
    {
        ("[/", "\\]") => "trapezoid",
        ("[\\", "\\]") => "parallelogram-alt",
        ("[\\", "/]") => "trapezoid-alt",
        _ => "parallelogram",
    };

    /// <summary>Mermaid 11 shape data: <c>A@{ shape: cyl, label: "Orders" }</c>.</summary>
    private void ReadShapeData(MermaidScanner s, int line, out string? label, out string? shape)
    {
        label = null;
        shape = null;
        s.Advance(); // '@'
        var start = s.Position; // '{'
        var depth = 0;
        var quote = false;
        var end = -1;
        for (var i = start; i < s.Text.Length; i++)
        {
            var c = s.Text[i];
            if (c == '"') { quote = !quote; continue; }
            if (quote) continue;
            if (c == '{') depth++;
            else if (c == '}' && --depth == 0) { end = i; break; }
        }
        string body;
        if (end < 0)
        {
            builder.Warn("node shape data '@{' is not closed", line);
            body = s.Text[(start + 1)..];
            s.Position = s.Text.Length;
        }
        else
        {
            body = s.Text[(start + 1)..end];
            s.Position = end + 1;
        }
        foreach (var pair in SplitOutsideQuotes(body, ','))
        {
            var colon = pair.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0) continue;
            var key = pair[..colon].Trim().ToLowerInvariant();
            var value = pair[(colon + 1)..].Trim();
            if (key == "label") label = MermaidText.CleanLabel(value);
            else if (key == "shape") shape = MapShapeName(MermaidText.Unquote(value));
        }
    }

    private static IEnumerable<string> SplitOutsideQuotes(string text, char separator)
    {
        var quote = false;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '"') quote = !quote;
            else if (!quote && text[i] == separator)
            {
                yield return text[start..i];
                start = i + 1;
            }
        }
        yield return text[start..];
    }

    private static string MapShapeName(string name) => name.ToLowerInvariant() switch
    {
        "cyl" or "cylinder" or "db" or "database" or "das" or "h-cyl" or "lin-cyl" => "database",
        "rect" or "rectangle" or "proc" or "process" => "rect",
        "rounded" or "event" => "rounded",
        "diam" or "diamond" or "decision" or "question" => "diamond",
        "circ" or "circle" => "circle",
        "stadium" or "pill" or "terminal" => "stadium",
        "hex" or "hexagon" or "prepare" => "hexagon",
        "subproc" or "subprocess" or "subroutine" or "fr-rect" => "subroutine",
        "dbl-circ" or "double-circle" => "double-circle",
        var other => other,
    };

    private static bool IsHead(char c) => c is '>' or 'o' or 'x';

    private static bool StartsLinkBody(char first, char second) =>
        (first == '-' && second is '-' or '.') || (first == '=' && second == '=');

    /// <summary>
    /// Scans a link: optional edge id (<c>e1@</c>), optional left head (<c>&lt;</c>, <c>o</c>, <c>x</c>), the body
    /// (<c>--</c>, <c>==</c>, <c>-.</c>, <c>~~~</c>, or a text link like <c>-- text --&gt;</c>) and an optional <c>|label|</c>.
    /// </summary>
    private FlowLink? ScanLink(MermaidScanner s, int line)
    {
        s.SkipWhitespace();
        var start = s.Position;
        SkipEdgeId(s);
        char? left = null;
        var c = s.Peek();
        if (c is '<' or 'o' or 'x' && StartsLinkBody(s.Peek(1), s.Peek(2)))
        {
            left = c;
            s.Advance();
            c = s.Peek();
        }

        string core;
        string? label = null;
        char? right = null;
        if (c == '~')
        {
            var run = s.CountRun('~');
            if (run < 3) { s.Position = start; return null; }
            s.Advance(run);
            ReadPipeLabel(s, line);
            return new FlowLink(new string('~', run), null, false, false, true);
        }
        if (c == '=')
        {
            var run = s.CountRun('=');
            if (run < 2) { s.Position = start; return null; }
            s.Advance(run);
            if (IsHead(s.Peek()))
            {
                right = s.Peek();
                s.Advance();
                core = new string('=', run) + right;
            }
            else if (run >= 3) core = new string('=', run);
            else if (!ReadTextLink(s, '=', out label, out core, out right)) { s.Position = start; return null; }
        }
        else if (c == '-' && s.Peek(1) == '.')
        {
            s.Advance();
            var dots = s.CountRun('.');
            s.Advance(dots);
            if (s.Peek() == '-')
            {
                s.Advance();
                if (IsHead(s.Peek()))
                {
                    right = s.Peek();
                    s.Advance();
                }
                core = "-" + new string('.', dots) + "-" + right?.ToString();
            }
            else if (ReadDottedTextLink(s, out label, out var closing, out right)) core = "-" + closing;
            else { s.Position = start; return null; }
        }
        else if (c == '-' && s.Peek(1) == '-')
        {
            var run = s.CountRun('-');
            s.Advance(run);
            if (IsHead(s.Peek()))
            {
                right = s.Peek();
                s.Advance();
                core = new string('-', run) + right;
            }
            else if (run >= 3) core = new string('-', run);
            else if (!ReadTextLink(s, '-', out label, out core, out right)) { s.Position = start; return null; }
        }
        else
        {
            s.Position = start;
            return null;
        }

        var pipeLabel = ReadPipeLabel(s, line);
        if (pipeLabel is not null) label = pipeLabel;
        return new FlowLink(left?.ToString() + core, string.IsNullOrEmpty(label) ? null : label,
            Bidirectional: left is not null && right is not null,
            Reversed: left == '<' && right is null,
            Invisible: false);
    }

    private static void SkipEdgeId(MermaidScanner s)
    {
        var save = s.Position;
        var id = s.ReadWhile(MermaidText.IsIdentifierChar);
        if (id.Length > 0 && s.Peek() == '@' && s.Peek(1) is '-' or '=' or '~' or '<' or 'o' or 'x' or '.')
        {
            s.Advance();
            return;
        }
        s.Position = save;
    }

    /// <summary>Reads <c>text --&gt;</c> / <c>text ===</c> after an opening <c>--</c> or <c>==</c>.</summary>
    private static bool ReadTextLink(MermaidScanner s, char body, out string? label, out string core, out char? right)
    {
        var text = s.Text;
        var textStart = s.Position;
        for (var i = textStart; i < text.Length; i++)
        {
            if (text[i] == '"')
            {
                var close = text.IndexOf('"', i + 1);
                if (close > i) { i = close; continue; }
            }
            if (text[i] != body) continue;
            var run = 0;
            while (i + run < text.Length && text[i + run] == body) run++;
            var after = i + run < text.Length ? text[i + run] : '\0';
            if (run >= 2 && IsHead(after))
            {
                label = MermaidText.CleanLabel(text[textStart..i]);
                right = after;
                core = new string(body, run) + after;
                s.Position = i + run + 1;
                return true;
            }
            if (run >= 3)
            {
                label = MermaidText.CleanLabel(text[textStart..i]);
                right = null;
                core = new string(body, run);
                s.Position = i + run;
                return true;
            }
            i += run - 1;
        }
        label = null;
        core = "";
        right = null;
        return false;
    }

    /// <summary>Reads <c>text .-&gt;</c> after an opening <c>-.</c>.</summary>
    private static bool ReadDottedTextLink(MermaidScanner s, out string? label, out string closing, out char? right)
    {
        var text = s.Text;
        var textStart = s.Position;
        for (var i = textStart; i < text.Length; i++)
        {
            if (text[i] != '.') continue;
            var dots = 0;
            while (i + dots < text.Length && text[i + dots] == '.') dots++;
            if (i + dots >= text.Length || text[i + dots] != '-') { i += dots - 1; continue; }
            var after = i + dots + 1 < text.Length ? text[i + dots + 1] : '\0';
            label = MermaidText.CleanLabel(text[textStart..i]);
            if (IsHead(after))
            {
                right = after;
                closing = new string('.', dots) + "-" + after;
                s.Position = i + dots + 2;
            }
            else
            {
                right = null;
                closing = new string('.', dots) + "-";
                s.Position = i + dots + 1;
            }
            return true;
        }
        label = null;
        closing = "";
        right = null;
        return false;
    }

    private string? ReadPipeLabel(MermaidScanner s, int line)
    {
        var save = s.Position;
        s.SkipWhitespace();
        if (s.Peek() != '|')
        {
            s.Position = save;
            return null;
        }
        s.Advance();
        var text = s.Text;
        var quote = false;
        for (var i = s.Position; i < text.Length; i++)
        {
            if (text[i] == '"') quote = !quote;
            else if (!quote && text[i] == '|')
            {
                var label = MermaidText.CleanLabel(text[s.Position..i]);
                s.Position = i + 1;
                return label;
            }
        }
        builder.Warn("edge label '|' is not closed", line);
        var rest = MermaidText.CleanLabel(s.Rest);
        s.Position = text.Length;
        return rest;
    }
}
