// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Api;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>A web host with plugin loading on and installing plugin packages turned off by an administrator.</summary>
public class InstallUnavailableWebFactory(bool supportLinks) : WebTestFactory
{
    protected override IReadOnlyDictionary<string, string?> Settings { get; } = new Dictionary<string, string?>
    {
        ["ContextIndex:Plugins:Enabled"] = "true",
        ["ContextIndex:Plugins:PackageInstallAvailable"] = "false",
        ["ContextIndex:Updates:Repository"] = "acme/contextindex",
        ["ContextIndex:Support:Enabled"] = supportLinks ? "true" : "false",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()));
    }

    public string Plugins => Path.Combine(DataDirectory, "plugins");
}

public sealed class InstallUnavailableWithLinksWebFactory() : InstallUnavailableWebFactory(supportLinks: true);

public sealed class InstallUnavailableWithoutLinksWebFactory() : InstallUnavailableWebFactory(supportLinks: false);

/// <summary>
/// <c>ContextIndex:Plugins:PackageInstallAvailable</c> turned off (it is on by default): package uploads are answered with a 409 problem
/// (<c>plugin-install-unavailable</c>) before anything is received, validated, written or audited.
/// </summary>
public abstract class PluginInstallUnavailableTestsBase(InstallUnavailableWebFactory factory)
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected async Task<JsonElement> UploadRefusedAsync()
    {
        await factory.EnsureAdminAsync();
        using var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        var content = new ByteArrayContent(TestPackages.LinesPackage("acme.unavailable", "1.0.0", "v1:"));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.contextindex.plugin-package");
        using var response = await admin.PostAsync("/api/v1/admin/plugins/packages?fileName=unavailable.cipkg", content, Ct);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(409, problem.GetProperty("status").GetInt32());
        Assert.Equal(PluginEndpoints.InstallUnavailableCode, problem.GetProperty("code").GetString());
        Assert.Equal("Plugin installation not available", problem.GetProperty("title").GetString());
        Assert.Equal("Installing plugin packages is turned off on this server (ContextIndex:Plugins:PackageInstallAvailable).", problem.GetProperty("detail").GetString());

        // Nothing was installed or audited, and the rest of plugin administration keeps working.
        Assert.False(Directory.Exists(Path.Combine(factory.Plugins, "acme.unavailable")));
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);
        Assert.True(overview.GetProperty("loadingEnabled").GetBoolean());
        return problem;
    }
}

public sealed class PluginInstallUnavailableTests(InstallUnavailableWithLinksWebFactory factory)
    : PluginInstallUnavailableTestsBase(factory), IClassFixture<InstallUnavailableWithLinksWebFactory>
{
    [Fact]
    public async Task Package_uploads_are_refused_with_a_problem_that_links_the_release_page()
    {
        var problem = await UploadRefusedAsync();
        Assert.Equal("https://github.com/acme/contextindex/releases", problem.GetProperty("releasesUrl").GetString());
    }
}

public sealed class PluginInstallUnavailableWithoutSupportLinksTests(InstallUnavailableWithoutLinksWebFactory factory)
    : PluginInstallUnavailableTestsBase(factory), IClassFixture<InstallUnavailableWithoutLinksWebFactory>
{
    [Fact]
    public async Task Without_support_links_the_problem_has_no_release_link()
    {
        var problem = await UploadRefusedAsync();
        Assert.False(problem.TryGetProperty("releasesUrl", out _));
    }
}
