// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContextIndex.Core.ClientAgents;

/// <summary>
/// Source-generated JSON metadata of the agent protocol (camelCase, web defaults, nulls omitted), so the trimmed agent executable and the
/// server serialize the bodies the same way without reflection.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AgentEnrollRequest))]
[JsonSerializable(typeof(AgentEnrollResponse))]
[JsonSerializable(typeof(AgentConnectStartRequest))]
[JsonSerializable(typeof(AgentConnectStartResponse))]
[JsonSerializable(typeof(AgentConnectPollRequest))]
[JsonSerializable(typeof(AgentConnectPollResponse))]
[JsonSerializable(typeof(AgentHelloRequest))]
[JsonSerializable(typeof(AgentHelloResponse))]
[JsonSerializable(typeof(AgentTokenConfirmRequest))]
[JsonSerializable(typeof(ClientSyncRules))]
[JsonSerializable(typeof(FileSelectionSettings))]
[JsonSerializable(typeof(CreateClientSourceRequest))]
[JsonSerializable(typeof(ClientSourceInfo))]
[JsonSerializable(typeof(IReadOnlyList<ClientSourceInfo>))]
[JsonSerializable(typeof(ClientSourceStatus))]
[JsonSerializable(typeof(OpenClientSyncSessionRequest))]
[JsonSerializable(typeof(ClientSyncSessionInfo))]
[JsonSerializable(typeof(ClientManifestEntry))]
[JsonSerializable(typeof(ClientChangeEntry))]
[JsonSerializable(typeof(ClientManifestResult))]
[JsonSerializable(typeof(ClientPackResult))]
[JsonSerializable(typeof(StartClientUploadRequest))]
[JsonSerializable(typeof(ClientUploadInfo))]
[JsonSerializable(typeof(ClientCommitResult))]
[JsonSerializable(typeof(ClientCommitMissing))]
public sealed partial class ClientAgentJsonContext : JsonSerializerContext;
