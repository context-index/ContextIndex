// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Users, API keys and projects of the analytics filters (administrators): turns the ids stored with request metrics into
/// readable labels (user name, key name and prefix). Key secrets are never part of it.
/// </summary>
public sealed class AnalyticsDirectory
{
    public static readonly AnalyticsDirectory Empty = new([], [], []);

    public AnalyticsDirectory(IReadOnlyList<UserSummary> users, IReadOnlyList<ApiKey> keys, IReadOnlyList<Project> projects)
    {
        Users = users;
        Keys = keys;
        Projects = projects;
        userNames = users.ToDictionary(u => u.Id, u => string.IsNullOrWhiteSpace(u.DisplayName) ? u.UserName : $"{u.DisplayName} ({u.UserName})", StringComparer.Ordinal);
        keyNames = keys.ToDictionary(k => k.Id.ToString("D"), k => $"{k.Name} ({k.Prefix}…)", StringComparer.OrdinalIgnoreCase);
    }

    private readonly Dictionary<string, string> userNames;
    private readonly Dictionary<string, string> keyNames;

    public IReadOnlyList<UserSummary> Users { get; }
    public IReadOnlyList<ApiKey> Keys { get; }
    public IReadOnlyList<Project> Projects { get; }

    public static async Task<AnalyticsDirectory> LoadAsync(IServiceProvider services, AccessScope scope, CancellationToken cancellationToken)
    {
        var users = await services.GetRequiredService<UserService>().ListAsync(scope, cancellationToken);
        var keys = await services.GetRequiredService<ApiKeyService>().ListAsync(scope, true, cancellationToken);
        var projects = await services.GetRequiredService<ProjectService>().ListAsync(scope, cancellationToken);
        return new AnalyticsDirectory(users, keys, projects);
    }

    public string UserName(string id) => userNames.GetValueOrDefault(id) ?? id;

    public string KeyName(string id) => keyNames.GetValueOrDefault(id) ?? id;

    /// <summary>Readable label of a group key of the given dimension (ids stay visible for unknown or deleted entries).</summary>
    public string Label(IStringLocalizer localizer, string groupBy, string key) => groupBy switch
    {
        "user" => UserName(key),
        "apiKey" => KeyName(key),
        "channel" => MonitoringUi.ChannelName(localizer, key),
        "caller" when key.StartsWith("user:", StringComparison.Ordinal) => localizer["CallerUser", UserName(key["user:".Length..])],
        "caller" when key.StartsWith("api-key:", StringComparison.Ordinal) => localizer["CallerApiKey", KeyName(key["api-key:".Length..])],
        "caller" when key.StartsWith("oauth-client:", StringComparison.Ordinal) => localizer["CallerOAuthClient", key["oauth-client:".Length..]],
        "authMethod" => AuthMethodName(localizer, key),
        _ => key,
    };

    public static string AuthMethodName(IStringLocalizer localizer, string method) => method switch
    {
        "cookie" => localizer["AuthMethodCookie"],
        "api_key" => localizer["AuthMethodApiKey"],
        "oauth" => localizer["AuthMethodOAuth"],
        "local" => localizer["AuthMethodLocal"],
        "other" => localizer["AuthMethodOther"],
        _ => method,
    };
}
