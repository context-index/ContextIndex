// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Storage;

namespace ContextIndex.Core.Extensions;

/// <summary>An active contribution of an extension point: the plugin, its extension and the key administrators select it by.</summary>
/// <param name="Key"><c>&lt;plugin id&gt;/&lt;extension id&gt;</c> (<see cref="PluginExtensionPoints.ContributionKey"/>).</param>
public sealed record ActiveExtension<T>(string Key, string PluginId, string PluginName, string Version, T Extension) where T : class, IPluginExtension;

/// <summary>
/// The host's view of the generic extension points (plugin API 1.3) for the modules: which contribution is in use. A contribution is in use
/// when its plugin is active, an administrator selected it and its licence allows it (<see cref="PluginExtensionPoint.LicenseFeature"/>).
/// Everything else means "the built-in behaviour": no plugin, no selection, an unlicensed plugin. The modules never see unselected plugins.
/// </summary>
public interface IExtensionPointResolver
{
    /// <summary>The contribution in use for a single-contribution point (the project's selection first), or null for the built-in behaviour.</summary>
    ActiveExtension<T>? Resolve<T>(string point, string? projectId = null) where T : class, IPluginExtension;

    /// <summary>Every contribution in use for a multiple-contribution point (empty: none).</summary>
    IReadOnlyList<ActiveExtension<T>> ResolveAll<T>(string point) where T : class, IPluginExtension;

    /// <summary>
    /// Reports that a selected contribution was not used this time (timeout, exception, invalid answer). The host logs it, counts it and writes
    /// one audit entry per contribution and reason within an hour (no flood).
    /// </summary>
    void ReportFallback(string point, string key, string reason);
}

/// <summary>Resolves nothing: the built-in behaviour everywhere (hosts and tests without plugins).</summary>
public sealed class NoExtensionPoints : IExtensionPointResolver
{
    public static NoExtensionPoints Instance { get; } = new();
    public ActiveExtension<T>? Resolve<T>(string point, string? projectId = null) where T : class, IPluginExtension => null;
    public IReadOnlyList<ActiveExtension<T>> ResolveAll<T>(string point) where T : class, IPluginExtension => [];
    public void ReportFallback(string point, string key, string reason) { }
}

/// <summary>Expands a project composition id to its member projects (extension point <c>project-partitioning</c>).</summary>
public interface IProjectCompositionExpander
{
    /// <summary>The members of the composition with this id, or null when the id is not a composition in use.</summary>
    IReadOnlyList<string>? Expand(string id);
}

/// <summary>
/// Routes a semantic search to the vector search backend selected for its projects (extension point <c>vector-search</c>). Returns null when
/// the built-in search must answer (no backend, not ready for every project, or it failed).
/// </summary>
public interface IVectorSearchDispatcher
{
    Task<IReadOnlyList<ChunkScore>?> TrySearchAsync(VectorSearchRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Read access of vector search plugins to the stored vectors, and the mapping of their hits back to chunks (implemented by the knowledge
/// stores and the router; extension point <c>vector-search</c>).
/// </summary>
public interface IVectorExport
{
    /// <summary>A page of the distinct vectors of the model that chunks of the project use, ordered by an internal id (<paramref name="afterId"/>: the last id of the previous page).</summary>
    Task<IReadOnlyList<VectorExportRow>> ReadVectorPageAsync(string projectId, string modelKey, long afterId, int limit, CancellationToken cancellationToken);

    /// <summary>The chunks of the request's projects that pass its filter and whose text hash has a score, best first, at most the request's limit.</summary>
    Task<IReadOnlyList<ChunkScore>> MapVectorHitsAsync(VectorSearchRequest request, IReadOnlyDictionary<string, double> scores, CancellationToken cancellationToken);
}

/// <summary>A stored vector with its row id (paging) and text hash.</summary>
public sealed record VectorExportRow(long Id, string TextHash, float[] Vector);

/// <summary>
/// Measures the raw facts of the savings report for free (search, MCP calls, chat answers): calls, tokens of context returned, tokens a naive
/// whole-file read would have cost when computable, time. Aggregated locally per day, channel, operation, project and user; no content.
/// </summary>
public interface ISavingsMeter
{
    void Record(SavingsObservation observation);
}

/// <param name="Channel">ui, api, mcp or chat.</param>
/// <param name="Operation">The search mode, the MCP tool, <c>answer</c> or the API route template.</param>
/// <param name="NaiveTokens">Tokens of reading the whole documents of the results, or null when not computable.</param>
/// <param name="ResultCount">The results returned (passages, evidence), 0 when not countable.</param>
/// <param name="CountingMethod">How <paramref name="ContextTokens"/> were counted (<see cref="Plugins.TokenCountingMethods"/>).</param>
public sealed record SavingsObservation(string Channel, string Operation, string? ProjectId, string? UserId, long ContextTokens, long? NaiveTokens, long DurationMs,
    int ResultCount = 0, string CountingMethod = Plugins.TokenCountingMethods.Chars4)
{
    /// <summary>
    /// The part of <see cref="NaiveTokens"/> the embedding model's tokenizer counted while indexing; the rest is size in bytes / 4.
    /// </summary>
    public long NaiveCountedTokens { get; init; }
}
