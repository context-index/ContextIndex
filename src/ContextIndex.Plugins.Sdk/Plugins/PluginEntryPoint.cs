// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Plugins;

/// <summary>
/// Entry point of an external plugin assembly. A plugin package is a folder under <c>data/plugins/&lt;name&gt;/</c>
/// containing the plugin assembly and its private dependencies. Plugins are loaded only when plugin loading is enabled
/// and the assembly's SHA-256 hash has been approved by an administrator. Plugins run in-process with the
/// permissions of ContextIndex; they must be read-only with respect to the indexed sources and side-effect free. Network hosts, credentials
/// and other sensitive capabilities are declared in the manifest (<see cref="PluginManifest.Permissions"/>, plugin API 1.6) and used through
/// the host (<see cref="IPluginHost.CreateHttpClient"/>, <see cref="IPluginHost.Credentials"/>) once an administrator approved them.
/// </summary>
public interface IContextIndexPlugin
{
    string Id { get; }
    string DisplayName { get; }
    string Version { get; }
    void Register(IPluginRegistration registration);
}

/// <summary>Extension points a plugin can contribute to.</summary>
public interface IPluginRegistration
{
    void AddContentAnalyzer(IContentAnalyzer analyzer);
    void AddCorpusAnalyzer(ICorpusAnalyzer analyzer);
    void AddDiagramParser(IDiagramParser parser);
    void AddFragmentAnalyzer(IFragmentLanguageAnalyzer analyzer);
    void AddSourceConnector(ISourceConnector connector);
    void AddEmbeddingProviderFactory(IEmbeddingProviderFactory factory);

    /// <summary>
    /// Adds a strategy for where local chat models run (capability <c>model-placement</c>, plugin API 1.1). The host checks
    /// <see cref="IModelPlacementStrategy.ContractVersion"/> and the settings schema at registration. Hosts before plugin API 1.1 do not
    /// offer it (they also refuse the manifest's capability).
    /// </summary>
    void AddModelPlacementStrategy(IModelPlacementStrategy strategy) =>
        throw new NotSupportedException("This ContextIndex version does not support model-placement plugins (plugin API 1.1 or later is needed).");

    /// <summary>
    /// Adds a strategy for where local embedding models run (capability <c>embedding-placement</c>, plugin API 1.2): one device, or replicas on
    /// several GPUs. The host checks <see cref="IEmbeddingPlacementStrategy.ContractVersion"/> and the settings schema at registration. Hosts
    /// before plugin API 1.2 do not offer it (they also refuse the manifest's capability).
    /// </summary>
    void AddEmbeddingPlacementStrategy(IEmbeddingPlacementStrategy strategy) =>
        throw new NotSupportedException("This ContextIndex version does not support embedding-placement plugins (plugin API 1.2 or later is needed).");

    /// <summary>
    /// Adds a scheduler that distributes the embedding batches of indexing runs over the host's executors (capability
    /// <c>indexing-engine</c>, plugin API 1.3). The host checks <see cref="IEmbeddingWorkScheduler.ContractVersion"/> and the id at
    /// registration. Hosts before plugin API 1.2 do not offer it.
    /// </summary>
    void AddEmbeddingWorkScheduler(IEmbeddingWorkScheduler scheduler) =>
        throw new NotSupportedException("This ContextIndex version does not support indexing-engine plugins (plugin API 1.3 or later is needed).");

    /// <summary>Adds an observer of indexing progress (capability <c>indexing-engine</c>, plugin API 1.3).</summary>
    void AddIndexingProgressObserver(IIndexingProgressObserver observer) =>
        throw new NotSupportedException("This ContextIndex version does not support indexing-engine plugins (plugin API 1.3 or later is needed).");

    /// <summary>
    /// Host services for this plugin (instance id, protected storage, license file, clock evidence, license status), or null on
    /// hosts that do not offer them. Keep the reference; use the services from analyzer code, not from <c>Register</c>.
    /// </summary>
    IPluginHost? Host => null;

    /// <summary>
    /// Adds a contribution to the generic extension points (plugin API 1.3, <see cref="PluginExtensionPoints"/>): the host files it under every
    /// extension point whose contract it implements (an MCP tool provider, a vector search backend, a branding provider, ...). The manifest
    /// must declare those extension points as capabilities. The host checks the id, the display name and the contract version; nothing is used
    /// until an administrator selects it. Hosts before plugin API 1.3 do not offer it (they also refuse the manifest's capabilities).
    /// </summary>
    void AddExtension(IPluginExtension extension) =>
        throw new NotSupportedException("This ContextIndex version does not support extension-point plugins (plugin API 1.3 or later is needed).");
}
