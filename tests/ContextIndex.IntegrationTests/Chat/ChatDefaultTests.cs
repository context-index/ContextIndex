// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// The chat is on by default: a stored choice is kept, an installation without a model says what to do next and loads or probes nothing,
/// and a configuration that forbids the chat still accepts the other settings.
/// </summary>
public sealed class ChatDefaultTests
{
    private sealed class Factory(bool allowed = true) : ChatTestFactory
    {
        public FakeLlamaRuntime Runtime { get; } = new();
        public FakeGpuProbe Probe { get; } = new(GpuProbeResult.Unavailable(GpuFallbackReasons.NoLoader, "no driver"));

        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["ContextIndex:Chat:Allowed"] = allowed ? "true" : "false" };

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            base.ConfigureTestServices(services);
            services.RemoveAll<ILlamaRuntime>();
            services.AddSingleton<ILlamaRuntime>(Runtime);
            services.RemoveAll<IGpuProbe>();
            services.AddSingleton<IGpuProbe>(Probe);
        }
    }

    private static async Task<AccessScope> AdminScopeAsync(Factory factory)
    {
        var id = await factory.EnsureAdminAsync();
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>().ResolveAsync(new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id), new Claim(ContextIndexClaims.AuthMethod, "cookie")], "test")), CancellationToken.None);
    }

    [Fact]
    public void A_stored_choice_is_kept_and_nothing_stored_means_on()
    {
        Assert.True(new ChatSettings().Enabled);
        Assert.True(ChatSettingsStore.Read(null).Enabled);
        Assert.False(ChatSettingsStore.Read("""{"enabled":false,"runtime":{}}""").Enabled);
        Assert.False(ChatSettingsStore.Read("""{"enabled":false,"retentionDays":90}""").Enabled);
        // Unreadable: somebody saved something; the chat stays off.
        Assert.False(ChatSettingsStore.Read("{").Enabled);
    }

    [Fact]
    public async Task A_new_installation_without_a_model_says_the_next_step_and_loads_and_probes_nothing()
    {
        await using var factory = new Factory();
        var admin = await AdminScopeAsync(factory);
        using var scope = factory.Services.CreateScope();
        var status = await scope.ServiceProvider.GetRequiredService<ChatService>().GetStatusAsync(admin, CancellationToken.None);
        Assert.True(status.Enabled);
        Assert.DoesNotContain(status.Models, m => m.Available);
        Assert.Equal([ServiceMessages.ChatNoModel], status.Warnings);

        var overview = await scope.ServiceProvider.GetRequiredService<ChatAdministrationService>().GetOverviewAsync(admin, CancellationToken.None);
        Assert.True(overview.Health.Enabled);
        Assert.False(overview.Acceleration!.Probed);
        Assert.Equal(0, factory.Probe.Probes);
        Assert.Null(factory.Runtime.InitializedWithVulkan);
        Assert.Empty(factory.Runtime.Loads);
    }

    [Fact]
    public async Task A_forbidding_configuration_accepts_other_changes_and_refuses_switching_on()
    {
        await using var factory = new Factory(allowed: false);
        var admin = await AdminScopeAsync(factory);
        using var scope = factory.Services.CreateScope();
        var chat = scope.ServiceProvider.GetRequiredService<ChatAdministrationService>();
        Task<ChatSettings> SaveAsync(ChatSettings next) => chat.SaveSettingsAsync(admin, new SaveChatSettingsRequest { Settings = next }, CancellationToken.None);

        // The default (on) travels with every other change.
        Assert.Equal(3, (await SaveAsync(new ChatSettings { HistoryTurns = 3 })).HistoryTurns);
        var off = await SaveAsync(new ChatSettings { Enabled = false });
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => SaveAsync(off with { Enabled = true }));
        Assert.Equal(ServiceMessages.ChatDisabledByConfiguration, refused.Message);
    }
}
