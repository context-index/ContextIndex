// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Sql;

/// <summary>
/// Dialect-tolerant recursive-descent recognizer for DDL that ScriptDom rejects (PostgreSQL, SQLite, MySQL, Oracle-ish).
/// DDL facts use the builder's structural certainty; references found by keyword scanning of routine bodies are
/// <see cref="Certainty.Inferred"/>.
/// </summary>
internal sealed class GenericSqlParser
{
    private static readonly HashSet<string> ColumnConstraintWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "CONSTRAINT", "NOT", "NULL", "DEFAULT", "PRIMARY", "UNIQUE", "REFERENCES", "CHECK", "GENERATED", "AUTOINCREMENT",
        "AUTO_INCREMENT", "IDENTITY", "COLLATE", "COMMENT", "ON", "AS", "CHARSET", "KEY", "SPARSE", "ROWGUIDCOL", "FILESTREAM",
        "MASKED", "ENCRYPTED", "HIDDEN", "DEFERRABLE", "INITIALLY", "INVISIBLE", "VISIBLE", "COLUMN_FORMAT", "STORAGE", "STORED",
        "VIRTUAL", "PERSISTED", "ENCODE", "COMPRESSION", "WITH", "ASC", "DESC", "FOR",
    };

    private static readonly HashSet<string> CreateModifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "GLOBAL", "LOCAL", "UNLOGGED", "VIRTUAL", "RECURSIVE", "FULLTEXT", "SPATIAL", "BITMAP", "FORCE", "EDITIONABLE",
        "NONEDITIONABLE", "SECURE", "TRANSIENT", "VOLATILE", "EXTERNAL", "FOREIGN",
    };

    private static readonly HashSet<string> RoutineClauseWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "AS", "IS", "LANGUAGE", "BEGIN", "IMMUTABLE", "STABLE", "VOLATILE", "STRICT", "SECURITY", "DETERMINISTIC", "NOT", "NO",
        "READS", "MODIFIES", "CONTAINS", "COMMENT", "RETURN", "WITH", "CALLED", "PARALLEL", "COST", "ROWS", "SET", "LEAKPROOF",
        "EXTERNAL", "SQL", "WINDOW", "SUPPORT", "TRANSFORM", "DEFINER", "INVOKER", "ATOMIC",
    };

    private static readonly HashSet<string> SerialTypes = new(StringComparer.OrdinalIgnoreCase)
    { "serial", "serial2", "serial4", "serial8", "smallserial", "bigserial" };

    private readonly string text;
    private readonly SqlFactBuilder builder;

    private GenericSqlParser(string text, SqlFactBuilder builder)
    {
        this.text = text;
        this.builder = builder;
    }

    /// <summary>Tokenizes, splits and recognizes the script. Returns the statements (for chunking) and per-statement problems.</summary>
    public static List<SqlStatement> Analyze(string sql, IReadOnlyList<SqlToken> tokens, SqlFactBuilder builder, List<AnalysisDiagnostic> diagnostics)
    {
        var parser = new GenericSqlParser(sql, builder);
        var statements = SqlStatementSplitter.Split(tokens);
        foreach (var statement in statements)
        {
            try
            {
                parser.ParseStatement(statement);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                    "Generic SQL parser skipped a statement: " + ex.Message, statement.StartLine + builder.LineOffset, SqlFragment.AnalyzerId));
            }
        }
        return statements;
    }

    private void ParseStatement(SqlStatement statement)
    {
        var c = new TokenCursor(statement.Tokens);
        if (c.Accept("CREATE"))
        {
            if (!c.AcceptSequence("OR", "REPLACE")) c.AcceptSequence("OR", "ALTER");
            var unique = false;
            bool? clustered = null;
            var temporary = false;
            var materialized = false;
            while (!c.AtEnd)
            {
                if (c.Accept("UNIQUE")) unique = true;
                else if (c.Accept("CLUSTERED")) clustered = true;
                else if (c.Accept("NONCLUSTERED")) clustered = false;
                else if (c.AcceptAny("TEMP", "TEMPORARY")) temporary = true;
                else if (c.Accept("MATERIALIZED")) materialized = true;
                else if (c.AcceptSequence("NO", "FORCE") || c.Accept("CONSTRAINT")) { }
                else if (c.Current is { } m && m.Kind == SqlTokenKind.Word && CreateModifiers.Contains(m.Text)) c.Position++;
                else if (c.Accept("DEFINER")) SkipDefiner(c);
                else if (c.Accept("ALGORITHM")) { c.Next(); c.Next(); }
                else if (c.AcceptSequence("SQL", "SECURITY")) c.Next();
                else break;
            }

            if (c.Accept("TABLE")) CreateTable(c, statement, temporary);
            else if (c.Accept("VIEW")) CreateView(c, statement, materialized);
            else if (c.Accept("INDEX")) CreateIndex(c, statement, unique, clustered);
            else if (c.Accept("TRIGGER")) CreateTrigger(c, statement);
            else if (c.AcceptAny("PROCEDURE", "PROC")) CreateRoutine(c, statement, EntityKinds.Procedure);
            else if (c.Accept("FUNCTION")) CreateRoutine(c, statement, EntityKinds.SqlFunction);
            else if (c.Accept("SEQUENCE"))
            {
                c.AcceptSequence("IF", "NOT", "EXISTS");
                if (c.ParseName() is { } sequence) builder.AddSequence(sequence, statement.StartLine, statement.EndLine);
            }
        }
        else if (c.Accept("ALTER") && c.Accept("TABLE"))
        {
            AlterTable(c);
        }
    }

    private static void SkipDefiner(TokenCursor c)
    {
        while (!c.AtEnd && !(c.Current is { Kind: SqlTokenKind.Word } t
                             && (t.Is("PROCEDURE") || t.Is("PROC") || t.Is("FUNCTION") || t.Is("TRIGGER") || t.Is("VIEW") || t.Is("EVENT")
                                 || t.Is("SQL") || t.Is("ALGORITHM"))))
        {
            c.Position++;
        }
    }

    // ---------------------------------------------------------------- tables

    private void CreateTable(TokenCursor c, SqlStatement statement, bool temporary)
    {
        c.AcceptSequence("IF", "NOT", "EXISTS");
        var table = c.ParseName();
        if (table is null || table.IsTemporary) return;
        builder.AddTable(table, statement.StartLine, statement.EndLine, temporary);
        if (!c.IsPunct("(")) return;
        foreach (var element in TokenCursor.SplitTopLevel(c.ReadGroup()))
            ParseTableElement(table, element, allowColumn: true);
    }

    private void ParseTableElement(SqlObjectName table, List<SqlToken> element, bool allowColumn)
    {
        var e = new TokenCursor(element);
        var line = element[0].Line;
        string? constraintName = null;
        if (e.Accept("CONSTRAINT")) constraintName = e.ParseIdentifier();

        if (e.AcceptSequence("PRIMARY", "KEY"))
        {
            var clustered = ReadClustered(e);
            builder.AddPrimaryKey(table, constraintName, ReadColumnList(e), line, clustered);
        }
        else if (e.AcceptSequence("FOREIGN", "KEY"))
        {
            if (!e.IsPunct("(") && e.IsIdentifier()) e.Position++; // MySQL: FOREIGN KEY fk_name (cols)
            var columns = ReadColumnList(e);
            if (ReadReferences(e) is { } reference)
                builder.AddForeignKey(table, constraintName, columns, reference.Table, reference.Columns, reference.OnDelete, reference.OnUpdate, line);
        }
        else if (e.Accept("UNIQUE"))
        {
            e.AcceptAny("KEY", "INDEX");
            ReadClustered(e);
            if (!e.IsPunct("(") && e.IsIdentifier()) e.Position++;
            ReadClustered(e);
            builder.AddUnique(table, ReadColumnList(e));
        }
        else if (e.IsKeyword("CHECK") || e.IsKeyword("EXCLUDE") || e.IsKeyword("LIKE") || e.IsKeyword("PERIOD"))
        {
            // Not modeled.
        }
        else if (e.IsKeyword("DEFAULT") && constraintName is not null)
        {
            // T-SQL: CONSTRAINT DF_x DEFAULT (expr) FOR column
            e.Position++;
            var expression = ReadDefaultExpression(e);
            if (e.Accept("FOR") && e.ParseIdentifier() is { } columnName && builder.FindColumn(table, columnName) is { } column)
                column.Default ??= expression;
        }
        else if (constraintName is null && IsInlineIndex(e))
        {
            e.AcceptAny("FULLTEXT", "SPATIAL");
            e.AcceptAny("KEY", "INDEX");
            string? name = null;
            if (!e.IsPunct("(") && e.IsIdentifier()) name = e.ParseIdentifier();
            var clustered = ReadClustered(e);
            var columns = ReadColumnList(e);
            if (columns.Count > 0)
            {
                builder.AddIndex(table, name ?? SynthesizedIndexName(table, columns), columns, unique: false, clustered,
                    line, element[^1].EndLine);
            }
        }
        else if (constraintName is null && allowColumn)
        {
            ParseColumnDefinition(table, e);
        }
    }

    /// <summary>
    /// <c>KEY|INDEX [name] [CLUSTERED|NONCLUSTERED] (col, ...)</c> (MySQL/T-SQL inline index) as opposed to a column
    /// that happens to be named <c>key</c> or <c>index</c> (<c>key varchar(50)</c>).
    /// </summary>
    private static bool IsInlineIndex(TokenCursor e)
    {
        var offset = 0;
        if (e.IsKeyword("FULLTEXT") || e.IsKeyword("SPATIAL")) offset++;
        if (!(e.IsKeyword("KEY", offset) || e.IsKeyword("INDEX", offset))) return false;
        offset++;
        if (!e.IsPunct("(", offset) && e.IsIdentifier(offset)) offset++;
        if (e.IsKeyword("CLUSTERED", offset) || e.IsKeyword("NONCLUSTERED", offset)) offset++;
        return e.IsPunct("(", offset) && e.Peek(offset + 1) is { IsIdentifier: true };
    }

    private void ParseColumnDefinition(SqlObjectName table, TokenCursor e)
    {
        if (e.Current is not { IsIdentifier: true } nameToken) return;
        e.Position++;
        var column = new SqlColumnFact { Name = nameToken.Value, Line = nameToken.Line };
        builder.AddColumn(table, column);

        if (e.Accept("AS"))
        {
            column.Computed = ReadComputed(e);
            return;
        }

        var typeTokens = new List<string>();
        while (!e.AtEnd)
        {
            var t = e.Current!.Value;
            if (t.IsPunct("("))
            {
                typeTokens.AddRange(e.ReadGroupWithParentheses().Select(x => x.Text));
                continue;
            }
            if (t.IsPunct("["))
            {
                typeTokens.Add("[");
                e.Position++;
                while (!e.AtEnd && !e.IsPunct("]")) typeTokens.Add(e.Next()!.Value.Text);
                if (e.AcceptPunct("]")) typeTokens.Add("]");
                continue;
            }
            if (t.IsPunct(".") && typeTokens.Count > 0)
            {
                typeTokens.Add(".");
                e.Position++;
                continue;
            }
            if (t.Kind == SqlTokenKind.Word)
            {
                if ((t.Is("WITH") || t.Is("WITHOUT")) && e.IsKeyword("TIME", 1) && e.IsKeyword("ZONE", 2))
                {
                    typeTokens.Add(t.Text); typeTokens.Add(e.Peek(1)!.Value.Text); typeTokens.Add(e.Peek(2)!.Value.Text);
                    e.Position += 3;
                    continue;
                }
                if (t.Is("CHARACTER") && e.IsKeyword("SET", 1)) break;
                if (ColumnConstraintWords.Contains(t.Text)) break;
                typeTokens.Add(t.Text);
                e.Position++;
                continue;
            }
            if (t.Kind == SqlTokenKind.QuotedIdentifier)
            {
                typeTokens.Add(t.Value);
                e.Position++;
                continue;
            }
            break;
        }
        if (typeTokens.Count > 0)
        {
            column.DataType = SqlText.Join(typeTokens);
            if (SerialTypes.Contains(column.DataType)) column.Identity = true;
        }

        string? constraintName = null;
        while (!e.AtEnd)
        {
            var t = e.Current!.Value;
            if (e.Accept("CONSTRAINT")) { constraintName = e.ParseIdentifier(); continue; }
            if (e.AcceptSequence("NOT", "NULL")) column.Nullable = false;
            else if (e.Accept("NULL")) column.Nullable = true;
            else if (e.Accept("NOT")) e.Next();
            else if (e.Accept("DEFAULT")) column.Default = ReadDefaultExpression(e);
            else if (e.AcceptSequence("PRIMARY", "KEY"))
            {
                e.AcceptAny("ASC", "DESC");
                var clustered = ReadClustered(e);
                builder.AddPrimaryKey(table, constraintName, [column.Name], t.Line, clustered);
            }
            else if (e.Accept("UNIQUE")) { e.Accept("KEY"); column.Unique = true; }
            else if (e.IsKeyword("REFERENCES"))
            {
                if (ReadReferences(e) is { } reference)
                {
                    builder.AddForeignKey(table, constraintName, [column.Name], reference.Table, reference.Columns,
                        reference.OnDelete, reference.OnUpdate, t.Line);
                }
            }
            else if (e.Accept("CHECK")) e.SkipGroup();
            else if (e.Accept("GENERATED"))
            {
                while (!e.AtEnd && !e.IsKeyword("AS")) e.Position++;
                e.Accept("AS");
                if (e.Accept("IDENTITY")) { column.Identity = true; e.SkipGroup(); }
                else if (e.IsPunct("(")) column.Computed = Render(e.ReadGroup());
            }
            else if (e.AcceptAny("AUTOINCREMENT", "AUTO_INCREMENT")) column.Identity = true;
            else if (e.Accept("IDENTITY")) { column.Identity = true; e.SkipGroup(); }
            else if (e.Accept("COLLATE")) e.Next();
            else if (e.Accept("COMMENT"))
            {
                if (e.Current is { Kind: SqlTokenKind.String } comment) { column.Description = comment.Value; e.Position++; }
            }
            else if (e.Accept("ON"))
            {
                // MySQL "ON UPDATE CURRENT_TIMESTAMP", SQLite "ON CONFLICT REPLACE".
                e.Next();
                e.Next();
                e.SkipGroup();
            }
            else if (e.Accept("AS")) column.Computed = ReadComputed(e);
            else if (e.AcceptSequence("CHARACTER", "SET") || e.Accept("CHARSET")) e.Next();
            else if (e.IsPunct("(")) e.SkipGroup();
            else e.Position++;
            if (!t.Is("CONSTRAINT")) constraintName = null;
        }
    }

    private static string? ReadComputed(TokenCursor e)
    {
        var tokens = e.IsPunct("(") ? e.ReadGroup() : e.Rest().TakeWhile(t => !t.Is("PERSISTED") && !t.Is("STORED") && !t.Is("VIRTUAL")).ToList();
        return tokens.Count == 0 ? null : Render(tokens);
    }

    private static string Render(IEnumerable<SqlToken> tokens) => SqlText.Join(tokens.Select(t => t.Text));

    /// <summary>Reads a default expression: a primary (literal, word, function call, group) followed by casts/operators.</summary>
    private static string? ReadDefaultExpression(TokenCursor e)
    {
        var tokens = new List<SqlToken>();
        void ReadPrimary()
        {
            while (e.Current is { } sign && (sign.IsOperator("-") || sign.IsOperator("+")))
            {
                tokens.Add(sign);
                e.Position++;
            }
            if (e.AtEnd) return;
            var t = e.Current!.Value;
            if (t.IsPunct("(")) { tokens.AddRange(e.ReadGroupWithParentheses()); return; }
            if (t.Kind == SqlTokenKind.Word && e.IsPunct("(", 1))
            {
                tokens.Add(t);
                e.Position++;
                tokens.AddRange(e.ReadGroupWithParentheses());
                return;
            }
            if (t.Kind is SqlTokenKind.Word or SqlTokenKind.String or SqlTokenKind.Number or SqlTokenKind.QuotedIdentifier or SqlTokenKind.Variable)
            {
                tokens.Add(t);
                e.Position++;
            }
        }

        ReadPrimary();
        while (!e.AtEnd)
        {
            var t = e.Current!.Value;
            if (t.IsOperator("::"))
            {
                tokens.Add(t);
                e.Position++;
                while (e.Current is { Kind: SqlTokenKind.Word } w && !ColumnConstraintWords.Contains(w.Text) && !w.Is("NULL"))
                {
                    tokens.Add(w);
                    e.Position++;
                }
                if (e.IsPunct("(")) tokens.AddRange(e.ReadGroupWithParentheses());
                while (e.IsPunct("[") && e.IsPunct("]", 1))
                {
                    tokens.Add(e.Next()!.Value);
                    tokens.Add(e.Next()!.Value);
                }
                continue;
            }
            if (t.Kind == SqlTokenKind.Operator && t.Text is "+" or "-" or "*" or "/" or "||" or "%")
            {
                tokens.Add(t);
                e.Position++;
                ReadPrimary();
                continue;
            }
            break;
        }
        if (tokens.Count == 0) return null;
        return SqlText.StripEnclosingParentheses(Render(tokens));
    }

    private static bool? ReadClustered(TokenCursor e)
    {
        if (e.Accept("CLUSTERED")) return true;
        if (e.Accept("NONCLUSTERED")) return false;
        return null;
    }

    /// <summary>Reads <c>( col [ASC|DESC], ... )</c>; expressions are rendered as text. Empty when no group follows.</summary>
    private static List<string> ReadColumnList(TokenCursor e)
    {
        var columns = new List<string>();
        if (!e.IsPunct("(")) return columns;
        foreach (var item in TokenCursor.SplitTopLevel(e.ReadGroup()))
        {
            if (ColumnNameOf(item) is { } name) columns.Add(name);
        }
        return columns;
    }

    private static string? ColumnNameOf(List<SqlToken> item)
    {
        if (item.Count == 0) return null;
        var first = item[0];
        if (first.IsIdentifier)
        {
            var simple = item.Count == 1 || !item[1].IsPunct("(")
                || (item.Count >= 4 && item[2].Kind == SqlTokenKind.Number && item[3].IsPunct(")")); // MySQL prefix length col(10)
            if (simple && !(item.Count > 1 && item[1].IsPunct("."))) return first.Value;
        }
        var trimmed = item.ToList();
        while (trimmed.Count > 1 && trimmed[^1].Kind == SqlTokenKind.Word
               && (trimmed[^1].Is("ASC") || trimmed[^1].Is("DESC") || trimmed[^1].Is("FIRST") || trimmed[^1].Is("LAST") || trimmed[^1].Is("NULLS")))
        {
            trimmed.RemoveAt(trimmed.Count - 1);
        }
        return Render(trimmed);
    }

    private sealed record Reference(SqlObjectName Table, List<string> Columns, string? OnDelete, string? OnUpdate);

    private static Reference? ReadReferences(TokenCursor e)
    {
        if (!e.Accept("REFERENCES")) return null;
        var table = e.ParseName();
        if (table is null) return null;
        var columns = ReadColumnList(e);
        string? onDelete = null;
        string? onUpdate = null;
        while (!e.AtEnd)
        {
            if (e.Accept("MATCH")) e.Next();
            else if (e.AcceptSequence("ON", "DELETE")) onDelete = ReadAction(e);
            else if (e.AcceptSequence("ON", "UPDATE")) onUpdate = ReadAction(e);
            else if (e.AcceptSequence("NOT", "FOR", "REPLICATION") || e.AcceptSequence("NOT", "DEFERRABLE") || e.Accept("DEFERRABLE")) { }
            else if (e.Accept("INITIALLY")) e.Next();
            else if (e.Accept("ENABLE") || e.Accept("DISABLE") || e.Accept("NOVALIDATE") || e.Accept("VALIDATE")) { }
            else break;
        }
        return new Reference(table, columns, onDelete, onUpdate);
    }

    private static string? ReadAction(TokenCursor e)
    {
        if (e.AcceptSequence("NO", "ACTION")) return "no action";
        if (e.AcceptSequence("SET", "NULL")) return "set null";
        if (e.AcceptSequence("SET", "DEFAULT")) return "set default";
        if (e.Accept("CASCADE")) return "cascade";
        if (e.Accept("RESTRICT")) return "restrict";
        return e.Next()?.Text.ToLowerInvariant();
    }

    private static string SynthesizedIndexName(SqlObjectName table, IReadOnlyList<string> columns)
    {
        var parts = columns.Select(c => new string(c.Where(ch => char.IsLetterOrDigit(ch) || ch == '_').ToArray())).Where(p => p.Length > 0);
        return table.BaseName + "_" + string.Join('_', parts) + "_idx";
    }

    private void AlterTable(TokenCursor c)
    {
        c.Accept("ONLY");
        c.AcceptSequence("IF", "EXISTS");
        c.Accept("ONLY");
        var table = c.ParseName();
        if (table is null) return;
        if (c.Current is { } star && star.IsOperator("*")) c.Position++;
        var lastAddedColumn = false;
        foreach (var action in TokenCursor.SplitTopLevel(c.Rest()))
        {
            var a = new TokenCursor(action);
            if (a.Accept("WITH")) a.AcceptAny("CHECK", "NOCHECK");
            if (a.Accept("ADD"))
            {
                if (a.IsKeyword("CONSTRAINT") || a.IsKeyword("PRIMARY") || a.IsKeyword("FOREIGN") || a.IsKeyword("UNIQUE")
                    || a.IsKeyword("CHECK") || a.IsKeyword("INDEX") || a.IsKeyword("KEY") || a.IsKeyword("FULLTEXT") || a.IsKeyword("SPATIAL"))
                {
                    ParseTableElement(table, a.Rest(), allowColumn: false);
                    lastAddedColumn = false;
                }
                else
                {
                    a.Accept("COLUMN");
                    a.AcceptSequence("IF", "NOT", "EXISTS");
                    var rest = a.Rest();
                    if (rest.Count > 0) ParseTableElement(table, rest, allowColumn: true);
                    lastAddedColumn = true;
                }
            }
            else if (lastAddedColumn && a.IsIdentifier() && !a.IsKeyword("DROP") && !a.IsKeyword("ALTER"))
            {
                ParseTableElement(table, a.Rest(), allowColumn: true);
            }
            else
            {
                lastAddedColumn = false;
            }
        }
    }

    // ---------------------------------------------------------------- indexes

    private void CreateIndex(TokenCursor c, SqlStatement statement, bool unique, bool? clustered)
    {
        c.Accept("CONCURRENTLY");
        c.AcceptSequence("IF", "NOT", "EXISTS");
        string? name = null;
        if (!c.IsKeyword("ON")) name = c.ParseName()?.BaseName;
        if (!c.Accept("ON")) return;
        c.Accept("ONLY");
        var table = c.ParseName();
        if (table is null) return;
        string? method = null;
        if (c.Accept("USING")) method = c.Next()?.Text.ToLowerInvariant();
        var columns = ReadColumnList(c);
        if (columns.Count == 0) return;
        List<string>? include = null;
        string? filter = null;
        while (!c.AtEnd)
        {
            if (c.Accept("INCLUDE")) include = ReadColumnList(c);
            else if (c.Accept("USING")) method ??= c.Next()?.Text.ToLowerInvariant();
            else if (c.Accept("WHERE"))
            {
                var filterTokens = new List<SqlToken>();
                while (!c.AtEnd && !c.IsKeyword("WITH") && !c.IsKeyword("TABLESPACE")) filterTokens.Add(c.Next()!.Value);
                filter = Render(filterTokens);
            }
            else if (c.IsPunct("(")) c.SkipGroup();
            else c.Position++;
        }
        builder.AddIndex(table, name ?? SynthesizedIndexName(table, columns), columns, unique, clustered,
            statement.StartLine, statement.EndLine, include, method, filter);
    }

    // ---------------------------------------------------------------- triggers

    private void CreateTrigger(TokenCursor c, SqlStatement statement)
    {
        c.AcceptSequence("IF", "NOT", "EXISTS");
        var name = c.ParseName();
        if (name is null) return;
        SqlObjectName? table = null;
        string? timing;
        List<string> events;
        if (c.Accept("ON"))
        {
            // T-SQL order: ON table [WITH ...] {FOR|AFTER|INSTEAD OF} events AS body
            if (!c.IsKeyword("ALL") && !c.IsKeyword("DATABASE")) table = c.ParseName();
            while (!c.AtEnd && !c.IsKeyword("FOR") && !c.IsKeyword("AFTER") && !c.IsKeyword("INSTEAD")) c.Position++;
            timing = ReadTiming(c);
            events = ReadEvents(c);
        }
        else
        {
            timing = ReadTiming(c);
            events = ReadEvents(c);
            if (c.Accept("ON")) table = c.ParseName();
        }

        string? level = null;
        var exclusions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        (SqlObjectName Name, int Line)? function = null;
        var bodyStart = -1;
        while (!c.AtEnd)
        {
            if (c.AcceptSequence("FOR", "EACH", "ROW") || c.AcceptSequence("FOR", "ROW")) level = "row";
            else if (c.AcceptSequence("FOR", "EACH", "STATEMENT") || c.AcceptSequence("FOR", "STATEMENT")) level = "statement";
            else if (c.Accept("REFERENCING"))
            {
                while (c.AcceptAny("OLD", "NEW"))
                {
                    c.AcceptAny("TABLE", "ROW");
                    c.Accept("AS");
                    if (c.ParseIdentifier() is { } transition) exclusions.Add(transition);
                }
            }
            else if (c.Accept("WHEN")) c.SkipGroup();
            else if (c.Accept("FROM")) c.ParseName();
            else if (c.AcceptSequence("NOT", "DEFERRABLE") || c.Accept("DEFERRABLE")) { }
            else if (c.Accept("INITIALLY")) c.Next();
            else if (c.IsKeyword("EXECUTE") && (c.IsKeyword("FUNCTION", 1) || c.IsKeyword("PROCEDURE", 1)))
            {
                var line = c.Current!.Value.Line;
                c.Position += 2;
                if (c.ParseName() is { } functionName) function = (functionName, line);
                c.SkipGroup();
            }
            else if (c.Accept("WITH")) { c.Next(); }
            else
            {
                bodyStart = c.Position;
                break;
            }
        }
        var key = builder.AddTrigger(name, table, events, timing, statement.StartLine, statement.EndLine, level);
        if (function is { } call)
            builder.AddRelation(key, EntityKey.SqlFunction(call.Name.KeyText), RelationKinds.Calls, call.Line, builder.Structural);
        else if (bodyStart >= 0)
        {
            var body = statement.Tokens.Skip(bodyStart).ToList();
            GenericBodyScanner.Scan(builder, key, body, exclusions);
        }
    }

    private static string? ReadTiming(TokenCursor c)
    {
        if (c.Accept("BEFORE")) return "before";
        if (c.Accept("AFTER")) return "after";
        if (c.AcceptSequence("INSTEAD", "OF")) return "instead of";
        if (c.Accept("FOR")) return "for";
        return null;
    }

    private static List<string> ReadEvents(TokenCursor c)
    {
        var events = new List<string>();
        while (!c.AtEnd)
        {
            if (c.Current is { Kind: SqlTokenKind.Word } t && (t.Is("INSERT") || t.Is("UPDATE") || t.Is("DELETE") || t.Is("TRUNCATE")))
            {
                var value = t.Text.ToLowerInvariant();
                if (!events.Contains(value)) events.Add(value);
                c.Position++;
                if (value == "update" && c.Accept("OF"))
                {
                    while (!c.AtEnd && (c.IsIdentifier() || c.IsPunct(",")) && !c.IsKeyword("OR") && !c.IsKeyword("ON")) c.Position++;
                }
                if (c.Accept("OR") || c.AcceptPunct(",")) continue;
            }
            break;
        }
        return events;
    }

    // ---------------------------------------------------------------- views and routines

    private void CreateView(TokenCursor c, SqlStatement statement, bool materialized)
    {
        c.AcceptSequence("IF", "NOT", "EXISTS");
        var name = c.ParseName();
        if (name is null) return;
        while (!c.AtEnd && !c.IsKeyword("AS")) c.Position++;
        c.Accept("AS");
        var key = builder.AddRoutine(EntityKinds.View, name, statement.StartLine, statement.EndLine, null,
            ("materialized", materialized ? "true" : null));
        GenericBodyScanner.Scan(builder, key, c.Rest(), null);
    }

    private void CreateRoutine(TokenCursor c, SqlStatement statement, string kind)
    {
        c.AcceptSequence("IF", "NOT", "EXISTS");
        var name = c.ParseName();
        if (name is null) return;

        string parameters;
        if (c.IsPunct("("))
        {
            parameters = string.Join(", ", TokenCursor.SplitTopLevel(c.ReadGroup()).Select(Render));
        }
        else
        {
            // T-SQL style: parameters without parentheses up to AS/WITH.
            var paramTokens = new List<SqlToken>();
            while (!c.AtEnd && !c.IsKeyword("AS") && !c.IsKeyword("WITH") && !c.IsKeyword("BEGIN") && !c.IsKeyword("RETURNS")) paramTokens.Add(c.Next()!.Value);
            parameters = string.Join(", ", TokenCursor.SplitTopLevel(paramTokens).Select(Render));
        }

        string? returns = null;
        if (c.Accept("RETURNS"))
        {
            if (c.IsKeyword("TABLE") && c.IsPunct("(", 1)) { c.Position++; c.SkipGroup(); returns = "TABLE"; }
            else
            {
                var returnTokens = new List<SqlToken>();
                while (!c.AtEnd && c.Current is { } t && !(t.Kind == SqlTokenKind.Word && RoutineClauseWords.Contains(t.Text))
                       && t.Kind is not (SqlTokenKind.DollarString or SqlTokenKind.String))
                {
                    if (t.IsPunct("(")) returnTokens.AddRange(c.ReadGroupWithParentheses());
                    else returnTokens.Add(c.Next()!.Value);
                }
                returns = returnTokens.Count > 0 ? Render(returnTokens) : null;
            }
        }

        var rest = c.Rest();
        string? language = null;
        for (var i = 0; i + 1 < rest.Count; i++)
        {
            if (rest[i].Is("LANGUAGE") && rest[i + 1].IsIdentifier) { language = rest[i + 1].Value.ToLowerInvariant(); break; }
        }

        var signature = name.Display + "(" + parameters + ")" + (returns is null ? "" : " RETURNS " + returns);
        var key = builder.AddRoutine(kind, name, statement.StartLine, statement.EndLine, signature,
            ("language", language), ("returns", returns));

        var dollar = rest.FirstOrDefault(t => t.Kind == SqlTokenKind.DollarString);
        if (dollar.Text is not null)
        {
            GenericBodyScanner.Scan(builder, key, SqlTokenizer.Tokenize(text, dollar.ContentStart, dollar.ContentEnd, dollar.Line), null);
            return;
        }
        var asIndex = rest.FindIndex(t => t.Is("AS") || t.Is("IS"));
        if (asIndex >= 0 && asIndex + 1 < rest.Count && rest[asIndex + 1].Kind == SqlTokenKind.String)
        {
            var body = rest[asIndex + 1];
            GenericBodyScanner.Scan(builder, key, SqlTokenizer.Tokenize(text, body.ContentStart, body.ContentEnd, body.Line), null);
            return;
        }
        GenericBodyScanner.Scan(builder, key, rest, null);
    }
}
