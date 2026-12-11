// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Web.Components.Pages.Admin;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>Administration → Database connections: pools, connections in use, server limits, the budget warning and SQLite facts.</summary>
public sealed class DatabaseConnectionsUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public DatabaseConnectionsUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public ValueTask DisposeAsync() => context.DisposeAsync();

    private static PoolSettingsView Settings(int max, int min = 0) => new()
    {
        Pooling = true, MaxPoolSize = max, MinPoolSize = min, ConnectionTimeoutSeconds = 15, CommandTimeoutSeconds = 30, ConnectionIdleLifetimeSeconds = 300,
        ApplicationName = "ContextIndex",
    };

    /// <summary>Management database (100 + 100) and two project databases (2 × 5) on a server with 100 - 3 available connections.</summary>
    private static DatabaseConnectionsReport Postgres(int maxConnections = 100, int clients = 12, string? hiddenState = null) => new()
    {
        ManagementProvider = ProjectStorageProviders.PostgreSql, PostgresProjectDatabases = 2, PostgresMaxOpenDatabases = 14, PostgresMaxPoolSizePerDatabase = 5,
        PoolStatisticsAvailable = true, GeneratedAt = DateTimeOffset.UtcNow,
        Servers =
        [
            new PostgresServerConnections
            {
                Server = "db.example.internal:5432",
                Pools =
                [
                    new ConnectionPoolView { Kind = ConnectionPoolKinds.Management, Database = "contextindex", Settings = Settings(100), InUse = 2, Idle = 3 },
                    new ConnectionPoolView { Kind = ConnectionPoolKinds.SharedKnowledge, Database = "contextindex", Settings = Settings(100), InUse = 0, Idle = 0 },
                    new ConnectionPoolView { Kind = ConnectionPoolKinds.ProjectDatabases, Settings = Settings(5) with { ConnectionIdleLifetimeSeconds = 15 }, Pools = 2, InUse = 1, Idle = 1 },
                ],
                Facts = new PostgresServerFacts
                {
                    MaxConnections = maxConnections, SuperuserReservedConnections = 3, ClientConnections = clients, Version = "17.2",
                    Activity =
                    [
                        new ServerActivityRow("contextindex", "", "idle", 3),
                        new ServerActivityRow("ci_shop_backend_1", "ContextIndex", hiddenState ?? "active", 1),
                    ],
                },
            },
        ],
    };

    private IRenderedComponent<DatabaseConnectionUsage> Render(DatabaseConnectionsReport report, int processes = 2) =>
        context.Render<DatabaseConnectionUsage>(p => p.Add(c => c.Report, report).Add(c => c.Processes, processes));

    [Fact]
    public void A_budget_that_can_exceed_the_server_shows_a_warning_with_what_to_change()
    {
        var cut = Render(Postgres());
        var warning = One(cut, "[data-testid=budget-warning]");
        // (100 + 100 + 2 × 5) × 2 processes = 420 > 97 available.
        Assert.Contains("2 processes need 420 connections", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("accepts only 97", warning.TextContent, StringComparison.Ordinal);
        var fixes = warning.QuerySelectorAll("li").Select(l => l.TextContent).ToList();
        Assert.Contains(fixes, f => f.Contains("Maximum Pool Size=20", StringComparison.Ordinal));
        Assert.Contains(fixes, f => f.Contains("PostgresMaxPoolSizePerDatabase (now 5)", StringComparison.Ordinal) && f.Contains("PostgresMaxOpenDatabases (now 14)", StringComparison.Ordinal));
        Assert.Contains(fixes, f => f.Contains("max_connections on the server (now 100)", StringComparison.Ordinal) && f.Contains("PgBouncer", StringComparison.Ordinal));
        Assert.Empty(All(cut, "[data-testid=budget-ok]"));
    }

    [Fact]
    public void Pools_settings_usage_and_server_limits_are_listed_without_secrets()
    {
        var cut = Render(Postgres());
        Assert.Equal("100", One(cut, "[data-testid=max-connections] .ci-stat-value").TextContent.Trim());
        Assert.Equal("3", One(cut, "[data-testid=reserved-connections] .ci-stat-value").TextContent.Trim());
        Assert.Equal("97", One(cut, "[data-testid=available-connections] .ci-stat-value").TextContent.Trim());
        Assert.Equal("12", One(cut, "[data-testid=server-connections] .ci-stat-value").TextContent.Trim());
        Assert.Contains("4 of them by ContextIndex", One(cut, "[data-testid=server-connections]").TextContent, StringComparison.Ordinal);
        Assert.Equal("210", One(cut, "[data-testid=worst-case] .ci-stat-value").TextContent.Trim());
        var projects = One(cut, "td[data-pool=project-databases]").ParentElement!.QuerySelectorAll("td").Select(t => t.TextContent.Trim()).ToList();
        Assert.Equal("Project databases", projects[0]);
        Assert.Equal("2", projects[1]);
        Assert.Equal("0–5", projects[2]);
        Assert.Equal("15 s / 30 s", projects[3]);
        Assert.Equal("15 s", projects[4]);
        Assert.Equal("Disabled", projects[5]);
        Assert.Equal("1 / 1", projects[7]);
        Assert.Equal("10", projects[8]);
        Assert.Contains("contextindex", One(cut, "td[data-pool=management]").TextContent, StringComparison.Ordinal);
        Assert.Equal(2, All(cut, "[data-testid=connection-activity] tbody tr").Count);
        Assert.DoesNotContain("Password=", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Host=", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(All(cut, "[data-testid=states-hidden]"));
        Assert.Empty(All(cut, "[data-testid=near-limit]"));
    }

    [Fact]
    public void The_warning_follows_the_number_of_processes()
    {
        var report = Postgres(maxConnections: 500);
        var cut = Render(report, processes: 1);
        Assert.Contains("Worst case 210 connections for 1 processes; the server accepts 497.", One(cut, "[data-testid=budget-ok]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=budget-warning]"));
        One(cut, "#connection-processes").Change("3");
        cut.WaitForAssertion(() => Assert.Contains("3 processes need 630 connections", One(cut, "[data-testid=budget-warning]").TextContent, StringComparison.Ordinal));
        Assert.Empty(All(cut, "[data-testid=budget-ok]"));
    }

    [Fact]
    public void Hidden_session_states_and_a_nearly_full_server_are_pointed_out()
    {
        var cut = Render(Postgres(clients: 90, hiddenState: PostgresActivityStates.Unknown));
        Assert.Contains("pg_read_all_stats", One(cut, "[data-testid=states-hidden]").TextContent, StringComparison.Ordinal);
        Assert.Contains("90 of 97 available connections", One(cut, "[data-testid=near-limit]").TextContent, StringComparison.Ordinal);
        Assert.Contains(All(cut, "[data-testid=connection-activity] td"), t => t.TextContent.Trim() == "unknown");
    }

    [Fact]
    public void Sqlite_installations_show_the_file_journal_mode_and_timeouts_and_no_postgresql_parts()
    {
        var cut = Render(new DatabaseConnectionsReport
        {
            ManagementProvider = ProjectStorageProviders.Sqlite, GeneratedAt = DateTimeOffset.UtcNow,
            Sqlite = new SqliteDatabaseView
            {
                File = "/var/lib/contextindex/contextindex.db", SizeBytes = 5 * 1024 * 1024, JournalMode = "wal", BusyTimeoutMilliseconds = 0, CommandTimeoutSeconds = 30,
                ProjectDatabases = 3, ProjectDirectory = "/var/lib/contextindex/projects",
            },
        });
        var sqlite = One(cut, "[data-testid=sqlite-connections]");
        Assert.Contains("/var/lib/contextindex/contextindex.db", sqlite.TextContent, StringComparison.Ordinal);
        Assert.Equal("WAL", One(cut, "[data-testid=sqlite-journal-mode]").TextContent.Trim());
        Assert.Contains("30 s", sqlite.TextContent, StringComparison.Ordinal);
        Assert.Contains("0 ms", sqlite.TextContent, StringComparison.Ordinal);
        Assert.NotNull(One(cut, "[data-testid=no-postgres]"));
        Assert.Empty(All(cut, "[data-testid=pg-server]"));
        Assert.Empty(All(cut, "#connection-processes"));
    }

    [Fact]
    public void Arabic_renders_translated_labels_and_keeps_technical_values_left_to_right()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar");
        var cut = Render(Postgres());
        Assert.Contains("الاتصالات", One(cut, "[data-testid=connection-usage] h2").TextContent, StringComparison.Ordinal);
        Assert.Contains("قد تنفد اتصالات الخادم", One(cut, "[data-testid=budget-warning]").TextContent, StringComparison.Ordinal);
        Assert.Equal("ltr", One(cut, "td[data-pool=management] .ci-mono").GetAttribute("dir"));
        Assert.All(All(cut, "[data-testid=connection-activity] td.ci-mono"), cell => Assert.Equal("ltr", cell.GetAttribute("dir")));
    }
}
