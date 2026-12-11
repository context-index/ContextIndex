// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace ContextIndex.Analyzers.Markdown;

/// <summary>Converts Markdig inline trees to plain text.</summary>
internal static class MarkdownInlines
{
    /// <summary>
    /// Plain text of an inline container. Soft/hard line breaks and <c>&lt;br&gt;</c> become <c>\n</c>.
    /// With <paramref name="keepCodeMarkers"/> code spans keep their backticks (used to recognize quoted names).
    /// </summary>
    public static string ToText(Inline? inline, bool keepCodeMarkers = false)
    {
        var sb = new StringBuilder();
        Append(inline, sb, keepCodeMarkers);
        return sb.ToString();
    }

    /// <summary>Plain text of a table cell (multiple paragraphs are separated by <c>\n</c>).</summary>
    public static string CellText(TableCell cell) =>
        string.Join('\n', cell.Descendants<ParagraphBlock>().Select(p => ToText(p.Inline))).Trim();

    private static void Append(Inline? inline, StringBuilder sb, bool keepCodeMarkers)
    {
        switch (inline)
        {
            case null:
                return;
            case LiteralInline literal:
                sb.Append(literal.Content.ToString());
                break;
            case CodeInline code:
                if (keepCodeMarkers) sb.Append('`').Append(code.Content).Append('`');
                else sb.Append(code.Content);
                break;
            case LineBreakInline:
                sb.Append('\n');
                break;
            case HtmlEntityInline entity:
                sb.Append(entity.Transcoded.ToString());
                break;
            case AutolinkInline autolink:
                sb.Append(autolink.Url);
                break;
            case HtmlInline html:
                if (html.Tag.StartsWith("<br", StringComparison.OrdinalIgnoreCase)) sb.Append('\n');
                break;
            case ContainerInline container:
                foreach (var child in container) Append(child, sb, keepCodeMarkers);
                break;
        }
    }
}
