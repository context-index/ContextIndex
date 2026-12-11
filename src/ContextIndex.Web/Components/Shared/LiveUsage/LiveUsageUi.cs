// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.LiveUsage;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared.LiveUsage;

/// <summary>The texts of the live model cards (values that are not available say why instead of showing 0).</summary>
public static class LiveUsageUi
{
    public static string Percent(double? value) => value is { } v ? v.ToString("0", CultureInfo.CurrentCulture) + " %" : "–";

    /// <summary>Why a value is missing: monitoring off, not reported on this system, the GPU cannot be told apart, another server.</summary>
    public static string Unavailable(IStringLocalizer localizer, string? reason) => reason switch
    {
        LiveUnavailableReasons.MonitoringOff => localizer["LuMonitoringOff"],
        LiveUnavailableReasons.Remote => localizer["LuRemoteHint"],
        _ => localizer["LuNotAvailable"],
    };

    /// <summary>The longer explanation of <see cref="Unavailable"/> (a tooltip), or null.</summary>
    public static string? UnavailableHint(IStringLocalizer localizer, string? reason) => reason switch
    {
        LiveUnavailableReasons.NotMatched => localizer["LuNotMatchedHint"].Value,
        LiveUnavailableReasons.NoGpuMetrics => localizer["LuNoGpuMetricsHint"].Value,
        _ => null,
    };

    /// <summary>"37 % busy · 2.1 GB of 16 GB memory", with "–" for a part the GPU does not report.</summary>
    public static string GpuLoad(IStringLocalizer localizer, ContextIndex.Modules.Monitoring.SystemResources.GpuMetrics gpu)
    {
        var busy = localizer["LuGpuBusy", Percent(gpu.UtilizationPercent)].Value;
        if (gpu.MemoryUsedBytes is not { } used) return busy;
        return busy + " · " + localizer["LuGpuMemory", Ui.Bytes(used), gpu.MemoryTotalBytes is { } total ? Ui.Bytes(total) : "–"].Value;
    }

    /// <summary>
    /// Fixed-width figures for live lines whose boxes must not change size as the values change (the indexing page): the number is padded
    /// with figure spaces (the width of a tabular digit) to <paramref name="digits"/> characters, so "9 %" and "89 %" take the same room.
    /// </summary>
    public static string PadFigure(string text, int digits)
    {
        var end = 0;
        while (end < text.Length && (char.IsDigit(text[end]) || text[end] is '.' or ',' or '\u066B' or '\u066C')) end++;
        return end == 0 || end >= digits ? text : new string('\u2007', digits - end) + text;
    }

    /// <summary><see cref="Percent"/> with room for three digits ("  9 %", "100 %").</summary>
    public static string PercentFixed(double? value) => value is null ? "–" : PadFigure(Percent(value), 3);

    /// <summary><see cref="GpuLoad"/> with fixed-width figures (busy with room for three digits, the memory in use for five characters).</summary>
    public static string GpuLoadFixed(IStringLocalizer localizer, ContextIndex.Modules.Monitoring.SystemResources.GpuMetrics gpu)
    {
        var busy = localizer["LuGpuBusy", PercentFixed(gpu.UtilizationPercent)].Value;
        if (gpu.MemoryUsedBytes is not { } used) return busy;
        return busy + " · " + localizer["LuGpuMemory", PadFigure(Ui.Bytes(used), 5), gpu.MemoryTotalBytes is { } total ? Ui.Bytes(total) : "–"].Value;
    }

    /// <summary>"1,234 rows/s · 2.3 MB/s", or "None right now".</summary>
    public static string Writes(IStringLocalizer localizer, KnowledgeWriteRate rate) => !rate.Writing
        ? localizer["LuDbWritesNone"]
        : localizer["LuDbWritesValue", rate.RowsPerSecond.ToString("N0", CultureInfo.CurrentCulture), Ui.Bytes((long)Math.Round(rate.BytesPerSecond))];

    /// <summary>"Runs: 2 · 43 % done · about 3m left" ("less than a minute left", "time left not known yet").</summary>
    public static string Overall(IStringLocalizer localizer, LiveIndexing indexing) =>
        localizer["LuOverallValue", indexing.Runs.ToString(CultureInfo.CurrentCulture), Percent(indexing.Percent)].Value + " · " + Remaining(localizer, indexing.Remaining);

    public static string Remaining(IStringLocalizer localizer, TimeSpan? remaining) => remaining switch
    {
        null => localizer["LuRemainingUnknown"],
        { TotalMinutes: < 1 } => localizer["LuRemainingUnderMinute"],
        { } left => localizer["LuRemaining", Durations.Estimate(localizer, left)],
    };
}

/// <summary>
/// A live model card part: renders the circuit's shared <see cref="LiveUsageTicker"/> snapshot and re-renders only itself on every tick (no
/// polling of its own). A fixed <see cref="Snapshot"/> (tests, previews) replaces the ticker.
/// </summary>
public abstract class LiveUsageComponentBase : CultureAwareComponentBase, IDisposable
{
    private IDisposable? subscription;
    private LiveUsageTicker? ticker;

    [Inject] private IServiceProvider Services { get; set; } = default!;

    /// <summary>A fixed snapshot: no ticker.</summary>
    [Parameter] public LiveUsageSnapshot? Snapshot { get; set; }

    /// <summary>The snapshot to render (null before the first tick).</summary>
    protected LiveUsageSnapshot? Live => Snapshot ?? ticker?.Current;

    protected override void OnInitialized()
    {
        // A fixed snapshot needs no clock.
        if (Snapshot is not null) return;
        ticker = Services.GetService<LiveUsageTicker>();
        subscription = ticker?.Subscribe(OnTick);
    }

    private void OnTick()
    {
        try
        {
            _ = InvokeAsync(StateHasChanged);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public void Dispose()
    {
        subscription?.Dispose();
        subscription = null;
        GC.SuppressFinalize(this);
    }
}
