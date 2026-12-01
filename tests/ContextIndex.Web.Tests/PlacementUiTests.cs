// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.Shared.Chat;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Device pinning and placement in the UI: the per-model device selector (automatic, CPU only, every detected GPU by its stable identity, a
/// pinned GPU that is not detected), a placement plugin's typed settings fields, and the live panel's instance list with the device of each
/// instance, the pinned badge, the warnings when a pinned GPU or a placement plugin cannot be used, and the plugin's status rows.
/// </summary>
public sealed class PlacementUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 14, 0, 0, TimeSpan.Zero);
    private const string Model = "local:qwen3-4b";

    private static readonly GpuDevice Rtx = new()
    {
        Index = 0, Name = "NVIDIA GeForce RTX 5080 Laptop GPU", Kind = GpuDeviceKind.Discrete, MemoryBytes = 16L << 30, FreeMemoryBytes = 15L << 30, ApiVersion = "1.4.325",
        VendorId = 0x10DE, DeviceId = 0x2c58, Uuid = "8f3a0c1e5b7d4e2f9a6b3c8d1e0f2a4b",
    };

    private static readonly GpuDevice Igpu = new()
    {
        Index = 1, Name = "AMD Radeon(TM) 890M Graphics", Kind = GpuDeviceKind.Integrated, MemoryBytes = 512L << 20, ApiVersion = "1.3.302", VendorId = 0x1002,
        PciAddress = "0000:c5:00.0",
    };

    public PlacementUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static ChatSettings Settings(ModelRuntimeOverride? own = null) => new()
    {
        Enabled = true, DefaultModel = Model,
        Runtime = own is null ? new ChatRuntimeSettings()
            : new ChatRuntimeSettings { Models = new Dictionary<string, ModelRuntimeOverride>(StringComparer.Ordinal) { [Model] = own } },
    };

    private IRenderedComponent<RuntimeSettingsFields> Fields(ChatSettings settings, Action<ChatSettings> changed, IReadOnlyList<PlacementStrategyView>? strategies = null) =>
        context.Render<RuntimeSettingsFields>(p => p
            .Add(s => s.Settings, settings)
            .Add(s => s.SettingsChanged, changed)
            .Add(s => s.Models, [(Model, "Qwen3 4B")])
            .Add(s => s.Devices, [Rtx, Igpu])
            .Add(s => s.Strategies, strategies ?? [])
            .Add(s => s.EditingModel, Model));

    [Fact]
    public void The_device_selector_offers_automatic_cpu_only_and_every_detected_gpu_by_its_stable_identity()
    {
        ChatSettings? changed = null;
        var cut = Fields(Settings(), s => changed = s);
        var select = One(cut, "select[data-testid=ai-rt-model-device]");
        Assert.Equal(RuntimeSettingAnchors.ModelDevice(Model), select.Id);
        Assert.Equal(["Automatic (global choice)", "CPU only", "RTX 5080 · discrete · 16.0 GB", "Radeon 890M · integrated (shared memory) · 512.0 MB"],
            select.QuerySelectorAll("option").Select(o => o.TextContent.Trim()));
        Assert.Equal(["", ModelDevicePins.Cpu, "gpu:" + Rtx.StableId, "gpu:" + Igpu.StableId], select.QuerySelectorAll("option").Select(o => o.GetAttribute("value")));
        Assert.Equal("gpu:pci:0000:c5:00.0", select.QuerySelectorAll("option")[3].GetAttribute("value"));
        Assert.Contains("Automatic uses the default GPU for all models below", cut.Markup, StringComparison.Ordinal);
        // No placement plugin: no placement selector.
        Assert.Empty(All(cut, "select[data-testid=ai-rt-model-strategy]"));

        select.Change("gpu:" + Rtx.StableId);
        Assert.Equal(("gpu:uuid:8f3a0c1e5b7d4e2f9a6b3c8d1e0f2a4b", Rtx.Name), (changed!.Runtime.For(Model).Device, changed.Runtime.For(Model).DeviceName));

        var pinned = Fields(changed, s => changed = s);
        Assert.Contains("not its position", pinned.Markup, StringComparison.Ordinal);
        One(pinned, "select[data-testid=ai-rt-model-device]").Change(ModelDevicePins.Cpu);
        Assert.Equal((ModelDevicePins.Cpu, (string?)null), (changed!.Runtime.For(Model).Device, changed.Runtime.For(Model).DeviceName));
        var cpu = Fields(changed, s => changed = s);
        Assert.Contains("always runs on the CPU", cpu.Markup, StringComparison.Ordinal);
        One(cpu, "select[data-testid=ai-rt-model-device]").Change("");
        Assert.False(changed!.Runtime.Models.ContainsKey(Model));
    }

    [Fact]
    public void A_pinned_gpu_that_is_not_detected_stays_selected_with_a_warning()
    {
        var cut = Fields(Settings(new ModelRuntimeOverride { Device = "gpu:uuid:99999999999999999999999999999999", DeviceName = "Unplugged eGPU" }), _ => { });
        var select = One(cut, "select[data-testid=ai-rt-model-device]");
        Assert.Equal("Unplugged eGPU (not detected)", select.QuerySelectorAll("option").Last().TextContent.Trim());
        Assert.Contains("is not detected: the model uses automatic placement until it is back", cut.Markup, StringComparison.Ordinal);
        var global = Fields(Settings() with { GpuDevice = "NVIDIA GeForce RTX 5080 Laptop GPU" }, _ => { });
        Assert.Equal("Automatic (RTX 5080)", One(global, "select[data-testid=ai-rt-model-device] option").TextContent.Trim());
    }

    [Fact]
    public void A_placement_plugin_contributes_typed_settings_fields_that_the_core_renders()
    {
        var strategy = new PlacementStrategyView
        {
            Id = "acme.gpu/split", Name = "Layer split", PluginId = "acme.gpu", PluginName = "Acme GPU", Licensed = true, LicenseState = PluginLicenseStates.Valid,
            Settings =
            [
                new PlacementSettingField { Key = "main-share", Label = "Main GPU share (%)", Type = PlacementSettingTypes.Number, Min = 10, Max = 90, DefaultValue = "60" },
                new PlacementSettingField { Key = "mode", Label = "Mode", Type = PlacementSettingTypes.Choice, Choices = [new("even", "Even"), new("fast", "Fastest first")] },
                new PlacementSettingField { Key = "devices", Label = "GPUs", Type = PlacementSettingTypes.Devices },
                new PlacementSettingField { Key = "pin-cache", Label = "Keep the cache on the main GPU", Type = PlacementSettingTypes.Boolean },
            ],
        };
        ChatSettings? changed = null;
        var cut = Fields(Settings(), s => changed = s, [strategy]);
        var select = One(cut, "select[data-testid=ai-rt-model-strategy]");
        Assert.Equal(["Automatic (built in)", "Layer split (Acme GPU)"], select.QuerySelectorAll("option").Select(o => o.TextContent.Trim()));
        Assert.Empty(All(cut, "[data-testid=ai-rt-model-plugin-fields]"));
        select.Change(strategy.Id);
        Assert.Equal(strategy.Id, changed!.Runtime.For(Model).PlacementStrategy);

        var withPlugin = Fields(changed, s => changed = s, [strategy]);
        var fields = All(withPlugin, "[data-testid=ai-rt-model-plugin-fields] [data-key]").Select(f => f.GetAttribute("data-key")).ToList();
        Assert.Equal(["main-share", "mode", "devices", "pin-cache"], fields);
        Assert.Contains("Main GPU share (%)", withPlugin.Markup, StringComparison.Ordinal);
        One(withPlugin, "input[data-key=main-share]").Change("70");
        Assert.Equal("70", changed!.Runtime.For(Model).PlacementSettings!["main-share"]);
        var devices = Fields(changed, s => changed = s, [strategy]);
        All(devices, "[data-key=devices] input[type=checkbox]")[0].Change(true);
        Assert.Equal(Rtx.StableId, changed!.Runtime.For(Model).PlacementSettings!["devices"]);

        // A strategy that is no longer installed stays selected and says so.
        var gone = Fields(Settings(new ModelRuntimeOverride { PlacementStrategy = "acme.gpu/replicas" }), _ => { }, [strategy]);
        Assert.Equal("acme.gpu/replicas (unavailable)", One(gone, "select[data-testid=ai-rt-model-strategy]").QuerySelectorAll("option").Last().TextContent.Trim());
        Assert.Contains("plugin missing or disabled", gone.Markup, StringComparison.Ordinal);
    }

    private static ModelRuntimeStatus Card(params ModelInstanceStatus[] instances) => new()
    {
        Ref = Model, DisplayName = "Qwen3 4B", Provider = "local", Resident = true, State = ModelRuntimeStates.Ready, MaxParallel = 1, LoadedAt = Now.AddMinutes(-5),
        LastUsedAt = Now.AddMinutes(-1), Memory = new ModelMemoryEstimate(1L << 30, 3L << 30, 600L << 20, 1), AutoLoad = true,
        Placement = instances.FirstOrDefault()?.Placement, Instances = instances,
    };

    private static ChatRuntimeStatus Status(ModelRuntimeStatus model) => new()
    {
        GeneratedAt = Now, TimeZoneId = "UTC", TimeZoneName = "UTC", MaxConcurrent = 4, MaxQueue = 8, LoadedModels = 1, MaxLoadedModels = 2, MemoryTotalBytes = 32L << 30,
        MemoryBudgetBytes = 24L << 30, AutoLoad = true, Models = [model],
    };

    private static ModelPlacement OnGpu(string name, bool pinned = false) => new()
    {
        Backend = GpuBackends.Vulkan, DeviceName = name, LayersOffloaded = 37, TotalLayers = 37, VramBytes = 3L << 30, ContextLength = 8192, Pinned = pinned,
    };

    [Fact]
    public void The_live_panel_lists_one_instance_in_the_core_and_shows_a_pinned_cpu()
    {
        var cpu = new ModelPlacement { Backend = GpuBackends.Cpu, Reason = GpuFallbackReasons.PinnedCpu, ContextLength = 8192, Pinned = true };
        var model = Card(new ModelInstanceStatus { Id = "0", State = ModelRuntimeStates.Ready, MaxParallel = 1, Placement = cpu, Target = "CPU (pinned)" }) with
        {
            DevicePin = ModelDevicePins.Cpu,
        };
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(model)));
        Assert.Equal("CPU · pinned", One(cut, "[data-testid=runtime-device]").TextContent.Trim());
        Assert.Empty(All(cut, "[data-testid=runtime-device-warning]"));
        Assert.Equal("Pinned: CPU", One(cut, "[data-testid=runtime-pinned]").TextContent.Trim());
        var instances = One(cut, "[data-testid=runtime-instances]");
        Assert.Equal("1", instances.GetAttribute("data-count"));
        Assert.Contains("Instances (1)", instances.TextContent, StringComparison.Ordinal);
        Assert.Equal("CPU · pinned", One(cut, "[data-testid=runtime-instance-device]").TextContent.Trim());
        // One instance: no share of the questions.
        Assert.Empty(All(cut, "[data-testid=runtime-instance-share]"));
        Assert.Empty(All(cut, "[data-testid=runtime-pin-fallback]"));
        Assert.Empty(All(cut, "[data-testid=runtime-placement-fallback]"));
    }

    [Fact]
    public void Replicas_of_a_placement_plugin_are_listed_with_their_device_share_and_status_rows()
    {
        var model = Card(
            new ModelInstanceStatus
            {
                Id = "0", State = ModelRuntimeStates.Generating, Running = 1, MaxParallel = 1, QueueShare = 0.5, Placement = OnGpu("NVIDIA GeForce RTX 5080 Laptop GPU"),
                TokensPerSecondNow = 61.2, PluginRows = [new PlacementStatusItem("Replica", "busy")],
            },
            new ModelInstanceStatus
            {
                Id = "1", State = ModelRuntimeStates.Ready, MaxParallel = 1, QueueShare = 0.5, Placement = OnGpu("NVIDIA GeForce RTX 4070"), LastTokensPerSecond = 40.1,
            }) with
        {
            State = ModelRuntimeStates.Generating, Running = 1, PlacementStrategy = "acme.gpu/replicas", PlacementStrategyName = "Replicas",
            PluginRows = [new PlacementStatusItem("Routing", "least busy")],
        };
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(model)));
        var rows = All(cut, "[data-testid=runtime-instance]");
        Assert.Equal(["0", "1"], rows.Select(r => r.GetAttribute("data-instance")));
        Assert.Equal(["RTX 5080", "RTX 4070"], All(cut, "[data-testid=runtime-instance-device]").Select(d => d.TextContent.Trim()));
        Assert.All(All(cut, "[data-testid=runtime-instance-share]"), s => Assert.Equal("50 % of the questions", s.TextContent.Trim()));
        Assert.Contains("61.2 tokens/s", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Equal("Replica: busy", One(cut, "[data-testid=runtime-instance-plugin-row]").TextContent.Trim());
        Assert.Equal("Placement: Replicas", One(cut, "[data-testid=runtime-strategy]").TextContent.Trim());
        var row = One(cut, "[data-testid=runtime-plugin-row]");
        Assert.Equal(("Routing", "least busy"), (row.QuerySelector("dt")!.TextContent.Trim(), row.QuerySelector("dd")!.TextContent.Trim()));
        // Two instances with one chat each: two slots.
        Assert.Equal("1 of 2 running · 0 waiting", One(cut, "[data-testid=runtime-chats]").TextContent.Trim());
        Assert.Equal(2, All(cut, "[data-testid=runtime-slots] .ci-rt-slot").Count);
    }

    [Fact]
    public void The_card_says_when_a_pinned_gpu_or_a_placement_plugin_cannot_be_used()
    {
        var model = Card(new ModelInstanceStatus { Id = "0", State = ModelRuntimeStates.Ready, MaxParallel = 1, Placement = OnGpu("NVIDIA GeForce RTX 5080 Laptop GPU") }) with
        {
            DevicePin = "gpu:pci:0000:c5:00.0", DevicePinName = "AMD Radeon(TM) 890M Graphics",
            PinNotice = new DevicePinNotice(GpuFallbackReasons.DeviceInitFailed, "AMD Radeon(TM) 890M Graphics", "pci:0000:c5:00.0",
                "The pinned GPU 'AMD Radeon(TM) 890M Graphics' cannot be used: llama.cpp's Vulkan backend did not initialize it. Automatic placement is used."),
            PlacementStrategy = "acme.gpu/split",
            PlacementFallback = new PlacementFallback(PlacementFallbackReasons.Unavailable, "acme.gpu/split", "Acme GPU", "not installed, disabled or not approved"),
        };
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(model)));
        var pin = One(cut, "[data-testid=runtime-pin-fallback]");
        Assert.Equal(GpuFallbackReasons.DeviceInitFailed, pin.GetAttribute("data-reason"));
        Assert.Equal("Pinned to Radeon 890M, running on RTX 5080", One(cut, "[data-testid=runtime-pin-title]").TextContent.Trim());
        Assert.Equal("llama.cpp's Vulkan backend could not initialize the GPU.", One(cut, "[data-testid=runtime-pin-reason]").TextContent.Trim());
        Assert.Contains("did not initialize it", pin.QuerySelector("details")!.TextContent, StringComparison.Ordinal);
        Assert.Equal(RuntimeSettingAnchors.InPage(RuntimeSettingAnchors.ModelDevice(Model)), One(cut, "[data-testid=runtime-pin-link]").GetAttribute("href"));
        Assert.Equal("Pinned: Radeon 890M", One(cut, "[data-testid=runtime-pinned]").TextContent.Trim());
        var plugin = One(cut, "[data-testid=runtime-placement-fallback]");
        Assert.Contains("Plugin Acme GPU unavailable: using automatic placement.", plugin.TextContent, StringComparison.Ordinal);
        // The strategy badge is not shown while the plugin is not used.
        Assert.Empty(All(cut, "[data-testid=runtime-strategy]"));

        // The backend's notice (llama.cpp did not initialize the pinned GPU at load) is shown the same way.
        var fromBackend = Card(new ModelInstanceStatus
        {
            Id = "0", State = ModelRuntimeStates.Ready, MaxParallel = 1,
            Placement = OnGpu("NVIDIA GeForce RTX 5080 Laptop GPU") with { Notice = GpuFallbackReasons.DeviceInitFailed, NoticeDetail = "did not initialize the 890M" },
        }) with { DevicePin = "gpu:pci:0000:c5:00.0", DevicePinName = "AMD Radeon(TM) 890M Graphics" };
        var backend = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(fromBackend)));
        Assert.Contains("did not initialize the 890M", One(backend, "[data-testid=runtime-pin-fallback]").TextContent, StringComparison.Ordinal);
    }

    private const string IgpuPin = "gpu:pci:0000:c5:00.0";
    private const string IgpuName = "AMD Radeon(TM) 890M Graphics";
    private const string RtxName = "NVIDIA GeForce RTX 5080 Laptop GPU";
    private const string LoadFailedOnPin = "Loading the model onto this GPU failed (often too little video memory).";

    /// <summary>The card's pin banner: its title (where the model runs), its reason and the reason's code; null without a banner.</summary>
    private (string Title, string? Reason, string? Code)? PinBanner(ModelRuntimeStatus model)
    {
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(model)));
        if (All(cut, "[data-testid=runtime-pin-fallback]") is not [var banner]) return null;
        return (One(cut, "[data-testid=runtime-pin-title]").TextContent.Trim(), banner.QuerySelector("[data-testid=runtime-pin-reason]")?.TextContent.Trim(),
            banner.GetAttribute("data-reason"));
    }

    private static ModelRuntimeStatus PinnedToIgpu(ModelPlacement? placement, string state = ModelRuntimeStates.Ready, DevicePinNotice? notice = null) =>
        (placement is null
            ? Card() with { State = state, LoadedAt = null }
            : Card(new ModelInstanceStatus { Id = "0", State = state, MaxParallel = 1, Placement = placement }) with { State = state })
        with { DevicePin = IgpuPin, DevicePinName = IgpuName, PinNotice = notice };

    private static ModelPlacement OnCpu(string? reason = null) => new() { Backend = GpuBackends.Cpu, TotalLayers = 37, ContextLength = 8192, Reason = reason };

    /// <summary>
    /// The banner's title says where the model runs and its reason only why the pinned GPU is not used, so the two agree whatever the
    /// fallback is (the pinned GPU used, another GPU, the CPU, not loaded). Seen with a pinned integrated GPU that failed to load: "Pinned to
    /// Radeon 890M, running on RTX 5080" with the reason "... it runs on the CPU".
    /// </summary>
    [Fact]
    public void The_pin_banner_title_and_reason_agree_on_where_the_model_runs()
    {
        // The pinned GPU is usable and used: no banner.
        Assert.Null(PinBanner(PinnedToIgpu(OnGpu(IgpuName, pinned: true) with { DeviceId = Igpu.StableId })));

        // The pinned GPU failed to load, the automatic placement runs the model on another GPU: no word about the CPU.
        var otherGpu = PinBanner(PinnedToIgpu(OnGpu(RtxName) with
        {
            Notice = GpuFallbackReasons.LoadFailed, NoticeDetail = "The pinned GPU 'AMD Radeon(TM) 890M Graphics' could not be used (load-failed: vk::DeviceLostError).",
        }));
        Assert.Equal(("Pinned to Radeon 890M, running on RTX 5080", LoadFailedOnPin, GpuFallbackReasons.LoadFailed), otherGpu);
        Assert.DoesNotContain("CPU", otherGpu!.Value.Reason!, StringComparison.Ordinal);

        // The failure is remembered: the runtime's pin notice before the load, the automatic placement on the other GPU.
        var remembered = PinBanner(PinnedToIgpu(OnGpu(RtxName),
            notice: new DevicePinNotice(GpuFallbackReasons.LoadFailed, IgpuName, Igpu.StableId, "Loading failed on this device before.")));
        Assert.Equal(("Pinned to Radeon 890M, running on RTX 5080", LoadFailedOnPin, GpuFallbackReasons.LoadFailed), remembered);

        // A GPU llama.cpp cannot use at all (a software renderer, too old) is pinned: the reason is about that GPU, not "no GPU".
        var unsupported = PinBanner(PinnedToIgpu(OnGpu(RtxName),
            notice: new DevicePinNotice(GpuFallbackReasons.NoDevice, IgpuName, Igpu.StableId, "Vulkan 1.1")));
        Assert.Equal(("Pinned to Radeon 890M, running on RTX 5080", "llama.cpp cannot use this GPU (a software renderer, or older than Vulkan 1.2).",
            GpuFallbackReasons.NoDevice), unsupported);

        // The pinned GPU failed and no other GPU could take the model: the title says CPU, the reason does not contradict it.
        var cpu = PinBanner(PinnedToIgpu(OnCpu(GpuFallbackReasons.NoMemory) with { Notice = GpuFallbackReasons.LoadFailed, NoticeDetail = "load failed" }));
        Assert.Equal(("Pinned to Radeon 890M, running on CPU", LoadFailedOnPin, GpuFallbackReasons.LoadFailed), cpu);

        // A machine without any GPU (the pinned one is gone): the CPU, and the automatic choice is named as such.
        var noGpu = PinBanner(PinnedToIgpu(OnCpu(GpuFallbackReasons.NoDevice),
            notice: new DevicePinNotice(GpuFallbackReasons.DeviceMissing, IgpuName, Igpu.StableId, "The pinned GPU was not found.")));
        Assert.Equal(("Pinned to Radeon 890M, running on CPU", "The selected GPU was not found; the automatic choice is used.", GpuFallbackReasons.DeviceMissing), noGpu);

        // Not loaded: it runs nowhere yet, so neither the title nor the reason names a device it runs on.
        var notLoaded = PinBanner(PinnedToIgpu(null, ModelRuntimeStates.NotLoaded,
            new DevicePinNotice(GpuFallbackReasons.LoadFailed, IgpuName, Igpu.StableId, "Loading failed on this device before.")));
        Assert.Equal(("Pinned to Radeon 890M, but it cannot be used now", LoadFailedOnPin, GpuFallbackReasons.LoadFailed), notLoaded);

        // Pinned to the CPU but running on a GPU: the title says it, there is no GPU reason.
        var cpuPinned = PinBanner(Card(new ModelInstanceStatus { Id = "0", State = ModelRuntimeStates.Ready, MaxParallel = 1, Placement = OnGpu(RtxName) })
            with { DevicePin = ModelDevicePins.Cpu });
        Assert.Equal(("Pinned to CPU, running on RTX 5080", null, null), cpuPinned);
    }

    /// <summary>In every UI language a pinned GPU that failed gets the pin's own text where the GPU status's text names an outcome.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void The_pin_reason_names_no_outcome_in_every_language(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        var localizer = context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();
        foreach (var reason in new[] { GpuFallbackReasons.LoadFailed, GpuFallbackReasons.NoDevice })
        {
            var pin = localizer["AiPinReason_" + reason.Replace('-', '_')];
            Assert.False(pin.ResourceNotFound, reason);
            Assert.Equal(pin.Value, ModelDeviceIssue.ReasonText(localizer, reason));
            Assert.NotEqual(localizer["AiGpuReason_" + reason.Replace('-', '_')].Value, pin.Value);
        }
        // The other reasons keep the GPU status's text; an unknown code is shown as it is.
        Assert.Equal(localizer["AiGpuReason_device_init_failed"].Value, ModelDeviceIssue.ReasonText(localizer, GpuFallbackReasons.DeviceInitFailed));
        Assert.Equal("something-new", ModelDeviceIssue.ReasonText(localizer, "something-new"));
    }

    public static TheoryData<string> Languages() => new(UiLanguages.All.Select(l => l.Code));
}
