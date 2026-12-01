// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using ContextIndex.Core.Indexing;
using ContextIndex.Infrastructure.UsageStatistics;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>The numeric precision of a local embedding model's weights (as the speed estimate and the usage statistics classify it).</summary>
public static class EmbeddingPrecisions
{
    public const string Int8 = "int8";
    /// <summary>4-bit weights (q4, int4, bnb4, q4f16).</summary>
    public const string Q4 = "q4";
    public const string Fp16 = "fp16";
    public const string Fp32 = "fp32";

    public static readonly IReadOnlyList<string> All = [Int8, Q4, Fp16, Fp32];

    /// <summary>
    /// The precision named in a variant, file name or precision label ("int8 (onnx/model_quantized.onnx)", "model_fp16.onnx", "4-bit weights",
    /// "q4f16"); full precision when nothing else is named (an unknown export is assumed to be the slowest).
    /// </summary>
    public static string Normalize(string? text)
    {
        var t = (text ?? "").ToLowerInvariant();
        if (t.Contains("q4") || t.Contains("int4") || t.Contains("4-bit") || t.Contains("bnb4") || t.Contains("uint4")) return Q4;
        if (t.Contains("int8") || t.Contains("uint8") || t.Contains("quantized") || t.Contains("qint8")) return Int8;
        if (t.Contains("fp16") || t.Contains("f16") || t.Contains("half")) return Fp16;
        return Fp32;
    }

    /// <summary>Bytes per weight in an ONNX file of the precision (4-bit exports keep scales and some layers in higher precision).</summary>
    public static double BytesPerWeight(string precision) => precision switch
    {
        Int8 => 1,
        Q4 => 0.55,
        Fp16 => 2,
        _ => 4,
    };
}

/// <summary>
/// A model whose indexing speed is estimated: a catalog model, a model installed from Hugging Face or a Hugging Face search result that is not
/// downloaded yet (the extension point of model searches: <see cref="Describe"/> with what the search knows).
/// </summary>
public sealed record EmbeddingSpeedModel
{
    public required string Id { get; init; }
    /// <summary><see cref="EmbeddingPrecisions"/>.</summary>
    public string Precision { get; init; } = EmbeddingPrecisions.Fp32;
    /// <summary>Weights of the model (all of them, embedding table included), when known.</summary>
    public long? Parameters { get; init; }
    /// <summary>Bytes of the ONNX files (without the tokenizer); 0 when unknown.</summary>
    public long WeightBytes { get; init; }
    public int Dimensions { get; init; }
    /// <summary>The catalog's measured CPU throughput on the reference machine (<see cref="CatalogModel.ReferenceChunksPerSecond"/>); 0 when not measured.</summary>
    public double ReferenceChunksPerSecond { get; init; }

    /// <summary>A catalog model (built-in, or installed from Hugging Face and resolved by <see cref="ModelCatalog.Find"/>).</summary>
    public static EmbeddingSpeedModel FromCatalog(CatalogModel model) => new()
    {
        Id = model.Id, Precision = EmbeddingPrecisions.Normalize(model.Variant.Length > 0 ? model.Variant : model.Files.FirstOrDefault()?.RemotePath),
        WeightBytes = model.Files.Where(f => !string.Equals(f.LocalName, ModelCatalog.TokenizerFileName, StringComparison.OrdinalIgnoreCase)).Sum(f => f.SizeBytes),
        Dimensions = model.Dimensions, ReferenceChunksPerSecond = model.ReferenceChunksPerSecond,
    };

    /// <summary>
    /// A model described by what is known about it (a Hugging Face search result or repository): its id, weights, file size, precision label
    /// ("int8", "fp16", a file name) and dimensions; anything may be unknown. Its speed is a rough estimate from the size.
    /// </summary>
    public static EmbeddingSpeedModel Describe(string id, long? parameters, long? bytes, string? precision, int? dimensions) => new()
    {
        Id = id, Precision = EmbeddingPrecisions.Normalize(precision), Parameters = parameters is > 0 ? parameters : null, WeightBytes = Math.Max(0, bytes ?? 0),
        Dimensions = Math.Max(0, dimensions ?? 0),
    };

    /// <summary>The catalog model of <paramref name="id"/>, or null.</summary>
    public static EmbeddingSpeedModel? Find(string id) => ModelCatalog.Find(id) is { } model ? FromCatalog(model) : null;
}

/// <summary>CPU instruction set classes, relative to the reference machine (AVX-512 with VNNI).</summary>
public static class CpuIsaClasses
{
    public const string Avx512 = "avx512";
    /// <summary>AVX2 with the AVX-VNNI dot products that int8 inference uses.</summary>
    public const string Avx2Vnni = "avx2-vnni";
    public const string Avx2 = "avx2";
    public const string Arm64 = "arm64";
    /// <summary>x64 without AVX2.</summary>
    public const string Baseline = "baseline";

    public static readonly IReadOnlyList<string> All = [Avx512, Avx2Vnni, Avx2, Arm64, Baseline];

    /// <summary>The class of this process' CPU.</summary>
    public static string Detect()
    {
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64) return Arm64;
        if (System.Runtime.Intrinsics.X86.Avx512F.IsSupported) return Avx512;
        if (System.Runtime.Intrinsics.X86.Avx2.IsSupported) return AvxVnni.IsSupported ? Avx2Vnni : Avx2;
        return Baseline;
    }
}

/// <summary>The CPU side of this machine as the estimate uses it.</summary>
public sealed record EmbeddingSpeedMachine
{
    public int LogicalProcessors { get; init; } = Environment.ProcessorCount;
    /// <summary>Texts embedded concurrently on the CPU while indexing: the provider's workers within the indexing CPU budget.</summary>
    public int IndexingThreads { get; init; } = 1;
    /// <summary><see cref="CpuIsaClasses"/>.</summary>
    public string Isa { get; init; } = CpuIsaClasses.Avx2;

    /// <summary>This process: its workers, the current indexing CPU budget and the CPU's instruction sets.</summary>
    public static EmbeddingSpeedMachine Current() => new()
    {
        LogicalProcessors = Environment.ProcessorCount,
        IndexingThreads = Math.Max(1, Math.Min(OnnxEmbeddingProvider.DefaultParallelism, IndexingCpuBudget.MaxThreads)),
        Isa = CpuIsaClasses.Detect(),
    };
}

/// <summary>Throughput measured on this machine for one model on one device (from real indexing: passage calls of the local provider).</summary>
public sealed record EmbeddingSpeedMeasurement
{
    public required string Model { get; init; }
    /// <summary>"cpu" or "gpu:&lt;stable id&gt;".</summary>
    public required string Device { get; init; }
    /// <summary>CPU threads of the measured calls (the last ones); 0 on a GPU.</summary>
    public int Threads { get; init; }
    /// <summary>Embedded texts (recent calls weigh more: older sums are scaled down beyond a window).</summary>
    public double Chunks { get; init; }
    /// <summary>Wall time of those calls.</summary>
    public double Seconds { get; init; }
    public double Tokens { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }

    public double ChunksPerSecond => Seconds > 0 ? Chunks / Seconds : 0;
}

/// <summary>How much an indexing speed can be trusted. The UI never presents an estimate as a measurement.</summary>
public static class EmbeddingSpeedConfidence
{
    /// <summary>Measured on this machine with this model on this device (at least <see cref="EmbeddingSpeedEstimator.MinMeasuredChunks"/> chunks).</summary>
    public const string Measured = "measured";
    /// <summary>
    /// Estimated from similar hardware: a reference measurement of this model on the same kind of device (the CPU, or a GPU of the same vendor and
    /// kind), scaled to this machine, or a device calibrated by measurements of other models of the same precision here.
    /// </summary>
    public const string Estimated = "estimated";
    /// <summary>A rough estimate: from the model's size (no reference measurement) or from the class of a GPU nobody measured.</summary>
    public const string Rough = "rough";
}

/// <summary>The expected indexing speed of one model on one device of this machine.</summary>
public sealed record EmbeddingDeviceSpeed
{
    /// <summary>"cpu" or "gpu:&lt;stable id&gt;".</summary>
    public required string Device { get; init; }
    public EmbeddingGpu? Gpu { get; init; }
    /// <summary>CPU threads used while indexing (the CPU row).</summary>
    public int Threads { get; init; }
    /// <summary>The model can run on the device here; otherwise <see cref="Reason"/> says why and there is no speed.</summary>
    public bool Available { get; init; } = true;
    /// <summary><see cref="EmbeddingHardwareReasons"/> of a device that is not available.</summary>
    public string? Reason { get; init; }
    /// <summary><see cref="EmbeddingDeviceWarnings"/> of a device that works but is usually slower.</summary>
    public string? Warning { get; init; }
    /// <summary>The speed shown: the measurement when <see cref="Confidence"/> is <see cref="EmbeddingSpeedConfidence.Measured"/>, else the estimate.</summary>
    public double? ChunksPerSecond { get; init; }
    /// <summary>The estimate (also when measured, to compare expected and measured).</summary>
    public double? EstimatedChunksPerSecond { get; init; }
    /// <summary>Measured on this machine (also when too little to count as a measurement).</summary>
    public double? MeasuredChunksPerSecond { get; init; }
    public long MeasuredChunks { get; init; }
    public DateTimeOffset? MeasuredAt { get; init; }
    /// <summary><see cref="EmbeddingSpeedConfidence"/>; null for a device that is not available.</summary>
    public string? Confidence { get; init; }
    /// <summary>The confidence of <see cref="EstimatedChunksPerSecond"/> alone (estimated or rough), also when the speed shown is measured.</summary>
    public string? EstimateConfidence { get; init; }
    /// <summary>The estimate was corrected by what other models measured on this device here.</summary>
    public bool Calibrated { get; init; }
    /// <summary>Seconds to embed the typical project's chunks.</summary>
    public double? TypicalSeconds { get; init; }
    /// <summary>The fastest available device for the model here.</summary>
    public bool Fastest { get; init; }
}

/// <summary>The typical project the times refer to: the average indexed project of this installation, or an example size.</summary>
/// <param name="Chunks">Chunks of the typical project.</param>
/// <param name="Projects">Projects with chunks the average is taken over; 0: <paramref name="Chunks"/> is the example size.</param>
public sealed record EmbeddingTypicalProject(long Chunks, int Projects)
{
    /// <summary>The example size when no project has chunks yet.</summary>
    public const long ExampleChunks = 10_000;

    public static EmbeddingTypicalProject Example { get; } = new(ExampleChunks, 0);

    public bool IsExample => Projects == 0;

    /// <summary>The average of the projects' chunk counts (projects without chunks are ignored), else the example.</summary>
    public static EmbeddingTypicalProject Of(IEnumerable<long> projectChunks)
    {
        var counts = projectChunks.Where(c => c > 0).ToList();
        return counts.Count == 0 ? Example : new EmbeddingTypicalProject((long)Math.Round(counts.Average()), counts.Count);
    }
}

/// <summary>The expected indexing speed of one model on the CPU and every GPU of this machine, and the fastest device.</summary>
public sealed record EmbeddingModelSpeed
{
    public required string ModelId { get; init; }
    public string Precision { get; init; } = EmbeddingPrecisions.Fp32;
    public long TypicalChunks { get; init; }
    /// <summary>Projects the typical size is the average of; 0: an example size.</summary>
    public int TypicalProjects { get; init; }
    public IReadOnlyList<EmbeddingDeviceSpeed> Devices { get; init; } = [];
    /// <summary>The fastest available device ("cpu" or "gpu:&lt;id&gt;").</summary>
    public string? Fastest { get; init; }
    /// <summary>Why no GPU is listed at all (no DirectML in this build, not Windows, the configuration allows only the CPU, no GPU found).</summary>
    public string? GpuUnavailableReason { get; init; }
}

/// <summary>
/// Estimates the indexing speed (chunks per second) of a local embedding model on the CPU and on each GPU of this machine (pure; unit-tested).
/// </summary>
/// <remarks>
/// <para>
/// CPU: <c>reference × threads / 12 × isa</c>. The reference is the catalog's measured throughput of the model (24 logical processors, 12
/// workers, AVX-512); models without one get <c>65.9 × cpuPrecision / work</c>, scaled from multilingual-e5-small int8 (65.9 chunks/s,
/// 118 M weights) by <c>work = (weights / 118 M)^1.2</c> (the exponent fits the catalog's int8 and fp32 measurements within 10 %) and by the
/// precision (int8 1, q4 0.8, fp16 0.55, fp32 0.38: measured ratios on the reference CPU). <c>isa</c> is 1 for AVX-512, 0.9 for AVX2 with
/// VNNI, 0.7 (int8) or 0.85 for AVX2, 0.7 for ARM64 and 0.4 without AVX2.
/// </para>
/// <para>
/// GPU (DirectML): <c>400 × class × gpuPrecision / work</c>, anchored on multilingual-e5-small in fp16 on an RTX 5080 Laptop GPU (16 GB,
/// 320–470 chunks/s measured, class 1). <c>class</c> is the vendor (NVIDIA 1, AMD 0.7, Intel and others 0.5) times the memory (≥ 20 GB 1.3,
/// ≥ 15 GB 1, ≥ 11 GB 0.8, ≥ 7 GB 0.55, ≥ 3.5 GB 0.35, less 0.2) for discrete GPUs, and 0.082 (AMD; others 0.057) for integrated ones
/// (the Radeon 890M measured 12–13 chunks/s with int8). <c>gpuPrecision</c> is fp16 1, fp32 0.5, int8 0.38 (146–160 chunks/s measured on the
/// RTX 5080: DirectML dequantizes int8), q4 0.3. <c>work</c> of a catalog model comes from its CPU reference at the same precision.
/// </para>
/// <para>
/// Calibration: what other models measured on the same device here corrects the estimate by the geometric mean of measured / estimated
/// (limited to 0.25–4). A model measured here with at least <see cref="MinMeasuredChunks"/> chunks (on the CPU with the current thread
/// count) shows the measurement.
/// </para>
/// </remarks>
public static class EmbeddingSpeedEstimator
{
    /// <summary>Workers of the reference machine (24 logical processors, one worker per physical core).</summary>
    public const int ReferenceThreads = ModelCatalog.ReferenceProcessorCount / 2;
    /// <summary>multilingual-e5-small int8 on the reference CPU (the catalog's measurement).</summary>
    public const double ReferenceSmallInt8 = 65.9;
    /// <summary>Weights of multilingual-e5-small (embedding table included).</summary>
    public const double ReferenceSmallParameters = 118e6;
    /// <summary>How throughput falls with the weights (fitted to the catalog's measurements).</summary>
    public const double SizeExponent = 1.2;
    /// <summary>multilingual-e5-small fp16 on the reference GPU (RTX 5080 Laptop, DirectML; 320–470 measured).</summary>
    public const double ReferenceGpuSmallFp16 = 400;
    /// <summary>Chunks a measurement needs before it is shown as measured.</summary>
    public const long MinMeasuredChunks = 200;
    /// <summary>Limits of the calibration factor.</summary>
    public const double MinCalibration = 0.25, MaxCalibration = 4;

    /// <summary>
    /// Model and device classes measured on the reference machine (the owner's laptop) besides the catalog's CPU references: these estimates
    /// count as "estimated from similar hardware". e5 fp16 on the CPU 25–32 chunks/s next to 50–55 for int8 under the same load; int8 on the
    /// RTX 5080 146–160 and fp16 320–470; int8 on the Radeon 890M 12–13 (fp16 reset that GPU).
    /// </summary>
    private static readonly HashSet<(string Model, string DeviceClass)> ReferenceMeasurements =
    [
        (ModelCatalog.Fp16ModelId, "cpu"),
        (ModelCatalog.DefaultModelId, "gpu-nvidia-discrete"),
        (ModelCatalog.Fp16ModelId, "gpu-nvidia-discrete"),
        (ModelCatalog.DefaultModelId, "gpu-amd-integrated"),
    ];

    public static double CpuPrecisionFactor(string precision) => precision switch
    {
        EmbeddingPrecisions.Int8 => 1.0,
        EmbeddingPrecisions.Q4 => 0.8,
        EmbeddingPrecisions.Fp16 => 0.55,
        _ => 0.38,
    };

    public static double GpuPrecisionFactor(string precision) => precision switch
    {
        EmbeddingPrecisions.Fp16 => 1.0,
        EmbeddingPrecisions.Int8 => 0.38,
        EmbeddingPrecisions.Q4 => 0.3,
        _ => 0.5,
    };

    /// <summary>The CPU's instruction sets relative to the reference machine (AVX-512 with VNNI).</summary>
    public static double IsaFactor(string isa, string precision) => isa switch
    {
        CpuIsaClasses.Avx512 => 1.0,
        CpuIsaClasses.Avx2Vnni => 0.9,
        CpuIsaClasses.Avx2 => precision == EmbeddingPrecisions.Int8 ? 0.7 : 0.85,
        CpuIsaClasses.Arm64 => 0.7,
        _ => 0.4,
    };

    /// <summary>The model's weights: known, else from the file size and precision, else from the dimensions (384 → 118 M … 1024 → 570 M).</summary>
    public static double Parameters(EmbeddingSpeedModel model)
    {
        if (model.Parameters is > 0 and var parameters) return parameters;
        if (model.WeightBytes > 0) return model.WeightBytes / EmbeddingPrecisions.BytesPerWeight(model.Precision);
        return model.Dimensions switch
        {
            <= 0 => ReferenceSmallParameters,
            <= 384 => 118e6,
            <= 768 => 300e6,
            <= 1024 => 570e6,
            _ => 1.5e9,
        };
    }

    /// <summary>
    /// The work per chunk relative to multilingual-e5-small at the same precision: from the catalog's CPU reference when there is one,
    /// else <c>(weights / 118 M)^1.2</c>.
    /// </summary>
    public static double Work(EmbeddingSpeedModel model) =>
        model.ReferenceChunksPerSecond > 0
            ? ReferenceSmallInt8 * CpuPrecisionFactor(model.Precision) / model.ReferenceChunksPerSecond
            : Math.Max(0.05, Math.Pow(Parameters(model) / ReferenceSmallParameters, SizeExponent));

    /// <summary>Chunks per second on the reference CPU (12 workers, AVX-512).</summary>
    public static double ReferenceCpu(EmbeddingSpeedModel model) =>
        model.ReferenceChunksPerSecond > 0 ? model.ReferenceChunksPerSecond : ReferenceSmallInt8 * CpuPrecisionFactor(model.Precision) / Work(model);

    /// <summary>The uncalibrated CPU estimate with <paramref name="threads"/> indexing threads.</summary>
    public static double Cpu(EmbeddingSpeedModel model, int threads, string isa) =>
        ReferenceCpu(model) * Math.Max(1, threads) / ReferenceThreads * IsaFactor(isa, model.Precision);

    /// <summary>The GPU's speed relative to the reference GPU (RTX 5080 Laptop, 16 GB) from its vendor, kind and memory.</summary>
    public static double GpuClass(EmbeddingGpu gpu)
    {
        var vendor = EmbeddingHardwareUsage.Device(gpu).Split('-')[1];
        if (!gpu.DiscreteLike) return 0.082 * (vendor == "amd" ? 1.0 : 0.7);
        var vendorFactor = vendor switch
        {
            "nvidia" => 1.0,
            "amd" => 0.7,
            _ => 0.5,
        };
        var gb = gpu.DedicatedMemoryBytes / (double)(1L << 30);
        var memory = gb switch
        {
            >= 20 => 1.3,
            >= 15 => 1.0,
            >= 11 => 0.8,
            >= 7 => 0.55,
            >= 3.5 => 0.35,
            _ => 0.2,
        };
        return vendorFactor * memory;
    }

    /// <summary>The uncalibrated GPU estimate.</summary>
    public static double Gpu(EmbeddingSpeedModel model, EmbeddingGpu gpu) =>
        ReferenceGpuSmallFp16 * GpuClass(gpu) * GpuPrecisionFactor(model.Precision) / Work(model);

    /// <summary>The device key of a GPU ("gpu:&lt;stable id&gt;") or the CPU ("cpu").</summary>
    public static string DeviceKey(EmbeddingGpu? gpu) => gpu is null ? EmbeddingDeviceChoices.Cpu : EmbeddingDeviceChoices.Gpu(gpu);

    /// <summary>A reference measurement of this model exists for this kind of device ("cpu", "gpu-nvidia-discrete", …).</summary>
    public static bool HasReference(EmbeddingSpeedModel model, EmbeddingGpu? gpu) =>
        gpu is null ? model.ReferenceChunksPerSecond > 0 || ReferenceMeasurements.Contains((model.Id, "cpu"))
            : ReferenceMeasurements.Contains((model.Id, EmbeddingHardwareUsage.Device(gpu)));

    /// <summary>
    /// The calibration of a device from the models measured on it here (geometric mean of measured / estimated, limited), or null without one.
    /// <paramref name="samePrecision"/> tells whether one of them has the precision of <paramref name="precision"/>.
    /// </summary>
    public static double? Calibration(string device, EmbeddingGpu? gpu, EmbeddingSpeedMachine machine, IEnumerable<EmbeddingSpeedMeasurement> measurements,
        Func<string, EmbeddingSpeedModel?> models, string? excludeModel, string precision, out bool samePrecision)
    {
        samePrecision = false;
        double sum = 0;
        var count = 0;
        foreach (var m in measurements)
        {
            if (m.Device != device || m.Chunks < MinMeasuredChunks || m.Seconds <= 0 || m.Model == excludeModel) continue;
            if (models(m.Model) is not { } measured) continue;
            var expected = gpu is null ? Cpu(measured, m.Threads > 0 ? m.Threads : machine.IndexingThreads, machine.Isa) : Gpu(measured, gpu);
            if (expected <= 0) continue;
            sum += Math.Log(m.ChunksPerSecond / expected);
            count++;
            if (measured.Precision == precision) samePrecision = true;
        }
        return count == 0 ? null : Math.Clamp(Math.Exp(sum / count), MinCalibration, MaxCalibration);
    }

    /// <summary>
    /// The expected speed of <paramref name="model"/> on the CPU and on every GPU of <paramref name="environment"/>: GPUs that cannot run it
    /// here are listed as not available with the reason (the hardware gating of <see cref="EmbeddingHardwareResolver.Options"/>, with the
    /// described size and precision of a model outside the catalog); the others with their speed, confidence and time for the typical project.
    /// </summary>
    /// <param name="models">Resolves the models of <paramref name="measurements"/> (calibration); null resolves catalog models.</param>
    public static EmbeddingModelSpeed Estimate(EmbeddingSpeedModel model, EmbeddingHardwareEnvironment environment, EmbeddingSpeedMachine machine,
        IReadOnlyList<EmbeddingSpeedMeasurement> measurements, EmbeddingTypicalProject typical, Func<string, EmbeddingSpeedModel?>? models = null)
    {
        models ??= EmbeddingSpeedModel.Find;
        var rows = new List<EmbeddingDeviceSpeed> { Row(model, null, machine, measurements, models, typical, null) };
        // A model outside the catalog (a Hugging Face export before its download): the gating uses its described size and precision, like the
        // compatibility check of the hardware (fp16 is made for the GPU).
        var traits = ModelCatalog.Find(model.Id) is not null ? null
            : new EmbeddingModelTraits(model.Precision == EmbeddingPrecisions.Fp16, model.WeightBytes, model.Precision);
        foreach (var option in EmbeddingHardwareResolver.Options(environment, model.Id, traits).Where(o => o.Gpu is not null))
        {
            var gpu = option.Gpu!;
            var reason = option.Enabled ? null : option.Reason;
            rows.Add(reason is null
                ? Row(model, gpu, machine, measurements, models, typical, option.Warning)
                : new EmbeddingDeviceSpeed { Device = EmbeddingDeviceChoices.Gpu(gpu), Gpu = gpu, Available = false, Reason = reason });
        }
        var fastest = rows.Where(r => r.Available && r.ChunksPerSecond > 0).OrderByDescending(r => r.ChunksPerSecond).FirstOrDefault();
        if (fastest is not null) rows = rows.Select(r => ReferenceEquals(r, fastest) ? r with { Fastest = true } : r).ToList();
        return new EmbeddingModelSpeed
        {
            ModelId = model.Id, Precision = model.Precision, TypicalChunks = typical.Chunks, TypicalProjects = typical.Projects, Devices = rows,
            Fastest = fastest?.Device, GpuUnavailableReason = GpuUnavailableReason(environment),
        };
    }

    /// <summary>Why no GPU can be used at all, or null.</summary>
    public static string? GpuUnavailableReason(EmbeddingHardwareEnvironment environment) =>
        environment.GpuUnsupported ?? (environment.Configured == Configuration.EmbeddingAcceleration.Cpu ? EmbeddingHardwareReasons.ConfigurationCpu
            : environment.Gpus.Count == 0 ? EmbeddingHardwareReasons.NoDevice : null);

    private static EmbeddingDeviceSpeed Row(EmbeddingSpeedModel model, EmbeddingGpu? gpu, EmbeddingSpeedMachine machine, IReadOnlyList<EmbeddingSpeedMeasurement> measurements,
        Func<string, EmbeddingSpeedModel?> models, EmbeddingTypicalProject typical, string? warning)
    {
        var device = DeviceKey(gpu);
        var own = measurements.FirstOrDefault(m => m.Device == device && string.Equals(m.Model, model.Id, StringComparison.OrdinalIgnoreCase) && m.Seconds > 0);
        // A CPU measurement with another thread count (the indexing CPU budget changed) corrects the estimate instead of being shown.
        var ownCounts = own is not null && own.Chunks >= MinMeasuredChunks && (gpu is not null || own.Threads == 0 || own.Threads == machine.IndexingThreads);
        var calibration = Calibration(device, gpu, machine, measurements, models, ownCounts ? model.Id : null, model.Precision, out var samePrecision);
        var estimate = (gpu is null ? Cpu(model, machine.IndexingThreads, machine.Isa) : Gpu(model, gpu)) * (calibration ?? 1);
        var estimateConfidence = HasReference(model, gpu) ? EmbeddingSpeedConfidence.Estimated
            // Calibrated by models of the same precision measured on this device: the remaining guess is the model's size relative to them.
            : calibration is not null && samePrecision && HasReference(model, null) ? EmbeddingSpeedConfidence.Estimated
            : EmbeddingSpeedConfidence.Rough;
        var confidence = ownCounts ? EmbeddingSpeedConfidence.Measured : estimateConfidence;
        var speed = ownCounts ? own!.ChunksPerSecond : estimate;
        return new EmbeddingDeviceSpeed
        {
            Device = device, Gpu = gpu, Threads = gpu is null ? machine.IndexingThreads : 0, Warning = warning,
            ChunksPerSecond = Round(speed), EstimatedChunksPerSecond = Round(estimate),
            MeasuredChunksPerSecond = own is null ? null : Round(own.ChunksPerSecond), MeasuredChunks = own is null ? 0 : (long)Math.Round(own.Chunks),
            MeasuredAt = own?.UpdatedAt, Confidence = confidence, EstimateConfidence = estimateConfidence, Calibrated = calibration is not null,
            TypicalSeconds = speed > 0 ? Math.Round(typical.Chunks / speed, 1) : null,
        };
    }

    /// <summary>Two significant digits are all an estimate has (measurements keep one decimal).</summary>
    private static double Round(double value) => value >= 10 ? Math.Round(value) : Math.Round(value, 1);
}
