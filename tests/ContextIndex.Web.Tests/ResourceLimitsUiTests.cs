// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Resources;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Administration → Settings → Resource limits: the explanation of what a limit means, the system, feature and device fields with their
/// stable ids, the inherited values, the red warning above 80 %, devices that are not present, the live figures, and the texts in Arabic.
/// </summary>
[Collection(Collection)]
public sealed class ResourceLimitsUiTests : IAsyncDisposable
{
    /// <summary>The resource-limit UI tests share the process-wide policy and NPU evaluators: one collection, never in parallel.</summary>
    public const string Collection = "resource-limits-ui";

    private readonly BunitContext context = TestHost.Create();
    private GpuUtilizationReading reading = GpuUtilizationReading.None;

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    private sealed class Settings(SystemSettings value) : ISettingsStore
    {
        public Task<SystemSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(value.Clone());
        public Task SaveAsync(SystemSettings settings, string? actor, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class Gpus(Func<GpuUtilizationReading> current) : IGpuUtilizationSource
    {
        public GpuUtilizationReading Current => current();
        public IReadOnlyDictionary<string, double> AverageUtilization(TimeSpan window) => new Dictionary<string, double>();
    }

    public ResourceLimitsUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton<IGpuUtilizationSource>(_ => new Gpus(() => reading));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static readonly GpuMetrics Discrete = new()
    {
        Id = "luid:0x00000000_0x0001b2c3", Name = "NVIDIA GeForce RTX 5080 Laptop GPU", Source = "dxcore+pdh", DeviceType = GpuDeviceTypes.Discrete,
        Vendor = GpuVendorCodes.Nvidia, UtilizationPercent = 63, ProcessUtilizationPercent = 41, Luid = "0x00000000_0x0001b2c3", PciAddress = "0000:01:00.0",
    };

    private static readonly GpuMetrics Npu = new()
    {
        Id = "luid:0x00000000_0x0000aaaa", Name = "AMD NPU", Source = "dxcore", Kind = GpuKinds.Npu, DeviceType = GpuDeviceTypes.Npu, Vendor = GpuVendorCodes.Amd,
        HasUtilization = false, Luid = "0x00000000_0x0000aaaa",
    };

    private IRenderedComponent<ResourceLimitsPanel> Render(SystemSettings settings)
    {
        context.Services.AddSingleton<ISettingsStore>(new Settings(settings));
        context.Services.AddScoped<ResourceLimitStatusService>();
        return context.Render<ResourceLimitsPanel>(p => p.Add(c => c.Settings, settings));
    }

    [Fact]
    public void The_section_explains_the_limits_and_shows_every_field_with_its_stable_id()
    {
        var cut = Render(new SystemSettings());
        var section = One(cut, "[data-ui-id='admin.settings.resource-limits']");
        Assert.Contains("Resource limits", section.TextContent, StringComparison.Ordinal);
        var explanation = One(cut, "[data-ui-id='admin.settings.resource-limits.explanation']").TextContent;
        Assert.Contains("the share of time ContextIndex's own work may keep a GPU or NPU busy", explanation, StringComparison.Ordinal);
        Assert.Contains("It cannot limit other applications", explanation, StringComparison.Ordinal);
        Assert.Contains("one thread always stays free", explanation, StringComparison.Ordinal);
        foreach (var id in new[] { "gpu-limit", "cpu-limit", "embedding-gpu", "embedding-cpu", "chat-gpu", "chat-cpu" })
            Assert.NotNull(One(cut, $"input[data-ui-id='admin.settings.resource-limits.{id}']"));
        Assert.Equal("80", One(cut, "#settings-gpu-limit").GetAttribute("value"));
        // Indexing keeps its own CPU limit (Indexing defaults); the section names it.
        Assert.Contains("Indexing: CPU limit 50 %", One(cut, "[data-ui-id='admin.settings.resource-limits.indexing-cpu']").TextContent, StringComparison.Ordinal);
        Assert.Equal("Inherited: 80 %", One(cut, "#settings-embedding-gpu-limit").GetAttribute("placeholder"));
        Assert.NotNull(One(cut, "#settings-background-priority"));
        // Defaults are within the recommendation: no warning. Without a GPU the section says when the GPU limits apply.
        Assert.Empty(All(cut, "[data-testid=resource-limit-warning]"));
        Assert.Contains("The CPU limits always apply.", One(cut, "[data-ui-id='admin.settings.resource-limits.no-devices']").TextContent, StringComparison.Ordinal);
        // The processor is always a device of the general hardware settings (80 % by default).
        var cpu = Assert.Single(All(cut, "[data-testid=resource-limit-device]"));
        Assert.Equal("cpu", cpu.GetAttribute("data-ui-key"));
        Assert.Equal("80", cpu.QuerySelector("#settings-cpu-limit")!.GetAttribute("value"));
        // Use the NPU: shown, but disabled with the reason on a computer without an NPU.
        Assert.True(One(cut, "#settings-use-npu").HasAttribute("disabled"));
        Assert.Equal("Unavailable: this computer has no NPU.", One(cut, "[data-testid=resource-limits-npu-note]").TextContent.Trim());
    }

    [Fact]
    public void Limits_above_eighty_percent_show_a_red_warning_naming_them()
    {
        var cut = Render(new SystemSettings { GpuLimitPercent = 95, ChatCpuLimitPercent = 100 });
        var warning = One(cut, "[data-testid=resource-limit-warning]");
        Assert.Contains("Above the recommended 80 %", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("System default · GPU limit: 95 %", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("Chat CPU limit: no limit", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("can become slow or stutter", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("ci-callout-error", warning.ClassName ?? "", StringComparison.Ordinal);

        // Lowering the value removes the warning at once.
        One(cut, "#settings-gpu-limit").Change("80");
        cut.WaitForAssertion(() => Assert.DoesNotContain("GPU limit: 95", One(cut, "[data-testid=resource-limit-warning]").TextContent, StringComparison.Ordinal),
            TestHost.Wait);
    }

    [Fact]
    public void Every_device_is_listed_with_its_limit_and_what_it_does_now()
    {
        reading = new GpuUtilizationReading(DateTimeOffset.UtcNow, [Discrete, Npu], "available");
        var settings = new SystemSettings
        {
            GpuDeviceLimits = [new GpuDeviceLimit { DeviceKey = "pci:0000:01:00.0", Name = Discrete.Name, Percent = 60 },
                new GpuDeviceLimit { DeviceKey = "name:eGPU", Name = "External GPU", Percent = 50 }],
        };
        var cut = Render(settings);
        // The live device list arrives after the first render.
        cut.WaitForAssertion(() => Assert.Equal(4, All(cut, "[data-testid=resource-limit-device]").Count), TestHost.Wait);
        var devices = All(cut, "[data-testid=resource-limit-device]");
        Assert.Equal(["cpu", "pci:0000:01:00.0", "name:AMD NPU", "name:eGPU"], devices.Select(d => d.GetAttribute("data-ui-key")));
        Assert.Equal("60", devices[1].QuerySelector("input")!.GetAttribute("value"));
        Assert.Equal("Inherited: 80 %", devices[2].QuerySelector("input")!.GetAttribute("placeholder"));
        Assert.Contains("63", devices[1].TextContent, StringComparison.Ordinal);
        Assert.Equal("41 %", devices[1].QuerySelector("[data-testid=resource-limit-own]")!.TextContent.Trim().Replace(".0", "", StringComparison.Ordinal));
        Assert.Contains("Not reported", devices[2].TextContent, StringComparison.Ordinal);
        Assert.Contains("Not present", devices[3].TextContent, StringComparison.Ordinal);

        // With an NPU the option is enabled, and the note says per kind of model what the runtimes can do with it (honestly: not yet).
        Assert.False(One(cut, "#settings-use-npu").HasAttribute("disabled"));
        var notes = One(cut, "[data-testid=resource-limits-npu-note]");
        Assert.Contains("Embedding models:", notes.TextContent, StringComparison.Ordinal);
        Assert.Contains("Chat models:", notes.TextContent, StringComparison.Ordinal);

        // A limit typed for the NPU is stored under its stable key; clearing the missing device's field removes its limit.
        devices[2].QuerySelector("input")!.Change("40");
        All(cut, "[data-testid=resource-limit-device]")[3].QuerySelector("input")!.Change("");
        // The change handlers finish asynchronously; a busy machine can still be running the second one here.
        cut.WaitForAssertion(() => Assert.Equal(["pci:0000:01:00.0=60", "name:AMD NPU=40"], settings.GpuDeviceLimits.Select(d => $"{d.DeviceKey}={d.Percent}")),
            TestHost.Wait);
    }

    [Fact]
    public void The_section_is_translated_into_arabic()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var cut = Render(new SystemSettings { GpuLimitPercent = 90 });
        Assert.Contains("حدود الموارد", One(cut, "[data-ui-id='admin.settings.resource-limits']").TextContent, StringComparison.Ordinal);
        Assert.Contains("أعلى من 80 % الموصى بها", One(cut, "[data-testid=resource-limit-warning]").TextContent, StringComparison.Ordinal);
        // Strings added after the owner's English-first rule fall back to English (translated before the public release); never a raw key.
        Assert.DoesNotContain("ResLim", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void A_model_shows_the_general_settings_and_can_have_custom_limits_per_device_with_the_npu_choice_explained()
    {
        reading = new GpuUtilizationReading(DateTimeOffset.UtcNow, [Discrete, Npu], "available");
        var settings = new SystemSettings { GpuLimitPercent = 70, CpuLimitPercent = 60 };
        var store = new Recording(settings);
        context.Services.AddSingleton<ISettingsStore>(store);
        context.Services.AddScoped<ResourceLimitStatusService>();
        ResourceLimits.Configure(settings);
        try
        {
            var cut = context.Render<ModelResourceLimits>(p => p.Add(c => c.Kind, ModelKinds.Embedding).Add(c => c.Model, "e5-fp16")
                .Add(c => c.DisplayName, "E5 (GPU)"));
            var button = One(cut, "[data-testid=model-hardware-limits]");
            Assert.Equal("Hardware limits", button.TextContent.Trim());
            Assert.Equal("admin.models.hardware-tab.profiles.hardware-limits", button.GetAttribute("data-ui-id"));
            button.Click();
            cut.WaitForElement("[data-testid=model-hardware-custom]", TestHost.Wait);

            // The general values are shown; nothing can be typed until "Custom settings for this model" is on.
            var fields = All(cut, "[data-testid=model-hardware-device]");
            Assert.Equal(["cpu", "pci:0000:01:00.0", "name:AMD NPU"], fields.Select(f => f.GetAttribute("data-ui-key")));
            Assert.Equal(["General: 60 %", "General: 70 %", "General: 70 %"], fields.Select(f => f.GetAttribute("placeholder")));
            Assert.All(fields, f => Assert.True(f.HasAttribute("disabled")));
            // The NPU choice is disabled with the honest reason (this build's ONNX Runtime has no NPU execution provider).
            Assert.True(One(cut, "[data-testid=model-hardware-npu]").HasAttribute("disabled"));
            Assert.StartsWith("Unavailable for this model:", One(cut, "[data-testid=model-hardware-npu-note]").TextContent.Trim(), StringComparison.Ordinal);

            One(cut, "[data-testid=model-hardware-custom]").Change(true);
            All(cut, "[data-testid=model-hardware-device]")[1].Change("90");
            All(cut, "[data-testid=model-hardware-device]")[0].Change("30");
            cut.WaitForAssertion(() => Assert.NotNull(One(cut, "[data-testid=model-hardware-warning]")), TestHost.Wait);
            One(cut, "[data-testid=model-hardware-save]").Click();
            cut.WaitForAssertion(() => Assert.NotNull(store.Saved), TestHost.Wait);
            var saved = Assert.Single(store.Saved!.ModelResourceLimits);
            Assert.Equal("embedding:e5-fp16 [NVIDIA GeForce RTX 5080 Laptop GPU=90%, cpu=30%; npu inherit]", saved.ToString());
        }
        finally
        {
            ResourceLimits.Configure(ResourceLimitPolicy.Default);
        }
    }

    private sealed class Recording(SystemSettings value) : ISettingsStore
    {
        public SystemSettings? Saved { get; private set; }
        public Task<SystemSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(value.Clone());
        public Task SaveAsync(SystemSettings settings, string? actor, CancellationToken cancellationToken = default)
        {
            Saved = settings.Clone();
            return Task.CompletedTask;
        }
    }
}
