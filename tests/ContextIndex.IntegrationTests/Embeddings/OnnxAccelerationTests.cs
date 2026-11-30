using System.Numerics.Tensors;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.Extensions.Configuration;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Hardware selection of the local ONNX provider: the GPU (DirectML) is optional and the provider always falls back to the
/// CPU. The selection and fallback tests run everywhere (no model, no GPU needed); the equivalence tests need the models.
/// </summary>
public sealed class OnnxAccelerationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>True when this build contains the DirectML execution provider (a Windows build, unless made with -p:ContextIndexDirectML=false).</summary>
    private static bool DirectMLBuild => OrtEnv.Instance().GetAvailableProviders().Contains("DmlExecutionProvider");

    [Theory]
    [InlineData(EmbeddingAcceleration.Auto, ModelCatalog.DefaultModelId, false)]
    [InlineData(EmbeddingAcceleration.Auto, ModelCatalog.Fp16ModelId, true)]
    [InlineData(EmbeddingAcceleration.Auto, "custom-model", false)]
    [InlineData(EmbeddingAcceleration.Cpu, ModelCatalog.Fp16ModelId, false)]
    [InlineData(EmbeddingAcceleration.DirectML, ModelCatalog.DefaultModelId, true)]
    [InlineData(EmbeddingAcceleration.DirectML, "custom-model", true)]
    public void Gpu_is_tried_only_where_it_pays_off(EmbeddingAcceleration acceleration, string model, bool expected) =>
        Assert.Equal(expected, OnnxEmbeddingProvider.ShouldTryGpu(acceleration, model));

    [Fact]
    public void DirectML_is_reported_unavailable_without_failing_when_the_build_or_platform_lacks_it()
    {
        using var options = new SessionOptions();
        var reason = OnnxEmbeddingProvider.TryAddDirectML(options, 0);
        if (!OperatingSystem.IsWindows()) Assert.Contains("only available on Windows", reason);
        else if (!DirectMLBuild) Assert.Contains("does not include DirectML", reason);
        else Assert.Null(reason);
    }

    [Fact]
    public void Gpu_batches_group_texts_of_similar_length_within_the_token_budget()
    {
        var lengths = new[] { 12, 512, 300, 17, 512, 64, 290, 5 };
        var batches = OnnxEmbeddingProvider.GpuBatches(lengths);
        Assert.Equal(Enumerable.Range(0, lengths.Length), batches.SelectMany(b => b).Order());
        foreach (var batch in batches)
        {
            var padded = (batch.Max(i => lengths[i]) + 15) / 16 * 16;
            Assert.True(batch.Length == 1 || batch.Length * padded <= 8192, $"batch of {batch.Length} × {padded} tokens");
        }
        Assert.Equal([1, 4], batches[0].Take(2).Order());
    }

    [Fact]
    public void Configuration_binds_the_acceleration_mode()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ContextIndex:Embeddings:Acceleration"] = "cpu",
            ["ContextIndex:Embeddings:DeviceId"] = "1",
        }).Build();
        var options = configuration.GetSection("ContextIndex").Get<ContextIndexOptions>()!;
        Assert.Equal(EmbeddingAcceleration.Cpu, options.Embeddings.Acceleration);
        Assert.Equal(1, options.Embeddings.DeviceId);
        Assert.Equal(EmbeddingAcceleration.Auto, new ContextIndexOptions().Embeddings.Acceleration);
        Assert.Null(new ContextIndexOptions().Embeddings.DeviceId);
    }

    /// <summary>Requesting DirectML never breaks embedding: without it the provider runs on the CPU and says why.</summary>
    [Fact]
    public async Task Unavailable_DirectML_falls_back_to_the_CPU()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        Assert.SkipWhen(OperatingSystem.IsWindows() && DirectMLBuild, "This build contains DirectML.");
        using var provider = Provider(dir!, EmbeddingAcceleration.DirectML);
        var vectors = await provider.EmbedAsync(["Bestellungen werden nachts archiviert.", "Orders"], EmbeddingPurpose.Passage, Ct);
        Assert.False(provider.UsesGpu);
        Assert.StartsWith("CPU", provider.ExecutionStatus, StringComparison.Ordinal);
        Assert.Contains("GPU unavailable", provider.ExecutionStatus, StringComparison.Ordinal);
        Assert.All(vectors, v => Assert.InRange(TensorPrimitives.Norm(v), 0.999f, 1.001f));
        var availability = await provider.CheckAvailabilityAsync(Ct);
        Assert.True(availability.Available);
        Assert.Contains("GPU unavailable", availability.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The fp16 model gives the same vectors on the GPU (padded batches) as on the CPU (one text at a time), so its model
    /// key does not depend on the hardware. Needs CONTEXTINDEX_TEST_FP16_MODEL_DIR and a DirectML build with a GPU.
    /// </summary>
    [Fact]
    public async Task Fp16_vectors_are_equivalent_on_GPU_and_CPU()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_FP16_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_FP16_MODEL_DIR to a folder with the fp16 model.");
        using var gpu = Provider(dir!, EmbeddingAcceleration.DirectML);
        using var cpu = Provider(dir!, EmbeddingAcceleration.Cpu);
        var passages = OnnxEmbeddingEquivalenceTests.Passages();
        var onGpu = await gpu.EmbedAsync(passages, EmbeddingPurpose.Passage, Ct);
        Assert.SkipUnless(gpu.UsesGpu, $"No GPU: {gpu.ExecutionStatus}");
        var onCpu = await cpu.EmbedAsync(passages, EmbeddingPurpose.Passage, Ct);
        var cosines = onGpu.Zip(onCpu, (a, b) => TensorPrimitives.CosineSimilarity(a, b)).ToList();
        Assert.True(cosines.Min() > 0.999f, $"minimum cosine {cosines.Min():F5}");
        var query = await gpu.EmbedAsync(["which tables does the order service write to"], EmbeddingPurpose.Query, Ct);
        var queryCpu = await cpu.EmbedAsync(["which tables does the order service write to"], EmbeddingPurpose.Query, Ct);
        Assert.True(TensorPrimitives.CosineSimilarity(query[0], queryCpu[0]) > 0.999f);
    }

    /// <summary>
    /// A changed placement applies without a restart: the next call loads the model on the new hardware, an unchanged placement is not
    /// reloaded, and a GPU that cannot be used ends on the CPU with the reason. Runs everywhere with CONTEXTINDEX_TEST_MODEL_DIR.
    /// </summary>
    [Fact]
    public async Task A_changed_placement_reloads_the_model_at_the_next_call()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        var planner = new SwitchingPlanner();
        using var provider = Provider(dir!, EmbeddingAcceleration.Auto, planner);
        var first = await provider.EmbedAsync(["Bestellungen werden nachts archiviert."], EmbeddingPurpose.Query, Ct);
        var cpu = provider.Execution;
        Assert.False(cpu.OnGpu);
        Assert.Equal(EmbeddingHardwareReasons.ChosenCpu, cpu.Reason);

        planner.Set(planner.Plan with { Reason = EmbeddingHardwareReasons.ChosenCpu });
        await provider.EmbedAsync(["Orders"], EmbeddingPurpose.Query, Ct);
        Assert.Same(cpu, provider.Execution);

        // A GPU adapter that does not exist (or a build without DirectML): loaded again, on the CPU with the reason.
        var missing = new EmbeddingGpu { StableId = "uuid:ff", Name = "Missing GPU", AdapterIndex = 63 };
        planner.Set(new EmbeddingDevicePlan { Choice = "gpu:uuid:ff", Gpu = missing });
        var second = await provider.EmbedAsync(["Bestellungen werden nachts archiviert."], EmbeddingPurpose.Query, Ct);
        Assert.NotSame(cpu, provider.Execution);
        Assert.False(provider.UsesGpu);
        Assert.Equal(EmbeddingHardwareReasons.LoadFailed, provider.Execution.Reason);
        Assert.Contains("GPU unavailable", provider.ExecutionStatus, StringComparison.Ordinal);
        Assert.True(TensorPrimitives.CosineSimilarity(first[0], second[0]) > 0.9999f);
    }

    /// <summary>Concurrent calls keep running while the placement changes; the old sessions are disposed after them.</summary>
    [Fact]
    public async Task Calls_running_during_a_placement_change_complete()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        var planner = new SwitchingPlanner();
        using var provider = Provider(dir!, EmbeddingAcceleration.Auto, planner);
        var passages = OnnxEmbeddingEquivalenceTests.Passages();
        var calls = Enumerable.Range(0, 6).Select(i => Task.Run(async () =>
        {
            if (i == 3) planner.Set(new EmbeddingDevicePlan { Choice = "gpu:uuid:ff", Gpu = new EmbeddingGpu { StableId = "uuid:ff", Name = "Missing GPU", AdapterIndex = 63 } });
            return await provider.EmbedAsync(passages, EmbeddingPurpose.Passage, Ct);
        }, Ct)).ToList();
        foreach (var vectors in await Task.WhenAll(calls))
            Assert.All(vectors, v => Assert.InRange(TensorPrimitives.Norm(v), 0.999f, 1.001f));
    }

    /// <summary>
    /// Unload frees the model while calls that run finish on their sessions; the next call loads it again where it is planned. An unloaded
    /// (or never loaded) model reports false. Runs everywhere with CONTEXTINDEX_TEST_MODEL_DIR.
    /// </summary>
    [Fact]
    public async Task Unload_frees_the_model_after_running_calls_and_the_next_call_loads_it_again()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        var planner = new SwitchingPlanner();
        using var provider = Provider(dir!, EmbeddingAcceleration.Auto, planner);
        Assert.False(provider.Unload());
        var first = await provider.EmbedAsync(["Bestellungen werden nachts archiviert."], EmbeddingPurpose.Query, Ct);
        Assert.True(provider.Execution.Loaded);

        // Calls running while the model is unloaded complete (reference-counted sessions).
        var passages = OnnxEmbeddingEquivalenceTests.Passages();
        var calls = Enumerable.Range(0, 4).Select(_ => Task.Run(() => provider.EmbedAsync(passages, EmbeddingPurpose.Passage, Ct), Ct)).ToList();
        await Task.Delay(50, Ct);
        provider.Unload();
        foreach (var vectors in await Task.WhenAll(calls))
            Assert.All(vectors, v => Assert.InRange(TensorPrimitives.Norm(v), 0.999f, 1.001f));

        provider.Unload();
        Assert.False(provider.Execution.Loaded);
        Assert.Equal("not loaded", provider.ExecutionStatus);
        Assert.False(provider.Unload());
        var again = await provider.EmbedAsync(["Bestellungen werden nachts archiviert."], EmbeddingPurpose.Query, Ct);
        Assert.True(provider.Execution.Loaded);
        Assert.True(TensorPrimitives.CosineSimilarity(first[0], again[0]) > 0.9999f);
    }

    /// <summary>
    /// Every GPU of this machine can be chosen by its DirectML adapter index and the model then runs there (needs the fp16 model in
    /// CONTEXTINDEX_TEST_FP16_MODEL_DIR and a DirectML build).
    /// </summary>
    [Fact]
    public async Task Each_detected_gpu_runs_the_model_on_its_own_adapter()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_FP16_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_FP16_MODEL_DIR to a folder with the fp16 model.");
        Assert.SkipUnless(OperatingSystem.IsWindows() && DirectMLBuild, "Needs a Windows build with DirectML.");
        var gpus = EmbeddingHardwareResolver.Match(DxgiAdapters.Enumerate(), []);
        Assert.SkipWhen(gpus.Count == 0, "No GPU adapter.");
        foreach (var gpu in gpus)
        {
            var planner = new SwitchingPlanner();
            planner.Set(new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Gpu(gpu), Gpu = gpu });
            using var provider = Provider(dir!, EmbeddingAcceleration.Auto, planner);
            await provider.EmbedAsync(["which tables does the order service write to"], EmbeddingPurpose.Query, Ct);
            TestContext.Current.TestOutputHelper?.WriteLine($"{gpu.AdapterIndex} {gpu.Name}: {provider.ExecutionStatus}");
            Assert.True(provider.UsesGpu, provider.ExecutionStatus);
            Assert.Equal(gpu.AdapterIndex, provider.Execution.AdapterIndex);
            Assert.Contains(gpu.Name, provider.ExecutionStatus, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Measures passage throughput of the installed catalog models on the CPU and on every GPU (chunks of the repository's docs, 1,000
    /// characters each). Opt-in: CONTEXTINDEX_TEST_MEASURE_HARDWARE=1 and CONTEXTINDEX_TEST_MODELS_ROOT (the data directory's models folder).
    /// Run it once with the DirectML build (the default on Windows) and once with -p:ContextIndexDirectML=false to compare the ONNX Runtime builds.
    /// </summary>
    [Fact]
    public async Task Measure_cpu_and_gpu_throughput()
    {
        var root = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT");
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MEASURE_HARDWARE") == "1" && root is not null,
            "Set CONTEXTINDEX_TEST_MEASURE_HARDWARE=1 and CONTEXTINDEX_TEST_MODELS_ROOT to measure.");
        // The documentation site's English pages (docs/ only points there now).
        var docs = Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "website", "docs");
        var text = string.Join(Environment.NewLine, Directory.GetFiles(docs, "*.md*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(File.ReadAllText));
        var chunks = Enumerable.Range(0, Math.Min(1500, text.Length / 1000)).Select(i => text.Substring(i * 1000, 1000)).ToList();
        var build = DirectMLBuild ? "DirectML build (ONNX Runtime " + typeof(OrtEnv).Assembly.GetName().Version + ")" : "CPU build (ONNX Runtime " + typeof(OrtEnv).Assembly.GetName().Version + ")";
        var gpus = DirectMLBuild ? EmbeddingHardwareResolver.Match(DxgiAdapters.Enumerate(), []) : [];
        foreach (var id in new[] { ModelCatalog.DefaultModelId, ModelCatalog.Fp16ModelId })
        {
            if (!File.Exists(Path.Combine(root!, ModelCatalog.SafeDirectoryName(id), "model.onnx"))) continue;
            var placements = new List<EmbeddingDevicePlan> { new() { Choice = EmbeddingDeviceChoices.Cpu } };
            // fp16 is never run on an integrated GPU (it can reset the GPU), so it is not measured there either.
            placements.AddRange(gpus.Where(g => !(ModelCatalog.Find(id)!.PreferGpu && g.ResetRisk))
                .Select(g => new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Gpu(g), Gpu = g }));
            foreach (var placement in placements)
            {
                var planner = new SwitchingPlanner();
                planner.Set(placement);
                using var provider = new OnnxEmbeddingProvider(ModelCatalog.CreateProfile(ModelCatalog.Find(id)!, "measure", id), root!,
                    OnnxEmbeddingProvider.DefaultParallelism, new EmbeddingOptions(), planner: planner);
                await provider.EmbedAsync(chunks.Take(32).ToList(), EmbeddingPurpose.Passage, Ct);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (var i = 0; i < chunks.Count; i += provider.PreferredBatchSize)
                    await provider.EmbedAsync(chunks.Skip(i).Take(provider.PreferredBatchSize).ToList(), EmbeddingPurpose.Passage, Ct);
                var line = $"{build}: {id} on {provider.ExecutionStatus}: {chunks.Count / watch.Elapsed.TotalSeconds:n1} chunks/s ({chunks.Count} chunks, {watch.Elapsed.TotalSeconds:n1} s)";
                TestContext.Current.SendDiagnosticMessage(line);
                await File.AppendAllLinesAsync(Path.Combine(Path.GetTempPath(), "contextindex-hardware-throughput.txt"), [line], Ct);
            }
        }
    }

    /// <summary>A planner whose plan the test changes (a new version each time).</summary>
    [Fact]
    public async Task Native_vulkan_runs_the_catalog_model_on_the_requested_adapter()
    {
        var requested = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_WEBGPU_DEVICE");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(requested), "Requires a named physical Vulkan GPU and the catalog FP16 fixture.");
        var root = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT");
        Assert.True(File.Exists(Path.Combine(root ?? "", ModelCatalog.Fp16ModelId, ModelCatalog.ModelFileName)), "Missing catalog FP16 fixture.");

        var probe = new ContextIndex.Infrastructure.LlamaCpp.VulkanGpuProbe(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ContextIndex.Infrastructure.LlamaCpp.VulkanGpuProbe>.Instance);
        var vulkan = (await probe.ProbeAsync(cancellationToken: Ct)).Devices;
        var hardware = EmbeddingHardwareResolver.FromVulkan(vulkan);
        var available = WebGpuRuntime.Detect(hardware, out var reason);
        var gpu = available.SingleOrDefault(d => d.Name == requested);
        Assert.True(gpu is not null, $"{requested}: {reason ?? string.Join(", ", available.Select(d => d.Name))}");

        const string model = ModelCatalog.Fp16ModelId;
        var targets = new List<EmbeddingGpu?> { null };
        if (OperatingSystem.IsWindows() && DirectMLBuild)
            targets.Add(EmbeddingHardwareResolver.Match(DxgiAdapters.Enumerate(), vulkan).Single(d => d.StableId == gpu.StableId));
        targets.Add(gpu);
        IReadOnlyList<float[]>? reference = null;
        var texts = EmbeddingConsistency.ProbeTexts;
        foreach (var target in targets)
        {
            var planner = new SwitchingPlanner();
            planner.Set(new EmbeddingDevicePlan { Choice = target is null ? EmbeddingDeviceChoices.Cpu : EmbeddingDeviceChoices.Gpu(target), Gpu = target, Sessions = 1 });
            using var provider = new OnnxEmbeddingProvider(ModelCatalog.CreateProfile(ModelCatalog.Find(model)!, "measure", model),
                root!, OnnxEmbeddingProvider.DefaultParallelism, new EmbeddingOptions(), planner: planner);
            await provider.EmbedAsync(texts, EmbeddingPurpose.Passage, Ct);
            Assert.True(provider.UsesGpu == (target is not null), provider.ExecutionStatus);
            var times = new List<double>();
            IReadOnlyList<float[]> vectors = [];
            for (var sample = 0; sample < 5; sample++)
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                vectors = await provider.EmbedAsync(texts, EmbeddingPurpose.Passage, Ct);
                times.Add(timer.Elapsed.TotalSeconds);
            }
            times.Sort();
            reference ??= vectors;
            var minimum = vectors.Zip(reference, (a, b) => EmbeddingConsistency.Cosine(a, b)).Min();
            Assert.Equal(texts.Count, vectors.Count);
            TestContext.Current.TestOutputHelper!.WriteLine($"{target?.Backend.ToString() ?? "CPU"} | {texts.Count} texts | {texts.Count / times[2]:F2} texts/s (median of 5) | min cosine {minimum:F8} | {provider.ExecutionStatus}");
            Assert.True(minimum >= EmbeddingConsistency.DefaultThreshold, $"Minimum cosine {minimum:F8} on {target?.Name ?? "CPU"}.");
        }

        // Verify the catalog graph itself placed matrix computation on WebGPU. A session
        // with an attached GPU provider can still assign unsupported operators to the CPU.
        var trace = Directory.CreateTempSubdirectory("ci-webgpu-profile-");
        try
        {
            using var options = new SessionOptions { EnableProfiling = true, ProfileOutputPathPrefix = Path.Combine(trace.FullName, "e5") };
            Assert.Null(WebGpuRuntime.TryAppend(options, gpu));
            using var session = WebGpuRuntime.OpenE5Session(Path.Combine(root!, model, ModelCatalog.ModelFileName), options);
            using var memory = new OrtMemoryInfo("Cpu", OrtAllocatorType.DeviceAllocator, 0, OrtMemType.Default);
            using var ids = OrtValue.CreateTensorValueFromMemory(memory, new long[] { 0, 400, 2 }.AsMemory(), [1, 3]);
            using var mask = OrtValue.CreateTensorValueFromMemory(memory, new long[] { 1, 1, 1 }.AsMemory(), [1, 3]);
            using var types = OrtValue.CreateTensorValueFromMemory(memory, new long[3].AsMemory(), [1, 3]);
            var inputs = new Dictionary<string, OrtValue> { ["input_ids"] = ids, ["attention_mask"] = mask };
            if (session.InputMetadata.ContainsKey("token_type_ids")) inputs.Add("token_type_ids", types);
            using var run = new RunOptions();
            using var outputs = session.Run(run, inputs, session.OutputMetadata.Keys.ToArray());
            using var profile = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(session.EndProfiling()));
            var matrixKernels = profile.RootElement.EnumerateArray().Count(e =>
                e.TryGetProperty("args", out var args) && args.TryGetProperty("provider", out var ep) &&
                ep.GetString() == "WebGpuExecutionProvider" && args.TryGetProperty("op_name", out var op) &&
                op.GetString() is "MatMul" or "FusedMatMul" or "Gemm" or "Attention" or "MultiHeadAttention");
            Assert.True(matrixKernels > 0, "The catalog trace contained no WebGPU matrix kernels.");
            TestContext.Current.TestOutputHelper!.WriteLine($"Catalog profile recorded {matrixKernels} WebGPU matrix kernels.");
        }
        finally
        {
            trace.Delete(recursive: true);
        }

        // This graph must run on the provider, even on systems with a working CPU fallback.
        using (var options = new SessionOptions())
        {
            Assert.Null(WebGpuRuntime.TryAppend(options, gpu));
            options.AddSessionConfigEntry("session.disable_cpu_ep_fallback", "1");
            using var projection = new InferenceSession(HuggingFace.TinyOnnx.Projection(), options);
            using var memory = new OrtMemoryInfo("Cpu", OrtAllocatorType.DeviceAllocator, 0, OrtMemType.Default);
            using var input = OrtValue.CreateTensorValueFromMemory(memory, new float[] { 3, 4 }.AsMemory(), [1, 2]);
            using var run = new RunOptions();
            using var outputs = projection.Run(run, new Dictionary<string, OrtValue> { ["x"] = input }, ["y"]);
            Assert.Equal(new float[] { 10, 0 }, outputs[0].GetTensorDataAsSpan<float>().ToArray());
        }
    }

    private sealed class SwitchingPlanner : IEmbeddingDevicePlanner
    {
        private long version;
        public EmbeddingDevicePlan Plan { get; private set; } = new() { Choice = EmbeddingDeviceChoices.Cpu, Reason = EmbeddingHardwareReasons.ChosenCpu };
        public long Version => Interlocked.Read(ref version);

        public void Set(EmbeddingDevicePlan plan)
        {
            Plan = plan;
            Interlocked.Increment(ref version);
        }

        public ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken) => ValueTask.FromResult(Plan);
    }

    private static OnnxEmbeddingProvider Provider(string dir, EmbeddingAcceleration acceleration, IEmbeddingDevicePlanner planner)
    {
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir);
        return new OnnxEmbeddingProvider(profile, Path.GetDirectoryName(dir)!, OnnxEmbeddingProvider.DefaultParallelism,
            new EmbeddingOptions { Acceleration = acceleration }, planner: planner);
    }

    private static OnnxEmbeddingProvider Provider(string dir, EmbeddingAcceleration acceleration)
    {
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir);
        return new OnnxEmbeddingProvider(profile, Path.GetDirectoryName(dir)!, OnnxEmbeddingProvider.DefaultParallelism,
            new EmbeddingOptions { Acceleration = acceleration });
    }
}
