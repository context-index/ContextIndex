// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.UsageStatistics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>
/// Counts successful HTTP API calls per route group (<c>api:search</c>, <c>api:documents</c>, <c>api:admin</c>, ...) for the feature usage of
/// the anonymous usage statistics: the group comes from the matched endpoint's route template (code), never from the request URL. A
/// dictionary update per request, nothing else; separate from the request analytics and from OpenTelemetry. Remote runs of the CLI are counted
/// by the command they name (header X-ContextIndex-Cli, allow-listed keys only).
/// </summary>
public sealed class FeatureUsageMiddleware(RequestDelegate next, FeatureUsageCounters counters)
{
    public async Task InvokeAsync(HttpContext context)
    {
        await next(context);
        if (!counters.Enabled || !context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)) return;
        if (context.Response.StatusCode is < 200 or >= 400) return;
        if (context.GetEndpoint() is RouteEndpoint { RoutePattern.RawText: { } template })
            counters.Count(FeatureUsageKeys.Api, UsageClasses.RouteGroup(template));
        // A remote run of the command-line tool names its command once (cli:projects.update.remote); only allow-listed keys are counted.
        if (context.Request.Headers.TryGetValue("X-ContextIndex-Cli", out var command) && command.Count == 1 && command[0] is { Length: > 0 and <= 100 } key)
            counters.Count(FeatureUsageKeys.Cli, key);
    }
}
