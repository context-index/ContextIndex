using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// A catalog install with a stale stored catalog (the catalog server was rebuilt with new packages after this server loaded index.json): the
/// installer loads the signed catalog again once, verifies it and retries with the fresh entry; only a second mismatch fails, with HTTP 409 and
/// the problem code plugin-catalog-stale. Both outcomes are audited (plugin.catalog.stale-retry) and counted. The store loads a catalog
/// older than PluginCatalogService.StoreRefreshAge again when it opens.
/// </summary>
public sealed class PluginCatalogStaleRetryTests : IAsyncLifetime
{
    private const string Index = "https://plugins.example.org/index.json";
    private const string Download = "https://plugins.example.org/acme.rebuilt-1.0.0.cipkg";
    private const string PluginId = "acme.rebuilt";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly CatalogServer server = new();
    private readonly PublisherKeyPair key = PublisherKeys.Generate();
    private PackageWebFactory factory = null!;
    private HttpClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        factory = new PackageWebFactory(services: s => s.AddSingleton<IHttpClientFactory>(server));
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        // Unsigned test packages are allowed (the package signature rules are tested elsewhere); the catalog itself is signed by a trusted key.
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/v1/admin/plugins/package-policy", new { allowUnverified = true }, Ct)).StatusCode);
        var trusted = await admin.PostAsJsonAsync("/api/v1/admin/plugins/publishers",
            new AddPublisherKeyRequest("Catalog publisher", key.PublicKey, PublisherKeys.Fingerprint(key.PublicKey), null), Ct);
        Assert.True(trusted.IsSuccessStatusCode, await trusted.Content.ReadAsStringAsync(Ct));
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    private static byte[] Package(string prefix) => TestPackages.LinesPackage(PluginId, "1.0.0", prefix);

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>The catalog server publishes a signed index naming <paramref name="sha"/> for the package.</summary>
    private void Publish(string version, string sha)
    {
        var index = Encoding.UTF8.GetBytes($$"""
            {"format":"contextindex-plugin-catalog","formatVersion":1,"version":"{{version}}","plugins":[
              {"id":"{{PluginId}}","name":"Rebuilt lines","version":"1.0.0","publisher":"Acme Ltd","download":"{{Download}}","sha256":"{{sha}}",
               "capabilities":["content-analyzer"],"pluginApi":"1.3"}]}
            """);
        server.Files[Index] = index;
        server.Files[Index + ".sig"] = PackageSigner.Sign(new Dictionary<string, string> { ["index.json"] = Sha(index) }, PluginCatalogService.CatalogId, version,
            "Catalog publisher", key.PrivateKeyPem);
    }

    /// <summary>Switches the catalog on and loads it (this server stores version <paramref name="version"/>).</summary>
    private async Task LoadCatalogAsync(string version)
    {
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/v1/admin/plugins/catalog", new PluginCatalogSettingsRequest(true, Index), Ct)).StatusCode);
        var refreshed = await admin.PostAsync("/api/v1/admin/plugins/catalog/refresh", null, Ct);
        var document = await refreshed.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(!document.TryGetProperty("error", out var error) || error.ValueKind == JsonValueKind.Null, document.ToString());
        Assert.Equal(version, document.GetProperty("catalogVersion").GetString());
    }

    private Task<HttpResponseMessage> InstallAsync() =>
        admin.PostAsJsonAsync($"/api/v1/admin/plugins/catalog/plugins/{PluginId}/install", new PluginCatalogInstallRequest(false, null), Ct);

    private int Count(string key) => (int)factory.Services.GetRequiredService<ContextIndex.Core.Usage.FeatureUsageCounters>().Snapshot()
        .GetValueOrDefault("feature:" + key);

    [Fact]
    public async Task A_package_rebuilt_after_the_catalog_was_loaded_is_installed_after_loading_the_catalog_again()
    {
        var old = Package("old:");
        Publish("2026.11.27", Sha(old));
        server.Files[Download] = old;
        await LoadCatalogAsync("2026.11.27");

        // The catalog server is rebuilt: a new package (new SHA-256) and a new signed index; this server still stores the old index.
        var rebuilt = Package("new:");
        Assert.NotEqual(Sha(old), Sha(rebuilt));
        server.Files[Download] = rebuilt;
        Publish("2026.11.28", Sha(rebuilt));
        server.Requests.Clear();

        var installed = await InstallAsync();
        Assert.True(installed.StatusCode == HttpStatusCode.OK, await installed.Content.ReadAsStringAsync(Ct));
        Assert.Equal(PluginId, (await installed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("pluginId").GetString());
        // One download: the package already downloaded is the one the fresh catalog names.
        Assert.Equal(1, server.Requests.Count(r => r == Download));
        Assert.Contains(Index, server.Requests);

        var retry = Assert.Single(await factory.AuditAsync("plugin.catalog.stale-retry"));
        Assert.True(retry.Success);
        Assert.Contains("2026.11.27", retry.Details, StringComparison.Ordinal);
        Assert.Contains(Sha(rebuilt), retry.Details, StringComparison.Ordinal);
        Assert.Contains(await factory.AuditAsync("plugin.catalog.installed"), a => a.Success && a.Details!.Contains(Sha(rebuilt), StringComparison.Ordinal));
        Assert.Contains(await factory.AuditAsync("plugin.catalog.refreshed"), a => a.Success && a.Details!.Contains("2026.11.28", StringComparison.Ordinal));
        Assert.Equal(1, Count("plugin-catalog.stale-retry.ok"));
        Assert.Equal(0, Count("plugin-catalog.stale-retry.failed"));
        var catalog = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins/catalog", Ct);
        Assert.Equal("2026.11.28", catalog.GetProperty("catalogVersion").GetString());
    }

    [Fact]
    public async Task A_package_that_still_does_not_match_after_loading_the_catalog_again_is_refused_with_409_and_nothing_is_installed()
    {
        var published = Package("published:");
        Publish("2026.11.27", Sha(published));
        server.Files[Download] = published;
        await LoadCatalogAsync("2026.11.27");

        // The package on the server changed after the catalog was signed: the fresh catalog still names the old hash.
        server.Files[Download] = Package("changed:");
        server.Requests.Clear();

        var refused = await InstallAsync();
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(PluginCatalogStaleException.Code, problem.GetProperty("code").GetString());
        Assert.Equal(PluginId, problem.GetProperty("pluginId").GetString());
        Assert.Contains("also after the catalog was loaded again; nothing was installed", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Contains("Refresh the catalog", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Contains(Index, server.Requests);

        var retry = Assert.Single(await factory.AuditAsync("plugin.catalog.stale-retry"));
        Assert.False(retry.Success);
        Assert.Contains("is still not the catalog's", retry.Details, StringComparison.Ordinal);
        Assert.Contains(await factory.AuditAsync("plugin.catalog.installed"), a => !a.Success);
        Assert.DoesNotContain(await factory.AuditAsync("plugin.catalog.installed"), a => a.Success);
        Assert.Equal(1, Count("plugin-catalog.stale-retry.failed"));
        Assert.Equal(0, Count("plugin-catalog.stale-retry.ok"));
        Assert.False(Directory.Exists(Path.Combine(factory.Plugins, PluginId)));
        var items = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins/catalog/plugins", Ct);
        Assert.False(items.EnumerateArray().Single().TryGetProperty("installedVersion", out var version) && version.ValueKind != JsonValueKind.Null);
    }

    [Fact]
    public async Task An_unreachable_catalog_on_the_retry_fails_with_the_reason_and_the_store_reloads_an_old_catalog_when_it_opens()
    {
        var published = Package("published:");
        Publish("2026.11.27", Sha(published));
        server.Files[Download] = Package("changed:");
        await LoadCatalogAsync("2026.11.27");
        server.Files.Remove(Index);

        var refused = await InstallAsync();
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var retry = Assert.Single(await factory.AuditAsync("plugin.catalog.stale-retry"));
        Assert.False(retry.Success);
        Assert.Contains("could not be loaded again", retry.Details, StringComparison.Ordinal);

        // The store's age rule: loaded just now is current; older than StoreRefreshAge (or never loaded) is loaded again when the store opens.
        var service = factory.Services.GetRequiredService<PluginCatalogService>();
        Assert.False(service.NeedsRefresh(new PluginCatalogDocument { Enabled = true, Url = Index, FetchedAt = DateTimeOffset.UtcNow }));
        Assert.True(service.NeedsRefresh(new PluginCatalogDocument { Enabled = true, Url = Index, FetchedAt = DateTimeOffset.UtcNow - PluginCatalogService.StoreRefreshAge - TimeSpan.FromMinutes(1) }));
        Assert.True(service.NeedsRefresh(new PluginCatalogDocument { Enabled = true, Url = Index }));
        Assert.False(service.NeedsRefresh(new PluginCatalogDocument { Enabled = false, Url = Index }));
    }

    /// <summary>The catalog server: index.json, its signature and the packages (every other address answers 404).</summary>
    private sealed class CatalogServer : IHttpClientFactory
    {
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);
        public List<string> Requests { get; } = [];

        public HttpClient CreateClient(string name) => new(new Handler(this));

        private sealed class Handler(CatalogServer owner) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var url = request.RequestUri!.ToString();
                lock (owner.Requests) owner.Requests.Add(url);
                return Task.FromResult(owner.Files.TryGetValue(url, out var bytes)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes), RequestMessage = request }
                    : new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request, Content = new StringContent("", Encoding.UTF8) });
            }
        }
    }
}
