// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Data.Common;
using ContextIndex.Core.Events;
using ContextIndex.Core.Indexing;
using ContextIndex.Infrastructure.Events;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>A database that refuses chosen writes of index runs and their diagnostics (a locked, full or lost database).</summary>
internal sealed class FailingRunWrites : DbCommandInterceptor
{
    private static readonly string[] FinalStates = ["Succeeded", "CompletedWithErrors", "Failed", "Cancelled", "Interrupted"];
    private int matches;

    /// <summary>How many of the matching writes fail (the first ones).</summary>
    public int FailFirst { get; set; } = int.MaxValue;
    /// <summary>Run states whose write fails.</summary>
    public IReadOnlyCollection<string> States { get; init; } = FinalStates;
    /// <summary>Also refuse every new diagnostic.</summary>
    public bool Diagnostics { get; init; }
    /// <summary>The matching writes so far, refused or not.</summary>
    public int Matches => Volatile.Read(ref matches);

    private void Check(DbCommand command)
    {
        var text = command.CommandText;
        var matching = (text.Contains("UPDATE \"ci_index_runs\"", StringComparison.Ordinal) && States.Any(s => Writes(command, s)))
            || (Diagnostics && text.Contains("INSERT INTO \"ci_index_diagnostics\"", StringComparison.Ordinal));
        if (!matching || Interlocked.Increment(ref matches) > FailFirst) return;
        throw new SqliteException("simulated: the database refused the write", 10);
    }

    private static bool Writes(DbCommand command, string state) =>
        command.CommandText.Contains($"'{state}'", StringComparison.Ordinal) || command.Parameters.Cast<DbParameter>().Any(p => p.Value as string == state);

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Check(command);
        return new(result);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Check(command);
        return new(result);
    }
}

/// <summary>A step of the test after each successful save.</summary>
internal sealed class AfterSave(Action<DbContext> saved) : SaveChangesInterceptor
{
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        saved(eventData.Context!);
        return new(result);
    }
}

/// <summary>The application's event publisher with a step of the test before each event.</summary>
internal sealed class HookedEventPublisher(IDomainEventPublisher inner, Func<IDomainEvent, Task> before) : IDomainEventPublisher
{
    public async Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default) where TEvent : IDomainEvent
    {
        await before(domainEvent);
        await inner.PublishAsync(domainEvent, cancellationToken);
    }
}

/// <summary>A lane lookup with a step of the test: the first thing a worker does with a queued run. No project gets a lane.</summary>
internal sealed class HookedLanes(Func<int, Task> before) : IIndexingLanes
{
    private int calls;
    public int Calls => Volatile.Read(ref calls);

    public async Task<IndexingLane?> LaneOfAsync(string projectId, CancellationToken cancellationToken)
    {
        await before(Interlocked.Increment(ref calls));
        return null;
    }
}

/// <summary>A progress tracker that throws when the pipeline reports the end of the first run (after it is armed): an exception the pipeline does not handle itself.</summary>
internal sealed class ThrowingProgressTracker : IIndexProgressTracker
{
    private readonly IndexProgressTracker inner = new();
    private int thrown;

    public bool Armed { get; set; } = true;

    public event Action<IndexProgress>? Changed { add => inner.Changed += value; remove => inner.Changed -= value; }
    public event Action<string>? Completed { add => inner.Completed += value; remove => inner.Completed -= value; }
    public IReadOnlyCollection<IndexProgress> Current => inner.Current;
    public IndexProgress? Get(string projectId) => inner.Get(projectId);
    public void Complete(string projectId, string? outcome = null) => inner.Complete(projectId, outcome);

    public void Report(IndexProgress progress)
    {
        if (Armed && progress.Phase is IndexPhases.Completed or IndexPhases.Failed && Interlocked.Exchange(ref thrown, 1) == 0)
            throw new InvalidOperationException("simulated: the progress tracker failed");
        inner.Report(progress);
    }
}

internal static class IndexRunFaults
{
    public static void AddEventHook(this IServiceCollection services, Func<IDomainEvent, Task> before) =>
        services.Replace(ServiceDescriptor.Singleton<IDomainEventPublisher>(sp =>
            new HookedEventPublisher(ActivatorUtilities.CreateInstance<DomainEventPublisher>(sp), before)));

    public static void AddInterceptor(this IServiceCollection services, IInterceptor interceptor) =>
        services.ConfigureDbContext<ContextIndexDbContext>(options => options.AddInterceptors(interceptor));

    /// <summary>Number of audit entries of a run with the given action.</summary>
    public static Task<int> AuditCountAsync(TestEnvironment env, Guid runId, string action, CancellationToken cancellationToken) =>
        env.WithScopeAsync(async sp =>
        {
            var details = await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action)
                .Select(a => a.Details).ToListAsync(cancellationToken);
            return details.Count(d => d?.Contains($"run: {runId}", StringComparison.Ordinal) == true);
        });

    public static Task<IndexRun> RunAsync(TestEnvironment env, Guid runId, CancellationToken cancellationToken) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().SingleAsync(r => r.Id == runId, cancellationToken));
}
