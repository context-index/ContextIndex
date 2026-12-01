// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Chat.Rag;

/// <summary>A Markdown block of an answer (a paragraph, a top-level list item, a code block, a table, a quote or a heading).</summary>
public sealed record AnswerBlock(int Index, int Start, int Length, string Kind, string Text);

/// <summary>
/// Source attribution of an answer, computed on the server after (and during) generation. The answer is split into Markdown blocks; every
/// block's origin follows from the citation markers it contains: <c>[P#]</c> (or the older <c>[S#]</c>) of a retrieved project passage →
/// project, <c>[W#]</c> of a web result → web, <c>[M#]</c> of a memory note → memory, <c>[D#]</c> of project data looked up by a read-only tool →
/// project data, several kinds → mixed, none → the model's own knowledge (not verified). A paragraph without markers that states numbers taken
/// from the project data (small models often forget the marker) is attributed to the project data as well. Markers of ids that were not
/// retrieved are invalid: they never count as a source and are flagged. Two conservative inheritance rules avoid noise: a code block or
/// table without markers takes the origin of the cited paragraph that introduces it (ending with a colon), and a short lead-in paragraph
/// ending with a colon takes the origin of the cited block it introduces. Headings and rules have no origin.
/// </summary>
public static partial class AnswerAttribution
{
    public const string KindText = "text";
    public const string KindList = "list";
    public const string KindCode = "code";
    public const string KindTable = "table";
    public const string KindQuote = "quote";
    public const string KindHeading = "heading";

    private const int MaxLeadInLength = 240;

    /// <summary>Splits an answer into Markdown blocks (offsets refer to <paramref name="answer"/>).</summary>
    public static IReadOnlyList<AnswerBlock> Split(string? answer)
    {
        var result = new List<AnswerBlock>();
        if (string.IsNullOrEmpty(answer)) return result;
        var lines = new List<(int Start, int End)>();
        for (int start = 0; start <= answer.Length;)
        {
            var newline = answer.IndexOf('\n', start);
            var end = newline < 0 ? answer.Length : newline;
            lines.Add((start, end));
            if (newline < 0) break;
            start = newline + 1;
        }

        var blocks = new List<(int FirstLine, int LastLine, string Kind)>();
        int? open = null; // index into blocks of the block that is being extended
        var inFence = false;
        var fence = "";
        var blankBefore = false;

        string LineText(int i) => answer.Substring(lines[i].Start, lines[i].End - lines[i].Start).TrimEnd('\r');

        for (var i = 0; i < lines.Count; i++)
        {
            var line = LineText(i);
            if (inFence)
            {
                blocks[open!.Value] = blocks[open.Value] with { LastLine = i };
                var closing = line.TrimStart();
                if (closing.StartsWith(fence, StringComparison.Ordinal) && closing.Trim().Trim(fence[0]).Length == 0)
                {
                    inFence = false;
                    open = null;
                }
                continue;
            }
            var trimmed = line.TrimStart(' ', '\t');
            var indent = Indent(line);
            if (trimmed.Length == 0)
            {
                open = null;
                blankBefore = true;
                continue;
            }
            var wasBlank = blankBefore;
            blankBefore = false;
            if (indent <= 3 && (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal)))
            {
                fence = new string(trimmed[0], trimmed.TakeWhile(c => c == trimmed[0]).Count());
                blocks.Add((i, i, KindCode));
                open = blocks.Count - 1;
                inFence = true;
                continue;
            }
            if (indent <= 3 && Heading().IsMatch(trimmed))
            {
                blocks.Add((i, i, KindHeading));
                open = null;
                continue;
            }
            if (indent <= 3 && Rule().IsMatch(trimmed))
            {
                // "Title\n---": a setext heading underline turns the single-line paragraph above into a heading.
                if (open is { } current && blocks[current].Kind == KindText && blocks[current].FirstLine == blocks[current].LastLine
                    && (trimmed[0] is '-' or '=') && trimmed.Trim().All(c => c == trimmed[0]))
                    blocks[current] = (blocks[current].FirstLine, i, KindHeading);
                else blocks.Add((i, i, KindHeading));
                open = null;
                continue;
            }
            if (indent <= 3 && trimmed[0] == '=' && trimmed.Trim().All(c => c == '=') && open is { } setext && blocks[setext].Kind == KindText)
            {
                blocks[setext] = (blocks[setext].FirstLine, i, KindHeading);
                open = null;
                continue;
            }
            var listItem = indent <= 3 && ListItem().IsMatch(trimmed);
            if (open is { } extending)
            {
                if (listItem && indent < 2)
                {
                    blocks.Add((i, i, KindList));
                    open = blocks.Count - 1;
                }
                else blocks[extending] = blocks[extending] with { LastLine = i };
                continue;
            }
            // A blank line inside a list item: indented continuation lines belong to the item.
            if (wasBlank && indent >= 2 && blocks.Count > 0 && blocks[^1].Kind == KindList)
            {
                blocks[^1] = blocks[^1] with { LastLine = i };
                open = blocks.Count - 1;
                continue;
            }
            var kind = listItem ? KindList
                : indent >= 4 ? KindCode
                : trimmed[0] == '|' ? KindTable
                : trimmed[0] == '>' ? KindQuote
                : KindText;
            blocks.Add((i, i, kind));
            open = blocks.Count - 1;
        }

        foreach (var (first, last, kind) in blocks)
        {
            var start = lines[first].Start;
            var end = lines[last].End;
            while (end > start && answer[end - 1] is '\r' or ' ' or '\t') end--;
            if (kind != KindCode)
                while (start < end && answer[start] is ' ' or '\t') start++;
            result.Add(new AnswerBlock(result.Count, start, end - start, kind, answer[start..end]));
        }
        return result;
    }

    /// <summary>Attribution of an answer against the sources that were given to the model.</summary>
    public static ChatAttribution Analyze(string? answer, IReadOnlyList<ChatEvidence> evidence, IReadOnlyList<ChatWebSource> web,
        bool projectSearch = true, bool webSearch = false, bool noProjectEvidence = false, bool noWebResults = false,
        IReadOnlyList<ChatMemorySource>? memory = null, IReadOnlyList<ChatProjectData>? projectData = null)
    {
        var memoryIds = (memory ?? []).Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var data = projectData ?? [];
        var dataById = data.GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var dataNumbers = data.Count == 0 ? [] : data.SelectMany(d => Numbers(d.Text)).ToHashSet(StringComparer.Ordinal);
        var projectById = evidence.GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var webById = web.GroupBy(w => w.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var blocks = Split(answer);
        var paragraphs = new List<ChatParagraphAttribution>(blocks.Count);
        foreach (var block in blocks)
        {
            if (block.Kind is KindHeading)
            {
                paragraphs.Add(new ChatParagraphAttribution { Index = block.Index, Start = block.Start, Length = block.Length, Kind = block.Kind, Origin = ChatOrigins.None });
                continue;
            }
            var valid = new List<string>();
            var invalid = new List<string>();
            if (block.Kind != KindCode)
            {
                foreach (var id in MarkerIds(block.Text))
                {
                    if (projectById.ContainsKey(id) || webById.ContainsKey(id) || memoryIds.Contains(id) || dataById.ContainsKey(id))
                    {
                        if (!valid.Contains(id, StringComparer.Ordinal)) valid.Add(id);
                    }
                    else if (!invalid.Contains(id, StringComparer.Ordinal)) invalid.Add(id);
                }
            }
            var projects = valid.Where(projectById.ContainsKey).Select(id => projectById[id].ProjectId).Distinct(StringComparer.Ordinal).ToList();
            var domains = valid.Where(webById.ContainsKey).Select(id => webById[id].Domain).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var usesMemory = valid.Any(memoryIds.Contains);
            var usesData = valid.Any(dataById.ContainsKey);
            var inferred = false;
            if (valid.Count == 0 && invalid.Count == 0 && dataNumbers.Count > 0 && block.Kind is not KindCode
                && Numbers(ListMarker().Replace(block.Text, "")).Any(dataNumbers.Contains))
                usesData = inferred = true;
            var dataProjects = valid.Where(dataById.ContainsKey).Select(id => dataById[id].ProjectId).OfType<string>();
            paragraphs.Add(new ChatParagraphAttribution
            {
                Index = block.Index, Start = block.Start, Length = block.Length, Kind = block.Kind,
                Origin = OriginOf(projects.Count > 0, domains.Count > 0, usesMemory, usesData),
                Citations = valid, InvalidCitations = invalid, Projects = projects.Concat(dataProjects).Distinct(StringComparer.Ordinal).ToList(), Domains = domains,
                Memory = usesMemory, ProjectData = usesData, Inherited = inferred,
            });
        }

        // Code blocks and tables introduced by a cited paragraph ("... as shown in [P1]:").
        for (var i = 1; i < paragraphs.Count; i++)
        {
            var current = paragraphs[i];
            if (current.Kind is not (KindCode or KindTable) || current.Citations.Count > 0) continue;
            var previous = paragraphs[i - 1];
            if (previous.Citations.Count == 0 || !EndsWithColon(blocks[i - 1].Text)) continue;
            paragraphs[i] = Inherit(current, previous);
        }
        // Short lead-ins ("The order is closed in two steps:") take the origin of the cited block they introduce.
        for (var i = paragraphs.Count - 2; i >= 0; i--)
        {
            var current = paragraphs[i];
            if (current.Kind != KindText || current.Citations.Count > 0 || current.InvalidCitations.Count > 0) continue;
            if (blocks[i].Length > MaxLeadInLength || !EndsWithColon(blocks[i].Text)) continue;
            var next = paragraphs[i + 1];
            if (next.Origin is ChatOrigins.Model or ChatOrigins.None) continue;
            paragraphs[i] = Inherit(current, next);
        }

        var origins = paragraphs.Select(p => p.Origin).Where(o => o != ChatOrigins.None).Distinct(StringComparer.Ordinal).ToList();
        var overall = origins.Count switch
        {
            0 => string.IsNullOrWhiteSpace(answer) ? ChatOrigins.None : ChatOrigins.Model,
            1 => origins[0],
            _ => ChatOrigins.Mixed,
        };
        var projectNames = evidence.Where(e => !string.IsNullOrWhiteSpace(e.ProjectName)).Select(e => (e.ProjectId, Name: e.ProjectName!))
            .Concat(data.Where(d => d.ProjectId is not null && !string.IsNullOrWhiteSpace(d.ProjectName)).Select(d => (ProjectId: d.ProjectId!, Name: d.ProjectName!)))
            .GroupBy(e => e.ProjectId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Name, StringComparer.Ordinal);
        return new ChatAttribution
        {
            Origin = overall,
            Paragraphs = paragraphs,
            Projects = paragraphs.SelectMany(p => p.Projects).Distinct(StringComparer.Ordinal)
                .Select(id => new ChatOriginProject(id, projectNames.GetValueOrDefault(id, id))).ToList(),
            Domains = paragraphs.SelectMany(p => p.Domains).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Memory = paragraphs.Any(p => p.Memory),
            ProjectData = paragraphs.Any(p => p.ProjectData),
            ModelKnowledge = paragraphs.Any(p => p.Origin == ChatOrigins.Model),
            ProjectSearch = projectSearch,
            WebSearch = webSearch,
            NoProjectEvidence = noProjectEvidence,
            NoWebResults = noWebResults,
        };
    }

    /// <summary>Upper-case ids of all citation markers outside inline code, in order of appearance (duplicates kept).</summary>
    public static IEnumerable<string> MarkerIds(string text)
    {
        var withoutCode = InlineCode().Replace(text, "");
        foreach (Match marker in CitationValidator.Marker().Matches(withoutCode))
            foreach (Match id in CitationValidator.Id().Matches(marker.Value))
                yield return id.Value.ToUpperInvariant();
    }

    private static ChatParagraphAttribution Inherit(ChatParagraphAttribution target, ChatParagraphAttribution source) => target with
    {
        Origin = source.Origin, Projects = source.Projects, Domains = source.Domains, Memory = source.Memory, ProjectData = source.ProjectData, Inherited = true,
    };

    private static string OriginOf(bool project, bool web, bool memory, bool data = false) =>
        ((project ? 1 : 0) + (web ? 1 : 0) + (memory ? 1 : 0) + (data ? 1 : 0)) switch
        {
            0 => ChatOrigins.Model,
            > 1 => ChatOrigins.Mixed,
            _ => project ? ChatOrigins.Project : web ? ChatOrigins.Web : memory ? ChatOrigins.Memory : ChatOrigins.Data,
        };

    /// <summary>Numbers of a text without grouping separators ("1,204" and "1.204" become "1204").</summary>
    internal static IEnumerable<string> Numbers(string text) =>
        NumberPattern().Matches(text).Select(m => new string(m.Value.Where(char.IsDigit).ToArray())).Where(n => n.Length > 0 && n != "0");

    private static bool EndsWithColon(string text) => CitationValidator.Marker().Replace(text, "").TrimEnd().TrimEnd('*', '_').EndsWith(':');

    private static int Indent(string line)
    {
        var width = 0;
        foreach (var c in line)
        {
            if (c == ' ') width++;
            else if (c == '\t') width += 4;
            else break;
        }
        return width;
    }

    [GeneratedRegex(@"^#{1,6}(?:\s|$)", RegexOptions.CultureInvariant)]
    private static partial Regex Heading();

    [GeneratedRegex(@"^(?:(?:\*\s*){3,}|(?:-\s*){3,}|(?:_\s*){3,})$", RegexOptions.CultureInvariant)]
    private static partial Regex Rule();

    [GeneratedRegex(@"^(?:[-*+]|\d{1,9}[.)])(?:\s+|$)", RegexOptions.CultureInvariant)]
    private static partial Regex ListItem();

    [GeneratedRegex(@"`[^`\n]*`", RegexOptions.CultureInvariant)]
    private static partial Regex InlineCode();

    [GeneratedRegex(@"(?<![\w.,])\d{1,3}(?:[,.'\u00A0\u202F]\d{3})+(?!\w)|(?<![\w.,])\d+(?!\w|[.,]\d)", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"^\s*(?:[-*+]|\d{1,9}[.)])\s+", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex ListMarker();
}
