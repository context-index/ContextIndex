// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.ClientSync;

/// <summary>What the agent does with a file that looks like it contains a secret (<see cref="ClientAgentPolicy.SecretScan"/>).</summary>
public static class ClientAgentSecretScanModes
{
    /// <summary>The file is not uploaded and the agent reports it (the default: nothing leaves the computer).</summary>
    public const string Skip = "skip";
    /// <summary>The file is uploaded and the agent warns about it.</summary>
    public const string Warn = "warn";
    /// <summary>No secret scan.</summary>
    public const string Off = "off";

    public static readonly IReadOnlyList<string> All = [Skip, Warn, Off];
}

/// <summary>How agents update themselves (<see cref="ClientAgentPolicy.AutoUpdate"/>).</summary>
public static class ClientAgentAutoUpdateModes
{
    public const string Off = "off";
    /// <summary>The agent and the dashboard say that a newer agent is available (the default).</summary>
    public const string Notify = "notify";
    public const string Auto = "auto";

    public static readonly IReadOnlyList<string> All = [Off, Notify, Auto];
}

/// <summary>Where the knowledge database of a personal project is created (<see cref="ClientAgentPersonalIndexing.StorageProvider"/>).</summary>
public static class ClientAgentStorageProviders
{
    /// <summary>A dedicated SQLite database per personal project, also on PostgreSQL installations (the default).</summary>
    public const string Sqlite = "sqlite";
    /// <summary>The installation's default for new projects.</summary>
    public const string Default = "default";

    public static readonly IReadOnlyList<string> All = [Sqlite, Default];
}

/// <summary>Where a user's effective storage quota comes from (<see cref="ClientAgentPolicy.QuotaFor"/>).</summary>
public static class ClientAgentQuotaSources
{
    /// <summary>The user's own quota, set by an administrator.</summary>
    public const string User = "user";
    /// <summary>The quota of one of the user's identity-provider groups.</summary>
    public const string Group = "group";
    /// <summary>The policy's quota per user.</summary>
    public const string Default = "default";
}

/// <summary>A user's effective storage quota.</summary>
/// <param name="Source"><see cref="ClientAgentQuotaSources"/>.</param>
/// <param name="Group">The group whose quota applies (null unless <paramref name="Source"/> is the group).</param>
public sealed record ClientAgentQuota(long Bytes, string Source, string? Group = null);

/// <summary>How personal projects are indexed: their own lane, so company projects are never starved.</summary>
public sealed record ClientAgentPersonalIndexing
{
    /// <summary>Personal index runs at the same time (all users together).</summary>
    public int MaxConcurrentRuns { get; init; } = 1;
    /// <summary>The CPU share personal runs may use.</summary>
    public int CpuLimitPercent { get; init; } = 50;
    /// <summary>A run starts this long after the last commit of a folder (several commits in a row make one run).</summary>
    public int DebounceSeconds { get; init; } = 60;
    /// <summary><see cref="ClientAgentStorageProviders"/>.</summary>
    public string StorageProvider { get; init; } = ClientAgentStorageProviders.Sqlite;
}

/// <summary>
/// The administrator's client agent policy (settings key <see cref="ClientAgentPolicyService.SettingsKey"/>). The feature is off until an
/// administrator enables it; while it is on, every enabled user may use it unless the allowed roles, groups or users restrict it.
/// </summary>
public sealed record ClientAgentPolicy
{
    public const long MiB = 1024L * 1024;
    public const long GiB = 1024L * MiB;

    public bool Enabled { get; init; }
    /// <summary>Roles that may use the agent (empty with the groups and users: every user).</summary>
    public IReadOnlyList<string> AllowedRoles { get; init; } = [];
    /// <summary>Identity-provider groups that may use the agent.</summary>
    public IReadOnlyList<string> AllowedGroups { get; init; } = [];
    /// <summary>User ids or user names that may use the agent.</summary>
    public IReadOnlyList<string> AllowedUsers { get; init; } = [];
    public long QuotaBytesPerUser { get; init; } = 5 * GiB;
    /// <summary>Storage quotas of identity-provider groups in bytes, by group name; they replace <see cref="QuotaBytesPerUser"/> for their members.</summary>
    public IReadOnlyDictionary<string, long> GroupQuotaBytes { get; init; } = new Dictionary<string, long>();
    public long MaxFileBytes { get; init; } = 50 * MiB;
    public int MaxFilesPerSource { get; init; } = 200_000;
    public int MaxSourcesPerUser { get; init; } = 10;
    public int MaxDevicesPerUser { get; init; } = 5;
    /// <summary>Exclusion patterns (.gitignore syntax) in addition to the server's global exclusions.</summary>
    public IReadOnlyList<string> ExtraExcludePatterns { get; init; } = [];
    /// <summary><see cref="ClientAgentSecretScanModes"/>.</summary>
    public string SecretScan { get; init; } = ClientAgentSecretScanModes.Skip;
    public int EnrollmentCodeMinutes { get; init; } = 15;
    public int InstallerCodeDays { get; init; } = 7;
    public int TokenRotationDays { get; init; } = 7;
    /// <summary>A device that was not seen for this long is revoked.</summary>
    public int DeviceInactiveDays { get; init; } = 90;
    /// <summary>The area of a deleted user is kept this long (0: deleted at once).</summary>
    public int OffboardingRetentionDays { get; init; } = 30;
    /// <summary>The owner and the administrators are told when a device was not seen for this long (0: never).</summary>
    public int StaleDeviceDays { get; init; } = 14;
    /// <summary>The owner is told when the area uses this share of its quota (0: never).</summary>
    public int QuotaWarningPercent { get; init; } = 90;
    /// <summary>Break-glass content access for administrators (off: administrators see metadata only).</summary>
    public bool AdminContentAccess { get; init; }
    public ClientAgentPersonalIndexing PersonalIndexing { get; init; } = new();
    /// <summary><see cref="ClientAgentAutoUpdateModes"/>.</summary>
    public string AutoUpdate { get; init; } = ClientAgentAutoUpdateModes.Notify;
    /// <summary>Agents older than this version are refused (null: none).</summary>
    public string? MinimumAgentVersion { get; init; }
    public DateTimeOffset? ChangedAt { get; init; }
    public string? ChangedBy { get; init; }

    /// <summary>
    /// The effective storage quota of a user: the own quota, else the largest quota of the groups last recorded for the user, else
    /// <see cref="QuotaBytesPerUser"/>. The one place that decides it.
    /// </summary>
    public ClientAgentQuota QuotaFor(ClientStorageUsage? storage)
    {
        if (storage?.QuotaOverrideBytes is { } own) return new ClientAgentQuota(own, ClientAgentQuotaSources.User);
        var group = PersonalAreaAdministration.ParseGroups(storage?.Groups)?.Where(GroupQuotaBytes.ContainsKey)
            .OrderByDescending(g => GroupQuotaBytes[g]).ThenBy(g => g, StringComparer.Ordinal).FirstOrDefault();
        return group is null
            ? new ClientAgentQuota(QuotaBytesPerUser, ClientAgentQuotaSources.Default)
            : new ClientAgentQuota(GroupQuotaBytes[group], ClientAgentQuotaSources.Group, group);
    }
}

/// <summary>The bounds the policy is validated against (also shown by the policy page as field limits).</summary>
public static class ClientAgentPolicyLimits
{
    public const int MaxListEntries = 500;
    public const int MaxEntryLength = 256;
    public const long MinQuotaBytes = ClientAgentPolicy.MiB;
    public const long MaxQuotaBytes = 100L * 1024 * ClientAgentPolicy.GiB;
    public const long MinFileBytes = 1024;
    /// <summary>The ceiling of the server's own maximum file size (4 GB).</summary>
    public const long MaxFileBytes = Core.Indexing.FileSizeLimits.CeilingKb * 1024L;
    public const int MaxFilesPerSource = 2_000_000;
    public const int MaxSourcesPerUser = 100;
    public const int MaxDevicesPerUser = 50;
    public const int MinEnrollmentCodeMinutes = 5;
    public const int MaxEnrollmentCodeMinutes = 1440;
    public const int MaxInstallerCodeDays = 30;
    public const int MaxTokenRotationDays = 90;
    public const int MinDeviceInactiveDays = 7;
    public const int MaxDays = 3650;
    public const int MaxConcurrentRuns = 16;
    public const int MinCpuPercent = 10;
    public const int MaxDebounceSeconds = 3600;
    public const int MinQuotaWarningPercent = 50;
    public const int MaxQuotaWarningPercent = 99;
}

/// <summary>Validation of <see cref="ClientAgentPolicy"/>: the problems keyed by the property that has to change.</summary>
public static class ClientAgentPolicyValidation
{
    public static Dictionary<string, string[]> ValidateFields(ClientAgentPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Check(bool ok, string field, string message)
        {
            if (!ok && !errors.ContainsKey(field)) errors[field] = [message];
        }
        void Range(long value, long min, long max, string field) =>
            Check(value >= min && value <= max, field, ServiceMessages.Format(ServiceMessages.ChatRange, min, max));
        void Option(string? value, IReadOnlyList<string> allowed, string field) =>
            Check(value is not null && allowed.Contains(value, StringComparer.Ordinal), field,
                ServiceMessages.Format(ServiceMessages.AgentPolicyOptionInvalid, value ?? "", string.Join(", ", allowed)));
        void Entries(IReadOnlyList<string>? values, string field, Func<string, bool> valid, string invalidMessage)
        {
            values ??= [];
            Check(values.Count <= ClientAgentPolicyLimits.MaxListEntries, field,
                ServiceMessages.Format(ServiceMessages.AgentPolicyTooManyEntries, ClientAgentPolicyLimits.MaxListEntries));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var value in values)
                Check(valid(value) && seen.Add(value), field, ServiceMessages.Format(invalidMessage, value ?? ""));
        }

        Entries(policy.AllowedRoles, nameof(policy.AllowedRoles), r => Roles.All.Contains(r, StringComparer.Ordinal), ServiceMessages.AgentPolicyRoleInvalid);
        Entries(policy.AllowedGroups, nameof(policy.AllowedGroups), IsEntry, ServiceMessages.AgentPolicyEntryInvalid);
        Entries(policy.AllowedUsers, nameof(policy.AllowedUsers), IsEntry, ServiceMessages.AgentPolicyEntryInvalid);
        Entries(policy.ExtraExcludePatterns, nameof(policy.ExtraExcludePatterns), IsEntry, ServiceMessages.AgentPolicyEntryInvalid);
        Range(policy.QuotaBytesPerUser, ClientAgentPolicyLimits.MinQuotaBytes, ClientAgentPolicyLimits.MaxQuotaBytes, nameof(policy.QuotaBytesPerUser));
        var groupQuotas = policy.GroupQuotaBytes ?? new Dictionary<string, long>();
        Entries([.. groupQuotas.Keys], nameof(policy.GroupQuotaBytes), IsEntry, ServiceMessages.AgentPolicyEntryInvalid);
        Check(groupQuotas.Values.All(v => v is >= ClientAgentPolicyLimits.MinQuotaBytes and <= ClientAgentPolicyLimits.MaxQuotaBytes), nameof(policy.GroupQuotaBytes),
            ServiceMessages.Format(ServiceMessages.AgentAreaQuotaRange, ClientAgentPolicyLimits.MinQuotaBytes / ClientAgentPolicy.MiB,
                ClientAgentPolicyLimits.MaxQuotaBytes / ClientAgentPolicy.MiB));
        Range(policy.MaxFileBytes, ClientAgentPolicyLimits.MinFileBytes, ClientAgentPolicyLimits.MaxFileBytes, nameof(policy.MaxFileBytes));
        Check(policy.QuotaBytesPerUser >= policy.MaxFileBytes, nameof(policy.QuotaBytesPerUser), ServiceMessages.AgentPolicyQuotaBelowFileSize);
        Range(policy.MaxFilesPerSource, 1, ClientAgentPolicyLimits.MaxFilesPerSource, nameof(policy.MaxFilesPerSource));
        Range(policy.MaxSourcesPerUser, 1, ClientAgentPolicyLimits.MaxSourcesPerUser, nameof(policy.MaxSourcesPerUser));
        Range(policy.MaxDevicesPerUser, 1, ClientAgentPolicyLimits.MaxDevicesPerUser, nameof(policy.MaxDevicesPerUser));
        Option(policy.SecretScan, ClientAgentSecretScanModes.All, nameof(policy.SecretScan));
        Range(policy.EnrollmentCodeMinutes, ClientAgentPolicyLimits.MinEnrollmentCodeMinutes, ClientAgentPolicyLimits.MaxEnrollmentCodeMinutes, nameof(policy.EnrollmentCodeMinutes));
        Range(policy.InstallerCodeDays, 1, ClientAgentPolicyLimits.MaxInstallerCodeDays, nameof(policy.InstallerCodeDays));
        Range(policy.TokenRotationDays, 1, ClientAgentPolicyLimits.MaxTokenRotationDays, nameof(policy.TokenRotationDays));
        Range(policy.DeviceInactiveDays, ClientAgentPolicyLimits.MinDeviceInactiveDays, ClientAgentPolicyLimits.MaxDays, nameof(policy.DeviceInactiveDays));
        Range(policy.OffboardingRetentionDays, 0, ClientAgentPolicyLimits.MaxDays, nameof(policy.OffboardingRetentionDays));
        Range(policy.StaleDeviceDays, 0, ClientAgentPolicyLimits.MaxDays, nameof(policy.StaleDeviceDays));
        // A device is revoked after DeviceInactiveDays: the warning must come before that.
        Check(policy.StaleDeviceDays == 0 || policy.StaleDeviceDays < policy.DeviceInactiveDays, nameof(policy.StaleDeviceDays),
            ServiceMessages.AgentPolicyStaleAfterInactive);
        Check(policy.QuotaWarningPercent == 0 || policy.QuotaWarningPercent is >= ClientAgentPolicyLimits.MinQuotaWarningPercent and <= ClientAgentPolicyLimits.MaxQuotaWarningPercent,
            nameof(policy.QuotaWarningPercent), ServiceMessages.Format(ServiceMessages.AgentPolicyQuotaWarningRange, ClientAgentPolicyLimits.MinQuotaWarningPercent,
                ClientAgentPolicyLimits.MaxQuotaWarningPercent));
        var indexing = policy.PersonalIndexing ?? new ClientAgentPersonalIndexing();
        const string prefix = nameof(ClientAgentPolicy.PersonalIndexing) + ".";
        Range(indexing.MaxConcurrentRuns, 1, ClientAgentPolicyLimits.MaxConcurrentRuns, prefix + nameof(indexing.MaxConcurrentRuns));
        Range(indexing.CpuLimitPercent, ClientAgentPolicyLimits.MinCpuPercent, 100, prefix + nameof(indexing.CpuLimitPercent));
        Range(indexing.DebounceSeconds, 0, ClientAgentPolicyLimits.MaxDebounceSeconds, prefix + nameof(indexing.DebounceSeconds));
        Option(indexing.StorageProvider, ClientAgentStorageProviders.All, prefix + nameof(indexing.StorageProvider));
        Option(policy.AutoUpdate, ClientAgentAutoUpdateModes.All, nameof(policy.AutoUpdate));
        Check(policy.MinimumAgentVersion is null || IsVersion(policy.MinimumAgentVersion), nameof(policy.MinimumAgentVersion),
            ServiceMessages.Format(ServiceMessages.AgentPolicyVersionInvalid, policy.MinimumAgentVersion ?? ""));
        return errors;
    }

    /// <summary>A list entry: 1-256 characters without control characters and without leading or trailing spaces.</summary>
    internal static bool IsEntry(string? value) =>
        value is { Length: >= 1 and <= ClientAgentPolicyLimits.MaxEntryLength } && value.Trim() == value && !value.Any(char.IsControl);

    /// <summary>A release version: major.minor.patch with an optional pre-release (1.2.0, 1.2.0-beta.1).</summary>
    internal static bool IsVersion(string value) =>
        value.Length <= ClientSyncLimits.AgentVersionLength && Core.Versioning.SemanticVersion.TryParse(value, out _);
}
