// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Versioning;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>
/// The built-in receiver of the anonymous usage statistics: the one place that names it. Release builds send to it unless
/// <c>ContextIndex:UsageStatistics:Endpoint</c> overrides it (an explicit empty string turns sending off); development builds never use it.
/// </summary>
public static class UsageStatisticsDefaults
{
    /// <summary>
    /// The receiver's base URL (the client appends <c>/v1/register</c> and <c>/v1/report</c>): the Cloudflare Worker
    /// <c>contextindex-usage</c> on its custom domain. It is compiled into every release and must never change.
    /// </summary>
    public const string Endpoint = "https://usage.contextindex.ch";

    /// <summary>True while <paramref name="endpoint"/> is the unfilled placeholder.</summary>
    public static bool IsPlaceholder(string? endpoint) => endpoint is null || endpoint.Contains('<', StringComparison.Ordinal);
}

/// <summary>Anonymous usage statistics (<c>ContextIndex:UsageStatistics</c>). Whether they are collected is the administrator's setting.</summary>
public sealed class UsageStatisticsOptions
{
    /// <summary>
    /// Base URL of the receiver. Not set: the built-in <see cref="UsageStatisticsDefaults.Endpoint"/> (release builds only). An empty
    /// string, <c>off</c> or <c>none</c>: nothing is ever sent (statistics may still be collected locally for the preview).
    /// </summary>
    public string? Endpoint { get; set; }
    /// <summary>Days a sent bucket is kept locally (it is never sent again).</summary>
    public int RetentionDays { get; set; } = 30;
    /// <summary>Days an unsent bucket is kept (for example while no receiver is configured); older ones are deleted unsent.</summary>
    public int UnsentRetentionDays { get; set; } = 90;
    /// <summary>Hourly buckets per report (one week by default).</summary>
    public int MaxBucketsPerBatch { get; set; } = 168;
    /// <summary>Reports per send (a backlog is sent in several reports).</summary>
    public int MaxBatchesPerSend { get; set; } = 10;

    /// <summary>Largest report body; larger batches are split.</summary>
    public const int MaxBodyBytes = 512 * 1024;

    /// <summary>
    /// The receiver used by this build: the configured value, else the built-in default for release builds. Null: sending is off
    /// (explicitly, development build, placeholder, or not an absolute HTTPS URL).
    /// </summary>
    public static Uri? ResolveEndpoint(UsageStatisticsOptions options, ProductBuild build, out string source)
    {
        string? value;
        if (options.Endpoint is not null)
        {
            source = "configuration";
            value = options.Endpoint.Trim();
            if (value.Length == 0 || value.Equals("off", StringComparison.OrdinalIgnoreCase) || value.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                source = "off";
                return null;
            }
        }
        else if (build.IsDevelopmentBuild)
        {
            // Builds from source (and every test run) never send to the built-in receiver.
            source = "development-build";
            return null;
        }
        else
        {
            source = "built-in";
            value = UsageStatisticsDefaults.Endpoint;
        }
        if (UsageStatisticsDefaults.IsPlaceholder(value))
        {
            source = "placeholder";
            return null;
        }
        if (!Uri.TryCreate(value.TrimEnd('/') + "/", UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.UserInfo)
            || (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
        {
            source = "invalid";
            return null;
        }
        return uri;
    }
}
