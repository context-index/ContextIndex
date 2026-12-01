// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Web.QuickSearch;
using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Renders untrusted Markdown (release notes from GitHub, the embedded changelog) to HTML that is safe to embed: raw HTML is never passed
/// through (it is escaped), images are dropped (no external requests from the page), links are kept only for http(s) URLs and open with
/// <c>rel="noopener noreferrer nofollow"</c>, everything else becomes plain text. Headings are shifted below the page's own levels.
/// Optionally the words of a search query are marked in the text (<c>&lt;mark class="ci-hl"&gt;</c>, matched like <see cref="QuickMatch"/>).
/// </summary>
public static class SafeMarkdown
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UseAutoLinks()
        .UsePipeTables()
        .UseEmphasisExtras()
        .UseTaskLists()
        .Build();

    public const int MaxInputCharacters = 50_000;

    /// <param name="maxCharacters">Longer input is cut off; only text compiled into the build (the license) may pass a larger bound.</param>
    public static string ToHtml(string? markdown, int headingOffset = 2, string? highlight = null, int maxCharacters = MaxInputCharacters)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return "";
        var text = markdown.Length > maxCharacters ? markdown[..maxCharacters] : markdown;
        var document = Markdown.Parse(text, Pipeline);
        foreach (var node in document.Descendants().ToList())
        {
            switch (node)
            {
                case HeadingBlock heading:
                    heading.Level = Math.Min(6, heading.Level + headingOffset);
                    break;
                case LinkInline { IsImage: true } image:
                    Replace(image, new LiteralInline(Plain(image)));
                    break;
                case LinkInline link when !IsSafeUrl(link.Url):
                    Replace(link, new LiteralInline(Plain(link)));
                    break;
                case LinkInline link:
                    link.GetAttributes().AddPropertyIfNotExist("rel", "noopener noreferrer nofollow");
                    link.GetAttributes().AddPropertyIfNotExist("target", "_blank");
                    break;
                case AutolinkInline autolink when !IsSafeUrl(autolink.Url) || autolink.IsEmail:
                    Replace(autolink, new LiteralInline(autolink.Url));
                    break;
                case AutolinkInline autolink:
                    autolink.GetAttributes().AddPropertyIfNotExist("rel", "noopener noreferrer nofollow");
                    autolink.GetAttributes().AddPropertyIfNotExist("target", "_blank");
                    break;
            }
        }
        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        if (QuickMatch.Tokens(highlight).Count > 0)
        {
            // First in the list: the renderer uses the first one that accepts a node.
            renderer.ObjectRenderers.Insert(0, new HighlightedLiteralRenderer(highlight!));
            renderer.ObjectRenderers.Insert(0, new HighlightedCodeRenderer(highlight!));
        }
        renderer.Render(document);
        writer.Flush();
        return writer.ToString();
    }

    public static bool IsSafeUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) && string.IsNullOrEmpty(uri.UserInfo);

    private static string Plain(ContainerInline container) =>
        string.Concat(container.Descendants<LiteralInline>().Select(l => l.Content.ToString()));

    private static void Replace(Inline inline, Inline replacement)
    {
        if (inline.Parent is null) return;
        inline.ReplaceBy(replacement, copyChildren: false);
    }

    /// <summary>Writes <paramref name="text"/> HTML-escaped with the query's matches in <c>&lt;mark&gt;</c>.</summary>
    private static void WriteHighlighted(HtmlRenderer renderer, string text, string query)
    {
        var position = 0;
        foreach (var (start, length) in QuickMatch.Ranges(text, query))
        {
            if (start > position) renderer.WriteEscape(text[position..start]);
            renderer.Write("<mark class=\"ci-hl\">");
            renderer.WriteEscape(text.Substring(start, length));
            renderer.Write("</mark>");
            position = start + length;
        }
        if (position < text.Length) renderer.WriteEscape(text[position..]);
    }

    private sealed class HighlightedLiteralRenderer(string query) : HtmlObjectRenderer<LiteralInline>
    {
        protected override void Write(HtmlRenderer renderer, LiteralInline obj)
        {
            var text = obj.Content.ToString();
            if (renderer.EnableHtmlEscape) WriteHighlighted(renderer, text, query);
            else renderer.Write(text);
        }
    }

    private sealed class HighlightedCodeRenderer(string query) : HtmlObjectRenderer<CodeInline>
    {
        protected override void Write(HtmlRenderer renderer, CodeInline obj)
        {
            var text = obj.Content.ToString();
            if (!renderer.EnableHtmlForInline)
            {
                renderer.WriteEscape(text);
                return;
            }
            renderer.Write("<code").WriteAttributes(obj).Write('>');
            WriteHighlighted(renderer, text, query);
            renderer.Write("</code>");
        }
    }
}
