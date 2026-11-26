using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>One plugin of the signed catalog.</summary>
public sealed record PluginCatalogEntry(string Id, string Name, string Version, string? Description, string? Publisher, string? Url, string? Download, string? Sha256,
    IReadOnlyList<string> Capabilities, string? PluginApi, string? HostMinVersion, bool Premium)
{
    /// <summary>True when this ContextIndex offers the plugin API revision the entry needs.</summary>
    public bool Compatible => PluginApi is null || (System.Version.TryParse(PluginApi, out var api) && api.Major == PluginSdk.ApiVersion && api.Minor <= PluginSdk.ApiMinorVersion);
}

/// <summary>The catalog settings and the last verified catalog (document <c>extension-points.catalog</c>).</summary>
public sealed class PluginCatalogDocument
{
    public bool Enabled { get; set; }
    public string? Url { get; set; }
    public DateTimeOffset? FetchedAt { get; set; }
    public string? CatalogVersion { get; set; }
    public string? Publisher { get; set; }
    public string? Fingerprint { get; set; }
    public string? Error { get; set; }
    public List<PluginCatalogEntry> Entries { get; set; } = [];
}

/// <summary>A catalog setting change.</summary>
public sealed record PluginCatalogSettingsRequest(bool Enabled, string? Url);

/// <summary>
/// The plugin store's signed catalog (opt-in, off by default): an index of plugins published on a static HTTPS address (GitHub Pages) with a
/// detached signature in the package signature format. The index is shown only when it is signed by a publisher key trusted under
/// Administration → Plugins (the official key or one an administrator added). Fetching never installs anything: a plugin is installed and
/// approved as before. No request is made while the catalog is off.
/// </summary>
public sealed class PluginCatalogService(ExtensionStateStore state, IHttpClientFactory http, IServiceScopeFactory scopes, ILogger<PluginCatalogService> logger,
    ExtensionUsageMeter? meter = null, TimeProvider? time = null)
{
    public const string Document = "catalog";
    public const string CatalogId = "contextindex.plugin-catalog";
    public const string HttpClientName = "plugin-catalog";
    public const int MaxBytes = 1024 * 1024;
    public const string FormatName = "contextindex-plugin-catalog";

    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public async Task<PluginCatalogDocument> GetAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        return await state.GetAsync<PluginCatalogDocument>(Document, cancellationToken);
    }

    /// <summary>Switches the catalog on or off and sets its address (https only). Audited.</summary>
    public async Task<PluginCatalogDocument> SetAsync(AccessScope scope, PluginCatalogSettingsRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var url = string.IsNullOrWhiteSpace(request.Url) ? null : request.Url.Trim();
        if (url is not null && (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || url.Length > 500))
            throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["url"] = ["The catalog address must be an https URL."] });
        if (request.Enabled && url is null)
            throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["url"] = ["The catalog address is required to switch it on."] });
        (bool Enabled, string? Url) before = default;
        await state.UpdateAsync<PluginCatalogDocument>(Document, scope.DisplayName, document =>
        {
            before = (document.Enabled, document.Url);
            if (document.Url != url) { document.Entries = []; document.FetchedAt = null; document.Error = null; document.Publisher = null; document.Fingerprint = null; }
            document.Enabled = request.Enabled;
            document.Url = url;
            return document;
        }, cancellationToken);
        if (before.Enabled != request.Enabled || before.Url != url)
        {
            using var services = scopes.CreateScope();
            await PluginAccess.AuditAsync(services.ServiceProvider.GetRequiredService<IAuditLog>(), scope, "plugin.catalog.settings-changed", "plugin catalog", true,
                AuditChanges.Describe(("enabled", before.Enabled, request.Enabled), ("url", before.Url, url)) ?? "", cancellationToken);
            meter?.Count("plugin-catalog." + (request.Enabled ? "enabled" : "disabled"));
        }
        return await state.GetAsync<PluginCatalogDocument>(Document, cancellationToken);
    }

    /// <summary>Fetches and verifies the catalog (only while it is on). Audited with the outcome.</summary>
    public async Task<PluginCatalogDocument> RefreshAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var current = await state.GetAsync<PluginCatalogDocument>(Document, cancellationToken);
        if (!current.Enabled || current.Url is null) throw new InvalidOperationException("The plugin catalog is off; switch it on first.");
        using var services = scopes.CreateScope();
        var trust = await services.ServiceProvider.GetRequiredService<PluginTrustStore>().LookupAsync(cancellationToken);
        var (entries, verification, version, error) = await FetchAsync(current.Url, trust, cancellationToken);
        await state.UpdateAsync<PluginCatalogDocument>(Document, scope.DisplayName, document =>
        {
            document.FetchedAt = clock.GetUtcNow();
            document.Error = error;
            if (error is null)
            {
                document.Entries = entries;
                document.CatalogVersion = version;
                document.Publisher = verification?.Publisher;
                document.Fingerprint = verification?.Fingerprint;
            }
            return document;
        }, cancellationToken);
        await PluginAccess.AuditAsync(services.ServiceProvider.GetRequiredService<IAuditLog>(), scope, "plugin.catalog.refreshed", current.Url, error is null,
            error ?? $"{entries.Count} plugins; catalog {version}; publisher {verification?.Publisher}", cancellationToken);
        meter?.Count("plugin-catalog.refreshed." + (error is null ? "ok" : "failed"));
        return await state.GetAsync<PluginCatalogDocument>(Document, cancellationToken);
    }

    /// <summary>Downloads <c>&lt;url&gt;</c> and <c>&lt;url&gt;.sig</c>, verifies the signature with the trusted keys and parses the index.</summary>
    internal async Task<(List<PluginCatalogEntry> Entries, PackageSignatureVerification? Verification, string? Version, string? Error)> FetchAsync(string url,
        Func<string, TrustedPublisherKey?> trust, CancellationToken cancellationToken)
    {
        byte[] index, signature;
        try
        {
            var client = http.CreateClient(HttpClientName);
            index = await ReadBoundedAsync(client, url, cancellationToken);
            signature = await ReadBoundedAsync(client, url + ".sig", cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
        {
            logger.LogWarning("Fetching the plugin catalog failed: {Message}", ex.Message);
            return ([], null, null, "The catalog could not be downloaded: " + Clip(ex.Message));
        }
        CatalogIndex? parsed;
        try { parsed = JsonSerializer.Deserialize<CatalogIndex>(index, ExtensionStateStore.Json); }
        catch (JsonException) { return ([], null, null, "The catalog is not valid JSON."); }
        if (parsed is null || parsed.Format != FormatName || parsed.FormatVersion != 1 || string.IsNullOrWhiteSpace(parsed.Version))
            return ([], null, null, "The catalog has an unknown format.");
        var verification = PackageSigner.Verify(signature, new Dictionary<string, string>(StringComparer.Ordinal) { ["index.json"] = Convert.ToHexStringLower(SHA256.HashData(index)) },
            CatalogId, parsed.Version, trust);
        if (verification.State != PackageSignatureState.Trusted)
            return ([], verification, parsed.Version, "The catalog is not signed by a trusted publisher: " + verification.Detail);
        var entries = (parsed.Plugins ?? []).Where(p => p.Id is { Length: > 0 and <= 100 } && p.Name is { Length: > 0 } && p.Version is { Length: > 0 }).Take(500)
            .Select(p => new PluginCatalogEntry(p.Id!, Clip(p.Name!), Clip(p.Version!), p.Description is null ? null : Clip(p.Description, 2000), p.Publisher, Https(p.Url),
                Https(p.Download), p.Sha256, (p.Capabilities ?? []).Where(PluginCapabilities.IsKnown).ToList(), p.PluginApi, p.HostMinVersion, p.Premium))
            .ToList();
        return (entries, verification, parsed.Version, null);
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpClient client, string url, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxBytes) throw new InvalidDataException($"The file is larger than {MaxBytes / 1024} KB.");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private static string? Https(string? url) => url is not null && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? url : null;
    private static string Clip(string text, int max = 300) => text.Length > max ? text[..max] : text;

    private sealed record CatalogIndex(string? Format, int FormatVersion, string? Version, List<CatalogPlugin>? Plugins);

    private sealed record CatalogPlugin(string? Id, string? Name, string? Version, string? Description, string? Publisher, string? Url, string? Download, string? Sha256,
        List<string>? Capabilities, string? PluginApi, string? HostMinVersion, bool Premium);
}
