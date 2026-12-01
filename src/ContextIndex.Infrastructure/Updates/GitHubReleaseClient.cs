// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Versioning;

namespace ContextIndex.Infrastructure.Updates;

/// <summary>Outcome of one request to the GitHub Releases API.</summary>
public sealed record ReleaseFetch(
    bool Success,
    bool NotModified,
    IReadOnlyList<ReleaseInfo> Releases,
    int Skipped,
    string? ETag,
    string? Error,
    string? ErrorDetail,
    DateTimeOffset? RetryAfter);

/// <summary>
/// Reads published releases of one repository from the GitHub REST API (<c>GET /repos/{owner}/{repo}/releases</c>). The request
/// carries no installation, project or user data: a generic User-Agent, the API version header and an ETag for conditional requests
/// (which GitHub does not count against the rate limit). Responses are size-limited and validated field by field; drafts, invalid tags
/// and unsafe URLs are dropped. Rate limits (403/429 with <c>X-RateLimit-Remaining: 0</c> or <c>Retry-After</c>) are honoured; transient
/// failures are retried once.
/// </summary>
public sealed partial class GitHubReleaseClient(IHttpClientFactory httpClientFactory, UpdateOptions options, TimeProvider time)
{
    public const string HttpClientName = "updates";
    public const int MaxReleases = 20;
    public const int MaxResponseBytes = 2 * 1024 * 1024;
    public const int MaxNotesCharacters = 20_000;

    public async Task<ReleaseFetch> FetchAsync(string repository, string? etag, CancellationToken cancellationToken)
    {
        if (!Core.Versioning.ProductInfo.IsRepositoryName(repository))
            return Failure(UpdateErrors.NoRepository, "The configured repository is not a valid owner/name.", null);
        if (!Uri.TryCreate(options.ApiBaseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var baseUri) || baseUri.Scheme != Uri.UriSchemeHttps)
            return Failure(UpdateErrors.NotAllowed, "ContextIndex:Updates:ApiBaseUrl must be an https URL.", null);
        var uri = new Uri(baseUri, $"repos/{repository}/releases?per_page=30");

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await FetchOnceAsync(uri, etag, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TimeoutException or IOException
                                           || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                if (attempt >= 2) return Failure(UpdateErrors.Offline, "GitHub could not be reached (" + ex.GetType().Name + ").", null);
                await Task.Delay(TimeSpan.FromSeconds(2), time, cancellationToken);
            }
            catch (TransientHttpException ex)
            {
                if (attempt >= 2) return Failure(UpdateErrors.HttpError, $"GitHub answered {(int)ex.Status}.", null);
                await Task.Delay(TimeSpan.FromSeconds(2), time, cancellationToken);
            }
        }
    }

    private sealed class TransientHttpException(HttpStatusCode status) : Exception
    {
        public HttpStatusCode Status { get; } = status;
    }

    private async Task<ReleaseFetch> FetchOnceAsync(Uri uri, string? etag, CancellationToken cancellationToken)
    {
        using var client = httpClientFactory.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        // Generic: no version, host name or other installation details.
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("ContextIndex-UpdateCheck", "1"));
        if (!string.IsNullOrEmpty(etag) && EntityTagHeaderValue.TryParse(etag, out var tag)) request.Headers.IfNoneMatch.Add(tag);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        var status = response.StatusCode;
        if (status == HttpStatusCode.NotModified) return new ReleaseFetch(true, true, [], 0, etag, null, null, null);
        if (status is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests && RateLimitReset(response) is { } reset)
            return Failure(UpdateErrors.RateLimited, "GitHub's API rate limit was reached.", reset);
        if (status == HttpStatusCode.NotFound) return Failure(UpdateErrors.NotFound, "The repository does not exist, is private or has no releases.", null);
        if ((int)status is >= 300 and < 400) return Failure(UpdateErrors.Moved, "The repository moved (redirect); update ContextIndex:Updates:Repository.", null);
        if ((int)status >= 500) throw new TransientHttpException(status);
        if (!response.IsSuccessStatusCode) return Failure(UpdateErrors.HttpError, $"GitHub answered {(int)status}.", null);
        if (response.Content.Headers.ContentLength > MaxResponseBytes) return Failure(UpdateErrors.InvalidResponse, "The response is too large.", null);

        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes) return Failure(UpdateErrors.InvalidResponse, "The response is too large.", null);
            buffer.Write(chunk, 0, read);
        }
        var (releases, skipped, valid) = Parse(buffer.ToArray(), options.AllowedDownloadHosts);
        if (!valid) return Failure(UpdateErrors.InvalidResponse, "The response is not a list of releases.", null);
        return new ReleaseFetch(true, false, releases, skipped, response.Headers.ETag?.ToString(), null, null, null);
    }

    private DateTimeOffset? RateLimitReset(HttpResponseMessage response)
    {
        var now = time.GetUtcNow();
        if (response.Headers.RetryAfter is { } retry)
            return retry.Delta is { } delta ? now + Clamp(delta) : retry.Date is { } date ? now + Clamp(date - now) : null;
        if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining) && remaining.FirstOrDefault() == "0")
        {
            if (response.Headers.TryGetValues("X-RateLimit-Reset", out var resetValues)
                && long.TryParse(resetValues.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var epoch))
                return now + Clamp(DateTimeOffset.FromUnixTimeSeconds(Math.Clamp(epoch, 0, 253402300799)) - now);
            return now + TimeSpan.FromHours(1);
        }
        return null;
    }

    /// <summary>Waits between one minute and one day, whatever the server says.</summary>
    private static TimeSpan Clamp(TimeSpan value) => value < TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) : value > TimeSpan.FromDays(1) ? TimeSpan.FromDays(1) : value;

    private static ReleaseFetch Failure(string error, string detail, DateTimeOffset? retryAfter) => new(false, false, [], 0, null, error, detail, retryAfter);

    /// <summary>Parses and validates a releases response (exposed for tests). Returns valid=false when the document is not an array.</summary>
    public static (IReadOnlyList<ReleaseInfo> Releases, int Skipped, bool Valid) Parse(byte[] json, IReadOnlyCollection<string> allowedDownloadHosts)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        }
        catch (JsonException)
        {
            return ([], 0, false);
        }
        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array) return ([], 0, false);
            var releases = new List<ReleaseInfo>();
            var skipped = 0;
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || Bool(item, "draft")) continue;
                var tag = String(item, "tag_name");
                if (!SemanticVersion.TryParse(tag, out var version, allowTagPrefix: true) || version.Build is not null)
                {
                    skipped++;
                    continue;
                }
                var html = String(item, "html_url");
                var assets = new List<ReleaseAsset>();
                if (item.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var asset in list.EnumerateArray().Take(100))
                    {
                        var name = String(asset, "name");
                        var url = String(asset, "browser_download_url");
                        var size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : -1;
                        if (name is null || !AssetName().IsMatch(name) || size < 0 || !OutboundHttp.IsAllowedHttpsUrl(url, allowedDownloadHosts, out _)) continue;
                        var digest = String(asset, "digest");
                        var sha = digest is not null && digest.StartsWith("sha256:", StringComparison.Ordinal) && Sha256().IsMatch(digest[7..]) ? digest[7..].ToLowerInvariant() : null;
                        assets.Add(new ReleaseAsset(name, size, url!, sha));
                    }
                }
                releases.Add(new ReleaseInfo(
                    tag!, version.ToString(), Clean(String(item, "name"), 200) ?? tag!,
                    // A SemVer prerelease is a prerelease even when the flag is missing.
                    Bool(item, "prerelease") || version.IsPrerelease,
                    DateTimeOffset.TryParse(String(item, "published_at"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var published) ? published : null,
                    html is not null && html.StartsWith("https://github.com/", StringComparison.Ordinal) && Uri.IsWellFormedUriString(html, UriKind.Absolute) ? html : null,
                    CleanNotes(String(item, "body")),
                    assets));
            }
            var ordered = releases.GroupBy(r => r.Version, StringComparer.Ordinal).Select(g => g.First())
                .OrderByDescending(r => r.Semantic).Take(MaxReleases).ToList();
            return (ordered, skipped, true);
        }
    }

    private static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Bool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string? Clean(string? value, int max)
    {
        if (value is null) return null;
        var text = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return text.Length == 0 ? null : text.Length > max ? text[..max] : text;
    }

    /// <summary>Keeps line breaks, drops other control characters, limits the length.</summary>
    private static string CleanNotes(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var text = new string(value.Replace("\r\n", "\n", StringComparison.Ordinal).Where(c => c is '\n' or '\t' || !char.IsControl(c)).ToArray());
        return text.Length > MaxNotesCharacters ? text[..MaxNotesCharacters] + "\n\n…" : text;
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._+-]{0,199}$")]
    private static partial Regex AssetName();

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex Sha256();
}
