// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The only outbound connections besides Git remotes and the OIDC provider: model downloads (size cap before the checksum,
/// SHA-256 verification, nothing installed on failure), HTTP embedding servers (loopback only unless allowed per
/// profile, redirects never followed) and the update check (on by default on new installations, off when an administrator turns it off or
/// the deployment forbids it; HTTPS to public addresses only; see Updates/UpdateCheckTests and Updates/UpdateDownloadTests) and the optional chat web
/// search (off until an administrator enables it with consent; only the question goes to the configured SearXNG instance; result pages from
/// public addresses only; see Chat/ChatWebSearchTests and Chat/ChatModesTests).
/// </summary>
public sealed class OutboundConnectionTests
{
    [Fact]
    public async Task The_update_check_requests_only_when_it_runs_and_never_when_turned_off_or_forbidden()
    {
        var (env, github, updates) = await Updates.UpdateCheckTests.CreateAsync();
        await using var _ = env;
        var status = await updates.GetStatusAsync(CancellationToken.None);
        // On by default on a new installation: the periodic check is due, but reading the status makes no request.
        Assert.NotNull(Infrastructure.Updates.UpdateService.NextCheck(status.Settings, status.LastCheck, allowed: true));
        Assert.Empty(github.Requests);
        // Turned off by an administrator, or forbidden by the deployment: never due.
        Assert.Null(Infrastructure.Updates.UpdateService.NextCheck(status.Settings with { Enabled = false }, status.LastCheck, allowed: true));
        Assert.Null(Infrastructure.Updates.UpdateService.NextCheck(status.Settings, status.LastCheck, allowed: false));
        Assert.Empty(github.Requests);
    }

    /// <summary>A real HTTP server on a loopback port (Kestrel) with one request handler.</summary>
    private sealed class LocalServer : IAsyncDisposable
    {
        private readonly WebApplication app;
        private int requests;

        private LocalServer(WebApplication app) => this.app = app;

        public string BaseUrl { get; private set; } = "";
        public int Requests => requests;
        public long BytesSent;

        public static async Task<LocalServer> StartAsync(Func<HttpContext, LocalServer, Task> handler)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            var app = builder.Build();
            var server = new LocalServer(app);
            app.Run(context =>
            {
                Interlocked.Increment(ref server.requests);
                return handler(context, server);
            });
            await app.StartAsync();
            server.BaseUrl = app.Urls.First().TrimEnd('/');
            return server;
        }

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    /// <summary>The installer of ContextIndex Engine (default) and the previous one follow the same rules.</summary>
    private static ModelDownloadService Downloads(TestEnvironment env, string mirror, bool engineInstaller) => new(
        env.Services.GetRequiredService<IHttpClientFactory>(), env.Services.GetRequiredService<IDataPaths>(),
        env.Services.GetRequiredService<IEmbeddingService>(), new ContextIndexOptions { Models = new ModelOptions { DownloadBaseUrl = mirror, EngineInstaller = engineInstaller } },
        NullLogger<ModelDownloadService>.Instance);

    private static void AssertNothingInstalled(ModelDownloadService downloads, CatalogModel model, string modelsDirectory)
    {
        var state = downloads.GetState(model.Id);
        Assert.False(state.Installed);
        Assert.NotNull(state.Error);
        // No model folder and no (partial) files. A staging folder can remain while another process (e.g. a virus scanner on
        // Windows) still holds the deleted file; it is empty and removed by the next download.
        Assert.False(Directory.Exists(Path.Combine(modelsDirectory, ModelCatalog.SafeDirectoryName(model.Id))));
        // The engine's lock files stay; they are empty.
        Assert.DoesNotContain(Directory.EnumerateFiles(modelsDirectory, "*", SearchOption.AllDirectories), f => !f.EndsWith(".lock", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Downloads_with_a_wrong_checksum_are_discarded(bool engineInstaller)
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var mirror = await LocalServer.StartAsync(async (context, _) =>
        {
            // As long as the model file, so that only the checksum can tell; the previous installer gets a short answer.
            if (!engineInstaller) { await context.Response.WriteAsync("not the model\n"); return; }
            var chunk = new byte[1 << 20];
            for (var left = ModelCatalog.Models[0].Files[0].SizeBytes; left > 0; left -= chunk.Length)
                await context.Response.Body.WriteAsync(chunk.AsMemory(0, (int)Math.Min(left, chunk.Length)));
        });
        var downloads = Downloads(env, mirror.BaseUrl, engineInstaller);
        var model = ModelCatalog.Models[0];
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => downloads.DownloadAsync(model, CancellationToken.None));
        Assert.Contains("Checksum mismatch", error.Message, StringComparison.Ordinal);
        AssertNothingInstalled(downloads, model, Path.Combine(env.DataDirectory, "models"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Downloads_announcing_more_than_the_catalog_size_are_refused_before_reading(bool engineInstaller)
    {
        await using var env = await TestEnvironment.CreateAsync();
        var model = ModelCatalog.Models[0];
        await using var mirror = await LocalServer.StartAsync(async (context, server) =>
        {
            context.Response.ContentLength = model.Files[0].SizeBytes * 2;
            await context.Response.Body.WriteAsync(new byte[1024]);
            Interlocked.Add(ref server.BytesSent, 1024);
            await context.Response.Body.FlushAsync();
        });
        var downloads = Downloads(env, mirror.BaseUrl, engineInstaller);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => downloads.DownloadAsync(model, CancellationToken.None));
        Assert.Contains("larger than expected", error.Message, StringComparison.Ordinal);
        AssertNothingInstalled(downloads, model, Path.Combine(env.DataDirectory, "models"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Streamed_downloads_are_cut_off_at_the_catalog_size(bool engineInstaller)
    {
        await using var env = await TestEnvironment.CreateAsync();
        var model = ModelCatalog.Models[0];
        var file = model.Files[0];
        var limit = file.SizeBytes + Math.Max(64 * 1024, file.SizeBytes / 100);
        await using var mirror = await LocalServer.StartAsync(async (context, server) =>
        {
            // No Content-Length (chunked): the client has to stop reading itself.
            var chunk = new byte[1 << 20];
            try
            {
                for (var sent = 0L; sent < file.SizeBytes * 3 && !context.RequestAborted.IsCancellationRequested; sent += chunk.Length)
                {
                    await context.Response.Body.WriteAsync(chunk, context.RequestAborted);
                    Interlocked.Add(ref server.BytesSent, chunk.Length);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException)
            {
                // The client stopped reading.
            }
        });
        var downloads = Downloads(env, mirror.BaseUrl, engineInstaller);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => downloads.DownloadAsync(model, CancellationToken.None));
        Assert.Contains("larger than expected", error.Message, StringComparison.Ordinal);
        // Thrown by the streaming check (there is no Content-Length): reading stopped at the limit, before the checksum.
        if (!engineInstaller) Assert.Contains($"> {limit} bytes", error.Message, StringComparison.Ordinal);
        Assert.True(mirror.BytesSent < file.SizeBytes * 2, $"{mirror.BytesSent} bytes were sent.");
        AssertNothingInstalled(downloads, model, Path.Combine(env.DataDirectory, "models"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Model_download_redirects_are_followed_only_to_the_mirror_itself_or_allowed_download_hosts(bool engineInstaller)
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var mirror = await LocalServer.StartAsync((context, _) =>
        {
            var path = context.Request.Path.Value ?? "";
            context.Response.StatusCode = 302;
            context.Response.Headers.Location = path.StartsWith("/hop", StringComparison.Ordinal) ? "https://downloads.example.com/model.onnx" : "/hop" + path;
            return Task.CompletedTask;
        });
        var downloads = Downloads(env, mirror.BaseUrl, engineInstaller);
        var model = ModelCatalog.Models[0];
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => downloads.DownloadAsync(model, CancellationToken.None));
        Assert.Contains("Refusing to follow a redirect to downloads.example.com", error.Message, StringComparison.Ordinal);
        // The redirect within the mirror was followed, the one to another host was not.
        Assert.Equal(2, mirror.Requests);
        AssertNothingInstalled(downloads, model, Path.Combine(env.DataDirectory, "models"));
    }

    [Fact]
    public async Task Web_page_fetches_connect_directly_and_model_downloads_never_follow_redirects_automatically()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var factory = env.Services.GetRequiredService<IHttpMessageHandlerFactory>();
        static SocketsHttpHandler Primary(HttpMessageHandler handler)
        {
            while (handler is DelegatingHandler delegating) handler = delegating.InnerHandler!;
            return Assert.IsType<SocketsHttpHandler>(handler);
        }
        var pages = Primary(factory.CreateHandler(Infrastructure.Chat.Web.WebPageFetcher.HttpClientName));
        // Through a proxy the address guard would only see the proxy, not the server of the page.
        Assert.False(pages.UseProxy);
        Assert.False(pages.AllowAutoRedirect);
        Assert.NotNull(pages.ConnectCallback);
        Assert.False(Primary(factory.CreateHandler("models")).AllowAutoRedirect);
    }

    private static IEmbeddingProviderFactory Factory(TestEnvironment env, string id) =>
        env.Services.GetServices<IEmbeddingProviderFactory>().Single(f => f.ProviderId == id);

    private static EmbeddingProviderContext Context(TestEnvironment env) => new() { ModelsDirectory = Path.Combine(env.DataDirectory, "models"), Services = env.Services };

    [Theory]
    [InlineData("ollama", "http://192.0.2.10:11434", false, false)]
    [InlineData("ollama", "http://embeddings.example.org", false, false)]
    [InlineData("ollama", "http://127.0.0.1.example.org:11434", false, false)]
    [InlineData("ollama", "ftp://127.0.0.1/embed", true, false)]
    [InlineData("ollama", "http://127.0.0.1:11434", false, true)]
    [InlineData("ollama", "http://localhost:11434", false, true)]
    [InlineData("ollama", "http://[::1]:11434", false, true)]
    [InlineData("ollama", "https://embeddings.example.org", true, true)]
    [InlineData("openai-compatible", "http://192.0.2.10:1234/v1", false, false)]
    [InlineData("openai-compatible", "http://127.0.0.1:1234/v1", false, true)]
    public async Task Embedding_endpoints_must_be_loopback_unless_the_profile_allows_remote_hosts(string provider, string endpoint, bool allowRemote, bool accepted)
    {
        await using var env = await TestEnvironment.CreateAsync();
        var profile = new EmbeddingProfile { Id = "p", Provider = provider, Model = "m", Endpoint = endpoint, AllowRemoteEndpoint = allowRemote };
        var create = () => Factory(env, provider).Create(profile, Context(env));
        if (accepted) Assert.NotNull(create());
        else Assert.Throws<ArgumentException>(create);
    }

    [Theory]
    [InlineData("ollama", "/api/embed")]
    [InlineData("openai-compatible", "/v1/embeddings")]
    public async Task Embedding_servers_cannot_redirect_requests_elsewhere(string provider, string path)
    {
        await using var env = await TestEnvironment.CreateAsync();
        // The redirect target would answer correctly; it must never receive the source text.
        await using var target = await LocalServer.StartAsync(async (context, _) =>
            await context.Response.WriteAsync("""{"embeddings":[[0.1,0.2,0.3,0.4,0.5,0.6,0.7,0.8]],"data":[{"index":0,"embedding":[0.1,0.2,0.3,0.4,0.5,0.6,0.7,0.8]}]}"""));
        await using var redirecting = await LocalServer.StartAsync((context, _) =>
        {
            context.Response.StatusCode = StatusCodes.Status307TemporaryRedirect;
            context.Response.Headers.Location = target.BaseUrl + path;
            return Task.CompletedTask;
        });
        var profile = new EmbeddingProfile { Id = "p", Provider = provider, Model = "m", Endpoint = redirecting.BaseUrl + (provider == "ollama" ? "" : "/v1") };
        var embedder = Factory(env, provider).Create(profile, Context(env));
        await Assert.ThrowsAsync<HttpRequestException>(() => embedder.EmbedAsync(["confidential source text"], EmbeddingPurpose.Passage, CancellationToken.None));
        Assert.Equal(1, redirecting.Requests);
        Assert.Equal(0, target.Requests);
    }

    [Fact]
    public async Task Web_search_result_pages_are_fetched_from_public_addresses_only()
    {
        // The production policy: loopback (literal or via DNS), private and link-local targets are refused before any byte is sent.
        await using var page = await Chat.LocalHttpServer.StartAsync(async context => await context.Response.WriteAsync("internal page"));
        var fetcher = new Infrastructure.Chat.Web.WebPageFetcher(new HttpClient(Infrastructure.Updates.OutboundHttp.CreateHandler()),
            Infrastructure.Updates.OutboundHttp.IsPublic, defaultPortsOnly: false);
        var limits = new ContextIndex.Modules.Chat.Web.WebFetchLimits(64 * 1024, TimeSpan.FromSeconds(5), AllowHttp: true);
        foreach (var url in new[] { $"http://127.0.0.1:{page.Port}/", $"http://localhost:{page.Port}/", $"http://[::1]:{page.Port}/", "http://169.254.169.254/latest/meta-data/",
                     "http://10.0.0.1/", "http://192.168.1.1/" })
        {
            var error = await Assert.ThrowsAsync<ContextIndex.Modules.Chat.Web.WebFetchException>(() => fetcher.FetchAsync(new Uri(url), limits, CancellationToken.None));
            Assert.Contains("not a public internet address", error.Message, StringComparison.Ordinal);
        }
        Assert.Empty(page.Requests);
    }

    [Fact]
    public async Task Web_search_makes_no_request_until_an_administrator_enables_it()
    {
        await using var searxng = await Chat.LocalHttpServer.StartAsync(async context => await context.Response.WriteAsync("{\"results\":[]}"));
        await using var factory = new Chat.ChatTestFactory();
        await factory.EnsureAdminAsync();
        await factory.ConfigureChatAsync(s => s with { WebSearch = new ContextIndex.Modules.Chat.WebSearchSettings { Enabled = false, Endpoint = searxng.BaseUrl } });
        using var scope = factory.Services.CreateScope();
        var status = await scope.ServiceProvider.GetRequiredService<ContextIndex.Modules.Chat.ChatService>().GetStatusAsync(WebTestFactory.Admin, CancellationToken.None);
        Assert.False(status.WebSearchAvailable);
        Assert.Empty(searxng.Requests);
    }
}
