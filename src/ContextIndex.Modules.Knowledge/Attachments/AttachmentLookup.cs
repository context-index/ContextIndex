// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge.Attachments;

/// <summary>A passage of a search result or a chat source: its document and line range.</summary>
public sealed record AttachmentPassage(long DocumentId, int StartLine, int EndLine, string? HeadingPath);

/// <summary>What the attachment lookup found for a set of passages.</summary>
public sealed class AttachmentDecorations
{
    public static AttachmentDecorations Empty { get; } = new();

    /// <summary>Attachment documents among the passages' documents, by document id (without an anchor).</summary>
    public Dictionary<long, AttachmentInfo> Documents { get; } = [];

    /// <summary>The attachments each passage references, by passage (document id and lines).</summary>
    public Dictionary<AttachmentPassage, IReadOnlyList<AttachmentReference>> References { get; } = [];

    /// <summary>The attachment of a passage's document with the passage's anchor (page, slide, sheet), or null.</summary>
    public AttachmentInfo? For(AttachmentPassage passage) =>
        Documents.TryGetValue(passage.DocumentId, out var info) ? info with { Anchor = AttachmentLookup.AnchorOf(passage.HeadingPath, info) } : null;

    public IReadOnlyList<AttachmentReference> ReferencesOf(AttachmentPassage passage) => References.GetValueOrDefault(passage) ?? [];
}

/// <summary>
/// Finds the attachments of search results and chat sources: passages of an attachment get its format, size, dimensions and anchor; passages of
/// Markdown and HTML documents get the images and files they reference on their lines (<c>embeds</c> and <c>links_to</c> relations to
/// <c>attachment:</c> keys), resolved to the indexed attachment documents. Three batched reads per call; only the given (authorized) projects.
/// </summary>
public sealed class AttachmentLookup(IKnowledgeIndexReader reader)
{
    private const int MaxReferencesPerPassage = 20;
    private static readonly string[] ReferenceKinds = [RelationKinds.Embeds, RelationKinds.LinksTo];

    public async Task<AttachmentDecorations> DecorateAsync(IReadOnlyCollection<string> projectIds, IReadOnlyCollection<DocumentRecord> documents,
        IReadOnlyList<AttachmentPassage> passages, CancellationToken cancellationToken)
    {
        if (documents.Count == 0 || projectIds.Count == 0) return AttachmentDecorations.Empty;
        var result = new AttachmentDecorations();
        var byId = documents.GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.First());

        // 1. Attachment documents: their attachment entity (format, dimensions, parts).
        var attachments = documents.Where(d => AttachmentFormats.IsAttachmentKind(d.Kind)).ToList();
        if (attachments.Count > 0)
        {
            var entities = await EntitiesAsync(projectIds, attachments.Select(d => EntityKey.Attachment(d.SourceName, d.Path)).ToList(), cancellationToken);
            foreach (var document in attachments)
            {
                entities.TryGetValue((document.ProjectId, EntityKey.Attachment(document.SourceName, document.Path)), out var entity);
                if (Describe(document, entity) is { } info) result.Documents[document.Id] = info;
            }
        }

        // 2. References of the other documents' passages.
        var texts = documents.Where(d => !AttachmentFormats.IsAttachmentKind(d.Kind)).ToList();
        if (texts.Count == 0 || passages.Count == 0) return result;
        var relations = await reader.GetRelationsAsync(new RelationQuery
        {
            ProjectIds = projectIds, Keys = texts.Select(d => d.DocumentKey).Distinct(StringComparer.Ordinal).ToList(),
            Direction = RelationDirection.Outgoing, Kinds = ReferenceKinds, MaxCertainty = Certainty.Inferred, Limit = 5000,
        }, cancellationToken);
        var references = relations.Where(r => r.TargetKey.StartsWith("attachment:", StringComparison.Ordinal) && byId.ContainsKey(r.DocumentId)
            && (r.TargetProjectId is null || projectIds.Contains(r.TargetProjectId))).ToList();
        if (references.Count == 0) return result;

        // 3. The referenced attachments (entities, then their documents).
        var targets = await EntitiesAsync(projectIds, references.Select(r => r.TargetKey).Distinct(StringComparer.Ordinal).ToList(), cancellationToken);
        var targetDocuments = targets.Count == 0 ? new Dictionary<long, DocumentRecord>()
            : (await reader.GetDocumentsAsync(targets.Values.Select(e => e.DocumentId).Distinct().ToList(), cancellationToken))
                .Where(d => projectIds.Contains(d.ProjectId)).ToDictionary(d => d.Id);
        foreach (var passage in passages)
        {
            if (!byId.TryGetValue(passage.DocumentId, out var document) || AttachmentFormats.IsAttachmentKind(document.Kind)) continue;
            var found = new List<AttachmentReference>();
            foreach (var relation in references.Where(r => r.DocumentId == passage.DocumentId && r.Line >= passage.StartLine && r.Line <= passage.EndLine)
                         .OrderBy(r => r.Line).ThenBy(r => r.Id))
            {
                if (found.Count >= MaxReferencesPerPassage) break;
                var properties = Properties(relation.PropertiesJson);
                AttachmentInfo? info = null;
                var project = relation.ResolvedProjectId ?? (relation.TargetProjectId is null ? relation.ProjectId : null);
                if (project is not null && targets.TryGetValue((project, relation.TargetKey), out var entity)
                    || relation.TargetProjectId is null && targets.TryGetValue((relation.ProjectId, relation.TargetKey), out entity))
                    if (targetDocuments.TryGetValue(entity.DocumentId, out var target)) info = Describe(target, entity);
                var fragment = properties.GetValueOrDefault("anchor");
                if (info is not null && fragment is not null && AnchorOfFragment(fragment, info) is { } anchor) info = info with { Anchor = anchor };
                found.Add(new AttachmentReference
                {
                    Kind = relation.Kind, Path = properties.GetValueOrDefault("path") ?? relation.TargetKey["attachment:".Length..],
                    Text = properties.GetValueOrDefault("text") ?? relation.Description, Title = properties.GetValueOrDefault("title"), Line = relation.Line,
                    Fragment = fragment, Attachment = info,
                });
            }
            // The same file referenced twice in one passage is listed once.
            if (found.Count > 0) result.References[passage] = found.DistinctBy(f => (f.Kind, f.Path, f.Fragment)).ToList();
        }
        return result;
    }

    /// <summary>The attachment entities of <paramref name="keys"/> by project and key.</summary>
    private async Task<Dictionary<(string ProjectId, string Key), EntityRecord>> EntitiesAsync(IReadOnlyCollection<string> projectIds, IReadOnlyCollection<string> keys,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<(string, string), EntityRecord>();
        foreach (var batch in keys.Chunk(400))
        {
            var entities = await reader.FindEntitiesAsync(new EntityQuery
            {
                ProjectIds = projectIds, Keys = batch, Kinds = [EntityKinds.Attachment], Limit = batch.Length * 2 + 10,
            }, cancellationToken);
            foreach (var entity in entities) map.TryAdd((entity.ProjectId, entity.Key), entity);
        }
        return map;
    }

    /// <summary>The attachment of an attachment document (its entity's properties when known).</summary>
    public static AttachmentInfo? Describe(DocumentRecord document, EntityRecord? entity)
    {
        var format = AttachmentFormats.ForPath(document.Path);
        if (format is null) return null;
        var properties = Properties(entity?.PropertiesJson);
        return new AttachmentInfo
        {
            DocumentId = document.Id, ProjectId = document.ProjectId, Source = document.SourceName, Path = document.Path,
            FileName = System.IO.Path.GetFileName(document.Path), Format = format.Id, Type = format.Type, MediaType = format.MediaType,
            SizeBytes = document.SizeBytes, Title = properties.GetValueOrDefault("title"),
            Parts = Int(properties.GetValueOrDefault("parts")) is { } parts && format.PartKind is not null ? parts : null,
            PartKind = format.PartKind, Width = Int(properties.GetValueOrDefault("width")), Height = Int(properties.GetValueOrDefault("height")),
            Previewable = format.Previewable,
        };
    }

    /// <summary>The anchor of a chunk of an attachment from its heading path (<c>Page 3</c>, <c>Slide 4 › Title</c>, <c>Sheet Revenue</c>).</summary>
    public static AttachmentAnchorInfo? AnchorOf(string? headingPath, AttachmentInfo attachment)
    {
        if (attachment.PartKind is null) return null;
        var anchor = AttachmentAnchor.FromHeadingPath(headingPath);
        return anchor is null || anchor.Kind != attachment.PartKind ? null : Info(anchor);
    }

    /// <summary>The anchor of a link fragment (<c>page=3</c>, <c>slide=2</c>, <c>sheet=1</c>) when it fits the attachment's parts.</summary>
    internal static AttachmentAnchorInfo? AnchorOfFragment(string fragment, AttachmentInfo attachment)
    {
        var separator = fragment.IndexOf('=', StringComparison.Ordinal);
        if (separator <= 0 || attachment.PartKind is null) return null;
        var kind = fragment[..separator].Trim().ToLowerInvariant();
        if (kind != attachment.PartKind || !int.TryParse(fragment[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0) return null;
        return Info(new AttachmentAnchor(kind, number));
    }

    public static AttachmentAnchorInfo Info(AttachmentAnchor anchor) => new(anchor.Kind, anchor.Number, anchor.Name, anchor.ToHeadingPath(), anchor.ToFragment());

    internal static Dictionary<string, string> Properties(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static int? Int(string? value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
}
