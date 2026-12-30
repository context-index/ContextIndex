// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Mcp;

public static class McpRegistration
{
    public const string ServerName = "contextindex";
    public const string Instructions =
        "ContextIndex provides read-only, source-backed knowledge about indexed software projects (documentation, " +
        "source code, database schemas and their relationships). For questions about ContextIndex itself (its dashboard, " +
        "settings and features) call search_documentation first and do not guess a feature it does not describe. " +
        "For the indexed projects start with search_knowledge; open full text with " +
        "get_document; use get_table_details, get_entity_relationships, trace_dependencies and analyze_impact for " +
        "structural questions. For sub-projects, solutions, workspaces, modules, layers and how a project is organized call " +
        "get_project_structure (get_project_information lists source folders, not sub-projects). For one value of a large JSON file call " +
        "get_json_value with its JSON Pointer (e.g. /cases/12/result) instead of reading the whole document. " +
        CitationPrompts.Instructions + " Relationship certainty: verified (proven by a " +
        "parser/compiler), documented (stated in documentation), inferred (potential; only when includeInferred=true).";

    /// <summary>Local stdio MCP server.</summary>
    public static IServiceCollection AddContextIndexMcpStdio(this IServiceCollection services)
    {
        services.AddSingleton<IMcpAccessContext, LocalMcpAccessContext>();
        // The transport already exits the process when stdin closes (see WithStdioServerTransport's own remarks). The activity
        // tracker and StdioIdleShutdownService are only the defensive fallback for the rare case where that never happens
        // (StdioIdleShutdown.cs).
        var activity = new StdioActivityTracker(TimeProvider.System);
        services.AddSingleton(activity);
        services.AddHostedService<StdioIdleShutdownService>();
        services.AddMcpServer(o =>
            {
                o.ServerInfo = new() { Name = ServerName, Version = ContextIndex.Core.Versioning.ProductInfo.Current.Version };
                o.ServerInstructions = Instructions;
            })
            .WithStreamServerTransport(new ActivityTrackingStdinStream(Console.OpenStandardInput(), activity), new BufferedStream(Console.OpenStandardOutput()))
            .WithTools<KnowledgeTools>(KnowledgeTools.NewToolSerializerOptions())
            .WithContextIndexToolCalls("stdio")
            // Tools of mcp-tools plugins (plugin API 1.3): none unless an administrator enabled a licensed provider.
            .WithPluginTools("stdio");
        return services;
    }
}
