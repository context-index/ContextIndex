// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// An installed plugin that is not approved yet is never silently left out: Extension points lists it under the points its manifest declares
/// (pending, "approve the plugin first"), and every state-changing plugin action tells the open pages (PluginRuntime.StateChanged) so that
/// they update live.
/// </summary>
public sealed class PluginPendingContributionTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private PackageWebFactory factory = null!;
    private HttpClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        factory = new PackageWebFactory(services: services => services.AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(
            new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider()));
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    private static string Manifest(string id) => $$"""
        {
          "schemaVersion": 1, "id": "{{id}}", "name": "Pending theme", "version": "1.2.0", "publisher": { "name": "Acme Ltd" }, "license": "MIT",
          "pluginApiVersion": 1, "pluginApiMinorVersion": {{PluginSdk.ApiMinorVersion}}, "host": { "minVersion": "0.9.0" },
          "capabilities": [ "content-analyzer", "{{PluginExtensionPoints.UiContributions}}" ], "activation": { "requiresRestart": false }
        }
        """;

    private async Task UploadAsync(string id)
    {
        var content = new ByteArrayContent(TestPackages.LinesPackage(id, "1.2.0", "p:", manifest: Manifest(id)));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.contextindex.plugin-package");
        var response = await admin.PostAsync("/api/v1/admin/plugins/packages?fileName=pending.cipkg", content, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task An_installed_but_not_approved_plugin_is_listed_as_pending_under_the_points_its_manifest_declares()
    {
        await UploadAsync("acme.pending-theme");

        var points = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/extension-points", Ct);
        var ui = points.EnumerateArray().Single(p => p.GetProperty("name").GetString() == PluginExtensionPoints.UiContributions);
        Assert.Empty(ui.GetProperty("contributions").EnumerateArray());
        var pending = Assert.Single(ui.GetProperty("pending").EnumerateArray());
        Assert.Equal("acme.pending-theme", pending.GetProperty("pluginId").GetString());
        Assert.Equal("Pending theme", pending.GetProperty("pluginName").GetString());
        Assert.Equal("1.2.0", pending.GetProperty("version").GetString());
        Assert.Equal("not-approved", pending.GetProperty("status").GetString());
        // Only the points it declares.
        var mcp = points.EnumerateArray().Single(p => p.GetProperty("name").GetString() == PluginExtensionPoints.McpTools);
        Assert.Empty(mcp.GetProperty("pending").EnumerateArray());

        var runtime = factory.Services.GetRequiredService<PluginRuntime>();
        Assert.Equal("Pending theme", runtime.InstalledNotActive()["acme.pending-theme"]);
    }

    [Fact]
    public async Task Installing_and_removing_a_plugin_tell_the_open_pages()
    {
        var runtime = factory.Services.GetRequiredService<PluginRuntime>();
        var changes = new List<PluginStateChange>();
        void Listen(PluginStateChange change)
        {
            lock (changes) changes.Add(change);
        }
        runtime.StateChanged += Listen;
        try
        {
            await UploadAsync("acme.live");
            await WaitForAsync(changes, PluginChangeReasons.Installed);

            var removed = await admin.DeleteAsync("/api/v1/admin/plugins/packages/acme.live", Ct);
            Assert.True(removed.IsSuccessStatusCode, await removed.Content.ReadAsStringAsync(Ct));
            await WaitForAsync(changes, PluginChangeReasons.Uninstalled);
            lock (changes) Assert.Contains(changes, c => c.Reason == PluginChangeReasons.Uninstalled && c.PluginId == "acme.live");
        }
        finally
        {
            runtime.StateChanged -= Listen;
        }
    }

    private static async Task WaitForAsync(List<PluginStateChange> changes, string reason)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            lock (changes) if (changes.Any(c => c.Reason == reason)) return;
            if (DateTime.UtcNow > deadline) Assert.Fail("No " + reason + " notification.");
            await Task.Delay(20, Ct);
        }
    }
}
