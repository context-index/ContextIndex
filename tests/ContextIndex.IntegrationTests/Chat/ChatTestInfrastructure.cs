using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// A deterministic chat provider (<c>fake:</c> models) that records every prompt. The answer quotes the first line of each source and cites it;
/// questions containing "fabricate" cite a source that was never retrieved, "slow" streams slowly (for stop/queue tests).
/// </summary>
public sealed partial class FakeChatBackend : IChatBackend
{
    public const string Model = "fake:echo";
    public ConcurrentQueue<GenerationRequest> Requests { get; } = new();
    public int Calls => Requests.Count;
    public TimeSpan SlowDelay { get; set; } = TimeSpan.FromMilliseconds(150);
    public string Provider => "fake";

    public Task<IReadOnlyList<ChatModelOption>> ListModelsAsync(ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ChatModelOption>>([new ChatModelOption { Ref = Model, DisplayName = "Fake echo", Provider = Provider, Available = true }]);

    public Task<ModelAvailability> CheckAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult(model.Name == "echo" ? ModelAvailability.Yes : new ModelAvailability(false, "unknown fake model"));

    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        var turn = request.Messages[^1].Content;
        var question = turn[(turn.LastIndexOf("Question: ", StringComparison.Ordinal) + "Question: ".Length)..];
        var sources = SourcePattern().Matches(turn).Select(m => (Id: m.Groups["id"].Value, Text: m.Groups["text"].Value.Trim())).ToList();
        var parts = new List<string>();
        if (question.Contains("slow", StringComparison.OrdinalIgnoreCase))
            parts.AddRange(Enumerable.Range(1, 40).Select(i => $"word{i} "));
        foreach (var source in sources.Take(2))
            parts.Add($"{source.Text.Split('\n')[0].Trim()} [{source.Id}]. ");
        if (question.Contains("fabricate", StringComparison.OrdinalIgnoreCase)) parts.Add("See also [S99] and `docs/invented.md`.");
        stats.PromptTokens = request.Messages.Sum(m => TokenEstimator.Estimate(m.Content));
        foreach (var part in parts)
        {
            if (question.Contains("slow", StringComparison.OrdinalIgnoreCase)) await Task.Delay(SlowDelay, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            stats.CompletionTokens++;
            yield return part;
        }
    }

    [GeneratedRegex("<source id=\"(?<id>S\\d+)\"[^>]*>\\n(?<text>[\\s\\S]*?)\\n</source-", RegexOptions.CultureInvariant)]
    private static partial Regex SourcePattern();
}

/// <summary>The web host with the fake provider, deterministic hash embeddings and helpers for chat tests.</summary>
public class ChatTestFactory : WebTestFactory
{
    public FakeChatBackend Fake => Services.GetRequiredService<FakeChatBackend>();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<FakeChatBackend>();
        services.AddSingleton<IChatBackend>(sp => sp.GetRequiredService<FakeChatBackend>());
        services.AddSingleton<IEmbeddingProviderFactory, HashEmbeddingProviderFactory>();
    }

    public async Task UseHashEmbeddingsAsync()
    {
        using var scope = Services.CreateScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>();
        var profile = (await profiles.GetDefaultAsync())!;
        profile.Provider = HashEmbeddingProviderFactory.Id;
        profile.Model = "hash-test";
        profile.Dimensions = 64;
        profile.Revision = null;
        profile.QueryPrefix = profile.PassagePrefix = null;
        await profiles.SaveAsync(profile);
        scope.ServiceProvider.GetRequiredService<IEmbeddingService>().Invalidate();
    }

    public async Task ConfigureChatAsync(Func<ChatSettings, ChatSettings>? change = null)
    {
        var store = Services.GetRequiredService<ChatSettingsStore>();
        var settings = new ChatSettings { Enabled = true, DefaultModel = FakeChatBackend.Model };
        if (change is not null) settings = change(settings);
        await store.SaveAsync(settings, "test", null);
    }

    /// <summary>Reads an SSE answer stream into its events.</summary>
    public static async Task<List<ChatStreamEvent>> ReadEventsAsync(HttpResponseMessage response)
    {
        var events = new List<ChatStreamEvent>();
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var reader = new StreamReader(stream);
        while (await reader.ReadLineAsync() is { } line)
        {
            if (!line.StartsWith("data: ", StringComparison.Ordinal)) continue;
            events.Add(JsonSerializer.Deserialize<ChatStreamEvent>(line[6..], options)!);
        }
        return events;
    }

    public static async Task<ChatConversationDetails> CreateConversationAsync(HttpClient client, object request)
    {
        var response = await client.PostAsJsonAsync("/api/v1/chat/conversations", request);
        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChatConversationDetails>(JsonOptions))!;
    }

    public static readonly JsonSerializerOptions JsonOptions = CreateJson();

    private static JsonSerializerOptions CreateJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        return options;
    }
}
