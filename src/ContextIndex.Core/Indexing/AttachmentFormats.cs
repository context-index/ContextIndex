// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Settings;

namespace ContextIndex.Core.Indexing;

/// <summary>
/// A binary file format indexed as an attachment (docs: "Attachments"): its id (the document kind of images is <c>image</c>), the settings type
/// that enables it and limits its size, its media type and what its parts are (pages, slides, sheets).
/// </summary>
/// <param name="Id">Format id: <c>pdf</c>, <c>docx</c>, <c>pptx</c>, <c>xlsx</c>, <c>png</c>, <c>jpeg</c>, <c>gif</c>, <c>webp</c>, <c>bmp</c>.</param>
/// <param name="Type">Settings type: <c>pdf</c>, <c>word</c>, <c>powerpoint</c>, <c>excel</c> or <c>image</c> (<see cref="AttachmentTypes"/>).</param>
/// <param name="DocumentKind">The indexed document's kind (search filter): the format id, <c>image</c> for every image format.</param>
/// <param name="MediaType">The media type of downloads.</param>
/// <param name="Extensions">Lowercase extensions with the dot.</param>
/// <param name="PartKind"><c>page</c>, <c>slide</c>, <c>sheet</c>, or null (Word documents flow; images have no parts).</param>
/// <param name="Previewable">Shown inline in the browser (images and PDF); other formats are offered as a download only.</param>
public sealed record AttachmentFormat(string Id, string Type, string DocumentKind, string MediaType, IReadOnlyList<string> Extensions, string? PartKind,
    bool Previewable)
{
    public bool IsImage => Type == AttachmentTypes.Image;
}

/// <summary>The settings types of attachments (each can be turned off and has its own maximum size).</summary>
public static class AttachmentTypes
{
    public const string Pdf = "pdf";
    public const string Word = "word";
    public const string PowerPoint = "powerpoint";
    public const string Excel = "excel";
    public const string Image = "image";

    public static IReadOnlyList<string> All { get; } = [Pdf, Word, PowerPoint, Excel, Image];
}

/// <summary>The attachment formats and their settings (<see cref="SystemSettings.AttachmentsEnabled"/> and the per-type settings).</summary>
public static class AttachmentFormats
{
    public const string ImageKind = "image";

    public static IReadOnlyList<AttachmentFormat> All { get; } =
    [
        new("pdf", AttachmentTypes.Pdf, "pdf", "application/pdf", [".pdf"], "page", true),
        new("docx", AttachmentTypes.Word, "docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", [".docx"], null, false),
        new("pptx", AttachmentTypes.PowerPoint, "pptx", "application/vnd.openxmlformats-officedocument.presentationml.presentation", [".pptx"], "slide", false),
        new("xlsx", AttachmentTypes.Excel, "xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", [".xlsx"], "sheet", false),
        new("png", AttachmentTypes.Image, ImageKind, "image/png", [".png"], null, true),
        new("jpeg", AttachmentTypes.Image, ImageKind, "image/jpeg", [".jpg", ".jpeg"], null, true),
        new("gif", AttachmentTypes.Image, ImageKind, "image/gif", [".gif"], null, true),
        new("webp", AttachmentTypes.Image, ImageKind, "image/webp", [".webp"], null, true),
        new("bmp", AttachmentTypes.Image, ImageKind, "image/bmp", [".bmp"], null, true),
    ];

    private static readonly Dictionary<string, AttachmentFormat> ByExtension =
        All.SelectMany(f => f.Extensions.Select(e => (e, f))).ToDictionary(p => p.e, p => p.f, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, AttachmentFormat> ById = All.ToDictionary(f => f.Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>The document kinds of attachments (<c>pdf</c>, <c>docx</c>, <c>pptx</c>, <c>xlsx</c>, <c>image</c>).</summary>
    public static IReadOnlySet<string> DocumentKinds { get; } = new HashSet<string>(All.Select(f => f.DocumentKind), StringComparer.Ordinal);

    /// <summary>Every attachment extension (lowercase, with the dot).</summary>
    public static IReadOnlyCollection<string> Extensions => ByExtension.Keys;

    /// <summary>The format of a path or extension (<c>.pdf</c>, <c>docs/guide.PDF</c>), or null.</summary>
    public static AttachmentFormat? ForPath(string? pathOrExtension)
    {
        if (string.IsNullOrEmpty(pathOrExtension)) return null;
        var extension = pathOrExtension.StartsWith('.') && pathOrExtension.IndexOfAny(['/', '\\']) < 0 ? pathOrExtension : Path.GetExtension(pathOrExtension);
        return ByExtension.GetValueOrDefault(extension);
    }

    public static AttachmentFormat? ForId(string? id) => id is null ? null : ById.GetValueOrDefault(id);

    public static bool IsAttachmentKind(string? documentKind) => documentKind is not null && DocumentKinds.Contains(documentKind);

    /// <summary>The media type of a path's attachment format, else <c>application/octet-stream</c>.</summary>
    public static string MediaTypeFor(string path) => ForPath(path)?.MediaType ?? "application/octet-stream";

    /// <summary>True when attachments of the type are indexed (attachments on and the type on).</summary>
    public static bool IsEnabled(SystemSettings settings, string type) => settings.AttachmentsEnabled && type switch
    {
        AttachmentTypes.Pdf => settings.AttachmentPdfEnabled,
        AttachmentTypes.Word => settings.AttachmentWordEnabled,
        AttachmentTypes.PowerPoint => settings.AttachmentPowerPointEnabled,
        AttachmentTypes.Excel => settings.AttachmentExcelEnabled,
        AttachmentTypes.Image => settings.AttachmentImagesEnabled,
        _ => false,
    };

    /// <summary>The maximum size of the type in MB.</summary>
    public static int MaxMb(SystemSettings settings, string type) => type switch
    {
        AttachmentTypes.Pdf => settings.AttachmentPdfMaxMb,
        AttachmentTypes.Word => settings.AttachmentWordMaxMb,
        AttachmentTypes.PowerPoint => settings.AttachmentPowerPointMaxMb,
        AttachmentTypes.Excel => settings.AttachmentExcelMaxMb,
        AttachmentTypes.Image => settings.AttachmentImageMaxMb,
        _ => 0,
    };

    public static long MaxBytes(SystemSettings settings, string type) => MaxMb(settings, type) * 1024L * 1024;

    /// <summary>The extensions of the enabled types (added to the indexed extensions of documentation and mixed folders).</summary>
    public static IReadOnlyList<string> EnabledExtensions(SystemSettings settings) =>
        All.Where(f => IsEnabled(settings, f.Type)).SelectMany(f => f.Extensions).ToList();

    /// <summary>Smallest and largest maximum size of a type (MB): 1 MB to 4 GB, the ceiling of every file.</summary>
    public const int MinMb = 1, MaxMbCeiling = 4096;
    public const int MinTimeoutSeconds = 10, MaxTimeoutSeconds = 1800;
    public const int MinLinkMinutes = 1, MaxLinkMinutes = 60;
}
