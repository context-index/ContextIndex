namespace ContextIndex.Core.Security;

/// <summary>
/// Outbound requests whose URL carries a secret (the Telegram bot token is part of the Bot API path; webhook URLs often carry tokens in the
/// path or query) are marked so the OpenTelemetry HttpClient instrumentation does not record them: no span, so no URL, reaches the exporter.
/// </summary>
public static class OutboundTelemetry
{
    private static readonly HttpRequestOptionsKey<bool> Untraced = new("ContextIndex.Untraced");

    /// <summary>Marks a request as never traced.</summary>
    public static HttpRequestMessage MarkUntraced(HttpRequestMessage request)
    {
        request.Options.Set(Untraced, true);
        return request;
    }

    /// <summary>The filter of the HttpClient trace instrumentation: false for requests marked with <see cref="MarkUntraced"/>.</summary>
    public static bool IsTraced(HttpRequestMessage request) => !(request.Options.TryGetValue(Untraced, out var untraced) && untraced);
}
