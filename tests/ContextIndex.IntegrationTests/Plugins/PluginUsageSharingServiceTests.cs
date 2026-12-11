// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.IntegrationTests.UsageStatistics;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Signing;
using ContextIndex.Tests.Shared;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// The per-plugin switch "Share this plugin's usage statistics" on real installed plugins (a package signed with a first-party key, a third-party
/// package): the list says how each plugin is reported, the switch excludes the plugin from the usage statistics (its loaded meters stop at once,
/// audited with the plugin id), the plugin overview carries the state for the card, and unknown or malformed ids are refused.
/// </summary>
public sealed class PluginUsageSharingServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static string Host => PluginCompatibility.CurrentHostVersion;
    private static AccessScope Admin => TestEnvironment.Admin;

    private static byte[] Package(string id, string version, string? hostVersion, PackageSigningKey key, string publisher)
    {
        var manifest = $$"""
            {
              "schemaVersion": 1, "id": "{{id}}", "name": "Lines", "version": "{{version}}", "publisher": { "name": "{{publisher}}" }, "license": "MIT",
              "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "0.0.1" }, "capabilities": [ "content-analyzer" ],
              "activation": { "requiresRestart": false }, "usageMeters": [ "licence.*" ]{{(hostVersion is null ? "" : $", \"hostVersion\": \"{hostVersion}\"")}}
            }
            """;
        return TestPackages.LinesPackage(id, version, "l:", key, extra: "registration.Host!.Usage.Count(\"licence.valid\");", manifest: manifest);
    }

    private static Task<TestEnvironment> CreateEnvironmentAsync(PublisherKeyPair firstParty) =>
        TestEnvironment.CreateAsync(environmentName: "Development", settingsOverrides: new Dictionary<string, string?>
        {
            ["ContextIndex:Plugins:Enabled"] = "true",
            ["ContextIndex:Plugins:PackageInstallAvailable"] = "true",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:Name"] = "ContextIndex",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:PublicKey"] = firstParty.PublicKey,
            ["ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints:0"] = PublisherKeys.FormatFingerprint(firstParty.Fingerprint),
        }, configureServices: services =>
        {
            // The plugin administration (like the web host) needs Data Protection; the CLI host of this test environment has none by itself.
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        });

    [Fact]
    public async Task The_switch_lists_every_installed_plugin_excludes_it_at_once_and_is_audited()
    {
        var firstParty = PublisherKeys.Generate();
        await using var env = await CreateEnvironmentAsync(firstParty);
        await using (var install = env.Services.CreateAsyncScope())
            await install.ServiceProvider.GetRequiredService<PluginPackageInstaller>().InstallAsync(Admin,
                new MemoryStream(Package("contextindex.gpu-top-bar", Host, Host, new PackageSigningKey(firstParty.PrivateKeyPem, "ContextIndex"), "ContextIndex")), "pack.cipkg", Ct);

        var settingsService = env.Services.GetRequiredService<UsageStatisticsService>();
        await settingsService.SetEnabledAsync(true, "test", null, Ct);
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        var runtime = env.Services.GetRequiredService<PluginRuntime>();
        PluginPackage Scanned(string id) => runtime.Scan().Packages.Single(p => p.Manifest?.Id == id);
        // Loading the plugin runs its registration, which counts licence.valid once.
        string[] Loaded(string id)
        {
            counters.Clear();
            var package = Scanned(id);
            var result = runtime.Activate(package, package.Dependencies.Select(d => d.Sha256).ToHashSet(StringComparer.Ordinal));
            Assert.True(result.Outcome == PluginActivationOutcome.Activated, result.Message);
            runtime.Deactivate(package.Sha256);
            return counters.Snapshot().Keys.Where(k => k.StartsWith("feature:plugin.", StringComparison.Ordinal)).ToArray();
        }

        await using var scope = env.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<PluginUsageSharingService>();
        var overview = await service.GetAsync(Admin, Ct);
        Assert.True(overview.UsageStatistics);
        Assert.True(overview.FeatureUsage);
        Assert.Equal(new PluginUsageSharingEntry("contextindex.gpu-top-bar", null, true, true, true, PluginUsageReporting.ByName), Assert.Single(overview.Plugins) with { DisplayName = null });

        // Shared (the default): the meters are counted by name.
        Assert.Equal(["feature:plugin.gpu-top-bar.licence.valid"], Loaded("contextindex.gpu-top-bar"));

        // Off: nothing is counted any more; audited with the plugin id.
        var off = await service.SetAsync(Admin, "contextindex.gpu-top-bar", new SetPluginUsageSharingRequest(false), UsageAuditChannels.Api, Ct);
        Assert.Equal(new PluginUsageSharingEntry("contextindex.gpu-top-bar", null, true, false, false, PluginUsageReporting.ByName), off with { DisplayName = null });
        Assert.Empty(Loaded("contextindex.gpu-top-bar"));

        // The plugin overview behind the card carries the state.
        var plugins = (await scope.ServiceProvider.GetRequiredService<PluginAdministrationService>().GetOverviewAsync(Admin, Ct)).Plugins;
        Assert.False(Assert.Single(plugins).SharesUsageStatistics);
        Assert.True(Assert.Single(plugins).UsageStatisticsActive);

        // Global feature usage off: the plugin's own switch is on again but nothing is reported ("Reported" says so).
        var on = await service.SetAsync(Admin, "contextindex.gpu-top-bar", new SetPluginUsageSharingRequest(true), UsageAuditChannels.Api, Ct);
        Assert.True(on.Share);
        Assert.True(on.Reported);
        await settingsService.SetFeatureUsageAsync(false, "test", null, Ct);
        var global = await service.GetAsync(Admin, "contextindex.gpu-top-bar", Ct);
        Assert.True(global.Share);
        Assert.False(global.Reported);
        plugins = (await scope.ServiceProvider.GetRequiredService<PluginAdministrationService>().GetOverviewAsync(Admin, Ct)).Plugins;
        Assert.All(plugins.Where(p => p.PluginId == "contextindex.gpu-top-bar"), p => Assert.False(p.UsageStatisticsActive));

        var audit = await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action.StartsWith("usage-statistics.plugin-usage-")).OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal(["usage-statistics.plugin-usage-disabled", "usage-statistics.plugin-usage-enabled"], audit.Select(a => a.Action));
        Assert.All(audit, a => Assert.Equal("contextindex.gpu-top-bar", a.Target));
        Assert.Equal("channel: api; Share usage statistics: true → false; feature usage counts discarded: 1 keys", audit[0].Details);
        Assert.Equal("channel: api; Share usage statistics: false → true", audit[1].Details);
    }

    [Fact]
    public async Task Unknown_and_malformed_plugin_ids_are_refused_and_an_uninstalled_excluded_plugin_can_be_switched_on_again()
    {
        await using var env = await CreateEnvironmentAsync(PublisherKeys.Generate());
        await using var scope = env.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<PluginUsageSharingService>();
        var statistics = env.Services.GetRequiredService<UsageStatisticsService>();

        await Assert.ThrowsAsync<NotFoundException>(() => service.SetAsync(Admin, "acme.not-installed", new SetPluginUsageSharingRequest(false), UsageAuditChannels.Api, Ct));
        foreach (var bad in new[] { "", "a b", "../x", "x;y", new string('a', PluginUsageSharingService.MaxIdLength + 1) })
            await Assert.ThrowsAsync<ValidationException>(() => service.SetAsync(Admin, bad, new SetPluginUsageSharingRequest(false), UsageAuditChannels.Api, Ct));
        Assert.Empty((await statistics.GetSettingsAsync(Ct)).ExcludedPlugins);
        Assert.Empty(await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action.StartsWith("usage-statistics.plugin-usage-")).ToListAsync(Ct)));

        // A plugin excluded earlier and uninstalled since stays listed (not installed) and can be switched on again.
        await statistics.SetPluginSharingAsync("acme.gone", share: false, "admin", null, UsageAuditChannels.Ui, Ct);
        var entry = Assert.Single((await service.GetAsync(Admin, Ct)).Plugins);
        Assert.Equal(new PluginUsageSharingEntry("acme.gone", null, false, false, false, PluginUsageReporting.Totals), entry);
        Assert.True((await service.SetAsync(Admin, "acme.gone", new SetPluginUsageSharingRequest(true), UsageAuditChannels.Api, Ct)).Share);
        Assert.Empty((await service.GetAsync(Admin, Ct)).Plugins);

        // Only administrators read or change it.
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.GetAsync(AccessScope.Anonymous, Ct));
    }
}
