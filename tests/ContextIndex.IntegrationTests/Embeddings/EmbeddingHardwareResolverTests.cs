// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Where a local embedding model runs (pure resolution, no model, database or GPU needed): the default and a profile's own choice, the
/// deployment configuration as limit, what the build and machine offer, and the matching of DirectML (DXGI) adapters to the chat runtime's
/// Vulkan devices, whose orders differ.
/// </summary>
public sealed class EmbeddingHardwareResolverTests
{
    private const string Int8 = ModelCatalog.DefaultModelId;
    private const string Fp16 = ModelCatalog.Fp16ModelId;

    // A laptop like the owner's: the integrated GPU drives the display (DXGI adapter 0), the discrete GPU is adapter 1; Vulkan lists them the other way round.
    private static readonly EmbeddingGpu Integrated = new()
    {
        StableId = "uuid:00000000000000000000000000000002", Name = "AMD Radeon 890M Graphics", AdapterIndex = 0, VulkanIndex = 1,
        Kind = GpuDeviceKind.Integrated, VendorId = 0x1002, DedicatedMemoryBytes = 512L << 20, SharedMemoryBytes = 16L << 30,
    };

    private static readonly EmbeddingGpu Discrete = new()
    {
        StableId = "uuid:00000000000000000000000000000001", Name = "NVIDIA GeForce RTX 5080 Laptop GPU", AdapterIndex = 1, VulkanIndex = 0,
        Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DedicatedMemoryBytes = 16L << 30,
    };

    private static EmbeddingHardwareEnvironment Machine(EmbeddingAcceleration configured = EmbeddingAcceleration.Auto, string? unsupported = null,
        int? adapter = null, params EmbeddingGpu[] gpus) => new()
    {
        Configured = configured, GpuUnsupported = unsupported, ConfiguredAdapter = adapter, Gpus = unsupported is null ? gpus : [],
    };

    private static EmbeddingHardwareSettings Settings(string defaultChoice = EmbeddingDeviceChoices.Auto, string? own = null) => new()
    {
        Default = defaultChoice,
        Profiles = own is null ? new Dictionary<string, EmbeddingDeviceSetting>() : new Dictionary<string, EmbeddingDeviceSetting> { ["p"] = new() { Device = own } },
    };

    [Fact]
    public void Automatic_keeps_int8_models_on_the_cpu_and_prefers_the_discrete_gpu()
    {
        var machine = Machine(gpus: [Integrated, Discrete]);
        var int8 = EmbeddingHardwareResolver.Resolve(machine, Settings(), "p", Int8);
        Assert.Null(int8.Gpu);
        Assert.Equal(EmbeddingHardwareReasons.AutoCpu, int8.Reason);
        Assert.False(int8.GpuRecommended);
        var fp16 = EmbeddingHardwareResolver.Resolve(machine, Settings(), "p", Fp16);
        Assert.Same(Discrete, fp16.Gpu);
        Assert.Null(fp16.Reason);
        Assert.True(fp16.GpuRecommended);
        // The key also names the automatic session count when it is not 2 (it depends on the GPU's and this machine's memory).
        Assert.StartsWith("gpu:1", fp16.PlacementKey, StringComparison.Ordinal);
        Assert.Equal(EmbeddingDeviceSource.Default, fp16.Source);
    }

    [Fact]
    public void The_configured_adapter_steers_the_automatic_gpu_and_directml_configuration_means_every_model()
    {
        // The configured adapter is used even when it is an integrated GPU (the deployment chose it), but never for an fp16 model (GPU resets).
        Assert.Same(Integrated, EmbeddingHardwareResolver.Resolve(Machine(EmbeddingAcceleration.DirectML, adapter: 0, gpus: [Integrated, Discrete]), Settings(), "p", Int8).Gpu);
        var fp16 = EmbeddingHardwareResolver.Resolve(Machine(adapter: 0, gpus: [Integrated, Discrete]), Settings(), "p", Fp16);
        Assert.Null(fp16.Gpu);
        Assert.Equal(EmbeddingHardwareReasons.IntegratedFp16, fp16.Reason);
        // An adapter that does not exist falls back to the most capable GPU.
        Assert.Same(Discrete, EmbeddingHardwareResolver.Resolve(Machine(adapter: 7, gpus: [Integrated, Discrete]), Settings(), "p", Fp16).Gpu);
        Assert.Same(Discrete, EmbeddingHardwareResolver.Resolve(Machine(EmbeddingAcceleration.DirectML, gpus: [Integrated, Discrete]), Settings(), "p", Int8).Gpu);
    }

    [Fact]
    public void A_profile_choice_overrides_the_default()
    {
        var machine = Machine(gpus: [Integrated, Discrete]);
        var own = EmbeddingHardwareResolver.Resolve(machine, Settings(EmbeddingDeviceChoices.Cpu, EmbeddingDeviceChoices.Gpu(Integrated)), "p", Int8);
        Assert.Same(Integrated, own.Gpu);
        Assert.Equal(EmbeddingDeviceSource.Profile, own.Source);
        // Another profile follows the default (the CPU).
        var other = EmbeddingHardwareResolver.Resolve(machine, Settings(EmbeddingDeviceChoices.Cpu, EmbeddingDeviceChoices.Gpu(Integrated)), "q", Fp16);
        Assert.Null(other.Gpu);
        Assert.Equal(EmbeddingHardwareReasons.ChosenCpu, other.Reason);
        Assert.Equal(EmbeddingDeviceSource.Default, other.Source);
    }

    [Fact]
    public void A_chosen_gpu_is_used_for_any_model()
    {
        var plan = EmbeddingHardwareResolver.Resolve(Machine(gpus: [Integrated, Discrete]), Settings(EmbeddingDeviceChoices.Gpu(Discrete)), "p", Int8);
        Assert.Same(Discrete, plan.Gpu);
        Assert.False(plan.GpuRecommended);
    }

    [Fact]
    public void A_missing_chosen_gpu_falls_back_to_the_automatic_gpu_and_says_so()
    {
        var other = Discrete with { StableId = "uuid:03", AdapterIndex = 2, Name = "NVIDIA RTX A4000" };
        var plan = EmbeddingHardwareResolver.Resolve(Machine(gpus: [Integrated, other]), Settings(own: EmbeddingDeviceChoices.Gpu(Discrete)), "p", Int8);
        Assert.Same(other, plan.Gpu);
        Assert.Equal(EmbeddingHardwareReasons.DeviceMissing, plan.Reason);
        // Only an integrated GPU left: automatic never takes it, so the CPU.
        var integrated = EmbeddingHardwareResolver.Resolve(Machine(gpus: [Integrated]), Settings(own: EmbeddingDeviceChoices.Gpu(Discrete)), "p", Int8);
        Assert.Null(integrated.Gpu);
        Assert.Equal(EmbeddingHardwareReasons.DeviceMissing, integrated.Reason);
        var none = EmbeddingHardwareResolver.Resolve(Machine(), Settings(own: EmbeddingDeviceChoices.Gpu(Discrete)), "p", Int8);
        Assert.Null(none.Gpu);
        Assert.Equal(EmbeddingHardwareReasons.NoDevice, none.Reason);
    }

    [Fact]
    public void Automatic_never_takes_an_integrated_gpu_but_it_can_be_chosen_for_int8_models()
    {
        var machine = Machine(gpus: [Integrated]);
        var automatic = EmbeddingHardwareResolver.Resolve(machine, Settings(), "p", Fp16);
        Assert.Null(automatic.Gpu);
        Assert.Equal(EmbeddingHardwareReasons.AutoNoDiscrete, automatic.Reason);
        Assert.Same(Integrated, EmbeddingHardwareResolver.Resolve(machine, Settings(EmbeddingDeviceChoices.Gpu(Integrated)), "p", Int8).Gpu);
        var option = EmbeddingHardwareResolver.Options(machine, Int8).Single(o => o.Gpu == Integrated);
        Assert.True(option.Enabled);
        Assert.Equal(EmbeddingDeviceWarnings.IntegratedGpu, option.Warning);
    }

    /// <summary>
    /// fp16 on an integrated GPU (DirectML) is disabled, not only warned about: measured on a Radeon 890M it reset the GPU (887A0006). A choice
    /// stored before (the profile's or the default) runs on the CPU with the reason; int8 on the same GPU stays possible.
    /// </summary>
    [Fact]
    public void Half_precision_models_never_run_on_an_integrated_gpu()
    {
        var machine = Machine(gpus: [Integrated, Discrete]);
        var option = EmbeddingHardwareResolver.Options(machine, Fp16).Single(o => o.Gpu == Integrated);
        Assert.Equal((false, EmbeddingHardwareReasons.IntegratedFp16, (string?)null), (option.Enabled, option.Reason, option.Warning));
        Assert.True(EmbeddingHardwareResolver.Options(machine, Fp16).Single(o => o.Gpu == Discrete).Enabled);
        foreach (var settings in new[] { Settings(own: EmbeddingDeviceChoices.Gpu(Integrated)), Settings(EmbeddingDeviceChoices.Gpu(Integrated)) })
        {
            var plan = EmbeddingHardwareResolver.Resolve(machine, settings, "p", Fp16);
            Assert.Null(plan.Gpu);
            Assert.Equal(EmbeddingHardwareReasons.IntegratedFp16, plan.Reason);
            Assert.True(EmbeddingHardwareReasons.IsFallback(plan.Reason));
            Assert.Same(Integrated, EmbeddingHardwareResolver.Resolve(machine, settings, "p", Int8).Gpu);
        }
        // A Hugging Face fp16 export (traits: made for the GPU) is treated like the catalog's fp16 model.
        var traits = new EmbeddingModelTraits(GpuRecommended: true, 300L << 20);
        Assert.Equal(EmbeddingHardwareReasons.IntegratedFp16,
            EmbeddingHardwareResolver.Options(machine, "hf:org/model@1/onnx/model_fp16.onnx", traits).Single(o => o.Gpu == Integrated).Reason);
        // The default of all models does not know the model: the integrated GPU stays selectable there, with its warning.
        var defaultOption = EmbeddingHardwareResolver.Options(machine, null).Single(o => o.Gpu == Integrated);
        Assert.Equal((true, EmbeddingDeviceWarnings.IntegratedGpu), (defaultOption.Enabled, defaultOption.Warning));
        // A discrete-like GPU of unknown kind with its own memory is not affected.
        var other = Integrated with { StableId = "name:other", Kind = GpuDeviceKind.Other, DedicatedMemoryBytes = 8L << 30 };
        Assert.False(other.ResetRisk);
        Assert.True(EmbeddingHardwareResolver.Options(Machine(gpus: [other]), Fp16).Single(o => o.Gpu == other).Enabled);
    }

    [Fact]
    public void A_model_that_does_not_fit_the_gpu_memory_runs_on_the_cpu_and_its_option_is_disabled()
    {
        var small = Discrete with { StableId = "uuid:04", Name = "Small GPU", DedicatedMemoryBytes = 256L << 20 };
        var machine = Machine(gpus: [small]);
        var plan = EmbeddingHardwareResolver.Resolve(machine, Settings(EmbeddingDeviceChoices.Gpu(small)), "p", Fp16);
        Assert.Null(plan.Gpu);
        Assert.Equal(EmbeddingHardwareReasons.GpuMemory, plan.Reason);
        Assert.True(plan.GpuMemoryBytes > 256L << 20);
        Assert.Equal(EmbeddingHardwareReasons.GpuMemory, EmbeddingHardwareResolver.Resolve(machine, Settings(), "p", Fp16).Reason);
        var option = EmbeddingHardwareResolver.Options(machine, Fp16).Single(o => o.Gpu == small);
        Assert.False(option.Enabled);
        Assert.Equal(EmbeddingHardwareReasons.GpuMemory, option.Reason);
        // The default of all models does not know the model: the GPU stays selectable there.
        Assert.True(EmbeddingHardwareResolver.Options(machine, null).Single(o => o.Gpu == small).Enabled);
    }

    [Fact]
    public void Options_are_enabled_only_where_they_can_work_and_warn_where_they_are_usually_slower()
    {
        var options = EmbeddingHardwareResolver.Options(Machine(gpus: [Integrated, Discrete]), Int8);
        Assert.Equal([EmbeddingDeviceChoices.Auto, EmbeddingDeviceChoices.Cpu, EmbeddingDeviceChoices.Gpu(Integrated), EmbeddingDeviceChoices.Gpu(Discrete)],
            options.Select(o => o.Choice));
        Assert.All(options, o => Assert.True(o.Enabled));
        Assert.Equal(EmbeddingDeviceWarnings.CpuModel, options[3].Warning);
        Assert.Equal(EmbeddingHardwareReasons.AutoCpu, options[0].Plan!.Reason);
        Assert.Null(EmbeddingHardwareResolver.Options(Machine(gpus: [Discrete]), Fp16).Single(o => o.Gpu == Discrete).Warning);
        Assert.Equal(EmbeddingDeviceWarnings.UntestedModel, EmbeddingHardwareResolver.Options(Machine(gpus: [Discrete]), "my-model").Single(o => o.Gpu == Discrete).Warning);

        foreach (var (machine, reason) in new[]
                 {
                     (Machine(EmbeddingAcceleration.Cpu, gpus: [Discrete]), EmbeddingHardwareReasons.ConfigurationCpu),
                     (Machine(unsupported: EmbeddingHardwareReasons.NoDirectMl), EmbeddingHardwareReasons.NoDirectMl),
                 })
        {
            var gated = EmbeddingHardwareResolver.Options(machine with { Gpus = [Discrete] }, Fp16);
            Assert.True(gated[0].Enabled && gated[1].Enabled);
            Assert.All(gated.Skip(2), o => Assert.Equal((false, reason), (o.Enabled, o.Reason)));
        }
    }

    [Theory]
    [InlineData(EmbeddingHardwareReasons.UnsupportedOs)]
    [InlineData(EmbeddingHardwareReasons.NoDirectMl)]
    public void Without_directml_every_choice_runs_on_the_cpu_with_the_reason(string unsupported)
    {
        var machine = Machine(unsupported: unsupported);
        Assert.Equal(unsupported, EmbeddingHardwareResolver.Resolve(machine, Settings(), "p", Fp16).Reason);
        Assert.Equal(unsupported, EmbeddingHardwareResolver.Resolve(machine, Settings(EmbeddingDeviceChoices.Gpu(Discrete)), "p", Int8).Reason);
        // Where the CPU is the choice anyway, the reason stays that choice.
        Assert.Equal(EmbeddingHardwareReasons.AutoCpu, EmbeddingHardwareResolver.Resolve(machine, Settings(), "p", Int8).Reason);
        Assert.False(machine.GpuSelectable);
    }

    [Fact]
    public void The_cpu_configuration_is_a_limit_that_no_choice_overrides()
    {
        var machine = Machine(EmbeddingAcceleration.Cpu, gpus: [Discrete]);
        Assert.False(machine.GpuSelectable);
        foreach (var choice in new[] { EmbeddingDeviceChoices.Auto, EmbeddingDeviceChoices.Gpu(Discrete) })
        {
            var plan = EmbeddingHardwareResolver.Resolve(machine, Settings(choice), "p", Fp16);
            Assert.Null(plan.Gpu);
            Assert.Equal(EmbeddingHardwareReasons.ConfigurationCpu, plan.Reason);
        }
        Assert.Equal(EmbeddingHardwareReasons.ChosenCpu, EmbeddingHardwareResolver.Resolve(machine, Settings(EmbeddingDeviceChoices.Cpu), "p", Fp16).Reason);
    }

    [Theory]
    [InlineData("auto", true)]
    [InlineData("cpu", true)]
    [InlineData("gpu:uuid:abc", true)]
    [InlineData("gpu:", false)]
    [InlineData("gpu:has space", false)]
    [InlineData("GPU 1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Choices_are_validated(string? choice, bool valid) => Assert.Equal(valid, EmbeddingDeviceChoices.IsValid(choice));

    [Fact]
    public void Choices_are_normalized() =>
        Assert.Equal([EmbeddingDeviceChoices.Auto, EmbeddingDeviceChoices.Cpu, "gpu:x", null],
            new[] { " Auto ", "CPU", "gpu:x", "  " }.Select(EmbeddingDeviceChoices.Normalize));

    [Fact]
    public void Adapters_are_matched_to_vulkan_devices_by_luid_although_the_orders_differ()
    {
        DxgiAdapter[] adapters =
        [
            new(0, "AMD Radeon(TM) 890M Graphics", 0x1002, 0x150E, "0x00000000_0x0000a111", 512L << 20, 16L << 30, false),
            new(1, "NVIDIA GeForce RTX 5080 Laptop GPU", 0x10DE, 0x2C59, "0x00000000_0x0000b222", 16L << 30, 16L << 30, false),
            new(2, "Microsoft Basic Render Driver", 0x1414, 0x8C, "0x00000000_0x0000c333", 0, 16L << 30, true),
        ];
        GpuDevice[] vulkan =
        [
            new() { Index = 0, Name = "NVIDIA GeForce RTX 5080 Laptop GPU", Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DeviceId = 0x2C59, Uuid = "11", Luid = "0x00000000_0x0000B222" },
            new() { Index = 1, Name = "AMD Radeon 890M Graphics", Kind = GpuDeviceKind.Integrated, VendorId = 0x1002, DeviceId = 0x150E, Uuid = "22", Luid = "0x00000000_0x0000a111" },
        ];
        var gpus = EmbeddingHardwareResolver.Match(adapters, vulkan);
        Assert.Equal(2, gpus.Count);
        Assert.Equal((0, 1, "uuid:22", GpuDeviceKind.Integrated), (gpus[0].AdapterIndex, gpus[0].VulkanIndex!.Value, gpus[0].StableId, gpus[0].Kind));
        Assert.Equal((1, 0, "uuid:11", GpuDeviceKind.Discrete), (gpus[1].AdapterIndex, gpus[1].VulkanIndex!.Value, gpus[1].StableId, gpus[1].Kind));
        // The DXGI name is shown (it is what Windows shows in Task Manager).
        Assert.Equal("AMD Radeon(TM) 890M Graphics", gpus[0].Name);
        Assert.Equal(1, Machine(gpus: [.. gpus]).AutomaticGpu!.AdapterIndex);
    }

    [Fact]
    public void Without_vulkan_adapters_get_name_based_ids_and_identical_cards_are_numbered()
    {
        DxgiAdapter[] adapters =
        [
            new(0, "NVIDIA RTX A2000", 0x10DE, 0x2531, "0x0_0x1", 6L << 30, 0, false),
            new(1, "NVIDIA RTX A2000", 0x10DE, 0x2531, "0x0_0x2", 6L << 30, 0, false),
        ];
        var gpus = EmbeddingHardwareResolver.Match(adapters, []);
        Assert.Equal(["name:10de:2531:nvidia-rtx-a2000", "name:10de:2531:nvidia-rtx-a2000#2"], gpus.Select(g => g.StableId));
        Assert.All(gpus, g => Assert.Null(g.VulkanIndex));
    }

    [Fact]
    public void Without_luids_a_unique_vendor_and_device_match_is_used()
    {
        DxgiAdapter[] adapters = [new(0, "Intel(R) Arc(TM) Graphics", 0x8086, 0x7D55, "0x0_0x1", 128L << 20, 0, false)];
        GpuDevice[] vulkan = [new() { Index = 0, Name = "Intel(R) Arc(TM) Graphics", Kind = GpuDeviceKind.Integrated, VendorId = 0x8086, DeviceId = 0x7D55, PciAddress = "0000:00:02.0" }];
        var gpu = Assert.Single(EmbeddingHardwareResolver.Match(adapters, vulkan));
        Assert.Equal("pci:0000:00:02.0", gpu.StableId);
        Assert.Equal(GpuDeviceKind.Integrated, gpu.Kind);
    }

    [Fact]
    public void Stored_settings_that_are_not_valid_fall_back_to_automatic()
    {
        var read = EmbeddingHardwareStore.Read("""{"default":"GPU one","profiles":{"a":{"device":"cpu"},"b":{"device":"bad value"}}}""");
        Assert.Equal(EmbeddingDeviceChoices.Auto, read.Default);
        Assert.Equal(["a"], read.Profiles.Keys);
        Assert.Equal(EmbeddingDeviceChoices.Auto, EmbeddingHardwareStore.Read("not json").Default);
    }

    /// <summary>On Windows the DXGI enumeration of this machine works and lists every adapter once, with its DirectML index in order.</summary>
    [Fact]
    public void Dxgi_adapters_of_this_machine_are_listed_in_order()
    {
        var adapters = DxgiAdapters.Enumerate();
        if (!OperatingSystem.IsWindows())
        {
            Assert.Empty(adapters);
            return;
        }
        Assert.NotEmpty(adapters);
        Assert.Equal(Enumerable.Range(0, adapters.Count), adapters.Select(a => a.Index));
        Assert.All(adapters, a => Assert.Matches("^0x[0-9a-f]{8}_0x[0-9a-f]{8}$", a.Luid));
        Assert.Equal(adapters.Count, adapters.Select(a => a.Luid).Distinct().Count());
        foreach (var a in adapters) TestContext.Current.TestOutputHelper?.WriteLine($"{a.Index}: {a.Name} {a.VendorId:x4}:{a.DeviceId:x4} {a.Luid} {a.DedicatedVideoMemory >> 20} MB{(a.Software ? " (software)" : "")}");
    }
}
