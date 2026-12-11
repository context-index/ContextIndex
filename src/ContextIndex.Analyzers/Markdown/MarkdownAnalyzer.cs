// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Common;
using ContextIndex.Analyzers.Text;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace ContextIndex.Analyzers.Markdown;

/// <summary>
/// Built-in Markdown analyzer (Markdig). Extracts the title, numbered heading hierarchy, YAML front matter facts,
/// relative links, structured documentation tables (column definitions and relationships), delegates fenced code
/// blocks and raw HTML blocks to fragment analyzers and produces heading-aware chunks.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Sections are structural facts about the document itself and are <see cref="Certainty.Verified"/>; facts parsed
/// from the content use <see cref="AnalysisContext.FactCertainty"/>; table names guessed from a bare, unqualified heading
/// are at most <see cref="Certainty.Inferred"/>.</item>
/// <item>Links starting with <c>/</c> are resolved against the source folder root; links that climb above the root are
/// ignored with an info diagnostic.</item>
/// <item>The analyzer never throws for bad content: parser failures produce an error diagnostic and paragraph chunks.</item>
/// </list>
/// </remarks>
public sealed class MarkdownAnalyzer : IContentAnalyzer
{
    internal const string AnalyzerId = "markdown";

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePreciseSourceLocation()
        .UseYamlFrontMatter()
        .UsePipeTables()
        .UseGridTables()
        .Build();

    public string Id => AnalyzerId;
    public string DisplayName => "Markdown";
    public string Version => "1.0.0";
    public int Priority => 100;

    public bool CanAnalyze(SourceFileDescriptor file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return DocumentLines.Extension(file.Extension, file.RelativePath) is "md" or "markdown";
    }

    public async Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(file);
        cancellationToken.ThrowIfCancellationRequested();

        var analysis = new DocumentAnalysis();
        var text = DocumentLines.WithoutBom(file.Content);
        var lines = TextUtilities.SplitLines(text);
        if (string.IsNullOrWhiteSpace(text))
        {
            (analysis.Title, analysis.Numbering) = DocumentLines.FileTitle(file.RelativePath);
            analysis.Chunks = [];
            return analysis;
        }

        MarkdownDocument document;
        try
        {
            document = global::Markdig.Markdown.Parse(text, Pipeline);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error, "Markdown parsing failed: " + ex.Message, null, AnalyzerId));
            ApplyFallback(context, file, lines, analysis);
            return analysis;
        }

        try
        {
            await new Worker(context, file, text, lines, document, analysis).RunAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error, "Markdown analysis failed: " + ex.Message, null, AnalyzerId));
            ApplyFallback(context, file, lines, analysis);
        }
        return analysis;
    }

    private static void ApplyFallback(AnalysisContext context, SourceFile file, string[] lines, DocumentAnalysis analysis)
    {
        if (analysis.Title is null) (analysis.Title, analysis.Numbering) = DocumentLines.FileTitle(file.RelativePath);
        analysis.Chunks ??= DocumentLines.ParagraphChunks(lines, DocumentLines.LastLine(lines),
            context.ChunkTargetCharacters, context.ChunkMaxCharacters);
    }

    /// <summary>Per-document analysis state.</summary>
    private sealed class Worker(AnalysisContext context, SourceFile file, string text, string[] lines, MarkdownDocument document, DocumentAnalysis analysis)
    {
        private readonly LineIndex lineIndex = new(text);
        private readonly int lastLine = DocumentLines.LastLine(lines);
        private MarkdownFrontMatter? frontMatter;
        private SectionOutline outline = SectionOutline.Build([], 1, context.DocumentKey);
        private int contentStart = 1;

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            if (document.FirstOrDefault() is YamlFrontMatterBlock frontMatterBlock) ParseFrontMatter(frontMatterBlock);

            var headings = document.Descendants<HeadingBlock>()
                .Select(h => HeadingInfo.Create(StartLine(h), h.Level, MarkdownInlines.ToText(h.Inline).Replace('\n', ' ')))
                .OfType<HeadingInfo>()
                .Where(h => h.Line >= contentStart);
            outline = SectionOutline.Build(headings, lastLine, context.DocumentKey);
            outline.AddTo(analysis);
            SetTitle();

            Guard("Front matter", () =>
            {
                frontMatter?.AddMetadata(analysis);
                frontMatter?.AddFacts(analysis, context, analysis.Title);
            });
            Guard("Link extraction", ExtractLinks);
            Guard("Table extraction", ExtractTables);
            await DelegateFragmentsAsync(cancellationToken).ConfigureAwait(false);
            Guard("Chunking", BuildChunks);
            Guard("Language detection", DetectLanguage);
            if (analysis.Chunks is null) ApplyFallback(context, file, lines, analysis);
            analysis.Deduplicate();
        }

        /// <summary>
        /// 1-based line where a node starts. Uses the source span because Markdig reports the underline line as
        /// <see cref="MarkdownObject.Line"/> for setext headings (and their inlines).
        /// </summary>
        private int StartLine(MarkdownObject node) =>
            node.Span.Start > 0 || node.Span.End > 0 ? lineIndex.LineOf(node.Span.Start) : node.Line + 1;

        private void Guard(string step, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, step + " failed: " + ex.Message, null, AnalyzerId));
            }
        }

        private void ParseFrontMatter(YamlFrontMatterBlock block)
        {
            var startLine = block.Line + 1;
            var endLine = Math.Max(startLine, lineIndex.LineOf(block.Span.End));
            var count = block.Lines.Count;
            var firstContentLine = count > 0 ? block.Lines.Lines[0].Line + 1 : startLine + 1;
            var yaml = string.Join('\n', Enumerable.Range(0, count).Select(i => block.Lines.Lines[i].Slice.ToString()));
            frontMatter = MarkdownFrontMatter.Parse(yaml, startLine, firstContentLine, endLine, analysis.Diagnostics, AnalyzerId);
            contentStart = endLine + 1;
        }

        private void SetTitle()
        {
            if (frontMatter?.Title is { } title)
            {
                if (HeadingNumbering.TryParse(title, out var numbering, out var stripped))
                {
                    analysis.Title = stripped;
                    analysis.Numbering = numbering;
                }
                else analysis.Title = title;
                return;
            }
            var heading = outline.Headings.FirstOrDefault(h => h.Level == 1) ?? outline.Headings.FirstOrDefault();
            if (heading is not null)
            {
                analysis.Title = heading.Title;
                analysis.Numbering = heading.Numbering;
                return;
            }
            (analysis.Title, analysis.Numbering) = DocumentLines.FileTitle(file.RelativePath);
        }

        private void ExtractLinks()
        {
            foreach (var link in document.Descendants<LinkInline>())
            {
                var line = StartLine(link);
                var resolution = MarkdownLinkResolver.Resolve(file.RelativePath, link.Url, allowAttachments: true, out var path, out var anchor);
                var attachment = resolution == LinkResolution.Resolved ? ContextIndex.Core.Indexing.AttachmentFormats.ForPath(path) : null;
                // Images are references to image attachments only (other image targets, e.g. SVG diagrams, stay unlinked as before).
                if (link.IsImage && attachment is not { IsImage: true }) continue;
                if (resolution == LinkResolution.EscapesRoot)
                {
                    analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info,
                        $"Link '{link.Url}' points outside the source folder and was ignored.", line, AnalyzerId));
                    continue;
                }
                if (resolution != LinkResolution.Resolved) continue;
                if (attachment is not null)
                {
                    // An image shown in the text (embeds, its alt text and title) or a linked file (links_to): the reference edge to the attachment.
                    var text = MarkdownInlines.ToText(link).Replace('\n', ' ').Trim();
                    analysis.Relations.Add(new ExtractedRelation
                    {
                        FromKey = context.DocumentKey,
                        ToKey = EntityKey.Attachment(context.SourceName, path),
                        Kind = link.IsImage ? RelationKinds.Embeds : RelationKinds.LinksTo,
                        Certainty = context.FactCertainty,
                        Line = line,
                        Description = text.Length > 0 ? text : null,
                        Properties = AnalysisFactory.Props(("text", text), ("title", string.IsNullOrWhiteSpace(link.Title) ? null : link.Title.Trim()),
                            ("anchor", anchor), ("path", path), ("attachment", "true")),
                    });
                    continue;
                }
                var target = EntityKey.Document(context.SourceName, path);
                if (string.Equals(target, context.DocumentKey, StringComparison.Ordinal)) continue;
                var linkText = MarkdownInlines.ToText(link).Replace('\n', ' ').Trim();
                analysis.Relations.Add(new ExtractedRelation
                {
                    FromKey = context.DocumentKey,
                    ToKey = target,
                    Kind = RelationKinds.LinksTo,
                    Certainty = context.FactCertainty,
                    Line = line,
                    Properties = AnalysisFactory.Props(("text", linkText), ("anchor", anchor)),
                });
            }
        }

        private void ExtractTables()
        {
            var blocks = BuildContextBlocks();
            for (var i = 0; i < blocks.Count; i++)
            {
                var table = blocks[i].Table;
                if (table is null) continue;
                if (table.IsRelationship)
                {
                    DocumentationTables.AddRelationships(analysis, table, context.FactCertainty);
                    continue;
                }
                if (!table.IsColumnDefinition) continue;
                var found = FindTableName(blocks, i, table);
                if (found is null)
                {
                    if (table.HasStrongColumnAttributes)
                    {
                        analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info,
                            "Column definition table without a recognizable table name (e.g. \"Table: dbo.Orders\") was ignored.", table.StartLine, AnalyzerId));
                    }
                    continue;
                }
                var (match, description) = found.Value;
                var certainty = match.Explicit || match.Qualified
                    ? context.FactCertainty
                    : CertaintyExtensions.Weakest(context.FactCertainty, Certainty.Inferred);
                DocumentationTables.AddColumnDefinitions(analysis, table, match, certainty, description);
            }
        }

        /// <summary>Headings, paragraphs (outside tables) and tables in document order.</summary>
        private List<ContextBlock> BuildContextBlocks()
        {
            var headingIndexes = new Dictionary<int, int>();
            for (var i = 0; i < outline.Count; i++) headingIndexes[outline.Headings[i].Line] = i;
            var blocks = new List<ContextBlock>();
            foreach (var block in document.Descendants<Block>())
            {
                switch (block)
                {
                    case HeadingBlock heading when headingIndexes.TryGetValue(StartLine(heading), out var index):
                        blocks.Add(new ContextBlock(StartLine(heading), [], index, null));
                        break;
                    case ParagraphBlock paragraph when !IsInsideTable(paragraph) && paragraph.Line + 1 >= contentStart:
                        var textLines = MarkdownInlines.ToText(paragraph.Inline, keepCodeMarkers: true).Split('\n');
                        blocks.Add(new ContextBlock(paragraph.Line + 1, textLines, -1, null));
                        break;
                    case Table table when ToDocTable(table) is { } docTable:
                        blocks.Add(new ContextBlock(table.Line + 1, [], -1, docTable));
                        break;
                }
            }
            return blocks.OrderBy(b => b.Line).ToList();
        }

        private DocTable? ToDocTable(Table table)
        {
            var rows = table.OfType<TableRow>().ToList();
            var header = rows.FirstOrDefault(r => r.IsHeader);
            if (header is null) return null;
            var headerCells = header.OfType<TableCell>().Select(MarkdownInlines.CellText).ToList();
            var dataRows = rows
                .Where(r => !r.IsHeader && r.Line > header.Line)
                .Select(r => new DocTableRow(r.Line + 1, r.OfType<TableCell>().Select(MarkdownInlines.CellText).ToList()))
                .ToList();
            return new DocTable(table.Line + 1, Math.Max(table.Line + 1, lineIndex.LineOf(table.Span.End)), headerCells, dataRows);
        }

        private static bool IsInsideTable(Block block)
        {
            for (var parent = block.Parent; parent is not null; parent = parent.Parent)
            {
                if (parent is TableCell) return true;
            }
            return false;
        }

        /// <summary>
        /// Finds the database table name for a column definition table in the preceding context of the same section.
        /// Generic subsection headings ("Columns", "Spalten") are transparent: the search continues in the parent section.
        /// Unqualified identifier headings ("## Orders") are only accepted for tables with type/nullability/key columns.
        /// </summary>
        private (TableNameMatch Match, string? Description)? FindTableName(List<ContextBlock> blocks, int tableIndex, DocTable table)
        {
            var owner = outline.IndexAt(blocks[tableIndex].Line);
            var chain = new List<int> { owner };
            while (owner >= 0 && DocumentationTables.IsGenericHeading(outline.Headings[owner].Title))
            {
                owner = outline.Parent(owner);
                chain.Add(owner);
            }
            var top = chain[^1];

            for (var i = tableIndex - 1; i >= 0; i--)
            {
                var block = blocks[i];
                if (block.HeadingIndex >= 0)
                {
                    if (!chain.Contains(block.HeadingIndex)) continue;
                    var heading = outline.Headings[block.HeadingIndex];
                    var match = DocumentationTables.MatchTableName(heading.Title, heading.Line, isHeading: true);
                    if (match is not null && (match.Explicit || match.Qualified || table.HasStrongColumnAttributes))
                        return (match, DescriptionAfter(blocks, i, tableIndex));
                    if (block.HeadingIndex == top) break;
                    continue;
                }
                if (!chain.Contains(outline.IndexAt(block.Line))) continue;
                if (block.Table is not null)
                {
                    if (block.Table.IsColumnDefinition) break;
                    continue;
                }
                for (var k = block.TextLines.Count - 1; k >= 0; k--)
                {
                    var match = DocumentationTables.MatchTableName(block.TextLines[k], block.Line + k, isHeading: false);
                    if (match is null) continue;
                    var rest = string.Join(' ', block.TextLines.Skip(k + 1).Select(l => l.Trim())).Trim();
                    return (match, rest.Length > 0 ? rest : DescriptionAfter(blocks, i, tableIndex));
                }
            }
            return null;
        }

        /// <summary>The first descriptive paragraph between the table name context and the table.</summary>
        private static string? DescriptionAfter(List<ContextBlock> blocks, int contextIndex, int tableIndex)
        {
            for (var j = contextIndex + 1; j < tableIndex; j++)
            {
                var block = blocks[j];
                if (block.HeadingIndex >= 0 || block.Table is not null) continue;
                var paragraph = string.Join(' ', block.TextLines.Select(l => l.Trim())).Replace("`", "", StringComparison.Ordinal).Trim();
                if (paragraph.Length == 0 || paragraph.EndsWith(':')) continue;
                return paragraph;
            }
            return null;
        }

        private async Task DelegateFragmentsAsync(CancellationToken cancellationToken)
        {
            var fragments = context.Fragments;
            if (fragments is null) return;
            var candidates = document.Descendants<LeafBlock>()
                .Where(b => b is FencedCodeBlock or HtmlBlock)
                .ToList();
            foreach (var block in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string? language;
                switch (block)
                {
                    case FencedCodeBlock fenced:
                        language = FenceLanguage(fenced.Info);
                        break;
                    case HtmlBlock html when html.Type != HtmlBlockType.Comment:
                        language = "html";
                        break;
                    default:
                        continue;
                }
                if (language is null || block.Line + 1 < contentStart) continue;
                var count = block.Lines.Count;
                var content = string.Join('\n', Enumerable.Range(0, count).Select(i => block.Lines.Lines[i].Slice.ToString()));
                if (string.IsNullOrWhiteSpace(content)) continue;
                var firstLine = count > 0 ? block.Lines.Lines[0].Line + 1 : block.Line + 1;
                await DelegateAsync(fragments, language, content, firstLine, cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task DelegateAsync(IFragmentAnalyzer fragments, string language, string content, int firstLine, CancellationToken cancellationToken)
        {
            DocumentAnalysis? result;
            try
            {
                result = await fragments.AnalyzeFragmentAsync(context, language, content, firstLine, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                    $"Fragment analysis of '{language}' block failed: {ex.Message}", firstLine, AnalyzerId));
                return;
            }
            if (result is null) return;
            analysis.Entities.AddRange(result.Entities);
            analysis.Relations.AddRange(result.Relations);
            analysis.Diagnostics.AddRange(result.Diagnostics);
        }

        /// <summary>Lowercase first word of a fence info string ("sql", "{.mermaid}" → "mermaid").</summary>
        internal static string? FenceLanguage(string? info)
        {
            if (string.IsNullOrWhiteSpace(info)) return null;
            var word = info.Trim().TrimStart('{').TrimStart('.').Split([' ', '\t', ',', '}', '{'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return string.IsNullOrWhiteSpace(word) ? null : word.Trim().ToLowerInvariant();
        }

        private void BuildChunks()
        {
            var atomic = document.Descendants<Block>()
                .Where(b => (b is CodeBlock && b is not YamlFrontMatterBlock) || b is Table)
                .Select(b => (Start: b.Line + 1, End: Math.Max(b.Line + 1, lineIndex.LineOf(b.Span.End))))
                .Where(r => r.End >= contentStart)
                .OrderBy(r => r.Start)
                .ToList();
            var merged = new List<(int Start, int End)>();
            foreach (var range in atomic)
            {
                if (merged.Count > 0 && range.Start <= merged[^1].End) merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, range.End));
                else merged.Add((Math.Max(range.Start, contentStart), range.End));
            }

            var segments = new List<ChunkSegment>();
            var firstHeading = outline.Count > 0 ? outline.Headings[0].Line : lastLine + 1;
            if (firstHeading > contentStart) AddSegments(segments, merged, contentStart, Math.Min(lastLine, firstHeading - 1), null, false);
            for (var i = 0; i < outline.Count; i++)
            {
                var heading = outline.Headings[i];
                AddSegments(segments, merged, heading.Line, outline.BodyEnd(i, lastLine), outline.Path(i), heading.Level <= 2);
            }
            analysis.Chunks = ChunkBuilder.Build(lines, segments, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
        }

        /// <summary>Splits a section body into text segments and atomic code/table segments.</summary>
        private static void AddSegments(List<ChunkSegment> segments, List<(int Start, int End)> atomic, int start, int end, string? path, bool startsNewChunk)
        {
            if (end < start) return;
            var cursor = start;
            var first = true;
            foreach (var (atomicStart, atomicEnd) in atomic)
            {
                if (atomicEnd < start || atomicStart > end) continue;
                var s = Math.Max(atomicStart, cursor);
                var e = Math.Min(atomicEnd, end);
                if (e < s) continue;
                if (s > cursor)
                {
                    segments.Add(new ChunkSegment(cursor, s - 1, path, StartsNewChunk: first && startsNewChunk));
                    first = false;
                }
                segments.Add(new ChunkSegment(s, e, path, Atomic: true, StartsNewChunk: first && startsNewChunk));
                first = false;
                cursor = e + 1;
            }
            if (cursor <= end) segments.Add(new ChunkSegment(cursor, end, path, StartsNewChunk: first && startsNewChunk));
        }

        private void DetectLanguage()
        {
            var texts = outline.Headings.Select(h => h.Title)
                .Concat(document.Descendants<ParagraphBlock>().Select(p => MarkdownInlines.ToText(p.Inline)));
            analysis.Language = LanguageHeuristics.Detect(texts);
        }
    }

    /// <summary>A heading (<see cref="HeadingIndex"/> ≥ 0), paragraph (<see cref="TextLines"/>) or table (<see cref="Table"/>).</summary>
    private sealed record ContextBlock(int Line, IReadOnlyList<string> TextLines, int HeadingIndex, DocTable? Table);
}
