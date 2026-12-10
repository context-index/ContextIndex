// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ContextIndex.Mcp;

/// <summary>
/// The MCP tools of <c>mcp-tools</c> plugins (plugin API 1.3), next to the built-in read-only tools. Without an enabled provider the list is
/// empty and every unknown tool is refused, so MCP stays read-only. A provider's tools are listed and callable while an administrator has
/// selected it (Administration → Plugins → Extension points) and its licence allows it; tools that change state additionally need the scope
/// <see cref="McpToolScopes.Write"/> on the caller's API key or OAuth token. Every call is audited (<c>plugin.mcp-tool-called</c>,
/// <c>plugin.mcp-tool-denied</c>) and counted in the usage statistics.
/// </summary>
public static class PluginMcpTools
{
    /// <summary>Claim of an API key's scopes (one claim per scope).</summary>
    public const string ApiKeyScopeClaim = "contextindex:api_key_scope";

    /// <summary>Claim of an OAuth access token's scopes (space separated or one claim per scope).</summary>
    public const string OAuthScopeClaim = "scope";

    /// <summary>The longest time a plugin tool may run.</summary>
    public static readonly TimeSpan CallTimeout = TimeSpan.FromMinutes(2);

    /// <summary>The names of the built-in tools: a plugin cannot replace them.</summary>
    public static IReadOnlySet<string> BuiltInTools { get; } = typeof(KnowledgeTools).GetMethods()
        .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name).Where(n => n is not null).Select(n => n!).ToHashSet(StringComparer.Ordinal);

    /// <summary>Adds the plugin tools to an MCP server (<paramref name="transport"/>: <c>http</c> or <c>stdio</c>).</summary>
    public static IMcpServerBuilder WithPluginTools(this IMcpServerBuilder builder, string transport) =>
        builder
            .WithListToolsHandler(async (context, cancellationToken) =>
            {
                var services = context.Services;
                if (services is null) return new ListToolsResult { Tools = [] };
                var caller = await CallerAsync(services, context.User, transport, cancellationToken);
                return new ListToolsResult
                {
                    Tools = Catalog(services).Where(t => caller is not null && Allowed(t.Definition, caller)).Select(t => ToProtocol(t.Definition)).ToList(),
                };
            })
            .WithCallToolHandler(async (context, cancellationToken) =>
            {
                var services = context.Services ?? throw new McpToolUserException("The tool is not available.", McpToolUserException.NotFound);
                return await CallAsync(services, context.User, transport, context.Params?.Name ?? "", context.Params?.Arguments, cancellationToken);
            });

    /// <summary>A tool of an active provider.</summary>
    public sealed record PluginTool(McpToolDefinition Definition, ActiveExtension<IMcpToolProvider> Provider);

    /// <summary>
    /// The tools of the enabled, licensed providers: valid names only, never a built-in name, the first provider wins a duplicate name (the
    /// others are reported as fallbacks).
    /// </summary>
    public static IReadOnlyList<PluginTool> Catalog(IServiceProvider services)
    {
        var resolver = services.GetService<IExtensionPointResolver>();
        if (resolver is null) return [];
        var tools = new List<PluginTool>();
        var names = new HashSet<string>(BuiltInTools, StringComparer.Ordinal);
        foreach (var provider in resolver.ResolveAll<IMcpToolProvider>(PluginExtensionPoints.McpTools))
        {
            IReadOnlyList<McpToolDefinition> definitions;
            try { definitions = provider.Extension.Tools ?? []; }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                resolver.ReportFallback(PluginExtensionPoints.McpTools, provider.Key, "Listing its tools failed: " + ex.GetType().Name);
                continue;
            }
            foreach (var definition in definitions.Take(100))
            {
                if (definition is null || !McpToolDefinition.IsValidName(definition.Name) || !ValidSchema(definition.InputSchemaJson)) continue;
                if (!names.Add(definition.Name))
                {
                    resolver.ReportFallback(PluginExtensionPoints.McpTools, provider.Key, $"The tool name '{definition.Name}' is already used.");
                    continue;
                }
                tools.Add(new PluginTool(definition, provider));
            }
        }
        return tools;
    }

    /// <summary>Runs a plugin tool for the caller: switch and licence (catalog), scope, time limit, audit and usage count.</summary>
    public static async Task<CallToolResult> CallAsync(IServiceProvider services, ClaimsPrincipal? user, string transport, string name,
        IDictionary<string, JsonElement>? arguments, CancellationToken cancellationToken)
    {
        var tool = Catalog(services).FirstOrDefault(t => t.Definition.Name == name);
        // An unknown name: nothing to audit (the client may simply be guessing); answered like the SDK answers unknown tools.
        if (tool is null) throw new McpToolUserException($"Unknown tool: '{(name.Length > 64 ? name[..64] : name)}'.", McpToolUserException.NotFound);
        var caller = await CallerAsync(services, user, transport, cancellationToken);
        var audit = services.GetService<IAuditLog>();
        var usage = services.GetService<FeatureUsageCounters>();
        var target = $"{tool.Provider.Key}:{tool.Definition.Name}";
        if (caller is null) throw new McpToolUserException("Authentication is required.", McpToolUserException.Unauthenticated);
        if (!Allowed(tool.Definition, caller))
        {
            await AuditAsync(audit, caller, "plugin.mcp-tool-denied", target, false, $"The tool changes state and the credential lacks the scope {McpToolScopes.Write}.");
            usage?.Count(FeatureUsageKeys.Feature, "mcp.plugin-tool.denied");
            throw new McpToolUserException($"The tool '{name}' changes data: the API key or token needs the scope '{McpToolScopes.Write}'.", McpToolUserException.Forbidden);
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(CallTimeout);
        var started = Stopwatch.GetTimestamp();
        McpToolOutcome outcome;
        using (AuditContext.Begin(new AuditActor(AuditChannels.Mcp, caller.DisplayName, caller.UserId,
                   caller.ApiKeyId is { } key ? "apikey:" + key : caller.ClientId is { } client ? "oauth:" + client : null)))
        {
            var input = JsonSerializer.SerializeToElement(arguments ?? new Dictionary<string, JsonElement>());
            var settings = await StoredSettingsAsync(services, tool.Provider.PluginId, caller.UserId, cancellationToken);
            try
            {
                outcome = await Task.Run(() => tool.Provider.Extension.InvokeAsync(new McpToolCall(name, input, caller, services) { Settings = settings }, timeout.Token), timeout.Token)
                          ?? McpToolOutcome.Failure("The tool returned nothing.");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                services.GetService<ILoggerFactory>()?.CreateLogger(typeof(PluginMcpTools)).LogWarning(ex, "Plugin MCP tool {Tool} of {Provider} failed", name, tool.Provider.Key);
                outcome = McpToolOutcome.Failure(ex is OperationCanceledException ? "The tool did not finish in time." : "The tool failed.");
            }
        }
        var elapsed = Stopwatch.GetElapsedTime(started);
        var changes = string.Join("; ", outcome.Changes.Take(40).Select(c => AuditChanges.Change(c.Field, c.Before, c.After)).Where(c => c is not null));
        await AuditAsync(audit, caller, "plugin.mcp-tool-called", outcome.AuditTarget is { Length: > 0 } t ? $"{target} → {Clip(t, 200)}" : target, !outcome.IsError,
            $"effect {tool.Definition.Effect.ToString().ToLowerInvariant()}; {(outcome.IsError ? "failed: " + Clip(outcome.Text, 300) : "succeeded")}; {elapsed.TotalMilliseconds:0} ms"
            + (changes.Length > 0 ? "; " + changes : ""));
        usage?.Count(FeatureUsageKeys.Feature, "mcp.plugin-tool." + (tool.Definition.Effect == McpToolEffect.Read ? "read" : "write"));
        return new CallToolResult { IsError = outcome.IsError, Content = [new TextContentBlock { Text = outcome.Text ?? "" }] };
    }

    /// <summary>
    /// The plugin's stored settings values (its ui-contributions settings sections: the installation's and the caller's own), as the host
    /// passes them to its UI requests. Empty when nothing is stored or the store cannot be read (the tool then sees the form's defaults).
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>> StoredSettingsAsync(IServiceProvider services,
        string pluginId, string? userId, CancellationToken cancellationToken)
    {
        if (services.GetService<ContextIndex.Infrastructure.Extensions.ExtensionStateStore>() is not { } store)
            return new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>();
        try
        {
            var settings = await ContextIndex.Infrastructure.Extensions.UiContributionService.PluginSettingsAsync(store, pluginId, userId, cancellationToken);
            if (settings.Count > 0) services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "mcp.plugin-tool.settings-read");
            return settings;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            services.GetService<ILoggerFactory>()?.CreateLogger(typeof(PluginMcpTools)).LogDebug(ex, "The settings of plugin {Plugin} could not be read", pluginId);
            return new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>();
        }
    }

    /// <summary>Read tools for every authenticated caller; write and destructive tools only with <see cref="McpToolScopes.Write"/>.</summary>
    public static bool Allowed(McpToolDefinition definition, McpCaller caller) =>
        definition.Effect == McpToolEffect.Read || caller.HasScope(McpToolScopes.Write);

    /// <summary>The caller of an MCP request, or null when it is not authenticated.</summary>
    public static async Task<McpCaller?> CallerAsync(IServiceProvider services, ClaimsPrincipal? user, string transport, CancellationToken cancellationToken)
    {
        var access = services.GetService<IMcpAccessContext>();
        if (access is null) return null;
        var scope = await access.GetScopeAsync(cancellationToken);
        if (!scope.IsAuthenticated) return null;
        var scopes = new List<string>(scope.ApiKeyScopes);
        if (user is not null)
        {
            scopes.AddRange(user.FindAll(ApiKeyScopeClaim).Select(c => c.Value));
            scopes.AddRange(user.FindAll(OAuthScopeClaim).SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        }
        // Plugins check the sets themselves (null = every project): with personal projects present the sets are explicit, so a plugin never
        // reads another user's personal project through an "all projects" grant or the administrator role.
        IReadOnlyList<string> all = scope.HasPersonalBoundary
            ? await services.GetRequiredService<Modules.Projects.ProjectService>().GetAllIdsAsync(cancellationToken)
            : [];
        return new McpCaller(scope.UserId, scope.DisplayName, transport, scope.ApiKeyId, user?.FindFirstValue(McpTelemetry.OAuthClientIdClaim),
            scopes.Distinct(StringComparer.Ordinal).ToList(), scope.IsAdministrator, scope.ExplicitReadable(all), scope.ExplicitManageable(all));
    }

    private static Tool ToProtocol(McpToolDefinition definition) => new()
    {
        Name = definition.Name,
        Title = definition.Title,
        Description = definition.Description,
        InputSchema = JsonDocument.Parse(definition.InputSchemaJson).RootElement.Clone(),
        Annotations = new ToolAnnotations
        {
            ReadOnlyHint = definition.Effect == McpToolEffect.Read,
            DestructiveHint = definition.Effect == McpToolEffect.Destructive,
            OpenWorldHint = false,
        },
    };

    private static bool ValidSchema(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > McpToolDefinition.MaxSchemaBytes) return false;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static async Task AuditAsync(IAuditLog? audit, McpCaller caller, string action, string target, bool success, string details)
    {
        if (audit is null) return;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = caller.DisplayName, ActorId = caller.UserId, Action = action, Target = Clip(target, 512), Success = success, Details = Clip(details, 2000),
            Channel = AuditChannels.Mcp,
            Credential = caller.ApiKeyId is { } key ? "apikey:" + key : caller.ClientId is { } client ? "oauth:" + client : null,
        }, CancellationToken.None);
    }

    private static string Clip(string value, int max) => value.Length > max ? value[..max] : value;
}
