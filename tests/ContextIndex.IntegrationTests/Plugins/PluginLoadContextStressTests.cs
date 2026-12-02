// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// Stress tests of plugin load contexts (docs/PLUGIN-LOAD-CONTEXTS.md): copies of the same plugin are loaded, used from several threads
/// (generic framework code over plugin types: LINQ <c>Where(...).ToArray()</c>, System.Text.Json, <c>ArrayPool&lt;T&gt;</c>, thread statics)
/// and retired again, in one process, the way the plugin tests of a large plugin run them. With collectible load contexts this corrupted
/// the process on .NET 10.0.15 and 11.0.0 (Internal CLR error 0x80131506, access violations, wrong results): a copy that was collected
/// left stale thread-static handles behind, and a thread that exited later freed them in a live copy, which lost its static fields.
/// Opt-in (they force many full garbage collections, which stop every thread of the shared test process): set
/// <c>CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS=1</c>; <c>CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS_ROUNDS</c> overrides the 200 rounds.
/// </summary>
public sealed class PluginLoadContextStressTests
{
    private const string OptIn = "CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS";

    private const int StressInstantiations = 36;

    private static int probes;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int Rounds => int.TryParse(Environment.GetEnvironmentVariable(OptIn + "_ROUNDS"), out var rounds) && rounds > 0 ? rounds : 200;

    /// <summary>
    /// The minimal scenario through the plugin runtime, 200 times: activate the plugin, use it from new threads, from the main thread and
    /// from thread-pool threads, let the threads that used the previous copy exit, check the copy's static fields and results after
    /// compacting collections, deactivate it and give a collectible copy the chance to be collected before the next activation.
    /// </summary>
    [Fact]
    public void Activating_and_deactivating_a_plugin_repeatedly_keeps_its_static_fields_intact()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(OptIn) == "1", $"Set {OptIn}=1.");
        var root = Path.Combine(Path.GetTempPath(), "ci-plugin-stress-" + Guid.NewGuid().ToString("N")[..8]);
        var plugins = Path.Combine(root, "plugins");
        var directory = Directory.CreateDirectory(Path.Combine(plugins, "stress")).FullName;
        File.WriteAllBytes(Path.Combine(directory, "Acme.Stress.dll"), TestPackages.Compile("Acme.Stress", StressPlugin));
        var package = PluginPackageScanner.Scan(plugins, NullLogger.Instance).Packages.Single();
        var runtime = new PluginRuntime(new PluginOptions { Enabled = true, ApprovedSha256 = [package.Sha256] }, plugins, Path.Combine(root, "native"),
            NullLogger.Instance, isDevelopment: true);
        var expected = new ConcurrentDictionary<int, long>();
        var workers = new List<Worker>();
        try
        {
            for (var round = 0; round < Rounds; round++) WaitUntilCollected(ActivateRunAndDeactivate(runtime, package, expected, workers, round), attempts: 6);
        }
        finally
        {
            foreach (var worker in workers) worker.Stop();
            runtime.Dispose();
            try { Directory.Delete(root, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort */ }
        }
    }

    /// <summary>
    /// The realistic scenario: six test hosts load the same plugin copy (approved by configuration, loaded at startup), call it from several
    /// threads and index files with its analyzer; each is disposed before the next one starts, as the fixtures of a plugin test suite.
    /// </summary>
    [Fact]
    public async Task Test_hosts_disposed_in_sequence_keep_the_static_fields_of_the_live_plugin_copy_intact()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(OptIn) == "1", $"Set {OptIn}=1.");
        var assembly = TestPackages.Compile("Acme.Stress", StressPlugin);
        var expected = new ConcurrentDictionary<int, long>();
        var workers = new List<Worker>();
        try
        {
            for (var host = 0; host < 6; host++)
            {
                var previous = await RunHostAsync(assembly, host, expected, workers);
                // A disposed host needs a few seconds until nothing references it (HostLeakTests waits as long).
                WaitUntilCollected(previous, attempts: 30);
            }
        }
        finally
        {
            foreach (var worker in workers) worker.Stop();
        }
    }

    /// <summary>One round of the minimal scenario; returns the copy, weakly (no reference to it stays on the test's stack).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ActivateRunAndDeactivate(PluginRuntime runtime, PluginPackage package, ConcurrentDictionary<int, long> expected,
        List<Worker> workers, int round)
    {
        var activation = runtime.Activate(package, new HashSet<string>(StringComparer.Ordinal));
        Assert.True(activation.Outcome == PluginActivationOutcome.Activated, $"round {round}: {activation.Outcome} {activation.Message}");
        var copy = Copy(runtime);
        RunRound(copy, expected, workers, round);
        Assert.Equal(PluginActivationOutcome.Deactivated, runtime.Deactivate(package.Sha256).Outcome);
        return copy.Assembly;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> RunHostAsync(byte[] assembly, int host, ConcurrentDictionary<int, long> expected, List<Worker> workers)
    {
        await using var factory = new StressPluginWebFactory(assembly);
        var runtime = factory.Services.GetRequiredService<PluginRuntime>();
        Assert.Equal(PluginRuntimeState.Active, Assert.Single(runtime.Describe()).State);
        var copy = Copy(runtime);
        RunRound(copy, expected, workers, host);
        // The analyzer runs on the indexing pipeline's threads.
        var folder = Path.Combine(factory.Root, "sources", "stress");
        Directory.CreateDirectory(folder);
        for (var i = 0; i < 8; i++) await File.WriteAllTextAsync(Path.Combine(folder, $"item{i}.stress"), new string('x', i + 1), Ct);
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(WebTestFactory.Admin, new Project
            {
                Id = "stress", Name = "stress", IndexingMode = IndexingMode.Manual,
                Folders = [new SourceFolder { Name = "src", Path = folder, Kind = SourceKind.Code, GitMode = GitMode.None, IncludeExtensions = [".stress"] }],
            });
        }
        var run = await factory.IndexAsync("stress");
        Assert.True(run.Status == IndexRunStatus.Succeeded, $"host {host}: {run.Status} {run.Error} {run.Summary}");
        Assert.Equal(8, run.FilesAdded);
        Assert.Equal(0, run.FilesFailed);
        Assert.Equal(0L, copy.VerifyStatics(StressInstantiations));
        return copy.Assembly;
    }

    /// <summary>
    /// One round on a fresh copy. Its first handles go to new threads' thread statics in even rounds and to its own static fields in odd
    /// rounds, so that the thread-static handles of the previous copy name static fields of this one. The main thread then takes thread
    /// statics of this copy (with collectible contexts: the slots of the collected previous copy), the threads that used the previous copy
    /// exit, and after compacting collections every static field and result of this copy is checked.
    /// </summary>
    private static void RunRound(PluginCopy copy, ConcurrentDictionary<int, long> expected, List<Worker> workers, int round)
    {
        var current = new List<Worker>();
        if (round % 2 == 0) current.AddRange(StartWorkers(copy, expected, round));
        Assert.Equal(0L, copy.VerifyStatics(StressInstantiations));
        copy.TouchThreadStatics(StressInstantiations);
        if (round % 2 == 1) current.AddRange(StartWorkers(copy, expected, round));
        foreach (var worker in workers) worker.Stop();
        workers.Clear();
        workers.AddRange(current);
        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = Ct }, i => Check(copy, expected, i % 4, round));
        for (var i = 0; i < 2; i++) Collect(compacting: true);
        Assert.Equal(0L, copy.VerifyStatics(StressInstantiations));
        Parallel.For(0, 4, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = Ct }, i => Check(copy, expected, i, round));
    }

    /// <summary>Two new threads use the copy (thread statics, then its work) and stay alive, idle, until the next round.</summary>
    private static List<Worker> StartWorkers(PluginCopy copy, ConcurrentDictionary<int, long> expected, int round)
    {
        var workers = new List<Worker>();
        for (var i = 0; i < 2; i++)
        {
            var worker = new Worker();
            var run = copy.Run;
            var touch = copy.TouchThreadStatics;
            var seed = i;
            worker.Do(() =>
            {
                touch(StressInstantiations);
                var value = run(seed);
                if (expected.GetOrAdd(seed, value) != value) throw new InvalidOperationException($"round {round}: seed {seed} returned {value}.");
            });
            workers.Add(worker);
        }
        foreach (var worker in workers) worker.Wait();
        return workers;
    }

    private static void Check(PluginCopy copy, ConcurrentDictionary<int, long> expected, int seed, int round)
    {
        var value = copy.Run(seed);
        var known = expected.GetOrAdd(seed, value);
        Assert.True(known == value, $"round {round}: seed {seed} returned {value}, expected {known}.");
    }

    /// <summary>
    /// Gives a collectible copy the chance to be collected before the next one is used (none is now: plugin load contexts are not
    /// collectible). System.Text.Json keeps member accessors of a copy's types for a second after their last use and drops them on its
    /// next lookup.
    /// </summary>
    private static void WaitUntilCollected(WeakReference copy, int attempts)
    {
        Thread.Sleep(1100);
        for (var i = 0; i < attempts && copy.IsAlive; i++)
        {
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new JsonProbe(i),
                new System.Text.Json.JsonSerializerOptions { MaxDepth = 64 + Interlocked.Increment(ref probes) });
            Collect(compacting: false);
            if (i >= 5 && copy.IsAlive) Thread.Sleep(250);
        }
        // The finalizer thread destroys the native part of a collected context (and frees its thread-static slots) a little later.
        if (!copy.IsAlive) for (var i = 0; i < 4; i++) Collect(compacting: false);
    }

    private static void Collect(bool compacting)
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting);
        GC.WaitForPendingFinalizers();
    }

    private static PluginCopy Copy(PluginRuntime runtime)
    {
        var analyzer = Assert.Single(Assert.Single(runtime.Current.Plugins).ContentAnalyzers);
        var work = analyzer.GetType().Assembly.GetType("Stress.Work", throwOnError: true)!;
        return new PluginCopy(new WeakReference(work.Assembly),
            work.GetMethod("Run")!.CreateDelegate<Func<int, long>>(),
            work.GetMethod("TouchThreadStatics")!.CreateDelegate<Func<int, long>>(),
            work.GetMethod("VerifyStatics")!.CreateDelegate<Func<int, long>>());
    }

    private sealed record PluginCopy(WeakReference Assembly, Func<int, long> Run, Func<int, long> TouchThreadStatics, Func<int, long> VerifyStatics);

    private sealed record JsonProbe(int Value);

    /// <summary>A dedicated thread (thread-pool threads exit only after a long idle time): it exits when stopped.</summary>
    private sealed class Worker
    {
        private readonly BlockingCollection<Action?> queue = [];
        private readonly SemaphoreSlim done = new(0);
        private readonly Thread thread;
        private Exception? failure;

        public Worker()
        {
            thread = new Thread(() =>
            {
                foreach (var action in queue.GetConsumingEnumerable())
                {
                    if (action is null) return;
                    try { action(); }
                    catch (Exception ex) { failure = ex; }
                    done.Release();
                }
            }) { IsBackground = true, Name = "plugin-stress" };
            // Without the caller's execution context: its async locals would keep the test host of the round alive as long as the thread.
            using (ExecutionContext.SuppressFlow()) thread.Start();
        }

        public void Do(Action action) => queue.Add(action);

        /// <summary>Waits for the last action; afterwards the thread holds no reference to it (nor to the copy it called).</summary>
        public void Wait()
        {
            Assert.True(done.Wait(TimeSpan.FromMinutes(2), Ct), "The worker thread did not finish.");
            queue.Add(static () => { });
            Assert.True(done.Wait(TimeSpan.FromMinutes(2), Ct), "The worker thread did not finish.");
            if (failure is not null) throw new InvalidOperationException("The worker thread failed.", failure);
        }

        public void Stop()
        {
            queue.Add(null);
            thread.Join();
        }
    }

    /// <summary>A web host that loads the stress plugin at startup (approved by configuration).</summary>
    private sealed class StressPluginWebFactory : WebTestFactory
    {
        private readonly Dictionary<string, string?> settings;

        public StressPluginWebFactory(byte[] assembly)
        {
            var directory = Directory.CreateDirectory(Path.Combine(DataDirectory, "plugins", "stress")).FullName;
            File.WriteAllBytes(Path.Combine(directory, "Acme.Stress.dll"), assembly);
            settings = new Dictionary<string, string?>
            {
                ["ContextIndex:Plugins:Enabled"] = "true",
                ["ContextIndex:Plugins:ApprovedSha256:0"] = PluginLoader.Hash(assembly),
            };
        }

        protected override IReadOnlyDictionary<string, string?> Settings => settings;
    }

    /// <summary>
    /// A content analyzer for <c>.stress</c> files whose work runs generic framework code over the plugin's own types; every call checks the
    /// static fields of 36 generic instantiations over plugin types and of <c>ArrayPool&lt;T&gt;</c> and throws when one is corrupt.
    /// </summary>
    private const string StressPlugin = """
        using System.Buffers;
        using System.Text.Json;
        using ContextIndex.Core.Knowledge;
        using ContextIndex.Core.Plugins;

        namespace Stress;

        public sealed class StressPlugin : IContextIndexPlugin
        {
            public string Id => "acme.stress";
            public string DisplayName => "Stress";
            public string Version => "1.0.0";
            public void Register(IPluginRegistration registration) => registration.AddContentAnalyzer(new StressAnalyzer());
        }

        public sealed class StressAnalyzer : IContentAnalyzer
        {
            public string Id => "stress";
            public string DisplayName => "Stress";
            public string Version => "1.0.0";
            public int Priority => 100;
            public bool CanAnalyze(SourceFileDescriptor file) => file.Extension == ".stress";
            public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
            {
                var sum = Work.Run(file.Content.Length % 4);
                Work.TouchThreadStatics(Work.Instantiations);
                return Task.FromResult(new DocumentAnalysis { Title = "stress " + sum });
            }
        }

        public sealed record Item(string Name, int Value, List<string> Tags);
        public sealed record Summary(string Name, int Total, Item[] Items);

        public sealed class Marker(string name)
        {
            public string Name { get; } = name;
            public long Check { get; } = name.Length * 7919L;
        }

        public static class Holder<T>
        {
            public static readonly Marker Value = new("holder:" + typeof(T).Name);
        }

        public static class PerThread<T>
        {
            [ThreadStatic] private static Marker? slot;

            public static long Touch()
            {
                slot ??= new Marker("thread:" + typeof(T).Name);
                var rented = ArrayPool<(T?, int)>.Shared.Rent(16);
                ArrayPool<(T?, int)>.Shared.Return(rented);
                return slot.Name.Length;
            }
        }

        public sealed class K0; public sealed class K1; public sealed class K2; public sealed class K3; public sealed class K4; public sealed class K5;

        public static class Work
        {
            public const int Instantiations = 36;
            // Options of this copy only: equal options of several copies would share one System.Text.Json caching context, which then keeps
            // every copy's type metadata (and so every copy) alive.
            private static readonly JsonSerializerOptions Options = new() { WriteIndented = false, MaxDepth = 64 + (System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(typeof(Work)) & 0xFFFF) };
            private static readonly Type[] Keys = [typeof(K0), typeof(K1), typeof(K2), typeof(K3), typeof(K4), typeof(K5)];

            public static long Run(int seed)
            {
                var list = new List<(Item, int)>();
                for (var i = 0; i < 3000; i++) list.Add((new Item("n" + i % 97, i, ["t" + i % 7]), i ^ seed));
                var even = list.Where(t => (t.Item2 & 1) == 0).ToArray();
                var count = 0;
                foreach (var t in list) if ((t.Item2 & 1) == 0) count++;
                if (even.Length != count) throw new InvalidOperationException($"Where().ToArray() returned {even.Length} items instead of {count}.");
                var triples = list.Select(t => (t.Item1, t.Item2 * 2, t.Item1.Name)).Where(t => t.Item2 % 3 == 0).ToArray();
                var ordered = even.OrderBy(t => t.Item1.Name, StringComparer.Ordinal).ThenBy(t => t.Item2).Select(t => t.Item1).ToList();
                var summary = new Summary("s" + seed, even.Length, ordered.Take(100).ToArray());
                var json = JsonSerializer.SerializeToUtf8Bytes(summary, Options);
                var back = JsonSerializer.Deserialize<Summary>(json, Options)!;
                if (back.Total != summary.Total || back.Items.Length != summary.Items.Length || back.Items[7].Name != summary.Items[7].Name)
                    throw new InvalidOperationException("The JSON round trip differs.");
                var errors = VerifyStatics(Instantiations);
                if (errors != 0) throw new InvalidOperationException($"{errors} static fields of the plugin's load context are corrupt.");
                var sum = even.Length * 31L + triples.Length * 17L + json.Length;
                foreach (var t in triples) sum += t.Item2;
                return sum;
            }

            public static long TouchThreadStatics(int count)
            {
                long sum = 0;
                for (var i = 0; i < count; i++) sum += (long)typeof(PerThread<>).MakeGenericType(Pair(i)).GetMethod("Touch")!.Invoke(null, null)!;
                return sum;
            }

            public static long VerifyStatics(int count)
            {
                long errors = 0;
                for (var i = 0; i < count; i++)
                {
                    var type = typeof(Holder<>).MakeGenericType(Pair(i));
                    var value = type.GetField("Value")!.GetValue(null);
                    if (value is not Marker marker || marker.Name != "holder:" + type.GenericTypeArguments[0].Name || marker.Check != marker.Name.Length * 7919L)
                        errors++;
                }
                var pool = ArrayPool<(Item, int)>.Shared;
                if (!ReferenceEquals(pool, ArrayPool<(Item, int)>.Shared) || pool.GetType().Name != "SharedArrayPool`1") errors++;
                return errors;
            }

            private static Type Pair(int i) => typeof(ValueTuple<,>).MakeGenericType(Keys[i % Keys.Length], Keys[i / Keys.Length % Keys.Length]);
        }
        """;
}
