// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Usage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.Knowledge.Attachments;

/// <summary>What a download link stands for: one version of one attachment, issued to one user.</summary>
/// <param name="ContentHash">The SHA-256 of the indexed version: a link stops working when the file was indexed again with other content.</param>
public sealed record AttachmentLinkClaims(string ProjectId, long DocumentId, string ContentHash, string? UserId, string Actor, bool Inline);

/// <summary>Signs and checks the tokens of download links (the server's data protection keys, time-limited).</summary>
public interface IAttachmentLinkProtector
{
    string Protect(AttachmentLinkClaims claims, DateTimeOffset expiresAt);

    /// <summary>The claims of a valid, unexpired token; null for any other token.</summary>
    AttachmentLinkClaims? Unprotect(string token);
}

/// <summary>
/// Attachments of the knowledge index (docs: "Attachments"): their details (format, parts, the documents that reference them), the original files
/// for a download or a preview (read again from the source folder through its connector, permission-checked per project like every source),
/// and short-lived download links (signed, bound to the user and to the indexed version, audited). Never writes to a source.
/// </summary>
public sealed class AttachmentService(
    IKnowledgeIndexReader reader,
    ProjectScopeService projectScope,
    IProjectsDb projectsDb,
    IEnumerable<ISourceConnector> connectors,
    ISettingsStore settingsStore,
    IServiceProvider services)
{
    public const string DownloadPath = "/api/v1/attachments/download";

    /// <summary>The user id of trusted local processes (<see cref="AccessScope.LocalReader"/>, <see cref="AccessScope.LocalAdministrator"/>).</summary>
    private const string LocalUserId = "local";

    private IAttachmentLinkProtector Protector => services.GetService<IAttachmentLinkProtector>()
        ?? throw new InvalidOperationException("Download links are not available in this process (no link protector is registered).");

    /// <summary>Details of an attachment document: format, size, parts and the documents that show or link it.</summary>
    public async Task<AttachmentDetails> GetAsync(AccessScope scope, long documentId, CancellationToken cancellationToken)
    {
        var document = await ResolveAsync(scope, documentId, cancellationToken);
        var key = EntityKey.Attachment(document.SourceName, document.Path);
        var entity = (await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = [document.ProjectId], Keys = [key], Kinds = [EntityKinds.Attachment], Limit = 5 },
            cancellationToken)).FirstOrDefault();
        var info = AttachmentLookup.Describe(document, entity) ?? throw new NotFoundException("The document is not an attachment.");
        var parts = (await reader.FindEntitiesAsync(new EntityQuery
            {
                ProjectIds = [document.ProjectId], DocumentId = document.Id, Kinds = [EntityKinds.AttachmentPart], ContainerKey = key, Limit = 1000,
            }, cancellationToken))
            .Select(p => (Entity: p, Anchor: AttachmentLookup.Properties(p.PropertiesJson)))
            .Select(p => (p.Entity, Fragment: p.Anchor.GetValueOrDefault("anchor"), Name: p.Anchor.GetValueOrDefault("name")))
            .Where(p => p.Fragment is not null)
            .Select(p => AttachmentLookup.AnchorOfFragment(p.Fragment!, info) is { } anchor
                ? new AttachmentPartInfo(anchor with { Name = p.Name, Label = p.Entity.Name }, p.Entity.Name, p.Entity.StartLine, p.Entity.EndLine)
                : null)
            .OfType<AttachmentPartInfo>().OrderBy(p => p.Anchor.Number).ToList();
        // Readers of other projects may reference it too; only the projects the caller can read are listed.
        var readable = await projectScope.ResolveAsync(scope, null, false, cancellationToken);
        var referrers = (await reader.GetRelationsAsync(new RelationQuery
            {
                ProjectIds = readable.Contains(document.ProjectId) ? readable : [.. readable, document.ProjectId], Keys = [key], Direction = RelationDirection.Incoming,
                Kinds = [RelationKinds.Embeds, RelationKinds.LinksTo], MaxCertainty = Certainty.Inferred, Limit = 200,
            }, cancellationToken))
            .Where(r => scope.CanRead(r.ProjectId) && (r.TargetProjectId is null || r.ResolvedProjectId == document.ProjectId))
            .Select(r => new AttachmentReferrer(r.DocumentId, r.ProjectId, r.SourceName, r.DocumentPath, r.Line, r.Kind,
                AttachmentLookup.Properties(r.PropertiesJson).GetValueOrDefault("text") ?? r.Description))
            .ToList();
        var properties = AttachmentLookup.Properties(entity?.PropertiesJson);
        return new AttachmentDetails
        {
            Document = Mapping.ToSummary(document), Attachment = info, Parts = parts, ReferencedBy = referrers,
            Properties = properties.Where(p => p.Key is not ("format" or "mediaType" or "type")).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
        };
    }

    /// <summary>
    /// Issues a short-lived download link of an attachment for the caller (audited as <c>attachment.download-link-issued</c>). <paramref name="inline"/>
    /// opens previewable formats (images, PDF) in the browser.
    /// </summary>
    public async Task<AttachmentDownloadLink> IssueLinkAsync(AccessScope scope, long documentId, bool inline, string? baseUrl, CancellationToken cancellationToken)
    {
        var document = await ResolveAsync(scope, documentId, cancellationToken);
        var format = AttachmentFormats.ForPath(document.Path) ?? throw new NotFoundException("The document is not an attachment.");
        if (!scope.IsAuthenticated) throw new AccessDeniedException("Sign in to download attachments.");
        var settings = await settingsStore.GetAsync(cancellationToken);
        var minutes = Math.Clamp(settings.AttachmentLinkMinutes, AttachmentFormats.MinLinkMinutes, AttachmentFormats.MaxLinkMinutes);
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(minutes);
        inline &= format.Previewable;
        var token = Protector.Protect(new AttachmentLinkClaims(document.ProjectId, document.Id, document.ContentHash, scope.UserId, scope.DisplayName, inline), expiresAt);
        var url = DownloadPath + "?token=" + Uri.EscapeDataString(token);
        if (services.GetService<IAuditLog>() is { } audit)
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "attachment.download-link-issued", Channel = scope.Channel,
                Target = $"{document.ProjectId}/{document.SourceName}/{document.Path}",
                Details = $"document {document.Id.ToString(CultureInfo.InvariantCulture)}; {(inline ? "opens inline" : "download")}; valid {minutes.ToString(CultureInfo.InvariantCulture)} min " +
                          $"until {expiresAt.ToString("u", CultureInfo.InvariantCulture)}",
            }, cancellationToken);
        Count("attachments.link." + ChannelOf(scope));
        return new AttachmentDownloadLink
        {
            Url = url, AbsoluteUrl = string.IsNullOrWhiteSpace(baseUrl) ? null : baseUrl.TrimEnd('/') + url, ExpiresAt = expiresAt,
            FileName = Path.GetFileName(document.Path), MediaType = format.MediaType, SizeBytes = document.SizeBytes, Inline = inline,
        };
    }

    /// <summary>
    /// The original file of an attachment for the caller (reader of its project): read from its source folder. A download (not inline) is audited as
    /// <c>attachment.downloaded</c>; an inline preview (images, PDF) is a read like opening a document.
    /// </summary>
    public async Task<AttachmentFile> OpenAsync(AccessScope scope, long documentId, bool inline, CancellationToken cancellationToken)
    {
        var document = await ResolveAsync(scope, documentId, cancellationToken);
        var file = await OpenDocumentAsync(document, inline, cancellationToken);
        if (!file.Inline) await AuditDownloadAsync(scope.DisplayName, scope.UserId, scope.Channel, document, "session", cancellationToken);
        Count(file.Inline ? "attachments.preview" : "attachments.download.session");
        return file;
    }

    /// <summary>The file of a download link (no other credentials): the token must be valid, unexpired and for the indexed version of the file.</summary>
    public async Task<AttachmentFile> OpenWithTokenAsync(string? token, CancellationToken cancellationToken)
    {
        var claims = string.IsNullOrWhiteSpace(token) ? null : Protector.Unprotect(token);
        if (claims is null) throw new AccessDeniedException("The download link is invalid or has expired.");
        var document = await reader.GetDocumentAsync(claims.DocumentId, includeContent: false, cancellationToken);
        if (document is null || document.ProjectId != claims.ProjectId || document.ContentHash != claims.ContentHash
            || !await projectsDb.Projects.AsNoTracking().AnyAsync(p => p.Id == document.ProjectId && p.Enabled, cancellationToken))
            throw new NotFoundException("The file of the download link is no longer indexed in this version; request a new link.");
        // The user the link was issued to must still be able to read the project (a revoked grant or a disabled account ends every link).
        // Links of trusted local processes (the local CLI and stdio MCP, user "local") have no account to check.
        if (claims.UserId is { } userId && userId != LocalUserId && services.GetService<IAccessScopeResolver>() is { } resolver)
        {
            var identity = new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId)], "attachment-link");
            var user = await resolver.ResolveAsync(new System.Security.Claims.ClaimsPrincipal(identity), cancellationToken);
            if (!user.IsAuthenticated || !user.CanRead(document.ProjectId)) throw new AccessDeniedException("The download link is no longer valid for its user.");
        }
        var file = await OpenDocumentAsync(document, claims.Inline, cancellationToken);
        if (!file.Inline) await AuditDownloadAsync(claims.Actor, claims.UserId, "link", document, "link", cancellationToken);
        Count("attachments.download.link");
        return file;
    }

    private async Task<AttachmentFile> OpenDocumentAsync(DocumentRecord document, bool inline, CancellationToken cancellationToken)
    {
        var format = AttachmentFormats.ForPath(document.Path) ?? throw new NotFoundException("The document is not an attachment.");
        var folder = await projectsDb.SourceFolders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == document.SourceId && f.ProjectId == document.ProjectId, cancellationToken)
                     ?? throw new NotFoundException("The source folder of the attachment no longer exists.");
        // The server's source policy applies to downloads as to indexing (allowed roots, the data directory, remote hosts).
        if (services.GetService<SourcePathPolicy>() is { } policy && policy.CheckFolder(folder) is { } violation)
            throw new AccessDeniedException($"The attachment's folder is not readable on this server: {violation.Summary}");
        var connector = connectors.Where(c => CanHandle(c, folder)).OrderByDescending(c => c.Priority).FirstOrDefault()
                        ?? throw new InvalidOperationException("No source connector can read the attachment's folder.");
        var entry = new SourceEntry(document.Path, document.SizeBytes, document.ModifiedAt, document.ChangeToken, document.Uncommitted);
        Stream stream;
        try
        {
            stream = await connector.OpenReadAsync(folder, entry, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new NotFoundException("The attachment could not be read from its source folder (moved, deleted or changed since it was indexed).");
        }
        long? length = null;
        try { if (stream.CanSeek) length = stream.Length; }
        catch (NotSupportedException) { }
        return new AttachmentFile(stream, Path.GetFileName(document.Path), format.MediaType, length, inline && format.Previewable);
    }

    private async Task AuditDownloadAsync(string actor, string? actorId, string channel, DocumentRecord document, string how, CancellationToken cancellationToken)
    {
        if (services.GetService<IAuditLog>() is not { } audit) return;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = actor, ActorId = actorId, Action = "attachment.downloaded", Channel = channel,
            Target = $"{document.ProjectId}/{document.SourceName}/{document.Path}",
            Details = $"document {document.Id.ToString(CultureInfo.InvariantCulture)}; {how}; {FileSizeLimits.FormatBytes(document.SizeBytes)}",
        }, cancellationToken);
    }

    private async Task<DocumentRecord> ResolveAsync(AccessScope scope, long documentId, CancellationToken cancellationToken)
    {
        var document = documentId > 0 ? await reader.GetDocumentAsync(documentId, includeContent: false, cancellationToken) : null;
        if (document is null || !await projectScope.CanReadEnabledAsync(scope, document.ProjectId, cancellationToken))
            throw new NotFoundException("The document was not found or you do not have access to it.");
        if (!AttachmentFormats.IsAttachmentKind(document.Kind)) throw new NotFoundException("The document is not an attachment.");
        return document;
    }

    private void Count(string name) => services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, name);

    private static string ChannelOf(AccessScope scope) => scope.Channel switch
    {
        "mcp" => "mcp",
        "api" => "api",
        "cli" => "cli",
        _ => "ui",
    };

    private static bool CanHandle(ISourceConnector connector, Core.Projects.SourceFolder folder)
    {
        try { return connector.CanHandle(folder); }
        catch (Exception) { return false; }
    }
}
