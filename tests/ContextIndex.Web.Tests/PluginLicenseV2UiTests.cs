// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>The license panel with format-2 licenses: lifecycle states, customer and e-mail match, seats and the seat actions.</summary>
public sealed class PluginLicenseV2UiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    public PluginLicenseV2UiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static readonly PluginLicenseActivationInfo Online = new("licensing.example.test", false, false);

    private static PluginLicenseInfo License(string lifecycle, string? reported, bool customerMatched = true, PluginSeatInfo? seat = null, int days = 120,
        IReadOnlyList<PluginSeatAssignmentInfo>? assigned = null, PluginLicenseActivationInfo? activation = null, PluginLicenseHardwareInfo? hardware = null)
    {
        var expires = DateTimeOffset.UtcNow.AddDays(days);
        var status = reported is null ? null : new PluginLicenseStatus(reported, reported == PluginLicenseStates.Valid ? "Licensed." : "Reason given by the plugin.",
            DateTimeOffset.UtcNow, "LIC-2", "Example GmbH", expires, expires.AddDays(7), seat is null ? null : "6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab", ["export"]);
        var account = new PluginLicenseAccountInfo("local", LicenseEmailRules.AnyAdministrator, "buyer@example.com", customerMatched, customerMatched ? "Bea Buyer" : null,
            customerMatched ? "Matches the administrator account Bea Buyer." : "No account of this installation has this e-mail address.",
            [new PluginSeatEmailInfo("dev@example.com", false, null, "No account of this installation has this e-mail address.")]);
        var seats = new PluginLicenseSeatsInfo(3, LicenseSeatKinds.Installation, "6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab", "0123456789abcdef0123456789abcdef", seat,
            assigned ?? [new PluginSeatAssignmentInfo(1, "buyer@example.com", "6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab", true, false, false, DateTimeOffset.UtcNow)],
            [new PluginSeatCertificateInfo("SEAT-1", 2, "dev@example.com", "11111111-2222-3333-4444-555555555555", null, "file", DateTimeOffset.UtcNow, "admin", null, null, null, null,
                "trusted", true)],
            [], [new PluginSeatReceiptInfo("RCPT-1", 3, "certificate", DateTimeOffset.UtcNow, "admin")]);
        var details = new PluginLicenseDetails(new LicenseCustomer("buyer@example.com", "Bea Buyer", "Example GmbH"), ["acme.lines", "acme.tables"], "Professional", "LIC-1", "LIC-1",
            DateTimeOffset.UtcNow.AddDays(-1), null, 7, "https://licensing.example.test/", new string('a', 64), seats, account, activation ?? Online,
            hardware ?? new PluginLicenseHardwareInfo(2, ["disk-serial", "os-machine-id", "system-board"], false, false, seat is null ? null : 3, seat is null ? null : 3, false, null));
        return new PluginLicenseInfo(true, true, "license.cilic", new string('b', 64), DateTimeOffset.UtcNow, "admin", "LIC-2", "Example GmbH", expires, null, ["export"], "trusted",
            status, lifecycle, days, 30, 2, details, reported, null);
    }

    [Fact]
    public void A_license_that_expires_soon_warns_and_offers_renewal_without_reinstalling()
    {
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "acme.lines")
            .Add(c => c.License, License(PluginLicenseLifecycle.ExpiringSoon, PluginLicenseStates.Valid, seat: new PluginSeatInfo(1, "buyer@example.com", "license", null, null), days: 5)));
        Assert.Equal("Expiring soon", Dom.One(cut, "[data-testid=plugin-license-state]").TextContent.Trim());
        Assert.Contains("expires in 5 day(s)", Dom.One(cut, "[data-testid=plugin-license-expiring]").TextContent, StringComparison.Ordinal);
        Assert.Contains("the plugin keeps running and does not have to be reinstalled", cut.Markup, StringComparison.Ordinal);
        Assert.NotNull(Dom.One(cut, "[data-ui-id='admin.plugins.assemblies.card.license.paste']"));
        Assert.Contains("Seat 1 active here (assigned in the license)", Dom.One(cut, "[data-testid=plugin-seat-state]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Professional", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("acme.tables", cut.Markup, StringComparison.Ordinal);
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-seat-deactivate]"));
        Assert.NotNull(Dom.One(cut, "[data-ui-id='admin.plugins.assemblies.card.license.seats.receipt']"));
    }

    [Fact]
    public void An_e_mail_mismatch_and_a_missing_seat_are_shown_with_their_reason_and_the_seat_actions()
    {
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "acme.lines")
            .Add(c => c.License, License(PluginLicenseStates.EmailMismatch, PluginLicenseStates.EmailMismatch, customerMatched: false,
                assigned: [new PluginSeatAssignmentInfo(2, "dev@example.com", null, false, true, false, DateTimeOffset.UtcNow)])));
        Assert.Equal("E-mail mismatch", Dom.One(cut, "[data-testid=plugin-license-state]").TextContent.Trim());
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-license-email-mismatch]"));
        Assert.Contains("No account of this installation has this e-mail address.", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("Seat not activated", Dom.One(cut, "[data-testid=plugin-seat-state]").TextContent.Trim());
        Assert.Contains("Seat e-mail dev@example.com:", Dom.One(cut, "[data-testid=plugin-seat-email-mismatch]").TextContent, StringComparison.Ordinal);
        // Online activation (the default): the reserved seat is claimed online, no offline files, and a red warning says that it needs the internet.
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-seat-claim-online]"));
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-seat-request]"));
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-seat-claim]"));
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-seat-import]"));
        Assert.Contains("requires an internet connection for activation; reserved seats can only be claimed online",
            Dom.One(cut, "[data-testid=plugin-license-internet-required]").TextContent, StringComparison.Ordinal);
        Assert.Contains("2 of the bound components must match", Dom.One(cut, "[data-testid=plugin-seat-hardware]").TextContent, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-seat-deactivate]"));
        Assert.Contains("Licensed functions are disabled", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Offline_activation_by_arrangement_shows_the_offline_files_and_no_internet_warning()
    {
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "acme.lines")
            .Add(c => c.License, License(PluginLicenseStates.SeatNotActivated, PluginLicenseStates.SeatNotActivated,
                assigned: [new PluginSeatAssignmentInfo(2, "dev@example.com", null, false, true, false, DateTimeOffset.UtcNow)],
                activation: new PluginLicenseActivationInfo("licensing.example.test", true, true))));
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-seat-claim]"));
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-seat-import]"));
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-license-internet-required]"));
    }

    [Fact]
    public void A_seat_bound_to_other_hardware_offers_the_online_transfer()
    {
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "acme.lines")
            .Add(c => c.License, License(PluginLicenseStates.HardwareChanged, PluginLicenseStates.HardwareChanged,
                hardware: new PluginLicenseHardwareInfo(2, ["disk-serial", "instance-key", "system-board"], true, false, 1, 3, true, 1))));
        Assert.Equal("Hardware changed", Dom.One(cut, "[data-testid=plugin-license-state]").TextContent.Trim());
        Assert.Equal("Hardware changed", Dom.One(cut, "[data-testid=plugin-seat-state]").TextContent.Trim());
        Assert.Contains("Seat 1 of this installation is bound to other hardware: 1 of 3 components match, 2 needed",
            Dom.One(cut, "[data-testid=plugin-seat-hardware-changed]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(Dom.One(cut, "[data-ui-id='admin.plugins.assemblies.card.license.seats.transfer']"));
        Assert.Contains("container", Dom.One(cut, "[data-testid=plugin-seat-hardware]").TextContent, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-seat-request]"));
    }

    [Fact]
    public void Without_licenses_the_table_shows_the_empty_state_and_the_settings_are_a_section_of_their_own()
    {
        var cut = context.Render<PluginLicensesSection>(p => p.Add(c => c.Licenses, []));
        // The empty state is the shared EmptyState in the table's empty row (like the other admin tables), not a bare paragraph.
        var empty = Dom.One(cut, "[data-testid=plugin-licenses-empty]");
        Assert.Contains("ci-empty", empty.ClassList);
        Assert.NotNull(empty.Closest(".ci-table-empty-row"));
        Assert.Equal("No plugin license is installed.", empty.TextContent.Trim());
        // The settings have their own padded section. Save appears after editing a field.
        var settings = Dom.One(cut, "[data-ui-id='admin.plugins.licenses.settings']");
        Assert.Equal("SECTION", settings.TagName);
        Assert.DoesNotContain("ci-section-flush", settings.ClassList);
        Assert.Null(settings.ParentElement?.Closest("[data-ui-id='admin.plugins.licenses']"));
        Assert.Equal("License settings", settings.QuerySelector(".ci-section-title")!.TextContent.Trim());
        Assert.NotNull(settings.QuerySelector(".ci-form-grid [data-ui-id='admin.plugins.licenses.settings.warning-days']"));
        Assert.Null(settings.QuerySelector("[data-ui-id='admin.plugins.licenses.settings.save']"));
        var bar = cut.FindComponent<SettingsSaveBar>().Instance;
        Assert.Equal("admin.plugins.licenses.settings.save", bar.SaveId);
        Assert.True(bar.Save.HasDelegate);
        // The section description is the Section's own (muted, small) description line.
        Assert.Contains("Licenses are checked offline", Dom.One(cut, "[data-ui-id='admin.plugins.licenses'] .ci-section-desc").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_licenses_section_lists_every_license_with_state_expiry_and_seat()
    {
        var entries = new List<PluginLicenseEntry>
        {
            new("acme.lines", License(PluginLicenseLifecycle.ExpiringSoon, PluginLicenseStates.Valid, seat: new PluginSeatInfo(1, "buyer@example.com", "license", null, null), days: 5)),
        };
        var cut = context.Render<PluginLicensesSection>(p => p.Add(c => c.Licenses, entries));
        Assert.NotNull(Dom.One(cut, "[data-ui-id='admin.plugins.licenses.table']"));
        Assert.Equal("Expiring soon", Dom.One(cut, "[data-testid=plugin-licenses-state]").TextContent.Trim());
        Assert.Contains("5 day(s) left", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Seat 1 active here (assigned in the license)", cut.Markup, StringComparison.Ordinal);
        Assert.False(cut.FindComponent<SettingsSaveBar>().Instance.Dirty);
        Assert.Empty(Dom.All(cut, "[data-ui-id='admin.plugins.licenses.settings.save']"));
    }

    [Theory]
    [InlineData("ar", "المقاعد")]
    [InlineData("de", "Plätze")]
    [InlineData("fr", "Postes")]
    public void The_seats_are_localized(string culture, string title)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "acme.lines")
            .Add(c => c.License, License(PluginLicenseStates.SeatNotActivated, PluginLicenseStates.SeatNotActivated)));
        Assert.Contains(title, Dom.One(cut, "[data-testid=plugin-license-seats]").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("PluginSeat", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("PluginActivation", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("requires an internet connection", Dom.One(cut, "[data-testid=plugin-license-internet-required]").TextContent, StringComparison.Ordinal);
    }
}
