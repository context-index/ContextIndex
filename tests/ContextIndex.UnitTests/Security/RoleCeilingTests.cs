// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;

namespace ContextIndex.UnitTests.Security;

/// <summary>
/// The role is the ceiling of every grant: grants to the user, to a role and to identity-provider groups give at most what the user's
/// role allows (Maintainers and Administrators manage, Readers read), the same rule for all of them.
/// </summary>
public sealed class RoleCeilingTests
{
    [Theory]
    [InlineData(Roles.Administrator, AccessLevel.Manage)]
    [InlineData(Roles.Maintainer, AccessLevel.Manage)]
    [InlineData(Roles.Reader, AccessLevel.Read)]
    [InlineData("Unknown", AccessLevel.Read)]
    [InlineData(null, AccessLevel.Read)]
    public void Each_role_has_a_ceiling(string? role, AccessLevel expected) => Assert.Equal(expected, Roles.Ceiling(role));

    [Fact]
    public void A_user_gets_the_highest_ceiling_of_their_roles_and_read_without_a_role()
    {
        Assert.Equal(AccessLevel.Read, Roles.Ceiling(Array.Empty<string>()));
        Assert.Equal(AccessLevel.Read, Roles.Ceiling([Roles.Reader]));
        Assert.Equal(AccessLevel.Manage, Roles.Ceiling([Roles.Reader, Roles.Maintainer]));
        Assert.Equal(AccessLevel.Manage, Roles.Ceiling([Roles.Administrator]));
    }

    [Theory]
    [InlineData(AccessLevel.Read, AccessLevel.Read, AccessLevel.Read)]
    [InlineData(AccessLevel.Manage, AccessLevel.Read, AccessLevel.Read)]
    [InlineData(AccessLevel.Read, AccessLevel.Manage, AccessLevel.Read)]
    [InlineData(AccessLevel.Manage, AccessLevel.Manage, AccessLevel.Manage)]
    [InlineData(AccessLevel.None, AccessLevel.Manage, AccessLevel.None)]
    public void A_grant_counts_at_most_at_the_ceiling(AccessLevel granted, AccessLevel ceiling, AccessLevel expected) =>
        Assert.Equal(expected, Roles.Effective(granted, ceiling));

    private static readonly string[] UserRoles = [Roles.Reader, Roles.Maintainer, ""];
    private static readonly AccessLevel[] DirectGrants = [AccessLevel.None, AccessLevel.Read, AccessLevel.Manage];
    /// <summary>The groups a member belongs to, each with its grant on the project (several groups, mixed levels).</summary>
    private static readonly AccessLevel[][] GroupGrants =
        [[], [AccessLevel.Read], [AccessLevel.Manage], [AccessLevel.Read, AccessLevel.Manage], [AccessLevel.Manage, AccessLevel.Manage], [AccessLevel.Read, AccessLevel.Read]];

    public static TheoryData<string, AccessLevel, int> Matrix()
    {
        var data = new TheoryData<string, AccessLevel, int>();
        foreach (var role in UserRoles)
            foreach (var direct in DirectGrants)
                for (var groups = 0; groups < GroupGrants.Length; groups++) data.Add(role, direct, groups);
        return data;
    }

    private static ProjectPermission Grant(string projectId, PrincipalType type, string principal, AccessLevel level) =>
        new() { ProjectId = projectId, PrincipalType = type, PrincipalId = principal, Level = level };

    /// <summary>
    /// Role × direct grant × group grants (none, one, several groups): the resolver's two steps (the user's own grants, then the
    /// groups of the sign-in) give read for any grant and manage only when the role allows it.
    /// </summary>
    [Theory]
    [MemberData(nameof(Matrix))]
    public void Every_combination_of_role_direct_grant_and_group_grants_is_capped_by_the_role(string role, AccessLevel direct, int groupSet)
    {
        var roles = role.Length == 0 ? Array.Empty<string>() : [role];
        var ceiling = Roles.Ceiling(roles);
        var own = direct == AccessLevel.None ? [] : new[] { Grant("p", PrincipalType.User, "u", direct) };
        var groups = GroupGrants[groupSet].Select((level, i) => Grant("p", PrincipalType.Group, "g" + i, level)).ToList();

        var scope = AccessScopeResolver.Combine(new AccessScope
        {
            IsAuthenticated = true, UserId = "u", ReadableProjects = new HashSet<string>(), ManageableProjects = new HashSet<string>(),
        }, own, ceiling);
        scope = AccessScopeResolver.Combine(scope, groups, ceiling);

        var granted = new[] { direct }.Concat(GroupGrants[groupSet]).Max();
        Assert.Equal(granted >= AccessLevel.Read, scope.CanRead("p"));
        Assert.Equal(granted == AccessLevel.Manage && role == Roles.Maintainer, scope.CanManage("p"));
        Assert.False(scope.CanRead("other"));
        Assert.False(scope.CanManage("other"));
    }

    [Theory]
    [InlineData(PrincipalType.User)]
    [InlineData(PrincipalType.Role)]
    [InlineData(PrincipalType.Group)]
    public void A_wildcard_manage_grant_lets_a_reader_read_every_project_but_manage_none(PrincipalType type)
    {
        var scope = AccessScopeResolver.Combine(new AccessScope
        {
            IsAuthenticated = true, ReadableProjects = new HashSet<string>(), ManageableProjects = new HashSet<string>(),
        }, [Grant(ProjectPermission.AllProjects, type, "x", AccessLevel.Manage)], Roles.Ceiling(Roles.Reader));
        Assert.Null(scope.ReadableProjects);
        Assert.True(scope.CanRead("any"));
        Assert.NotNull(scope.ManageableProjects);
        Assert.False(scope.CanManage("any"));

        var maintainer = AccessScopeResolver.Combine(new AccessScope
        {
            IsAuthenticated = true, ReadableProjects = new HashSet<string>(), ManageableProjects = new HashSet<string>(),
        }, [Grant(ProjectPermission.AllProjects, type, "x", AccessLevel.Manage)], Roles.Ceiling(Roles.Maintainer));
        Assert.True(maintainer.CanManage("any"));
    }

    [Fact]
    public void Group_grants_never_narrow_what_the_users_own_grants_give()
    {
        var own = AccessScopeResolver.Combine(new AccessScope
        {
            IsAuthenticated = true, ReadableProjects = new HashSet<string>(), ManageableProjects = new HashSet<string>(),
        }, [Grant("p", PrincipalType.User, "u", AccessLevel.Manage)], AccessLevel.Manage);
        var withGroup = AccessScopeResolver.Combine(own, [Grant("p", PrincipalType.Group, "g", AccessLevel.Read)], AccessLevel.Manage);
        Assert.True(withGroup.CanManage("p"));
    }

    /// <summary>What Administration → Users &amp; Access shows for a grant: the same ceiling as the resolver.</summary>
    [Theory]
    [InlineData(PrincipalType.User, AccessLevel.Manage, new[] { Roles.Reader }, AccessLevel.Read, GrantCeiling.Role, Roles.Reader)]
    [InlineData(PrincipalType.User, AccessLevel.Manage, new[] { Roles.Maintainer }, AccessLevel.Manage, GrantCeiling.None, null)]
    [InlineData(PrincipalType.User, AccessLevel.Manage, new[] { Roles.Administrator }, AccessLevel.Manage, GrantCeiling.None, null)]
    [InlineData(PrincipalType.User, AccessLevel.Manage, new string[0], AccessLevel.Read, GrantCeiling.Role, Roles.Reader)]
    [InlineData(PrincipalType.User, AccessLevel.Read, new[] { Roles.Reader }, AccessLevel.Read, GrantCeiling.None, null)]
    [InlineData(PrincipalType.Role, AccessLevel.Manage, new[] { Roles.Reader }, AccessLevel.Read, GrantCeiling.Role, Roles.Reader)]
    [InlineData(PrincipalType.Role, AccessLevel.Manage, new[] { Roles.Maintainer }, AccessLevel.Manage, GrantCeiling.None, null)]
    [InlineData(PrincipalType.Group, AccessLevel.Manage, new string[0], AccessLevel.Manage, GrantCeiling.MemberRole, Roles.Reader)]
    [InlineData(PrincipalType.Group, AccessLevel.Read, new string[0], AccessLevel.Read, GrantCeiling.None, null)]
    public void The_grant_list_reports_the_effective_level(PrincipalType type, AccessLevel granted, string[] roles, AccessLevel effective,
        GrantCeiling ceiling, string? ceilingRole)
    {
        var result = UserService.EffectiveGrant(type, granted, roles);
        Assert.Equal(effective, result.Effective);
        Assert.Equal(ceiling, result.Ceiling);
        Assert.Equal(ceilingRole, result.Role);
    }
}
