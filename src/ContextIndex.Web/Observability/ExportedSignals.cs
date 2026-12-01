// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Resources;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Modules.Monitoring.Observability;

namespace ContextIndex.Web.Observability;

/// <summary>
/// What the OpenTelemetry export sends (Administration → Observability → What is exported, <c>GET /api/v1/admin/observability/exported-signals</c>,
/// <c>contextindex observability exported</c>): the state of every signal, the metric groups with the instruments the process registered
/// (<see cref="TelemetryInstruments"/>, so a new meter appears without a list to maintain) and what never leaves the server.
/// </summary>
public sealed record ExportedSignals
{
    public required ExportedSignalStates Signals { get; init; }
    /// <summary>The groups of <see cref="TelemetryCatalog.Groups"/> in their order, with their instruments.</summary>
    public required IReadOnlyList<ExportedMetricGroup> Groups { get; init; }
    /// <summary>Data that is never exported (ids of <see cref="ExportedSignalsCatalog.NeverExported"/>).</summary>
    public required IReadOnlyList<string> NeverExported { get; init; }
    /// <summary>What the signals that are on can carry that names projects, files or people (ids of <see cref="ExportedSignalsCatalog.Notes"/>).</summary>
    public required IReadOnlyList<string> Notes { get; init; }
    /// <summary>Registered instruments of the exported meters.</summary>
    public int MetricCount { get; init; }
    /// <summary>Of them, the instruments sent now (metrics on, their set selected).</summary>
    public int ExportedMetricCount { get; init; }
}

/// <summary>Which signals leave the server now.</summary>
/// <param name="ExportActive">The export runs (endpoint, at least one signal).</param>
/// <param name="InactiveReason">disabled, no-endpoint, nothing-selected or error while it does not run; null while it runs.</param>
/// <param name="SecurityLog">
/// The security log (audit, sign-in and identity entries) goes out with the log export: <c>all</c> (minimum level Information or lower),
/// <c>partial</c> (only its entries at the minimum level and above) or <c>off</c>.
/// </param>
/// <param name="UserNamesInMetrics">Metric labels carry <c>user.name</c> (Include user names).</param>
public sealed record ExportedSignalStates(bool ExportActive, string? InactiveReason, bool Metrics, bool Traces, double TraceSampleRatio, bool Logs,
    string LogMinimumLevel, string SecurityLog, bool UserNamesInMetrics);

/// <summary>A metric group with its sets and its registered instruments.</summary>
/// <param name="Name">The English name of the group (the page shows it in the UI language).</param>
/// <param name="Selected">At least one set of the group is selected.</param>
/// <param name="Exported">Selected and the metric export runs.</param>
public sealed record ExportedMetricGroup(string Id, string Name, string Description, bool Selected, bool Exported, IReadOnlyList<ExportedMetricSet> Sets,
    IReadOnlyList<ExportedMetric> Metrics);

public sealed record ExportedMetricSet(string Id, bool Selected, int Metrics);

/// <summary>An instrument: its metric name, meter, set, kind (counter, histogram, gauge, …), unit and the description of the code.</summary>
public sealed record ExportedMetric(string Name, string Meter, string Set, string Type, string? Unit, string? Description, bool Exported);

/// <summary>Builds <see cref="ExportedSignals"/> from the settings, the export state and the registered instruments.</summary>
public static class ExportedSignalsCatalog
{
    /// <summary>
    /// Never exported (checked against the code: metric labels are ids, models, routes and outcomes; spans drop the query string and use the
    /// route template as path, no request or response body; log messages and values are redacted for secrets, header values are never logged,
    /// and the application logs no file content, prompt, answer or search text).
    /// </summary>
    public static readonly IReadOnlyList<string> NeverExported = ["file-contents", "prompts", "answers", "search-texts", "secrets"];

    /// <summary>The notes the page can show (resource keys <c>ObsExportedNote_&lt;id&gt;</c>).</summary>
    public static readonly IReadOnlyList<string> Notes = ["metric-labels", "user-names", "trace-urls", "log-records"];

    /// <summary>The states of <see cref="ExportedSignalStates.SecurityLog"/>.</summary>
    public static readonly IReadOnlyList<string> SecurityLogStates = ["all", "partial", "off"];

    private static readonly ResourceManager Texts = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);

    public static ExportedSignals Build(ObservabilitySettings settings, TelemetryExportStatus status, IReadOnlyList<TelemetryInstrument> instruments)
    {
        var metricsOn = status.Active && status.Metrics;
        var logsOn = status.Active && status.Logs;
        var level = ObservabilityLogLevels.IsValid(settings.LogMinimumLevel) ? settings.LogMinimumLevel : "Information";
        var securityLog = !logsOn ? "off" : ObservabilityLogLevels.Ordinal(level) <= ObservabilityLogLevels.Ordinal("Information") ? "all" : "partial";
        var signals = new ExportedSignalStates(status.Active, status.InactiveReason, metricsOn, status.Active && status.Traces, settings.TraceSampleRatio, logsOn,
            level, securityLog, settings.IncludeUserNames);
        var bySet = instruments.GroupBy(i => i.Set, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var groups = TelemetryCatalog.Groups.Select(group =>
        {
            var selected = group.Sets.Any(s => settings.IsSetEnabled(s.Id));
            var metrics = group.Sets.SelectMany(set => bySet.GetValueOrDefault(set.Id) ?? [])
                .Select(i => new ExportedMetric(i.Name, i.Meter, i.Set, i.Type, i.Unit, i.Description, metricsOn && settings.IsSetEnabled(i.Set)))
                .OrderBy(m => m.Meter == ContextIndexTelemetry.MeterName ? 0 : 1).ThenBy(m => m.Name, StringComparer.Ordinal).ToList();
            return new ExportedMetricGroup(group.Id, English("ObsGroup_" + group.Id), English("ObsGroupHint_" + group.Id), selected, metricsOn && selected,
                group.Sets.Select(s => new ExportedMetricSet(s.Id, settings.IsSetEnabled(s.Id), bySet.GetValueOrDefault(s.Id)?.Count ?? 0)).ToList(), metrics);
        }).ToList();
        var notes = new List<string>();
        if (metricsOn) notes.Add("metric-labels");
        if (metricsOn && settings.IncludeUserNames) notes.Add("user-names");
        if (signals.Traces) notes.Add("trace-urls");
        if (logsOn) notes.Add("log-records");
        return new ExportedSignals
        {
            Signals = signals, Groups = groups, NeverExported = NeverExported, Notes = notes,
            MetricCount = groups.Sum(g => g.Metrics.Count), ExportedMetricCount = groups.Sum(g => g.Metrics.Count(m => m.Exported)),
        };
    }

    private static string English(string key) => Texts.GetString(key, CultureInfo.InvariantCulture) ?? key;
}

/// <summary>Reads <see cref="ExportedSignals"/> for administrators (the page, the HTTP API and the CLI; a read, counted, not audited).</summary>
public sealed class ExportedSignalsService(ObservabilitySettingsStore store, TelemetryExportManager export, FeatureUsageCounters? usage = null)
{
    public async Task<ExportedSignals> GetAsync(AccessScope scope, string channel, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException("Administrator access is required.");
        var settings = await store.GetAsync(cancellationToken);
        var result = ExportedSignalsCatalog.Build(settings, export.Status, TelemetryInstruments.Snapshot());
        usage?.Count(FeatureUsageKeys.Feature, "observability.exported-signals.viewed." + (channel is "api" ? "api" : "ui"));
        return result;
    }
}
