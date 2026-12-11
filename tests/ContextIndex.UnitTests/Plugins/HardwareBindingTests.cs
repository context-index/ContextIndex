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

/// <summary>
/// Hardware binding of seats (license format 2): one PBKDF2 hash per component, salted per license and installation, k-of-n matching on every
/// check, the rules for containers and virtual machines, and the parsers of the hardware readers. Raw identifiers never leave
/// <see cref="MachineIdentity"/>.
/// </summary>
public sealed class HardwareBindingTests
{
    private const string Plugin = "acme.lines";
    private const string Instance = "6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab";
    private const string Customer = "buyer@example.com";
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly PublisherKeyPair Publisher = PublisherKeys.Generate();

    // Distinctive raw values: none of them may ever appear in a fingerprint, a seat file or a message.
    private const string RawMachineId = "RAW-MACHINE-GUID-7d1c2f4e";
    private const string RawBoard = "RAW-BOARD-UUID-03a9b8c7";
    private const string RawDisk = "RAW-DISK-SERIAL-S4EWNX0R";

    private static readonly LicenseHardwarePolicy Policy = LicenseHardwarePolicy.Create(iterations: LicenseHardwarePolicy.MinIterations);

    private static MachineIdentity Machine(string os = RawMachineId, string board = RawBoard, string disk = RawDisk) => MachineIdentity.FromValues(
        new Dictionary<string, string> { [MachineFingerprint.OsMachineId] = os, [MachineFingerprint.SystemBoard] = board, [MachineFingerprint.DiskSerial] = disk });

    private static byte[] License(LicenseHardwarePolicy? policy = null, string licenseId = "LIC-HW") => LicenseIssuer.Issue(new LicensePayload
    {
        FormatVersion = 2, LicenseId = licenseId, Customer = new LicenseCustomer(Customer), PluginIds = [Plugin], IssuedAt = Now.AddDays(-10), ExpiresAt = Now.AddDays(100),
        Seats = new LicenseSeats { Count = 2 }, ServiceUrl = "https://licensing.example.test/", Hardware = policy ?? Policy,
    }, Publisher.PrivateKeyPem);

    private static byte[] Certificate(IReadOnlyDictionary<string, string>? machine, string subscription = "LIC-HW") => SeatFiles.IssueCertificate(new SeatCertificate
    {
        CertificateId = "SEAT-HW-" + Guid.NewGuid().ToString("N")[..6], LicenseId = subscription, SubscriptionId = subscription, PluginIds = [Plugin], Seat = 1, Email = Customer,
        InstanceId = Instance, IssuedAt = Now.AddDays(-1), Machine = machine,
    }, Publisher.PrivateKeyPem);

    private static LicenseCheck Verify(byte[] license, byte[] certificate, MachineIdentity? here) =>
        new LicenseVerifier(Publisher.PublicKey).Verify(new LicenseBundle
        {
            LicenseBytes = license, SeatCertificateBytes = [certificate], Account = new LicenseAccountConfirmation("local", Customer, true, [Customer], "any-administrator"),
        }.ToBytes(), Plugin, Instance, Now, new LicenseVerificationOptions { Machine = here });

    [Fact]
    public void An_unchanged_machine_and_one_changed_component_keep_the_seat_two_changed_components_report_hardware_changed()
    {
        var license = License();
        var certificate = Certificate(Machine().Fingerprint(Policy, Instance));

        var unchanged = Verify(license, certificate, Machine());
        Assert.Equal(PluginLicenseStates.Valid, unchanged.State);
        Assert.Equal((3, 2, 3), (unchanged.Hardware!.Matched, unchanged.Hardware.Required, unchanged.Hardware.Bound));

        // A new disk: 2 of 3 components still match (k = 2), the seat stays.
        var newDisk = Verify(license, certificate, Machine(disk: "NEW-DISK-1"));
        Assert.Equal(PluginLicenseStates.Valid, newDisk.State);
        Assert.Equal(2, newDisk.Seat!.Hardware!.Matched);

        // A new mainboard and a new disk: 1 of 3 - the seat is bound to other hardware; transfer online.
        var moved = Verify(license, certificate, Machine(board: "NEW-BOARD-1", disk: "NEW-DISK-1"));
        Assert.Equal(PluginLicenseStates.HardwareChanged, moved.State);
        Assert.False(moved.IsUsable);
        Assert.Equal((1, 2, 3), (moved.Hardware!.Matched, moved.Hardware.Required, moved.Hardware.Bound));
        Assert.Equal(1, moved.HardwareSeat!.Seat);
        Assert.Contains("1 of 3", moved.Message, StringComparison.Ordinal);

        // No machine at all (a host that cannot read hardware) never satisfies a bound seat.
        Assert.Equal(PluginLicenseStates.HardwareChanged, Verify(license, certificate, null).State);
    }

    [Fact]
    public void The_publisher_sets_k_in_the_license()
    {
        var strict = LicenseHardwarePolicy.Create(match: 3, iterations: LicenseHardwarePolicy.MinIterations);
        var license = License(strict);
        var certificate = Certificate(Machine().Fingerprint(strict, Instance));
        Assert.Equal(PluginLicenseStates.Valid, Verify(license, certificate, Machine()).State);
        Assert.Equal(PluginLicenseStates.HardwareChanged, Verify(license, certificate, Machine(disk: "NEW-DISK-2")).State);
    }

    [Fact]
    public void Hashes_differ_across_licenses_and_installations_for_the_same_machine_and_contain_no_raw_values()
    {
        var machine = Machine();
        var first = machine.Fingerprint(Policy, Instance);
        var second = machine.Fingerprint(LicenseHardwarePolicy.Create(iterations: LicenseHardwarePolicy.MinIterations), Instance);
        var otherInstallation = machine.Fingerprint(Policy, "11111111-2222-3333-4444-555555555555");
        Assert.Equal(3, first.Count);
        foreach (var component in first.Keys)
        {
            Assert.Matches("^[0-9a-f]{32}$", first[component]);
            Assert.NotEqual(first[component], second[component]);
            Assert.NotEqual(first[component], otherInstallation[component]);
        }
        // The same component value hashes differently per component name (no cross-component correlation).
        var same = MachineIdentity.FromValues(new Dictionary<string, string> { [MachineFingerprint.OsMachineId] = "X-1234", [MachineFingerprint.DiskSerial] = "X-1234" })
            .Fingerprint(Policy, Instance);
        Assert.NotEqual(same[MachineFingerprint.OsMachineId], same[MachineFingerprint.DiskSerial]);
        // Deterministic and normalized (case, surrounding spaces).
        Assert.Equal(first, Machine(os: " " + RawMachineId.ToLowerInvariant() + " ").Fingerprint(Policy, Instance));

        // Nothing that leaves the identity carries a raw value: fingerprints, ToString, seat requests.
        var request = SeatFiles.CreateRequest(new SeatActivationRequest
        {
            RequestId = "REQ-HW", LicenseId = "LIC-HW", SubscriptionId = "LIC-HW", PluginIds = [Plugin], InstanceId = Instance, Email = Customer, RequestedAt = Now,
            Machine = first,
        }, null);
        var texts = new[]
        {
            JsonSerializer.Serialize(first), machine.ToString(), Encoding.UTF8.GetString(request),
            Encoding.UTF8.GetString(Convert.FromBase64String(JsonDocument.Parse(request).RootElement.GetProperty("payload").GetString()!)),
        };
        foreach (var text in texts)
            foreach (var raw in new[] { RawMachineId, RawBoard, RawDisk })
                Assert.DoesNotContain(raw, text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("3 component(s)", machine.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Containers_and_virtual_machines_use_the_instance_key_of_the_data_folder()
    {
        var hardware = new Dictionary<string, string>
        {
            [MachineFingerprint.OsMachineId] = RawMachineId, [MachineFingerprint.SystemBoard] = RawBoard, [MachineFingerprint.DiskSerial] = RawDisk,
        };
        // A physical machine with three readable components: no instance key.
        Assert.Equal([MachineFingerprint.DiskSerial, MachineFingerprint.OsMachineId, MachineFingerprint.SystemBoard], MachineIdentity.FromValues(hardware, "key-1").Components);
        // A container: the image's machine id and the overlay disk are dropped; the host's board and the instance key bind the seat.
        var container = MachineIdentity.FromValues(hardware, "key-1", container: true);
        Assert.Equal([MachineFingerprint.InstanceKey, MachineFingerprint.SystemBoard], container.Components);
        // A virtual machine keeps its virtual hardware and adds the instance key (clones share machine ids and virtual disks).
        Assert.Equal(4, MachineIdentity.FromValues(hardware, "key-1", virtualMachine: true).Components.Count);
        // Fewer than three readable components (Linux service without root: no SMBIOS): the instance key is added.
        Assert.Contains(MachineFingerprint.InstanceKey, MachineIdentity.FromValues(new Dictionary<string, string> { [MachineFingerprint.OsMachineId] = RawMachineId,
            [MachineFingerprint.DiskSerial] = RawDisk }, "key-1").Components);

        // A container moved to another host keeps 1 of 2 components: hardware changed; a new container on the same host with the same volume keeps both.
        var license = License();
        var certificate = Certificate(container.Fingerprint(Policy, Instance));
        Assert.Equal(PluginLicenseStates.Valid, Verify(license, certificate, MachineIdentity.FromValues(hardware, "key-1", container: true)).State);
        Assert.Equal(PluginLicenseStates.HardwareChanged,
            Verify(license, certificate, MachineIdentity.FromValues(new Dictionary<string, string> { [MachineFingerprint.SystemBoard] = "OTHER-HOST" }, "key-1", container: true)).State);
        // A container without a persistent volume (a new instance key every time) loses the seat.
        Assert.Equal(PluginLicenseStates.HardwareChanged, Verify(license, certificate, MachineIdentity.FromValues(hardware, "key-2", container: true)).State);
    }

    [Fact]
    public void Licenses_validate_the_hardware_policy_and_seat_files_validate_their_bindings()
    {
        Assert.Contains("hardware.match", LicenseVerifier.ValidatePayload(LicenseVerifier.Peek(License()).Payload! with { Hardware = Policy with { Match = 5 } }),
            StringComparison.Ordinal);
        Assert.Contains("hardware.iterations", LicenseVerifier.ValidatePayload(LicenseVerifier.Peek(License()).Payload! with { Hardware = Policy with { Iterations = 1000 } }),
            StringComparison.Ordinal);
        Assert.Contains("hardware.salt", LicenseVerifier.ValidatePayload(LicenseVerifier.Peek(License()).Payload! with { Hardware = Policy with { Salt = "c2hvcnQ=" } }),
            StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => Certificate(new Dictionary<string, string> { ["mac-address"] = new string('a', 32) }));
        Assert.Throws<ArgumentException>(() => Certificate(new Dictionary<string, string> { [MachineFingerprint.DiskSerial] = RawDisk }));
        // A license without hardware policy ignores bindings in seat files (not bound to hardware).
        var unbound = LicenseIssuer.Issue(LicenseVerifier.Peek(License()).Payload! with { Hardware = null, LicenseId = "LIC-HW" }, Publisher.PrivateKeyPem);
        Assert.Equal(PluginLicenseStates.Valid, Verify(unbound, Certificate(Machine().Fingerprint(Policy, Instance)), Machine(board: "B", disk: "D")).State);
    }

    [Fact]
    public void A_hardware_transfer_request_names_what_it_replaces()
    {
        var request = new SeatActivationRequest
        {
            RequestId = "REQ-T", LicenseId = "LIC-HW", SubscriptionId = "LIC-HW", PluginIds = [Plugin], InstanceId = Instance, Email = Customer, RequestedAt = Now,
            Purpose = SeatActivationPurposes.HardwareTransfer,
        };
        Assert.Throws<ArgumentException>(() => SeatFiles.CreateRequest(request, null));
        var file = SeatFiles.CreateRequest(request with { PreviousCertificateId = "SEAT-OLD" }, null);
        Assert.Equal(("hardware-transfer", "SEAT-OLD"), (SeatFiles.ReadRequest(file).Payload!.Purpose, SeatFiles.ReadRequest(file).Payload!.PreviousCertificateId));
        Assert.Throws<ArgumentException>(() => SeatFiles.CreateRequest(request with { Purpose = "steal" }, null));
    }

    [Fact]
    public void The_smbios_parser_reads_the_system_uuid_board_serial_and_vendor()
    {
        // RawSMBIOSData: header (method, major 3, minor 4, revision, length), type 1 (system) and type 2 (baseboard) with their strings, type 127.
        var uuid = Guid.Parse("4c4c4544-0042-3510-8051-b4c04f4e3332");
        var type1 = new List<byte> { 1, 0x1B, 0x01, 0x00, 1, 2, 0, 3 };
        type1.AddRange(uuid.ToByteArray());
        type1.AddRange(new byte[] { 0x06, 0, 0 });
        type1.AddRange(Encoding.ASCII.GetBytes("QEMU\0Standard PC\0SN-1\0\0"));
        var type2 = new List<byte> { 2, 0x08, 0x02, 0x00, 1, 2, 0, 3 };
        type2.AddRange(Encoding.ASCII.GetBytes("Vendor\0Board\0BOARD-SERIAL-77\0\0"));
        var end = new byte[] { 127, 4, 0x03, 0x00, 0, 0 };
        var table = type1.Concat(type2).Concat(end).ToArray();
        var raw = new byte[] { 0, 3, 4, 0 }.Concat(BitConverter.GetBytes((uint)table.Length)).Concat(table).ToArray();
        var info = Smbios.Parse(raw)!;
        Assert.Equal(uuid.ToString(), info.SystemUuid);
        Assert.Equal("BOARD-SERIAL-77", info.BoardSerial);
        Assert.Equal(("QEMU", "Standard PC"), (info.Manufacturer, info.Product));
        Assert.True(MachineFingerprint.IsVirtual(info.Manufacturer, info.Product));
        Assert.False(MachineFingerprint.IsVirtual("Dell Inc.", "Precision 7680"));
        foreach (var placeholder in new[] { "To be filled by O.E.M.", "03000200-0400-0500-0006-000700080009", "00000000-0000-0000-0000-000000000000", "Default string", "None" })
            Assert.True(MachineFingerprint.IsPlaceholder(placeholder), placeholder);
        Assert.False(MachineFingerprint.IsPlaceholder(uuid.ToString()));
    }

    [Fact]
    public void The_linux_and_macos_disk_readers_pick_the_serial_of_the_system_disk()
    {
        var links = new List<(string Name, string Target)>
        {
            ("nvme-eui.0025385b71b1a2c3", "nvme0n1"), ("nvme-Samsung_SSD_980_PRO_1TB_S5GXNX0T123456A", "nvme0n1"),
            ("nvme-Samsung_SSD_980_PRO_1TB_S5GXNX0T123456A-part1", "nvme0n1p1"), ("ata-WDC_WD40EFRX_WD-WCC7K1234567", "sda"), ("wwn-0x50014ee2b5c6d7e8", "sda"),
        };
        Assert.Equal("S5GXNX0T123456A", LinuxDisk.ByIdSerial("nvme0n1", links));
        Assert.Equal("WD-WCC7K1234567", LinuxDisk.ByIdSerial("sda", links));
        Assert.Null(LinuxDisk.ByIdSerial("vda", links));
        const string json = """
            { "SPNVMeDataType": [ { "_name": "Apple SSD Controller", "_items": [ { "_name": "APPLE SSD AP0512Z", "device_serial": "0ba0147a2c5e8a3b", "removable_media": "no" } ] } ],
              "SPSerialATADataType": [] }
            """;
        Assert.Equal("0ba0147a2c5e8a3b", MachineFingerprint.MacDiskSerial(json));
        Assert.Null(MachineFingerprint.MacDiskSerial("""{ "SPNVMeDataType": [ { "_items": [ { "device_serial": "x1y2z3w4", "removable_media": "yes" } ] } ] }"""));
    }

    [Fact]
    public void This_machine_is_read_and_hashed_without_exposing_values()
    {
        var local = MachineIdentity.Local("unit-test-instance-key");
        Assert.All(local.Components, c => Assert.Contains(c, MachineFingerprint.ComponentNames));
        Assert.NotEmpty(local.Components);
        var fingerprint = local.Fingerprint(Policy, Instance);
        Assert.Equal(local.Components.Count, fingerprint.Count);
        Assert.Null(MachineFingerprint.Validate(fingerprint));
        if (OperatingSystem.IsWindows())
        {
            using var key = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)
                .OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            if (key?.GetValue("MachineGuid") is string guid)
            {
                Assert.Contains(MachineFingerprint.OsMachineId, local.Components);
                Assert.DoesNotContain(guid, local.ToString() + JsonSerializer.Serialize(fingerprint), StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
