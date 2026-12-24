// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Settings;
using ContextIndex.IntegrationTests.Embeddings;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Engine;
using ContextIndex.Modules.Indexing.Pipeline;
using ContextIndex.Modules.Projects;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// An embedding provider for pipeline tests: deterministic vectors, a configurable delay per batch, and a record of every text it embedded
/// and every batch size (duplicates and overlap become visible).
/// </summary>
public sealed class CountingEmbeddingProviderFactory : IEmbeddingProviderFactory
{
    public const string Id = "count-test";
    public string ProviderId => Id;
    public string DisplayName => "Counting embeddings (tests)";
    public TimeSpan Delay { get; set; } = TimeSpan.FromMilliseconds(30);
    public ConcurrentQueue<string> Texts { get; } = new();
    public ConcurrentQueue<int> BatchSizes { get; } = new();
    /// <summary>Evaluated at the first call (e.g. how many files the file stage had finished then).</summary>
    public Func<int>? Probe { get; set; }
    /// <summary>What the provider reports as its sessions (<see cref="IEmbeddingCapacity.MaxConcurrentCalls"/>).</summary>
    public int Sessions { get; set; } = 2;
    public string? GpuName { get; init; }
    /// <summary>Passage calls after which the provider pauses (throws <see cref="EmbeddingPausedException"/>, like the vector-space guard).</summary>
    public int? PauseAfterCalls { get; set; }
    /// <summary>Passage calls after which the provider waits for <see cref="Release"/> (or for the call's cancellation, e.g. a pause).</summary>
    public int? HoldAfterCalls { get; set; }
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Completed when the first passage call starts (after <see cref="Probe"/> was evaluated).</summary>
    public TaskCompletionSource FirstCall { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Query calls (the device probe before the stage).</summary>
    public int QueryCalls => Volatile.Read(ref queryCalls);
    private int queryCalls;
    public int? ProbeAtFirstCall { get; private set; }
    private int calls;

    public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) => new Provider(profile, this);

    public static async Task UseAsync(TestEnvironment env)
    {
        using var scope = env.Services.CreateScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>();
        var profile = (await profiles.GetDefaultAsync())!;
        profile.Provider = Id;
        profile.Model = "count-test";
        profile.Dimensions = 8;
        await profiles.SaveAsync(profile);
        scope.ServiceProvider.GetRequiredService<IEmbeddingService>().Invalidate();
    }

    private sealed class Provider(EmbeddingProfile profile, CountingEmbeddingProviderFactory owner) : IEmbeddingProvider, IEmbeddingCapacity, IEmbeddingDeviceInfo
    {
        public int MaxConcurrentCalls => owner.Sessions;
        public bool OnGpu => owner.GpuName is not null;
        public string DeviceKind => this.OnGpu ? EmbeddingDeviceKinds.Gpu : EmbeddingDeviceKinds.Cpu;
        public string? DeviceName => owner.GpuName;
        public int BatchTokens => 0;
        public string ModelKey => profile.ModelKey;
        public int Dimensions => 8;
        public int PreferredBatchSize => 8;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));

        public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
        {
            if (purpose == EmbeddingPurpose.Query)
            {
                // Queries are not indexing work (the stage's device probe): not counted.
                Interlocked.Increment(ref owner.queryCalls);
                return inputs.Select(_ => Enumerable.Repeat(0.5f, 8).ToArray()).ToList();
            }
            var call = Interlocked.Increment(ref owner.calls);
            if (call > owner.PauseAfterCalls) throw new EmbeddingPausedException("Embedding paused: the GPU of the vector space is not available (test).");
            if (call == 1 && owner.Probe is { } probe) owner.ProbeAtFirstCall = probe();
            if (call == 1) owner.FirstCall.TrySetResult();
            if (call > owner.HoldAfterCalls) await owner.Release.Task.WaitAsync(cancellationToken);
            await Task.Delay(owner.Delay, cancellationToken);
            owner.BatchSizes.Enqueue(inputs.Count);
            foreach (var input in inputs) owner.Texts.Enqueue(input);
            return inputs.Select(text =>
            {
                var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
                var v = new float[8];
                for (var i = 0; i < 8; i++) v[i] = hash[i] / 255f + 0.01f;
                return v;
            }).ToList();
        }
    }
}

/// <summary>A content analyzer that slows every Markdown file down and counts the files it saw (overlap and worker tests).</summary>
public sealed class SlowMarkdownAnalyzer(TimeSpan delay) : IContentAnalyzer
{
    private int files;
    private int started;
    public string Id => "test-slow";
    public string DisplayName => "Slow test analyzer";
    public string Version => "1";
    public int Priority => -100;
    public int Files => Volatile.Read(ref files);
    /// <summary>Files after which the analyzer waits for <see cref="HoldUntil"/> (at most a minute, then it goes on).</summary>
    public int? HoldAfterFiles { get; set; }
    public Task? HoldUntil { get; set; }
    public bool CanAnalyze(SourceFileDescriptor file) => file.Extension == ".md";

    public async Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        if (Interlocked.Increment(ref started) > HoldAfterFiles && HoldUntil is { } hold)
        {
            try { await hold.WaitAsync(TimeSpan.FromMinutes(1), cancellationToken); }
            catch (TimeoutException) { /* the test's assertion reports it */ }
        }
        await Task.Delay(delay, cancellationToken);
        Interlocked.Increment(ref files);
        return new DocumentAnalysis();
    }
}

/// <summary>
/// The staged indexing pipeline: parallel parse workers give exactly the sequential result, the single writer keeps the file order, embedding
/// overlaps the file stage without duplicates or gaps, pause/resume continue the same run without redoing finished work, a crashed run's
/// checkpoints are picked up, per-stage and per-worker progress is reported and persisted, and the indexing-engine extension points
/// (executor factories, plugin schedulers) are used and fall back safely.
/// </summary>
public class ParallelPipelineTests
{
    /// <summary>The run lifecycle under test: ContextIndex Engine's, or the previous one (<see cref="PreviousPipelineTests"/>).</summary>
    protected virtual bool EnginePipeline => true;

    private Dictionary<string, string?> Lifecycle => new() { ["ContextIndex:Indexing:EnginePipeline"] = EnginePipeline ? "true" : "false" };

    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(120);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<string> DocsAsync(TestEnvironment env, string name, int files, int paragraphs = 3)
    {
        var folder = Path.Combine(env.Root, "sources", name);
        Directory.CreateDirectory(folder);
        for (var i = 0; i < files; i++)
        {
            var text = new StringBuilder($"# Document {i}\n\n");
            for (var p = 0; p < paragraphs; p++)
                text.Append(CultureInfoText($"## Part {p}\n\nParagraph {p} of document {i} talks about orders, invoices and customer number {i * 31 + p}. ")).Append(new string('x', 400 + p * 7)).Append("\n\n");
            // Two files with the same content: rename detection and shared text hashes.
            if (i % 10 == 0) text.Append("Shared closing paragraph that several documents contain.\n");
            await File.WriteAllTextAsync(Path.Combine(folder, $"doc-{i:000}.md"), text.ToString(), Ct);
        }
        return folder;
    }

    private static string CultureInfoText(FormattableString value) => FormattableString.Invariant(value);

    private static async Task SettingsAsync(TestEnvironment env, Action<SystemSettings> change)
    {
        var store = env.Services.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync(Ct);
        change(settings);
        await store.SaveAsync(settings, "test", Ct);
    }

    private static Task<Project> ProjectAsync(TestEnvironment env, string id, string folder, int? parseWorkers = null) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
        {
            Id = id, Name = id, IndexingMode = IndexingMode.Manual, IndexingParseWorkers = parseWorkers,
            Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
        }));

    private static string DatabaseFile(TestEnvironment env, string projectId) =>
        Directory.GetFiles(env.DataDirectory, projectId + "-*.db", SearchOption.AllDirectories).Single();

    /// <summary>The whole index of a project database without project ids (rows in id order).</summary>
    internal static async Task<string> DumpAsync(TestEnvironment env, string projectId)
    {
        SqliteConnection.ClearAllPools();
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabaseFile(env, projectId), Mode = SqliteOpenMode.ReadOnly }.ToString());
        await connection.OpenAsync(Ct);
        var text = new StringBuilder();
        foreach (var row in await connection.QueryAsync<(long Id, string Path, string Hash)>("SELECT id, path, content_hash FROM kn_documents ORDER BY id"))
            text.AppendLine(CultureInfoText($"D {row.Id} {row.Path} {row.Hash}"));
        foreach (var row in await connection.QueryAsync<(long Id, long Doc, long Ordinal, string Hash)>("SELECT id, document_id, ordinal, text_hash FROM kn_chunks ORDER BY id"))
            text.AppendLine(CultureInfoText($"C {row.Id} {row.Doc} {row.Ordinal} {row.Hash}"));
        foreach (var row in await connection.QueryAsync<(long Doc, string Key, string Kind, string Origin)>("SELECT document_id, key, kind, origin FROM kn_entities ORDER BY id"))
            text.AppendLine(CultureInfoText($"E {row.Doc} {row.Key} {row.Kind} {row.Origin}"));
        foreach (var row in await connection.QueryAsync<(long Doc, string From, string To, string Kind)>("SELECT document_id, from_key, to_key, kind FROM kn_relations ORDER BY id"))
            text.AppendLine(CultureInfoText($"R {row.Doc} {row.From} {row.To} {row.Kind}"));
        foreach (var row in await connection.QueryAsync<string>("SELECT text_hash FROM kn_embeddings ORDER BY text_hash"))
            text.AppendLine("V " + row);
        return text.ToString();
    }

    // ------------------------------------------------------------------ file stage

    [Fact]
    public async Task The_parallel_file_stage_commits_in_file_order_within_its_window()
    {
        var entries = Enumerable.Range(0, 200).Select(i => new SourceEntry($"f{i:000}.md", 10, null, null, false)).ToList();
        var committed = new List<string>();
        var inFlight = 0;
        var maxInFlight = 0;
        var random = new Random(7);
        var delays = entries.ToDictionary(e => e.RelativePath, _ => random.Next(0, 5));
        await ParallelFileStage.RunAsync(entries, workers: 8, window: 24,
            (entry, _) => ValueTask.FromResult<FileOutcome?>(entry.RelativePath.EndsWith("5.md", StringComparison.Ordinal)
                ? FileOutcome.Skipped(entry, null, "skipped by the scanner")
                : null),
            async (entry, worker, ct) =>
            {
                var now = Interlocked.Increment(ref inFlight);
                InterlockedMax(ref maxInFlight, now);
                await Task.Delay(delays[entry.RelativePath], ct);
                Interlocked.Decrement(ref inFlight);
                return FileOutcome.Failed(entry, "parse", "worker-" + worker, "parsed", 1);
            },
            (outcome, _) =>
            {
                committed.Add(outcome.Entry.RelativePath);
                return Task.CompletedTask;
            },
            _ => Task.CompletedTask, Ct);
        Assert.Equal(entries.Select(e => e.RelativePath), committed);
        Assert.InRange(maxInFlight, 2, 8);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while (value > (current = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, current) != current) { }
    }

    [Fact]
    public async Task The_parallel_file_stage_stops_on_cancellation_and_surfaces_failures()
    {
        var entries = Enumerable.Range(0, 50).Select(i => new SourceEntry($"f{i}.md", 1, null, null, false)).ToList();
        using var cts = new CancellationTokenSource();
        var commits = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ParallelFileStage.RunAsync(entries, 4, 8,
            (_, _) => ValueTask.FromResult<FileOutcome?>(null),
            async (entry, _, ct) => { await Task.Delay(5, ct); return FileOutcome.Failed(entry, "x", null, "x", 1); },
            async (_, _) => { if (++commits == 10) await cts.CancelAsync(); },
            _ => Task.CompletedTask, cts.Token));
        Assert.InRange(commits, 10, 12);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => ParallelFileStage.RunAsync(entries, 4, 8,
            (_, _) => ValueTask.FromResult<FileOutcome?>(null),
            (entry, _, _) => Task.FromResult(FileOutcome.Failed(entry, "x", null, "x", 1)),
            (outcome, _) => outcome.Entry.RelativePath == "f20.md" ? throw new InvalidOperationException("writer broke") : Task.CompletedTask,
            _ => Task.CompletedTask, Ct));
        Assert.Equal("writer broke", failure.Message);
    }

    [Fact]
    public async Task Parallel_parse_workers_give_the_same_index_as_a_sequential_run()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Lifecycle);
        var folder = env.CopyExamples("shop-system");
        await DocsAsync(env, "shop-system", files: 40);
        // Duplicate content in several files: rename detection and shared chunks must not depend on the order workers finish.
        await File.WriteAllTextAsync(Path.Combine(folder, "copy-a.md"), "# Same\n\nIdentical content.\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "copy-b.md"), "# Same\n\nIdentical content.\n", Ct);
        await ProjectAsync(env, "seq", folder, parseWorkers: 1);
        await ProjectAsync(env, "par", folder, parseWorkers: 8);
        var sequential = await env.IndexAsync("seq");
        var parallel = await env.IndexAsync("par");
        Assert.Equal(IndexRunStatus.Succeeded, sequential.Status);
        Assert.Equal(IndexRunStatus.Succeeded, parallel.Status);
        Assert.True(sequential.ChunksWritten > 20, sequential.Summary);
        Assert.Equal(await DumpAsync(env, "seq"), await DumpAsync(env, "par"));
        Assert.Equal((sequential.FilesAdded, sequential.ChunksWritten, sequential.EntitiesExtracted, sequential.RelationsExtracted, sequential.ChunksEmbedded),
            (parallel.FilesAdded, parallel.ChunksWritten, parallel.EntitiesExtracted, parallel.RelationsExtracted, parallel.ChunksEmbedded));

        // Renames are matched in file order as well: move both copies, re-index both projects.
        File.Move(Path.Combine(folder, "copy-a.md"), Path.Combine(folder, "renamed-1.md"));
        File.Move(Path.Combine(folder, "copy-b.md"), Path.Combine(folder, "renamed-2.md"));
        var seq2 = await env.IndexAsync("seq");
        var par2 = await env.IndexAsync("par");
        Assert.Equal(2, seq2.FilesRenamed);
        Assert.Equal(2, par2.FilesRenamed);
        Assert.Equal(await DumpAsync(env, "seq"), await DumpAsync(env, "par"));
    }

    // ------------------------------------------------------------------ embedding stage

    [Fact]
    public async Task Embedding_overlaps_the_file_stage_without_duplicates_or_gaps_and_reports_per_worker_progress()
    {
        var embeddings = new CountingEmbeddingProviderFactory { Delay = TimeSpan.FromMilliseconds(20) };
        var slow = new SlowMarkdownAnalyzer(TimeSpan.FromMilliseconds(25));
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Lifecycle, fakeEmbeddings: false, configureServices: s =>
        {
            s.AddSingleton<IEmbeddingProviderFactory>(embeddings);
            s.AddSingleton<IContentAnalyzer>(slow);
        });
        await CountingEmbeddingProviderFactory.UseAsync(env);
        await SettingsAsync(env, s =>
        {
            s.EmbeddingOverlap = EmbeddingOverlapMode.Overlap;
            s.IndexingParseWorkers = 4;
            // Small write transactions: the files before the hold below are stored (and can be embedded) while the file stage waits.
            s.IndexingWriteBatchSize = 4;
            s.EmbeddingSessionsPerDevice = 2;
        });
        await ProjectAsync(env, "ov", await DocsAsync(env, "ov", files: 60));
        embeddings.Probe = () => slow.Files;
        // The file stage waits after half of the files until the embedding stage has started: on a busy runner the whole file stage (60 files
        // of 25 ms on 4 workers) could otherwise end before the embedding stage got going, and the overlap was not observable.
        slow.HoldAfterFiles = 30;
        slow.HoldUntil = embeddings.FirstCall.Task;
        var snapshots = new ConcurrentQueue<IndexProgress>();
        var tracker = env.Services.GetRequiredService<IIndexProgressTracker>();
        tracker.Changed += snapshots.Enqueue;
        IndexRun run;
        try { run = await env.IndexAsync("ov"); }
        finally { tracker.Changed -= snapshots.Enqueue; }

        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        // Overlap: the first texts were embedded while the file stage was still working.
        Assert.NotNull(embeddings.ProbeAtFirstCall);
        Assert.True(embeddings.ProbeAtFirstCall < 60, $"first embedding call after {embeddings.ProbeAtFirstCall} of 60 files");
        // No gaps: every chunk has a vector. No duplicates: no text was embedded twice.
        var writer = env.Services.GetRequiredService<IKnowledgeIndexWriter>();
        var profile = await env.WithScopeAsync(sp => sp.GetRequiredService<IEmbeddingProfileStore>().GetDefaultAsync());
        Assert.Equal(0, await writer.CountPendingEmbeddingsAsync(profile!.ModelKey, ["ov"], Ct));
        var texts = embeddings.Texts.ToList();
        Assert.Equal(texts.Count, texts.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(texts.Count, run.ChunksEmbedded);
        Assert.True(run.EmbeddingsPending == 0);
        // Length-sorted batches of at most the provider's preferred size.
        Assert.All(embeddings.BatchSizes, size => Assert.InRange(size, 1, 8));

        // Per-stage and per-worker progress, and one overall bar.
        var stages = snapshots.SelectMany(s => s.Stages).ToList();
        Assert.Contains(stages, s => s.Stage == IndexStages.Parse && s.Workers.Count == 4);
        Assert.Contains(stages, s => s.Stage == IndexStages.Embed && s.Workers.Count >= 1 && s.Workers.All(w => w.Id.Contains('#')));
        Assert.Contains(snapshots, s => s.OverallPercent is > 0 and < 100);
        var last = snapshots.Last();
        Assert.Equal(IndexPhases.Completed, last.Phase);
        Assert.All(last.Stages.Where(s => s.Stage is IndexStages.Parse or IndexStages.Write or IndexStages.Embed), s => Assert.Equal(IndexStageStates.Done, s.State));
        Assert.Equal(100, last.OverallPercent);
        Assert.Contains("total", IndexProgressText.Format(last), StringComparison.Ordinal);
        // Every update carries every stage of the pipeline in its order, from the first to the last: no bar appears late or disappears.
        Assert.All(snapshots, s => Assert.Equal(IndexStages.All, s.Stages.Select(st => st.Stage)));
        // The last update keeps all of them in a final state (the vector index is skipped on SQLite), with the run's outcome.
        Assert.Equal(nameof(IndexRunStatus.Succeeded), last.Outcome);
        Assert.All(last.Stages, s => Assert.True(IndexStageStates.IsFinal(s.State), $"{s.Stage} ended as {s.State}"));
        // The scan counted the files it found, the write stage the documents written of those parsed, linking references (not "1 project").
        Assert.Equal((60L, 60L), (last.Stages[0].Done, last.Stages[0].Total ?? -1));
        Assert.Equal("files", last.Stages[0].Unit);
        Assert.Equal(last.Stages[2].Total, last.Stages[2].Done);
        Assert.Equal("references", last.Stages.Single(s => s.Stage == IndexStages.Link).Unit);
        // A stage that ended never goes back: once done in an update, it is done in every later one.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var snapshot in snapshots)
            foreach (var stage in snapshot.Stages)
            {
                if (seen.Contains(stage.Stage)) Assert.True(stage.State == IndexStageStates.Done, $"{stage.Stage} went back to {stage.State}");
                else if (stage.State == IndexStageStates.Done) seen.Add(stage.Stage);
            }
        // The tracker keeps the final snapshot for the run's views after the run (the coordinator completes it; here the test does).
        tracker.Complete("ov", run.Status.ToString());
        // The stages are stored with the run (they survive a restart): read back from the database, every stage in its final state.
        var stored = await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().SingleAsync(r => r.Id == run.Id, Ct));
        var storedStages = IndexRunStages.Of(stored)!;
        Assert.Equal(IndexStages.All, storedStages.Select(st => st.Stage));
        Assert.All(storedStages, st => Assert.True(IndexStageStates.IsFinal(st.State), $"{st.Stage} stored as {st.State}"));
        Assert.Equal((60L, (long?)60), (storedStages[0].Done, storedStages[0].Total));
        Assert.All(storedStages.Where(st => st.State == IndexStageStates.Done), st => Assert.NotNull(st.FinishedAt));
        var view = IndexRunSummary.From(stored).ToProgress()!;
        Assert.Equal(nameof(IndexRunStatus.Succeeded), view.Outcome);
        Assert.Equal(100, view.OverallPercent);
        Assert.Null(tracker.Get("ov"));
        Assert.Equal(nameof(IndexRunStatus.Succeeded), tracker.Finished(run.Id)?.Outcome);
        Assert.Equal(IndexStages.All, tracker.Finished(run.Id)!.Stages.Select(st => st.Stage));
        Assert.Equal(run.Id, tracker.LastFinished("ov")?.RunId);

        // Persisted progress columns and usage counts.
        Assert.Equal(60, run.FilesProcessed);
        Assert.NotNull(run.Phase);
        Assert.NotNull(run.ProgressUpdatedAt);
        var counts = env.Services.GetRequiredService<FeatureUsageCounters>().Snapshot();
        Assert.Contains("feature:indexing.parse-workers.manual", counts.Keys);
        Assert.Contains("feature:indexing.embedding-overlap.files", counts.Keys);
        Assert.Contains("feature:indexing.embedding-sessions.manual", counts.Keys);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(false, 3)]
    [InlineData(false, 4)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(true, 3)]
    [InlineData(true, 4)]
    public async Task Executor_factories_and_plugin_schedulers_are_used_and_unlicensed_ones_fall_back(bool directMl, int replicas)
    {
        var detector = new FakeEmbeddingGpuDetector { Unsupported = directMl ? null : "No DirectML adapter" };
        var embeddings = new CountingEmbeddingProviderFactory
        {
            Delay = TimeSpan.FromMilliseconds(5),
            GpuName = detector.GpuUnsupported() is null ? detector.Adapters()[0].Name : null,
        };
        var scheduler = new RecordingScheduler();
        var source = new TestEngineSource(scheduler);
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Lifecycle, fakeEmbeddings: false, configureServices: s =>
        {
            s.AddSingleton<IEmbeddingProviderFactory>(embeddings);
            s.Replace(ServiceDescriptor.Singleton<IEmbeddingGpuDetector>(detector));
            s.AddSingleton<IEmbeddingExecutorFactory>(sp => new ReplicaFactory(sp.GetRequiredService<IEmbeddingGpuDetector>(), replicas));
            s.Replace(ServiceDescriptor.Singleton<IIndexingEngineSource>(source));
        });
        await CountingEmbeddingProviderFactory.UseAsync(env);
        await SettingsAsync(env, s => s.EmbeddingScheduler = "acme.test/multi");
        await ProjectAsync(env, "eng", await DocsAsync(env, "eng", files: 20));
        var snapshots = new ConcurrentQueue<IndexProgress>();
        var tracker = env.Services.GetRequiredService<IIndexProgressTracker>();
        tracker.Changed += snapshots.Enqueue;
        var run = await env.IndexAsync("eng");
        tracker.Changed -= snapshots.Enqueue;
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        var request = Assert.Single(scheduler.Requests);
        Assert.True(request.Resources.LogicalProcessors > 0);
        var ids = Enumerable.Range(1, replicas).Select(i => $"{(directMl ? "directml-0" : "cpu")}-replica-{i}").ToArray();
        Assert.Equal(ids, request.Resources.Executors.Select(e => e.Id));
        Assert.All(request.Resources.Executors, e => Assert.Equal(directMl ? EmbeddingDeviceKinds.Gpu : EmbeddingDeviceKinds.Cpu, e.DeviceKind));
        Assert.Equal(replicas > 1, scheduler.Routes > 0);
        Assert.Contains(3, embeddings.BatchSizes);
        Assert.All(embeddings.BatchSizes, size => Assert.InRange(size, 1, 3));
        var embedWorkers = snapshots.SelectMany(s => s.Stages).Where(s => s.Stage == IndexStages.Embed).SelectMany(s => s.Workers).Select(w => w.Id).ToHashSet();
        Assert.All(ids, replica => Assert.Contains(embedWorkers, id => id.StartsWith(replica + "#", StringComparison.Ordinal)));

        // Unlicensed: the built-in scheduler runs, the fallback is recorded in the run's diagnostics.
        source.Licensed = true;
        scheduler.Requests.Clear();
        await File.WriteAllTextAsync(Path.Combine(env.Root, "sources", "eng", "new.md"), "# New\n\nA new document for the second run.\n", Ct);
        var second = await env.IndexAsync("eng");
        Assert.Equal(IndexRunStatus.Succeeded, second.Status);
        Assert.Empty(scheduler.Requests);
        var diagnostics = await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == second.Id).ToListAsync(Ct));
        Assert.Contains(diagnostics, d => d.Component == "scheduler" && d.Message.Contains("licence", StringComparison.Ordinal));
        Assert.Equal(IndexingEngineApi.DefaultSchedulerId, EmbeddingSchedulerResolver.Resolve("missing.scheduler", source).Id);
    }

    private sealed class RecordingScheduler : IEmbeddingWorkScheduler
    {
        public ConcurrentQueue<EmbeddingScheduleRequest> Requests { get; } = new();
        public int Routes;
        public string Id => "acme.test/multi";
        public string DisplayName => "Test multi-device scheduler";
        public int ContractVersion => IndexingEngineApi.Version;

        public EmbeddingSchedulePlan Plan(EmbeddingScheduleRequest request)
        {
            this.Requests.Enqueue(request);
            return new EmbeddingSchedulePlan { BatchSize = 3, QueueDepth = 2 };
        }

        public string? Route(EmbeddingBatchRoutingRequest request)
        {
            Interlocked.Increment(ref Routes);
            return request.Executors.OrderBy(e => e.InFlight).First().Id;
        }
    }

    private sealed class TestEngineSource(IEmbeddingWorkScheduler scheduler) : IIndexingEngineSource
    {
        public bool Licensed { get; set; }
        public IReadOnlyList<EmbeddingSchedulerRegistration> Schedulers =>
            [new("acme.test", "Acme test plugin", scheduler, Licensed, () => Licensed ? new PluginLicenseStatus("invalid", "no licence", DateTimeOffset.UtcNow) : null)];
        public IReadOnlyList<ProgressObserverRegistration> Observers => [];
    }

    private sealed class ReplicaFactory(IEmbeddingGpuDetector detector, int replicas) : IEmbeddingExecutorFactory
    {
        public int Priority => 10;
        public IReadOnlyList<IEmbeddingExecutor> TryCreate(IEmbeddingProvider provider, EmbeddingSessionPoolOptions options)
        {
            var device = detector.GpuUnsupported() is null ? $"directml-{detector.Adapters()[0].Index}" : "cpu";
            return Enumerable.Range(1, replicas).Select(i => new ProviderEmbeddingExecutor(provider, 1, $"{device}-replica-{i}")).ToArray();
        }
    }

    // ------------------------------------------------------------------ pause, resume, recovery

    [Fact]
    public async Task A_provider_pause_stops_the_embedding_stage_without_failing_the_run()
    {
        var embeddings = new CountingEmbeddingProviderFactory { Delay = TimeSpan.FromMilliseconds(5), PauseAfterCalls = 2, Sessions = 1 };
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Lifecycle, fakeEmbeddings: false, configureServices: s => s.AddSingleton<IEmbeddingProviderFactory>(embeddings));
        await CountingEmbeddingProviderFactory.UseAsync(env);
        await SettingsAsync(env, s => s.EmbeddingOverlap = EmbeddingOverlapMode.AfterFiles);
        await ProjectAsync(env, "pa", await DocsAsync(env, "pa", files: 30));
        var snapshots = new ConcurrentQueue<IndexProgress>();
        var tracker = env.Services.GetRequiredService<IIndexProgressTracker>();
        tracker.Changed += snapshots.Enqueue;
        IndexRun run;
        try { run = await env.IndexAsync("pa"); }
        finally { tracker.Changed -= snapshots.Enqueue; }

        // Not a failure: the run succeeds, the vectors computed before the pause are kept, the rest stays pending for the next run.
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        Assert.InRange(run.ChunksEmbedded, 1, 2 * 8);
        Assert.True(run.EmbeddingsPending > 0, "the remaining chunks stay pending");
        var writer = env.Services.GetRequiredService<IKnowledgeIndexWriter>();
        var model = (await env.WithScopeAsync(sp => sp.GetRequiredService<IEmbeddingProfileStore>().GetDefaultAsync(Ct)))!.ModelKey;
        Assert.Equal(run.EmbeddingsPending, await writer.CountPendingEmbeddingsAsync(model, ["pa"], Ct));

        // A distinct stage state with the provider's reason, an information (not a warning) in the run's diagnostics.
        var embed = snapshots.Last().Stages.Single(s => s.Stage == IndexStages.Embed);
        Assert.Equal(IndexStageStates.Paused, embed.State);
        Assert.Contains("not available", embed.Note, StringComparison.Ordinal);
        var diagnostics = await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == run.Id).ToListAsync(Ct));
        var paused = Assert.Single(diagnostics, d => d.Component == "embeddings");
        Assert.Equal(DiagnosticSeverity.Info, paused.Severity);
        Assert.Contains("when the device is back", paused.Message, StringComparison.Ordinal);

        // When the device is back, the next run embeds only what was left.
        embeddings.PauseAfterCalls = null;
        var before = embeddings.Texts.Count;
        var next = await env.IndexAsync("pa");
        Assert.Equal(IndexRunStatus.Succeeded, next.Status);
        Assert.Equal(0, next.EmbeddingsPending);
        Assert.Equal(run.EmbeddingsPending, embeddings.Texts.Count - before);
    }

    [Fact]
    public void The_built_in_executor_follows_the_providers_sessions()
    {
        var factory = new ProviderEmbeddingExecutorFactory();
        var gpu = new CapacityProvider(3);
        // Automatic: the provider's sessions, within the administrator's bounds.
        Assert.Equal(3, Assert.Single(factory.TryCreate(gpu, new EmbeddingSessionPoolOptions())!).Capacity.MaxConcurrentBatches);
        Assert.Equal(2, Assert.Single(factory.TryCreate(gpu, new EmbeddingSessionPoolOptions(null, 1, 2))!).Capacity.MaxConcurrentBatches);
        Assert.Equal(3, ProviderEmbeddingExecutorFactory.AutomaticBatches(gpu));
        // A fixed number applies as it is (more calls wait for a free session); the device kind comes from the provider.
        var fixedCount = Assert.Single(factory.TryCreate(gpu, new EmbeddingSessionPoolOptions(5))!);
        Assert.Equal(5, fixedCount.Capacity.MaxConcurrentBatches);
        Assert.Equal(EmbeddingDeviceKinds.Gpu, fixedCount.Capacity.DeviceKind);
        // Providers without a capacity (servers, plugins) are always called one batch at a time.
        var plain = new PlainProvider();
        Assert.Equal(1, Assert.Single(factory.TryCreate(plain, new EmbeddingSessionPoolOptions(4))!).Capacity.MaxConcurrentBatches);
        Assert.Equal(1, ProviderEmbeddingExecutorFactory.AutomaticBatches(plain));
        Assert.Equal(EmbeddingDeviceKinds.Unknown, factory.TryCreate(plain, new EmbeddingSessionPoolOptions())![0].Capacity.DeviceKind);
    }

    private class PlainProvider : IEmbeddingProvider
    {
        public string ModelKey => "plain";
        public int Dimensions => 4;
        public int PreferredBatchSize => 8;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));
        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<float[]>>(inputs.Select(_ => new float[4]).ToList());
    }

    private sealed class CapacityProvider(int sessions) : PlainProvider, IEmbeddingCapacity
    {
        public int MaxConcurrentCalls => sessions;
        public bool OnGpu => true;
        public int BatchTokens => 8192;
    }

    [Fact]
    public async Task A_paused_run_keeps_its_work_and_resumes_without_redoing_it()
    {
        // The stage stops after a few batches until the test lets it go on: the pause always comes while it embeds (on a busy runner the whole
        // run could otherwise end before the pause, and a run that has ended is not paused).
        var embeddings = new CountingEmbeddingProviderFactory { Delay = TimeSpan.FromMilliseconds(150), HoldAfterCalls = 4 };
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Lifecycle, fakeEmbeddings: false, configureServices: s => s.AddSingleton<IEmbeddingProviderFactory>(embeddings));
        await CountingEmbeddingProviderFactory.UseAsync(env);
        await SettingsAsync(env, s =>
        {
            s.IndexingProgressPersistSeconds = 2;
            s.EmbeddingSessionsPerDevice = 1;
        });
        await ProjectAsync(env, "pz", await DocsAsync(env, "pz", files: 40));
        // The environment's logger (warnings and errors reach the test log): a failing worker is named there instead of leaving a run "Running".
        using var coordinator = new IndexingCoordinator(env.Services.GetRequiredService<IServiceScopeFactory>(), env.Services.GetRequiredService<IIndexProgressTracker>(),
            new IndexingOptions { EnableBackgroundScheduling = false, MaxConcurrentRuns = 1 },
            env.Services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<IndexingCoordinator>>());
        await coordinator.StartAsync(Ct);
        try
        {
            var run = await coordinator.EnqueueAsync("pz", IndexTrigger.Api, false, "test", Ct);
            // Progress is persisted while the run works (not only at the end).
            var persisted = await WaitForRunAsync(env, r => r.Id == run.Id && r.ProgressUpdatedAt is not null && r.ChunksEmbedded > 0, "persisted progress");
            Assert.NotNull(persisted.Phase);
            Assert.True(await coordinator.PauseAsync(run.Id, Ct));
            var paused = await WaitForRunAsync(env, r => r.Id == run.Id && r.Status == IndexRunStatus.Paused, "the paused run");
            Assert.Null(paused.FinishedAt);
            Assert.Contains("Paused", paused.Summary, StringComparison.Ordinal);
            await WaitForAsync(() => Task.FromResult(coordinator.IsRunning("pz") ? null : "idle"), "the run to stop");

            var writer = env.Services.GetRequiredService<IKnowledgeIndexWriter>();
            var model = (await env.WithScopeAsync(sp => sp.GetRequiredService<IEmbeddingProfileStore>().GetDefaultAsync()))!.ModelKey;
            var pendingAtPause = await writer.CountPendingEmbeddingsAsync(model, ["pz"], Ct);
            Assert.True(pendingAtPause > 0, "the pause stopped the embedding stage early");
            var callsBeforePause = embeddings.Texts.Count;
            var storedAtPause = (await DumpAsync(env, "pz")).Split('\n').Where(l => l.StartsWith("V ", StringComparison.Ordinal)).Select(l => l[2..].Trim())
                .ToHashSet(StringComparer.Ordinal);
            Assert.NotEmpty(storedAtPause);

            // The status service and the MCP tool see the paused run; the scheduler's triggers leave it paused.
            var status = await env.WithScopeAsync(sp => sp.GetRequiredService<IndexStatusService>().GetAsync(TestEnvironment.Admin, "pz", 5, Ct));
            Assert.Equal(run.Id, status.Projects.Single().PausedRun?.Id);
            Assert.False(status.Projects.Single().UpToDate);
            var absorbed = await coordinator.EnqueueAsync("pz", IndexTrigger.Schedule, false, "scheduler", Ct);
            Assert.Equal(run.Id, absorbed.Id);
            Assert.Equal(IndexRunStatus.Paused, (await WaitForRunAsync(env, r => r.Id == run.Id, "the run")).Status);

            embeddings.Release.TrySetResult();
            var resumed = await coordinator.ResumeAsync(run.Id, Ct);
            Assert.NotNull(resumed);
            var finished = await WaitForRunAsync(env, r => r.Id == run.Id && r.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors or IndexRunStatus.Failed,
                "the resumed run");
            Assert.Equal(IndexRunStatus.Succeeded, finished.Status);
            Assert.Equal(0, await writer.CountPendingEmbeddingsAsync(model, ["pz"], Ct));
            // Each stored vector counts once over the pause, the live progress copies and the end of the run.
            var storedAtEnd = (await DumpAsync(env, "pz")).Split('\n').Count(l => l.StartsWith("V ", StringComparison.Ordinal));
            Assert.Equal(storedAtEnd, finished.ChunksEmbedded);
            // Finished work was not redone: no text whose vector was stored before the pause was embedded again after the resume (texts in
            // flight at the pause were never stored and may be embedded again).
            var after = embeddings.Texts.ToList().Skip(callsBeforePause).ToList();
            Assert.NotEmpty(after);
            Assert.DoesNotContain(after, t => storedAtPause.Contains(Core.Text.EmbeddingText.Hash(t)));
            // Each file counts once: stored before the pause (added), not again as unchanged after the resume.
            Assert.Equal(40, finished.FilesAdded);
            Assert.Equal(0, finished.FilesUnchanged);

            var audit = await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().AuditEvents.AsNoTracking()
                .Where(a => a.Action == "indexing.run-paused" || a.Action == "indexing.run-resumed").Select(a => a.Action).ToListAsync(Ct));
            Assert.Contains("indexing.run-paused", audit);
            Assert.Contains("indexing.run-resumed", audit);
            var final = await env.WithScopeAsync(sp => sp.GetRequiredService<IndexStatusService>().GetAsync(TestEnvironment.Admin, "pz", 5, Ct));
            Assert.True(final.Projects.Single().UpToDate);
            Assert.Null(final.Projects.Single().PausedRun);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_crashed_run_leaves_checkpoints_that_the_next_run_continues_from()
    {
        var slow = new SlowMarkdownAnalyzer(TimeSpan.FromMilliseconds(15));
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Lifecycle, configureServices: s => s.AddSingleton<IContentAnalyzer>(slow));
        await SettingsAsync(env, s =>
        {
            s.IndexingParseWorkers = 2;
            s.IndexingWriteBatchSize = 4;
        });
        await ProjectAsync(env, "cr", await DocsAsync(env, "cr", files: 80));
        var reader = env.Services.GetRequiredService<IKnowledgeIndexReader>();

        // "Crash": the run is stopped after some documents were stored, before linking.
        using (var scope = env.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
            var run = new IndexRun { ProjectId = "cr", Trigger = IndexTrigger.Manual, Status = IndexRunStatus.Running, StartedAt = DateTimeOffset.UtcNow };
            db.IndexRuns.Add(run);
            await db.SaveChangesAsync(Ct);
            using var cts = new CancellationTokenSource();
            var pipeline = scope.ServiceProvider.GetRequiredService<IndexingPipeline>();
            var task = pipeline.ExecuteAsync(run, cts.Token);
            await WaitForAsync(async () => (await reader.GetStatisticsAsync(["cr"], Ct)).SingleOrDefault()?.Documents >= 20 ? "some" : null, "some stored files");
            await cts.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        }
        var writer = env.Services.GetRequiredService<IKnowledgeIndexWriter>();
        var checkpoint = await writer.GetMetaAsync("cr", "checkpoint:link-pending-since", Ct);
        Assert.False(string.IsNullOrEmpty(checkpoint), "the unlinked documents are recorded");

        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        counters.Clear();
        var next = await env.IndexAsync("cr");
        Assert.Equal(IndexRunStatus.Succeeded, next.Status);
        // The documents stored by the crashed run are not stored again (unchanged), but linked; the checkpoint is cleared.
        Assert.True(next.FilesUnchanged >= 20, next.Summary);
        Assert.Equal(80, next.FilesUnchanged + next.FilesAdded);
        Assert.Equal("", await writer.GetMetaAsync("cr", "checkpoint:link-pending-since", Ct));
        Assert.Contains("feature:indexing.checkpoint-resume", counters.Snapshot().Keys);
    }

    // ------------------------------------------------------------------ settings, keys, formatting

    [Fact]
    public void New_settings_are_validated_and_new_usage_keys_are_allow_listed()
    {
        var bad = new SystemSettings
        {
            IndexingParseWorkers = 65, EmbeddingSessionsMin = 4, EmbeddingSessionsMax = 2, EmbeddingScheduler = "Bad Id!", EmbeddingSkipFolders = ["a/b"],
            VectorIndexBuildMemoryMb = 10, IndexingProgressPersistSeconds = 1,
        };
        var errors = SettingsStore.ValidateFields(bad);
        foreach (var field in new[] { "IndexingParseWorkers", "EmbeddingSessionsMin", "EmbeddingScheduler", "EmbeddingSkipFolders", "VectorIndexBuildMemoryMb", "IndexingProgressPersistSeconds" })
            Assert.True(errors.ContainsKey(field), field);
        Assert.Empty(SettingsStore.ValidateFields(new SystemSettings()));
        Assert.Empty(SettingsStore.ValidateFields(new SystemSettings { EmbeddingScheduler = "acme.indexing/multi-gpu", EmbeddingSessionsPerDevice = 4 }));

        var allowed = FeatureUsageKeys.Allowed[FeatureUsageKeys.Feature];
        Assert.Empty(IndexingUsage.AllKeys().Except(allowed, StringComparer.Ordinal));

        var options = ContextIndex.Modules.Indexing.Embedding.EmbeddingStageOptions.From(new SystemSettings { EmbeddingSkipTestAndGeneratedFolders = true, EmbeddingSkipMinChunks = 100 }, 99);
        Assert.Null(options.ExcludedFolders); // below the size threshold: everything is embedded
        options = ContextIndex.Modules.Indexing.Embedding.EmbeddingStageOptions.From(new SystemSettings { EmbeddingSkipTestAndGeneratedFolders = true, EmbeddingSkipMinChunks = 100 }, 100);
        Assert.Contains("tests", options.ExcludedFolders!);
        Assert.Null(ContextIndex.Modules.Indexing.Embedding.EmbeddingStageOptions.From(new SystemSettings(), 10_000_000).ExcludedFolders); // off by default
    }

    [Fact]
    public void Overall_progress_is_weighted_and_its_eta_is_the_latest_stage()
    {
        IndexStageProgress S(string stage, string state, long done, long? total, double? eta) => new(stage, state, done, total, null, eta);
        var stages = new[]
        {
            S(IndexStages.Scan, IndexStageStates.Done, 1, 1, null),
            S(IndexStages.Parse, IndexStageStates.Running, 50, 100, 30),
            S(IndexStages.Write, IndexStageStates.Running, 40, 100, 35),
            S(IndexStages.Corpus, IndexStageStates.Pending, 0, null, null),
            S(IndexStages.Link, IndexStageStates.Pending, 0, null, null),
            S(IndexStages.Embed, IndexStageStates.Running, 10, 1000, 600),
            S(IndexStages.VectorIndex, IndexStageStates.Skipped, 0, null, null),
        };
        var overall = IndexStageWeights.Overall(stages)!.Value;
        Assert.InRange(overall, 10, 25);
        Assert.Equal(600, IndexStageWeights.Eta(stages));
        Assert.Null(IndexStageWeights.Eta([S(IndexStages.Embed, IndexStageStates.Running, 1, null, null)]));
        Assert.Equal("[##########..........]", IndexProgressText.Bar(50, 20));
        Assert.Equal("1h 05m", IndexProgressText.Duration(3900));
        var text = IndexProgressText.Format(new IndexProgress
        {
            RunId = Guid.NewGuid(), ProjectId = "demo", Phase = IndexPhases.Indexing, Stages = stages.Select(s => s with
            {
                Workers = s.Stage == IndexStages.Parse ? [new IndexWorkerProgress("parse-1", "Worker 1", IndexStageStates.Running, 25, 2.5, "docs/a.md")] : [],
            }).ToList(), OverallPercent = overall, EtaSeconds = 600,
        });
        Assert.Contains("parse", text, StringComparison.Ordinal);
        Assert.Contains("Worker 1", text, StringComparison.Ordinal);
        Assert.Contains("10m 00s left", text, StringComparison.Ordinal);
        // Every stage is listed, also the skipped vector index (it used to be left out: the stage list changed while a run worked).
        Assert.Matches(@"vector-index\s+skipped", text);
    }

    // ------------------------------------------------------------------ helpers

    private static Task<List<IndexRun>> RunsAsync(TestEnvironment env) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().ToListAsync());

    private static Task<IndexRun> WaitForRunAsync(TestEnvironment env, Func<IndexRun, bool> predicate, string what) =>
        WaitForAsync(async () => (await RunsAsync(env)).FirstOrDefault(predicate), what, async () => string.Join("; ",
            (await RunsAsync(env)).Select(r => $"{r.Id}: {r.Status} phase {r.Phase} files {r.FilesProcessed} embedded {r.ChunksEmbedded} ({r.Summary})"
                                               + LiveStages(env, r.ProjectId))));

    /// <summary>The live progress of a project's run (every stage's state and count): where a run that does not end is waiting.</summary>
    private static string LiveStages(TestEnvironment env, string projectId) =>
        env.Services.GetRequiredService<IIndexProgressTracker>().Get(projectId) is { } live
            ? $" live: {live.Phase}, " + string.Join(", ", live.Stages.Select(s => $"{s.Stage} {s.State} {s.Done}/{s.Total}"))
            : " live: -";

    private static async Task<T> WaitForAsync<T>(Func<Task<T?>> probe, string what, Func<Task<string>>? describe = null) where T : class
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(Generous);
        while (true)
        {
            if (await probe() is { } value) return value;
            try { await Task.Delay(50, timeout.Token); }
            catch (OperationCanceledException) when (!Ct.IsCancellationRequested)
            {
                Assert.Fail("Timed out waiting for " + what + (describe is null ? "" : " (" + await describe() + ")"));
            }
        }
    }
}

/// <summary>The same rules with the previous run lifecycle (<c>ContextIndex:Indexing:EnginePipeline</c> = <c>false</c>), as long as it is there.</summary>
public sealed class PreviousPipelineTests : ParallelPipelineTests
{
    protected override bool EnginePipeline => false;
}
