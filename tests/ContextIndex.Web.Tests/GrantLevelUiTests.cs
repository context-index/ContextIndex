// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Administration → Users &amp; Access shows what the role ceiling makes of a grant: the effective level of a Manage grant to a Reader
/// (or the Reader role) with a short reason, and for a group's Manage grant that only members whose role allows it manage.
/// </summary>
public sealed class GrantLevelUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public GrantLevelUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private IStringLocalizer<SharedResource> Localizer => context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();

    private static PermissionSummary Grant(PrincipalType type, string principal, AccessLevel level, IReadOnlyCollection<string> roles)
    {
        var (effective, ceiling, role) = UserService.EffectiveGrant(type, level, roles);
        return new PermissionSummary(1, "alpha", type.ToString(), principal, principal, level.ToString(), DateTimeOffset.UtcNow, effective.ToString(), ceiling, role);
    }

    [Fact]
    public void A_manage_grant_to_a_reader_shows_the_effective_read_level_and_why()
    {
        var cut = context.Render<GrantLevel>(p => p.Add(c => c.Permission, Grant(PrincipalType.User, "rita", AccessLevel.Manage, [Roles.Reader])));
        Assert.Equal("Manage", cut.Find("[data-testid=grant-level]").TextContent.Trim());
        Assert.Equal("Effective: Read. The Reader role allows no more.", cut.Find("[data-testid=grant-ceiling]").TextContent.Trim());

        var role = context.Render<GrantLevel>(p => p.Add(c => c.Permission, Grant(PrincipalType.Role, Roles.Reader, AccessLevel.Manage, [Roles.Reader])));
        Assert.Equal("Effective: Read. The Reader role allows no more.", role.Find("[data-testid=grant-ceiling]").TextContent.Trim());
    }

    [Fact]
    public void A_groups_manage_grant_says_it_depends_on_each_members_role()
    {
        var cut = context.Render<GrantLevel>(p => p.Add(c => c.Permission, Grant(PrincipalType.Group, "ops", AccessLevel.Manage, [])));
        Assert.Contains("Maintainer or Administrator", cut.Find("[data-testid=grant-ceiling]").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PrincipalType.User, AccessLevel.Manage, Roles.Maintainer)]
    [InlineData(PrincipalType.User, AccessLevel.Read, Roles.Reader)]
    [InlineData(PrincipalType.Group, AccessLevel.Read, "")]
    [InlineData(PrincipalType.Role, AccessLevel.Manage, Roles.Maintainer)]
    public void Grants_that_take_effect_as_granted_have_no_note(PrincipalType type, AccessLevel level, string role)
    {
        var cut = context.Render<GrantLevel>(p => p.Add(c => c.Permission, Grant(type, "x", level, role.Length == 0 ? [] : [role])));
        Assert.Empty(cut.FindAll("[data-testid=grant-ceiling]"));
    }

    [Fact]
    public void The_grant_form_warns_before_a_manage_grant_that_the_role_caps()
    {
        Assert.Equal("The Reader role allows reading only, so this grant counts as Read. Raise the role to Maintainer to let it manage.",
            AccessUi.FormHint(Localizer, PrincipalType.User, AccessLevel.Manage, [Roles.Reader]));
        Assert.Equal(AccessUi.FormHint(Localizer, PrincipalType.User, AccessLevel.Manage, [Roles.Reader]),
            AccessUi.FormHint(Localizer, PrincipalType.Role, AccessLevel.Manage, [Roles.Reader]));
        Assert.Null(AccessUi.FormHint(Localizer, PrincipalType.User, AccessLevel.Manage, [Roles.Maintainer]));
        Assert.Null(AccessUi.FormHint(Localizer, PrincipalType.User, AccessLevel.Read, [Roles.Reader]));
        Assert.Null(AccessUi.FormHint(Localizer, PrincipalType.User, AccessLevel.Manage, null));
        Assert.Contains("Maintainer or Administrator", AccessUi.FormHint(Localizer, PrincipalType.Group, AccessLevel.Manage, null), StringComparison.Ordinal);
        Assert.Null(AccessUi.FormHint(Localizer, PrincipalType.Group, AccessLevel.Read, null));
    }

    /// <summary>Every UI language words the ceiling in its own terms (role and level names included), never the English fallback.</summary>
    [Theory]
    [InlineData("ar")]
    [InlineData("de")]
    [InlineData("el")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("pt")]
    [InlineData("tr")]
    public void The_ceiling_notes_are_translated(string culture)
    {
        var english = AccessUi.CeilingNote(Localizer, Grant(PrincipalType.User, "rita", AccessLevel.Manage, [Roles.Reader]));
        var englishGroup = AccessUi.CeilingNote(Localizer, Grant(PrincipalType.Group, "ops", AccessLevel.Manage, []));
        var englishHint = AccessUi.FormHint(Localizer, PrincipalType.User, AccessLevel.Manage, [Roles.Reader]);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var note = AccessUi.CeilingNote(Localizer, Grant(PrincipalType.User, "rita", AccessLevel.Manage, [Roles.Reader]))!;
        Assert.NotEqual(english, note);
        Assert.Contains(Localizer["RoleReader"].Value, note, StringComparison.Ordinal);
        Assert.Contains(Localizer["AccessRead"].Value, note, StringComparison.Ordinal);
        Assert.NotEqual(englishGroup, AccessUi.CeilingNote(Localizer, Grant(PrincipalType.Group, "ops", AccessLevel.Manage, [])));
        var hint = AccessUi.FormHint(Localizer, PrincipalType.User, AccessLevel.Manage, [Roles.Reader])!;
        Assert.NotEqual(englishHint, hint);
        Assert.Contains(Localizer["RoleReader"].Value, hint, StringComparison.Ordinal);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
