// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace ContextIndex.Analyzers.Sql;

/// <summary>Result of analyzing one SQL text: facts plus top-level statement spans (local line numbers).</summary>
internal sealed class SqlScriptResult(DocumentAnalysis analysis, IReadOnlyList<SqlStatementSpan> spans, string parser)
{
    public DocumentAnalysis Analysis { get; } = analysis;

    public IReadOnlyList<SqlStatementSpan> Spans { get; } = spans;

    /// <summary><c>scriptdom</c>, <c>generic</c>, <c>scriptdom+generic</c> or <c>none</c> (analysis failed).</summary>
    public string Parser { get; } = parser;
}

/// <summary>
/// Shared SQL analysis pipeline: ScriptDom first; when it reports parse errors the generic parser also runs, statements
/// that are valid T-SQL on their own are re-parsed with ScriptDom, and all results are merged (duplicates keep the most
/// certain fact). Never throws.
/// </summary>
internal static class SqlScriptAnalyzer
{
    public static SqlScriptResult Analyze(AnalysisContext context, string sql, int firstLine)
    {
        try
        {
            return SqlStackGuard.RunWithLargeStack(() => AnalyzeCore(context, sql, firstLine));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var analysis = new DocumentAnalysis();
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error, "SQL analysis failed: " + ex.Message, firstLine, SqlFragment.AnalyzerId));
            return new SqlScriptResult(analysis, [], "none");
        }
    }

    private static SqlScriptResult AnalyzeCore(AnalysisContext context, string sql, int firstLine)
    {
        var analysis = new DocumentAnalysis();
        var spans = new List<SqlStatementSpan>();
        var offset = Math.Max(0, firstLine - 1);
        var parser = "none";
        try
        {
            var tokens = SqlTokenizer.Tokenize(sql);
            var skipScriptDom = SqlStackGuard.IsTooDeepForScriptDom(tokens, out var depthReason);

            TSqlScript? script = null;
            IList<ParseError> errors = [];
            Exception? scriptDomFailure = null;
            if (!skipScriptDom)
            {
                try
                {
                    (script, errors) = ScriptDomSqlExtractor.Parse(sql);
                    if (script is not null && errors.Count == 0)
                    {
                        var builder = new SqlFactBuilder(context.FactCertainty, offset);
                        ScriptDomSqlExtractor.Extract(script, sql, builder, spans);
                        builder.AppendTo(analysis);
                        analysis.Deduplicate();
                        return new SqlScriptResult(analysis, spans, "scriptdom");
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    scriptDomFailure = ex;
                    analysis = new DocumentAnalysis();
                    spans.Clear();
                }
            }

            analysis.Diagnostics.Add(FallbackDiagnostic(skipScriptDom, depthReason, scriptDomFailure, errors, offset, firstLine));

            // Generic facts first: on equal certainty the generic (dialect-aware) reading wins the de-duplication.
            var generic = new SqlFactBuilder(context.FactCertainty, offset);
            var statements = GenericSqlParser.Analyze(sql, tokens, generic, analysis.Diagnostics);
            generic.AppendTo(analysis);
            parser = "generic";
            foreach (var statement in statements)
            {
                var heading = SqlStatementDescriber.Describe(statement.Tokens);
                spans.Add(new SqlStatementSpan(statement.StartLine, statement.EndLine, heading, StartsNewChunk(heading)));
            }

            // ScriptDom rejects the whole script on any error. Statements that are valid T-SQL on their own are re-parsed
            // individually so they keep structural facts (e.g. structural body references) next to the generic results.
            if (!skipScriptDom && scriptDomFailure is null)
            {
                var recovered = 0;
                foreach (var statement in statements)
                {
                    if (RecoverWithScriptDom(context, sql, statement, offset, analysis)) recovered++;
                }
                if (recovered > 0) parser = "scriptdom+generic";
            }
            analysis.Deduplicate();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error,
                "SQL analysis failed: " + ex.Message, firstLine, SqlFragment.AnalyzerId));
        }
        return new SqlScriptResult(analysis, spans, parser);
    }

    internal static bool StartsNewChunk(string? heading) =>
        heading is not null && heading.StartsWith("CREATE ", StringComparison.Ordinal)
        && !heading.StartsWith("CREATE INDEX", StringComparison.Ordinal);

    private static AnalysisDiagnostic FallbackDiagnostic(bool skipped, string depthReason, Exception? failure, IList<ParseError> errors,
        int offset, int firstLine)
    {
        if (skipped)
        {
            return new AnalysisDiagnostic(DiagnosticSeverity.Info,
                $"Skipped the T-SQL parser ({depthReason}); used the generic SQL parser.", firstLine, SqlFragment.AnalyzerId);
        }
        if (failure is not null)
        {
            return new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                "T-SQL parser failed (" + Shorten(failure.Message) + "); used the generic SQL parser.", firstLine, SqlFragment.AnalyzerId);
        }
        if (errors.Count == 0)
        {
            return new AnalysisDiagnostic(DiagnosticSeverity.Info,
                "T-SQL parser returned no script; used the generic SQL parser.", firstLine, SqlFragment.AnalyzerId);
        }
        var first = errors[0];
        return new AnalysisDiagnostic(DiagnosticSeverity.Info,
            $"T-SQL parser reported {errors.Count} error(s), first at line {first.Line + offset}: {Shorten(first.Message)} Used the generic SQL parser as fallback.",
            first.Line + offset, SqlFragment.AnalyzerId);
    }

    /// <summary>ScriptDom messages can quote large parts of the script; keep diagnostics to one short line.</summary>
    private static string Shorten(string message)
    {
        var line = message.ReplaceLineEndings(" ").Trim();
        if (line.Length > 160) line = line[..157] + "...";
        return line.EndsWith('.') ? line : line + ".";
    }

    private static bool RecoverWithScriptDom(AnalysisContext context, string sql, SqlStatement statement, int offset, DocumentAnalysis analysis)
    {
        if (statement.Tokens.Count < 3 || !(statement.Tokens[0].Is("CREATE") || statement.Tokens[0].Is("ALTER"))) return false;
        try
        {
            var start = statement.Tokens[0].Start;
            var end = statement.Tokens[^1].End;
            var text = sql[start..end];
            var (script, errors) = ScriptDomSqlExtractor.Parse(text);
            if (script is null || errors.Count > 0 || script.Batches.Sum(b => b.Statements.Count) == 0) return false;
            var builder = new SqlFactBuilder(context.FactCertainty, offset + statement.StartLine - 1);
            ScriptDomSqlExtractor.Extract(script, text, builder, null);
            builder.AppendTo(analysis);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }
}
