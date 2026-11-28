using ContextIndex.Modules.Indexing.Engine;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>
/// The embedding schedulers and progress observers of the active <c>indexing-engine</c> plugins, each with the plugin's licence state. A plugin
/// that is revoked, disabled or unloaded disappears at once; runs then fall back to the built-in scheduler (audited).
/// </summary>
public sealed class PluginIndexingEngineSource(PluginRuntime plugins) : IIndexingEngineSource
{
    public IReadOnlyList<EmbeddingSchedulerRegistration> Schedulers =>
        plugins.IndexingContributions.SelectMany(c => c.Schedulers.Select(s => new EmbeddingSchedulerRegistration(c.PluginId, c.PluginName, s,
            plugins.RequiresLicense(c.PluginId), () => plugins.LicenseStatus(c.PluginId)))).ToList();

    public IReadOnlyList<ProgressObserverRegistration> Observers =>
        plugins.IndexingContributions.SelectMany(c => c.Observers.Select(o => new ProgressObserverRegistration(c.PluginId, o,
            plugins.RequiresLicense(c.PluginId), () => plugins.LicenseStatus(c.PluginId)))).ToList();
}
