// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The resource alerts describe the machine that generates the screenshots, not the documented installation: its disk is nearly full,
/// and several generator processes push its CPU and memory over the default thresholds (90 %, 90 %, 10 % free), which put "High CPU use"
/// banners and notification counts into some languages' screenshots and not into others. Every host of the docs scenario starts with the
/// thresholds the explainer videos use: CPU 99 %, memory 99 %, free disk space 3 %. They are written into the settings row directly
/// (not through the settings page or service, which would add an audit entry to the audit screenshots), before the first alert
/// evaluation (one minute after the start; the settings cache lasts 30 seconds).
/// <para>
/// The Monitoring settings screenshots must show the documented defaults (readers copy what they see): <see cref="ShowDefaultsAsync"/>
/// puts them back for those captures only, and <see cref="QuietAgainAsync"/> restores the raised thresholds right after and resolves a
/// resource alert that the evaluator may have raised in those seconds. Both refresh the settings cache at once.
/// </para>
/// </summary>
public static class QuietResourceAlerts
{
    public const double CpuPercent = 99;
    public const double MemoryPercent = 99;
    public const double DiskFreePercent = 3;

    public static Func<DemoHost, Task> For(Action<string> log) => async host =>
    {
        try
        {
            await WriteAsync(host, CpuPercent, MemoryPercent, DiskFreePercent);
        }
        catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException or JsonException)
        {
            // A host before its first-run setup has no database yet: its alerts never run.
            log($"  resource alert thresholds not set on this host: {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
        }
    };

    /// <summary>The default thresholds (as a new installation has them), visible at once.</summary>
    public static async Task ShowDefaultsAsync(DemoHost host)
    {
        var defaults = new MonitoringSettings();
        await WriteAsync(host, defaults.CpuWarningPercent, defaults.MemoryWarningPercent, defaults.DiskFreeWarningPercent);
        ExpireCache(host);
    }

    /// <summary>The raised thresholds again, at once; a resource alert raised meanwhile is resolved.</summary>
    public static async Task QuietAgainAsync(DemoHost host)
    {
        await WriteAsync(host, CpuPercent, MemoryPercent, DiskFreePercent);
        ExpireCache(host);
        await host.WithScopeAsync(sp =>
            sp.GetRequiredService<NotificationService>().ResolveAsync("system:resource.", new HashSet<string>(), CancellationToken.None));
    }

    private static Task WriteAsync(DemoHost host, double cpu, double memory, double diskFree) => host.WithScopeAsync(async sp =>
    {
        var db = sp.GetRequiredService<IMonitoringDb>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == MonitoringSettingsStore.Key);
        var settings = (row?.Value is { Length: > 0 } json ? JsonNode.Parse(json) as JsonObject : null) ?? new JsonObject();
        settings["cpuWarningPercent"] = cpu;
        settings["memoryWarningPercent"] = memory;
        settings["diskFreeWarningPercent"] = diskFree;
        var value = settings.ToJsonString();
        if (row is null) db.Settings.Add(new SettingEntry { Key = MonitoringSettingsStore.Key, Value = value, UpdatedBy = "system" });
        else row.Value = value;
        await db.SaveChangesAsync();
    });

    /// <summary>The store keeps its settings for 30 seconds: the next read loads the row again (its load time is a private field).</summary>
    private static void ExpireCache(DemoHost host)
    {
        var store = host.Services.GetRequiredService<IMonitoringSettingsStore>();
        var field = store.GetType().GetField("loadedAt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    ?? throw new InvalidOperationException("MonitoringSettingsStore has no field loadedAt: update QuietResourceAlerts.ExpireCache.");
        field.SetValue(store, DateTimeOffset.MinValue);
    }
}
