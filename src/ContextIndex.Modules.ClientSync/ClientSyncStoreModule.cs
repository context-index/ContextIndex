// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
        return services;
    }
}
