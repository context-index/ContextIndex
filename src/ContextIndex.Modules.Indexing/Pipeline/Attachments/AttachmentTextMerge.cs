// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.Indexing.Pipeline.Attachments;

/// <summary>
/// Appends the text of <see cref="IAttachmentTextContributor"/>s (text recognition plugins) to an attachment's analysis: one part per page (PDF) or
/// one for the image, after the attachment's own text, with the header line and heading path <c>Page 3 · Recognized text</c> (the page anchor
/// stays parseable) or <c>Recognized text</c>, its own chunks, a section and a part entity (<c>attachment_part</c>, fragment <c>page=3;ocr</c>).
/// The attachment's character limit applies to the combined text.
/// </summary>
internal static class AttachmentTextMerge
{
    private const int MaxRegions = 10_000;

    public static BinaryDocumentAnalysis Append(BinaryDocumentAnalysis primary, IReadOnlyList<AttachmentTextContribution> contributions, string attachmentKey,
        int maxCharacters, int chunkTarget, int chunkMax)
    {
        var regions = contributions.SelectMany(c => c.Regions.Select(r => (c.Kind, Region: r))).Where(r => !string.IsNullOrWhiteSpace(r.Region.Text)).Take(MaxRegions).ToList();
        if (regions.Count == 0) return primary;
        var lines = TextUtilities.SplitLines(primary.Text).ToList();
        if (lines.Count == 1 && lines[0].Length == 0) lines.Clear();
        var characters = (long)primary.Text.Length;
        var segments = new List<ChunkSegment>();
        var analysis = primary.Analysis;
        var limited = false;
        foreach (var group in regions.GroupBy(r => (r.Region.Page, r.Kind)).OrderBy(g => g.Key.Page ?? 0))
        {
            var label = group.Key.Kind == "ocr" ? "Recognized text" : "Text (" + group.Key.Kind + ")";
            var heading = group.Key.Page is { } page ? new AttachmentAnchor(AttachmentAnchor.Page, page).ToHeadingPath() + " · " + label : label;
            if (lines.Count > 0) lines.Add("");
            var start = lines.Count + 1;
            lines.Add(heading);
            var first = true;
            foreach (var (_, region) in group)
            {
                var text = region.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
                if (characters + text.Length > maxCharacters) { limited = true; break; }
                characters += text.Length + 2;
                lines.Add("");
                var from = lines.Count + 1;
                lines.AddRange(text.Split('\n'));
                segments.Add(new ChunkSegment(first ? start : from, lines.Count, heading, StartsNewChunk: first));
                first = false;
            }
            if (first) segments.Add(new ChunkSegment(start, start, heading, StartsNewChunk: true));
            analysis.Sections.Add(new ExtractedSection(null, heading, 1, start, lines.Count));
            var fragment = (group.Key.Page is { } p ? "page=" + p.ToString(CultureInfo.InvariantCulture) + ";" : "") + group.Key.Kind;
            analysis.Entities.Add(new ExtractedEntity
            {
                Key = EntityKey.AttachmentPart(attachmentKey, fragment), Kind = EntityKinds.AttachmentPart, Name = heading, ContainerKey = attachmentKey,
                StartLine = start, EndLine = lines.Count, Certainty = Certainty.Inferred,
                Properties = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["anchor"] = fragment, ["partKind"] = group.Key.Page is null ? "image" : AttachmentAnchor.Page, ["textKind"] = group.Key.Kind,
                    ["regions"] = group.Count().ToString(CultureInfo.InvariantCulture),
                },
            });
            if (limited) break;
        }
        var added = ChunkBuilder.Build(lines, segments, chunkTarget, chunkMax);
        analysis.Chunks = [.. analysis.Chunks ?? [], .. added];
        if (limited)
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                "Recognized text beyond the attachment's text limit was not indexed.", null) { Reason = Core.Indexing.FileLimitReasons.Analyzer });
        return new BinaryDocumentAnalysis { Analysis = analysis, Text = string.Join('\n', lines) };
    }
}
