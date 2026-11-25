using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Monitoring;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The resource alerts describe the machine that generates the screenshots, not the documented installation: its disk is nearly full,
/// and several generator processes push its CPU and memory over the default thresholds (90 %, 90 %, 10 % free), which put "High CPU use"
/// banners and notification counts into some languages' screenshots and not into others. Every host of the docs scenario starts with the
/// thresholds the explainer videos use: CPU 99 %, memory 99 %, free disk space 3 %. They are written into the settings row directly
/// (not through the settings page or service, which would add an audit entry to the audit screenshots), before the first alert
/// evaluation (one minute after the start; the settings cache lasts 30 seconds). The Monitoring settings screenshots show these values.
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
            await host.WithScopeAsync(async sp =>
            {
                var db = sp.GetRequiredService<IMonitoringDb>();
                var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == MonitoringSettingsStore.Key);
                var settings = (row?.Value is { Length: > 0 } json ? JsonNode.Parse(json) as JsonObject : null) ?? new JsonObject();
                settings["cpuWarningPercent"] = CpuPercent;
                settings["memoryWarningPercent"] = MemoryPercent;
                settings["diskFreeWarningPercent"] = DiskFreePercent;
                var value = settings.ToJsonString();
                if (row is null) db.Settings.Add(new SettingEntry { Key = MonitoringSettingsStore.Key, Value = value, UpdatedBy = "system" });
                else row.Value = value;
                await db.SaveChangesAsync();
            });
        }
        catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException or JsonException)
        {
            // A host before its first-run setup has no database yet: its alerts never run.
            log($"  resource alert thresholds not set on this host: {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
        }
    };
}
