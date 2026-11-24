using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.UsageStatistics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>
/// Counts successful HTTP API calls per route group (<c>api:search</c>, <c>api:documents</c>, <c>api:admin</c>, ...) for the feature usage of
/// the anonymous usage statistics: the group comes from the matched endpoint's route template (code), never from the request URL. A
/// dictionary update per request, nothing else; separate from the request analytics and from OpenTelemetry.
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
    }
}
