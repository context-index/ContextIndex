// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.ClientSync;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Components.Layout;

/// <summary>
/// The navigation entries (<see cref="UI.NavCatalog"/>, by href) that are switched off for a caller in this deployment: the support page when
/// it is disabled, the client agent page unless the client agent policy is on and allows the caller, and the client agent administration
/// outside Central mode. The side navigation and the global search leave them out; the pages themselves still check access.
/// </summary>
public static class NavGates
{
    public const string Support = "/support";
    public const string ClientAgent = "/account/agent";
    public const string ClientAgentAdministration = "/admin/client-agents";

    /// <summary>
    /// The hidden hrefs for <paramref name="scope"/>. <paramref name="groups"/>: the identity-provider groups of the session, or null when they
    /// are not known (the entry is then shown to a user a group policy might allow; the page decides).
    /// </summary>
    public static async Task<IReadOnlySet<string>> HiddenAsync(IServiceProvider services, ContextIndexOptions options, AccessScope scope,
        IReadOnlyCollection<string>? groups, CancellationToken cancellationToken)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!options.Support.Enabled) hidden.Add(Support);
        var central = services.GetService<ClientAgentDeployment>()?.Central == true;
        if (!central) hidden.Add(ClientAgentAdministration);
        if (!central || services.GetService<IClientAgentDashboard>() is not { } dashboard
            || await dashboard.AvailabilityAsync(scope, groups, cancellationToken) != ClientAgentAvailability.Available)
            hidden.Add(ClientAgent);
        return hidden;
    }
}
