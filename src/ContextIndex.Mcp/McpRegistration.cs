using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Mcp;

public static class McpRegistration
{
    public const string ServerName = "contextindex";
    public const string Instructions =
        "ContextIndex provides read-only, source-backed knowledge about indexed software projects (documentation, " +
        "source code, database schemas and their relationships). Start with search_knowledge; open full text with " +
        "get_document; use get_table_details, get_entity_relationships, trace_dependencies and analyze_impact for " +
        "structural questions. Results cite project, path and line numbers. Relationship certainty: verified (proven by a " +
        "parser/compiler), documented (stated in documentation), inferred (potential; only when includeInferred=true).";

    /// <summary>Local stdio MCP server.</summary>
    public static IServiceCollection AddContextIndexMcpStdio(this IServiceCollection services)
    {
        services.AddSingleton<IMcpAccessContext, LocalMcpAccessContext>();
        services.AddMcpServer(o =>
            {
                o.ServerInfo = new() { Name = ServerName, Version = typeof(KnowledgeTools).Assembly.GetName().Version?.ToString(3) ?? "1.0.0" };
                o.ServerInstructions = Instructions;
            })
            .WithStdioServerTransport()
            .WithTools<KnowledgeTools>(KnowledgeTools.Json)
            .WithContextIndexTelemetry("stdio");
        return services;
    }
}
