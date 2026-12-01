// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Runs service work of an interactive component off the circuit's dispatcher.
/// </summary>
/// <remarks>
/// A Blazor Server circuit handles its events, renders and navigations one at a time on its synchronization context. Much of
/// the data access is synchronous even behind async signatures: Microsoft.Data.Sqlite (and EF Core on SQLite) executes every
/// "async" command synchronously, ONNX model loading and inference are synchronous, and so is a SQLite statement that is
/// already running. Awaited on the circuit, such work holds the dispatcher for its whole duration: clicking a link or the back
/// button while a search loads the vectors of a large project, or while a page recomputes statistics, is queued until that
/// work ends, and the previous page stays on screen (seconds to half a minute on large projects). Running the work on the
/// thread pool keeps the circuit responsive; only the continuation (assigning results, rendering) returns to the dispatcher.
/// When the component is disposed (navigation away), the caller stops waiting at once; the work itself finishes in the
/// background (a running SQLite statement cannot be interrupted) and releases its resources there.
/// </remarks>
public static class CircuitWork
{
    /// <summary>
    /// Runs <paramref name="work"/> on the thread pool and waits for it until <paramref name="aborted"/> is cancelled. The work
    /// always runs to its end (it receives the token and should observe it); failures of abandoned work are observed.
    /// </summary>
    public static async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken aborted)
    {
        // No token for Task.Run: the work always starts, so that it releases what the caller handed over (leases); it checks
        // the token itself.
        var task = Task.Run(() => work(aborted), CancellationToken.None);
        try
        {
            return await task.WaitAsync(aborted);
        }
        catch (OperationCanceledException) when (aborted.IsCancellationRequested && !task.IsCompleted)
        {
            Observe(task);
            throw;
        }
    }

    /// <inheritdoc cref="RunAsync{T}(Func{CancellationToken, Task{T}}, CancellationToken)"/>
    public static Task RunAsync(Func<CancellationToken, Task> work, CancellationToken aborted) =>
        RunAsync<bool>(async ct =>
        {
            await work(ct);
            return true;
        }, aborted);

    /// <summary>Keeps a failure of work nobody waits for anymore from surfacing as an unobserved task exception.</summary>
    private static void Observe(Task task) =>
        task.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
