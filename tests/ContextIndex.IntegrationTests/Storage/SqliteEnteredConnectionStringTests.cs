// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// A SQLite connection string an administrator enters for the management database (Administration → Database, its API and CLI) may
/// only name a file directly in the data directory and a few settings; it is rebuilt from the checked values before it is tested or
/// saved. Everything else is refused with a translated service message, never opened, and audited without the string.
/// </summary>
public sealed class SqliteEnteredConnectionStringTests : IDisposable
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private readonly string dataDirectory = Path.GetFullPath(Path.Join(Path.GetTempPath(), "ci-sqlite-entered-" + Guid.NewGuid().ToString("N")[..8], "data"));
    private readonly string outside;

    public SqliteEnteredConnectionStringTests()
    {
        Directory.CreateDirectory(dataDirectory);
        outside = Path.Join(Path.GetDirectoryName(dataDirectory), "outside");
        Directory.CreateDirectory(outside);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(Path.GetDirectoryName(dataDirectory)!, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: the temporary folder is left behind.
            System.Diagnostics.Trace.TraceWarning($"Could not delete the test folder: {ex.Message}");
        }
    }

    private EnteredConnectionString Check(string connectionString) => SqliteEnteredConnectionString.Check(connectionString, dataDirectory);

    private string InData(string name) => Path.Join(dataDirectory, name);

    [Fact]
    public void The_default_connection_string_is_accepted_unchanged()
    {
        var module = new SqliteProviderModule();
        var paths = new DataPaths(dataDirectory);
        var standard = module.DefaultConnectionString(paths)!;
        var result = module.CheckEnteredConnectionString(standard, paths);
        Assert.Null(result.Refusal);
        Assert.Equal(standard, result.ConnectionString);
    }

    [Theory]
    [InlineData("Data Source=contextindex.db", "contextindex.db")]
    [InlineData("data source=Management_2.sqlite3", "Management_2.sqlite3")]
    [InlineData("Filename=./main-db.sqlite", "main-db.sqlite")]
    [InlineData("DataSource=\"x.db\"", "x.db")]
    public void A_file_directly_in_the_data_directory_is_accepted_and_rebuilt_with_its_full_path(string entered, string file)
    {
        var result = Check(entered);
        Assert.Null(result.Refusal);
        Assert.Equal(InData(file), new SqliteConnectionStringBuilder(result.ConnectionString).DataSource);
    }

    [Fact]
    public void The_full_path_and_the_allowed_settings_are_kept()
    {
        var entered = $"Data Source={InData("contextindex.db")};Mode=ReadWrite;Cache=Private;Foreign Keys=False;Pooling=False";
        var result = Check(entered);
        Assert.Null(result.Refusal);
        var rebuilt = new SqliteConnectionStringBuilder(result.ConnectionString);
        Assert.Equal(InData("contextindex.db"), rebuilt.DataSource);
        Assert.Equal(SqliteOpenMode.ReadWrite, rebuilt.Mode);
        Assert.Equal(SqliteCacheMode.Private, rebuilt.Cache);
        Assert.False(rebuilt.ForeignKeys);
        Assert.False(rebuilt.Pooling);
        // Only the keys that were entered are written.
        Assert.Equal($"Data Source={InData("x.db")};Foreign Keys=True", Check("Data Source=x.db;Foreign Keys=True").ConnectionString);
    }

    public static TheoryData<string> RefusedFiles() => new()
    {
        // In-memory, temporary and URI databases.
        "Data Source=:memory:",
        "Data Source=",
        "Data Source= ",
        "Mode=ReadWrite",
        "Data Source=file:contextindex.db?mode=rwc",
        "Data Source=file:///etc/passwd",
        "Data Source=file::memory:?cache=shared",
        // Path traversal and other folders.
        "Data Source=../contextindex.db",
        "Data Source=..\\contextindex.db",
        "Data Source=sub/contextindex.db",
        "Data Source=projects/alpha.db",
        "Data Source=./../outside/x.db",
        // UNC and device paths.
        "Data Source=\\\\server\\share\\contextindex.db",
        "Data Source=//server/share/contextindex.db",
        "Data Source=\\\\?\\C:\\data\\contextindex.db",
        "Data Source=\\\\.\\C:\\data\\contextindex.db",
        // Names: other extensions, other files of the data directory, alternate data streams, reserved device names, odd characters.
        "Data Source=database.json",
        "Data Source=contextindex.db-wal",
        "Data Source=contextindex.db.schema.lock",
        "Data Source=contextindex",
        "Data Source=a:b.db",
        "Data Source=contextindex.db:stream",
        "Data Source=CON.db",
        "Data Source=nul.sqlite",
        "Data Source=.hidden.db",
        "Data Source=-x.db",
        "Data Source=my file.db",
        "Data Source=caf\u00e9.db",
        "Data Source=x\u0000.db",
    };

    [Theory]
    [MemberData(nameof(RefusedFiles))]
    public void Other_places_and_names_are_refused(string entered)
    {
        var result = Check(entered);
        Assert.Null(result.ConnectionString);
        Assert.True(result.Refusal == ServiceMessages.DbSqliteFileRefused || result.Refusal!.StartsWith("The connection string is invalid", StringComparison.Ordinal),
            result.Refusal);
    }

    [Fact]
    public void An_absolute_path_outside_the_data_directory_is_refused()
    {
        Assert.Equal(ServiceMessages.DbSqliteFileRefused, Check($"Data Source={Path.Join(outside, "x.db")}").Refusal);
        Assert.Equal(ServiceMessages.DbSqliteFileRefused, Check($"Data Source={Path.Join(dataDirectory, "..", "outside", "x.db")}").Refusal);
        // A sibling folder whose name starts like the data directory.
        Assert.Equal(ServiceMessages.DbSqliteFileRefused, Check($"Data Source={dataDirectory}2{Path.DirectorySeparatorChar}x.db").Refusal);
        Assert.Equal(ServiceMessages.DbSqliteFileRefused, Check($"Data Source={Path.Join(Path.GetTempPath(), "x.db")}").Refusal);
    }

    [Theory]
    [InlineData("Data Source=x.db;Password=secret")]
    [InlineData("Data Source=x.db;Vfs=unix-none")]
    [InlineData("Data Source=x.db;Default Timeout=5")]
    [InlineData("Data Source=x.db;Command Timeout=5")]
    [InlineData("Data Source=x.db;Recursive Triggers=True")]
    [InlineData("Data Source=x.db;Mode=Memory")]
    [InlineData("Data Source=x.db;Mode=ReadOnly")]
    [InlineData("Data Source=x.db;Cache=Shared")]
    public void Other_settings_are_refused(string entered)
    {
        var result = Check(entered);
        Assert.Null(result.ConnectionString);
        Assert.Equal(ServiceMessages.DbSqliteSettingRefused, result.Refusal);
    }

    [Fact]
    public void A_malformed_string_is_refused_as_invalid()
    {
        var result = Check("Data Source=x.db;NoSuchKeyword=1");
        Assert.Null(result.ConnectionString);
        Assert.StartsWith("The connection string is invalid", result.Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_symbolic_link_in_the_data_directory_is_refused()
    {
        var target = Path.Join(outside, "target.db");
        File.WriteAllBytes(target, []);
        var link = InData("linked.db");
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip("Creating symbolic links is not permitted here: " + ex.Message);
        }
        Assert.Equal(ServiceMessages.DbSqliteFileRefused, Check("Data Source=linked.db").Refusal);
        Assert.Equal(ServiceMessages.DbSqliteFileRefused, Check($"Data Source={link}").Refusal);
    }

    [Fact]
    public void A_directory_link_named_like_a_database_is_refused()
    {
        SourcePolicyReportTests.CreateDirectoryLinkOrSkip(InData("folder.db"), outside);
        Assert.Equal(ServiceMessages.DbSqliteFileRefused, Check("Data Source=folder.db").Refusal);
    }

    [Fact]
    public void Postgresql_strings_pass_unchanged()
    {
        IDatabaseProviderModule module = new Infrastructure.PostgreSql.PostgreSqlProviderModule();
        var result = module.CheckEnteredConnectionString("Host=db;Database=contextindex", new DataPaths(dataDirectory));
        Assert.Equal("Host=db;Database=contextindex", result.ConnectionString);
    }

    [Fact]
    public async Task The_management_database_service_refuses_tests_and_selections_outside_the_data_directory_and_audits_them()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var target = Path.Join(env.Root, "elsewhere.db");
        var request = new ManagementDatabaseRequest { Provider = "sqlite", ConnectionString = $"Data Source={target}" };

        var test = await env.WithScopeAsync(sp => sp.GetRequiredService<ManagementDatabaseService>().TestAsync(TestEnvironment.Admin, request, Ct));
        Assert.False(test.Success);
        Assert.Equal(ServiceMessages.DbSqliteFileRefused, test.Message);
        Assert.False(File.Exists(target), "a refused file is never opened or created");

        var refused = await Assert.ThrowsAsync<ValidationException>(() =>
            env.WithScopeAsync(sp => sp.GetRequiredService<ManagementDatabaseService>().SaveAsync(TestEnvironment.Admin, request, Ct)));
        Assert.Equal(ServiceMessages.DbSqliteFileRefused, Assert.Single(refused.Errors["connectionString"]));
        Assert.Null(DatabaseBootstrap.ReadSelection(new DataPaths(env.DataDirectory)));

        var audit = await env.WithScopeAsync(sp => sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == "database.connection-tested" || a.Action == "database.selection-refused").ToListAsync(Ct));
        var tested = Assert.Single(audit, a => a.Action == "database.connection-tested");
        Assert.False(tested.Success);
        Assert.Contains(ServiceMessages.DbSqliteFileRefused, tested.Details, StringComparison.Ordinal);
        var selection = Assert.Single(audit, a => a.Action == "database.selection-refused");
        Assert.Equal("Sqlite", selection.Target);
        Assert.All(audit, a => Assert.DoesNotContain(target, a.Details ?? "", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task The_management_database_service_tests_and_saves_a_file_in_the_data_directory_by_its_rebuilt_string()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = new ManagementDatabaseRequest { Provider = "sqlite", ConnectionString = "Data Source=management.db;Foreign Keys=True" };

        var test = await env.WithScopeAsync(sp => sp.GetRequiredService<ManagementDatabaseService>().TestAsync(TestEnvironment.Admin, request, Ct));
        Assert.True(test.Success, test.Message);
        Assert.StartsWith("SQLite ", test.Message, StringComparison.Ordinal);

        var view = await env.WithScopeAsync(sp => sp.GetRequiredService<ManagementDatabaseService>().SaveAsync(TestEnvironment.Admin, request, Ct));
        Assert.Equal("sqlite", view.PendingProvider);
        var paths = new DataPaths(env.DataDirectory);
        var selection = DatabaseBootstrap.ReadSelection(paths)!;
        Assert.NotNull(selection.ProtectedConnectionString);
        SqliteConnection.ClearAllPools();
    }
}
