// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Events;
using ContextIndex.Core.Plugins;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.Modules.ClientSync;

public static class ClientSyncStoreModule
{
    /// <summary>
    /// Registers the content store and the sync protocol of the client agent: the per-user store, the sync service, the upload gate, the
    /// cleanup (run by the daily maintenance) and the deletion of a personal project's content with the project. Hosts provide
    /// <see cref="IClientSyncDb"/>.
    /// </summary>
    public static IServiceCollection AddClientSyncStore(this IServiceCollection services, ClientSyncStoreOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(options);
        services.TryAddSingleton<ClientBlobStore>();
        services.TryAddSingleton<ClientSyncUploadGate>();
        services.TryAddScoped<ClientSyncService>();
        services.TryAddScoped<ClientSyncMaintenance>();
        services.AddScoped<IProjectDeletionParticipant, ClientSyncProjectCleanup>();
        // Personal areas: administration (suspend, resume, delete, quota), offboarding with the user lifecycle and the groups of browser sign-ins.
        services.TryAddScoped<PersonalAreaAdministration>();
        services.AddScoped<Core.Security.IUserDeletionParticipant>(sp => sp.GetRequiredService<PersonalAreaAdministration>());
        services.AddScoped<Core.Security.IUserStatusParticipant>(sp => sp.GetRequiredService<PersonalAreaAdministration>());
        services.AddScoped<Core.Security.IUserSignInParticipant>(sp => sp.GetRequiredService<PersonalAreaAdministration>());
        services.TryAddScoped<ClientAgentDiagnosticsService>();
        // Personal projects in the indexing pipeline: the synced folders, the connector that reads them from the store (with the generations
        // runs pin), the debounced runs after a commit and the lane of personal runs in the indexing coordinator.
        services.TryAddScoped<ClientSourceService>();
        services.TryAddSingleton<ClientSyncGenerationPins>();
        services.AddSingleton<IClientSyncPins>(sp => sp.GetRequiredService<ClientSyncGenerationPins>());
        services.AddSingleton<IDomainEventHandler<IndexRunCompleted>>(sp => sp.GetRequiredService<ClientSyncGenerationPins>());
        services.AddSingleton<ISourceConnector, ClientSyncConnector>();
        services.TryAddSingleton<PersonalIndexing>();
        services.AddSingleton<IIndexingLanes>(sp => sp.GetRequiredService<PersonalIndexing>());
        services.AddSingleton<IDomainEventHandler<ClientSourceCommitted>>(sp => sp.GetRequiredService<PersonalIndexing>());
        services.AddSingleton<IDomainEventHandler<SettingsChanged>>(sp => sp.GetRequiredService<PersonalIndexing>());
        services.AddSingleton<IDomainEventHandler<ProjectChanged>>(sp => sp.GetRequiredService<PersonalIndexing>());
        return services;
    }
}
