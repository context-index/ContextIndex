// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Components.Shared;

/// <summary>The Browse button of the folder fields (project wizard, a project's folders) and the host paths of folders mounted from Docker.</summary>
public static class FolderBrowsing
{
    /// <summary>
    /// One level of the folders the caller may choose (SourcePolicyService.BrowseFolders checks the permission on every call), listed off the
    /// circuit's dispatcher: a folder mounted from the Docker host can be slow.
    /// </summary>
    public static async Task<FolderListing> ListAsync(IServiceScopeFactory scopes, AccessScope caller, string? path, CancellationToken cancellationToken)
    {
        await using var services = scopes.CreateAsyncScope();
        var policy = services.ServiceProvider.GetRequiredService<SourcePolicyService>();
        return await CircuitWork.RunAsync(_ => Task.FromResult(policy.BrowseFolders(caller, path)), cancellationToken);
    }

    /// <summary>The source policy when folders are mounted from the Docker host (it translates their paths), else null.</summary>
    public static SourcePathPolicy? HostPaths(IServiceProvider services) =>
        services.GetService<SourcePathPolicy>() is { Options.HostFolders.Count: > 0 } policy ? policy : null;
}
