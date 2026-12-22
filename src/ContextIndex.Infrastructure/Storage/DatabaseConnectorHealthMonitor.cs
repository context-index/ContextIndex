// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>
/// Recurring check of the saved PostgreSQL connection (web host only): shortly after the start and then every
/// <see cref="ProjectStorageOptions.ConnectorCheckIntervalMinutes"/> (default 60, 0 = off) it runs the read-only connection test
/// — connectivity, authentication, version, TLS, CREATEDB, pgvector and the runtime role — and stores the result as the
/// profile's last check (shown under Administration → Database connections). When the profile can no longer provision project
/// databases (CREATEDB revoked, password changed, server unreachable, pgvector removed, runtime role rejected) administrators
/// get one notification under a fixed key (repeated failures only count occurrences; a worse severity is announced again)
/// with the server, the reasons and their fixes; it resolves itself when a check passes again.
/// <para>
/// Gentle on the server: nothing runs without a profile, one test (a few short, unpooled connections; existing project
/// databases are not opened) per interval, never more often than every five minutes.
/// </para>
/// </summary>
public sealed class DatabaseConnectorHealthMonitor(
    IServiceScopeFactory scopeFactory,
    ContextIndexOptions options,
    ILogger<DatabaseConnectorHealthMonitor> logger,
    TimeProvider? timeProvider = null) : BackgroundService
{
    /// <summary>Notification key of the one open "connection check failed" notification.</summary>
    public const string NotificationKey = "system:" + NotificationKinds.DatabaseConnectorCheckFailed;

    /// <summary>The first check runs this long after the start (not during startup).</summary>
    public static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(30);

    /// <summary>Shortest interval between two checks, whatever is configured.</summary>
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromMinutes(5);

    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;

    /// <summary>The configured interval, or null when the check is off.</summary>
    public static TimeSpan? Interval(ProjectStorageOptions storage) => storage.ConnectorCheckIntervalMinutes <= 0
        ? null
        : TimeSpan.FromMinutes(Math.Max(storage.ConnectorCheckIntervalMinutes, MinimumInterval.TotalMinutes));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (Interval(options.Storage) is not { } interval) return;
        try
        {
            await Task.Delay(StartupDelay, time, stoppingToken);
            using var timer = new PeriodicTimer(interval, time);
            do
            {
                await CheckAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    /// <summary>Runs one check now. Returns the report, or null when there is nothing to check (no profile, no PostgreSQL provider).</summary>
    public async Task<ConnectorTestReport?> CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await CheckCoreAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The management database itself may be unreachable (AlertEvaluator reports that); try again next time.
            logger.LogWarning(ex, "The PostgreSQL connection check could not run");
            return null;
        }
    }

    private async Task<ConnectorTestReport?> CheckCoreAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var connectors = services.GetRequiredService<DatabaseConnectorService>();
        var notifications = services.GetRequiredService<NotificationService>();
        var db = services.GetRequiredService<ContextIndexDbContext>();
        var profile = connectors.IsSupported(ConnectorTypes.PostgreSql)
            ? await db.DatabaseConnectors.AsNoTracking().FirstOrDefaultAsync(c => c.ConnectorType == ConnectorTypes.PostgreSql, cancellationToken)
            : null;
        if (profile is null)
        {
            // Nothing to check; a notification about a removed profile is obsolete.
            await notifications.ResolveAsync(NotificationKey, new HashSet<string>(StringComparer.Ordinal), cancellationToken);
            return null;
        }

        var report = await connectors.Driver(ConnectorTypes.PostgreSql).TestAsync(connectors.ToSettings(profile), new ConnectorTestOptions(), cancellationToken)
            with { Trigger = ConnectorTestTriggers.Scheduled };
        // Stored only when the profile was not changed meanwhile (the result belongs to the tested values).
        var json = System.Text.Json.JsonSerializer.Serialize(report, DatabaseConnectorService.Json);
        await db.DatabaseConnectors.Where(c => c.Id == profile.Id && c.Version == profile.Version)
            .ExecuteUpdateAsync(u => u.SetProperty(c => c.LastTestedAt, report.TestedAt).SetProperty(c => c.LastTestSucceeded, report.CanProvision)
                .SetProperty(c => c.LastTestJson, json), cancellationToken);

        var server = $"{profile.Host}:{profile.Port}";
        // Logs name the server rebuilt from the characters of server names and the failed checks by id; the messages stay in the notification.
        var logServer = ConnectorSettings.LogServer(profile.Host, profile.Port);
        if (report.CanProvision)
        {
            if (await notifications.ResolveAsync(NotificationKey, new HashSet<string>(StringComparer.Ordinal), cancellationToken) > 0)
                logger.LogInformation("The PostgreSQL connection check of {Server} passes again", logServer);
            return report;
        }

        var reasons = report.BlockingProblems();
        if (reasons.Count == 0) reasons = [ServiceMessages.PgCheckIncomplete];
        var reasonText = string.Join(" ", reasons);
        // Critical while existing PostgreSQL projects cannot be reached; otherwise only new projects are affected.
        var inUse = await db.ProjectDatabases.AnyAsync(d => d.ConnectorId == profile.Id && d.State == ProjectDatabaseStates.Active, cancellationToken);
        var severity = inUse && !report.Reachable ? "critical" : "warning";
        var failedChecks = report.BlockingCheckIds();
        logger.LogWarning("The PostgreSQL connection check of {Server} failed (checks: {Checks}); the reasons are in the notification",
            logServer, failedChecks.Count == 0 ? "incomplete" : string.Join(", ", failedChecks));
        await notifications.RaiseAsync(NotificationKey, NotificationKinds.DatabaseConnectorCheckFailed, severity, $"PostgreSQL connection check failed ({server})",
            $"{reasonText} New PostgreSQL project databases cannot be created until this is fixed (Administration → Database connections).",
            // One reason (a service message) per line: the notification texts translate them one by one.
            null, [server, string.Join("\n", reasons)], cancellationToken);
        return report;
    }
}
