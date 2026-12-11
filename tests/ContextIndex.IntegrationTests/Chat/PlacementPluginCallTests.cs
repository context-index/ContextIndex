// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Plugins;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// The time limit of a placement plugin's status call (ModelPlacementApi.CallTimeout, 250 ms) is the plugin's: waiting for a free
/// thread-pool thread on a busy host does not count against it, while a plugin that hangs is still ignored after its limit.
/// Runs alone: it occupies the whole thread pool for a moment.
/// </summary>
[Collection(BusyThreadPoolCollection.Name)]
public sealed class PlacementPluginCallTests
{
    private static readonly ChatModelRef Alpha = new(FakeResidentBackend.ProviderName, "alpha");

    private static async Task<(ChatModelRuntime Runtime, ChatSettings Settings)> LoadedAsync(Func<PlacementStatusRequest, IReadOnlyList<PlacementStatusRow>> rows)
    {
        var strategy = new DelegateStrategy("acme.replicas", (_, _, _) => Task.FromResult(PlacementPlan.Replicas([PlacementTarget.Automatic(), PlacementTarget.Automatic()])))
        {
            Rows = rows,
        };
        var services = new ServiceCollection().AddSingleton<Core.Auditing.IAuditLog>(new CapturingAuditLog()).BuildServiceProvider();
        var runtime = new ChatModelRuntime([new FakeResidentBackend()], NullLogger<ChatModelRuntime>.Instance, TimeProvider.System,
            services.GetRequiredService<IServiceScopeFactory>(), strategies: new StaticStrategySource(DelegateStrategy.Register(strategy)));
        var settings = new ChatSettings
        {
            Enabled = true, DefaultModel = Alpha.ToString(), MaxConcurrentGenerations = 8, MaxQueueLength = 8,
            Runtime = new ChatRuntimeSettings
            {
                Models = new Dictionary<string, ModelRuntimeOverride>(StringComparer.Ordinal) { [Alpha.ToString()] = new() { PlacementStrategy = strategy.Id } },
            },
        };
        await foreach (var _ in runtime.GenerateAsync(new GenerationRequest
                       {
                           Model = Alpha, Settings = settings, Messages = [new ChatPromptMessage(ChatPromptMessage.User, "hello")],
                       }, new GenerationStats(), new GenerationProgress(), TestContext.Current.CancellationToken))
        {
        }
        return (runtime, settings);
    }

    private static List<(string, string)> Rows(ChatModelRuntime runtime, ChatSettings settings) =>
        Assert.Single(runtime.GetStatus(settings).Models, m => m.Ref == Alpha.ToString()).PluginRows.Select(r => (r.Label, r.Value)).ToList();

    /// <summary>Runs <paramref name="action"/> on a thread of its own (not a thread-pool thread) and returns its result.</summary>
    private static T OnOwnThread<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.Start();
        thread.Join();
        if (error is not null) throw new InvalidOperationException("The read failed", error);
        return result;
    }

    [Fact]
    public async Task Status_rows_of_a_plugin_arrive_when_the_thread_pool_is_busy_for_longer_than_the_plugin_time_limit()
    {
        var (runtime, settings) = await LoadedAsync(request => [new PlacementStatusRow("Replicas", request.Instances.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))]);
        Assert.Equal([("Replicas", "2")], Rows(runtime, settings));

        // Not disposed: queued blockers may still be starting to wait when it is set.
        var gate = new ManualResetEventSlim();
        try
        {
            // Far more blocking work items than the pool has threads, and than it adds while they block: work queued now waits behind them
            // until the gate opens, twice the plugin's time limit later (a busy host: every thread is working).
            var blockers = ThreadPool.ThreadCount + 4 * Environment.ProcessorCount + 100;
            for (var i = 0; i < blockers; i++) ThreadPool.UnsafeQueueUserWorkItem(_ => gate.Wait(), null);
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (ThreadPool.PendingWorkItemCount == 0 && DateTime.UtcNow < deadline) Thread.Sleep(10);
            Assert.True(ThreadPool.PendingWorkItemCount > 0, "the thread pool is saturated");
            var opener = new Thread(() =>
            {
                Thread.Sleep(2 * ModelPlacementApi.CallTimeout);
                gate.Set();
            });
            opener.Start();
            // The status read of a request thread that is not a pool thread itself (its queued call cannot run inline).
            var rows = OnOwnThread(() => Rows(runtime, settings));
            Assert.Equal([("Replicas", "2")], rows);
            opener.Join();
        }
        finally
        {
            gate.Set();
        }
    }

    [Fact]
    public async Task A_plugin_whose_status_call_hangs_is_ignored_after_its_time_limit()
    {
        var release = new ManualResetEventSlim();
        try
        {
            var hang = false;
            var (runtime, settings) = await LoadedAsync(_ =>
            {
                if (Volatile.Read(ref hang)) release.Wait();
                return [new PlacementStatusRow("Replicas", "2")];
            });
            Volatile.Write(ref hang, true);
            var watch = Stopwatch.StartNew();
            var rows = OnOwnThread(() => Rows(runtime, settings));
            watch.Stop();
            Assert.Empty(rows);
            Assert.True(watch.Elapsed >= ModelPlacementApi.CallTimeout, $"waited {watch.ElapsedMilliseconds} ms");
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"waited {watch.ElapsedMilliseconds} ms");
        }
        finally
        {
            release.Set();
        }
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class BusyThreadPoolCollection
{
    public const string Name = "Busy thread pool";
}
