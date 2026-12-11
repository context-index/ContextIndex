// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.Shared.Chat;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// A model's own device on its card: the options (Automatic with what it means now, CPU only, every detected GPU with kind and free memory,
/// unusable GPUs disabled with the reason, a pinned GPU that is not detected), the reload prompt after a change of a loaded model, the note
/// while it answers, the warning when a model runs elsewhere than pinned, the card of the live panel, and the settings form following a
/// device changed on a card.
/// </summary>
public sealed class ModelDeviceSelectTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private const string Model = "local:qwen3-4b";

    private static readonly GpuDevice Rtx = new()
    {
        Index = 0, Name = "NVIDIA GeForce RTX 5080 Laptop GPU", Kind = GpuDeviceKind.Discrete, MemoryBytes = 16L << 30, FreeMemoryBytes = 15L << 30, ApiVersion = "1.4.325",
        VendorId = 0x10DE, Uuid = "8f3a0c1e5b7d4e2f9a6b3c8d1e0f2a4b",
    };

    private static readonly GpuDevice Igpu = new()
    {
        Index = 1, Name = "AMD Radeon(TM) 890M Graphics", Kind = GpuDeviceKind.Integrated, MemoryBytes = 512L << 20, ApiVersion = "1.3.302", VendorId = 0x1002,
        PciAddress = "0000:c5:00.0",
    };

    private static readonly GpuDevice Old = new() { Index = 2, Name = "Radeon HD 7970", Kind = GpuDeviceKind.Discrete, MemoryBytes = 2L << 30, ApiVersion = "1.1.0", Supported = false, PciAddress = "0000:03:00.0" };
    private static readonly GpuDevice Software = new() { Index = 3, Name = "llvmpipe", Kind = GpuDeviceKind.Cpu, MemoryBytes = 1L << 30, Supported = false };

    public ModelDeviceSelectTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private IRenderedComponent<ModelDeviceSelect> Render(string? device = null, string? name = null, ChatSettings? settings = null, ModelRuntimeStatus? status = null,
        Action<string?>? changed = null, Action? reload = null) =>
        context.Render<ModelDeviceSelect>(p => p
            .Add(s => s.Model, Model).Add(s => s.Device, device).Add(s => s.DeviceName, name).Add(s => s.Settings, settings ?? new ChatSettings())
            .Add(s => s.Devices, [Rtx, Igpu, Old, Software]).Add(s => s.Status, status)
            .Add(s => s.OnChange, v => changed?.Invoke(v)).Add(s => s.OnReload, () => reload?.Invoke()));

    private static ModelRuntimeStatus Loaded(string? pin, string? pinName, ModelPlacement placement, string state = ModelRuntimeStates.Ready, bool pending = false) => new()
    {
        Ref = Model, Provider = "local", Resident = true, State = state, Running = state == ModelRuntimeStates.Generating ? 1 : 0, MaxParallel = 1, Placement = placement,
        DevicePin = pin, DevicePinName = pinName, DevicePending = pending,
    };

    private static ModelPlacement OnGpu(GpuDevice gpu, bool pinned = false) => new()
    {
        Backend = GpuBackends.Vulkan, DeviceName = gpu.Name, DeviceId = gpu.StableId, LayersOffloaded = 37, TotalLayers = 37, ContextLength = 8192, Pinned = pinned,
    };

    [Fact]
    public void The_dropdown_offers_automatic_with_its_current_choice_cpu_only_and_every_gpu_with_kind_and_free_memory()
    {
        string? changed = "unset";
        var cut = Render(changed: v => changed = v);
        var select = One(cut, "select[data-testid=model-device-select]");
        var options = select.QuerySelectorAll("option");
        Assert.Equal(["Automatic (follows the global setting: RTX 5080)", "CPU only", "RTX 5080 · discrete · 15.0 GB free",
                "Radeon 890M · integrated (shared memory) · 512.0 MB", "Radeon HD 7970 · discrete · 2.0 GB · not usable: needs Vulkan 1.2 or later (has 1.1.0)",
                "llvmpipe · software renderer · 1.0 GB · not usable: software renderer"],
            options.Select(o => o.TextContent.Trim()));
        Assert.Equal(["", ModelDevicePins.Cpu, "gpu:uuid:8f3a0c1e5b7d4e2f9a6b3c8d1e0f2a4b", "gpu:pci:0000:c5:00.0", "gpu:pci:0000:03:00.0", "gpu:" + Software.StableId],
            options.Select(o => o.GetAttribute("value")));
        // Unusable GPUs are listed, but cannot be chosen.
        Assert.Equal([false, false, false, false, true, true], options.Select(o => o.HasAttribute("disabled")));
        Assert.Equal("", One(cut, "[data-testid=model-device]").GetAttribute("data-value"));
        Assert.Empty(All(cut, "[data-testid=model-device-reload-prompt]"));
        Assert.Empty(All(cut, "[data-testid=model-device-mismatch]"));

        select.Change("gpu:pci:0000:c5:00.0");
        Assert.Equal("gpu:pci:0000:c5:00.0", changed);
        var pinned = Render("gpu:pci:0000:c5:00.0", Igpu.Name, changed: v => changed = v);
        Assert.Equal("gpu:pci:0000:c5:00.0", One(pinned, "[data-testid=model-device]").GetAttribute("data-value"));
        One(pinned, "select[data-testid=model-device-select]").Change("");
        Assert.Null(changed);

        // Automatic says what it means now: the default GPU chosen for all models, or the CPU while GPU acceleration is off.
        var global = Render(settings: new ChatSettings { GpuDevice = Igpu.Name });
        Assert.Equal("Automatic (follows the global setting: Radeon 890M)", One(global, "select option").TextContent.Trim());
        var off = Render(settings: new ChatSettings { GpuAcceleration = GpuAccelerationModes.Off });
        Assert.Equal("Automatic (follows the global setting: CPU, GPU acceleration is off)", One(off, "select option").TextContent.Trim());
    }

    [Fact]
    public void A_pinned_gpu_that_is_not_detected_stays_selected_as_not_detected()
    {
        var cut = Render("gpu:uuid:99999999999999999999999999999999", "Unplugged eGPU");
        var select = One(cut, "select[data-testid=model-device-select]");
        var last = select.QuerySelectorAll("option").Last();
        Assert.Equal(("Unplugged eGPU (not detected)", "gpu:uuid:99999999999999999999999999999999"), (last.TextContent.Trim(), last.GetAttribute("value")));
        Assert.True(last.HasAttribute("selected"));
    }

    [Fact]
    public void After_a_change_a_loaded_idle_model_offers_reload_and_an_answering_model_says_it_applies_after_the_answers()
    {
        var reloads = 0;
        var idle = Render(ModelDevicePins.Cpu, status: Loaded(ModelDevicePins.Cpu, null, OnGpu(Rtx), pending: true), reload: () => reloads++);
        var prompt = One(idle, "[data-testid=model-device-reload-prompt]");
        Assert.Contains("Reload now to apply the new device.", prompt.TextContent, StringComparison.Ordinal);
        // Not a warning: the change is pending, not a failed pin.
        Assert.Empty(All(idle, "[data-testid=model-device-mismatch]"));
        One(idle, "[data-testid=model-device-reload]").Click();
        Assert.Equal(1, reloads);

        var answering = Render(ModelDevicePins.Cpu, status: Loaded(ModelDevicePins.Cpu, null, OnGpu(Rtx), ModelRuntimeStates.Generating, pending: true));
        Assert.Equal("Applies after the current answers finish.", One(answering, "[data-testid=model-device-after-answers]").TextContent.Trim());
        Assert.Empty(All(answering, "[data-testid=model-device-reload]"));

        // Loaded with the current setting: nothing to do.
        var current = Render(ModelDevicePins.Cpu, status: Loaded(ModelDevicePins.Cpu, null, new ModelPlacement { Backend = GpuBackends.Cpu, Reason = GpuFallbackReasons.PinnedCpu, Pinned = true }));
        Assert.Empty(All(current, "[data-testid=model-device-reload-prompt]"));
        Assert.Empty(All(current, "[data-testid=model-device-after-answers]"));
        Assert.Empty(All(current, "[data-testid=model-device-mismatch]"));
    }

    [Fact]
    public void A_model_running_elsewhere_than_pinned_shows_a_prominent_warning_with_the_reason_and_a_link()
    {
        var pin = ModelDevicePins.Gpu(Igpu);
        // No notice from the runtime or the backend (the card shows none): the warning gives the reason itself.
        var silent = Render(pin, Igpu.Name, status: Loaded(pin, Igpu.Name, new ModelPlacement { Backend = GpuBackends.Cpu, Reason = GpuFallbackReasons.NoMemory }));
        var warning = One(silent, "[data-testid=model-device-mismatch]");
        Assert.Equal("alert", warning.GetAttribute("role"));
        Assert.Equal(GpuFallbackReasons.NoMemory, warning.GetAttribute("data-reason"));
        Assert.Contains("Pinned to Radeon 890M, running on CPU", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("Not a single layer fits into the free video memory.", warning.TextContent, StringComparison.Ordinal);
        Assert.Equal("#" + One(silent, "select[data-testid=model-device-select]").Id, One(silent, "[data-testid=model-device-fix]").GetAttribute("href"));

        // The backend's notice: the warning says where it runs, why and the detail (outside a card it is the only place that says it).
        var status = Loaded(pin, Igpu.Name, OnGpu(Rtx) with
        {
            Notice = GpuFallbackReasons.NoMemory,
            NoticeDetail = "The integrated GPU shares the system memory: 1.2 GB of 32 GB are free (86 % used), less than the model needs.",
        });
        var explained = One(Render(pin, Igpu.Name, status: status), "[data-testid=model-device-mismatch]");
        Assert.Equal(GpuFallbackReasons.NoMemory, explained.GetAttribute("data-reason"));
        Assert.Contains("Pinned to Radeon 890M, running on RTX 5080", explained.TextContent, StringComparison.Ordinal);
        Assert.Contains("86 % used", explained.TextContent, StringComparison.Ordinal);

        // The pinned GPU failed to load and another GPU took the model: the reason does not claim the CPU.
        var otherGpu = One(Render(pin, Igpu.Name, status: Loaded(pin, Igpu.Name, OnGpu(Rtx) with { Notice = GpuFallbackReasons.LoadFailed, NoticeDetail = "vk::DeviceLostError" })),
            "[data-testid=model-device-mismatch]");
        Assert.Contains("Pinned to Radeon 890M, running on RTX 5080", otherGpu.TextContent, StringComparison.Ordinal);
        Assert.Contains("Loading the model onto this GPU failed (often too little video memory).", otherGpu.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("runs on the CPU", otherGpu.TextContent, StringComparison.Ordinal);

        // The runtime's pin notice (missing or unusable before the load) and the CPU: also said.
        var onCpu = Render(pin, Igpu.Name, status: Loaded(pin, Igpu.Name, new ModelPlacement { Backend = GpuBackends.Cpu }) with
        {
            PinNotice = new DevicePinNotice(GpuFallbackReasons.DeviceMissing, Igpu.Name, Igpu.StableId, "The pinned GPU was not found."),
        });
        Assert.Contains("Pinned to Radeon 890M, running on CPU", One(onCpu, "[data-testid=model-device-mismatch]").TextContent, StringComparison.Ordinal);
        var cpuPinned = Render(ModelDevicePins.Cpu, status: Loaded(ModelDevicePins.Cpu, null, OnGpu(Rtx)));
        Assert.Contains("Pinned to CPU, running on RTX 5080", One(cpuPinned, "[data-testid=model-device-mismatch]").TextContent, StringComparison.Ordinal);

        // Where it is pinned: no warning.
        var there = Render(pin, Igpu.Name, status: Loaded(pin, Igpu.Name, OnGpu(Igpu, pinned: true)));
        Assert.Empty(All(there, "[data-testid=model-device-mismatch]"));
    }

    [Fact]
    public void The_live_panel_shows_the_selector_on_each_card_of_a_model_in_memory()
    {
        var model = Loaded(ModelDevicePins.Gpu(Rtx), Rtx.Name, OnGpu(Rtx, pinned: true)) with { DisplayName = "Qwen3 4B", Instances = [] };
        var status = new ChatRuntimeStatus { GeneratedAt = DateTimeOffset.UtcNow, TimeZoneId = "UTC", TimeZoneName = "UTC", Models = [model] };
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, status)
            .Add<ModelDeviceSelect, ModelRuntimeStatus>(s => s.DeviceEditor, m => c => c.Add(x => x.Model, m.Ref).Add(x => x.Device, m.DevicePin)
                .Add(x => x.DeviceName, m.DevicePinName).Add(x => x.Settings, new ChatSettings()).Add(x => x.Devices, [Rtx, Igpu]).Add(x => x.Status, m)));
        var card = One(cut, "[data-testid=runtime-model]");
        Assert.Equal(ModelDevicePins.Gpu(Rtx), card.QuerySelector("[data-testid=model-device]")!.GetAttribute("data-value"));
        // Without the editor (not an administrator's page): no selector.
        var plain = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, status));
        Assert.Empty(All(plain, "[data-testid=model-device]"));
    }

    [Fact]
    public void The_settings_form_follows_a_device_changed_on_a_card_but_keeps_an_unsaved_edit()
    {
        static ChatSettings With(params (string Model, string? Device, int? Parallel)[] models) => new()
        {
            Runtime = new ChatRuntimeSettings
            {
                Models = models.ToDictionary(m => m.Model, m => new ModelRuntimeOverride { Device = m.Device, MaxParallelChats = m.Parallel }, StringComparer.Ordinal),
            },
        };
        var before = With(("local:a", null, 2), ("local:b", null, null));
        // The form changed b's device and a's parallel chats (unsaved); a card pinned a to the CPU and b to a GPU.
        var draft = With(("local:a", null, 3), ("local:b", "gpu:uuid:x", null));
        var stored = With(("local:a", ModelDevicePins.Cpu, 2), ("local:b", "gpu:uuid:y", null), ("local:c", ModelDevicePins.Cpu, null));
        var merged = ModelDeviceSync.Merge(draft, before, stored);
        Assert.Equal((ModelDevicePins.Cpu, 3), (merged.Runtime.For("local:a").Device, merged.Runtime.For("local:a").MaxParallelChats));
        Assert.Equal("gpu:uuid:x", merged.Runtime.For("local:b").Device);
        Assert.Equal(ModelDevicePins.Cpu, merged.Runtime.For("local:c").Device);
        // Nothing changed: the same draft.
        Assert.Same(draft, ModelDeviceSync.Merge(draft, before, before));
    }
}
