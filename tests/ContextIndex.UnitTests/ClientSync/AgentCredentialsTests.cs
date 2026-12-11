// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.ClientAgents;
using ContextIndex.Modules.ClientSync;

namespace ContextIndex.UnitTests.ClientSync;

/// <summary>Enrollment codes and device tokens of the client agent: their format, the forgiving input and the stored hashes; and who may use the agent.</summary>
public sealed class AgentCredentialsTests
{
    [Fact]
    public void A_code_has_twelve_crockford_characters_in_three_groups_and_is_random()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => EnrollmentCodes.Generate()).ToList();
        Assert.All(codes, code =>
        {
            Assert.Matches("^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$", code);
            Assert.Equal(code.Replace("-", ""), EnrollmentCodes.Normalize(code));
        });
        Assert.Equal(codes.Count, codes.Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [InlineData("abcd-efgh-jkmn", "ABCDEFGHJKMN")]
    [InlineData(" ABCD EFGH JKMN ", "ABCDEFGHJKMN")]
    [InlineData("0O1I-L234-5678", "001112345678")]
    [InlineData("abcdefghjkmn", "ABCDEFGHJKMN")]
    public void Input_is_forgiving(string input, string expected) => Assert.Equal(expected, EnrollmentCodes.Normalize(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ABCD-EFGH-JKM")]
    [InlineData("ABCD-EFGH-JKMNP")]
    [InlineData("ABCD-EFGH-JKMU")]
    [InlineData("ABCD_EFGH_JKMN")]
    [InlineData("cid_ABCDEFGHJKMN")]
    public void A_malformed_code_is_refused(string? input) => Assert.Null(EnrollmentCodes.Normalize(input));

    [Fact]
    public void Only_the_hash_of_the_normalized_code_is_compared()
    {
        var hash = EnrollmentCodes.Hash(EnrollmentCodes.Normalize("abcd-efgh-jkmn")!);
        Assert.Equal(hash, EnrollmentCodes.Hash(EnrollmentCodes.Normalize("ABCDEFGHJKMN")!));
        Assert.Matches("^[0-9a-f]{64}$", hash);
        Assert.DoesNotContain("ABCD", hash, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_device_token_is_cid_with_32_random_bytes_and_is_stored_as_prefix_and_hash()
    {
        var token = DeviceTokens.Generate();
        Assert.StartsWith(ClientAgentProtocol.DeviceTokenPrefix, token, StringComparison.Ordinal);
        Assert.Matches("^cid_[A-Za-z0-9_-]{43}$", token);
        Assert.True(ClientAgentProtocol.LooksLikeDeviceToken(token));
        Assert.Equal(token[..ClientAgentProtocol.DeviceTokenLookupLength], DeviceTokens.Prefix(token));
        var hash = DeviceTokens.Hash(token);
        Assert.Matches("^[0-9a-f]{64}$", hash);
        Assert.True(DeviceTokens.Matches(hash, DeviceTokens.Hash(token)));
        Assert.False(DeviceTokens.Matches(hash, DeviceTokens.Hash(DeviceTokens.Generate())));
        Assert.False(DeviceTokens.Matches(hash, hash[..10]));
        Assert.NotEqual(token, DeviceTokens.Generate());
    }

    [Theory]
    [InlineData("win-x64", ClientAgentUsage.PlatformWindows)]
    [InlineData("WIN-ARM64", ClientAgentUsage.PlatformWindows)]
    [InlineData("osx-arm64", ClientAgentUsage.PlatformMacOs)]
    [InlineData("linux-musl-x64", ClientAgentUsage.PlatformLinux)]
    [InlineData("freebsd-x64", null)]
    [InlineData(null, null)]
    public void The_platform_meter_follows_the_runtime_identifier(string? rid, string? meter) => Assert.Equal(meter, ClientAgentUsage.Platform(rid));

    private static readonly AgentUser Alice = new("u-alice", "alice", "Alice", true, ["Reader"]);

    [Fact]
    public void Without_allowed_roles_groups_or_users_every_user_may_use_the_agent() =>
        Assert.True(ClientAgentAccess.IsAllowed(new ClientAgentPolicy { Enabled = true }, Alice, []));

    [Theory]
    [InlineData(new[] { "Reader" }, new string[0], new string[0], true)]
    [InlineData(new[] { "Maintainer" }, new string[0], new string[0], false)]
    [InlineData(new string[0], new string[0], new[] { "ALICE" }, true)]
    [InlineData(new string[0], new string[0], new[] { "u-alice" }, true)]
    [InlineData(new string[0], new string[0], new[] { "bob" }, false)]
    [InlineData(new string[0], new[] { "devs" }, new string[0], true)]
    [InlineData(new string[0], new[] { "ops" }, new string[0], false)]
    public void Allowed_roles_users_and_groups_are_checked(string[] roles, string[] groups, string[] users, bool allowed)
    {
        var policy = new ClientAgentPolicy { Enabled = true, AllowedRoles = roles, AllowedGroups = groups, AllowedUsers = users };
        Assert.Equal(allowed, ClientAgentAccess.IsAllowed(policy, Alice, ["devs"]));
    }

    [Fact]
    public void Unknown_groups_of_a_device_request_are_accepted_when_the_policy_allows_groups()
    {
        Assert.True(ClientAgentAccess.IsAllowed(new ClientAgentPolicy { Enabled = true, AllowedGroups = ["ops"] }, Alice, null));
        // Without groups in the policy, unknown groups change nothing.
        Assert.False(ClientAgentAccess.IsAllowed(new ClientAgentPolicy { Enabled = true, AllowedRoles = ["Maintainer"] }, Alice, null));
    }

    [Fact]
    public void The_agent_is_refused_outside_central_mode_and_while_the_policy_is_off()
    {
        var local = Assert.Throws<ClientAgentException>(() => ClientAgentAccess.EnsureAvailable(new ClientAgentDeployment(false), new ClientAgentPolicy { Enabled = true }));
        Assert.Equal((403, ClientAgentErrorCodes.PolicyDisabled), (local.Status, local.Code));
        var off = Assert.Throws<ClientAgentException>(() => ClientAgentAccess.EnsureAvailable(new ClientAgentDeployment(true), new ClientAgentPolicy()));
        Assert.Equal((403, ClientAgentErrorCodes.PolicyDisabled), (off.Status, off.Code));
        ClientAgentAccess.EnsureAvailable(new ClientAgentDeployment(true), new ClientAgentPolicy { Enabled = true });
    }
}
