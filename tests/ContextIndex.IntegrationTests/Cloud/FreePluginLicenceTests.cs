// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.IntegrationTests.Plugins;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Cloud.CloudServiceTests;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// Free-plugin licences (owner decision 2026-12-03) against the fake cloud: installing a free plugin requests its free licence automatically
/// (no extra click; licence kind free, commercial use, no confirmation), the licence is renewed while online, a free plugin without a valid
/// licence is loaded but inactive with the reason, it works again after "Get the free licence", an activated licence works offline until
/// its expiry plus grace (the rules of paid licences), free plugins installed before get their licence at the next pass, a Personal licence is
/// turned into a free-plugin licence, and an older cloud without the endpoint leaves a valid Personal licence working.
/// </summary>
public sealed partial class FreePluginLicenceTests
{
    private const string Id = "acme.free-lines";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly PublisherKeyPair Publisher = PublisherKeys.Generate();

    private static Task<Setup> CreateAsync(bool enabled = true, bool personal = true, bool declared = true, Action<IServiceCollection>? configure = null) =>
        CloudServiceTests.CreateAsync(enabled: enabled, declared: declared, configure: configure,
        settings: new Dictionary<string, string?>
        {
            ["ContextIndex:Plugins:Enabled"] = "true",
            ["ContextIndex:Plugins:PackageInstallAvailable"] = "true",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:Name"] = "Acme Ltd",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:PublicKey"] = Publisher.PublicKey,
            ["ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints:0"] = PublisherKeys.FormatFingerprint(Publisher.Fingerprint),
        },
        catalog: cloud => cloud.Plugins.Add(new FakeCloud.Plugin(Id, "Free lines", Personal: personal, TrialDays: null, FreePlugin: true)), environmentName: "Development");

    private static string Host => PluginCompatibility.CurrentHostVersion;

    // Signed with a first-party key of this development host (released with this version, like the Dark Mode plugin).
    private static byte[] Package() => TestPackages.LinesPackage(Id, Host, "f:", new PackageSigningKey(Publisher.PrivateKeyPem, "Acme Ltd"), manifest: $$"""
        {
          "schemaVersion": 1, "id": "{{Id}}", "name": "Free lines", "version": "{{Host}}", "hostVersion": "{{Host}}", "publisher": { "name": "Acme Ltd" }, "license": "MIT",
          "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "0.0.1" }, "capabilities": [ "content-analyzer" ],
          "activation": { "requiresRestart": false }, "pricing": { "model": "free" }
        }
        """);

    private static async Task<PluginInstallResult> InstallAsync(Setup setup)
    {
        await using var scope = setup.Env.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PluginPackageInstaller>().InstallAsync(TestEnvironment.Admin, new MemoryStream(Package()), "free-lines.cipkg", Ct);
    }

    private static PluginRuntime Runtime(Setup setup) => setup.Env.Services.GetRequiredService<PluginRuntime>();

    /// <summary>Activates the installed plugin and waits for the host's verdict on its free licence (checked in the background after the activation).</summary>
    private static async Task ActivateAsync(Setup setup)
    {
        var runtime = Runtime(setup);
        var package = runtime.Scan().Packages.Single(p => p.Manifest?.Id == Id);
        var result = runtime.Activate(package, package.Dependencies.Select(d => d.Sha256).ToHashSet(StringComparer.Ordinal));
        Assert.True(result.Outcome == PluginActivationOutcome.Activated, result.Message);
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (runtime.HostLicenseStatus(Id) is null || runtime.IsCheckingLicense(Id))
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("The free licence was not evaluated after the activation.");
            await Task.Delay(25, Ct);
        }
    }

    private static async Task<string?> RecheckAsync(Setup setup)
    {
        await Runtime(setup).RunLicenseCheckAsync(Id, Ct);
        return Runtime(setup).LicenseRefusal(Id);
    }

    [Fact]
    public async Task Installing_a_free_plugin_requests_its_free_licence_automatically_and_the_plugin_runs_with_it()
    {
        await using var setup = await CreateAsync();
        await InstallAsync(setup);

        // No extra click: the install asked the cloud for the free-plugin licence (no non-commercial confirmation), installed it and activated the seat.
        var call = Assert.Single(setup.Cloud.Calls, c => c.Path == "/api/v1/free-plugin-licenses");
        Assert.DoesNotContain("nonCommercial", call.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == "/api/v1/free-licenses");
        var licence = await setup.LicenseAsync(Id);
        Assert.True(licence.Installed);
        Assert.Equal(LicenseEditions.Free, licence.Details!.Edition);
        Assert.Null(licence.Details.NonCommercial);
        Assert.Equal(PluginLicenseStates.Valid, licence.HostState);
        var audit = Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.requested"));
        Assert.True(audit.Success);
        Assert.Contains("requested automatically after the install", audit.Details!, StringComparison.Ordinal);
        Assert.Contains("none → free", audit.Details!, StringComparison.Ordinal);
        Assert.NotEqual("system", audit.Actor);
        var status = await setup.RunAsync(s => s.GetFreeLicenseStatusAsync(TestEnvironment.Admin, Id, Ct));
        Assert.Equal(CloudFreeLicenseKinds.Free, status.License!.Kind);

        // The plugin needs its licence and has one: it works.
        await ActivateAsync(setup);
        var runtime = Runtime(setup);
        Assert.True(runtime.FreeLicensesEnforced);
        Assert.True(runtime.RequiresLicense(Id));
        Assert.Equal(PluginLicenseStates.Valid, runtime.HostLicenseStatus(Id)!.State);
        Assert.Null(runtime.LicenseRefusal(Id));
    }

    [Fact]
    public async Task An_announced_licensing_change_is_notified_then_reminded_and_a_withdrawn_one_says_it_no_longer_applies()
    {
        var publisher = new CapturingPublisher();
        await using var setup = await CreateAsync(configure: s => s.AddSingleton<INotificationPublisher>(publisher));
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await InstallAsync(setup);
        Assert.Equal(CloudFreeLicenseKinds.Free, (await setup.RunAsync(s => s.GetFreeLicenseStatusAsync(TestEnvironment.Admin, Id, Ct))).License!.Kind);
        List<NotificationEvent> Notices() => publisher.Events.Where(e => e.Type == NotificationEventTypes.PluginLicensingChange).ToList();

        // No date: nothing is raised.
        Assert.Equal(0, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).LicensingChanges);

        // The cloud announces the date (at least 30 days ahead); the next day's pass fetches the catalog again and raises the announcement once.
        var date = new DateTimeOffset(setup.Time.Now.UtcDateTime.Date.AddDays(40), TimeSpan.Zero);
        var day = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        setup.Cloud.LicensingModels[Id] = new { scenario = "A", personal = "none", seatModel = "device", licensingChangesAt = date };
        setup.Time.Now += TimeSpan.FromHours(25);
        Assert.Equal(1, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).LicensingChanges);
        var announcement = Assert.Single(Notices());
        Assert.Equal(NotificationSeverity.Info, announcement.Severity);
        Assert.Equal(["Free lines", day, ServiceMessages.Format(ServiceMessages.CloudLicensingChangeAnnounced, "Free lines", day)], announcement.Arguments);
        Assert.Equal(PluginStoreLinks.Installed(Id), announcement.Link);
        Assert.Equal(0, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).LicensingChanges);
        // The store shows the date (the badge, the detail callout and the free-licence callout read it from here).
        var item = (await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct))).Plugins.Single(p => p.Id == Id);
        Assert.Equal(date, item.LicensingModel!.LicensingChangesAt);

        // The free licence keeps being renewed until the date; 7 days before it the reminder follows, once.
        while (setup.Time.Now < date.AddDays(-5))
        {
            setup.Time.Now += TimeSpan.FromDays(5);
            await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        }
        Assert.Equal([LicensingChangeStages.Announcement, LicensingChangeStages.Reminder], Notices().Select(n => n.Data!["stage"]));
        Assert.Equal(NotificationSeverity.Warning, Notices()[1].Severity);
        Assert.Equal(PluginLicenseStates.Valid, (await setup.LicenseAsync(Id)).HostState);

        // The date is cleared before it is reached (cancelled, or held while sales are closed): the change no longer applies, said once.
        setup.Cloud.LicensingModels[Id] = new { scenario = "A", personal = "none", seatModel = "device" };
        setup.Time.Now += TimeSpan.FromHours(25);
        Assert.Equal(1, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).LicensingChanges);
        var withdrawn = Notices()[2];
        Assert.Equal(LicensingChangeStages.Withdrawn, withdrawn.Data!["stage"]);
        Assert.Equal(ServiceMessages.Format(ServiceMessages.CloudLicensingChangeWithdrawn, "Free lines", day), withdrawn.Body);
        setup.Time.Now += TimeSpan.FromHours(25);
        Assert.Equal(0, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).LicensingChanges);
        Assert.Equal(3, Notices().Count);
    }

    [Fact]
    public async Task A_free_plugin_is_offered_with_its_automatic_free_licence_only_never_the_personal_licence()
    {
        // Like the real cloud's free plugins: the catalog marks them Personal-available and free-plugin-licensed.
        await using var setup = await CreateAsync(personal: true);
        var item = (await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct))).Plugins.Single(p => p.Id == Id);
        Assert.True(item.FreeLicenseAvailable);
        Assert.False(item.PersonalAvailable);

        // The Personal licence is refused before the cloud is asked: the free-plugin licence is the only flow.
        var refused = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, Id,
            new CloudFreeLicenseRequest(true, setup.Cloud.TermsVersion), Ct)));
        Assert.True(refused.Errors.ContainsKey("pluginId"));
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == "/api/v1/free-licenses");
    }

    [Fact]
    public async Task The_current_licence_terms_are_found_when_published_and_none_published_is_no_error()
    {
        await using var setup = await CreateAsync();
        setup.Cloud.TermsVersion = "2026-12";
        var terms = await setup.RunAsync(s => s.FindTermsAsync(TestEnvironment.Admin, Ct));
        Assert.Equal("2026-12", terms!.Version);
        Assert.Equal(FakeCloud.Origin + "/documents/licence-terms/2026-12", terms.Url);

        setup.Cloud.TermsPublished = false;
        Assert.Null(await setup.RunAsync(s => s.FindTermsAsync(TestEnvironment.Admin, Ct)));
        setup.Cloud.Offline = true;
        Assert.Null(await setup.RunAsync(s => s.FindTermsAsync(TestEnvironment.Admin, Ct)));

        await using var off = await CreateAsync(enabled: false);
        Assert.Null(await off.RunAsync(s => s.FindTermsAsync(TestEnvironment.Admin, Ct)));
    }

    /// <summary>A fresh install: the first administrator has no e-mail and no licence e-mail is set (first-run setup asks for neither).</summary>
    private static Task RemoveAccountEmailsAsync(Setup setup) => setup.Env.WithScopeAsync(async sp =>
    {
        var db = sp.GetRequiredService<ContextIndexDbContext>();
        foreach (var user in db.Users) (user.Email, user.NormalizedEmail) = (null, null);
        return await db.SaveChangesAsync(Ct);
    });

    [Fact]
    public async Task Without_any_account_e_mail_a_fresh_install_gets_and_renews_the_free_licence_bound_to_this_installation()
    {
        await using var setup = await CreateAsync();
        await RemoveAccountEmailsAsync(setup);
        await InstallAsync(setup);

        // Requested without an e-mail (none exists) and activated for the licence's own placeholder customer e-mail: no account needed.
        var call = Assert.Single(setup.Cloud.Calls, c => c.Path == "/api/v1/free-plugin-licenses");
        Assert.DoesNotContain("mail", call.Text, StringComparison.OrdinalIgnoreCase);
        var licence = await setup.LicenseAsync(Id);
        Assert.Equal(PluginLicenseStates.Valid, licence.HostState);
        var customer = licence.Details!.Customer.Email;
        Assert.True(LicenseEditions.IsAnonymousPersonalEmail(customer));
        Assert.Equal(customer, licence.Details.Seats.ThisSeat!.Email);
        Assert.Contains(licence.Details.Account.SeatEmails, e => e.Email == customer && e.Matched);
        var audit = Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.requested"));
        Assert.True(audit.Success);
        Assert.Contains($"seat 1 activated on this machine for {customer}", audit.Details!, StringComparison.Ordinal);
        var status = await setup.RunAsync(s => s.GetFreeLicenseStatusAsync(TestEnvironment.Admin, Id, Ct));
        Assert.Equal(CloudFreeLicenseKinds.Free, status.License!.Kind);
        Assert.Null(status.Attempt);
        await ActivateAsync(setup);
        Assert.Null(Runtime(setup).LicenseRefusal(Id));

        // Renewed while online, still without an e-mail; the plugin keeps working.
        setup.Time.Now = setup.Time.Now.AddDays(8);
        var pass = await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(1, pass.FreeRenewed);
        Assert.True(Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.renewed")).Success);
        Assert.Null(await RecheckAsync(setup));
        Assert.Equal(PluginLicenseStates.Valid, (await setup.LicenseAsync(Id)).HostState);

        // The placeholder counts only for the licence that carries it: another placeholder e-mail is refused for the seat.
        await using var scope = setup.Env.Services.CreateAsyncScope();
        var refused = await Assert.ThrowsAsync<ValidationException>(() => scope.ServiceProvider.GetRequiredService<PluginLicenseService>()
            .ActivateOnlineAsync(TestEnvironment.Admin, Id, new SeatActivationBody($"installation-0011223344556677@{LicenseEditions.AnonymousPersonalDomain}"), Ct));
        Assert.True(refused.Errors.ContainsKey("email"));
    }

    [Fact]
    public async Task A_linked_installation_gets_the_free_licence_of_its_account_without_a_local_account_with_that_e_mail()
    {
        await using var setup = await CreateAsync();
        await RemoveAccountEmailsAsync(setup);
        await LinkAsync(setup);
        await InstallAsync(setup);

        // Downloads need the link, so the cloud issues the free licence in the linked account's name. No account of this installation has that
        // e-mail: the seat is activated for the linked account's e-mail, confirmed by the link.
        var licence = await setup.LicenseAsync(Id);
        Assert.Equal(PluginLicenseStates.Valid, licence.HostState);
        Assert.Equal(setup.Cloud.AccountEmail, licence.Details!.Customer.Email);
        Assert.Equal(setup.Cloud.AccountEmail, licence.Details.Seats.ThisSeat!.Email);
        Assert.Contains(licence.Details.Account.SeatEmails, e => e.Email == setup.Cloud.AccountEmail && e.Matched);
        Assert.True(Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.requested")).Success);
        await ActivateAsync(setup);
        Assert.Null(Runtime(setup).LicenseRefusal(Id));

        // Renewed while online for the same seat; the plugin keeps working.
        setup.Time.Now = setup.Time.Now.AddDays(8);
        Assert.Equal(1, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).FreeRenewed);
        Assert.True(Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.renewed")).Success);
        Assert.Null(await RecheckAsync(setup));

        // Only free-plugin licences: a paid licence of the linked account still needs an account of this installation for its seat.
        var paid = setup.Cloud.IssueAccountLicense(CloudServiceTests.PluginId);
        await using var scope = setup.Env.Services.CreateAsyncScope();
        var licenses = scope.ServiceProvider.GetRequiredService<PluginLicenseService>();
        await licenses.UploadAsync(TestEnvironment.Admin, CloudServiceTests.PluginId, paid, "professional.cilic", Ct);
        var refused = await Assert.ThrowsAsync<ValidationException>(() => licenses.ActivateOnlineAsync(TestEnvironment.Admin, CloudServiceTests.PluginId,
            new SeatActivationBody(setup.Cloud.AccountEmail), Ct));
        Assert.True(refused.Errors.ContainsKey("email"));
    }

    [Fact]
    public async Task Paid_licences_and_trials_keep_requiring_the_e_mail_of_an_account_for_the_seat()
    {
        await using var setup = await CreateAsync();
        await RemoveAccountEmailsAsync(setup);
        setup.Cloud.TrialsOpen = true;
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));

        // A trial still needs the licence e-mail (refused before anything is requested).
        var trial = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.StartTrialAsync(TestEnvironment.Admin, CloudServiceTests.PluginId,
            new CloudTrialRequest(), Ct)));
        Assert.True(trial.Errors.ContainsKey("licenseEmail"));
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path.StartsWith("/api/v1/trials", StringComparison.Ordinal));

        // A paid licence whose customer e-mail looks like the placeholder: its seat is never activated for it (only free licences of this installation).
        setup.Cloud.AccountEmail = $"installation-0011223344556677@{LicenseEditions.AnonymousPersonalDomain}";
        var paid = setup.Cloud.IssueAccountLicense(CloudServiceTests.PluginId);
        await using var scope = setup.Env.Services.CreateAsyncScope();
        var licenses = scope.ServiceProvider.GetRequiredService<PluginLicenseService>();
        await licenses.UploadAsync(TestEnvironment.Admin, CloudServiceTests.PluginId, paid, "professional.cilic", Ct);
        var refused = await Assert.ThrowsAsync<ValidationException>(() => licenses.ActivateOnlineAsync(TestEnvironment.Admin, CloudServiceTests.PluginId,
            new SeatActivationBody(setup.Cloud.AccountEmail), Ct));
        Assert.True(refused.Errors.ContainsKey("email"));
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == "/license/v1/activations");
    }

    [Fact]
    public async Task Without_a_valid_licence_a_free_plugin_is_inactive_with_the_reason_and_works_after_get_the_free_licence()
    {
        await using var setup = await CreateAsync();
        setup.Cloud.Offline = true;
        await InstallAsync(setup);
        var status = await setup.RunAsync(s => s.GetFreeLicenseStatusAsync(TestEnvironment.Admin, Id, Ct));
        Assert.Null(status.License);
        Assert.Equal(("unreachable", "install"), (status.Attempt!.Error, status.Attempt.Trigger));
        Assert.False(Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.requested")).Success);

        // Loaded but inactive, with what to do.
        await ActivateAsync(setup);
        var runtime = Runtime(setup);
        Assert.Contains(runtime.Describe(), p => p.PluginId == Id && p.State == PluginRuntimeState.Active);
        Assert.Equal(PluginLicenseStates.Missing, runtime.HostLicenseStatus(Id)!.State);
        Assert.Contains("needs its free licence", runtime.LicenseRefusal(Id), StringComparison.Ordinal);
        await using (var scope = setup.Env.Services.CreateAsyncScope())
        {
            var plugin = (await scope.ServiceProvider.GetRequiredService<PluginAdministrationService>().GetOverviewAsync(TestEnvironment.Admin, Ct)).Plugins
                .First(p => p.ExpectedPluginId == Id);
            Assert.Equal("needed", PluginLifecycle.LicenceState(plugin));
        }

        // "Get the free licence" (the same operation as the API and the CLI): the plugin works.
        setup.Cloud.Offline = false;
        var result = await setup.RunAsync(s => s.RequestFreePluginLicenseAsync(TestEnvironment.Admin, Id, Ct));
        Assert.Equal(LicenseEditions.Free, result.Edition);
        Assert.Null(runtime.LicenseRefusal(Id));
        Assert.Contains("requested by an administrator", (await setup.AuditAsync("cloud.free-plugin-license.requested")).Last().Details!, StringComparison.Ordinal);
        Assert.Null((await setup.RunAsync(s => s.GetFreeLicenseStatusAsync(TestEnvironment.Admin, Id, Ct))).Attempt);

        // Only installed free plugins get one.
        await Assert.ThrowsAsync<ContextIndex.Modules.Projects.ValidationException>(() =>
            setup.RunAsync(s => s.RequestFreePluginLicenseAsync(TestEnvironment.Admin, PluginId, Ct)));
    }

    [Fact]
    public async Task An_activated_free_licence_works_offline_until_its_expiry_plus_grace_and_is_renewed_while_online()
    {
        await using var setup = await CreateAsync();
        await InstallAsync(setup);
        await ActivateAsync(setup);
        Assert.Null(Runtime(setup).LicenseRefusal(Id));

        // Offline: 14 days of validity plus 7 days of grace, like a paid licence.
        setup.Cloud.Offline = true;
        setup.Time.Now = setup.Time.Now.AddDays(15);
        Assert.Null(await RecheckAsync(setup));
        Assert.Equal(PluginLicenseStates.Grace, Runtime(setup).HostLicenseStatus(Id)!.State);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        setup.Time.Now = setup.Time.Now.AddDays(7);
        Assert.Contains("expired", await RecheckAsync(setup), StringComparison.Ordinal);

        // Online again: the next pass renews it and the plugin works.
        setup.Cloud.Offline = false;
        setup.Time.Now = setup.Time.Now.AddHours(2);
        var pass = await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.True(pass.FreeRenewed >= 1);
        Assert.Null(await RecheckAsync(setup));
        Assert.Contains(await setup.AuditAsync("cloud.free-plugin-license.renewed"), a => a.Success && a.Details!.Contains("renewed automatically while online", StringComparison.Ordinal));
        Assert.Contains(await setup.AuditAsync("cloud.free-plugin-license.renewed"), a => !a.Success);

        // Not renewed early: the next pass before renewAfter asks nothing.
        var calls = setup.Cloud.Calls.Count(c => c.Path == "/api/v1/free-plugin-licenses");
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(calls, setup.Cloud.Calls.Count(c => c.Path == "/api/v1/free-plugin-licenses"));

        // A plugin that became paid gets no renewal; its licence runs until it expires.
        setup.Cloud.BecamePaid.Add(Id);
        setup.Time.Now = setup.Time.Now.AddDays(8);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        var status = await setup.RunAsync(s => s.GetFreeLicenseStatusAsync(TestEnvironment.Admin, Id, Ct));
        Assert.True(status.License!.BecamePaid);
        Assert.Null(await RecheckAsync(setup));
        calls = setup.Cloud.Calls.Count(c => c.Path == "/api/v1/free-plugin-licenses");
        setup.Time.Now = setup.Time.Now.AddDays(1);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(calls, setup.Cloud.Calls.Count(c => c.Path == "/api/v1/free-plugin-licenses"));
    }

    [Fact]
    public async Task Free_plugins_installed_before_get_their_licence_at_the_next_pass_and_a_personal_licence_is_turned_into_one()
    {
        await using var setup = await CreateAsync();
        // Installed while the cloud was not reachable (like an installation before this change): the next pass while online requests it.
        setup.Cloud.Offline = true;
        await InstallAsync(setup);
        setup.Cloud.Offline = false;
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Single(setup.Cloud.Calls, c => c.Path == "/api/v1/free-plugin-licenses");
        setup.Time.Now = setup.Time.Now.AddHours(2);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(2, setup.Cloud.Calls.Count(c => c.Path == "/api/v1/free-plugin-licenses"));
        Assert.Contains("first pass while online", (await setup.AuditAsync("cloud.free-plugin-license.requested")).Last().Details!, StringComparison.Ordinal);
        Assert.Equal(LicenseEditions.Free, (await setup.LicenseAsync(Id)).Details!.Edition);
    }

    [Fact]
    public async Task A_personal_licence_of_a_free_plugin_is_turned_into_a_free_plugin_licence_and_keeps_working_with_an_older_cloud()
    {
        await using var setup = await CreateAsync();
        setup.Cloud.NoFreePluginLicenses = true;
        await InstallAsync(setup);
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, Id, new CloudFreeLicenseRequest(true, setup.Cloud.TermsVersion), Ct));
        await ActivateAsync(setup);
        // An older cloud (no free-plugin licences yet): the valid Personal licence keeps the plugin working.
        Assert.Null(Runtime(setup).LicenseRefusal(Id));
        setup.Time.Now = setup.Time.Now.AddHours(2);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(CloudFreeLicenseKinds.Personal, (await setup.RunAsync(s => s.GetFreeLicenseStatusAsync(TestEnvironment.Admin, Id, Ct))).License!.Kind);
        Assert.Null(await RecheckAsync(setup));

        // With the endpoint the next pass turns it into the free-plugin licence (same subscription, audited old → new).
        setup.Cloud.NoFreePluginLicenses = false;
        setup.Time.Now = setup.Time.Now.AddHours(2);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        var status = await setup.RunAsync(s => s.GetFreeLicenseStatusAsync(TestEnvironment.Admin, Id, Ct));
        Assert.Equal(CloudFreeLicenseKinds.Free, status.License!.Kind);
        Assert.True(status.Offered);
        var audit = (await setup.AuditAsync("cloud.free-plugin-license.requested")).Last();
        Assert.True(audit.Success);
        Assert.Contains("in place of the Personal licence", audit.Details!, StringComparison.Ordinal);
        Assert.Contains("personal LIC-", audit.Details!, StringComparison.Ordinal);
        Assert.Equal(LicenseEditions.Free, (await setup.LicenseAsync(Id)).Details!.Edition);
        Assert.Null(await RecheckAsync(setup));
    }

    [Fact]
    public async Task Without_the_cloud_a_free_plugin_needs_no_licence_and_nothing_is_requested()
    {
        await using var setup = await CreateAsync(enabled: false);
        await InstallAsync(setup);
        Assert.Empty(setup.Cloud.Calls);
        var runtime = Runtime(setup);
        Assert.False(runtime.FreeLicensesEnforced);
        var package = runtime.Scan().Packages.Single(p => p.Manifest?.Id == Id);
        Assert.Equal(PluginActivationOutcome.Activated, runtime.Activate(package, package.Dependencies.Select(d => d.Sha256).ToHashSet(StringComparer.Ordinal)).Outcome);
        Assert.False(runtime.RequiresLicense(Id));
        Assert.Null(runtime.LicenseRefusal(Id));
    }

    // ---- a paid plugin with a free basic level (licensing settings 2026-12-11, scenario G)

    private const string LevelId = "acme.level-lines";

    private static Task<Setup> LevelSetupAsync(int? trialDays = null) => CloudServiceTests.CreateAsync(
        settings: new Dictionary<string, string?>
        {
            ["ContextIndex:Plugins:Enabled"] = "true",
            ["ContextIndex:Plugins:PackageInstallAvailable"] = "true",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:Name"] = "Acme Ltd",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:PublicKey"] = Publisher.PublicKey,
            ["ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints:0"] = PublisherKeys.FormatFingerprint(Publisher.Fingerprint),
        },
        catalog: cloud =>
        {
            cloud.Plugins.Add(new FakeCloud.Plugin(LevelId, "Level lines", Personal: false, TrialDays: trialDays));
            cloud.BasicLevels[LevelId] = ["basic-lines"];
            cloud.LicensingModels[LevelId] = new { scenario = "G", personal = "none", seatModel = "device", levels = new { basic = new[] { "basic-lines" }, advanced = new[] { "advanced-lines" } } };
        }, environmentName: "Development");

    private static async Task InstallLevelAsync(Setup setup, bool basicLevel)
    {
        var package = TestPackages.LinesPackage(LevelId, Host, "l:", new PackageSigningKey(Publisher.PrivateKeyPem, "Acme Ltd"), manifest: $$"""
            {
              "schemaVersion": 1, "id": "{{LevelId}}", "name": "Level lines", "version": "{{Host}}", "hostVersion": "{{Host}}", "publisher": { "name": "Acme Ltd" }, "license": "MIT",
              "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "{{PluginPricing.BasicLevelMinHostVersion}}" }, "capabilities": [ "content-analyzer" ],
              "activation": { "requiresRestart": false }, "pricing": { "model": "paid", "basicLevel": {{(basicLevel ? "true" : "false")}} }
            }
            """);
        await using var scope = setup.Env.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PluginPackageInstaller>().InstallAsync(TestEnvironment.Admin, new MemoryStream(package), "level-lines.cipkg", Ct);
    }

    [Fact]
    public async Task A_paid_plugin_that_declares_its_basic_level_gets_the_free_licence_of_that_level_on_install()
    {
        await using var setup = await LevelSetupAsync();
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await InstallLevelAsync(setup, basicLevel: true);

        Assert.Single(setup.Cloud.Calls, c => c.Path == "/api/v1/free-plugin-licenses");
        var licence = await setup.LicenseAsync(LevelId);
        Assert.True(licence.Installed);
        Assert.Equal(LicenseEditions.Free, licence.Details!.Edition);
        Assert.Equal(["basic-lines"], licence.Features);
        var item = (await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct))).Plugins.Single(p => p.Id == LevelId);
        Assert.Equal(CloudLicenseLevels.Basic, item.LicenseLevel);
        // The maintenance pass keeps it (renewal) like a free plugin's licence.
        Assert.Contains(LevelId, await setup.RunAsync(s => s.InstalledFreePluginsAsync(Ct)));
    }

    [Fact]
    public async Task A_paid_plugin_without_the_declaration_never_requests_the_free_licence_even_when_the_catalog_offers_a_basic_level()
    {
        await using var setup = await LevelSetupAsync();
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await InstallLevelAsync(setup, basicLevel: false);

        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == "/api/v1/free-plugin-licenses");
        Assert.False((await setup.LicenseAsync(LevelId)).Installed);
        Assert.DoesNotContain(LevelId, await setup.RunAsync(s => s.InstalledFreePluginsAsync(Ct)));
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.RequestFreePluginLicenseAsync(TestEnvironment.Admin, LevelId, Ct)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_trial_or_a_licence_installed_by_hand_is_never_replaced_by_the_basic_level_licence(bool byHand)
    {
        await using var setup = await LevelSetupAsync(trialDays: 14);
        setup.Cloud.TrialsOpen = true;
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await InstallLevelAsync(setup, basicLevel: true);
        var basic = await setup.LicenseAsync(LevelId);
        Assert.Equal(["basic-lines"], basic.Features);

        if (byHand)
        {
            // a paid licence uploaded by hand: the administrator releases the free licence's seat, uploads the file and activates its seat
            setup.Cloud.AccountEmail = CloudServiceTests.Admin; // the licence of this installation's administrator
            var paid = setup.Cloud.IssueAccountLicense(LevelId);
            await using var scope = setup.Env.Services.CreateAsyncScope();
            var licenses = scope.ServiceProvider.GetRequiredService<PluginLicenseService>();
            await licenses.DeactivateSeatAsync(TestEnvironment.Admin, LevelId, new SeatDeactivationBody(null, "replaced by hand", true), Ct);
            await licenses.UploadAsync(TestEnvironment.Admin, LevelId, paid, "professional.cilic", Ct);
            await licenses.ActivateOnlineAsync(TestEnvironment.Admin, LevelId, new SeatActivationBody(CloudServiceTests.Admin), Ct);
        }
        else
        {
            // the free licence's seat is released for the trial's (one seat per plugin per device)
            var started = await setup.RunAsync(s => s.StartTrialAsync(TestEnvironment.Admin, LevelId, new CloudTrialRequest(), Ct));
            Assert.StartsWith("seat ", started.Activation, StringComparison.Ordinal);
        }
        var better = await setup.LicenseAsync(LevelId);
        Assert.NotEqual(basic.LicenseId, better.LicenseId);
        Assert.Equal(PluginLicenseStates.Valid, better.HostState);

        // After the free licence's renewal date the maintenance pass keeps the better licence and forgets the free one.
        setup.Time.Now = setup.Time.Now.AddDays(8);
        var pass = await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(0, pass.FreeRenewed);
        Assert.Equal(better.LicenseId, (await setup.LicenseAsync(LevelId)).LicenseId);
        Assert.Single(setup.Cloud.Calls, c => c.Path == "/api/v1/free-plugin-licenses");
        Assert.Null((await setup.RunAsync(s => s.GetFreeLicenseStatusAsync(TestEnvironment.Admin, LevelId, Ct))).License);
        Assert.Equal(0, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).FreeRenewed);

        // "Get the free licence" does not replace it either.
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.RequestFreePluginLicenseAsync(TestEnvironment.Admin, LevelId, Ct)));
        Assert.Equal(better.LicenseId, (await setup.LicenseAsync(LevelId)).LicenseId);
        Assert.Single(setup.Cloud.Calls, c => c.Path == "/api/v1/free-plugin-licenses");
    }
}
