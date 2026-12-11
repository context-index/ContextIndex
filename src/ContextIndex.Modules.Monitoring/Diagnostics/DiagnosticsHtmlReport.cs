// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ContextIndex.Modules.Monitoring.Diagnostics;

/// <summary>
/// The diagnostics package as one self-contained, human-readable HTML page: inline CSS, inline SVG charts, no scripts and no
/// external requests (a restrictive Content-Security-Policy meta tag enforces it). Rendered from <see cref="DiagnosticsData"/>,
/// so it shows exactly what the ZIP contains, with the same redaction. Light and dark color schemes, right to left for Arabic,
/// readable on a phone and printable.
/// </summary>
public static class DiagnosticsHtmlReport
{
    private const string Css = """
        :root{color-scheme:light dark;--bg:#fff;--fg:#1b2230;--muted:#5b6475;--line:#dce1e8;--zebra:#f6f8fa;--accent:#0b7f70;--soft:#e6f4f2;--warn:#a15c00;--err:#b91c1c}
        @media (prefers-color-scheme:dark){:root{--bg:#12161d;--fg:#e6e9ee;--muted:#9aa3b2;--line:#2b323d;--zebra:#181d25;--accent:#3cc4b0;--soft:#163430;--warn:#f0b35a;--err:#f87171}}
        *{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--fg);font:14px/1.5 system-ui,-apple-system,"Segoe UI",Roboto,"Noto Sans","Noto Sans Arabic",sans-serif}
        main{max-width:1100px;margin:0 auto;padding:24px 16px 48px}h1{font-size:24px;margin:0 0 4px}h2{font-size:18px;margin:32px 0 8px;padding-bottom:4px;border-bottom:2px solid var(--accent)}
        h3{font-size:15px;margin:20px 0 6px}.muted{color:var(--muted)}.small{font-size:12px}nav ol{columns:2 220px;padding-inline-start:20px}a{color:var(--accent)}
        .kpis{display:grid;grid-template-columns:repeat(auto-fit,minmax(160px,1fr));gap:10px;margin:16px 0}.kpi{background:var(--zebra);border:1px solid var(--line);border-radius:8px;padding:10px 12px}
        .kpi b{display:block;font-size:18px;overflow-wrap:anywhere}.scroll{overflow-x:auto;-webkit-overflow-scrolling:touch}table{border-collapse:collapse;width:100%;margin:6px 0 12px;font-size:13px}
        th,td{text-align:start;vertical-align:top;padding:5px 8px;border-bottom:1px solid var(--line)}th{background:var(--soft)}tbody tr:nth-child(even){background:var(--zebra)}
        td.num,th.num{text-align:end;font-variant-numeric:tabular-nums}.mono,code{font-family:ui-monospace,Consolas,monospace;font-size:12px;overflow-wrap:anywhere}
        .num,.mono,time{direction:ltr;unicode-bidi:isolate}.charts{display:grid;grid-template-columns:repeat(auto-fit,minmax(300px,1fr));gap:12px}
        figure{margin:0;border:1px solid var(--line);border-radius:8px;padding:10px}figcaption{font-weight:600;margin-bottom:4px}svg{width:100%;height:auto;display:block;direction:ltr}
        .area{fill:var(--soft)}.line{fill:none;stroke:var(--accent);stroke-width:1.5}.grid{stroke:var(--line);stroke-width:1}.axis{fill:var(--muted);font-size:10px}
        .sev-critical,.sev-error{color:var(--err);font-weight:600}.sev-warning{color:var(--warn);font-weight:600}
        @media print{main{max-width:none}h2{break-after:avoid}table,figure{break-inside:avoid}}
        """;

    /// <summary>The style sheet as rendered (LF line endings, the form browsers hash).</summary>
    private static readonly string StyleSheet = Core.Security.ContentSecurityPolicyHash.WithLfLineEndings(Css);

    /// <summary>
    /// The policy of the report (its meta element, and the header when it is served): nothing but its own style sheet, allowed by
    /// hash, and data: images. No scripts, no other inline styles.
    /// </summary>
    public static string ContentSecurityPolicy { get; } =
        $"default-src 'none'; style-src {Core.Security.ContentSecurityPolicyHash.Sha256(StyleSheet)}; img-src data:";

    public static string Render(DiagnosticsData data, DiagnosticsReportText text)
    {
        var p = data.Package;
        var html = new StringBuilder(64 * 1024);
        html.Append("<!doctype html><html lang=\"").Append(text.Language).Append("\" dir=\"").Append(text.RightToLeft ? "rtl" : "ltr").Append("\"><head><meta charset=\"utf-8\">")
            .Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
            .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"").Append(ContentSecurityPolicy).Append("\">")
            .Append("<title>").Append(E(text["Title"])).Append("</title><style>").Append(StyleSheet).Append("</style></head><body><main>");
        html.Append("<h1>").Append(E(text["Title"])).Append("</h1><p class=\"muted\">")
            .Append(E(text.Format("Generated", text.Time(data.GeneratedAt)))).Append(" · ContextIndex <span class=\"num\">").Append(E(Str(p, "version"))).Append("</span></p>");
        html.Append("<p class=\"small muted\">").Append(E(text["RedactionNote"])).Append("</p>");

        var sections = new (string Id, string Key)[]
        {
            ("summary", "Summary"), ("system", "System"), ("configuration", "Configuration"), ("database", "DatabaseStorage"), ("indexing", "Indexing"),
            ("alerts", "Alerts"), ("resources", "Resources"), ("ai", "AiRuntime"), ("plugins", "Plugins"), ("errors", "RecentErrors"),
        };
        html.Append("<nav aria-label=\"").Append(E(text["Contents"])).Append("\"><ol>");
        foreach (var (id, key) in sections) html.Append("<li><a href=\"#").Append(id).Append("\">").Append(E(text[key])).Append("</a></li>");
        html.Append("</ol></nav>");

        // Summary
        Heading(html, "summary", text["Summary"]);
        var database = Prop(p, "database");
        html.Append("<div class=\"kpis\">");
        Kpi(html, text["Version"], Str(p, "version"));
        Kpi(html, text["Database"], $"{Str(database, "databaseProvider")} · {YesNo(text, Prop(database, "reachable"))}");
        Kpi(html, text["DatabaseSize"], text.Bytes(Num(database, "databaseSizeBytes")));
        Kpi(html, text["Projects"], text.Number(Count(Prop(p, "projects"))));
        Kpi(html, text["OpenAlerts"], text.Number(Count(Prop(p, "openNotifications"))));
        Kpi(html, text["RecentErrors"], text.Number(Num(p, "recentErrorCount") ?? 0));
        html.Append("</div>");

        // System
        Heading(html, "system", text["System"]);
        Facts(html, text, [
            (text["Version"], Str(p, "version")), (text["Host"], Str(p, "hostKind")), (text["Deployment"], Str(p, "deploymentMode")),
            (text["OperatingSystem"], Str(p, "operatingSystem")), (text["Architecture"], Str(p, "architecture")), (text["Runtime"], Str(p, "runtime")),
            (text["Processors"], text.Number(Num(p, "processorCount") ?? 0)),
        ]);
        SubHeading(html, text["Modules"]);
        Table(html, text, Prop(p, "modules"), ["name", "version"]);

        // Configuration
        Heading(html, "configuration", text["Configuration"]);
        SubHeading(html, text["Features"]);
        Object(html, text, Prop(p, "features"));
        SubHeading(html, text["Findings"]);
        if (Count(Prop(p, "configurationFindings")) == 0) Note(html, text["NoFindings"]);
        else Table(html, text, Prop(p, "configurationFindings"), ["severity", "code", "message"]);
        SubHeading(html, text["EmbeddingProviders"]);
        Table(html, text, Prop(p, "embeddingProviders"), null);
        SubHeading(html, text["EmbeddingProfiles"]);
        Table(html, text, Prop(p, "embeddingProfiles"), null);
        SubHeading(html, text["SystemSettings"]);
        Object(html, text, Prop(p, "systemSettings"));
        SubHeading(html, text["MonitoringSettings"]);
        Object(html, text, Prop(p, "monitoringSettings"));

        // Database and storage
        Heading(html, "database", text["DatabaseStorage"]);
        var disk = Prop(Prop(p, "resources"), "disk");
        Facts(html, text, [
            (text["Database"], Str(database, "databaseProvider")), (text["Reachable"], YesNo(text, Prop(database, "reachable"))),
            (text["DatabaseSize"], text.Bytes(Num(database, "databaseSizeBytes"))), (text["Storage"], Str(database, "storageDescription")),
            (text["DataVolume"], disk.ValueKind == JsonValueKind.Object ? $"{text.Bytes(Num(disk, "freeBytes"))} / {text.Bytes(Num(disk, "totalBytes"))}" : "–"),
        ]);

        // Indexing
        Heading(html, "indexing", text["Indexing"]);
        if (Count(Prop(p, "projects")) == 0) Note(html, text["NoProjects"]);
        else Table(html, text, Prop(p, "projects"), ["id", "enabled", "indexingMode", "documents", "chunks", "embeddedChunks", "runsLast30Days", "filesFailedLast30Days", "lastRun", "lastFailure"]);
        SubHeading(html, text["RecentRuns"]);
        if (data.Runs.Count == 0) Note(html, text["NoRuns"]);
        else Rows(html, text, data.RunColumns, data.Runs.Take(50).ToList());

        // Alerts
        Heading(html, "alerts", text["Alerts"]);
        if (Count(Prop(p, "openNotifications")) == 0) Note(html, text["NoAlerts"]);
        else Table(html, text, Prop(p, "openNotifications"), ["severity", "kind", "title", "projectId", "createdAt", "updatedAt", "occurrences"]);

        // Resources
        Heading(html, "resources", text["Resources"]);
        var resources = Prop(p, "resources");
        if (resources.ValueKind == JsonValueKind.Object)
        {
            SubHeading(html, text["Current"]);
            Facts(html, text, [
                (text["Cpu"], Percent(text, Num(Prop(resources, "cpu"), "hostPercent"))), (text["ProcessCpu"], Percent(text, Num(Prop(resources, "cpu"), "processPercent"))),
                (text["Memory"], Percent(text, Num(Prop(resources, "memory"), "hostUsedPercent"))), (text["DiskActive"], Percent(text, Num(resources, "diskActivePercent"))),
                (text["Gpu"], Percent(text, Num(resources, "gpuUtilizationPercent"))),
            ]);
        }
        var summary = Prop(p, "resourceSummary");
        var series = Prop(summary, "series");
        if (Count(series) == 0) Note(html, text["NoHistory"]);
        else
        {
            Note(html, text["ChartsHint"]);
            html.Append("<div class=\"charts\">");
            foreach (var s in series.EnumerateArray()) Chart(html, text, s);
            html.Append("</div>");
        }

        // AI runtime and GPU
        Heading(html, "ai", text["AiRuntime"]);
        SubHeading(html, text["Gpus"]);
        var gpus = Prop(resources, "gpus");
        if (Count(gpus) == 0) Note(html, text["NoGpus"]);
        else Table(html, text, gpus, DiagnosticsPdfReport.GpuColumns);
        var ai = Prop(p, "aiRuntime");
        if (ai.ValueKind != JsonValueKind.Object) Note(html, text["NoAiRuntime"]);
        else
        {
            Object(html, text, ai, skip: "models");
            SubHeading(html, text["Models"]);
            Table(html, text, Prop(ai, "models"), null);
        }

        // Plugins
        Heading(html, "plugins", text["Plugins"]);
        var plugins = Prop(p, "plugins");
        if (plugins.ValueKind != JsonValueKind.Object) Note(html, text["NoAiRuntime"]);
        else
        {
            Object(html, text, plugins, skip: "items");
            if (Count(Prop(plugins, "items")) == 0) Note(html, text["NoPlugins"]);
            else Table(html, text, Prop(plugins, "items"), null);
        }

        // Recent errors
        Heading(html, "errors", text["RecentErrors"]);
        if (data.RecentErrors.Count == 0) Note(html, text["NoErrors"]);
        else
        {
            const int shown = 100;
            if (data.RecentErrors.Count > shown) Note(html, text.Format("ErrorsShown", shown, data.RecentErrors.Count));
            Rows(html, text, data.ErrorColumns, data.RecentErrors.Take(shown).ToList());
        }
        html.Append("</main></body></html>");
        return html.ToString();
    }

    // ------------------------------------------------------------------ JSON access

    internal static JsonElement Prop(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    internal static string Str(JsonElement element, string name) => Value(Prop(element, name), CultureInfo.InvariantCulture);

    internal static double? Num(JsonElement element, string name) => Prop(element, name) is { ValueKind: JsonValueKind.Number } n ? n.GetDouble() : null;

    internal static int Count(JsonElement element) => element.ValueKind == JsonValueKind.Array ? element.GetArrayLength() : 0;

    internal static string YesNo(DiagnosticsReportText text, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => text["Yes"],
        JsonValueKind.False => text["No"],
        _ => "–",
    };

    internal static string Percent(DiagnosticsReportText text, double? value) => value is { } v ? v.ToString("0.#", text.Culture) + " %" : "–";

    /// <summary>A scalar as text (numbers with the culture; nested objects as "name: value; …", arrays joined).</summary>
    internal static string Value(JsonElement value, IFormatProvider culture) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => "–",
        JsonValueKind.String => value.GetString() ?? "",
        JsonValueKind.Number => value.TryGetInt64(out var l) ? l.ToString("N0", culture) : value.GetDouble().ToString("0.###", culture),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Take(50).Select(v => Value(v, culture))),
        _ => string.Join("; ", value.EnumerateObject().Select(p => p.Name + ": " + Value(p.Value, culture))),
    };

    /// <summary>Columns of a table of objects: the requested ones that occur, or every property of the first rows.</summary>
    internal static IReadOnlyList<string> Columns(JsonElement array, IReadOnlyList<string>? columns)
    {
        var present = new List<string>();
        foreach (var row in array.EnumerateArray().Take(20))
            if (row.ValueKind == JsonValueKind.Object)
                foreach (var property in row.EnumerateObject())
                    if (!present.Contains(property.Name)) present.Add(property.Name);
        return columns is null ? present : columns.Where(present.Contains).ToList();
    }

    // ------------------------------------------------------------------ HTML pieces

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? "");

    private static void Heading(StringBuilder html, string id, string title) => html.Append("<h2 id=\"").Append(id).Append("\">").Append(E(title)).Append("</h2>");

    private static void SubHeading(StringBuilder html, string title) => html.Append("<h3>").Append(E(title)).Append("</h3>");

    private static void Note(StringBuilder html, string note) => html.Append("<p class=\"muted\">").Append(E(note)).Append("</p>");

    private static void Kpi(StringBuilder html, string label, string value) =>
        html.Append("<div class=\"kpi\"><span class=\"muted small\">").Append(E(label)).Append("</span><b class=\"num\">").Append(E(value)).Append("</b></div>");

    private static void Facts(StringBuilder html, DiagnosticsReportText text, IEnumerable<(string Label, string Value)> facts)
    {
        html.Append("<div class=\"scroll\"><table><thead><tr><th scope=\"col\">").Append(E(text["Name"])).Append("</th><th scope=\"col\">").Append(E(text["Value"]))
            .Append("</th></tr></thead><tbody>");
        foreach (var (label, value) in facts) html.Append("<tr><th scope=\"row\">").Append(E(label)).Append("</th><td>").Append(E(value)).Append("</td></tr>");
        html.Append("</tbody></table></div>");
    }

    /// <summary>An object as a name/value table (setting names stay technical: they are what the API and the configuration use).</summary>
    private static void Object(StringBuilder html, DiagnosticsReportText text, JsonElement value, string? skip = null)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            Note(html, "–");
            return;
        }
        html.Append("<div class=\"scroll\"><table><thead><tr><th scope=\"col\">").Append(E(text["Name"])).Append("</th><th scope=\"col\">").Append(E(text["Value"]))
            .Append("</th></tr></thead><tbody>");
        foreach (var property in value.EnumerateObject())
        {
            if (property.Name == skip) continue;
            html.Append("<tr><th scope=\"row\" class=\"mono\">").Append(E(property.Name)).Append("</th><td class=\"mono\">")
                .Append(E(Value(property.Value, text.Culture))).Append("</td></tr>");
        }
        html.Append("</tbody></table></div>");
    }

    private static void Table(StringBuilder html, DiagnosticsReportText text, JsonElement array, IReadOnlyList<string>? columns)
    {
        if (Count(array) == 0)
        {
            Note(html, "–");
            return;
        }
        var names = Columns(array, columns);
        html.Append("<div class=\"scroll\"><table><thead><tr>");
        foreach (var name in names) html.Append("<th scope=\"col\" class=\"mono\">").Append(E(name)).Append("</th>");
        html.Append("</tr></thead><tbody>");
        foreach (var row in array.EnumerateArray().Take(500))
        {
            html.Append("<tr>");
            foreach (var name in names)
            {
                var cell = Prop(row, name);
                var css = cell.ValueKind == JsonValueKind.Number ? "num" : name == "severity" ? "sev-" + E(cell.ToString()) : "";
                html.Append("<td class=\"").Append(css).Append("\">").Append(E(Value(cell, text.Culture))).Append("</td>");
            }
            html.Append("</tr>");
        }
        html.Append("</tbody></table></div>");
    }

    private static void Rows(StringBuilder html, DiagnosticsReportText text, IReadOnlyList<string> columns, IReadOnlyList<object?[]> rows)
    {
        html.Append("<div class=\"scroll\"><table><thead><tr>");
        foreach (var name in columns) html.Append("<th scope=\"col\" class=\"mono\">").Append(E(name)).Append("</th>");
        html.Append("</tr></thead><tbody>");
        foreach (var row in rows)
        {
            html.Append("<tr>");
            foreach (var cell in row)
            {
                var number = cell is int or long or double or float or decimal;
                html.Append("<td").Append(number ? " class=\"num\"" : "").Append('>').Append(E(Cell(cell, text))).Append("</td>");
            }
            html.Append("</tr>");
        }
        html.Append("</tbody></table></div>");
    }

    internal static string Cell(object? cell, DiagnosticsReportText text) => cell switch
    {
        null => "–",
        DateTimeOffset d => text.Time(d),
        double d => d.ToString("0.##", text.Culture),
        IFormattable f => f.ToString(null, text.Culture),
        _ => cell.ToString() ?? "",
    };

    internal static string MetricLabel(DiagnosticsReportText text, string metric) => metric switch
    {
        SystemResources.ResourceMetrics.HostCpuPercent => text["Cpu"],
        SystemResources.ResourceMetrics.ProcessCpuPercent => text["ProcessCpu"],
        SystemResources.ResourceMetrics.HostMemoryUsedPercent => text["Memory"],
        SystemResources.ResourceMetrics.DiskActivePercent => text["DiskActive"],
        SystemResources.ResourceMetrics.GpuUtilizationPercent => text["Gpu"],
        SystemResources.ResourceMetrics.TemperatureMaxCelsius => text["Temperature"],
        _ => metric,
    };

    /// <summary>Points of a summary series: (unix seconds, average, maximum).</summary>
    internal static List<(long Time, double Average, double Max)> Points(JsonElement series) =>
        Prop(series, "points").ValueKind == JsonValueKind.Array
            ? Prop(series, "points").EnumerateArray().Where(p => p.GetArrayLength() >= 3)
                .Select(p => (p[0].GetInt64(), p[1].GetDouble(), p[2].GetDouble())).ToList()
            : [];

    /// <summary>An inline SVG chart: the maxima as a shaded area, the averages as a line (with a text alternative).</summary>
    private static void Chart(StringBuilder html, DiagnosticsReportText text, JsonElement series)
    {
        var metric = Str(series, "metric");
        var points = Points(series);
        if (points.Count == 0) return;
        var celsius = metric == SystemResources.ResourceMetrics.TemperatureMaxCelsius;
        string Format(double v) => celsius ? v.ToString("0", text.Culture) + " °C" : v.ToString("0.#", text.Culture) + " %";
        var top = celsius ? Math.Max(10, Math.Ceiling(points.Max(p => p.Max) / 10) * 10) : 100;
        const double width = 600, height = 140;
        var first = points[0].Time;
        var span = Math.Max(1, points[^1].Time - first);
        string X(long t) => (width * (t - first) / span).ToString("0.#", CultureInfo.InvariantCulture);
        string Y(double v) => (height - height * Math.Clamp(v / top, 0, 1)).ToString("0.#", CultureInfo.InvariantCulture);
        var label = MetricLabel(text, metric);
        var average = points.Average(p => p.Average);
        var max = points.Max(p => p.Max);
        var summary = $"{label}: {text["Average"]} {Format(average)}, {text["Maximum"]} {Format(max)}";
        html.Append("<figure><figcaption>").Append(E(label)).Append("</figcaption>")
            .Append("<svg viewBox=\"0 0 ").Append(width.ToString(CultureInfo.InvariantCulture)).Append(' ').Append((height + 14).ToString(CultureInfo.InvariantCulture))
            .Append("\" role=\"img\" aria-label=\"").Append(E(summary)).Append("\">");
        foreach (var fraction in new[] { 0.0, 0.5, 1.0 })
            html.Append("<line class=\"grid\" x1=\"0\" x2=\"600\" y1=\"").Append(Y(top * fraction)).Append("\" y2=\"").Append(Y(top * fraction)).Append("\"/>");
        html.Append("<polygon class=\"area\" points=\"").Append(X(first)).Append(',').Append(Y(0)).Append(' ')
            .AppendJoin(' ', points.Select(p => X(p.Time) + "," + Y(p.Max))).Append(' ').Append(X(points[^1].Time)).Append(',').Append(Y(0)).Append("\"/>");
        html.Append("<polyline class=\"line\" points=\"").AppendJoin(' ', points.Select(p => X(p.Time) + "," + Y(p.Average))).Append("\"/>");
        html.Append("<text class=\"axis\" x=\"2\" y=\"10\">").Append(E(Format(top))).Append("</text>");
        html.Append("<text class=\"axis\" x=\"0\" y=\"").Append((height + 12).ToString(CultureInfo.InvariantCulture)).Append("\">")
            .Append(E(DateTimeOffset.FromUnixTimeSeconds(first).UtcDateTime.ToString("d", text.Culture))).Append("</text>");
        html.Append("<text class=\"axis\" x=\"600\" text-anchor=\"end\" y=\"").Append((height + 12).ToString(CultureInfo.InvariantCulture)).Append("\">")
            .Append(E(DateTimeOffset.FromUnixTimeSeconds(points[^1].Time).UtcDateTime.ToString("d", text.Culture))).Append("</text>");
        html.Append("</svg><p class=\"small muted\">").Append(E(summary)).Append("</p></figure>");
    }
}
