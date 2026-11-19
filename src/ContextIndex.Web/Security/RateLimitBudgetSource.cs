using System.Globalization;
using ContextIndex.Modules.Monitoring;

namespace ContextIndex.Web.Security;

/// <summary>Contributes the effective HTTP/MCP rate limits to the budgets view of the monitoring module.</summary>
public sealed class RateLimitBudgetSource(RateLimiting.Settings settings) : IBudgetSource
{
    public IEnumerable<BudgetItem> GetBudgets()
    {
        const string section = "ContextIndex:RateLimiting";
        yield return new BudgetItem("requests", "API and MCP requests per minute", settings.ApiRequestsPerMinute.ToString(CultureInfo.InvariantCulture),
            "requests/min per caller", section + ":ApiRequestsPerMinute", "Per API key, then per user, then per client address.");
        yield return new BudgetItem("requests", "API and MCP burst", settings.ApiBurst.ToString(CultureInfo.InvariantCulture), "requests", section + ":ApiBurst");
        yield return new BudgetItem("requests", "Queued requests per caller", settings.ApiQueueLimit.ToString(CultureInfo.InvariantCulture), "requests", section + ":ApiQueueLimit");
        yield return new BudgetItem("requests", "Concurrent UI operations per user", settings.InteractiveConcurrency.ToString(CultureInfo.InvariantCulture), "operations",
            section + ":InteractiveConcurrency");
        yield return new BudgetItem("requests", "Sign-in attempts per window", settings.AuthPermitLimit.ToString(CultureInfo.InvariantCulture),
            "per " + settings.AuthWindow.TotalMinutes.ToString("0.#", CultureInfo.InvariantCulture) + " min per address", section + ":AuthPermitLimit");
        yield return new BudgetItem("requests", "Plugin administration requests", settings.PluginAdminRequestsPerMinute.ToString(CultureInfo.InvariantCulture),
            "requests/min per user", section + ":PluginAdminRequestsPerMinute");
    }
}
