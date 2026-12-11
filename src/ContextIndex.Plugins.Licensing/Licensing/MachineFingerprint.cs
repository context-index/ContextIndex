// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace ContextIndex.Plugins.Licensing;

/// <summary>
/// The hardware binding policy of a format-2 license (signed by the publisher): how many of the bound hardware components must still
/// match (<see cref="Match"/>, the <c>k</c> of k-of-n) and the parameters of the component hashes. The <see cref="Salt"/> is random per
/// subscription (renewals keep it, so seats survive a renewal), which makes the hashes of the same machine differ between licenses.
/// </summary>
public sealed record LicenseHardwarePolicy
{
    public const int DefaultMatch = 2;
    /// <summary>PBKDF2-HMAC-SHA256 iterations per component (the OWASP recommendation for PBKDF2-SHA256).</summary>
    public const int DefaultIterations = 600_000;
    public const int MinIterations = 100_000;
    public const int MaxIterations = 10_000_000;

    /// <summary>How many of the bound components must match on every check (1-4; default 2: one replaced component keeps the seat).</summary>
    public int Match { get; init; } = DefaultMatch;
    /// <summary>Base64 of 16-64 random bytes, chosen by the publisher for the subscription.</summary>
    public string Salt { get; init; } = "";
    /// <summary>PBKDF2 iterations (<see cref="MinIterations"/>-<see cref="MaxIterations"/>).</summary>
    public int Iterations { get; init; } = DefaultIterations;

    /// <summary>A new policy with a random salt (the publisher tool calls it once per subscription).</summary>
    public static LicenseHardwarePolicy Create(int match = DefaultMatch, int iterations = DefaultIterations) =>
        new() { Match = match, Salt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)), Iterations = iterations };

    /// <summary>Why the policy is not valid, or null.</summary>
    public string? Validate()
    {
        if (Match is < 1 or > 4) return "hardware.match must be between 1 and 4.";
        if (Iterations is < MinIterations or > MaxIterations) return $"hardware.iterations must be between {MinIterations} and {MaxIterations}.";
        try
        {
            if (Convert.FromBase64String(Salt ?? "").Length is < 16 or > 64) return "hardware.salt must be Base64 of 16-64 bytes.";
        }
        catch (FormatException)
        {
            return "hardware.salt must be Base64 of 16-64 bytes.";
        }
        return null;
    }
}

/// <summary>How the hardware binding of a seat compares with this machine.</summary>
/// <param name="Matched">Bound components whose hash is the same on this machine.</param>
/// <param name="Required">Components that must match (<see cref="LicenseHardwarePolicy.Match"/>, at most <paramref name="Bound"/>).</param>
/// <param name="Bound">Components the seat is bound to.</param>
/// <param name="Components">The names of the bound components (never values).</param>
public sealed record LicenseHardwareMatch(int Matched, int Required, int Bound, IReadOnlyList<string> Components)
{
    public bool Satisfied => Bound > 0 && Matched >= Required;
}

/// <summary>
/// The hardware identity of this machine for seat binding. The raw identifiers are read into memory only, once per process: they are never
/// stored, sent, logged or audited, and this type never exposes them (not even through <see cref="ToString"/>). What leaves the process is
/// <see cref="Fingerprint"/>: one hash per component, PBKDF2-HMAC-SHA256 with the license's salt, the installation id and the component
/// name, so the hashes cannot be brute-forced cheaply from small serial-number spaces and cannot be correlated across licenses or
/// installations.
/// <para>Components (<see cref="MachineFingerprint"/> lists the exact sources per operating system):</para>
/// <list type="bullet">
/// <item><c>os-machine-id</c>: the operating system's machine id.</item>
/// <item><c>system-board</c>: the SMBIOS system UUID (the mainboard serial when the UUID is a placeholder).</item>
/// <item><c>disk-serial</c>: the serial number of the disk holding the operating system.</item>
/// <item><c>instance-key</c>: a random key in the installation's data folder; added in containers, virtual machines and on machines with
/// fewer than three readable hardware components, so the data folder must be on persistent storage there.</item>
/// </list>
/// </summary>
public sealed class MachineIdentity
{
    private static readonly Lazy<HardwareSnapshot> LocalHardware = new(MachineFingerprint.ReadLocal, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly ConcurrentDictionary<string, MachineIdentity> LocalByKey = new(StringComparer.Ordinal);

    private readonly IReadOnlyDictionary<string, string> values;
    private readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> fingerprints = new(StringComparer.Ordinal);

    private MachineIdentity(IReadOnlyDictionary<string, string> values, bool container, bool virtualMachine)
    {
        this.values = values;
        InContainer = container;
        IsVirtualMachine = virtualMachine;
    }

    /// <summary>The component names this machine provides (never values), sorted.</summary>
    public IReadOnlyList<string> Components => values.Keys.Order(StringComparer.Ordinal).ToList();

    /// <summary>This process runs in a container (Docker, Podman, Kubernetes, containerd, LXC).</summary>
    public bool InContainer { get; }

    /// <summary>The machine is a virtual machine (detected from the SMBIOS vendor and product, or the hypervisor flag).</summary>
    public bool IsVirtualMachine { get; }

    /// <summary>
    /// This machine, with the installation's persistent <paramref name="instanceKey"/> (from the data folder; null when the caller has none).
    /// The hardware is read once per process.
    /// </summary>
    public static MachineIdentity Local(string? instanceKey) =>
        LocalByKey.GetOrAdd(instanceKey ?? "", key => Create(LocalHardware.Value, key.Length == 0 ? null : key));

    /// <summary>An identity from given component values (tests, and the rules for containers and virtual machines).</summary>
    public static MachineIdentity FromValues(IReadOnlyDictionary<string, string> hardware, string? instanceKey = null, bool container = false, bool virtualMachine = false) =>
        Create(new HardwareSnapshot(hardware, container, virtualMachine), instanceKey);

    private static MachineIdentity Create(HardwareSnapshot hardware, string? instanceKey)
    {
        var selected = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in hardware.Values)
        {
            if (name == MachineFingerprint.InstanceKey || !MachineFingerprint.ComponentNames.Contains(name) || string.IsNullOrWhiteSpace(value)) continue;
            // In a container the OS machine id is baked into the image (or shared by every container of it) and the disk is the host's
            // overlay: neither identifies the installation. The system board (the host's, when readable) and the instance key do.
            if (hardware.Container && name is MachineFingerprint.OsMachineId or MachineFingerprint.DiskSerial) continue;
            selected[name] = value;
        }
        if (!string.IsNullOrWhiteSpace(instanceKey) && (hardware.Container || hardware.VirtualMachine || selected.Count < 3))
            selected[MachineFingerprint.InstanceKey] = instanceKey;
        return new MachineIdentity(selected, hardware.Container, hardware.VirtualMachine);
    }

    /// <summary>
    /// The fingerprint for a license and installation: component name → hash (32 lower-case hex characters). Cached per policy and
    /// installation (the derivation is deliberately slow).
    /// </summary>
    public IReadOnlyDictionary<string, string> Fingerprint(LicenseHardwarePolicy policy, string instanceId)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
        var instance = instanceId.Trim().ToLowerInvariant();
        return fingerprints.GetOrAdd($"{policy.Salt}\u0001{policy.Iterations}\u0001{instance}", _ =>
            values.ToDictionary(v => v.Key, v => MachineFingerprint.Hash(policy, instance, v.Key, v.Value), StringComparer.Ordinal));
    }

    /// <summary>
    /// A fingerprint that does NOT depend on the installation: the same hardware gives the same hashes after a reinstallation (the trial
    /// fingerprint <c>trialMachine</c> and the device fingerprint <c>device</c> of the ContextIndex cloud). Each component is hashed with
    /// PBKDF2-HMAC-SHA256 and the salt <c>&lt;tag&gt;|&lt;salt&gt;|&lt;component&gt;</c>; the instance key (it lives in the data folder, so a
    /// reinstallation replaces it) is left out unless it is the only component. Cached per tag, salt and iterations.
    /// </summary>
    /// <param name="tag"><see cref="MachineFingerprint.TrialTag"/> or <see cref="MachineFingerprint.DeviceTag"/>.</param>
    /// <param name="salt">The service's salt (the trial policy's per-plugin salt, the deployment-wide device salt).</param>
    public IReadOnlyDictionary<string, string> IndependentFingerprint(string tag, string salt, int iterations)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        ArgumentNullException.ThrowIfNull(salt);
        var rounds = Math.Clamp(iterations, LicenseHardwarePolicy.MinIterations, LicenseHardwarePolicy.MaxIterations);
        return fingerprints.GetOrAdd($"independent|{tag}|{salt}|{rounds}", _ =>
        {
            var hardware = values.Where(v => v.Key != MachineFingerprint.InstanceKey).ToList();
            var selected = hardware.Count > 0 ? hardware : values.ToList();
            return selected.ToDictionary(v => v.Key, v => MachineFingerprint.HashIndependent(tag, salt, rounds, v.Key, v.Value), StringComparer.Ordinal);
        });
    }

    /// <summary>The component names and flags; never the values.</summary>
    public override string ToString() =>
        $"machine ({values.Count} component(s): {string.Join(", ", Components)}{(InContainer ? "; container" : "")}{(IsVirtualMachine ? "; virtual machine" : "")})";

    internal sealed record HardwareSnapshot(IReadOnlyDictionary<string, string> Values, bool Container, bool VirtualMachine);
}

/// <summary>
/// Hardware fingerprints of seats: hashing, k-of-n matching and the readers of the hardware identifiers.
/// <para>Sources per operating system (read without administrator rights where the system allows it):</para>
/// <list type="table">
/// <item><term>Windows</term><description><c>os-machine-id</c>: <c>HKLM\SOFTWARE\Microsoft\Cryptography\MachineGuid</c> (64-bit view);
/// <c>system-board</c>: the SMBIOS type-1 system UUID from <c>GetSystemFirmwareTable('RSMB')</c>, the type-2 baseboard serial when the UUID is a
/// placeholder; <c>disk-serial</c>: the serial number of the physical disk holding the system volume
/// (<c>IOCTL_STORAGE_GET_DEVICE_NUMBER</c> on the system drive, then <c>IOCTL_STORAGE_QUERY_PROPERTY</c> on <c>\\.\PhysicalDriveN</c>).</description></item>
/// <item><term>Linux</term><description><c>os-machine-id</c>: <c>/etc/machine-id</c> (else <c>/var/lib/dbus/machine-id</c>); <c>system-board</c>:
/// <c>/sys/class/dmi/id/product_uuid</c>, else <c>board_serial</c> (both readable by root only: a service running as another user has no
/// <c>system-board</c> and gets the instance key instead); <c>disk-serial</c>: the disk holding <c>/</c> (from <c>/proc/self/mountinfo</c>, through
/// device-mapper and partitions to the whole disk), its <c>/sys/block/&lt;disk&gt;/device/serial</c> or the serial in its
/// <c>/dev/disk/by-id</c> name.</description></item>
/// <item><term>macOS</term><description><c>os-machine-id</c>: <c>IOPlatformUUID</c>; <c>system-board</c>: <c>IOPlatformSerialNumber</c> (both from
/// <c>ioreg -rd1 -c IOPlatformExpertDevice</c>); <c>disk-serial</c>: the serial of the first internal NVMe or SATA disk
/// (<c>system_profiler SPNVMeDataType SPSerialATADataType -json</c>).</description></item>
/// </list>
/// <para>
/// Virtual machines report what the hypervisor gives them (the VM's SMBIOS UUID, its virtual disk, the guest's machine id), so each VM is a
/// machine of its own and a clone needs its own seat; because virtual disks often have no serial and clones share the machine id, the
/// instance key is added as well. Containers drop the machine id and the disk (image-baked or shared) and use the host's system board when
/// readable plus the instance key: the data folder must be a persistent volume, or every new container is a new machine.
/// Placeholder values of cheap boards and hypervisors ("To be filled by O.E.M.", all zeros, ...) are ignored.
/// </para>
/// </summary>
public static partial class MachineFingerprint
{
    public const string OsMachineId = "os-machine-id";
    public const string SystemBoard = "system-board";
    public const string DiskSerial = "disk-serial";
    public const string InstanceKey = "instance-key";

    /// <summary>The components a fingerprint may have.</summary>
    public static readonly IReadOnlyList<string> ComponentNames = [OsMachineId, SystemBoard, DiskSerial, InstanceKey];

    /// <summary>The version tag inside every salt (a new derivation gets a new tag, so old and new hashes never collide).</summary>
    public const string DerivationTag = "contextindex-machine/1";

    /// <summary>
    /// PBKDF2-HMAC-SHA256 of one normalized component value (trimmed, upper case) with the salt
    /// <c>contextindex-machine/1|&lt;license salt&gt;|&lt;installation id&gt;|&lt;component&gt;</c>; the first 16 bytes as lower-case hex.
    /// </summary>
    public static string Hash(LicenseHardwarePolicy policy, string instanceId, string component, string value)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var salt = Encoding.UTF8.GetBytes($"{DerivationTag}|{policy.Salt}|{instanceId.Trim().ToLowerInvariant()}|{component}");
        var password = Encoding.UTF8.GetBytes(value.Trim().ToUpperInvariant());
        try
        {
            return Convert.ToHexStringLower(Rfc2898DeriveBytes.Pbkdf2(password, salt, policy.Iterations, HashAlgorithmName.SHA256, 16));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
        }
    }

    /// <summary>The derivation tag of the instance-independent trial fingerprint (<c>trialMachine</c> of the ContextIndex cloud's trials).</summary>
    public const string TrialTag = "contextindex-trial/1";

    /// <summary>The derivation tag of the device fingerprint the ContextIndex cloud uses for abuse signals (trials, purchases, refunds).</summary>
    public const string DeviceTag = "contextindex-device/1";

    /// <summary>
    /// PBKDF2-HMAC-SHA256 of one normalized component value (trimmed, upper case) with the salt <c>&lt;tag&gt;|&lt;salt&gt;|&lt;component&gt;</c>
    /// (no installation id); the first 16 bytes as lower-case hex.
    /// </summary>
    public static string HashIndependent(string tag, string salt, int iterations, string component, string value)
    {
        var saltBytes = Encoding.UTF8.GetBytes($"{tag}|{salt}|{component}");
        var password = Encoding.UTF8.GetBytes(value.Trim().ToUpperInvariant());
        try
        {
            return Convert.ToHexStringLower(Rfc2898DeriveBytes.Pbkdf2(password, saltBytes, iterations, HashAlgorithmName.SHA256, 16));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
        }
    }

    /// <summary>
    /// k-of-n matching: at least <paramref name="k"/> (at most the number of bound components, at least 1) of the bound component hashes are
    /// the same on this machine. Hashes are compared in constant time.
    /// </summary>
    public static LicenseHardwareMatch Compare(IReadOnlyDictionary<string, string> bound, IReadOnlyDictionary<string, string>? current, int k)
    {
        ArgumentNullException.ThrowIfNull(bound);
        var matched = current is null ? 0 : bound.Count(b => current.TryGetValue(b.Key, out var value) && FixedEquals(value, b.Value));
        return new LicenseHardwareMatch(matched, Math.Clamp(k, 1, Math.Max(1, bound.Count)), bound.Count, bound.Keys.Order(StringComparer.Ordinal).ToList());
    }

    private static bool FixedEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

    /// <summary>Two fingerprints are the same binding (same components, same hashes).</summary>
    public static bool SameBinding(IReadOnlyDictionary<string, string>? a, IReadOnlyDictionary<string, string>? b) =>
        a is null ? b is null : b is not null && a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var v) && string.Equals(v, x.Value, StringComparison.Ordinal));

    /// <summary>Why a fingerprint is not valid, or null (1-4 known components, 32 lower-case hex characters each).</summary>
    public static string? Validate(IReadOnlyDictionary<string, string>? machine)
    {
        if (machine is null) return null;
        if (machine.Count is 0 or > 4) return "machine: 1-4 components.";
        foreach (var (name, hash) in machine)
        {
            if (!ComponentNames.Contains(name)) return $"machine: unknown component '{name}'.";
            if (!SeatBinding.IsHostFingerprint(hash)) return $"machine: component '{name}' must be 32 lower-case hex characters.";
        }
        return null;
    }

    // ------------------------------------------------------------------------------------------------ readers

    internal static MachineIdentity.HardwareSnapshot ReadLocal()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var virtualMachine = false;
        var container = DetectContainer();
        try
        {
            if (OperatingSystem.IsWindows()) virtualMachine = ReadWindows(values);
            else if (OperatingSystem.IsLinux()) virtualMachine = ReadLinux(values);
            else if (OperatingSystem.IsMacOS()) virtualMachine = ReadMac(values);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception or ExternalException or ArgumentException or JsonException)
        {
            // Components that cannot be read are left out: the k-of-n matching tolerates missing components.
        }
        return new MachineIdentity.HardwareSnapshot(values, container, virtualMachine);
    }

    [SupportedOSPlatform("windows")]
    private static bool ReadWindows(Dictionary<string, string> values)
    {
        using (var hklm = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64))
        using (var crypto = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
            Put(values, OsMachineId, crypto?.GetValue("MachineGuid") as string);
        var virtualMachine = false;
        if (Smbios.ReadWindowsTable() is { } table && Smbios.Parse(table) is { } smbios)
        {
            Put(values, SystemBoard, IsPlaceholder(smbios.SystemUuid) ? smbios.BoardSerial : smbios.SystemUuid);
            virtualMachine = IsVirtual(smbios.Manufacturer, smbios.Product);
        }
        Put(values, DiskSerial, WindowsDisk.SystemDiskSerial());
        return virtualMachine;
    }

    private static bool ReadLinux(Dictionary<string, string> values)
    {
        Put(values, OsMachineId, ReadFile("/etc/machine-id") ?? ReadFile("/var/lib/dbus/machine-id"));
        var uuid = ReadFile("/sys/class/dmi/id/product_uuid");
        Put(values, SystemBoard, IsPlaceholder(uuid) ? ReadFile("/sys/class/dmi/id/board_serial") : uuid);
        Put(values, DiskSerial, LinuxDisk.RootDiskSerial());
        var cpu = ReadFile("/proc/cpuinfo") ?? "";
        return IsVirtual(ReadFile("/sys/class/dmi/id/sys_vendor"), ReadFile("/sys/class/dmi/id/product_name")) || HypervisorFlag().IsMatch(cpu);
    }

    private static bool ReadMac(Dictionary<string, string> values)
    {
        var platform = Run("/usr/sbin/ioreg", "-rd1 -c IOPlatformExpertDevice") ?? "";
        string? Field(string name) =>
            Regex.Match(platform, $"\"{name}\" = <?\"([^\"]+)\"", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)) is { Success: true } m ? m.Groups[1].Value : null;
        Put(values, OsMachineId, Field("IOPlatformUUID"));
        Put(values, SystemBoard, Field("IOPlatformSerialNumber"));
        Put(values, DiskSerial, MacDiskSerial(Run("/usr/sbin/system_profiler", "SPNVMeDataType SPSerialATADataType -json -detailLevel mini", TimeSpan.FromSeconds(15))));
        return IsVirtual(Field("manufacturer"), Field("model"));
    }

    /// <summary>The serial of the first internal disk in the JSON of <c>system_profiler SPNVMeDataType SPSerialATADataType -json</c>.</summary>
    internal static string? MacDiskSerial(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var document = JsonDocument.Parse(json);
        foreach (var section in new[] { "SPNVMeDataType", "SPSerialATADataType" })
        {
            if (!document.RootElement.TryGetProperty(section, out var controllers) || controllers.ValueKind != JsonValueKind.Array) continue;
            foreach (var controller in controllers.EnumerateArray())
            {
                if (!controller.TryGetProperty("_items", out var disks) || disks.ValueKind != JsonValueKind.Array) continue;
                foreach (var disk in disks.EnumerateArray())
                {
                    var external = (disk.TryGetProperty("removable_media", out var removable) && removable.GetString() == "yes")
                                   || (disk.TryGetProperty("detachable_drive", out var detachable) && detachable.GetString() == "yes");
                    if (!external && disk.TryGetProperty("device_serial", out var serial) && serial.GetString() is { Length: > 0 } text && !IsPlaceholder(text)) return text;
                }
            }
        }
        return null;
    }

    private static string? Run(string file, string arguments, TimeSpan? timeout = null)
    {
        if (!File.Exists(file)) return null;
        var start = new ProcessStartInfo(file, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        using var process = Process.Start(start);
        if (process is null) return null;
        var output = process.StandardOutput.ReadToEndAsync();
        _ = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(timeout ?? TimeSpan.FromSeconds(5)))
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { /* exited meanwhile */ }
            return null;
        }
        return process.ExitCode == 0 ? output.GetAwaiter().GetResult() : null;
    }

    internal static string? ReadFile(string path)
    {
        try { return File.Exists(path) && File.ReadAllText(path).Trim() is { Length: > 0 } text ? text : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static void Put(Dictionary<string, string> values, string name, string? value)
    {
        var text = value?.Trim().Trim('\0').Trim();
        if (string.IsNullOrEmpty(text) || IsPlaceholder(text)) return;
        values[name] = text;
    }

    /// <summary>Placeholder values of cheap boards and hypervisors that say nothing about the machine.</summary>
    internal static bool IsPlaceholder(string? value) => value is null || value.Trim().Length < 4 || PlaceholderPattern().IsMatch(value.Trim());

    internal static bool IsVirtual(string? manufacturer, string? product) => VirtualPattern().IsMatch($"{manufacturer} {product}");

    private static bool DetectContainer()
    {
        if (string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase)) return true;
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KUBERNETES_SERVICE_HOST"))) return true;
        if (!OperatingSystem.IsLinux()) return false;
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("container"))) return true;
        if (File.Exists("/.dockerenv") || File.Exists("/run/.containerenv")) return true;
        return ContainerCgroupPattern().IsMatch(ReadFile("/proc/1/cgroup") ?? "");
    }

    [GeneratedRegex(@"^(0+|f+|[0-]+|[f-]+|to be filled by o\.?e\.?m\.?|default string|none|n/?a|not (applicable|specified|available|present)|system serial number|base ?board serial number|chassis serial number|serial ?number|0123456789|123456789|1234567890|03000200-0400-0500-0006-000700080009)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderPattern();

    [GeneratedRegex(@"vmware|virtualbox|innotek|qemu|kvm|xen|bochs|parallels|bhyve|hyper-?v|virtual machine|amazon ec2|google compute engine|openstack|apple virtualization",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VirtualPattern();

    [GeneratedRegex(@"^flags\s*:.*\bhypervisor\b", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex HypervisorFlag();

    [GeneratedRegex(@"docker|kubepods|containerd|libpod|lxc", RegexOptions.CultureInvariant)]
    private static partial Regex ContainerCgroupPattern();
}

/// <summary>The SMBIOS fields the fingerprint uses (system UUID, baseboard serial, system manufacturer and product).</summary>
internal sealed record SmbiosInfo(string? SystemUuid, string? BoardSerial, string? Manufacturer, string? Product);

/// <summary>Reads the raw SMBIOS table (Windows) and parses the structures of type 1 (system) and 2 (baseboard).</summary>
internal static partial class Smbios
{
    private const uint RawSmbiosProvider = 0x52534D42; // 'RSMB'

    [SupportedOSPlatform("windows")]
    internal static byte[]? ReadWindowsTable()
    {
        var size = GetSystemFirmwareTable(RawSmbiosProvider, 0, null, 0);
        if (size is 0 or > 1024 * 1024) return null;
        var buffer = new byte[size];
        return GetSystemFirmwareTable(RawSmbiosProvider, 0, buffer, size) == size ? buffer : null;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial uint GetSystemFirmwareTable(uint provider, uint tableId, [Out] byte[]? buffer, uint size);

    /// <summary>
    /// Parses a <c>RawSMBIOSData</c> block (8-byte header: calling method, major, minor, DMI revision, table length; then the structures).
    /// </summary>
    internal static SmbiosInfo? Parse(byte[] raw)
    {
        if (raw.Length < 8) return null;
        int major = raw[1], minor = raw[2];
        var length = (int)Math.Min(BitConverter.ToUInt32(raw, 4), (uint)(raw.Length - 8));
        var table = raw.AsSpan(8, length);
        string? uuid = null, board = null, manufacturer = null, product = null;
        var position = 0;
        while (position + 4 <= table.Length)
        {
            var type = table[position];
            var formatted = table[position + 1];
            if (formatted < 4 || position + formatted > table.Length) break;
            var structure = table.Slice(position, formatted);
            var strings = Strings(table, position + formatted, out var next);
            if (type == 1)
            {
                manufacturer ??= Text(structure, strings, 4);
                product ??= Text(structure, strings, 5);
                if (formatted >= 0x19 && uuid is null)
                {
                    var bytes = structure.Slice(8, 16);
                    // SMBIOS 2.6 and later store the first three fields little-endian (like System.Guid); earlier versions big-endian.
                    uuid = (major > 2 || (major == 2 && minor >= 6) ? new Guid(bytes) : new Guid(bytes, bigEndian: true)).ToString();
                }
            }
            else if (type == 2)
            {
                board ??= Text(structure, strings, 7);
            }
            else if (type == 127)
            {
                break;
            }
            position = next;
        }
        return new SmbiosInfo(uuid, board, manufacturer, product);
    }

    private static string? Text(ReadOnlySpan<byte> structure, List<string> strings, int offset) =>
        offset < structure.Length && structure[offset] is > 0 and var index && index <= strings.Count ? strings[index - 1].Trim() : null;

    /// <summary>The strings after a structure's formatted area (ended by two zero bytes); <paramref name="next"/> is the next structure.</summary>
    private static List<string> Strings(ReadOnlySpan<byte> table, int start, out int next)
    {
        var strings = new List<string>();
        var position = start;
        if (position + 1 < table.Length && table[position] == 0 && table[position + 1] == 0)
        {
            next = position + 2;
            return strings;
        }
        while (position < table.Length)
        {
            var end = table[position..].IndexOf((byte)0);
            if (end < 0) break;
            strings.Add(Encoding.ASCII.GetString(table.Slice(position, end)));
            position += end + 1;
            if (position < table.Length && table[position] == 0)
            {
                next = position + 1;
                return strings;
            }
        }
        next = table.Length;
        return strings;
    }
}

/// <summary>The serial number of the physical disk holding the Windows system volume (no administrator rights needed).</summary>
[SupportedOSPlatform("windows")]
internal static partial class WindowsDisk
{
    private const uint IoctlStorageGetDeviceNumber = 0x002D1080;
    private const uint IoctlStorageQueryProperty = 0x002D1400;
    private const uint FileShareReadWrite = 0x3;
    private const uint OpenExisting = 3;

    internal static string? SystemDiskSerial()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory);
        if (root is not { Length: >= 2 } || root[1] != ':') return null;
        int number;
        using (var volume = CreateFile($@"\\.\{root[0]}:", 0, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero))
        {
            if (volume.IsInvalid) return null;
            var device = new byte[12]; // STORAGE_DEVICE_NUMBER { DeviceType, DeviceNumber, PartitionNumber }
            if (!DeviceIoControl(volume, IoctlStorageGetDeviceNumber, null, 0, device, device.Length, out var returned, IntPtr.Zero) || returned < 8) return null;
            number = BitConverter.ToInt32(device, 4);
        }
        using var disk = CreateFile($@"\\.\PhysicalDrive{number}", 0, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (disk.IsInvalid) return null;
        var query = new byte[12]; // STORAGE_PROPERTY_QUERY { StorageDeviceProperty = 0, PropertyStandardQuery = 0 }
        var descriptor = new byte[4096];
        if (!DeviceIoControl(disk, IoctlStorageQueryProperty, query, query.Length, descriptor, descriptor.Length, out var size, IntPtr.Zero) || size < 28) return null;
        var offset = BitConverter.ToInt32(descriptor, 20); // STORAGE_DEVICE_DESCRIPTOR.SerialNumberOffset
        if (offset <= 0 || offset >= size) return null;
        var end = Array.IndexOf(descriptor, (byte)0, offset, size - offset);
        var serial = Encoding.ASCII.GetString(descriptor, offset, (end < 0 ? size : end) - offset).Trim();
        return serial.Length == 0 ? null : serial;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, byte[]? input, int inputSize, [Out] byte[] output, int outputSize, out int returned,
        IntPtr overlapped);
}

/// <summary>The serial number of the disk holding the Linux root file system.</summary>
internal static class LinuxDisk
{
    internal static string? RootDiskSerial()
    {
        var device = RootDevice(MachineFingerprint.ReadFile("/proc/self/mountinfo"));
        if (device is null) return null;
        var disk = WholeDisk(device);
        if (disk is null) return null;
        var serial = MachineFingerprint.ReadFile($"/sys/block/{disk}/device/serial") ?? MachineFingerprint.ReadFile($"/sys/block/{disk}/serial");
        if (!MachineFingerprint.IsPlaceholder(serial)) return serial;
        if (!Directory.Exists("/dev/disk/by-id")) return null;
        var links = Directory.EnumerateFileSystemEntries("/dev/disk/by-id")
            .Select(p => (Name: Path.GetFileName(p), Target: new FileInfo(p).LinkTarget))
            .Where(x => x.Target is not null)
            .Select(x => (x.Name, Path.GetFileName(x.Target!)))
            .ToList();
        return ByIdSerial(disk, links);
    }

    /// <summary>The kernel name of the block device mounted at <c>/</c> ("sda2", "nvme0n1p3", "dm-0"), from <c>/proc/self/mountinfo</c>.</summary>
    internal static string? RootDevice(string? mountinfo)
    {
        foreach (var line in (mountinfo ?? "").Split('\n'))
        {
            var fields = line.Split(' ');
            if (fields.Length < 5 || fields[4] != "/") continue;
            try
            {
                var target = new DirectoryInfo($"/sys/dev/block/{fields[2]}").LinkTarget;
                return target is null ? null : Path.GetFileName(target.TrimEnd('/'));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
        return null;
    }

    /// <summary>The whole disk of a partition or a device-mapper device (the first disk below it).</summary>
    private static string? WholeDisk(string device)
    {
        for (var depth = 0; depth < 4; depth++)
        {
            var slaves = $"/sys/block/{device}/slaves";
            if (Directory.Exists(slaves) && Directory.EnumerateFileSystemEntries(slaves).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).FirstOrDefault() is { } below)
            {
                device = below;
                continue;
            }
            if (Directory.Exists($"/sys/block/{device}")) return device;
            // A partition: /sys/class/block/<partition> links into its disk's directory.
            var target = new DirectoryInfo($"/sys/class/block/{device}").LinkTarget;
            if (target is null) return null;
            var parent = Path.GetFileName(Path.GetDirectoryName(target.TrimEnd('/')));
            if (parent is null || parent == device) return null;
            device = parent;
        }
        return null;
    }

    /// <summary>
    /// The serial in the <c>/dev/disk/by-id</c> name of <paramref name="disk"/> (<c>ata-MODEL_SERIAL</c>, <c>nvme-MODEL_SERIAL</c>, ...):
    /// whole-disk links only; world-wide names and EUIs are skipped.
    /// </summary>
    internal static string? ByIdSerial(string disk, IReadOnlyList<(string Name, string Target)> links)
    {
        foreach (var prefix in new[] { "nvme-", "ata-", "scsi-", "usb-", "mmc-", "virtio-" })
        {
            var name = links.Where(l => l.Target == disk && l.Name.StartsWith(prefix, StringComparison.Ordinal) && !l.Name.Contains("-part", StringComparison.Ordinal)
                                        && !l.Name.StartsWith("nvme-eui.", StringComparison.Ordinal) && !l.Name.StartsWith("nvme-nvme.", StringComparison.Ordinal))
                .Select(l => l.Name).Order(StringComparer.Ordinal).FirstOrDefault();
            if (name is null) continue;
            var body = name[prefix.Length..];
            var underscore = body.LastIndexOf('_');
            var serial = underscore >= 0 ? body[(underscore + 1)..] : body;
            if (!MachineFingerprint.IsPlaceholder(serial)) return serial;
        }
        return null;
    }
}
