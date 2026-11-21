using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Chat;

/// <summary>
/// Common parts of the optional HTTP model endpoints. Endpoints must be on this machine (loopback) unless an administrator allowed remote
/// endpoints with an explicit, audited consent; remote endpoints must use HTTPS. Redirects are never followed (they could leave the checked
/// host). The policy is checked again for every request.
/// </summary>
public abstract class EndpointChatBackend(IHttpClientFactory httpClientFactory, ILogger logger) : IChatBackend
{
    public const string HttpClientName = "chat-endpoints";
    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private string? lastError;

    public abstract string Provider { get; }
    protected abstract string DisplayProvider { get; }
    protected abstract EndpointSettings Endpoint(ChatSettings settings);
    protected abstract Task<IReadOnlyList<string>> FetchModelsAsync(HttpClient client, Uri baseUri, ChatSettings settings, CancellationToken cancellationToken);
    protected abstract IAsyncEnumerable<string> StreamAsync(HttpClient client, Uri baseUri, GenerationRequest request, GenerationStats stats,
        CancellationToken cancellationToken);

    public async Task<IReadOnlyList<ChatModelOption>> ListModelsAsync(ChatSettings settings, CancellationToken cancellationToken)
    {
        var endpoint = Endpoint(settings);
        if (!endpoint.Enabled) return [];
        var problem = EndpointPolicy.Check(endpoint.Endpoint, settings.AllowRemoteEndpoints);
        var remote = Uri.TryCreate(endpoint.Endpoint, UriKind.Absolute, out var uri) && !EndpointPolicy.IsLoopback(uri);
        if (problem is not null)
            return endpoint.Models.Select(m => Option(m, false, problem, remote)).ToList();
        IReadOnlyList<string> names;
        string? message = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            names = await FetchModelsAsync(httpClientFactory.CreateClient(HttpClientName), BaseUri(endpoint.Endpoint), settings, timeout.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException && !cancellationToken.IsCancellationRequested)
        {
            names = [];
            message = $"{DisplayProvider} at {uri?.GetLeftPart(UriPartial.Authority)} is not reachable: {ex.Message}";
        }
        var offered = endpoint.Models.Count > 0 ? endpoint.Models : names;
        return offered.Select(m => Option(m, names.Contains(m, StringComparer.Ordinal), names.Contains(m, StringComparer.Ordinal) ? null : message
            ?? $"The endpoint does not list the model '{m}'.", remote)).ToList();
    }

    public async Task<ModelAvailability> CheckAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken)
    {
        var endpoint = Endpoint(settings);
        if (!endpoint.Enabled) return new ModelAvailability(false, ServiceMessages.Format(ServiceMessages.ChatProviderDisabled, model));
        if (EndpointPolicy.Check(endpoint.Endpoint, settings.AllowRemoteEndpoints) is { } problem) return new ModelAvailability(false, problem);
        var options = await ListModelsAsync(settings, cancellationToken);
        var option = options.FirstOrDefault(o => o.Ref == model.ToString());
        return option is { Available: true } ? ModelAvailability.Yes : new ModelAvailability(false, option?.Message ?? $"The endpoint does not list the model '{model.Name}'.");
    }

    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var endpoint = Endpoint(request.Settings);
        if (!endpoint.Enabled) throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatProviderDisabled, request.Model));
        if (EndpointPolicy.Check(endpoint.Endpoint, request.Settings.AllowRemoteEndpoints) is { } problem) throw new ChatModelUnavailableException(problem);
        var client = httpClientFactory.CreateClient(HttpClientName);
        client.Timeout = Timeout.InfiniteTimeSpan;
        await using var tokens = StreamAsync(client, BaseUri(endpoint.Endpoint), request, stats, cancellationToken).GetAsyncEnumerator(cancellationToken);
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

    private ChatModelOption Option(string name, bool available, string? message, bool remote) => new()
    {
        Ref = Provider + ":" + name, DisplayName = $"{name} ({DisplayProvider})", Provider = Provider, Available = available, Message = message, Remote = remote,
        Reasoning = ChatModelCapabilities.FromName(name).Reasoning, ReasoningSwitch = ChatModelCapabilities.FromName(name).ReasoningSwitch,
        Tools = ChatModelCapabilities.FromName(name).Tools,
    };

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

    protected static IEnumerable<object> Messages(GenerationRequest request) => request.Messages.Select(m => new { role = m.Role, content = m.Content });
}

/// <summary>Ollama (<c>/api/tags</c>, streaming <c>/api/chat</c>).</summary>
public sealed class OllamaChatBackend(IHttpClientFactory httpClientFactory, ILogger<OllamaChatBackend> logger) : EndpointChatBackend(httpClientFactory, logger)
{
    public override string Provider => "ollama";
    protected override string DisplayProvider => "Ollama";
    protected override EndpointSettings Endpoint(ChatSettings settings) => settings.Ollama;

    protected override async Task<IReadOnlyList<string>> FetchModelsAsync(HttpClient client, Uri baseUri, ChatSettings settings, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(new Uri(baseUri, "api/tags"), cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>(Json, cancellationToken);
        return json?["models"] is JsonArray models
            ? models.Select(m => m?["name"]?.GetValue<string>()).OfType<string>().ToList()
            : [];
    }

    protected override async IAsyncEnumerable<string> StreamAsync(HttpClient client, Uri baseUri, GenerationRequest request, GenerationStats stats,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, "api/chat"))
        {
            Content = JsonContent.Create(new
            {
                model = request.Model.Name, messages = Messages(request), stream = true,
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

    protected override async Task<IReadOnlyList<string>> FetchModelsAsync(HttpClient client, Uri baseUri, ChatSettings settings, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Api(baseUri, "models"));
        await AuthorizeAsync(request, cancellationToken);
        using var response = await client.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>(Json, cancellationToken);
        return json?["data"] is JsonArray data ? data.Select(m => m?["id"]?.GetValue<string>()).OfType<string>().ToList() : [];
    }

    protected override async IAsyncEnumerable<string> StreamAsync(HttpClient client, Uri baseUri, GenerationRequest request, GenerationStats stats,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, Api(baseUri, "chat/completions"))
        {
            Content = JsonContent.Create(new
            {
                model = request.Model.Name, messages = Messages(request), stream = true, temperature = request.Temperature, max_tokens = request.MaxOutputTokens,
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
