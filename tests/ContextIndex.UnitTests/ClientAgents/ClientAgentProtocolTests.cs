// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;

namespace ContextIndex.UnitTests.ClientAgents;

/// <summary>The wire format of the client agent protocol: short manifest names, lower-case enum values, camelCase bodies.</summary>
public sealed class ClientAgentProtocolTests
{
    private static ClientAgentJsonContext Json => ClientAgentJsonContext.Default;

    [Fact]
    public void Manifest_lines_use_the_short_names()
    {
        var entry = new ClientManifestEntry("src/app.cs", new string('a', 64), 1234, 1765360000000);
        var json = JsonSerializer.Serialize(entry, Json.ClientManifestEntry);
        Assert.Equal($"{{\"p\":\"src/app.cs\",\"h\":\"{new string('a', 64)}\",\"s\":1234,\"m\":1765360000000}}", json);
        Assert.Equal(entry, JsonSerializer.Deserialize(json, Json.ClientManifestEntry));
    }

    [Fact]
    public void Change_lines_use_lower_case_operations_and_omit_absent_fields()
    {
        var rename = new ClientChangeEntry(ClientChangeOperation.Rename, "docs/new.md") { From = "docs/old.md", Hash = new string('b', 64), Size = 5, Modified = 7 };
        var json = JsonSerializer.Serialize(rename, Json.ClientChangeEntry);
        Assert.Equal($"{{\"op\":\"rename\",\"p\":\"docs/new.md\",\"h\":\"{new string('b', 64)}\",\"s\":5,\"m\":7,\"from\":\"docs/old.md\"}}", json);
        Assert.Equal(rename, JsonSerializer.Deserialize(json, Json.ClientChangeEntry));

        var delete = JsonSerializer.Deserialize("{\"op\":\"delete\",\"p\":\"gone.md\"}", Json.ClientChangeEntry)!;
        Assert.Equal(ClientChangeOperation.Delete, delete.Operation);
        Assert.Null(delete.Hash);
        Assert.Equal("{\"op\":\"delete\",\"p\":\"gone.md\"}", JsonSerializer.Serialize(delete, Json.ClientChangeEntry));
    }

    [Fact]
    public void Session_requests_use_lower_case_modes()
    {
        var json = JsonSerializer.Serialize(new OpenClientSyncSessionRequest(3, ClientSyncMode.Delta), Json.OpenClientSyncSessionRequest);
        Assert.Equal("{\"baseGeneration\":3,\"mode\":\"delta\"}", json);
    }

    [Fact]
    public void Hello_response_round_trips_with_the_selection_rules()
    {
        var hello = new AgentHelloResponse
        {
            DeviceId = Guid.NewGuid(),
            AccountName = "Jane",
            ServerTime = new DateTimeOffset(2026, 12, 10, 9, 41, 0, TimeSpan.Zero),
            Rules = new ClientSyncRules { Selection = FileSelectionSettings.From(new SystemSettings()), ExtraExcludePatterns = ["*.bak"], SecretScan = SecretScanModes.Warn },
            Limits = new ClientSyncLimits { MaxFileBytes = 50L * 1024 * 1024, MaxFilesPerSource = 200_000, MaxSourcesPerUser = 10 },
            Quota = new ClientQuota(1, 5L * 1024 * 1024 * 1024),
            Sources = [new ClientSourceInfo { SourceId = Guid.NewGuid(), ProjectId = "u-abcdefghij", DisplayName = "shop", RootId = Guid.NewGuid(), Generation = 4, Kind = SourceKind.Code }],
            RotateToken = new AgentTokenRotation("rotated", new DateTimeOffset(2026, 12, 11, 9, 41, 0, TimeSpan.Zero)),
        };
        var json = JsonSerializer.Serialize(hello, Json.AgentHelloResponse);
        Assert.Contains("\"accountName\":\"Jane\"", json, StringComparison.Ordinal);
        Assert.Contains("\"secretScan\":\"warn\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("minimumAgentVersion", json, StringComparison.Ordinal);
        var back = JsonSerializer.Deserialize(json, Json.AgentHelloResponse)!;
        Assert.Equal(hello.DeviceId, back.DeviceId);
        Assert.Equal(hello.Rules.Selection.CodeExtensions, back.Rules.Selection.CodeExtensions);
        Assert.Equal(hello.Rules.Selection.GlobalExcludePatterns, back.Rules.Selection.GlobalExcludePatterns);
        Assert.Equal(hello.Rules.Selection.AttachmentExtensions, back.Rules.Selection.AttachmentExtensions);
        Assert.Equal(["*.bak"], back.Rules.ExtraExcludePatterns);
        Assert.Equal(SourceKind.Code, Assert.Single(back.Sources).Kind);
        Assert.Equal(hello.Limits, back.Limits);
        Assert.Equal(hello.RotateToken, back.RotateToken);
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", true)]
    [InlineData("0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef", false)]
    [InlineData("0123456789abcdef", false)]
    [InlineData("g123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", false)]
    [InlineData(null, false)]
    public void Content_hashes_are_lower_case_sha256_hex(string? hash, bool valid) =>
        Assert.Equal(valid, ClientAgentProtocol.IsContentHash(hash));

    [Fact]
    public void Device_token_shape_is_recognised()
    {
        Assert.True(ClientAgentProtocol.LooksLikeDeviceToken(ClientAgentProtocol.DeviceTokenPrefix + new string('x', 43)));
        Assert.False(ClientAgentProtocol.LooksLikeDeviceToken("cix_" + new string('x', 43)));
        Assert.False(ClientAgentProtocol.LooksLikeDeviceToken(ClientAgentProtocol.DeviceTokenPrefix + "x"));
        Assert.False(ClientAgentProtocol.LooksLikeDeviceToken(null));
        Assert.True(SecretScanModes.IsValid("skip"));
        Assert.False(SecretScanModes.IsValid("redact"));
    }
}
