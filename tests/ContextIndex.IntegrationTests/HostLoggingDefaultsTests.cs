// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The web host's log levels must not depend on the working directory: started from a folder without appsettings.json,
/// EF Core commands and per-request framework logs stay at Warning (logging them at Information made request threads
/// queue behind the console logger under load). Configuration still overrides the defaults.
/// </summary>
public sealed class HostLoggingDefaultsTests : IDisposable
{
    private readonly string contentRoot = TestPaths.NewTempDirectory("ci-logdefaults-"); // no appsettings.json here

    private WebApplication Build(params string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = contentRoot });
        ContextIndexWebHost.ApplyDefaultLogLevels(builder.Configuration);
        return builder.Build();
    }

    [Fact]
    public async Task Framework_logs_default_to_warning_without_appsettings()
    {
        await using var app = Build();
        var loggers = app.Services.GetRequiredService<ILoggerFactory>();
        Assert.False(loggers.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command").IsEnabled(LogLevel.Information));
        Assert.False(loggers.CreateLogger("Microsoft.AspNetCore.Hosting.Diagnostics").IsEnabled(LogLevel.Information));
        Assert.True(loggers.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command").IsEnabled(LogLevel.Warning));
        Assert.True(loggers.CreateLogger("ContextIndex.Modules.Indexing").IsEnabled(LogLevel.Information));
    }

    [Fact]
    public async Task Configuration_overrides_the_defaults()
    {
        await using var app = Build("--Logging:LogLevel:Microsoft.EntityFrameworkCore=Information");
        var loggers = app.Services.GetRequiredService<ILoggerFactory>();
        Assert.True(loggers.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command").IsEnabled(LogLevel.Information));
    }

    [Fact]
    public void The_defaults_match_appsettings_json()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources not available.");
        var file = Path.Combine(root!, "src", "ContextIndex.Web", "appsettings.json");
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
        var levels = json.RootElement.GetProperty("Logging").GetProperty("LogLevel").EnumerateObject()
            .ToDictionary(p => "Logging:LogLevel:" + p.Name, p => (string?)p.Value.GetString());
        Assert.Equal(levels.OrderBy(p => p.Key), ContextIndexWebHost.DefaultLogLevels.OrderBy(p => p.Key));
    }

    public void Dispose() => TestPaths.TryDeleteDirectory(contentRoot);
}
