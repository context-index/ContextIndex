// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing.Engine;
using ContextIndex.Modules.Indexing.Pipeline;
using Microsoft.Extensions.Logging;
using EngineEmbeddings = global::ContextIndex.Engine.Embeddings;
using EngineMessage = global::ContextIndex.Engine.EngineMessage;
using EngineMessageCodes = global::ContextIndex.Engine.EngineMessageCodes;

namespace ContextIndex.Modules.Indexing.Embedding;

/// <summary>
/// The embedding stage on the dispatcher of ContextIndex Engine (<see cref="EngineEmbeddings.EmbeddingDispatcher"/>). The engine forms the batches,
/// keeps the devices busy, tries a failed batch once more, moves the batch of a failed device and repeats the last batches. The product keeps
/// what it decides about them: the plugin scheduler (its API does not change), the choice without one, which batch is worth a repeat, the
/// provider's own placement as the reserve of a pool, pauses, and the figures per device.
/// </summary>
public sealed partial class EmbeddingIndexer
{
    private sealed partial class StageRun
    {
        /// <summary>
        /// Batches the engine reads ahead of the devices or holds finished. The prefetch the administrator sets stays in <see cref="batches"/>.
        /// </summary>
        private const int EngineWaitingBatches = 2;

        /// <summary>How long nothing is repeated at the tail before the running batches are looked at again.</summary>
        private static readonly TimeSpan RepeatCheck = TimeSpan.FromMilliseconds(200);

        private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(1);

        /// <summary>Under <see cref="joinGate"/>: a pool that joins changes the plan of the dispatcher.</summary>
        private EngineDispatch? engineDispatch;

        // For the nested classes: the parameters of the constructor are not members.
        private string ProjectId => projectId;
        private EmbeddingStageOptions Options => options;
        private StageMeter Meter => context.Embed;
        private IEmbeddingWorkScheduler? Scheduler => choice.Plugin;

        private async Task EngineDispatchAsync(CancellationToken token)
        {
            var dispatch = new EngineDispatch(this, token);
            lock (joinGate)
            {
                dispatch.UsePlan();
                engineDispatch = dispatch;
            }
            try
            {
                // Not cancelled with the stage: the devices end their batches at once then (EngineDevice), and what is computed is still stored.
                await foreach (var result in dispatch.RunAsync(failed.Token)) await results.Writer.WriteAsync(result, failed.Token);
            }
            catch (EngineEmbeddings.EmbeddingException) when (token.IsCancellationRequested || Volatile.Read(ref pausedReason) is not null)
            {
                // The stage was stopped, or its last device paused: the texts left stay pending.
            }
            finally
            {
                if (Volatile.Read(ref pausedReason) is not null) paused.Cancel();
                dispatch.ReleaseRest();
                ReleasePrepared();
                results.Writer.TryComplete();
            }
        }

        /// <summary>
        /// A device could not compute a batch (after the engine's second try, where there is one). While others work it leaves the run, and the
        /// engine gives its batch to them; the last one ends the stage, paused or failed.
        /// </summary>
        private void DeviceFailed(ExecutorState executor, Exception ex, int texts, long characters, TimeSpan elapsed)
        {
            // Another batch of the last device after the first one paused the stage.
            if (Volatile.Read(ref pausedReason) is not null) return;
            var isPause = ex is EmbeddingPausedException;
            bool isLast;
            lock (joinGate)
            {
                // Decided together: a pool either joined before, and works on, or it does not join a stage that is paused.
                isLast = !OthersAlive(executor);
                if (isLast && isPause) Volatile.Write(ref pausedReason, ex.Message);
            }
            if (!isLast)
            {
                Observe(executor, texts, characters, 0, elapsed, false, ex.Message);
                TakeOut(executor, isPause ? EmbeddingPoolDeviceStates.Paused : EmbeddingPoolDeviceStates.Failed, ex);
            }
            else if (isPause)
            {
                // Not a failure: the provider waits for its device. Without a device the engine ends the run behind the finished batches.
                logger.LogInformation("Embedding of {Project} paused by the provider: {Reason}", projectId, ex.Message);
            }
            else if (executors.Count > 1)
            {
                Observe(executor, texts, characters, 0, elapsed, false, ex.Message);
                TakeOut(executor, EmbeddingPoolDeviceStates.Failed, ex);
                Fail(EveryDeviceFailed());
            }
            else Fail(ex);
        }

        /// <summary>
        /// A pool's executor starts, or one of the provider's own: those a pool replaced get work only when every device of the pool left the stage.
        /// (A batch the engine gave them before it knew the pool is not that.)
        /// </summary>
        private void TakeOver(ExecutorState executor)
        {
            if (executor.Retired && !executors.Any(e => e.Alive)) ReviveOwn();
        }

        /// <summary>
        /// The devices and the scheduler of the stage, as the dispatcher of the engine sees them. Its calls to the scheduler come one after the
        /// other; <see cref="UsePlan"/> comes from outside.
        /// </summary>
        private sealed class EngineDispatch(StageRun stage, CancellationToken stopped) : EngineEmbeddings.IEmbeddingPool, EngineEmbeddings.IEmbeddingScheduler
        {
            /// <summary>The texts the engine has and the stage has no vector of yet.</summary>
            private readonly ConcurrentDictionary<long, EmbeddingWorkPageItem> open = new();
            private EngineDevice[] devices = [];
            private EngineEmbeddings.EmbeddingDispatcher? dispatcher;
            private long lastId;
            private long unread;

            private IReadOnlyList<EngineDevice> Devices => Volatile.Read(ref devices);

            // ---------------------------------------------------------- the run

            /// <summary>
            /// Gives the engine the stage's executors as they are now (under <see cref="joinGate"/>): at the start, and when a pool joins. The
            /// provider's own executors a pool replaced stay in the pool without being in the plan: the engine uses them when all others failed.
            /// </summary>
            public void UsePlan()
            {
                var known = Devices;
                var now = stage.executors.Select((state, i) => i < known.Count ? known[i] : new EngineDevice(stage, state, i, stopped)).ToArray();
                Volatile.Write(ref devices, now);
                var planned = now.Where(d => !d.State.Retired).ToList();
                var plan = new EngineEmbeddings.EmbeddingPoolPlan([.. planned.Select(d => new EngineEmbeddings.EmbeddingPoolDeviceUse(d.DeviceId))])
                {
                    BatchTexts = stage.BatchSize,
                    MaxBatchTexts = planned.Where(d => d.State.MaxBatchTexts is not null).ToDictionary(d => d.DeviceId, d => d.State.MaxBatchTexts!.Value, StringComparer.Ordinal),
                    RepeatLastBatches = Volatile.Read(ref stage.stealTail),
                };
                if (dispatcher is null)
                {
                    var delay = stage.Options.RetryDelay;
                    dispatcher = new EngineEmbeddings.EmbeddingDispatcher(this, this, plan, new EngineEmbeddings.EmbeddingDispatcherOptions
                    {
                        MaxWaitingBatches = EngineWaitingBatches,
                        DeviceRetryDelay = delay < TimeSpan.Zero ? TimeSpan.Zero : delay > MaxRetryDelay ? MaxRetryDelay : delay,
                    });
                }
                else dispatcher.ChangePlan(plan);
            }

            public async IAsyncEnumerable<BatchResult> RunAsync([EnumeratorCancellation] CancellationToken cancellationToken)
            {
                await foreach (var done in dispatcher!.RunAsync(ReadAsync(CancellationToken.None), cancellationToken))
                {
                    var items = new List<EmbeddingWorkPageItem>(done.Count);
                    var vectors = new List<float[]>(done.Count);
                    long tokens = 0, characters = 0;
                    foreach (var (id, result) in done)
                    {
                        if (!open.TryRemove(id, out var item)) throw new InvalidOperationException("The engine returned a text twice.");
                        items.Add(item);
                        vectors.Add(MemoryMarshal.TryGetArray(result.Vector, out var array) && array.Offset == 0 && array.Count == array.Array!.Length
                            ? array.Array : result.Vector.ToArray());
                        tokens += result.Tokens;
                        characters += item.Text.Length;
                    }
                    // The engine reports tokens per batch only: the counts of the single texts were noted by the device that computed them.
                    var textTokens = items.Select(i => stage.textTokens.TryRemove(i.Text, out var counted) ? counted : (int?)null).ToList();
                    yield return new BatchResult(new WorkBatch(items, characters),
                        new EmbeddingCallResult(vectors, tokens, EmbeddingTokenSource.Estimate) { TextTokens = textTokens });
                }
            }

            /// <summary>The texts of the prepared batches. They end when the stage is stopped, so that the engine does not wait for more.</summary>
            private async IAsyncEnumerable<EngineEmbeddings.EmbeddingWork> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
            {
                // The engine cancels its own token when it ends without the stage being stopped (its last device paused).
                using var end = CancellationTokenSource.CreateLinkedTokenSource(stopped, cancellationToken);
                while (await NextOrEndAsync(end.Token) is { } batch)
                {
                    var first = lastId + 1;
                    foreach (var item in batch.Items) open[++lastId] = item;
                    Interlocked.Add(ref unread, batch.Items.Count);
                    for (var i = 0; i < batch.Items.Count; i++)
                    {
                        Interlocked.Decrement(ref unread);
                        yield return new EngineEmbeddings.EmbeddingWork(first + i, batch.Items[i].Text);
                    }
                }
            }

            private async ValueTask<WorkBatch?> NextOrEndAsync(CancellationToken end)
            {
                try { return await stage.NextAsync(end); }
                catch (OperationCanceledException) when (end.IsCancellationRequested) { return null; }
            }

            /// <summary>The texts without a vector are no longer in flight (after the run).</summary>
            public void ReleaseRest()
            {
                foreach (var item in open.Values) stage.inFlight.TryRemove(item.TextHash, out _);
                open.Clear();
            }

            // ---------------------------------------------------------- the pool

            IReadOnlyList<EngineEmbeddings.IEmbeddingExecutor> EngineEmbeddings.IEmbeddingPool.Executors => Volatile.Read(ref devices);

            /// <summary>The stage keeps the states of its devices itself.</summary>
            IReadOnlyList<EngineEmbeddings.EmbeddingDeviceStatus> EngineEmbeddings.IEmbeddingPool.Devices => [];

            /// <summary>No device is announced here: the ones that join come with a plan, and a stage does not wait for them without a device.</summary>
            public ValueTask<bool> WaitForChangeAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

            /// <summary>The executors are the stage's.</summary>
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;

            // ---------------------------------------------------------- the scheduler

            /// <summary>Not asked: the stage plans before it creates the dispatcher (<see cref="PlanStage"/>, <see cref="OpenPoolAsync"/>).</summary>
            public ValueTask<EngineEmbeddings.EmbeddingPoolPlan?> PlanAsync(EngineEmbeddings.EmbeddingPoolRequest request, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult<EngineEmbeddings.EmbeddingPoolPlan?>(null);

            /// <summary>
            /// The plugin scheduler's choice among the free executors, else the least loaded one, and among equal ones the fastest. The engine ends a
            /// hold after 2 seconds, like <see cref="IndexingEngineApi.MaxHold"/>.
            /// </summary>
            public EngineEmbeddings.EmbeddingRoute Route(EngineEmbeddings.EmbeddingRouteRequest request)
            {
                if (stopped.IsCancellationRequested) return EngineEmbeddings.EmbeddingRoute.Automatic;
                var loads = request.Devices.Select(load => (Device: Find(load.DeviceId), load.Running)).ToList();
                var free = loads.Where(l => l.Running < l.Device.State.Max).ToList();
                if (stage.Scheduler is { } scheduler && loads.Count > 1)
                {
                    var total = stage.Meter.Total;
                    // The engine counts a batch before its call starts: its number of running batches is the exact one.
                    var id = PluginCall.Invoke<string>(() => scheduler.Route(new EmbeddingBatchRoutingRequest(request.Texts, request.Characters,
                        free.Select(l => l.Device.State.Info() with { InFlight = l.Running }).ToList())
                    {
                        AllExecutors = loads.Select(l => l.Device.State.Info() with { InFlight = l.Running }).ToList(),
                        QueuedTexts = Math.Max(0, Interlocked.Read(ref stage.queuedTexts) + Interlocked.Read(ref unread) + request.QueuedPassages),
                        RemainingTexts = total is { } all ? Math.Max(0, all - Interlocked.Read(ref stage.done)) : null,
                        Holds = request.Holds,
                    }), stage.logger, "Route");
                    if (id == IndexingEngineApi.HoldRoute && loads.Any(l => l.Running > 0)) return EngineEmbeddings.EmbeddingRoute.Hold;
                    if (id is not null && free.FirstOrDefault(l => l.Device.State.Executor.Id == id).Device is { } routed)
                        return EngineEmbeddings.EmbeddingRoute.To(routed.DeviceId);
                }
                return EngineEmbeddings.EmbeddingRoute.To(free.OrderBy(l => (double)l.Running / l.Device.State.Max).ThenByDescending(l => l.Device.State.Rate ?? 0)
                    .ThenBy(l => l.Device.State.Executor.Id, StringComparer.Ordinal).First().Device.DeviceId);
            }

            /// <summary>
            /// Work stealing at the end of the stage (<see cref="EmbeddingSchedulePlan.StealTail"/>), by the rule of <see cref="StealTailAsync"/>: only a
            /// batch that the idle device finishes well before its owner.
            /// </summary>
            public EngineEmbeddings.EmbeddingRepeat Repeat(EngineEmbeddings.EmbeddingRepeatRequest request)
            {
                if (stopped.IsCancellationRequested) return EngineEmbeddings.EmbeddingRepeat.None;
                foreach (var thief in request.Devices.Where(d => d.Running == 0).Select(d => Find(d.DeviceId)).Where(d => d.State.Rate is > 0)
                             .OrderByDescending(d => d.State.Rate!.Value / d.State.Max))
                {
                    var perSlot = thief.State.Rate!.Value / thief.State.Max;
                    // The engine refuses a batch that is larger than those the device takes.
                    var most = Math.Min(stage.BatchSize, thief.State.MaxBatchTexts ?? int.MaxValue);
                    var victim = request.Batches.Select((batch, index) => (Batch: batch, Index: index, Owner: Find(batch.DeviceId), Mine: batch.Texts / perSlot))
                        .Where(c => c.Owner != thief && c.Batch.Texts <= most)
                        .Select(c => (c.Batch, c.Index, c.Owner, c.Mine, Elapsed: c.Batch.Elapsed.TotalSeconds, Left: c.Owner.State.Rate is { } rate && rate > 0
                            ? Math.Max(0, c.Batch.Texts / (rate / c.Owner.State.Max) - c.Batch.Elapsed.TotalSeconds) : (double?)null))
                        .Where(c => c.Left is { } left ? left > 1.5 * c.Mine && c.Mine > 0 : c.Elapsed > Math.Max(1, 3 * c.Mine))
                        .OrderByDescending(c => c.Left ?? c.Elapsed).FirstOrDefault();
                    if (victim.Owner is null) continue;
                    Interlocked.Increment(ref stage.steals);
                    stage.logger.LogDebug("Embedding of {Project}: {Thief} also computes a batch of {Count} texts that {Owner} is still computing", stage.ProjectId,
                        thief.State.Executor.Id, victim.Batch.Texts, victim.Owner.State.Executor.Id);
                    return EngineEmbeddings.EmbeddingRepeat.On(victim.Index, thief.DeviceId);
                }
                return EngineEmbeddings.EmbeddingRepeat.NotBefore(RepeatCheck);
            }

            public void Completed(EngineEmbeddings.EmbeddingBatchCompletion completion)
            {
                var device = Find(completion.DeviceId);
                var call = device.Take(completion.Texts, completion.Error is not null);
                if (completion.Error is { } error)
                {
                    // A call that ended because the stage was stopped says nothing about the device.
                    if (stopped.IsCancellationRequested) return;
                    stage.DeviceFailed(device.State, call?.Error ?? new InvalidOperationException(error.EnglishText), completion.Texts, call?.Characters ?? 0, completion.Duration);
                    return;
                }
                device.State.Record(completion.Texts, completion.Duration);
                stage.Observe(device.State, completion.Texts, call?.Characters ?? 0, completion.Tokens, completion.Duration, true, null);
            }

            private EngineDevice Find(string deviceId) => Devices.First(d => d.DeviceId == deviceId);
        }

        /// <summary>An executor of the stage as a device of the engine.</summary>
        private sealed class EngineDevice(StageRun stage, ExecutorState state, int index, CancellationToken stopped) : EngineEmbeddings.IEmbeddingExecutor
        {
            private readonly Lock gate = new();
            private readonly List<Call> calls = [];

            public ExecutorState State => state;

            /// <summary>Unique in the stage: the provider's own executor and the pool's may have the same id.</summary>
            public string DeviceId { get; } = string.Create(CultureInfo.InvariantCulture, $"{index}:{state.Executor.Id}");

            public EngineEmbeddings.EmbeddingDeviceInfo Info { get; } = new(EngineEmbeddings.EmbeddingDeviceKind.Unknown);
            public int MaxConcurrentBatches => state.Max;

            public async ValueTask<IReadOnlyList<EngineEmbeddings.EmbeddingResult>> EmbedPassagesAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
            {
                // The stage is stopped: every device leaves the run, so that it ends behind the finished batches.
                if (stopped.IsCancellationRequested) throw LeaveRun(null);
                stage.TakeOver(state);
                var call = Begin(texts);
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(stopped, cancellationToken);
                state.TryTake(out var slot);
                var meter = state.Meter(stage.Meter, slot);
                meter.Begin($"{texts.Count} texts");
                var embedded = 0;
                try
                {
                    var result = await state.Executor.EmbedPassagesAsync(texts, stop.Token);
                    if (result.Vectors.Count != texts.Count) throw new InvalidDataException("Embedding provider returned an unexpected number of vectors.");
                    if (result.Vectors.Any(v => v.Length == 0)) throw new InvalidDataException("Embedding provider returned an empty vector.");
                    // Another device was faster: these vectors are not used.
                    cancellationToken.ThrowIfCancellationRequested();
                    embedded = texts.Count;
                    call.End(null);
                    if (result.TextTokens is { } counted)
                        for (var i = 0; i < texts.Count; i++)
                            if (counted[i] is { } count) stage.textTokens[texts[i]] = count;
                    // The stage counts tokens per batch: the first text carries them.
                    var tokens = (int)Math.Clamp(result.Tokens, 0, int.MaxValue);
                    return [.. result.Vectors.Select((vector, i) => EngineEmbeddings.EmbeddingResult.Success(vector, i == 0 ? tokens : 0))];
                }
                catch (Exception) when (cancellationToken.IsCancellationRequested)
                {
                    Forget(call);
                    throw;
                }
                catch (Exception ex) when (stopped.IsCancellationRequested)
                {
                    throw LeaveRun(ex);
                }
                catch (InvalidDataException ex)
                {
                    // The model's answer is unusable, whichever device computes it.
                    stage.Fail(ex);
                    throw LeaveRun(ex);
                }
                catch (Exception ex) when (ex is EmbeddingPausedException or EmbeddingDeviceFailedException)
                {
                    call.End(ex);
                    throw LeaveRun(ex);
                }
                catch (Exception ex)
                {
                    // One more try for transient failures (a server that dropped the connection, a busy device): the engine makes it.
                    if (call.TryAgain())
                        stage.logger.LogWarning(ex, "Embedding a batch of {Count} texts on {Executor} failed; retrying once", texts.Count, state.Executor.Id);
                    else call.End(ex);
                    throw;
                }
                finally
                {
                    meter.End(embedded);
                    state.Return(slot, embedded);
                }
            }

            /// <summary>The engine does not try the batch again on a device that is lost.</summary>
            private static EngineEmbeddings.EmbeddingException LeaveRun(Exception? cause) => new(new EngineMessage(EngineMessageCodes.EmbeddingDeviceLost), cause);

            /// <summary>What the engine does not tell about a batch when it ends: its characters, and the exception with its text.</summary>
            public Call? Take(int texts, bool failed)
            {
                lock (gate)
                {
                    var call = calls.Find(c => c.HasEnded && c.Texts.Count == texts && (c.Error is not null) == failed);
                    if (call is not null) calls.Remove(call);
                    return call;
                }
            }

            /// <summary>The second try of a batch has the same list of texts.</summary>
            private Call Begin(IReadOnlyList<string> texts)
            {
                lock (gate)
                {
                    if (calls.Find(c => ReferenceEquals(c.Texts, texts)) is { } known) return known;
                    var call = new Call(texts);
                    calls.Add(call);
                    return call;
                }
            }

            private void Forget(Call call)
            {
                lock (gate) calls.Remove(call);
            }

            public sealed class Call(IReadOnlyList<string> texts)
            {
                private int failures;
                private volatile bool ended;

                public IReadOnlyList<string> Texts { get; } = texts;
                public long Characters { get; } = texts.Sum(t => (long)t.Length);

                public bool HasEnded => ended;

                /// <summary>Why the device could not compute the batch (null: it did, or it has not ended).</summary>
                public Exception? Error { get; private set; }

                /// <summary>A try failed. True: the first one, and the engine tries again.</summary>
                public bool TryAgain() => ++failures == 1;

                public void End(Exception? error)
                {
                    Error = error;
                    ended = true;
                }
            }
        }
    }
}
