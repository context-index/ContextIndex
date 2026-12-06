// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.InteropServices;
using ContextIndex.IntegrationTests.Embeddings.HuggingFace;
using Microsoft.ML.OnnxRuntime;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Which platforms can embed on a GPU (pure, no GPU needed): Windows with the DirectML build and a recent enough DirectML (Windows 11's own, or
/// the redistributable on Windows 10), macOS on Apple Silicon with CoreML, and the CPU everywhere else (Linux: CUDA is not included); the
/// DirectML version read from the DLL; the CoreML device's options and placement.
/// </summary>
public sealed class EmbeddingGpuSupportTests
{
    [Theory]
    [InlineData(true, false, true, false)]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, false, false)]
    [InlineData(false, false, false, false)]
    [InlineData(false, true, false, false)]
    public void Driver_help_is_only_for_linux_without_a_vulkan_adapter_and_without_an_NVIDIA_GPU_only_the_driver_lists(bool linux, bool hasVulkanGpu, bool expected, bool nvidiaOnlyThroughDriver) =>
        Assert.Equal(expected, EmbeddingHardwareService.NeedsVulkanDriver(linux, hasVulkanGpu, nvidiaOnlyThroughDriver));

    [Fact]
    public void By_default_the_Vulkan_driver_instructions_are_offered_on_linux_only_and_only_without_a_usable_GPU()
    {
        Assert.Equal(OperatingSystem.IsLinux(), SystemVulkanDriverInstructions.Instance.Needed(hasUsableGpu: false, nvidiaOnlyThroughDriver: false));
        Assert.False(SystemVulkanDriverInstructions.Instance.Needed(hasUsableGpu: true, nvidiaOnlyThroughDriver: false));
        Assert.False(SystemVulkanDriverInstructions.Instance.Needed(hasUsableGpu: false, nvidiaOnlyThroughDriver: true));
    }

    private static DirectMlLibrary Library(string? version, DirectMlSource source = DirectMlSource.System) => new()
    {
        Source = version is null ? DirectMlSource.Missing : source, Version = version,
        Sufficient = version is not null && DirectMlRuntime.IsSufficient(Version.Parse(version)),
    };

    private static (string? Unsupported, EmbeddingGpuBackend? Backend) Expect(string? unsupported, EmbeddingGpuBackend? backend) => (unsupported, backend);

    private static EmbeddingPlatform Windows(bool directMlBuild, DirectMlLibrary? library) =>
        new(Windows: true, MacOs: false, Architecture.X64, directMlBuild, CoreMlProvider: false, library);

    [Fact]
    public void Apple_silicon_runs_a_projection_with_CoreML()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64,
            "Requires macOS on Apple Silicon.");
        using var options = new SessionOptions();
        Assert.Null(OnnxEmbeddingProvider.TryAddCoreMl(options));
        options.AddSessionConfigEntry("session.disable_cpu_ep_fallback", "1");
        using var session = new InferenceSession(TinyOnnx.Projection(), options);
        using var input = OrtValue.CreateTensorValueFromMemory(new float[] { 3, 4 }, [1, 2]);
        using var run = new RunOptions();
        using var outputs = session.Run(run, new Dictionary<string, OrtValue> { ["x"] = input }, ["y"]);
        Assert.Equal(new float[] { 10, 0 }, outputs[0].GetTensorDataAsSpan<float>().ToArray());
    }

    [Fact]
    public void Windows_11_uses_its_own_directml()
    {
        // Windows 11 (owner's laptop, build 26300): System32\DirectML.dll is 1.15.6.
        Assert.Equal(Expect(null, EmbeddingGpuBackend.DirectML), EmbeddingGpuSupport.Evaluate(Windows(true, Library("1.15.6"))));
        Assert.Equal(Expect(null, EmbeddingGpuBackend.DirectML), EmbeddingGpuSupport.Evaluate(Windows(true, Library("1.14.0"))));
    }

    [Theory]
    [InlineData(null)]        // Windows 10 before 1903: no DirectML at all
    [InlineData("1.13.1")]    // measured: the first inference fails (LayerNormalization)
    [InlineData("1.4.0")]     // Windows 11 21H2
    public void Windows_10_and_old_windows_11_need_a_newer_directml(string? version) =>
        Assert.Equal(Expect(EmbeddingHardwareReasons.DirectMlOutdated, EmbeddingGpuBackend.DirectML), EmbeddingGpuSupport.Evaluate(Windows(true, Library(version))));

    [Fact]
    public void The_installed_redistributable_makes_windows_10_work()
    {
        var installed = Library("1.15.4", DirectMlSource.Installed);
        Assert.Equal(Expect(null, EmbeddingGpuBackend.DirectML), EmbeddingGpuSupport.Evaluate(Windows(true, installed)));
    }

    [Fact]
    public void A_windows_build_without_directml_embeds_on_the_cpu() =>
        Assert.Equal(Expect(EmbeddingHardwareReasons.NoDirectMl, null), EmbeddingGpuSupport.Evaluate(Windows(false, Library("1.15.6"))));

    [Fact]
    public void Apple_silicon_uses_coreml_when_the_runtime_has_it()
    {
        var mac = new EmbeddingPlatform(Windows: false, MacOs: true, Architecture.Arm64, DirectMlProvider: false, CoreMlProvider: true, DirectMl: null);
        Assert.Equal(Expect(null, EmbeddingGpuBackend.CoreML), EmbeddingGpuSupport.Evaluate(mac));
        Assert.Equal(Expect(EmbeddingHardwareReasons.NoCoreMl, EmbeddingGpuBackend.CoreML), EmbeddingGpuSupport.Evaluate(mac with { CoreMlProvider = false }));
        // Intel Macs: no CoreML package of ONNX Runtime, the CPU.
        Assert.Equal(Expect(EmbeddingHardwareReasons.UnsupportedOs, null), EmbeddingGpuSupport.Evaluate(mac with { Architecture = Architecture.X64 }));
    }

    [Theory]
    [InlineData(Architecture.X64)]
    [InlineData(Architecture.Arm64)]
    public void Linux_uses_the_native_WebGPU_provider(Architecture architecture)
    {
        // Hardware discovery subsequently verifies the Vulkan device against the provider.
        var linux = new EmbeddingPlatform(Windows: false, MacOs: false, architecture, DirectMlProvider: false, CoreMlProvider: true, DirectMl: null) { Linux = true };
        Assert.Equal(Expect(null, EmbeddingGpuBackend.WebGPU), EmbeddingGpuSupport.Evaluate(linux));
    }

    [Fact]
    public void Webgpu_rejects_replaced_catalog_weights_before_opening_external_initializers()
    {
        var file = Path.GetTempFileName();
        try
        {
            using var options = new Microsoft.ML.OnnxRuntime.SessionOptions();
            Assert.Throws<InvalidDataException>(() => WebGpuRuntime.OpenE5Session(file, options));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Vulkan_device_identity_survives_provider_reordering_and_rejects_ambiguous_adapters()
    {
        var intel = new EmbeddingGpu { StableId = "pci:0000:00:02.0", VendorId = 0x8086, DeviceId = 2,
            Name = "Intel", Kind = GpuDeviceKind.Integrated, VulkanIndex = 1 };
        var amd = intel with { StableId = "pci:0000:05:00.0", VendorId = 0x1002, DeviceId = 3, Name = "AMD", Kind = GpuDeviceKind.Discrete, VulkanIndex = 0 };
        static Infrastructure.Npu.OrtEpDeviceInfo Ep(EmbeddingGpu gpu) =>
            new("WebGpuExecutionProvider", "Microsoft", "GPU", gpu.VendorId, gpu.DeviceId, null, new Dictionary<string, string>());
        var matched = WebGpuRuntime.Match([intel, amd], [Ep(amd), Ep(intel)]);
        Assert.Equal(new[] { 1, 0 }, matched.Select(d => d.AdapterIndex));
        Assert.All(matched, d => Assert.Equal(EmbeddingGpuBackend.WebGPU, d.Backend));
        Assert.Empty(WebGpuRuntime.Match([intel, amd with { Kind = GpuDeviceKind.Integrated }], [Ep(amd), Ep(intel)]));
        var integrated = Assert.Single(WebGpuRuntime.Match([intel, amd], [Ep(intel), Ep(amd), Ep(amd)]));
        var environment = EmbeddingHardwareProbe.Environment(new EmbeddingOptions(), null, [integrated]);
        Assert.Equal(intel.StableId, environment.AutomaticGpu?.StableId);
        Assert.Null(EmbeddingHardwareResolver.Resolve(environment, EmbeddingDeviceChoices.Cpu, EmbeddingDeviceSource.Profile, ModelCatalog.Fp16ModelId).Gpu);
    }

    [Theory]
    [InlineData(1, 15, 6, "1.15.6", true)]
    [InlineData(1, 14, 0, "1.14.0", true)]
    [InlineData(1, 13, 1, "1.13.1", false)]
    [InlineData(10, 0, 19041, null, false)]   // the in-box DirectML of Windows 10 carries the Windows version
    [InlineData(0, 0, 0, null, false)]
    public void The_directml_version_is_read_from_the_file_version(int major, int minor, int build, string? expected, bool sufficient)
    {
        var version = DirectMlRuntime.VersionOf(major, minor, build);
        Assert.Equal(expected, version?.ToString(3));
        Assert.Equal(sufficient, DirectMlRuntime.IsSufficient(version));
    }

    [Fact]
    public void The_redistributable_has_a_package_for_every_windows_architecture()
    {
        Assert.Equal("x64-win", DirectMlRuntime.PackageFolder(Architecture.X64));
        Assert.Equal("arm64-win", DirectMlRuntime.PackageFolder(Architecture.Arm64));
        Assert.Null(DirectMlRuntime.PackageFolder(Architecture.Wasm));
    }

    /// <summary>On this machine: the DirectML library of Windows is found and described (Windows only).</summary>
    [Fact]
    public void The_directml_of_this_windows_is_described()
    {
        var library = DirectMlRuntime.Current(installedPath: null);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(DirectMlSource.Missing, library.Source);
            return;
        }
        if (library.Source == DirectMlSource.Missing) return;
        Assert.NotNull(library.Path);
        Assert.NotNull(library.FileVersion);
        TestContext.Current.TestOutputHelper?.WriteLine($"{library.Source}: {library.Path} {library.FileVersion} (DirectML {library.Version ?? "?"}, sufficient: {library.Sufficient}, loaded: {library.Loaded})");
    }

    [Fact]
    public void With_a_too_old_directml_the_gpus_are_listed_but_cannot_be_chosen()
    {
        var gpu = new EmbeddingGpu { StableId = "uuid:1", Name = "NVIDIA GeForce RTX 3060", Kind = GpuDeviceKind.Discrete, DedicatedMemoryBytes = 12L << 30 };
        var machine = EmbeddingHardwareProbe.Environment(new EmbeddingOptions(), EmbeddingHardwareReasons.DirectMlOutdated, [gpu], Library("1.13.1"));
        Assert.Single(machine.Gpus);
        Assert.False(machine.GpuSelectable);
        Assert.Equal(EmbeddingGpuBackend.DirectML, machine.Backend);
        var option = EmbeddingHardwareResolver.Options(machine, ModelCatalog.Fp16ModelId).Single(o => o.Gpu is not null);
        Assert.Equal((false, EmbeddingHardwareReasons.DirectMlOutdated), (option.Enabled, option.Reason));
        var plan = EmbeddingHardwareResolver.Resolve(machine, new EmbeddingHardwareSettings(), "p", ModelCatalog.Fp16ModelId);
        Assert.Null(plan.Gpu);
        Assert.Equal(EmbeddingHardwareReasons.DirectMlOutdated, plan.Reason);
        // Other platform reasons list no GPU.
        Assert.Empty(EmbeddingHardwareProbe.Environment(new EmbeddingOptions(), EmbeddingHardwareReasons.NoDirectMl, [gpu]).Gpus);
    }

    [Fact]
    public void The_coreml_device_is_offered_on_a_mac_with_a_warning_and_only_when_chosen()
    {
        var mac = EmbeddingHardwareProbe.Environment(new EmbeddingOptions(), null, [EmbeddingGpu.CoreMl], backend: EmbeddingGpuBackend.CoreML);
        Assert.True(mac.GpuSelectable);
        var options = EmbeddingHardwareResolver.Options(mac, ModelCatalog.Fp16ModelId);
        var coreMl = options.Single(o => o.Gpu is not null);
        Assert.Equal(("gpu:coreml", true, EmbeddingDeviceWarnings.CoreMlUnverified), (coreMl.Choice, coreMl.Enabled, coreMl.Warning));
        // Not an integrated GPU of Windows: fp16 is allowed (macOS has no TDR reset of the kind measured with DirectML).
        Assert.False(EmbeddingGpu.CoreMl.ResetRisk);
        // Automatic never uses it (not verified on real hardware): the CPU, as for any machine without a discrete GPU.
        var automatic = EmbeddingHardwareResolver.Resolve(mac, new EmbeddingHardwareSettings(), "p", ModelCatalog.Fp16ModelId);
        Assert.Null(automatic.Gpu);
        var chosen = EmbeddingHardwareResolver.Resolve(mac, new EmbeddingHardwareSettings { Default = coreMl.Choice }, "p", ModelCatalog.Fp16ModelId);
        Assert.Same(EmbeddingGpu.CoreMl, chosen.Gpu);
        Assert.Equal("coreml", chosen.PlacementKey);
        Assert.Equal(EmbeddingGpuBackend.CoreML, chosen.Gpu!.Backend);
    }

    /// <summary>Asking for CoreML where it does not exist never breaks: the reason comes back instead of an exception (Windows and Linux).</summary>
    [Fact]
    public void Coreml_is_reported_unavailable_without_failing_outside_macos()
    {
        using var options = new Microsoft.ML.OnnxRuntime.SessionOptions();
        var reason = OnnxEmbeddingProvider.TryAddCoreMl(options);
        if (OperatingSystem.IsMacOS()) return;
        Assert.Equal("CoreML is only available on macOS", reason);
    }

    [Fact]
    public void Every_reason_has_an_english_description()
    {
        foreach (var reason in EmbeddingHardwareReasons.All) Assert.NotEqual(reason, EmbeddingHardwareReasons.Describe(reason));
        Assert.All(new[] { EmbeddingHardwareReasons.DirectMlOutdated, EmbeddingHardwareReasons.NoCoreMl, EmbeddingHardwareReasons.UnsupportedOs, EmbeddingHardwareReasons.NoDirectMl },
            r => Assert.True(EmbeddingHardwareReasons.IsPlatform(r)));
        Assert.False(EmbeddingHardwareReasons.IsPlatform(EmbeddingHardwareReasons.IntegratedFp16));
    }
}
