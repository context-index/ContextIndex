// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>
/// One report of the anonymous usage statistics: exactly the JSON that is sent to the receiver (<c>POST {endpoint}/v1/report</c>) and shown
/// by "Preview the next report". The JSON schema is <c>usage-report.schema.json</c> next to this file. Everything is a count, a class
/// (bucketed value) or an id from a built-in list; the report never contains a name, path, query, prompt, answer, file content, user name,
/// e-mail or network address. The receiver derives the country from the request and discards the IP address; the client never sends a
/// location.
/// </summary>
/// <remarks>
/// Schema 1: installation, state, hourly buckets and the chain check. Schema 2 = schema 1 plus <see cref="Features"/> (aggregated feature
/// usage counts, sent only while "Include feature usage" is on). A receiver that refuses schema 2 gets the same report as schema 1 (the
/// client falls back and retries schema 2 after <see cref="UsageStatisticsService.FeatureRetryAfter"/>). New optional fields may be added
/// within a schema (receivers ignore unknown fields); removing or changing the meaning of a field requires a new schema.
/// </remarks>
public sealed record UsageReport
{
    /// <summary>The schema of reports with feature usage.</summary>
    public const int CurrentSchema = 2;
    /// <summary>The schema of reports without feature usage (and of the registration request, unchanged since schema 1).</summary>
    public const int BasicSchema = 1;

    /// <summary>Schema version: 2 with <see cref="Features"/>, else 1.</summary>
    public int Schema { get; init; } = BasicSchema;
    /// <summary>Random id of this report (UUID). A report that is sent again after a lost answer keeps its id, so the receiver counts it once.</summary>
    public string? BatchId { get; init; }
    /// <summary>Random installation id issued by the receiver at the first registration; null in a preview before the first registration.</summary>
    public string? InstallationId { get; init; }
    /// <summary>When the report was built (UTC, ISO 8601, seconds).</summary>
    public required string CreatedAt { get; init; }
    /// <summary>The installation's software and hardware classes (sent with every report).</summary>
    public required UsageInstallation Installation { get; init; }
    /// <summary>Current totals (projects, models, plugins), bucketed where they could identify an installation.</summary>
    public required UsageState State { get; init; }
    /// <summary>The hourly buckets of this report, oldest first, a contiguous part of the hash chain.</summary>
    public required IReadOnlyList<UsageReportBucket> Buckets { get; init; }
    /// <summary>The result of the client's own chain check before sending.</summary>
    public required UsageChainInfo Chain { get; init; }
    /// <summary>Schema 2: aggregated feature usage since the previous report that carried it (absent in schema 1).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UsageFeatures? Features { get; init; }
}

/// <summary>
/// Aggregated feature usage of a period (schema 2): how often allow-listed pages, features, MCP tools, API areas and CLI commands were used,
/// plus a few settings as kinds and ranges. Counts only: no click positions, no session recording, no times of single uses, no page
/// addresses with ids, no names.
/// </summary>
public sealed record UsageFeatures
{
    /// <summary>Start of the counting period (UTC, ISO 8601, seconds): the end of the previous period, or when counting started.</summary>
    public required string From { get; init; }
    /// <summary>End of the counting period (UTC): when the counts were taken for this report.</summary>
    public required string To { get; init; }
    /// <summary>
    /// <c>category:name</c> → uses in the period, keys from the allow-list <c>ContextIndex.Core/Usage/feature-usage-keys.json</c> in ordinal
    /// order, zero counts omitted: <c>page:</c> route templates, <c>feature:</c> features, <c>mcp:</c> built-in MCP tools, <c>api:</c> HTTP API
    /// route groups, <c>cli:</c> CLI commands, <c>error:</c> kinds of errors shown in the UI, <c>theme:</c> and <c>language:</c> interactive
    /// sessions by theme and UI language.
    /// </summary>
    public required IReadOnlyDictionary<string, long> Counts { get; init; }
    public required UsageFeatureSettings Settings { get; init; }
}

/// <summary>Settings of the installation as kinds and ranges (taken when the period ends).</summary>
public sealed record UsageFeatureSettings
{
    /// <summary>Sign-in through an external identity provider (OIDC) is on.</summary>
    public bool Sso { get; init; }
    /// <summary>Kinds of configured notification channels: <c>email</c>, <c>telegram</c>, <c>webhook-generic</c>, <c>webhook-teams</c>, <c>webhook-slack</c>, <c>webhook-discord</c>.</summary>
    public required IReadOnlyList<string> NotificationChannels { get; init; }
    /// <summary>Number of projects as a range: <c>0</c>, <c>1</c>, <c>2-5</c>, <c>6-20</c>, <c>21-100</c>, <c>101-500</c>, <c>501+</c>.</summary>
    public required string Projects { get; init; }
    /// <summary>Number of user accounts as a range.</summary>
    public required string Users { get; init; }
    /// <summary>Number of approved plugins as a range (no names).</summary>
    public required string Plugins { get; init; }
}

/// <summary>Software and hardware classes of the installation. No exact model strings (GPU or CPU names could fingerprint a machine).</summary>
public sealed record UsageInstallation
{
    /// <summary>Product version without build metadata, e.g. <c>0.9.0-beta.1</c>.</summary>
    public required string ProductVersion { get; init; }
    /// <summary><c>stable</c>, <c>prerelease</c> or <c>dev</c>.</summary>
    public required string Channel { get; init; }
    /// <summary><c>windows</c>, <c>linux</c>, <c>macos</c> or <c>other</c>.</summary>
    public required string Os { get; init; }
    /// <summary><c>x64</c>, <c>arm64</c>, <c>x86</c>, <c>arm</c> or <c>other</c>.</summary>
    public required string Architecture { get; init; }
    /// <summary>Runs in a container.</summary>
    public bool Container { get; init; }
    /// <summary><c>local</c> or <c>central</c>.</summary>
    public required string DeploymentMode { get; init; }
    /// <summary>Management database: <c>sqlite</c> or <c>postgresql</c>.</summary>
    public required string ManagementDatabase { get; init; }
    /// <summary>Logical processor class: <c>1-3</c>, <c>4-7</c>, <c>8-15</c>, <c>16-31</c>, <c>32-63</c>, <c>64+</c>.</summary>
    public required string CpuCores { get; init; }
    /// <summary>Installed memory class: <c>&lt;4gb</c>, <c>4-7gb</c>, <c>8-15gb</c>, <c>16-31gb</c>, <c>32-63gb</c>, <c>64-127gb</c>, <c>128gb+</c> or <c>unknown</c>.</summary>
    public required string Memory { get; init; }
    /// <summary>GPUs as vendor, kind and memory class (at most 8).</summary>
    public required IReadOnlyList<UsageGpu> Gpus { get; init; }
    /// <summary>Users per UI language they chose last (<c>default</c>: never chose one).</summary>
    public required IReadOnlyDictionary<string, int> UiLanguages { get; init; }
}

/// <summary>A GPU without its model name.</summary>
public sealed record UsageGpu
{
    /// <summary><c>nvidia</c>, <c>amd</c>, <c>intel</c>, <c>apple</c>, <c>qualcomm</c>, <c>virtual</c> or <c>other</c>.</summary>
    public required string Vendor { get; init; }
    /// <summary><c>discrete</c>, <c>integrated</c> or <c>unknown</c> (derived from the vendor and the product line, never sent itself).</summary>
    public required string Kind { get; init; }
    /// <summary>Dedicated memory class: <c>&lt;2gb</c>, <c>2-3gb</c>, <c>4-7gb</c>, <c>8-15gb</c>, <c>16-23gb</c>, <c>24-47gb</c>, <c>48gb+</c> or <c>unknown</c>.</summary>
    public required string Memory { get; init; }
}

/// <summary>Current totals of the installation.</summary>
public sealed record UsageState
{
    /// <summary>Number of projects.</summary>
    public int Projects { get; init; }
    /// <summary>Projects per knowledge database: <c>sqlite</c>, <c>postgresql</c>, <c>shared</c> (the management database).</summary>
    public required IReadOnlyDictionary<string, int> ProjectsByDatabase { get; init; }
    /// <summary>Indexed files of all projects, as the exact number (<c>unknown</c> when unavailable).</summary>
    public required string Files { get; init; }
    /// <summary>Chunks of all projects, as the exact number or <c>unknown</c>.</summary>
    public required string Chunks { get; init; }
    /// <summary>Code and data entities of all projects, as the exact number or <c>unknown</c>.</summary>
    public required string Entities { get; init; }
    /// <summary>Relations of all projects, as the exact number or <c>unknown</c>.</summary>
    public required string Relations { get; init; }
    /// <summary>Projects per embedding model: catalog ids, <c>custom</c> (any other model or provider) or <c>none</c> (semantic search off).</summary>
    public required IReadOnlyDictionary<string, int> EmbeddingModels { get; init; }
    /// <summary>Installed chat models: catalog ids, plus <c>custom</c> once when any other model file is installed.</summary>
    public required IReadOnlyList<string> InstalledChatModels { get; init; }
    /// <summary>Installed embedding models (catalog ids).</summary>
    public required IReadOnlyList<string> InstalledEmbeddingModels { get; init; }
    /// <summary>
    /// Installed local chat models per placement the administrator chose: <c>automatic</c>, <c>pinned-gpu</c> (pinned to one GPU),
    /// <c>pinned-cpu</c> (CPU only), <c>plugin</c> (a placement plugin's strategy). Counts only: no model names, no device names or ids.
    /// </summary>
    public required IReadOnlyDictionary<string, int> ChatModelPlacements { get; init; }
    /// <summary>
    /// Local embedding profiles in use (enabled; the default or assigned to a project) per hardware choice: <c>default-auto</c>,
    /// <c>default-cpu</c>, <c>default-gpu</c> (following the default) or <c>own-auto</c>, <c>own-cpu</c>, <c>own-gpu</c> (the profile's own choice).
    /// </summary>
    public required IReadOnlyDictionary<string, int> EmbeddingDeviceChoices { get; init; }
    /// <summary>
    /// The same profiles per device they run on (the loaded model, else where it will run): <c>cpu</c> or <c>gpu-&lt;vendor&gt;-&lt;kind&gt;</c>
    /// (vendor <c>nvidia</c>, <c>amd</c>, <c>intel</c>, <c>other</c>; kind <c>discrete</c>, <c>integrated</c>, <c>other</c>). No GPU name or id.
    /// </summary>
    public required IReadOnlyDictionary<string, int> EmbeddingDevices { get; init; }
    /// <summary>
    /// The same profiles that wanted a GPU but do not run on it, per reason class: <c>unsupported-os</c>, <c>no-directml</c>, <c>no-device</c>,
    /// <c>device-missing</c>, <c>load-failed</c>, <c>device-lost</c>, <c>gpu-memory</c>.
    /// </summary>
    public required IReadOnlyDictionary<string, int> EmbeddingFallbacks { get; init; }
    /// <summary>The vector-space fallback policy chosen (1 for <c>pause</c>, <c>continue-mark</c> or <c>switch-space</c>). Optional.</summary>
    public IReadOnlyDictionary<string, int>? EmbeddingFallbackPolicy { get; init; }
    /// <summary>The sessions per GPU chosen (1 for <c>auto</c> or <c>1</c>-<c>4</c>). Optional.</summary>
    public IReadOnlyDictionary<string, int>? EmbeddingSessionsPerGpu { get; init; }
    /// <summary>Consistency checks of catalog models on GPUs against the CPU per precision, GPU vendor and bucket of the minimum cosine. Optional.</summary>
    public IReadOnlyDictionary<string, int>? EmbeddingConsistency { get; init; }
    /// <summary>Batch independence of catalog models on GPUs per precision and GPU vendor. Optional.</summary>
    public IReadOnlyDictionary<string, int>? EmbeddingBatchIndependence { get; init; }
    /// <summary>
    /// The checks of the vector spaces: the spot check interval and the days a device may be missing (bucketed, 1 for the one chosen) and the
    /// vector spaces in use per state (checked and consistent, checked and differing, unchecked, decision pending, made on another machine). Optional.
    /// </summary>
    public IReadOnlyDictionary<string, int>? EmbeddingVectorChecks { get; init; }
    /// <summary>Number of approved plugins (no names: there is no official plugin catalog yet).</summary>
    public int ApprovedPlugins { get; init; }
    /// <summary>Request analytics (Monitoring) are on; without them the <c>api.*</c> and <c>mcp.*</c> counters are absent.</summary>
    public bool RequestAnalytics { get; init; }
}

/// <summary>
/// One hour of counters. <see cref="Hash"/> = lowercase hex SHA-256 of <see cref="UsageHashChain.Canonical"/>: the sequence, the hour,
/// <see cref="PreviousHash"/> and every counter, so the receiver can recompute the chain and check that it continues the last report.
/// </summary>
public sealed record UsageReportBucket
{
    /// <summary>Position in the installation's chain (1, 2, 3, ...; never reused, also not after "Delete local statistics").</summary>
    public long Sequence { get; init; }
    /// <summary>Start of the UTC hour, <c>yyyy-MM-ddTHH:00:00Z</c>.</summary>
    public required string Hour { get; init; }
    /// <summary>Hash of the previous bucket; 64 zeros for the first bucket and after "Delete local statistics".</summary>
    public required string PreviousHash { get; init; }
    public required string Hash { get; init; }
    /// <summary>
    /// Counters of the hour: <c>metric{dimension=value,...}</c> → non-negative integer, keys sorted ordinally, dimensions sorted by name,
    /// zero values omitted. Metric names and dimension values come from built-in lists (see <see cref="UsageMetrics"/>).
    /// </summary>
    public required IReadOnlyDictionary<string, long> Counters { get; init; }
}

/// <summary>The client's chain check.</summary>
public sealed record UsageChainInfo
{
    /// <summary>Every stored bucket's hash and local MAC were recomputed and link to the previous one.</summary>
    public bool Verified { get; init; }
}

/// <summary>JSON of the reports: camelCase, no indentation when sent, ordinal key order (sorted dictionaries).</summary>
public static class UsageReportJson
{
    /// <summary>Relaxed escaping keeps classes such as <c>&lt;2gb</c> and <c>64+</c> readable in the preview; the body is JSON for the receiver, never HTML.</summary>
    public static readonly JsonSerializerOptions Compact = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    public static readonly JsonSerializerOptions Indented = new(Compact) { WriteIndented = true };

    public static byte[] Serialize(UsageReport report) => JsonSerializer.SerializeToUtf8Bytes(report, Compact);
    public static string Pretty(UsageReport report) => JsonSerializer.Serialize(report, Indented);
}
