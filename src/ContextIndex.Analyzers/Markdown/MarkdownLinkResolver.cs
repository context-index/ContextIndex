// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;

namespace ContextIndex.Analyzers.Markdown;

/// <summary>Outcome of resolving a documentation link.</summary>
internal enum LinkResolution
{
    /// <summary>External, anchor-only, unsupported or empty link.</summary>
    Ignored,
    /// <summary>Resolved to a path relative to the source folder root.</summary>
    Resolved,
    /// <summary>The relative path climbs above the source folder root.</summary>
    EscapesRoot,
}

/// <summary>
/// Resolves relative links of a documentation file to source-root-relative paths.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Links with a URI scheme (<c>http:</c>, <c>https:</c>, <c>mailto:</c>, <c>ftp:</c>, <c>data:</c>, <c>file:</c>, drive letters, ...),
/// protocol-relative links (<c>//host</c>) and anchor-only links (<c>#section</c>) are ignored.</item>
/// <item>Links starting with <c>/</c> are resolved against the source folder root (the convention of most static site generators).</item>
/// <item><c>#anchor</c> and <c>?query</c> are stripped, percent-encoding is decoded and <c>\</c> is treated as <c>/</c>.</item>
/// <item>Only targets with a linkable extension (<see cref="LinkableExtensions"/>) are resolved, and with <c>allowAttachments</c> also attachments
/// (PDF, Office files, images: <see cref="ContextIndex.Core.Indexing.AttachmentFormats"/>).</item>
/// </list>
/// </remarks>
internal static partial class MarkdownLinkResolver
{
    public static readonly IReadOnlySet<string> LinkableExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    { ".md", ".markdown", ".txt", ".html", ".htm", ".mmd", ".sql", ".cs", ".dart" };

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.\-]*:", RegexOptions.CultureInvariant)]
    private static partial Regex SchemeRegex();

    public static LinkResolution Resolve(string currentRelativePath, string? url, out string resolvedPath, out string? anchor) =>
        Resolve(currentRelativePath, url, allowAttachments: false, out resolvedPath, out anchor);

    public static LinkResolution Resolve(string currentRelativePath, string? url, bool allowAttachments, out string resolvedPath, out string? anchor)
    {
        resolvedPath = "";
        anchor = null;
        if (string.IsNullOrWhiteSpace(url)) return LinkResolution.Ignored;
        var target = url.Trim();
        if (target.Length >= 2 && target[0] == '<' && target[^1] == '>') target = target[1..^1].Trim();
        if (target.Length == 0 || target[0] == '#' || target.StartsWith("//", StringComparison.Ordinal) || target.StartsWith(@"\\", StringComparison.Ordinal))
            return LinkResolution.Ignored;
        if (SchemeRegex().IsMatch(target)) return LinkResolution.Ignored;

        var hash = target.IndexOf('#', StringComparison.Ordinal);
        if (hash >= 0)
        {
            var fragment = Decode(target[(hash + 1)..]).Trim();
            anchor = fragment.Length > 0 ? fragment : null;
            target = target[..hash];
        }
        var query = target.IndexOf('?', StringComparison.Ordinal);
        if (query >= 0) target = target[..query];
        target = Decode(target).Replace('\\', '/').Trim();
        if (target.Length == 0) return LinkResolution.Ignored;
        var extension = System.IO.Path.GetExtension(target);
        if (!LinkableExtensions.Contains(extension) && !(allowAttachments && ContextIndex.Core.Indexing.AttachmentFormats.ForPath(extension) is not null))
            return LinkResolution.Ignored;

        var segments = new List<string>();
        if (target[0] != '/')
        {
            var current = currentRelativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            segments.AddRange(current.Take(Math.Max(0, current.Length - 1)).Where(s => s != "."));
        }
        foreach (var part in target.Split('/'))
        {
            if (part.Length == 0 || part == ".") continue;
            if (part == "..")
            {
                if (segments.Count == 0) return LinkResolution.EscapesRoot;
                segments.RemoveAt(segments.Count - 1);
                continue;
            }
            segments.Add(part);
        }
        if (segments.Count == 0) return LinkResolution.Ignored;
        resolvedPath = string.Join('/', segments);
        return LinkResolution.Resolved;
    }

    private static string Decode(string value)
    {
        if (!value.Contains('%', StringComparison.Ordinal)) return value;
        try
        {
            return Uri.UnescapeDataString(value);
        }
        catch (UriFormatException)
        {
            return value;
        }
    }
}
