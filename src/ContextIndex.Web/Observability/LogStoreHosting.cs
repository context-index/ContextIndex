// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Claims;
using ContextIndex.Infrastructure.Logging;
using ContextIndex.Modules.Monitoring.Observability;

namespace ContextIndex.Web.Observability;

/// <summary>Applies the log store settings at startup and whenever they change (no restart).</summary>
public sealed class LogStoreSettingsBinder(ObservabilitySettingsStore settings, LogStore store, ILogger<LogStoreSettingsBinder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        settings.Changed += OnChanged;
        try { await settings.LoadAsync(cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogDebug(ex, "Log store settings could not be loaded yet"); }
        await store.ConfigureAsync(settings.Snapshot.LocalLogs);
    }

    private void OnChanged(ObservabilitySettings changed) => _ = store.ConfigureAsync(changed.LocalLogs);

    public Task StopAsync(CancellationToken cancellationToken)
    {
        settings.Changed -= OnChanged;
        return Task.CompletedTask;
    }
}

/// <summary>
/// Adds the user id (or "anonymous"), the channel and the project of a request to every log entry written while it runs (a logging
/// scope; the log store stores them as fields). After authentication, so the user is known.
/// </summary>
public sealed class RequestLogScopeMiddleware(RequestDelegate next, ILogger<RequestLogScopeMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var user = context.User.Identity?.IsAuthenticated == true ? context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous" : "anonymous";
        var project = context.Request.RouteValues.TryGetValue("projectId", out var value) && value is string id && id.Length is > 0 and <= 63
                      && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? id.ToLowerInvariant() : null;
        var scope = new List<KeyValuePair<string, object?>>(3)
        {
            new(LogScopeKeys.UserId, user), new(LogScopeKeys.Channel, RequestChannel.Of(context.Request.Path)),
        };
        if (project is not null) scope.Add(new(LogScopeKeys.ProjectId, project));
        using (logger.BeginScope(scope)) await next(context);
    }
}
