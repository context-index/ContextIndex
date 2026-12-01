// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Analyzers.Sql;

/// <summary>
/// Entry point for SQL embedded in other documents (e.g. Markdown fenced blocks). Facts use
/// <see cref="AnalysisContext.FactCertainty"/> and line numbers relative to the host document.
/// </summary>
public static class SqlFragment
{
    internal const string AnalyzerId = "sql";

    private static readonly HashSet<string> LanguageTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "sql", "tsql", "t-sql", "mssql", "sqlserver", "postgresql", "postgres", "pgsql", "plpgsql", "psql", "mysql", "mariadb",
        "sqlite", "plsql", "oracle",
    };

    /// <summary>True for fence/language tags that denote SQL (<c>sql</c>, <c>tsql</c>, <c>postgresql</c>, <c>mysql</c>, …).</summary>
    public static bool IsSqlLanguage(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return false;
        var trimmed = tag.Trim();
        var end = trimmed.IndexOfAny([' ', '\t', '{', ',', ';']);
        if (end >= 0) trimmed = trimmed[..end];
        return LanguageTags.Contains(trimmed);
    }

    /// <summary>
    /// Analyzes a SQL fragment. <paramref name="firstLine"/> is the 1-based host line of the fragment's first line; all
    /// fact line numbers are offset by <c>firstLine - 1</c>. Never throws; problems are reported as diagnostics.
    /// No title or chunks are produced.
    /// </summary>
    public static DocumentAnalysis Analyze(AnalysisContext context, string sql, int firstLine)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (string.IsNullOrWhiteSpace(sql)) return new DocumentAnalysis();
        return SqlScriptAnalyzer.Analyze(context, sql.Replace("\r\n", "\n", StringComparison.Ordinal), Math.Max(1, firstLine)).Analysis;
    }
}
