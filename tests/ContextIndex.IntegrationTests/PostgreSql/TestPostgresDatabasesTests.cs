// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Storage;
using ContextIndex.TestSupport;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>The sweep of leftover test databases drops only names of the tests' own pattern, and only old ones.</summary>
public sealed class TestPostgresDatabasesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 15, 30, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_name_matches_the_pattern_and_carries_its_creation_time()
    {
        var name = TestPostgresDatabases.NewName("env", Now);

        Assert.Matches(TestPostgresDatabases.Pattern(), name);
        Assert.StartsWith("ci_t_env_202612101530_", name, StringComparison.Ordinal);
        Assert.Equal(Now, TestPostgresDatabases.CreatedAt(name));
        Assert.True(name.Length <= 63);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Env")]
    [InlineData("env_x")]
    [InlineData("abcdefghijklm")]
    public void An_invalid_kind_is_rejected(string kind) =>
        Assert.Throws<ArgumentException>(() => TestPostgresDatabases.NewName(kind, Now));

    [Fact]
    public void Product_and_other_names_are_never_test_databases()
    {
        string[] names =
        [
            DatabaseNames.PostgresDatabase("installation", "shop-db", 1),
            DatabaseNames.PostgresDatabase("installation", "t-env-202612101530", 1),
            "ci_probe_0123456789", "postgres", "contextindex", "ci_t_env_202612101530_3f2a9c1", "ci_t_env_2026121015_3f2a9c1b",
            "ci_t_env_202612101530_3f2a9c1bx", "ci_t_env_202612101530_3F2A9C1B", "xci_t_env_202612101530_3f2a9c1b",
        ];

        Assert.All(names, name => Assert.Null(TestPostgresDatabases.CreatedAt(name)));
        Assert.Empty(TestPostgresDatabases.Leftovers(names, Now.AddYears(1)));
    }

    [Fact]
    public void Only_test_databases_older_than_the_cutoff_are_leftovers()
    {
        var old = TestPostgresDatabases.NewName("env", Now.AddHours(-7));
        var young = TestPostgresDatabases.NewName("env", Now.AddHours(-1));

        Assert.Equal([old], TestPostgresDatabases.Leftovers([young, "ci_shop_db_0123456789", old], Now.AddHours(-6)));
    }
}
