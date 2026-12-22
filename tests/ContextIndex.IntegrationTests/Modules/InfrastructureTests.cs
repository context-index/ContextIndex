// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Modules;

public sealed class DatabaseBootstrapTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-boot-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly DataPaths paths;
    private readonly IReadOnlyList<IDatabaseProviderModule> modules = [new FakeModule(DatabaseProvider.Sqlite, "Data Source=default.db"), new FakeModule(DatabaseProvider.PostgreSql, null)];

    public DatabaseBootstrapTests() => paths = new DataPaths(directory);

    [Fact]
    public void Defaults_to_sqlite_in_the_data_directory()
    {
        var db = DatabaseBootstrap.Resolve(new ContextIndexOptions(), providerConfigured: false, paths, modules);
        Assert.Equal(DatabaseProvider.Sqlite, db.Provider);
        Assert.Equal("Data Source=default.db", db.ConnectionString);
        Assert.Equal("default", db.Source);
        Assert.False(db.LockedByConfiguration);
    }

    [Fact]
    public void Explicit_configuration_wins_and_locks_the_choice()
    {
        DatabaseBootstrap.SaveSelection(paths, DatabaseProvider.Sqlite, "Data Source=selected.db", "admin");
        var options = new ContextIndexOptions { Database = { Provider = DatabaseProvider.PostgreSql, ConnectionString = "Host=db;Password=secret" } };
        var db = DatabaseBootstrap.Resolve(options, providerConfigured: true, paths, modules);
        Assert.Equal(DatabaseProvider.PostgreSql, db.Provider);
        Assert.Equal("Host=db;Password=secret", db.ConnectionString);
        Assert.Equal("configuration", db.Source);
        Assert.True(db.LockedByConfiguration);
    }

    [Fact]
    public void A_configured_provider_without_connection_string_and_default_fails()
    {
        var options = new ContextIndexOptions { Database = { Provider = DatabaseProvider.PostgreSql } };
        Assert.Throws<InvalidOperationException>(() => DatabaseBootstrap.Resolve(options, providerConfigured: true, paths, modules));
    }

    [Fact]
    public void The_administrators_selection_is_used_and_its_connection_string_is_encrypted_at_rest()
    {
        DatabaseBootstrap.SaveSelection(paths, DatabaseProvider.PostgreSql, "Host=pg;Password=topsecret", "admin");
        Assert.DoesNotContain("topsecret", File.ReadAllText(paths.DatabaseBootstrapFile));
        var selection = DatabaseBootstrap.ReadSelection(paths)!;
        Assert.Equal("admin", selection.SavedBy);

        var db = DatabaseBootstrap.Resolve(new ContextIndexOptions(), providerConfigured: false, paths, modules);
        Assert.Equal(DatabaseProvider.PostgreSql, db.Provider);
        Assert.Equal("Host=pg;Password=topsecret", db.ConnectionString);
        Assert.Equal("database.json", db.Source);
    }

    [Fact]
    public void A_selection_without_connection_string_uses_the_provider_default_or_falls_back()
    {
        DatabaseBootstrap.SaveSelection(paths, DatabaseProvider.Sqlite, null, null);
        Assert.Equal("database.json", DatabaseBootstrap.Resolve(new ContextIndexOptions(), false, paths, modules).Source);
        // PostgreSQL has no default connection string: the SQLite default applies.
        DatabaseBootstrap.SaveSelection(paths, DatabaseProvider.PostgreSql, null, null);
        var db = DatabaseBootstrap.Resolve(new ContextIndexOptions(), false, paths, modules);
        Assert.Equal(DatabaseProvider.Sqlite, db.Provider);
        Assert.Equal("default", db.Source);
    }

    [Fact]
    public void Unavailable_providers_are_rejected()
    {
        var sqliteOnly = new IDatabaseProviderModule[] { new FakeModule(DatabaseProvider.Sqlite, "Data Source=x") };
        var options = new ContextIndexOptions { Database = { Provider = DatabaseProvider.PostgreSql, ConnectionString = "Host=x" } };
        Assert.Throws<InvalidOperationException>(() => DatabaseBootstrap.Resolve(options, true, paths, sqliteOnly));
    }

    [Theory]
    [InlineData("Host=a;Username=u;Password=p", "Host=a;Username=u;Password=*****")]
    [InlineData("Host=a; pwd = x ;Database=d", "Host=a;pwd=*****;Database=d")]
    [InlineData("Data Source=c:\\data\\db.sqlite", "Data Source=c:\\data\\db.sqlite")]
    public void Connection_strings_are_redacted_for_display(string input, string expected) =>
        Assert.Equal(expected, DatabaseBootstrap.Redact(input));

    public void Dispose()
    {
        try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private sealed class FakeModule(DatabaseProvider provider, string? defaultConnection) : IDatabaseProviderModule
    {
        public DatabaseProvider Provider => provider;
        public string DisplayName => provider.ToString();
        public string? DefaultConnectionString(DataPaths paths) => defaultConnection;
        public void ConfigureDbContext(DbContextOptionsBuilder builder, string connectionString) => throw new NotSupportedException();
        public void AddKnowledgeStore(IServiceCollection services, string connectionString) => throw new NotSupportedException();
        public Core.Storage.IKnowledgeStore CreateKnowledgeStore(string connectionString, string? schemaConnectionString, int? maxPoolSize) => throw new NotSupportedException();
        public void AddProviderServices(IServiceCollection services) => throw new NotSupportedException();
        public Task<(bool Success, string Message)> TestConnectionAsync(string connectionString, DataPaths paths, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

public sealed class SettingsValidationTests
{
    [Fact]
    public void Defaults_are_valid() => SettingsStore.Validate(new SystemSettings());

    public static TheoryData<string, Action<SystemSettings>> Invalid => new()
    {
        { "interval", s => s.DefaultIntervalMinutes = 0 },
        { "interval", s => s.DefaultIntervalMinutes = 10081 },
        { "debounce", s => s.WatchDebounceSeconds = 0 },
        { "Retry", s => s.MaxRetryAttempts = 11 },
        { "file size", s => s.MaxFileSizeKb = 0 },
        { "chunk target", s => s.ChunkTargetCharacters = 100 },
        { "chunk maximum", s => { s.ChunkTargetCharacters = 2000; s.ChunkMaxCharacters = 1000; } },
        { "page sizes", s => s.SearchMaxPageSize = 51 },
        { "page sizes", s => { s.SearchDefaultPageSize = 20; s.SearchMaxPageSize = 10; } },
        { "search mode", s => s.DefaultSearchMode = "fuzzy" },
        { "depth", s => s.GraphMaxDepth = 21 },
        { "depth", s => { s.GraphDefaultDepth = 9; s.GraphMaxDepth = 8; } },
        { "node limits", s => s.GraphMaxNodeLimit = 5001 },
        { "Retention", s => s.AuditRetentionDays = 7 },
        { "extension", s => s.DocumentationExtensions.Add("md") },
        { "extension", s => s.CodeExtensions.Add(".c#") },
        { "exclusion", s => s.GlobalExcludePatterns.AddRange(Enumerable.Range(0, 501).Select(i => $"p{i}/")) },
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public void Out_of_range_values_are_rejected_with_a_message(string expected, Action<SystemSettings> change)
    {
        var settings = new SystemSettings();
        change(settings);
        var error = Assert.Throws<ArgumentException>(() => SettingsStore.Validate(settings));
        Assert.Contains(expected, error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Boundary_values_are_accepted()
    {
        SettingsStore.Validate(new SystemSettings
        {
            DefaultIntervalMinutes = 10080, WatchDebounceSeconds = 600, MaxRetryAttempts = 1, MaxFileSizeKb = 102_400,
            ChunkTargetCharacters = 8000, ChunkMaxCharacters = 16000, SearchDefaultPageSize = 50, SearchMaxPageSize = 50,
            GraphDefaultDepth = 20, GraphMaxDepth = 20, GraphDefaultNodeLimit = 5000, GraphMaxNodeLimit = 5000,
            UsageRetentionDays = 1, AuditRetentionDays = 30, DiagnosticsRetentionDays = 3650,
        });
    }

    [Fact]
    public void Clone_is_deep_for_lists()
    {
        var settings = new SystemSettings();
        var clone = settings.Clone();
        clone.CodeExtensions.Add(".zig");
        clone.GlobalExcludePatterns.Clear();
        Assert.DoesNotContain(".zig", settings.CodeExtensions);
        Assert.NotEmpty(settings.GlobalExcludePatterns);
    }
}
