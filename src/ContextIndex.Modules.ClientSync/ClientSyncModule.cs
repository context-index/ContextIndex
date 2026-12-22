// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Events;
using ContextIndex.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.Modules.ClientSync;

public static class ClientSyncModule
{
    /// <summary>
    /// Registers the client agent module (a core feature, free, off until an administrator enables its policy). Hosts provide
    /// <see cref="IClientSyncDb"/>. <paramref name="central"/>: the server runs in Central mode (the only mode that offers the client agent).
    /// <paramref name="backgroundServices"/> (web host): raises the administrator notice once the server has started.
    /// </summary>
    public static IServiceCollection AddClientSyncModule(this IServiceCollection services, bool central, bool backgroundServices)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(new ClientAgentDeployment(central));
        services.TryAddSingleton<ClientAgentPolicyService>();
        services.AddSingleton<IDomainEventHandler<SettingsChanged>>(sp => sp.GetRequiredService<ClientAgentPolicyService>());
        services.TryAddSingleton<ClientAgentNotice>();
        // Owner and administrator notifications (quota, stale and revoked devices, token reuse, failed personal runs).
        services.TryAddSingleton<ClientAgentAlerts>();
        services.AddSingleton<IDomainEventHandler<Core.Events.IndexRunCompleted>>(sp => sp.GetRequiredService<ClientAgentAlerts>());
        // Devices, enrollment codes and device tokens; deleting a user revokes the user's devices. Hosts provide IAgentUserDirectory.
        services.TryAddScoped<AgentDeviceService>();
        services.AddScoped<Core.Security.IUserDeletionParticipant>(sp => sp.GetRequiredService<AgentDeviceService>());
        // The browser connect (an agent without a code shows a user code; a signed-in user approves it).
        services.TryAddScoped<AgentConnectService>();
        // The privacy boundary of personal projects (every host: the access-scope resolver requires it, so a host without it fails to start).
        services.TryAddSingleton<PersonalProjectDirectory>();
        services.TryAddSingleton<IPersonalProjectDirectory>(sp => sp.GetRequiredService<PersonalProjectDirectory>());
        services.TryAddScoped<PersonalProjectService>();
        services.TryAddScoped<PersonalAreaService>();
        // The dashboard pages (/account/agent, /admin/client-agents).
        services.TryAddScoped<ClientAgentUsageReportService>();
        services.TryAddScoped<IClientAgentDashboard, ClientAgentDashboardService>();
        if (backgroundServices) services.AddHostedService<ClientAgentNoticeService>();
        return services;
    }
}
