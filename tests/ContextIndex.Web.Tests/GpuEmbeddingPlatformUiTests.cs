// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.Shared.Embeddings;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The platform side of GPU embeddings in the hardware tab: Windows 10 with a too old DirectML (the redistributable offered, its licence shown
/// and accepted before it is installed, removed again), an installed redistributable, and the CoreML device of a Mac (not verified yet).
/// </summary>
public sealed class GpuEmbeddingPlatformUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public GpuEmbeddingPlatformUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    [Theory]
    [InlineData(false, false, "en")]
    [InlineData(true, false, "ar")]
    [InlineData(false, true, "en")]
    [InlineData(true, true, "ar")]
    public void Device_hints_follow_detection_and_available_offers(bool needsDriver, bool hasOffers, string language)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var cut = this.context.Render<AcceleratorHints>(p => p.Add(c => c.NeedsDriver, needsDriver)
            .Add(c => c.Offers, hasOffers ? [new ContextIndex.Infrastructure.Cloud.PluginOffer("demo", "Demo", "/admin/plugins/store?plugin=demo")] : []));
        Assert.Equal(needsDriver, cut.FindAll("[data-ui-id='admin.models.hardware-tab.vulkan-driver']").Count == 1);
        Assert.Equal(hasOffers, cut.FindAll("a[href*='plugin=demo']").Count == 1);
        if (needsDriver)
        {
            Assert.Contains("vulkaninfo --summary", cut.Markup);
            Assert.Contains("openSUSE", cut.Markup);
            if (language == "ar") Assert.Contains("بطاقة", cut.Markup);
        }
    }

    [Theory]
    [InlineData(false, "en", NvidiaVulkanDiagnostic.MissingGraphics, "does not include graphics")]
    [InlineData(true, "ar", NvidiaVulkanDiagnostic.MissingContainerIcd, "الحاوية")]
    [InlineData(true, "en", NvidiaVulkanDiagnostic.HostDriver, "vulkaninfo --summary")]
    [InlineData(false, "en", NvidiaVulkanDiagnostic.Wsl2, "through the Windows driver")]
    [InlineData(true, "ar", NvidiaVulkanDiagnostic.Wsl2, "WSL 2")]
    public void Nvidia_diagnostic_uses_the_existing_driver_callout(bool chat, string language, string reason, string text)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var cut = this.context.Render<AcceleratorHints>(p => p.Add(c => c.Chat, chat).Add(c => c.NvidiaVulkanReason, reason));
        var id = chat ? "admin.ai-models.settings" : "admin.models.hardware-tab";
        var hint = cut.Find($"[data-ui-id='{id}.vulkan-driver'] [data-ui-id='{id}.vulkan-driver.nvidia']");
        Assert.Contains(text, hint.TextContent, StringComparison.Ordinal);
        Assert.Equal(reason is not (NvidiaVulkanDiagnostic.HostDriver or NvidiaVulkanDiagnostic.Wsl2), hint.TextContent.Contains("--gpus all", StringComparison.Ordinal));
        // WSL 2: no Linux driver or Vulkan package of the distribution is suggested (they change nothing there).
        if (reason == NvidiaVulkanDiagnostic.Wsl2) Assert.DoesNotContain("ubuntu-drivers", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("a"));
    }

    private static DirectMlStatus Windows10(bool canInstall = true) => new()
    {
        Library = new DirectMlLibrary { Source = DirectMlSource.System, Path = @"C:\Windows\System32\DirectML.dll", FileVersion = "10.0.19041.5794", Sufficient = false },
        Needed = true, CanInstall = canInstall,
    };

    private static readonly DirectMlDownload Download = new()
    {
        PackageId = "Microsoft.AI.DirectML", PackageVersion = "1.15.4", Bytes = 202_292_617, PackageSha512 = "abc",
        LicenseText = "MICROSOFT SOFTWARE LICENSE TERMS\nMICROSOFT DIRECTX MACHINE LEARNING (DIRECTML)", LicenseSha256 = "f00d",
    };

    [Fact]
    public void Windows_10_is_told_what_is_missing_and_offered_the_redistributable()
    {
        var downloads = 0;
        var cut = context.Render<DirectMlRedistributablePanel>(p => p.Add(s => s.Status, Windows10()).Add(s => s.OnDownload, () => downloads++));
        var needed = One(cut, "[data-testid=directml-needed]").TextContent;
        // The old in-box DirectML of Windows 10 carries the Windows version, not a DirectML version.
        Assert.Contains("This Windows provides DirectML 10.0.19041.5794 (an old version); GPU embeddings need 1.14.0 or newer.", needed, StringComparison.Ordinal);
        Assert.Contains("Update to the current Windows 11, or install Microsoft's DirectML redistributable.", needed, StringComparison.Ordinal);
        Assert.Contains("official NuGet package Microsoft.AI.DirectML 1.15.4", needed, StringComparison.Ordinal);
        Assert.Contains("checks it against the SHA-512 of the NuGet catalog", needed, StringComparison.Ordinal);
        cut.Find("[data-testid=directml-download]").Click();
        Assert.Equal(1, downloads);
        Assert.Empty(cut.FindAll("[data-testid=directml-cannot-install]"));
    }

    [Fact]
    public void Where_it_cannot_be_installed_windows_11_is_the_way()
    {
        var cut = context.Render<DirectMlRedistributablePanel>(p => p.Add(s => s.Status, Windows10(canInstall: false)));
        Assert.Contains("GPU embeddings need the current Windows 11", One(cut, "[data-testid=directml-cannot-install]").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid=directml-download]"));
    }

    [Fact]
    public void The_license_comes_from_the_package_and_must_be_accepted_before_installing()
    {
        string? installed = null;
        var closed = 0;
        var cut = context.Render<DirectMlRedistributablePanel>(p => p.Add(s => s.Status, Windows10() with { Downloaded = true }).Add(s => s.Download, Download)
            .Add(s => s.OnInstall, sha => installed = sha).Add(s => s.OnCloseLicense, () => closed++));
        Assert.Contains("MICROSOFT DIRECTX MACHINE LEARNING (DIRECTML)", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Microsoft.AI.DirectML 1.15.4 was downloaded and verified (192.9 MB). Read its license: it is installed only after you accept it.", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("https://www.nuget.org/packages/Microsoft.AI.DirectML/1.15.4/License", cut.Markup, StringComparison.Ordinal);
        var install = cut.Find("[data-testid=directml-install]");
        Assert.True(install.HasAttribute("disabled"));
        cut.Find("[data-testid=directml-license-accept] input, input[data-testid=directml-license-accept]").Change(true);
        cut.Find("[data-testid=directml-install]").Click();
        Assert.Equal("f00d", installed);
        cut.Find("[data-testid=directml-license-cancel]").Click();
        Assert.Equal(1, closed);
    }

    [Fact]
    public void An_installed_redistributable_can_be_removed_and_says_when_a_restart_is_needed()
    {
        var removed = 0;
        var status = new DirectMlStatus
        {
            Library = new DirectMlLibrary { Source = DirectMlSource.System, Version = "1.4.2", FileVersion = "10.0.22000.1", Loaded = true },
            Installed = new DirectMlInstallation { PackageId = "Microsoft.AI.DirectML", PackageVersion = "1.15.4", Architecture = "x64-win", PackageSha512 = "abc", LicenseSha256 = "f00d" },
            RestartRequired = true,
        };
        var cut = context.Render<DirectMlRedistributablePanel>(p => p.Add(s => s.Status, status).Add(s => s.OnRemove, () => removed++));
        var installed = One(cut, "[data-testid=directml-installed]").TextContent;
        Assert.Contains("The DirectML redistributable 1.15.4 is installed in the data directory", installed, StringComparison.Ordinal);
        Assert.Contains("Restart ContextIndex for the change to take effect.", installed, StringComparison.Ordinal);
        cut.Find("[data-testid=directml-remove]").Click();
        Assert.Equal(1, removed);
        Assert.Empty(cut.FindAll("[data-testid=directml-needed]"));
    }

    [Fact]
    public void The_hardware_tab_shows_the_directml_block_and_lists_the_gpus_that_need_a_newer_directml()
    {
        var gpu = new EmbeddingGpu { StableId = "uuid:1", Name = "NVIDIA GeForce RTX 3060", Kind = GpuDeviceKind.Discrete, DedicatedMemoryBytes = 12L << 30 };
        var machine = new EmbeddingHardwareEnvironment { GpuUnsupported = EmbeddingHardwareReasons.DirectMlOutdated, Gpus = [gpu], Backend = EmbeddingGpuBackend.DirectML };
        var overview = new EmbeddingHardwareOverview
        {
            GpuUnavailableReason = EmbeddingHardwareReasons.DirectMlOutdated, Gpus = machine.Gpus, CpuThreads = 8, Backend = EmbeddingGpuBackend.DirectML,
            DefaultOptions = EmbeddingHardwareResolver.Options(machine, null), DirectMl = Windows10(),
        };
        var cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, overview));
        // The DirectML block explains it (with the version found); the general notice would only repeat it.
        Assert.Empty(cut.FindAll("[data-testid=embedding-hardware-unavailable]"));
        Assert.Equal(EmbeddingHardwareReasons.DirectMlOutdated, One(cut, "[data-testid=directml]").GetAttribute("data-reason"));
        Assert.Single(cut.FindAll("[data-testid=directml-needed]"));
        Assert.Contains("DirectML in use: 10.0.19041.5794 (Windows)", One(cut, "[data-testid=directml-library]").TextContent, StringComparison.Ordinal);
        Assert.Single(cut.FindAll("[data-testid=embedding-gpu]"));
        var gpuOption = One(cut, "[data-testid=embedding-default-device]").QuerySelectorAll("option")[2];
        Assert.True(gpuOption.HasAttribute("disabled"));
        Assert.EndsWith("Needs DirectML 1.14.0 or newer (Windows 11 or the DirectML redistributable).", gpuOption.TextContent.Trim(), StringComparison.Ordinal);
    }

    [Fact]
    public void Linux_lists_the_core_provider_and_uses_the_same_device_selector()
    {
        var gpu = new EmbeddingGpu { Name = "Intel Graphics", StableId = "pci:0000:00:02.0", Backend = EmbeddingGpuBackend.WebGPU, VulkanIndex = 1, AdapterIndex = 1 };
        var environment = new EmbeddingHardwareEnvironment { Gpus = [gpu], Backend = gpu.Backend };
        var overview = new EmbeddingHardwareOverview
        {
            Default = EmbeddingDeviceChoices.Auto, GpuSelectable = true, Gpus = [gpu], Backend = gpu.Backend,
            DefaultOptions = EmbeddingHardwareResolver.Options(environment, null),
        };
        var cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, overview));
        var row = One(cut, "[data-ui-id='admin.models.hardware-tab.gpus.gpu']");
        Assert.Equal(gpu.StableId, row.GetAttribute("data-ui-key"));
        Assert.Contains("WebGPU", row.TextContent);
        Assert.DoesNotContain("DirectML", row.TextContent);
        Assert.False(One(cut, "[data-testid=embedding-default-device] option[value='gpu:pci:0000:00:02.0']").HasAttribute("disabled"));
    }

    [Fact]
    public void A_mac_offers_its_coreml_device_marked_as_not_verified()
    {
        var mac = new EmbeddingHardwareEnvironment { Gpus = [EmbeddingGpu.CoreMl], Backend = EmbeddingGpuBackend.CoreML, CpuThreads = 10 };
        var settings = new EmbeddingHardwareSettings { Default = EmbeddingDeviceChoices.Gpu(EmbeddingGpu.CoreMl) };
        var overview = new EmbeddingHardwareOverview
        {
            Default = settings.Default, GpuSelectable = true, Gpus = mac.Gpus, CpuThreads = 10, Backend = EmbeddingGpuBackend.CoreML,
            DefaultOptions = EmbeddingHardwareResolver.Options(mac, null),
            Profiles =
            [
                new EmbeddingProfileHardware
                {
                    ProfileId = "fp16", DisplayName = "fp16", Provider = "onnx", Model = ModelCatalog.Fp16ModelId, Local = true, Enabled = true,
                    Plan = EmbeddingHardwareResolver.Resolve(mac, settings, "fp16", ModelCatalog.Fp16ModelId),
                    Options = EmbeddingHardwareResolver.Options(mac, ModelCatalog.Fp16ModelId),
                    Running = new EmbeddingExecution { Loaded = true, OnGpu = true, AdapterIndex = 0, Backend = EmbeddingGpuBackend.CoreML, DeviceName = EmbeddingGpu.CoreMl.Name, Threads = 10 },
                },
            ],
        };
        var cut = context.Render<EmbeddingHardwarePanel>(p => p.Add(s => s.Overview, overview));
        Assert.Empty(cut.FindAll("[data-testid=directml]"));
        var device = One(cut, "[data-testid=embedding-gpu]");
        Assert.Equal("CoreML", device.GetAttribute("data-backend"));
        Assert.Contains("CoreML: one device for the whole Mac", device.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("DirectML adapter", device.TextContent, StringComparison.Ordinal);
        var option = One(cut, "[data-testid=embedding-default-device]").QuerySelectorAll("option").Single(o => o.GetAttribute("value") == "gpu:coreml");
        Assert.Equal("Apple GPU / Neural Engine (CoreML) · CoreML, not verified yet", option.TextContent.Trim());
        Assert.Contains("CoreML is not verified on real hardware yet: if loading or embedding fails, the model runs on the CPU.",
            One(cut, "[data-testid=embedding-default-device]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Apple GPU / Neural Engine (CoreML)", One(cut, "[data-testid=embedding-planned]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Apple GPU / Neural Engine (CoreML)", One(cut, "[data-testid=embedding-running]").TextContent, StringComparison.Ordinal);
    }
}
