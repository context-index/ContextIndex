// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net;
using System.Text.Json;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Chat.Web;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using EngineWeb = ContextIndex.Engine.WebSearch;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// The web search of ContextIndex Engine behind the product's interfaces: refused addresses, redirects, time limits, the messages of the
/// previous search, the same results from a recorded SearXNG answer, the switch back to the previous code and the metrics.
/// </summary>
public sealed class EngineWebSearchTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>An answer of a SearXNG instance (shortened; the fields ContextIndex does not read are part of the real format).</summary>
    private const string RecordedAnswer = """
        {"query":"async streams","number_of_results":0,"results":[
        {"url":"https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/generate-consume-asynchronous-stream","title":"Generate and consume async streams - C#","content":"This advanced tutorial shows how to generate and consume async streams.","engine":"brave","template":"default.html","parsed_url":["https","learn.microsoft.com","/","","",""],"engines":["brave","duckduckgo"],"positions":[1,2],"score":3.0,"category":"general","publishedDate":null},
        {"url":"https://example.org/%D8%A7%D9%84%D8%A8%D8%AD%D8%AB","title":"البحث غير المتزامن","content":"مقتطف باللغة العربية","engine":"brave","score":1.0},
        {"url":"https://example.org/a?x=1","title":"First","content":"First snippet","engine":"brave"},
        {"url":"https://example.org/a?x=1#part","title":"The same page","content":"dropped","engine":"brave"},
        {"url":"ftp://example.org/file","title":"No web page","content":"dropped","engine":"brave"},
        {"url":"https://user:pw@example.org/","title":"Credentials","content":"dropped","engine":"brave"},
        {"url":"https://example.org/empty","title":"No text","content":"","engine":"brave"},
        {"title":"No address","content":"dropped"}],
        "answers":[],"corrections":[],"infoboxes":[],"suggestions":["async stream c#"],"unresponsive_engines":[]}
        """;

    private static WebSearchSettings Settings(LocalHttpServer searxng, int pages = 0) => new()
    {
        Enabled = true, Endpoint = searxng.BaseUrl, FetchPages = pages, MaxResults = 5, AllowHttpPages = true, PageTimeoutSeconds = 5,
    };

    private static Task<LocalHttpServer> SearxngAsync(Func<string> answer) => LocalHttpServer.StartAsync(async context =>
    {
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(answer());
    });

    private static string Results(params string[] urls) =>
        JsonSerializer.Serialize(new { results = urls.Select((url, i) => new { url, title = "Title " + i, content = "Snippet " + i }) });

    private static WebSearchService Service(EngineWebSearch engine) => new([], new NoFetcher(), NullLogger<WebSearchService>.Instance, engine);

    [Fact]
    public async Task A_recorded_answer_gives_the_same_sources_as_the_previous_search()
    {
        await using var searxng = await SearxngAsync(() => RecordedAnswer);
        using var http = new ServiceCollection().AddHttpClient(SearxngSearchProvider.HttpClientName).Services.BuildServiceProvider();
        using var engine = new EngineWebSearch();
        var service = new WebSearchService([new SearxngSearchProvider(http.GetRequiredService<IHttpClientFactory>())], new NoFetcher(),
            NullLogger<WebSearchService>.Instance, engine);

        var now = await service.SearchAsync("async streams", Settings(searxng), null, Ct);
        var before = await service.SearchAsync("async streams", Settings(searxng) with { UseEngine = false }, null, Ct);

        Assert.Equal(3, now.Sources.Count);
        Assert.Equal(before.Sources.Select(s => s with { RetrievedAt = default }), now.Sources.Select(s => s with { RetrievedAt = default }));
        Assert.Equal((before.Query, before.Warnings.Count), (now.Query, now.Warnings.Count));
        // Both asked the instance the same question.
        var requests = searxng.Requests.ToArray();
        Assert.Equal(2, requests.Length);
        Assert.Equal(requests[1].Query, requests[0].Query);
        Assert.Contains("safesearch=1", requests[0].PathAndQuery, StringComparison.Ordinal);
        Assert.DoesNotContain(requests[0].Headers.Keys, k => k is "Cookie" or "Authorization" or "Referer" or "traceparent");
    }

    [Fact]
    public async Task Pages_are_read_and_keep_the_snippet_of_their_result()
    {
        await using var pages = await PagesAsync();
        await using var searxng = await SearxngAsync(() => Results(pages.BaseUrl + "/to-page", pages.BaseUrl + "/pdf"));
        using var engine = new EngineWebSearch([new EngineWeb.InternalWebTarget("127.0.0.1", pages.Port)]);
        var outcome = await Service(engine).SearchAsync("q", Settings(searxng, pages: 2), null, Ct);

        Assert.Equal(2, outcome.Sources.Count);
        var page = outcome.Sources[0];
        Assert.True(page.Fetched);
        Assert.Null(page.FetchError);
        Assert.Equal(pages.BaseUrl + "/page", page.Url);
        Assert.Equal(("The title", "Snippet 0"), (page.Title, page.Snippet));
        Assert.Contains("First paragraph.", page.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("alert", page.Text, StringComparison.Ordinal);
        var document = outcome.Sources[1];
        Assert.False(document.Fetched);
        Assert.Equal(("Snippet 1", "Unsupported content type."), (document.Text, document.FetchError));
    }

    [Theory]
    [InlineData("/to-metadata", "Blocked: not a public internet address.")]
    [InlineData("/to-azure-metadata", "Blocked: not a public internet address.")]
    [InlineData("/to-private", "Blocked: not a public internet address.")]
    [InlineData("/to-loopback", "Blocked: not a public internet address.")]
    [InlineData("/to-file", "Blocked: only http(s) pages are fetched.")]
    [InlineData("/to-credentials", "Blocked: credentials in the URL.")]
    [InlineData("/to-port", "Blocked: only the default ports are allowed.")]
    [InlineData("/loop", "Too many redirects.")]
    [InlineData("/missing", "HTTP 404.")]
    [InlineData("/busy", "HTTP 429.")]
    [InlineData("/slow", "Timed out.")]
    public async Task Refused_and_failed_pages_contribute_their_snippet_with_the_reason(string path, string reason)
    {
        await using var pages = await PagesAsync();
        await using var searxng = await SearxngAsync(() => Results(pages.BaseUrl + path));
        using var engine = new EngineWebSearch([new EngineWeb.InternalWebTarget("127.0.0.1", pages.Port)]);
        var settings = Settings(searxng, pages: 1) with { PageTimeoutSeconds = path == "/slow" ? 2 : 30 };
        var source = Assert.Single((await Service(engine).SearchAsync("q", settings, null, Ct)).Sources);
        Assert.False(source.Fetched);
        Assert.Equal(("Snippet 0", reason), (source.Text, source.FetchError));
    }

    [Fact]
    public async Task Results_with_private_addresses_are_never_requested()
    {
        await using var searxng = await SearxngAsync(() => "");
        var own = $"http://127.0.0.1:{searxng.Port}/config";
        // A public name that resolves to a private address (DNS rebinding), and one that leads to this machine.
        var dns = new FakeDns { ["rebind.example.org"] = [IPAddress.Parse("10.0.0.5")], ["mixed.example.org"] = [IPAddress.Loopback, IPAddress.Parse("192.168.1.1")] };
        using var engine = new EngineWebSearch([], dns);
        foreach (var url in new[] { own, "http://127.0.0.1/", "http://[::1]/", "http://169.254.169.254/latest/meta-data/", "http://168.63.129.16/", "http://10.0.0.1/",
                     "http://192.168.1.1/", "http://100.64.0.1/", "http://[fd00:ec2::254]/", "http://[::ffff:10.0.0.1]/", "http://rebind.example.org/", "https://mixed.example.org/" })
        {
            await using var search = await SearxngAsync(() => Results(url));
            var source = Assert.Single((await Service(engine).SearchAsync("q", Settings(search, pages: 1), null, Ct)).Sources);
            Assert.False(source.Fetched);
            Assert.Equal((url, "Blocked: not a public internet address."), (url, source.FetchError));
        }
        // The search instance itself is reachable for searches only, never as a page.
        Assert.Empty(searxng.Requests);
        // Plain HTTP pages stay off by default.
        await using var plain = await SearxngAsync(() => Results("http://example.org/"));
        var http = Assert.Single((await Service(engine).SearchAsync("q", Settings(plain, pages: 1) with { AllowHttpPages = false }, null, Ct)).Sources);
        Assert.Equal("Blocked: plain HTTP pages are not fetched.", http.FetchError);
    }

    [Fact]
    public async Task A_private_search_instance_is_opened_by_name_but_never_a_metadata_service()
    {
        await using var searxng = await SearxngAsync(() => Results("https://example.org/"));
        var dns = new FakeDns { ["my_searxng"] = [IPAddress.Loopback], ["metadata.example.org"] = [IPAddress.Parse("169.254.169.254")] };
        using var engine = new EngineWebSearch([], dns);
        var settings = Settings(searxng);
        Assert.Single(await engine.SearchAsync("q", settings with { Endpoint = $"http://my_searxng:{searxng.Port}/" }, Ct));
        var error = await Assert.ThrowsAsync<WebFetchException>(() => engine.SearchAsync("q", settings with { Endpoint = "http://metadata.example.org/" }, Ct));
        Assert.Equal("Blocked: not a public internet address.", error.Message);
    }

    [Fact]
    public async Task The_provider_test_explains_every_failure_like_before()
    {
        string mode = "";
        await using var searxng = await LocalHttpServer.StartAsync(async context =>
        {
            switch (mode)
            {
                case "forbidden": context.Response.StatusCode = 403; break;
                case "limited": context.Response.StatusCode = 429; break;
                case "broken": context.Response.StatusCode = 500; break;
                case "redirect": context.Response.Redirect("http://169.254.169.254/"); break;
                case "html": context.Response.ContentType = "text/html"; await context.Response.WriteAsync("<html>SearXNG</html>"); break;
                case "garbage": context.Response.ContentType = "application/json"; await context.Response.WriteAsync("not json"); break;
                case "large": context.Response.ContentType = "application/json"; await context.Response.WriteAsync(new string(' ', 3 * 1024 * 1024)); break;
                case "slow": await Task.Delay(TimeSpan.FromSeconds(30), context.RequestAborted); break;
                default: context.Response.ContentType = "application/json"; await context.Response.WriteAsync(Results("https://example.org/")); break;
            }
        });
        using var engine = new EngineWebSearch();
        var service = Service(engine);
        var settings = Settings(searxng) with { PageTimeoutSeconds = 2 };
        var ok = await service.TestAsync(settings, Ct);
        Assert.Equal((WebSearchTestStatus.Ok, 1, "test"), (ok.Status, ok.Results, searxng.Requests.Last().Query));
        foreach (var (serverMode, status, text) in new[]
                 {
                     ("forbidden", WebSearchTestStatus.JsonDisabled, "JSON format"), ("html", WebSearchTestStatus.JsonDisabled, "JSON format"),
                     ("limited", WebSearchTestStatus.RateLimited, "HTTP 429"), ("garbage", WebSearchTestStatus.Failed, "no valid JSON"),
                     ("broken", WebSearchTestStatus.Failed, "HTTP 500."), ("redirect", WebSearchTestStatus.Failed, "not followed"),
                     ("large", WebSearchTestStatus.Failed, "too large"), ("slow", WebSearchTestStatus.Unreachable, "Timed out."),
                 })
        {
            mode = serverMode;
            var result = await service.TestAsync(settings, Ct);
            Assert.Equal((serverMode, status), (serverMode, result.Status));
            Assert.Contains(text, result.Message, StringComparison.Ordinal);
        }
        var unreachable = await service.TestAsync(settings with { Endpoint = "http://127.0.0.1:9" }, Ct);
        Assert.Equal(WebSearchTestStatus.Unreachable, unreachable.Status);
        Assert.Contains("127.0.0.1:9", unreachable.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Changed_settings_apply_at_once_and_a_running_search_is_not_cut_off()
    {
        var release = new TaskCompletionSource();
        await using var slow = await LocalHttpServer.StartAsync(async context =>
        {
            await release.Task;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(Results("https://example.org/slow"));
        });
        await using var fast = await SearxngAsync(() => Results("https://example.org/fast"));
        using var engine = new EngineWebSearch();
        var running = engine.SearchAsync("q", Settings(slow) with { PageTimeoutSeconds = 30 }, Ct);
        while (slow.Requests.IsEmpty) await Task.Delay(10, Ct);
        Assert.Equal("https://example.org/fast", Assert.Single(await engine.SearchAsync("q", Settings(fast), Ct)).Url);
        release.SetResult();
        Assert.Equal("https://example.org/slow", Assert.Single(await running).Url);
    }

    [Fact]
    public async Task Every_search_and_page_is_measured_without_addresses()
    {
        var measured = new ConcurrentBag<(string Instrument, string Tags)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Name.StartsWith("contextindex.chat.web.", StringComparison.Ordinal)) l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<double>((i, _, tags, _) => measured.Add((i.Name, Describe(tags))));
        listener.SetMeasurementEventCallback<long>((i, _, tags, _) => measured.Add((i.Name, Describe(tags))));
        listener.Start();
        await using var searxng = await SearxngAsync(() => Results("http://10.0.0.1/"));
        using var engine = new EngineWebSearch();
        await Service(engine).SearchAsync("q", Settings(searxng, pages: 1), null, Ct);

        Assert.Contains(("contextindex.chat.web.duration", "contextindex.chat.web.operation=search contextindex.outcome=success"), measured);
        Assert.Contains(("contextindex.chat.web.duration", "contextindex.chat.web.operation=page contextindex.outcome=failure error.type=WebAddressBlocked"), measured);
        Assert.Contains(("contextindex.chat.web.received", "contextindex.chat.web.operation=search"), measured);
        Assert.DoesNotContain(measured, m => m.Tags.Contains("10.0.0.1", StringComparison.Ordinal));

        static string Describe(ReadOnlySpan<KeyValuePair<string, object?>> tags) => string.Join(' ', tags.ToArray().Select(t => $"{t.Key}={t.Value}"));
    }

    [Fact]
    public async Task The_engine_is_the_default_and_the_switch_is_audited()
    {
        // Settings saved before the switch existed use the engine too.
        Assert.True(ChatSettingsStore.Read("""{"webSearch":{"enabled":true,"endpoint":"http://127.0.0.1:8888"},"runtime":{}}""").WebSearch.UseEngine);
        await using var factory = new ChatTestFactory();
        await factory.EnsureAdminAsync();
        Assert.IsType<EngineWebSearch>(factory.Services.GetRequiredService<IWebSearchEngine>());
        Assert.True((await factory.Services.GetRequiredService<IChatSettingsStore>().GetAsync(Ct)).WebSearch.UseEngine);
        await factory.ConfigureChatAsync(s => s with { WebSearch = s.WebSearch with { UseEngine = false } });
        Assert.False((await factory.Services.GetRequiredService<IChatSettingsStore>().GetAsync(Ct)).WebSearch.UseEngine);
        using var scope = factory.Services.CreateScope();
        var audit = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == "chat.settings-changed").ToListAsync(Ct);
        Assert.Contains(audit, a => a.Details!.Contains("webSearch.useEngine: true -> false", StringComparison.Ordinal));
    }

    private static Task<LocalHttpServer> PagesAsync() => LocalHttpServer.StartAsync(async context =>
    {
        switch (context.Request.Path.Value)
        {
            case "/page":
                context.Response.ContentType = "text/html";
                await context.Response.WriteAsync("<html><head><title> The title </title></head><body><nav>Menu</nav><article><h2>Heading</h2>" +
                                                  "<p>First   paragraph.</p><ul><li>one</li><li>two</li></ul><script>alert(1)</script></article></body></html>");
                break;
            case "/to-page": context.Response.Redirect("/page"); break;
            case "/to-metadata": context.Response.Redirect("http://169.254.169.254/latest/meta-data/"); break;
            case "/to-azure-metadata": context.Response.Redirect("http://168.63.129.16/machine"); break;
            case "/to-private": context.Response.Redirect("http://10.20.30.40/admin"); break;
            case "/to-loopback": context.Response.Redirect("http://127.0.0.1/"); break;
            case "/to-file": context.Response.Redirect("file:///etc/passwd"); break;
            case "/to-credentials": context.Response.Redirect("https://user:secret@example.org/"); break;
            case "/to-port": context.Response.Redirect("https://example.org:8443/"); break;
            case "/loop": context.Response.Redirect("/loop"); break;
            case "/pdf":
                context.Response.ContentType = "application/pdf";
                await context.Response.WriteAsync("%PDF-1.7");
                break;
            case "/busy": context.Response.StatusCode = 429; break;
            case "/slow": await Task.Delay(TimeSpan.FromSeconds(30), context.RequestAborted); break;
            default: context.Response.StatusCode = 404; break;
        }
    });

    private sealed class FakeDns : Dictionary<string, IPAddress[]>, EngineWeb.IWebHostResolver
    {
        public ValueTask<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken = default) => ValueTask.FromResult<IReadOnlyList<IPAddress>>(this[host]);
    }

    private sealed class NoFetcher : IWebPageFetcher
    {
        public Task<WebPage> FetchAsync(Uri url, WebFetchLimits limits, CancellationToken cancellationToken) => throw new WebFetchException("not used");
    }
}
