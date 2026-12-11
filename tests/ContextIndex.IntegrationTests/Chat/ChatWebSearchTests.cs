// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using ContextIndex.Infrastructure.Chat.Web;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Web search pieces against real local servers: the SearXNG provider, the result page fetcher (redirect checks, private targets, schemes,
/// ports, content types, size and time limits, HTML to text) and the query privacy. The production policy (public addresses only) is tested in
/// <see cref="OutboundConnectionTests"/>.
/// </summary>
public sealed class ChatWebSearchTests
{
    private static readonly WebFetchLimits Limits = new(64 * 1024, TimeSpan.FromSeconds(5), AllowHttp: true);

    /// <summary>Loopback is allowed so the local test server can play a public web site; everything else non-public stays blocked.</summary>
    private static bool LoopbackOrPublic(IPAddress a) => IPAddress.IsLoopback(a) || OutboundHttp.IsPublic(a);

    private static WebPageFetcher TestFetcher() => new(new HttpClient(OutboundHttp.CreateHandler(LoopbackOrPublic)), LoopbackOrPublic, defaultPortsOnly: false);

    private static async Task<LocalHttpServer> PagesAsync() => await LocalHttpServer.StartAsync(async context =>
    {
        var path = context.Request.Path.Value;
        switch (path)
        {
            case "/page":
                context.Response.ContentType = "text/html";
                await context.Response.WriteAsync("<html><head><title> The title </title></head><body><header>Menu</header><article><h2>Heading</h2>" +
                                                  "<p>First   paragraph.</p><ul><li>one</li><li>two</li></ul><script>alert(1)</script></article></body></html>");
                break;
            case "/text":
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync("Plain   text\n\n\n\nsecond line");
                break;
            case "/to-metadata":
                context.Response.Redirect("http://169.254.169.254/latest/meta-data/");
                break;
            case "/to-private":
                context.Response.Redirect("http://10.20.30.40/admin");
                break;
            case "/to-file":
                context.Response.Redirect("file:///etc/passwd");
                break;
            case "/to-page":
                context.Response.Redirect("/page");
                break;
            case "/loop":
                context.Response.Redirect("/loop");
                break;
            case "/pdf":
                context.Response.ContentType = "application/pdf";
                await context.Response.WriteAsync("%PDF-1.7");
                break;
            case "/huge":
                context.Response.ContentType = "text/plain";
                context.Response.ContentLength = 50_000_000;
                await context.Response.WriteAsync("x");
                break;
            case "/stream":
                context.Response.ContentType = "text/plain";
                for (var i = 0; i < 400; i++) await context.Response.WriteAsync(new string('y', 1023) + "\n");
                break;
            case "/slow":
                await Task.Delay(TimeSpan.FromSeconds(10), context.RequestAborted);
                break;
            default:
                context.Response.StatusCode = 404;
                break;
        }
    });

    [Fact]
    public async Task Html_pages_are_reduced_to_readable_text_and_redirects_within_the_web_are_followed()
    {
        await using var pages = await PagesAsync();
        var page = await TestFetcher().FetchAsync(new Uri(pages.BaseUrl + "/to-page"), Limits, CancellationToken.None);
        Assert.Equal(pages.BaseUrl + "/page", page.FinalUrl.ToString());
        Assert.Equal("The title", page.Title);
        Assert.Equal("## Heading\nFirst paragraph.\n- one\n- two", page.Text);
        var text = await TestFetcher().FetchAsync(new Uri(pages.BaseUrl + "/text"), Limits, CancellationToken.None);
        Assert.Equal("Plain text\n\nsecond line", text.Text);
    }

    [Theory]
    [InlineData("/to-metadata", "not a public internet address")]
    [InlineData("/to-private", "not a public internet address")]
    [InlineData("/to-file", "only http(s)")]
    [InlineData("/loop", "Too many redirects")]
    [InlineData("/pdf", "Unsupported content type application/pdf")]
    [InlineData("/huge", "too large")]
    [InlineData("/slow", "Timed out")]
    [InlineData("/missing", "HTTP 404")]
    public async Task Unsafe_or_unsuitable_pages_are_refused(string path, string reason)
    {
        await using var pages = await PagesAsync();
        // The fetch timeout covers the whole fetch (connection, every redirect, the body). Only /slow is about the timeout (its page takes
        // 10 s, so 1 s always expires); the other refusals get a deadline that a loaded machine cannot reach before the refusal itself.
        var limits = Limits with { Timeout = path == "/slow" ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(30) };
        var error = await Assert.ThrowsAsync<WebFetchException>(() => TestFetcher().FetchAsync(new Uri(pages.BaseUrl + path), limits, CancellationToken.None));
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Streamed_pages_are_cut_at_the_size_limit()
    {
        await using var pages = await PagesAsync();
        var page = await TestFetcher().FetchAsync(new Uri(pages.BaseUrl + "/stream"), Limits with { MaxBytes = 16 * 1024 }, CancellationToken.None);
        Assert.InRange(page.Text.Length, 1, 16 * 1024);
    }

    [Fact]
    public async Task Plain_http_credentials_and_other_ports_are_refused_before_connecting()
    {
        await using var pages = await PagesAsync();
        var httpsOnly = Limits with { AllowHttp = false };
        Assert.Contains("plain HTTP", (await Assert.ThrowsAsync<WebFetchException>(() =>
            TestFetcher().FetchAsync(new Uri(pages.BaseUrl + "/page"), httpsOnly, CancellationToken.None))).Message, StringComparison.Ordinal);
        Assert.Contains("credentials", (await Assert.ThrowsAsync<WebFetchException>(() =>
            TestFetcher().FetchAsync(new Uri($"http://user:secret@127.0.0.1:{pages.Port}/page"), Limits, CancellationToken.None))).Message, StringComparison.Ordinal);
        var production = new WebPageFetcher(new HttpClient(OutboundHttp.CreateHandler()), OutboundHttp.IsPublic);
        Assert.Contains("default ports", (await Assert.ThrowsAsync<WebFetchException>(() =>
            production.FetchAsync(new Uri("https://example.org:8443/"), Limits, CancellationToken.None))).Message, StringComparison.Ordinal);
        Assert.Empty(pages.Requests);
    }

    [Fact]
    public async Task The_searxng_provider_sends_only_the_query_and_explains_failures()
    {
        string? mode = null;
        await using var searxng = await LocalHttpServer.StartAsync(async context =>
        {
            switch (mode)
            {
                case "forbidden":
                    context.Response.StatusCode = 403;
                    break;
                case "limited":
                    context.Response.StatusCode = 429;
                    break;
                case "html":
                    context.Response.ContentType = "text/html";
                    await context.Response.WriteAsync("<html>SearXNG</html>");
                    break;
                case "redirect":
                    context.Response.Redirect("http://169.254.169.254/");
                    break;
                case "garbage":
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync("<html>not json</html>");
                    break;
                default:
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync("""{"results":[{"url":"https://learn.microsoft.com/dotnet","title":"Docs","content":"About .NET"},{"title":"no url"}]}""");
                    break;
            }
        });
        using var services = new ServiceCollection().AddHttpClient(SearxngSearchProvider.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false }).Services.BuildServiceProvider();
        var provider = new SearxngSearchProvider(services.GetRequiredService<IHttpClientFactory>());
        var settings = new WebSearchSettings { Enabled = true, Endpoint = searxng.BaseUrl + "/" };

        var hits = await provider.SearchAsync("what is new in .NET 10 & C# 14?", settings, CancellationToken.None);
        var hit = Assert.Single(hits);
        Assert.Equal("https://learn.microsoft.com/dotnet", hit.Url);
        var request = Assert.Single(searxng.Requests);
        Assert.Equal("what is new in .NET 10 & C# 14?", request.Query);
        Assert.StartsWith("/search?q=", request.PathAndQuery, StringComparison.Ordinal);
        Assert.Contains("format=json", request.PathAndQuery, StringComparison.Ordinal);
        Assert.Contains("safesearch=1", request.PathAndQuery, StringComparison.Ordinal);
        Assert.False(request.Headers.ContainsKey("Cookie"));
        Assert.False(request.Headers.ContainsKey("Authorization"));

        mode = "forbidden";
        var forbidden = await Assert.ThrowsAsync<WebSearchConfigurationException>(() => provider.SearchAsync("q", settings, CancellationToken.None));
        Assert.Contains("JSON format", forbidden.Message, StringComparison.Ordinal);
        Assert.Contains("Most public instances block it", forbidden.Message, StringComparison.Ordinal);
        Assert.Equal(WebSearchTestStatus.JsonDisabled, forbidden.Status);
        mode = "redirect";
        Assert.Contains("not followed", (await Assert.ThrowsAsync<WebFetchException>(() => provider.SearchAsync("q", settings, CancellationToken.None))).Message, StringComparison.Ordinal);
        mode = "garbage";
        Assert.Contains("no valid JSON", (await Assert.ThrowsAsync<WebFetchException>(() => provider.SearchAsync("q", settings, CancellationToken.None))).Message, StringComparison.Ordinal);

        // "Test SearXNG" in the chat settings says clearly what is wrong.
        var service = new WebSearchService([provider], new NoFetcher(), Microsoft.Extensions.Logging.Abstractions.NullLogger<WebSearchService>.Instance);
        mode = null;
        var ok = await service.TestAsync(settings, CancellationToken.None);
        Assert.Equal((WebSearchTestStatus.Ok, 1), (ok.Status, ok.Results));
        Assert.True(ok.Success);
        Assert.Equal("test", searxng.Requests.Last().Query);
        foreach (var (serverMode, status) in new[] { ("forbidden", WebSearchTestStatus.JsonDisabled), ("html", WebSearchTestStatus.JsonDisabled),
                     ("limited", WebSearchTestStatus.RateLimited), ("garbage", WebSearchTestStatus.Failed) })
        {
            mode = serverMode;
            var result = await service.TestAsync(settings, CancellationToken.None);
            Assert.Equal(status, result.Status);
            Assert.False(result.Success);
        }
        var unreachable = await service.TestAsync(settings with { Endpoint = "http://127.0.0.1:9" }, CancellationToken.None);
        Assert.Equal(WebSearchTestStatus.Unreachable, unreachable.Status);
        Assert.Contains("127.0.0.1:9", unreachable.Message, StringComparison.Ordinal);
        Assert.Equal(WebSearchTestStatus.Invalid, (await service.TestAsync(settings with { Endpoint = "ftp://x" }, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task The_query_is_the_question_only_with_secrets_removed_and_failures_become_warnings()
    {
        Assert.Equal("why does deploy with [REDACTED] fail?", WebSearchService.BuildQuery($"why does deploy with {FakeSecrets.GitHubToken}\u0007 fail?"));
        Assert.Equal(WebSearchService.MaxQueryLength, WebSearchService.BuildQuery(new string('a', 5000)).Length);

        var failing = new WebSearchService([new ThrowingProvider()], new NoFetcher(), NullLogger<WebSearchService>.Instance);
        var outcome = await failing.SearchAsync("q", new WebSearchSettings { Enabled = true, Endpoint = "http://127.0.0.1:1" }, null, CancellationToken.None);
        Assert.Empty(outcome.Sources);
        Assert.Contains(outcome.Warnings, w => w.StartsWith("The web search failed", StringComparison.Ordinal));
    }

    private sealed class ThrowingProvider : IWebSearchProvider
    {
        public string Id => WebSearchProviders.Searxng;
        public Task<IReadOnlyList<WebSearchHit>> SearchAsync(string query, WebSearchSettings settings, CancellationToken cancellationToken) =>
            throw new HttpRequestException("Connection refused");
    }

    private sealed class NoFetcher : IWebPageFetcher
    {
        public Task<WebPage> FetchAsync(Uri url, WebFetchLimits limits, CancellationToken cancellationToken) => throw new WebFetchException("not used");
    }
}
