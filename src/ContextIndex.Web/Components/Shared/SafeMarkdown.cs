using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Renders untrusted Markdown (release notes from GitHub) to HTML that is safe to embed: raw HTML is never passed through (it is
/// escaped), images are dropped (no external requests from the page), links are kept only for http(s) URLs and open with
/// <c>rel="noopener noreferrer nofollow"</c>, everything else becomes plain text. Headings are shifted below the page's own levels.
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

    public static string ToHtml(string? markdown, int headingOffset = 2)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return "";
        var text = markdown.Length > MaxInputCharacters ? markdown[..MaxInputCharacters] : markdown;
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
}
