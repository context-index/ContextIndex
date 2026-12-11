// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Mermaid;

/// <summary>
/// Parser for <c>sequenceDiagram</c>. Participants/actors become diagram nodes; messages become <c>calls</c> relations,
/// de-duplicated per (sender, receiver) pair. A dashed reply to an earlier call is folded into that call.
/// </summary>
internal sealed class SequenceDiagramParser
{
    /// <summary>Message arrows, longest first so that <c>--&gt;&gt;</c> wins over <c>--&gt;</c>.</summary>
    private static readonly string[] Arrows = ["<<-->>", "<<->>", "-->>", "->>", "-->", "->", "--x", "-x", "--)", "-)"];

    private static readonly HashSet<string> BlockStarts = new(StringComparer.OrdinalIgnoreCase)
    {
        "loop", "alt", "opt", "par", "par_over", "critical", "break", "rect", "box",
    };

    private static readonly HashSet<string> BlockContinuations = new(StringComparer.OrdinalIgnoreCase) { "else", "and", "option" };

    private static readonly HashSet<string> IgnoredKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "autonumber", "link", "links", "properties", "details", "accTitle", "accDescr",
    };

    private readonly MermaidDiagramBuilder builder;
    private readonly DiagramNodeRegistry participants = new();
    private readonly Dictionary<string, string> lookup = new(StringComparer.Ordinal);
    private readonly Dictionary<(string From, string To), Call> calls = [];
    private readonly List<Call> callOrder = [];
    private readonly Stack<(string Kind, int Line)> blocks = new();

    public SequenceDiagramParser(MermaidDiagramBuilder builder) => this.builder = builder;

    private sealed class Call
    {
        public required string FromKey { get; init; }
        public required string ToKey { get; init; }
        public string? Message { get; init; }
        public required string Arrow { get; init; }
        public int Line { get; init; }
        public int Count { get; set; } = 1;
        public int Replies { get; set; }
        public string? ReplyMessage { get; set; }
    }

    public void Parse()
    {
        var document = builder.Document;
        foreach (var (text, index) in document.BodyLines())
        {
            var line = document.DocLine(index);
            var t = text.Trim();
            var word = MermaidText.LeadingWord(t);
            var isKeyword = word.Length > 0 && (t.Length == word.Length || char.IsWhiteSpace(t[word.Length]) || t[word.Length] == ':');
            if (isKeyword && HandleKeyword(word.ToLowerInvariant(), t[word.Length..].Trim(), line)) continue;
            if (!ParseMessage(t, line))
                builder.Warn($"unrecognized sequence diagram statement '{MermaidText.Truncate(t)}'", line);
        }
        while (blocks.Count > 0)
        {
            var (kind, line) = blocks.Pop();
            builder.Warn($"'{kind}' block is not closed with 'end'", line);
        }

        participants.Emit(builder);
        foreach (var call in callOrder)
        {
            builder.AddRelation(call.FromKey, call.ToKey, RelationKinds.Calls, call.Line, call.Message,
                ("message", call.Message),
                ("arrow", call.Arrow),
                ("count", call.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("replies", call.Replies > 0 ? call.Replies.ToString(System.Globalization.CultureInfo.InvariantCulture) : null),
                ("replyMessage", call.ReplyMessage),
                ("bidirectional", call.Arrow.StartsWith("<<", StringComparison.Ordinal) ? "true" : null));
        }
    }

    private bool HandleKeyword(string keyword, string rest, int line)
    {
        switch (keyword)
        {
            case "participant" or "actor":
                Declare(keyword, rest, line);
                return true;
            case "create":
            {
                var kind = MermaidText.LeadingWord(rest).ToLowerInvariant();
                if (kind is "participant" or "actor") Declare(kind, rest[kind.Length..].Trim(), line);
                else builder.Warn("'create' must be followed by 'participant' or 'actor'", line);
                return true;
            }
            case "destroy" or "activate" or "deactivate":
                if (rest.Length > 0) Ensure(rest, line);
                return true;
            case "note":
                ParseNote(rest, line);
                return true;
            case "end":
                if (blocks.Count == 0) builder.Warn("'end' without an open block", line);
                else blocks.Pop();
                return true;
            case "title":
                var title = MermaidText.CleanLabel(rest.TrimStart(':'));
                if (title.Length > 0) builder.Title ??= title;
                return true;
        }
        if (IgnoredKeywords.Contains(keyword)) return true;
        if (BlockStarts.Contains(keyword))
        {
            blocks.Push((keyword, line));
            return true;
        }
        if (BlockContinuations.Contains(keyword))
        {
            if (blocks.Count == 0) builder.Warn($"'{keyword}' outside of a block", line);
            return true;
        }
        return false;
    }

    /// <summary>
    /// <c>participant A</c>, <c>participant A as Alice</c>, <c>actor U as User</c>,
    /// <c>participant "Order Service" as OS</c> (quoted display name with a short id) and <c>participant A@{ "type": "database" }</c>.
    /// </summary>
    private void Declare(string kind, string rest, int line)
    {
        var participantType = kind;
        var metaStart = rest.IndexOf("@{", StringComparison.Ordinal);
        if (metaStart >= 0)
        {
            var metaEnd = rest.IndexOf('}', metaStart);
            var meta = metaEnd > metaStart ? rest[(metaStart + 2)..metaEnd] : rest[(metaStart + 2)..];
            var type = ReadMetaValue(meta, "type");
            if (!string.IsNullOrWhiteSpace(type)) participantType = type.ToLowerInvariant();
            rest = (rest[..metaStart] + (metaEnd > metaStart ? rest[(metaEnd + 1)..] : "")).Trim();
        }

        string name;
        string? alias = null;
        var quoted = false;
        if (rest.StartsWith('"'))
        {
            var end = rest.IndexOf('"', 1);
            if (end > 0)
            {
                name = rest[1..end];
                quoted = true;
                var after = rest[(end + 1)..].Trim();
                if (after.StartsWith("as ", StringComparison.Ordinal)) alias = after[3..].Trim();
            }
            else name = rest.Trim('"');
        }
        else
        {
            var asIndex = IndexOfAs(rest);
            if (asIndex > 0)
            {
                name = rest[..asIndex].Trim();
                alias = rest[(asIndex + 2)..].Trim();
            }
            else name = rest.Trim();
        }
        name = name.Trim();
        if (name.Length == 0)
        {
            builder.Warn($"'{kind}' declaration without a name", line);
            return;
        }
        if (string.IsNullOrWhiteSpace(alias)) alias = null;

        // "participant A as Alice": id A, shown as Alice. "participant "Order Service" as OS": messages use OS.
        var id = quoted && alias is not null ? alias : name;
        var label = quoted && alias is not null ? MermaidText.CleanLabel(name) : MermaidText.CleanLabel(alias ?? name);
        var key = builder.NodeKey(id);
        var state = participants.GetOrAdd(key, id, line, out _);
        if (!state.Defined)
        {
            state.Defined = true;
            state.Line = line;
            state.EndLine = line;
            state.Label = label;
            state.Properties["participantType"] = participantType;
            state.Properties["alias"] = alias;
        }
        lookup[EntityKey.Normalize(id)] = key;
        lookup.TryAdd(EntityKey.Normalize(label), key);
    }

    private static int IndexOfAs(string text)
    {
        for (var i = 1; i + 2 < text.Length; i++)
        {
            if (text[i] == 'a' && text[i + 1] == 's' && char.IsWhiteSpace(text[i - 1]) && char.IsWhiteSpace(text[i + 2])) return i;
        }
        return -1;
    }

    private static string? ReadMetaValue(string meta, string key)
    {
        foreach (var pair in meta.Split(','))
        {
            var colon = pair.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0) continue;
            if (!string.Equals(MermaidText.Unquote(pair[..colon]), key, StringComparison.OrdinalIgnoreCase)) continue;
            return MermaidText.Unquote(pair[(colon + 1)..]);
        }
        return null;
    }

    /// <summary>Resolves a participant by id or display name, creating an implicit participant when unknown.</summary>
    private string Ensure(string name, int line)
    {
        name = name.Trim();
        if (lookup.TryGetValue(EntityKey.Normalize(name), out var key)) return key;
        key = builder.NodeKey(name);
        var state = participants.GetOrAdd(key, name, line, out _);
        state.Properties.TryAdd("participantType", "participant");
        lookup[EntityKey.Normalize(name)] = key;
        return key;
    }

    private void ParseNote(string rest, int line)
    {
        var colon = rest.IndexOf(':', StringComparison.Ordinal);
        var target = (colon >= 0 ? rest[..colon] : rest).Trim();
        foreach (var prefix in new[] { "right of", "left of", "over" })
        {
            if (!target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            target = target[prefix.Length..];
            break;
        }
        foreach (var part in target.Split(','))
        {
            if (!string.IsNullOrWhiteSpace(part)) Ensure(part, line);
        }
    }

    private bool ParseMessage(string text, int line)
    {
        var colon = text.IndexOf(':', StringComparison.Ordinal);
        var head = colon >= 0 ? text[..colon] : text;
        if (!TryFindArrow(head, out var position, out var arrow)) return false;

        var from = head[..position].Trim();
        var after = head[(position + arrow.Length)..].TrimStart();
        if (after.StartsWith('+') || after.StartsWith('-')) after = after[1..];
        var to = after.Trim();
        if (from.Length == 0 || to.Length == 0)
        {
            builder.Warn($"message '{arrow}' without sender or receiver", line);
            return true;
        }
        var message = colon >= 0 ? MermaidText.CleanLabel(text[(colon + 1)..]) : "";
        var fromKey = Ensure(from, line);
        var toKey = Ensure(to, line);
        if (string.Equals(fromKey, toKey, StringComparison.Ordinal)) return true;

        var dashed = arrow.StartsWith("--", StringComparison.Ordinal) || arrow.StartsWith("<<--", StringComparison.Ordinal);
        if (dashed && !calls.ContainsKey((fromKey, toKey)) && calls.TryGetValue((toKey, fromKey), out var forward))
        {
            forward.Replies++;
            forward.ReplyMessage ??= message.Length == 0 ? null : message;
            return true;
        }
        if (calls.TryGetValue((fromKey, toKey), out var existing))
        {
            existing.Count++;
            return true;
        }
        var call = new Call { FromKey = fromKey, ToKey = toKey, Message = message.Length == 0 ? null : message, Arrow = arrow, Line = line };
        calls.Add((fromKey, toKey), call);
        callOrder.Add(call);
        return true;
    }

    /// <summary>Finds the first arrow whose receiver part contains no further arrow (names may contain hyphens).</summary>
    private static bool TryFindArrow(string head, out int position, out string arrow)
    {
        for (var i = 1; i < head.Length; i++)
        {
            foreach (var candidate in Arrows)
            {
                if (!head.AsSpan(i).StartsWith(candidate, StringComparison.Ordinal)) continue;
                var receiver = head[(i + candidate.Length)..];
                if (Arrows.Any(a => receiver.Contains(a, StringComparison.Ordinal))) break;
                position = i;
                arrow = candidate;
                return true;
            }
        }
        position = -1;
        arrow = "";
        return false;
    }
}
