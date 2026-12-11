// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json.Serialization;

namespace ContextIndex.Infrastructure.Cloud;

// ------------------------------------------------------------------------------------------------ wire format (contract §11)

/// <summary>An artifact of <c>GET /api/v1/artifacts</c> (plugin packages of exactly this version; bundles, models and other files).</summary>
public sealed record CloudArtifactWire
{
    public string? Status { get; init; }
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("version")] public string? Version { get; init; }
    [JsonPropertyName("kind")] public string? Kind { get; init; }
    [JsonPropertyName("access")] public string? Access { get; init; }
    [JsonPropertyName("total_bytes")] public long TotalBytes { get; init; }
    [JsonPropertyName("os")] public string? Os { get; init; }
    [JsonPropertyName("arch")] public string? Arch { get; init; }
    [JsonPropertyName("release_notes")] public string? ReleaseNotes { get; init; }
    [JsonPropertyName("published_at")] public DateTimeOffset? PublishedAt { get; init; }
}

public sealed record CloudArtifactsWire(List<CloudArtifactWire>? Artifacts);

/// <summary>A part of a download session: download it from <see cref="Url"/> (HTTP Range for resume) and verify <see cref="Sha256"/>.</summary>
public sealed record CloudDownloadPartWire(int Index, long Size, string Sha256, string Url, DateTimeOffset? ExpiresAt);

public sealed record CloudDownloadChargedWire(long CycleBytes, long CreditBytes);

/// <summary><c>POST /api/v1/downloads/sessions</c> (charged once) and <c>/links</c> (fresh links, never charged again).</summary>
public sealed record CloudDownloadSessionWire(string SessionId, string ArtifactId, long AuthorizedBytes, CloudDownloadChargedWire? Charged, DateTimeOffset? ExpiresAt,
    List<CloudDownloadPartWire>? Parts);

public sealed record CloudQuotaWire(string? SubscriptionId, DateTimeOffset? CycleStart, DateTimeOffset? CycleEnd, long QuotaBytes, long UsedBytes, long CreditBytes, long CreditUsedBytes);

public sealed record CloudTopUpWire(string? PlanId, string? Name, long Bytes, long Amount, string? Currency, Dictionary<string, long>? Amounts, string? BuyUrl, bool? TaxExclusive = null);

public sealed record CloudQuotasWire(List<CloudQuotaWire>? Quotas, List<CloudTopUpWire>? TopUps);

// ------------------------------------------------------------------------------------------------ what the API, the CLI and the page show

/// <summary>A download the account may fetch.</summary>
/// <param name="Kind"><c>plugin-package</c>, <c>index-bundle</c>, <c>model</c> or <c>other</c>.</param>
public sealed record CloudArtifact(string Id, string PluginId, string Kind, string? Version, long SizeBytes, string? Os, string? Arch, string? ReleaseNotes, DateTimeOffset? PublishedAt, bool IsTest = false);

/// <summary>The download quota of a subscription (this billing cycle; no roll-over) and the account's download credit (does not expire).</summary>
public sealed record CloudQuota(string? SubscriptionId, DateTimeOffset? CycleStart, DateTimeOffset? CycleEnd, long QuotaBytes, long UsedBytes, long CreditBytes, long CreditUsedBytes)
{
    /// <summary>Bytes still available: the rest of the quota plus the unused credit.</summary>
    public long AvailableBytes => Math.Max(0, QuotaBytes - UsedBytes) + Math.Max(0, CreditBytes - CreditUsedBytes);
}

/// <summary>A pack of download credit ("Buy more download credit"): bought in the browser.</summary>
/// <param name="TaxExclusive">The amounts exclude tax, which is added at checkout (false when an older cloud does not say).</param>
public sealed record CloudTopUp(string? PlanId, string? Name, long Bytes, IReadOnlyDictionary<string, long> Amounts, string? BuyUrl, bool TaxExclusive = false);

public sealed record CloudQuotaInfo(IReadOnlyList<CloudQuota> Quotas, IReadOnlyList<CloudTopUp> TopUps);

/// <summary>A download of this server.</summary>
/// <param name="Status"><c>running</c>, <c>interrupted</c> (resumed by the next check), <c>completed</c>, <c>failed</c> or <c>cancelled</c>.</param>
/// <param name="ReceivedBytes">Bytes on disk (verified parts plus the part in progress).</param>
/// <param name="LinksRenewed">How often expired links were renewed (never charged again).</param>
/// <param name="Installed">A plugin package that was installed from this download.</param>
public sealed record CloudDownloadInfo(string Id, string ArtifactId, string? PluginId, string Kind, string? Version, string Status, long TotalBytes, long ReceivedBytes,
    int Parts, int PartsDone, int LinksRenewed, long ChargedCycleBytes, long ChargedCreditBytes, DateTimeOffset StartedAt, string StartedBy, DateTimeOffset? CompletedAt,
    string? Error, string? FileName, bool Installed);

/// <summary>Body of a new download.</summary>
public sealed record CloudDownloadRequest(string? ArtifactId, string? PluginId = null);

// ------------------------------------------------------------------------------------------------ stored state (ci_settings cloud.downloads)

public sealed record CloudDownloadPartState
{
    public int Index { get; init; }
    public long Size { get; init; }
    public string Sha256 { get; init; } = "";
    /// <summary>The presigned link, encrypted (it grants access until it expires).</summary>
    public string? ProtectedUrl { get; init; }
    public DateTimeOffset? UrlExpiresAt { get; init; }
    public bool Done { get; init; }
}

public sealed record CloudDownloadState
{
    public bool IsTest { get; init; }
    public string? LinkFingerprint { get; init; }
    /// <summary>The client session id, also the <c>Idempotency-Key</c> of the session (a retry returns the same session, not charged again).</summary>
    public string Id { get; init; } = "";
    public string ArtifactId { get; init; } = "";
    public string? PluginId { get; init; }
    public string Kind { get; init; } = "other";
    public string? Version { get; init; }
    public string SessionId { get; init; } = "";
    public DateTimeOffset? SessionExpiresAt { get; init; }
    public long TotalBytes { get; init; }
    public long ChargedCycleBytes { get; init; }
    public long ChargedCreditBytes { get; init; }
    public List<CloudDownloadPartState> Parts { get; init; } = [];
    public string Status { get; init; } = "running";
    public string? Error { get; init; }
    public int LinksRenewed { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public string StartedBy { get; init; } = "";
    public DateTimeOffset? CompletedAt { get; init; }
    public string? FileName { get; init; }
    public bool Installed { get; init; }
    /// <summary>A part kept failing its SHA-256 check: the download is damaged.</summary>
    public bool Damaged { get; init; }
}

public sealed record CloudDownloadsState
{
    public Dictionary<string, CloudDownloadState> Downloads { get; init; } = new(StringComparer.Ordinal);
}
