// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// Turns the Windows GPU performance counters (WDDM 2.x, any vendor) into per-adapter values the way Task Manager does:
/// <c>GPU Engine(pid_*_luid_*_phys_*_eng_N_engtype_T)\Utilization Percentage</c> is summed over processes per engine, the
/// adapter's utilization is its busiest engine, and per engine type the busiest engine of that type is reported.
/// </summary>
internal static partial class WindowsGpu
{
    /// <param name="ProcessUtilization">The busiest engine of the adapter counting only this process's work (ContextIndex's own share).</param>
    internal sealed record Adapter(string Luid, double? Utilization, IReadOnlyList<GpuEngineMetrics> Engines, long? Dedicated, long? Shared,
        double? ProcessUtilization = null);

    /// <summary>A parsed engine instance name: adapter, engine (physical adapter / engine index) and engine type code.</summary>
    internal readonly record struct EngineKey(string Luid, string Engine, string Type);

    /// <summary>
    /// "pid_1234_luid_0x00000000_0x00017216_phys_0_eng_3_engtype_Copy" → (0x00000000_0x00017216, 0/3, copy); null for other names.
    /// The same instances repeat every second, so callers pass a cache.
    /// </summary>
    internal static EngineKey? ParseEngine(string instance)
    {
        var luid = instance.IndexOf("luid_", StringComparison.Ordinal);
        var phys = instance.IndexOf("_phys_", StringComparison.Ordinal);
        var eng = instance.IndexOf("_eng_", StringComparison.Ordinal);
        var type = instance.IndexOf("_engtype_", StringComparison.Ordinal);
        if (luid < 0 || phys < luid || eng < phys || type < eng) return null;
        return new EngineKey(Normalize(instance[(luid + 5)..phys]), instance[(phys + 6)..eng] + "/" + instance[(eng + 5)..type], EngineType(instance[(type + 9)..]));
    }

    internal static List<Adapter> Aggregate(IEnumerable<(string Instance, double Value)> engines, IEnumerable<(string Instance, double Value)> dedicated,
        IEnumerable<(string Instance, double Value)> shared, Dictionary<string, EngineKey?>? cache = null, int? processId = null)
    {
        // (adapter, engine index) → (type, summed utilization over processes)
        var perEngine = new Dictionary<(string Luid, string Engine), (string Type, double Sum)>();
        // (adapter, engine index) → this process's utilization (instances "pid_<id>_luid_…")
        var ownPrefix = "pid_" + (processId ?? Environment.ProcessId).ToString(CultureInfo.InvariantCulture) + "_";
        var ownEngine = new Dictionary<(string Luid, string Engine), double>();
        if (cache is { Count: > 20_000 }) cache.Clear();
        foreach (var (instance, value) in engines)
        {
            EngineKey? parsed;
            if (cache is null) parsed = ParseEngine(instance);
            else if (!cache.TryGetValue(instance, out parsed)) cache[instance] = parsed = ParseEngine(instance);
            if (parsed is not { } engine) continue;
            var key = (engine.Luid, engine.Engine);
            perEngine[key] = perEngine.TryGetValue(key, out var current) ? (engine.Type, current.Sum + value) : (engine.Type, value);
            if (instance.StartsWith(ownPrefix, StringComparison.Ordinal)) ownEngine[key] = ownEngine.GetValueOrDefault(key) + value;
        }
        var luids = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var key in perEngine.Keys) luids.Add(key.Luid);
        var dedicatedByLuid = SumByAdapter(dedicated, luids);
        var sharedByLuid = SumByAdapter(shared, luids);
        var list = new List<Adapter>();
        var byAdapter = perEngine.GroupBy(e => e.Key.Luid, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(e => e.Value).ToList(), StringComparer.Ordinal);
        foreach (var luid in luids)
        {
            var mine = byAdapter.TryGetValue(luid, out var found) ? found : [];
            var byType = mine.GroupBy(e => e.Type, StringComparer.Ordinal)
                .Select(g => new GpuEngineMetrics(g.Key, Math.Round(Math.Min(100, g.Max(e => e.Sum)), 1)))
                .OrderBy(e => TypeOrder(e.Type)).ThenBy(e => e.Type, StringComparer.Ordinal).ToList();
            var own = ownEngine.Where(e => e.Key.Luid == luid).Select(e => e.Value).DefaultIfEmpty(0).Max();
            list.Add(new Adapter(luid, mine.Count == 0 ? null : Math.Round(Math.Min(100, mine.Max(e => e.Sum)), 1), byType,
                dedicatedByLuid.TryGetValue(luid, out var d) ? d : null, sharedByLuid.TryGetValue(luid, out var s) ? s : null,
                mine.Count == 0 ? null : Math.Round(Math.Min(100, own), 1)));
        }
        return list;
    }

    private static Dictionary<string, long> SumByAdapter(IEnumerable<(string Instance, double Value)> values, SortedSet<string> luids)
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (instance, value) in values)
        {
            var match = AdapterInstance().Match(instance);
            if (!match.Success) continue;
            var luid = Normalize(match.Groups["luid"].Value);
            luids.Add(luid);
            result[luid] = result.GetValueOrDefault(luid) + (long)value;
        }
        return result;
    }

    /// <summary>Stable engine type codes (Task Manager shows the driver's names; the UI localizes these).</summary>
    internal static string EngineType(string raw)
    {
        var type = raw.ToLowerInvariant();
        if (type == "3d" || type.StartsWith("graphics", StringComparison.Ordinal)) return "3d";
        if (type.StartsWith("compute", StringComparison.Ordinal) || type == "cuda") return "compute";
        if (type.StartsWith("copy", StringComparison.Ordinal)) return "copy";
        if (type.StartsWith("videodecode", StringComparison.Ordinal) || type.StartsWith("nvdec", StringComparison.Ordinal)) return "video-decode";
        if (type.StartsWith("videoencode", StringComparison.Ordinal) || type.StartsWith("nvenc", StringComparison.Ordinal)) return "video-encode";
        return "other";
    }

    internal static int TypeOrder(string type) => type switch
    {
        "3d" => 0,
        "compute" => 1,
        "copy" => 2,
        "video-decode" => 3,
        "video-encode" => 4,
        _ => 5,
    };

    /// <summary>"0x00000000_0x00017216" in lower case (counter instances and the registry use different casing).</summary>
    internal static string Normalize(string luid) => luid.ToLowerInvariant();

    internal static string Luid(long value) =>
        string.Create(CultureInfo.InvariantCulture, $"0x{(uint)(value >> 32):x8}_0x{(uint)value:x8}");

    /// <summary>The driver version as Windows shows it ("32.0.15.9184"), null when the driver reports none (0.0.0.0).</summary>
    internal static string? DriverVersionText(ulong value) =>
        value == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"{value >> 48}.{(value >> 32) & 0xFFFF}.{(value >> 16) & 0xFFFF}.{value & 0xFFFF}");

    /// <summary>"0x00000000_0x00028dca" → the 64-bit LUID (high part first), or null.</summary>
    internal static long? ParseLuid(string luid)
    {
        var parts = luid.Split('_');
        if (parts.Length != 2 || !parts[0].StartsWith("0x", StringComparison.OrdinalIgnoreCase) || !parts[1].StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return null;
        if (!uint.TryParse(parts[0][2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var high)
            || !uint.TryParse(parts[1][2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var low)) return null;
        return ((long)high << 32) | low;
    }

    /// <summary>A display adapter as DXGI registered it (name, memory sizes); software adapters are flagged.</summary>
    internal sealed record AdapterInfo(string Luid, string Name, long? DedicatedBytes, long? SharedBytes, bool Software, int? VendorId = null);

    /// <summary>
    /// Adapters from <c>HKLM\SOFTWARE\Microsoft\DirectX\{adapter}</c> (written by DXGI for every adapter it enumerates; readable
    /// without elevation): description, LUID, dedicated video memory and shared system memory. Entries of adapters that are no
    /// longer present simply do not match a counter instance.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static Dictionary<string, AdapterInfo> RegisteredAdapters()
    {
        var result = new Dictionary<string, AdapterInfo>(StringComparer.Ordinal);
        using var directX = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\DirectX");
        if (directX is null) return result;
        foreach (var name in directX.GetSubKeyNames())
        {
            using var key = directX.OpenSubKey(name);
            if (key?.GetValue("AdapterLuid") is not long luid || key.GetValue("Description") is not string description) continue;
            var vendor = key.GetValue("VendorId") is int v ? v : -1;
            var info = new AdapterInfo(Luid(luid), description.Trim(), AsLong(key.GetValue("DedicatedVideoMemory")), AsLong(key.GetValue("SharedSystemMemory")),
                Software: vendor == 0x1414 || description.Contains("Basic Render", StringComparison.OrdinalIgnoreCase), vendor >= 0 ? vendor : null);
            result[info.Luid] = info;
        }
        return result;

        static long? AsLong(object? value) => value switch
        {
            long l when l > 0 => l,
            int i when i > 0 => (uint)i,
            _ => null,
        };
    }

    [GeneratedRegex(@"luid_(?<luid>0x[0-9A-Fa-f]+_0x[0-9A-Fa-f]+)")]
    private static partial Regex AdapterInstance();
}
