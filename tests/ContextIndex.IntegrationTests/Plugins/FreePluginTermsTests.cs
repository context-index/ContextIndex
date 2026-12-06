// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// Free plugins that may become paid (manifest and catalog <c>pricing</c>): no install without the free-plugin terms - by upload or from the
/// catalog, where the terms come before the download - and the acceptance is stored with the install record and audited. The catalog shows every
/// plugin's fit for this computer and refuses one that does not fit; its download is checked against the catalog's SHA-256.
/// </summary>
public sealed class FreePluginTermsTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly CatalogDownloads downloads = new();
    private PackageWebFactory factory = null!;
    private HttpClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        factory = new PackageWebFactory(services: s => s.AddSingleton<IHttpClientFactory>(downloads));
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        // Unsigned test packages are allowed (the signature rules are tested elsewhere).
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    private static string Manifest(string id, string pricing, string requirements = "") => $$"""
        {
          "schemaVersion": 1, "id": "{{id}}", "name": "Free lines", "version": "1.0.0", "publisher": { "name": "Acme Ltd" }, "license": "MIT",
          "pluginApiVersion": 1, "host": { "minVersion": "0.9.0" }, "capabilities": [ "content-analyzer" ], "activation": { "requiresRestart": false },
          {{requirements}}
          "pricing": {{pricing}}
        }
        """;

    private static byte[] Package(string id, string? requirements = null) =>
        TestPackages.LinesPackage(id, "1.0.0", "f:", manifest: Manifest(id, """{ "model": "free", "mayBecomePaid": true }""", requirements ?? ""));

    private Task<HttpResponseMessage> UploadAsync(byte[] package, string? terms)
    {
        var content = new ByteArrayContent(package);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.contextindex.plugin-package");
        return admin.PostAsync("/api/v1/admin/plugins/packages?fileName=free.cipkg" + (terms is null ? "" : "&acceptFreeTerms=" + terms), content, Ct);
    }

    [Fact]
    public async Task A_free_plugin_that_may_become_paid_is_installed_only_with_the_terms_accepted_and_the_acceptance_is_kept()
    {
        var package = Package("acme.free");
        var refused = await UploadAsync(package, null);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("is a free plugin with free-plugin terms", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(package, "2020-01-01")).StatusCode);
        Assert.Contains(await factory.AuditAsync("plugin.package.rejected"), a => !a.Success && a.Details!.Contains("free-plugin terms", StringComparison.Ordinal));

        var installed = await UploadAsync(package, FreePluginTerms.Version);
        Assert.True(installed.StatusCode == HttpStatusCode.OK, await installed.Content.ReadAsStringAsync(Ct));
        var acceptance = factory.Services.GetRequiredService<FreePluginTermsStore>().Latest("acme.free");
        Assert.NotNull(acceptance);
        Assert.Equal((FreePluginTerms.Version, "upload", "1.0.0", FreePluginTerms.Text), (acceptance.TermsVersion, acceptance.Source, acceptance.PluginVersion, acceptance.Text));
        var audit = Assert.Single(await factory.AuditAsync("plugin.free-terms.accepted"));
        Assert.Contains(FreePluginTerms.Version, audit.Details, StringComparison.Ordinal);
        Assert.Null(acceptance.LicenseTermsVersion);
        Assert.DoesNotContain("licence terms version", audit.Details, StringComparison.Ordinal);

        // A paid plugin (or one without pricing) needs no terms.
        var paid = TestPackages.LinesPackage("acme.paid", "1.0.0", "p:", manifest: Manifest("acme.paid", """{ "model": "paid", "mayBecomePaid": false }"""));
        Assert.Equal(HttpStatusCode.OK, (await UploadAsync(paid, null)).StatusCode);
    }

    [Fact]
    public async Task The_catalog_shows_each_plugins_fit_and_installs_a_verified_download_after_the_terms()
    {
        var other = PluginHostPlatformProvider.OperatingSystemName == "windows" ? "linux" : "windows";
        var package = Package("acme.catalog");
        downloads.Files["https://plugins.example.org/acme.catalog-1.0.0.cipkg"] = package;
        downloads.Files["https://plugins.example.org/acme.tampered-1.0.0.cipkg"] = package;
        var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(package));
        var state = factory.Services.GetRequiredService<ExtensionStateStore>();
        await state.UpdateAsync<PluginCatalogDocument>(PluginCatalogService.Document, "test", document =>
        {
            document.Enabled = true;
            document.Url = "https://plugins.example.org/index.json";
            document.CatalogVersion = "2026.11.26";
            document.Entries =
            [
                new PluginCatalogEntry("acme.catalog", "Free lines", "1.0.0", "A free plugin", "Acme Ltd", null, "https://plugins.example.org/acme.catalog-1.0.0.cipkg", sha,
                    ["content-analyzer"], "1.3", "0.9.0", false) { Pricing = new PluginPricing("free", true), SizeBytes = package.Length },
                new PluginCatalogEntry("acme.elsewhere", "Elsewhere", "1.0.0", null, "Acme Ltd", null, "https://plugins.example.org/acme.catalog-1.0.0.cipkg", sha,
                    ["content-analyzer"], "1.3", "0.9.0", false)
                {
                    Requirements = new PluginRequirements([other], null, null, [new PluginHardwareRequirement("gpu", ["nvidia"], null)], null),
                },
                new PluginCatalogEntry("acme.tampered", "Tampered", "1.0.0", null, "Acme Ltd", null, "https://plugins.example.org/acme.tampered-1.0.0.cipkg", new string('0', 64),
                    ["content-analyzer"], "1.3", "0.9.0", false),
            ];
            return document;
        }, Ct);

        var items = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins/catalog/plugins", Ct);
        JsonElement Item(string id) => items.EnumerateArray().Single(i => i.GetProperty("entry").GetProperty("id").GetString() == id);
        Assert.True(Item("acme.catalog").GetProperty("platform").GetProperty("compatible").GetBoolean());
        Assert.True(Item("acme.catalog").GetProperty("installable").GetBoolean());
        Assert.True(Item("acme.catalog").GetProperty("entry").GetProperty("freeTermsRequired").GetBoolean());
        var elsewhere = Item("acme.elsewhere");
        Assert.False(elsewhere.GetProperty("platform").GetProperty("compatible").GetBoolean());
        Assert.Contains("only", elsewhere.GetProperty("platform").GetProperty("reasons")[0].GetString(), StringComparison.Ordinal);
        Assert.False(elsewhere.GetProperty("installable").GetBoolean());

        // The terms come before the download: nothing is fetched without them.
        var refused = await admin.PostAsJsonAsync("/api/v1/admin/plugins/catalog/plugins/acme.catalog/install", new PluginCatalogInstallRequest(false, null), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Empty(downloads.Requests);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/v1/admin/plugins/catalog/plugins/acme.elsewhere/install", new PluginCatalogInstallRequest(true, FreePluginTerms.Version), Ct)).StatusCode);

        // The dialog linked the licence terms the cloud has published (version 2026-12): recorded with the acceptance and in its audit event.
        var installed = await admin.PostAsJsonAsync("/api/v1/admin/plugins/catalog/plugins/acme.catalog/install", new PluginCatalogInstallRequest(true, FreePluginTerms.Version, "2026-12"), Ct);
        Assert.True(installed.StatusCode == HttpStatusCode.OK, await installed.Content.ReadAsStringAsync(Ct));
        Assert.Equal("acme.catalog", (await installed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("pluginId").GetString());
        Assert.Single(downloads.Requests);
        var accepted = factory.Services.GetRequiredService<FreePluginTermsStore>().Latest("acme.catalog")!;
        Assert.Equal(("catalog", "2026-12"), (accepted.Source, accepted.LicenseTermsVersion));
        Assert.Contains(await factory.AuditAsync("plugin.free-terms.accepted"), a => a.Details!.Contains("licence terms version 2026-12 linked", StringComparison.Ordinal));
        Assert.Contains(await factory.AuditAsync("plugin.catalog.installed"), a => a.Success && a.Details!.Contains(sha, StringComparison.Ordinal));
        Assert.Equal("1.0.0", Item2(await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins/catalog/plugins", Ct), "acme.catalog").GetProperty("installedVersion").GetString());

        // A download that does not match the signed catalog is refused before anything is installed: the catalog is loaded again once (here
        // it cannot be reached), then the install fails with 409 plugin-catalog-stale (PluginCatalogStaleRetryTests covers the retry).
        var tampered = await admin.PostAsJsonAsync("/api/v1/admin/plugins/catalog/plugins/acme.tampered/install", new PluginCatalogInstallRequest(false, null), Ct);
        Assert.Equal(HttpStatusCode.Conflict, tampered.StatusCode);
        Assert.Contains("does not match the signed catalog", await tampered.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Contains(await factory.AuditAsync("plugin.catalog.installed"), a => !a.Success);
    }

    private static JsonElement Item2(JsonElement items, string id) => items.EnumerateArray().Single(i => i.GetProperty("entry").GetProperty("id").GetString() == id);

    /// <summary>The catalog's package downloads (every other HTTP client of the host answers 404).</summary>
    private sealed class CatalogDownloads : IHttpClientFactory
    {
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);
        public List<string> Requests { get; } = [];

        public HttpClient CreateClient(string name) => new(new Handler(this));

        private sealed class Handler(CatalogDownloads owner) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var url = request.RequestUri!.ToString();
                if (owner.Files.ContainsKey(url)) lock (owner.Requests) owner.Requests.Add(url);
                return Task.FromResult(owner.Files.TryGetValue(url, out var bytes)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes), RequestMessage = request }
                    : new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request, Content = new StringContent("", Encoding.UTF8) });
            }
        }
    }
}
