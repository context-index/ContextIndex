// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;

namespace ContextIndex.Modules.Knowledge;

public static class CitationFormatter
{
    public static string PassageId(int number) => "P" + number.ToString(CultureInfo.InvariantCulture);

    public static string Location(string project, string source, string path, int start, int end) =>
        $"{project}/{source}/{path}:{start}-{end}";

    public static string DashboardPath(long documentId, int? line) =>
        line is > 0 ? $"/documents/{documentId}?line={line}" : $"/documents/{documentId}";

    public static string EscapePath(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    public static bool IsRelativePath(string path) => path.Length > 0 && !path.Contains('\\') && !path.Contains(':') &&
        !path.Any(char.IsControl) && path.Split('/').All(part => part.Length > 0 && part is not ("." or ".."));

    public static string ResourceUri(SourceCitation cite) =>
        $"contextindex://project/{Uri.EscapeDataString(cite.ProjectId)}/file/{EscapePath(cite.Source + "/" + cite.Path)}#L{cite.StartLine}-L{cite.EndLine}";

    public static SourceCitation WithLinks(SourceCitation citation)
    {
        var resource = ResourceUri(citation);
        var target = citation.LocalUri is { } local ? $"{local}#L{citation.StartLine}" : citation.DashboardUrl ?? resource;
        return citation with
        {
            ResourceUri = resource,
            Markdown = Markdown(citation.RepositoryRelativePath ?? citation.Path, citation.StartLine, target),
        };
    }

    public static string Markdown(string path, int line, string uri)
    {
        var label = path.Replace("\\", "\\\\").Replace("[", "\\[").Replace("]", "\\]");
        return $"[{label}:{line}]({uri.Replace("(", "%28").Replace(")", "%29")})";
    }
}
