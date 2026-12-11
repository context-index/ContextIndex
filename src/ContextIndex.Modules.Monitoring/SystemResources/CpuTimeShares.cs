// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// CPU use as Windows Task Manager shows it (Windows 11 24H2 and later, also Windows 10/11 releases with the May 2025 update):
/// the busy share of processor <em>time</em> — 100 × (1 − idle time ÷ elapsed processor time) for the whole computer and for each
/// logical processor, and a process's CPU time ÷ (elapsed time × logical processors) for a process. These are the "standard
/// metrics" Task Manager uses on its Processes, Performance and Users pages, i.e. the <c>% Processor Time</c> counters.
/// <para>
/// The frequency-scaled <c>% Processor Utility</c> counter (Task Manager's value from Windows 8 until that update, now only
/// the optional "CPU Utility" column of the Details page) is deliberately not used: it counts work relative to the nominal
/// clock, so it exceeds 100 % with turbo boost, and capping it at 100 % reports a fully loaded machine while Task Manager
/// shows e.g. 84 %. It also does not share a scale with a process's CPU time, so "other programs" would be meaningless.
/// </para>
/// Measured on a Ryzen AI 9 HX 370 (Windows 11 26H2) against Task Manager's displayed value: see docs/OBSERVABILITY.md.
/// </summary>
public static class CpuTimeShares
{
    /// <summary>
    /// Cumulative processor times in 100 ns units as <c>GetSystemTimes</c> (all processors) or
    /// <c>SystemProcessorPerformanceInformation</c> (one processor) report them; <paramref name="Kernel"/> includes the idle time.
    /// </summary>
    public readonly record struct ProcessorTimes(long Idle, long Kernel, long User)
    {
        /// <summary>Elapsed processor time (kernel + user; idle is part of kernel).</summary>
        public long Total => Kernel + User;
    }

    /// <summary>
    /// Busy share (0–100, one decimal) between two readings: (Δtotal − Δidle) ÷ Δtotal. Null when no processor time elapsed or a
    /// counter went backwards (reading from another boot, overflow), so a bogus value is never shown.
    /// </summary>
    public static double? BusyPercent(ProcessorTimes previous, ProcessorTimes current)
    {
        var total = current.Total - previous.Total;
        var idle = current.Idle - previous.Idle;
        if (total <= 0 || idle < 0 || current.Kernel < previous.Kernel || current.User < previous.User) return null;
        return Math.Round(Math.Clamp(100.0 * (total - idle) / total, 0, 100), 1);
    }

    /// <summary>
    /// A process's CPU time as a share (0–100, one decimal) of all processor time that elapsed for the host between the same two
    /// readings — Task Manager's process formula, Δprocess CPU ÷ (Δelapsed × logical processors), with the denominator taken from
    /// the same <c>GetSystemTimes</c> readings as <see cref="BusyPercent"/>, so the process share is on exactly the host's scale.
    /// </summary>
    public static double? ProcessPercent(TimeSpan processCpuDelta, ProcessorTimes previous, ProcessorTimes current)
    {
        var total = current.Total - previous.Total;
        if (total <= 0 || processCpuDelta < TimeSpan.Zero) return null;
        return Math.Round(Math.Clamp(100.0 * processCpuDelta.Ticks / total, 0, 100), 1);
    }

    /// <summary>
    /// Whole computer split into ContextIndex, other programs and idle (each 0–100, together exactly the whole computer plus
    /// idle = 100). Both inputs are time-based shares of all logical processors; the process share is limited to the host share
    /// (the two readings are taken microseconds apart, so rounding can put the process a tenth above the host).
    /// </summary>
    public static (double Process, double Others, double Idle)? Split(double? hostPercent, double? processPercent)
    {
        if (hostPercent is not { } host) return null;
        host = Math.Clamp(host, 0, 100);
        var process = Math.Clamp(processPercent ?? 0, 0, host);
        return (Math.Round(process, 1), Math.Round(host - process, 1), Math.Round(100 - host, 1));
    }
}
