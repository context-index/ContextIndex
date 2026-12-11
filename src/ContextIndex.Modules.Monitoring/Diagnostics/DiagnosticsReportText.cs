// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;

namespace ContextIndex.Modules.Monitoring.Diagnostics;

/// <summary>
/// Labels of the HTML and PDF diagnostics reports in one UI language. The web host supplies the translations (resource keys
/// <c>DiagRpt</c> + key, see <see cref="Keys"/>); without them (API clients of other hosts, tests) the English defaults are used.
/// Technical values (setting names, codes, versions, paths placeholders) are never translated.
/// </summary>
public interface IDiagnosticsReportLocalizer
{
    /// <summary>The report labels in the current UI culture.</summary>
    DiagnosticsReportText Create();
}

public sealed class DiagnosticsReportText
{
    /// <summary>English texts; placeholders as in <see cref="string.Format(IFormatProvider, string, object[])"/>.</summary>
    public static readonly IReadOnlyDictionary<string, string> Defaults = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Title"] = "ContextIndex diagnostics report",
        ["Generated"] = "Generated {0}",
        ["RedactionNote"] = "Contains no secrets, tokens, connection strings, embedding endpoints, document contents or query texts. Server paths are replaced by placeholders such as <project/folder>, <data>, <home> and <path>.",
        ["Contents"] = "Contents",
        ["Summary"] = "Summary",
        ["System"] = "System",
        ["Configuration"] = "Configuration",
        ["DatabaseStorage"] = "Database and storage",
        ["Indexing"] = "Indexing",
        ["Alerts"] = "Alerts",
        ["Resources"] = "Resources",
        ["AiRuntime"] = "AI runtime and GPU",
        ["Plugins"] = "Plugins",
        ["RecentErrors"] = "Recent errors",
        ["Version"] = "Version",
        ["Host"] = "Host",
        ["Deployment"] = "Deployment mode",
        ["OperatingSystem"] = "Operating system",
        ["Architecture"] = "Architecture",
        ["Runtime"] = "Runtime",
        ["Processors"] = "Logical processors",
        ["Modules"] = "Modules",
        ["Features"] = "Features",
        ["Findings"] = "Configuration findings",
        ["NoFindings"] = "No configuration problems found.",
        ["SystemSettings"] = "System settings",
        ["MonitoringSettings"] = "Monitoring settings",
        ["EmbeddingProfiles"] = "Embedding profiles",
        ["EmbeddingProviders"] = "Embedding providers",
        ["Database"] = "Database",
        ["Reachable"] = "Reachable",
        ["DatabaseSize"] = "Database size",
        ["Storage"] = "Storage",
        ["DataVolume"] = "Data volume (free / total)",
        ["Projects"] = "Projects",
        ["NoProjects"] = "No projects.",
        ["RecentRuns"] = "Recent indexing runs",
        ["NoRuns"] = "No indexing runs in the last 30 days.",
        ["OpenAlerts"] = "Open alerts",
        ["NoAlerts"] = "No open alerts.",
        ["Current"] = "Current values",
        ["ChartsHint"] = "Hourly averages (line) and maxima (shaded) of the last 7 days.",
        ["NoHistory"] = "No resource history recorded yet.",
        ["Gpus"] = "GPUs",
        ["NoGpus"] = "No GPU reported.",
        ["Models"] = "Models",
        ["NoAiRuntime"] = "Not available in this host.",
        ["NoPlugins"] = "No plugins discovered.",
        ["NoErrors"] = "No recent errors.",
        ["ErrorsShown"] = "The {0} most recent of {1} errors are shown; the ZIP package contains all of them.",
        ["Yes"] = "Yes",
        ["No"] = "No",
        ["Name"] = "Name",
        ["Value"] = "Value",
        ["Cpu"] = "CPU (whole computer)",
        ["ProcessCpu"] = "CPU (ContextIndex)",
        ["Memory"] = "Memory in use",
        ["DiskActive"] = "Disk active time",
        ["Gpu"] = "GPU",
        ["Temperature"] = "Hottest sensor",
        ["Average"] = "Average",
        ["Maximum"] = "Maximum",
    };

    /// <summary>The keys of the report labels.</summary>
    public static IEnumerable<string> Keys => Defaults.Keys;

    public static DiagnosticsReportText English { get; } = new(_ => null, CultureInfo.InvariantCulture, rightToLeft: false);

    private readonly Func<string, string?> lookup;

    /// <param name="lookup">The translation of a key, or null to use the English default.</param>
    /// <param name="culture">Number and date formats.</param>
    /// <param name="rightToLeft">Lay the report out right to left (Arabic).</param>
    public DiagnosticsReportText(Func<string, string?> lookup, CultureInfo culture, bool rightToLeft)
    {
        this.lookup = lookup;
        Culture = culture;
        RightToLeft = rightToLeft;
    }

    public CultureInfo Culture { get; }
    public bool RightToLeft { get; }
    /// <summary>The language code for the HTML <c>lang</c> attribute.</summary>
    public string Language => Culture.Equals(CultureInfo.InvariantCulture) ? "en" : Culture.TwoLetterISOLanguageName;

    public string this[string key] => lookup(key) is { Length: > 0 } text ? text : Defaults.TryGetValue(key, out var english) ? english : key;

    public string Format(string key, params object?[] arguments) => string.Format(Culture, this[key], arguments);

    public string Number(double value, string format = "N0") => value.ToString(format, Culture);

    public string Bytes(double? value)
    {
        if (value is not { } bytes) return "–";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var unit = 0;
        while (bytes >= 1024 && unit < units.Length - 1)
        {
            bytes /= 1024;
            unit++;
        }
        return bytes.ToString(unit == 0 || bytes >= 100 ? "0" : "0.#", Culture) + " " + units[unit];
    }

    /// <summary>A UTC time in the report: date and time with the culture's pattern and "UTC".</summary>
    public string Time(DateTimeOffset value) => value.UtcDateTime.ToString("g", Culture) + " UTC";
}
