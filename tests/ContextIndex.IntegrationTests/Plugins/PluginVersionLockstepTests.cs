// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using ContextIndex.Tests.Shared;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// The version lockstep of first-party plugins (released with every ContextIndex version under that same version, manifest <c>hostVersion</c>):
/// the rule and its messages, the installer refusing a first-party package of another version (third-party packages keep the plugin API rule),
/// the flags after a ContextIndex update with the consented, audited download of the matching versions, and the cloud store that lists
/// incompatible plugins with their reason while their download, trial and purchase stay blocked.
/// </summary>
public sealed class PluginVersionLockstepTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string FirstPartyId = "contextindex.lines-pack";

    private static string Host => PluginCompatibility.CurrentHostVersion;
    private static string Newer => $"{SemanticVersion.Parse(Host).Major + 1}.0.0";
    private const string Older = "0.0.1";

    /// <summary>A lines plugin whose manifest states the ContextIndex version it was built for (null: not stated).</summary>
    private static byte[] Package(string id, string version, string? hostVersion, PackageSigningKey key)
    {
        var manifest = TestPackages.Manifest(id, version, min: "0.0.1").TrimEnd().TrimEnd('}').TrimEnd() +
                       (hostVersion is null ? "" : $", \"hostVersion\": \"{hostVersion}\"") + "\n}";
        return TestPackages.LinesPackage(id, version, "l:", key, manifest: manifest);
    }

    // ---------------------------------------------------------------------------------------------------- the rule

    [Fact]
    public void The_lockstep_compares_the_exact_version_with_its_prerelease_and_ignores_build_metadata()
    {
        Assert.True(PluginManifestReader.MatchesHostVersion("2.0.0", SemanticVersion.Parse("2.0.0")));
        Assert.True(PluginManifestReader.MatchesHostVersion("2.0.0+abc123", SemanticVersion.Parse("2.0.0")));
        Assert.True(PluginManifestReader.MatchesHostVersion("2.1.0-beta.1", SemanticVersion.Parse("2.1.0-beta.1")));
        Assert.False(PluginManifestReader.MatchesHostVersion("2.1.0-beta.1", SemanticVersion.Parse("2.1.0")));
        Assert.False(PluginManifestReader.MatchesHostVersion("2.1.0-beta.2", SemanticVersion.Parse("2.1.0-beta.1")));
        Assert.False(PluginManifestReader.MatchesHostVersion("2.0.1", SemanticVersion.Parse("2.0.0")));
        Assert.False(PluginManifestReader.MatchesHostVersion(null, SemanticVersion.Parse("2.0.0")));
        Assert.False(PluginManifestReader.MatchesHostVersion("two", SemanticVersion.Parse("2.0.0")));
    }

    [Fact]
    public void The_messages_name_both_versions_and_what_to_do()
    {
        var newer = PluginCompatibility.FirstParty("3.0.0", hostVersion: "2.0.0");
        Assert.False(newer.Compatible);
        Assert.Equal(PluginCompatibilityCodes.HostVersionMismatch, newer.Code);
        Assert.Equal("This plugin is not compatible: your ContextIndex version is 2.0.0, the plugin requires version 3.0.0. Update ContextIndex to version 3.0.0.", newer.Message);
        Assert.Equal(("2.0.0", "3.0.0"), (newer.HostVersion, newer.RequiredVersion));

        var newerWithMatch = PluginCompatibility.FirstParty("3.0.0", matchingVersion: "2.0.0", hostVersion: "2.0.0");
        Assert.EndsWith("Update ContextIndex to version 3.0.0, or download version 2.0.0 of the plugin that matches this dashboard.", newerWithMatch.Message, StringComparison.Ordinal);
        Assert.Equal("2.0.0", newerWithMatch.MatchingVersion);

        var older = PluginCompatibility.FirstParty("1.9.0", matchingVersion: "2.0.0", hostVersion: "2.0.0");
        Assert.Equal("This plugin is not compatible: your ContextIndex version is 2.0.0, the plugin requires version 1.9.0. Download version 2.0.0 of the plugin that matches this dashboard.", older.Message);
        Assert.Contains("is not available yet", PluginCompatibility.FirstParty("1.9.0", hostVersion: "2.0.0").Message, StringComparison.Ordinal);

        var missing = PluginCompatibility.FirstParty(null, hostVersion: "2.0.0");
        Assert.Equal(PluginCompatibilityCodes.HostVersionMissing, missing.Code);
        Assert.Contains("does not state the ContextIndex version it was built for", missing.Message, StringComparison.Ordinal);

        var prerelease = PluginCompatibility.FirstParty("2.1.0-beta.1", hostVersion: "2.1.0-beta.1");
        Assert.True(prerelease.Compatible);
        Assert.Null(prerelease.Message);
        Assert.False(PluginCompatibility.FirstParty("2.1.0", hostVersion: "2.1.0-beta.1").Compatible);
    }

    [Fact]
    public void Third_party_plugins_keep_the_plugin_api_rule_and_every_plugin_the_platform_rule()
    {
        var fits = new PluginPlatformVerdict(true, [], true);
        Assert.True(PluginCompatibility.Evaluate(false, "1.0.0", "1.0", fits).Compatible);
        Assert.True(PluginCompatibility.Evaluate(false, "7.3.1", null, fits).Compatible);
        var api = PluginCompatibility.Evaluate(false, "1.0.0", "1.99", fits);
        Assert.Equal(PluginCompatibilityCodes.PluginApi, api.Code);
        Assert.Contains($"with plugin API {PluginSdk.ApiVersionText}, the plugin requires plugin API 1.99", api.Message, StringComparison.Ordinal);
        Assert.Equal(PluginCompatibilityCodes.PluginApi, PluginCompatibility.Evaluate(false, "1.0.0", "2.0", fits).Code);

        var other = new PluginPlatformVerdict(false, ["The plugin supports macos only; this computer runs windows."], true);
        var platform = PluginCompatibility.Evaluate(true, Host, null, other);
        Assert.Equal(PluginCompatibilityCodes.Platform, platform.Code);
        Assert.StartsWith("This plugin is not compatible with this computer: The plugin supports macos only", platform.Message, StringComparison.Ordinal);
        // The version comes first for first-party plugins.
        Assert.Equal(PluginCompatibilityCodes.HostVersionMismatch, PluginCompatibility.Evaluate(true, Newer, null, other).Code);
        Assert.Equal(PluginApiRevisions.Current, PluginSdk.ApiMinorVersion);
        Assert.True(PluginSdk.ApiMinorVersion >= 6);
    }

    [Fact]
    public void The_manifest_field_must_be_a_semantic_version()
    {
        var manifest = PluginPackageBuilder.ParseManifest(Encoding.UTF8.GetBytes(TestPackages.Manifest("acme.x", "1.0.0").TrimEnd().TrimEnd('}') + ", \"hostVersion\": \"2.1.0-beta.1\" }"));
        Assert.Equal("2.1.0-beta.1", manifest.HostVersion);
        Assert.Contains(PluginManifestReader.Validate(manifest with { HostVersion = "next" }), e => e.Contains("hostVersion must be a semantic version", StringComparison.Ordinal));
        Assert.DoesNotContain(PluginManifestReader.Validate(manifest), e => e.Contains("hostVersion", StringComparison.Ordinal));
        Assert.DoesNotContain(PluginManifestReader.Validate(manifest with { HostVersion = null }), e => e.Contains("hostVersion", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------------------------------------------- installer and flags

    private sealed record Setup(TestEnvironment Env, FakeCloud Cloud, PublisherKeyPair FirstParty, PublisherKeyPair ThirdParty) : IAsyncDisposable
    {
        public PackageSigningKey FirstPartyKey => new(FirstParty.PrivateKeyPem, "ContextIndex");
        public PackageSigningKey ThirdPartyKey => new(ThirdParty.PrivateKeyPem, "Acme Ltd");

        public ValueTask DisposeAsync() => Env.DisposeAsync();

        public async Task<T> RunAsync<T, TService>(Func<TService, Task<T>> action) where TService : notnull
        {
            await using var scope = Env.Services.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<TService>());
        }

        public Task<PluginInstallResult> InstallAsync(byte[] package) =>
            RunAsync<PluginInstallResult, PluginPackageInstaller>(i => i.InstallAsync(TestEnvironment.Admin, new MemoryStream(package), "pack.cipkg", Ct));

        public async Task<List<AuditEvent>> AuditAsync(string action)
        {
            await using var scope = Env.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action)
                .OrderBy(a => a.Id).ToListAsync(Ct);
        }

        /// <summary>The first-party keys (the configuration; a test can start without them to simulate a package installed before an update).</summary>
        public List<string> FirstPartyFingerprints => Env.Services.GetRequiredService<ContextIndexOptions>().Plugins.Signing.FirstPartyKeyFingerprints;

        public async Task LinkAsync()
        {
            await RunAsync<CloudOverview, CloudService>(s => s.StartLinkAsync(TestEnvironment.Admin, Ct));
            Cloud.ApproveLink();
            ((ManualTime)Cloud.Time).Now += TimeSpan.FromSeconds(5);
            var linked = await RunAsync<CloudOverview, CloudService>(s => s.PollLinkAsync(TestEnvironment.Admin, Ct));
            Assert.True(linked.Linked);
            await RunAsync<CloudStore, CloudService>(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        }
    }

    private sealed class ManualTime(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static async Task<Setup> CreateAsync(bool firstPartyConfigured = true)
    {
        var firstParty = PublisherKeys.Generate();
        var thirdParty = PublisherKeys.Generate();
        var time = new ManualTime(DateTimeOffset.UtcNow);
        var cloud = new FakeCloud(CloudClient.HostVersion, time);
        var env = await TestEnvironment.CreateAsync(environmentName: "Development", configureServices: services =>
        {
            services.AddSingleton<TimeProvider>(time);
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
            services.AddHttpClient(CloudClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
            services.AddHttpClient(CloudPackageDownloads.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
            services.AddHttpClient(LicenseServiceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
        }, settingsOverrides: new Dictionary<string, string?>
        {
            ["ContextIndex:Plugins:Enabled"] = "true",
            ["ContextIndex:Plugins:PackageInstallAvailable"] = "true",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:Name"] = "ContextIndex",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:PublicKey"] = firstParty.PublicKey,
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:1:Name"] = "Acme Ltd",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:1:PublicKey"] = thirdParty.PublicKey,
            ["ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints:0"] = firstPartyConfigured ? PublisherKeys.FormatFingerprint(firstParty.Fingerprint) : null,
            ["ContextIndex:Commerce:Enabled"] = "true",
            ["ContextIndex:Commerce:CloudUrl"] = FakeCloud.Origin,
            ["ContextIndex:Commerce:LicenseKeys:0"] = cloud.Key.PublicKey,
        });
        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<SetupService>().EnsureRolesAsync();
            var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "admin", DisplayName = "Admin", Email = "admin@example.org" };
            Assert.True((await users.CreateAsync(user, "Correct-Horse-Battery-1")).Succeeded);
            await users.AddToRoleAsync(user, Roles.Administrator);
            return 0;
        });
        var setup = new Setup(env, cloud, firstParty, thirdParty);
        if (!firstPartyConfigured) setup.FirstPartyFingerprints.Clear();
        return setup;
    }

    [Fact]
    public async Task A_first_party_package_of_another_version_is_refused_with_a_clear_message_and_audited()
    {
        await using var setup = await CreateAsync();
        var newer = await Assert.ThrowsAsync<ValidationException>(() => setup.InstallAsync(Package(FirstPartyId, Newer, Newer, setup.FirstPartyKey)));
        Assert.Equal($"This plugin is not compatible: your ContextIndex version is {Host}, the plugin requires version {Newer}. Update ContextIndex to version {Newer}.",
            Assert.Single(newer.Errors["package"]));
        var missing = await Assert.ThrowsAsync<ValidationException>(() => setup.InstallAsync(Package(FirstPartyId, Host, null, setup.FirstPartyKey)));
        Assert.Contains("does not state the ContextIndex version it was built for", Assert.Single(missing.Errors["package"]), StringComparison.Ordinal);
        var blocked = await setup.AuditAsync("plugin.compatibility.blocked");
        Assert.Equal(2, blocked.Count);
        Assert.All(blocked, a => Assert.False(a.Success));
        Assert.Contains("host-version-mismatch", blocked[0].Details, StringComparison.Ordinal);
        Assert.Contains("host-version-missing", blocked[1].Details, StringComparison.Ordinal);
        Assert.DoesNotContain(Directory.EnumerateDirectories(setup.Env.Services.GetRequiredService<PluginRuntime>().PluginsDirectory), d => !Path.GetFileName(d).StartsWith('.'));

        // The package built for exactly this version installs; a third-party package needs no hostVersion (the plugin API decides).
        Assert.Equal("installed", (await setup.InstallAsync(Package(FirstPartyId, Host, Host, setup.FirstPartyKey))).Outcome);
        Assert.Contains("signed by ContextIndex", Assert.Single((await Assert.ThrowsAsync<ValidationException>(() => setup.InstallAsync(Package("acme.lines", "4.2.0", null, setup.ThirdPartyKey)))).Errors["package"]), StringComparison.Ordinal);
        Assert.Contains("signed by ContextIndex", Assert.Single((await Assert.ThrowsAsync<ValidationException>(() => setup.InstallAsync(Package("acme.other", "1.0.0", Newer, setup.ThirdPartyKey)))).Errors["package"]), StringComparison.Ordinal);

        var status = await setup.RunAsync<PluginHostVersionStatus, PluginHostVersionService>(s => s.GetAsync(TestEnvironment.Admin, Ct));
        var only = Assert.Single(status.Plugins);
        Assert.Equal((FirstPartyId, true, 0), (only.PluginId, only.Matches, status.MismatchCount));
    }

    [Fact]
    public async Task After_a_host_update_the_installed_plugins_are_flagged_and_the_matching_versions_are_downloaded_with_consent()
    {
        await using var setup = await CreateAsync();
        // An older release left its signed package on disk before the host was upgraded.
        var folder = Path.Combine(setup.Env.Services.GetRequiredService<PluginRuntime>().PluginsDirectory, FirstPartyId);
        Directory.CreateDirectory(folder);
        using (var archive = new MemoryStream(Package(FirstPartyId, Older, Older, setup.FirstPartyKey)))
            PluginPackageArchive.Read(archive, folder, new PackageLimits());

        var overview = await setup.RunAsync<PluginOverview, PluginAdministrationService>(s => s.GetOverviewAsync(TestEnvironment.Admin, Ct));
        var flagged = overview.Plugins.Single(p => p.ExpectedPluginId == FirstPartyId && p.FileOnDisk);
        Assert.Equal((false, PluginCompatibilityCodes.HostVersionMismatch, Older), (flagged.Compatibility!.Compatible, flagged.Compatibility.Code, flagged.Compatibility.RequiredVersion));

        // Not linked and no catalog yet: flagged, nothing offered.
        var before = await setup.RunAsync<PluginHostVersionStatus, PluginHostVersionService>(s => s.GetAsync(TestEnvironment.Admin, Ct));
        var item = Assert.Single(before.Plugins);
        Assert.Equal((1, false, false, null), (before.MismatchCount, item.Matches, item.CanUpdate, item.AvailableVersion));
        Assert.Contains("is not available yet", item.Compatibility.Message, StringComparison.Ordinal);

        // The store publishes the package of this version: offered, downloaded only with consent.
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin(FirstPartyId, "Lines pack"));
        setup.Cloud.Packages[FirstPartyId] = Package(FirstPartyId, Host, Host, setup.FirstPartyKey);
        setup.Cloud.PartSize = 1024;
        await setup.LinkAsync();
        var offered = Assert.Single((await setup.RunAsync<PluginHostVersionStatus, PluginHostVersionService>(s => s.GetAsync(TestEnvironment.Admin, Ct))).Plugins);
        Assert.Equal((true, Host), (offered.CanUpdate, offered.AvailableVersion));
        Assert.Equal($"This plugin is not compatible: your ContextIndex version is {Host}, the plugin requires version {Older}. Download version {Host} of the plugin that matches this dashboard.",
            offered.Compatibility.Message);

        var noConsent = await Assert.ThrowsAsync<ValidationException>(() =>
            setup.RunAsync<PluginHostVersionUpdateResult, PluginHostVersionService>(s => s.UpdateAsync(TestEnvironment.Admin, new PluginHostVersionUpdateRequest(false), Ct)));
        Assert.Contains("consent", noConsent.Errors.Keys);
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == "/api/v1/downloads/sessions");

        var result = await setup.RunAsync<PluginHostVersionUpdateResult, PluginHostVersionService>(s => s.UpdateAsync(TestEnvironment.Admin, new PluginHostVersionUpdateRequest(true), Ct));
        var updated = Assert.Single(result.Items);
        Assert.Equal((1, 0, "updated", Older, Host), (result.Updated, result.Failed, updated.Outcome, updated.FromVersion, updated.ToVersion));
        var session = Assert.Single(setup.Cloud.Calls, c => c.Path == "/api/v1/downloads/sessions");
        Assert.Equal(Host, session.Headers["ContextIndex-Version"]);
        Assert.True(setup.Cloud.Calls.Count(c => c.Path.StartsWith("/s/", StringComparison.Ordinal)) > 1);

        var audit = Assert.Single(await setup.AuditAsync("plugin.host-version.updated"));
        Assert.True(audit.Success);
        Assert.Contains($"consent given by", audit.Details, StringComparison.Ordinal);
        Assert.Contains($"{FirstPartyId} {Older} → {Host}: updated", audit.Details, StringComparison.Ordinal);
        var downloaded = Assert.Single(await setup.AuditAsync("cloud.package.installed"));
        Assert.Contains("host-version: updated", downloaded.Details, StringComparison.Ordinal);
        Assert.Contains("awaiting approval", downloaded.Details, StringComparison.Ordinal);

        // Now it matches; nothing more to update.
        var after = await setup.RunAsync<PluginHostVersionStatus, PluginHostVersionService>(s => s.GetAsync(TestEnvironment.Admin, Ct));
        Assert.Equal((0, true), (after.MismatchCount, Assert.Single(after.Plugins).Matches));
        await Assert.ThrowsAsync<ValidationException>(() =>
            setup.RunAsync<PluginHostVersionUpdateResult, PluginHostVersionService>(s => s.UpdateAsync(TestEnvironment.Admin, new PluginHostVersionUpdateRequest(true), Ct)));
    }

    // ---------------------------------------------------------------------------------------------------- cloud store

    [Fact]
    public async Task The_store_lists_incompatible_plugins_with_their_reason_and_blocks_download_trial_and_purchase()
    {
        await using var setup = await CreateAsync();
        setup.Cloud.SalesOpen = true;
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin(FirstPartyId, "Lines pack", ForSale: true));
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.future", "Future pack", ForSale: true, PackageVersion: Newer));
        var otherOs = OperatingSystem.IsWindows() ? "linux" : "windows";
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.elsewhere", "Elsewhere pack", PackageVersion: null, Os: otherOs));
        setup.Cloud.Packages[FirstPartyId] = Package(FirstPartyId, Host, Host, setup.FirstPartyKey);
        setup.Cloud.Packages["contextindex.future"] = Package("contextindex.future", Newer, Newer, setup.FirstPartyKey);
        await setup.LinkAsync();

        var store = await setup.RunAsync<CloudStore, CloudService>(s => s.GetStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(3, store.Plugins.Count);
        var fits = store.Plugins.Single(i => i.Id == FirstPartyId);
        Assert.Equal((true, true, true), (fits.Compatibility!.Compatible, fits.Downloadable, fits.Purchasable));
        var future = store.Plugins.Single(i => i.Id == "contextindex.future");
        Assert.Equal((false, PluginCompatibilityCodes.HostVersionMismatch, false, false, true), (future.Compatibility!.Compatible, future.Compatibility.Code, future.Downloadable,
            future.Purchasable, future.ForSale));
        Assert.Equal($"This plugin is not compatible: your ContextIndex version is {Host}, the plugin requires version {Newer}. Update ContextIndex to version {Newer}.",
            future.Compatibility.Message);
        var elsewhere = store.Plugins.Single(i => i.Id == "contextindex.elsewhere");
        Assert.Equal(PluginCompatibilityCodes.Platform, elsewhere.Compatibility!.Code);
        Assert.Contains(otherOs, elsewhere.Compatibility.Message, StringComparison.OrdinalIgnoreCase);

        // The same reason refuses the download, the trial and the free licence.
        var download = await Assert.ThrowsAsync<ValidationException>(() =>
            setup.RunAsync<PluginInstallResult, CloudPackageDownloads>(d => d.InstallAsync(TestEnvironment.Admin, "contextindex.future", new CloudPackageInstallRequest(), Ct)));
        Assert.Equal(future.Compatibility.Message, Assert.Single(download.Errors["pluginId"]));
        var trial = await Assert.ThrowsAsync<ValidationException>(() =>
            setup.RunAsync<CloudLicenseResult, CloudService>(s => s.StartTrialAsync(TestEnvironment.Admin, "contextindex.future", new CloudTrialRequest(), Ct)));
        Assert.Equal(future.Compatibility.Message, Assert.Single(trial.Errors["pluginId"]));
        var free = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync<CloudLicenseResult, CloudService>(s =>
            s.RequestFreeLicenseAsync(TestEnvironment.Admin, "contextindex.elsewhere", new CloudFreeLicenseRequest(true, setup.Cloud.TermsVersion), Ct)));
        Assert.Equal(elsewhere.Compatibility.Message, Assert.Single(free.Errors["pluginId"]));
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path is "/api/v1/downloads/sessions" or "/api/v1/trials" or "/api/v1/free-licenses");
        var blocked = await setup.AuditAsync("plugin.compatibility.blocked");
        Assert.Equal(["cloud download", "trial", "free licence"], blocked.Select(a => a.Details!.Split(':')[0]).ToList());

        // A damaged download is refused and nothing is installed; the intact package installs (it awaits an approval).
        setup.Cloud.TamperDownloads = true;
        var damaged = await Assert.ThrowsAsync<ValidationException>(() =>
            setup.RunAsync<PluginInstallResult, CloudPackageDownloads>(d => d.InstallAsync(TestEnvironment.Admin, FirstPartyId, new CloudPackageInstallRequest(), Ct)));
        Assert.Contains("does not match the signed cloud catalog", Assert.Single(damaged.Errors["pluginId"]), StringComparison.Ordinal);
        setup.Cloud.TamperDownloads = false;
        var installed = await setup.RunAsync<PluginInstallResult, CloudPackageDownloads>(d => d.InstallAsync(TestEnvironment.Admin, FirstPartyId, new CloudPackageInstallRequest(), Ct));
        Assert.Equal(("installed", Host), (installed.Outcome, installed.Version));
        Assert.Equal([false, true], (await setup.AuditAsync("cloud.package.installed")).Select(a => a.Success).ToList());
        var listed = await setup.RunAsync<CloudStore, CloudService>(s => s.GetStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(Host, listed.Plugins.Single(i => i.Id == FirstPartyId).InstalledVersion);
    }

    [Fact]
    public async Task An_installed_test_package_disappears_and_cannot_be_approved_after_unlink()
    {
        await using var setup = await CreateAsync();
        setup.Cloud.Deployment = "staging";
        setup.Cloud.Tester = true;
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin(FirstPartyId, "Lines pack", State: "test"));
        setup.Cloud.Packages[FirstPartyId] = Package(FirstPartyId, Host, Host, setup.FirstPartyKey);
        await setup.LinkAsync();
        var installed = await setup.RunAsync<PluginInstallResult, CloudPackageDownloads>(d =>
            d.InstallAsync(TestEnvironment.Admin, FirstPartyId, new CloudPackageInstallRequest(), Ct));
        Assert.Equal("installed", installed.Outcome);
        var overview = await setup.RunAsync<PluginOverview, PluginAdministrationService>(s => s.GetOverviewAsync(TestEnvironment.Admin, Ct));
        var restricted = Assert.Single(overview.Plugins, p => p.ExpectedPluginId == FirstPartyId);
        Assert.True(restricted.IsTest);
        var services = setup.Env.Services;
        var database = services.GetRequiredService<EffectiveDatabase>();
        var module = DatabaseBootstrap.Module(services.GetRequiredService<IReadOnlyList<IDatabaseProviderModule>>(), database.Provider);
        var paths = services.GetRequiredService<DataPaths>();
        var staging = services.GetRequiredService<ContextIndexOptions>().Commerce;
        var otherCloud = new CommerceOptions { Enabled = true, CloudUrl = "https://other.example.test" };
        var marker = CloudStateStore.TestPackageKey(FirstPartyId, restricted.Sha256);
        IReadOnlySet<string> BlockedAtStartup(CommerceOptions commerce) => PluginApprovalBootstrap.BlockedTestPackages(
            module, database, paths, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, commerce);
        Assert.DoesNotContain(marker, BlockedAtStartup(staging));
        Assert.Contains(marker, BlockedAtStartup(otherCloud));

        await setup.RunAsync<CloudOverview, CloudService>(s => s.UnlinkAsync(TestEnvironment.Admin, Ct));
        Assert.Contains(marker, BlockedAtStartup(staging));
        var unlinked = await setup.RunAsync<PluginOverview, PluginAdministrationService>(s => s.GetOverviewAsync(TestEnvironment.Admin, Ct));
        Assert.DoesNotContain(unlinked.Plugins, p => p.ExpectedPluginId == FirstPartyId);
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync<PluginActionResult, PluginAdministrationService>(s =>
            s.ApproveAsync(TestEnvironment.Admin, new ApprovePluginRequest(restricted.Path, restricted.Sha256, restricted.ManifestSha256), Ct)));
    }

    [Fact]
    public async Task A_download_the_account_may_not_make_is_refused_with_the_cloud_reason()
    {
        await using var setup = await CreateAsync();
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin(FirstPartyId, "Lines pack"));
        setup.Cloud.Packages[FirstPartyId] = Package(FirstPartyId, Host, Host, setup.FirstPartyKey);
        setup.Cloud.NotEntitled.Add(FirstPartyId);
        await setup.LinkAsync();
        var refused = await Assert.ThrowsAsync<ValidationException>(() =>
            setup.RunAsync<PluginInstallResult, CloudPackageDownloads>(d => d.InstallAsync(TestEnvironment.Admin, FirstPartyId, new CloudPackageInstallRequest(), Ct)));
        Assert.Equal("The linked ContextIndex Cloud account has no licence that allows downloading Lines pack.", Assert.Single(refused.Errors["pluginId"]));
        Assert.False(Assert.Single(await setup.AuditAsync("cloud.package.installed")).Success);
    }
}
