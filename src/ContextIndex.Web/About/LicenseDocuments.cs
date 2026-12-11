// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.About;

/// <summary>
/// The license of this build for the in-app license page (<c>/license</c>): the repository's <c>LICENSE.md</c> (CISAL 1.1) and
/// <c>THIRD-PARTY-NOTICES.md</c>, embedded at compile time like the release notes (<c>ContextIndex.Web.csproj</c>), so the page works
/// offline and in every published, self-contained and container build. The texts stay English (the English text is the binding one).
/// </summary>
public sealed partial class LicenseDocuments
{
    public const string LicenseResource = "ContextIndex.Web.LICENSE.md";
    public const string NoticesResource = "ContextIndex.Web.THIRD-PARTY-NOTICES.md";

    // Both files are compiled into the build (trusted, about 35 kB): never cut off like untrusted Markdown.
    private const int MaxCharacters = 1_000_000;

    internal LicenseDocuments(string? license, string? notices)
    {
        Available = !string.IsNullOrWhiteSpace(license);
        HasNotices = !string.IsNullOrWhiteSpace(notices);
        // The license's own title ("# ContextIndex Source Available License (CISAL) 1.1") becomes a heading below the page's section.
        LicenseHtml = (MarkupString)SafeMarkdown.ToHtml(license, headingOffset: 2, maxCharacters: MaxCharacters);
        // The notices' title repeats the section heading of the page: left out.
        NoticesHtml = (MarkupString)SafeMarkdown.ToHtml(HasNotices ? LeadingTitle().Replace(notices!, "", 1) : null, headingOffset: 2,
            maxCharacters: MaxCharacters);
    }

    /// <summary>The documents of the running build (the embedded resources).</summary>
    public static LicenseDocuments FromEmbeddedResources(ILogger? logger = null)
    {
        var documents = new LicenseDocuments(ReadEmbedded(LicenseResource), ReadEmbedded(NoticesResource));
        if (!documents.Available) logger?.LogWarning("The license is not embedded in this build ({Resource})", LicenseResource);
        if (!documents.HasNotices) logger?.LogWarning("The third-party notices are not embedded in this build ({Resource})", NoticesResource);
        return documents;
    }

    internal static string? ReadEmbedded(string resource)
    {
        using var stream = typeof(LicenseDocuments).Assembly.GetManifestResourceStream(resource);
        if (stream is null) return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>False when the build has no embedded license (the page says where to find it).</summary>
    public bool Available { get; }

    public bool HasNotices { get; }

    /// <summary>The license as safe HTML (<see cref="SafeMarkdown"/>), headings from h3.</summary>
    public MarkupString LicenseHtml { get; }

    /// <summary>The third-party notices as safe HTML without their title, headings from h3.</summary>
    public MarkupString NoticesHtml { get; }

    [GeneratedRegex(@"\A(?:<!-- [^\r\n]* -->\r?\n)*\s*#[ \t]+[^\r\n]*\r?\n")]
    private static partial Regex LeadingTitle();
}
