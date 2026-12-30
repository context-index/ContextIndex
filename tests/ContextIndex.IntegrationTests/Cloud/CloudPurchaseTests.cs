// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json.Nodes;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Tests.Shared;
using static ContextIndex.IntegrationTests.Cloud.CloudServiceTests;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// In-app purchases and the licence-key recovery against the fake cloud: accounts mode needs a link first, Business is the default and
/// Professional has one seat, user seats are required for plugins licensed per device and per user, the confirmed e-mail prefills Checkout,
/// the "device already licensed" warning, polling until paid (licences installed, the licence key shown until dismissed, never audited in
/// clear) and linking a reinstalled server again with the licence key.
/// </summary>
public sealed class CloudPurchaseTests
{
    private const string TeamPlugin = "contextindex.team-insights";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Setup> ForSaleAsync(TestDatabase database = TestDatabase.Sqlite)
    {
        var setup = await CreateAsync(database, attested: true);
        setup.Cloud.SalesOpen = true;
        setup.Cloud.Plugins[0] = setup.Cloud.Plugins[0] with { ForSale = true };
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin(TeamPlugin, "Team insights", Personal: false, Audience: "business", ForSale: true, Licensing: "device+users"));
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        return setup;
    }

    private static CloudPurchaseRequest Business(int seats = 2, int? users = null) => new("Business", seats, users, null, Admin, true);

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_purchase_needs_a_link_opens_checkout_polls_until_paid_and_installs_the_licence(TestDatabase database)
    {
        await using var setup = await ForSaleAsync(database);
        var store = await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct));
        var item = store.Plugins.Single(p => p.Id == PluginId);
        Assert.True(item.ForSale);
        Assert.Equal(["Professional", "Business"], item.Prices.Select(p => p.Edition));
        Assert.Equal("price_biz_" + PluginId, item.Prices[1].PlanId);
        Assert.Equal(1900, item.Prices[1].Amounts["chf"]);
        Assert.Equal(2100, item.Prices[1].Amounts["usd"]);

        // Accounts mode: not linked → link first (no request to the purchase endpoint).
        var overview = await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, true, Ct));
        Assert.True(overview.PurchaseNeedsLink);
        Assert.Equal(Admin, overview.SuggestedEmail);
        var refused = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, Business(), Ct)));
        Assert.Contains("link this installation", refused.Errors["cloud"][0], StringComparison.Ordinal);
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == "/api/v1/purchases");

        // The e-mail must be confirmed.
        await LinkAsync(setup);
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, Business() with { EmailConfirmed = false }, Ct)));

        var started = await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, Business(3) with { Currency = "usd" }, Ct));
        Assert.False(started.Completed);
        Assert.StartsWith("https://checkout.example.test/", started.Pending!.CheckoutUrl, StringComparison.Ordinal);
        Assert.Equal(("Business", 3, "usd"), (started.Pending.Edition, started.Pending.Seats, started.Pending.Currency));
        Assert.False(started.Pending.DeviceAlreadyLicensed);
        var call = JsonNode.Parse(setup.Cloud.Calls.Last(c => c.Path == "/api/v1/purchases").Text)!;
        Assert.Equal("price_biz_" + PluginId, call["planId"]!.GetValue<string>());
        Assert.Equal(3, call["seats"]!.GetValue<int>());
        Assert.Equal(Admin, call["email"]!.GetValue<string>());
        Assert.Equal("usd", call["currency"]!.GetValue<string>());
        Assert.NotNull(call["device"]);
        Assert.NotNull(call["instanceId"]);
        var startedAudit = Assert.Single(await setup.AuditAsync("cloud.purchase.started"));
        Assert.Contains("Business of " + PluginId + ": 3 device seat(s)", startedAudit.Details, StringComparison.Ordinal);
        Assert.DoesNotContain(setup.Cloud.Purchases[0].PollToken, await setup.SettingAsync(CloudStateStore.ConnectionKey), StringComparison.Ordinal);

        // Waiting for the payment, then paid: the licence is installed, the key shown once and kept until dismissed (never audited in clear).
        setup.Time.Now += TimeSpan.FromSeconds(2);
        Assert.False((await setup.RunAsync(s => s.PollPurchaseAsync(TestEnvironment.Admin, Ct))).Completed);
        var key = setup.Cloud.CompletePurchase();
        setup.Time.Now += TimeSpan.FromSeconds(2);
        var paid = await setup.RunAsync(s => s.PollPurchaseAsync(TestEnvironment.Admin, Ct));
        AssertReleaseEnvelope(setup, "/api/v1/purchases");
        AssertReleaseEnvelope(setup, "/api/v1/purchases/token");
        Assert.True(paid.Completed);
        Assert.Equal(key, paid.LicenceKey);
        Assert.Equal(1, paid.Licenses!.Installed);
        Assert.Null(paid.Overview.PendingPurchase);
        Assert.Equal(key, paid.Overview.CompletedPurchase!.LicenceKey);
        var license = await setup.LicenseAsync();
        Assert.Equal((LicenseEditions.Business, 3), (license.Details!.Edition, license.Details.Seats.Count));
        Assert.NotNull(license.Details.Seats.ThisSeat);
        var completed = Assert.Single(await setup.AuditAsync("cloud.purchase.completed"));
        Assert.True(completed.Success);
        Assert.Contains("licence key ****-" + key[^4..], completed.Details, StringComparison.Ordinal);
        Assert.DoesNotContain(key, completed.Details, StringComparison.Ordinal);
        Assert.DoesNotContain(key, await setup.SettingAsync(CloudStateStore.ConnectionKey), StringComparison.Ordinal);

        var cleared = await setup.RunAsync(s => s.ClearPurchaseAsync(TestEnvironment.Admin, Ct));
        Assert.Null(cleared.CompletedPurchase);
        Assert.DoesNotContain(key, Assert.Single(await setup.AuditAsync("cloud.purchase.cleared")).Details, StringComparison.Ordinal);

        // A second purchase of the plugin: this device already holds a seat (the new seat is for another device).
        var second = await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, Business(1), Ct));
        Assert.True(second.Pending!.DeviceAlreadyLicensed);
    }

    [Fact]
    public async Task Editions_seats_user_seats_and_currency_are_checked_against_the_catalog()
    {
        await using var setup = await ForSaleAsync();
        await LinkAsync(setup);
        // Professional: one seat whatever was asked.
        var professional = await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, new CloudPurchaseRequest("professional", 5, null, null, Admin, true), Ct));
        Assert.Equal(("Professional", 1), (professional.Pending!.Edition, professional.Pending.Seats));
        await setup.RunAsync(s => s.ClearPurchaseAsync(TestEnvironment.Admin, Ct));

        // Business-only plugin: no Professional; licensed per device and per user: the number of users is required.
        var noPro = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, TeamPlugin,
            new CloudPurchaseRequest("Professional", 1, 3, null, Admin, true), Ct)));
        Assert.True(noPro.Errors.ContainsKey("edition"));
        var noUsers = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, TeamPlugin, Business(), Ct)));
        Assert.True(noUsers.Errors.ContainsKey("userSeats"));
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, TeamPlugin, Business(101, 3), Ct)));
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, TeamPlugin, Business(2, 3) with { Currency = "eur" }, Ct)));
        var team = await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, TeamPlugin, Business(2, 8), Ct));
        Assert.Equal(8, team.Pending!.UserSeats);
        Assert.Equal(8, JsonNode.Parse(setup.Cloud.Calls.Last(c => c.Path == "/api/v1/purchases").Text)!["userSeats"]!.GetValue<int>());
        setup.Cloud.CompletePurchase();
        setup.Time.Now += TimeSpan.FromSeconds(2);
        await setup.RunAsync(s => s.PollPurchaseAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(8, (await setup.LicenseAsync(TeamPlugin)).Details!.UserSeats);

        // Sales closed by the cloud's remote switch.
        setup.Cloud.SalesOpen = false;
        await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, true, Ct));
        var closed = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, Business(), Ct)));
        Assert.Equal("Purchases are not available.", closed.Errors["pluginId"][0]);
    }

    [Fact]
    public async Task An_unpaid_checkout_ends_and_a_reinstalled_server_is_linked_again_with_the_licence_key()
    {
        await using var setup = await ForSaleAsync();
        await LinkAsync(setup);
        await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, Business(), Ct));
        setup.Time.Now += TimeSpan.FromDays(2);
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.PollPurchaseAsync(TestEnvironment.Admin, Ct)));
        Assert.False(Assert.Single(await setup.AuditAsync("cloud.purchase.completed")).Success);
        Assert.Null((await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, false, Ct))).PendingPurchase);

        await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, Business(), Ct));
        var key = setup.Cloud.CompletePurchase();
        setup.Cloud.Purchases[^1] = setup.Cloud.Purchases[^1] with { Consumed = true };
        await setup.RunAsync(s => s.ClearPurchaseAsync(TestEnvironment.Admin, Ct));
        await setup.RunAsync(s => s.UnlinkAsync(TestEnvironment.Admin, Ct));

        var wrong = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.RecoverAsync(TestEnvironment.Admin, new CloudRecoverRequest(key, "other@example.org"), Ct)));
        Assert.Equal("No licence matches this key and e-mail address.", wrong.Errors["licenceKey"][0]);
        var recovered = await setup.RunAsync(s => s.RecoverAsync(TestEnvironment.Admin, new CloudRecoverRequest(key, Admin), Ct));
        AssertReleaseEnvelope(setup, "/api/v1/instances/recover");
        Assert.True(recovered.Overview.Linked);
        Assert.Equal(Admin, recovered.Overview.AccountEmail);
        Assert.Equal(1, recovered.Licenses!.Installed);
        Assert.Equal(LicenseEditions.Business, (await setup.LicenseAsync()).Details!.Edition);
        var audits = await setup.AuditAsync("cloud.recovered");
        Assert.Equal([false, true], audits.Select(a => a.Success));
        Assert.All(audits, a => Assert.DoesNotContain(key, a.Details, StringComparison.Ordinal));
    }

    /// <summary>
    /// A server linked by licence-key recovery (or a fresh purchase token) never records which scopes the cloud granted (the recovery
    /// and purchase-token answers do not name any). Its maintenance pass must never report client agent devices or apply a queued action
    /// on the strength of that silence: "scope unknown" must read as "devices not granted", not "everything granted" (security review).
    /// </summary>
    [Fact]
    public async Task A_server_linked_by_recovery_without_a_known_scope_never_reports_or_applies_client_agent_devices()
    {
        await using var setup = await ForSaleAsync();
        await LinkAsync(setup);
        await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, Business(), Ct));
        var key = setup.Cloud.CompletePurchase();
        await setup.RunAsync(s => s.PollPurchaseAsync(TestEnvironment.Admin, Ct));
        await setup.RunAsync(s => s.UnlinkAsync(TestEnvironment.Admin, Ct));
        var recovered = await setup.RunAsync(s => s.RecoverAsync(TestEnvironment.Admin, new CloudRecoverRequest(key, Admin), Ct));
        Assert.True(recovered.Overview.Linked);
        Assert.Empty(recovered.Overview.Scopes); // no scope was ever recorded for this link

        setup.Cloud.PendingDeviceActions = [new { id = "act_1", deviceId = Guid.NewGuid(), action = "revoke" }];
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Empty(setup.Cloud.ReceivedDeviceReports);
        Assert.Empty(setup.Cloud.DeviceAckResults);
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path.StartsWith("/api/v1/instances/devices", StringComparison.Ordinal));
    }
}

/// <summary>
/// The paid subscriptions of the server: the grace period, the free device moves the cloud reported at activation, the 3-day refund window,
/// a refund request that is reviewed (the plugin keeps working) and one refunded at once with automatic refunds (the licence is removed).
/// </summary>
public sealed class CloudSubscriptionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Subscriptions_show_grace_free_moves_and_the_refund_window_and_refunds_are_reviewed()
    {
        await using var setup = await CreateAsync();
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await LinkAsync(setup);
        setup.Cloud.IssueAccountLicense(PluginId, LicenseEditions.Business, seats: 2, days: 30, userSeats: 4);
        setup.Cloud.IssueAccountLicense("contextindex.dark-mode", LicenseEditions.Professional, seats: 1, days: 30);
        await setup.RunAsync(s => s.SyncLicensesAsync(TestEnvironment.Admin, Ct));

        var list = await setup.RunAsync(s => s.GetSubscriptionsAsync(TestEnvironment.Admin, Ct));
        Assert.Equal((3, 7, 2), (list.RefundWindowDays, list.GraceDays, list.FreeMovesPerYear));
        var npu = list.Subscriptions.Single(s => s.PluginId == PluginId);
        Assert.Equal((LicenseEditions.Business, 2, (int?)4), (npu.Edition, npu.Seats, npu.UserSeats));
        Assert.Equal(npu.ExpiresAt!.Value.AddDays(7), npu.GraceEndsAt);
        Assert.False(npu.InGrace);
        Assert.Equal(2, npu.TransfersRemaining);
        Assert.NotNull(npu.RefundWindowEndsAt);
        Assert.True(npu.RefundAvailable);

        // Reviewed by the owner: pending, the plugin keeps working; a second request is refused.
        var after = await setup.RunAsync(s => s.RequestRefundAsync(TestEnvironment.Admin, PluginId, new CloudRefundRequest("Does not fit."), Ct));
        var refund = after.Subscriptions.Single(s => s.PluginId == PluginId).Refund!;
        Assert.Equal(("pending-review", true), (refund.Status, refund.WithinWindow));
        Assert.True((await setup.LicenseAsync()).Installed);
        var again = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.RequestRefundAsync(TestEnvironment.Admin, PluginId, new CloudRefundRequest(), Ct)));
        Assert.True(again.Errors.ContainsKey("refund"));

        // Automatic refunds: refunded at once, the licence is removed.
        setup.Cloud.AutomaticRefunds = true;
        var refunded = await setup.RunAsync(s => s.RequestRefundAsync(TestEnvironment.Admin, "contextindex.dark-mode", new CloudRefundRequest(), Ct));
        Assert.DoesNotContain(refunded.Subscriptions, s => s.PluginId == "contextindex.dark-mode");
        Assert.False((await setup.LicenseAsync("contextindex.dark-mode")).Installed);
        var audits = await setup.AuditAsync("cloud.refund.requested");
        Assert.Equal([true, false, true], audits.Select(a => a.Success));
        Assert.Contains("none → pending-review", audits[0].Details, StringComparison.Ordinal);
        Assert.Contains("the licence was removed", audits[2].Details, StringComparison.Ordinal);

        // A Personal licence is not refundable; in the grace period the subscription says so.
        await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.RequestRefundAsync(TestEnvironment.Admin, "contextindex.unknown", new CloudRefundRequest(), Ct)));
        setup.Cloud.Offline = true;
        setup.Time.Now += TimeSpan.FromDays(32);
        Assert.True((await setup.RunAsync(s => s.GetSubscriptionsAsync(TestEnvironment.Admin, Ct))).Subscriptions.Single(s => s.PluginId == PluginId).InGrace);
    }
}
