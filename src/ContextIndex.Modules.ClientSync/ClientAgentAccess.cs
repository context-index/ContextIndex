// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.ClientSync;

/// <summary>A user as the client agent sees it: the account's state and roles (from the identity module).</summary>
/// <param name="IsActive">Enabled and not locked out.</param>
public sealed record AgentUser(string Id, string UserName, string DisplayName, bool IsActive, IReadOnlyList<string> Roles);

/// <summary>Reads users for the client agent (implemented over the identity database by the host).</summary>
public interface IAgentUserDirectory
{
    Task<AgentUser?> FindAsync(string userId, CancellationToken cancellationToken);

    /// <summary>The display names of users by id (unknown ids are left out).</summary>
    Task<IReadOnlyDictionary<string, string>> NamesAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken);
}

/// <summary>
/// A refusal of the client agent with the HTTP status and the machine-readable code of the protocol (<c>ClientAgentErrorCodes</c>), for the
/// agent endpoints and for the account endpoints that depend on the policy.
/// </summary>
public sealed class ClientAgentException(int status, string code, string message) : InvalidOperationException(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

/// <summary>Who may use the client agent: the deployment, the policy switch and its allowed roles, groups and users.</summary>
public static class ClientAgentAccess
{
    /// <summary>
    /// True when <paramref name="user"/> may use the agent under <paramref name="policy"/>: every user while the allowed roles, groups and users
    /// are all empty, otherwise a user with an allowed role, listed by id or user name, or in an allowed identity-provider group.
    /// <paramref name="groups"/> null: the groups are not known (requests of a device carry no sign-in claims); a policy with groups then
    /// accepts the user, whose groups were checked when the enrollment code was created in a browser session.
    /// </summary>
    public static bool IsAllowed(ClientAgentPolicy policy, AgentUser user, IReadOnlyCollection<string>? groups)
    {
        if (policy.AllowedRoles.Count == 0 && policy.AllowedGroups.Count == 0 && policy.AllowedUsers.Count == 0) return true;
        if (user.Roles.Any(r => policy.AllowedRoles.Contains(r, StringComparer.Ordinal))) return true;
        if (policy.AllowedUsers.Any(u => string.Equals(u, user.Id, StringComparison.Ordinal) || string.Equals(u, user.UserName, StringComparison.OrdinalIgnoreCase)))
            return true;
        if (policy.AllowedGroups.Count == 0) return false;
        return groups is null || groups.Any(g => policy.AllowedGroups.Contains(g, StringComparer.Ordinal));
    }

    /// <summary>Throws the refusal when the feature is not offered (not Central mode) or switched off.</summary>
    public static void EnsureAvailable(ClientAgentDeployment deployment, ClientAgentPolicy policy)
    {
        if (!deployment.Central) throw new ClientAgentException(403, Core.ClientAgents.ClientAgentErrorCodes.PolicyDisabled, ServiceMessages.AgentNotAvailable);
        if (!policy.Enabled) throw new ClientAgentException(403, Core.ClientAgents.ClientAgentErrorCodes.PolicyDisabled, ServiceMessages.AgentPolicyDisabled);
    }
}
