// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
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
/// The real compatibility of first-party plugins (released with every ContextIndex version under that same version, manifest <c>hostVersion</c>,
/// but run while the plugin API they need is present): the rule matrix (tested, untested, incompatible), the signed release records
/// (verified hosts, revoked, withdrawn, minimum version) and that they are trusted only from a verified catalog, the installer and the
/// runtime with a host update, the notice with its offer and the audited acknowledgement, and the cloud store that lists blocked plugins with
/// their reason while their download, trial and purchase stay blocked.
/// </summary>
public sealed class PluginVersionLockstepTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string FirstPartyId = "contextindex.lines-pack";

    private static string Host => PluginCompatibility.CurrentHostVersion;
    private static string Newer => $"{SemanticVersion.Parse(Host).Major + 1}.0.0";
    private const string Older = "0.0.1";
    private static string Api => PluginSdk.ApiVersionText;
    private static string NewerApi => $"{PluginSdk.ApiVersion}.{PluginSdk.ApiMinorVersion + 1}";

    /// <summary>A lines plugin whose manifest states the ContextIndex version it was built for (null: not stated) and the API revision it needs.</summary>
    private static byte[] Package(string id, string version, string? hostVersion, PackageSigningKey key, int? apiMinor = null)
    {
        var manifest = TestPackages.Manifest(id, version, min: "0.0.1").TrimEnd().TrimEnd('}').TrimEnd() +
                       (hostVersion is null ? "" : $", \"hostVersion\": \"{hostVersion}\"") + (apiMinor is null ? "" : $", \"pluginApiMinorVersion\": {apiMinor}") + "\n}";
        return TestPackages.LinesPackage(id, version, "l:", key, manifest: manifest);
    }

    private static PluginReleaseInfo Release(string? minimum = null, params PluginVersionRecord[] versions) => new(FirstPartyId, minimum, versions);

    // ---------------------------------------------------------------------------------------------------- the rule

    [Fact]
    public void The_version_released_with_a_host_is_found_by_its_exact_version_and_prerelease()
    {
        Assert.True(PluginManifestReader.MatchesHostVersion("2.0.0", SemanticVersion.Parse("2.0.0")));
        Assert.True(PluginManifestReader.MatchesHostVersion("2.0.0+abc123", SemanticVersion.Parse("2.0.0")));
        Assert.True(PluginManifestReader.MatchesHostVersion("2.1.0-beta.1", SemanticVersion.Parse("2.1.0-beta.1")));
        Assert.False(PluginManifestReader.MatchesHostVersion("2.1.0-beta.1", SemanticVersion.Parse("2.1.0")));
        Assert.False(PluginManifestReader.MatchesHostVersion("2.0.1", SemanticVersion.Parse("2.0.0")));
        Assert.False(PluginManifestReader.MatchesHostVersion(null, SemanticVersion.Parse("2.0.0")));
    }

    [Fact]
    public void The_rule_matrix_decides_tested_untested_and_incompatible()
    {
        PluginCompatibilityInfo Verdict(string version, string? api = null, PluginReleaseInfo? release = null, string host = "2.0.0") =>
            PluginCompatibility.FirstParty(version, version, api ?? Api, release, hostVersion: host);

        // The same version: compatible and tested (released together).
        var same = Verdict("2.0.0");
        Assert.Equal((true, PluginCompatibilityStates.Tested, (string?)null), (same.Compatible, same.State, same.Message));
        Assert.Equal((true, PluginCompatibilityStates.Tested), (Verdict("2.1.0-beta.1", host: "2.1.0-beta.1").Compatible, Verdict("2.1.0-beta.1", host: "2.1.0-beta.1").State));
        // A newer host with the same plugin API: it keeps running, untested.
        var older = Verdict("1.9.0");
        Assert.Equal((true, PluginCompatibilityStates.Untested, false, "1.9.0"), (older.Compatible, older.State, older.Tested, older.RequiredVersion));
        // A newer host whose API revision went up: still compatible (the revision it needs is present).
        Assert.Equal(PluginCompatibilityStates.Untested, Verdict("1.9.0", api: $"{PluginSdk.ApiVersion}.{Math.Max(0, PluginSdk.ApiMinorVersion - 1)}").State);
        // An API major change: not compatible, whatever the catalog says.
        var major = Verdict("1.9.0", api: $"{PluginSdk.ApiVersion + 1}.0", release: Release(null, new PluginVersionRecord("1.9.0", ["2.0.0"])));
        Assert.Equal((false, PluginCompatibilityCodes.PluginApi, PluginCompatibilityStates.Incompatible), (major.Compatible, major.Code, major.State));
        Assert.Contains($"the plugin requires plugin API {PluginSdk.ApiVersion + 1}.0", major.Message, StringComparison.Ordinal);
        // An older host: a newer plugin runs only when its API revision is present.
        Assert.Equal(PluginCompatibilityStates.Untested, Verdict("3.0.0").State);
        Assert.Equal(PluginCompatibilityCodes.PluginApi, Verdict("3.0.0", api: NewerApi).Code);
        // Verified with this host by the release job (signed catalog): tested.
        Assert.Equal(PluginCompatibilityStates.Tested, Verdict("1.9.0", release: Release(null, new PluginVersionRecord("1.9.0", ["1.9.0", "2.0.0+build.4"]))).State);
        Assert.Equal(PluginCompatibilityStates.Untested, Verdict("1.9.0", release: Release(null, new PluginVersionRecord("1.9.0", ["1.9.0"]))).State);
        // A first-party package that does not state its host version (an unstamped development pack): refused with the reason.
        var missing = PluginCompatibility.FirstParty("1.9.0", null, Api, null, hostVersion: "2.0.0");
        Assert.Equal((false, PluginCompatibilityCodes.HostVersionMissing), (missing.Compatible, missing.Code));
        Assert.Contains("does not state the ContextIndex version it was built for", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_signed_catalog_blocks_a_version_whose_api_is_present()
    {
        PluginCompatibilityInfo Verdict(PluginReleaseInfo release) => PluginCompatibility.FirstParty("1.9.0", "1.9.0", Api, release, matchingVersion: "2.0.0", hostVersion: "2.0.0");

        var revoked = Verdict(Release(null, new PluginVersionRecord("1.9.0", ["2.0.0"], PluginVersionStatuses.Revoked)));
        Assert.Equal((false, PluginCompatibilityCodes.Revoked, "2.0.0"), (revoked.Compatible, revoked.Code, revoked.MatchingVersion));
        Assert.Equal("This plugin version is blocked: version 1.9.0 of the plugin was revoked by ContextIndex because of a security problem. Update the plugin to a newer version.",
            revoked.Message);
        var withdrawn = Verdict(Release(null, new PluginVersionRecord("1.9.0", null, PluginVersionStatuses.Withdrawn)));
        Assert.Equal((false, PluginCompatibilityCodes.Withdrawn), (withdrawn.Compatible, withdrawn.Code));
        Assert.Contains("was withdrawn by ContextIndex", withdrawn.Message, StringComparison.Ordinal);
        var minimum = Verdict(Release("1.9.5"));
        Assert.Equal((false, PluginCompatibilityCodes.BelowMinimum, "1.9.5"), (minimum.Compatible, minimum.Code, minimum.RequiredVersion));
        Assert.Equal("This plugin version is blocked: version 1.9.0 of the plugin is older than the minimum version 1.9.5 (a security fix). Update the plugin to version 1.9.5 or later.",
            minimum.Message);
        Assert.True(Verdict(Release("1.9.0")).Compatible);
        // Another version's record does not block this one.
        Assert.True(Verdict(Release(null, new PluginVersionRecord("1.8.0", null, PluginVersionStatuses.Revoked))).Compatible);

        // Two sources: the stricter answer wins, verified hosts are joined.
        var records = new PluginReleaseRecords();
        records.Replace(PluginReleaseRecords.CloudSource, [Release("1.0.0", new PluginVersionRecord("1.9.0", ["1.9.0"]))]);
        records.Replace(PluginReleaseRecords.CatalogSource, [Release("1.5.0", new PluginVersionRecord("1.9.0+x", ["2.0.0"]))]);
        var merged = records.Find(FirstPartyId)!;
        Assert.Equal("1.5.0", merged.MinimumVersion);
        Assert.Equal(["1.9.0", "2.0.0"], merged.Find("1.9.0")!.VerifiedHosts);
        records.Replace(PluginReleaseRecords.CatalogSource, [Release(null, new PluginVersionRecord("1.9.0", null, PluginVersionStatuses.Revoked))]);
        Assert.Equal(PluginVersionStatuses.Revoked, records.Find(FirstPartyId)!.Find("1.9.0")!.Status);
        Assert.Null(records.Find("contextindex.other"));
    }

    [Fact]
    public void Release_records_are_trusted_only_from_a_verified_first_party_catalog()
    {
        var firstParty = PublisherKeys.Generate();
        var options = new PluginOptions();
        options.Signing.FirstPartyKeyFingerprints.Add(firstParty.Fingerprint);
        var document = new Infrastructure.Extensions.PluginCatalogDocument
        {
            Fingerprint = firstParty.Fingerprint,
            Entries = [new Infrastructure.Extensions.PluginCatalogEntry(FirstPartyId, "Lines", "1.9.0", null, null, null, null, null, [], Api, null, false)
                { Versions = [new PluginVersionRecord("1.9.0", [Host])], MinimumVersion = "1.0.0" }],
        };
        Assert.Equal([Host], Assert.Single(PluginReleaseRecords.FromCatalog(document, new PluginCompatibility(options))).Find("1.9.0")!.VerifiedHosts);
        // A catalog signed with another publisher's key never speaks for first-party plugins.
        document.Fingerprint = PublisherKeys.Generate().Fingerprint;
        Assert.Empty(PluginReleaseRecords.FromCatalog(document, new PluginCompatibility(options)));

        // A cloud catalog whose index was changed after it was signed is refused (and therefore never stored or used).
        var cloud = new FakeCloud(Host, TimeProvider.System);
        cloud.Plugins.Add(new FakeCloud.Plugin(FirstPartyId, "Lines pack", Versions: new[] { new { version = "1.9.0", verifiedHosts = new[] { Host } } }));
        var index = cloud.CatalogIndex();
        var signature = cloud.CatalogSignature();
        var (verified, _, error) = CloudService.VerifyCatalog(index, signature, Host, [cloud.Key.PublicKey]);
        Assert.Null(error);
        Assert.Equal([Host], Assert.Single(PluginReleaseRecords.FromCloud(new CloudCatalogState { Plugins = verified!.Plugins! })).Find("1.9.0")!.VerifiedHosts);
        var tampered = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(index).Replace("\"verifiedHosts\":[", "\"verifiedHosts\":[\"9.9.9\",", StringComparison.Ordinal));
        Assert.NotEqual(index, tampered);
        Assert.NotNull(CloudService.VerifyCatalog(tampered, signature, Host, [cloud.Key.PublicKey]).Error);
    }

    [Fact]
    public void Third_party_plugins_keep_the_plugin_api_rule_and_every_plugin_the_platform_rule()
    {
        var fits = new PluginPlatformVerdict(true, [], true);
        Assert.Equal(PluginCompatibilityStates.Compatible, PluginCompatibility.Evaluate(false, "1.0.0", "1.0", fits).State);
        Assert.True(PluginCompatibility.Evaluate(false, "7.3.1", null, fits).Compatible);
        var api = PluginCompatibility.Evaluate(false, "1.0.0", "1.99", fits);
        Assert.Equal(PluginCompatibilityCodes.PluginApi, api.Code);
        Assert.Contains($"with plugin API {PluginSdk.ApiVersionText}, the plugin requires plugin API 1.99", api.Message, StringComparison.Ordinal);
        Assert.Equal(PluginCompatibilityCodes.PluginApi, PluginCompatibility.Evaluate(false, "1.0.0", "2.0", fits).Code);

        var other = new PluginPlatformVerdict(false, ["The plugin supports macos only; this computer runs windows."], true);
        var platform = PluginCompatibility.Evaluate(true, Host, null, other);
        Assert.Equal(PluginCompatibilityCodes.Platform, platform.Code);
        Assert.StartsWith("This plugin is not compatible with this computer: The plugin supports macos only", platform.Message, StringComparison.Ordinal);
        // A first-party entry of another version runs here too (untested) when it fits; the catalog's block comes before the platform.
        Assert.Equal(PluginCompatibilityStates.Untested, PluginCompatibility.Evaluate(true, Newer, Api, fits).State);
        Assert.Equal(PluginCompatibilityCodes.Withdrawn, PluginCompatibility.Evaluate(true, Newer, null, other,
            release: new PluginReleaseInfo("x", null, [new PluginVersionRecord(Newer, null, PluginVersionStatuses.Withdrawn)])).Code);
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
    public async Task Any_first_party_version_installs_while_its_api_is_present_and_the_catalog_blocks_are_refused_and_audited()
    {
        await using var setup = await CreateAsync();
        var runtime = setup.Env.Services.GetRequiredService<PluginRuntime>();
        // Built for a newer or an older ContextIndex version: installed (it runs untested).
        Assert.Equal("installed", (await setup.InstallAsync(Package(FirstPartyId, Older, Older, setup.FirstPartyKey))).Outcome);
        Assert.Equal("updated", (await setup.InstallAsync(Package(FirstPartyId, Newer, Newer, setup.FirstPartyKey))).Outcome);
        // No stated ContextIndex version (an unstamped development pack): refused with the reason and audited.
        var missing = await Assert.ThrowsAsync<ValidationException>(() => setup.InstallAsync(Package("contextindex.no-host", "1.0.0", null, setup.FirstPartyKey)));
        Assert.Contains("does not state the ContextIndex version it was built for", Assert.Single(missing.Errors["package"]), StringComparison.Ordinal);

        // The plugin API revision it needs is missing: refused with the reason and audited.
        var api = await Assert.ThrowsAsync<ValidationException>(() => setup.InstallAsync(Package("contextindex.future-api", Newer, Newer, setup.FirstPartyKey, PluginSdk.ApiMinorVersion + 1)));
        Assert.Contains($"the plugin requires plugin API {NewerApi}", Assert.Single(api.Errors["package"]), StringComparison.Ordinal);
        // The signed catalog revoked the version: refused with the reason and audited.
        runtime.Releases.Replace(PluginReleaseRecords.CloudSource, [Release(null, new PluginVersionRecord(Host, null, PluginVersionStatuses.Revoked))]);
        var revoked = await Assert.ThrowsAsync<ValidationException>(() => setup.InstallAsync(Package(FirstPartyId, Host, Host, setup.FirstPartyKey)));
        Assert.Contains($"version {Host} of the plugin was revoked", Assert.Single(revoked.Errors["package"]), StringComparison.Ordinal);
        var blocked = await setup.AuditAsync("plugin.compatibility.blocked");
        Assert.Equal(3, blocked.Count);
        Assert.All(blocked, a => Assert.False(a.Success));
        Assert.Contains("host-version-missing", blocked[0].Details, StringComparison.Ordinal);
        Assert.Contains("plugin-api", blocked[1].Details, StringComparison.Ordinal);
        Assert.Contains("revoked", blocked[2].Details, StringComparison.Ordinal);

        // Third-party packages are not accepted here (first-party only), with or without hostVersion.
        Assert.Contains("signed by ContextIndex", Assert.Single((await Assert.ThrowsAsync<ValidationException>(() => setup.InstallAsync(Package("acme.lines", "4.2.0", null, setup.ThirdPartyKey)))).Errors["package"]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_update_keeps_a_compatible_plugin_running_and_offers_the_update_without_forcing_it()
    {
        await using var setup = await CreateAsync();
        var runtime = setup.Env.Services.GetRequiredService<PluginRuntime>();
        // A package of an older release, installed and approved: it runs on this (newer) host.
        await setup.InstallAsync(Package(FirstPartyId, Older, Older, setup.FirstPartyKey));
        var overview = await setup.RunAsync<PluginOverview, PluginAdministrationService>(s => s.GetOverviewAsync(TestEnvironment.Admin, Ct));
        var installed = overview.Plugins.Single(p => p.ExpectedPluginId == FirstPartyId && p.FileOnDisk);
        Assert.Equal((true, PluginCompatibilityStates.Untested, Older), (installed.Compatibility!.Compatible, installed.Compatibility.State, installed.Compatibility.RequiredVersion));
        var approved = await setup.RunAsync<PluginActionResult, PluginAdministrationService>(s =>
            s.ApproveAsync(TestEnvironment.Admin, new ApprovePluginRequest(installed.Path, installed.Sha256, installed.ManifestSha256, FirstPartyId), Ct));
        Assert.Equal(PluginStatuses.Active, approved.Plugin!.Status);

        // The notice: untested, nothing offered yet (not linked).
        var before = await setup.RunAsync<PluginHostVersionStatus, PluginHostVersionService>(s => s.GetAsync(TestEnvironment.Admin, Ct));
        var item = Assert.Single(before.Plugins);
        Assert.Equal((1, 1, 0, false, false, null), (before.MismatchCount, before.UntestedCount, before.IncompatibleCount, item.Matches, item.CanUpdate, item.AvailableVersion));

        // A verifiedHosts entry in an unsigned or foreign catalog changes nothing; the signed cloud catalog does (tested).
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin(FirstPartyId, "Lines pack", Versions: new[] { new { version = Older, verifiedHosts = new[] { Host } } }));
        setup.Cloud.Packages[FirstPartyId] = Package(FirstPartyId, Host, Host, setup.FirstPartyKey);
        setup.Cloud.PartSize = 1024;
        await setup.LinkAsync();
        var verified = await setup.RunAsync<PluginHostVersionStatus, PluginHostVersionService>(s => s.GetAsync(TestEnvironment.Admin, Ct));
        Assert.Equal((0, PluginCompatibilityStates.Tested, true), (verified.MismatchCount, Assert.Single(verified.Plugins).Compatibility.State, verified.Plugins[0].Matches));

        // Not verified with this host: untested, the version released with this host is offered, the administrator may keep it running.
        runtime.Releases.Replace(PluginReleaseRecords.CloudSource, []);
        var offered = Assert.Single((await setup.RunAsync<PluginHostVersionStatus, PluginHostVersionService>(s => s.GetAsync(TestEnvironment.Admin, Ct))).Plugins);
        Assert.Equal((true, Host, PluginCompatibilityStates.Untested), (offered.CanUpdate, offered.AvailableVersion, offered.Compatibility.State));
        var acknowledged = await setup.RunAsync<PluginHostVersionStatus, PluginHostVersionService>(s =>
            s.AcknowledgeUntestedAsync(TestEnvironment.Admin, new PluginUntestedAcknowledgeRequest(), Ct));
        Assert.Equal((0, 1, true, true), (acknowledged.MismatchCount, acknowledged.UntestedCount, acknowledged.Plugins[0].Acknowledged, acknowledged.Plugins[0].CanUpdate));
        var audit = Assert.Single(await setup.AuditAsync("plugin.compatibility.untested-acknowledged"));
        Assert.Contains($"{FirstPartyId} {Older} (built for {Older}): untested → runs untested, acknowledged; version {Host} stays offered", audit.Details, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync<PluginHostVersionStatus, PluginHostVersionService>(s =>
            s.AcknowledgeUntestedAsync(TestEnvironment.Admin, new PluginUntestedAcknowledgeRequest(), Ct)));
        Assert.Equal(PluginStatuses.Active, (await setup.RunAsync<PluginOverview, PluginAdministrationService>(s => s.GetOverviewAsync(TestEnvironment.Admin, Ct)))
            .Plugins.Single(p => p.ExpectedPluginId == FirstPartyId && p.FileOnDisk).Status);

        // The offered update downloads only with consent.
        var noConsent = await Assert.ThrowsAsync<ValidationException>(() =>
            setup.RunAsync<PluginHostVersionUpdateResult, PluginHostVersionService>(s => s.UpdateAsync(TestEnvironment.Admin, new PluginHostVersionUpdateRequest(false), Ct)));
        Assert.Contains("consent", noConsent.Errors.Keys);
        var result = await setup.RunAsync<PluginHostVersionUpdateResult, PluginHostVersionService>(s => s.UpdateAsync(TestEnvironment.Admin, new PluginHostVersionUpdateRequest(true), Ct));
        var updated = Assert.Single(result.Items);
        Assert.Equal((1, 0, "updated", Older, Host), (result.Updated, result.Failed, updated.Outcome, updated.FromVersion, updated.ToVersion));
        Assert.Contains($"{FirstPartyId} {Older} → {Host}: updated", Assert.Single(await setup.AuditAsync("plugin.host-version.updated")).Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_version_below_the_minimum_is_blocked_at_load_and_flagged_with_the_reason()
    {
        await using var setup = await CreateAsync();
        var runtime = setup.Env.Services.GetRequiredService<PluginRuntime>();
        await setup.InstallAsync(Package(FirstPartyId, Older, Older, setup.FirstPartyKey));
        var installed = (await setup.RunAsync<PluginOverview, PluginAdministrationService>(s => s.GetOverviewAsync(TestEnvironment.Admin, Ct)))
            .Plugins.Single(p => p.ExpectedPluginId == FirstPartyId && p.FileOnDisk);
        runtime.Releases.Replace(PluginReleaseRecords.CloudSource, [Release(Host)]);
        var approved = await setup.RunAsync<PluginActionResult, PluginAdministrationService>(s =>
            s.ApproveAsync(TestEnvironment.Admin, new ApprovePluginRequest(installed.Path, installed.Sha256, installed.ManifestSha256, FirstPartyId), Ct));
        Assert.Contains($"older than the minimum version {Host}", approved.Message + approved.Plugin?.StatusDetail, StringComparison.Ordinal);
        var flagged = (await setup.RunAsync<PluginOverview, PluginAdministrationService>(s => s.GetOverviewAsync(TestEnvironment.Admin, Ct)))
            .Plugins.Single(p => p.ExpectedPluginId == FirstPartyId && p.FileOnDisk);
        Assert.Equal((PluginStatuses.Failed, PluginCompatibilityCodes.BelowMinimum), (flagged.Status, flagged.Compatibility!.Code));
        await setup.RunAsync<int, PluginAdministrationService>(async s => { await s.FlushRuntimeEventsAsync(Ct); return 0; });
        Assert.Contains("load: below-minimum", Assert.Single(await setup.AuditAsync("plugin.compatibility.blocked")).Details, StringComparison.Ordinal);
        var status = await setup.RunAsync<PluginHostVersionStatus, PluginHostVersionService>(s => s.GetAsync(TestEnvironment.Admin, Ct));
        Assert.Equal((1, 1, PluginCompatibilityStates.Incompatible), (status.MismatchCount, status.IncompatibleCount, Assert.Single(status.Plugins).Compatibility.State));
    }

    // ---------------------------------------------------------------------------------------------------- cloud store

    [Fact]
    public async Task Without_a_link_the_store_marks_the_packages_that_need_the_link_to_download()
    {
        await using var setup = await CreateAsync();
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin(FirstPartyId, "Lines pack", FreePlugin: true));
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.future", "Future pack", PackageVersion: Newer,
            Versions: new[] { new { version = Newer, status = "withdrawn" } }));
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.retired", "Retired pack", State: "retired"));
        setup.Cloud.Packages[FirstPartyId] = Package(FirstPartyId, Host, Host, setup.FirstPartyKey);

        // Not linked: the store shows the public signed catalog (fetched without a token; GetStoreAsync only reads the stored one, so fetch it first).
        // The compatible package (a free plugin too) needs the link; the blocked and the retired ones never offer a download.
        await setup.RunAsync<CloudStore, CloudService>(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        var store = await setup.RunAsync<CloudStore, CloudService>(s => s.GetStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(3, store.Plugins.Count);
        static (bool Downloadable, bool NeedsLink) Of(CloudStore list, string id)
        {
            var item = list.Plugins.Single(p => p.Id == id);
            return (item.Downloadable, item.DownloadNeedsLink);
        }
        Assert.Equal((false, true), Of(store, FirstPartyId));
        Assert.Equal((false, false), Of(store, "contextindex.future"));
        Assert.Equal((false, false), Of(store, "contextindex.retired"));

        // Linked: the same package is downloadable and needs nothing more.
        await setup.LinkAsync();
        store = await setup.RunAsync<CloudStore, CloudService>(s => s.GetStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(3, store.Plugins.Count);
        Assert.Equal((true, false), Of(store, FirstPartyId));
        Assert.Equal((false, false), Of(store, "contextindex.future"));
        Assert.Equal((false, false), Of(store, "contextindex.retired"));
    }

    [Fact]
    public async Task The_store_lists_blocked_plugins_with_their_reason_and_blocks_download_trial_and_purchase()
    {
        await using var setup = await CreateAsync();
        setup.Cloud.SalesOpen = true;
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin(FirstPartyId, "Lines pack", ForSale: true));
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.future", "Future pack", ForSale: true, PackageVersion: Newer,
            Versions: new[] { new { version = Newer, status = "withdrawn" } }));
        var otherOs = OperatingSystem.IsWindows() ? "linux" : "windows";
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.elsewhere", "Elsewhere pack", PackageVersion: null, Os: otherOs));
        setup.Cloud.Packages[FirstPartyId] = Package(FirstPartyId, Host, Host, setup.FirstPartyKey);
        setup.Cloud.Packages["contextindex.future"] = Package("contextindex.future", Newer, Newer, setup.FirstPartyKey);
        await setup.LinkAsync();

        var store = await setup.RunAsync<CloudStore, CloudService>(s => s.GetStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(3, store.Plugins.Count);
        var fits = store.Plugins.Single(i => i.Id == FirstPartyId);
        Assert.Equal((true, true, true, PluginCompatibilityStates.Tested), (fits.Compatibility!.Compatible, fits.Downloadable, fits.Purchasable, fits.Compatibility.State));
        var future = store.Plugins.Single(i => i.Id == "contextindex.future");
        Assert.Equal((false, PluginCompatibilityCodes.Withdrawn, false, false, true), (future.Compatibility!.Compatible, future.Compatibility.Code, future.Downloadable,
            future.Purchasable, future.ForSale));
        Assert.Equal($"This plugin version is blocked: version {Newer} of the plugin was withdrawn by ContextIndex. Install another version of the plugin.",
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
