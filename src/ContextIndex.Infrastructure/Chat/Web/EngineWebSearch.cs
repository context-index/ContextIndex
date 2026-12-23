// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Text;
using ContextIndex.Engine;
using ContextIndex.Engine.Events;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Web;
using EngineWeb = ContextIndex.Engine.WebSearch;

namespace ContextIndex.Infrastructure.Chat.Web;

/// <summary>
/// The web search of ContextIndex Engine behind the product's interfaces: a SearXNG instance is asked, the best pages are read.
/// <list type="bullet">
/// <item>The configured instance may be on this machine or in the own network: the engine's provider opens exactly its host and port, for the
/// search only. A search result or redirect that leads to it, or to any other non-public address, is refused by the page reader.</item>
/// <item>No proxy is used, for the instance either (the previous search used the system's proxy for it).</item>
/// <item>Every search and page is measured (<see cref="ProductMetrics.WebOperation"/>), without address, query or text.</item>
/// </list>
/// Errors become <see cref="WebFetchException"/> with the wording of the previous search. The provider and the fetcher are kept until the
/// settings change.
/// </summary>
public sealed class EngineWebSearch : IWebSearchEngine, IDisposable
{
    /// <summary>As before: longer pages are cut here; the chat's token budget cuts further, after the redaction.</summary>
    private const int MaxTextCharacters = 200_000;

    /// <summary>The most results the engine returns for one search.</summary>
    private const int MaxHits = 50;

    /// <summary>
    /// Between two requests to one host. Small enough that the most pages of one question (5) fit into the shortest page time limit (2 s).
    /// </summary>
    private static readonly TimeSpan PageInterval = TimeSpan.FromMilliseconds(200);

    private readonly IReadOnlyList<EngineWeb.InternalWebTarget> internalPages;
    private readonly EngineWeb.IWebHostResolver? resolver;
    private readonly Lock gate = new();
    private Connection? current;

    public EngineWebSearch() : this([], null)
    {
    }

    /// <param name="internalPages">Servers that play the public web in tests; production has none.</param>
    /// <param name="resolver">Replaces DNS in tests.</param>
    internal EngineWebSearch(IReadOnlyList<EngineWeb.InternalWebTarget> internalPages, EngineWeb.IWebHostResolver? resolver = null)
    {
        this.internalPages = internalPages;
        this.resolver = resolver;
    }

    public string Id => WebSearchProviders.Searxng;

    public Task<IReadOnlyList<WebSearchHit>> SearchAsync(string query, WebSearchSettings settings, CancellationToken cancellationToken) =>
        RunAsync<IReadOnlyList<WebSearchHit>>(settings, async connection =>
        {
            var hits = await connection.Provider.SearchAsync(
                new EngineWeb.WebSearchQuery(query) { MaxResults = MaxHits, SafeSearch = Safe(settings) }, cancellationToken);
            return [.. hits.Select(h => new WebSearchHit(h.Url.AbsoluteUri, h.Title?.Value, h.Snippet?.Value))];
        });

    public Task<IReadOnlyList<WebFinding>> FindAsync(string query, WebSearchSettings settings, CancellationToken cancellationToken) =>
        RunAsync<IReadOnlyList<WebFinding>>(settings, async connection =>
        {
            var search = new SnippetKeeper(connection.Provider, connection.Fetcher);
            var service = new EngineWeb.WebSearchService(search, search, new EngineWeb.WebSearchServiceOptions
            {
                MaxResults = settings.MaxResults, MaxPages = settings.FetchPages, MaxTextLength = MaxTextCharacters, SafeSearch = Safe(settings),
            });
            var result = await service.SearchAsync(query, cancellationToken: cancellationToken);
            return [.. result.Sources.Select(s => new WebFinding(s.Url, s.Title?.Value, search.SnippetOf(s.Url), s.IsPageText ? s.Text.Value : null,
                s.PageError is { } error ? Describe(error) : null))];
        });

    public void Dispose()
    {
        lock (gate)
        {
            current?.Retire();
            current = null;
        }
    }

    /// <summary>What an error of the engine means in the words of the previous search (the message is shown to users and administrators).</summary>
    internal static string Describe(EngineMessage message) => message.Code switch
    {
        EngineMessageCodes.WebAddressBlocked => "Blocked: not a public internet address.",
        EngineMessageCodes.WebUrlNotAllowed => message.Args.GetValueOrDefault("Reason") switch
        {
            "only http and https are read" => "Blocked: only http(s) pages are fetched.",
            "it is not encrypted (http)" => "Blocked: plain HTTP pages are not fetched.",
            "only the standard ports are used" => "Blocked: only the default ports are allowed.",
            "it contains sign-in data" => "Blocked: credentials in the URL.",
            _ => "The page could not be fetched.",
        },
        // The host's turn did not come within the time limit.
        EngineMessageCodes.WebTimeout or EngineMessageCodes.WebHostBusy => "Timed out.",
        EngineMessageCodes.WebTooManyRedirects => "Too many redirects.",
        EngineMessageCodes.WebContentTypeNotAllowed => "Unsupported content type.",
        EngineMessageCodes.WebResponseTooLarge => "The search response is too large.",
        EngineMessageCodes.WebSearchResponseInvalid => "The search provider returned no valid JSON.",
        EngineMessageCodes.WebRateLimited => "HTTP 429.",
        EngineMessageCodes.WebHttpError when int.TryParse(message.Args.GetValueOrDefault("Status"), out var status) => $"HTTP {status}.",
        _ => "The page could not be fetched.",
    };

    private static EngineWeb.SafeSearch Safe(WebSearchSettings settings) => settings.SafeSearch ? EngineWeb.SafeSearch.Moderate : EngineWeb.SafeSearch.Off;

    private async Task<T> RunAsync<T>(WebSearchSettings settings, Func<Connection, Task<T>> work)
    {
        if (WebSearchSettings.CheckEndpoint(settings.Endpoint) is { } problem) throw new WebFetchException(problem);
        var connection = Rent(settings);
        try { return await work(connection); }
        catch (EngineWeb.WebSearchException ex) { throw Translate(ex); }
        finally
        {
            lock (gate) connection.Return();
        }
    }

    /// <summary>Errors of the search itself; the ones an administrator can fix keep their own message.</summary>
    private static WebFetchException Translate(EngineWeb.WebSearchException ex) => ex.ErrorCode switch
    {
        EngineMessageCodes.WebSearchFormatDisabled => new WebSearchConfigurationException(ServiceMessages.ChatWebSearchJsonDisabled, WebSearchTestStatus.JsonDisabled),
        EngineMessageCodes.WebRateLimited => new WebSearchConfigurationException(ServiceMessages.ChatWebSearchRateLimited, WebSearchTestStatus.RateLimited),
        EngineMessageCodes.WebHttpError when ex.EngineMessage.Args.GetValueOrDefault("Status") is ['3', _, _] =>
            new WebFetchException("The search provider answered with a redirect (not followed).", ex),
        EngineMessageCodes.WebRequestFailed => new WebSearchUnreachableException(ex.GetBaseException().Message, ex),
        EngineMessageCodes.WebTimeout or EngineMessageCodes.WebHostBusy => new WebSearchUnreachableException("Timed out.", ex),
        _ => new WebFetchException(Describe(ex.EngineMessage), ex),
    };

    private Connection Rent(WebSearchSettings settings)
    {
        var key = new ConnectionKey(settings.Endpoint, settings.PageTimeoutSeconds, settings.MaxPageKilobytes, settings.AllowHttpPages);
        lock (gate)
        {
            if (current is null || current.Key != key)
            {
                Connection next;
                try { next = new Connection(key, internalPages, resolver); }
                // A host name that is no valid DNS name.
                catch (Exception ex) when (ex is ArgumentException or UriFormatException) { throw new WebFetchException(ServiceMessages.ChatWebEndpointInvalid, ex); }
                current?.Retire();
                current = next;
            }
            current.Rent();
            return current;
        }
    }

    private sealed record ConnectionKey(string Endpoint, int PageTimeoutSeconds, int MaxPageKilobytes, bool AllowHttpPages);

    /// <summary>The engine's provider and fetcher for one set of settings; closed when replaced and no longer in use. Guarded by <see cref="gate"/>.</summary>
    private sealed class Connection
    {
        private int users;
        private bool retired;

        public Connection(ConnectionKey key, IReadOnlyList<EngineWeb.InternalWebTarget> internalPages, EngineWeb.IWebHostResolver? resolver)
        {
            Key = key;
            Provider = new EngineWeb.SearxngSearchProvider(new EngineWeb.SearxngOptions(new Uri(key.Endpoint), WebPageFetcher.UserAgent)
            {
                Timeout = TimeSpan.FromSeconds(Math.Max(5, key.PageTimeoutSeconds * 2)),
                // The administrator's own instance: no pause between the questions of several users, and http also when it is on the internet.
                MinInterval = TimeSpan.Zero, AllowHttp = true, Resolver = resolver, Events = WebMeasurements.Instance,
            });
            Fetcher = new EngineWeb.WebPageFetcher(new EngineWeb.WebPageFetcherOptions(WebPageFetcher.UserAgent)
            {
                Timeout = TimeSpan.FromSeconds(key.PageTimeoutSeconds), MaxBytes = key.MaxPageKilobytes * 1024, MaxTextLength = MaxTextCharacters,
                MaxRedirects = 3, MinHostInterval = PageInterval, AllowHttp = key.AllowHttpPages, InternalTargets = internalPages, Resolver = resolver,
                Events = WebMeasurements.Instance,
            });
        }

        public ConnectionKey Key { get; }
        public EngineWeb.SearxngSearchProvider Provider { get; }
        public EngineWeb.WebPageFetcher Fetcher { get; }

        public void Rent() => users++;

        public void Return()
        {
            users--;
            CloseIfUnused();
        }

        public void Retire()
        {
            retired = true;
            CloseIfUnused();
        }

        private void CloseIfUnused()
        {
            if (!retired || users > 0) return;
            Provider.Dispose();
            Fetcher.Dispose();
        }
    }

    /// <summary>
    /// Remembers the snippet of every result during one search: the engine's source has either the page or the snippet, the chat stores both. A
    /// source carries the very <see cref="Uri"/> object of its result or page, so the object is the key.
    /// </summary>
    private sealed class SnippetKeeper(EngineWeb.IWebSearchProvider provider, EngineWeb.IWebPageFetcher fetcher) : EngineWeb.IWebSearchProvider, EngineWeb.IWebPageFetcher
    {
        private readonly ConcurrentDictionary<Uri, string?> snippets = new(ReferenceEqualityComparer.Instance);

        public string? SnippetOf(Uri url) => snippets.GetValueOrDefault(url);

        public async ValueTask<IReadOnlyList<EngineWeb.WebSearchHit>> SearchAsync(EngineWeb.WebSearchQuery query, CancellationToken cancellationToken = default)
        {
            var hits = await provider.SearchAsync(query, cancellationToken);
            foreach (var hit in hits) snippets[hit.Url] = hit.Snippet?.Value;
            return hits;
        }

        public async ValueTask<EngineWeb.WebPage> FetchAsync(Uri url, CancellationToken cancellationToken = default)
        {
            var page = await fetcher.FetchAsync(url, cancellationToken);
            snippets[page.Url] = SnippetOf(url);
            return page;
        }
    }

    /// <summary>The engine's measurements as product metrics.</summary>
    private sealed class WebMeasurements : IEngineEventSink
    {
        public static WebMeasurements Instance { get; } = new();

        public void Publish(EngineEvent engineEvent)
        {
            if (engineEvent is not EngineWeb.WebOperationMeasured measured) return;
            ProductMetrics.WebOperation(measured.Operation == EngineWeb.WebOperation.Search ? "search" : "page", measured.Outcome switch
            {
                EngineWeb.WebOperationOutcome.Completed => "success",
                EngineWeb.WebOperationOutcome.Cancelled => "cancelled",
                _ => "failure",
            }, measured.ErrorCode, measured.Duration.TotalSeconds, measured.Bytes);
        }
    }
}
