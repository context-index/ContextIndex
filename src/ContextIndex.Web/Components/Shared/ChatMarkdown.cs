// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace ContextIndex.Web.Components.Shared;

/// <summary>Localized texts that the rendered answer contains.</summary>
public sealed record ChatMarkdownLabels(string Copy, string Copied, string CopyCode, string Source, string UnverifiedCitation);

/// <summary>
/// Renders model answers (untrusted text) as safe HTML: raw HTML is never passed through (it is shown as text), links and images become plain
/// text (a generated link could leak data or point anywhere), fenced code gets server-side syntax highlighting and a copy button, and citation
/// markers ([S1], [S2, S3]) become links to the message's verified sources - or flagged "unverified" chips when the id was not among the
/// retrieved evidence. Every block of text carries the direction of its own words (<c>dir</c>, <see cref="TextDirection"/>), whatever the
/// interface's direction. Only elements produced by Markdig and this renderer can appear in the output.
/// </summary>
public static partial class ChatMarkdown
{
    public const int MaxInputCharacters = 100_000;

    /// <summary>A citation marker: [S1], [S2, S3].</summary>
    internal const string CitationPattern = @"\[\s*[PSWMD]\d{1,3}(?:\s*[,;]\s*[PSWMD]\d{1,3})*\s*\]";

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UsePipeTables()
        .UseEmphasisExtras()
        .UseTaskLists()
        .Build();

    /// <param name="markdown">The answer.</param>
    /// <param name="anchorPrefix">
    /// Target of the source links without the id: the page path plus the fragment prefix (<c>/chat/{conversation}#src-{message}-</c>). The path is
    /// needed because the document's base URL is the application root (a bare fragment would navigate there).
    /// </param>
    /// <param name="sources">Valid source ids with their location (for accessible names).</param>
    public static string ToHtml(string? markdown, string anchorPrefix, IReadOnlyDictionary<string, string> sources, ChatMarkdownLabels labels)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return "";
        var text = markdown.Length > MaxInputCharacters ? markdown[..MaxInputCharacters] : markdown;
        var document = Markdown.Parse(text, Pipeline);
        foreach (var node in document.Descendants().ToList())
        {
            switch (node)
            {
                case HeadingBlock heading:
                    heading.Level = Math.Min(6, heading.Level + 2);
                    break;
                case LinkInline { IsImage: true } image:
                    Replace(image, new LiteralInline(Plain(image)));
                    break;
                case LinkInline link:
                    var label = Plain(link);
                    Replace(link, new LiteralInline(string.IsNullOrEmpty(link.Url) || label == link.Url ? label : $"{label} ({link.Url})"));
                    break;
                case AutolinkInline autolink:
                    Replace(autolink, new LiteralInline(autolink.Url));
                    break;
            }
        }
        SetDirections(document);
        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        var existing = renderer.ObjectRenderers.FindExact<CodeBlockRenderer>();
        if (existing is not null) renderer.ObjectRenderers.Remove(existing);
        renderer.ObjectRenderers.Insert(0, new HighlightedCodeBlockRenderer(labels));
        renderer.Render(document);
        writer.Flush();
        return LinkCitations(writer.ToString(), anchorPrefix, sources, labels);
    }

    /// <summary>
    /// Places trusted chip HTML at the end of a rendered block: inline after the text of a paragraph, list item or quote, on its own line
    /// after code blocks and tables.
    /// </summary>
    public static string AppendToBlock(string html, string chip)
    {
        var trimmed = html.TrimEnd();
        string? closing = trimmed.EndsWith("</p>", StringComparison.Ordinal) || trimmed.EndsWith("</blockquote>", StringComparison.Ordinal) ? "</p>"
            : trimmed.EndsWith("</ul>", StringComparison.Ordinal) || trimmed.EndsWith("</ol>", StringComparison.Ordinal) ? "</li>"
            : null;
        var index = closing is null ? -1 : trimmed.LastIndexOf(closing, StringComparison.Ordinal);
        return index < 0
            ? trimmed + "<div class=\"ci-origin-row\">" + chip + "</div>"
            : trimmed[..index] + " " + chip + trimmed[index..];
    }

    /// <summary>Replaces citation markers outside code with source links (valid ids) or unverified chips.</summary>
    internal static string LinkCitations(string html, string anchorPrefix, IReadOnlyDictionary<string, string> sources, ChatMarkdownLabels labels)
    {
        var result = new StringBuilder(html.Length + 256);
        var position = 0;
        foreach (Match code in CodeSegment().Matches(html))
        {
            result.Append(ReplaceMarkers(html[position..code.Index], anchorPrefix, sources, labels));
            result.Append(code.Value);
            position = code.Index + code.Length;
        }
        result.Append(ReplaceMarkers(html[position..], anchorPrefix, sources, labels));
        return result.ToString();
    }

    private static string ReplaceMarkers(string html, string anchorPrefix, IReadOnlyDictionary<string, string> sources, ChatMarkdownLabels labels) =>
        Marker().Replace(html, marker =>
        {
            var chips = new StringBuilder("<span class=\"ci-cites\">");
            foreach (Match id in Id().Matches(marker.Value))
            {
                var key = id.Value.ToUpperInvariant();
                if (sources.TryGetValue(key, out var location))
                    chips.Append("<a class=\"ci-cite\" data-source=\"").Append(key).Append("\" href=\"").Append(WebUtility.HtmlEncode(anchorPrefix + key)).Append("\" aria-label=\"")
                        .Append(WebUtility.HtmlEncode($"{labels.Source} {key}: {location}")).Append("\" title=\"").Append(WebUtility.HtmlEncode(location))
                        .Append("\">").Append(key).Append("</a>");
                else
                    chips.Append("<span class=\"ci-cite ci-cite-invalid\" role=\"note\" title=\"").Append(WebUtility.HtmlEncode(labels.UnverifiedCitation))
                        .Append("\" aria-label=\"").Append(WebUtility.HtmlEncode($"{key}: {labels.UnverifiedCitation}")).Append("\">").Append(key).Append("?</span>");
            }
            return chips.Append("</span>").ToString();
        });

    /// <summary>
    /// Gives every block of text the direction of its own words (<c>dir</c>): paragraphs, headings, quotes, lists, tables and their cells, so
    /// the text, list markers and quote bars sit on the side the block is read from. An item of a tight list is no element of its own text
    /// (the list item keeps the list's direction for its marker): one that reads the other way gets its text wrapped. Code stays untouched.
    /// </summary>
    private static void SetDirections(MarkdownDocument document)
    {
        foreach (var block in document.Descendants().OfType<Block>().ToList())
        {
            if (block is not (ParagraphBlock or HeadingBlock or QuoteBlock or ListBlock or Table or TableCell)) continue;
            if (DirectionOf(block) is not { } direction) continue;
            if (block is ParagraphBlock { Parent: ListItemBlock { Parent: ListBlock { IsLoose: false } list } } item)
            {
                if (direction != DirectionOf(list)) Isolate(item, direction);
            }
            else if (block is not ParagraphBlock { Parent: TableCell })
                block.GetAttributes().AddProperty("dir", direction);
        }
    }

    private static void Isolate(ParagraphBlock paragraph, string direction)
    {
        if (paragraph.Inline?.FirstChild is not { } first) return;
        var opening = new HtmlInline($"<span dir=\"{direction}\">");
        // A task list's checkbox stays with the list's marker.
        if (first is TaskList) first.InsertAfter(opening);
        else first.InsertBefore(opening);
        paragraph.Inline.AppendChild(new HtmlInline("</span>"));
    }

    /// <summary><see cref="TextDirection.Of"/> of a block's text, without its code.</summary>
    private static string? DirectionOf(Block block)
    {
        var text = new StringBuilder();
        Append(text, block);
        return TextDirection.Of(text.ToString());

        static void Append(StringBuilder text, MarkdownObject node)
        {
            switch (node)
            {
                case LiteralInline literal:
                    text.Append(literal.Content.AsSpan());
                    break;
                case LineBreakInline or CodeInline:
                    text.Append(' ');
                    break;
                case CodeBlock:
                    break;
                case LeafBlock { Inline: { } inline }:
                    Append(text, inline);
                    text.Append(' ');
                    break;
                case ContainerBlock container:
                    foreach (var child in container) Append(text, child);
                    break;
                case ContainerInline container:
                    foreach (var child in container) Append(text, child);
                    break;
            }
        }
    }

    private static string Plain(ContainerInline container) =>
        string.Concat(container.Descendants<LiteralInline>().Select(l => l.Content.ToString()));

    private static void Replace(Inline inline, Inline replacement)
    {
        if (inline.Parent is null) return;
        inline.ReplaceBy(replacement, copyChildren: false);
    }

    /// <summary>Fenced and indented code: language label, copy button (js/ci.js) and highlighted, escaped code.</summary>
    private sealed class HighlightedCodeBlockRenderer(ChatMarkdownLabels labels) : HtmlObjectRenderer<CodeBlock>
    {
        protected override void Write(HtmlRenderer renderer, CodeBlock block)
        {
            var info = (block as FencedCodeBlock)?.Info;
            var language = info is null ? null : LanguageName().Match(info) is { Success: true } m ? m.Value.ToLowerInvariant() : null;
            var code = block.Lines.ToString();
            renderer.Write("<div class=\"ci-md-code\"><div class=\"ci-md-code-bar\"><span class=\"ci-md-code-lang\">")
                .Write(WebUtility.HtmlEncode(language ?? "text"))
                .Write("</span><button type=\"button\" class=\"ci-md-copy\" data-ci-copy-code data-copied=\"").Write(WebUtility.HtmlEncode(labels.Copied))
                .Write("\" aria-label=\"").Write(WebUtility.HtmlEncode(labels.CopyCode)).Write("\">").Write(WebUtility.HtmlEncode(labels.Copy))
                .Write("</button></div><pre tabindex=\"0\"><code")
                .Write(language is null ? "" : " class=\"language-" + WebUtility.HtmlEncode(language) + "\"").Write(">")
                .Write(CodeHighlighter.Highlight(code, language))
                .Write("</code></pre></div>");
        }
    }

    [GeneratedRegex(@"<pre[\s\S]*?</pre>|<code>[\s\S]*?</code>", RegexOptions.CultureInvariant)]
    private static partial Regex CodeSegment();

    [GeneratedRegex(CitationPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Marker();

    [GeneratedRegex(@"[PSWMD]\d{1,3}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Id();

    [GeneratedRegex(@"^[A-Za-z0-9#+_-]{1,20}", RegexOptions.CultureInvariant)]
    private static partial Regex LanguageName();
}
