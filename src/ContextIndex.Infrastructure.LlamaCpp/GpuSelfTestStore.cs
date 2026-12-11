// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.Infrastructure.LlamaCpp;

/// <summary>
/// The GPU self-test results, remembered in <c>&lt;models&gt;/.gpu-selftest.json</c> per device, driver version, application version and
/// full/partial offload: a device that failed (or was slower than the CPU) stays on the CPU until one of them changes or an administrator
/// retries; a device that passed is not tested again.
/// </summary>
public sealed class GpuSelfTestStore(string directory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly string AppVersion =
        typeof(GpuSelfTestStore).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";
    private readonly Lock gate = new();

    public string FilePath => Path.Combine(directory, ".gpu-selftest.json");

    public static string Key(GpuDevice device, bool allLayers) => string.Create(CultureInfo.InvariantCulture,
        $"{device.Name}|{device.VendorId:X4}:{device.DeviceId:X4}|driver {device.DriverVersion}|app {AppVersion}|{(allLayers ? "full" : "partial")}");

    public GpuSelfTest? Find(string key)
    {
        lock (gate) return Read().GetValueOrDefault(key);
    }

    /// <summary>
    /// The device failed to load a model or to run the self-test (not merely slower): llama.cpp must not touch it again (it is left out of the
    /// visible devices and the automatic choice) until the driver or application version changes or an administrator retries.
    /// </summary>
    public GpuSelfTest? Blocked(GpuDevice device)
    {
        lock (gate)
        {
            var all = Read();
            return new[] { Key(device, true), Key(device, false) }.Select(all.GetValueOrDefault)
                .FirstOrDefault(t => t is { Passed: false, Reason: GpuFallbackReasons.LoadFailed or GpuFallbackReasons.SelfTestFailed });
        }
    }

    public void Save(string key, GpuSelfTest result)
    {
        lock (gate)
        {
            var all = Read();
            all[key] = result;
            Write(all);
        }
    }

    /// <summary>Forgets every result (Retry GPU).</summary>
    public void Clear()
    {
        lock (gate)
        {
            try { File.Delete(FilePath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private Dictionary<string, GpuSelfTest> Read()
    {
        try
        {
            if (!File.Exists(FilePath)) return new(StringComparer.Ordinal);
            return JsonSerializer.Deserialize<Dictionary<string, GpuSelfTest>>(File.ReadAllText(FilePath), Json) is { } values
                ? new Dictionary<string, GpuSelfTest>(values, StringComparer.Ordinal) : new(StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(StringComparer.Ordinal);
        }
    }

    private void Write(Dictionary<string, GpuSelfTest> values)
    {
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(values, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not remembered: the device is tested again after a restart.
        }
    }
}
