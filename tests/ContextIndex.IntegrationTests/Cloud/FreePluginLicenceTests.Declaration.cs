// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Core.Usage;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Modules.Projects;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Cloud.CloudServiceTests;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// The free-licence declaration (owner decisions 2026-12-12, card hO6yXA): who uses ContextIndex (a private person for private purposes or for a
/// project, or a company or organisation). It is only recorded: requests without it are never refused and the cloud records them as not stated;
/// once made it is sent with every free licence request (renewals included), a change is audited old → new and the licences are requested
/// again with it; it is asked again when the licence terms change; the usage statistics count the classes only.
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
    public async Task Declaration_missing_the_free_licence_is_requested_as_usual_and_recorded_as_not_stated()
    {
        await using var setup = await CreateAsync();
        var view = await DeclarationAsync(setup);
        Assert.True(view.Enabled);
        Assert.Null(view.Use);
        Assert.True(view.Required);

        // The automatic request after the install: never refused, sent without the member (like 0.9.0-beta.5), the cloud records "not stated".
        await InstallAsync(setup);
        Assert.Null(SentUse(Assert.Single(setup.Cloud.Calls, c => c.Path == FreePluginPath)));
        Assert.Equal("not-stated", Assert.Single(setup.Cloud.Declarations).Value.Use);
        var audit = Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.requested"));
        Assert.True(audit.Success);
        Assert.Contains("declaration: not stated", audit.Details!, StringComparison.Ordinal);
        Assert.Contains("feature:commerce.free-license-declaration.not-stated", Usage(setup).Keys);

        // Through the HTTP API or the CLI without use: requested as well.
        var result = await setup.RunAsync(s => s.RequestFreePluginLicenseAsync(TestEnvironment.Admin, Id, null, Ct));
        Assert.NotNull(result.LicenseId);
        Assert.Null(LastSentUse(setup));
        Assert.Empty(await setup.AuditAsync("cloud.free-license-declaration.changed"));
        Assert.True((await DeclarationAsync(setup)).Required);
    }

    [Fact]
    public async Task Declaration_is_stored_once_sent_with_every_request_and_a_change_is_audited_and_sent_again()
    {
        await using var setup = await CreateAsync();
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
        Assert.Contains($"declaration: not stated → person-project (licence terms {terms})",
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
    public async Task Declaration_is_asked_again_for_new_licence_terms_without_stopping_any_free_licence()
    {
        await using var setup = await CreateAsync();
        await DeclareAsync(setup, "person-private");
        Assert.False((await DeclarationAsync(setup)).Required);

        setup.Cloud.TermsVersion = "2026-12-beta.2";
        var view = await DeclarationAsync(setup);
        Assert.True(view.Required);
        Assert.Equal("2026-12-beta.2", view.CurrentTermsVersion);
        Assert.Equal("person-private", view.Use);

        // Still requested, with the old statement, until it is made again.
        await InstallAsync(setup);
        Assert.Equal("person-private", LastSentUse(setup));
        Assert.Contains("made for older licence terms; the current version is 2026-12-beta.2",
            Assert.Single(await setup.AuditAsync("cloud.free-plugin-license.requested")).Details!, StringComparison.Ordinal);
        Assert.Equal(PluginLicenseStates.Valid, (await setup.LicenseAsync(Id)).HostState);

        view = await DeclareAsync(setup, "person-private", "2026-12-beta.2");
        Assert.False(view.Required);
        Assert.Equal("2026-12-beta.2", view.TermsVersion);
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
    public async Task Declaration_is_sent_with_the_personal_licence_request_too()
    {
        await using var setup = await CreateAsync();
        await DeclareAsync(setup, "organisation");
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await setup.RunAsync(s => s.RequestFreeLicenseAsync(TestEnvironment.Admin, PluginId, new CloudFreeLicenseRequest(true, setup.Cloud.TermsVersion), Ct));
        Assert.Equal("organisation", SentUse(Assert.Single(setup.Cloud.Calls, c => c.Path == "/api/v1/free-licenses")));
        Assert.Contains("declaration: organisation (licence terms",
            Assert.Single(await setup.AuditAsync("cloud.free-license.requested")).Details!, StringComparison.Ordinal);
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
