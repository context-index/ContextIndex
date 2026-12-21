// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>
/// Saves the state a run ends with (or pauses in). Everything that runs the pipeline (the coordinator, the command line, database changes)
/// ends its run through it, so one failing save does not leave a run "Running" with nobody working on it.
/// </summary>
public static class IndexRunFinalState
{
    private const int MaxErrorLength = 4000;
    private const int MaxSummaryLength = 2000;

    /// <summary>The waits between the attempts to save (the host waits for them when it stops, so they are short).</summary>
    internal static readonly IReadOnlyList<TimeSpan> RetryDelays = [TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(600), TimeSpan.FromMilliseconds(1800)];

    /// <summary>
    /// Saves <paramref name="run"/>, which <paramref name="db"/> tracks. A failed save is logged and tried again through a new database
    /// context: an earlier change the database refused stays in the run's own context and fails every save through it. False when the state
    /// could not be saved: the stored run is still "Running", and the next start of the application marks it as interrupted.
    /// </summary>
    public static async Task<bool> SaveAsync(IServiceScopeFactory scopes, IIndexingDb db, IndexRun run, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(run);
        // PostgreSQL refuses a text that is longer than its column: the message of an exception can be.
        if (run.Error?.Length > MaxErrorLength) run.Error = run.Error[..MaxErrorLength];
        if (run.Summary?.Length > MaxSummaryLength) run.Summary = run.Summary[..MaxSummaryLength];
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (attempt == 0)
                {
                    await db.SaveChangesAsync(CancellationToken.None);
                    return true;
                }
                using var scope = scopes.CreateScope();
                var fresh = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
                if (!await fresh.IndexRuns.AnyAsync(r => r.Id == run.Id, CancellationToken.None))
                {
                    logger.LogWarning("Indexing run {RunId} no longer exists (its project was deleted); its state {Status} is not saved", run.Id, run.Status);
                    return false;
                }
                fresh.IndexRuns.Update(run);
                await fresh.SaveChangesAsync(CancellationToken.None);
                return true;
            }
            catch (Exception ex) when (attempt < RetryDelays.Count)
            {
                logger.LogWarning(ex, "The state {Status} of indexing run {RunId} could not be saved (attempt {Attempt}); trying again", run.Status, run.Id, attempt + 1);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "The state {Status} of indexing run {RunId} could not be saved after {Attempts} attempts; the next start marks the run as interrupted",
                    run.Status, run.Id, attempt + 1);
                return false;
            }
            await Task.Delay(RetryDelays[attempt], CancellationToken.None);
        }
    }
}
