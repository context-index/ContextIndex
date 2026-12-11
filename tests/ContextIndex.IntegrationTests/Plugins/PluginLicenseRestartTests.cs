// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// A licensed device-pool scheduler after a restart of the real host over the same data directory (problem P-24): the plugin is loaded at
/// startup and checks its licence while it registers, before the host's services exist; the host's startup pass then checks it, so a valid
/// licence makes the device pool active within seconds without an upload, offline, and a missing licence is still refused. Unlike
/// <see cref="PluginLicenseStartupTests"/> (a check delegate in a bare runtime), this runs the compiled plugin with the real
/// <see cref="LicenseGuard"/>, the host's plugin services, the hosted startup pass and the device pool administration API.
/// </summary>
public sealed class PluginLicenseRestartTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Id = "acme.pool-engine";
    private const string SchedulerId = Id + "/pool";
    private PackageWebFactory factory = null!;
    private HttpClient admin = null!;
    private readonly PublisherKeyPair publisher = PackageWebFactory.DevelopmentPublisher;

    public async ValueTask InitializeAsync() => await StartAsync(root: null);

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    private PluginRuntime Runtime => factory.Services.GetRequiredService<PluginRuntime>();

    private async Task StartAsync(string? root)
    {
        factory = new PackageWebFactory(root: root);
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
    }

    /// <summary>Stops the host and starts a new one over the same data directory (keys, database, plugins, licences).</summary>
    private async Task RestartAsync()
    {
        var root = factory.Root;
        factory.KeepRoot = true;
        admin.Dispose();
        await factory.DisposeAsync();
        await StartAsync(root);
    }

    private const string PluginSource = """
        using ContextIndex.Core.Plugins;
        using ContextIndex.Plugins.Licensing;

        namespace Test.PoolEngine;

        public sealed class PoolEnginePlugin : IContextIndexPlugin
        {
            public string Id => "%ID%";
            public string DisplayName => "Pool engine";
            public string Version => "1.0.0";

            public void Register(IPluginRegistration registration)
            {
                // Like a licence-guarded plugin: the guard registers the licence check, and a first check starts while the plugin registers
                // (at startup before the host's services exist: no result yet).
                var guard = new LicenseGuard(registration.Host, new LicenseGuardOptions
                {
                    PluginId = Id, PublisherPublicKeys = ["%KEY%"], ClockSecret = System.Text.Encoding.UTF8.GetBytes("test-pool-engine-clock-secret-0123456789"),
                });
                registration.AddEmbeddingWorkScheduler(new PoolScheduler());
                _ = System.Threading.Tasks.Task.Run(() => guard.CheckIfReadyAsync());
            }
        }

        public sealed class PoolScheduler : IEmbeddingDevicePoolScheduler
        {
            public string Id => "%ID%/pool";
            public string DisplayName => "Pool engine";
            public int ContractVersion => IndexingEngineApi.Version;
            public EmbeddingSchedulePlan Plan(EmbeddingScheduleRequest request) => new();
            public string? Route(EmbeddingBatchRoutingRequest request) => null;
            public EmbeddingDevicePoolPlan? PlanDevices(EmbeddingDevicePoolRequest request) =>
                new() { Devices = request.Devices.Select(d => new EmbeddingPoolDeviceUse(d.Id)).ToList() };
        }
        """;

    private const string Manifest = """
        {
          "schemaVersion": 1, "id": "%ID%", "name": "Pool engine", "version": "1.0.0", "publisher": { "name": "Sample publisher" },
          "license": "LicenseRef-ContextIndex-SAL-1.0", "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "0.9.0" },
          "capabilities": [ "indexing-engine" ], "activation": { "requiresRestart": false }, "pricing": { "model": "paid", "mayBecomePaid": false }
        }
        """;

    private byte[] Package()
    {
        var licensing = typeof(LicenseGuard).Assembly.Location;
        var source = PluginSource.Replace("%ID%", Id, StringComparison.Ordinal).Replace("%KEY%", publisher.PublicKey, StringComparison.Ordinal);
        return TestPackages.PackForCurrentHost(new Dictionary<string, byte[]>
        {
            ["Test.PoolEngine.dll"] = TestPackages.Compile("Test.PoolEngine", source, licensing),
            ["ContextIndex.Plugins.Licensing.dll"] = File.ReadAllBytes(licensing),
            [PluginPackageArchive.ManifestFileName] = Encoding.UTF8.GetBytes(Manifest.Replace("%ID%", Id, StringComparison.Ordinal)),
        }, new PackageSigningKey(publisher.PrivateKeyPem, "Sample publisher"));
    }

    private async Task InstallAndApproveAsync()
    {
        var content = new ByteArrayContent(Package());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.contextindex.plugin-package");
        var upload = await admin.PostAsync("/api/v1/admin/plugins/packages?fileName=pool.cipkg", content, Ct);
        Assert.True(upload.StatusCode == HttpStatusCode.OK, await upload.Content.ReadAsStringAsync(Ct));
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);
        var plugin = overview.GetProperty("plugins").EnumerateArray().Single(p => p.GetProperty("expectedPluginId").GetString() == Id && p.GetProperty("fileOnDisk").GetBoolean());
        var approval = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = plugin.GetProperty("path").GetString(), sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), confirmPluginId = Id,
        }, Ct);
        Assert.True(approval.StatusCode == HttpStatusCode.OK, await approval.Content.ReadAsStringAsync(Ct));
        Assert.True(Runtime.RequiresLicense(Id));
    }

    private async Task UploadLicenceAsync()
    {
        var instance = (await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct)).GetProperty("instanceId").GetString()!;
        var payload = new LicensePayload
        {
            LicenseId = "LIC-POOL-1", PluginId = Id, Licensee = "Example GmbH", InstanceId = instance, IssuedAt = DateTimeOffset.UtcNow.AddDays(-1),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
        };
        var response = await admin.PutAsync($"/api/v1/admin/plugins/licenses/{Id}?fileName=pool.cilic",
            new ByteArrayContent(LicenseIssuer.Issue(payload, publisher.PrivateKeyPem)), Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task SelectSchedulerAsync()
    {
        var settings = (await admin.GetFromJsonAsync<JsonObject>("/api/v1/admin/settings", Ct))!;
        settings["embeddingScheduler"] = SchedulerId;
        var response = await admin.PutAsJsonAsync("/api/v1/admin/settings", settings, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task<JsonElement> PoolAsync() => await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/embedding-device-pool", Ct);

    private async Task<JsonElement> LicenceAsync() => await admin.GetFromJsonAsync<JsonElement>($"/api/v1/admin/plugins/licenses/{Id}", Ct);

    /// <summary>Polls like the harness (the pool overview, never an upload) until <paramref name="done"/>; returns the seconds it took.</summary>
    private async Task<double> WaitAsync(Func<JsonElement, bool> done, string what, int seconds = 20)
    {
        var started = DateTime.UtcNow;
        while (true)
        {
            var pool = await PoolAsync();
            if (done(pool)) return (DateTime.UtcNow - started).TotalSeconds;
            if (DateTime.UtcNow - started > TimeSpan.FromSeconds(seconds))
                Assert.Fail($"{what} not reached {seconds} s after the start: {pool} / licence {await LicenceAsync()}");
            await Task.Delay(100, Ct);
        }
    }

    [Fact]
    public async Task A_valid_licence_makes_the_device_pool_active_right_after_a_restart_without_an_upload()
    {
        await InstallAndApproveAsync();
        await UploadLicenceAsync();
        await SelectSchedulerAsync();
        await WaitAsync(p => p.GetProperty("active").GetBoolean(), "pool active before the restart");

        await RestartAsync();
        // The plugin was loaded at startup and registered its licence check before the host's services existed.
        Assert.True(Runtime.HasLicenseCheck(Id));
        await WaitAsync(p => p.GetProperty("active").GetBoolean(), "pool active after the restart", seconds: 15);
        var licence = await LicenceAsync();
        Assert.Equal(PluginLicenseStates.Valid, licence.GetProperty("status").GetProperty("state").GetString());
        Assert.False(Runtime.IsLicenseStatusProvisional(Id));
        Assert.Null(Runtime.LicenseRefusal(Id));

        // The host's startup pass found it (audited, system), not an upload; and a second restart behaves the same.
        await WaitForAuditAsync("licence check after startup");
        await RestartAsync();
        await WaitAsync(p => p.GetProperty("active").GetBoolean(), "pool active after the second restart", seconds: 15);
    }

    [Fact]
    public async Task Without_a_licence_the_device_pool_stays_inactive_after_a_restart_with_the_missing_licence_as_reason()
    {
        await InstallAndApproveAsync();
        await SelectSchedulerAsync();
        await RestartAsync();
        await WaitAsync(p => p.GetProperty("inactive").GetString()?.Contains($"({PluginLicenseStates.Missing})", StringComparison.Ordinal) == true,
            "the missing licence as reason");
        Assert.False((await PoolAsync()).GetProperty("active").GetBoolean());
        Assert.Equal(PluginLicenseStates.Missing, Runtime.LicenseStatus(Id)!.State);
        Assert.NotNull(Runtime.LicenseRefusal(Id));
        // A missing licence is a state of the licence: the repetitions of the startup pass do not check it again.
        Assert.DoesNotContain(Id, Runtime.LicenseChecksDue());
    }

    private async Task WaitForAuditAsync(string details)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (true)
        {
            // The runtime queues its events; the plugin page flushes them to the audit log.
            await admin.GetAsync("/api/v1/admin/plugins", Ct);
            if ((await factory.AuditAsync("plugin.license.checked")).Any(a => a.Details?.Contains(details, StringComparison.Ordinal) == true)) return;
            if (DateTime.UtcNow > deadline) Assert.Fail($"No audit event plugin.license.checked with '{details}'.");
            await Task.Delay(50, Ct);
        }
    }
}
