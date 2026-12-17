// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Modules.ClientSync;

namespace ContextIndex.UnitTests.ClientSync;

/// <summary>The client agent policy: its defaults (the owner's decisions) and the field-keyed validation the policy page and API show.</summary>
public sealed class ClientAgentPolicyValidationTests
{
    [Fact]
    public void The_defaults_are_valid_and_keep_the_feature_off()
    {
        var policy = new ClientAgentPolicy();
        Assert.Empty(ClientAgentPolicyValidation.ValidateFields(policy));
        Assert.False(policy.Enabled);
        Assert.False(policy.AdminContentAccess);
        Assert.Empty(policy.AllowedRoles);
        Assert.Empty(policy.AllowedGroups);
        Assert.Empty(policy.AllowedUsers);
        Assert.Equal(5L * 1024 * 1024 * 1024, policy.QuotaBytesPerUser);
        Assert.Equal(50L * 1024 * 1024, policy.MaxFileBytes);
        Assert.Equal((200_000, 10, 5), (policy.MaxFilesPerSource, policy.MaxSourcesPerUser, policy.MaxDevicesPerUser));
        Assert.Equal(ClientAgentSecretScanModes.Skip, policy.SecretScan);
        Assert.Equal((15, 7), (policy.EnrollmentCodeMinutes, policy.InstallerCodeDays));
        Assert.Equal((7, 90, 30), (policy.TokenRotationDays, policy.DeviceInactiveDays, policy.OffboardingRetentionDays));
        Assert.Equal((1, 50, 60, ClientAgentStorageProviders.Sqlite),
            (policy.PersonalIndexing.MaxConcurrentRuns, policy.PersonalIndexing.CpuLimitPercent, policy.PersonalIndexing.DebounceSeconds, policy.PersonalIndexing.StorageProvider));
        Assert.Equal(ClientAgentAutoUpdateModes.Notify, policy.AutoUpdate);
        Assert.Null(policy.MinimumAgentVersion);
    }

    public static TheoryData<string, ClientAgentPolicy> InvalidPolicies() => new()
    {
        { nameof(ClientAgentPolicy.AllowedRoles), new ClientAgentPolicy { AllowedRoles = ["Owner"] } },
        { nameof(ClientAgentPolicy.AllowedRoles), new ClientAgentPolicy { AllowedRoles = ["Reader", "Reader"] } },
        { nameof(ClientAgentPolicy.AllowedGroups), new ClientAgentPolicy { AllowedGroups = ["dev\u0001team"] } },
        { nameof(ClientAgentPolicy.AllowedGroups), new ClientAgentPolicy { AllowedGroups = Enumerable.Range(0, 501).Select(i => "g" + i).ToList() } },
        { nameof(ClientAgentPolicy.AllowedUsers), new ClientAgentPolicy { AllowedUsers = ["alice", "ALICE"] } },
        { nameof(ClientAgentPolicy.AllowedUsers), new ClientAgentPolicy { AllowedUsers = [new string('x', 257)] } },
        { nameof(ClientAgentPolicy.ExtraExcludePatterns), new ClientAgentPolicy { ExtraExcludePatterns = [""] } },
        { nameof(ClientAgentPolicy.QuotaBytesPerUser), new ClientAgentPolicy { QuotaBytesPerUser = 1000 } },
        { nameof(ClientAgentPolicy.QuotaBytesPerUser), new ClientAgentPolicy { QuotaBytesPerUser = 10 * ClientAgentPolicy.MiB, MaxFileBytes = 20 * ClientAgentPolicy.MiB } },
        { nameof(ClientAgentPolicy.GroupQuotaBytes), new ClientAgentPolicy { GroupQuotaBytes = new Dictionary<string, long> { ["developers"] = 1000 } } },
        { nameof(ClientAgentPolicy.GroupQuotaBytes), new ClientAgentPolicy { GroupQuotaBytes = new Dictionary<string, long> { [""] = ClientAgentPolicy.GiB } } },
        { nameof(ClientAgentPolicy.MaxFileBytes), new ClientAgentPolicy { MaxFileBytes = 0 } },
        { nameof(ClientAgentPolicy.MaxFileBytes), new ClientAgentPolicy { MaxFileBytes = 5 * ClientAgentPolicy.GiB } },
        { nameof(ClientAgentPolicy.MaxFilesPerSource), new ClientAgentPolicy { MaxFilesPerSource = 0 } },
        { nameof(ClientAgentPolicy.MaxSourcesPerUser), new ClientAgentPolicy { MaxSourcesPerUser = 101 } },
        { nameof(ClientAgentPolicy.MaxDevicesPerUser), new ClientAgentPolicy { MaxDevicesPerUser = 0 } },
        { nameof(ClientAgentPolicy.SecretScan), new ClientAgentPolicy { SecretScan = "redact" } },
        { nameof(ClientAgentPolicy.EnrollmentCodeMinutes), new ClientAgentPolicy { EnrollmentCodeMinutes = 4 } },
        { nameof(ClientAgentPolicy.InstallerCodeDays), new ClientAgentPolicy { InstallerCodeDays = 31 } },
        { nameof(ClientAgentPolicy.TokenRotationDays), new ClientAgentPolicy { TokenRotationDays = 0 } },
        // StaleDeviceDays 0: the default device-not-seen warning (14 days) would also be reported on its own field.
        { nameof(ClientAgentPolicy.DeviceInactiveDays), new ClientAgentPolicy { DeviceInactiveDays = 6, StaleDeviceDays = 0 } },
        { nameof(ClientAgentPolicy.StaleDeviceDays), new ClientAgentPolicy { DeviceInactiveDays = 30, StaleDeviceDays = 30 } },
        { nameof(ClientAgentPolicy.QuotaWarningPercent), new ClientAgentPolicy { QuotaWarningPercent = 101 } },
        { nameof(ClientAgentPolicy.OffboardingRetentionDays), new ClientAgentPolicy { OffboardingRetentionDays = -1 } },
        { "PersonalIndexing.MaxConcurrentRuns", new ClientAgentPolicy { PersonalIndexing = new() { MaxConcurrentRuns = 0 } } },
        { "PersonalIndexing.CpuLimitPercent", new ClientAgentPolicy { PersonalIndexing = new() { CpuLimitPercent = 5 } } },
        { "PersonalIndexing.DebounceSeconds", new ClientAgentPolicy { PersonalIndexing = new() { DebounceSeconds = 3601 } } },
        { "PersonalIndexing.StorageProvider", new ClientAgentPolicy { PersonalIndexing = new() { StorageProvider = "postgresql" } } },
        { nameof(ClientAgentPolicy.AutoUpdate), new ClientAgentPolicy { AutoUpdate = "always" } },
        { nameof(ClientAgentPolicy.MinimumAgentVersion), new ClientAgentPolicy { MinimumAgentVersion = "one" } },
    };

    [Theory]
    [MemberData(nameof(InvalidPolicies))]
    public void Every_invalid_value_is_reported_on_its_own_field(string field, ClientAgentPolicy policy)
    {
        var errors = ClientAgentPolicyValidation.ValidateFields(policy);
        Assert.Equal([field], errors.Keys);
        Assert.Single(errors[field]);
        // A message is a service message template (translated by the web UI through its Svc_ resource).
        var message = errors[field][0];
        Assert.False(string.IsNullOrWhiteSpace(message));
    }

    [Theory]
    [InlineData(null, null, 100, "default", null)]
    [InlineData(null, """["sales"]""", 100, "default", null)]
    [InlineData(null, """["qa","developers","sales"]""", 30, "group", "developers")]
    // A group quota below the default still wins over the default.
    [InlineData(null, """["interns"]""", 10, "group", "interns")]
    // The own quota comes first, also when it is lower than a group's.
    [InlineData(5L, """["developers"]""", 5, "user", null)]
    public void The_effective_quota_is_the_own_one_else_the_largest_group_quota_else_the_default(long? own, string? groups, long expected, string source, string? group)
    {
        var policy = new ClientAgentPolicy
        {
            QuotaBytesPerUser = 100, GroupQuotaBytes = new Dictionary<string, long> { ["developers"] = 30, ["qa"] = 20, ["interns"] = 10 },
        };
        Assert.Equal(new ClientAgentQuota(expected, source, group), policy.QuotaFor(new ClientStorageUsage { QuotaOverrideBytes = own, Groups = groups }));
    }

    [Fact]
    public void A_user_without_a_storage_record_has_the_default_quota() =>
        Assert.Equal(new ClientAgentQuota(5 * ClientAgentPolicy.GiB, ClientAgentQuotaSources.Default), new ClientAgentPolicy().QuotaFor(null));

    [Fact]
    public void The_messages_name_the_value_and_the_allowed_choices()
    {
        var errors = ClientAgentPolicyValidation.ValidateFields(new ClientAgentPolicy { SecretScan = "redact", AllowedRoles = ["Owner"], MaxDevicesPerUser = 51 });
        Assert.Equal(ServiceMessages.Format(ServiceMessages.AgentPolicyOptionInvalid, "redact", "skip, warn, off"), errors[nameof(ClientAgentPolicy.SecretScan)][0]);
        Assert.Equal(ServiceMessages.Format(ServiceMessages.AgentPolicyRoleInvalid, "Owner"), errors[nameof(ClientAgentPolicy.AllowedRoles)][0]);
        Assert.Equal(ServiceMessages.Format(ServiceMessages.ChatRange, 1, 50), errors[nameof(ClientAgentPolicy.MaxDevicesPerUser)][0]);
    }

    [Fact]
    public void A_restricted_policy_with_every_option_at_its_bounds_is_valid()
    {
        var policy = new ClientAgentPolicy
        {
            Enabled = true, AllowedRoles = ["Administrator", "Maintainer", "Reader"], AllowedGroups = ["CN=Developers,OU=Groups"], AllowedUsers = ["alice", "8f2c1d"],
            QuotaBytesPerUser = ClientAgentPolicyLimits.MaxQuotaBytes, MaxFileBytes = ClientAgentPolicyLimits.MaxFileBytes, MaxFilesPerSource = 1, MaxSourcesPerUser = 100,
            MaxDevicesPerUser = 50, ExtraExcludePatterns = ["*.bak", "secrets/"], SecretScan = ClientAgentSecretScanModes.Off, EnrollmentCodeMinutes = 1440,
            InstallerCodeDays = 30, TokenRotationDays = 90, DeviceInactiveDays = 3650, OffboardingRetentionDays = 0, AdminContentAccess = true,
            PersonalIndexing = new() { MaxConcurrentRuns = 16, CpuLimitPercent = 100, DebounceSeconds = 0, StorageProvider = ClientAgentStorageProviders.Default },
            AutoUpdate = ClientAgentAutoUpdateModes.Auto, MinimumAgentVersion = "1.2.0-beta.1",
        };
        Assert.Empty(ClientAgentPolicyValidation.ValidateFields(policy));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    public void A_missing_or_unreadable_stored_policy_reads_as_the_defaults(string? json)
    {
        Assert.Equal(new ClientAgentPolicy().Enabled, ClientAgentPolicyService.Parse(json).Enabled);
        Assert.Empty(ClientAgentPolicyValidation.ValidateFields(ClientAgentPolicyService.Parse(json)));
    }

    [Fact]
    public void A_stored_policy_of_an_older_version_gets_the_defaults_of_the_fields_it_lacks()
    {
        var policy = ClientAgentPolicyService.Parse("""{"enabled":true,"quotaBytesPerUser":2147483648,"allowedRoles":null,"personalIndexing":null}""");
        Assert.True(policy.Enabled);
        Assert.Equal(2L * ClientAgentPolicy.GiB, policy.QuotaBytesPerUser);
        Assert.Empty(policy.AllowedRoles);
        Assert.Equal(1, policy.PersonalIndexing.MaxConcurrentRuns);
        Assert.Equal(ClientAgentSecretScanModes.Skip, policy.SecretScan);
        Assert.Empty(ClientAgentPolicyValidation.ValidateFields(policy));
    }
}
