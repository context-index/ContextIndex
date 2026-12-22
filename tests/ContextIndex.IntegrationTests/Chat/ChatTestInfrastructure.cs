// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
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
/// A deterministic chat provider (<c>fake:</c> models) that records every prompt. The answer has one paragraph per source (at most three) that
/// quotes the source's first line and cites it; without sources it answers "Model answer: ..." from "general knowledge". Questions containing
/// "fabricate" cite a source that was never retrieved, "note" add a paragraph without a citation, "slow" streams slowly (for stop/queue tests).
/// <c>fake:second</c> is a second model for model selection tests. <c>fake:smart</c> can reason (a <c>&lt;think&gt;</c> block when the request asks
/// for thinking) and call tools: a question with "toolcall:&lt;tool&gt; &lt;project&gt;" makes it call that tool first; after the tool response it
/// answers with the first line of the project data and its id.
/// </summary>
public sealed partial class FakeChatBackend : IChatBackend
{
    public const string Model = "fake:echo";
    public const string Second = "fake:second";
    public const string Smart = "fake:smart";
    public ConcurrentQueue<GenerationRequest> Requests { get; } = new();
    public int Calls => Requests.Count;
    public TimeSpan SlowDelay { get; set; } = TimeSpan.FromMilliseconds(150);
    public string Provider => "fake";
    public bool Images { get; set; } = true;
    public bool AcceptsImages => Images;

    public Task<IReadOnlyList<ChatModelOption>> ListModelsAsync(ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ChatModelOption>>(
        [
            new ChatModelOption { Ref = Model, DisplayName = "Fake echo", Provider = Provider, Available = true },
            new ChatModelOption { Ref = Second, DisplayName = "Fake second", Provider = Provider, Available = true },
            new ChatModelOption { Ref = Smart, DisplayName = "Fake smart", Provider = Provider, Available = true, Reasoning = true, Tools = true },
        ]);

    public Task<ModelAvailability> CheckAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult(model.Name is "echo" or "second" or "smart" ? ModelAvailability.Yes : new ModelAvailability(false, "unknown fake model"));

    public ChatModelCapabilities Capabilities(ChatModelRef model) =>
        model.Name == "smart" ? new ChatModelCapabilities(Reasoning: true, ReasoningSwitch: false, Tools: true) : ChatModelCapabilities.None;

    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        if (request.Model.Name == "smart")
        {
            await foreach (var piece in SmartAsync(request, stats, cancellationToken)) yield return piece;
            yield break;
        }
        var turn = request.Messages[^1].Content;
        var marker = turn.LastIndexOf("Question: ", StringComparison.Ordinal);
        var question = marker < 0 ? turn : turn[(marker + "Question: ".Length)..];
        var sources = SourcePattern().Matches(turn).Select(m => (Id: m.Groups["id"].Value, Text: m.Groups["text"].Value.Trim())).ToList();
        var parts = new List<string>();
        if (question.Contains("slow", StringComparison.OrdinalIgnoreCase))
            parts.AddRange(Enumerable.Range(1, 40).Select(i => $"word{i} "));
        // At most two project passages and two web results, one paragraph each.
        var content = sources.Where(s => s.Id[0] is 'P' or 'S').Take(2).Concat(sources.Where(s => s.Id[0] == 'W').Take(2)).ToList();
        if (content.Count == 0) parts.Add($"Model answer: {question.Split('\n')[0].Trim()}");
        foreach (var source in content)
            parts.Add((parts.Count > 0 ? "\n\n" : "") + $"{source.Text.Split('\n')[0].TrimStart('#', ' ', '-').Trim()} [{source.Id}].");
        foreach (var memory in sources.Where(s => s.Id.StartsWith('M')))
            parts.Add($"\n\nFrom memory: {memory.Text.Split('\n')[0].Trim()} [{memory.Id}].");
        if (question.Contains("note", StringComparison.OrdinalIgnoreCase)) parts.Add("\n\nA general note without a source.");
        if (question.Contains("fabricate", StringComparison.OrdinalIgnoreCase)) parts.Add("\n\nSee also [P99] and `docs/invented.md`.");
        stats.PromptTokens = request.Messages.Sum(m => TokenEstimator.Estimate(m.Content));
        foreach (var part in parts)
        {
            if (question.Contains("slow", StringComparison.OrdinalIgnoreCase)) await Task.Delay(SlowDelay, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            stats.CompletionTokens++;
            yield return part;
        }
    }

    private static async IAsyncEnumerable<string> SmartAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var last = request.Messages[^1].Content;
        var question = request.Messages.Last(m => m.Role == ChatPromptMessage.User && !m.Content.StartsWith("<tool_response>", StringComparison.Ordinal)).Content;
        stats.PromptTokens = request.Messages.Sum(m => TokenEstimator.Estimate(m.Content));
        var parts = new List<string>();
        if (request.Thinking == true) parts.AddRange(["<th", "ink>The user asks ", "something; I check the ", "sources.</thi", "nk>\n\n"]);
        var call = ToolCallPattern().Match(question);
        if (call.Success && !last.StartsWith("<tool_response>", StringComparison.Ordinal) && request.Messages[0].Content.Contains("<tools>", StringComparison.Ordinal))
            parts.Add($"<tool_call>\n{{\"name\": \"{call.Groups["tool"].Value}\", \"arguments\": {{\"project\": \"{call.Groups["project"].Value}\"}}}}\n</tool_call>");
        else
        {
            var data = DataPattern().Matches(last).Select(m => (Id: m.Groups["id"].Value, Text: m.Groups["text"].Value.Trim())).ToList();
            var cited = data.LastOrDefault();
            parts.Add(cited.Id is null ? "Smart answer without data." : $"From the project data: {cited.Text.Split('\n')[0]} [{cited.Id}].");
        }
        foreach (var part in parts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            stats.CompletionTokens++;
            yield return part;
        }
    }

    [GeneratedRegex("<source id=\"(?<id>[PSWM]\\d+)\"[^>]*>\\n(?<text>[\\s\\S]*?)\\n</source-", RegexOptions.CultureInvariant)]
    private static partial Regex SourcePattern();

    [GeneratedRegex("<source id=\"(?<id>D\\d+)\"[^>]*>\\n(?<text>[\\s\\S]*?)\\n</source-", RegexOptions.CultureInvariant)]
    private static partial Regex DataPattern();

    [GeneratedRegex(@"toolcall:(?<tool>[a-z_]+) (?<project>[a-z0-9-]+)", RegexOptions.CultureInvariant)]
    private static partial Regex ToolCallPattern();
}

/// <summary>The web host with the fake provider, deterministic hash embeddings and helpers for chat tests.</summary>
public class ChatTestFactory : WebTestFactory
{
    public FakeChatBackend Fake => Services.GetRequiredService<FakeChatBackend>();

    /// <summary>The <c>mem:</c> models that occupy memory (loaded and unloaded by the shared runtime).</summary>
    public FakeResidentBackend Resident => Services.GetRequiredService<FakeResidentBackend>();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<FakeChatBackend>();
        services.AddSingleton<IChatBackend>(sp => sp.GetRequiredService<FakeChatBackend>());
        services.AddSingleton<FakeResidentBackend>();
        services.AddSingleton<IChatBackend>(sp => sp.GetRequiredService<FakeResidentBackend>());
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
        var settings = new ChatSettings { Enabled = true, DefaultModel = FakeChatBackend.Model, ActiveModels = [FakeChatBackend.Second] };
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
