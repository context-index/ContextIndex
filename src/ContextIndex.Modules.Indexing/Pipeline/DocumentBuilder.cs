// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.Indexing.Pipeline;

/// <summary>Turns a merged <see cref="DocumentAnalysis"/> into a <see cref="DocumentWrite"/> with chunks and structural relations.</summary>
public static partial class DocumentBuilder
{
    [GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]{2,}")]
    private static partial Regex IdentifierRegex();

    public static DocumentWrite Build(
        string projectId,
        SourceFolder folder,
        SourceEntry entry,
        SourceRevision revision,
        string content,
        string contentHash,
        DocumentAnalysis analysis,
        string analyzerFingerprint,
        long? existingId,
        int chunkTarget,
        int chunkMax,
        int embeddingMaxChunks = 0)
    {
        var documentKey = EntityKey.Document(folder.Name, entry.RelativePath);
        var lines = TextUtilities.SplitLines(content);
        var title = string.IsNullOrWhiteSpace(analysis.Title) ? System.IO.Path.GetFileName(entry.RelativePath) : analysis.Title.Trim();
        if (title.Length > 300) title = title[..300];
        var chunks = analysis.Chunks ?? ChunkBuilder.ByParagraphs(lines, null, chunkTarget, chunkMax);
        var kind = FileSelection.FileFilter.DocumentKindFor(entry.RelativePath, content);
        var chunkWrites = chunks.Select((c, i) => CreateChunk(i, c, title, entry.RelativePath, KeywordOnly(i, embeddingMaxChunks))).ToList();

        var entities = new List<ExtractedEntity>(analysis.Entities.Count + 1)
        {
            new()
            {
                Key = documentKey, Kind = EntityKinds.Document, Name = title, QualifiedName = folder.Name + "/" + entry.RelativePath,
                StartLine = 1, EndLine = Math.Max(1, lines.Length), Certainty = Certainty.Verified,
                Properties = new Dictionary<string, string> { ["path"] = entry.RelativePath, ["documentKind"] = kind },
            },
        };
        entities.AddRange(analysis.Entities.Where(e => !string.Equals(e.Key, documentKey, StringComparison.Ordinal)));
        var relations = new List<ExtractedRelation>(analysis.Relations);
        AddStructuralRelations(documentKey, entities, relations);
        var deduped = new DocumentAnalysis();
        deduped.Entities.AddRange(entities);
        deduped.Relations.AddRange(relations);
        deduped.Deduplicate();

        var errors = analysis.Diagnostics.Count(d => d.Severity == DiagnosticSeverity.Error);
        return new DocumentWrite
        {
            ExistingId = existingId,
            ProjectId = projectId,
            SourceId = folder.Id,
            SourceName = folder.Name,
            Path = entry.RelativePath,
            DocumentKey = documentKey,
            Title = title,
            Kind = kind,
            Numbering = analysis.Numbering,
            Language = analysis.Language,
            Content = content,
            ContentHash = contentHash,
            SizeBytes = entry.SizeBytes,
            LineCount = lines.Length,
            ModifiedAt = entry.ModifiedAt,
            ChangeToken = entry.ChangeToken,
            GitBranch = revision.Branch,
            GitCommit = revision.Commit,
            Uncommitted = entry.Uncommitted,
            Scope = folder.Scope,
            AnalyzerFingerprint = analyzerFingerprint,
            AnalysisStatus = errors > 0 ? "partial" : "ok",
            Chunks = chunkWrites,
            Sections = analysis.Sections,
            Entities = deduped.Entities,
            Relations = deduped.Relations,
        };
    }

    /// <summary>Chunks from this ordinal on get no vector (the per-file embedding limit; 0: no limit). They stay in the keyword index.</summary>
    public static bool KeywordOnly(int ordinal, int embeddingMaxChunks) => embeddingMaxChunks > 0 && ordinal >= embeddingMaxChunks;

    /// <summary>The text hash prefix of chunks without a vector (the per-file embedding limit); the embedding stage never picks them.</summary>
    public const string KeywordOnlyHashPrefix = "kw:";

    /// <summary>
    /// The document row of a streamed large file (<see cref="DocumentWrite.ContentInChunks"/>): no content (the text is in its chunks, written
    /// in batches by <see cref="IKnowledgeIndexWriter.UpsertStreamedDocumentAsync"/>), its sections and facts.
    /// </summary>
    public static DocumentWrite BuildStreamedHeader(string projectId, SourceFolder folder, SourceEntry entry, SourceRevision revision, string contentHash,
        string? analysisTitle, string kind, int lineCount, IReadOnlyList<ExtractedSection> sections, IReadOnlyList<ExtractedEntity> analysisEntities,
        string analyzerFingerprint, long? existingId, bool partial)
    {
        var documentKey = EntityKey.Document(folder.Name, entry.RelativePath);
        var title = string.IsNullOrWhiteSpace(analysisTitle) ? System.IO.Path.GetFileName(entry.RelativePath) : analysisTitle.Trim();
        if (title.Length > 300) title = title[..300];
        var entities = new List<ExtractedEntity>(analysisEntities.Count + 1)
        {
            new()
            {
                Key = documentKey, Kind = EntityKinds.Document, Name = title, QualifiedName = folder.Name + "/" + entry.RelativePath,
                StartLine = 1, EndLine = Math.Max(1, lineCount), Certainty = Certainty.Verified,
                Properties = new Dictionary<string, string> { ["path"] = entry.RelativePath, ["documentKind"] = kind, ["contentStorage"] = "chunks" },
            },
        };
        entities.AddRange(analysisEntities.Where(e => !string.Equals(e.Key, documentKey, StringComparison.Ordinal)));
        var relations = new List<ExtractedRelation>();
        AddStructuralRelations(documentKey, entities, relations);
        var deduped = new DocumentAnalysis();
        deduped.Entities.AddRange(entities);
        deduped.Relations.AddRange(relations);
        deduped.Deduplicate();
        return new DocumentWrite
        {
            ExistingId = existingId, ProjectId = projectId, SourceId = folder.Id, SourceName = folder.Name, Path = entry.RelativePath,
            DocumentKey = documentKey, Title = title, Kind = kind, Content = "", ContentHash = contentHash, SizeBytes = Math.Max(1, entry.SizeBytes),
            LineCount = lineCount, ModifiedAt = entry.ModifiedAt, ChangeToken = entry.ChangeToken, GitBranch = revision.Branch, GitCommit = revision.Commit,
            Uncommitted = entry.Uncommitted, Scope = folder.Scope, AnalyzerFingerprint = analyzerFingerprint, AnalysisStatus = partial ? "partial" : "ok",
            Sections = sections, Entities = deduped.Entities, Relations = deduped.Relations,
        };
    }

    /// <summary>
    /// Adds <c>contains</c> edges: document → top-level entities and container → child. Analyzers never emit these.
    /// </summary>
    public static void AddStructuralRelations(string documentKey, IReadOnlyList<ExtractedEntity> entities, List<ExtractedRelation> relations)
    {
        foreach (var entity in entities)
        {
            if (string.Equals(entity.Key, documentKey, StringComparison.Ordinal)) continue;
            // The container may live in another document (e.g. a documented column of a table defined in DDL).
            var container = string.IsNullOrEmpty(entity.ContainerKey) ? documentKey : entity.ContainerKey;
            relations.Add(new ExtractedRelation
            {
                FromKey = container, ToKey = entity.Key, Kind = RelationKinds.Contains, Certainty = Certainty.Verified, Line = entity.StartLine,
            });
        }
    }

    /// <param name="keywordOnly">The chunk gets no vector (the per-file embedding limit): its text hash carries <see cref="KeywordOnlyHashPrefix"/>.</param>
    /// <param name="overlap">The end of the previous chunk (streamed files: chunks are exact slices without overlap), added to the keyword text so a
    /// phrase across the boundary is found.</param>
    public static ChunkWrite CreateChunk(int ordinal, ExtractedChunk chunk, string title, string path, bool keywordOnly = false, string? overlap = null)
    {
        var embeddingText = EmbeddingText.Compose(title, chunk.HeadingPath, chunk.Text);
        var hash = EmbeddingText.Hash(embeddingText);
        return new ChunkWrite(
            ordinal,
            chunk.StartLine,
            chunk.EndLine,
            chunk.Text,
            BuildSearchText(title, chunk.HeadingPath, overlap is { Length: > 0 } ? overlap + "\n" + chunk.Text : chunk.Text, ordinal == 0 ? path : null),
            keywordOnly ? KeywordOnlyHashPrefix + hash : hash,
            chunk.HeadingPath,
            EmbeddingText.EstimateTokens(embeddingText));
    }

    /// <summary>The last words of a chunk (at most about 200 characters, from a word boundary): the overlap added to the next chunk's keyword text.</summary>
    public static string OverlapOf(string text)
    {
        if (text.Length <= 200) return text;
        var start = text.Length - 200;
        var space = text.IndexOfAny([' ', '\n', '\t'], start);
        return space >= 0 && space < text.Length - 1 ? text[(space + 1)..] : text[start..];
    }

    /// <summary>
    /// Full-text search input: title, heading path and text, plus split identifiers so that "CustomerId" is found by "customer";
    /// without Arabic marks and tatweel (<see cref="KeywordText"/>, like the query terms).
    /// </summary>
    public static string BuildSearchText(string title, string? headingPath, string text, string? path)
    {
        var sb = new StringBuilder(text.Length + title.Length + 128);
        sb.Append(title).Append('\n');
        if (!string.IsNullOrWhiteSpace(headingPath)) sb.Append(headingPath).Append('\n');
        if (path is not null) sb.Append(path.Replace('/', ' ').Replace('_', ' ').Replace('-', ' ')).Append('\n');
        sb.Append(text);
        var extra = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in IdentifierRegex().Matches(text))
        {
            var value = match.Value;
            if (!HasInnerBoundary(value)) continue;
            var split = TextUtilities.SplitIdentifier(value);
            if (split.Contains(' ', StringComparison.Ordinal) && extra.Count < 2000) extra.Add(split);
        }
        if (extra.Count > 0) sb.Append('\n').AppendJoin(' ', extra);
        return KeywordText.Normalize(sb.ToString());
    }

    private static bool HasInnerBoundary(string identifier)
    {
        for (var i = 1; i < identifier.Length; i++)
        {
            if (identifier[i] == '_' || (char.IsUpper(identifier[i]) && char.IsLower(identifier[i - 1]))) return true;
        }
        return false;
    }
}
