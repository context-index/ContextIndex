// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Common;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Mermaid;

/// <summary>
/// Parser for <c>erDiagram</c>. Entities become <c>table</c> entities, attributes become <c>column</c> entities and
/// relationships become <c>references</c> relations pointing from the "many" side to the "one" side.
/// </summary>
internal sealed class ErDiagramParser
{
    private static readonly string[] LeftCardinalities = ["|o", "o|", "||", "}o", "o}", "}|", "|}"];
    private static readonly string[] RightCardinalities = ["o|", "|o", "||", "o{", "{o", "|{", "{|"];

    /// <summary>Word aliases accepted by Mermaid, longest first; <c>Many</c> tells whether the side allows many rows.</summary>
    private static readonly (string Phrase, bool Many)[] CardinalityPhrases =
    [
        ("zero or more", true), ("zero or many", true), ("one or more", true), ("one or many", true),
        ("zero or one", false), ("one or zero", false), ("many(0)", true), ("many(1)", true), ("only one", false),
        ("0+", true), ("1+", true), ("1", false),
    ];

    private static readonly HashSet<string> IgnoredKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "direction", "title", "style", "classDef", "class", "accTitle", "accDescr",
    };

    private readonly MermaidDiagramBuilder builder;
    private readonly Dictionary<string, Table> tables = new(StringComparer.Ordinal);
    private readonly List<Table> order = [];
    private Table? block;
    private int blockLine;
    private string? pendingType;
    private string? pendingName;
    private string? pendingComment;
    private bool pendingPrimary;
    private bool pendingForeign;
    private bool pendingUnique;
    private int pendingLine;

    public ErDiagramParser(MermaidDiagramBuilder builder) => this.builder = builder;

    private sealed class Table(string name, string key, int line)
    {
        public string Name { get; } = name;
        public string Key { get; } = key;
        public string? Alias { get; set; }
        public int Line { get; } = line;
        public int EndLine { get; set; } = line;
        public List<Column> Columns { get; } = [];
    }

    private sealed record Column(string Name, string Type, bool PrimaryKey, bool ForeignKey, bool Unique, string? Comment, int Line);

    private sealed record Relationship(string Token, bool LeftMany, bool RightMany, bool Identifying);

    public void Parse()
    {
        var document = builder.Document;
        foreach (var (text, index) in document.BodyLines())
        {
            var line = document.DocLine(index);
            if (block is not null && LooksLikeRelationship(text))
            {
                // A relationship inside an attribute block means the closing brace is missing.
                builder.Warn($"attribute block of entity '{block.Name}' is not closed with '}}'", blockLine);
                CompleteAttribute(line, warnIncomplete: true);
                block.EndLine = Math.Max(block.Line, line - 1);
                block = null;
            }
            if (block is not null)
            {
                ParseAttributes(text, line);
                continue;
            }
            ParseStatement(text.Trim(), line);
        }
        if (block is not null)
        {
            builder.Warn($"attribute block of entity '{block.Name}' is not closed with '}}'", blockLine);
            CompleteAttribute(document.LastContentLine, warnIncomplete: true);
            block.EndLine = document.LastContentLine;
            block = null;
        }
        Emit();
    }

    private static bool LooksLikeRelationship(string text) =>
        LeftCardinalities.Any(left => text.Contains(left + "--", StringComparison.Ordinal) || text.Contains(left + "..", StringComparison.Ordinal));

    private void ParseStatement(string text, int line)
    {
        if (text.Length == 0) return;
        var word = MermaidText.LeadingWord(text);
        if (IgnoredKeywords.Contains(word) && MermaidText.StartsWithKeyword(text, word, StringComparison.OrdinalIgnoreCase)) return;

        var s = new MermaidScanner(text);
        var left = ReadEntity(s, line);
        if (left is null)
        {
            builder.Warn($"unrecognized ER statement '{MermaidText.Truncate(text)}'", line);
            return;
        }
        s.SkipWhitespace();
        if (s.AtEnd) return;
        if (s.Peek() == '{')
        {
            s.Advance();
            block = left;
            blockLine = line;
            ParseAttributes(s.Rest, line);
            return;
        }

        var relationship = ReadRelationship(s);
        if (relationship is null)
        {
            builder.Warn($"unrecognized ER relationship in '{MermaidText.Truncate(text)}'", line);
            return;
        }
        s.SkipWhitespace();
        var right = ReadEntity(s, line);
        if (right is null)
        {
            builder.Warn($"ER relationship '{relationship.Token}' has no target entity", line);
            return;
        }
        s.SkipWhitespace();
        string? label = null;
        if (s.Peek() == ':')
        {
            s.Advance();
            label = MermaidText.CleanLabel(s.Rest);
        }
        else if (!s.AtEnd)
        {
            builder.Warn($"unexpected text '{MermaidText.Truncate(s.Rest)}' after ER relationship", line);
        }
        AddRelationship(left, right, relationship, string.IsNullOrEmpty(label) ? null : label, line);
    }

    private Table? ReadEntity(MermaidScanner s, int line)
    {
        string? name;
        if (s.Peek() == '"')
        {
            name = s.ReadQuoted();
            if (name is null) return null;
        }
        else
        {
            var start = s.Position;
            while (!s.AtEnd)
            {
                var c = s.Peek();
                if (MermaidText.IsIdentifierChar(c)) { s.Advance(); continue; }
                if (c is '-' or '.' && s.Position > start && MermaidText.IsIdentifierChar(s.Peek(1))) { s.Advance(); continue; }
                break;
            }
            name = s.Text[start..s.Position];
        }
        if (string.IsNullOrWhiteSpace(name)) return null;

        string? alias = null;
        if (s.Peek() == '[')
        {
            s.Advance();
            var raw = s.ReadUntil(']');
            if (raw is null)
            {
                builder.Warn($"alias of entity '{name}' is not closed with ']'", line);
                raw = s.Rest;
                s.Position = s.Text.Length;
            }
            alias = MermaidText.CleanLabel(raw);
        }
        if (s.TryConsume(":::")) s.ReadWhile(c => MermaidText.IsIdentifierChar(c) || c == '-');
        return Declare(name.Trim(), string.IsNullOrEmpty(alias) ? null : alias, line);
    }

    private Table Declare(string name, string? alias, int line)
    {
        var key = EntityKey.Table(name);
        if (!tables.TryGetValue(key, out var table))
        {
            table = new Table(name, key, line);
            tables.Add(key, table);
            order.Add(table);
        }
        table.Alias ??= alias;
        return table;
    }

    private static Relationship? ReadRelationship(MermaidScanner s)
    {
        var start = s.Position;
        var left = LeftCardinalities.FirstOrDefault(s.StartsWith);
        if (left is not null)
        {
            s.Advance(left.Length);
            var line = s.TryConsume("--") ? "--" : s.TryConsume("..") ? ".." : null;
            var right = line is null ? null : RightCardinalities.FirstOrDefault(s.StartsWith);
            if (line is not null && right is not null)
            {
                s.Advance(right.Length);
                return new Relationship(left + line + right, left.Contains('}', StringComparison.Ordinal),
                    right.Contains('{', StringComparison.Ordinal), line == "--");
            }
            s.Position = start;
            return null;
        }

        // Word form: "1 to zero or more", "only one optionally to one or many".
        var leftPhrase = ReadPhrase(s);
        if (leftPhrase is null) { s.Position = start; return null; }
        s.SkipWhitespace();
        bool identifying;
        if (TryConsumeWord(s, "optionally"))
        {
            s.SkipWhitespace();
            if (!TryConsumeWord(s, "to")) { s.Position = start; return null; }
            identifying = false;
        }
        else if (TryConsumeWord(s, "to")) identifying = true;
        else { s.Position = start; return null; }
        s.SkipWhitespace();
        var rightPhrase = ReadPhrase(s);
        if (rightPhrase is null) { s.Position = start; return null; }
        var token = string.Join(' ', s.Text[start..s.Position].Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return new Relationship(token, leftPhrase.Value.Many, rightPhrase.Value.Many, identifying);
    }

    private static (string Phrase, bool Many)? ReadPhrase(MermaidScanner s)
    {
        foreach (var candidate in CardinalityPhrases)
        {
            if (!s.StartsWithIgnoreCase(candidate.Phrase)) continue;
            var after = s.Peek(candidate.Phrase.Length);
            if (after != '\0' && !char.IsWhiteSpace(after)) continue;
            s.Advance(candidate.Phrase.Length);
            return candidate;
        }
        return null;
    }

    private static bool TryConsumeWord(MermaidScanner s, string word)
    {
        if (!s.StartsWithIgnoreCase(word)) return false;
        var after = s.Peek(word.Length);
        if (after != '\0' && !char.IsWhiteSpace(after)) return false;
        s.Advance(word.Length);
        return true;
    }

    private void AddRelationship(Table left, Table right, Relationship relationship, string? label, int line)
    {
        Table from;
        Table to;
        string? direction = null;
        if (!relationship.LeftMany && relationship.RightMany) (from, to) = (right, left);
        else if (relationship.LeftMany && !relationship.RightMany) (from, to) = (left, right);
        else
        {
            (from, to) = (left, right);
            direction = "unknown";
        }
        builder.AddRelation(from.Key, to.Key, RelationKinds.References, line, label,
            ("cardinality", relationship.Token), ("label", label),
            ("identifying", relationship.Identifying ? "true" : "false"), ("direction", direction));
    }

    /// <summary>
    /// Tokenizes attribute text (<c>type name [PK|FK|UK[, …]] ["comment"]</c>); several attributes may share one line.
    /// </summary>
    private void ParseAttributes(string text, int line)
    {
        var s = new MermaidScanner(text);
        while (true)
        {
            s.SkipWhitespace();
            if (s.AtEnd) break;
            var c = s.Peek();
            if (c == '}')
            {
                s.Advance();
                CompleteAttribute(line, warnIncomplete: true);
                block!.EndLine = line;
                block = null;
                var rest = s.Rest.Trim();
                if (rest.Length > 0) ParseStatement(rest, line);
                return;
            }
            if (c == '"')
            {
                var comment = s.ReadQuoted();
                if (comment is null)
                {
                    comment = s.Rest[1..];
                    s.Position = s.Text.Length;
                }
                if (pendingName is not null)
                {
                    pendingComment = comment.Trim();
                    CompleteAttribute(line, warnIncomplete: false);
                }
                else
                {
                    builder.Warn($"unexpected string \"{MermaidText.Truncate(comment)}\" in attribute block of '{block!.Name}'", line);
                }
                continue;
            }
            if (c is ',' or '{')
            {
                s.Advance();
                continue;
            }
            var word = s.ReadWhile(ch => !char.IsWhiteSpace(ch) && ch is not '"' and not ',' and not '}');
            OnWord(word, line);
        }
        CompleteAttribute(line, warnIncomplete: true);
    }

    private void OnWord(string word, int line)
    {
        if (pendingType is null)
        {
            pendingType = word;
            pendingLine = line;
            return;
        }
        if (pendingName is null)
        {
            pendingName = word;
            return;
        }
        switch (word.ToUpperInvariant())
        {
            case "PK": pendingPrimary = true; return;
            case "FK": pendingForeign = true; return;
            case "UK": pendingUnique = true; return;
        }
        CompleteAttribute(line, warnIncomplete: true);
        pendingType = word;
        pendingLine = line;
    }

    private void CompleteAttribute(int line, bool warnIncomplete)
    {
        if (block is not null && pendingType is not null && pendingName is not null)
        {
            if (!block.Columns.Any(c => string.Equals(c.Name, pendingName, StringComparison.OrdinalIgnoreCase)))
            {
                block.Columns.Add(new Column(pendingName, pendingType, pendingPrimary, pendingForeign, pendingUnique,
                    string.IsNullOrEmpty(pendingComment) ? null : pendingComment, pendingLine));
            }
        }
        else if (warnIncomplete && pendingType is not null)
        {
            builder.Warn($"incomplete attribute '{pendingType}' in entity '{block?.Name}'", line);
        }
        pendingType = null;
        pendingName = null;
        pendingComment = null;
        pendingPrimary = pendingForeign = pendingUnique = false;
    }

    private void Emit()
    {
        var entities = builder.Analysis.Entities;
        foreach (var table in order)
        {
            entities.Add(new ExtractedEntity
            {
                Key = table.Key,
                Kind = EntityKinds.Table,
                Name = table.Name,
                StartLine = table.Line,
                EndLine = Math.Max(table.Line, table.EndLine),
                Certainty = builder.Certainty,
                ContainerKey = builder.DiagramKey,
                Properties = AnalysisFactory.Props(("alias", table.Alias)),
            });
            foreach (var column in table.Columns)
            {
                entities.Add(new ExtractedEntity
                {
                    Key = EntityKey.Column(table.Name, column.Name),
                    Kind = EntityKinds.Column,
                    Name = column.Name,
                    StartLine = column.Line,
                    EndLine = column.Line,
                    Certainty = builder.Certainty,
                    ContainerKey = table.Key,
                    Signature = column.Type + " " + column.Name,
                    Description = column.Comment,
                    Properties = AnalysisFactory.Props(
                        ("dataType", column.Type),
                        ("primaryKey", column.PrimaryKey ? "true" : null),
                        ("foreignKey", column.ForeignKey ? "true" : null),
                        ("unique", column.Unique ? "true" : null),
                        ("comment", column.Comment)),
                });
            }
        }
    }
}
