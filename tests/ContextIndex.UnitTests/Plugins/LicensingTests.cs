// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.UnitTests.Plugins;

/// <summary>License files, the tamper-evident clock and the license guard (keys generated per test run).</summary>
public sealed class LicensingTests
{
    private const string Plugin = "acme.lines";
    private const string Instance = "6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab";
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Secret = "unit-test-clock-secret-0123456789"u8.ToArray();
    private static readonly PublisherKeyPair Publisher = PublisherKeys.Generate();
    private static readonly PublisherKeyPair Stranger = PublisherKeys.Generate();

    private static LicensePayload Payload(Func<LicensePayload, LicensePayload>? change = null)
    {
        var payload = new LicensePayload
        {
            LicenseId = "LIC-1", PluginId = Plugin, Licensee = "Example GmbH", InstanceId = Instance, IssuedAt = Now.AddDays(-10),
            ExpiresAt = Now.AddDays(20), GraceDays = 7, Features = ["export"],
        };
        return change is null ? payload : change(payload);
    }

    private static byte[] Issue(LicensePayload? payload = null, PublisherKeyPair? key = null) =>
        LicenseIssuer.Issue(payload ?? Payload(), (key ?? Publisher).PrivateKeyPem);

    private static LicenseCheck Verify(byte[]? license, DateTimeOffset? at = null, string plugin = Plugin, string? instance = Instance) =>
        new LicenseVerifier(Publisher.PublicKey).Verify(license, plugin, instance, at ?? Now);

    [Fact]
    public void A_valid_license_reports_licensee_expiry_grace_and_features()
    {
        var check = Verify(Issue());
        Assert.Equal(PluginLicenseStates.Valid, check.State);
        Assert.True(check.IsUsable);
        Assert.Equal("Example GmbH", check.License!.Licensee);
        Assert.Equal(Now.AddDays(20), check.ValidUntil);
        Assert.Equal(Now.AddDays(27), check.GraceUntil);
        Assert.True(check.HasFeature("export"));
        Assert.False(check.HasFeature("import"));
    }

    [Fact]
    public void Validity_period_grace_and_expiry_follow_the_effective_time()
    {
        var license = Issue();
        Assert.Equal(PluginLicenseStates.Grace, Verify(license, Now.AddDays(25)).State);
        Assert.True(Verify(license, Now.AddDays(25)).IsUsable);
        Assert.Equal(PluginLicenseStates.Expired, Verify(license, Now.AddDays(28)).State);
        var future = Issue(Payload(p => p with { NotBefore = Now.AddDays(5) }));
        Assert.Equal(PluginLicenseStates.NotYetValid, Verify(future).State);
        Assert.Equal(PluginLicenseStates.Valid, Verify(future, Now.AddDays(6)).State);
        var perpetual = Issue(Payload(p => p with { ExpiresAt = null }));
        Assert.Equal(PluginLicenseStates.Valid, Verify(perpetual, Now.AddYears(50)).State);
    }

    [Fact]
    public void Licenses_for_other_plugins_or_installations_are_rejected_and_unbound_licenses_accepted()
    {
        Assert.Equal(PluginLicenseStates.Invalid, Verify(Issue(), plugin: "acme.other").State);
        Assert.Equal(PluginLicenseStates.WrongInstance, Verify(Issue(), instance: Guid.NewGuid().ToString()).State);
        Assert.Equal(PluginLicenseStates.Valid, Verify(Issue(Payload(p => p with { InstanceId = null })), instance: Guid.NewGuid().ToString()).State);
        Assert.Equal(PluginLicenseStates.Missing, Verify(null).State);
    }

    [Fact]
    public void Tampered_payloads_signatures_and_foreign_keys_are_invalid()
    {
        var license = Issue();
        var node = System.Text.Json.Nodes.JsonNode.Parse(license)!.AsObject();
        var payload = Encoding.UTF8.GetString(Convert.FromBase64String(node["payload"]!.GetValue<string>()));

        // Extend the expiry in the payload: the signature no longer matches.
        var extended = node.DeepClone().AsObject();
        extended["payload"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload.Replace(Now.AddDays(20).ToString("yyyy-MM-dd"), "2099-01-01", StringComparison.Ordinal)));
        Assert.NotEqual(node["payload"]!.GetValue<string>(), extended["payload"]!.GetValue<string>());
        // A modified file signed by an accepted key: signature-invalid (plugin API 1.3; older hosts show it as invalid).
        Assert.Equal(PluginLicenseStates.SignatureInvalid, Verify(Encoding.UTF8.GetBytes(extended.ToJsonString())).State);

        var bytes = Convert.FromBase64String(node["signature"]!.GetValue<string>());
        bytes[^1] ^= 0x80;
        var badSignature = node.DeepClone().AsObject();
        badSignature["signature"] = Convert.ToBase64String(bytes);
        Assert.Equal(PluginLicenseStates.SignatureInvalid, Verify(Encoding.UTF8.GetBytes(badSignature.ToJsonString())).State);
        Assert.Equal(PluginLicenseStates.Invalid, Verify(Issue(key: Stranger)).State); // signed by a key the plugin does not embed
        Assert.Equal(PluginLicenseStates.Invalid, Verify("{}"u8.ToArray()).State);
        Assert.Equal(PluginLicenseStates.Invalid, Verify("not json"u8.ToArray()).State);
        Assert.Equal(PluginLicenseStates.Invalid, new LicenseVerifier().Verify(license, Plugin, Instance, Now).State); // no key compiled in
        Assert.Throws<ArgumentException>(() => Issue(Payload(p => p with { GraceDays = 1000 })));
        Assert.Throws<ArgumentException>(() => Issue(Payload(p => p with { Refresh = new LicenseRefreshTerms("http://insecure.example", 30) })));
    }

    [Fact]
    public void Refreshable_licenses_require_a_refresh_after_their_offline_period()
    {
        var license = Issue(Payload(p => p with { Refresh = new LicenseRefreshTerms("https://licenses.example/refresh", 30), ExpiresAt = Now.AddDays(300) }));
        Assert.Equal(PluginLicenseStates.Valid, Verify(license).State);
        Assert.Equal(PluginLicenseStates.Valid, Verify(license, Now.AddDays(19)).State);
        Assert.Equal(PluginLicenseStates.RefreshRequired, Verify(license, Now.AddDays(21)).State);
    }

    private static async Task<ClockReading> ReadAsync(FakePluginHost host) => await new TamperEvidentClock(host, Secret).ReadAsync();

    [Fact]
    public async Task The_clock_high_water_mark_is_stored_everywhere_and_detects_rollback()
    {
        var host = new FakePluginHost(Plugin, Instance, Now);
        var first = await ReadAsync(host);
        Assert.False(first.TamperingSuspected);
        Assert.Equal(Now, first.Effective);
        Assert.All(host.Store.Data.Values, location => Assert.NotNull(location[TamperEvidentClock.StoreKey]));

        host.Clock.Now = Now.AddDays(3);
        Assert.Equal(Now.AddDays(3), (await ReadAsync(host)).Effective);

        // Small corrections (NTP, time zone mistakes) are tolerated; the effective time never goes back.
        host.Clock.Now = Now.AddDays(3).AddMinutes(-30);
        var corrected = await ReadAsync(host);
        Assert.False(corrected.TamperingSuspected);
        Assert.Equal(Now.AddDays(3), corrected.Effective);

        // Turning the clock back further is detected.
        host.Clock.Now = Now.AddDays(1);
        var rolledBack = await ReadAsync(host);
        Assert.True(rolledBack.TamperingSuspected);
        Assert.Contains("turned back", rolledBack.Reason, StringComparison.Ordinal);
        Assert.Equal(Now.AddDays(3), rolledBack.Effective);
    }

    [Fact]
    public async Task Database_evidence_detects_rollback_after_the_stored_marks_were_deleted()
    {
        var host = new FakePluginHost(Plugin, Instance, Now.AddDays(10));
        await ReadAsync(host);
        foreach (var location in host.Store.Data.Values) location.Clear();
        host.Evidence = Now.AddDays(10).AddMinutes(5); // e.g. the newest audit entry
        host.Clock.Now = Now;
        var reading = await ReadAsync(host);
        Assert.True(reading.TamperingSuspected);
        Assert.Contains("newest time recorded by ContextIndex", reading.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Modified_protected_state_is_repaired_from_an_intact_copy_and_reported_when_nothing_is_intact()
    {
        var host = new FakePluginHost(Plugin, Instance, Now);
        await ReadAsync(host);
        // One location replaced by a forged mark (wrong MAC) and the other deleted: the forged one is not trusted.
        host.Store.Data["file"][TamperEvidentClock.StoreKey] = Encoding.UTF8.GetBytes($"1|{Now.AddYears(-1).UtcTicks}|AAAA");
        host.Clock.Now = Now.AddMinutes(10);
        var repaired = await ReadAsync(host);
        Assert.False(repaired.TamperingSuspected);
        Assert.Contains(repaired.Notes, n => n.Contains("Repaired", StringComparison.Ordinal));

        // Every location modified (or undecryptable): tampering.
        host.Store.Data["file"][TamperEvidentClock.StoreKey] = Encoding.UTF8.GetBytes("garbage");
        host.Store.Data["database"][TamperEvidentClock.StoreKey] = null;
        var tampered = await ReadAsync(host);
        Assert.True(tampered.TamperingSuspected);
        Assert.Contains("modified", tampered.Reason, StringComparison.Ordinal);

        // A mark copied from another installation does not verify there.
        var other = new FakePluginHost(Plugin, Instance, Now);
        await ReadAsync(other);
        var copy = new FakePluginHost(Plugin, Guid.NewGuid().ToString(), Now);
        copy.Store.Data["file"][TamperEvidentClock.StoreKey] = other.Store.Data["file"][TamperEvidentClock.StoreKey];
        copy.Store.Data["database"][TamperEvidentClock.StoreKey] = other.Store.Data["database"][TamperEvidentClock.StoreKey];
        Assert.True((await ReadAsync(copy)).TamperingSuspected);
    }

    private static LicenseGuard Guard(FakePluginHost host, ILicenseRefreshClient? refresh = null) => new(host, new LicenseGuardOptions
    {
        PluginId = Plugin, PublisherPublicKeys = [Publisher.PublicKey], ClockSecret = Secret, CacheDuration = TimeSpan.FromMinutes(5), RefreshClient = refresh,
    });

    [Fact]
    public async Task The_guard_refuses_work_without_a_usable_license_and_reports_the_status()
    {
        var host = new FakePluginHost(Plugin, Instance, Now);
        var guard = Guard(host);
        Assert.NotNull(host.Check);
        var missing = await Assert.ThrowsAsync<PluginWorkRefusedException>(() => guard.EnsureLicensedAsync());
        Assert.Contains("missing", missing.Message, StringComparison.Ordinal);
        Assert.Equal(PluginLicenseStates.Missing, host.Reported.Last().State);

        host.License = Issue();
        // Cached for a few minutes; the host's license check (after an upload) forces a re-evaluation.
        Assert.Equal(PluginLicenseStates.Missing, (await guard.CheckAsync()).State);
        var status = await host.Check!(CancellationToken.None);
        Assert.Equal(PluginLicenseStates.Valid, status.State);
        Assert.Equal("Example GmbH", status.Licensee);
        Assert.Equal(Instance, status.BoundInstanceId);
        Assert.Equal(["export"], status.Features);
        var check = await guard.EnsureLicensedAsync("export");
        Assert.Equal("LIC-1", check.License!.LicenseId);
        await Assert.ThrowsAsync<PluginWorkRefusedException>(() => guard.EnsureLicensedAsync("import"));

        // Expired after the grace period, also when the clock is turned back to before the expiry.
        host.Clock.Now = Now.AddDays(28);
        Assert.Equal(PluginLicenseStates.Expired, (await guard.CheckAsync(force: true)).State);
        host.Clock.Now = Now.AddDays(5);
        var rolledBack = await guard.CheckAsync(force: true);
        Assert.Equal(PluginLicenseStates.TamperingSuspected, rolledBack.State);
        Assert.False(rolledBack.IsUsable);
        await Assert.ThrowsAsync<PluginWorkRefusedException>(() => guard.EnsureLicensedAsync());

        // Bound to another installation.
        var elsewhere = new FakePluginHost(Plugin, Guid.NewGuid().ToString(), Now) { License = Issue() };
        Assert.Equal(PluginLicenseStates.WrongInstance, (await Guard(elsewhere).CheckAsync()).State);
        // Without host services (older host) the guard reports that licenses cannot be checked.
        Assert.Equal(PluginLicenseStates.Invalid, (await new LicenseGuard(null, new LicenseGuardOptions
        {
            PluginId = Plugin, PublisherPublicKeys = [Publisher.PublicKey], ClockSecret = Secret,
        }).CheckAsync()).State);
    }

    [Fact]
    public async Task A_check_before_the_host_has_started_is_not_a_license_state_and_the_hosts_check_after_the_start_makes_a_valid_license_usable()
    {
        var host = new FakePluginHost(Plugin, Instance, Now) { License = Issue(), Started = false };
        var guard = Guard(host);
        var seen = new List<PluginLicenseStatus>();
        guard.Checked += seen.Add;

        // The plugin checks while it registers, before the host's services exist: work is refused, nothing is reported or cached.
        var early = await guard.CheckAsync();
        Assert.Equal(PluginLicenseStates.Invalid, early.State);
        Assert.Contains("cannot be checked yet", early.Message, StringComparison.Ordinal);
        Assert.True(guard.AwaitingHost);
        Assert.Null(await guard.CheckIfReadyAsync());
        Assert.Empty(host.Reported);
        Assert.Empty(seen);
        await Assert.ThrowsAsync<PluginWorkRefusedException>(() => guard.EnsureLicensedAsync("export"));

        // The host's startup pass runs the plugin's check once it has started: the plugin sees the valid license (event) and its work runs.
        host.Started = true;
        Assert.Equal(PluginLicenseStates.Valid, (await host.Check!(CancellationToken.None)).State);
        Assert.False(guard.AwaitingHost);
        Assert.Equal(PluginLicenseStates.Valid, Assert.Single(seen).State);
        Assert.Equal(PluginLicenseStates.Valid, Assert.Single(host.Reported).State);
        Assert.Equal("LIC-1", (await guard.EnsureLicensedAsync("export")).License!.LicenseId);
        Assert.Equal(PluginLicenseStates.Valid, (await guard.CheckIfReadyAsync())!.State);
    }

    [Fact]
    public async Task An_invalid_or_missing_license_is_still_refused_after_the_start()
    {
        var host = new FakePluginHost(Plugin, Instance, Now) { License = Issue(key: Stranger), Started = false };
        var guard = Guard(host);
        var seen = new List<PluginLicenseStatus>();
        guard.Checked += seen.Add;
        await guard.CheckAsync();
        Assert.Empty(seen);

        host.Started = true;
        var status = await host.Check!(CancellationToken.None);
        Assert.False(status.IsUsable);
        Assert.False(Assert.Single(seen).IsUsable);
        Assert.False(guard.AwaitingHost);
        await Assert.ThrowsAsync<PluginWorkRefusedException>(() => guard.EnsureLicensedAsync());

        host.License = null;
        Assert.Equal(PluginLicenseStates.Missing, (await host.Check!(CancellationToken.None)).State);
        Assert.Equal(PluginLicenseStates.Missing, seen.Last().State);
        await Assert.ThrowsAsync<PluginWorkRefusedException>(() => guard.EnsureLicensedAsync());
    }

    private sealed class FakeRefresh(Func<LicenseRefreshRequest, byte[]?> answer) : ILicenseRefreshClient
    {
        public List<LicenseRefreshRequest> Requests { get; } = [];
        public Task<byte[]?> RefreshAsync(Uri endpoint, LicenseRefreshRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    [Fact]
    public async Task Refreshable_licenses_are_renewed_online_and_stay_usable()
    {
        var terms = new LicenseRefreshTerms("https://licenses.example/refresh", 30);
        var host = new FakePluginHost(Plugin, Instance, Now.AddDays(19)) { License = Issue(Payload(p => p with { Refresh = terms, ExpiresAt = Now.AddDays(300) })) };
        var refresh = new FakeRefresh(request => Issue(Payload(p => p with { Refresh = terms, ExpiresAt = Now.AddDays(300), IssuedAt = Now.AddDays(19) })));
        var status = await Guard(host, refresh).CheckAsync();
        Assert.Equal(PluginLicenseStates.Valid, status.State);
        var request = Assert.Single(refresh.Requests);
        Assert.Equal(("LIC-1", Plugin, Instance), (request.LicenseId, request.PluginId, request.InstanceId));
        Assert.NotNull(host.Store.Data["database"][LicenseGuard.RefreshedLicenseKey]);

        // Offline (no renewal) past the offline period: refresh required, the plugin degrades.
        var offline = new FakePluginHost(Plugin, Instance, Now.AddDays(21)) { License = host.License };
        Assert.Equal(PluginLicenseStates.RefreshRequired, (await Guard(offline, new FakeRefresh(_ => null)).CheckAsync()).State);
        // A "renewal" for another license or signed by another key is ignored.
        var forged = new FakeRefresh(_ => Issue(Payload(p => p with { Refresh = terms, ExpiresAt = Now.AddDays(300), IssuedAt = Now.AddDays(19) }), Stranger));
        Assert.Equal(PluginLicenseStates.RefreshRequired, (await Guard(new FakePluginHost(Plugin, Instance, Now.AddDays(21)) { License = host.License }, forged).CheckAsync()).State);
    }
}
