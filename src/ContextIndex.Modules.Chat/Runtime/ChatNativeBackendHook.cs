// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;

namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>
/// The process-wide hook through which the native llama.cpp setup asks the execution provider pack (<c>execution-providers</c> extension
/// point) for another build, once per process before the first chat model loads (set by the host; null: Vulkan or the CPU).
/// </summary>
public static class ChatNativeBackendHook
{
    // The devices are asked for by every status call and plan: a few seconds are remembered (the pack's state is read from files).
    private static readonly TimeSpan DevicesLifetime = TimeSpan.FromSeconds(5);
    private static readonly Lock DevicesGate = new();
    private static (DateTime At, IReadOnlyList<GpuDevice> Devices)? remembered;
    private static Func<IReadOnlyList<GpuDevice>>? deviceProbe;
    private static bool refreshing;

    public static Func<ChatNativeBackend?>? Selector { get; set; }

    /// <summary>
    /// The GPUs llama.cpp can use through the pack's build although the Vulkan probe lists none (a CUDA-only installation: Docker with the
    /// driver capabilities <c>compute,utility</c>, notebooks). Empty while no pack has a ready build.
    /// </summary>
    public static Func<IReadOnlyList<GpuDevice>>? DeviceProbe
    {
        get => deviceProbe;
        set
        {
            deviceProbe = value;
            Reset();
        }
    }

    /// <summary>
    /// Told when the build the pack chose could not be loaded and the models run on the CPU (build name, reason): the host reports it as a
    /// fallback of the pack. Set by the host.
    /// </summary>
    public static Action<string, string>? Failed { get; set; }

    /// <summary>
    /// The devices (see <see cref="DeviceProbe"/>). The first call after <see cref="Reset"/> asks the pack; later calls return what was found
    /// and ask again in the background once it is a few seconds old (the answer may read nvidia-smi: status calls never wait for it).
    /// </summary>
    public static IReadOnlyList<GpuDevice> Devices()
    {
        var probe = deviceProbe;
        if (probe is null) return [];
        lock (DevicesGate)
        {
            if (remembered is { } known)
            {
                if (DateTime.UtcNow - known.At >= DevicesLifetime && !refreshing)
                {
                    refreshing = true;
                    _ = Task.Run(() =>
                    {
                        var fresh = Ask(probe);
                        lock (DevicesGate)
                        {
                            if (ReferenceEquals(deviceProbe, probe) && remembered is not null) remembered = (DateTime.UtcNow, fresh);
                            refreshing = false;
                        }
                    });
                }
                return known.Devices;
            }
        }
        var devices = Ask(probe);
        lock (DevicesGate) remembered = (DateTime.UtcNow, devices);
        return devices;
    }

    private static IReadOnlyList<GpuDevice> Ask(Func<IReadOnlyList<GpuDevice>> probe)
    {
        try { return probe() ?? []; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
    }

    /// <summary>Forgets the remembered devices (a pack was installed, selected or removed).</summary>
    public static void Reset()
    {
        lock (DevicesGate)
        {
            remembered = null;
            refreshing = false;
        }
    }

    public static ChatNativeBackend? Select()
    {
        try { return Selector?.Invoke(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    /// <summary>Reports that the pack's build could not be loaded (never throws).</summary>
    public static void ReportFailure(string backend, string reason)
    {
        try { Failed?.Invoke(backend, reason); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
    }
}
