// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Localized roles, access levels and the role ceiling of project grants (Administration → Users &amp; Access). The ceiling itself is
/// computed by <see cref="UserService.EffectiveGrant"/>, the rule the access resolver enforces; this class only words it.
/// </summary>
public static class AccessUi
{
    public static string Role(IStringLocalizer localizer, string? role) => role switch
    {
        Roles.Administrator => localizer["RoleAdministrator"],
        Roles.Maintainer => localizer["RoleMaintainer"],
        Roles.Reader => localizer["RoleReader"],
        _ => role ?? "",
    };

    public static string Level(IStringLocalizer localizer, string level) =>
        level == nameof(AccessLevel.Manage) ? localizer["AccessManage"] : localizer["AccessRead"];

    /// <summary>Why a listed grant gives less than granted (or depends on each group member's role); null when it takes effect as granted.</summary>
    public static string? CeilingNote(IStringLocalizer localizer, PermissionSummary permission) => permission.Ceiling switch
    {
        GrantCeiling.Role => localizer["GrantCappedByRole", Level(localizer, permission.EffectiveLevel), Role(localizer, permission.CeilingRole)].Value,
        GrantCeiling.MemberRole => localizer["GrantGroupManageByRole"].Value,
        _ => null,
    };

    /// <summary>
    /// The note under the grant form's access level before granting: <paramref name="principalRoles"/> are the chosen user's roles or
    /// the chosen role (null while no user or role is chosen).
    /// </summary>
    public static string? FormHint(IStringLocalizer localizer, PrincipalType type, AccessLevel level, IReadOnlyCollection<string>? principalRoles)
    {
        if (type != PrincipalType.Group && principalRoles is null) return null;
        var (_, ceiling, role) = UserService.EffectiveGrant(type, level, principalRoles ?? []);
        return ceiling switch
        {
            GrantCeiling.Role => localizer["GrantManageCappedHint", Role(localizer, role)].Value,
            GrantCeiling.MemberRole => localizer["GrantGroupManageByRole"].Value,
            _ => null,
        };
    }
}
