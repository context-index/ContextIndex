// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using ContextIndex.Core.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.UnitTests.Plugins;

/// <summary>
/// License format 2: customer e-mail, plugin bundles, seats (assigned, claimed, seat certificates), the host's license bundle with the
/// account confirmation, activation requests and deactivation receipts, renewals and offline expiry with the tamper-evident clock.
/// </summary>
public sealed class LicensingV2Tests
{
    private const string Plugin = "acme.lines";
    private const string Instance = "6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab";
    private const string Other = "11111111-2222-3333-4444-555555555555";
    private const string Customer = "buyer@example.com";
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Secret = "unit-test-clock-secret-0123456789"u8.ToArray();
    private static readonly PublisherKeyPair Publisher = PublisherKeys.Generate();
    private static readonly PublisherKeyPair Stranger = PublisherKeys.Generate();

    private static LicensePayload Payload(Func<LicensePayload, LicensePayload>? change = null)
    {
        var payload = new LicensePayload
        {
            FormatVersion = 2, LicenseId = "LIC-2", Customer = new LicenseCustomer(Customer, "Bea Buyer", "Example GmbH"), PluginIds = [Plugin, "acme.tables"],
            IssuedAt = Now.AddDays(-10), ExpiresAt = Now.AddDays(20), GraceDays = 7, Features = ["export"], Edition = "Professional",
            Seats = new LicenseSeats { Count = 3, Assigned = [new LicenseSeat(1, Customer, Instance, null, Now.AddDays(-10))] },
        };
        return change is null ? payload : change(payload);
    }

    private static byte[] Issue(LicensePayload? payload = null, PublisherKeyPair? key = null) => LicenseIssuer.Issue(payload ?? Payload(), (key ?? Publisher).PrivateKeyPem);

    private static LicenseAccountConfirmation Confirmed(params string[] seatEmails) =>
        new("local", Customer, true, seatEmails.Length == 0 ? [Customer] : seatEmails, "any-administrator");

    private static byte[] Bundle(byte[] license, LicenseAccountConfirmation? account = null, IReadOnlyList<byte[]>? certificates = null, IReadOnlyList<LicenseSeatClaim>? claims = null,
        IReadOnlyList<int>? released = null, IReadOnlyList<string>? releasedCertificates = null) => new LicenseBundle
    {
        LicenseBytes = license, Account = account ?? Confirmed(), SeatCertificateBytes = certificates ?? [], Claims = claims ?? [], ReleasedSeats = released ?? [],
        ReleasedCertificates = releasedCertificates ?? [],
    }.ToBytes();

    private static LicenseCheck Verify(byte[]? file, DateTimeOffset? at = null, string plugin = Plugin, string instance = Instance, string? host = null, bool requireAccount = true) =>
        new LicenseVerifier(Publisher.PublicKey).Verify(file, plugin, instance, at ?? Now, new LicenseVerificationOptions { HostFingerprint = host, RequireAccountMatch = requireAccount });

    private static byte[] Certificate(Func<SeatCertificate, SeatCertificate>? change = null, PublisherKeyPair? key = null)
    {
        var certificate = new SeatCertificate
        {
            CertificateId = "SEAT-1", LicenseId = "LIC-2", SubscriptionId = "LIC-2", PluginIds = [Plugin], Seat = 2, Email = "dev@example.com", InstanceId = Other,
            IssuedAt = Now.AddDays(-1),
        };
        return SeatFiles.IssueCertificate(change is null ? certificate : change(certificate), (key ?? Publisher).PrivateKeyPem);
    }

    [Fact]
    public void Format_1_files_still_verify_and_format_2_fields_need_format_2()
    {
        var v1 = LicenseIssuer.Issue(new LicensePayload
        {
            LicenseId = "LIC-1", PluginId = Plugin, Licensee = "Example GmbH", InstanceId = Instance, IssuedAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(5),
        }, Publisher.PrivateKeyPem);
        var document = JsonNode.Parse(v1)!;
        Assert.Equal(1, document["formatVersion"]!.GetValue<int>());
        Assert.Null(JsonNode.Parse(Convert.FromBase64String(document["payload"]!.GetValue<string>()))!["customer"]);
        var check = Verify(v1);
        Assert.Equal(PluginLicenseStates.Valid, check.State);
        Assert.Null(check.Seat);
        Assert.Equal(PluginLicenseStates.WrongInstance, Verify(v1, instance: Other).State);
        // A format-1 license inside a bundle (a host that wraps everything) still verifies.
        Assert.Equal(PluginLicenseStates.Valid, Verify(Bundle(v1)).State);
        // Format-2 fields without format 2 are refused, so a format-1 reader never misses seat terms.
        Assert.Throws<ArgumentException>(() => LicenseIssuer.Issue(new LicensePayload
        {
            LicenseId = "LIC-1", PluginId = Plugin, Licensee = "X", IssuedAt = Now, PluginIds = [Plugin, "acme.other"],
        }, Publisher.PrivateKeyPem));
    }

    [Fact]
    public void A_format_2_license_is_bound_to_the_customer_e_mail_and_a_seat_of_this_installation()
    {
        var license = Issue();
        var (document, payload) = LicenseVerifier.Peek(license);
        Assert.Equal(2, document!.FormatVersion);
        Assert.Equal(Publisher.Fingerprint, payload!.PublisherKeyFingerprint);
        Assert.Equal("LIC-2", payload.Subscription);
        Assert.Equal("Example GmbH", payload.Licensee);
        Assert.Equal(Plugin, payload.PluginId);

        var check = Verify(Bundle(license));
        Assert.Equal(PluginLicenseStates.Valid, check.State);
        Assert.Equal((1, "license"), (check.Seat!.Seat, check.Seat.Source));
        Assert.Contains("Seat 1 of 3", check.Message, StringComparison.Ordinal);
        // The bundle covers both plugins; a third plugin is not licensed.
        Assert.Equal(PluginLicenseStates.Valid, Verify(Bundle(license), plugin: "acme.tables").State);
        Assert.Equal(PluginLicenseStates.Invalid, Verify(Bundle(license), plugin: "acme.charts").State);
        // Another installation has no seat.
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(license), instance: Other).State);

        // E-mail matching: without the host's confirmation, with a customer mismatch, with a seat e-mail mismatch.
        Assert.Equal(PluginLicenseStates.EmailMismatch, Verify(license).State);
        Assert.Contains("format 2 support", Verify(license).Message, StringComparison.Ordinal);
        Assert.Equal(PluginLicenseStates.EmailMismatch, Verify(Bundle(license, Confirmed() with { CustomerMatched = false })).State);
        Assert.Equal(PluginLicenseStates.EmailMismatch, Verify(Bundle(license, Confirmed() with { CustomerEmail = "someone@else.example" })).State);
        Assert.Equal(PluginLicenseStates.EmailMismatch, Verify(Bundle(license, Confirmed("other@example.com"))).State);
        Assert.Equal(PluginLicenseStates.Valid, Verify(license, requireAccount: false).State);
    }

    [Fact]
    public void Tampered_format_2_licenses_and_downgrades_are_rejected()
    {
        var license = Issue();
        var node = JsonNode.Parse(license)!.AsObject();
        var payload = Encoding.UTF8.GetString(Convert.FromBase64String(node["payload"]!.GetValue<string>()));
        var more = node.DeepClone().AsObject();
        more["payload"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload.Replace("\"count\": 3", "\"count\": 300", StringComparison.Ordinal)));
        Assert.NotEqual(node["payload"]!.GetValue<string>(), more["payload"]!.GetValue<string>());
        Assert.Equal(PluginLicenseStates.SignatureInvalid, Verify(Bundle(Encoding.UTF8.GetBytes(more.ToJsonString()))).State);

        // Presenting the format-2 payload as format 1 breaks the signature (the signed header names the format).
        var downgraded = node.DeepClone().AsObject();
        downgraded["formatVersion"] = 1;
        Assert.Equal(PluginLicenseStates.SignatureInvalid, Verify(Bundle(Encoding.UTF8.GetBytes(downgraded.ToJsonString()))).State);
        Assert.Equal(PluginLicenseStates.Invalid, Verify(Bundle(Issue(key: Stranger))).State);

        Assert.Throws<ArgumentException>(() => Issue(Payload(p => p with { Customer = new LicenseCustomer("not-an-e-mail") })));
        Assert.Throws<ArgumentException>(() => Issue(Payload(p => p with { InstanceId = Instance })));
        Assert.Throws<ArgumentException>(() => Issue(Payload(p => p with { Seats = p.Seats! with { Count = 0 } })));
        Assert.Throws<ArgumentException>(() => Issue(Payload(p => p with { Seats = p.Seats! with { Assigned = [new LicenseSeat(4, Customer, Other, null, Now)] } })));
        Assert.Throws<ArgumentException>(() => Issue(Payload(p => p with
        {
            Seats = p.Seats! with { Assigned = [new LicenseSeat(1, Customer, Instance, null, Now), new LicenseSeat(2, Customer, Instance, null, Now)] },
        })));
    }

    [Fact]
    public void A_seat_certificate_grants_a_seat_to_its_installation_only()
    {
        var license = Issue();
        var certificate = Certificate();
        var verified = SeatFiles.VerifyCertificate(certificate, f => f == Publisher.Fingerprint ? PublisherKeys.ParsePublicKey(Publisher.PublicKey) : null);
        Assert.True(verified.Valid, verified.Message);
        Assert.Equal("publisher", verified.Integrity);

        var check = Verify(Bundle(license, Confirmed("dev@example.com"), [certificate]), instance: Other);
        Assert.Equal(PluginLicenseStates.Valid, check.State);
        Assert.Equal(("certificate", "SEAT-1", 2), (check.Seat!.Source, check.Seat.CertificateId, check.Seat.Seat));
        // On another installation the certificate grants nothing.
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(Issue(Payload(p => p with { Seats = p.Seats! with { Assigned = [] } })), Confirmed("dev@example.com"), [certificate])).State);

        // A modified certificate (seat number edited) is ignored.
        var node = JsonNode.Parse(certificate)!.AsObject();
        var payload = Encoding.UTF8.GetString(Convert.FromBase64String(node["payload"]!.GetValue<string>()));
        node["payload"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload.Replace(Other, Instance, StringComparison.Ordinal)));
        var forged = Encoding.UTF8.GetBytes(node.ToJsonString());
        Assert.False(SeatFiles.VerifyCertificate(forged, f => PublisherKeys.ParsePublicKey(Publisher.PublicKey)).Valid);
        Assert.Equal(PluginLicenseStates.SeatNotActivated,
            Verify(Bundle(Issue(Payload(p => p with { Seats = p.Seats! with { Assigned = [] } })), Confirmed("dev@example.com"), [forged])).State);
        // Signed by a stranger, for another subscription or another plugin: ignored.
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(license, Confirmed("dev@example.com"), [Certificate(key: Stranger)]), instance: Other).State);
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(license, Confirmed("dev@example.com"), [Certificate(c => c with { SubscriptionId = "LIC-9" })]), instance: Other).State);
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(license, Confirmed("dev@example.com"), [Certificate(c => c with { PluginIds = ["acme.tables"] })]), instance: Other).State);
        // Released on this installation, revoked by a newer license, or above the seat count of a renewal: ignored.
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(license, Confirmed("dev@example.com"), [certificate], releasedCertificates: ["SEAT-1"]), instance: Other).State);
        var revoking = Issue(Payload(p => p with { LicenseId = "LIC-3", SubscriptionId = "LIC-2", PreviousLicenseId = "LIC-2", Seats = p.Seats! with { Revoked = ["SEAT-1"] } }));
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(revoking, Confirmed("dev@example.com"), [certificate]), instance: Other).State);
        var fewer = Issue(Payload(p => p with { LicenseId = "LIC-4", SubscriptionId = "LIC-2", Seats = p.Seats! with { Count = 1 } }));
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(fewer, Confirmed("dev@example.com"), [certificate]), instance: Other).State);
        // A renewal of the same subscription keeps certificates valid.
        var renewal = Issue(Payload(p => p with { LicenseId = "LIC-5", SubscriptionId = "LIC-2", PreviousLicenseId = "LIC-2", ExpiresAt = Now.AddDays(400) }));
        Assert.Equal(PluginLicenseStates.Valid, Verify(Bundle(renewal, Confirmed("dev@example.com"), [certificate]), instance: Other).State);
    }

    [Fact]
    public void Server_seats_are_bound_to_the_server_s_host_fingerprint()
    {
        var hostA = SeatBinding.HostFingerprint(Instance, "server-a");
        var hostB = SeatBinding.HostFingerprint(Instance, "SERVER-B");
        Assert.Equal(hostA, SeatBinding.HostFingerprint(Instance.ToUpperInvariant(), "SERVER-A"));
        Assert.NotEqual(hostA, SeatBinding.HostFingerprint(Other, "server-a"));
        var license = Issue(Payload(p => p with
        {
            Seats = new LicenseSeats { Count = 2, Kind = LicenseSeatKinds.Server, Assigned = [new LicenseSeat(1, Customer, Instance, hostA, Now.AddDays(-1))] },
        }));
        Assert.Equal(PluginLicenseStates.Valid, Verify(Bundle(license), host: hostA).State);
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(license), host: hostB).State);
    }

    [Fact]
    public void A_reserved_seat_is_activated_locally_by_a_claim_and_released_seats_stop_working()
    {
        // Local claims count only for licenses the publisher issued for offline activation (by arrangement); online-only licenses ignore them.
        var seatsWithReserved = new LicenseSeats { Count = 2, Assigned = [new LicenseSeat(1, Customer, Instance, null, Now.AddDays(-1)), new LicenseSeat(2, "dev@example.com", null, null, Now.AddDays(-1))] };
        var onlineOnly = Issue(Payload(p => p with { Seats = seatsWithReserved }));
        Assert.Equal(PluginLicenseStates.SeatNotActivated,
            Verify(Bundle(onlineOnly, Confirmed("dev@example.com"), claims: [new LicenseSeatClaim(2, "dev@example.com", Now)]), instance: Other).State);
        var license = Issue(Payload(p => p with { Seats = seatsWithReserved, OfflineActivation = true }));
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(license, Confirmed("dev@example.com")), instance: Other).State);
        var claimed = Verify(Bundle(license, Confirmed("dev@example.com"), claims: [new LicenseSeatClaim(2, "dev@example.com", Now)]), instance: Other);
        Assert.Equal((PluginLicenseStates.Valid, "claim", 2), (claimed.State, claimed.Seat!.Source, claimed.Seat.Seat));
        // A claim for another e-mail than the reserved one, or of a seat that is bound to an installation, grants nothing.
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(license, Confirmed("x@example.com"), claims: [new LicenseSeatClaim(2, "x@example.com", Now)]), instance: Other).State);
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(license, Confirmed(), claims: [new LicenseSeatClaim(1, Customer, Now)]), instance: Other).State);
        // This installation released its assigned seat: no seat any more.
        Assert.Equal(PluginLicenseStates.SeatNotActivated, Verify(Bundle(license, released: [1])).State);
    }

    [Fact]
    public void Activation_requests_and_receipts_are_signed_by_the_installation_and_tampering_is_detected()
    {
        using var installation = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new SeatActivationRequest
        {
            RequestId = "REQ-1", LicenseId = "LIC-2", SubscriptionId = "LIC-2", PluginIds = [Plugin], InstanceId = Other, Email = "dev@example.com", RequestedAt = Now,
        };
        var file = SeatFiles.CreateRequest(request, installation);
        var read = SeatFiles.ReadRequest(file);
        Assert.True(read.Valid, read.Message);
        Assert.Equal("installation", read.Integrity);
        Assert.Equal(PublisherKeys.Fingerprint(installation.ExportSubjectPublicKeyInfo()), read.Payload!.InstallationKeyFingerprint);
        Assert.Equal(SeatFiles.RequestFormat, SeatFiles.DetectFormat(file));

        var node = JsonNode.Parse(file)!.AsObject();
        var payload = Encoding.UTF8.GetString(Convert.FromBase64String(node["payload"]!.GetValue<string>()));
        var edited = node.DeepClone().AsObject();
        edited["payload"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload.Replace("dev@example.com", "boss@example.com", StringComparison.Ordinal)));
        Assert.False(SeatFiles.ReadRequest(Encoding.UTF8.GetBytes(edited.ToJsonString())).Valid);
        // Re-signing the edited request with another key does not keep the installation's identity.
        using var thief = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var resigned = SeatFiles.ReadRequest(SeatFiles.CreateRequest(request with { Email = "boss@example.com" }, thief));
        Assert.NotEqual(read.KeyFingerprint, resigned.KeyFingerprint);

        // Without an installation key: an integrity hash (edits are detected, the origin is not proven).
        var hashed = SeatFiles.CreateRequest(request, null);
        Assert.Equal("hash-only", SeatFiles.ReadRequest(hashed).Integrity);
        var hashedNode = JsonNode.Parse(hashed)!.AsObject();
        hashedNode["payload"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Convert.FromBase64String(hashedNode["payload"]!.GetValue<string>()))
            .Replace("dev@example.com", "boss@example.com", StringComparison.Ordinal)));
        Assert.False(SeatFiles.ReadRequest(Encoding.UTF8.GetBytes(hashedNode.ToJsonString())).Valid);

        var receipt = SeatFiles.CreateReceipt(new SeatDeactivationReceipt
        {
            ReceiptId = "RCPT-1", CertificateId = "SEAT-1", LicenseId = "LIC-2", SubscriptionId = "LIC-2", Seat = 2, Email = "dev@example.com", InstanceId = Other, DeactivatedAt = Now,
        }, installation);
        var receiptCheck = SeatFiles.ReadReceipt(receipt);
        Assert.True(receiptCheck.Valid, receiptCheck.Message);
        Assert.Equal(read.KeyFingerprint, receiptCheck.KeyFingerprint);
        Assert.False(SeatFiles.ReadRequest(receipt).Valid); // a receipt is not a request
        Assert.Throws<ArgumentException>(() => SeatFiles.CreateRequest(request with { Email = "nope" }, installation));
    }

    [Fact]
    public async Task Expiry_and_grace_deactivate_the_plugin_offline_and_turning_the_clock_back_does_not_help()
    {
        var host = new FakePluginHost(Plugin, Instance, Now);
        var expires = Now.AddDays(2);
        host.License = Bundle(Issue(Payload(p => p with { ExpiresAt = expires, GraceDays = 3 })));
        var guard = new LicenseGuard(host, new LicenseGuardOptions
        {
            PluginId = Plugin, PublisherPublicKeys = [Publisher.PublicKey], ClockSecret = Secret, RefreshClient = new OfflineRefresh(),
        });
        Assert.Equal(PluginLicenseStates.Valid, (await guard.CheckAsync(force: true, Ct)).State);

        host.Clock.Now = expires.AddDays(1);
        var grace = await guard.CheckAsync(force: true, Ct);
        Assert.Equal(PluginLicenseStates.Grace, grace.State);
        Assert.True(grace.IsUsable);
        await guard.EnsureLicensedAsync(cancellationToken: Ct);

        host.Clock.Now = expires.AddDays(3).AddMinutes(1);
        Assert.Equal(PluginLicenseStates.Expired, (await guard.CheckAsync(force: true, Ct)).State);
        await Assert.ThrowsAsync<PluginWorkRefusedException>(() => guard.EnsureLicensedAsync(cancellationToken: Ct));

        // Turning the clock back to before the expiry: the high-water mark keeps the effective time, tampering is reported.
        host.Clock.Now = expires.AddDays(-1);
        var rolledBack = await guard.CheckAsync(force: true, Ct);
        Assert.Equal(PluginLicenseStates.TamperingSuspected, rolledBack.State);
        await Assert.ThrowsAsync<PluginWorkRefusedException>(() => guard.EnsureLicensedAsync(cancellationToken: Ct));
    }

    [Fact]
    public async Task The_signed_issue_date_is_evidence_even_when_every_stored_mark_was_deleted()
    {
        var host = new FakePluginHost(Plugin, Instance, Now);
        // A renewal issued today, applied on a machine whose clock is then set back a year with the plugin's state deleted.
        host.License = Bundle(Issue(Payload(p => p with { IssuedAt = Now, ExpiresAt = Now.AddDays(30) })));
        var guard = new LicenseGuard(host, new LicenseGuardOptions { PluginId = Plugin, PublisherPublicKeys = [Publisher.PublicKey], ClockSecret = Secret });
        Assert.Equal(PluginLicenseStates.Valid, (await guard.CheckAsync(force: true, Ct)).State);
        foreach (var location in host.Store.Data.Values) location.Clear();
        host.Evidence = null;
        host.Clock.Now = Now.AddDays(-365);
        var check = await guard.CheckAsync(force: true, Ct);
        Assert.Equal(PluginLicenseStates.TamperingSuspected, check.State);
        Assert.Contains("issue date", check.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_renewal_applies_without_reinstalling_and_a_new_seat_certificate_takes_effect_at_the_next_check()
    {
        var host = new FakePluginHost(Plugin, Other, Now);
        var expired = Issue(Payload(p => p with { IssuedAt = Now.AddDays(-400), ExpiresAt = Now.AddDays(-30), GraceDays = 0, Seats = p.Seats! with { Assigned = [] } }));
        host.License = Bundle(expired, Confirmed("dev@example.com"));
        var guard = new LicenseGuard(host, new LicenseGuardOptions { PluginId = Plugin, PublisherPublicKeys = [Publisher.PublicKey], ClockSecret = Secret });
        Assert.Equal(PluginLicenseStates.Expired, (await guard.CheckAsync(force: true, Ct)).State);

        // The renewal (same subscription, new license id) is a new file: the host hands it over, the guard re-checks; no new package.
        var renewal = Issue(Payload(p => p with
        {
            LicenseId = "LIC-6", SubscriptionId = "LIC-2", PreviousLicenseId = "LIC-2", IssuedAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(365), Seats = p.Seats! with { Assigned = [] },
        }));
        host.License = Bundle(renewal, Confirmed("dev@example.com"));
        Assert.Equal(PluginLicenseStates.SeatNotActivated, (await guard.CheckAsync(force: true, Ct)).State);
        host.License = Bundle(renewal, Confirmed("dev@example.com"), [Certificate()]);
        var status = await host.Check!(Ct);
        Assert.Equal(PluginLicenseStates.Valid, status.State);
        Assert.Equal("LIC-6", status.LicenseId);
        Assert.Equal(Other, status.BoundInstanceId);
        Assert.Equal(PluginLicenseStates.Valid, host.Reported[^1].State);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class OfflineRefresh : ILicenseRefreshClient
    {
        public Task<byte[]?> RefreshAsync(Uri endpoint, LicenseRefreshRequest request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("No network.");
    }
}
