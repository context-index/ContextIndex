// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Web.Components.UI;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The ContextIndex Cloud in the UI: with the release switch off the section renders nothing (the page looks as before); the licence panel shows
/// the non-commercial confirmation, the user seats and the automatic renewal of cloud licences only when the licence has them.
/// </summary>
public sealed class CloudUiTests : IAsyncDisposable, ICloudOverviewReader
{
    private readonly BunitContext context = TestHost.Create();
    private readonly ContextIndexOptions options = new();

    private CloudOverview overview = CloudOverview.Disabled("test") with { Enabled = true };
    private int overviewReads;

    Task<CloudOverview> ICloudOverviewReader.GetAsync(AccessScope scope, bool refresh, CancellationToken cancellationToken)
    {
        Assert.True(scope.IsAdministrator);
        Assert.False(refresh);
        this.overviewReads++;
        return Task.FromResult(this.overview);
    }

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    public CloudUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton(options);
        context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    [Fact]
    public void With_the_release_switch_off_the_cloud_section_renders_nothing()
    {
        Assert.False(options.Commerce.Enabled);
        var cut = context.Render<PluginCloudSection>();
        Assert.Equal("", cut.Markup.Trim());
    }

    private IRenderedComponent<UserMenu> RenderMenu(bool administrator, bool enabled)
    {
        var authorization = this.context.AddAuthorization();
        authorization.SetAuthorized("alice");
        if (administrator) authorization.SetRoles(Roles.Administrator);
        this.context.Services.AddSingleton<ICloudOverviewReader>(this);
        this.context.Services.AddSingleton<FeatureUsageCounters>();
        return this.context.Render<UserMenu>(p => p.Add(c => c.UserName, "alice").Add(c => c.CloudEnabled, enabled));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void The_hidden_cloud_entry_does_not_read_account_state(bool administrator, bool enabled)
    {
        var menu = RenderMenu(administrator, enabled);
        Dom.One(menu, "[data-testid=user-menu]").Click();
        Assert.Empty(Dom.All(menu, "[data-ui-id='user-menu.cloud']"));
        Assert.Equal(0, this.overviewReads);
    }

    [Theory]
    [InlineData("en", "Not linked", "Linking pending", "Linked to owner@example.org")]
    [InlineData("ar", "غير مرتبط", "الربط قيد الانتظار", "مرتبط بـ \u2066owner@example.org\u2069")]
    public void The_cloud_entry_reads_each_state_on_open_and_counts_only_activation(
        string language, string unlinked, string pending, string linked)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var menu = RenderMenu(administrator: true, enabled: true);
        var usage = this.context.Services.GetRequiredService<FeatureUsageCounters>();
        const string trigger = "[data-testid=user-menu]";
        const string item = "[data-ui-id='user-menu.cloud']";
        Assert.Equal(0, this.overviewReads);

        void OpenAndCheck(string state, int reads)
        {
            Dom.One(menu, trigger).Click();
            menu.WaitForAssertion(() => Assert.Equal(state, Dom.One(menu, item + " .ci-menu-item-desc").TextContent));
            Assert.Equal("/admin/plugins/store#plugin-cloud", Dom.One(menu, item).GetAttribute("href"));
            Assert.Contains("ContextIndex Cloud", Dom.One(menu, item).TextContent, StringComparison.Ordinal);
            menu.Render();
            Assert.Equal(reads, this.overviewReads);
        }

        OpenAndCheck(unlinked, 1);
        Dom.One(menu, trigger).Click();
        this.overview = this.overview with { PendingLink = new CloudPendingLink("code", "/", null, DateTimeOffset.UtcNow.AddMinutes(5),
            5, DateTimeOffset.UtcNow, "alice") };
        OpenAndCheck(pending, 2);
        Dom.One(menu, trigger).Click();
        this.overview = this.overview with { Linked = true, AccountEmail = "owner@example.org", PendingLink = null };
        OpenAndCheck(linked, 3);
        Assert.Empty(usage.Snapshot());
        Dom.One(menu, item).Click();
        Assert.Equal(1, usage.Snapshot()["feature:user-menu.cloud.opened"]);
    }

    private static PluginLicenseInfo License(LicenseNonCommercial? nonCommercial, int? userSeats, bool autoRenewed)
    {
        var expires = DateTimeOffset.UtcNow.AddDays(20);
        var account = new PluginLicenseAccountInfo("cloud", LicenseEmailRules.AnyAdministrator, "installation-1@personal.contextindex.invalid", true, "this installation",
            "A free Personal licence issued to this installation without an account.", []);
        var seats = new PluginLicenseSeatsInfo(1, LicenseSeatKinds.Installation, "6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab", "0123456789abcdef0123456789abcdef",
            new PluginSeatInfo(1, "admin@example.org", "certificate", "CERT-1", DateTimeOffset.UtcNow), [], [], [], []);
        var details = new PluginLicenseDetails(new LicenseCustomer("installation-1@personal.contextindex.invalid"), ["contextindex.npu-acceleration"],
            nonCommercial is null ? LicenseEditions.Business : LicenseEditions.Personal, "SUB-1", null, DateTimeOffset.UtcNow.AddDays(-10), null, 0,
            "https://account.contextindex.ch/license", new string('a', 64), seats, account, new PluginLicenseActivationInfo("account.contextindex.ch", false, false), null,
            nonCommercial, userSeats, autoRenewed);
        return new PluginLicenseInfo(true, false, "personal.cilic", new string('b', 64), DateTimeOffset.UtcNow, "system", "LIC-1", "ContextIndex Personal", expires, null, [],
            "trusted", null, PluginLicenseStates.Valid, 20, 7, 2, details, PluginLicenseStates.Valid, "Valid.");
    }

    [Fact]
    public void A_free_personal_licence_shows_its_non_commercial_confirmation_and_that_it_needs_the_internet_now_and_then()
    {
        var confirmed = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "contextindex.npu-acceleration")
            .Add(c => c.License, License(new LicenseNonCommercial(confirmed, "2026-11", confirmed.AddYears(1)), null, autoRenewed: true)));
        var nonCommercial = Dom.One(cut, "[data-ui-id='admin.plugins.assemblies.card.license.non-commercial']").TextContent;
        Assert.Contains("Non-commercial use only", nonCommercial, StringComparison.Ordinal);
        Assert.Contains("licence terms 2026-11", nonCommercial, StringComparison.Ordinal);
        var renewal = Dom.One(cut, "[data-testid=plugin-license-auto-renewal]").TextContent;
        Assert.Contains("renewed automatically every 30 days while this server is online", renewal, StringComparison.Ordinal);
        Assert.Contains("its data stays", renewal, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-ui-id='admin.plugins.assemblies.card.license.user-seats']"));
        Assert.Contains("Matches the account this installation", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void A_business_licence_shows_its_user_seats_and_the_grace_after_the_expiry()
    {
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "contextindex.npu-acceleration").Add(c => c.License, License(null, 5, autoRenewed: true)));
        Assert.Equal("Userseats5", Dom.One(cut, "[data-ui-id='admin.plugins.assemblies.card.license.user-seats']").TextContent.Replace("\n", "").Replace(" ", ""));
        Assert.Contains("plus the grace period", Dom.One(cut, "[data-testid=plugin-license-auto-renewal]").TextContent, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-ui-id='admin.plugins.assemblies.card.license.non-commercial']"));
    }

    [Fact]
    public void A_licence_without_the_new_members_looks_as_before()
    {
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "contextindex.npu-acceleration").Add(c => c.License, License(null, null, autoRenewed: false)));
        Assert.Empty(Dom.All(cut, "[data-ui-id='admin.plugins.assemblies.card.license.non-commercial']"));
        Assert.Empty(Dom.All(cut, "[data-ui-id='admin.plugins.assemblies.card.license.user-seats']"));
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-license-auto-renewal]"));
    }

    [Fact]
    public async Task The_free_licence_declaration_asks_the_purpose_only_for_a_person_and_reports_the_class()
    {
        string? reported = "unset";
        var cut = context.Render<FreeLicenseDeclarationFields>(p => p.Add(c => c.UiId, "test.declaration")
            .Add(c => c.UseChanged, (string? use) => reported = use));
        Assert.Single(cut.FindAll("fieldset"));
        Assert.Equal(["person", "organisation"], cut.FindAll("input[data-ui-id='test.declaration.who']").Select(i => i.GetAttribute("data-ui-key")));

        // A person: the purpose is asked (required, so not answered yet = no class), then the class of both answers.
        await cut.Find("input[data-ui-key='person']").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "on" });
        Assert.Null(reported);
        Assert.Equal(2, cut.FindAll("fieldset").Count);
        await cut.Find("input[data-ui-id='test.declaration.purpose'][data-ui-key='project']").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "on" });
        Assert.Equal(CloudFreeLicenseUses.PersonProject, reported);

        // A company or organisation: no purpose question.
        await cut.Find("input[data-ui-key='organisation']").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "on" });
        Assert.Equal(CloudFreeLicenseUses.Organisation, reported);
        Assert.Single(cut.FindAll("fieldset"));
    }

    [Fact]
    public void The_free_licence_declaration_shows_the_stored_answer()
    {
        var cut = context.Render<FreeLicenseDeclarationFields>(p => p.Add(c => c.UiId, "test.declaration").Add(c => c.Use, CloudFreeLicenseUses.PersonPrivate));
        Assert.True(cut.Find("input[data-ui-key='person']").HasAttribute("checked"));
        Assert.True(cut.Find("input[data-ui-key='private']").HasAttribute("checked"));
        Assert.False(cut.Find("input[data-ui-key='project']").HasAttribute("checked"));
    }

    /// <summary>The declaration and the free-plugin licence request as the dialogs see them.</summary>
    private sealed class Declarations(bool required) : ICloudFreeLicenseDeclarations
    {
        public List<string> Calls { get; } = [];

        public Task<CloudFreeLicenseDeclaration> GetFreeLicenseDeclarationAsync(AccessScope scope, CancellationToken cancellationToken) =>
            Task.FromResult(new CloudFreeLicenseDeclaration(true, required ? null : CloudFreeLicenseUses.Organisation, "2026-11", null, null, "2026-11", required, 0, 0));

        public Task<CloudFreeLicenseDeclaration> SetFreeLicenseDeclarationAsync(AccessScope scope, CloudFreeLicenseDeclarationRequest request, CancellationToken cancellationToken)
        {
            Calls.Add($"set {request.Use} {request.TermsVersion}");
            required = false;
            return GetFreeLicenseDeclarationAsync(scope, cancellationToken);
        }

        public Task<CloudLicenseResult> RequestFreePluginLicenseAsync(AccessScope scope, string pluginId, CloudFreeLicenseDeclarationRequest? declaration,
            CancellationToken cancellationToken)
        {
            Calls.Add($"request {pluginId} {declaration?.Use ?? "-"}");
            return Task.FromResult(new CloudLicenseResult(pluginId, "LIC-F", "sub_1", "Free", null, null, false, "activated",
                new PluginLicenseInfo(true, true, null, null, null, null, null, null, null, null, [], null, null)));
        }
    }

    [Fact]
    public async Task An_upload_whose_free_licence_was_held_back_asks_the_declaration_then_requests_the_licence()
    {
        var declarations = new Declarations(required: true);
        context.Services.AddSingleton<ICloudFreeLicenseDeclarations>(declarations);
        context.Services.AddSingleton<FeatureUsageCounters>();
        var requested = false;
        var cut = context.Render<FreeLicenseStatementPrompt>(p => p.Add(c => c.PluginId, "acme.free").Add(c => c.UiId, "admin.plugins.install.free-license-statement")
            .Add(c => c.OnRequested, () => requested = true));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[data-ui-id='admin.plugins.install.free-license-statement.declaration.who']")));
        Assert.Contains("The free licence of acme.free was not requested yet", cut.Markup, StringComparison.Ordinal);
        var button = cut.Find("[data-testid=free-license-statement-request]");
        Assert.True(button.HasAttribute("disabled"));

        await cut.Find("input[data-ui-key='organisation']").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "on" });
        Assert.False(cut.Find("[data-testid=free-license-statement-request]").HasAttribute("disabled"));
        await cut.Find("[data-testid=free-license-statement-request]").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        cut.WaitForAssertion(() => Assert.True(requested));
        Assert.Equal(["set organisation 2026-11", "request acme.free -"], declarations.Calls);
    }

    [Fact]
    public void The_declaration_gate_asks_nothing_when_the_statement_is_made_for_the_current_terms()
    {
        context.Services.AddSingleton<ICloudFreeLicenseDeclarations>(new Declarations(required: false));
        var cut = context.Render<FreeLicenseDeclarationGate>(p => p.Add(c => c.UiId, "test.gate"));
        cut.WaitForAssertion(() => Assert.True(cut.Instance.Ready));
        Assert.Empty(cut.FindAll("[data-testid=free-license-declaration-gate]"));
    }

    [Fact]
    public void The_free_personal_licence_dialog_shows_a_refusal_for_want_of_the_declaration()
    {
        Assert.Contains("use", PluginCloudSection.FreeLicenseErrorFields);
    }
}
