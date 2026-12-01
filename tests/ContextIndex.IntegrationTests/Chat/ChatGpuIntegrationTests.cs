// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Claims;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// The GPU settings and the local runtime in the web host with a faked native layer: persistence, validation and audit of the settings; a
/// machine without a Vulkan driver (the loader is missing) runs on the CPU, says why, and stores "cpu" with the answer; the overview never
/// probes while the chat is off; Retry GPU is audited.
/// </summary>
public sealed class ChatGpuIntegrationTests : IAsyncLifetime
{
    private sealed class GpuFactory : ChatTestFactory
    {
        public FakeLlamaRuntime Runtime { get; } = new();
        public FakeGpuProbe Probe { get; } = new(GpuProbeResult.Unavailable(GpuFallbackReasons.NoLoader, "vulkan-1.dll was not found: no GPU driver with Vulkan support is installed."));

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            base.ConfigureTestServices(services);
            services.RemoveAll<ILlamaRuntime>();
            services.AddSingleton<ILlamaRuntime>(Runtime);
            services.RemoveAll<IGpuProbe>();
            services.AddSingleton<IGpuProbe>(Probe);
        }
    }

    private readonly GpuFactory factory = new();
    private AccessScope admin = null!;

    public async ValueTask InitializeAsync()
    {
        var id = await factory.EnsureAdminAsync();
        using var scope = factory.Services.CreateScope();
        admin = await scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>().ResolveAsync(new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id), new Claim(ContextIndexClaims.AuthMethod, "cookie")], "test")), CancellationToken.None);
        // A small model without catalog data (its GGUF header gives the layers).
        var folder = Path.Combine(factory.DataDirectory, "chat-models", "tiny-test");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "tiny-test.gguf"), ChatGpuUnitTests.Gguf(("general.architecture", "llama"), ("llama.block_count", 12u),
            ("llama.attention.head_count", 8u), ("llama.attention.head_count_kv", 2u), ("llama.embedding_length", 512u), ("llama.context_length", 4096u)));
    }

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    private async Task<T> AdminAsync<T>(Func<ChatAdministrationService, Task<T>> action)
    {
        using var scope = factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<ChatAdministrationService>());
    }

    private async Task<List<AuditEvent>> AuditAsync(string action)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(a => a.Action == action).ToListAsync();
    }

    [Fact]
    public async Task Gpu_settings_are_persisted_validated_and_audited()
    {
        // Defaults: auto, all layers that fit, automatic device. Settings saved before this feature (no gpuAcceleration) read as auto.
        Assert.Equal((GpuAccelerationModes.Auto, 0, null), (new ChatSettings().GpuAcceleration, new ChatSettings().GpuLayers, new ChatSettings().GpuDevice));
        var legacy = JsonSerializer.Deserialize<ChatSettings>("{\"enabled\":true,\"gpuLayers\":0,\"threads\":0}", new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(GpuAccelerationModes.Auto, legacy.GpuAcceleration);

        var current = await AdminAsync(s => s.GetOverviewAsync(admin, CancellationToken.None));
        var saved = await AdminAsync(s => s.SaveSettingsAsync(admin, new SaveChatSettingsRequest
        {
            Settings = current.Settings with { GpuAcceleration = GpuAccelerationModes.Off, GpuDevice = "Some Discrete GPU", GpuLayers = 20 },
        }, CancellationToken.None));
        Assert.Equal((GpuAccelerationModes.Off, "Some Discrete GPU", 20), (saved.GpuAcceleration, saved.GpuDevice, saved.GpuLayers));
        factory.Services.GetRequiredService<ChatSettingsStore>().Invalidate();
        var reloaded = (await AdminAsync(s => s.GetOverviewAsync(admin, CancellationToken.None))).Settings;
        Assert.Equal((GpuAccelerationModes.Off, "Some Discrete GPU", 20), (reloaded.GpuAcceleration, reloaded.GpuDevice, reloaded.GpuLayers));
        var audit = Assert.Single(await AuditAsync("chat.settings-changed"), a => a.Details!.Contains("gpuAcceleration", StringComparison.Ordinal));
        Assert.Contains("gpuAcceleration: \"auto\" -> \"off\"", audit.Details, StringComparison.Ordinal);
        Assert.Contains("gpuDevice: null -> \"Some Discrete GPU\"", audit.Details, StringComparison.Ordinal);
        Assert.Contains("gpuLayers: 0 -> 20", audit.Details, StringComparison.Ordinal);

        // Invalid values are refused with the setting's key.
        var mode = await Assert.ThrowsAsync<ValidationException>(() => AdminAsync(s => s.SaveSettingsAsync(admin,
            new SaveChatSettingsRequest { Settings = reloaded with { GpuAcceleration = "turbo" } }, CancellationToken.None)));
        Assert.Contains("GpuAcceleration", mode.Errors.Keys);
        var device = await Assert.ThrowsAsync<ValidationException>(() => AdminAsync(s => s.SaveSettingsAsync(admin,
            new SaveChatSettingsRequest { Settings = reloaded with { GpuDevice = "GPU\nname" } }, CancellationToken.None)));
        Assert.Contains("GpuDevice", device.Errors.Keys);
        var layers = await Assert.ThrowsAsync<ValidationException>(() => AdminAsync(s => s.SaveSettingsAsync(admin,
            new SaveChatSettingsRequest { Settings = reloaded with { GpuLayers = -1 } }, CancellationToken.None)));
        Assert.Contains("GpuLayers", layers.Errors.Keys);
        await factory.ConfigureChatAsync();
    }

    [Fact]
    public async Task Without_a_vulkan_driver_the_model_runs_on_the_cpu_says_why_and_the_answer_records_it()
    {
        // While the chat is off the overview never probes the GPU.
        await factory.ConfigureChatAsync(s => s with { Enabled = false });
        var off = await AdminAsync(s => s.GetOverviewAsync(admin, CancellationToken.None));
        Assert.Equal(0, factory.Probe.Probes);
        Assert.False(off.Acceleration!.Probed);

        await factory.ConfigureChatAsync(s => s with { DefaultModel = "local:tiny-test", ActiveModels = [] });
        var planned = (await AdminAsync(s => s.GetOverviewAsync(admin, CancellationToken.None))).Acceleration!;
        Assert.Equal(1, factory.Probe.Probes);
        Assert.Equal((GpuBackends.Cpu, GpuFallbackReasons.NoLoader, false), (planned.Backend, planned.Reason, planned.Effective));
        Assert.Contains("vulkan-1.dll", planned.ReasonDetail, StringComparison.Ordinal);

        var status = await AdminAsync(s => s.LoadAsync(admin, "local:tiny-test", CancellationToken.None));
        Assert.Equal((GpuBackends.Cpu, GpuFallbackReasons.NoLoader, true), (status.Acceleration!.Backend, status.Acceleration.Reason, status.Acceleration.Effective));
        // The CPU build was loaded; the Vulkan library was never tried.
        Assert.False(factory.Runtime.InitializedWithVulkan);
        Assert.Equal("llama.cpp CPU (AVX2)", status.NativeLibrary);
        Assert.Contains(await AuditAsync("chat.model-loaded"), a => a.Details!.Contains("CPU (no-loader)", StringComparison.Ordinal));

        // An answer through the chat stores where it was computed.
        using (var scope = factory.Services.CreateScope())
        {
            var chat = scope.ServiceProvider.GetRequiredService<ChatService>();
            var conversation = await chat.CreateAsync(admin, new CreateConversationRequest { ScopeMode = ChatScopeModes.All, ProjectSearch = false }, CancellationToken.None);
            var events = new List<ChatStreamEvent>();
            await foreach (var item in chat.AskAsync(admin, conversation.Conversation.Id, new AskRequest { Question = "hello" }, CancellationToken.None)) events.Add(item);
            var done = Assert.Single(events, e => e.IsTerminal);
            Assert.Equal(ChatStreamEventTypes.Done, done.Type);
            Assert.Equal("cpu", done.Message!.Accelerator);
            var details = await chat.GetAsync(admin, conversation.Conversation.Id, CancellationToken.None);
            Assert.Equal("cpu", details.Messages.Last(m => m.Role == ChatRoles.Assistant).Accelerator);
        }

        // Retry GPU probes again and is audited (the driver is still missing: still the CPU).
        var retried = await AdminAsync(s => s.RetryGpuAsync(admin, CancellationToken.None));
        Assert.Equal(GpuBackends.Cpu, retried!.Backend);
        Assert.Equal(2, factory.Probe.Probes);
        Assert.Single(await AuditAsync("chat.gpu-retried"));
        await AdminAsync(async s => { await s.UnloadAsync(admin); return true; });
        await factory.ConfigureChatAsync();
    }
}
