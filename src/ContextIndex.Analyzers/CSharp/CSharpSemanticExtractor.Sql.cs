// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContextIndex.Analyzers.CSharp;

/// <summary>Lightweight scan of raw SQL string literals for table reads/writes (always <see cref="Certainty.Inferred"/>).</summary>
internal sealed partial class CSharpSemanticExtractor
{
    private static readonly HashSet<string> SqlMethodNames = new(StringComparer.Ordinal)
    {
        "FromSqlRaw", "FromSql", "FromSqlInterpolated",
        "ExecuteSqlRaw", "ExecuteSqlRawAsync", "ExecuteSql", "ExecuteSqlAsync", "ExecuteSqlInterpolated", "ExecuteSqlInterpolatedAsync",
        "SqlQueryRaw", "SqlQuery",
        "Query", "QueryAsync", "QueryMultiple", "QueryMultipleAsync", "Execute", "ExecuteAsync", "ExecuteReader", "ExecuteReaderAsync",
    };

    private static readonly string[] SqlMethodPrefixes = ["QueryFirst", "QuerySingle", "ExecuteScalar"];

    private static readonly HashSet<string> SqlCommandTypes = new(StringComparer.Ordinal)
    {
        "SqlCommand", "NpgsqlCommand", "SqliteCommand", "MySqlCommand", "OracleCommand", "OleDbCommand", "OdbcCommand", "DbCommand",
    };

    private static readonly HashSet<string> SqlKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "select", "set", "where", "values", "into", "top", "only", "lateral", "as", "on", "inner", "outer", "left", "right", "full",
        "cross", "natural", "join", "from", "table", "distinct", "with", "using", "when", "then", "dual", "unnest", "statistics", "openjson",
    };

    private const string SqlNamePart = @"(?:\[[^\]]+\]|""[^""]+""|`[^`]+`|[A-Za-z_][\w$#]*)";

    [GeneratedRegex(@"\b(?:(?<w>INSERT\s+INTO|INSERT|UPDATE|DELETE\s+FROM|DELETE|MERGE\s+INTO|MERGE)|(?<r>FROM|JOIN)|(?<x>EXEC(?:UTE)?|CALL))\s+(?<name>"
        + SqlNamePart + @"(?:\s*\.\s*" + SqlNamePart + "){0,3})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SqlTableRegex();

    [GeneratedRegex(@"\b(?:SELECT|INSERT|UPDATE|DELETE|MERGE|EXEC|EXECUTE|CALL)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SqlStatementRegex();

    [GeneratedRegex(@"(?:\bWITH(?:\s+RECURSIVE)?|,)\s*(?<cte>[A-Za-z_]\w*)\s*(?:\([^)]*\))?\s+AS\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CteRegex();

    private static bool IsSqlMethod(string name) =>
        SqlMethodNames.Contains(name) || SqlMethodPrefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal));

    private void VisitSqlInvocation(InvocationExpressionSyntax invocation, string name, string owner) =>
        ScanSqlArguments(invocation.ArgumentList.Arguments, owner, name);

    private void ScanSqlArguments(SeparatedSyntaxList<ArgumentSyntax> arguments, string owner, string via)
    {
        var ordered = arguments
            .OrderBy(a => a.NameColon?.Name.Identifier.ValueText is "sql" or "commandText" or "cmdText" ? 0 : 1)
            .ToList();
        foreach (var argument in ordered)
        {
            var text = SqlText(argument.Expression);
            if (text is null || !SqlStatementRegex().IsMatch(text)) continue;
            ScanSql(text, owner, StartLine(argument), via);
            return;
        }
    }

    /// <summary>Literal SQL text of an expression: string literals, literal parts of interpolated strings, concatenations, constants.</summary>
    private string? SqlText(ExpressionSyntax expression, int depth = 0)
    {
        if (depth > 32) return null;
        switch (expression)
        {
            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                return literal.Token.ValueText;
            case InterpolatedStringExpressionSyntax interpolated:
                return string.Concat(interpolated.Contents.Select(c => c is InterpolatedStringTextSyntax t ? t.TextToken.ValueText : " @p "));
            case ParenthesizedExpressionSyntax parenthesized:
                return SqlText(parenthesized.Expression, depth + 1);
            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
            {
                var left = SqlText(binary.Left, depth + 1);
                var right = SqlText(binary.Right, depth + 1);
                return left is null && right is null ? null : (left ?? " @p ") + (right ?? " @p ");
            }
            default:
                return ConstantString(expression);
        }
    }

    private void ScanSql(string sql, string owner, int line, string via)
    {
        var ctes = new HashSet<string>(CteRegex().Matches(sql).Select(m => m.Groups["cte"].Value), StringComparer.OrdinalIgnoreCase);
        foreach (Match match in SqlTableRegex().Matches(sql))
        {
            var rawName = match.Groups["name"].Value;
            var parts = EntityKey.SplitSqlName(rawName);
            if (parts.Count == 0 || parts.Any(p => SqlKeywords.Contains(p))) continue;
            if (parts.Count == 1 && ctes.Contains(parts[0])) continue;
            string kind, key;
            if (match.Groups["x"].Success)
            {
                kind = RelationKinds.Calls;
                key = EntityKey.Procedure(rawName);
            }
            else if (match.Groups["w"].Success)
            {
                kind = RelationKinds.Writes;
                key = EntityKey.Table(rawName);
            }
            else
            {
                var next = match.Index + match.Length;
                while (next < sql.Length && char.IsWhiteSpace(sql[next])) next++;
                if (next < sql.Length && sql[next] == '(') continue; // table-valued function
                kind = RelationKinds.Reads;
                key = EntityKey.Table(rawName);
            }
            AddRelation(owner, key, kind, guess, line, Props(("source", "raw-sql"), ("via", via)));
        }
    }
}
