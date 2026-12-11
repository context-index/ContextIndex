// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Modules.Notifications;

namespace ContextIndex.UnitTests.ClientSync;

/// <summary>The privacy boundary of personal projects on <see cref="AccessScope"/> (P1-03).</summary>
public sealed class PersonalProjectBoundaryTests
{
    private const string Mine = "u-aaaaaaaaaa";
    private const string Theirs = "u-bbbbbbbbbb";
    private static readonly PersonalProjectMap Map = new([new(Mine, "owner"), new(Theirs, "someone")]);

    private static AccessScope Administrator => new()
    {
        IsAuthenticated = true, UserId = "admin", IsAdministrator = true, CanManageAll = true, ReadableProjects = null, ManageableProjects = null,
    };

    private static AccessScope Reader(string userId, params string[] readable) => new()
    {
        IsAuthenticated = true, UserId = userId, ReadableProjects = readable.ToHashSet(StringComparer.Ordinal), ManageableProjects = new HashSet<string>(),
    };

    [Fact]
    public void Administrators_and_all_projects_scopes_lose_other_users_personal_projects()
    {
        foreach (var scope in new[] { Administrator, Reader("star") with { ReadableProjects = null, ManageableProjects = null } })
        {
            var bounded = PersonalProjectBoundary.Apply(scope, Map);
            Assert.True(bounded.CanRead("company"));
            Assert.True(bounded.CanManage("company"));
            foreach (var id in new[] { Mine, Theirs, Mine.ToUpperInvariant() })
            {
                Assert.False(bounded.CanRead(id), id);
                Assert.False(bounded.CanManage(id), id);
                Assert.True(bounded.IsHidden(id), id);
            }
            Assert.Equal(["company"], bounded.FilterReadable(["company", Mine, Theirs], null));
            Assert.Empty(bounded.FilterReadable(["company", Mine], [Mine.ToUpperInvariant()]));
            Assert.Equal(new HashSet<string> { "company" }, bounded.ExplicitReadable(["company", Mine, Theirs]));
            Assert.Equal(new HashSet<string> { "company" }, bounded.ExplicitManageable(["company", Mine, Theirs]));
        }
    }

    [Fact]
    public void The_owner_reads_their_own_personal_project_whatever_the_role_but_never_manages_it()
    {
        var owner = PersonalProjectBoundary.Apply(Reader("owner", "company"), Map);
        Assert.True(owner.CanRead(Mine));
        Assert.False(owner.CanManage(Mine));
        Assert.False(owner.CanRead(Theirs));
        Assert.Contains(Mine, owner.ReadableProjects!);
        Assert.Contains(Mine, owner.OwnedPersonalProjects);

        // A grant that names someone else's personal project gives nothing.
        var granted = PersonalProjectBoundary.Apply(Reader("intruder", Theirs) with { ManageableProjects = new HashSet<string> { Theirs } }, Map);
        Assert.False(granted.CanRead(Theirs));
        Assert.False(granted.CanManage(Theirs));
        Assert.DoesNotContain(Theirs, granted.ReadableProjects!);
    }

    [Fact]
    public void Without_personal_projects_nothing_changes()
    {
        var admin = PersonalProjectBoundary.Apply(Administrator, PersonalProjectMap.Empty);
        Assert.False(admin.HasPersonalBoundary);
        Assert.Null(admin.ExplicitReadable(["a"]));
        Assert.Null(admin.ExplicitManageable(["a"]));
        Assert.False(PersonalProjectBoundary.Apply(AccessScope.Anonymous, Map).CanRead(Mine));
    }

    [Fact]
    public void Ids_are_random_well_formed_and_reserved()
    {
        var ids = Enumerable.Range(0, 5000).Select(_ => PersonalProjectIds.NewId()).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.All(ids, id => Assert.True(PersonalProjectIds.IsWellFormed(id), id));
        Assert.True(PersonalProjectIds.IsReserved("u-anything"));
        Assert.True(PersonalProjectIds.IsReserved("U-Anything"));
        Assert.False(PersonalProjectIds.IsReserved("user-guide"));
        Assert.False(PersonalProjectIds.IsWellFormed("u-ABCDEFGHJK"));
        Assert.False(PersonalProjectIds.IsWellFormed("u-abcdefghi"));
        Assert.False(PersonalProjectIds.IsWellFormed("u-abcdefghil"));
    }

    [Fact]
    public async Task The_map_answers_owners_and_hidden_sets_and_announced_projects_are_hidden_at_once()
    {
        Assert.Equal("owner", Map.OwnerOf(Mine.ToUpperInvariant()));
        Assert.Null(Map.OwnerOf("company"));
        Assert.Equal(new HashSet<string> { Theirs }, Map.HiddenFrom("owner"));
        Assert.Equal(new HashSet<string> { Mine, Theirs }, Map.HiddenFrom("admin"));
        Assert.Equal(new HashSet<string> { Mine, Theirs }, Map.HiddenFrom(null));

        var directory = new StaticPersonalProjectDirectory();
        directory.Announce("u-cccccccccc", "owner");
        var map = await directory.GetAsync(CancellationToken.None);
        Assert.False(PersonalProjectBoundary.Apply(Administrator, map).CanRead("u-cccccccccc"));
        Assert.True(PersonalProjectBoundary.Apply(Reader("owner"), map).CanRead("u-cccccccccc"));
    }

    [Fact]
    public void Notification_recipients_honour_the_boundary_also_as_administrators()
    {
        var admin = NotificationRecipient.From(PersonalProjectBoundary.Apply(Administrator, Map));
        Assert.True(admin.CanRead("company"));
        Assert.False(admin.CanRead(Theirs));
        Assert.True(admin.IsHidden(Theirs));
        var owner = NotificationRecipient.From(PersonalProjectBoundary.Apply(Reader("owner"), Map));
        Assert.True(owner.CanRead(Mine));
        Assert.False(owner.IsHidden(Mine));
        // The old record shape (no hidden set) keeps working.
        Assert.True(new NotificationRecipient("x", true, null).CanRead(Theirs));
    }
}
