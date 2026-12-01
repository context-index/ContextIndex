// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ContextIndex.Core.Diagnostics;

/// <summary>
/// The <c>ContextIndex</c> meter and activity source (System.Diagnostics). Instruments cost nothing without a listener; the web
/// host subscribes when the OpenTelemetry export is switched on (docs/OBSERVABILITY.md). Every module records into this one
/// meter so a single <c>AddMeter("ContextIndex")</c> collects everything.
/// </summary>
public static class ContextIndexTelemetry
{
    public const string MeterName = "ContextIndex";
    public const string ActivitySourceName = "ContextIndex";

    public static readonly Meter Meter = new(MeterName, Versioning.ProductInfo.Current.Version);
    public static readonly ActivitySource ActivitySource = new(ActivitySourceName, Versioning.ProductInfo.Current.Version);

    /// <summary>Bucket boundaries (seconds) for request and operation durations (OpenTelemetry semantic conventions).</summary>
    public static readonly IReadOnlyList<double> DurationBuckets = [0.005, 0.01, 0.025, 0.05, 0.075, 0.1, 0.25, 0.5, 0.75, 1, 2.5, 5, 7.5, 10, 30, 60];

    /// <summary>Bucket boundaries (seconds) for long operations (indexing runs, model loads, backups).</summary>
    public static readonly IReadOnlyList<double> LongDurationBuckets = [0.1, 0.5, 1, 2.5, 5, 10, 30, 60, 120, 300, 600, 1800, 3600, 7200];

    /// <summary>Bucket boundaries for token counts (OpenTelemetry GenAI semantic conventions).</summary>
    public static readonly IReadOnlyList<double> TokenBuckets = [1, 4, 16, 64, 256, 1024, 4096, 16384, 65536, 262144, 1048576];

    public static Histogram<double> Seconds(string name, string description, IReadOnlyList<double>? buckets = null) =>
        Meter.CreateHistogram(name, "s", description, tags: null, advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = buckets ?? DurationBuckets });
}

/// <summary>
/// Labels that depend on an administrator option (Administration → Observability). Off by default: metrics carry project ids,
/// never user names, unless an administrator allows it.
/// </summary>
public static class TelemetryLabels
{
    private static volatile bool includeUserNames;

    /// <summary>Adds <c>user.name</c> to HTTP API, MCP and chat metrics.</summary>
    public static bool IncludeUserNames
    {
        get => includeUserNames;
        set => includeUserNames = value;
    }

    /// <summary>"anonymous" for missing names; otherwise the name, at most 64 characters.</summary>
    public static string UserName(string? name) => string.IsNullOrWhiteSpace(name) ? "anonymous" : name.Length <= 64 ? name : name[..64];
}
