// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.UsageStatistics;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// The plugin usage channel (plugin API 1.6) end to end in a running host: a real package whose manifest declares <c>usageMeters</c> records meters
/// through <c>registration.Host.Usage</c> when an administrator approves it; the settings preview of the next report shows them as the third-party
/// totals (never the plugin's id or meter names) and the undeclared name only as a drop count. A manifest that declares meters without plugin API
/// 1.6 makes the manifest invalid, so no package is built.
/// </summary>
public sealed class PluginUsageMeterTests : IAsyncLifetime
{
    private const string PluginId = "acme.lines-usage";
    private PackageWebFactory factory = null!;
    private HttpClient admin = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        factory = new PackageWebFactory();
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    private static string Manifest(int minor, string meters) => $$"""
        {
          "schemaVersion": 1, "id": "{{PluginId}}", "name": "Lines with meters", "version": "1.0.0", "publisher": { "name": "Acme Ltd" }, "license": "MIT",
          "pluginApiVersion": 1, "pluginApiMinorVersion": {{minor}}, "host": { "minVersion": "0.9.0" }, "capabilities": [ "content-analyzer" ],
          "activation": { "requiresRestart": false }, "usageMeters": [ {{meters}} ]
        }
        """;

    private const string Meters = """
        registration.Host.Usage.Count("registered");
        registration.Host.Usage.Count("files.lines", 4);
        registration.Host.Usage.Set("mode", "fast");
        registration.Host.Usage.Count("not-declared");
        """;

    private async Task<HttpResponseMessage> UploadAsync(string manifest)
    {
        var content = new ByteArrayContent(TestPackages.LinesPackage(PluginId, "1.0.0", "u:", extra: Meters, manifest: manifest));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.contextindex.plugin-package");
        return await admin.PostAsync("/api/v1/admin/plugins/packages?fileName=lines-usage.cipkg", content, Ct);
    }

    [Fact]
    public async Task An_approved_plugin_records_its_declared_meters_and_the_preview_shows_only_the_third_party_totals()
    {
        var upload = await UploadAsync(Manifest(6, "\"registered\", \"files.*\", \"mode.*\""));
        Assert.True(upload.StatusCode == HttpStatusCode.OK, await upload.Content.ReadAsStringAsync(Ct));
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);
        var plugin = overview.GetProperty("plugins").EnumerateArray().Single(p => p.GetProperty("expectedPluginId").GetString() == PluginId && p.GetProperty("fileOnDisk").GetBoolean());
        var approved = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = plugin.GetProperty("path").GetString(), sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), confirmPluginId = PluginId,
        }, Ct);
        Assert.True(approved.IsSuccessStatusCode, await approved.Content.ReadAsStringAsync(Ct));

        var json = await factory.Services.GetRequiredService<UsageStatisticsService>().PreviewJsonAsync(Ct);
        using var preview = JsonDocument.Parse(json);
        var counts = preview.RootElement.GetProperty("features").GetProperty("counts").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt64());
        Assert.Equal(5, counts["feature:" + PluginUsageKeys.ThirdPartyCount]);
        Assert.Equal(1, counts["feature:" + PluginUsageKeys.ThirdPartyState]);
        Assert.Equal(1, counts["feature:" + PluginUsageKeys.ThirdPartyPluginDays]);
        Assert.Equal(1, counts["feature:" + PluginUsageKeys.DroppedUndeclared]);
        var features = preview.RootElement.GetProperty("features").GetRawText();
        foreach (var leak in new[] { "acme", "lines-usage", "registered", "files.lines", "mode.fast", "not-declared" })
            Assert.DoesNotContain(leak, features, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, UsagePluginMeters.FromReportJson(json)!.Count);
    }

    [Fact]
    public void Usage_meters_without_plugin_api_1_6_make_the_manifest_invalid_so_no_package_is_built()
    {
        // The publisher tool (and the host's scanner and loader) validate the manifest: such a package is never built or loaded.
        var refused = Assert.Throws<ContextIndex.Plugins.Signing.PluginPackageException>(() =>
            TestPackages.LinesPackage(PluginId, "1.0.0", "u:", extra: Meters, manifest: Manifest(5, "\"registered\"")));
        Assert.Contains("usageMeters need plugin API 1.6: set pluginApiMinorVersion to 6 or higher.", refused.Message, StringComparison.Ordinal);
    }
}
