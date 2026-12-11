// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Usage;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.Indexing.Engine;

/// <summary>
/// Anonymous usage counts of the indexing pipeline (opt-in usage statistics, feature usage section): only allow-listed keys
/// (<c>feature:indexing.*</c> in feature-usage-keys.json) with bucketed numbers and device classes; never a path, a name, an id or an exact
/// count. Nothing is counted while usage statistics or their feature usage are off (<see cref="FeatureUsageCounters.Enabled"/>).
/// </summary>
public static class IndexingUsage
{
    private static FeatureUsageCounters? Counters(IServiceProvider? services) => services?.GetService<FeatureUsageCounters>();

    private static void Count(IServiceProvider? services, string name) => Counters(services)?.Count(FeatureUsageKeys.Feature, name);

    public static void Paused(IServiceProvider? services) => Count(services, "indexing.paused");
    public static void Resumed(IServiceProvider? services) => Count(services, "indexing.resumed");
    public static void Cancelled(IServiceProvider? services) => Count(services, "indexing.cancelled");
    /// <summary>A run continued work of an earlier unfinished run from its checkpoints.</summary>
    public static void RecoveredFromCheckpoint(IServiceProvider? services) => Count(services, "indexing.checkpoint-resume");

    /// <summary>The knobs a run used: parse workers and embedding sessions (automatic or set, bucketed), the overlap and the scope opt-in.</summary>
    public static void RunConfiguration(IServiceProvider? services, int parseWorkers, bool parseWorkersAutomatic, bool overlapFiles, bool embeddingScope)
    {
        Count(services, "indexing.parse-workers." + (parseWorkersAutomatic ? "auto" : "manual"));
        Count(services, "indexing.parse-workers." + WorkerBucket(parseWorkers));
        Count(services, "indexing.embedding-overlap." + (overlapFiles ? "files" : "after-files"));
        if (embeddingScope) Count(services, "indexing.embedding-scope-skip");
    }

    public static void EmbeddingSessions(IServiceProvider? services, int sessions, bool automatic)
    {
        Count(services, "indexing.embedding-sessions." + (automatic ? "auto" : "manual"));
        Count(services, "indexing.embedding-sessions." + SessionBucket(sessions));
    }

    /// <summary>Throughput of a stage of a run with enough work to measure (files per second, or texts per second per device class).</summary>
    public static void Throughput(IServiceProvider? services, string stage, string? deviceKind, double perSecond)
    {
        if (perSecond <= 0 || double.IsNaN(perSecond)) return;
        var device = deviceKind is EmbeddingDeviceKinds.Cpu or EmbeddingDeviceKinds.Gpu or EmbeddingDeviceKinds.Remote ? deviceKind : EmbeddingDeviceKinds.Unknown;
        Count(services, stage == IndexStages.Embed
            ? $"indexing.throughput.embed.{device}.{RateBucket(perSecond)}"
            : $"indexing.throughput.{stage}.{RateBucket(perSecond)}");
    }

    public static void VectorIndex(IServiceProvider? services, string outcome) => Count(services, "indexing.vector-index." + outcome);

    /// <summary>A run with large files: streamed (above 16 MB), skipped for their size, or with chunks beyond the per-file embedding limit.</summary>
    public static void LargeFiles(IServiceProvider? services, bool streamed, bool skippedForSize, bool embeddingLimit)
    {
        if (streamed) Count(services, "indexing.large-files.streamed");
        if (skippedForSize) Count(services, "indexing.large-files.skipped-size");
        if (embeddingLimit) Count(services, "indexing.large-files.embedding-limit");
    }

    /// <summary>A run with attachments: the types it indexed (pdf, word, powerpoint, excel, image) and why it skipped some (no counts, no names).</summary>
    public static void Attachments(IServiceProvider? services, IEnumerable<string> indexedTypes, IEnumerable<string> skipReasons)
    {
        foreach (var type in indexedTypes)
            if (AttachmentTypes.All.Contains(type)) Count(services, "indexing.attachments.indexed." + type);
        foreach (var reason in skipReasons)
        {
            var key = reason switch
            {
                FileLimitReasons.Encrypted => "encrypted",
                FileLimitReasons.Unreadable => "unreadable",
                FileLimitReasons.AttachmentSize => "too-large",
                _ => null,
            };
            if (key is not null) Count(services, "indexing.attachments.skipped." + key);
        }
    }

    public static void Scheduler(IServiceProvider? services, bool plugin, bool fellBack)
    {
        if (fellBack) Count(services, "indexing.embedding-scheduler.fallback");
        else if (plugin) Count(services, "indexing.embedding-scheduler.plugin");
    }

    /// <summary>A stage on a device pool: its size, the device kinds that worked, and refused or failed devices (no names, no ids).</summary>
    public static void DevicePool(IServiceProvider? services, IReadOnlyList<EmbeddingPoolDeviceOutcome> devices)
    {
        var worked = devices.Where(d => d.State == EmbeddingPoolDeviceStates.Active || d.Texts > 0).ToList();
        Count(services, "indexing.device-pool.used");
        Count(services, "indexing.device-pool.size." + (worked.Count switch { <= 1 => "1", 2 => "2", 3 => "3", _ => "4-plus" }));
        foreach (var kind in worked.Select(d => d.Kind).Distinct(StringComparer.Ordinal).Where(k => k is "cpu" or "gpu" or "npu")) Count(services, "indexing.device-pool.with-" + kind);
        if (devices.Any(d => d.State == EmbeddingPoolDeviceStates.Refused)) Count(services, "indexing.device-pool.device-refused");
        if (devices.Any(d => d.State is EmbeddingPoolDeviceStates.Failed or EmbeddingPoolDeviceStates.Paused)) Count(services, "indexing.device-pool.device-failed");
    }

    internal static string WorkerBucket(int workers) => workers switch { <= 1 => "1", <= 4 => "2-4", <= 8 => "5-8", <= 16 => "9-16", _ => "17-plus" };

    internal static string SessionBucket(int sessions) => sessions switch { <= 1 => "1", 2 => "2", <= 4 => "3-4", _ => "5-plus" };

    internal static string RateBucket(double perSecond) => perSecond switch
    {
        < 1 => "lt1",
        < 10 => "1-10",
        < 100 => "10-100",
        < 1000 => "100-1000",
        _ => "1000-plus",
    };

    /// <summary>Every key this class may count (the allow-list test checks that feature-usage-keys.json lists them).</summary>
    public static IReadOnlyList<string> AllKeys()
    {
        var names = new List<string>
        {
            "indexing.paused", "indexing.resumed", "indexing.cancelled", "indexing.checkpoint-resume", "indexing.parse-workers.auto",
            "indexing.parse-workers.manual", "indexing.embedding-overlap.files", "indexing.embedding-overlap.after-files", "indexing.embedding-scope-skip",
            "indexing.embedding-sessions.auto", "indexing.embedding-sessions.manual", "indexing.vector-index.built",
            "indexing.vector-index.failed", "indexing.embedding-scheduler.plugin", "indexing.embedding-scheduler.fallback",
            "indexing.device-pool.used", "indexing.device-pool.size.1", "indexing.device-pool.size.2", "indexing.device-pool.size.3", "indexing.device-pool.size.4-plus",
            "indexing.device-pool.with-cpu", "indexing.device-pool.with-gpu", "indexing.device-pool.with-npu", "indexing.device-pool.device-refused",
            "indexing.device-pool.device-failed",
        };
        string[] rates = ["lt1", "1-10", "10-100", "100-1000", "1000-plus"];
        names.AddRange(new[] { "1", "2-4", "5-8", "9-16", "17-plus" }.Select(b => "indexing.parse-workers." + b));
        names.AddRange(new[] { "1", "2", "3-4", "5-plus" }.Select(b => "indexing.embedding-sessions." + b));
        names.AddRange(rates.Select(r => "indexing.throughput.parse." + r));
        foreach (var device in new[] { EmbeddingDeviceKinds.Cpu, EmbeddingDeviceKinds.Gpu, EmbeddingDeviceKinds.Remote, EmbeddingDeviceKinds.Unknown })
            names.AddRange(rates.Select(r => $"indexing.throughput.embed.{device}.{r}"));
        return names.Order(StringComparer.Ordinal).ToList();
    }

    internal static string Format(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
