// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Web.Components.Shared.Chat;
using ContextIndex.Web.Components.Shared.Embeddings;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The embedding hardware UI: the gated device choice (options that cannot work are disabled with the reason, warnings for options that are
/// usually slower, following the default, a stored GPU that is missing), the hardware tab (why no GPU can be used, the GPUs in DirectML order
/// with their chat device, every profile's choice, plan and current device, server profiles), where a catalog model can run before its
/// download, and the chat model's device choice while GPU acceleration is off.
/// </summary>
public sealed class EmbeddingHardwareUiTests : IAsyncDisposable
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
        StableId = "name:10de:1234:tiny", Name = "NVIDIA Tiny", AdapterIndex = 2, Kind = GpuDeviceKind.Discrete, DedicatedMemoryBytes = 256L << 20,
    };

    private static EmbeddingHardwareEnvironment Machine(EmbeddingAcceleration configured = EmbeddingAcceleration.Auto, string? unsupported = null) => new()
    {
        Configured = configured, GpuUnsupported = unsupported, Gpus = unsupported is null ? [Rtx, Igpu, Tiny] : [], CpuThreads = 12,
    };

    public EmbeddingHardwareUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static EmbeddingHardwareOverview Overview(EmbeddingHardwareEnvironment machine, EmbeddingHardwareSettings? settings = null, EmbeddingExecution? running = null)
    {
        settings ??= new EmbeddingHardwareSettings();
        EmbeddingProfileHardware Local(string id, string model) => new()
        {
            ProfileId = id, DisplayName = id, Provider = "onnx", Model = model, Local = true, Enabled = true, Device = settings.For(id),
            Plan = EmbeddingHardwareResolver.Resolve(machine, settings, id, model), Options = EmbeddingHardwareResolver.Options(machine, model),
            Running = id == "e5" ? running : null,
        };
        return new EmbeddingHardwareOverview
        {
            Default = settings.Default, GpuSelectable = machine.GpuSelectable, DirectMlBuild = machine.GpuUnsupported is null, CpuThreads = 12,
            GpuUnavailableReason = machine.GpuUnsupported ?? (machine.Configured == EmbeddingAcceleration.Cpu ? EmbeddingHardwareReasons.ConfigurationCpu : null),
            Gpus = machine.Gpus, AutomaticGpu = machine.GpuSelectable ? machine.AutomaticGpu?.Name : null,
            DefaultOptions = EmbeddingHardwareResolver.Options(machine, null),
            Profiles =
            [
                Local("e5", ModelCatalog.DefaultModelId), Local("e5-fp16", ModelCatalog.Fp16ModelId),
                new EmbeddingProfileHardware { ProfileId = "ollama", DisplayName = "ollama", Provider = "ollama", Model = "bge-m3", Endpoint = "http://localhost:11434" },
            ],
        };
    }

    [Theory]
    [InlineData("calibrating", "en", "Calibrating")]
    [InlineData("inconclusive", "en", "Kept the default device")]
    [InlineData("gpu-faster", "en", "GPU faster (×2.3) Automatic placement compared RTX")]
    [InlineData("cpu-faster", "en", "CPU faster Automatic placement compared RTX")]
    [InlineData("gpu-faster", "ar", "معالج الرسومات أسرع (×2.3) قارن النظام")]
    [InlineData("cpu-faster", "en", "CPU faster")]
    [InlineData("inconclusive", "ar", "استمر استخدام الجهاز الافتراضي")]
    public void Hardware_shows_the_background_decision(string state, string language, string expected)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var completed = state.EndsWith("-faster", StringComparison.Ordinal);
        var calibration = new EmbeddingCalibration("RTX", 10, state == "cpu-faster" ? 8 : 23, completed) { State = state };
        var running = new EmbeddingExecution { Loaded = true, Calibration = calibration };
        var cut = this.context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, Overview(Machine(), running: running)));
        Assert.Contains(expected, One(cut, "[data-ui-id='admin.models.hardware-tab.calibration']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_device_choice_disables_what_cannot_work_with_the_reason_and_warns_where_it_is_slower()
    {
        string? changed = "unset";
        var cut = context.Render<EmbeddingDeviceSelect>(p => p
            .Add(s => s.Options, EmbeddingHardwareResolver.Options(Machine(), ModelCatalog.DefaultModelId)).Add(s => s.Value, EmbeddingDeviceChoices.Gpu(Igpu))
            .Add(s => s.Threads, 12).Add(s => s.InheritLabel, "Default: Automatic").Add(s => s.OnChange, v => changed = v));
        var options = cut.FindAll("option");
        Assert.Equal(["Default: Automatic", "Automatic (CPU (12 threads))", "CPU (12 threads)", "GPU 0: RTX 5080 · discrete · 16.0 GB",
                "GPU 1: Radeon 890M · integrated (shared memory) · 512.0 MB + 16.0 GB shared",
                "GPU 2: Tiny · discrete · 256.0 MB · Not enough GPU memory for this model."],
            options.Select(o => o.TextContent.Trim()));
        Assert.Equal([false, false, false, false, false, true], options.Select(o => o.HasAttribute("disabled")));
        // int8 on the integrated GPU: selectable, with the warning (also that fp16 models never run there).
        var warning = One(cut, "[data-testid=embedding-device-warning]").TextContent;
        Assert.Contains("usually slower than the CPU", warning, StringComparison.Ordinal);
        Assert.Contains("Half-precision (fp16) models never run on it", warning, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid=embedding-device-igpu-fp16]"));

        cut.Find("select").Change("");
        Assert.Null(changed);
        cut.Find("select").Change(EmbeddingDeviceChoices.Cpu);
        Assert.Equal(EmbeddingDeviceChoices.Cpu, changed);
    }

    [Theory]
    [InlineData(EmbeddingHardwareReasons.NoDirectMl, "Not available in this build (no DirectML).")]
    [InlineData(EmbeddingHardwareReasons.UnsupportedOs, "GPU embeddings require Windows with DirectML, Apple Silicon with CoreML, or Linux with Vulkan.")]
    [InlineData(EmbeddingHardwareReasons.DirectMlOutdated, "Needs DirectML 1.14.0 or newer (Windows 11 or the DirectML redistributable).")]
    public void Without_gpu_support_only_automatic_and_the_cpu_can_be_chosen(string unsupported, string reason)
    {
        var machine = Machine(unsupported: unsupported) with { Gpus = [Rtx] };
        var cut = context.Render<EmbeddingDeviceSelect>(p => p.Add(s => s.Options, EmbeddingHardwareResolver.Options(machine, ModelCatalog.Fp16ModelId))
            .Add(s => s.Value, EmbeddingDeviceChoices.Auto).Add(s => s.Threads, 4));
        var options = cut.FindAll("option");
        Assert.Equal([false, false, true], options.Select(o => o.HasAttribute("disabled")));
        Assert.EndsWith(reason, options[2].TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal("Automatic (CPU (4 threads))", options[0].TextContent.Trim());
    }

    /// <summary>
    /// fp16 on an integrated GPU is disabled, not only warned about: the option says "not for fp16" and the reason (GPU resets) is an (i) next
    /// to the select, never a paragraph under every profile.
    /// </summary>
    [Fact]
    public void Half_precision_models_cannot_be_put_on_an_integrated_gpu_and_the_choice_says_why()
    {
        var cut = context.Render<EmbeddingDeviceSelect>(p => p.Add(s => s.Options, EmbeddingHardwareResolver.Options(Machine(), ModelCatalog.Fp16ModelId))
            .Add(s => s.Value, EmbeddingDeviceChoices.Auto).Add(s => s.Threads, 12));
        var igpu = cut.FindAll("option").Single(o => o.GetAttribute("value") == EmbeddingDeviceChoices.Gpu(Igpu));
        Assert.True(igpu.HasAttribute("disabled"));
        Assert.EndsWith(" · not for fp16", igpu.TextContent.Trim(), StringComparison.Ordinal);
        var hint = One(cut, "[data-testid=embedding-device-igpu-fp16]");
        Assert.NotNull(hint.QuerySelector("button[popovertarget]"));
        Assert.Empty(cut.FindAll("p"));
        var note = hint.TextContent;
        Assert.Contains("Windows then resets the GPU", note, StringComparison.Ordinal);
        Assert.Contains("int8 models can still use an integrated GPU", note, StringComparison.Ordinal);
        Assert.False(cut.FindAll("option").Single(o => o.GetAttribute("value") == EmbeddingDeviceChoices.Gpu(Rtx)).HasAttribute("disabled"));
    }

    private Microsoft.Extensions.Localization.IStringLocalizer<SharedResource> Localizer() =>
        Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>>(context.Services);

    /// <summary>
    /// A CUDA-only machine (no Vulkan ICD, Docker's <c>compute,utility</c>) with the NVIDIA pack: the GPU is listed as served by the pack, the
    /// placement and the running model name the path ("CUDA by NVIDIA acceleration pack"), and the Vulkan driver hints are gone (nothing is
    /// missing for a GPU the pack serves).
    /// </summary>
    [Fact]
    public void A_GPU_an_acceleration_pack_serves_names_the_path_and_needs_no_Vulkan_hint()
    {
        var t4 = new EmbeddingGpu
        {
            StableId = "uuid:aaaa", Name = "Tesla T4", AdapterIndex = -1, Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DedicatedMemoryBytes = 15L << 30,
            Backend = EmbeddingGpuBackend.ExecutionProvider,
        };
        var machine = new EmbeddingHardwareEnvironment { Gpus = [t4], SystemGpus = [t4], CpuThreads = 12, Backend = EmbeddingGpuBackend.ExecutionProvider };
        var plan = EmbeddingHardwareResolver.Resolve(machine, new EmbeddingHardwareSettings(), "e5-fp16", ModelCatalog.Fp16ModelId) with
        {
            Provider = "cuda", ProviderPack = "NVIDIA acceleration",
        };
        Assert.Equal("CUDA by NVIDIA acceleration pack: Tesla T4", EmbeddingHardwareUi.Placement(Localizer(), plan, 12));
        var running = new EmbeddingExecution
        {
            Loaded = true, OnGpu = true, DeviceName = "Tesla T4", Backend = EmbeddingGpuBackend.ExecutionProvider, Provider = "cuda", ProviderPack = "NVIDIA acceleration",
            Status = "CUDA by NVIDIA acceleration pack (Tesla T4), 2 sessions",
        };
        Assert.Equal("CUDA by NVIDIA acceleration pack: Tesla T4", EmbeddingHardwareUi.Running(Localizer(), running));

        var overview = Overview(machine) with
        {
            NeedsVulkanDriver = true, NvidiaVulkanReason = "NVIDIA_DRIVER_CAPABILITIES does not include graphics.", DetectedGpus = [t4],
        };
        var cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, overview));
        var gpu = One(cut, "[data-testid=embedding-gpu]");
        Assert.Equal("ExecutionProvider", gpu.GetAttribute("data-backend"));
        Assert.Contains("Through an acceleration pack; needs no Vulkan driver", gpu.QuerySelector("[data-testid=embedding-gpu-pack]")!.TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-ui-id='admin.models.hardware-tab.vulkan-driver']"));

        // Without a GPU the pack serves the Vulkan hints stay.
        var without = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, Overview(Machine(unsupported: EmbeddingHardwareReasons.NoWebGpu))
            with { NeedsVulkanDriver = true, NvidiaVulkanReason = "NVIDIA_DRIVER_CAPABILITIES does not include graphics." }));
        Assert.NotEmpty(without.FindAll("[data-ui-id='admin.models.hardware-tab.vulkan-driver']"));
    }

    [Fact]
    public void A_GPU_only_the_NVIDIA_driver_lists_says_so_and_in_WSL_2_gives_the_WSL_2_reason_instead_of_a_Vulkan_driver_to_install()
    {
        var l4 = new EmbeddingGpu
        {
            StableId = "nvidia:aaaa", Name = "NVIDIA L4", AdapterIndex = -1, Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DedicatedMemoryBytes = 24L << 30, NvmlOnly = true,
        };
        var machine = new EmbeddingHardwareEnvironment { Gpus = [], SystemGpus = [l4], GpuUnsupported = EmbeddingHardwareReasons.NoWebGpu, GpuEnvironment = "wsl2" };
        var overview = Overview(machine) with
        {
            DetectedGpus = [l4], GpuEnvironment = "wsl2", NeedsVulkanDriver = false, NvidiaVulkanReason = NvidiaVulkanDiagnostic.Wsl2,
        };
        var cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, overview));
        var note = One(cut, "[data-testid=embedding-gpu-nvml-only]");
        Assert.Equal("wsl2", note.GetAttribute("data-environment"));
        Assert.Contains("found through the NVIDIA driver (NVML), not by Vulkan", note.TextContent, StringComparison.Ordinal);
        var reason = One(cut, "[data-ui-id='admin.models.hardware-tab.vulkan-driver.nvidia']").TextContent;
        Assert.Contains("through the Windows driver", reason, StringComparison.Ordinal);
        Assert.DoesNotContain("vulkaninfo", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("ubuntu-drivers", cut.Markup, StringComparison.Ordinal);

        // A GPU Vulkan lists too is no such GPU.
        var both = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, Overview(Machine())));
        Assert.Empty(both.FindAll("[data-testid=embedding-gpu-nvml-only]"));
    }

    [Fact]
    public void A_stored_gpu_that_is_not_detected_stays_visible()
    {
        var cut = context.Render<EmbeddingDeviceSelect>(p => p.Add(s => s.Options, EmbeddingHardwareResolver.Options(Machine(), ModelCatalog.Fp16ModelId))
            .Add(s => s.Value, "gpu:uuid:gone").Add(s => s.DeviceName, "NVIDIA RTX 4090").Add(s => s.Threads, 12));
        Assert.Equal("NVIDIA RTX 4090 (not detected)", cut.FindAll("option")[^1].TextContent.Trim());
    }

    [Fact]
    public void The_hardware_tab_lists_the_gpus_in_directml_order_and_every_profile_with_plan_and_current_device()
    {
        var running = new EmbeddingExecution { Loaded = true, Threads = 12, Status = "CPU (12 threads)", Reason = EmbeddingHardwareReasons.AutoCpu };
        var cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, Overview(Machine(), running: running)));
        Assert.Empty(cut.FindAll("[data-testid=embedding-hardware-unavailable]"));
        var gpus = cut.FindAll("[data-testid=embedding-gpu]");
        Assert.Equal(["0", "1", "2"], gpus.Select(g => g.GetAttribute("data-adapter")));
        Assert.Contains("DirectML adapter 0", gpus[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("chat device 1 (Vulkan)", gpus[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("not found by the chat runtime", gpus[2].TextContent, StringComparison.Ordinal);

        var planned = cut.FindAll("[data-testid=embedding-planned]");
        Assert.Equal(("cpu", EmbeddingHardwareReasons.AutoCpu), (planned[0].GetAttribute("data-device"), planned[0].GetAttribute("data-reason")));
        Assert.Equal("gpu", planned[1].GetAttribute("data-device"));
        Assert.Contains("GPU 0: RTX 5080", planned[1].TextContent, StringComparison.Ordinal);
        Assert.Single(cut.FindAll("[data-testid=embedding-running]"));
        Assert.Single(cut.FindAll("[data-testid=embedding-not-loaded]"));
        Assert.Contains("Runs on its server (http://localhost:11434)", One(cut, "[data-testid=embedding-hardware-server]").TextContent, StringComparison.Ordinal);
        // The default's select: the GPUs can be chosen (models that cannot use one run on the CPU).
        var defaults = One(cut, "[data-testid=embedding-default-device]").QuerySelectorAll("option");
        Assert.Equal("Automatic (compares RTX 5080 with CPU)", defaults[0].TextContent.Trim());
        Assert.All(defaults, o => Assert.False(o.HasAttribute("disabled")));
        Assert.All(cut.FindAll("[data-testid=embedding-profile-device] option:first-child"), o => Assert.Equal("Default: Automatic (compares RTX 5080 with CPU)", o.TextContent.Trim()));
    }

    [Theory]
    [InlineData(EmbeddingHardwareReasons.NoDirectMl, "This build embeds on the CPU only")]
    [InlineData(EmbeddingHardwareReasons.UnsupportedOs, "GPU embeddings require Windows with DirectML, Apple Silicon with CoreML, or Linux with Vulkan.")]
    [InlineData(EmbeddingHardwareReasons.DirectMlOutdated, "update to the current Windows 11 or install the DirectML redistributable below")]
    [InlineData(EmbeddingHardwareReasons.ConfigurationCpu, "ContextIndex:Embeddings:Acceleration = Cpu")]
    public void The_hardware_tab_says_honestly_why_no_gpu_can_be_used(string reason, string text)
    {
        var machine = reason == EmbeddingHardwareReasons.ConfigurationCpu ? Machine(EmbeddingAcceleration.Cpu) : Machine(unsupported: reason);
        var cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, Overview(machine)));
        var notice = One(cut, "[data-testid=embedding-hardware-unavailable]");
        Assert.Equal(reason, notice.GetAttribute("data-reason"));
        Assert.Contains(text, notice.TextContent, StringComparison.Ordinal);
        Assert.Equal("cpu", cut.FindAll("[data-testid=embedding-planned]")[1].GetAttribute("data-device"));
    }

    /// <summary>A build or system that cannot embed on a GPU still lists the machine's GPUs, each with the reason: never "No GPU detected".</summary>
    [Theory]
    [InlineData(EmbeddingHardwareReasons.NoDirectMl, "Embeddings: Not available in this build (no DirectML).")]
    [InlineData(EmbeddingHardwareReasons.UnsupportedOs, "Embeddings: GPU embeddings require Windows with DirectML, Apple Silicon with CoreML, or Linux with Vulkan.")]
    public void Gpus_this_build_cannot_use_are_listed_with_the_reason(string reason, string text)
    {
        var vulkanOnly = Rtx with { AdapterIndex = -1 };
        var overview = Overview(Machine(unsupported: reason)) with
        {
            DetectedGpus = reason == EmbeddingHardwareReasons.UnsupportedOs ? [vulkanOnly] : [Rtx, Igpu],
        };
        var cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, overview));
        Assert.Empty(cut.FindAll("[data-testid=embedding-gpu-none]"));
        var gpus = cut.FindAll("[data-testid=embedding-gpu]");
        Assert.Equal(reason == EmbeddingHardwareReasons.UnsupportedOs ? 1 : 2, gpus.Count);
        Assert.All(gpus, g => Assert.Equal("false", g.GetAttribute("data-usable")));
        Assert.All(cut.FindAll("[data-testid=embedding-gpu-unusable]"), u => Assert.Equal(text, u.TextContent.Trim()));
        Assert.Contains("RTX 5080", gpus[0].TextContent, StringComparison.Ordinal);
        if (reason == EmbeddingHardwareReasons.UnsupportedOs)
        {
            // No DirectML adapter on Linux: the chat runtime's device number only.
            Assert.DoesNotContain("DirectML adapter", gpus[0].TextContent, StringComparison.Ordinal);
            Assert.Contains("chat device 1 (Vulkan)", gpus[0].TextContent, StringComparison.Ordinal);
        }
        // Usable GPUs carry no such line.
        var usable = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, Overview(Machine()) with { DetectedGpus = [Rtx, Igpu, Tiny] }));
        Assert.Empty(usable.FindAll("[data-testid=embedding-gpu-unusable]"));
    }

    /// <summary>Load now and Unload are secondary: in the row's menu, Unload only for a loaded model.</summary>
    [Fact]
    public void Load_now_and_unload_are_in_the_row_menu_and_unload_needs_a_loaded_model()
    {
        var running = new EmbeddingExecution { Loaded = true, Threads = 12, Status = "CPU (12 threads)", Reason = EmbeddingHardwareReasons.AutoCpu };
        string? unloaded = null;
        var cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, Overview(Machine(), running: running))
            .Add(s => s.OnUnload, (string id) => unloaded = id));
        // No buttons in the row: both actions appear only in the opened menu.
        Assert.Empty(cut.FindAll("[data-testid=embedding-load-now]"));
        var menus = cut.FindAll("[data-testid=embedding-row-menu]");
        Assert.Equal(2, menus.Count);
        menus[0].Click();
        var unload = One(cut, "[data-testid=embedding-unload]");
        Assert.False(unload.HasAttribute("disabled"));
        unload.Click();
        Assert.Equal("e5", unloaded);
        cut.FindAll("[data-testid=embedding-row-menu]")[1].Click();
        Assert.True(One(cut, "[data-testid=embedding-unload]").HasAttribute("disabled"));
    }

    private static EmbeddingVectorSpaceInfo Space(EmbeddingVectorSpaceDecision? decision = null, EmbeddingGuardState? state = null) => new()
    {
        ModelKey = "onnx:embeddinggemma-300m-fp32@5090578d9565", ReferenceDevice = "gpu:" + Rtx.StableId, ReferenceDeviceName = Rtx.Name,
        Origin = EmbeddingVectorSpaceOrigins.Established, EstablishedAt = new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero),
        ModelName = "EmbeddingGemma 300M (fp32, 768 dimensions, GPU)", Precision = EmbeddingPrecisions.Fp32, ReferenceDriver = "32.0.15.6094",
        ReferenceRuntime = "1.23.0", ReferenceOs = "Microsoft Windows 10.0.26300", ReferenceMeasuredAt = new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero),
        LastCheck = new EmbeddingVectorCheck
        {
            At = new DateTimeOffset(2026, 11, 24, 8, 0, 0, TimeSpan.Zero), Device = "gpu:" + Rtx.StableId, DeviceName = Rtx.Name, MinCosine = 0.999987,
            Consistent = true, Trigger = EmbeddingVectorCheckTriggers.Reprobe, Change = EmbeddingProbeChanges.Driver,
        },
        NextSpotCheck = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), Policy = EmbeddingFallbackPolicies.Pause,
        Decision = decision, ReferenceMissingSince = decision is null ? null : new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero),
        HereDevice = EmbeddingDevices.Cpu, State = state,
        Devices = [new EmbeddingDeviceConsistencyInfo(EmbeddingDevices.Cpu, null, 0.9999996, 0.9999998, true, null, DateTimeOffset.UnixEpoch, null, "1.23.0")],
    };

    /// <summary>
    /// A profile's vector space shows its identity: the model and precision, the device that made the vectors with its driver, ONNX Runtime and
    /// operating system, the last check (re-probe after a driver change) and the next spot check, the threshold and the policy that apply, and every
    /// device compared with the space's vectors.
    /// </summary>
    [Fact]
    public void The_vector_space_shows_its_identity_the_checks_the_threshold_and_the_policy()
    {
        var cut = context.Render<EmbeddingVectorSpaceState>(p => p.Add(s => s.Space, Space()).Add(s => s.Threshold, 0.9999).Add(s => s.Model, "embeddinggemma-300m-fp32"));
        Assert.Contains("Vectors made on RTX 5080", One(cut, "[data-testid=embedding-vector-summary]").TextContent, StringComparison.Ordinal);
        Assert.Equal("true", One(cut, "[data-testid=embedding-vector-last-check]").GetAttribute("data-consistent"));
        Assert.Equal("fp32", One(cut, "[data-testid=embedding-vector-precision]").TextContent.Trim());
        Assert.Equal("32.0.15.6094", One(cut, "[data-testid=embedding-vector-driver]").TextContent.Trim());
        Assert.Equal("1.23.0", One(cut, "[data-testid=embedding-vector-runtime]").TextContent.Trim());
        Assert.Contains("Windows", One(cut, "[data-testid=embedding-vector-os]").TextContent, StringComparison.Ordinal);
        var check = One(cut, "[data-testid=embedding-vector-check]").TextContent;
        Assert.Contains("RTX 5080: the vectors match (minimum cosine 1.0000)", check, StringComparison.Ordinal);
        Assert.Contains("after a change (the GPU driver changed)", check, StringComparison.Ordinal);
        Assert.Equal("0.9999", One(cut, "[data-testid=embedding-vector-threshold]").TextContent.Trim());
        Assert.Equal(EmbeddingFallbackPolicies.Pause, One(cut, "[data-testid=embedding-vector-policy]").GetAttribute("data-policy"));
        Assert.Contains("Pause embedding", One(cut, "[data-testid=embedding-vector-policy]").TextContent, StringComparison.Ordinal);
        Assert.Contains("CPU: same vectors", One(cut, "[data-testid=embedding-vector-device]").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid=embedding-vector-decision]"));
    }

    /// <summary>A device gone for good: the decision with its three answers, reported to the page; a drifted device says what changed.</summary>
    [Fact]
    public void A_pending_decision_offers_re_embed_here_continue_and_mark_and_keep_waiting()
    {
        var decisions = new List<string>();
        var decision = new EmbeddingVectorSpaceDecision { Kind = EmbeddingVectorSpaceDecisionKinds.DeviceGone, Since = DateTimeOffset.UnixEpoch, Device = "gpu:" + Rtx.StableId };
        var cut = context.Render<EmbeddingVectorSpaceState>(p => p.Add(s => s.Space, Space(decision)).Add(s => s.DeviceGoneDays, 7)
            .Add(s => s.OnDecide, (string d) => decisions.Add(d)));
        var callout = One(cut, "[data-testid=embedding-vector-decision]");
        Assert.Equal(EmbeddingVectorSpaceDecisionKinds.DeviceGone, callout.GetAttribute("data-kind"));
        Assert.Contains("The device that made these vectors is not available on this machine", callout.TextContent, StringComparison.Ordinal);
        Assert.Contains("RTX 5080 made these vectors and has been missing since", callout.TextContent, StringComparison.Ordinal);
        Assert.Contains("the old vectors are kept for 30 days", callout.TextContent, StringComparison.Ordinal);
        Assert.Contains("asked again in 7 days", callout.TextContent, StringComparison.Ordinal);
        Assert.Equal("Re-embed here on CPU", One(cut, "[data-testid=embedding-decide-here]").TextContent.Trim());
        One(cut, "[data-testid=embedding-decide-here]").Click();
        One(cut, "[data-testid=embedding-decide-mark]").Click();
        One(cut, "[data-testid=embedding-decide-wait]").Click();
        Assert.Equal([EmbeddingVectorSpaceDecisions.ReEmbedHere, EmbeddingVectorSpaceDecisions.ContinueAndMark, EmbeddingVectorSpaceDecisions.KeepWaiting], decisions);

        var drifted = new EmbeddingGuardState
        {
            Action = EmbeddingGuardAction.Pause, Reason = EmbeddingGuardReasons.Drifted, Device = "gpu:" + Rtx.StableId, DeviceName = Rtx.Name,
            ReferenceDevice = "gpu:" + Rtx.StableId, Change = EmbeddingProbeChanges.Driver,
        };
        var paused = context.Render<EmbeddingVectorSpaceState>(p => p.Add(s => s.Space, Space(state: drifted)));
        Assert.Contains("RTX 5080 now produces other vectors than this vector space holds (the GPU driver changed)",
            One(paused, "[data-testid=embedding-vector-drifted]").TextContent, StringComparison.Ordinal);
    }

    /// <summary>
    /// The Vector consistency section: the spot check and the days a device may be missing, what is in use, when vectors are embedded again;
    /// "Check vectors now" in a loaded row's menu.
    /// </summary>
    [Fact]
    public void The_consistency_section_sets_the_checks_and_explains_when_vectors_are_embedded_again()
    {
        (int? Hours, int? Days)? changed = null;
        string? checkedProfile = null;
        var running = new EmbeddingExecution { Loaded = true, Threads = 12, Status = "CPU (12 threads)", Reason = EmbeddingHardwareReasons.AutoCpu };
        var overview = Overview(Machine(), running: running);
        overview = overview with
        {
            SpotCheckHours = 24, SpotCheckHoursOwn = 24, OnnxRuntime = "1.23.0",
            Profiles = [.. overview.Profiles.Select(p => p.ProfileId == "e5" ? p with { VectorSpace = Space() } : p)],
        };
        var cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, overview)
            .Add(s => s.OnVectorChecksChange, ((int? SpotCheckHours, int? DeviceGoneDays) v) => changed = v).Add(s => s.OnCheckSpace, (string id) => checkedProfile = id));
        Assert.Contains("every 24 hours", One(cut, "[data-testid=embedding-consistency]").TextContent, StringComparison.Ordinal);
        Assert.Contains("In use: ONNX Runtime 1.23.0 · threshold 0.999 · Pause embedding", One(cut, "[data-testid=embedding-consistency-now]").TextContent, StringComparison.Ordinal);
        var rules = One(cut, "[data-testid=embedding-when-reembed]").TextContent;
        Assert.Contains("is a new vector space: every chunk is embedded again", rules, StringComparison.Ordinal);
        Assert.Contains("nothing is embedded again while the vectors match", rules, StringComparison.Ordinal);
        Assert.Contains("never mixed", rules, StringComparison.Ordinal);
        One(cut, "[data-ui-id='admin.models.hardware-tab.vector-consistency.device-gone'] input, input[data-ui-id='admin.models.hardware-tab.vector-consistency.device-gone']").Change("3");
        Assert.Equal((24, 3), changed);
        cut.FindAll("[data-testid=embedding-row-menu]")[0].Click();
        One(cut, "[data-testid=embedding-check-space]").Click();
        Assert.Equal("e5", checkedProfile);
    }

    /// <summary>
    /// "Unload when idle": the own value (empty: the configured default as placeholder), what applies now, a change reported to the page (null for
    /// empty); a row says why its model is not loaded and when an idle loaded model will be unloaded.
    /// </summary>
    [Fact]
    public void A_loading_model_shows_loading_with_cancel_loading_and_cancelling_until_its_sessions_are_released()
    {
        var overview = Overview(Machine());
        var loading = overview with
        {
            Profiles = [overview.Profiles[0] with { LoadingSince = DateTimeOffset.UtcNow }, overview.Profiles[1], overview.Profiles[2]],
        };
        var cancelled = new List<string>();
        var cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, loading).Add(s => s.OnCancelLoad, (string id) => cancelled.Add(id)));
        var row = One(cut, "[data-testid=embedding-loading]");
        Assert.Contains("Loading…", row.TextContent, StringComparison.Ordinal);
        var button = One(cut, "[data-testid=embedding-cancel-load]");
        Assert.Equal(("Cancel loading", "admin.models.hardware-tab.profiles.cancel-load", "Cancel loading e5"),
            (button.TextContent.Trim(), button.GetAttribute("data-ui-id"), button.GetAttribute("aria-label")));
        button.Click();
        Assert.Equal(["e5"], cancelled);
        // Only the loading profile; the other one is not loaded.
        Assert.Single(All(cut, "[data-testid=embedding-loading]"));

        // "Load now" on this page shows the load before the overview is refreshed; a cancel asked for here shows "Cancelling…".
        cut.Render(p => p.Add(s => s.Overview, overview).Add(s => s.LoadingNow, new HashSet<string> { "e5-fp16" }).Add(s => s.CancellingLoads, new HashSet<string> { "e5-fp16" }));
        var cancelling = One(cut, "[data-testid=embedding-loading]");
        Assert.Equal("true", cancelling.GetAttribute("data-cancelling"));
        Assert.Equal("Cancelling…", One(cut, "[data-testid=embedding-cancel-load]").TextContent.Trim());
        Assert.True(One(cut, "[data-testid=embedding-cancel-load]").HasAttribute("disabled"));

        // The cancelled load has not returned yet (the provider says so), then it has: not loaded.
        cut.Render(p => p.Add(s => s.LoadingNow, new HashSet<string>()).Add(s => s.CancellingLoads, new HashSet<string>())
            .Add(s => s.Overview, overview with { Profiles = [overview.Profiles[0] with { LoadCancelling = true }, overview.Profiles[1], overview.Profiles[2]] }));
        Assert.Contains("the memory is released when ONNX Runtime", One(cut, "[data-testid=embedding-loading]").TextContent, StringComparison.Ordinal);
        cut.Render(p => p.Add(s => s.Overview, overview));
        Assert.Empty(All(cut, "[data-testid=embedding-loading]"));
        Assert.Equal(2, All(cut, "[data-testid=embedding-not-loaded]").Count);
    }

    [Fact]
    public void The_idle_time_can_be_set_and_the_rows_say_why_a_model_is_not_loaded_and_when_it_will_be_unloaded()
    {
        var at = new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
        var running = new EmbeddingExecution { Loaded = true, Threads = 12, Status = "CPU (12 threads)", Reason = EmbeddingHardwareReasons.AutoCpu };
        var overview = Overview(Machine(), running: running) with { IdleUnloadMinutes = 15, IdleUnloadConfigured = 15, ShareGpuWithChat = true };
        overview = overview with
        {
            Profiles =
            [
                overview.Profiles[0] with { UnloadsAt = at + TimeSpan.FromMinutes(12) },
                overview.Profiles[1] with
                {
                    LastUnload = new EmbeddingUnloadInfo { Kind = EmbeddingUnloadKinds.GpuForChat, At = at, ForModel = "local:qwen3-14b", DeviceName = Rtx.Name },
                },
                overview.Profiles[2],
            ],
        };
        var changes = new List<int?>();
        var cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, overview).Add(s => s.At, at)
            .Add(s => s.OnIdleUnloadChange, (int? minutes) => changes.Add(minutes)));
        var input = One(cut, "[data-testid=embedding-idle-minutes]");
        Assert.Equal("Default: 15 min", input.GetAttribute("placeholder"));
        Assert.Equal(("0", "10080"), (input.GetAttribute("min"), input.GetAttribute("max")));
        Assert.Contains("Loaded models are unloaded after 15 min without use.", One(cut, "[data-testid=embedding-idle]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=embedding-gpu-sharing-off]"));
        input.Change("0");
        input.Change("");
        Assert.Equal([0, null], changes);

        Assert.Equal("Unloads in 12m 00s if idle (after 15 min)", One(cut, "[data-testid=embedding-unloads-at]").TextContent.Trim());
        var note = One(cut, "[data-testid=embedding-unload-note]");
        Assert.Equal((EmbeddingUnloadKinds.GpuForChat, "Unloaded to free the GPU for qwen3-14b"), (note.GetAttribute("data-kind"), note.TextContent.Trim()));

        // Never, and GPU sharing switched off in the configuration.
        cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, overview with { IdleUnloadMinutes = 0, IdleUnloadOwn = 0, ShareGpuWithChat = false }).Add(s => s.At, at));
        Assert.Contains("Loaded models stay in memory until an administrator unloads them.", One(cut, "[data-testid=embedding-idle]").TextContent, StringComparison.Ordinal);
        Assert.Equal("0", One(cut, "[data-testid=embedding-idle-minutes]").GetAttribute("value"));
        Assert.Contains("ShareGpuWithChat", One(cut, "[data-testid=embedding-gpu-sharing-off]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_model_that_gave_the_gpu_to_the_chat_models_says_why_it_runs_on_the_cpu()
    {
        var running = new EmbeddingExecution
        {
            Loaded = true, Threads = 12, Status = "CPU (12 threads); GPU unavailable: …", Reason = EmbeddingHardwareReasons.GpuChatMemory,
            Detail = "NVIDIA GeForce RTX 5080 Laptop GPU: the chat models local:qwen3-14b use about 14.0 GB of 16.0 GB",
        };
        var cut = context.Render<EmbeddingPlacement>(p => p.Add(s => s.Execution, running).Add(s => s.Threads, 12));
        Assert.Contains("The chat models loaded on this GPU need its memory", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("local:qwen3-14b", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void A_gpu_fallback_is_shown_as_a_warning_with_the_detail()
    {
        var running = new EmbeddingExecution { Loaded = true, Threads = 12, Status = "CPU", Reason = EmbeddingHardwareReasons.LoadFailed, Detail = "DXGI_ERROR_DEVICE_REMOVED" };
        var cut = context.Render<EmbeddingPlacement>(p => p.Add(s => s.Execution, running).Add(s => s.Threads, 12));
        Assert.Contains("Loading on the GPU failed.", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Detail: DXGI_ERROR_DEVICE_REMOVED", cut.Markup, StringComparison.Ordinal);
        // The chip is a warning; the reason and the detail are its (i), not a sentence in the row.
        Assert.NotEmpty(cut.FindAll(".ci-badge-warning"));
        Assert.NotNull(One(cut, "[data-testid=embedding-placement-reason]").QuerySelector("[popover]"));
    }

    [Fact]
    public void A_catalog_model_shows_where_it_can_run_before_its_download()
    {
        var machine = Machine();
        // An int8 model: automatic keeps it on the CPU (fp32, fp16 and 4-bit models go to the discrete GPU).
        var model = ModelCatalog.Find(ModelCatalog.ArcticEmbedId)!;
        var compatibility = new EmbeddingModelCompatibility
        {
            ModelId = model.Id, Installed = false, DownloadBytes = model.TotalBytes, CpuMemoryBytes = 2 * model.TotalBytes,
            GpuMemoryBytes = EmbeddingHardwareResolver.GpuMemoryNeeded(model.TotalBytes), GpuRecommended = model.PreferGpu,
            WithDefault = EmbeddingHardwareResolver.Resolve(machine, EmbeddingDeviceChoices.Auto, EmbeddingDeviceSource.Default, model.Id),
            Options = EmbeddingHardwareResolver.Options(machine, model.Id),
        };
        var cut = context.Render<ModelHardwareCompatibility>(p => p.Add(s => s.Compatibility, compatibility).Add(s => s.Threads, 12));
        Assert.Contains("CPU: about", One(cut, "[data-testid=model-compatibility-cpu]").TextContent, StringComparison.Ordinal);
        var gpus = cut.FindAll("[data-testid=model-compatibility-gpu]");
        Assert.Equal(["true", "true", "false"], gpus.Select(g => g.GetAttribute("data-enabled")));
        Assert.Contains("RTX 5080: about", gpus[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Not enough GPU memory", gpus[2].TextContent, StringComparison.Ordinal);
        Assert.Equal("With the default: CPU (12 threads)", One(cut, "[data-testid=model-compatibility-default]").TextContent.Trim());
        // One row of chips: the CPU, ⚠ the RTX 5080 (this model is made for the CPU) and the integrated GPU (usually slower), ✗ the GPU without
        // enough memory; each has its (i).
        Assert.Equal(["warn", "warn", "no"], gpus.Select(g => g.GetAttribute("data-tone")));
        Assert.StartsWith("CPU · ", One(cut, "[data-testid=model-compatibility-cpu]").QuerySelector("span")!.TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal(4, cut.FindAll("[data-testid=model-compatibility-hint]").Count);
        Assert.Equal("true", One(cut, "[data-testid=model-compatibility-cpu]").GetAttribute("data-default"));

        var none = context.Render<ModelHardwareCompatibility>(p => p.Add(s => s.Compatibility, compatibility with
        {
            Options = EmbeddingHardwareResolver.Options(Machine(unsupported: EmbeddingHardwareReasons.NoDirectMl), model.Id),
        }).Add(s => s.GpuUnavailableReason, EmbeddingHardwareReasons.NoDirectMl));
        var noGpu = One(none, "[data-testid=model-compatibility-no-gpu]");
        Assert.Equal("no", noGpu.GetAttribute("data-tone"));
        Assert.Contains("Not available in this build", noGpu.QuerySelector("[data-testid=model-compatibility-hint-text]")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_chat_model_cannot_be_pinned_to_a_gpu_while_gpu_acceleration_is_off()
    {
        var rtx = new GpuDevice { Index = 0, Name = "NVIDIA GeForce RTX 5080 Laptop GPU", Kind = GpuDeviceKind.Discrete, MemoryBytes = 16L << 30, ApiVersion = "1.4.325", Uuid = "8f3a" };
        var cut = context.Render<ModelDeviceSelect>(p => p.Add(s => s.Model, "local:qwen3-4b").Add(s => s.Devices, [rtx])
            .Add(s => s.Settings, new ChatSettings { GpuAcceleration = GpuAccelerationModes.Off }));
        var gpu = cut.FindAll("option")[2];
        Assert.True(gpu.HasAttribute("disabled"));
        Assert.EndsWith("not usable: GPU acceleration is off", gpu.TextContent.Trim(), StringComparison.Ordinal);
        var on = context.Render<ModelDeviceSelect>(p => p.Add(s => s.Model, "local:qwen3-4b").Add(s => s.Devices, [rtx]).Add(s => s.Settings, new ChatSettings()));
        Assert.False(on.FindAll("option")[2].HasAttribute("disabled"));
    }
}
