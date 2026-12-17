// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.Shared.Chat;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// GPU acceleration in the UI: the status (GPU or CPU, device, layers, video memory, threads, self-test, the localized fallback reason with its
/// detail and Retry GPU), the settings (Auto/Off, detected devices, a saved device that is gone, layers) and the accelerator in an answer's
/// metrics line.
/// </summary>
public sealed class GpuUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public GpuUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static readonly GpuDevice Discrete = new()
    {
        Index = 0, Name = "NVIDIA GeForce RTX 5080 Laptop GPU", Kind = GpuDeviceKind.Discrete, MemoryBytes = 16L << 30, FreeMemoryBytes = 12L << 30, ApiVersion = "1.4.325",
    };

    private static readonly GpuDevice Integrated = new()
    {
        Index = 1, Name = "AMD Radeon(TM) 890M Graphics", Kind = GpuDeviceKind.Integrated, MemoryBytes = 512L << 20, ApiVersion = "1.3.302",
    };

    [Fact]
    public void The_status_shows_the_gpu_device_layers_memory_threads_and_self_test()
    {
        var cut = context.Render<GpuAccelerationStatus>(p => p.Add(s => s.Status, new AccelerationStatus
        {
            Backend = GpuBackends.Vulkan, Effective = true, DeviceName = Discrete.Name, DeviceKind = GpuDeviceKind.Discrete, LayersOffloaded = 37, TotalLayers = 37,
            VramUsedBytes = 3L << 30, VramFreeBytes = 9L << 30, VramTotalBytes = 16L << 30, Threads = 4, Devices = [Discrete, Integrated], Probed = true,
            SelfTest = new GpuSelfTest { Device = Discrete.Name, Passed = true, AllLayers = true, GpuTokensPerSecond = 151.4, CpuTokensPerSecond = 24.4 },
        }));
        var root = One(cut, "[data-testid=gpu-status]");
        Assert.Equal(("vulkan", "true"), (root.GetAttribute("data-backend"), root.GetAttribute("data-effective")));
        Assert.Equal("GPU (Vulkan)", One(cut, "[data-testid=gpu-backend]").TextContent.Trim());
        Assert.Contains("in use by the loaded model", root.TextContent, StringComparison.Ordinal);
        Assert.Equal("NVIDIA GeForce RTX 5080 Laptop GPU · discrete", One(cut, "[data-testid=gpu-device]").TextContent.Trim());
        Assert.Equal("37 of 37", One(cut, "[data-testid=gpu-layers]").TextContent.Trim());
        Assert.Equal("3 GB used · 9 GB free of 16 GB", One(cut, "[data-testid=gpu-vram]").TextContent.Trim().Replace(".0", "", StringComparison.Ordinal));
        Assert.Equal("4", One(cut, "[data-testid=gpu-threads]").TextContent.Trim());
        Assert.Equal("GPU 151.4 · CPU 24.4 tokens/s", One(cut, "[data-testid=gpu-selftest]").TextContent.Trim());
        Assert.Equal(2, All(cut, "[data-testid=gpu-device-item]").Count);
        Assert.Contains("integrated (shared memory)", One(cut, "[data-testid=gpu-devices]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=gpu-reason]"));
        Assert.Empty(All(cut, "[data-testid=gpu-retry]"));
    }

    [Fact]
    public void The_status_explains_a_cpu_fallback_and_offers_retry()
    {
        var retried = 0;
        var cut = context.Render<GpuAccelerationStatus>(p => p.Add(s => s.Status, new AccelerationStatus
            {
                Backend = GpuBackends.Cpu, Effective = true, Threads = 12, Reason = GpuFallbackReasons.SlowerThanCpu, CanRetry = true, Probed = true,
                ReasonDetail = "Small GPU: 9.1 tokens/s on the GPU, 22.0 tokens/s on the CPU.", DeviceName = "Small GPU",
            })
            .Add(s => s.OnRetry, () => retried++));
        Assert.Equal("CPU", One(cut, "[data-testid=gpu-backend]").TextContent.Trim());
        var reason = One(cut, "[data-testid=gpu-reason]");
        Assert.Equal("slower-than-cpu", reason.GetAttribute("data-reason"));
        Assert.Contains("The GPU was clearly slower than the CPU in the self-test.", reason.TextContent, StringComparison.Ordinal);
        Assert.Contains("9.1 tokens/s on the GPU", One(cut, "[data-testid=gpu-reason-detail]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=gpu-layers]"));
        One(cut, "[data-testid=gpu-retry]").Click();
        Assert.Equal(1, retried);

        // Every reason has a text in every language (no raw code shown).
        foreach (var code in GpuFallbackReasons.All)
        {
            var shown = context.Render<GpuAccelerationStatus>(p => p.Add(s => s.Status, new AccelerationStatus { Reason = code, Probed = true }));
            Assert.NotEqual(code, One(shown, "[data-testid=gpu-reason] span").TextContent.Trim());
        }
        // Before the first probe of an enabled chat: a hint, no reason.
        var unprobed = context.Render<GpuAccelerationStatus>(p => p.Add(s => s.Status, new AccelerationStatus()));
        Assert.Contains("detected when the chat is enabled", One(unprobed, "[data-testid=gpu-not-probed]").TextContent, StringComparison.Ordinal);
        Assert.Contains("planned for the next load", One(unprobed, "[data-testid=gpu-status]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_settings_offer_auto_off_the_detected_devices_and_the_layers()
    {
        ChatSettings? changed = null;
        var settings = new ChatSettings { GpuDevice = "eGPU that is unplugged" };
        var cut = context.Render<GpuSettingsFields>(p => p.Add(f => f.Settings, settings).Add(f => f.Devices, [Discrete, Integrated,
                new GpuDevice { Index = 2, Name = "llvmpipe", Kind = GpuDeviceKind.Cpu, Supported = false }])
            .Add(f => f.SettingsChanged, s => changed = s).Add(f => f.Error, key => key == "GpuLayers" ? "The value must be between 0 and 1000." : null));
        var mode = One(cut, "select[data-testid=ai-gpu-mode]");
        Assert.Equal(["Auto (GPU when it helps, else CPU)", "Off (CPU only)"], mode.QuerySelectorAll("option").Select(o => o.TextContent.Trim()));
        var device = One(cut, "select[data-testid=ai-gpu-device]");
        // Automatic, the usable devices (not the software renderer) and the saved device that is not detected now.
        Assert.Equal(["Automatic (a discrete GPU first, then the most free memory)", Discrete.Name, Integrated.Name, "eGPU that is unplugged (not detected)"],
            device.QuerySelectorAll("option").Select(o => o.TextContent.Trim()));
        Assert.Contains("The value must be between 0 and 1000.", cut.Markup, StringComparison.Ordinal);

        mode.Change(GpuAccelerationModes.Off);
        Assert.Equal(GpuAccelerationModes.Off, changed!.GpuAcceleration);
        var off = context.Render<GpuSettingsFields>(p => p.Add(f => f.Settings, settings with { GpuAcceleration = GpuAccelerationModes.Off }));
        Assert.True(One(off, "select[data-testid=ai-gpu-device]").HasAttribute("disabled"));
        Assert.True(One(off, "[data-testid=ai-gpu-layers]").HasAttribute("disabled"));
        Assert.Contains("0 = automatic", off.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void An_answer_says_where_it_was_computed()
    {
        ChatMessageView Answer(string? accelerator) => new()
        {
            Id = 7, Role = ChatRoles.Assistant, Content = "Fine.", Status = ChatMessageStatus.Complete, Model = "local:qwen3-4b-q4km", PromptTokens = 20,
            CompletionTokens = 40, DurationMs = 1200, FirstTokenMs = 300, Accelerator = accelerator,
        };
        var gpu = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer("vulkan:NVIDIA GeForce RTX 5080 Laptop GPU")));
        var label = One(gpu, "[data-testid=chat-accelerator]");
        // The device name stays left-to-right; the separator before it belongs to the line, so it sits between the two in Arabic too.
        Assert.Equal("GPU · RTX 5080", label.TextContent.Trim());
        Assert.Equal("ltr", label.GetAttribute("dir"));
        Assert.Equal("NVIDIA GeForce RTX 5080 Laptop GPU", label.GetAttribute("title"));
        Assert.Contains(" · GPU · RTX 5080", One(gpu, "[data-testid=chat-metrics]").TextContent, StringComparison.Ordinal);
        var cpu = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer("cpu")));
        Assert.Equal("CPU", One(cpu, "[data-testid=chat-accelerator]").TextContent.Trim());
        // Endpoint models and older answers: nothing.
        Assert.Empty(All(context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer(null))), "[data-testid=chat-accelerator]"));
    }

    [Fact]
    public void On_an_accelerated_platform_the_platform_note_is_behind_an_info_button()
    {
        var cut = context.Render<GpuAccelerationStatus>(p => p
            .Add(s => s.Status, new AccelerationStatus { Backend = GpuBackends.Vulkan, Effective = true, DeviceName = Discrete.Name })
            .Add(s => s.PlatformAccelerated, true));
        Assert.Empty(All(cut, "[data-testid=gpu-platform-unsupported]"));
        Assert.Empty(All(cut, "[data-testid=gpu-platform-text]"));
        var button = One(cut, "[data-testid=gpu-platform-info]");
        Assert.Equal("Which systems have GPU acceleration?", button.GetAttribute("aria-label"));
        // A disclosure (aria-expanded); aria-controls names the note only while it is on the page (WCAG 4.1.2: no dangling id).
        Assert.Equal("false", button.GetAttribute("aria-expanded"));
        Assert.Null(button.GetAttribute("aria-pressed"));
        Assert.Null(button.GetAttribute("aria-controls"));

        button.Click();
        var text = One(cut, "[data-testid=gpu-platform-text]");
        Assert.Contains("Windows and Linux on x64", text.TextContent, StringComparison.Ordinal);
        Assert.Equal("true", One(cut, "[data-testid=gpu-platform-info]").GetAttribute("aria-expanded"));
        Assert.Equal(text.Id, One(cut, "[data-testid=gpu-platform-info]").GetAttribute("aria-controls"));
    }

    [Theory]
    [InlineData(null)] // macOS / ARM64 with GPU acceleration switched off: no reason from the runtime, the note is still shown
    [InlineData(GpuFallbackReasons.Off)]
    public void On_a_platform_without_gpu_build_the_note_is_shown_without_an_info_button(string? reason)
    {
        var cut = context.Render<GpuAccelerationStatus>(p => p
            .Add(s => s.Status, new AccelerationStatus { Reason = reason, Probed = true })
            .Add(s => s.PlatformAccelerated, false));
        Assert.Contains("not available on this system", One(cut, "[data-testid=gpu-platform-unsupported]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=gpu-platform-info]"));
    }

    [Fact]
    public void The_no_backend_reason_is_not_repeated_by_the_platform_note()
    {
        var cut = context.Render<GpuAccelerationStatus>(p => p
            .Add(s => s.Status, new AccelerationStatus { Reason = GpuFallbackReasons.NoBackend, Probed = true })
            .Add(s => s.PlatformAccelerated, true)); // e.g. the Linux x64 container image (built without Vulkan)
        Assert.NotNull(One(cut, "[data-testid=gpu-reason]"));
        Assert.Empty(All(cut, "[data-testid=gpu-platform-unsupported]"));
        Assert.Empty(All(cut, "[data-testid=gpu-platform-info]"));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
