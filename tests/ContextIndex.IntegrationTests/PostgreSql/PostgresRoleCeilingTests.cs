// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>The role ceiling of user, role and group grants (<see cref="RoleCeilingMatrix"/>) against a PostgreSQL management database.</summary>
public sealed class PostgresRoleCeilingTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    [Fact]
    public async Task The_role_caps_every_combination_of_user_role_and_group_grants()
    {
        Assert.SkipUnless(PostgresTestDatabase.IsConfigured, PostgresTestDatabase.SkipReason);
        await using var db = database.CreateDbContext();
        Assert.Equal(3 * 3 * 6 * 3, await RoleCeilingMatrix.VerifyAsync(db, TestContext.Current.CancellationToken));
    }
}
