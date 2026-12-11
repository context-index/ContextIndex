// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.Shared.Embeddings;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The expected indexing speed in the UI: one row per device with its speed and the time for the typical project, estimates marked "≈" with
/// their confidence and never shown as measured, the fastest device, devices that cannot run the model with the reason instead of a speed,
/// and the hardware tab's expected vs measured speed of every local profile with the faster device; in every language.
/// </summary>
public sealed class EmbeddingSpeedUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    private static readonly EmbeddingGpu Rtx = new()
    {
        StableId = "uuid:b2", Name = "NVIDIA GeForce RTX 5080 Laptop GPU", AdapterIndex = 0, VulkanIndex = 1, Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE,
        DedicatedMemoryBytes = 16L << 30,
    };

    private static readonly EmbeddingGpu Igpu = new()
    {
        StableId = "uuid:a1", Name = "AMD Radeon(TM) 890M Graphics", AdapterIndex = 1, VulkanIndex = 0, Kind = GpuDeviceKind.Integrated, VendorId = 0x1002,
        DedicatedMemoryBytes = 512L << 20, SharedMemoryBytes = 16L << 30,
    };

    private static readonly EmbeddingGpu Tiny = new()
    {
        StableId = "name:tiny", Name = "NVIDIA Tiny", AdapterIndex = 2, Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DedicatedMemoryBytes = 256L << 20,
    };

    private static readonly EmbeddingSpeedMachine Reference = new() { LogicalProcessors = 24, IndexingThreads = 12, Isa = CpuIsaClasses.Avx512 };

    private static EmbeddingHardwareEnvironment Machine(EmbeddingAcceleration configured = EmbeddingAcceleration.Auto, string? unsupported = null) => new()
    {
        Configured = configured, GpuUnsupported = unsupported, Gpus = unsupported is null ? [Rtx, Igpu, Tiny] : [], CpuThreads = 12,
    };

    private static EmbeddingModelSpeed Speed(string model, IReadOnlyList<EmbeddingSpeedMeasurement>? measured = null, EmbeddingHardwareEnvironment? machine = null,
        EmbeddingTypicalProject? typical = null) =>
        EmbeddingSpeedEstimator.Estimate(EmbeddingSpeedModel.Find(model)!, machine ?? Machine(), Reference, measured ?? [], typical ?? EmbeddingTypicalProject.Example);

    public EmbeddingSpeedUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    /// <summary>A catalog card: one line with the fastest device, its speed, the time and the confidence; every device behind "Show all devices".</summary>
    [Fact]
    public void The_summary_is_one_line_with_the_fastest_device_and_the_list_is_behind_show_all()
    {
        var cut = context.Render<EmbeddingSpeedBlock>(p => p.Add(s => s.Speed, Speed(ModelCatalog.Fp16ModelId)).Add(s => s.Summary, true));
        var line = One(cut, "[data-testid=model-speed-summary]");
        Assert.Equal("gpu:uuid:b2", line.GetAttribute("data-device"));
        Assert.Contains("Fastest here: GPU 0: RTX 5080", line.TextContent, StringComparison.Ordinal);
        Assert.Matches("^≈ [0-9,]+ chunks/s · .+ for a typical project$", One(cut, "[data-testid=model-speed-summary-value]").TextContent.Trim());
        Assert.False(string.IsNullOrWhiteSpace(One(cut, "[data-testid=model-speed-summary-confidence]").TextContent));
        var all = One(cut, "[data-testid=model-speed-all]");
        Assert.False(all.HasAttribute("open"));
        Assert.Contains("Show all devices", One(cut, "[data-testid=model-speed-all-summary]").TextContent, StringComparison.Ordinal);
        Assert.Equal(4, all.QuerySelectorAll("[data-testid=model-speed-device]").Length);
        // In the list the badges follow the value in their own element (they wrap below it, never over it).
        var row = all.QuerySelector("[data-testid=model-speed-device][data-available=true]")!;
        Assert.NotNull(row.QuerySelector(".ci-esp-meta > .ci-esp-value"));
        Assert.NotNull(row.QuerySelector(".ci-esp-meta > .ci-esp-tags [data-testid=model-speed-confidence]"));
    }

    [Fact]
    public void A_model_shows_its_speed_on_every_device_with_confidence_and_the_fastest_device()
    {
        var cut = context.Render<EmbeddingSpeedBlock>(p => p.Add(s => s.Speed, Speed(ModelCatalog.Fp16ModelId)));
        var root = One(cut, "[data-testid=model-speed]");
        Assert.Equal("gpu:uuid:b2", root.GetAttribute("data-fastest"));
        Assert.Contains("Expected indexing speed", root.TextContent, StringComparison.Ordinal);
        Assert.Contains("Times for an example project of 10,000 chunks", One(cut, "[data-testid=model-speed-typical]").TextContent, StringComparison.Ordinal);

        var rows = All(cut, "[data-testid=model-speed-device]");
        Assert.Equal(["cpu", "gpu:uuid:b2", "gpu:uuid:a1", "gpu:name:tiny"], rows.Select(r => r.GetAttribute("data-device")));
        Assert.Contains("CPU (12 threads)", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("GPU 0: RTX 5080", rows[1].TextContent, StringComparison.Ordinal);
        // Estimates carry "≈" and their confidence; none is shown as measured.
        Assert.StartsWith("≈ ", rows[1].QuerySelector("[data-testid=model-speed-value]")!.TextContent, StringComparison.Ordinal);
        Assert.EndsWith("chunks/s", rows[1].QuerySelector("[data-testid=model-speed-value]")!.TextContent, StringComparison.Ordinal);
        Assert.Equal("Estimated", rows[1].QuerySelector("[data-testid=model-speed-confidence]")!.TextContent.Trim());
        // fp16 never runs on the integrated GPU (GPU resets): the reason instead of a speed.
        Assert.Equal(("false", EmbeddingHardwareReasons.IntegratedFp16), (rows[2].GetAttribute("data-available"), rows[2].GetAttribute("data-reason")));
        Assert.DoesNotContain("Measured here", root.TextContent, StringComparison.Ordinal);
        Assert.Contains("Not measured here yet", rows[1].QuerySelector("[data-testid=model-speed-confidence]")!.GetAttribute("title"), StringComparison.Ordinal);
        Assert.Equal("true", rows[1].GetAttribute("data-fastest"));
        Assert.Single(All(cut, "[data-testid=model-speed-fastest]"));
        Assert.NotNull(rows[1].QuerySelector("[data-testid=model-speed-fastest]"));
        Assert.NotEqual("–", rows[0].QuerySelector("[data-testid=model-speed-time]")!.TextContent.Trim());

        // The tiny GPU has too little memory: the reason instead of a speed.
        Assert.Equal(("false", EmbeddingHardwareReasons.GpuMemory), (rows[3].GetAttribute("data-available"), rows[3].GetAttribute("data-reason")));
        Assert.Contains("not available: Not enough GPU memory for this model.", rows[3].TextContent, StringComparison.Ordinal);
        Assert.Null(rows[3].QuerySelector("[data-testid=model-speed-value]"));
    }

    [Fact]
    public void A_speed_measured_here_is_shown_as_measured_without_the_approximation_sign()
    {
        var measured = new EmbeddingSpeedMeasurement { Model = ModelCatalog.DefaultModelId, Device = "cpu", Threads = 12, Chunks = 1_000, Seconds = 20 };
        var cut = context.Render<EmbeddingSpeedBlock>(p => p.Add(s => s.Speed, Speed(ModelCatalog.DefaultModelId, [measured], typical: new EmbeddingTypicalProject(12_000, 3))));
        var cpu = One(cut, "[data-testid=model-speed-device][data-device=cpu]");
        Assert.Equal(EmbeddingSpeedConfidence.Measured, cpu.GetAttribute("data-confidence"));
        Assert.Equal("50 chunks/s", cpu.QuerySelector("[data-testid=model-speed-value]")!.TextContent.Trim());
        Assert.Equal("Measured here", cpu.QuerySelector("[data-testid=model-speed-confidence]")!.TextContent.Trim());
        Assert.Contains("1,000 chunks", cpu.QuerySelector("[data-testid=model-speed-confidence]")!.GetAttribute("title"), StringComparison.Ordinal);
        Assert.Equal("4m 00s", cpu.QuerySelector("[data-testid=model-speed-time]")!.TextContent.Trim());
        Assert.Contains("the average of 3 indexed projects here", One(cut, "[data-testid=model-speed-typical]").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(EmbeddingHardwareReasons.NoDirectMl, "Not available in this build (no DirectML).")]
    [InlineData(EmbeddingHardwareReasons.UnsupportedOs, "GPU embeddings require Windows with DirectML, Apple Silicon with CoreML, or Linux with Vulkan.")]
    public void Without_gpu_support_the_cpu_is_the_only_speed_and_the_gpu_says_why(string unsupported, string reason)
    {
        var cut = context.Render<EmbeddingSpeedBlock>(p => p.Add(s => s.Speed, Speed(ModelCatalog.Fp16ModelId, machine: Machine(unsupported: unsupported))));
        Assert.Single(All(cut, "[data-testid=model-speed-device]"));
        Assert.Empty(All(cut, "[data-testid=model-speed-fastest]"));
        var none = One(cut, "[data-testid=model-speed-no-gpu]");
        Assert.Equal(unsupported, none.GetAttribute("data-reason"));
        Assert.Contains(reason, none.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_hardware_tab_shows_expected_and_measured_speed_per_profile_and_a_faster_device()
    {
        var measured = new EmbeddingSpeedMeasurement { Model = ModelCatalog.DefaultModelId, Device = "cpu", Threads = 12, Chunks = 1_500, Seconds = 30 };
        var e5 = Speed(ModelCatalog.DefaultModelId, [measured]);
        var fp16 = Speed(ModelCatalog.Fp16ModelId);
        var overview = new EmbeddingSpeedOverview
        {
            TypicalChunks = EmbeddingTypicalProject.ExampleChunks, CpuThreads = 12, LogicalProcessors = 24, CpuIsa = CpuIsaClasses.Avx512, Models = [e5, fp16],
            Profiles =
            [
                new EmbeddingProfileSpeed { ProfileId = "default", DisplayName = "Default", Model = ModelCatalog.DefaultModelId, Device = "cpu", Planned = e5.Devices[0], Speed = e5 },
                // The fp16 profile was put on the CPU: the RTX 5080 would be faster.
                new EmbeddingProfileSpeed { ProfileId = "fp16", DisplayName = "fp16", Model = ModelCatalog.Fp16ModelId, Device = "cpu", Planned = fp16.Devices[0], Speed = fp16 },
            ],
        };
        var cut = context.Render<EmbeddingProfileSpeeds>(p => p.Add(s => s.Overview, overview));
        var rows = All(cut, "[data-testid=embedding-speed-profiles] tbody tr");
        Assert.Equal(2, rows.Count);
        Assert.Equal("≈ 66 chunks/s", rows[0].QuerySelector("[data-testid=embedding-speed-expected] span span")!.TextContent.Trim());
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, rows[0].QuerySelector("[data-testid=embedding-speed-expected]")!.GetAttribute("data-confidence"));
        var measuredCell = rows[0].QuerySelector("[data-testid=embedding-speed-measured]")!;
        Assert.Equal("true", measuredCell.GetAttribute("data-measured"));
        Assert.Contains("50 chunks/s", measuredCell.TextContent, StringComparison.Ordinal);
        Assert.Contains("over 1,500 chunks", measuredCell.TextContent, StringComparison.Ordinal);
        // int8 on the RTX 5080 (146–160 measured on the reference machine) beats 50 chunks/s on this CPU.
        Assert.Equal("gpu:uuid:b2", rows[0].QuerySelector("[data-testid=embedding-speed-faster]")!.GetAttribute("data-device"));

        Assert.Contains("Not measured yet", rows[1].QuerySelector("[data-testid=embedding-speed-measured]")!.TextContent, StringComparison.Ordinal);
        var faster = rows[1].QuerySelector("[data-testid=embedding-speed-faster]")!;
        Assert.Equal("gpu:uuid:b2", faster.GetAttribute("data-device"));
        Assert.Contains("Faster on GPU 0: RTX 5080: ≈", faster.TextContent, StringComparison.Ordinal);
        Assert.Contains("Times for an example project of 10,000 chunks", One(cut, "[data-testid=embedding-speed-typical-note]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_hardware_panel_shows_the_speed_section_when_the_speeds_are_loaded()
    {
        var machine = Machine();
        var e5 = Speed(ModelCatalog.DefaultModelId);
        var hardware = new EmbeddingHardwareOverview
        {
            Gpus = machine.Gpus, CpuThreads = 12, GpuSelectable = true, DefaultOptions = EmbeddingHardwareResolver.Options(machine, null),
        };
        var without = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, hardware));
        Assert.Empty(All(without, "[data-testid=embedding-speed-profiles]"));
        var with = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, hardware).Add(s => s.Speeds, new EmbeddingSpeedOverview
        {
            TypicalChunks = 500, TypicalProjects = 1, CpuThreads = 12, Models = [e5],
            Profiles = [new EmbeddingProfileSpeed { ProfileId = "default", DisplayName = "Default", Model = e5.ModelId, Planned = e5.Devices[0], Speed = e5 }],
        }));
        Assert.Single(All(with, "[data-testid=embedding-speed-row]"));
        Assert.Contains("the average of 1 indexed project here", One(with, "[data-testid=embedding-speed-typical-note]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_compact_line_of_a_search_result_shows_the_fastest_device_as_a_rough_estimate()
    {
        var model = EmbeddingSpeedModel.Describe("BAAI/bge-small-en-v1.5", 33_400_000, null, "fp16", 384);
        var speed = EmbeddingSpeedEstimator.Estimate(model, Machine(), Reference, [], EmbeddingTypicalProject.Example);
        var cut = context.Render<EmbeddingSpeedBlock>(p => p.Add(s => s.Speed, speed).Add(s => s.Compact, true).Add(s => s.TestId, "hf-emb-hit-speed"));
        var line = One(cut, "[data-testid=hf-emb-hit-speed]");
        Assert.Equal("true", line.GetAttribute("data-compact"));
        var device = Assert.Single(All(cut, "[data-testid=model-speed-device]"));
        Assert.Equal(("gpu:uuid:b2", EmbeddingSpeedConfidence.Rough), (device.GetAttribute("data-device"), device.GetAttribute("data-confidence")));
        Assert.Matches("^≈ [0-9,]+ chunks/s on GPU 0: RTX 5080$", line.QuerySelector("[data-testid=model-speed-value]")!.TextContent.Trim());
        Assert.Equal("Rough estimate", line.QuerySelector("[data-testid=model-speed-confidence]")!.TextContent.Trim());
        Assert.Empty(All(cut, "[data-testid=model-speed-unavailable]"));
    }

    [Fact]
    public void A_hugging_face_hit_shows_no_speed_without_the_speed_service()
    {
        var hit = new HfEmbeddingHit("BAAI/bge-small-en-v1.5", 10, 1, "mit", false, null, "feature-extraction")
        {
            Parameters = 33_400_000, OnnxFiles = [new("onnx/model.onnx", "fp32", null, true)],
        };
        var cut = context.Render<HfEmbeddingHitCard>(p => p.Add(c => c.Hit, hit));
        Assert.Empty(All(cut, "[data-testid=hf-emb-hit-speed]"));
    }

    [Theory]
    [InlineData("de", "Erwartete Indexierungsgeschwindigkeit", "Chunks/s", "Geschätzt")]
    [InlineData("fr", "Vitesse d'indexation attendue", "fragments/s", "Estimée")]
    [InlineData("it", "Velocità di indicizzazione prevista", "chunk/s", "Stimata")]
    [InlineData("es", "Velocidad de indexación prevista", "fragmentos/s", "Estimada")]
    [InlineData("pt", "Velocidade de indexação prevista", "fragmentos/s", "Estimada")]
    [InlineData("el", "Αναμενόμενη ταχύτητα ευρετηρίασης", "τμήματα/s", "Εκτίμηση")]
    [InlineData("tr", "Beklenen dizinleme hızı", "parça/s", "Tahmini")]
    [InlineData("ar", "سرعة الفهرسة المتوقعة", "مقطع/ث", "مقدَّرة")]
    public void The_speed_block_is_translated(string culture, string title, string unit, string estimated)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var cut = context.Render<EmbeddingSpeedBlock>(p => p.Add(s => s.Speed, Speed(ModelCatalog.DefaultModelId, typical: new EmbeddingTypicalProject(2_000, 2))));
        var text = One(cut, "[data-testid=model-speed]").TextContent;
        Assert.Contains(title, text, StringComparison.Ordinal);
        Assert.Contains(unit, text, StringComparison.Ordinal);
        Assert.Contains(estimated, text, StringComparison.Ordinal);
        Assert.DoesNotContain("EmbSpeed", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("{1", text, StringComparison.Ordinal);
        if (culture == "de") Assert.DoesNotContain("ß", cut.Markup, StringComparison.Ordinal);
    }
}
