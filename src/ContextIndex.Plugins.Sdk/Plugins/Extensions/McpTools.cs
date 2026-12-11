// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// MCP tools contributed by a plugin (extension point <c>mcp-tools</c>). The built-in MCP server stays read-only; a plugin's tools are listed
/// and callable only while an administrator has enabled the provider, its licence is usable, and - for tools that change state - the caller's
/// API key or OAuth token carries the scope <see cref="McpToolScopes.Write"/>. The host writes one audit entry per call (tool, caller,
/// outcome and the <see cref="McpToolOutcome.Changes"/> the plugin reports) and counts the call in the usage statistics.
/// </summary>
public interface IMcpToolProvider : IPluginExtension
{
    /// <summary>The tools (names unique across all providers; the built-in tool names are reserved). Read once when the provider is activated.</summary>
    IReadOnlyList<McpToolDefinition> Tools { get; }

    /// <summary>
    /// Runs a tool. The host has checked the switch, the licence and the scope; the plugin checks the caller's project permissions
    /// (<see cref="McpCaller.CanManage"/>) for what it changes. Exceptions become an error result (the message is not shown to the client).
    /// </summary>
    Task<McpToolOutcome> InvokeAsync(McpToolCall call, CancellationToken cancellationToken);
}

/// <summary>The scopes a credential needs for plugin MCP tools.</summary>
public static class McpToolScopes
{
    /// <summary>Tools with <see cref="McpToolEffect.Write"/> or <see cref="McpToolEffect.Destructive"/>: the API key or OAuth token must carry this scope.</summary>
    public const string Write = "mcp:write";
}

/// <summary>What a tool does; clients see it as the MCP tool annotations (read-only, destructive).</summary>
public enum McpToolEffect
{
    /// <summary>Reads only (no scope beyond read access needed).</summary>
    Read,

    /// <summary>Creates or changes state (needs <see cref="McpToolScopes.Write"/>).</summary>
    Write,

    /// <summary>Deletes or overwrites state (needs <see cref="McpToolScopes.Write"/>).</summary>
    Destructive,
}

/// <summary>A tool of a provider.</summary>
/// <param name="Name">MCP tool name: 3-64 characters <c>[a-z0-9_]</c>, starting with a letter.</param>
/// <param name="Description">What the tool does (shown to the model).</param>
/// <param name="InputSchemaJson">JSON Schema of the arguments (an object schema, at most 16 KB).</param>
/// <param name="Effect">Read, write or destructive.</param>
public sealed record McpToolDefinition(string Name, string Description, string InputSchemaJson, McpToolEffect Effect)
{
    /// <summary>Optional human-readable title.</summary>
    public string? Title { get; init; }

    /// <summary>Largest accepted input schema.</summary>
    public const int MaxSchemaBytes = 16 * 1024;

    /// <summary>True for a valid tool name.</summary>
    public static bool IsValidName(string? name) => name is { Length: >= 3 and <= 64 } && NamePattern.IsMatch(name);

    private static readonly Regex NamePattern = new("^[a-z][a-z0-9_]*$", RegexOptions.CultureInvariant);
}

/// <summary>Who calls a tool (resolved by the host from the authenticated request).</summary>
/// <param name="Channel"><c>http</c> or <c>stdio</c>.</param>
/// <param name="Scopes">The scopes of the credential (API key or OAuth token); empty for a signed-in session.</param>
/// <param name="ReadableProjects">Projects the caller may read; null means all.</param>
/// <param name="ManageableProjects">Projects the caller may manage; null means all.</param>
public sealed record McpCaller(string? UserId, string DisplayName, string Channel, string? ApiKeyId, string? ClientId, IReadOnlyList<string> Scopes,
    bool IsAdministrator, IReadOnlySet<string>? ReadableProjects, IReadOnlySet<string>? ManageableProjects)
{
    public bool HasScope(string scope) => Scopes.Contains(scope, StringComparer.Ordinal);
    public bool CanRead(string projectId) => ReadableProjects is null || ReadableProjects.Contains(projectId);
    public bool CanManage(string projectId) => ManageableProjects is null || ManageableProjects.Contains(projectId);
}

/// <summary>One tool call.</summary>
/// <param name="Arguments">The arguments as sent (a JSON object; validate them).</param>
/// <param name="Services">
/// The request's services of the host. Host types (for example the project service) are resolved from the host's assemblies; every call
/// through them is checked and audited like a call from the user interface.
/// </param>
public sealed record McpToolCall(string ToolName, JsonElement Arguments, McpCaller Caller, IServiceProvider Services)
{
    /// <summary>
    /// The stored values of the plugin's own settings sections (extension point <c>ui-contributions</c>, plugin API 1.6), read by the host for
    /// this call: settings contribution id → field key → values, the installation's values (<see cref="UiSettingsScopes.Global"/>) and the
    /// caller's own (<see cref="UiSettingsScopes.User"/>), exactly as <see cref="UiRequest.Settings"/> carries them. Empty: nothing stored (the
    /// form's defaults apply), or the caller has no user. Only this plugin's settings, of every one of its ui-contributions providers (the first
    /// provider wins a contribution id two of them use).
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>> Settings { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>();
}

/// <summary>The result of a tool call.</summary>
/// <param name="Text">The text returned to the client (JSON or prose).</param>
/// <param name="IsError">True when the call failed; the text says why.</param>
public sealed record McpToolOutcome(string Text, bool IsError = false)
{
    /// <summary>The object the call changed (for the audit entry), e.g. <c>project:orders</c>.</summary>
    public string? AuditTarget { get; init; }

    /// <summary>The changes (old → new) for the audit entry.</summary>
    public IReadOnlyList<ExtensionAuditChange> Changes { get; init; } = [];

    public static McpToolOutcome Success(string text, string? target = null, params ExtensionAuditChange[] changes) =>
        new(text) { AuditTarget = target, Changes = changes };

    public static McpToolOutcome Failure(string message) => new(message, IsError: true);
}
