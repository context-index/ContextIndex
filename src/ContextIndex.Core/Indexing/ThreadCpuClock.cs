// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ContextIndex.Core.Indexing;

/// <summary>
/// The CPU time (user and kernel) of one thread, readable from any thread: Windows <c>GetThreadTimes</c> on a handle of the thread, Linux
/// <c>clock_gettime</c> on the thread's CPU clock (<c>pthread_getcpuclockid</c>). <see cref="Current"/> is the clock of the calling thread (made
/// once per thread); null where the platform has no such clock (macOS) or the call failed. A clock of a thread that has ended keeps its last
/// reading.
/// </summary>
internal sealed partial class ThreadCpuClock
{
    [ThreadStatic] private static ThreadCpuClock? current;
    [ThreadStatic] private static bool unavailable;
    private static int failed;

    private readonly ThreadHandle? handle;
    private readonly int clockId;
    private long last;

    private ThreadCpuClock(ThreadHandle? handle, int clockId)
    {
        this.handle = handle;
        this.clockId = clockId;
    }

    /// <summary>True where threads have a CPU clock (Windows, Linux) and it has worked so far.</summary>
    public static bool IsSupported => (OperatingSystem.IsWindows() || OperatingSystem.IsLinux()) && Volatile.Read(ref failed) == 0;

    /// <summary>The calling thread's clock, or null (unsupported platform, or the native call failed).</summary>
    public static ThreadCpuClock? Current
    {
        get
        {
            if (current is not null || unavailable) return current;
            current = Create();
            unavailable = current is null;
            return current;
        }
    }

    /// <summary>CPU time of the thread so far, in 100 ns ticks (the last reading when it cannot be read any more).</summary>
    public long ReadTicks()
    {
        long ticks;
        if (handle is not null)
        {
            if (!GetThreadTimes(handle, out _, out _, out var kernel, out var user)) return Volatile.Read(ref last);
            ticks = kernel + user;
        }
        else
        {
            if (clock_gettime(clockId, out var time) != 0) return Volatile.Read(ref last);
            ticks = (long)time.Seconds * TimeSpan.TicksPerSecond + (long)time.Nanoseconds / 100;
        }
        Volatile.Write(ref last, ticks);
        return ticks;
    }

    private static ThreadCpuClock? Create()
    {
        if (!IsSupported) return null;
        try
        {
            ThreadCpuClock clock;
            if (OperatingSystem.IsWindows())
            {
                var handle = OpenThread(ThreadQueryLimitedInformation, false, GetCurrentThreadId());
                if (handle.IsInvalid)
                {
                    handle.Dispose();
                    return Failed();
                }
                clock = new ThreadCpuClock(handle, 0);
            }
            else
            {
                if (pthread_getcpuclockid(pthread_self(), out var id) != 0) return Failed();
                clock = new ThreadCpuClock(null, id);
            }
            clock.ReadTicks();
            return clock;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
        {
            return Failed();
        }
    }

    private static ThreadCpuClock? Failed()
    {
        Volatile.Write(ref failed, 1);
        return null;
    }

    private const uint ThreadQueryLimitedInformation = 0x0800;

    /// <summary>A thread handle, closed when the clock is no longer used (also after the thread ended).</summary>
    private sealed class ThreadHandle() : SafeHandleZeroOrMinusOneIsInvalid(true)
    {
        protected override bool ReleaseHandle() => CloseHandle(handle);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Timespec
    {
        public nint Seconds;
        public nint Nanoseconds;
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial ThreadHandle OpenThread(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint threadId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetThreadTimes(ThreadHandle thread, out long creationTime, out long exitTime, out long kernelTime, out long userTime);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("libc")]
    private static partial nuint pthread_self();

    [LibraryImport("libc")]
    private static partial int pthread_getcpuclockid(nuint thread, out int clockId);

    [LibraryImport("libc")]
    private static partial int clock_gettime(int clockId, out Timespec time);
}
