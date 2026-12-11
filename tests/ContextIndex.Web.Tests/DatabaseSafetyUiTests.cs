// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Web.Components.Shared;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Administration → Database: the disabled "migrate existing data" placeholder appears only for a switch between database
/// systems; the connection checks explain a missing CREATEDB privilege with its fix.
/// </summary>
public sealed class DatabaseSafetyUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public DatabaseSafetyUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public ValueTask DisposeAsync() => context.DisposeAsync();

    private IRenderedComponent<ManagementMigrationOption> Option(DatabaseProvider current, DatabaseProvider selected) =>
        context.Render<ManagementMigrationOption>(p => p.Add(c => c.Current, current).Add(c => c.Selected, selected));

    [Theory]
    [InlineData(DatabaseProvider.Sqlite, DatabaseProvider.PostgreSql, "Migrate existing data from SQLite to PostgreSQL")]
    [InlineData(DatabaseProvider.PostgreSql, DatabaseProvider.Sqlite, "Migrate existing data from PostgreSQL to SQLite")]
    public void The_migration_option_names_the_direction_and_is_not_available(DatabaseProvider current, DatabaseProvider selected, string label)
    {
        var cut = Option(current, selected);
        var option = One(cut, "[data-testid=migrate-management-data]");
        Assert.Contains(label, option.TextContent, StringComparison.Ordinal);
        Assert.Contains("This feature is currently not available.", option.TextContent, StringComparison.Ordinal);
        var checkbox = One(cut, "input[type=checkbox]");
        Assert.True(checkbox.HasAttribute("disabled"));
        Assert.False(checkbox.HasAttribute("checked"));
        foreach (var word in new[] { "premium", "paid", "plugin", "licens" })
            Assert.DoesNotContain(word, cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(DatabaseProvider.Sqlite)]
    [InlineData(DatabaseProvider.PostgreSql)]
    public void The_migration_option_is_hidden_when_the_database_system_stays_the_same(DatabaseProvider provider)
    {
        var cut = Option(provider, provider);
        Assert.Empty(All(cut, "[data-testid=migrate-management-data]"));
        Assert.Empty(All(cut, "input[type=checkbox]"));
    }

    [Fact]
    public void A_role_without_createdb_is_explained_with_the_fix()
    {
        var report = new ConnectorTestReport
        {
            Checks =
            [
                new ConnectorCheck(ConnectorCheckIds.Authentication, CheckStatus.Verified, "Signed in as 'ci'."),
                new ConnectorCheck(ConnectorCheckIds.CreateDatabase, CheckStatus.NotPermitted, "'ci' cannot create databases. Grant it with: ALTER ROLE \"ci\" CREATEDB;"),
            ],
        };
        var cut = context.Render<ConnectorChecks>(p => p.Add(c => c.Report, report));
        Assert.Contains("needs CREATEDB", One(cut, "[data-testid=createdb-required]").TextContent, StringComparison.Ordinal);
        Assert.Contains("ALTER ROLE \"ci\" CREATEDB;", One(cut, "[data-check=create-database]").TextContent, StringComparison.Ordinal);
        Assert.Contains("cannot be provisioned", cut.Markup, StringComparison.Ordinal);

        var ready = context.Render<ConnectorChecks>(p => p.Add(c => c.Report, report with
        {
            Checks = [new ConnectorCheck(ConnectorCheckIds.CreateDatabase, CheckStatus.Verified, "'ci' has the CREATEDB privilege.")],
        }));
        Assert.Empty(All(ready, "[data-testid=createdb-required]"));
    }
}
