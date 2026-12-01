// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Modules.Chat.Web;

namespace ContextIndex.Infrastructure.Chat.Web;

/// <summary>
/// Fetches web search result pages from the public internet only (SSRF protection):
/// <list type="bullet">
/// <item>http(s) on the default ports only, plain HTTP only when allowed, no credentials in URLs;</item>
/// <item>literal addresses are checked before connecting, host names on the address actually connected to after DNS resolution
/// (<see cref="OutboundHttp"/>): loopback, private, link-local (cloud metadata), CGNAT, multicast and other non-public ranges are refused,
/// also when a public name resolves to them (DNS rebinding);</item>
/// <item>redirects are never followed automatically: every hop is checked the same way (at most <see cref="WebFetchLimits.MaxRedirects"/>);</item>
/// <item>time limit per page, size limit (larger announced bodies are refused, streamed bodies are cut), content-type allow-list
/// (HTML, XHTML, plain text, Markdown);</item>
/// <item>no cookies, no credentials, no referrer; nothing of the user or the projects is sent.</item>
/// </list>
/// HTML is reduced to readable text (scripts, styles, navigation and forms removed). The text is untrusted: the chat redacts and delimits it.
/// </summary>
public sealed class WebPageFetcher : IWebPageFetcher
{
    public const string HttpClientName = "chat-web-pages";
    public const string UserAgent = "ContextIndex-WebSearch/1.0";
    private const int MaxTextCharacters = 200_000;

    private static readonly string[] AllowedContentTypes = ["text/html", "application/xhtml+xml", "text/plain", "text/markdown"];

    private readonly HttpClient client;
    private readonly Func<IPAddress, bool> isAllowed;
    private readonly bool defaultPortsOnly;

    public WebPageFetcher(IHttpClientFactory factory) : this(factory.CreateClient(HttpClientName), OutboundHttp.IsPublic)
    {
    }

    /// <param name="client">A client without automatic redirects whose handler enforces <paramref name="isAllowed"/> on connect.</param>
    /// <param name="isAllowed">Which addresses may be contacted (production: public addresses only).</param>
    /// <param name="defaultPortsOnly">Only ports 80/443 (tests with local servers on random ports switch this off).</param>
    public WebPageFetcher(HttpClient client, Func<IPAddress, bool> isAllowed, bool defaultPortsOnly = true)
    {
        this.client = client;
        this.isAllowed = isAllowed;
        this.defaultPortsOnly = defaultPortsOnly;
    }

    public async Task<WebPage> FetchAsync(Uri url, WebFetchLimits limits, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(limits.Timeout);
        var current = url;
        for (var hop = 0; ; hop++)
        {
            Check(current, limits);
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.UserAgent.ParseAdd(UserAgent);
            request.Headers.Accept.ParseAdd("text/html,application/xhtml+xml,text/plain;q=0.9,text/markdown;q=0.9");
            HttpResponseMessage response;
            try
            {
                response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new WebFetchException("Timed out.");
            }
            catch (HttpRequestException ex)
            {
                throw new WebFetchException(ex.ToString().Contains("Refusing to connect", StringComparison.Ordinal)
                    ? "Blocked: not a public internet address." : "The page could not be fetched.", ex);
            }
            using (response)
            {
                if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
                {
                    if (hop >= limits.MaxRedirects) throw new WebFetchException("Too many redirects.");
                    if (response.Headers.Location is not { } location) throw new WebFetchException("Redirect without a target.");
                    current = location.IsAbsoluteUri ? location : new Uri(current, location);
                    continue;
                }
                if (!response.IsSuccessStatusCode) throw new WebFetchException($"HTTP {(int)response.StatusCode}.");
                var mediaType = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
                if (mediaType is null || !AllowedContentTypes.Contains(mediaType)) throw new WebFetchException($"Unsupported content type {mediaType ?? "(none)"}.");
                if (response.Content.Headers.ContentLength is { } announced && announced > limits.MaxBytes * 4L)
                    throw new WebFetchException("The page is too large.");
                byte[] body;
                try
                {
                    body = await ReadAsync(response.Content, limits.MaxBytes, timeout.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new WebFetchException("Timed out.");
                }
                var text = Decode(body, response.Content.Headers.ContentType);
                if (mediaType is "text/html" or "application/xhtml+xml")
                {
                    var (title, content) = HtmlText.Extract(text);
                    return new WebPage(current, title, Limit(content));
                }
                return new WebPage(current, null, Limit(HtmlText.Collapse(text)));
            }
        }
    }

    /// <summary>The URL may be requested: scheme, port, no credentials, and literal addresses must be allowed.</summary>
    private void Check(Uri url, WebFetchLimits limits)
    {
        if (!url.IsAbsoluteUri || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
            throw new WebFetchException("Blocked: only http(s) pages are fetched.");
        if (url.Scheme == Uri.UriSchemeHttp && !limits.AllowHttp) throw new WebFetchException("Blocked: plain HTTP pages are not fetched.");
        if (defaultPortsOnly && !url.IsDefaultPort) throw new WebFetchException("Blocked: only the default ports are allowed.");
        if (!string.IsNullOrEmpty(url.UserInfo)) throw new WebFetchException("Blocked: credentials in the URL.");
        if (IPAddress.TryParse(url.IdnHost.Trim('[', ']'), out var literal) && !isAllowed(literal.IsIPv4MappedToIPv6 ? literal.MapToIPv4() : literal))
            throw new WebFetchException("Blocked: not a public internet address.");
    }

    private static async Task<byte[]> ReadAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[maxBytes];
        var read = 0;
        while (read < maxBytes)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read, maxBytes - read), cancellationToken);
            if (n == 0) break;
            read += n;
        }
        return buffer[..read];
    }

    private static string Decode(byte[] body, MediaTypeHeaderValue? contentType)
    {
        Encoding encoding = Encoding.UTF8;
        if (contentType?.CharSet is { Length: > 0 } charset)
        {
            try { encoding = Encoding.GetEncoding(charset.Trim('"')); }
            catch (ArgumentException) { encoding = Encoding.UTF8; }
        }
        return encoding.GetString(body);
    }

    private static string Limit(string text) => text.Length <= MaxTextCharacters ? text : text[..MaxTextCharacters];
}

/// <summary>Readable text of an HTML page (AngleSharp; nothing is executed or loaded).</summary>
public static class HtmlText
{
    private static readonly string[] Removed =
        ["script", "style", "noscript", "template", "svg", "canvas", "iframe", "object", "embed", "nav", "footer", "form", "aside", "header", "button", "select", "dialog"];

    private static readonly HashSet<string> Blocks = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "div", "section", "article", "main", "li", "ul", "ol", "table", "tr", "br", "pre", "blockquote", "h1", "h2", "h3", "h4", "h5", "h6", "dd", "dt", "figcaption",
    };

    public static (string? Title, string Text) Extract(string html)
    {
        var parser = new HtmlParser(new HtmlParserOptions { IsScripting = false });
        using var document = parser.ParseDocument(html);
        var title = Collapse(document.Title ?? "");
        foreach (var element in document.QuerySelectorAll(string.Join(',', Removed)).ToList()) element.Remove();
        foreach (var hidden in document.QuerySelectorAll("[hidden],[aria-hidden=true]").ToList()) hidden.Remove();
        var root = (IElement?)document.QuerySelector("main") ?? document.QuerySelector("article") ?? document.Body;
        if (root is null) return (title.Length == 0 ? null : title, "");
        var builder = new StringBuilder();
        Append(root, builder);
        return (title.Length == 0 ? null : title, Collapse(builder.ToString(), keepBlankLines: false));
    }

    private static void Append(INode node, StringBuilder builder)
    {
        foreach (var child in node.ChildNodes)
        {
            if (child is IText text) builder.Append(text.Data);
            else if (child is IElement element)
            {
                var block = Blocks.Contains(element.LocalName);
                if (block) builder.Append('\n');
                if (element.LocalName is "h1" or "h2" or "h3" or "h4") builder.Append("## ");
                if (element.LocalName == "li") builder.Append("- ");
                Append(element, builder);
                if (block) builder.Append('\n');
            }
        }
    }

    /// <summary>Whitespace collapsed per line, at most one empty line in a row (none for HTML, where blocks are separated by line breaks).</summary>
    public static string Collapse(string text, bool keepBlankLines = true)
    {
        var lines = text.Replace("\r", "", StringComparison.Ordinal).Split('\n')
            .Select(l => string.Join(' ', l.Split([' ', '\t', ' '], StringSplitOptions.RemoveEmptyEntries)));
        var builder = new StringBuilder();
        var blank = true;
        foreach (var line in lines)
        {
            if (line.Length == 0 || line is "-" or "##")
            {
                if (!blank && keepBlankLines) builder.Append('\n');
                blank = true;
                continue;
            }
            builder.Append(line).Append('\n');
            blank = false;
        }
        return builder.ToString().Trim();
    }
}
