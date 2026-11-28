using System.Net;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Cloud;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Signing;
using ContextIndex.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>
/// The plugin store's server side: the catalog format additions (store category, long description, licence, permissions, logo and at most
/// seven screenshots; unknown fields ignored, invalid ones dropped), the reason when the server cannot reach the catalog, the catalog address
/// fixed in a container image, the verified images (own hosts, SHA-256, type, cache) and the per-user favourites with the cloud sync.
/// </summary>
public sealed class PluginStoreTests
{
    private const string Url = "https://plugins.example.org/index.json";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Http(Func<HttpRequestMessage, HttpResponseMessage> answer) : IHttpClientFactory
    {
        public List<string> Requests { get; } = [];

        public HttpClient CreateClient(string name) => new(new Handler(this, answer));

        private sealed class Handler(Http owner, Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                lock (owner.Requests) owner.Requests.Add(request.RequestUri!.ToString());
                return Task.FromResult(answer(request));
            }
        }
    }

    private static HttpResponseMessage Bytes(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    private static (byte[] Index, byte[] Signature, PublisherKeyPair Key) Signed(string json)
    {
        var key = PublisherKeys.Generate();
        var index = Encoding.UTF8.GetBytes(json);
        var signature = PackageSigner.Sign(new Dictionary<string, string> { ["index.json"] = Convert.ToHexStringLower(SHA256.HashData(index)) },
            PluginCatalogService.CatalogId, "2026.11.28", "ContextIndex", key.PrivateKeyPem);
        return (index, signature, key);
    }

    private static PluginCatalogService Service(TestEnvironment env, IHttpClientFactory http, PluginCatalogLock? catalogLock = null) =>
        new(env.Services.GetRequiredService<ExtensionStateStore>(), http, env.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<PluginCatalogService>.Instance,
            catalogLock: catalogLock);

    [Fact]
    public async Task The_catalog_reads_the_store_fields_ignores_unknown_ones_and_drops_invalid_images()
    {
        var hash = new string('b', 64);
        var screenshots = string.Join(",", Enumerable.Range(1, 9).Select(i =>
            "{\"url\":\"https://plugins.example.org/s" + i + ".png\",\"sha256\":\"" + hash + "\",\"alt\":\"Shot " + i + "\",\"theme\":\"" + (i % 2 == 0 ? "dark" : "light") + "\"}"));
        var (index, signature, key) = Signed($$$"""
            {"format":"contextindex-plugin-catalog","formatVersion":1,"version":"2026.11.28","newTopLevelField":true,"plugins":[
              {"id":"acme.lines","name":"Lines pack","version":"1.0.0","capabilities":["content-analyzer"],"storeCategory":"analytics",
               "longDescription":"One.\n\nTwo.","license":"MIT","futureField":{"x":1},
               "permissions":{"network":[{"host":"api.example.org","purpose":"Definitions."}]},
               "icon":{"url":"https://plugins.example.org/logo.png","sha256":"{{{hash}}}"},
               "screenshots":[{"url":"http://insecure.example.org/x.png","sha256":"{{{hash}}}"},{"url":"https://plugins.example.org/nohash.png"},{{{screenshots}}}]},
              {"id":"acme.plain","name":"Plain","version":"1.0.0","capabilities":["source-connector"],"category":"feature","permissions":{"network":[{"host":"BAD HOST"}]}}]}
            """);
        await using var env = await TestEnvironment.CreateAsync();
        var http = new Http(r => r.RequestUri!.ToString() == Url ? Bytes(index) : Bytes(signature));
        var trusted = new TrustedPublisherKey("ContextIndex", PublisherKeys.ParsePublicKey(key.PublicKey));
        var (entries, _, _, error, kind, _) = await Service(env, http).FetchAsync(Url, _ => trusted, Ct);
        Assert.Null(error);
        Assert.Null(kind);
        var lines = entries[0];
        Assert.Equal("analytics", lines.StoreCategory);
        Assert.Equal("One.\n\nTwo.", lines.LongDescription);
        Assert.Equal("MIT", lines.License);
        Assert.Equal("api.example.org", Assert.Single(lines.Permissions!.Network).Host);
        Assert.Equal("https://plugins.example.org/logo.png", lines.Logo!.Url);
        // At most eight images: the logo and seven screenshots; the http and hashless ones are dropped.
        Assert.Equal(7, lines.Screenshots.Count);
        Assert.Equal(["light", "dark"], lines.Screenshots.Take(2).Select(s => s.Theme));
        var plain = entries[1];
        Assert.Equal("connectors", plain.StoreCategory);
        Assert.Null(plain.Permissions);
        Assert.Null(plain.Logo);
        Assert.Empty(plain.Screenshots);
    }

    [Fact]
    public async Task An_unreachable_catalog_is_stored_with_the_reason_and_shown_as_such()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var service = Service(env, new Http(_ => throw new HttpRequestException(HttpRequestError.NameResolutionError, "No such host is known.")));
        await service.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, Url), Ct);
        var refreshed = await service.RefreshAsync(TestEnvironment.Admin, Ct);
        Assert.Equal("unreachable", refreshed.ErrorKind);
        Assert.Equal(StoreConnectivity.Dns, refreshed.ErrorReason);
        Assert.Contains("could not be downloaded", refreshed.Error, StringComparison.Ordinal);

        var notFound = Service(env, new Http(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        Assert.Equal("http-404", (await notFound.RefreshAsync(TestEnvironment.Admin, Ct)).ErrorReason);
        Assert.Equal(StoreConnectivity.Timeout, StoreConnectivity.Classify(new TaskCanceledException()));
        Assert.Equal(StoreConnectivity.Tls, StoreConnectivity.Classify(new HttpRequestException(HttpRequestError.SecureConnectionError, "TLS")));
        Assert.Equal(StoreConnectivity.Connection, StoreConnectivity.Classify(new HttpRequestException(HttpRequestError.ConnectionError, "refused")));
    }

    [Fact]
    public async Task In_a_container_the_catalog_address_cannot_be_changed_but_the_catalog_can_be_switched()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var http = new Http(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var locked = Service(env, http, new PluginCatalogLock("https://official.example.org/index.json", container: true));
        var error = await Assert.ThrowsAsync<ValidationException>(() => locked.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, Url), Ct));
        Assert.Contains("fixed in this container image", string.Join(" ", error.Errors["url"]), StringComparison.Ordinal);
        var on = await locked.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, null), Ct);
        Assert.True(on.Enabled);
        Assert.True(on.UrlLocked);
        Assert.Equal("container", on.UrlLockReason);
        Assert.Equal("https://official.example.org/index.json", on.Url);
        Assert.False((await locked.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(false, "https://official.example.org/index.json"), Ct)).Enabled);

        var none = Service(env, http, new PluginCatalogLock(null, container: true));
        await Assert.ThrowsAsync<ValidationException>(() => none.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, null), Ct));

        // Outside a container (no configured address) the address stays the administrator's choice.
        var developer = Service(env, http, new PluginCatalogLock(null, container: false));
        var dev = await developer.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, "https://localhost:5199/dev/index.json"), Ct);
        Assert.Equal("https://localhost:5199/dev/index.json", dev.Url);
        Assert.False(dev.UrlLocked);
    }

    [Fact]
    public async Task Images_are_loaded_only_from_their_own_hosts_verified_and_cached()
    {
        await using var env = await TestEnvironment.CreateAsync();
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
        byte[] svg = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'/>");
        var http = new Http(r => r.RequestUri!.AbsolutePath switch { "/logo.png" => Bytes(png), "/logo.svg" => Bytes(svg), _ => new HttpResponseMessage(HttpStatusCode.NotFound) });
        var images = new PluginCatalogImages(http, env.Services.GetRequiredService<IDataPaths>(), NullLogger<PluginCatalogImages>.Instance);
        var hosts = PluginCatalogImages.AllowedHosts(Url, "https://plugins.example.org/acme.cipkg");
        var logo = new PluginCatalogImage("https://plugins.example.org/logo.png", Convert.ToHexStringLower(SHA256.HashData(png)));

        var uri = await images.LoadAsync(logo, hosts, logo: true, Ct);
        Assert.Equal("data:image/png;base64," + Convert.ToBase64String(png), uri);
        Assert.Single(http.Requests);
        Assert.Equal(uri, await images.LoadAsync(logo, hosts, logo: true, Ct));
        Assert.Single(http.Requests);
        // A fresh instance reads the content-addressed cache of the data directory, nothing is downloaded again.
        var again = new PluginCatalogImages(http, env.Services.GetRequiredService<IDataPaths>(), NullLogger<PluginCatalogImages>.Instance);
        Assert.Equal(uri, await again.LoadAsync(logo, hosts, logo: true, Ct));
        Assert.Single(http.Requests);

        Assert.Null(await images.LoadAsync(logo with { Url = "https://tracker.example.net/logo.png" }, hosts, logo: true, Ct));
        Assert.Null(await images.LoadAsync(logo with { Sha256 = new string('0', 64) }, hosts, logo: true, Ct));
        Assert.Null(await images.LoadAsync(new PluginCatalogImage("https://plugins.example.org/logo.svg", Convert.ToHexStringLower(SHA256.HashData(svg))), hosts, logo: true, Ct));
        Assert.DoesNotContain(http.Requests, r => r.Contains("tracker", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Favourites_are_per_user_audited_and_kept_locally_while_the_cloud_offers_none()
    {
        await using var setup = await CloudServiceTests.CreateAsync();
        var favorites = setup.Env.Services.GetRequiredService<PluginStoreFavoritesService>();
        var alice = AccessScope.LocalAdministrator("ui") with { UserId = "alice", DisplayName = "alice" };
        var bob = AccessScope.LocalAdministrator("ui") with { UserId = "bob", DisplayName = "bob" };
        var view = await favorites.SetAsync(alice, "contextindex.npu-acceleration", true, Ct);
        Assert.Equal(["contextindex.npu-acceleration"], view.PluginIds);
        Assert.Equal(PluginFavoritesSyncStates.Local, view.Sync);
        Assert.Empty((await favorites.GetAsync(bob, Ct)).PluginIds);
        await favorites.SetAsync(alice, "contextindex.npu-acceleration", true, Ct);
        Assert.Empty((await favorites.SetAsync(alice, "contextindex.npu-acceleration", false, Ct)).PluginIds);
        var audit = await setup.AuditAsync("plugin-store.favorite-changed");
        Assert.Equal(2, audit.Count);
        Assert.Contains("favorite: false → true", audit[0].Details, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ValidationException>(() => favorites.SetAsync(alice, "bad id!", true, Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => favorites.GetAsync(AccessScope.Anonymous, Ct));
    }

    [Fact]
    public async Task Linked_favourites_of_the_account_owner_are_merged_with_the_cloud_account_when_it_offers_them()
    {
        CloudService.ResetFavoritesAvailability();
        await using var setup = await CloudServiceTests.CreateAsync();
        var userId = await setup.Env.WithScopeAsync(async sp => (await sp.GetRequiredService<ContextIndexDbContext>().Users.AsNoTracking().FirstAsync(Ct)).Id);
        setup.Cloud.AccountEmail = (await setup.Env.WithScopeAsync(async sp => (await sp.GetRequiredService<ContextIndexDbContext>().Users.AsNoTracking().FirstAsync(Ct)).Email))!;
        await setup.RunAsync(s => s.StartLinkAsync(TestEnvironment.Admin, Ct));
        setup.Cloud.ApproveLink();
        setup.Time.Now += TimeSpan.FromSeconds(5);
        Assert.True((await setup.RunAsync(s => s.PollLinkAsync(TestEnvironment.Admin, Ct))).Linked);

        var owner = AccessScope.LocalAdministrator("ui") with { UserId = userId, DisplayName = "admin" };
        var favorites = setup.Env.Services.GetRequiredService<PluginStoreFavoritesService>();
        // The real cloud has no favourites yet: unavailable, kept here.
        var local = await favorites.SetAsync(owner, "contextindex.dark-mode", true, Ct);
        Assert.Equal(PluginFavoritesSyncStates.Unavailable, local.Sync);
        Assert.Equal(["contextindex.dark-mode"], local.PluginIds);

        // A cloud that offers them: union, the newer change wins; only plugin ids and times are sent.
        CloudService.ResetFavoritesAvailability();
        setup.Cloud.FavouritesSupported = true;
        setup.Cloud.Favourites.Add(new FakeCloud.FavouriteMark("contextindex.npu-acceleration", true, setup.Time.Now.AddMinutes(-1)));
        setup.Cloud.Favourites.Add(new FakeCloud.FavouriteMark("contextindex.dark-mode", false, setup.Time.Now.AddDays(-1)));
        var synced = await favorites.GetAsync(owner, Ct);
        Assert.Equal(PluginFavoritesSyncStates.Synced, synced.Sync);
        Assert.Equal(["contextindex.dark-mode", "contextindex.npu-acceleration"], synced.PluginIds);
        Assert.Equal(2, setup.Cloud.Favourites.Count(f => f.Favourite));
        var put = setup.Cloud.Calls.Last(c => c.Method == "PUT" && c.Path == "/api/v1/account/favourites");
        Assert.DoesNotContain("@", put.Text, StringComparison.Ordinal);

        // Another administrator of this installation is not the account's owner: local only.
        var other = AccessScope.LocalAdministrator("ui") with { UserId = "someone-else", DisplayName = "other" };
        Assert.Equal(PluginFavoritesSyncStates.OtherAccount, (await favorites.SetAsync(other, "contextindex.dark-mode", true, Ct)).Sync);
    }
}
