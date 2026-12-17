// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Simulated Hugging Face (API, resolve endpoint with redirects to a CDN host, range requests) behind the real download service. The handler
/// replaces only the network; host allow-list, redirect checks, checksum, size, header, resume and installation are the production code.
/// </summary>
public sealed class FakeHub : HttpMessageHandler
{
    public const string Repository = "acme/tiny-chat-GGUF";
    public const string Commit = "0123456789abcdef0123456789abcdef01234567";
    public const string File = "tiny-chat-Q4_K_M.gguf";
    public const string ProjectorFile = "mmproj-tiny-chat-Q8_0.gguf";
    public static readonly byte[] Projector = [.. "GGUF"u8, .. CreateContent().Take(1000)];
    public static readonly string ProjectorSha256 = Convert.ToHexStringLower(SHA256.HashData(Projector));
    public static readonly byte[] Content = CreateContent();
    public static readonly string Sha256 = Convert.ToHexStringLower(SHA256.HashData(Content));

    public ConcurrentQueue<HttpRequestMessage> Requests { get; } = new();
    /// <summary>Where /resolve/ redirects to (default: an allowed CDN host).</summary>
    public string RedirectTarget { get; set; } = "https://us.aws.cdn.hf.co/xet-bridge-us/blob";
    public bool SupportRanges { get; set; } = true;
    public bool CorruptContent { get; set; }
    /// <summary>Bytes served before the connection "breaks" (simulated cancellation point), 0 = all.</summary>
    public int StopAfter { get; set; }
    public TaskCompletionSource StopReached { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public string? LfsSha { get; set; } = null;
    public bool Gated { get; set; }

    public void ResetStop()
    {
        StopAfter = 0;
        StopReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private static byte[] CreateContent()
    {
        var bytes = new byte[300_000];
        new Random(42).NextBytes(bytes);
        "GGUF"u8.CopyTo(bytes);
        return bytes;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        var uri = request.RequestUri!;
        if (uri.Host == "huggingface.co" && uri.AbsolutePath == $"/api/models/{Repository}/revision/main")
            return Json($$"""{"sha":"{{Commit}}","gated":{{(Gated ? "\"manual\"" : "false")}},"tags":["gguf","license:apache-2.0"]}""");
        if (uri.Host == "huggingface.co" && uri.AbsolutePath == $"/api/models/{Repository}/tree/{Commit}")
        {
            if (Gated && request.Headers.Authorization is null) return new HttpResponseMessage(HttpStatusCode.Forbidden);
            return Json($$$"""
                [{"type":"file","path":"{{{File}}}","size":{{{Content.Length}}},"lfs":{"oid":"{{{LfsSha ?? Sha256}}}","size":{{{Content.Length}}}}},
                 {"type":"file","path":"tiny-chat-Q8_0-00001-of-00002.gguf","size":10,"lfs":{"oid":"{{{new string('a', 64)}}}","size":10}},
                 {"type":"file","path":"mmproj-F16.gguf","size":10,"lfs":{"oid":"{{{new string('b', 64)}}}","size":10}},
                 {"type":"file","path":"README.md","size":10}]
                """);
        }
        if (uri.Host == "huggingface.co" && uri.AbsolutePath == $"/{Repository}/resolve/{Commit}/{File}")
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri(RedirectTarget);
            redirect.Headers.TryAddWithoutValidation("X-Linked-ETag", $"\"{LfsSha ?? Sha256}\"");
            return redirect;
        }
        if (uri.Host == "huggingface.co" && uri.AbsolutePath == $"/{Repository}/resolve/{Commit}/{ProjectorFile}")
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri("https://us.aws.cdn.hf.co/projector");
            return redirect;
        }
        if (uri.Host == "us.aws.cdn.hf.co" && uri.AbsolutePath == "/projector") return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Projector) };
        if (uri.Host == "us.aws.cdn.hf.co")
        {
            var data = CorruptContent ? Content.Select((b, i) => i == 1000 ? (byte)(b ^ 0xFF) : b).ToArray() : Content;
            var from = 0L;
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            if (SupportRanges && request.Headers.Range?.Ranges.FirstOrDefault() is { From: { } start })
            {
                from = start;
                response.StatusCode = HttpStatusCode.PartialContent;
            }
            var slice = data[(int)from..];
            if (StopAfter > 0 && StopAfter < slice.Length)
            {
                response.Content = new StreamContent(new BreakingStream(slice, StopAfter, StopReached));
                response.Content.Headers.ContentLength = slice.Length;
            }
            else response.Content = new ByteArrayContent(slice);
            if (response.StatusCode == HttpStatusCode.PartialContent)
                response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, data.Length - 1, data.Length);
            return await Task.FromResult(response);
        }
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>Serves <c>limit</c> bytes, then blocks until the read is cancelled.</summary>
    private sealed class BreakingStream(byte[] data, int limit, TaskCompletionSource reached) : Stream
    {
        private int position;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => data.Length;
        public override long Position { get => position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (position >= limit)
            {
                reached.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            var count = Math.Min(buffer.Length, limit - position);
            data.AsMemory(position, count).CopyTo(buffer);
            position += count;
            return count;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

public sealed class ChatDownloadFactory : ChatTestFactory
{
    public FakeHub Hub { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        base.ConfigureTestServices(services);
        services.AddHttpClient(HuggingFaceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Hub);
        services.Configure<HttpClientFactoryOptions>(HuggingFaceClient.HttpClientName, o => o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = Hub));
    }
}

/// <summary>Model downloads: allow-list and redirects, path traversal, license, checksum, size, header, cancel and resume, removal, audit.</summary>
public sealed class ChatDownloadTests : IAsyncLifetime
{
    private readonly ChatDownloadFactory factory = new();
    private ChatModelDownloadService Downloads => factory.Services.GetRequiredService<ChatModelDownloadService>();
    private ChatModelStore Store => factory.Services.GetRequiredService<ChatModelStore>();
    private static readonly ChatModelDownloadRequest Request = new() { Repository = FakeHub.Repository, FileName = FakeHub.File, LicenseAccepted = true };

    public async ValueTask InitializeAsync() => await factory.EnsureAdminAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    private async Task<ChatDownloadProgress> WaitAsync(string id, params string[] states)
    {
        for (var i = 0; i < 400; i++)
        {
            if (Downloads.Get(id) is { } progress && states.Contains(progress.State)) return progress;
            await Task.Delay(25);
        }
        throw new TimeoutException($"{id}: {Downloads.Get(id)?.State} {Downloads.Get(id)?.Error}");
    }

    [Fact]
    public async Task A_repository_file_is_resolved_pinned_downloaded_verified_and_installed_atomically()
    {
        var resolved = await Downloads.ResolveAsync(Request with { LicenseAccepted = false }, CancellationToken.None);
        Assert.Equal(FakeHub.Commit, resolved.Revision);
        Assert.Equal(FakeHub.Sha256, resolved.Sha256);
        Assert.Equal(FakeHub.Content.Length, resolved.SizeBytes);
        Assert.Equal("apache-2.0", resolved.License);

        var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
        var done = await WaitAsync(started.ModelId, ChatDownloadStates.Completed, ChatDownloadStates.Failed);
        Assert.Equal(ChatDownloadStates.Completed, done.State);
        var installed = Assert.Single(Store.List(), m => m.Id == started.ModelId);
        Assert.True(installed.Verified);
        Assert.Equal(FakeHub.Sha256, installed.Sha256);
        Assert.Equal(FakeHub.Commit, installed.Revision);
        Assert.Equal("admin", installed.LicenseAcceptedBy);
        Assert.Equal(FakeHub.Content, await File.ReadAllBytesAsync(installed.FilePath));
        // No staging leftovers; the file sits in its own folder inside the models directory.
        Assert.False(Directory.Exists(Path.Combine(Store.ModelsDirectory, ".downloads", started.ModelId)));
        Assert.StartsWith(Path.GetFullPath(Store.ModelsDirectory), Path.GetFullPath(installed.FilePath), StringComparison.Ordinal);
        // Audited: license acceptance, start, installation.
        using var scope = factory.Services.CreateScope();
        var audit = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.Where(a => a.Target == "chat-model:" + started.ModelId)
            .Select(a => a.Action).ToListAsync();
        Assert.Contains("chat.model-license-accepted", audit);
        Assert.Contains("chat.model-download-started", audit);
        Assert.Contains("chat.model-installed", audit);

        var verified = await Downloads.VerifyAsync(started.ModelId, "admin", null, CancellationToken.None);
        Assert.True(verified.Valid, verified.Message);
        Assert.True(await Downloads.DeleteModelAsync(started.ModelId, "admin", null));
        Assert.Null(Store.Find(started.ModelId));
    }

    [Fact]
    public async Task A_vision_model_is_installed_with_its_verified_projector_or_not_at_all()
    {
        var resolved = await Downloads.ResolveAsync(Request, CancellationToken.None);
        var projector = new ChatCatalogProjector { FileName = FakeHub.ProjectorFile, Sha256 = FakeHub.ProjectorSha256, SizeBytes = FakeHub.Projector.Length };
        using var first = new CancellationTokenSource();
        await Downloads.RunAsync(resolved with { Projector = projector with { Sha256 = new string('0', 64) } }, "admin", null, first);
        Assert.Equal(ChatDownloadStates.Failed, Downloads.Get(resolved.ModelId)!.State);
        Assert.Null(Store.Find(resolved.ModelId));

        using var second = new CancellationTokenSource();
        await Downloads.RunAsync(resolved with { Projector = projector }, "admin", null, second);
        // The failed run left its progress behind; a new start replaces it.
        var started = Store.Find(resolved.ModelId)!;
        Assert.Equal(FakeHub.ProjectorFile, started.ProjectorFileName);
        Assert.True(started.Vision);
        Assert.Equal(FakeHub.Content.Length, started.SizeBytes);
        Assert.Equal(FakeHub.Projector, await File.ReadAllBytesAsync(Path.Combine(Path.GetDirectoryName(started.FilePath)!, FakeHub.ProjectorFile)));
    }

    [Fact]
    public async Task The_license_must_be_accepted()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Downloads.StartAsync(Request with { LicenseAccepted = false }, "admin", null, CancellationToken.None));
        Assert.Contains("license", error.Message, StringComparison.OrdinalIgnoreCase);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Downloads.StartAsync(new ChatModelDownloadRequest { CatalogId = "qwen3-4b-q4km" }, "admin", null, CancellationToken.None));
    }

    [Fact]
    public async Task A_download_can_be_retried_as_soon_as_its_failure_is_announced()
    {
        var stillRunning = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Downloads.Changed += p => { if (p.State == ChatDownloadStates.Failed) stillRunning.TrySetResult(Downloads.IsRunning(p.ModelId)); };
        factory.Hub.CorruptContent = true;
        try
        {
            await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
            Assert.False(await stillRunning.Task.WaitAsync(TimeSpan.FromSeconds(30)));
        }
        finally
        {
            factory.Hub.CorruptContent = false;
        }
        var retry = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
        var done = await WaitAsync(retry.ModelId, ChatDownloadStates.Completed, ChatDownloadStates.Failed);
        Assert.Equal(ChatDownloadStates.Completed, done.State);
    }

    [Fact]
    public async Task A_checksum_mismatch_discards_the_file()
    {
        factory.Hub.CorruptContent = true;
        try
        {
            var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
            var failed = await WaitAsync(started.ModelId, ChatDownloadStates.Failed, ChatDownloadStates.Completed);
            Assert.Equal(ChatDownloadStates.Failed, failed.State);
            Assert.Contains("Checksum mismatch", failed.Error, StringComparison.Ordinal);
            Assert.Null(Store.Find(started.ModelId));
            Assert.False(File.Exists(Path.Combine(Store.ModelsDirectory, ".downloads", started.ModelId, FakeHub.File + ".partial")));
        }
        finally
        {
            factory.Hub.CorruptContent = false;
        }
    }

    [Fact]
    public async Task A_redirect_announcing_another_checksum_is_refused_before_any_byte_is_written()
    {
        factory.Hub.LfsSha = null;
        var resolved = await Downloads.ResolveAsync(Request, CancellationToken.None);
        using var cts = new CancellationTokenSource();
        await Downloads.RunAsync(resolved with { Sha256 = new string('c', 64) }, "admin", null, cts);
        var failed = Downloads.Get(resolved.ModelId);
        Assert.Equal(ChatDownloadStates.Failed, failed!.State);
        Assert.Contains("Checksum mismatch", failed.Error, StringComparison.Ordinal);
        Assert.Equal(0, failed.BytesReceived);
    }

    [Theory]
    [InlineData("https://evil.example/blob")]
    [InlineData("http://us.aws.cdn.hf.co/blob")]
    [InlineData("https://huggingface.co.evil.example/blob")]
    [InlineData("https://user:pass@us.aws.cdn.hf.co/blob")]
    [InlineData("https://us.aws.cdn.hf.co:8443/blob")]
    public async Task Redirects_to_hosts_outside_the_allow_list_are_refused(string target)
    {
        factory.Hub.RedirectTarget = target;
        try
        {
            var resolved = await Downloads.ResolveAsync(Request, CancellationToken.None);
            using var cts = new CancellationTokenSource();
            await Downloads.RunAsync(resolved, "admin", null, cts);
            var failed = Downloads.Get(resolved.ModelId)!;
            Assert.Equal(ChatDownloadStates.Failed, failed.State);
            Assert.Contains("Refusing to download", failed.Error, StringComparison.Ordinal);
            Assert.DoesNotContain(factory.Hub.Requests, r => r.RequestUri!.Host.Contains("evil", StringComparison.Ordinal));
        }
        finally
        {
            factory.Hub.RedirectTarget = "https://us.aws.cdn.hf.co/xet-bridge-us/blob";
        }
    }

    [Theory]
    [InlineData("../../etc/passwd.gguf")]
    [InlineData("models/../../x.gguf")]
    [InlineData("/absolute.gguf")]
    [InlineData("C:\\windows\\x.gguf")]
    [InlineData("model.bin")]
    [InlineData(".hidden.gguf")]
    [InlineData("tiny-chat-Q8_0-00001-of-00002.gguf")]
    [InlineData("mmproj-F16.gguf")]
    public async Task Unsafe_or_unusable_file_names_are_refused(string file)
    {
        await Assert.ThrowsAnyAsync<Exception>(() => Downloads.ResolveAsync(Request with { FileName = file }, CancellationToken.None));
    }

    [Theory]
    [InlineData("http://huggingface.co/acme/tiny-chat-GGUF/resolve/main/tiny-chat-Q4_K_M.gguf")]
    [InlineData("https://evil.example/acme/tiny-chat-GGUF/resolve/main/tiny-chat-Q4_K_M.gguf")]
    [InlineData("https://huggingface.co/acme/tiny-chat-GGUF/resolve/main/../../x.gguf")]
    [InlineData("https://huggingface.co/acme/tiny-chat-GGUF/raw/main/tiny-chat-Q4_K_M.gguf")]
    [InlineData("https://huggingface.co:444/acme/tiny-chat-GGUF/resolve/main/tiny-chat-Q4_K_M.gguf")]
    [InlineData("https://user@huggingface.co/acme/tiny-chat-GGUF/resolve/main/tiny-chat-Q4_K_M.gguf")]
    [InlineData("https://huggingface.co/acme/tiny-chat-GGUF/resolve/main/model.safetensors")]
    public void Direct_links_must_be_https_huggingface_gguf_files(string url) =>
        Assert.Throws<ArgumentException>(() => HuggingFaceClient.ParseFileUrl(url));

    [Fact]
    public async Task A_direct_link_is_resolved_to_the_commit_and_checksum()
    {
        var resolved = await Downloads.ResolveAsync(new ChatModelDownloadRequest { Url = $"https://huggingface.co/{FakeHub.Repository}/blob/main/{FakeHub.File}?download=true" },
            CancellationToken.None);
        Assert.Equal(FakeHub.Commit, resolved.Revision);
        Assert.Equal(FakeHub.Sha256, resolved.Sha256);
    }

    [Fact]
    public void Host_allow_list_supports_exact_names_and_subdomain_wildcards()
    {
        string[] allowed = ["huggingface.co", "*.hf.co"];
        Assert.True(ChatModelDownloadService.HostAllowed("huggingface.co", allowed));
        Assert.True(ChatModelDownloadService.HostAllowed("us.aws.cdn.hf.co", allowed));
        Assert.False(ChatModelDownloadService.HostAllowed("hf.co.evil.example", allowed));
        Assert.False(ChatModelDownloadService.HostAllowed("evilhf.co", allowed));
        Assert.False(ChatModelDownloadService.HostAllowed("huggingface.co.evil.example", allowed));
        Assert.False(ChatModelDownloadService.HostAllowed("cdn.huggingface.co", allowed));
    }

    [Fact]
    public async Task A_cancelled_download_keeps_its_partial_file_and_resumes_with_a_range_request()
    {
        factory.Hub.StopAfter = 120_000;
        var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
        await factory.Hub.StopReached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(400);
        Assert.True(await Downloads.CancelAsync(started.ModelId, discard: false, "admin", null));
        var paused = await WaitAsync(started.ModelId, ChatDownloadStates.Paused);
        Assert.True(paused.Resumable);
        Assert.Equal(120_000, paused.BytesReceived);
        Assert.Null(Store.Find(started.ModelId));

        factory.Hub.ResetStop();
        var before = factory.Hub.Requests.Count;
        var resumed = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
        var done = await WaitAsync(resumed.ModelId, ChatDownloadStates.Completed, ChatDownloadStates.Failed);
        Assert.Equal(ChatDownloadStates.Completed, done.State);
        Assert.True(done.Resumed);
        var range = factory.Hub.Requests.Skip(before).Last(r => r.RequestUri!.Host == "us.aws.cdn.hf.co").Headers.Range!.Ranges.Single();
        Assert.Equal(120_000, range.From);
        Assert.Equal(FakeHub.Content, await File.ReadAllBytesAsync(Store.Find(resumed.ModelId)!.FilePath));
        await Downloads.DeleteModelAsync(resumed.ModelId, "admin", null);
    }

    [Fact]
    public async Task Without_range_support_a_resume_starts_over_and_still_verifies()
    {
        factory.Hub.StopAfter = 50_000;
        var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
        await factory.Hub.StopReached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(300);
        await Downloads.CancelAsync(started.ModelId, discard: false, "admin", null);
        await WaitAsync(started.ModelId, ChatDownloadStates.Paused);
        factory.Hub.ResetStop();
        factory.Hub.SupportRanges = false;
        try
        {
            var resumed = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
            var done = await WaitAsync(resumed.ModelId, ChatDownloadStates.Completed, ChatDownloadStates.Failed);
            Assert.Equal(ChatDownloadStates.Completed, done.State);
            Assert.False(done.Resumed);
            Assert.Equal(FakeHub.Sha256, Store.Find(resumed.ModelId)!.Sha256);
            await Downloads.DeleteModelAsync(resumed.ModelId, "admin", null);
        }
        finally
        {
            factory.Hub.SupportRanges = true;
        }
    }

    [Fact]
    public async Task Discarding_removes_the_partial_download()
    {
        factory.Hub.StopAfter = 40_000;
        var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
        await factory.Hub.StopReached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(await Downloads.CancelAsync(started.ModelId, discard: true, "admin", null));
        factory.Hub.ResetStop();
        Assert.False(Directory.Exists(Path.Combine(Store.ModelsDirectory, ".downloads", started.ModelId)));
        Assert.DoesNotContain(Downloads.List(), d => d.ModelId == started.ModelId && d.State == ChatDownloadStates.Paused);
    }

    [Fact]
    public async Task Gated_repositories_need_a_token_that_is_only_sent_to_huggingface()
    {
        factory.Hub.Gated = true;
        try
        {
            var gated = await Assert.ThrowsAsync<InvalidOperationException>(() => Downloads.ResolveAsync(Request, CancellationToken.None));
            Assert.Contains("gated", gated.Message, StringComparison.Ordinal);

            var secrets = factory.Services.GetRequiredService<ContextIndex.Modules.Chat.IChatSecretStore>();
            await secrets.SetAsync(ContextIndex.Modules.Chat.ChatSecrets.HuggingFaceToken, "hf_testtoken1234567890abcdef", "admin", null);
            var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
            await WaitAsync(started.ModelId, ChatDownloadStates.Completed, ChatDownloadStates.Failed);
            Assert.All(factory.Hub.Requests.Where(r => r.RequestUri!.Host != "huggingface.co"), r => Assert.Null(r.Headers.Authorization));
            Assert.Contains(factory.Hub.Requests, r => r.RequestUri!.Host == "huggingface.co" && r.Headers.Authorization?.Parameter == "hf_testtoken1234567890abcdef");
            // Stored encrypted.
            using var scope = factory.Services.CreateScope();
            var row = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().Settings.SingleAsync(s => s.Key == "chat.secret." + ContextIndex.Modules.Chat.ChatSecrets.HuggingFaceToken);
            Assert.DoesNotContain("hf_testtoken", row.Value, StringComparison.Ordinal);
            await secrets.SetAsync(ContextIndex.Modules.Chat.ChatSecrets.HuggingFaceToken, null, "admin", null);
            await Downloads.DeleteModelAsync(started.ModelId, "admin", null);
        }
        finally
        {
            factory.Hub.Gated = false;
        }
    }

    [Fact]
    public async Task Repository_listing_marks_split_and_projector_files_unsupported()
    {
        var repository = await factory.Services.GetRequiredService<HuggingFaceClient>().GetRepositoryAsync(FakeHub.Repository, null, CancellationToken.None);
        Assert.Equal(FakeHub.Commit, repository.Commit);
        Assert.True(Assert.Single(repository.Files, f => f.Path == FakeHub.File).Supported);
        Assert.False(Assert.Single(repository.Files, f => f.Path.Contains("00001-of", StringComparison.Ordinal)).Supported);
        Assert.False(Assert.Single(repository.Files, f => f.Path.StartsWith("mmproj", StringComparison.Ordinal)).Supported);
        Assert.DoesNotContain(repository.Files, f => f.Path == "README.md");
    }

    [Fact]
    public async Task The_real_outbound_handler_refuses_non_public_addresses()
    {
        using var client = new HttpClient(Infrastructure.Updates.OutboundHttp.CreateHandler());
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://127.0.0.1/api/models"));
        Assert.Contains("public address", error.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://169.254.169.254/latest/meta-data"));
    }

    [Fact]
    public void Catalog_entries_are_pinned_and_well_formed()
    {
        Assert.Equal(ChatModelCatalog.Models.Count, ChatModelCatalog.Models.Select(m => m.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var model in ChatModelCatalog.Models)
        {
            Assert.Matches("^[0-9a-f]{40}$", model.Revision);
            Assert.Matches("^[0-9a-f]{64}$", model.Sha256);
            Assert.True(model.SizeBytes > 100_000_000, model.Id);
            Assert.EndsWith(".gguf", model.FileName, StringComparison.Ordinal);
            Assert.StartsWith("https://huggingface.co/", model.Repository, StringComparison.Ordinal);
            Assert.Equal(ChatModelCatalog.SafeId(model.Id), model.Id);
            Assert.Null(HuggingFaceClient.FileProblem(model.FileName));
            Assert.True(model.Layers > 0 && model.KeyValueHeads > 0 && model.HeadDimension > 0, model.Id);
            Assert.False(string.IsNullOrWhiteSpace(model.License));
            Assert.StartsWith("https://", model.LicenseUrl, StringComparison.Ordinal);
            if (model.Projector is { } projector)
            {
                Assert.True(model.Vision);
                Assert.Matches("^[0-9a-f]{64}$", projector.Sha256);
                Assert.True(projector.SizeBytes > 100_000_000 && ContextIndex.Modules.Chat.Models.ModelVision.IsProjectorFile(projector.FileName), model.Id);
            }
        }
        // The evaluated families are present.
        foreach (var family in new[] { "qwen3-4b", "gemma-3-4b", "phi-4-mini", "granite" })
            Assert.Contains(ChatModelCatalog.Models, m => m.Id.StartsWith(family, StringComparison.Ordinal));
        Assert.True(ChatModelCatalog.Find("gemma-3-4b-it-q4km")!.SpecialLicenseTerms);
    }
}
