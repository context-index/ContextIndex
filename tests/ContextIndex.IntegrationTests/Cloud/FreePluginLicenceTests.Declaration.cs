// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Usage;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Projects;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Cloud.CloudServiceTests;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// The free-licence declaration (owner decisions 2026-12-12, card hO6yXA): who uses ContextIndex (a private person for private purposes or for a
/// project, or a company or organisation). Owner answer 22: every path collects it - an administrator's request without it is refused (400,
/// use) and nothing is sent; the automatic paths never request a NEW free licence without it, while licences requested before it existed are
/// renewed and recorded as not stated. Once made it is sent with every free licence request (renewals included), a change is audited
/// old → new and the licences are requested again with it; it is asked again when the licence terms change. Owner answer 23: an installation
/// with free licences but no declaration notifies its administrators once per licence-terms version. The usage statistics count the classes only.
/// </summary>
public sealed partial class FreePluginLicenceTests
{
    private const string FreePluginPath = "/api/v1/free-plugin-licenses";

    private static string? SentUse(FakeCloud.Call call)
    {
        using var body = JsonDocument.Parse(call.Body);
        return body.RootElement.TryGetProperty("declaration", out var declaration) && declaration.ValueKind == JsonValueKind.Object
            ? declaration.GetProperty("use").GetString() : null;
    }

    private static string? LastSentUse(Setup setup) => SentUse(setup.Cloud.Calls.Last(c => c.Path == FreePluginPath));

    private static IReadOnlyDictionary<string, long> Usage(Setup setup) => setup.Env.Services.GetRequiredService<FeatureUsageCounters>().Snapshot();

    private static Task<CloudFreeLicenseDeclaration> DeclareAsync(Setup setup, string use, string? terms = null) =>
        setup.RunAsync(s => s.SetFreeLicenseDeclarationAsync(TestEnvironment.Admin, new CloudFreeLicenseDeclarationRequest(use, terms), Ct));

    private static Task<CloudFreeLicenseDeclaration> DeclarationAsync(Setup setup) =>
        setup.RunAsync(s => s.GetFreeLicenseDeclarationAsync(TestEnvironment.Admin, Ct));

    [Fact]
    public async Task Declaration_missing_no_new_free_licence_is_requested_and_an_administrators_request_is_refused()
    {
        await using var setup = await CreateAsync(declared: false);
        var view = await DeclarationAsync(setup);
        Assert.True(view.Enabled);
        Assert.Null(view.Use);
        Assert.True(view.Required);

        // The automatic request after the install is held back: nothing is sent, the install result says why (the CLI then asks), the card shows it.
        var installed = await InstallAsync(setup);
        Assert.Equal(CloudService.StatementRequired, installed.FreeLicense);
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == FreePluginPath);
        var held = Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.requested"));
        Assert.False(held.Success);
        Assert.Contains("not requested; no free-licence statement was made yet", held.Details!, StringComparison.Ordinal);
        Assert.Contains("feature:commerce.free-license-declaration.held-back", Usage(setup).Keys);
        var status = await setup.RunAsync(s => s.GetFreeLicenseStatusAsync(TestEnvironment.Admin, Id, Ct));
        Assert.Equal(CloudService.StatementRequired, status.Attempt!.Error);

        // The maintenance pass does not request it either, and does not audit it again.
        setup.Time.Now = setup.Time.Now.AddHours(2);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == FreePluginPath);
        Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.requested"));

        // The HTTP API and the CLI without use: refused with the field use (400), nothing sent, audited and counted.
        var refused = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.RequestFreePluginLicenseAsync(TestEnvironment.Admin, Id, null, Ct)));
        Assert.True(refused.Errors.ContainsKey("use"));
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == FreePluginPath);
        var audit = (await setup.AuditAsync("cloud.free-plugin-license.requested"))[^1];
        Assert.False(audit.Success);
        Assert.Contains("Nothing was sent to the ContextIndex Cloud", audit.Details!, StringComparison.Ordinal);
        Assert.Contains("feature:commerce.free-license-declaration.refused", Usage(setup).Keys);

        // With use in the request: made, then requested with it.
        var result = await setup.RunAsync(s => s.RequestFreePluginLicenseAsync(TestEnvironment.Admin, Id, new CloudFreeLicenseDeclarationRequest("person-private"), Ct));
        Assert.NotNull(result.LicenseId);
        Assert.Equal("person-private", LastSentUse(setup));
        Assert.Null((await setup.RunAsync(s => s.GetFreeLicenseStatusAsync(TestEnvironment.Admin, Id, Ct))).Attempt);
    }

    [Fact]
    public async Task Declaration_made_after_the_install_lets_the_next_pass_request_the_held_back_licence()
    {
        await using var setup = await CreateAsync(declared: false);
        await InstallAsync(setup);
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == FreePluginPath);

        await DeclareAsync(setup, "organisation");
        Assert.Equal(1, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).FreeRenewed);
        Assert.Equal("organisation", LastSentUse(setup));
        Assert.Equal(PluginLicenseStates.Valid, (await setup.LicenseAsync(Id)).HostState);
    }

    [Fact]
    public async Task Declaration_is_stored_once_sent_with_every_request_and_a_change_is_audited_and_sent_again()
    {
        await using var setup = await CreateAsync(declared: false);
        await InstallAsync(setup);
        var terms = setup.Cloud.TermsVersion;

        // Made with the request (CLI --use, the body of the HTTP API): stored for the current licence terms, audited, counted per class.
        await setup.RunAsync(s => s.RequestFreePluginLicenseAsync(TestEnvironment.Admin, Id, new CloudFreeLicenseDeclarationRequest("person-project"), Ct));
        Assert.Equal("person-project", LastSentUse(setup));
        Assert.Equal(("person-project", (string?)terms), Assert.Single(setup.Cloud.Declarations).Value);
        var view = await DeclarationAsync(setup);
        Assert.Equal("person-project", view.Use);
        Assert.Equal(terms, view.TermsVersion);
        Assert.False(view.Required);
        Assert.Equal(1, view.Licenses);
        Assert.Equal(1, view.LicensesSent);
        var made = Assert.Single(await setup.AuditAsync("cloud.free-license-declaration.changed"));
        Assert.Contains($"not stated → person-project (licence terms {terms})", made.Details!, StringComparison.Ordinal);
        Assert.Contains("feature:commerce.free-license-declaration.person-project", Usage(setup).Keys);
        Assert.Contains($"declaration: person-project (licence terms {terms})",
            (await setup.AuditAsync("cloud.free-plugin-license.requested"))[^1].Details!, StringComparison.Ordinal);

        // The same statement again changes nothing (no audit).
        await DeclareAsync(setup, "person-project");
        Assert.Single(await setup.AuditAsync("cloud.free-license-declaration.changed"));

        // Changed on the ContextIndex Cloud page: audited old → new; the next pass requests the licence again with it before it is due.
        view = await DeclareAsync(setup, "Organisation");
        Assert.Equal("organisation", view.Use);
        Assert.Equal(0, view.LicensesSent);
        var changed = (await setup.AuditAsync("cloud.free-license-declaration.changed"))[^1];
        Assert.Contains($"person-project (licence terms {terms}) → organisation (licence terms {terms})", changed.Details!, StringComparison.Ordinal);
        Assert.Contains("feature:commerce.free-license-declaration.changed", Usage(setup).Keys);
        setup.Time.Now = setup.Time.Now.AddHours(1);
        Assert.Equal(1, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).FreeRenewed);
        Assert.Equal("organisation", LastSentUse(setup));
        Assert.Equal("organisation", Assert.Single(setup.Cloud.Declarations).Value.Use);
        Assert.Contains($"declaration: person-project (licence terms {terms}) → organisation (licence terms {terms})",
            Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.renewed")).Details!, StringComparison.Ordinal);
        Assert.Equal(1, (await DeclarationAsync(setup)).LicensesSent);

        // Nothing changed: the next pass does not request it again before it is due; the regular renewal sends it again.
        setup.Time.Now = setup.Time.Now.AddHours(1);
        Assert.Equal(0, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).FreeRenewed);
        setup.Time.Now = setup.Time.Now.AddDays(8);
        Assert.Equal(1, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).FreeRenewed);
        Assert.Equal("organisation", LastSentUse(setup));
    }

    [Fact]
    public async Task Declaration_is_asked_again_for_new_licence_terms_new_licences_wait_for_it_renewals_keep_the_stored_one()
    {
        await using var setup = await CreateAsync(declared: false);
        await DeclareAsync(setup, "person-private");
        Assert.False((await DeclarationAsync(setup)).Required);
        await InstallAsync(setup);
        Assert.Equal("person-private", LastSentUse(setup));

        setup.Cloud.TermsVersion = "2026-12-beta.2";
        var view = await DeclarationAsync(setup);
        Assert.True(view.Required);
        Assert.Equal("2026-12-beta.2", view.CurrentTermsVersion);
        Assert.Equal("person-private", view.Use);

        // The renewal of the licence requested before goes on with the stored statement (the audit says it was made for older terms).
        setup.Time.Now = setup.Time.Now.AddDays(8);
        Assert.Equal(1, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).FreeRenewed);
        Assert.Equal("person-private", LastSentUse(setup));
        Assert.Contains("made for older licence terms; the current version is 2026-12-beta.2",
            Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.renewed")).Details!, StringComparison.Ordinal);
        Assert.Equal(PluginLicenseStates.Valid, (await setup.LicenseAsync(Id)).HostState);

        // A NEW free licence (here: the plugin installed again without its licence record) waits for the statement for the new terms: the
        // install says statement-required (the CLI and the upload dialog ask) and nothing is sent.
        await StoreAsync(setup, s => s with { FreeLicenses = new Dictionary<string, CloudFreeLicenseState>(StringComparer.Ordinal) });
        var calls = setup.Cloud.Calls.Count(c => c.Path == FreePluginPath);
        Assert.Equal(CloudService.StatementRequired, (await InstallAsync(setup)).FreeLicense);
        Assert.Contains("not requested; the free-licence statement was made for older licence terms (current: 2026-12-beta.2)",
            (await setup.AuditAsync("cloud.free-plugin-license.requested"))[^1].Details!, StringComparison.Ordinal);
        setup.Time.Now = setup.Time.Now.AddHours(2);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(calls, setup.Cloud.Calls.Count(c => c.Path == FreePluginPath));

        // An administrator's request needs it for the current licence terms.
        var refused = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.RequestFreePluginLicenseAsync(TestEnvironment.Admin, Id, null, Ct)));
        Assert.True(refused.Errors.ContainsKey("use"));
        Assert.Contains("made for older licence terms (current: 2026-12-beta.2)", (await setup.AuditAsync("cloud.free-plugin-license.requested"))[^1].Details!, StringComparison.Ordinal);
        Assert.Equal(calls, setup.Cloud.Calls.Count(c => c.Path == FreePluginPath));

        // Made again for the new terms: requested with it.
        view = await DeclareAsync(setup, "person-private", "2026-12-beta.2");
        Assert.False(view.Required);
        Assert.Equal("2026-12-beta.2", view.TermsVersion);
        await setup.RunAsync(s => s.RequestFreePluginLicenseAsync(TestEnvironment.Admin, Id, null, Ct));
        Assert.Equal(("person-private", (string?)"2026-12-beta.2"), Assert.Single(setup.Cloud.Declarations).Value);
    }

    [Fact]
    public async Task Declaration_offline_is_made_for_the_last_reported_terms_and_an_invalid_plugin_stores_nothing()
    {
        await using var setup = await CreateAsync(declared: false);
        await InstallAsync(setup);

        // The plugin id is checked before the statement is saved.
        var unknown = await Assert.ThrowsAsync<ValidationException>(() =>
            setup.RunAsync(s => s.RequestFreePluginLicenseAsync(TestEnvironment.Admin, "acme.not-installed", new CloudFreeLicenseDeclarationRequest("organisation"), Ct)));
        Assert.True(unknown.Errors.ContainsKey("pluginId"));
        Assert.Null((await DeclarationAsync(setup)).Use);
        Assert.Empty(await setup.AuditAsync("cloud.free-license-declaration.changed"));

        // Offline, without termsVersion: the version the cloud reported with the last free licence.
        await StoreAsync(setup, s => s with { DeclarationTermsVersionNow = "2026-12-beta.2" });
        setup.Cloud.Offline = true;
        var view = await DeclareAsync(setup, "organisation");
        Assert.Equal("2026-12-beta.2", view.TermsVersion);
        Assert.False(view.Required);
    }

    [Fact]
    public async Task Declaration_on_the_local_command_line_install_is_made_with_use_and_the_held_back_licence_is_requested()
    {
        await using var setup = await CreateAsync(declared: false);
        var file = Path.Combine(Path.GetTempPath(), "ci-statement-" + Guid.NewGuid().ToString("N") + ".cipkg");
        await File.WriteAllBytesAsync(file, Package(), Ct);
        try
        {
            // Without --use: stopped (exit code 2), nothing sent.
            Assert.Equal(2, await ContextIndex.Cli.PluginCommands.RunAsync(setup.Env.Services, new ContextIndex.Cli.ParsedCommand("plugins", ["install", file], [], null)));
            Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == FreePluginPath);
            // An invalid class is refused before anything is installed or sent.
            Assert.Equal(2, await ContextIndex.Cli.PluginCommands.RunAsync(setup.Env.Services,
                new ContextIndex.Cli.ParsedCommand("plugins", ["install", file], [("use", "company")], null)));
            Assert.Null((await DeclarationAsync(setup)).Use);

            // With --use (no server): the declaration is made, then the licence is requested with it.
            Assert.Equal(0, await ContextIndex.Cli.PluginCommands.RunAsync(setup.Env.Services,
                new ContextIndex.Cli.ParsedCommand("plugins", ["install", file], [("use", "person-project")], null)));
            Assert.Equal("person-project", LastSentUse(setup));
            Assert.Equal("person-project", (await DeclarationAsync(setup)).Use);
            Assert.Equal(PluginLicenseStates.Valid, (await setup.LicenseAsync(Id)).HostState);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Declaration_counts_the_kept_free_licences_that_carry_it()
    {
        await using var setup = await CreateAsync(declared: false);
        await InstallAsync(setup);
        await setup.RunAsync(s => s.RequestFreePluginLicenseAsync(TestEnvironment.Admin, Id, new CloudFreeLicenseDeclarationRequest("organisation"), Ct));
        var view = await DeclarationAsync(setup);
        Assert.Equal((1, 1), (view.Licenses, view.LicensesSent));

        // A licence of a plugin that became paid is not requested again: it is not counted.
        await StoreAsync(setup, s => s with
        {
            FreeLicenses = new Dictionary<string, CloudFreeLicenseState>(s.FreeLicenses.Select(f => KeyValuePair.Create(f.Key, f.Value with { BecamePaid = true })),
                StringComparer.Ordinal),
        });
        view = await DeclarationAsync(setup);
        Assert.Equal((0, 0), (view.Licenses, view.LicensesSent));
    }

    [Fact]
    public async Task Declaration_missing_after_beta5_renewals_go_on_as_not_stated_and_administrators_are_notified_once_per_terms_version()
    {
        var publisher = new CapturingPublisher();
        await using var setup = await CreateAsync(declared: false, configure: s => s.AddSingleton<INotificationPublisher>(publisher));
        // An installation of 0.9.0-beta.5: its free licence was requested before the declaration existed.
        await setup.DeclareStoredAsync();
        await InstallAsync(setup);
        await StoreAsync(setup, s => s with
        {
            FreeLicenseDeclaration = null,
            FreeLicenses = new Dictionary<string, CloudFreeLicenseState>(s.FreeLicenses.Select(f => KeyValuePair.Create(f.Key, f.Value with { DeclarationSent = null })),
                StringComparer.Ordinal),
        });
        setup.Cloud.Declarations.Clear();

        // The renewal goes on without the member; the cloud records "not stated".
        setup.Time.Now = setup.Time.Now.AddDays(8);
        Assert.Equal(1, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).FreeRenewed);
        Assert.Null(LastSentUse(setup));
        Assert.Equal("not-stated", Assert.Single(setup.Cloud.Declarations).Value.Use);
        Assert.Contains("declaration: not stated", Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.renewed")).Details!, StringComparison.Ordinal);

        // The administrators are told once (link to the declaration on the ContextIndex Cloud page) ...
        var type = NotificationCatalog.Find(NotificationEventTypes.FreeLicenseStatementMissing);
        Assert.NotNull(type);
        Assert.True(type.Commerce);
        Assert.True(type.AdministratorsOnly);
        var notification = Assert.Single(publisher.Events, e => e.Type == NotificationEventTypes.FreeLicenseStatementMissing);
        Assert.Equal(CloudService.StatementLink, notification.Link);
        Assert.Equal(NotificationSeverity.Warning, notification.Severity);
        Assert.Equal("1", notification.Arguments[0]);
        Assert.Contains("feature:commerce.free-license-declaration.notified", Usage(setup).Keys);
        setup.Time.Now = setup.Time.Now.AddHours(2);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Single(publisher.Events, e => e.Type == NotificationEventTypes.FreeLicenseStatementMissing);

        // ... and again for new licence terms; not while the declaration is made for the current terms.
        setup.Cloud.TermsVersion = "2026-12-beta.2";
        await StoreAsync(setup, s => s with { DeclarationTermsVersionNow = "2026-12-beta.2" });
        setup.Time.Now = setup.Time.Now.AddHours(2);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(2, publisher.Events.Count(e => e.Type == NotificationEventTypes.FreeLicenseStatementMissing));
        await DeclareAsync(setup, "person-private", "2026-12-beta.2");
        setup.Time.Now = setup.Time.Now.AddHours(2);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(2, publisher.Events.Count(e => e.Type == NotificationEventTypes.FreeLicenseStatementMissing));

        // A statement made for older licence terms (owner rule 2): notified once for the new version too.
        setup.Cloud.TermsVersion = "2027-01-beta.3";
        await StoreAsync(setup, s => s with { DeclarationTermsVersionNow = "2027-01-beta.3" });
        setup.Time.Now = setup.Time.Now.AddHours(2);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(3, publisher.Events.Count(e => e.Type == NotificationEventTypes.FreeLicenseStatementMissing));
        Assert.Equal("2027-01-beta.3", publisher.Events.Last(e => e.Type == NotificationEventTypes.FreeLicenseStatementMissing).Arguments[1]);
        setup.Time.Now = setup.Time.Now.AddHours(2);
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(3, publisher.Events.Count(e => e.Type == NotificationEventTypes.FreeLicenseStatementMissing));
    }

    [Fact]
    public async Task Declaration_is_required_and_sent_with_the_personal_licence_request_too()
    {
        await using var setup = await CreateAsync(declared: false);
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        var refused = await Assert.ThrowsAsync<ValidationException>(() =>
            setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId, new CloudFreeLicenseRequest(true, setup.Cloud.TermsVersion), Ct)));
        Assert.True(refused.Errors.ContainsKey("use"));
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == "/api/v1/free-licenses");
        Assert.False(Assert.Single(await setup.AuditAsync("cloud.free-license.requested")).Success);

        // use in the request makes the declaration for the licence terms shown.
        await setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId,
            new CloudFreeLicenseRequest(true, setup.Cloud.TermsVersion, Use: CloudFreeLicenseUses.Organisation), Ct));
        Assert.Equal("organisation", SentUse(Assert.Single(setup.Cloud.Calls, c => c.Path == "/api/v1/free-licenses")));
        Assert.Contains("declaration: organisation (licence terms",
            (await setup.AuditAsync("cloud.free-license.requested"))[^1].Details!, StringComparison.Ordinal);
        Assert.Equal(setup.Cloud.TermsVersion, (await DeclarationAsync(setup)).TermsVersion);
    }

    private static async Task StoreAsync(Setup setup, Func<CloudConnectionState, CloudConnectionState> change)
    {
        await using var scope = setup.Env.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CloudStateStore>()
            .UpdateConnectionAsync(scope.ServiceProvider.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>(), "test", change, Ct);
    }

    [Fact]
    public async Task Declaration_with_an_invalid_class_is_refused_and_without_the_cloud_nothing_is_asked()
    {
        await using (var setup = await CreateAsync())
        {
            var refused = await Assert.ThrowsAsync<ValidationException>(() => DeclareAsync(setup, "person"));
            Assert.True(refused.Errors.ContainsKey("use"));
            Assert.Empty(await setup.AuditAsync("cloud.free-license-declaration.changed"));
        }

        await using var off = await CreateAsync(enabled: false);
        Assert.Equal(CloudFreeLicenseDeclaration.Off, await DeclarationAsync(off));
    }

    [Fact]
    public void Declaration_classes_map_from_the_two_questions()
    {
        Assert.Equal(CloudFreeLicenseUses.PersonPrivate, CloudFreeLicenseUses.Of("person", "private"));
        Assert.Equal(CloudFreeLicenseUses.PersonProject, CloudFreeLicenseUses.Of("person", "project"));
        Assert.Equal(CloudFreeLicenseUses.Organisation, CloudFreeLicenseUses.Of("organisation", null));
        Assert.Null(CloudFreeLicenseUses.Of("person", null));
        Assert.Null(CloudFreeLicenseUses.Of(null, "private"));
        Assert.False(CloudFreeLicenseUses.IsValid("not-stated"));
    }
}
