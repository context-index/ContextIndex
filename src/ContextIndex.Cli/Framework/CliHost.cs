// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers;
using ContextIndex.Infrastructure;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Cli.Framework;

/// <summary>The services of local mode: the same composition as the web host, on the data directory and the database, without a server.</summary>
public static class CliHost
{
    /// <summary>Commands that manage the schema themselves (migrate, backup) skip the startup check of the schema.</summary>
    public static SchemaOwner? SchemaOwnerFor(CliCommand command) =>
        command.Noun is "migrate" or "backup" ? null : SchemaOwner.CliCommand;

    public static IServiceCollection AddCore(IServiceCollection services, IConfiguration configuration, ContextIndexHostKind kind)
    {
        services.AddSingleton(configuration);
        // Warnings by default; more detail through configuration, e.g. Logging__LogLevel__ContextIndex=Information.
        services.AddLogging(b => b.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace).SetMinimumLevel(LogLevel.Warning)
            .AddConfiguration(configuration.GetSection("Logging")));
        services.AddIdentityCore<ApplicationUser>(AccountPolicy.Apply)
            .AddRoles<IdentityRole>().AddEntityFrameworkStores<ContextIndexDbContext>().AddDefaultTokenProviders();
        var composition = services.AddContextIndex(configuration, CliProviders.All, kind, environmentName: Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"));
        // Same key ring and key encryption at rest (DPAPI/certificate) as the web host: keys created here must not be stored unencrypted.
        services.AddContextIndexDataProtection(composition.Paths.KeysDirectory, composition.Options);
        services.AddBuiltInAnalyzers();
        return services;
    }

    public static ServiceProvider BuildServices(IConfiguration configuration, SchemaOwner? owner)
    {
        var services = new ServiceCollection();
        AddCore(services, configuration, ContextIndexHostKind.Cli);
        return services.BuildServiceProvider();
    }

    /// <summary>Ordinary commands may create a new database but never upgrade an existing one (docs/UPGRADING.md).</summary>
    public static async Task InitializeAsync(IServiceProvider services, SchemaOwner? owner, CancellationToken cancellationToken)
    {
        if (owner is { } schemaOwner) await services.GetRequiredService<DatabaseInitializer>().InitializeAsync(schemaOwner, cancellationToken);
    }
}
