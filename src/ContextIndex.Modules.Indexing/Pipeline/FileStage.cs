// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Threading.Channels;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Indexing.Pipeline;

/// <summary>Resolved knobs of the file stage (settings with their automatic defaults).</summary>
/// <param name="ParseWorkers">Parse workers (1 = sequential).</param>
/// <param name="WriteBatchSize">Documents per write transaction.</param>
/// <param name="Window">Files in flight (queued, parsing, or parsed and waiting for their turn at the writer): bounds the memory of the stage.</param>
public sealed record PipelineConfig(int ParseWorkers, int WriteBatchSize, int Window)
{
    public const int AutomaticMaxParseWorkers = 8;
    public const int AutomaticWriteBatchSize = 64;

    /// <summary>The settings with a project's overrides of the parallelism applied (null overrides keep the global values).</summary>
    public static SystemSettings WithProjectOverrides(SystemSettings settings, ContextIndex.Core.Projects.Project project)
    {
        var effective = settings.Clone();
        if (project.IndexingParseWorkers is { } workers) effective.IndexingParseWorkers = workers;
        if (project.EmbeddingSessionsPerDevice is { } sessions) effective.EmbeddingSessionsPerDevice = sessions;
        if (project.EmbeddingBatchSize is { } batch) effective.EmbeddingBatchSize = batch;
        if (project.EmbeddingQueueDepth is { } depth) effective.EmbeddingQueueDepth = depth;
        return effective;
    }

    /// <summary>What "automatic" resolves to on this machine now (shown next to the settings).</summary>
    public static int AutomaticParseWorkers => Math.Clamp(IndexingCpuBudget.MaxThreads, 1, AutomaticMaxParseWorkers);

    public static PipelineConfig From(SystemSettings settings)
    {
        // Automatic: the indexing CPU budget's threads, at most 8 (one writer per database becomes the bound beyond that).
        var workers = settings.IndexingParseWorkers > 0 ? Math.Min(settings.IndexingParseWorkers, 64) : Math.Clamp(IndexingCpuBudget.MaxThreads, 1, AutomaticMaxParseWorkers);
        var batch = settings.IndexingWriteBatchSize > 0 ? Math.Min(settings.IndexingWriteBatchSize, 1000) : AutomaticWriteBatchSize;
        return new PipelineConfig(workers, batch, Math.Max(2 * batch, workers * 16));
    }
}

public enum FileOutcomeKind { Unchanged, Refused, Skipped, Failed, Analyzed }

/// <summary>What the file stage found out about one file (a parse worker's result, or the scanner's for unchanged files).</summary>
public sealed record FileOutcome
{
    public required FileOutcomeKind Kind { get; init; }
    public required SourceEntry Entry { get; init; }
    public StoredDocumentState? Existing { get; init; }
    /// <summary>Unchanged files whose revision metadata (commit, uncommitted flag, modification time) must be updated.</summary>
    public bool RevisionUpdate { get; init; }
    public DocumentWrite? Write { get; init; }
    public SourceFileDescriptor? Descriptor { get; init; }
    public SourceFile? PreviousVersion { get; init; }
    public bool PreviousComplete { get; init; } = true;
    public IReadOnlyList<AnalysisDiagnostic> Diagnostics { get; init; } = [];
    public string? Stage { get; init; }
    public string? Component { get; init; }
    public string? Message { get; init; }
    public int Attempts { get; init; } = 1;
    /// <summary>Why the file was skipped (<see cref="FileLimitReasons"/>).</summary>
    public string? Reason { get; init; }
    /// <summary>A streamed large file: its chunks are in the spool (the writer stores them in batches; disposed after the write).</summary>
    internal LargeFiles.LargeFileParse? Large { get; init; }
    /// <summary>Limits that applied to the file (recorded as diagnostics with their reason).</summary>
    internal IReadOnlyList<LargeFiles.FileLimitNote> Notes { get; init; } = [];
    /// <summary>The attachment format of the file (<see cref="ContextIndex.Core.Indexing.AttachmentFormats"/>), or null for text files.</summary>
    public string? AttachmentFormat { get; init; }

    public static FileOutcome Unchanged(SourceEntry entry, StoredDocumentState existing, bool revisionUpdate) =>
        new() { Kind = FileOutcomeKind.Unchanged, Entry = entry, Existing = existing, RevisionUpdate = revisionUpdate };

    public static FileOutcome Refused(SourceEntry entry, IReadOnlyList<AnalysisDiagnostic> diagnostics) =>
        new() { Kind = FileOutcomeKind.Refused, Entry = entry, Diagnostics = diagnostics };

    public static FileOutcome Skipped(SourceEntry entry, StoredDocumentState? existing, string message, string? reason = null) =>
        new() { Kind = FileOutcomeKind.Skipped, Entry = entry, Existing = existing, Message = message, Reason = reason };

    public static FileOutcome Failed(SourceEntry entry, string stage, string? component, string message, int attempts) =>
        new() { Kind = FileOutcomeKind.Failed, Entry = entry, Stage = stage, Component = component, Message = message, Attempts = attempts };

    public static FileOutcome Analyzed(SourceEntry entry, StoredDocumentState? existing, DocumentWrite write, SourceFileDescriptor descriptor,
        SourceFile? previousVersion, bool previousComplete, IReadOnlyList<AnalysisDiagnostic> diagnostics) =>
        new()
        {
            Kind = FileOutcomeKind.Analyzed, Entry = entry, Existing = existing, Write = write, Descriptor = descriptor,
            PreviousVersion = previousVersion, PreviousComplete = previousComplete, Diagnostics = diagnostics,
        };
}

/// <summary>
/// Runs the file stage of a folder: the caller's thread classifies the files in order (unchanged files need no worker), changed files go to
/// <c>workers</c> parallel parse workers through a bounded queue, and the results are handed to one committer strictly in file order (a reorder
/// buffer), so everything that depends on the order (rename detection, document and chunk ids) is identical to a sequential run. At most
/// <c>window</c> files are in flight at once (memory bound). The committer is told when the next result is not ready yet (to write its batch
/// meanwhile).
/// </summary>
public static class ParallelFileStage
{
    public static async Task RunAsync(
        IReadOnlyList<SourceEntry> entries,
        int workers,
        int window,
        Func<SourceEntry, CancellationToken, ValueTask<FileOutcome?>> classify,
        Func<SourceEntry, int, CancellationToken, Task<FileOutcome>> parse,
        Func<FileOutcome, CancellationToken, Task> commit,
        Func<CancellationToken, Task> idle,
        CancellationToken cancellationToken)
    {
        if (entries.Count == 0) return;
        workers = Math.Max(1, workers);
        window = Math.Max(workers, window);
        using var stage = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = stage.Token;
        var slots = new SemaphoreSlim(window, window);
        var results = new TaskCompletionSource<FileOutcome>[entries.Count];
        for (var i = 0; i < results.Length; i++) results[i] = new TaskCompletionSource<FileOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var queue = Channel.CreateBounded<int>(new BoundedChannelOptions(window) { SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });

        async Task ProduceAsync()
        {
            try
            {
                for (var i = 0; i < entries.Count; i++)
                {
                    await slots.WaitAsync(token);
                    var outcome = await classify(entries[i], token);
                    if (outcome is not null) results[i].TrySetResult(outcome);
                    else await queue.Writer.WriteAsync(i, token);
                }
                queue.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                queue.Writer.TryComplete(ex);
                throw;
            }
        }

        async Task WorkAsync(int worker)
        {
            await foreach (var index in queue.Reader.ReadAllAsync(token))
            {
                try
                {
                    results[index].TrySetResult(await parse(entries[index], worker, token));
                }
                catch (Exception ex)
                {
                    results[index].TrySetException(ex);
                    throw;
                }
            }
        }

        async Task CommitAllAsync()
        {
            for (var i = 0; i < entries.Count; i++)
            {
                // Parsed results waiting in the window are not committed after a cancellation.
                token.ThrowIfCancellationRequested();
                var next = results[i].Task;
                if (!next.IsCompleted)
                {
                    await idle(token);
                    await next.WaitAsync(token);
                }
                var outcome = await next;
                results[i] = null!; // the outcome (with the file's content) is released once committed
                await commit(outcome, token);
                slots.Release();
            }
        }

        var producer = Task.Run(ProduceAsync, CancellationToken.None);
        var parsers = Enumerable.Range(0, workers).Select(w => Task.Run(() => WorkAsync(w), CancellationToken.None)).ToList();
        var committer = Task.Run(CommitAllAsync, CancellationToken.None);
        var all = new List<Task>(parsers) { producer, committer };
        try
        {
            // The first failure (or the cancellation) stops every task; the committer finishing means all results were written.
            while (all.Count > 0)
            {
                var finished = await Task.WhenAny(all);
                all.Remove(finished);
                if (finished.IsFaulted || finished.IsCanceled) await stage.CancelAsync();
            }
            await committer;
            await producer;
            foreach (var parser in parsers) await parser;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            // Cancelled by a failure of another task: surface that failure.
            var failure = parsers.Append(producer).Append(committer).Select(t => t.Exception?.InnerException)
                .FirstOrDefault(e => e is not null and not OperationCanceledException);
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            throw;
        }
    }
}
