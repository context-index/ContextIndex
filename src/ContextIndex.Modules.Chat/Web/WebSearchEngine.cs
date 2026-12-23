// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Modules.Chat.Web;

/// <summary>One result of a web search: the text of its page, or its snippet when the page was not read. Untrusted: not yet redacted or shortened.</summary>
/// <param name="Url">The page, after redirects when it was read.</param>
/// <param name="Title">The title of the page, else of the search result.</param>
/// <param name="Snippet">The snippet of the search provider.</param>
/// <param name="PageText">The text of the page; null when only the snippet is known.</param>
/// <param name="PageError">Why the page was not read (safe to show), or null.</param>
public sealed record WebFinding(Uri Url, string? Title, string? Snippet, string? PageText, string? PageError);

/// <summary>
/// Searches with a provider and reads the best pages in one step (the web search of ContextIndex Engine). <see cref="WebSearchService"/> uses it
/// while <see cref="WebSearchSettings.UseEngine"/> is on; redaction, the token budget and the numbering stay in that service.
/// </summary>
public interface IWebSearchEngine : IWebSearchProvider
{
    /// <summary>
    /// Sends <paramref name="query"/> (already redacted) to the provider and reads the pages of the best results from the public internet only.
    /// Throws <see cref="WebFetchException"/> when the search itself fails.
    /// </summary>
    Task<IReadOnlyList<WebFinding>> FindAsync(string query, WebSearchSettings settings, CancellationToken cancellationToken);
}
