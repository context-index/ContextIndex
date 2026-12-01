// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>The chat host with a faked Vulkan probe: two usable GPUs and a software renderer that cannot run models.</summary>
public sealed class ModelDeviceFactory : ChatTestFactory
{
    private const long Gb = 1L << 30;
    public static readonly GpuDevice Nvidia = ModelPlacementTests.Gpu(0, "NVIDIA GeForce RTX 5080 Laptop GPU", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", memory: 16 * Gb, free: 15 * Gb);
    public static readonly GpuDevice Amd = ModelPlacementTests.Gpu(1, "AMD Radeon(TM) 890M Graphics", null, memory: 8 * Gb, free: 6 * Gb, kind: GpuDeviceKind.Integrated,
        pci: "0000:c5:00.0");
    public static readonly GpuDevice Software = ModelPlacementTests.Gpu(2, "llvmpipe (LLVM 17.0.6, 256 bits)", null, memory: 4 * Gb, kind: GpuDeviceKind.Cpu) with { Supported = false };

    public FakeGpuProbe Probe { get; } = new(new GpuProbeResult { LoaderFound = true, InstanceVersion = "1.4.0", Devices = [Nvidia, Amd, Software] });

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        base.ConfigureTestServices(services);
        services.RemoveAll<IGpuProbe>();
        services.AddSingleton<IGpuProbe>(Probe);
    }
}

/// <summary>
/// <c>PUT /api/v1/admin/chat/models/{ref}/device</c> (the model cards' device selector): it sets one model's device by the GPU's stable
/// identity, keeps that model's other values and every other setting, is validated (model reference, device form, detected and usable GPU),
/// audited and for administrators only, says when the change applies to a loaded model, and never loses a change made at the same time.
/// </summary>
public sealed class ModelDeviceApiTests : IAsyncLifetime
{
    private const string Alpha = "mem:alpha";
    private const string Beta = "mem:beta";
    private readonly ModelDeviceFactory factory = new();
    private HttpClient admin = null!;

    private ChatSettingsStore Store => factory.Services.GetRequiredService<ChatSettingsStore>();
    private ChatModelRuntime Runtime => factory.Services.GetRequiredService<ChatModelRuntime>();

    public async ValueTask InitializeAsync()
    {
        await factory.EnsureAdminAsync();
        await factory.CreateUserAsync("alice", ContextIndex.Core.Security.Roles.Reader);
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        await factory.Probe.ProbeAsync();
        factory.Resident.Gpus.AddRange([ModelDeviceFactory.Nvidia, ModelDeviceFactory.Amd]);
        await factory.ConfigureChatAsync(s => s with
        {
            DefaultModel = Alpha, ActiveModels = [Beta],
            Runtime = new ChatRuntimeSettings
            {
                Models = new Dictionary<string, ModelRuntimeOverride>(StringComparer.Ordinal)
                {
                    [Alpha] = new() { MaxParallelChats = 2, NeverUnload = true, AutoLoad = false, IgnoreSchedules = true },
                },
            },
        });
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        factory.Resident.Release();
        await Runtime.UnloadAllAsync();
        await factory.DisposeAsync();
    }

    private static string Url(string model) => $"/api/v1/admin/chat/models/{Uri.EscapeDataString(model)}/device";

    private Task<HttpResponseMessage> PutAsync(HttpClient client, string model, string? device) =>
        client.PutAsJsonAsync(Url(model), new { device }, ChatTestFactory.JsonOptions);

    private async Task<ModelDeviceResult> SetAsync(string model, string? device)
    {
        var response = await PutAsync(admin, model, device);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ModelDeviceResult>(ChatTestFactory.JsonOptions))!;
    }

    private async Task<ModelRuntimeOverride> StoredAsync(string model)
    {
        Store.Invalidate();
        return (await Store.GetAsync()).Runtime.For(model);
    }

    [Fact]
    public async Task The_endpoint_sets_one_models_device_keeps_its_other_values_and_is_audited()
    {
        var before = await Store.GetAsync();
        var gpu = await SetAsync(Alpha, ModelDevicePins.Gpu(ModelDeviceFactory.Nvidia));
        Assert.Equal((Alpha, "gpu:uuid:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", ModelDeviceFactory.Nvidia.Name, true, ModelDeviceApplies.NextLoad),
            (gpu.Model, gpu.Device, gpu.DeviceName, gpu.Changed, gpu.Applies));
        var stored = await StoredAsync(Alpha);
        // Only the device changed: the model's other values and every other setting are as before.
        Assert.Equal((gpu.Device, ModelDeviceFactory.Nvidia.Name), (stored.Device, stored.DeviceName));
        Assert.Equal(before.Runtime.For(Alpha) with { Device = stored.Device, DeviceName = stored.DeviceName }, stored);
        var after = await Store.GetAsync();
        Assert.Equal((before.DefaultModel, before.GpuDevice, before.MaxQueueLength), (after.DefaultModel, after.GpuDevice, after.MaxQueueLength));
        Assert.Equal(before.ActiveModels, after.ActiveModels);

        // The integrated GPU by its PCI address (it has no UUID); then CPU only (no name); then automatic again (the other values stay).
        Assert.Equal("gpu:pci:0000:c5:00.0", (await SetAsync(Alpha, ModelDevicePins.Gpu(ModelDeviceFactory.Amd))).Device);
        var cpu = await SetAsync(Alpha, ModelDevicePins.Cpu);
        Assert.Equal((ModelDevicePins.Cpu, (string?)null), (cpu.Device, cpu.DeviceName));
        Assert.False((await SetAsync(Alpha, ModelDevicePins.Cpu)).Changed);
        var automatic = await SetAsync(Alpha, null);
        Assert.Null(automatic.Device);
        Assert.Equal(before.Runtime.For(Alpha), await StoredAsync(Alpha));
        // A model without other values: automatic removes its entry.
        await SetAsync(Beta, ModelDevicePins.Cpu);
        await SetAsync(Beta, "");
        Assert.False((await Store.GetAsync()).Runtime.Models.ContainsKey(Beta));

        using var scope = factory.Services.CreateScope();
        var audit = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents
            .Where(a => a.Action == "chat.model-device-pinned" && a.Target == "chat-model:" + Alpha).OrderBy(a => a.Id).Select(a => new { a.Actor, a.Details }).ToListAsync();
        Assert.Equal(4, audit.Count);
        Assert.All(audit, a => Assert.Equal("admin", a.Actor));
        Assert.StartsWith($"automatic -> {ModelDeviceFactory.Nvidia.Name} (uuid:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa)", audit[0].Details, StringComparison.Ordinal);
        Assert.StartsWith("AMD Radeon(TM) 890M Graphics (pci:0000:c5:00.0) -> CPU only", audit[2].Details, StringComparison.Ordinal);
        Assert.StartsWith("CPU only -> automatic", audit[3].Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Non_administrators_get_403_and_invalid_devices_or_references_are_rejected()
    {
        using var reader = await factory.LoginAsync("alice", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(reader, Alpha, ModelDevicePins.Cpu)).StatusCode);
        Assert.Null((await StoredAsync(Alpha)).Device);

        async Task<string> RejectedAsync(string model, string? device)
        {
            var response = await PutAsync(admin, model, device);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return await response.Content.ReadAsStringAsync();
        }

        // Not a device pin, a GPU that is not detected, a GPU that cannot run models, a malformed reference.
        Assert.Contains(ServiceMessages.ChatDevicePinInvalid, await RejectedAsync(Alpha, "vulkan0"), StringComparison.Ordinal);
        Assert.Contains(ServiceMessages.ChatDevicePinInvalid, await RejectedAsync(Alpha, "gpu:uuid:with space"), StringComparison.Ordinal);
        Assert.Contains("is not detected on this server", await RejectedAsync(Alpha, "gpu:uuid:ffffffffffffffffffffffffffffffff"), StringComparison.Ordinal);
        Assert.Contains("cannot run models (software renderer)", await RejectedAsync(Alpha, ModelDevicePins.Gpu(ModelDeviceFactory.Software)), StringComparison.Ordinal);
        await RejectedAsync("Not A Reference", ModelDevicePins.Cpu);
        Assert.Null((await StoredAsync(Alpha)).Device);

        // A pin to a GPU that is missing now (unplugged) may be kept as it is, not chosen anew.
        await Store.UpdateAsync(s => s with
        {
            Runtime = s.Runtime with { Models = new Dictionary<string, ModelRuntimeOverride>(s.Runtime.Models) { [Beta] = new() { Device = "gpu:uuid:eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee", DeviceName = "Unplugged eGPU" } } },
        }, "test", null);
        var kept = await SetAsync(Beta, "gpu:uuid:eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee");
        Assert.Equal(("gpu:uuid:eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee", "Unplugged eGPU", false), (kept.Device, kept.DeviceName, kept.Changed));
        await RejectedAsync(Alpha, "gpu:uuid:eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee");
    }

    [Fact]
    public async Task Concurrent_device_changes_and_settings_saves_lose_nothing()
    {
        var models = Enumerable.Range(0, 12).Select(i => $"mem:model-{i}").ToList();
        var queue = (await Store.GetAsync()).MaxQueueLength;
        // Twelve cards change twelve models while twelve other saves (through the same store, e.g. the settings form) change another value.
        var cards = models.Select((model, i) => SetAsync(model, i % 2 == 0 ? ModelDevicePins.Cpu : ModelDevicePins.Gpu(ModelDeviceFactory.Nvidia)));
        var saves = Enumerable.Range(0, 12).Select(_ => Task.Run(() => Store.UpdateAsync(s => s with { MaxQueueLength = s.MaxQueueLength + 1 }, "form", null)));
        await Task.WhenAll(cards.Cast<Task>().Concat(saves));
        var stored = await Store.GetAsync();
        Assert.Equal(queue + 12, stored.MaxQueueLength);
        Assert.All(models.Select((model, i) => (model, i)), x =>
            Assert.Equal(x.i % 2 == 0 ? ModelDevicePins.Cpu : ModelDevicePins.Gpu(ModelDeviceFactory.Nvidia), stored.Runtime.For(x.model).Device));
        Assert.Equal(2, stored.Runtime.ParallelChats(Alpha));

        // A whole-settings save, then a card: both values stay (the card changes the stored settings, not a stale copy).
        var current = await Store.GetAsync();
        var saved = await admin.PutAsJsonAsync("/api/v1/admin/chat/settings", new { settings = current with { MaxQueueLength = 7, Temperature = 0.4 } }, ChatTestFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        await SetAsync(Alpha, ModelDevicePins.Gpu(ModelDeviceFactory.Amd));
        Store.Invalidate();
        var both = await Store.GetAsync();
        Assert.Equal((7, 0.4, "gpu:pci:0000:c5:00.0", 2), (both.MaxQueueLength, both.Temperature, both.Runtime.For(Alpha).Device, both.Runtime.ParallelChats(Alpha)));
    }

    [Fact]
    public async Task A_loaded_model_keeps_its_device_until_reloaded_and_the_status_says_so()
    {
        await SetAsync(Beta, ModelDevicePins.Gpu(ModelDeviceFactory.Nvidia));
        await Runtime.LoadAsync(ChatModelRef.Parse(Beta), await Store.GetAsync(), "admin", null, CancellationToken.None);
        Assert.Equal(ModelDeviceFactory.Nvidia.StableId, factory.Resident.TargetOf("beta")!.Device!.StableId);

        var changed = await SetAsync(Beta, ModelDevicePins.Cpu);
        Assert.Equal(ModelDeviceApplies.Reload, changed.Applies);
        var status = (await admin.GetFromJsonAsync<ChatRuntimeStatus>("/api/v1/admin/chat/runtime", ChatTestFactory.JsonOptions))!.Models.Single(m => m.Ref == Beta);
        Assert.Equal((true, ModelDevicePins.Gpu(ModelDeviceFactory.Nvidia), ModelDevicePins.Cpu), (status.DevicePending, status.LoadedDevicePin, status.DevicePin));
        // Nothing was reloaded behind the administrator's back.
        Assert.Equal(ModelDeviceFactory.Nvidia.StableId, factory.Resident.TargetOf("beta")!.Device!.StableId);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync("/api/v1/admin/chat/runtime/reload", new { model = Beta })).StatusCode);
        Assert.Equal(PlacementKindsCpu, factory.Resident.TargetOf("beta")!.Kind);
        var reloaded = (await admin.GetFromJsonAsync<ChatRuntimeStatus>("/api/v1/admin/chat/runtime", ChatTestFactory.JsonOptions))!.Models.Single(m => m.Ref == Beta);
        Assert.Equal((false, ModelDevicePins.Cpu), (reloaded.DevicePending, reloaded.LoadedDevicePin));
    }

    private const string PlacementKindsCpu = ContextIndex.Core.Plugins.PlacementKinds.Cpu;
}
