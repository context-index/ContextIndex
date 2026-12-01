// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Plugins;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>
/// The plugin catalog address by configuration (<c>ContextIndex:Plugins:Catalog</c>): configured values take precedence over the database
/// setting, are written into it (audited) and are locked for administrators (409, problem code <c>plugin-catalog-locked</c>); in the
/// official container the address comes only from the configuration. Loopback http (development only) and the refusal of http redirects.
/// </summary>
public sealed class PluginCatalogConfigurationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class FakeEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "ContextIndex";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    /// <summary>Answers every request with 200 and an empty body; <see cref="RedirectTo"/> makes the final address another one (a followed redirect).</summary>
    private sealed class FakeHttp : IHttpClientFactory
    {
        public string? RedirectTo { get; set; }
        public List<string> Requests { get; } = [];

        public HttpClient CreateClient(string name) => new(new Handler(this));

        private sealed class Handler(FakeHttp owner) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                owner.Requests.Add(request.RequestUri!.ToString());
                var final = owner.RedirectTo is { } target ? new HttpRequestMessage(HttpMethod.Get, target) : request;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent("{}"u8.ToArray()), RequestMessage = final });
            }
        }
    }

    private static PluginCatalogService Service(TestEnvironment env, PluginCatalogOptions catalog, string environment = "Production", bool container = false,
        FakeHttp? http = null) =>
        new(env.Services.GetRequiredService<ExtensionStateStore>(), http ?? new FakeHttp(), env.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<PluginCatalogService>.Instance, options: new PluginOptions { Catalog = catalog }, environment: new FakeEnvironment(environment),
            configuration: new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                [PluginCatalogService.ContainerVariable] = container ? "true" : "false",
            }).Build());

    private static async Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action) =>
        await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).ToListAsync(Ct));

    [Fact]
    public async Task Configured_values_take_precedence_are_written_into_the_database_and_cannot_be_changed_by_administrators()
    {
        await using var env = await TestEnvironment.CreateAsync();
        // An administrator's earlier setting in the database.
        var before = Service(env, new PluginCatalogOptions());
        await before.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(false, "https://old.example.org/index.json"), Ct);
        Assert.False((await before.GetAsync(TestEnvironment.Admin, Ct)).UrlLocked);

        var service = Service(env, new PluginCatalogOptions { Enabled = true, Url = " https://plugins.example.org/index.json " });
        var document = await service.GetAsync(TestEnvironment.Admin, Ct);
        Assert.True(document.Enabled);
        Assert.Equal("https://plugins.example.org/index.json", document.Url);
        Assert.True(document.EnabledLocked);
        Assert.True(document.UrlLocked);
        Assert.Equal(PluginCatalogLockReasons.Configuration, document.UrlLockReason);
        Assert.False(document.LoopbackHttpAllowed);
        var seeded = Assert.Single(await AuditAsync(env, "plugin.catalog.settings-configured"));
        Assert.Equal(PluginCatalogService.ConfigurationActor, seeded.Actor);
        Assert.Contains("old.example.org", seeded.Details, StringComparison.Ordinal);
        Assert.Contains(PluginCatalogService.UrlKey, seeded.Details, StringComparison.Ordinal);
        // Read again: nothing is written twice.
        await service.GetAsync(TestEnvironment.Admin, Ct);
        Assert.Single(await AuditAsync(env, "plugin.catalog.settings-configured"));

        // Administrators cannot change a configured value; the refused attempt is audited. Saving the same values (or no address) is fine.
        var url = await Assert.ThrowsAsync<PluginCatalogLockedException>(() =>
            service.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, "https://other.example.org/index.json"), Ct));
        Assert.Equal(("url", PluginCatalogLockReasons.Configuration), (url.Setting, url.Reason));
        Assert.Contains(PluginCatalogService.UrlKey, url.Message, StringComparison.Ordinal);
        var enabled = await Assert.ThrowsAsync<PluginCatalogLockedException>(() =>
            service.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(false, null), Ct));
        Assert.Equal("enabled", enabled.Setting);
        Assert.Equal(2, (await AuditAsync(env, "plugin.catalog.settings-changed")).Count(a => !a.Success));
        Assert.Equal("https://plugins.example.org/index.json", (await service.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, null), Ct)).Url);
    }

    [Fact]
    public async Task Only_the_configured_address_can_be_locked_while_the_switch_stays_with_the_administrators()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var service = Service(env, new PluginCatalogOptions { Url = "https://plugins.example.org/index.json" });
        var document = await service.GetAsync(TestEnvironment.Admin, Ct);
        Assert.False(document.Enabled);
        Assert.False(document.EnabledLocked);
        Assert.True(document.UrlLocked);
        Assert.True((await service.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, null), Ct)).Enabled);
        Assert.False((await service.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(false, "https://plugins.example.org/index.json"), Ct)).Enabled);
    }

    [Fact]
    public async Task In_the_official_container_the_address_comes_only_from_the_configuration_and_loopback_http_is_never_allowed()
    {
        await using var env = await TestEnvironment.CreateAsync();
        // An address stored before (e.g. an image upgraded from a direct installation) is not used in the container.
        await Service(env, new PluginCatalogOptions(), environment: "Development")
            .SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, "https://stored.example.org/index.json"), Ct);
        var container = Service(env, new PluginCatalogOptions { AllowLoopbackHttp = true }, environment: "Development", container: true);
        Assert.True(container.InContainer);
        Assert.False(container.LoopbackHttpAllowed);
        var document = await container.GetAsync(TestEnvironment.Admin, Ct);
        Assert.True(document.UrlLocked);
        Assert.Equal(PluginCatalogLockReasons.Container, document.UrlLockReason);
        Assert.Null(document.Url);
        Assert.False(document.Enabled);
        var refused = await Assert.ThrowsAsync<PluginCatalogLockedException>(() =>
            container.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, "https://plugins.example.org/index.json"), Ct));
        Assert.Equal(("url", PluginCatalogLockReasons.Container), (refused.Setting, refused.Reason));
        Assert.Contains("container", refused.Message, StringComparison.Ordinal);
        // Without a configured address it cannot be switched on; the message says where the address comes from.
        var missing = await Assert.ThrowsAsync<ValidationException>(() => container.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, null), Ct));
        Assert.Contains(PluginCatalogService.UrlKey, missing.Errors["url"][0], StringComparison.Ordinal);

        // With a configured address: locked to it; switching the catalog on and off stays allowed.
        await using var configuredEnv = await TestEnvironment.CreateAsync();
        var configured = Service(configuredEnv, new PluginCatalogOptions { Url = "https://plugins.example.org/index.json" }, container: true);
        Assert.Equal(PluginCatalogLockReasons.Configuration, (await configured.GetAsync(TestEnvironment.Admin, Ct)).UrlLockReason);
        Assert.True((await configured.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, null), Ct)).Enabled);
        Assert.False((await configured.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(false, null), Ct)).Enabled);
        // A loopback http address in the configuration is refused in the container, even in Development.
        await using var loopbackEnv = await TestEnvironment.CreateAsync();
        var loopback = Service(loopbackEnv, new PluginCatalogOptions { Enabled = true, Url = "http://127.0.0.1:5199/index.json" }, environment: "Development", container: true);
        Assert.Contains(PluginCatalogService.UrlKey, (await loopback.GetAsync(TestEnvironment.Admin, Ct)).Error, StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidOperationException>(() => loopback.RefreshAsync(TestEnvironment.Admin, Ct));
    }

    [Theory]
    [InlineData("http://127.0.0.1:5199/index.json")]
    [InlineData("http://localhost:5199/index.json")]
    [InlineData("http://[::1]:5199/index.json")]
    public async Task Loopback_http_is_accepted_only_in_development_or_when_allowed_explicitly(string url)
    {
        await using var env = await TestEnvironment.CreateAsync();
        var production = Service(env, new PluginCatalogOptions());
        Assert.False(production.LoopbackHttpAllowed);
        var refused = await Assert.ThrowsAsync<ValidationException>(() => production.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, url), Ct));
        Assert.Equal("The catalog address must be an https URL.", refused.Errors["url"][0]);

        var development = Service(env, new PluginCatalogOptions(), environment: "Development");
        Assert.True((await development.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, url), Ct)).LoopbackHttpAllowed);
        var allowed = Service(env, new PluginCatalogOptions { AllowLoopbackHttp = true });
        Assert.Equal(url, (await allowed.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, url), Ct)).Url);

        // Production refuses even a stored loopback address (nothing is requested).
        var http = new FakeHttp();
        var strict = Service(env, new PluginCatalogOptions(), http: http);
        await Assert.ThrowsAsync<InvalidOperationException>(() => strict.RefreshAsync(TestEnvironment.Admin, Ct));
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task Other_http_addresses_and_redirects_to_http_are_refused_everywhere()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var development = Service(env, new PluginCatalogOptions { AllowLoopbackHttp = true }, environment: "Development");
        foreach (var url in new[] { "http://plugins.example.org/index.json", "http://10.0.0.5/index.json", "http://user@127.0.0.1/index.json", "ftp://127.0.0.1/index.json" })
            await Assert.ThrowsAsync<ValidationException>(() => development.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, url), Ct));
        Assert.True(PluginCatalogService.IsLoopbackHttp(new Uri("http://[::1]/x")));
        Assert.False(PluginCatalogService.IsLoopbackHttp(new Uri("http://127.0.0.2/x")));
        Assert.False(PluginCatalogService.IsLoopbackHttp(new Uri("https://localhost/x")));

        // An https catalog that redirects to http: refused before anything is read.
        var http = new FakeHttp { RedirectTo = "http://plugins.example.org/index.json" };
        var service = Service(env, new PluginCatalogOptions(), http: http);
        var result = await service.FetchAsync("https://plugins.example.org/index.json", _ => null, Ct);
        Assert.Contains("redirected to a non-https address", result.Error, StringComparison.Ordinal);
        // Also to a loopback http address, even where loopback http is allowed.
        var loopbackRedirect = Service(env, new PluginCatalogOptions { AllowLoopbackHttp = true }, environment: "Development",
            http: new FakeHttp { RedirectTo = "http://127.0.0.1/index.json" });
        Assert.Contains("redirected", (await loopbackRedirect.FetchAsync("https://plugins.example.org/index.json", _ => null, Ct)).Error, StringComparison.Ordinal);
        // A loopback catalog itself is read where allowed (the empty test index is then rejected as an unknown format).
        var local = Service(env, new PluginCatalogOptions { AllowLoopbackHttp = true }, http: new FakeHttp());
        Assert.Equal("The catalog has an unknown format.", (await local.FetchAsync("http://127.0.0.1:5199/index.json", _ => null, Ct)).Error);
    }

    [Fact]
    public async Task The_api_answers_409_with_the_problem_code_when_the_address_is_locked_in_the_container()
    {
        await using var factory = new PackageWebFactory(new Dictionary<string, string?>
        {
            [PluginCatalogService.ContainerVariable] = "true",
            ["ContextIndex:Plugins:Catalog:Enabled"] = "false",
        });
        await factory.EnsureAdminAsync();
        using var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        var settings = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins/catalog", Ct);
        Assert.True(settings.GetProperty("urlLocked").GetBoolean());
        Assert.Equal("container", settings.GetProperty("urlLockReason").GetString());
        Assert.True(settings.GetProperty("enabledLocked").GetBoolean());
        Assert.False(settings.GetProperty("loopbackHttpAllowed").GetBoolean());

        var response = await admin.PutAsJsonAsync("/api/v1/admin/plugins/catalog", new PluginCatalogSettingsRequest(false, "https://plugins.example.org/index.json"), Ct);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(PluginCatalogLockedException.Code, problem.GetProperty("code").GetString());
        Assert.Equal("url", problem.GetProperty("setting").GetString());
        Assert.Equal("container", problem.GetProperty("reason").GetString());
        Assert.Contains(await factory.AuditAsync("plugin.catalog.settings-"), a => a.Action == "plugin.catalog.settings-changed" && !a.Success);
    }
}
