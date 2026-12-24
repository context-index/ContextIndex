// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.ExceptionServices;
using ContextIndex.Engine.Runs;
using ContextIndex.Modules.Indexing.Coordination;
using IndexRun = ContextIndex.Core.Indexing.IndexRun;

namespace ContextIndex.Modules.Indexing.Pipeline;

/// <summary>
/// The run lifecycle of ContextIndex Engine (docs/design/ENGINE-ADOPTION.md, slice 8). The stages stay the product's
/// (<see cref="RunStagesAsync"/>): the engine's own pipeline writes passages to an engine store, one document after the other, and knows no
/// entities, relations, renames or Git revisions.
/// </summary>
public sealed partial class IndexingPipeline
{
    /// <summary>The engine's run lifecycle; false: the previous one (<see cref="IndexingOptions.EnginePipeline"/>).</summary>
    private bool UsesEngineRunner => (services.GetService(typeof(IndexingOptions)) as IndexingOptions)?.EnginePipeline ?? true;

    /// <summary>
    /// Runs the stages as one run of the engine's <see cref="IndexRunner"/>. The run's row in the management database is its record (the coordinator
    /// writes its start and its end), so the engine's journal only lives as long as the run.
    /// </summary>
    private async Task ExecuteWithEngineAsync(IndexRun run, RunState state, RunTasks tasks, int storedBeforeResume, CancellationToken cancellationToken)
    {
        var outcome = await new IndexRunner(new InMemoryRunJournal()).RunAsync(run.ProjectId, sourceId: null, async (context, token) =>
        {
            state.MeasureWith(context);
            await RunStagesAsync(run, state, tasks, storedBeforeResume, token);
        }, cancellationToken);
        state.Measured(outcome.Run.Stages);
        var cancelled = outcome.Run.State == IndexRunState.Cancelled && cancellationToken.IsCancellationRequested;
        if (cancelled) Cancelled(run);
        // A completed run has the state its stages gave it: with or without errors, or skipped by the server's policy.
        else if (outcome.Exception is { } error) Failed(run, state, error);
        await EndRunAsync(run, state, tasks);
        // The coordinator turns a cancellation into the state that was asked for: cancelled, paused or interrupted.
        if (cancelled) ExceptionDispatchInfo.Throw(outcome.Exception!);
    }
}
