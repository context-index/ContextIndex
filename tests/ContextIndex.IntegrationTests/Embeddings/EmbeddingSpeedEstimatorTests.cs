// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The indexing speed estimate (pure, no host): the CPU scaled from the catalog's reference by threads and instruction sets, the GPU from the
/// reference GPU by class and precision, models without a reference from their size, the calibration by what other models measured here,
/// measurements that replace estimates, the confidence (never an estimate shown as measured), the hardware gating and the fastest device.
/// </summary>
public sealed class EmbeddingSpeedEstimatorTests
{
    private static readonly EmbeddingGpu Rtx = new()
    {
        StableId = "uuid:b2", Name = "NVIDIA GeForce RTX 5080 Laptop GPU", AdapterIndex = 0, Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DedicatedMemoryBytes = 16L << 30,
    };

    private static readonly EmbeddingGpu Igpu = new()
    {
        StableId = "uuid:a1", Name = "AMD Radeon(TM) 890M Graphics", AdapterIndex = 1, Kind = GpuDeviceKind.Integrated, VendorId = 0x1002,
        DedicatedMemoryBytes = 512L << 20, SharedMemoryBytes = 16L << 30,
    };

    private static readonly EmbeddingGpu Tiny = new()
    {
        StableId = "name:tiny", Name = "NVIDIA Tiny", AdapterIndex = 2, Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DedicatedMemoryBytes = 256L << 20,
    };

    /// <summary>The reference machine: 24 logical processors, 12 indexing threads, AVX-512.</summary>
    private static readonly EmbeddingSpeedMachine Reference = new() { LogicalProcessors = 24, IndexingThreads = 12, Isa = CpuIsaClasses.Avx512 };

    private static EmbeddingHardwareEnvironment Laptop(EmbeddingAcceleration configured = EmbeddingAcceleration.Auto, string? unsupported = null) => new()
    {
        Configured = configured, GpuUnsupported = unsupported, Gpus = unsupported is null ? [Rtx, Igpu, Tiny] : [], CpuThreads = 12,
    };

    private static EmbeddingSpeedModel Catalog(string id) => EmbeddingSpeedModel.Find(id)!;

    private static EmbeddingModelSpeed Estimate(string id, IReadOnlyList<EmbeddingSpeedMeasurement>? measured = null, EmbeddingSpeedMachine? machine = null,
        EmbeddingHardwareEnvironment? environment = null) =>
        EmbeddingSpeedEstimator.Estimate(Catalog(id), environment ?? Laptop(), machine ?? Reference, measured ?? [], EmbeddingTypicalProject.Example);

    private static EmbeddingDeviceSpeed Device(EmbeddingModelSpeed speed, EmbeddingGpu? gpu) => speed.Devices.Single(d => d.Device == EmbeddingSpeedEstimator.DeviceKey(gpu));

    private static EmbeddingSpeedMeasurement Measured(string model, EmbeddingGpu? gpu, double chunks, double seconds, int threads = 12) => new()
    {
        Model = model, Device = EmbeddingSpeedEstimator.DeviceKey(gpu), Chunks = chunks, Seconds = seconds, Threads = gpu is null ? threads : 0,
        UpdatedAt = DateTimeOffset.UtcNow,
    };

    [Theory]
    [InlineData("int8 (onnx/model_quantized.onnx)", EmbeddingPrecisions.Int8)]
    [InlineData("onnx/model_int8.onnx", EmbeddingPrecisions.Int8)]
    [InlineData("uint8", EmbeddingPrecisions.Int8)]
    [InlineData("fp16 (onnx/model_fp16.onnx)", EmbeddingPrecisions.Fp16)]
    [InlineData("4-bit weights (onnx/model_q4.onnx + external data)", EmbeddingPrecisions.Q4)]
    [InlineData("q4f16", EmbeddingPrecisions.Q4)]
    [InlineData("bnb4", EmbeddingPrecisions.Q4)]
    [InlineData("fp32 (onnx/model.onnx + external data)", EmbeddingPrecisions.Fp32)]
    [InlineData("model.onnx", EmbeddingPrecisions.Fp32)]
    [InlineData(null, EmbeddingPrecisions.Fp32)]
    public void Precisions_are_read_from_variants_and_file_names(string? text, string expected) => Assert.Equal(expected, EmbeddingPrecisions.Normalize(text));

    [Fact]
    public void Catalog_models_know_their_precision_and_weight_bytes_without_the_tokenizer()
    {
        var e5 = Catalog(ModelCatalog.DefaultModelId);
        Assert.Equal((EmbeddingPrecisions.Int8, 118_308_185L, 65.9), (e5.Precision, e5.WeightBytes, e5.ReferenceChunksPerSecond));
        Assert.Equal(EmbeddingPrecisions.Fp16, Catalog(ModelCatalog.Fp16ModelId).Precision);
        Assert.Equal(EmbeddingPrecisions.Q4, Catalog(ModelCatalog.EmbeddingGemmaId).Precision);
        Assert.Equal(EmbeddingPrecisions.Fp32, Catalog(ModelCatalog.BgeM3Id).Precision);
        Assert.Equal(EmbeddingPrecisions.Int8, Catalog(ModelCatalog.ArcticEmbedId).Precision);
    }

    [Fact]
    public void The_cpu_estimate_is_the_reference_scaled_by_threads_and_instruction_sets()
    {
        var e5 = Catalog(ModelCatalog.DefaultModelId);
        Assert.Equal(65.9, EmbeddingSpeedEstimator.Cpu(e5, 12, CpuIsaClasses.Avx512), 3);
        Assert.Equal(32.95, EmbeddingSpeedEstimator.Cpu(e5, 6, CpuIsaClasses.Avx512), 3);
        // AVX2 without VNNI hurts int8 most; without AVX2 inference is much slower.
        Assert.Equal(65.9 * 0.7, EmbeddingSpeedEstimator.Cpu(e5, 12, CpuIsaClasses.Avx2), 3);
        Assert.Equal(65.9 * 0.9, EmbeddingSpeedEstimator.Cpu(e5, 12, CpuIsaClasses.Avx2Vnni), 3);
        Assert.Equal(3.8 * 0.85, EmbeddingSpeedEstimator.Cpu(Catalog(ModelCatalog.BgeM3Id), 12, CpuIsaClasses.Avx2), 3);
        Assert.True(EmbeddingSpeedEstimator.Cpu(e5, 12, CpuIsaClasses.Baseline) < EmbeddingSpeedEstimator.Cpu(e5, 12, CpuIsaClasses.Arm64));
        // The fp16 model has no catalog reference: half precision on the CPU runs at about 0.55 of int8 (measured 25–32 next to 50–55).
        Assert.InRange(EmbeddingSpeedEstimator.Cpu(Catalog(ModelCatalog.Fp16ModelId), 12, CpuIsaClasses.Avx512), 33, 39);
    }

    [Fact]
    public void The_gpu_estimate_reproduces_the_reference_measurements()
    {
        Assert.InRange(EmbeddingSpeedEstimator.Gpu(Catalog(ModelCatalog.Fp16ModelId), Rtx), 320, 470);
        Assert.InRange(EmbeddingSpeedEstimator.Gpu(Catalog(ModelCatalog.DefaultModelId), Rtx), 146, 160);
        Assert.InRange(EmbeddingSpeedEstimator.Gpu(Catalog(ModelCatalog.DefaultModelId), Igpu), 12, 13);
        // Larger models are slower in proportion to their work (from their CPU reference at the same precision).
        Assert.True(EmbeddingSpeedEstimator.Gpu(Catalog(ModelCatalog.BgeM3Id), Rtx) < EmbeddingSpeedEstimator.Gpu(Catalog(ModelCatalog.EmbeddingGemmaId), Rtx));
        // Smaller and other GPUs are slower than the reference class.
        var small = Rtx with { DedicatedMemoryBytes = 8L << 30 };
        var amd = Rtx with { VendorId = 0x1002 };
        Assert.True(EmbeddingSpeedEstimator.GpuClass(small) < EmbeddingSpeedEstimator.GpuClass(Rtx));
        Assert.True(EmbeddingSpeedEstimator.GpuClass(amd) < EmbeddingSpeedEstimator.GpuClass(Rtx));
        Assert.Equal(1.0, EmbeddingSpeedEstimator.GpuClass(Rtx));
    }

    [Theory]
    [InlineData(ModelCatalog.BgeM3Id, 568_000_000L)]
    [InlineData(ModelCatalog.Qwen3EmbeddingId, 596_000_000L)]
    [InlineData(ModelCatalog.ArcticEmbedId, 568_000_000L)]
    [InlineData(ModelCatalog.DefaultModelId, 118_000_000L)]
    public void The_size_formula_fits_the_measured_catalog_models(string id, long parameters)
    {
        var catalog = Catalog(id);
        var described = EmbeddingSpeedModel.Describe("described", parameters, null, catalog.Precision, catalog.Dimensions);
        var estimate = EmbeddingSpeedEstimator.ReferenceCpu(described);
        Assert.InRange(estimate / catalog.ReferenceChunksPerSecond, 0.8, 1.25);
    }

    [Fact]
    public void A_described_model_without_weights_is_sized_from_its_file_and_precision_or_its_dimensions()
    {
        var fromBytes = EmbeddingSpeedModel.Describe("BAAI/bge-small-en-v1.5", null, 133_000_000, "model_quantized.onnx", 384);
        Assert.Equal(133e6, EmbeddingSpeedEstimator.Parameters(fromBytes));
        var fp32 = fromBytes with { Precision = EmbeddingPrecisions.Fp32 };
        Assert.Equal(133e6 / 4, EmbeddingSpeedEstimator.Parameters(fp32));
        Assert.Equal(570e6, EmbeddingSpeedEstimator.Parameters(EmbeddingSpeedModel.Describe("x", null, null, null, 1024)));
        Assert.True(EmbeddingSpeedEstimator.Work(fromBytes) > 0);
    }

    [Fact]
    public void Every_usable_device_gets_a_speed_and_time_for_the_typical_project_and_the_fastest_is_marked()
    {
        var speed = Estimate(ModelCatalog.Fp16ModelId);
        Assert.Equal([EmbeddingDeviceChoices.Cpu, EmbeddingDeviceChoices.Gpu(Rtx), EmbeddingDeviceChoices.Gpu(Igpu), EmbeddingDeviceChoices.Gpu(Tiny)],
            speed.Devices.Select(d => d.Device));
        Assert.Equal(EmbeddingDeviceChoices.Gpu(Rtx), speed.Fastest);
        Assert.True(Device(speed, Rtx).Fastest);
        Assert.Single(speed.Devices, d => d.Fastest);
        var cpu = Device(speed, null);
        Assert.Equal(12, cpu.Threads);
        Assert.InRange(cpu.TypicalSeconds!.Value * cpu.ChunksPerSecond!.Value / EmbeddingTypicalProject.ExampleChunks, 0.98, 1.02);
        Assert.Equal((EmbeddingTypicalProject.ExampleChunks, 0), (speed.TypicalChunks, speed.TypicalProjects));
        // fp16 never runs on the integrated GPU (GPU resets): the reason instead of a speed; int8 works there with its warning.
        Assert.Equal((false, EmbeddingHardwareReasons.IntegratedFp16), (Device(speed, Igpu).Available, Device(speed, Igpu).Reason));
        Assert.Equal(EmbeddingDeviceWarnings.IntegratedGpu, Device(Estimate(ModelCatalog.DefaultModelId), Igpu).Warning);

        // The int8 model on a machine without a discrete GPU: the CPU is fastest.
        var int8 = Estimate(ModelCatalog.DefaultModelId, environment: new EmbeddingHardwareEnvironment { Gpus = [Igpu] });
        Assert.Equal(EmbeddingDeviceChoices.Cpu, int8.Fastest);
    }

    [Fact]
    public void Devices_that_cannot_run_the_model_say_why_and_have_no_speed()
    {
        // Too little memory on the small GPU for BGE-M3 (2.3 GB).
        var bge = Estimate(ModelCatalog.BgeM3Id);
        var tiny = Device(bge, Tiny);
        Assert.False(tiny.Available);
        Assert.Equal(EmbeddingHardwareReasons.GpuMemory, tiny.Reason);
        Assert.Null(tiny.ChunksPerSecond);
        Assert.Null(tiny.Confidence);
        Assert.False(tiny.Fastest);

        // The configuration allows only the CPU: every GPU is listed as not available.
        var cpuOnly = Estimate(ModelCatalog.Fp16ModelId, environment: Laptop(EmbeddingAcceleration.Cpu));
        Assert.All(cpuOnly.Devices.Where(d => d.Gpu is not null), d => Assert.Equal((false, EmbeddingHardwareReasons.ConfigurationCpu), (d.Available, d.Reason)));
        Assert.Equal(EmbeddingDeviceChoices.Cpu, cpuOnly.Fastest);
        Assert.Equal(EmbeddingHardwareReasons.ConfigurationCpu, cpuOnly.GpuUnavailableReason);

        // A build without DirectML lists no GPU and says why.
        var noDml = Estimate(ModelCatalog.Fp16ModelId, environment: Laptop(unsupported: EmbeddingHardwareReasons.NoDirectMl));
        Assert.Equal([EmbeddingDeviceChoices.Cpu], noDml.Devices.Select(d => d.Device));
        Assert.Equal(EmbeddingHardwareReasons.NoDirectMl, noDml.GpuUnavailableReason);

        // A described model outside the catalog: its size gates the GPU memory as well.
        var big = EmbeddingSpeedModel.Describe("someone/big-embedder", 600_000_000, 2_400_000_000, "fp32", 1024);
        var described = EmbeddingSpeedEstimator.Estimate(big, Laptop(), Reference, [], EmbeddingTypicalProject.Example);
        Assert.Equal(EmbeddingHardwareReasons.GpuMemory, Device(described, Tiny).Reason);
        Assert.True(Device(described, Rtx).Available);
        // fp32 runs well on a GPU: no "made for the CPU" warning (int8 models keep it).
        Assert.Null(Device(described, Rtx).Warning);
        var int8 = EmbeddingSpeedEstimator.Estimate(EmbeddingSpeedModel.Describe("someone/small-embedder", 150_000_000, 150_000_000, "int8", 384), Laptop(), Reference, [],
            EmbeddingTypicalProject.Example);
        Assert.Equal(EmbeddingDeviceWarnings.CpuModel, Device(int8, Rtx).Warning);
    }

    [Fact]
    public void Confidence_says_where_the_number_comes_from()
    {
        var e5 = Estimate(ModelCatalog.DefaultModelId);
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, Device(e5, null).Confidence);
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, Device(e5, Rtx).Confidence);
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, Device(e5, Igpu).Confidence);
        var fp16 = Estimate(ModelCatalog.Fp16ModelId);
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, Device(fp16, null).Confidence);
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, Device(fp16, Rtx).Confidence);
        // Nobody measured BGE-M3 on any GPU (fp16 on an integrated GPU is not allowed at all).
        Assert.Null(Device(fp16, Igpu).Confidence);
        Assert.Equal(EmbeddingSpeedConfidence.Rough, Device(Estimate(ModelCatalog.BgeM3Id), Rtx).Confidence);
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, Device(Estimate(ModelCatalog.BgeM3Id), null).Confidence);
        // A Hugging Face result is rough everywhere.
        var hf = EmbeddingSpeedEstimator.Estimate(EmbeddingSpeedModel.Describe("BAAI/bge-small-en-v1.5", 33_400_000, null, "int8", 384), Laptop(), Reference, [],
            EmbeddingTypicalProject.Example);
        Assert.All(hf.Devices.Where(d => d.Available), d => Assert.Equal(EmbeddingSpeedConfidence.Rough, d.Confidence));
        Assert.All(hf.Devices.Where(d => d.Available), d => Assert.Null(d.MeasuredChunksPerSecond));
    }

    [Fact]
    public void A_measurement_here_replaces_the_estimate_only_with_enough_chunks()
    {
        // 150 chunks: too few; shown as measured data but the speed stays the estimate.
        var few = Device(Estimate(ModelCatalog.DefaultModelId, [Measured(ModelCatalog.DefaultModelId, null, 150, 3)]), null);
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, few.Confidence);
        Assert.Equal(few.EstimatedChunksPerSecond, few.ChunksPerSecond);
        Assert.Equal(50, few.MeasuredChunksPerSecond);
        Assert.Equal(150, few.MeasuredChunks);

        var enough = Device(Estimate(ModelCatalog.DefaultModelId, [Measured(ModelCatalog.DefaultModelId, null, 1_000, 20)]), null);
        Assert.Equal(EmbeddingSpeedConfidence.Measured, enough.Confidence);
        Assert.Equal(50, enough.ChunksPerSecond);
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, enough.EstimateConfidence);
        // The expected speed stays the uncorrected estimate (expected vs measured).
        Assert.Equal(66, enough.EstimatedChunksPerSecond);
        Assert.Equal(200, enough.TypicalSeconds);

        // On a GPU the measurement of that GPU counts, not of another.
        var gpu = Estimate(ModelCatalog.Fp16ModelId, [Measured(ModelCatalog.Fp16ModelId, Rtx, 4_000, 10)]);
        Assert.Equal((EmbeddingSpeedConfidence.Measured, 400.0), (Device(gpu, Rtx).Confidence, Device(gpu, Rtx).ChunksPerSecond!.Value));
        Assert.False(Device(gpu, Igpu).Available);
    }

    [Fact]
    public void A_cpu_measurement_with_another_thread_count_only_calibrates()
    {
        // Measured with 6 threads (25 chunks/s, the estimate for 6 threads is 32.95): now 12 threads.
        var speed = Device(Estimate(ModelCatalog.DefaultModelId, [Measured(ModelCatalog.DefaultModelId, null, 1_000, 40, threads: 6)]), null);
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, speed.Confidence);
        Assert.True(speed.Calibrated);
        Assert.Equal(Math.Round(65.9 * 25 / 32.95), speed.ChunksPerSecond);
    }

    [Fact]
    public void Measurements_of_other_models_on_the_same_device_calibrate_the_estimate()
    {
        // e5 int8 runs at half its estimate on this CPU: Arctic Embed (int8) is expected at half its estimate too.
        var measured = new[] { Measured(ModelCatalog.DefaultModelId, null, 2_000, 2_000 / 32.95) };
        var arctic = Device(Estimate(ModelCatalog.ArcticEmbedId, measured), null);
        Assert.True(arctic.Calibrated);
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, arctic.Confidence);
        Assert.InRange(arctic.ChunksPerSecond!.Value, 4.9, 5.0);
        // Another device is not affected.
        Assert.False(Device(Estimate(ModelCatalog.ArcticEmbedId, measured), Rtx).Calibrated);

        // A Hugging Face model stays a rough estimate, but corrected as well.
        var hfModel = EmbeddingSpeedModel.Describe("BAAI/bge-small-en-v1.5", 33_400_000, null, "int8", 384);
        var plain = EmbeddingSpeedEstimator.Estimate(hfModel, Laptop(), Reference, [], EmbeddingTypicalProject.Example);
        var corrected = EmbeddingSpeedEstimator.Estimate(hfModel, Laptop(), Reference, measured, EmbeddingTypicalProject.Example);
        Assert.Equal(EmbeddingSpeedConfidence.Rough, Device(corrected, null).Confidence);
        Assert.InRange(Device(corrected, null).ChunksPerSecond!.Value / Device(plain, null).ChunksPerSecond!.Value, 0.45, 0.55);

        // A GPU calibrated by a model of the same precision makes a catalog model's GPU estimate "estimated".
        var gpuMeasured = new[] { Measured(ModelCatalog.DefaultModelId, Rtx, 3_000, 3_000 / 76.0) };
        var gpuArctic = Device(Estimate(ModelCatalog.ArcticEmbedId, gpuMeasured), Rtx);
        Assert.Equal((true, EmbeddingSpeedConfidence.Estimated), (gpuArctic.Calibrated, gpuArctic.Confidence));
        // The calibration is limited: a broken measurement cannot make an estimate absurd.
        var absurd = Device(Estimate(ModelCatalog.ArcticEmbedId, [Measured(ModelCatalog.DefaultModelId, null, 1_000, 100_000)]), null);
        Assert.InRange(absurd.ChunksPerSecond!.Value, 2.4, 2.5);
    }

    [Fact]
    public void The_typical_project_is_the_average_of_the_indexed_projects_or_an_example()
    {
        Assert.Equal(new EmbeddingTypicalProject(200, 2), EmbeddingTypicalProject.Of([0, 100, 300]));
        Assert.Equal(EmbeddingTypicalProject.Example, EmbeddingTypicalProject.Of([]));
        Assert.Equal(EmbeddingTypicalProject.Example, EmbeddingTypicalProject.Of([0, 0]));
        Assert.True(EmbeddingTypicalProject.Example.IsExample);
        var speed = EmbeddingSpeedEstimator.Estimate(Catalog(ModelCatalog.DefaultModelId), Laptop(), Reference, [], new EmbeddingTypicalProject(6_590, 3));
        Assert.Equal((6_590L, 3), (speed.TypicalChunks, speed.TypicalProjects));
        Assert.Equal(100, Device(speed, null).TypicalSeconds!.Value, 0);
    }

    [Fact]
    public void Stored_measurements_favour_recent_calls_and_restart_after_a_thread_change()
    {
        var at = DateTimeOffset.UtcNow;
        var first = EmbeddingSpeedRecorder.Merge(null, "m", "cpu", 12, 1_000, 10, 50_000, at);
        Assert.Equal((1_000.0, 10.0, 12), (first.Chunks, first.Seconds, first.Threads));
        var added = EmbeddingSpeedRecorder.Merge(first, "m", "cpu", 12, 1_000, 20, 50_000, at.AddMinutes(1));
        Assert.Equal((2_000.0, 30.0), (added.Chunks, added.Seconds));
        // Beyond the window the old sums shrink so the new calls keep their weight: 19,000 old + 2,000 new → 18,000 old kept.
        var full = first with { Chunks = 19_000, Seconds = 190 };
        var windowed = EmbeddingSpeedRecorder.Merge(full, "m", "cpu", 12, 2_000, 40, 0, at);
        Assert.Equal(EmbeddingSpeedRecorder.Window, windowed.Chunks, 6);
        Assert.Equal(180 + 40, windowed.Seconds, 6);
        // Another thread count: the old CPU sums no longer describe the configuration.
        var restarted = EmbeddingSpeedRecorder.Merge(full, "m", "cpu", 6, 500, 20, 0, at);
        Assert.Equal((500.0, 20.0, 6), (restarted.Chunks, restarted.Seconds, restarted.Threads));
    }

    [Fact]
    public void Stored_data_that_is_not_valid_is_ignored()
    {
        Assert.Empty(EmbeddingSpeedRecorder.Read(null).Measurements);
        Assert.Empty(EmbeddingSpeedRecorder.Read("{ not json").Measurements);
        var read = EmbeddingSpeedRecorder.Read("""
            {"measurements":[{"host":"h","model":"m","device":"cpu","chunks":10,"seconds":1},{"host":"h","model":"m","device":"gpu: bad id","chunks":10,"seconds":1},
             {"host":"h","model":"","device":"cpu","chunks":10,"seconds":1},{"host":"h","model":"m","device":"cpu","chunks":-1,"seconds":1}],"hours":[]}
            """);
        Assert.Single(read.Measurements);
    }
}
