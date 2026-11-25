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
/// (null), the host keeps its own choice. A plugin that blocks keeps running on its pool thread but never blocks the pipeline.
/// </summary>
public static class PluginCall
{
    public static T? Invoke<T>(Func<T?> call, ILogger logger, string what) where T : class
    {
        try
        {
            var task = Task.Run(call);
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
