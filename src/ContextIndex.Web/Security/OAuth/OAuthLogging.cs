// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Security.OAuth;

/// <summary>
/// OpenIddict logs complete token requests (including PKCE code verifiers) at Information level and issued or validated
/// tokens (access and refresh tokens, authorization code identifiers) at Trace level. Its categories are therefore limited
/// to Warning and above, whatever the logging configuration says; OAuth decisions are recorded in the audit log instead.
/// </summary>
public static class OAuthLogging
{
    public const string Category = "OpenIddict";
    public const LogLevel MinimumLevel = LogLevel.Warning;

    public static IServiceCollection RestrictOpenIddictLogging(this IServiceCollection services) =>
        services.PostConfigure<LoggerFilterOptions>(options =>
        {
            var rules = new List<LoggerFilterRule>();
            var providers = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rule in options.Rules)
            {
                if (rule.ProviderName is not null) providers.Add(rule.ProviderName);
                var targetsOpenIddict = rule.CategoryName?.StartsWith(Category, StringComparison.OrdinalIgnoreCase) == true;
                rules.Add(targetsOpenIddict && (rule.LogLevel is null || rule.LogLevel < MinimumLevel)
                    ? new LoggerFilterRule(rule.ProviderName, rule.CategoryName, MinimumLevel, rule.Filter)
                    : rule);
            }
            // Broader rules (global or provider-specific defaults) are overridden by a more specific OpenIddict rule per provider.
            rules.Add(new LoggerFilterRule(null, Category, MinimumLevel, null));
            foreach (var provider in providers) rules.Add(new LoggerFilterRule(provider, Category, MinimumLevel, null));
            options.Rules.Clear();
            foreach (var rule in rules) options.Rules.Add(rule);
        });
}
