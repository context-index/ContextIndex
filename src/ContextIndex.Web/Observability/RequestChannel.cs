namespace ContextIndex.Web.Observability;

/// <summary>The channel of an HTTP request (a low-cardinality label of request metrics and log entries).</summary>
public static class RequestChannel
{
    public const string Ui = "ui";
    public const string Api = "api";
    public const string Mcp = "mcp";
    public const string OAuth = "oauth";
    public const string Health = "health";

    public static string Of(PathString path) =>
        path.StartsWithSegments("/api") ? Api
        : path.StartsWithSegments("/mcp") ? Mcp
        : path.StartsWithSegments("/connect") || path.StartsWithSegments("/.well-known") ? OAuth
        : path.StartsWithSegments("/health") ? Health
        : Ui;
}
