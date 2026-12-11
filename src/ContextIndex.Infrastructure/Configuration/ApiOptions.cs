// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Configuration;

/// <summary>The HTTP API (<c>ContextIndex:Api</c>).</summary>
public sealed class ApiOptions
{
    /// <summary>
    /// Lets API keys with the admin scope change database connectors, the management database and project databases (connector create,
    /// change, delete and tests, the management database test and selection, the default storage of new projects, moving, reverting and
    /// removing project databases). Off by default: these stay with browser sessions of administrators and the command-line tool on the
    /// server, which reaches them through the browser-equivalent services locally. Reading them is not affected.
    /// </summary>
    public bool AllowInfrastructureWithApiKeys { get; set; }
}

/// <summary>
/// Records a change of <see cref="ApiOptions.AllowInfrastructureWithApiKeys"/> in the audit log when the web host starts (it is configuration,
/// changed outside the application): the stored value is compared with the configured one.
/// </summary>
public sealed class InfrastructureApiKeyOptionAudit(IServiceScopeFactory scopes, ContextIndexOptions options, ILogger<InfrastructureApiKeyOptionAudit> logger)
    : IHostedService
{
    public const string SettingKey = "api-keys.infrastructure-option";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var current = options.Api.AllowInfrastructureWithApiKeys ? "true" : "false";
            var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == SettingKey, cancellationToken);
            var previous = row?.Value ?? "false";
            if (row is not null && previous == current) return;
            if (row is null) db.Settings.Add(row = new SettingEntry { Key = SettingKey });
            row.Value = current;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = "configuration";
            await db.SaveChangesAsync(cancellationToken);
            if (previous == current) return;
            await scope.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
            {
                Actor = "system", Action = "settings.infrastructure-api-keys-changed", Target = "ContextIndex:Api:AllowInfrastructureWithApiKeys",
                Details = $"AllowInfrastructureWithApiKeys: {previous} → {current} (configuration, read at startup)",
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            logger.LogWarning(ex, "The change of ContextIndex:Api:AllowInfrastructureWithApiKeys could not be recorded");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
