// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Plugins;

/// <summary>The kind of a project link (plugin API 1.8). Mirrors the kinds an administrator can choose when linking projects.</summary>
public enum PluginProjectLinkKind
{
    /// <summary>The project depends on the linked project (the default).</summary>
    DependsOn = 0,
    /// <summary>The two projects share a database.</summary>
    SharesDatabase = 1,
    /// <summary>The projects are related.</summary>
    Related = 2,
}

/// <summary>Which way a project link points, seen from the project a plugin runs for (plugin API 1.8).</summary>
public enum PluginProjectLinkDirection
{
    /// <summary>The project links to the other project (the other project is "upstream"; its keys can be targets of relations).</summary>
    Outgoing = 0,
    /// <summary>The other project links to this project.</summary>
    Incoming = 1,
}

/// <summary>One link of the project a plugin runs for (plugin API 1.8).</summary>
/// <param name="ProjectId">The other project of the link.</param>
/// <param name="Kind">The link kind.</param>
/// <param name="Direction">Whether the project links to the other project or the other way round.</param>
public sealed record PluginProjectLink(string ProjectId, PluginProjectLinkKind Kind, PluginProjectLinkDirection Direction);

/// <summary>Whether one key exists in a linked project (plugin API 1.8).</summary>
/// <param name="Key">The key that was asked for, exactly as passed.</param>
/// <param name="Exists">True when an entity with this exact key is indexed in the linked project.</param>
/// <param name="Kind">The entity kind (<see cref="Knowledge.EntityKinds"/>, for example <c>class</c>) when the key exists, otherwise null.</param>
public sealed record LinkedProjectKey(string Key, bool Exists, string? Kind);

/// <summary>
/// The answer of <see cref="ILinkedProjects.LookupKeysAsync"/> for one project (plugin API 1.8).
/// </summary>
/// <param name="ProjectId">The project that was asked about, exactly as passed.</param>
/// <param name="Linked">
/// False when the project is not linked from the project being analyzed (or does not exist, or is not readable): <paramref name="Keys"/> is then
/// empty and no information about the project is given. An unknown project and a project that is not linked give the same answer.
/// </param>
/// <param name="Keys">One entry per distinct requested key, in the order of the request. Empty when <paramref name="Linked"/> is false.</param>
public sealed record LinkedProjectKeys(string ProjectId, bool Linked, IReadOnlyList<LinkedProjectKey> Keys)
{
    /// <summary>The answer for a project that is not linked.</summary>
    public static LinkedProjectKeys NotLinked(string projectId) => new(projectId, false, []);
}

/// <summary>
/// What an analyzer may read about the projects linked to the project it analyzes (plugin API 1.8). Read-only. It is limited strictly to the
/// project being analyzed: other projects' links are not visible, and keys can only be looked up in a project that the analyzed project links
/// to (the link is the permission). <see cref="AnalysisContext.LinkedProjects"/> and <see cref="CorpusContext.LinkedProjects"/> offer it;
/// a host before plugin API 1.8 has none.
/// </summary>
public interface ILinkedProjects
{
    /// <summary>The largest number of keys one call of <see cref="LookupKeysAsync"/> accepts.</summary>
    const int MaxKeysPerLookup = 1000;

    /// <summary>
    /// The links of the project being analyzed: links it has to other projects (<see cref="PluginProjectLinkDirection.Outgoing"/>) and links of
    /// other projects to it (<see cref="PluginProjectLinkDirection.Incoming"/>), ordered by project id. A snapshot taken when the run starts.
    /// </summary>
    IReadOnlyList<PluginProjectLink> Links { get; }

    /// <summary>
    /// Asks which of <paramref name="keys"/> exist as entity keys in <paramref name="linkedProjectId"/>, one call for a whole list (at most
    /// <see cref="MaxKeysPerLookup"/> keys; avoid one call per key). Only a project that the analyzed project links to
    /// (<see cref="PluginProjectLinkDirection.Outgoing"/>) is consulted; any other project id, known or not, answers <see cref="LinkedProjectKeys.Linked"/>
    /// = false without data. Keys are compared exactly (case-sensitive).
    /// </summary>
    /// <exception cref="ArgumentException">More than <see cref="MaxKeysPerLookup"/> keys, or a null key.</exception>
    Task<LinkedProjectKeys> LookupKeysAsync(string linkedProjectId, IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default);
}

/// <summary>The <see cref="ILinkedProjects"/> of a context the host did not fill: no links, every project is "not linked".</summary>
public sealed class NoLinkedProjects : ILinkedProjects
{
    public static NoLinkedProjects Instance { get; } = new();

    public IReadOnlyList<PluginProjectLink> Links => [];

    public Task<LinkedProjectKeys> LookupKeysAsync(string linkedProjectId, IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return Task.FromResult(LinkedProjectKeys.NotLinked(linkedProjectId));
    }
}
