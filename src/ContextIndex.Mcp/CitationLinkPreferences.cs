// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Extensions;

namespace ContextIndex.Mcp;

/// <summary>The signed-in user's preferred destinations. Stored in the management settings table.</summary>
public sealed class CitationLinkPreferences(ExtensionStateStore store, IAuditLog audit, FeatureUsageCounters counters)
{
    public const string Both = "both";
    public const string Local = "local";
    public const string Dashboard = "dashboard";

    public async Task<string> GetAsync(AccessScope scope, CancellationToken ct)
    {
        if (scope.UserId is null) return Both;
        var options = await store.GetAsync<Dictionary<string, string>>(Key(scope), ct);
        return options.GetValueOrDefault("style", Both);
    }

    public async Task SetAsync(AccessScope scope, string style, CancellationToken ct)
    {
        if (style is not (Both or Local or Dashboard)) throw new ArgumentOutOfRangeException(nameof(style));
        var previous = Both;
        await store.UpdateAsync<Dictionary<string, string>>(Key(scope), scope.DisplayName, options =>
        {
            previous = options.GetValueOrDefault("style", Both);
            if (previous == style) return null;
            options["style"] = style;
            return options;
        }, ct);
        if (previous == style) return;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Channel = scope.Channel,
            Action = "user.citation-links-changed", Target = scope.UserId,
            Details = AuditChanges.Describe(("style", previous, style)),
        }, ct);
        counters.Count("feature", "citation-links." + style);
    }

    private static string Key(AccessScope scope) => scope.IsAuthenticated && !string.IsNullOrEmpty(scope.UserId)
        ? "citation-links." + scope.UserId : throw new AccessDeniedException("Sign in to change citation links.");
}
