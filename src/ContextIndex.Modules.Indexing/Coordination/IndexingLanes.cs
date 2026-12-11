// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>
/// A lane of index runs with its own limit of runs at the same time, inside the coordinator's workers. The personal projects of the client
/// agent run in their own lane (one run at a time by default), so a rollout of many first syncs never takes every worker from the company
/// projects.
/// </summary>
/// <param name="Name">The lane's name (runs of the same name share <paramref name="MaxConcurrentRuns"/>).</param>
/// <param name="MaxConcurrentRuns">Runs of the lane at the same time (at least one).</param>
public sealed record IndexingLane(string Name, int MaxConcurrentRuns);

/// <summary>Puts the runs of some projects into a lane of their own; projects no implementation claims use the shared workers only.</summary>
public interface IIndexingLanes
{
    /// <summary>The lane of the project's runs, or null when the project has no lane of its own.</summary>
    Task<IndexingLane?> LaneOfAsync(string projectId, CancellationToken cancellationToken);
}

/// <summary>The runs that hold a slot of a lane now (the coordinator's built-in admission check, before the schedule plugins).</summary>
public sealed class IndexingLaneSlots
{
    private readonly Dictionary<string, HashSet<Guid>> lanes = new(StringComparer.Ordinal);
    private readonly Lock gate = new();

    /// <summary>The lane of the project's runs from every registered <see cref="IIndexingLanes"/> (the first that claims it).</summary>
    public static async Task<IndexingLane?> LaneOfAsync(IServiceProvider services, string projectId, CancellationToken cancellationToken)
    {
        foreach (var lanes in services.GetServices<IIndexingLanes>())
            if (await lanes.LaneOfAsync(projectId, cancellationToken) is { } lane)
                return lane;
        return null;
    }

    /// <summary>Takes a slot of <paramref name="lane"/> for <paramref name="runId"/>; false when the lane is full.</summary>
    public bool TryEnter(IndexingLane lane, Guid runId)
    {
        ArgumentNullException.ThrowIfNull(lane);
        lock (gate)
        {
            if (!lanes.TryGetValue(lane.Name, out var runs)) lanes[lane.Name] = runs = [];
            if (runs.Contains(runId)) return true;
            if (runs.Count >= Math.Max(1, lane.MaxConcurrentRuns)) return false;
            runs.Add(runId);
            return true;
        }
    }

    /// <summary>Gives the slot of <paramref name="runId"/> back.</summary>
    public void Exit(string lane, Guid runId)
    {
        lock (gate)
        {
            if (lanes.TryGetValue(lane, out var runs)) runs.Remove(runId);
        }
    }

    /// <summary>The runs holding a slot of <paramref name="lane"/>.</summary>
    public int Running(string lane)
    {
        lock (gate) return lanes.TryGetValue(lane, out var runs) ? runs.Count : 0;
    }
}
