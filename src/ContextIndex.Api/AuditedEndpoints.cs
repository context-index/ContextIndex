// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Api;

/// <summary>
/// Endpoint metadata: the audit action of a state-changing (or security-relevant reading) endpoint. Every POST, PUT, PATCH and DELETE
/// endpoint carries it or is on the allow-list of the endpoint coverage test (<c>AuditEndpointCoverageTests</c>), so a new endpoint without
/// an audit entry fails the build's tests.
/// </summary>
/// <param name="Action">The action written when the endpoint (its service) wrote no audit entry itself (see <see cref="AuditActions"/>).</param>
/// <param name="Target">The target of that entry when the route has no values (e.g. "system" for the system settings).</param>
public sealed record AuditedEndpointMetadata(string Action, string? Target = null);

/// <summary>Marks endpoints as audited (<see cref="AuditedEndpointMetadata"/> plus the <see cref="AuditEndpointFilter"/>).</summary>
public static class AuditedEndpoints
{
    /// <summary>
    /// Audits the endpoint: the services it calls write detailed entries (old → new values); when a request wrote none (a service
    /// without its own entry, a refused or failed request), the filter writes <paramref name="action"/> with the caller, the route
    /// values as target and the outcome (the status and, for failures, the reason).
    /// </summary>
    public static TBuilder Audited<TBuilder>(this TBuilder builder, string action, string? target = null) where TBuilder : IEndpointConventionBuilder
    {
        if (!AuditActions.IsWellFormed(action) || AuditActions.Find(action) is null)
            throw new ArgumentException($"'{action}' is not an action of the audit catalog (AuditActions).", nameof(action));
        builder.WithMetadata(new AuditedEndpointMetadata(action, target));
        builder.AddEndpointFilter<TBuilder, AuditEndpointFilter>();
        return builder;
    }
}

/// <summary>
/// Writes the endpoint's audit action (<see cref="AuditedEndpointMetadata"/>) when the request wrote no audit entry: services that audit
/// their changes themselves (with old → new values) are not duplicated, and every other outcome — success, refusal, failure with its
/// reason — is still recorded.
/// </summary>
public sealed class AuditEndpointFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var metadata = http.GetEndpoint()?.Metadata.GetMetadata<AuditedEndpointMetadata>();
        if (metadata is null) return await next(context);
        using var tracker = AuditContext.Track();
        object? result;
        try
        {
            result = await next(context);
        }
        catch (Exception ex) when (tracker.Written == 0)
        {
            await WriteAsync(http, metadata, false, Reason(ex));
            throw;
        }
        if (tracker.Written == 0)
        {
            var (status, reason) = Outcome(http, result);
            await WriteAsync(http, metadata, status < 400, status < 400 ? null : $"HTTP {status}" + (reason is null ? "" : ": " + reason));
        }
        return result;
    }

    private static async Task WriteAsync(HttpContext http, AuditedEndpointMetadata metadata, bool success, string? details)
    {
        if (http.RequestServices.GetService<IAuditLog>() is not { } audit) return;
        // Not the request's token: an aborted request is still recorded.
        await audit.WriteAsync(new AuditEvent { Action = metadata.Action, Target = Target(http) ?? metadata.Target, Success = success, Details = details },
            CancellationToken.None);
    }

    /// <summary>The route values ("id", or "name=value, …" for several), the request's own target.</summary>
    public static string? Target(HttpContext http)
    {
        var values = http.Request.RouteValues.Where(v => v.Value is not null && v.Key is not ("controller" or "action" or "page")).ToList();
        return values.Count switch
        {
            0 => null,
            1 => Convert.ToString(values[0].Value, System.Globalization.CultureInfo.InvariantCulture),
            _ => string.Join(", ", values.Select(v => $"{v.Key}={Convert.ToString(v.Value, System.Globalization.CultureInfo.InvariantCulture)}")),
        };
    }

    private static (int Status, string? Reason) Outcome(HttpContext http, object? result) => result switch
    {
        ProblemHttpResult problem => (problem.StatusCode, problem.ProblemDetails.Detail ?? problem.ProblemDetails.Title),
        ValidationProblem validation => (validation.StatusCode, validation.ProblemDetails.Detail ?? validation.ProblemDetails.Title),
        IStatusCodeHttpResult { StatusCode: { } code } => (code, null),
        IResult => (http.Response.StatusCode, null),
        _ => (StatusCodes.Status200OK, null),
    };

    private static string Reason(Exception exception) => exception switch
    {
        Modules.Projects.ValidationException validation => string.Join(" ", validation.Errors.SelectMany(e => e.Value.Select(m => $"{e.Key}: {m}"))),
        OperationCanceledException => "cancelled",
        _ when SafeErrors.IsUserFacing(exception) => exception.Message,
        _ => exception.GetType().Name,
    };
}
