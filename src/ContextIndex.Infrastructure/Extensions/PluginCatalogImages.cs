// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Security.Cryptography;
using ContextIndex.Core.Settings;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// The logos and screenshots of the plugin catalog (optional catalog fields <c>logo</c> and <c>screenshots</c>, at most
/// <see cref="MaxImages"/> per plugin). The browser never contacts the image host: the server fetches an image over https from the catalog's
/// own host or the host of the plugin's package download only (no redirects, no other host, so no third-party trackers), checks its size, its
/// type (PNG, JPEG or WebP by its first bytes; no SVG) and its SHA-256 against the signed catalog, keeps it in a content-addressed cache
/// (data directory, <c>cache/plugin-catalog-images</c>) and hands it to the page as a <c>data:</c> address (the page's content security policy
/// allows images only from itself and <c>data:</c>). An image that fails a check is not shown; the card shows the generic plug icon.
/// </summary>
public sealed class PluginCatalogImages(IHttpClientFactory http, IDataPaths paths, ILogger<PluginCatalogImages> logger, ExtensionUsageMeter? meter = null,
    TimeProvider? time = null)
{
    /// <summary>Logo and screenshots of one plugin together.</summary>
    public const int MaxImages = 8;
    /// <summary>Screenshots of one plugin (with a logo: <see cref="MaxImages"/> - 1).</summary>
    public const int MaxScreenshots = 7;
    public const int MaxLogoBytes = 256 * 1024;
    public const int MaxScreenshotBytes = 1024 * 1024;
    public const string CacheFolder = "plugin-catalog-images";

    /// <summary>An image of the index (all fields optional; <see cref="Parse"/> keeps only valid ones).</summary>
    public sealed record CatalogImage(string? Url, string? Sha256, string? Alt = null, Dictionary<string, string>? AltTranslations = null, int? Width = null,
        int? Height = null, string? Theme = null);

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, string> memory = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Task<string?>> running = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> failedUntil = new(StringComparer.Ordinal);

    /// <summary>A valid image of the index, or null (no https address, no SHA-256, alternative texts clipped, at most 20 translations).</summary>
    public static PluginCatalogImage? Parse(CatalogImage? image)
    {
        if (image?.Url is not { Length: <= 500 } url || PluginCatalogService.Https(url) is null) return null;
        if (image.Sha256 is not { Length: 64 } hash || !hash.All(Uri.IsHexDigit)) return null;
        var translations = image.AltTranslations?.Where(t => t.Key is { Length: 2 } && t.Key.All(char.IsAsciiLetterLower) && t.Value is { Length: > 0 })
            .Take(20).ToDictionary(t => t.Key, t => Clip(t.Value), StringComparer.Ordinal);
        return new PluginCatalogImage(url, hash.ToLowerInvariant(), image.Alt is { Length: > 0 } alt ? Clip(alt) : null, translations is { Count: > 0 } ? translations : null,
            image.Width is > 0 and <= 10_000 ? image.Width : null, image.Height is > 0 and <= 10_000 ? image.Height : null,
            image.Theme is "light" or "dark" ? image.Theme : null);
    }

    /// <summary>The valid screenshots of the index: at most <see cref="MaxScreenshots"/>, and with the logo at most <see cref="MaxImages"/> images.</summary>
    public static IReadOnlyList<PluginCatalogImage> ParseScreenshots(IEnumerable<CatalogImage>? screenshots, bool hasLogo) =>
        (screenshots ?? []).Select(Parse).OfType<PluginCatalogImage>().Take(hasLogo ? MaxImages - 1 : MaxScreenshots).Take(MaxScreenshots).ToList();

    /// <summary>The hosts images of an entry may come from: the catalog's host and the host of the entry's package download (https only).</summary>
    public static IReadOnlySet<string> AllowedHosts(string? catalogUrl, string? downloadUrl)
    {
        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var url in new[] { catalogUrl, downloadUrl })
            if (url is not null && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps) hosts.Add(uri.IdnHost);
        return hosts;
    }

    /// <summary>Whether <paramref name="image"/> may be loaded from its host (https and one of <paramref name="allowedHosts"/>).</summary>
    public static bool Allowed(PluginCatalogImage image, IReadOnlySet<string> allowedHosts) =>
        Uri.TryCreate(image.Url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && allowedHosts.Contains(uri.IdnHost);

    /// <summary>
    /// The image as a <c>data:</c> address, or null when it may not be loaded or fails a check (host, size, type, SHA-256) or cannot be fetched
    /// (tried again after five minutes). Never throws for a bad image.
    /// </summary>
    public async Task<string?> LoadAsync(PluginCatalogImage image, IReadOnlySet<string> allowedHosts, bool logo, CancellationToken cancellationToken)
    {
        if (!Allowed(image, allowedHosts))
        {
            meter?.Count("plugin-store.image.rejected");
            return null;
        }
        if (memory.TryGetValue(image.Sha256, out var known)) return known;
        if (failedUntil.TryGetValue(image.Sha256, out var until) && until > clock.GetUtcNow()) return null;
        var task = running.GetOrAdd(image.Sha256, _ => FetchAsync(image, logo ? MaxLogoBytes : MaxScreenshotBytes));
        try
        {
            return await task.WaitAsync(cancellationToken);
        }
        finally
        {
            if (task.IsCompleted) running.TryRemove(new KeyValuePair<string, Task<string?>>(image.Sha256, task));
        }
    }

    private async Task<string?> FetchAsync(PluginCatalogImage image, int maxBytes)
    {
        var directory = Path.Combine(paths.DataDirectory, "cache", CacheFolder);
        try
        {
            foreach (var cached in Directory.Exists(directory) ? Directory.EnumerateFiles(directory, image.Sha256 + ".*") : [])
            {
                var bytes = await File.ReadAllBytesAsync(cached, CancellationToken.None);
                if (bytes.Length <= maxBytes && Hash(bytes) == image.Sha256 && TypeOf(bytes) is { } cachedType) return Remember(image.Sha256, cachedType, bytes);
                File.Delete(cached);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug("The plugin image cache could not be read: {Message}", ex.Message);
        }

        byte[] data;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var client = http.CreateClient(PluginCatalogService.HttpClientName);
            using var response = await client.GetAsync(image.Url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > 0 and var length && length > maxBytes) return Reject(image, $"larger than {maxBytes / 1024} KB");
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                if (buffer.Length + read > maxBytes) return Reject(image, $"larger than {maxBytes / 1024} KB");
                buffer.Write(chunk, 0, read);
            }
            data = buffer.ToArray();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            logger.LogInformation("A plugin catalog image could not be loaded from {Url}: {Message}", image.Url, ex.Message);
            failedUntil[image.Sha256] = clock.GetUtcNow().AddMinutes(5);
            meter?.Count("plugin-store.image.failed");
            return null;
        }
        if (Hash(data) != image.Sha256) return Reject(image, "its SHA-256 is not the one in the signed catalog");
        if (TypeOf(data) is not { } type) return Reject(image, "it is not a PNG, JPEG or WebP image");
        try
        {
            Directory.CreateDirectory(directory);
            await File.WriteAllBytesAsync(Path.Combine(directory, image.Sha256 + "." + type[(type.IndexOf('/') + 1)..]), data, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug("The plugin image cache could not be written: {Message}", ex.Message);
        }
        meter?.Count("plugin-store.image.loaded");
        return Remember(image.Sha256, type, data);
    }

    private string? Reject(PluginCatalogImage image, string reason)
    {
        logger.LogWarning("A plugin catalog image from {Url} is not shown: {Reason}.", image.Url, reason);
        failedUntil[image.Sha256] = clock.GetUtcNow().AddMinutes(5);
        meter?.Count("plugin-store.image.rejected");
        return null;
    }

    private string Remember(string sha256, string type, byte[] bytes)
    {
        var uri = "data:" + type + ";base64," + Convert.ToBase64String(bytes);
        // A small working set: the cards of a page and one gallery.
        if (memory.Count >= 64) memory.Clear();
        memory[sha256] = uri;
        return uri;
    }

    /// <summary>The image type by the first bytes (PNG, JPEG, WebP), or null.</summary>
    public static string? TypeOf(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 8 && bytes[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return "image/png";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return "image/jpeg";
        if (bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static string Clip(string text) => text.Length > 300 ? text[..300] : text;
}
