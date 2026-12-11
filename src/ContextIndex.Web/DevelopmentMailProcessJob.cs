// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
#if DEBUG
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace ContextIndex.Web;

/// <summary>Owns the Windows command interpreter and every descendant it starts for MailDev.</summary>
[SupportedOSPlatform("windows")]
internal sealed class DevelopmentMailProcessJob : IDisposable
{
    private readonly SafeFileHandle handle = CreateJobObjectW(IntPtr.Zero, null);

    public void Attach(Process process)
    {
        // IDEs can terminate the host without running StopAsync. Its final handle still closes.
        const int extendedLimitInformation = 9;
        const uint killOnJobClose = 0x2000;
        var limits = new JobObjectExtendedLimitInformation { LimitFlags = killOnJobClose };
        if (this.handle.IsInvalid || !SetInformationJobObject(this.handle, extendedLimitInformation, ref limits,
                (uint)Marshal.SizeOf<JobObjectExtendedLimitInformation>()) || !AssignProcessToJobObject(this.handle, process.SafeHandle))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public void Dispose() => this.handle.Dispose();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass,
        ref JobObjectExtendedLimitInformation information, uint length);
}
#endif
