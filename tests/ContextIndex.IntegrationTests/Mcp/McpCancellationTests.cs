using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Sqlite;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace ContextIndex.IntegrationTests.Mcp;

/// <summary>
/// A knowledge reader whose entity lookups for the name <see cref="BlockingName"/> never finish on their own: they wait
/// for cancellation and report that the server-side work observed it.
/// </summary>
public sealed class BlockingKnowledgeReader(IKnowledgeIndexReader inner) : IKnowledgeIndexReader
{
    public const string BlockingName = "block-until-cancelled";

    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<IReadOnlyList<EntityRecord>> FindEntitiesAsync(EntityQuery query, CancellationToken cancellationToken)
    {
        if (query.NameContains != BlockingName && query.ExactName != BlockingName) return await inner.FindEntitiesAsync(query, cancellationToken);
        Started.TrySetResult();
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            Cancelled.TrySetResult();
            throw;
        }
        return [];
    }

    public Task<IReadOnlyList<ChunkScore>> KeywordSearchAsync(KeywordSearchRequest request, CancellationToken cancellationToken) => inner.KeywordSearchAsync(request, cancellationToken);
    public Task<IReadOnlyList<ChunkScore>> VectorSearchAsync(VectorSearchRequest request, CancellationToken cancellationToken) => inner.VectorSearchAsync(request, cancellationToken);
    public Task<IReadOnlyList<ChunkRecord>> GetChunksAsync(IReadOnlyCollection<long> chunkIds, CancellationToken cancellationToken) => inner.GetChunksAsync(chunkIds, cancellationToken);
    public Task<IReadOnlyList<ChunkRecord>> GetDocumentChunksAsync(long documentId, CancellationToken cancellationToken) => inner.GetDocumentChunksAsync(documentId, cancellationToken);
    public Task<DocumentRecord?> GetDocumentAsync(long documentId, bool includeContent, CancellationToken cancellationToken) => inner.GetDocumentAsync(documentId, includeContent, cancellationToken);
    public Task<IReadOnlyList<DocumentRecord>> GetDocumentsAsync(IReadOnlyCollection<long> documentIds, CancellationToken cancellationToken) => inner.GetDocumentsAsync(documentIds, cancellationToken);
    public Task<DocumentRecord?> FindDocumentByPathAsync(string projectId, string path, bool includeContent, CancellationToken cancellationToken) =>
        inner.FindDocumentByPathAsync(projectId, path, includeContent, cancellationToken);
    public Task<IReadOnlyList<DocumentRecord>> ListDocumentsAsync(DocumentListQuery query, CancellationToken cancellationToken) => inner.ListDocumentsAsync(query, cancellationToken);
    public Task<IReadOnlyList<RelationRecord>> GetRelationsAsync(RelationQuery query, CancellationToken cancellationToken) => inner.GetRelationsAsync(query, cancellationToken);
    public Task<IReadOnlyList<SectionRecord>> GetSectionsAsync(string projectId, long? documentId, CancellationToken cancellationToken) => inner.GetSectionsAsync(projectId, documentId, cancellationToken);
    public Task<IReadOnlyList<ProjectKnowledgeStatistics>> GetStatisticsAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken) => inner.GetStatisticsAsync(projectIds, cancellationToken);
    public Task<StorageInfo> GetStorageInfoAsync(CancellationToken cancellationToken) => inner.GetStorageInfoAsync(cancellationToken);
    public Task<long> GetGenerationAsync(CancellationToken cancellationToken) => inner.GetGenerationAsync(cancellationToken);
}

/// <summary>The web host with a knowledge reader that blocks one lookup until it is cancelled.</summary>
public sealed class McpCancellationFixture : ContextIndexWebFactory, IAsyncLifetime
{
    public string Key { get; private set; } = "";
    public BlockingKnowledgeReader Reader => (BlockingKnowledgeReader)Services.GetRequiredService<IKnowledgeIndexReader>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.AddSingleton<IKnowledgeIndexReader>(sp => new BlockingKnowledgeReader(sp.GetRequiredService<ContextIndex.Infrastructure.Storage.KnowledgeStoreRouter>())));
    }

    public async ValueTask InitializeAsync()
    {
        var admin = await EnsureInitializedAsync();
        await ShopSystemCorpus.CreateAndIndexAsync(Services, Path.Combine(Root, "sources", "shop-system"));
        Key = await CreateApiKeyAsync(admin);
    }

    public async Task<McpClient> ConnectAsync()
    {
        var http = CreateClient();
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(http.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["X-Api-Key"] = Key }, Name = "contextindex-cancel-test",
        }, http, ownsHttpClient: true);
        return await McpClient.CreateAsync(transport, cancellationToken: TestContext.Current.CancellationToken);
    }
}

/// <summary>Cancelling a long MCP tool call on the client stops the server-side work, and the server keeps serving.</summary>
public sealed class McpCancellationTests(McpCancellationFixture host) : IClassFixture<McpCancellationFixture>
{
    [Fact]
    public async Task Cancelling_a_tool_call_cancels_the_server_side_work()
    {
        await using var client = await host.ConnectAsync();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var call = client.CallToolAsync("find_entities", new Dictionary<string, object?> { ["name"] = BlockingKnowledgeReader.BlockingName },
            cancellationToken: cancel.Token).AsTask();

        await host.Reader.Started.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.False(call.IsCompleted);
        cancel.Cancel();

        // The client gives up immediately (with the in-memory test server the aborted request surfaces as status 499).
        var error = await Record.ExceptionAsync(() => call.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        Assert.True(error is OperationCanceledException or HttpRequestException { StatusCode: (System.Net.HttpStatusCode)499 }, error?.ToString());
        // The server observed the cancellation (the blocked lookup was released by its cancellation token, not by a timeout).
        await host.Reader.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // The server keeps answering other calls.
        var result = await McpTestSupport.CallOkAsync(client, "find_entities", new() { ["name"] = "Orders" });
        Assert.NotEmpty(result.GetProperty("entities").EnumerateArray());
    }
}
