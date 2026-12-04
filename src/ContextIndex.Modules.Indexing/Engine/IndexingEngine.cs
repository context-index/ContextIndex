// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Indexing.Engine;

/// <summary>An embedding scheduler of an active plugin with what the host knows about the plugin's licence.</summary>
/// <param name="Licensed">The plugin registered a licence check (it is a licensed plugin).</param>
/// <param name="License">The latest licence status the plugin reported (null: none yet).</param>
public sealed record EmbeddingSchedulerRegistration(string PluginId, string PluginName, IEmbeddingWorkScheduler Scheduler, bool Licensed,
    Func<PluginLicenseStatus?> License);

/// <summary>A progress observer of an active plugin.</summary>
public sealed record ProgressObserverRegistration(string PluginId, IIndexingProgressObserver Observer, bool Licensed, Func<PluginLicenseStatus?> License);

/// <summary>The indexing-engine contributions of the active plugins (the host's plugin runtime; empty without plugins).</summary>
public interface IIndexingEngineSource
{
    IReadOnlyList<EmbeddingSchedulerRegistration> Schedulers { get; }
    IReadOnlyList<ProgressObserverRegistration> Observers { get; }
}

/// <summary>No plugins (tests, the CLI without a plugin runtime).</summary>
public sealed class EmptyIndexingEngineSource : IIndexingEngineSource
{
    public IReadOnlyList<EmbeddingSchedulerRegistration> Schedulers => [];
    public IReadOnlyList<ProgressObserverRegistration> Observers => [];
}

/// <summary>
/// The scheduler an embedding stage uses: the administrator's choice when it is active and licensed, else the built-in one with the reason
/// (the pipeline records the fallback as a diagnostic and in the audit log).
/// </summary>
public sealed record EmbeddingSchedulerChoice(IEmbeddingWorkScheduler? Plugin, string? PluginId, string Id, string? FallbackReason);

public static class EmbeddingSchedulerResolver
{
    /// <summary>Picks the configured scheduler or explains why the built-in one is used.</summary>
    public static EmbeddingSchedulerChoice Resolve(string? configured, IIndexingEngineSource source)
    {
        if (string.IsNullOrEmpty(configured) || configured == IndexingEngineApi.DefaultSchedulerId)
            return new EmbeddingSchedulerChoice(null, null, IndexingEngineApi.DefaultSchedulerId, null);
        var registration = source.Schedulers.FirstOrDefault(s => s.Scheduler.Id == configured);
        if (registration is null)
            return new EmbeddingSchedulerChoice(null, null, IndexingEngineApi.DefaultSchedulerId,
                $"The embedding scheduler '{configured}' is not provided by an active plugin; the built-in scheduler is used.");
        if (registration.Licensed && registration.License() is not { IsUsable: true })
            return new EmbeddingSchedulerChoice(null, registration.PluginId, IndexingEngineApi.DefaultSchedulerId,
                $"The plugin '{registration.PluginName}' has no usable licence; the built-in embedding scheduler is used.");
        return new EmbeddingSchedulerChoice(registration.Scheduler, registration.PluginId, registration.Scheduler.Id, null);
    }

    /// <summary>The observers whose plugins may work (unlicensed ones are skipped).</summary>
    public static IReadOnlyList<IIndexingProgressObserver> UsableObservers(IIndexingEngineSource source) =>
        source.Observers.Where(o => !o.Licensed || o.License() is { IsUsable: true }).Select(o => o.Observer).ToList();
}

/// <summary>
/// Calls plugin code with the indexing-engine time limit (<see cref="IndexingEngineApi.CallTimeout"/>): a slow or failing call is ignored
/// (null), the host keeps its own choice. A plugin that times out can finish on its worker after the pipeline has continued.
/// </summary>
public static class PluginCall
{
    public static T? Invoke<T>(Func<T?> call, ILogger logger, string what) where T : class =>
        Invoke(call, logger, what, TaskCreationOptions.None);

    // A plan runs once at stage startup. Waiting for a free pool worker can exhaust its
    // timeout before the scheduler sees the request, silently discarding its batch size.
    internal static T? InvokePlan<T>(Func<T?> call, ILogger logger, string what) where T : class =>
        Invoke(call, logger, what, TaskCreationOptions.LongRunning);

    private static T? Invoke<T>(Func<T?> call, ILogger logger, string what, TaskCreationOptions options) where T : class
    {
        try
        {
            var task = Task.Factory.StartNew(call, CancellationToken.None, options | TaskCreationOptions.DenyChildAttach, TaskScheduler.Default);
            if (task.Wait(IndexingEngineApi.CallTimeout)) return task.Result;
            _ = task.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
            logger.LogWarning("The plugin call {Call} took longer than {Timeout} ms and was ignored", what, IndexingEngineApi.CallTimeout.TotalMilliseconds);
            return null;
        }
        catch (Exception ex)
        {
            var inner = ex is AggregateException { InnerException: { } i } ? i : ex;
            if (inner is PluginWorkRefusedException) logger.LogWarning("The plugin refused {Call}: {Message}", what, inner.Message);
            else logger.LogWarning(inner, "The plugin call {Call} failed and was ignored", what);
            return null;
        }
    }

    /// <summary>Notifies observers (fire and forget, time-limited, failures ignored).</summary>
    public static void Notify(IReadOnlyList<IIndexingProgressObserver> observers, IndexingProgressSnapshot snapshot, ILogger logger)
    {
        foreach (var observer in observers)
        {
            _ = Task.Run(() =>
            {
                try { observer.OnProgress(snapshot); }
                catch (Exception ex) { logger.LogDebug(ex, "An indexing progress observer failed"); }
            });
        }
    }
}

/// <summary>
/// The device pool settings the embedding stage reads (Infrastructure stores them; tests and tools without a store use all suitable devices):
/// the administrators' device selection and the throughput measured per device in earlier pool stages.
/// </summary>
public interface IEmbeddingDevicePoolSettings
{
    /// <summary>The administrators' device selection and the throughput measured per model and device in earlier pool stages.</summary>
    ValueTask<EmbeddingDevicePoolPreferences> GetAsync(CancellationToken cancellationToken);

    /// <summary>Records the devices' outcome of a pool stage (texts, busy time, throughput, failures).</summary>
    void Record(string model, IReadOnlyList<EmbeddingPoolDeviceOutcome> outcomes)
    {
    }

    /// <summary>
    /// Records the whole stage's throughput of a device set (P-26: kept across restarts, so a pool scheduler knows after a restart whether the
    /// pool was faster than one device). Called after every embedding stage of a pool scheduler that embedded enough texts to count.
    /// </summary>
    void RecordSetRate(string modelKey, EmbeddingDeviceSetStage stage)
    {
    }
}

/// <summary>One embedding stage's throughput on a device set (<see cref="IEmbeddingDevicePoolSettings.RecordSetRate"/>).</summary>
/// <param name="DeviceIds">The set's devices; for <paramref name="Single"/> the device of the provider's own sessions, when known.</param>
/// <param name="Single">The provider's own placement without a pool.</param>
/// <param name="Texts">Texts the stage embedded.</param>
/// <param name="Seconds">The stage's embedding time.</param>
public sealed record EmbeddingDeviceSetStage(IReadOnlyList<string> DeviceIds, bool Single, long Texts, double Seconds)
{
    /// <summary>Stages with fewer texts are not recorded (their rate says more about the start than about the devices).</summary>
    public const long MinTexts = 1000;
    /// <summary>Stages shorter than this are not recorded.</summary>
    public const double MinSeconds = 2;

    public double TextsPerSecond => Seconds > 0 ? Texts / Seconds : 0;

    /// <summary>The stage is long enough to say how fast its device set is.</summary>
    public bool Counts => Texts >= MinTexts && Seconds >= MinSeconds;

    /// <summary>The set's key: <c>single</c>, or the sorted device ids joined by <c>+</c>.</summary>
    public string SetKey => Key(Single, DeviceIds);

    public static string Key(bool single, IEnumerable<string> deviceIds) => single ? "single" : string.Join("+", deviceIds.Order(StringComparer.Ordinal));
}

/// <param name="SelectedDevices">The selected device ids (null: all suitable devices).</param>
/// <param name="Measured">Texts per second by (lower-case model id, device id) from the last pool stage that used the device.</param>
public sealed record EmbeddingDevicePoolPreferences(IReadOnlyList<string>? SelectedDevices, IReadOnlyDictionary<(string Model, string DeviceId), double> Measured)
{
    public static EmbeddingDevicePoolPreferences AllDevices { get; } = new(null, new Dictionary<(string, string), double>());

    /// <summary>The whole stage's throughput per model key and device set from earlier stages (null: the settings do not keep them).</summary>
    public IReadOnlyList<(string ModelKey, EmbeddingDeviceSetRate Rate)>? SetRates { get; init; }

    /// <summary>The set rates of a model key (null: the settings do not keep them).</summary>
    public IReadOnlyList<EmbeddingDeviceSetRate>? SetRatesOf(string modelKey) =>
        SetRates?.Where(r => string.Equals(r.ModelKey, modelKey, StringComparison.OrdinalIgnoreCase)).Select(r => r.Rate).ToList();

    public double? MeasuredOf(string model, string deviceId) => Measured.TryGetValue((model.ToLowerInvariant(), deviceId), out var rate) ? rate : null;
}

/// <summary>What one device of a device pool did in an embedding stage.</summary>
/// <param name="State"><see cref="EmbeddingPoolDeviceStates"/>.</param>
/// <param name="TextsPerSecond">Texts per second while the device had work (texts / busy time; null: too little work to tell).</param>
/// <param name="Reason">Why the device was refused or failed (English).</param>
public sealed record EmbeddingPoolDeviceOutcome(string DeviceId, string Name, string Kind, string State, long Texts, double BusySeconds, double? TextsPerSecond,
    string? Reason = null)
{
    /// <summary>The device's share of the stage's texts (0-1).</summary>
    public double Share { get; init; }
}

/// <summary>States of a device in a device pool.</summary>
public static class EmbeddingPoolDeviceStates
{
    /// <summary>The device takes work.</summary>
    public const string Active = "active";
    /// <summary>The device failed while it worked; its batches went to the others.</summary>
    public const string Failed = "failed";
    /// <summary>The device was left out (the scheduler's plan, or the consistency check).</summary>
    public const string Refused = "refused";
    /// <summary>The device's vector space is paused (the provider waits for its device); its batches went to the others.</summary>
    public const string Paused = "paused";
}
