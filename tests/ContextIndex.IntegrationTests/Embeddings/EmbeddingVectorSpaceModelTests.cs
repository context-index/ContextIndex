// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The real ONNX provider with the vector-space guard (needs CONTEXTINDEX_TEST_MODEL_DIR with multilingual-e5-small; a fake GPU that cannot
/// load stands for a GPU that is gone): the CPU's probe is measured, a space made on that GPU with other vectors pauses passages (queries
/// still run), marks them under continue-mark, asks for a switch under switch-space, and resumes when the GPU that made the vectors is back (a
/// GPU only an acceleration pack can use: the test's pack answers for it once it is back, with a session on the CPU).
/// <para>
/// With CONTEXTINDEX_TEST_GPU=1 and CONTEXTINDEX_TEST_MODELS_ROOT (a models folder with multilingual-e5-small, multilingual-e5-small-fp16,
/// embeddinggemma-300m and embeddinggemma-300m-fp32) the same checks run on the first discrete DirectML GPU: batch independence (a text's
/// vector alone and among other texts), consistency with the CPU per model and the throughput per session count (printed; the opt-in
/// benchmark of docs/EMBEDDINGS.md).
/// </para>
/// </summary>
[Collection(EmbeddingVectorSpaceModelCollection.Name)]
public sealed class EmbeddingVectorSpaceModelTests(ITestOutputHelper output)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string FakeGpuDevice = "gpu:test:missing-gpu";

    private static readonly EmbeddingGpu MissingGpu = new()
    {
        StableId = "test:missing-gpu", Name = "Missing GPU", AdapterIndex = 97, Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DedicatedMemoryBytes = 16L << 30,
    };

    /// <summary>The GPU that comes back: only an acceleration pack can use it (no DirectML adapter behind it).</summary>
    private static readonly EmbeddingGpu ReturningGpu = new()
    {
        StableId = "test:returning-gpu", Name = "Returning GPU", AdapterIndex = 96, Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DedicatedMemoryBytes = 16L << 30,
        Backend = EmbeddingGpuBackend.ExecutionProvider,
    };

    private sealed class GuardPlanner(EmbeddingDevicePlan plan, EmbeddingVectorGuard guard, EmbeddingVectorMarks marks) : IEmbeddingDevicePlanner
    {
        public EmbeddingDevicePlan Plan { get; set; } = plan;
        public List<(EmbeddingGuardVerdict Verdict, EmbeddingGuardState State)> Decisions { get; } = [];
        public Func<EmbeddingGpu, bool> Present { get; set; } = gpu => gpu != MissingGpu;
        public long Version => 1;
        public EmbeddingVectorGuard? Guard => guard;
        public EmbeddingVectorMarks? Marks => marks;
        public ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken) => ValueTask.FromResult(Plan);
        public IReadOnlyCollection<string> AvailableDevices() => Plan.Gpu is { } gpu && Present(gpu) ? [EmbeddingDevices.Cpu, EmbeddingDevices.Of(gpu)] : [EmbeddingDevices.Cpu];
        public void GuardDecided(EmbeddingProfile profile, EmbeddingDevicePlan plan, EmbeddingGuardVerdict verdict, EmbeddingGuardState state) => Decisions.Add((verdict, state));
    }

    private static string ModelDir()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR") ?? "";
        Assert.SkipWhen(dir.Length == 0 || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        return dir;
    }

    private static (OnnxEmbeddingProvider Provider, GuardPlanner Planner, EmbeddingVectorGuard Guard, EmbeddingVectorMarks Marks) Create(string policy, EmbeddingDevicePlan plan)
    {
        var dir = ModelDir();
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir);
        var guard = new EmbeddingVectorGuard(new EmbeddingVectorSpaceStore(), () => new EmbeddingHardwareSettings { FallbackPolicy = policy });
        var marks = new EmbeddingVectorMarks();
        var planner = new GuardPlanner(plan, guard, marks);
        return (new OnnxEmbeddingProvider(profile, Path.GetDirectoryName(dir)!, 2, new EmbeddingOptions(), planner: planner), planner, guard, marks);
    }

    private static EmbeddingDevicePlan PinnedMissingGpu => new() { Choice = EmbeddingDeviceChoices.Gpu(MissingGpu), Source = EmbeddingDeviceSource.Profile, Gpu = MissingGpu };

    /// <summary>A space made on the (missing) GPU whose probe differs from every CPU vector (orthogonal-ish random vectors).</summary>
    private static void SpaceOnMissingGpu(EmbeddingVectorGuard guard, EmbeddingProfile profile, int dimensions = 384) => SpaceOn(MissingGpu, guard, profile, dimensions);

    /// <summary>A space made on <paramref name="gpu"/> whose probe differs from every CPU vector (orthogonal-ish random vectors).</summary>
    private static void SpaceOn(EmbeddingGpu gpu, EmbeddingVectorGuard guard, EmbeddingProfile profile, int dimensions = 384)
    {
        var device = EmbeddingDevices.Of(gpu);
        guard.Establish(profile, device, gpu.Name, EmbeddingVectorSpaceOrigins.Established);
        var random = new Random(3);
        var vectors = EmbeddingConsistency.ProbeTexts.Select(_ =>
        {
            var v = Enumerable.Range(0, dimensions).Select(_ => (float)(random.NextDouble() - 0.5)).ToArray();
            var norm = (float)Math.Sqrt(v.Sum(x => x * x));
            return v.Select(x => x / norm).ToArray();
        }).ToArray();
        guard.Record(new EmbeddingProbe { Model = profile.Model, Device = device, Dimensions = dimensions, Vectors = EmbeddingProbe.Encode(vectors) });
    }

    [Fact]
    public async Task A_new_space_is_made_by_the_device_of_its_first_vectors_and_the_cpu_probe_is_stored()
    {
        var (provider, planner, guard, _) = Create(EmbeddingFallbackPolicies.Pause, new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Cpu });
        using var _ = provider;
        var vectors = await provider.EmbedAsync(["passage one", "passage two"], EmbeddingPurpose.Passage, Ct);
        Assert.Equal(2, vectors.Count);
        Assert.Equal(EmbeddingDevices.Cpu, guard.Space(provider.ModelKey)!.ReferenceDevice);
        var probe = guard.Probe(provider.Model, EmbeddingDevices.Cpu);
        Assert.NotNull(probe);
        Assert.Equal(EmbeddingConsistency.ProbeTexts.Count, probe!.Decode().Length);
        Assert.Equal(EmbeddingGuardReasons.Established, planner.Decisions.Single().Verdict.Reason);
        Assert.Equal(EmbeddingGuardAction.Proceed, provider.GuardState!.Action);
    }

    /// <summary>
    /// The space's vectors are the ones its device made (its reference probe, fixed when the space is first checked): a fallback device resumes
    /// when that device is back, not when the probe stored for that device changes. The GPU is missing first (the pack does not answer for it),
    /// so the model loads on the CPU, whose vectors differ: passages pause. Once the GPU is back, the resume loads it on trial, the guard finds
    /// the space's own device, and passages run there again.
    /// </summary>
    [Fact]
    public async Task Pause_refuses_passages_on_a_device_with_other_vectors_keeps_queries_and_resumes_when_the_vectors_match()
    {
        var back = false;
        var previous = OnnxExecutionProviderHook.Configure;
        Func<SessionOptions, EmbeddingGpu, string, string?> pack = (options, gpu, model) =>
            gpu.StableId == ReturningGpu.StableId ? back ? "test-cpu-pack" : null : previous?.Invoke(options, gpu, model);
        OnnxExecutionProviderHook.Configure = pack;
        try
        {
            var plan = new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Gpu(ReturningGpu), Source = EmbeddingDeviceSource.Profile, Gpu = ReturningGpu };
            var (provider, planner, guard, marks) = Create(EmbeddingFallbackPolicies.Pause, plan);
            using var _ = provider;
            planner.Present = gpu => gpu != ReturningGpu || back;
            var device = EmbeddingDevices.Of(ReturningGpu);
            SpaceOn(ReturningGpu, guard, ModelProfile(provider));
            var query = await provider.EmbedAsync(["where is the order placed?"], EmbeddingPurpose.Query, Ct);
            Assert.Single(query);
            var paused = await Assert.ThrowsAsync<EmbeddingPausedException>(() => provider.EmbedAsync(["a passage"], EmbeddingPurpose.Passage, Ct));
            Assert.Contains("resumes", paused.Message, StringComparison.Ordinal);
            Assert.True(provider.GuardState!.Paused);
            Assert.Equal(EmbeddingGuardReasons.Inconsistent, provider.GuardState.Reason);
            Assert.Equal(EmbeddingDevices.Cpu, provider.GuardState.Device);
            Assert.Contains("passages paused", provider.Execution.Status, StringComparison.Ordinal);
            Assert.Equal(EmbeddingGuardAction.Pause, planner.Decisions.Last().Verdict.Action);
            Assert.Equal(0, marks.Count(provider.ModelKey));

            // Not back yet: nothing moves (the trial load falls back to the CPU again, and the state stays as it was).
            Assert.False(await provider.TryResumeAsync(Ct));
            Assert.True(provider.GuardState!.Paused);
            Assert.False(provider.Execution.OnGpu);
            // The space keeps the vectors it holds: the CPU's probe recorded for the GPU does not make the CPU's vectors the space's.
            var gpuProbe = guard.Probe(provider.Model, device)!;
            guard.Record(guard.Probe(provider.Model, EmbeddingDevices.Cpu)! with { Device = device });
            Assert.False(await provider.TryResumeAsync(Ct));
            Assert.True(provider.GuardState!.Paused);
            guard.Record(gpuProbe);

            // The GPU that made the vectors is back: the model resumes there.
            back = true;
            Assert.True(await provider.TryResumeAsync(Ct));
            Assert.Equal(EmbeddingGuardAction.Proceed, provider.GuardState!.Action);
            Assert.Equal(EmbeddingGuardReasons.SameDevice, provider.GuardState.Reason);
            Assert.Equal(device, provider.GuardState.Device);
            Assert.True(provider.Execution.OnGpu);
            Assert.DoesNotContain("paused", provider.Execution.Status, StringComparison.Ordinal);
            Assert.Single(await provider.EmbedAsync(["a passage"], EmbeddingPurpose.Passage, Ct));
            // Nothing left to resume.
            Assert.False(await provider.TryResumeAsync(Ct));
        }
        finally
        {
            if (OnnxExecutionProviderHook.Configure == pack) OnnxExecutionProviderHook.Configure = previous;
        }
    }

    [Fact]
    public async Task Continue_and_mark_embeds_and_remembers_every_passage_for_re_embedding()
    {
        var (provider, _, guard, marks) = Create(EmbeddingFallbackPolicies.ContinueAndMark, PinnedMissingGpu);
        using var _ = provider;
        SpaceOnMissingGpu(guard, ModelProfile(provider));
        string[] texts = ["first passage", "second passage", "third passage"];
        Assert.Equal(3, (await provider.EmbedAsync(texts, EmbeddingPurpose.Passage, Ct)).Count);
        Assert.Equal(EmbeddingGuardAction.ProceedAndMark, provider.GuardState!.Action);
        Assert.Equal(texts.Select(EmbeddingText.Hash).Order(), marks.Read(provider.ModelKey).Order());
        // Queries are never marked (they are not stored).
        await provider.EmbedAsync(["a query"], EmbeddingPurpose.Query, Ct);
        Assert.Equal(3, marks.Count(provider.ModelKey));
    }

    [Fact]
    public async Task Switch_space_pauses_passages_and_asks_the_planner_for_the_switch()
    {
        var (provider, planner, guard, _) = Create(EmbeddingFallbackPolicies.SwitchSpace, PinnedMissingGpu);
        using var _ = provider;
        SpaceOnMissingGpu(guard, ModelProfile(provider));
        var paused = await Assert.ThrowsAsync<EmbeddingPausedException>(() => provider.EmbedAsync(["a passage"], EmbeddingPurpose.Passage, Ct));
        Assert.Contains("being switched", paused.Message, StringComparison.Ordinal);
        var decision = planner.Decisions.Last();
        Assert.Equal(EmbeddingGuardAction.SwitchSpace, decision.Verdict.Action);
        Assert.Equal(EmbeddingDevices.Cpu, decision.State.Device);
    }

    [Fact]
    public void Marks_survive_a_restart()
    {
        var root = Directory.CreateTempSubdirectory("ci-marks-");
        try
        {
            var paths = new MarkPaths(root.FullName);
            new EmbeddingVectorMarks(paths).Add("onnx:x@1", ["a", "b"]);
            var later = new EmbeddingVectorMarks(paths);
            Assert.Equal(["onnx:x@1"], later.Keys());
            Assert.Equal(2, later.Count("onnx:x@1"));
            later.Remove("onnx:x@1", ["a"]);
            Assert.Equal(["b"], new EmbeddingVectorMarks(paths).Read("onnx:x@1"));
            later.Remove("onnx:x@1", ["b"]);
            Assert.Empty(new EmbeddingVectorMarks(paths).Keys());
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static EmbeddingProfile ModelProfile(OnnxEmbeddingProvider provider) => provider.Profile;

    /// <summary>To the test output and, with <c>CONTEXTINDEX_TEST_GPU_RESULTS</c>, appended to that file (the measurements of the benchmark).</summary>
    private void Report(string line)
    {
        output.WriteLine(line);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU_RESULTS") is { Length: > 0 } file) File.AppendAllText(file, line + Environment.NewLine);
    }

    private sealed class MarkPaths(string root) : ContextIndex.Core.Settings.IDataPaths
    {
        public string DataDirectory => root;
        public string ModelsDirectory => Path.Combine(root, "models");
        public string GitMirrorsDirectory => Path.Combine(root, "git");
        public string PluginsDirectory => Path.Combine(root, "plugins");
        public string KeysDirectory => Path.Combine(root, "keys");
        public string ReportsDirectory => Path.Combine(root, "reports");
    }

    // ----------------------------------------------------------------------------------------------- real GPU (opt-in)

    private static (string Root, EmbeddingGpu Gpu) Gpu()
    {
        var root = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT") ?? "";
        Assert.SkipWhen(Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU") != "1" || root.Length == 0 || !OperatingSystem.IsWindows(),
            "Set CONTEXTINDEX_TEST_GPU=1 and CONTEXTINDEX_TEST_MODELS_ROOT (Windows with a discrete GPU).");
        var gpu = EmbeddingHardwareResolver.Match(DxgiAdapters.Enumerate(), []).Where(g => g.DiscreteLike).OrderByDescending(g => g.DedicatedMemoryBytes).FirstOrDefault();
        Assert.SkipWhen(gpu is null, "No discrete GPU.");
        return (root, gpu!);
    }

    private static string[] Texts() =>
    [
        .. EmbeddingConsistency.ProbeTexts,
        "public static int Add(int a, int b) => a + b;",
        string.Concat(Enumerable.Repeat("Vectors must not depend on which other texts share a batch. ", 20)),
    ];

    private OnnxEmbeddingProvider GpuProvider(string root, string model, EmbeddingGpu gpu, int sessions, EmbeddingVectorGuard guard)
    {
        Assert.SkipWhen(!Directory.Exists(Path.Combine(root, model)), $"{model} is not in CONTEXTINDEX_TEST_MODELS_ROOT.");
        var catalog = ModelCatalog.Find(model)!;
        var profile = ModelCatalog.CreateProfile(catalog, "bench-" + model, model);
        var plan = new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Gpu(gpu), Gpu = gpu, Sessions = sessions, GpuRecommended = catalog.PreferGpu };
        return new OnnxEmbeddingProvider(profile, root, OnnxEmbeddingProvider.DefaultParallelism, new EmbeddingOptions(),
            planner: new GuardPlanner(plan, guard, new EmbeddingVectorMarks()));
    }

    [Theory]
    [InlineData(ModelCatalog.DefaultModelId)]
    [InlineData(ModelCatalog.Fp16ModelId)]
    [InlineData(ModelCatalog.EmbeddingGemmaId)]
    [InlineData(ModelCatalog.EmbeddingGemmaFp32Id)]
    public async Task On_a_gpu_a_texts_vector_does_not_depend_on_its_batch_and_the_consistency_with_the_cpu_is_measured(string model)
    {
        var (root, gpu) = Gpu();
        var guard = new EmbeddingVectorGuard(new EmbeddingVectorSpaceStore());
        using var provider = GpuProvider(root, model, gpu, 2, guard);
        var texts = Texts();
        var together = await provider.EmbedAsync(texts, EmbeddingPurpose.Passage, Ct);
        Assert.True(provider.UsesGpu, provider.ExecutionStatus);
        var alone = new List<float[]>();
        foreach (var text in texts) alone.Add((await provider.EmbedAsync([text], EmbeddingPurpose.Passage, Ct))[0]);
        var batch = EmbeddingConsistency.Compare(together.ToList(), alone)!.Value;
        var cpu = guard.Compare(model, EmbeddingDevices.Of(gpu), EmbeddingDevices.Cpu);
        var probe = guard.Probe(model, EmbeddingDevices.Of(gpu))!;
        Report(string.Create(CultureInfo.InvariantCulture,
            $"{model} on {gpu.Name}: batch vs alone min {batch.Min:0.000000}; padded probe batch min {probe.BatchMinCosine:0.000000} (batch-independent: {probe.BatchIndependent}); " +
            $"GPU vs CPU min {cpu?.Min:0.000000} mean {cpu?.Mean:0.000000}; {provider.ExecutionStatus}"));
        Assert.True(batch.Min >= EmbeddingConsistency.BatchThreshold, $"batch-dependent vectors: {batch.Min}");
    }

    [Theory]
    [InlineData(ModelCatalog.EmbeddingGemmaFp32Id, 1)]
    [InlineData(ModelCatalog.EmbeddingGemmaFp32Id, 2)]
    [InlineData(ModelCatalog.EmbeddingGemmaFp32Id, 4)]
    [InlineData(ModelCatalog.Fp16ModelId, 2)]
    [InlineData(ModelCatalog.Fp16ModelId, 4)]
    public async Task Throughput_per_session_count(string model, int sessions)
    {
        var (root, gpu) = Gpu();
        using var provider = GpuProvider(root, model, gpu, sessions, new EmbeddingVectorGuard(new EmbeddingVectorSpaceStore()));
        // Chunk-like texts of real lengths (the dotnet/runtime distribution is approximated by 200-2,000 characters of prose and code).
        var random = new Random(11);
        var source = string.Concat(Enumerable.Repeat(string.Concat(EmbeddingConsistency.ProbeTexts), 8));
        var texts = Enumerable.Range(0, 768).Select(_ => source.Substring(random.Next(0, 2000), random.Next(200, 2000))).ToArray();
        await provider.EmbedAsync(texts[..32], EmbeddingPurpose.Passage, Ct);
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        var watch = Stopwatch.StartNew();
        // Two concurrent callers (the indexing pipeline's feeders) share the pool.
        var calls = texts.Chunk(192).Select(chunk => Task.Run(() => provider.EmbedCountingTokensAsync(chunk, EmbeddingPurpose.Passage, Ct), Ct)).ToArray();
        var results = await Task.WhenAll(calls);
        var seconds = watch.Elapsed.TotalSeconds;
        var cores = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalSeconds / seconds;
        Report(string.Create(CultureInfo.InvariantCulture,
            $"{model} {sessions} sessions on {gpu.Name}: {texts.Length / seconds:0.0} chunks/s, {results.Sum(r => r.Tokens) / seconds:0} tokens/s, {cores:0.00} CPU cores, " +
            $"private {Process.GetCurrentProcess().PrivateMemorySize64 >> 20} MB; {provider.ExecutionStatus}"));
        Assert.Equal(sessions, provider.MaxConcurrentCalls);
    }
}

/// <summary>
/// The resume test installs a process-wide acceleration pack (<see cref="OnnxExecutionProviderHook.Configure"/>), which every test host sets when
/// it starts: the class never runs in parallel with other tests.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EmbeddingVectorSpaceModelCollection
{
    public const string Name = "Embedding vector-space guard with the real model (process-wide pack hook, not parallel)";
}
