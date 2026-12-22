// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Core.Text;
using System.Collections.Concurrent;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Chat;

/// <summary>A model an endpoint lists, with what its metadata says about images (<see cref="ModelVision.Unknown"/> when it says nothing).</summary>
public sealed record EndpointModel(string Name, ModelVision Vision)
{
    public EndpointModel(string name) : this(name, ModelVision.Unknown) { }
}

/// <summary>
/// Common parts of the optional HTTP model endpoints. Endpoints must be on this machine (loopback) unless an administrator allowed remote
/// endpoints with an explicit, audited consent; remote endpoints must use HTTPS, or plain HTTP to the private network after a second
/// consent (<see cref="ChatSettings.AllowPrivateNetworkHttp"/>): such requests use <see cref="PrivateNetworkHttpClientName"/>, whose
/// connections only reach hosts whose every address is private, pinned to the checked address, without proxy. Redirects are never followed
/// (they could leave the checked host). The policy is checked again for every request.
/// </summary>
public abstract class EndpointChatBackend(IHttpClientFactory httpClientFactory, ILogger logger) : IChatBackend
{
    public const string HttpClientName = "chat-endpoints";
    /// <summary>Plain HTTP to endpoints in the private network (<c>NetworkAddresses.CreatePrivateNetworkHandler</c>).</summary>
    public const string PrivateNetworkHttpClientName = "chat-endpoints-private-http";
    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private string? lastError;

    public abstract string Provider { get; }
    protected abstract string DisplayProvider { get; }
    protected abstract EndpointSettings Endpoint(ChatSettings settings);
    /// <summary>The models the endpoint lists; <paramref name="wanted"/> are the models offered (the configured list, or empty: all listed).</summary>
    protected abstract Task<IReadOnlyList<EndpointModel>> FetchModelsAsync(HttpClient client, Uri baseUri, ChatSettings settings, IReadOnlyCollection<string> wanted,
        CancellationToken cancellationToken);
    protected abstract IAsyncEnumerable<string> StreamAsync(HttpClient client, Uri baseUri, GenerationRequest request, GenerationStats stats,
        CancellationToken cancellationToken);

    public async Task<IReadOnlyList<ChatModelOption>> ListModelsAsync(ChatSettings settings, CancellationToken cancellationToken)
    {
        var endpoint = Endpoint(settings);
        if (!endpoint.Enabled) return [];
        var problem = EndpointPolicy.Check(endpoint.Endpoint, settings);
        var remote = Uri.TryCreate(endpoint.Endpoint, UriKind.Absolute, out var uri) && !EndpointPolicy.IsLoopback(uri);
        if (problem is not null)
            return endpoint.Models.Select(m => Option(m, false, problem, remote, ModelVision.Unknown)).ToList();
        IReadOnlyList<EndpointModel> listed;
        string? message = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var baseUri = BaseUri(endpoint.Endpoint);
            listed = await FetchModelsAsync(Client(baseUri), baseUri, settings, endpoint.Models, timeout.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException && !cancellationToken.IsCancellationRequested)
        {
            listed = [];
            message = $"{DisplayProvider} at {uri?.GetLeftPart(UriPartial.Authority)} is not reachable: {ex.Message}";
        }
        var byName = listed.GroupBy(m => m.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var offered = endpoint.Models.Count > 0 ? endpoint.Models : listed.Select(m => m.Name).Distinct(StringComparer.Ordinal).ToList();
        return offered.Select(m => byName.TryGetValue(m, out var model)
            ? Option(m, true, null, remote, model.Vision)
            : Option(m, false, message ?? $"The endpoint does not list the model '{m}'.", remote, ModelVision.Unknown)).ToList();
    }

    public async Task<ModelAvailability> CheckAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken)
    {
        var endpoint = Endpoint(settings);
        if (!endpoint.Enabled) return new ModelAvailability(false, ServiceMessages.Format(ServiceMessages.ChatProviderDisabled, model));
        if (EndpointPolicy.Check(endpoint.Endpoint, settings) is { } problem) return new ModelAvailability(false, problem);
        var options = await ListModelsAsync(settings, cancellationToken);
        var option = options.FirstOrDefault(o => o.Ref == model.ToString());
        return option is { Available: true } ? ModelAvailability.Yes : new ModelAvailability(false, option?.Message ?? $"The endpoint does not list the model '{model.Name}'.");
    }

    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var endpoint = Endpoint(request.Settings);
        if (!endpoint.Enabled) throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatProviderDisabled, request.Model));
        if (EndpointPolicy.Check(endpoint.Endpoint, request.Settings) is { } problem) throw new ChatModelUnavailableException(problem);
        var baseUri = BaseUri(endpoint.Endpoint);
        var client = Client(baseUri);
        client.Timeout = Timeout.InfiniteTimeSpan;
        await using var tokens = StreamAsync(client, baseUri, request, stats, cancellationToken).GetAsyncEnumerator(cancellationToken);
        while (true)
        {
            bool next;
            try
            {
                next = await tokens.MoveNextAsync();
            }
            catch (HttpRequestException ex)
            {
                lastError = ex.Message;
                logger.LogWarning(ex, "{Provider} generation failed", Provider);
                throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, request.Model, ex.Message));
            }
            if (!next) break;
            yield return tokens.Current;
        }
        lastError = null;
    }

    public BackendStatus GetStatus() => new() { Provider = Provider, LastError = lastError };

    private ChatModelOption Option(string name, bool available, string? message, bool remote, ModelVision vision) => new()
    {
        Ref = Provider + ":" + name, DisplayName = $"{name} ({DisplayProvider})", Provider = Provider, Available = available, Message = message, Remote = remote,
        Reasoning = ChatModelCapabilities.FromName(name).Reasoning, ReasoningSwitch = ChatModelCapabilities.FromName(name).ReasoningSwitch,
        Tools = ChatModelCapabilities.FromName(name).Tools, Vision = vision.Accepts, VisionSource = vision.Source,
    };

    /// <summary>
    /// The client for the endpoint: plain HTTP to a host that is not loopback only goes through the private-network client (every resolved
    /// address private, the connection pinned to it, no proxy, no redirects), so neither the text nor the API key reach a public address
    /// unencrypted.
    /// </summary>
    private HttpClient Client(Uri baseUri) =>
        httpClientFactory.CreateClient(EndpointPolicy.IsPrivateNetworkHttp(baseUri) ? PrivateNetworkHttpClientName : HttpClientName);

    protected static Uri BaseUri(string endpoint) => new(endpoint.Trim().TrimEnd('/') + "/");

    protected static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode) return;
        string detail;
        try
        {
            detail = await response.Content.ReadAsStringAsync(cancellationToken);
            if (detail.Length > 300) detail = detail[..300];
        }
        catch (HttpRequestException) { detail = ""; }
        throw new HttpRequestException($"HTTP {(int)response.StatusCode} {detail}".Trim());
    }

    /// <summary>A JSON string value, or null for anything else (metadata of endpoints is untrusted input).</summary>
    protected static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>A property of a JSON object (null for arrays and values, where the indexer would throw).</summary>
    protected static JsonNode? Child(JsonNode? node, string name) => node is JsonObject value ? value[name] : null;

    /// <summary>The messages as both endpoints read them; <paramref name="withImages"/> builds a message that carries images their way.</summary>
    protected static IEnumerable<object> Messages(GenerationRequest request, Func<ChatPromptMessage, object> withImages) =>
        request.Messages.Select(m => m.Images is { Count: > 0 } ? withImages(m) : new { role = m.Role, content = m.Content });

    /// <summary>Attached images are sent to Ollama and OpenAI-compatible endpoints.</summary>
    public bool AcceptsImages => true;
}

/// <summary>Ollama (<c>/api/tags</c>, streaming <c>/api/chat</c>).</summary>
public sealed class OllamaChatBackend(IHttpClientFactory httpClientFactory, ILogger<OllamaChatBackend> logger) : EndpointChatBackend(httpClientFactory, logger)
{
    public override string Provider => "ollama";
    protected override string DisplayProvider => "Ollama";
    protected override EndpointSettings Endpoint(ChatSettings settings) => settings.Ollama;

    /// <summary>The most models whose capabilities are asked for per listing (<c>/api/show</c>, one request each, cached per model version).</summary>
    internal const int MaxShowRequests = 32;

    /// <summary>What <c>/api/show</c> said about a model version (endpoint, name, digest, modification time): asked once, not per listing.</summary>
    private readonly ConcurrentDictionary<string, ModelVision> visionCache = new(StringComparer.Ordinal);

    protected override async Task<IReadOnlyList<EndpointModel>> FetchModelsAsync(HttpClient client, Uri baseUri, ChatSettings settings, IReadOnlyCollection<string> wanted,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(new Uri(baseUri, "api/tags"), cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>(Json, cancellationToken);
        if (json?["models"] is not JsonArray models) return [];
        var listed = models.OfType<JsonObject>()
            .Select(m => (Name: Text(m["name"]), Key: $"{baseUri}|{Text(m["name"])}|{Text(m["digest"])}|{Text(m["modified_at"])}"))
            .Where(m => m.Name is { Length: > 0 }).ToList();
        var asked = listed.Where(m => wanted.Count == 0 || wanted.Contains(m.Name!)).DistinctBy(m => m.Key).Take(MaxShowRequests).ToList();
        var visions = await Task.WhenAll(asked.Select(m => VisionAsync(client, baseUri, m.Name!, m.Key, cancellationToken)));
        var known = asked.Zip(visions).ToDictionary(p => p.First.Key, p => p.Second, StringComparer.Ordinal);
        return listed.Select(m => new EndpointModel(m.Name!, known.GetValueOrDefault(m.Key) ?? ModelVision.Unknown)).ToList();
    }

    /// <summary>The model's capabilities (<c>POST /api/show</c>); unknown when Ollama does not answer in time or says nothing about images.</summary>
    private async Task<ModelVision> VisionAsync(HttpClient client, Uri baseUri, string name, string key, CancellationToken cancellationToken)
    {
        if (visionCache.TryGetValue(key, out var cached)) return cached;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            using var response = await client.PostAsync(new Uri(baseUri, "api/show"), JsonContent.Create(new { model = name, name }, options: Json), timeout.Token);
            if (!response.IsSuccessStatusCode) return ModelVision.Unknown;
            var show = await response.Content.ReadFromJsonAsync<JsonObject>(Json, timeout.Token);
            var vision = VisionOfShow(show);
            if (show is not null) visionCache[key] = vision;
            return vision;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or NotSupportedException)
        {
            return ModelVision.Unknown;
        }
    }

    /// <summary>
    /// Images from Ollama's <c>/api/show</c>: <c>capabilities</c> (Ollama 0.6.4 and later) lists "vision" or not; older versions are recognized by
    /// the projector (<c>projector_info</c>) or a CLIP or mllama family. Otherwise unknown.
    /// </summary>
    internal static ModelVision VisionOfShow(JsonObject? show)
    {
        if (show is null) return ModelVision.Unknown;
        if (show["capabilities"] is JsonArray capabilities)
            return capabilities.Any(c => string.Equals(Text(c), "vision", StringComparison.OrdinalIgnoreCase))
                ? ModelVision.Yes(VisionSources.Ollama) : ModelVision.No(VisionSources.Ollama);
        if (show["projector_info"] is JsonObject { Count: > 0 }) return ModelVision.Yes(VisionSources.Ollama);
        if (Child(show["details"], "families") is JsonArray families && families.Any(f => Text(f) is "clip" or "mllama"))
            return ModelVision.Yes(VisionSources.Ollama);
        return ModelVision.Unknown;
    }

    protected override async IAsyncEnumerable<string> StreamAsync(HttpClient client, Uri baseUri, GenerationRequest request, GenerationStats stats,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, "api/chat"))
        {
            Content = JsonContent.Create(new
            {
                model = request.Model.Name, messages = Messages(request, m => new
                {
                    role = m.Role, content = m.Content, images = m.Images!.Select(i => Convert.ToBase64String(i.Data)).ToArray(),
                }), stream = true,
                options = new { temperature = request.Temperature, num_predict = request.MaxOutputTokens, num_ctx = request.Settings.ContextLength },
            }, options: Json),
        };
        using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.Length == 0) continue;
            var json = JsonNode.Parse(line);
            if (json?["error"]?.GetValue<string>() is { } error) throw new HttpRequestException(error);
            if (json?["message"]?["content"]?.GetValue<string>() is { Length: > 0 } content) yield return content;
            if (json?["done"]?.GetValue<bool>() == true)
            {
                stats.PromptTokens = json["prompt_eval_count"]?.GetValue<int>() ?? 0;
                stats.CompletionTokens = json["eval_count"]?.GetValue<int>() ?? 0;
                break;
            }
        }
    }
}

/// <summary>OpenAI-compatible servers (llama.cpp server, LM Studio, vLLM, LocalAI, ...): <c>/v1/models</c>, streaming <c>/v1/chat/completions</c>.</summary>
public sealed class OpenAiCompatibleChatBackend(IHttpClientFactory httpClientFactory, IChatSecretStore secrets, ILogger<OpenAiCompatibleChatBackend> logger)
    : EndpointChatBackend(httpClientFactory, logger)
{
    public override string Provider => "openai";
    protected override string DisplayProvider => "OpenAI-compatible";
    protected override EndpointSettings Endpoint(ChatSettings settings) => settings.OpenAiCompatible;

    private static Uri Api(Uri baseUri, string path) =>
        new(baseUri, baseUri.AbsolutePath.TrimEnd('/').EndsWith("/v1", StringComparison.Ordinal) ? path : "v1/" + path);

    protected override async Task<IReadOnlyList<EndpointModel>> FetchModelsAsync(HttpClient client, Uri baseUri, ChatSettings settings, IReadOnlyCollection<string> wanted,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Api(baseUri, "models"));
        await AuthorizeAsync(request, cancellationToken);
        using var response = await client.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>(Json, cancellationToken);
        return json?["data"] is JsonArray data
            ? data.OfType<JsonObject>().Where(m => Text(m["id"]) is { Length: > 0 }).Select(m => new EndpointModel(Text(m["id"])!, VisionOfModel(m))).ToList()
            : [];
    }

    private static readonly string[] ImageModalities = ["image", "images", "vision"];

    /// <summary>
    /// Images from an entry of <c>/v1/models</c>, where the server reports it (the OpenAI format itself has no such field): input modalities
    /// (<c>architecture.input_modalities</c>, <c>input_modalities</c>, <c>modalities.input</c>, <c>modalities</c>) decide both ways;
    /// <c>supports_vision</c> / <c>capabilities.vision</c> booleans too; a capability list with "vision" or "multimodal" and a model type "vlm"
    /// only say yes. Anything else is unknown.
    /// </summary>
    internal static ModelVision VisionOfModel(JsonObject model)
    {
        foreach (var modalities in new[] { Child(model["architecture"], "input_modalities"), model["input_modalities"], Child(model["modalities"], "input"), model["modalities"] })
            if (modalities is JsonArray { Count: > 0 } list)
                return list.Any(m => Text(m) is { } value && ImageModalities.Contains(value, StringComparer.OrdinalIgnoreCase))
                    ? ModelVision.Yes(VisionSources.Endpoint) : ModelVision.No(VisionSources.Endpoint);
        foreach (var flag in new[] { model["supports_vision"], Child(model["capabilities"], "vision"), Child(model["capabilities"], "supports_vision") })
            if (flag is JsonValue value && value.TryGetValue<bool>(out var accepts))
                return new ModelVision(accepts, VisionSources.Endpoint);
        if (model["capabilities"] is JsonArray capabilities
            && capabilities.Any(c => Text(c) is { } value && (value.Equals("vision", StringComparison.OrdinalIgnoreCase) || value.Equals("multimodal", StringComparison.OrdinalIgnoreCase))))
            return ModelVision.Yes(VisionSources.Endpoint);
        if (string.Equals(Text(model["type"]), "vlm", StringComparison.OrdinalIgnoreCase)) return ModelVision.Yes(VisionSources.Endpoint);
        return ModelVision.Unknown;
    }

    protected override async IAsyncEnumerable<string> StreamAsync(HttpClient client, Uri baseUri, GenerationRequest request, GenerationStats stats,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, Api(baseUri, "chat/completions"))
        {
            Content = JsonContent.Create(new
            {
                model = request.Model.Name, messages = Messages(request, m => new
                {
                    role = m.Role,
                    content = m.Images!.Select(i => (object)new { type = "image_url", image_url = new { url = $"data:{i.MediaType};base64,{Convert.ToBase64String(i.Data)}" } })
                        .Prepend(new { type = "text", text = m.Content }).ToArray(),
                }), stream = true, temperature = request.Temperature, max_tokens = request.MaxOutputTokens,
                stream_options = new { include_usage = true },
            }, options: Json),
        };
        await AuthorizeAsync(message, cancellationToken);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]") break;
            var json = JsonNode.Parse(data);
            if (json?["error"] is JsonNode error) throw new HttpRequestException(error["message"]?.GetValue<string>() ?? error.ToJsonString());
            if (json?["usage"] is JsonObject usage)
            {
                stats.PromptTokens = usage["prompt_tokens"]?.GetValue<int>() ?? stats.PromptTokens;
                stats.CompletionTokens = usage["completion_tokens"]?.GetValue<int>() ?? stats.CompletionTokens;
            }
            if (json?["choices"] is JsonArray { Count: > 0 } choices && choices[0]?["delta"]?["content"]?.GetValue<string>() is { Length: > 0 } content)
                yield return content;
        }
    }

    private async Task AuthorizeAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (await secrets.GetAsync(ChatSecrets.OpenAiApiKey, cancellationToken) is { Length: > 0 } key)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }
}
