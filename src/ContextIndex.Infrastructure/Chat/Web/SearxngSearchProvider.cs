// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Web;

namespace ContextIndex.Infrastructure.Chat.Web;

/// <summary>
/// A self-hosted <a href="https://docs.searxng.org/dev/search_api.html">SearXNG</a> instance through its JSON API
/// (<c>GET {endpoint}/search?q=…&amp;format=json</c>; the instance must list <c>json</c> under <c>search.formats</c>). Only the query text is
/// sent; redirects are never followed; the response size is limited. The instance is chosen by an administrator and may run on this machine
/// or in the local network.
/// </summary>
public sealed class SearxngSearchProvider(IHttpClientFactory factory) : IWebSearchProvider
{
    public const string HttpClientName = "chat-web-search";
    private const int MaxResponseBytes = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Id => WebSearchProviders.Searxng;

    public async Task<IReadOnlyList<WebSearchHit>> SearchAsync(string query, WebSearchSettings settings, CancellationToken cancellationToken)
    {
        if (WebSearchSettings.CheckEndpoint(settings.Endpoint) is { } problem) throw new WebFetchException(problem);
        var url = settings.Endpoint.TrimEnd('/') + "/search?q=" + Uri.EscapeDataString(query) + "&format=json&categories=general&safesearch="
                  + (settings.SafeSearch ? "1" : "0");
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.UserAgent.ParseAdd(WebPageFetcher.UserAgent);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, settings.PageTimeoutSeconds * 2)));
        using var response = await factory.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if ((int)response.StatusCode is >= 300 and < 400) throw new WebFetchException("The search provider answered with a redirect (not followed).");
        // 403: the JSON format is not enabled (search.formats) - the default of public instances; 429: the limiter (bot detection).
        if ((int)response.StatusCode == 403) throw new WebSearchConfigurationException(ServiceMessages.ChatWebSearchJsonDisabled, WebSearchTestStatus.JsonDisabled);
        if ((int)response.StatusCode == 429) throw new WebSearchConfigurationException(ServiceMessages.ChatWebSearchRateLimited, WebSearchTestStatus.RateLimited);
        if (!response.IsSuccessStatusCode) throw new WebFetchException($"HTTP {(int)response.StatusCode}.");
        if (response.Content.Headers.ContentType?.MediaType is { } mediaType && mediaType.Contains("html", StringComparison.OrdinalIgnoreCase))
            throw new WebSearchConfigurationException(ServiceMessages.ChatWebSearchJsonDisabled, WebSearchTestStatus.JsonDisabled);
        if (response.Content.Headers.ContentLength > MaxResponseBytes) throw new WebFetchException("The search response is too large.");
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var limited = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, timeout.Token)) > 0)
        {
            if (limited.Length + read > MaxResponseBytes) throw new WebFetchException("The search response is too large.");
            limited.Write(buffer, 0, read);
        }
        limited.Position = 0;
        SearxngResponse? body;
        try { body = await JsonSerializer.DeserializeAsync<SearxngResponse>(limited, Json, timeout.Token); }
        catch (JsonException) { throw new WebFetchException("The search provider returned no valid JSON."); }
        return (body?.Results ?? []).Where(r => !string.IsNullOrWhiteSpace(r.Url))
            .Select(r => new WebSearchHit(r.Url!, r.Title, r.Content)).ToList();
    }

    private sealed record SearxngResponse([property: JsonPropertyName("results")] List<SearxngResult>? Results);

    private sealed record SearxngResult(
        [property: JsonPropertyName("url")] string? Url,
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("content")] string? Content);
}
