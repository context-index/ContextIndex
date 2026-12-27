// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using Microsoft.Extensions.Logging;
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
        // Adapter 0 must be a real GPU; on a machine without one (a hosted CI runner) DirectML cannot create its device, which is reported.
        else if (DxgiAdapters.Enumerate().FirstOrDefault(a => a.Index == 0) is { Software: false, VendorId: not 0x1414 }) Assert.Null(reason);
        else Assert.False(string.IsNullOrWhiteSpace(reason));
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
        var docs = Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "docs-site", "docs");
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

    [Fact]
    public async Task Measure_indexing_batches_on_native_backends()
    {
        var requested = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_WEBGPU_DEVICE");
        var root = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT");
        Assert.SkipUnless(requested is not null && root is not null && Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MEASURE_HARDWARE") == "1",
            "Set the named Vulkan device, catalog fixture and hardware measurement opt-in.");
        var probe = new ContextIndex.Infrastructure.LlamaCpp.VulkanGpuProbe(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ContextIndex.Infrastructure.LlamaCpp.VulkanGpuProbe>.Instance);
        var devices = (await probe.ProbeAsync(cancellationToken: Ct)).Devices;
        var vulkan = WebGpuRuntime.Detect(EmbeddingHardwareResolver.FromVulkan(devices), out _).Single(g => g.Name == requested);
        var targets = new List<EmbeddingGpu?> { null };
        if (OperatingSystem.IsWindows())
            targets.Add(EmbeddingHardwareResolver.Match(DxgiAdapters.Enumerate(), devices).Single(g => g.StableId == vulkan.StableId));
        targets.Add(vulkan);
        const int chars = 600;
        var docs = Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "website", "docs");
        var files = Directory.EnumerateFiles(docs, "*.md*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray();
        var body = string.Join("\n", files.Select(File.ReadAllText));
        var preferred = Math.Clamp(OnnxEmbeddingProvider.DefaultParallelism * 16, 16, 256);
        var passages = Enumerable.Range(0, preferred).Select(i => body.Substring(i * ((body.Length - chars) / preferred), chars)).ToArray();
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_CHUNK_BUILDER") == "1")
        {
            var chunks = files.SelectMany(f => ContextIndex.Core.Text.ChunkBuilder.ByParagraphs(File.ReadAllLines(f))).ToArray();
            passages = Enumerable.Range(0, preferred).Select(i => chunks[i * chunks.Length / preferred].Text).ToArray();
        }
        TestContext.Current.TestOutputHelper!.WriteLine($"Passages: {passages.Length}, characters min/mean/max {passages.Min(p => p.Length)}/{passages.Average(p => p.Length):F1}/{passages.Max(p => p.Length)}.");
        var reference = new Dictionary<int, float[][]>();
        foreach (var target in targets)
        {
            var planner = new SwitchingPlanner();
            planner.Set(new EmbeddingDevicePlan { Choice = target is null ? EmbeddingDeviceChoices.Cpu : EmbeddingDeviceChoices.Gpu(target), Gpu = target });
            const string model = ModelCatalog.Fp16ModelId;
            using var provider = new OnnxEmbeddingProvider(ModelCatalog.CreateProfile(ModelCatalog.Find(model)!, "measure", model),
                root!, OnnxEmbeddingProvider.DefaultParallelism, new EmbeddingOptions(), planner: planner);
            foreach (var size in new[] { 16, 64, provider.PreferredBatchSize }.Distinct())
            {
                var batches = passages.Chunk(size).ToArray();
                await provider.EmbedAsync(batches[0], EmbeddingPurpose.Passage, Ct);
                Assert.True(target?.Backend == provider.Execution.Backend, provider.ExecutionStatus);
                var times = new List<double>();
                var vectors = new List<float[]>();
                for (var sample = 0; sample < 3; sample++)
                {
                    vectors.Clear();
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    foreach (var batch in batches) vectors.AddRange(await provider.EmbedAsync(batch, EmbeddingPurpose.Passage, Ct));
                    times.Add(timer.Elapsed.TotalSeconds);
                }
                Assert.Equal(passages.Length, vectors.Count);
                if (target is null) reference[size] = vectors.ToArray();
                var cosine = vectors.Zip(reference[size], (a, b) => EmbeddingConsistency.Cosine(a, b)).Min();
                var rate = passages.Length / times.Order().ElementAt(1);
                TestContext.Current.TestOutputHelper!.WriteLine($"{target?.Backend.ToString() ?? "CPU"} | batch {size} | {rate:F2} texts/s | min cosine {cosine:F8} | {provider.ExecutionStatus}");
                Assert.True(cosine >= EmbeddingConsistency.DefaultThreshold, $"Minimum cosine {cosine:F8}.");
            }
        }
    }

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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Automatic_serves_before_warmup_then_publishes_the_faster_device(bool directMl)
    {
        var requested = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_WEBGPU_DEVICE");
        var root = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT");
        Assert.SkipUnless(root is not null && requested is not null, "Requires a named physical GPU and the catalog fixture.");
        Assert.SkipWhen(directMl && !DirectMLBuild, "Requires Windows DirectML.");
        var probe = new ContextIndex.Infrastructure.LlamaCpp.VulkanGpuProbe(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ContextIndex.Infrastructure.LlamaCpp.VulkanGpuProbe>.Instance);
        var hardware = (await probe.ProbeAsync(cancellationToken: Ct)).Devices;
        var gpu = directMl ? EmbeddingHardwareResolver.Match(DxgiAdapters.Enumerate(), hardware).Single(g => g.Name == requested)
            : WebGpuRuntime.Detect(EmbeddingHardwareResolver.FromVulkan(hardware), out _).Single(g => g.Name == requested);
        var planner = new SwitchingPlanner();
        var automatic = new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Auto, Gpu = gpu };
        planner.Set(automatic);
        const string id = ModelCatalog.Fp16ModelId;
        var temporary = Directory.CreateTempSubdirectory();
        try
        {
            var directory = Directory.CreateDirectory(Path.Combine(temporary.FullName, id));
            foreach (var file in ModelCatalog.Find(id)!.Files)
                File.Copy(Path.Combine(root!, id, file.LocalName), Path.Combine(directory.FullName, file.LocalName));
            var docs = Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "website", "docs");
            var chunks = Directory.EnumerateFiles(docs, "*.md*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
                .SelectMany(f => ContextIndex.Core.Text.ChunkBuilder.ByParagraphs(File.ReadAllLines(f))).ToArray();
            const int batchSize = 64;
            var inputs = Enumerable.Range(0, batchSize).Select(i => chunks[i * chunks.Length / batchSize].Text).ToArray();
            TestContext.Current.TestOutputHelper!.WriteLine($"Product passages: {inputs.Length}, characters " +
                $"min/mean/max {inputs.Min(p => p.Length)}/{inputs.Average(p => p.Length):F1}/{inputs.Max(p => p.Length)}.");
            var profile = ModelCatalog.CreateProfile(ModelCatalog.Find(id)!, "test", id);
            using var logs = LoggerFactory.Create(b => b.AddSimpleConsole().SetMinimumLevel(LogLevel.Debug));
            using var model = new OnnxEmbeddingProvider(profile, temporary.FullName, OnnxEmbeddingProvider.DefaultParallelism, logger: logs.CreateLogger("Calibration"), planner: planner);
            for (var pass = 0; pass < 2; pass++)
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                double publishedAt = 0;
                planner.OnDecision = () => Volatile.Write(ref publishedAt, timer.Elapsed.TotalSeconds);
                var first = await model.EmbedAsync(inputs, EmbeddingPurpose.Passage, Ct);
                var firstTime = timer.Elapsed.TotalSeconds;
                Assert.Equal(directMl, model.UsesGpu);
                Assert.Equal("calibrating", model.Execution.Calibration?.State);
                // Keep a real call's generation leased across publication. The winner must serve a new
                // call before the old caller returns, and both must retain every vector in input order.
                using var release = new ManualResetEventSlim();
                var leased = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                planner.OnMeasured = () => { leased.TrySetResult(); release.Wait(Ct); };
                var inFlight = model.EmbedAsync(inputs.Reverse().ToArray(), EmbeddingPurpose.Passage, Ct);
                try
                {
                    await leased.Task.WaitAsync(TimeSpan.FromMinutes(2), Ct);
                    planner.OnMeasured = null;
                    while (model.Execution.Calibration is { Complete: false } && timer.Elapsed < TimeSpan.FromMinutes(5))
                        await Task.Delay(50, Ct);
                    var selectedAt = Volatile.Read(ref publishedAt);
                    var measured = Assert.IsType<EmbeddingCalibration>(model.Execution.Calibration);
                    TestContext.Current.TestOutputHelper!.WriteLine($"{gpu.Backend} pass {pass + 1}: first {(directMl ? "GPU" : "CPU")} batch {firstTime:F2}s, " +
                        $"decision {selectedAt:F2}s, CPU {measured.CpuTextsPerSecond:F2}, GPU {measured.GpuTextsPerSecond:F2} texts/s, {measured.State}, cached={measured.Cached}");
                    Assert.Equal("gpu-faster", measured.State);
                    Assert.True(model.UsesGpu, model.ExecutionStatus);
                    if (gpu.DriverVersion is not null) Assert.Equal(pass > 0, measured.Cached);
                    var warmTimer = System.Diagnostics.Stopwatch.StartNew();
                    var next = await model.EmbedAsync(inputs, EmbeddingPurpose.Passage, Ct);
                    TestContext.Current.TestOutputHelper!.WriteLine($"Selected GPU: {inputs.Length / warmTimer.Elapsed.TotalSeconds:F2} product chunks/s.");
                    CheckVectors(first, next);
                }
                finally { release.Set(); }
                CheckVectors(first.Reverse().ToArray(), await inFlight);
                Assert.True(model.Unload());
            }
            planner.Set(automatic);
            await model.EmbedAsync(["Automatic again."], EmbeddingPurpose.Passage, Ct);
            planner.Set(automatic with { Choice = EmbeddingDeviceChoices.Gpu(gpu) });
            await model.EmbedAsync(["Pinned GPU."], EmbeddingPurpose.Passage, Ct);
            Assert.True(model.UsesGpu, model.ExecutionStatus);
            Assert.Null(model.Execution.Calibration);
            planner.Set(new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Cpu });
            await model.EmbedAsync(["Pinned CPU."], EmbeddingPurpose.Passage, Ct);
            Assert.False(model.UsesGpu);
            Assert.Null(model.Execution.Calibration);
        }
        finally { temporary.Delete(recursive: true); }

        static void CheckVectors(IReadOnlyList<float[]> expected, IReadOnlyList<float[]> actual)
        {
            Assert.Equal(expected.Count, actual.Count);
            for (var i = 0; i < expected.Count; i++)
                Assert.True(EmbeddingConsistency.Cosine(expected[i], actual[i]) >= 0.999, $"Vector at {i} did not match.");
        }
    }

    [Fact]
    public void A_single_outlier_does_not_change_the_winner_and_a_tie_stays_inconclusive()
    {
        Assert.Equal("gpu-faster", EmbeddingCalibration.FromRates("GPU", [20, 22, 19], [50, 17, 47]).State);
        Assert.Equal("cpu-faster", EmbeddingCalibration.FromRates("GPU", [50, 17, 47], [20, 22, 19]).State);
        Assert.Equal("inconclusive", EmbeddingCalibration.FromRates("GPU", [20, 22, 19], [20.1, 22.5, 19.8]).State);
    }

    [Fact]
    public async Task Queries_interrupt_background_work_until_the_burst_ends()
    {
        // EmbeddingCalibrationActivity's gate is process-wide: under a heavily loaded CI run, other tests' own
        // activity can keep TryStart returning null for well over the original 15 s.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        CancellationTokenSource? attempt;
        while ((attempt = EmbeddingCalibrationActivity.TryStart(timeout.Token)) is null)
            await Task.Delay(100, timeout.Token);
        using (attempt)
        using (EmbeddingCalibrationActivity.BeginQuery())
        {
            Assert.True(attempt.IsCancellationRequested);
            Assert.Null(EmbeddingCalibrationActivity.TryStart(timeout.Token));
        }
        Assert.Null(EmbeddingCalibrationActivity.TryStart(timeout.Token));
    }

    [Theory]
    [InlineData(EmbeddingGpuBackend.CoreML, true)]
    [InlineData(EmbeddingGpuBackend.DirectML, true)]
    [InlineData(EmbeddingGpuBackend.WebGPU, false)]
    public void Timeout_after_warmup_keeps_the_platform_default(EmbeddingGpuBackend backend, bool gpuDefault)
    {
        var warmups = 0;
        void Batch(CancellationToken ct)
        {
            if (++warmups <= 4) { Assert.False(ct.CanBeCanceled); return; }
            ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(3));
            ct.ThrowIfCancellationRequested();
        }
        var measured = EmbeddingCalibration.Measure("test", 32, Batch, Batch, TimeSpan.FromMilliseconds(5), CancellationToken.None);
        Assert.Equal("inconclusive", measured.State);
        Assert.False(measured.Complete);
        Assert.Equal(gpuDefault, OnnxEmbeddingProvider.DefaultOnGpu(backend));
        Assert.False(measured.NeedsSwitch(gpuDefault));
    }

    [Theory]
    [InlineData(100, 110, true, true)]
    [InlineData(110, 100, true, false)]
    [InlineData(100, 100, true, false)]
    [InlineData(100, 110, false, false)]
    public void Automatic_uses_only_a_completed_faster_candidate(double cpu, double gpu, bool complete, bool selected) =>
        Assert.Equal(selected, new EmbeddingCalibration("device", cpu, gpu, complete).SelectGpu);

    [Theory]
    [InlineData("auto", EmbeddingAcceleration.Auto, true)]
    [InlineData("cpu", EmbeddingAcceleration.Auto, false)]
    [InlineData("gpu:uuid:1", EmbeddingAcceleration.Auto, false)]
    [InlineData("auto", EmbeddingAcceleration.DirectML, false)]
    [InlineData("auto", EmbeddingAcceleration.Cpu, false)]
    public void Only_an_automatic_placement_calibrates(string choice, EmbeddingAcceleration acceleration, bool expected)
    {
        var device = new EmbeddingGpu { StableId = "uuid:1", Name = "GPU", AdapterIndex = 0 };
        var plan = new EmbeddingDevicePlan { Choice = choice, Gpu = device };
        Assert.Equal(expected, OnnxEmbeddingProvider.ShouldCalibrate(plan, new EmbeddingOptions { Acceleration = acceleration }));
        Assert.False(OnnxEmbeddingProvider.ShouldCalibrate(plan, new EmbeddingOptions { DeviceId = 0 }));
    }

    [Fact]
    public void Calibration_cache_survives_reload_and_invalidates_on_each_identity_change()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            string[] identity = ["model", "device", "driver", "product"];
            var path = Path.Combine(dir.FullName, EmbeddingCalibrationCache.Key(identity));
            var measured = new EmbeddingCalibration("GPU", 88, 62, true);
            EmbeddingCalibrationCache.Write(path, measured);
            Assert.Equal(measured with { Cached = true }, EmbeddingCalibrationCache.Read(path));
            for (var i = 0; i < identity.Length; i++)
            {
                var changed = (string[])identity.Clone();
                changed[i] += "-new";
                Assert.Null(EmbeddingCalibrationCache.Read(Path.Combine(dir.FullName, EmbeddingCalibrationCache.Key(changed))));
            }
            var deadline = new EmbeddingCalibration("GPU", 27, null, false);
            EmbeddingCalibrationCache.Write(path, deadline);
            Assert.Equal(measured with { Cached = true }, EmbeddingCalibrationCache.Read(path));
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(deadline));
            Assert.Null(EmbeddingCalibrationCache.Read(path));
            File.WriteAllText(path, "{");
            Assert.Null(EmbeddingCalibrationCache.Read(path));
        }
        finally { dir.Delete(recursive: true); }
    }

    private sealed class SwitchingPlanner : IEmbeddingDevicePlanner
    {
        public Action? OnDecision { get; set; }
        public void Loaded(EmbeddingProfile profile, EmbeddingDevicePlan plan, EmbeddingExecution execution)
        {
            if (execution.Calibration is { State: not "calibrating" }) this.OnDecision?.Invoke();
        }
        public Action? OnMeasured { get; set; }
        public void Measured(EmbeddingProfile profile, EmbeddingSpeedSample sample) => this.OnMeasured?.Invoke();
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
