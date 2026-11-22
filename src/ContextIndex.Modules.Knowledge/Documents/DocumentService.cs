using System.Diagnostics;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.Knowledge.Documents;

/// <summary>Full document retrieval (line-range paging keeps responses token-efficient) and document outlines.</summary>
public sealed class DocumentService(IKnowledgeIndexReader reader, ProjectScopeService projectScope, IUsageRecorder usage)
{
    public const int DefaultMaxLines = 400;
    public const int HardMaxLines = 2000;

    public async Task<DocumentContent> GetAsync(AccessScope scope, long? documentId, string? projectId, string? path,
        int? startLine, int? endLine, int? maxLines, bool includeOutline, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var record = await ResolveAsync(scope, documentId, projectId, path, includeContent: true, cancellationToken);
        var lines = TextUtilities.SplitLines(record.Content ?? "");
        var total = lines.Length;
        var limit = Math.Clamp(maxLines ?? DefaultMaxLines, 1, HardMaxLines);
        var start = Math.Clamp(startLine ?? 1, 1, Math.Max(1, total));
        var requestedEnd = endLine is null ? start + limit - 1 : Math.Clamp(endLine.Value, start, Math.Max(start, total));
        var end = Math.Min(Math.Min(requestedEnd, start + limit - 1), total);
        var truncated = end < (endLine ?? total);
        var content = total == 0 ? "" : string.Join('\n', lines[(start - 1)..end]);
        IReadOnlyList<OutlineItem>? outline = null;
        if (includeOutline)
        {
            var sections = await reader.GetSectionsAsync(record.ProjectId, record.Id, cancellationToken);
            outline = sections.OrderBy(s => s.StartLine).Select(s => new OutlineItem(s.Numbering, s.Title, s.Level, s.StartLine, s.EndLine)).ToList();
        }
        usage.Record(new UsageEvent
        {
            Channel = scope.Channel, Operation = "get_document", ProjectId = record.ProjectId, UserId = scope.UserId,
            DurationMs = (int)stopwatch.ElapsedMilliseconds, ResultCount = 1,
        });
        return new DocumentContent
        {
            Document = Mapping.ToSummary(record), StartLine = start, EndLine = end, TotalLines = total, Truncated = truncated,
            NextStartLine = truncated ? end + 1 : null, Content = content, Outline = outline,
        };
    }

    public async Task<DocumentSummary> GetSummaryAsync(AccessScope scope, long documentId, CancellationToken cancellationToken) =>
        Mapping.ToSummary(await ResolveAsync(scope, documentId, null, null, false, cancellationToken));

    public async Task<IReadOnlyList<DocumentSummary>> ListAsync(AccessScope scope, string projectId, Guid? sourceId, string? pathPrefix,
        string? kind, int offset, int limit, CancellationToken cancellationToken)
    {
        var projects = await projectScope.ResolveAsync(scope, [projectId], false, cancellationToken);
        var docs = await reader.ListDocumentsAsync(new DocumentListQuery
        {
            ProjectIds = projects, SourceId = sourceId, PathPrefix = pathPrefix, Kind = kind,
            Offset = Math.Max(0, offset), Limit = Math.Clamp(limit, 1, 500),
        }, cancellationToken);
        return docs.Select(Mapping.ToSummary).ToList();
    }

    private async Task<DocumentRecord> ResolveAsync(AccessScope scope, long? documentId, string? projectId, string? path,
        bool includeContent, CancellationToken cancellationToken)
    {
        DocumentRecord? record = null;
        if (documentId is > 0)
        {
            record = await reader.GetDocumentAsync(documentId.Value, includeContent, cancellationToken);
        }
        else if (!string.IsNullOrWhiteSpace(projectId) && !string.IsNullOrWhiteSpace(path))
        {
            await projectScope.ResolveAsync(scope, [projectId], false, cancellationToken);
            record = await reader.FindDocumentByPathAsync(projectId.Trim().ToLowerInvariant(), path.Trim().Replace('\\', '/'), includeContent, cancellationToken);
        }
        else
        {
            throw new ArgumentException("Specify a documentId, or a projectId together with a path (source/relative/path.md).");
        }
        // By id too, documents of disabled projects are not readable (as with every other query).
        if (record is null || !await projectScope.CanReadEnabledAsync(scope, record.ProjectId, cancellationToken))
            throw new NotFoundException("The document was not found or you do not have access to it.");
        return record;
    }
}
