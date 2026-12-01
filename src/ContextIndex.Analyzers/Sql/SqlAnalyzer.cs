// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Sql;

/// <summary>
/// Analyzer for <c>.sql</c> files: tables, columns, keys, indexes, triggers, procedures, functions and views with their
/// foreign-key, on-table, reads/writes and calls relations. Uses Microsoft ScriptDom for T-SQL and a generic
/// recursive-descent parser for PostgreSQL, SQLite, MySQL and Oracle-style DDL.
/// </summary>
public sealed class SqlAnalyzer : IContentAnalyzer
{
    private static readonly HashSet<string> TitleKinds = new(StringComparer.Ordinal)
    {
        EntityKinds.Table, EntityKinds.View, EntityKinds.Procedure, EntityKinds.SqlFunction, EntityKinds.Trigger,
        EntityKinds.Sequence, EntityKinds.Index,
    };

    public string Id => SqlFragment.AnalyzerId;

    public string DisplayName => "SQL (T-SQL ScriptDom + generic DDL)";

    public string Version => "1.0.0";

    public int Priority => 100;

    public bool CanAnalyze(SourceFileDescriptor file) =>
        string.Equals(file.Extension, ".sql", StringComparison.OrdinalIgnoreCase)
        || (string.IsNullOrEmpty(file.Extension) && file.RelativePath.EndsWith(".sql", StringComparison.OrdinalIgnoreCase));

    public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fileName = Path.GetFileName(file.RelativePath);
        DocumentAnalysis analysis;
        try
        {
            var content = file.Content.Replace("\r\n", "\n", StringComparison.Ordinal);
            var result = SqlScriptAnalyzer.Analyze(context, content, 1);
            analysis = result.Analysis;
            analysis.Metadata["sql.parser"] = result.Parser;
            analysis.Title = analysis.Entities
                .Where(e => TitleKinds.Contains(e.Kind))
                .OrderBy(e => e.StartLine)
                .Select(e => e.QualifiedName ?? e.Name)
                .FirstOrDefault() ?? fileName;
            try
            {
                analysis.Chunks = BuildChunks(content, result.Spans, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                analysis.Chunks = null;
                analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, "SQL chunking failed: " + ex.Message, null, Id));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            analysis = new DocumentAnalysis { Title = fileName };
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error, "SQL analysis failed: " + ex.Message, null, Id));
        }
        return Task.FromResult(analysis);
    }

    /// <summary>
    /// One segment per top-level statement. A segment also covers the comments between the previous statement and this
    /// one (leading blank, <c>GO</c> and delimiter lines are skipped), so statement documentation stays with its statement.
    /// </summary>
    internal static List<ExtractedChunk> BuildChunks(string content, IReadOnlyList<SqlStatementSpan> spans, int targetCharacters, int maxCharacters)
    {
        var lines = TextUtilities.SplitLines(content);
        if (spans.Count == 0) return ChunkBuilder.ByParagraphs(lines, null, targetCharacters, maxCharacters);
        var segments = new List<ChunkSegment>();
        var previousEnd = 0;
        foreach (var span in spans.OrderBy(s => s.StartLine))
        {
            var start = previousEnd + 1;
            while (start < span.StartLine && IsSeparatorLine(lines[start - 1])) start++;
            start = Math.Min(start, span.StartLine);
            var end = Math.Min(Math.Max(span.EndLine, start), lines.Length);
            if (end <= previousEnd) continue;
            start = Math.Max(start, previousEnd + 1);
            segments.Add(new ChunkSegment(start, end, span.Heading, Atomic: false, StartsNewChunk: span.StartsNewChunk || start > previousEnd + 1));
            previousEnd = end;
        }
        var tailStart = previousEnd + 1;
        while (tailStart <= lines.Length && IsSeparatorLine(lines[tailStart - 1])) tailStart++;
        if (tailStart <= lines.Length) segments.Add(new ChunkSegment(tailStart, lines.Length, null));
        return ChunkBuilder.Build(lines, segments, targetCharacters, maxCharacters);
    }

    private static bool IsSeparatorLine(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed is ";" or "/" or "//" or "$$") return true;
        if (trimmed.StartsWith("DELIMITER ", StringComparison.OrdinalIgnoreCase)) return true;
        return trimmed.StartsWith("GO", StringComparison.OrdinalIgnoreCase) && trimmed[2..].Trim().All(char.IsDigit);
    }
}
