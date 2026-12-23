// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat.Rag;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Chat.Web;

/// <summary>A search result as returned by a provider.</summary>
public sealed record WebSearchHit(string Url, string? Title, string? Snippet);

/// <summary>
/// A web search provider (SearXNG; further providers such as Tavily or Bing implement this interface and are listed in
/// <see cref="WebSearchProviders"/>). It receives only the query text - never project content - and must not follow redirects to other hosts.
/// </summary>
public interface IWebSearchProvider
{
    /// <summary><see cref="WebSearchProviders"/> id.</summary>
    string Id { get; }

    Task<IReadOnlyList<WebSearchHit>> SearchAsync(string query, WebSearchSettings settings, CancellationToken cancellationToken);
}

/// <summary>Limits of fetching one result page.</summary>
public sealed record WebFetchLimits(int MaxBytes, TimeSpan Timeout, bool AllowHttp, int MaxRedirects = 3);

/// <summary>Readable text of a fetched page.</summary>
public sealed record WebPage(Uri FinalUrl, string? Title, string Text);

/// <summary>A page was not fetched (blocked address or scheme, content type, size, status, timeout); the message is safe to show.</summary>
public class WebFetchException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The search provider refused the request in a way the administrator can fix (JSON format disabled, rate limiter).</summary>
public sealed class WebSearchConfigurationException(string message, string status) : WebFetchException(message)
{
    /// <summary><see cref="WebSearchTestStatus"/>.</summary>
    public string Status { get; } = status;
}

/// <summary>The search provider did not answer (connection refused, unknown host, timeout); the message is safe to show to administrators.</summary>
public sealed class WebSearchUnreachableException(string message, Exception? inner = null) : WebFetchException(message, inner);

/// <summary>Outcomes of the "Test SearXNG" check.</summary>
public static class WebSearchTestStatus
{
    public const string Ok = "ok";
    public const string NoResults = "no-results";
    public const string JsonDisabled = "json-disabled";
    public const string RateLimited = "rate-limited";
    public const string Unreachable = "unreachable";
    public const string Invalid = "invalid";
    public const string Failed = "failed";
}

/// <summary>The result of testing a web search provider with a fixed query (no user data is sent).</summary>
public sealed record WebSearchTestResult(string Status, int Results, string Message, long ElapsedMs)
{
    public bool Success => Status is WebSearchTestStatus.Ok;
}

/// <summary>
/// Fetches result pages from the public internet only: http(s) on the default ports, no credentials in URLs, connections to loopback,
/// private, link-local and other non-public addresses refused after DNS resolution, redirects followed manually and checked hop by hop,
/// size, time and content-type limits.
/// </summary>
public interface IWebPageFetcher
{
    Task<WebPage> FetchAsync(Uri url, WebFetchLimits limits, CancellationToken cancellationToken);
}

/// <summary>Web results of one question and what to report about them.</summary>
public sealed record WebSearchOutcome(IReadOnlyList<ChatWebSource> Sources, IReadOnlyList<string> Warnings, string Query);

/// <summary>
/// Web search for the chat: only the user's question (secret-like values redacted, shortened) is sent to the provider; the top results' pages
/// are fetched (public internet only) and reduced to text by <see cref="IWebSearchEngine"/>, or by the previous code through
/// <see cref="IWebPageFetcher"/> while <see cref="WebSearchSettings.UseEngine"/> is off, then redacted, shortened to the web budget and numbered
/// <c>W1</c>, <c>W2</c>, ... Results whose page cannot be fetched contribute their snippet.
/// </summary>
public sealed class WebSearchService(IEnumerable<IWebSearchProvider> providers, IWebPageFetcher fetcher, ILogger<WebSearchService> logger,
    IWebSearchEngine? engine = null)
{
    public const int MaxQueryLength = 400;

    /// <summary>The text sent to the search provider: the question only, secret-like values replaced, control characters removed.</summary>
    public static string BuildQuery(string question)
    {
        string text;
        try { text = SecretRedactor.Redact(question, out _); }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException) { text = ""; }
        text = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        text = string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return text.Length <= MaxQueryLength ? text : text[..MaxQueryLength];
    }

    /// <summary>
    /// Sends the fixed query "test" to the provider (endpoint from <paramref name="settings"/>, saved or not) and says clearly what is wrong:
    /// JSON format disabled (HTTP 403, typical for public instances), rate limiter, unreachable, invalid response - or how many results came back.
    /// </summary>
    public async Task<WebSearchTestResult> TestAsync(WebSearchSettings settings, CancellationToken cancellationToken)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        if (WebSearchSettings.CheckEndpoint(settings.Endpoint) is { } invalid) return new WebSearchTestResult(WebSearchTestStatus.Invalid, 0, invalid, 0);
        var provider = Provider(settings);
        if (provider is null) return new WebSearchTestResult(WebSearchTestStatus.Invalid, 0, ServiceMessages.ChatWebProviderUnknown, 0);
        var host = Uri.TryCreate(settings.Endpoint, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) : settings.Endpoint;
        try
        {
            var hits = await provider.SearchAsync("test", settings, cancellationToken);
            return hits.Count > 0
                ? new WebSearchTestResult(WebSearchTestStatus.Ok, hits.Count, ServiceMessages.Format(ServiceMessages.ChatWebTestOk, hits.Count), stopwatch.ElapsedMilliseconds)
                : new WebSearchTestResult(WebSearchTestStatus.NoResults, 0, ServiceMessages.ChatWebTestNoResults, stopwatch.ElapsedMilliseconds);
        }
        catch (WebSearchConfigurationException ex)
        {
            return new WebSearchTestResult(ex.Status, 0, ex.Message, stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new WebSearchTestResult(WebSearchTestStatus.Unreachable, 0,
                ServiceMessages.Format(ServiceMessages.ChatWebTestUnreachable, host, ex.GetBaseException().Message), stopwatch.ElapsedMilliseconds);
        }
        catch (WebSearchUnreachableException ex)
        {
            return new WebSearchTestResult(WebSearchTestStatus.Unreachable, 0,
                ServiceMessages.Format(ServiceMessages.ChatWebTestUnreachable, host, ex.Message), stopwatch.ElapsedMilliseconds);
        }
        catch (WebFetchException ex)
        {
            return new WebSearchTestResult(WebSearchTestStatus.Failed, 0, ServiceMessages.Format(ServiceMessages.ChatWebTestFailed, ex.Message), stopwatch.ElapsedMilliseconds);
        }
    }

    public async Task<WebSearchOutcome> SearchAsync(string question, WebSearchSettings settings, Func<string, int>? countTokens, CancellationToken cancellationToken)
    {
        var count = countTokens ?? TokenEstimator.Estimate;
        var query = BuildQuery(question);
        var warnings = new List<string>();
        var provider = Provider(settings);
        if (provider is null || query.Length == 0)
        {
            warnings.Add(provider is null ? ServiceMessages.ChatWebProviderUnknown : ServiceMessages.ChatNoWebResults);
            return new WebSearchOutcome([], warnings, query);
        }
        IReadOnlyList<WebFinding> findings;
        try
        {
            findings = provider is IWebSearchEngine search
                ? await search.FindAsync(query, settings, cancellationToken)
                : await FindAsync(provider, query, settings, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Web search with {Provider} failed", provider.Id);
            warnings.Add(ServiceMessages.Format(ServiceMessages.ChatWebSearchFailed, ex is HttpRequestException or TaskCanceledException or WebFetchException
                ? ex.Message : ex.GetType().Name));
            return new WebSearchOutcome([], warnings, query);
        }

        if (findings.Count == 0)
        {
            warnings.Add(ServiceMessages.ChatNoWebResults);
            return new WebSearchOutcome([], warnings, query);
        }

        // The budget is shared: fetched pages get equal parts, snippets are short anyway.
        var perResult = Math.Max(64, settings.BudgetTokens / findings.Count);
        var used = 0;
        var sources = new List<ChatWebSource>();
        foreach (var finding in findings)
        {
            var fetched = finding.PageText is { Length: > 0 };
            var raw = fetched ? finding.PageText! : Clean(finding.Snippet);
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string text;
            bool redacted;
            try { text = SecretRedactor.Redact(raw, out redacted); }
            catch (System.Text.RegularExpressions.RegexMatchTimeoutException) { continue; }
            var allowance = Math.Min(perResult, settings.BudgetTokens - used);
            if (allowance < 32) break;
            var truncated = false;
            if (count(text) > allowance)
            {
                text = Shorten(text, allowance, count);
                truncated = true;
            }
            var tokens = count(text);
            used += tokens;
            sources.Add(new ChatWebSource
            {
                Id = "W" + (sources.Count + 1), Url = finding.Url.ToString(), Domain = DomainOf(finding.Url),
                Title = Limit(Clean(finding.Title), 200),
                Snippet = Limit(Clean(finding.Snippet), 500), Text = text, Fetched = fetched, FetchError = finding.PageError, Provider = provider.Id,
                EstimatedTokens = tokens, Truncated = truncated, Redacted = redacted, RetrievedAt = DateTimeOffset.UtcNow,
            });
        }
        if (sources.Count == 0) warnings.Add(ServiceMessages.ChatNoWebResults);
        return new WebSearchOutcome(sources, warnings, query);
    }

    /// <summary>The engine for the providers it knows while it is switched on, else the registered provider.</summary>
    private IWebSearchProvider? Provider(WebSearchSettings settings) =>
        settings.UseEngine && engine is not null && string.Equals(engine.Id, settings.Provider, StringComparison.Ordinal)
            ? engine : providers.FirstOrDefault(p => string.Equals(p.Id, settings.Provider, StringComparison.Ordinal));

    /// <summary>The previous code: the provider's results and the pages of the best ones through <see cref="IWebPageFetcher"/>.</summary>
    private async Task<IReadOnlyList<WebFinding>> FindAsync(IWebSearchProvider provider, string query, WebSearchSettings settings, CancellationToken cancellationToken)
    {
        var hits = await provider.SearchAsync(query, settings, cancellationToken);
        var results = hits.Select(h => (Hit: h, Uri: ParseResultUrl(h.Url))).Where(r => r.Uri is not null)
            .DistinctBy(r => r.Uri!.GetLeftPart(UriPartial.Query).TrimEnd('/'), StringComparer.OrdinalIgnoreCase)
            .Take(settings.MaxResults).ToList();
        var limits = new WebFetchLimits(settings.MaxPageKilobytes * 1024, TimeSpan.FromSeconds(settings.PageTimeoutSeconds), settings.AllowHttpPages);
        return await Task.WhenAll(results.Select(async (r, i) =>
        {
            var (page, error) = i < settings.FetchPages ? await FetchAsync(r.Uri!, limits, cancellationToken) : (null, null);
            return new WebFinding(page?.FinalUrl ?? r.Uri!, Clean(page?.Title) is { Length: > 0 } title ? title : r.Hit.Title, r.Hit.Snippet, page?.Text, error);
        }));
    }

    private async Task<(WebPage? Page, string? Error)> FetchAsync(Uri uri, WebFetchLimits limits, CancellationToken cancellationToken)
    {
        try
        {
            return (await fetcher.FetchAsync(uri, limits, cancellationToken), null);
        }
        catch (WebFetchException ex)
        {
            return (null, ex.Message);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException
                                   && !cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(ex, "Fetching {Host} failed", uri.Host);
            return (null, ex is TaskCanceledException ? "Timed out." : "The page could not be fetched.");
        }
    }

    /// <summary>Only absolute http(s) URLs without credentials are results.</summary>
    internal static Uri? ParseResultUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) && string.IsNullOrEmpty(uri.UserInfo)
            ? uri : null;

    public static string DomainOf(Uri uri)
    {
        var host = uri.IdnHost;
        return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
    }

    private static string Clean(string? text) =>
        string.IsNullOrWhiteSpace(text) ? "" : string.Join(' ', new string(text.Select(c => char.IsControl(c) && c != '\n' ? ' ' : c).ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim();

    private static string? Limit(string text, int max) => text.Length == 0 ? null : text.Length <= max ? text : text[..max] + "…";

    private static string Shorten(string text, int budget, Func<string, int> count)
    {
        var length = Math.Min(text.Length, budget * 4);
        while (length > 0 && count(text[..length]) > budget) length = length * 3 / 4;
        var cut = text[..length];
        var sentence = cut.LastIndexOfAny(['.', '\n']);
        return (sentence > length / 2 ? cut[..(sentence + 1)] : cut).TrimEnd() + " …";
    }
}
