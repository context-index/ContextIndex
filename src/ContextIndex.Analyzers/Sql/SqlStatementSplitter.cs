// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Analyzers.Sql;

/// <summary>One statement of a script as a token range (separators and terminators excluded).</summary>
internal sealed class SqlStatement(IReadOnlyList<SqlToken> tokens)
{
    public IReadOnlyList<SqlToken> Tokens { get; } = tokens;

    public int StartLine => Tokens[0].Line;

    public int EndLine => Tokens[^1].EndLine;
}

/// <summary>
/// Splits a token stream into statements on <c>;</c> at nesting depth 0 (parentheses and <c>BEGIN</c>/<c>CASE</c> … <c>END</c>
/// blocks), on <c>GO</c> lines and MySQL delimiters. Without semicolons, a line-initial <c>CREATE</c>/<c>ALTER</c> also
/// starts a new statement unless the current statement is a routine whose body runs to the end of the batch.
/// </summary>
internal static class SqlStatementSplitter
{
    private static readonly HashSet<string> TransactionWords = new(StringComparer.OrdinalIgnoreCase)
    { "TRANSACTION", "TRAN", "WORK", "DEFERRED", "IMMEDIATE", "EXCLUSIVE", "DISTRIBUTED", "ISOLATION", "READ" };

    private static readonly HashSet<string> NonPoppingEndWords = new(StringComparer.OrdinalIgnoreCase)
    { "IF", "LOOP", "WHILE", "REPEAT", "FOR" };

    private static readonly HashSet<string> RoutineWords = new(StringComparer.OrdinalIgnoreCase)
    { "PROCEDURE", "PROC", "FUNCTION", "TRIGGER" };

    public static List<SqlStatement> Split(IReadOnlyList<SqlToken> tokens)
    {
        var statements = new List<SqlStatement>();
        var current = new List<SqlToken>();
        var parenDepth = 0;
        var blockDepth = 0;
        var skipNextCase = false;

        void Flush()
        {
            if (current.Count > 0) statements.Add(new SqlStatement(current.ToArray()));
            current.Clear();
            parenDepth = 0;
            blockDepth = 0;
            skipNextCase = false;
        }

        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Kind == SqlTokenKind.Separator) { Flush(); continue; }
            if (token.IsPunct(";"))
            {
                if (parenDepth == 0 && blockDepth == 0) { Flush(); continue; }
                current.Add(token);
                continue;
            }

            if (parenDepth == 0 && blockDepth == 0 && current.Count > 0 && (token.Is("CREATE") || token.Is("ALTER"))
                && current[^1].EndLine < token.Line && !IsRoutine(current))
            {
                Flush();
            }

            if (token.IsPunct("(")) parenDepth++;
            else if (token.IsPunct(")")) parenDepth = Math.Max(0, parenDepth - 1);
            else if (token.Is("BEGIN"))
            {
                SqlToken? next = i + 1 < tokens.Count ? tokens[i + 1] : null;
                var isTransaction = next is not { } n || n.IsPunct(";") || n.Kind == SqlTokenKind.Separator
                    || (n.Kind == SqlTokenKind.Word && TransactionWords.Contains(n.Text));
                if (!isTransaction) blockDepth++;
            }
            else if (token.Is("CASE"))
            {
                if (skipNextCase) skipNextCase = false;
                else blockDepth++;
            }
            else if (token.Is("END"))
            {
                SqlToken? next = i + 1 < tokens.Count ? tokens[i + 1] : null;
                if (next is { Kind: SqlTokenKind.Word } n && NonPoppingEndWords.Contains(n.Text) && n.Line == token.Line)
                {
                    // END IF / END LOOP / END WHILE close constructs that were never counted.
                }
                else
                {
                    blockDepth = Math.Max(0, blockDepth - 1);
                    if (next is { } after && after.Is("CASE")) skipNextCase = true;
                }
            }
            current.Add(token);
        }
        Flush();
        return statements;
    }

    /// <summary>True when the statement starts with <c>CREATE [OR …] … PROCEDURE|FUNCTION|TRIGGER</c>.</summary>
    public static bool IsRoutine(IReadOnlyList<SqlToken> tokens)
    {
        if (tokens.Count == 0 || !(tokens[0].Is("CREATE") || tokens[0].Is("ALTER"))) return false;
        for (var i = 1; i < Math.Min(tokens.Count, 14); i++)
        {
            var t = tokens[i];
            if (t.Kind != SqlTokenKind.Word) continue;
            if (RoutineWords.Contains(t.Text)) return true;
            if (t.Is("TABLE") || t.Is("VIEW") || t.Is("INDEX")) return false;
        }
        return false;
    }
}
