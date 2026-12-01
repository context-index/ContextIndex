// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.Knowledge;

/// <summary>
/// An attachment (PDF, Word, PowerPoint, Excel file or image) as search results, chat sources and documents show it: what it is, where the passage
/// is in it, and the URLs that open or download it with the caller's own session or API key (<see cref="DownloadUrl"/>, <see cref="PreviewUrl"/>).
/// A short-lived link that needs no credentials is issued separately (<c>POST /api/v1/documents/{id}/download-link</c>, MCP <c>get_document</c>).
/// </summary>
public sealed record AttachmentInfo
{
    public required long DocumentId { get; init; }
    public required string ProjectId { get; init; }
    public required string Source { get; init; }
    /// <summary>Path relative to the source folder.</summary>
    public required string Path { get; init; }
    public required string FileName { get; init; }
    /// <summary><c>pdf</c>, <c>docx</c>, <c>pptx</c>, <c>xlsx</c>, <c>png</c>, <c>jpeg</c>, <c>gif</c>, <c>webp</c> or <c>bmp</c>.</summary>
    public required string Format { get; init; }
    /// <summary><c>pdf</c>, <c>word</c>, <c>powerpoint</c>, <c>excel</c> or <c>image</c>.</summary>
    public required string Type { get; init; }
    public required string MediaType { get; init; }
    public long SizeBytes { get; init; }
    /// <summary>The title in the file's metadata (or its first heading or slide title), if any.</summary>
    public string? Title { get; init; }
    /// <summary>Pages, slides or sheets.</summary>
    public int? Parts { get; init; }
    /// <summary><c>page</c>, <c>slide</c>, <c>sheet</c>, or null.</summary>
    public string? PartKind { get; init; }
    /// <summary>Image width and height in pixels.</summary>
    public int? Width { get; init; }
    public int? Height { get; init; }
    /// <summary>The part of the passage (page, slide, sheet), or null.</summary>
    public AttachmentAnchorInfo? Anchor { get; init; }
    /// <summary>True for images and PDF files: the browser shows them inline (<see cref="PreviewUrl"/>).</summary>
    public bool Previewable { get; init; }
    /// <summary>Downloads the original file (session or API key; reader of the project).</summary>
    public string DownloadUrl => $"/api/v1/documents/{DocumentId}/file";
    /// <summary>Opens the original file inline (images; PDF files at the passage's page), or null when the format is not previewable.</summary>
    public string? PreviewUrl => Previewable ? $"/api/v1/documents/{DocumentId}/file?inline=true" + (Anchor is { Kind: "page" } a ? "#" + a.Fragment : "") : null;
}

/// <summary>A page, slide or sheet of an attachment.</summary>
/// <param name="Kind"><c>page</c>, <c>slide</c> or <c>sheet</c>.</param>
/// <param name="Number">1-based page or slide number, or the sheet's position.</param>
/// <param name="Name">Sheet name or slide title.</param>
/// <param name="Label">The heading path of the part's passages: <c>Page 3</c>, <c>Slide 4 › Title</c>, <c>Sheet Revenue</c>.</param>
/// <param name="Fragment">URL fragment: <c>page=3</c> (browser PDF viewers open the page), <c>slide=4</c>, <c>sheet=2</c>.</param>
public sealed record AttachmentAnchorInfo(string Kind, int Number, string? Name, string Label, string Fragment);

/// <summary>A passage's reference to an attachment: an image it shows (Markdown <c>![alt](diagram.png)</c>, HTML <c>&lt;img&gt;</c>) or a file it links.</summary>
public sealed record AttachmentReference
{
    /// <summary><c>embeds</c> (an image shown in the text) or <c>links_to</c> (a linked file).</summary>
    public required string Kind { get; init; }
    /// <summary>The referenced path relative to the source folder (lower case, as in the attachment's key).</summary>
    public required string Path { get; init; }
    /// <summary>The alt text of the image or the text of the link.</summary>
    public string? Text { get; init; }
    public string? Title { get; init; }
    /// <summary>The line of the reference in the referencing document.</summary>
    public int Line { get; init; }
    /// <summary>The link's fragment (<c>page=3</c>), if any.</summary>
    public string? Fragment { get; init; }
    /// <summary>The indexed attachment, or null when the file is not indexed (missing, its type turned off, outside the indexed folders).</summary>
    public AttachmentInfo? Attachment { get; init; }
}

/// <summary>A page, slide or sheet of an attachment with the lines of its text in the indexed document.</summary>
public sealed record AttachmentPartInfo(AttachmentAnchorInfo Anchor, string Title, int StartLine, int EndLine);

/// <summary>A document that shows or links an attachment.</summary>
public sealed record AttachmentReferrer(long DocumentId, string ProjectId, string Source, string Path, int Line, string Kind, string? Text);

/// <summary>Everything known about an attachment (<c>GET /api/v1/documents/{id}/attachment</c>).</summary>
public sealed record AttachmentDetails
{
    public required DocumentSummary Document { get; init; }
    public required AttachmentInfo Attachment { get; init; }
    /// <summary>Its pages, slides or sheets (at most 1,000).</summary>
    public IReadOnlyList<AttachmentPartInfo> Parts { get; init; } = [];
    /// <summary>Documents that show or link it, with the alt texts and link texts they use (at most 200).</summary>
    public IReadOnlyList<AttachmentReferrer> ReferencedBy { get; init; } = [];
    /// <summary>Metadata of the file (author, subject, PDF version, sheet names, ...).</summary>
    public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// A short-lived link that downloads (or opens) one attachment without other credentials. Issued for one user and one version of the file,
/// valid until <see cref="ExpiresAt"/> (settings, "Attachments": 1-60 minutes, default 10); every link issued is audited.
/// </summary>
public sealed record AttachmentDownloadLink
{
    /// <summary>The link relative to the server (<c>/api/v1/attachments/download?token=…</c>).</summary>
    public required string Url { get; init; }
    /// <summary>The absolute link when the server's address is known (the request, or <c>ContextIndex:PublicBaseUrl</c>).</summary>
    public string? AbsoluteUrl { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public required string FileName { get; init; }
    public required string MediaType { get; init; }
    public long SizeBytes { get; init; }
    /// <summary>True when the link opens the file in the browser (images, PDF) instead of downloading it.</summary>
    public bool Inline { get; init; }
}

/// <summary>The bytes of an attachment for a download (the caller disposes <see cref="Content"/>).</summary>
public sealed record AttachmentFile(Stream Content, string FileName, string MediaType, long? Length, bool Inline) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Content.DisposeAsync();
}
