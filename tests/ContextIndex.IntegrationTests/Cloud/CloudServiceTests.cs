// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using ContextIndex.Tests.Shared;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// The client side of the ContextIndex Cloud against a local fake cloud (<see cref="FakeCloud"/>, the client contract) on SQLite and PostgreSQL:
/// the release switch, the device-flow link (token stored encrypted), the signed catalog of exactly this version (cloud key, not the package
/// publisher key), free Personal licences with the non-commercial confirmation and their automatic renewal while online (offline: the licence
/// runs out, the plugin stops), trials with instance-independent hardware hashes, the automatic install and renewal of the account's licences
/// with grace, the seat chooser, clock rollback and the usage-statistics send when connectivity returns.
/// </summary>
public sealed class CloudServiceTests
{
    internal const string Admin = "admin@example.org";
    internal const string PluginId = "contextindex.npu-acceleration";
    internal static BuildAttestation ReleaseEnvelope => JsonSerializer.Deserialize<BuildAttestation>(
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "build-attestation", "official.json")), BuildAttestation.Json)!;

    internal static void AssertReleaseEnvelope(Setup setup, string path)
    {
        var calls = setup.Cloud.Calls.Where(c => c.Path == path && c.Method == "POST").ToList();
        Assert.NotEmpty(calls);
        foreach (var call in calls)
        {
            using var body = JsonDocument.Parse(call.Body);
            Assert.Equal(ReleaseEnvelope, body.RootElement.GetProperty("buildAttestation").Deserialize<BuildAttestation>(BuildAttestation.Json));
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A clock the test moves (the fake cloud and the server share it).</summary>
    internal sealed class ManualTime(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    internal sealed record Setup(TestEnvironment Env, FakeCloud Cloud, ManualTime Time) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await Env.DisposeAsync();

        public async Task<T> RunAsync<T>(Func<CloudService, Task<T>> action)
        {
            await using var scope = Env.Services.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<CloudService>());
        }

        public async Task<PluginLicenseInfo> LicenseAsync(string pluginId = PluginId)
        {
            await using var scope = Env.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<PluginLicenseService>().GetAsync(pluginId, Ct);
        }

        public async Task<List<AuditEvent>> AuditAsync(string action)
        {
            await using var scope = Env.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action)
                .OrderBy(a => a.Id).ToListAsync(Ct);
        }

        /// <summary>
        /// Stores a free-licence declaration for the cloud's current licence terms straight in the state (no audit, no count): since owner
        /// answer 22 no NEW free licence is requested without it, and most tests are about something else.
        /// </summary>
        public async Task DeclareStoredAsync(string use = CloudFreeLicenseUses.Organisation)
        {
            await using var scope = Env.Services.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<CloudStateStore>();
            await store.UpdateConnectionAsync(scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>(), "test", s => s with
            {
                FreeLicenseDeclaration = new CloudFreeLicenseDeclarationState { Use = use, TermsVersion = Cloud.TermsVersion, DeclaredAt = Time.Now, DeclaredBy = "test" },
            }, Ct);
        }

        public async Task<string> SettingAsync(string key)
        {
            await using var scope = Env.Services.CreateAsyncScope();
            return (await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, Ct))?.Value ?? "";
        }
    }

    /// <param name="declared">A free-licence declaration is stored for the current licence terms (the state of every installation that requested a
    /// free licence since 0.9.0-beta.6); false: none, like an installation updated from 0.9.0-beta.5.</param>
    internal static async Task<Setup> CreateAsync(TestDatabase database = TestDatabase.Sqlite, bool enabled = true, Action<IServiceCollection>? configure = null, bool attested = false,
        IReadOnlyDictionary<string, string?>? settings = null, Action<FakeCloud>? catalog = null, string? environmentName = null, bool declared = true)
    {
        var time = new ManualTime(DateTimeOffset.UtcNow);
        var cloud = new FakeCloud(CloudClient.HostVersion, time);
        cloud.Plugins.Add(new FakeCloud.Plugin(PluginId, "NPU acceleration", Personal: true, TrialDays: 3));
        cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.dark-mode", "Dark mode", Personal: false, TrialDays: 30, Category: "ui"));
        cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.old-plugin", "Old plugin", State: "retired"));
        catalog?.Invoke(cloud);
        var overrides = new Dictionary<string, string?>
        {
            ["ContextIndex:Commerce:Enabled"] = enabled ? "true" : "false",
            ["ContextIndex:Commerce:CloudUrl"] = FakeCloud.Origin,
            ["ContextIndex:Commerce:LicenseKeys:0"] = cloud.Key.PublicKey,
            ["ContextIndex:Plugins:Licensing:ServiceAttempts"] = "1",
        };
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>()) overrides[key] = value;
        var env = await TestEnvironment.CreateAsync(database: database, configureServices: services =>
        {
            services.AddSingleton<TimeProvider>(time);
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
            services.AddHttpClient(CloudClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
            services.AddHttpClient(CloudDownloadManager.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
            services.AddHttpClient(LicenseServiceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
            if (attested) services.AddSingleton(new HostBuildState("development", ReleaseEnvelope));
            configure?.Invoke(services);
        }, settingsOverrides: overrides, environmentName: environmentName);
        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<SetupService>().EnsureRolesAsync();
            var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "admin", DisplayName = "Admin", Email = Admin };
            Assert.True((await users.CreateAsync(user, "Correct-Horse-Battery-1")).Succeeded);
            await users.AddToRoleAsync(user, Roles.Administrator);
            return 0;
        });
        var setup = new Setup(env, cloud, time);
        if (enabled && declared) await setup.DeclareStoredAsync();
        return setup;
    }

    private static CloudFreeLicenseRequest Confirmed(FakeCloud cloud) => new(true, cloud.TermsVersion);

    /// <summary>The page, the link poll and the background worker all save the one connection row: no change may be lost.</summary>
    [Fact]
    public async Task Concurrent_changes_of_the_connection_state_are_all_kept()
    {
        await using var setup = await CreateAsync();
        var store = setup.Env.Services.GetRequiredService<CloudStateStore>();
        await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(async () =>
        {
            await using var scope = setup.Env.Services.CreateAsyncScope();
            await store.UpdateConnectionAsync(scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>(), "system",
                s => s with { LicenseEmail = s.LicenseEmail + "x" }, Ct);
        }, Ct)));

        await using var read = setup.Env.Services.CreateAsyncScope();
        var state = await store.ReadConnectionAsync(read.ServiceProvider.GetRequiredService<ContextIndexDbContext>(), Ct);
        Assert.Equal(40, state.LicenseEmail?.Length);
    }

    [Fact]
    public async Task With_the_release_switch_off_nothing_is_offered_and_no_request_is_made()
    {
        await using var setup = await CreateAsync(enabled: false);
        var overview = await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, refresh: true, Ct));
        Assert.False(overview.Enabled);
        Assert.Null(overview.Status);
        await Assert.ThrowsAsync<CloudUnavailableException>(() => setup.RunAsync(s => s.StartLinkAsync(TestEnvironment.Admin, Ct)));
        await Assert.ThrowsAsync<CloudUnavailableException>(() => setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct)));
        await Assert.ThrowsAsync<CloudUnavailableException>(() => setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId, Confirmed(setup.Cloud), Ct)));
        Assert.Equal(new CloudMaintenance(0, 0, false, false), await setup.RunAsync(s => s.RunMaintenanceAsync(Ct)));
        Assert.Empty(setup.Cloud.Calls);
        // The account provider stays the local one.
        await using var scope = setup.Env.Services.CreateAsyncScope();
        Assert.Equal(LocalLicenseAccountProvider.ProviderId, scope.ServiceProvider.GetRequiredService<ILicenseAccountProvider>().Id);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task The_device_flow_links_the_installation_and_stores_the_token_encrypted(TestDatabase database)
    {
        await using var setup = await CreateAsync(database, attested: true);
        var started = await setup.RunAsync(s => s.StartLinkAsync(TestEnvironment.Admin, Ct));
        Assert.Equal("BCDF-GHJK", started.PendingLink!.UserCode);
        Assert.StartsWith(FakeCloud.Origin, started.PendingLink.VerificationUriComplete, StringComparison.Ordinal);
        var code = setup.Cloud.Calls.Single(c => c.Path == "/api/v1/device/code");
        Assert.Contains("client_id=contextindex", code.Text, StringComparison.Ordinal);
        Assert.Contains("scope=licenses+trials+downloads+purchases", code.Text, StringComparison.Ordinal);
        Assert.StartsWith("ContextIndex/", code.Headers["User-Agent"], StringComparison.Ordinal);

        // Before the interval nothing is sent; then pending, slow_down (the interval grows), approved.
        Assert.NotNull((await setup.RunAsync(s => s.PollLinkAsync(TestEnvironment.Admin, Ct))).PendingLink);
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == "/api/v1/device/token");
        setup.Time.Now += TimeSpan.FromSeconds(2);
        Assert.NotNull((await setup.RunAsync(s => s.PollLinkAsync(TestEnvironment.Admin, Ct))).PendingLink);
        setup.Cloud.ScriptedTokenErrors.Enqueue("slow_down");
        setup.Time.Now += TimeSpan.FromSeconds(2);
        Assert.Equal(2, (await setup.RunAsync(s => s.PollLinkAsync(TestEnvironment.Admin, Ct))).PendingLink!.Interval);
        setup.Cloud.ApproveLink();
        setup.Time.Now += TimeSpan.FromSeconds(3);
        var linked = await setup.RunAsync(s => s.PollLinkAsync(TestEnvironment.Admin, Ct));
        Assert.True(linked.Linked);
        Assert.Null(linked.PendingLink);
        Assert.Equal(setup.Cloud.AccountEmail, linked.AccountEmail);
        Assert.Contains("licenses", linked.Scopes);

        AssertReleaseEnvelope(setup, "/api/v1/licenses");
        var client = setup.Env.Services.GetRequiredService<CloudClient>();
        await client.GetAsync<CloudLicenses>("api/v1/licenses", setup.Cloud.Token, Ct);
        var get = setup.Cloud.Calls.Last(c => c.Path == "/api/v1/licenses" && c.Method == "GET");
        Assert.Equal(ReleaseEnvelope.HeaderValue(), get.Headers["ContextIndex-Build-Attestation"]);

        // The instance token is stored encrypted (never in clear text) and sent as a bearer token.
        var stored = await setup.SettingAsync(CloudStateStore.ConnectionKey);
        Assert.DoesNotContain(setup.Cloud.Token, stored, StringComparison.Ordinal);
        Assert.Contains(setup.Cloud.Calls, c => c.Path == "/api/v1/licenses" && c.Headers["Authorization"] == "Bearer " + setup.Cloud.Token);
        var audit = Assert.Single(await setup.AuditAsync("cloud.linked"));
        Assert.Contains("not linked → linked to the account owner@example.org", audit.Details, StringComparison.Ordinal);
        Assert.DoesNotContain(setup.Cloud.Token, string.Join("\n", (await setup.AuditAsync("cloud.link-started")).Select(a => a.Details)), StringComparison.Ordinal);

        // Licences of the cloud account match through the account provider "cloud".
        await using (var scope = setup.Env.Services.CreateAsyncScope())
        {
            var provider = scope.ServiceProvider.GetRequiredService<ILicenseAccountProvider>();
            Assert.Equal(CloudLicenseAccountProvider.ProviderId, provider.Id);
            Assert.True((await provider.MatchCustomerAsync(setup.Cloud.AccountEmail, new PluginLicenseOptions(), Ct)).Matched);
        }

        var unlinked = await setup.RunAsync(s => s.UnlinkAsync(TestEnvironment.Admin, Ct));
        Assert.False(unlinked.Linked);
        Assert.Contains(setup.Cloud.Calls, c => c is { Method: "DELETE", Path: "/api/v1/me" });
        Assert.Contains("linked to owner@example.org → not linked; the cloud removed the link", Assert.Single(await setup.AuditAsync("cloud.unlinked")).Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_or_expired_link_ends_with_an_audited_failure()
    {
        await using var setup = await CreateAsync();
        await setup.RunAsync(s => s.StartLinkAsync(TestEnvironment.Admin, Ct));
        setup.Cloud.DenyLink();
        setup.Time.Now += TimeSpan.FromSeconds(2);
        var denied = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.PollLinkAsync(TestEnvironment.Admin, Ct)));
        Assert.Contains("refused in the browser", denied.Message + string.Join(" ", denied.Errors.SelectMany(e => e.Value)), StringComparison.Ordinal);
        Assert.Contains("access_denied", Assert.Single(await setup.AuditAsync("cloud.link-failed")).Details, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.PollLinkAsync(TestEnvironment.Admin, Ct)));

        await setup.RunAsync(s => s.StartLinkAsync(TestEnvironment.Admin, Ct));
        setup.Time.Now += TimeSpan.FromMinutes(20);
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.PollLinkAsync(TestEnvironment.Admin, Ct)));
        Assert.Equal(2, (await setup.AuditAsync("cloud.link-failed")).Count);
        Assert.False((await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct))).Linked);
    }

    [Fact]
    public async Task The_catalog_of_exactly_this_version_is_trusted_only_with_the_cloud_key()
    {
        await using var setup = await CreateAsync();
        var store = await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        Assert.Null(store.Error);
        Assert.Equal(3, store.Plugins.Count);
        var index = setup.Cloud.Calls.First(c => c.Path.EndsWith("/index.json", StringComparison.Ordinal));
        Assert.Equal($"/catalog/v1/hosts/{CloudClient.HostVersion}/index.json", index.Path);
        Assert.Equal(CloudClient.HostVersion, index.Headers[ContextIndex.Infrastructure.Cloud.CloudProtocol.VersionHeader]);
        var npu = store.Plugins.Single(p => p.Id == PluginId);
        Assert.True(npu.PersonalAvailable);
        Assert.True(npu.TrialAvailable);
        Assert.Equal(3, npu.TrialDays);
        Assert.Equal([LicenseEditions.Professional, LicenseEditions.Business], npu.Prices.Select(p => p.Edition));
        Assert.Equal(new Dictionary<string, long> { ["chf"] = 900, ["usd"] = 1000 }, npu.Prices[0].Amounts);
        var retired = store.Plugins.Single(p => p.Id == "contextindex.old-plugin");
        Assert.True(retired.Retired);
        Assert.False(retired.PersonalAvailable || retired.TrialAvailable || retired.ForSale);
        Assert.Equal(30, store.Plugins.Single(p => p.Id == "contextindex.dark-mode").TrialDays);
        Assert.True(Assert.Single(await setup.AuditAsync("cloud.catalog-refreshed")).Success);

        // Signed with another key (for example a package publisher key): not trusted, the verified catalog is kept.
        setup.Cloud.CatalogKeyOverride = ContextIndex.Plugins.Signing.PublisherKeys.Generate();
        var untrusted = await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        Assert.Contains("not signed by a trusted ContextIndex Cloud key", untrusted.Error, StringComparison.Ordinal);
        Assert.Equal(3, untrusted.Plugins.Count);
        setup.Cloud.CatalogKeyOverride = null;
        setup.Cloud.TamperCatalog = true;
        Assert.NotNull((await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct))).Error);
        Assert.Equal(2, (await setup.AuditAsync("cloud.catalog-refreshed")).Count(a => !a.Success));

        // A catalog of another version is never shown.
        var (_, _, error) = CloudService.VerifyCatalog(setup.Cloud.CatalogIndex()[..^1], setup.Cloud.CatalogSignature(), "9.9.9", [setup.Cloud.Key.PublicKey]);
        Assert.NotNull(error);
    }

    /// <summary>
    /// Owner 2026-11-27: the catalog is used and checked periodically by default. Opening the store fetches it when it was never fetched or is
    /// older than an hour; the maintenance pass checks it daily; offline the pass skips it quietly (no error, no audit, the verified catalog stays).
    /// </summary>
    [Fact]
    public async Task The_store_and_the_maintenance_pass_check_the_catalog_without_a_click()
    {
        await using var setup = await CreateAsync();
        int Fetches() => setup.Cloud.Calls.Count(c => c.Path.EndsWith("/index.json", StringComparison.Ordinal));

        Assert.Equal(3, (await setup.RunAsync(s => s.OpenStoreAsync(TestEnvironment.Admin, Ct))).Plugins.Count);
        Assert.Equal(1, Fetches());
        await setup.RunAsync(s => s.OpenStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(1, Fetches());
        setup.Time.Now += TimeSpan.FromHours(2);
        await setup.RunAsync(s => s.OpenStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(2, Fetches());

        // The maintenance pass: not again within the day; after it, offline: skipped quietly.
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(2, Fetches());
        setup.Time.Now += TimeSpan.FromDays(1);
        setup.Cloud.Offline = true;
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(3, Fetches());
        var kept = await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Null(kept.Error);
        Assert.Equal(3, kept.Plugins.Count);
        Assert.All(await setup.AuditAsync("cloud.catalog-refreshed"), a => Assert.True(a.Success));

        // Online again: the next pass fetches it (audited by the system).
        setup.Cloud.Offline = false;
        setup.Cloud.Plugins.RemoveAll(p => p.Id == "contextindex.old-plugin");
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(4, Fetches());
        Assert.Equal(2, (await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct))).Plugins.Count);
        Assert.Equal("system", (await setup.AuditAsync("cloud.catalog-refreshed")).Last().Actor);
    }

    /// <summary>A new installation whose first download failed: the next visit of the store (a minute later) downloads it, without a click.</summary>
    [Fact]
    public async Task A_new_installation_whose_first_download_failed_gets_the_catalog_on_a_later_visit()
    {
        await using var setup = await CreateAsync();
        int Fetches() => setup.Cloud.Calls.Count(c => c.Path.EndsWith("/index.json", StringComparison.Ordinal));

        setup.Cloud.Offline = true;
        var offline = await setup.RunAsync(s => s.OpenStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Empty(offline.Plugins);
        Assert.NotNull(offline.Error);
        setup.Cloud.Offline = false;
        await setup.RunAsync(s => s.OpenStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(1, Fetches());

        setup.Time.Now += CloudService.EmptyStoreRetryAge;
        var online = await setup.RunAsync(s => s.OpenStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Null(online.Error);
        Assert.Equal(3, online.Plugins.Count);
        Assert.Equal(2, Fetches());

        // With a catalog to list, the hour applies again.
        setup.Time.Now += CloudService.EmptyStoreRetryAge;
        await setup.RunAsync(s => s.OpenStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(2, Fetches());
    }

    /// <summary>The administrator can switch the automatic check off: no automatic request, Check the catalog still works; audited old → new.</summary>
    [Fact]
    public async Task The_automatic_catalog_check_can_be_switched_off()
    {
        await using var setup = await CreateAsync();
        int Fetches() => setup.Cloud.Calls.Count(c => c.Path.EndsWith("/index.json", StringComparison.Ordinal));
        Assert.True((await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct))).CatalogAutoCheck);

        var off = await setup.RunAsync(s => s.SetSettingsAsync(TestEnvironment.Admin, new CloudSettingsRequest(Admin, false), Ct));
        Assert.False(off.CatalogAutoCheck);
        Assert.Equal(Admin, off.LicenseEmail);
        var audit = Assert.Single(await setup.AuditAsync("cloud.settings-changed"));
        Assert.Contains("catalogAutoCheck", audit.Details, StringComparison.Ordinal);
        Assert.Matches("(?i)catalogAutoCheck: true → false", audit.Details);

        Assert.Empty((await setup.RunAsync(s => s.OpenStoreAsync(TestEnvironment.Admin, Ct))).Plugins);
        setup.Time.Now += TimeSpan.FromDays(2);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(0, Fetches());
        Assert.Equal(3, (await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct))).Plugins.Count);
        Assert.Equal(1, Fetches());

        // Without catalogAutoCheck the value is kept; on again, the store checks when it opens.
        Assert.False((await setup.RunAsync(s => s.SetSettingsAsync(TestEnvironment.Admin, new CloudSettingsRequest(null), Ct))).CatalogAutoCheck);
        Assert.True((await setup.RunAsync(s => s.SetSettingsAsync(TestEnvironment.Admin, new CloudSettingsRequest(null, true), Ct))).CatalogAutoCheck);
        setup.Time.Now += TimeSpan.FromHours(2);
        await setup.RunAsync(s => s.OpenStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(2, Fetches());
        Assert.Equal(3, (await setup.AuditAsync("cloud.settings-changed")).Count);
    }

    [Fact]
    public async Task A_catalog_refresh_before_any_status_never_leaves_a_partial_status_that_hides_linking()
    {
        await using var setup = await CreateAsync();
        Assert.Null((await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct))).Status);

        // The catalog first (the API and CLI path): the status read afterwards without a refresh is the cloud's full status, linking stays offered.
        Assert.Null((await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct))).Error);
        var overview = await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct));
        Assert.True(overview.LinkingAvailable);
        Assert.True(overview.Status!.DeviceFlow);
        Assert.Equal("accounts", overview.Status.AccountMode);
        Assert.Single(setup.Cloud.Calls, c => c.Path == "/api/v1/status");

        // With a status, a later catalog refresh only merges the signed switches (no further status request).
        setup.Cloud.SalesOpen = !overview.Status.SalesOpen;
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        overview = await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct));
        Assert.Equal(setup.Cloud.SalesOpen, overview.Status!.SalesOpen);
        Assert.True(overview.LinkingAvailable);
        Assert.Single(setup.Cloud.Calls, c => c.Path == "/api/v1/status");
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_free_personal_licence_needs_the_non_commercial_confirmation_and_activates_a_hardware_bound_seat(TestDatabase database)
    {
        var proof = ReleaseEnvelope;
        await using var setup = await CreateAsync(database, attested: true);
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        var terms = await setup.RunAsync(s => s.GetTermsAsync(TestEnvironment.Admin, Ct));
        Assert.Equal("2026-11", terms.Version);

        var unchecked_ = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId,
            new CloudFreeLicenseRequest(false, terms.Version), Ct)));
        Assert.True(unchecked_.Errors.ContainsKey("nonCommercial"));
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == "/api/v1/free-licenses");
        var outdated = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId,
            new CloudFreeLicenseRequest(true, "2025-01"), Ct)));
        Assert.Contains("The licence terms changed (version 2026-11)", outdated.Errors["termsVersion"][0], StringComparison.Ordinal);
        Assert.False(Assert.Single(await setup.AuditAsync("cloud.free-license.requested")).Success);
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, "contextindex.dark-mode", Confirmed(setup.Cloud), Ct)));

        var result = await setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId, Confirmed(setup.Cloud), Ct));
        Assert.Equal(LicenseEditions.Personal, result.Edition);
        Assert.StartsWith("seat 1 activated on this machine for admin@example.org", result.Activation, StringComparison.Ordinal);
        var license = await setup.LicenseAsync();
        Assert.Equal(PluginLicenseStates.Valid, license.HostState);
        Assert.Equal("trusted", license.HostSignature);
        Assert.Equal(LicenseEditions.Personal, license.Details!.Edition);
        Assert.Equal("2026-11", license.Details.NonCommercial!.TermsVersion);
        Assert.True(license.Details.Account.CustomerMatched);
        Assert.True(license.Details.AutoRenewed);
        Assert.Equal(PluginLicenseService.AutoRenewedWarningDays, license.ExpiryWarningDays);
        Assert.Equal(PluginLicenseStates.Valid, license.Lifecycle);
        Assert.Equal("certificate", license.Details.Seats.ThisSeat!.Source);
        // The request carried the confirmation; no hardware value left the installation (component hashes in the seat request only).
        var sent = setup.Cloud.Calls.Last(c => c.Path == "/api/v1/free-licenses").Text;
        using var body = JsonDocument.Parse(sent);
        Assert.Equal(proof, body.RootElement.GetProperty("buildAttestation").Deserialize<ContextIndex.Plugins.Signing.BuildAttestation>(CloudProtocol.Json));
        var activation = setup.Cloud.Calls.Last(c => c.Path == "/license/v1/activations");
        var seat = SeatFiles.ReadRequest(activation.Body);
        Assert.True(seat.Valid);
        Assert.Equal("installation", seat.Integrity);
        Assert.Equal(proof, seat.Payload!.BuildAttestation);
        Assert.False(activation.Headers.ContainsKey("ContextIndex-Build-Attestation"));
        Assert.Contains("\"nonCommercial\":true", sent, StringComparison.Ordinal);
        Assert.Contains("\"termsVersion\":\"2026-11\"", sent, StringComparison.Ordinal);
        var audit = (await setup.AuditAsync("cloud.free-license.requested")).Last();
        Assert.True(audit.Success);
        Assert.Contains("non-commercial use confirmed", audit.Details, StringComparison.Ordinal);
        Assert.Single(await setup.AuditAsync("plugin.license.uploaded"));
        Assert.Single(await setup.AuditAsync("plugin.license.seat-activated-online"));

        var overview = await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct));
        var free = Assert.Single(overview.FreeLicenses);
        Assert.Equal(PluginId, free.PluginId);
        Assert.Equal(30, free.DaysLeft);
        Assert.False(free.ReconfirmSoon);
        var store = await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct));
        var item = store.Plugins.Single(p => p.Id == PluginId);
        Assert.Equal(LicenseEditions.Personal, item.LicenseEdition);
        Assert.True(item.LicenseNonCommercial);
    }

    [Fact]
    public async Task The_free_licence_renews_while_online_runs_out_offline_and_the_reconnect_sends_usage_statistics()
    {
        await using var setup = await CreateAsync();
        var reconnects = new List<string>();
        setup.Env.Services.GetRequiredService<CloudConnectivity>().Reconnected += reconnects.Add;
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        var first = await setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId, Confirmed(setup.Cloud), Ct));

        // Not due yet: nothing is renewed.
        setup.Time.Now += TimeSpan.FromDays(5);
        Assert.Equal(0, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).FreeRenewed);

        // Offline after renewAfter: the renewal fails quietly and is recorded; the licence keeps working until it expires.
        setup.Time.Now += TimeSpan.FromDays(12);
        setup.Cloud.Offline = true;
        var offline = await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal((0, 1), (offline.FreeRenewed, offline.FreeFailed));
        var failed = Assert.Single((await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct))).FreeLicenses);
        Assert.Equal("unreachable", failed.LastError);
        Assert.Equal(PluginLicenseStates.Valid, (await setup.LicenseAsync()).HostState);
        Assert.False((await setup.AuditAsync("cloud.free-license.renewed")).Single().Success);

        // Online again (a month later): renewed automatically, and the reconnect triggers the usage-statistics send.
        setup.Time.Now += TimeSpan.FromHours(2);
        setup.Cloud.Offline = false;
        var online = await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(1, online.FreeRenewed);
        Assert.NotEmpty(reconnects);
        var renewed = await setup.LicenseAsync();
        Assert.NotEqual(first.LicenseId, renewed.LicenseId);
        Assert.Equal(PluginLicenseStates.Valid, renewed.HostState);
        Assert.Contains("renewed without reinstalling", Assert.Single(await setup.AuditAsync("plugin.license.renewed")).Details, StringComparison.Ordinal);
        var audit = (await setup.AuditAsync("cloud.free-license.renewed")).Last();
        Assert.True(audit.Success);
        Assert.Equal("system", audit.Actor);

        // Offline for good: after the expiry the licence (and with it the plugin's new work) stops; nothing is deleted.
        setup.Cloud.Offline = true;
        setup.Time.Now += TimeSpan.FromDays(31);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(PluginLicenseStates.Expired, (await setup.LicenseAsync()).HostState);
        Assert.True((await setup.LicenseAsync()).Installed);
    }

    [Fact]
    public async Task A_free_personal_licence_is_never_renewed_over_a_trial_installed_since()
    {
        // Scenario C (a paid plugin with a free Personal licence): the administrator starts a trial over the held free Personal licence.
        await using var setup = await CreateAsync();
        setup.Cloud.Plugins[0] = setup.Cloud.Plugins[0] with { TrialDays = 30 };
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId, Confirmed(setup.Cloud), Ct));
        var trial = await setup.RunAsync(s => s.StartTrialAsync(TestEnvironment.Admin, PluginId, new CloudTrialRequest(), Ct));
        Assert.Equal(trial.LicenseId, (await setup.LicenseAsync()).LicenseId);
        var requests = setup.Cloud.Calls.Count(c => c.Path == "/api/v1/free-licenses");

        // After the free licence's renewal date the maintenance pass keeps the trial and forgets the free Personal licence.
        setup.Time.Now += TimeSpan.FromDays(17);
        var pass = await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal((0, 0), (pass.FreeRenewed, pass.FreeFailed));
        var installed = await setup.LicenseAsync();
        Assert.Equal(trial.LicenseId, installed.LicenseId);
        Assert.Equal(PluginLicenseStates.Valid, installed.HostState);
        Assert.Equal(requests, setup.Cloud.Calls.Count(c => c.Path == "/api/v1/free-licenses"));
        Assert.Empty((await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct))).FreeLicenses);
        Assert.Equal(0, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).FreeRenewed);
    }

    [Fact]
    public async Task The_yearly_reconfirmation_and_a_plugin_that_became_paid_are_recorded_for_the_administrator()
    {
        await using var setup = await CreateAsync();
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId, Confirmed(setup.Cloud), Ct));
        setup.Cloud.RequireReconfirm = true;
        setup.Time.Now += TimeSpan.FromDays(16);
        Assert.Equal(1, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).FreeFailed);
        var info = Assert.Single((await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct))).FreeLicenses);
        Assert.True(info.ConfirmationRequired);
        var again = await setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId, Confirmed(setup.Cloud), Ct));
        Assert.True(again.Renewed);
        Assert.False(Assert.Single((await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct))).FreeLicenses).ConfirmationRequired);

        setup.Cloud.BecamePaid.Add(PluginId);
        setup.Time.Now += TimeSpan.FromDays(16);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        var paid = Assert.Single((await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct))).FreeLicenses);
        Assert.True(paid.BecamePaid);
        Assert.Equal("WELCOME20", paid.PromotionCode);
        Assert.Equal(FakeCloud.Origin + "/store/" + PluginId, paid.StoreUrl);
        Assert.Equal(PluginLicenseStates.Valid, (await setup.LicenseAsync()).HostState);
    }

    [Fact]
    public async Task A_trial_sends_hardware_hashes_without_values_and_installs_the_trial_licence()
    {
        await using var setup = await CreateAsync(attested: true);
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        var trial = await setup.RunAsync(s => s.StartTrialAsync(TestEnvironment.Admin, "contextindex.dark-mode", new CloudTrialRequest(), Ct));
        AssertReleaseEnvelope(setup, "/api/v1/trials");
        Assert.Equal(LicenseEditions.Trial, trial.Edition);
        Assert.Equal(setup.Time.Now.AddDays(30).Date, trial.ExpiresAt!.Value.Date);
        var license = await setup.LicenseAsync("contextindex.dark-mode");
        Assert.Equal(PluginLicenseStates.Valid, license.HostState);
        var sent = setup.Cloud.Calls.Single(c => c is { Method: "POST", Path: "/api/v1/trials" }).Text;
        Assert.Contains("\"trialMachine\":{", sent, StringComparison.Ordinal);
        Assert.Contains("\"machine\":{", sent, StringComparison.Ordinal);
        Assert.Contains("\"device\":{", sent, StringComparison.Ordinal);
        Assert.Contains("\"email\":\"admin@example.org\"", sent, StringComparison.Ordinal);
        var instanceKey = Path.Combine(setup.Env.DataDirectory, LocalLicenseMachine.FolderName, LocalLicenseMachine.KeyFileName);
        if (File.Exists(instanceKey)) Assert.DoesNotContain(File.ReadAllText(instanceKey).Trim(), string.Join("\n", setup.Cloud.Calls.Select(c => c.Text)), StringComparison.Ordinal);

        // One trial per computer (the instance-independent fingerprint): a second one is refused with the contract's code.
        var again = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.StartTrialAsync(TestEnvironment.Admin, "contextindex.dark-mode", new CloudTrialRequest(), Ct)));
        Assert.Contains("already had a trial", again.Errors["pluginId"][0], StringComparison.Ordinal);
        var audits = await setup.AuditAsync("cloud.trial.started");
        Assert.Equal([true, false], audits.Select(a => a.Success));
        Assert.Contains("no values", audits[0].Details, StringComparison.Ordinal);

        // The trial ends without grace.
        setup.Time.Now += TimeSpan.FromDays(31);
        Assert.Equal(PluginLicenseStates.TrialEnded, (await setup.LicenseAsync("contextindex.dark-mode")).HostState);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task The_accounts_licences_are_installed_renewed_with_grace_and_replace_the_free_licence(TestDatabase database)
    {
        await using var setup = await CreateAsync(database);
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId, Confirmed(setup.Cloud), Ct));
        await LinkAsync(setup);

        // A paid licence of another subscription replaces the free Personal licence: its seat is released first (one seat per plugin per device).
        var paid = setup.Cloud.IssueAccountLicense(PluginId, LicenseEditions.Business, seats: 3, days: 30, userSeats: 5);
        var paidPayload = LicenseVerifier.Peek(paid).Payload!;
        var sync = await setup.RunAsync(s => s.SyncLicensesAsync(TestEnvironment.Admin, Ct));
        Assert.Equal((1, 1), (sync.Received, sync.Installed));
        var license = await setup.LicenseAsync();
        Assert.Equal(paidPayload.LicenseId, license.LicenseId);
        Assert.Equal(LicenseEditions.Business, license.Details!.Edition);
        Assert.Equal(5, license.Details.UserSeats);
        Assert.Equal(PluginLicenseStates.Valid, license.HostState);
        Assert.True(license.Details.Account.CustomerMatched);
        Assert.Contains(setup.Cloud.Calls, c => c.Path == "/license/v1/deactivations");
        Assert.Empty((await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct))).FreeLicenses);

        // Unchanged on the next check; a renewal of the subscription is installed without reinstalling.
        Assert.Equal(1, (await setup.RunAsync(s => s.SyncLicensesAsync(TestEnvironment.Admin, Ct))).Unchanged);
        setup.Time.Now += TimeSpan.FromDays(29);
        var renewal = setup.Cloud.IssueAccountLicense(PluginId, LicenseEditions.Business, seats: 3, days: 30, subscriptionId: paidPayload.Subscription,
            previousLicenseId: paidPayload.LicenseId);
        Assert.Equal(1, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))) is { LicensesSynced: true } ? 1 : 0);
        Assert.Equal(LicenseVerifier.Peek(renewal).Payload!.LicenseId, (await setup.LicenseAsync()).LicenseId);

        // No further renewal (subscription ended) and offline: grace for 7 days, then expired.
        setup.Cloud.Offline = true;
        setup.Time.Now += TimeSpan.FromDays(32);
        Assert.Equal(PluginLicenseStates.Grace, (await setup.LicenseAsync()).HostState);
        setup.Time.Now += TimeSpan.FromDays(7);
        Assert.Equal(PluginLicenseStates.Expired, (await setup.LicenseAsync()).HostState);
        Assert.NotEmpty(await setup.AuditAsync("cloud.licenses-synced"));
    }

    [Fact]
    public async Task The_seat_chooser_lists_the_subscriptions_seats_and_a_chosen_seat_is_activated()
    {
        await using var setup = await CreateAsync();
        await LinkAsync(setup);
        var paid = setup.Cloud.IssueAccountLicense(PluginId, LicenseEditions.Business, seats: 3);
        await using (var scope = setup.Env.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<PluginLicenseService>().UploadAsync(TestEnvironment.Admin, PluginId, paid, "business.cilic", Ct);
        var choice = await setup.RunAsync(s => s.ListSeatsAsync(TestEnvironment.Admin, PluginId, Ct));
        Assert.Equal([1, 2, 3], choice.Seats.Select(s => s.Seat));
        Assert.All(choice.Seats, s => Assert.True(s.Free));
        Assert.Equal("Each device can be moved twice a year for free.", choice.TransfersNote);
        await using (var scope = setup.Env.Services.CreateAsyncScope())
        {
            var info = await scope.ServiceProvider.GetRequiredService<PluginLicenseService>().ActivateOnlineAsync(TestEnvironment.Admin, PluginId, new SeatActivationBody(Admin, 2), Ct);
            Assert.Equal(2, info.Details!.Seats.ThisSeat!.Seat);
        }
        var after = await setup.RunAsync(s => s.ListSeatsAsync(TestEnvironment.Admin, PluginId, Ct));
        Assert.True(after.Seats.Single(s => s.Seat == 2).ThisInstance);
    }

    [Fact]
    public async Task A_clock_turned_back_is_reported_as_tampering()
    {
        await using var setup = await CreateAsync();
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId, Confirmed(setup.Cloud), Ct));
        // The audit log holds the real time of the actions; a clock two days behind it is turned back.
        setup.Time.Now = DateTimeOffset.UtcNow.AddDays(-2);
        Assert.Equal(PluginLicenseStates.TamperingSuspected, (await setup.LicenseAsync()).HostState);
    }

    [Fact]
    public async Task No_connection_gives_a_clear_error_and_nothing_changes()
    {
        await using var setup = await CreateAsync();
        setup.Cloud.Offline = true;
        var error = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.StartLinkAsync(TestEnvironment.Admin, Ct)));
        Assert.Contains("No connection to the ContextIndex Cloud cloud.example.test", error.Errors["cloud"][0], StringComparison.Ordinal);
        var overview = await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct));
        Assert.False(overview.Linked);
        Assert.NotNull(overview.LastFailureAt);
        Assert.False(Assert.Single(await setup.AuditAsync("cloud.link-started")).Success);
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.SyncLicensesAsync(TestEnvironment.Admin, Ct)));
    }

    [Theory]
    [InlineData("{\"test\":true}")]
    [InlineData("{\"state\":\"test\"}")]
    [InlineData("{\"latestVersion\":{\"status\":\"test\"}}")]
    [InlineData("{\"package\":{\"status\":\"test\"}}")]
    public void Test_markers_cover_the_plugin_and_the_offered_version(string json)
    {
        var plugin = System.Text.Json.JsonSerializer.Deserialize<CloudCatalogPlugin>(json, CloudProtocol.Json);
        Assert.True(plugin!.IsTest);
    }

    [Fact]
    public async Task Test_catalog_is_verified_for_each_link_and_never_persisted()
    {
        await using var setup = await CreateAsync();
        setup.Cloud.Deployment = "staging";
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin("advanced-calculator", "Calculator", State: "test"));
        setup.Cloud.MalformedPublicCatalog = true;
        var anonymous = await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        Assert.DoesNotContain(anonymous.Plugins, p => p.IsTest);
        Assert.DoesNotContain("advanced-calculator", await setup.SettingAsync(CloudStateStore.CatalogKey));
        setup.Cloud.Artifacts.Add(new FakeCloud.Artifact("calculator-index", PluginId, "index-bundle", "1", [1, 2], 2, "test"));
        Assert.Empty(await setup.RunAsync(s => s.ListArtifactsAsync(TestEnvironment.Admin, PluginId, "index-bundle", Ct)));
        await LinkAsync(setup);
        Assert.DoesNotContain((await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct))).Plugins, p => p.IsTest);
        Assert.Empty(await setup.RunAsync(s => s.ListArtifactsAsync(TestEnvironment.Admin, PluginId, "index-bundle", Ct)));
        setup.Cloud.MalformedPublicCatalog = false;
        setup.Cloud.Tester = true;
        var artifact = Assert.Single(await setup.RunAsync(s => s.ListArtifactsAsync(TestEnvironment.Admin, PluginId, "index-bundle", Ct)));
        Assert.True(artifact.IsTest);
        var linked = await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Contains(linked.Plugins, p => p.Id == "advanced-calculator" && p.IsTest);
        Assert.DoesNotContain("advanced-calculator", await setup.SettingAsync(CloudStateStore.CatalogKey));
        setup.Cloud.TamperCatalog = true;
        Assert.DoesNotContain((await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct))).Plugins, p => p.IsTest);
        setup.Cloud.TamperCatalog = false;
        setup.Cloud.Deployment = null;
        await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, true, Ct));
        Assert.DoesNotContain((await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct))).Plugins, p => p.IsTest);
        await setup.RunAsync(s => s.UnlinkAsync(TestEnvironment.Admin, Ct));
        Assert.DoesNotContain((await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct))).Plugins, p => p.IsTest);
    }

    /// <summary>
    /// Cloud dashboard: client agent devices (beta.9). Every maintenance pass reports this server's devices (name, operating system,
    /// last-seen time, online/offline -- nothing more) and applies, then acknowledges, any action the dashboard queued.
    /// </summary>
    [Fact]
    public async Task The_maintenance_pass_reports_devices_and_applies_a_queued_rename_and_revoke()
    {
        await using var setup = await CreateAsync();
        await LinkAsync(setup);
        var deviceId = Guid.NewGuid();
        await setup.Env.WithScopeAsync(async sp =>
        {
            sp.GetRequiredService<IClientSyncDb>().AgentDevices.Add(new AgentDevice
            {
                Id = deviceId, OwnerUserId = "owner", Name = "Old name", Platform = "win-x64", OsDescription = "Windows 11",
                TokenPrefix = "x", TokenHash = "y",
            });
            await sp.GetRequiredService<ContextIndexDbContext>().SaveChangesAsync(Ct);
            return 0;
        });

        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        var reported = Assert.Single(setup.Cloud.ReceivedDeviceReports);
        var item = Assert.Single(reported.AsArray());
        Assert.Equal(("Old name", "Windows 11"), (item!["name"]!.GetValue<string>(), item["operatingSystem"]!.GetValue<string>()));
        Assert.DoesNotContain("file", item.ToJsonString(), StringComparison.OrdinalIgnoreCase); // only the four approved fields

        setup.Cloud.PendingDeviceActions = [new { id = "act_1", deviceId, action = "rename", name = "New name" }];
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        var renamed = await setup.Env.WithScopeAsync(sp => sp.GetRequiredService<IClientSyncDb>().AgentDevices.AsNoTracking().SingleAsync(d => d.Id == deviceId, Ct));
        Assert.Equal("New name", renamed.Name);
        Assert.Contains(setup.Cloud.DeviceAckResults, a => a == ("act_1", "done", null));

        setup.Cloud.PendingDeviceActions = [new { id = "act_2", deviceId, action = "revoke" }];
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        var revoked = await setup.Env.WithScopeAsync(sp => sp.GetRequiredService<IClientSyncDb>().AgentDevices.AsNoTracking().SingleAsync(d => d.Id == deviceId, Ct));
        Assert.NotNull(revoked.RevokedAt);
        Assert.Contains(setup.Cloud.DeviceAckResults, a => a == ("act_2", "done", null));
    }

    internal static async Task LinkAsync(Setup setup)
    {
        await setup.RunAsync(s => s.StartLinkAsync(TestEnvironment.Admin, Ct));
        setup.Cloud.ApproveLink();
        setup.Time.Now += TimeSpan.FromSeconds(2);
        Assert.True((await setup.RunAsync(s => s.PollLinkAsync(TestEnvironment.Admin, Ct))).Linked);
    }
}
