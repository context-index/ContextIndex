// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;

namespace ContextIndex.UnitTests.Security;

public sealed class AccessScopeTests
{
    [Fact]
    public void A_scope_without_explicit_projects_reads_nothing()
    {
        var scope = new AccessScope { IsAuthenticated = true, UserId = "u1", DisplayName = "user" };
        Assert.NotNull(scope.ReadableProjects);
        Assert.False(scope.CanRead("any"));
        Assert.False(scope.CanManage("any"));
        Assert.Empty(scope.FilterReadable(["a", "b"], null));
    }

    [Fact]
    public void Only_explicit_administrator_and_local_scopes_read_every_project()
    {
        Assert.True(AccessScope.LocalAdministrator("cli").CanRead("any"));
        Assert.True(AccessScope.LocalReader("mcp").CanRead("any"));
        Assert.False(AccessScope.LocalReader("mcp").CanManage("any"));
        Assert.False(AccessScope.Anonymous.CanRead("any"));
        var granted = new AccessScope { IsAuthenticated = true, ReadableProjects = new HashSet<string> { "a" } };
        Assert.Equal(["a"], granted.FilterReadable(["a", "b"], null));
    }
}
