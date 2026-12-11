// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Runtime.InteropServices;

namespace ContextIndex.Infrastructure.Resources;

/// <summary>
/// Windows: the GPU scheduling priority class of the ContextIndex process (WDDM, any vendor). With the setting <c>BackgroundPriority</c> on,
/// the process's GPU work (embedding, chat) is scheduled below normal, so the desktop compositor, browsers and other applications get the GPU
/// first when they need it; an idle GPU still runs ContextIndex's work at full speed. Other operating systems have no such per-process
/// class: nothing happens there (the GPU limit's pauses still apply).
/// </summary>
public static class GpuSchedulingPriority
{
    private const int BelowNormal = 1; // D3DKMT_SCHEDULINGPRIORITYCLASS_BELOW_NORMAL
    private const int Normal = 2;      // D3DKMT_SCHEDULINGPRIORITYCLASS_NORMAL
    private static readonly Lock Gate = new();
    private static bool? applied;

    /// <summary>The class set last ("below-normal", "normal"), or null when not set (not Windows, or the call failed).</summary>
    public static string? Current { get; private set; }

    /// <summary>Sets below-normal (<paramref name="background"/>) or normal GPU scheduling priority once per change; never throws.</summary>
    public static void Apply(bool background)
    {
        if (!OperatingSystem.IsWindows()) return;
        lock (Gate)
        {
            if (applied == background) return;
            applied = background;
            try
            {
                if (!NativeLibrary.TryLoad("gdi32.dll", typeof(GpuSchedulingPriority).Assembly, DllImportSearchPath.System32, out var library)
                    || !NativeLibrary.TryGetExport(library, "D3DKMTSetProcessSchedulingPriorityClass", out var export))
                {
                    Current = null;
                    return;
                }
                var set = Marshal.GetDelegateForFunctionPointer<SetPriorityClass>(export);
                using var process = System.Diagnostics.Process.GetCurrentProcess();
                var status = set(process.Handle, background ? BelowNormal : Normal);
                Current = status == 0 ? (background ? "below-normal" : "normal") : null;
                Core.Resources.ResourceLimits.GpuSchedulingPriority = Current;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or MarshalDirectiveException)
            {
                Current = null;
            }
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int SetPriorityClass(IntPtr process, int priority);
}
