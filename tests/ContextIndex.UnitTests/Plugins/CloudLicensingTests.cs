// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Core.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.UnitTests.Plugins;

/// <summary>
/// The licence-format additions of the ContextIndex Cloud (N04, backward compatible): editions, the non-commercial confirmation, user seats and
/// the seat kinds worker and user; the instance-independent trial and device fingerprints.
/// </summary>
public sealed class CloudLicensingTests
{
    private const string Plugin = "contextindex.npu-acceleration";
    private const string Instance = "6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab";
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly PublisherKeyPair Cloud = PublisherKeys.Generate();

    private static readonly IReadOnlyDictionary<string, string> Hardware = new Dictionary<string, string>
    {
        [MachineFingerprint.OsMachineId] = "4c4c4544-0042-3510-8051-b4c04f4e3432", [MachineFingerprint.SystemBoard] = "BOARD-1234", [MachineFingerprint.DiskSerial] = "WD-123456789",
    };

    private static LicensePayload Personal(Func<LicensePayload, LicensePayload>? change = null)
    {
        var payload = new LicensePayload
        {
            FormatVersion = 2, LicenseId = "LIC-P1", PluginIds = [Plugin], Customer = new LicenseCustomer("installation-0011223344556677@personal.contextindex.invalid"),
            Licensee = "ContextIndex Personal (non-commercial)", IssuedAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(29), Features = ["npu-acceleration"],
            Edition = LicenseEditions.Personal, Seats = new LicenseSeats { Count = 1, Assigned = [new LicenseSeat(1, "admin@example.org", Instance, null, Now.AddDays(-1))] },
            NonCommercial = new LicenseNonCommercial(Now.AddDays(-1), "2026-11", Now.AddYears(1)),
        };
        return change is null ? payload : change(payload);
    }

    private static LicenseCheck Verify(byte[] license, string customer) =>
        new LicenseVerifier(Cloud.PublicKey).Verify(new LicenseBundle
        {
            LicenseBytes = license, Account = new LicenseAccountConfirmation("cloud", customer, true, ["admin@example.org"], "any-administrator"),
        }.ToBytes(), Plugin, Instance, Now);

    [Fact]
    public void A_personal_licence_carries_the_non_commercial_confirmation_and_verifies()
    {
        var file = LicenseIssuer.Issue(Personal(), Cloud.PrivateKeyPem);
        var payload = LicenseVerifier.Peek(file).Payload!;
        Assert.True(payload.IsPersonal);
        Assert.True(payload.IsNonCommercial);
        Assert.Equal("2026-11", payload.NonCommercial!.TermsVersion);
        var check = Verify(file, payload.Customer!.Email);
        Assert.Equal(PluginLicenseStates.Valid, check.State);
        Assert.Equal(Now.AddYears(1), check.License!.NonCommercial!.ReconfirmAfter);
        Assert.True(LicenseEditions.IsAnonymousPersonalEmail(payload.Customer.Email));
        Assert.False(LicenseEditions.IsAnonymousPersonalEmail("installation-1@example.org"));
    }

    [Fact]
    public void A_licence_without_the_new_members_still_verifies_and_reads_them_as_absent()
    {
        var file = LicenseIssuer.Issue(Personal(p => p with { NonCommercial = null, Edition = "Professional", Customer = new LicenseCustomer("buyer@example.org") }), Cloud.PrivateKeyPem);
        var check = Verify(file, "buyer@example.org");
        Assert.Equal(PluginLicenseStates.Valid, check.State);
        Assert.Null(check.License!.NonCommercial);
        Assert.Null(check.License.UserSeats);
        Assert.False(check.License.IsPersonal);
        // The members are left out of the signed JSON when absent: older verifiers see the same bytes as before.
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(JsonNode.Parse(file)!["payload"]!.GetValue<string>()));
        Assert.DoesNotContain("nonCommercial", json, StringComparison.Ordinal);
        Assert.DoesNotContain("userSeats", json, StringComparison.Ordinal);
    }

    [Fact]
    public void A_licence_with_unknown_future_members_still_verifies()
    {
        // The cloud may add members later; the signature covers the raw payload, the reader ignores what it does not know.
        var payload = LicenseIssuer.Normalize(Personal(p => p with { UserSeats = 5 }), PublisherKeys.Fingerprint(Cloud.PublicKey));
        var json = JsonSerializer.SerializeToNode(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull })!;
        json["publisherKeyFingerprint"] = PublisherKeys.Fingerprint(Cloud.PublicKey);
        json["subscriptionId"] = "LIC-P1";
        json["somethingNew"] = new JsonObject { ["x"] = 1 };
        var payloadBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json.ToJsonString()));
        using var key = PublisherKeys.ImportPrivateKey(Cloud.PrivateKeyPem);
        var (algorithm, signature) = PublisherKeys.Sign(key, Encoding.ASCII.GetBytes("contextindex-license/2\n" + payloadBase64));
        var document = JsonSerializer.SerializeToUtf8Bytes(new
        {
            format = "contextindex-license", formatVersion = 2, algorithm, keyFingerprint = PublisherKeys.Fingerprint(Cloud.PublicKey), payload = payloadBase64,
            signature = Convert.ToBase64String(signature),
        });
        var check = Verify(document, payload.Customer!.Email);
        Assert.True(check.State == PluginLicenseStates.Valid, check.Message);
        Assert.Equal(PluginLicenseStates.Valid, check.State);
        Assert.Equal(5, check.License!.UserSeats);
    }

    [Theory]
    [InlineData(LicenseSeatKinds.Worker, true)]
    [InlineData(LicenseSeatKinds.User, false)]
    [InlineData(LicenseSeatKinds.Server, true)]
    [InlineData(LicenseSeatKinds.Installation, false)]
    public void The_seat_kinds_worker_and_user_are_valid(string kind, bool perServer)
    {
        Assert.True(LicenseSeatKinds.IsValid(kind));
        Assert.Equal(perServer, LicenseSeatKinds.IsPerServer(kind));
        Assert.Null(LicenseVerifier.ValidatePayload(LicenseIssuer.Normalize(Personal(p => p with { Seats = new LicenseSeats { Count = 2, Kind = kind } }), PublisherKeys.Fingerprint(Cloud.PublicKey))));
        Assert.False(LicenseSeatKinds.IsValid("device"));
    }

    [Fact]
    public void The_new_members_are_validated_and_belong_to_format_2()
    {
        var fingerprint = PublisherKeys.Fingerprint(Cloud.PublicKey);
        Assert.Contains("userSeats", LicenseVerifier.ValidatePayload(LicenseIssuer.Normalize(Personal(p => p with { UserSeats = 0 }), fingerprint)), StringComparison.Ordinal);
        Assert.Contains("nonCommercial", LicenseVerifier.ValidatePayload(LicenseIssuer.Normalize(Personal(p => p with
        {
            NonCommercial = new LicenseNonCommercial(Now, "", Now.AddYears(1)),
        }), fingerprint)), StringComparison.Ordinal);
        Assert.Contains("nonCommercial", LicenseVerifier.ValidatePayload(LicenseIssuer.Normalize(Personal(p => p with
        {
            NonCommercial = new LicenseNonCommercial(Now, "2026-11", Now.AddDays(-1)),
        }), fingerprint)), StringComparison.Ordinal);
        var format1 = new LicensePayload { LicenseId = "L1", PluginId = Plugin, Licensee = "x", IssuedAt = Now, UserSeats = 3 };
        Assert.Equal("Format-2 fields need formatVersion 2.", LicenseVerifier.ValidatePayload(format1));
        Assert.Equal("Format-2 fields need formatVersion 2.",
            LicenseVerifier.ValidatePayload(format1 with { UserSeats = null, NonCommercial = new LicenseNonCommercial(Now, "v", Now.AddDays(1)) }));
    }

    [Fact]
    public void The_trial_fingerprint_does_not_depend_on_the_installation_and_never_contains_values()
    {
        var machine = MachineIdentity.FromValues(Hardware);
        var salt = Convert.ToBase64String(new byte[16]);
        var trial = machine.IndependentFingerprint(MachineFingerprint.TrialTag, salt, LicenseHardwarePolicy.MinIterations);
        Assert.Equal([MachineFingerprint.DiskSerial, MachineFingerprint.OsMachineId, MachineFingerprint.SystemBoard], trial.Keys.Order(StringComparer.Ordinal));
        Assert.All(trial.Values, h => Assert.Matches("^[0-9a-f]{32}$", h));
        Assert.DoesNotContain(trial.Values, h => Hardware.Values.Any(v => h.Contains(v, StringComparison.OrdinalIgnoreCase)));
        // A reinstallation (another instance key, another installation id) gives the same trial hashes; the per-licence machine hashes differ.
        var reinstalled = MachineIdentity.FromValues(Hardware, instanceKey: "another-instance-key-0123456789abcdef", virtualMachine: true);
        Assert.Equal(trial, reinstalled.IndependentFingerprint(MachineFingerprint.TrialTag, salt, LicenseHardwarePolicy.MinIterations));
        var policy = new LicenseHardwarePolicy { Salt = salt, Iterations = LicenseHardwarePolicy.MinIterations };
        Assert.NotEqual(machine.Fingerprint(policy, Instance)[MachineFingerprint.DiskSerial], machine.Fingerprint(policy, "11111111-2222-3333-4444-555555555555")[MachineFingerprint.DiskSerial]);
        // The device fingerprint uses another tag: no correlation with the trial hashes.
        var device = machine.IndependentFingerprint(MachineFingerprint.DeviceTag, salt, LicenseHardwarePolicy.MinIterations);
        Assert.NotEqual(trial[MachineFingerprint.DiskSerial], device[MachineFingerprint.DiskSerial]);
        Assert.Equal(MachineFingerprint.HashIndependent(MachineFingerprint.TrialTag, salt, LicenseHardwarePolicy.MinIterations, MachineFingerprint.DiskSerial, " wd-123456789 "),
            trial[MachineFingerprint.DiskSerial]);
    }

    [Fact]
    public void A_machine_with_only_the_instance_key_still_has_a_trial_fingerprint()
    {
        var container = MachineIdentity.FromValues(new Dictionary<string, string>(), instanceKey: "container-instance-key-0123456789abcd", container: true);
        var trial = container.IndependentFingerprint(MachineFingerprint.TrialTag, "salt-0123456789abcdef", LicenseHardwarePolicy.MinIterations);
        Assert.Equal([MachineFingerprint.InstanceKey], trial.Keys);
    }
}
