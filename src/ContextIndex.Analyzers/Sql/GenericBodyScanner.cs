// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Sql;

/// <summary>
/// Heuristic keyword scan of routine/view/trigger bodies for the generic parser: FROM/JOIN → reads,
/// INSERT INTO/UPDATE/DELETE FROM/MERGE INTO/TRUNCATE → writes, EXEC/EXECUTE/CALL → calls. CTE names, aliases,
/// temp tables, table variables, transition tables and function calls are excluded. All facts are
/// <see cref="Certainty.Inferred"/>.
/// </summary>
internal static class GenericBodyScanner
{
    /// <summary>Words before <c>(</c> that do not make the parenthesis a function call.</summary>
    private static readonly HashSet<string> NonFunctionWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "IN", "EXISTS", "FROM", "JOIN", "AS", "ON", "WHERE", "AND", "OR", "NOT", "ANY", "ALL", "SOME", "VALUES", "INTO", "USING",
        "LATERAL", "SELECT", "UNION", "EXCEPT", "INTERSECT", "RETURN", "RETURNS", "THEN", "ELSE", "WHEN", "CASE", "BY", "TABLE",
        "WITH", "IF", "WHILE", "SET", "ARRAY", "QUERY", "IS", "LIKE", "BETWEEN", "APPLY", "BEGIN", "DO", "LOOP", "ELSIF", "ELSEIF",
    };

    /// <summary>Words that cannot be a table alias (they start the next clause).</summary>
    private static readonly HashSet<string> ClauseWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "WHERE", "JOIN", "INNER", "LEFT", "RIGHT", "FULL", "CROSS", "OUTER", "ON", "USING", "GROUP", "ORDER", "HAVING", "LIMIT",
        "OFFSET", "UNION", "EXCEPT", "INTERSECT", "WINDOW", "FOR", "SET", "VALUES", "RETURNING", "WITH", "AS", "NATURAL", "APPLY",
        "OPTION", "INTO", "WHEN", "THEN", "ELSE", "END", "LOOP", "SELECT", "FETCH", "PIVOT", "UNPIVOT", "TABLESAMPLE", "LATERAL",
        "STRAIGHT_JOIN", "USE", "IGNORE", "FORCE", "PARTITION", "BEGIN", "DECLARE", "IF", "RETURN", "AND", "OR", "NOT", "CONNECT",
        "START", "QUALIFY", "INSERT", "UPDATE", "DELETE", "MERGE", "EXEC", "EXECUTE", "CALL", "PRINT", "RAISERROR", "THROW",
        "COMMIT", "ROLLBACK", "CLOSE", "OPEN", "DEALLOCATE", "WHILE", "GO", "PERFORM", "RAISE", "ELSIF", "OUTPUT", "LOCK",
    };

    /// <summary>Single-part names that are never real tables in a body.</summary>
    private static readonly HashSet<string> PseudoTables = new(StringComparer.OrdinalIgnoreCase)
    {
        "inserted", "deleted", "dual", "stdin", "stdout", "new", "old", "excluded", "unnest", "values", "select",
    };

    /// <summary>Words before INSERT/UPDATE/DELETE that mean an event list or clause, not a statement.</summary>
    private static readonly HashSet<string> EventContextWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "ON", "FOR", "DO", "KEY", "BEFORE", "AFTER", "OF", "OR", "INSTEAD", "GRANT", "REVOKE", "SHARE", "NO",
    };

    private static readonly HashSet<string> InsertModifiers = new(StringComparer.OrdinalIgnoreCase)
    { "INTO", "OR", "IGNORE", "LOW_PRIORITY", "DELAYED", "HIGH_PRIORITY", "OVERWRITE", "ALL", "FIRST", "REPLACE", "ABORT", "FAIL", "ROLLBACK" };

    public static void Scan(SqlFactBuilder builder, string fromKey, IReadOnlyList<SqlToken> tokens, ISet<string>? exclusions)
    {
        var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (exclusions is not null) excluded.UnionWith(exclusions);
        CollectCteNames(tokens, excluded);
        CollectBodyTempTables(tokens, excluded);
        var aliases = new Dictionary<string, SqlObjectName>(StringComparer.OrdinalIgnoreCase);
        new Pass(builder, fromKey, tokens, excluded, aliases, collectOnly: true).Run();
        new Pass(builder, fromKey, tokens, excluded, aliases, collectOnly: false).Run();
    }

    private static void CollectCteNames(IReadOnlyList<SqlToken> tokens, HashSet<string> excluded)
    {
        for (var i = 0; i < tokens.Count; i++)
        {
            if (!tokens[i].Is("WITH")) continue;
            var c = new TokenCursor(tokens) { Position = i + 1 };
            c.Accept("RECURSIVE");
            while (c.Current is { IsIdentifier: true } nameToken)
            {
                var start = c.Position;
                c.Position++;
                if (c.IsPunct("(")) c.SkipGroup();
                if (!c.Accept("AS")) { c.Position = start; break; }
                c.AcceptSequence("NOT", "MATERIALIZED");
                c.Accept("MATERIALIZED");
                if (!c.IsPunct("(")) break;
                c.SkipGroup();
                excluded.Add(nameToken.Value);
                if (!c.AcceptPunct(",")) break;
            }
        }
    }

    private static void CollectBodyTempTables(IReadOnlyList<SqlToken> tokens, HashSet<string> excluded)
    {
        for (var i = 0; i + 2 < tokens.Count; i++)
        {
            if (!tokens[i].Is("CREATE")) continue;
            var c = new TokenCursor(tokens) { Position = i + 1 };
            c.AcceptAny("GLOBAL", "LOCAL");
            if (!c.AcceptAny("TEMP", "TEMPORARY")) continue;
            if (!c.Accept("TABLE")) continue;
            c.AcceptSequence("IF", "NOT", "EXISTS");
            if (c.ParseName() is { } name) excluded.Add(name.BaseName);
        }
    }

    private sealed class Pass(SqlFactBuilder builder, string fromKey, IReadOnlyList<SqlToken> tokens, HashSet<string> excluded,
        Dictionary<string, SqlObjectName> aliases, bool collectOnly)
    {
        private string? verb;

        /// <summary>Aliases of the current UPDATE/DELETE target; their FROM entry is the target, not a read.</summary>
        private readonly HashSet<string> targetAliases = new(StringComparer.OrdinalIgnoreCase);

        public void Run()
        {
            var parenIsCall = new Stack<bool>();
            for (var i = 0; i < tokens.Count; i++)
            {
                var t = tokens[i];
                if (t.IsPunct("(")) { parenIsCall.Push(i > 0 && IsFunctionName(tokens[i - 1])); continue; }
                if (t.IsPunct(")")) { if (parenIsCall.Count > 0) parenIsCall.Pop(); continue; }
                if (t.IsPunct(";")) { verb = null; targetAliases.Clear(); continue; }
                if (t.Kind != SqlTokenKind.Word) continue;
                var insideCall = parenIsCall.Count > 0 && parenIsCall.Peek();
                if (parenIsCall.Count == 0 && (t.Is("SELECT") || t.Is("INSERT") || t.Is("UPDATE") || t.Is("DELETE") || t.Is("MERGE"))
                    && IsStatementVerb(i > 0 ? tokens[i - 1] : null))
                {
                    targetAliases.Clear();
                }
                var previous = i > 0 ? tokens[i - 1] : (SqlToken?)null;
                switch (t.Text.ToUpperInvariant())
                {
                    case "SELECT":
                        verb ??= "SELECT";
                        break;
                    case "FROM":
                        if (insideCall || previous is { } p && (p.Is("DISTINCT") || p.Is("DELETE") || IsDeleteModifier(tokens, i - 1))) break;
                        ReadTableList(i + 1, RelationKinds.Reads, null);
                        break;
                    case "JOIN":
                        ReadTableList(i + 1, RelationKinds.Reads, null, single: true);
                        break;
                    case "INTO":
                        if (LookBack(i, 3, "INSERT") || LookBack(i, 1, "REPLACE") || LookBack(i, 1, "UPSERT"))
                            ReadTableList(i + 1, RelationKinds.Writes, "insert", single: true);
                        else if (LookBack(i, 1, "MERGE"))
                            ReadTableList(i + 1, RelationKinds.Writes, "merge", single: true);
                        break;
                    case "INSERT":
                        if (IsStatementVerb(previous))
                        {
                            verb = "INSERT";
                            if (i + 1 < tokens.Count && tokens[i + 1].IsIdentifier && !(tokens[i + 1].Kind == SqlTokenKind.Word && InsertModifiers.Contains(tokens[i + 1].Text)))
                                ReadTableList(i + 1, RelationKinds.Writes, "insert", single: true);
                        }
                        break;
                    case "UPDATE":
                        if (IsStatementVerb(previous))
                        {
                            verb = "UPDATE";
                            ReadUpdateTarget(i + 1);
                        }
                        break;
                    case "DELETE":
                        if (IsStatementVerb(previous))
                        {
                            verb = "DELETE";
                            var j = i + 1;
                            while (j < tokens.Count && (tokens[j].Is("LOW_PRIORITY") || tokens[j].Is("QUICK") || tokens[j].Is("IGNORE"))) j++;
                            if (j < tokens.Count && tokens[j].Is("FROM")) j++;
                            ReadTableList(j, RelationKinds.Writes, "delete", single: true, resolveAlias: true);
                        }
                        break;
                    case "MERGE":
                        if (IsStatementVerb(previous))
                        {
                            verb = "MERGE";
                            var j = i + 1;
                            if (j < tokens.Count && tokens[j].Is("INTO")) break; // handled by INTO
                            ReadTableList(j, RelationKinds.Writes, "merge", single: true);
                        }
                        break;
                    case "USING":
                        if (verb is "MERGE" or "DELETE") ReadTableList(i + 1, RelationKinds.Reads, null, single: true);
                        break;
                    case "TRUNCATE":
                        {
                            var j = i + 1;
                            if (j < tokens.Count && tokens[j].Is("TABLE")) j++;
                            ReadTableList(j, RelationKinds.Writes, "truncate");
                        }
                        break;
                    case "EXEC":
                    case "EXECUTE":
                    case "CALL":
                        ReadCall(i, t.Is("CALL"));
                        break;
                }
            }
        }

        private static bool IsFunctionName(SqlToken token) =>
            token.Kind == SqlTokenKind.QuotedIdentifier || (token.Kind == SqlTokenKind.Word && !NonFunctionWords.Contains(token.Text));

        private static bool IsStatementVerb(SqlToken? previous) =>
            previous is not { } p || !(p.IsPunct(",") || (p.Kind == SqlTokenKind.Word && EventContextWords.Contains(p.Text)));

        private static bool IsDeleteModifier(IReadOnlyList<SqlToken> tokens, int index) =>
            index > 0 && index < tokens.Count && (tokens[index].Is("LOW_PRIORITY") || tokens[index].Is("QUICK") || tokens[index].Is("IGNORE"))
            && tokens[index - 1].Is("DELETE");

        private bool LookBack(int index, int distance, string keyword)
        {
            for (var k = index - 1; k >= 0 && k >= index - distance; k--)
            {
                if (tokens[k].Is(keyword)) return true;
                if (tokens[k].Kind != SqlTokenKind.Word) return false;
            }
            return false;
        }

        private (SqlObjectName? Name, int Next, int Line) ReadName(int index)
        {
            if (index >= tokens.Count) return (null, index, 0);
            var c = new TokenCursor(tokens) { Position = index };
            var line = tokens[index].Line;
            var name = c.ParseName();
            return (name, c.Position, line);
        }

        private void ReadTableList(int index, string relationKind, string? operation, bool single = false, bool resolveAlias = false)
        {
            var j = index;
            while (j < tokens.Count)
            {
                while (j < tokens.Count && (tokens[j].Is("ONLY") || tokens[j].Is("LATERAL"))) j++;
                if (j >= tokens.Count || tokens[j].IsPunct("(")) return;
                if (tokens[j].Kind == SqlTokenKind.Word && ClauseWords.Contains(tokens[j].Text)) return;
                var (name, next, line) = ReadName(j);
                if (name is null) return;
                // In FROM/JOIN a following "(" means a table-valued function call; after INSERT INTO it is the column list.
                if (relationKind == RelationKinds.Reads && next < tokens.Count && tokens[next].IsPunct("(")) return;
                j = next;
                if (j < tokens.Count && tokens[j].IsOperator("*")) j++;
                if (j < tokens.Count && tokens[j].Is("AS")) j++;
                string? alias = null;
                if (j < tokens.Count && tokens[j].IsIdentifier && !(tokens[j].Kind == SqlTokenKind.Word && ClauseWords.Contains(tokens[j].Text)))
                {
                    alias = tokens[j].Value;
                    j++;
                }
                if (collectOnly)
                {
                    if (alias is not null && relationKind == RelationKinds.Reads) aliases.TryAdd(alias, name);
                }
                else if (relationKind == RelationKinds.Reads && alias is not null && targetAliases.Remove(alias))
                {
                    // FROM entry that defines the UPDATE/DELETE target alias: already recorded as a write.
                }
                else
                {
                    if (resolveAlias && name.Parts.Count == 1 && aliases.TryGetValue(name.BaseName, out var aliased))
                    {
                        targetAliases.Add(name.BaseName);
                        name = aliased;
                    }
                    Emit(name, relationKind, RelationKindTarget.Table, line, operation);
                }
                if (single || j >= tokens.Count || !tokens[j].IsPunct(",")) return;
                j++;
            }
        }

        private void ReadUpdateTarget(int index)
        {
            var j = index;
            while (j < tokens.Count && (tokens[j].Is("ONLY") || tokens[j].Is("LOW_PRIORITY") || tokens[j].Is("IGNORE") || tokens[j].Is("TOP")))
            {
                j++;
                if (j < tokens.Count && tokens[j].IsPunct("(")) { var c = new TokenCursor(tokens) { Position = j }; c.SkipGroup(); j = c.Position; }
            }
            var (name, next, _) = ReadName(j);
            if (name is null) return;
            // A real UPDATE statement has SET within the next few tokens (alias, hints, JOIN for MySQL multi-table).
            var hasSet = false;
            for (var k = next; k < Math.Min(tokens.Count, next + 6); k++)
            {
                if (tokens[k].Is("SET") || tokens[k].Is("JOIN") || tokens[k].IsPunct(",")) { hasSet = true; break; }
                if (tokens[k].IsPunct(";")) break;
            }
            if (hasSet) ReadTableList(j, RelationKinds.Writes, "update", single: true, resolveAlias: true);
        }

        private void ReadCall(int index, bool isCall)
        {
            var j = index + 1;
            if (j >= tokens.Count) return;
            var nextToken = tokens[j];
            if (nextToken.Is("FUNCTION") || nextToken.Is("PROCEDURE") || nextToken.Is("IMMEDIATE") || nextToken.Is("AS") || nextToken.Is("SQL")) return;
            if (nextToken.Kind == SqlTokenKind.Variable && j + 1 < tokens.Count && tokens[j + 1].IsOperator("=")) j += 2;
            var (name, next, line) = ReadName(j);
            if (name is null) return;
            if (!isCall && next < tokens.Count && tokens[next].IsPunct("(")) return; // EXECUTE format(...) is dynamic SQL
            if (!collectOnly && !SqlSystemObjects.IsSystemProcedure(name)) Emit(name, RelationKinds.Calls, RelationKindTarget.Procedure, line, null);
        }

        private void Emit(SqlObjectName name, string relationKind, RelationKindTarget target, int line, string? operation)
        {
            if (name.Parts.Count == 1 && (excluded.Contains(name.BaseName) || PseudoTables.Contains(name.BaseName))) return;
            var targetKind = target == RelationKindTarget.Procedure ? EntityKinds.Procedure : EntityKinds.Table;
            builder.AddReference(fromKey, relationKind, targetKind, name, line, Certainty.Inferred, operation);
        }
    }

    private enum RelationKindTarget { Table, Procedure }
}
