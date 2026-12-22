// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Agent.Protocol;
using ContextIndex.Agent.Security;
using ContextIndex.Agent.State;

namespace ContextIndex.Agent;

/// <summary>Keys of the enrollment facts in the state database.</summary>
public static class AgentMeta
{
    /// <summary>The server the device token belongs to; the token is never sent anywhere else.</summary>
    public const string Server = "server";
    public const string DeviceId = "device-id";
    public const string DeviceName = "device-name";
    public const string AccountName = "account-name";
    public const string EnrolledAt = "enrolled-at";
    /// <summary>The last handshake answer (without a rotated token), for <c>status</c> while the server is unreachable.</summary>
    public const string LastHello = "last-hello";
    public const string LastHelloAt = "last-hello-at";
    /// <summary>The background start was reported to the server once (meter <c>agent.autostart.installed</c>).</summary>
    public const string AutostartReported = "autostart-reported";
    /// <summary>Since when the server has not answered (unreachable or busy); removed by the next answer.</summary>
    public const string OfflineSince = "offline-since";
    /// <summary>When the running agent tries the server again after a failure (only while it waits).</summary>
    public const string NextAttemptAt = "next-attempt-at";
    /// <summary>Prefix of one entry per AI tool that <c>tools setup</c> set up (meter <c>agent.ai-tool.&lt;tool&gt;</c>): <c>pending</c> until a
    /// handshake reported it, then <c>reported</c>.</summary>
    public const string AiTool = "ai-tool:";
    /// <summary>The tray icon showed the status of this device (meter <c>agent.tray.shown</c>): <c>pending</c> until a handshake reported it, then
    /// <c>reported</c>.</summary>
    public const string TrayShown = "tray-shown";
}

/// <summary>What a command works with: the paths, the effective settings, the state database, the token store and the log.</summary>
public sealed class AgentWorkspace : IDisposable
{
    private AgentStateDb? state;

    public AgentWorkspace(AgentPaths paths, EffectiveAgentSettings settings, IDeviceTokenStore tokens, AgentLog log)
    {
        Paths = paths;
        Settings = settings;
        Tokens = tokens;
        Log = log;
    }

    public AgentPaths Paths { get; }
    public EffectiveAgentSettings Settings { get; }
    public IDeviceTokenStore Tokens { get; }
    public AgentLog Log { get; }

    /// <summary>The state database (opened on first use).</summary>
    public AgentStateDb State => state ??= AgentStateDb.Open(Paths.StateDatabase);

    /// <summary>Whether a state database exists (without creating one).</summary>
    public bool HasState => state is not null || File.Exists(Paths.StateDatabase);

    /// <summary>The server this computer is enrolled with, or null.</summary>
    public Uri? EnrolledServer => HasState && State.GetMeta(AgentMeta.Server) is { } server ? new Uri(server) : null;

    /// <summary>The device name sent to the server: the setting, else the enrolled name, else the computer name.</summary>
    public string DeviceName
    {
        get
        {
            var name = Settings.Settings.DeviceName ?? (HasState ? State.GetMeta(AgentMeta.DeviceName) : null) ?? Environment.MachineName;
            return name.Length > 64 ? name[..64] : name;
        }
    }

    /// <summary>A protocol client for the enrolled server with the stored token; fails when this computer is not enrolled.</summary>
    public AgentApiClient CreateClient()
    {
        var server = EnrolledServer ?? throw new AgentException("This computer is not enrolled: run 'contextindex-agent enroll <server> --code <code>'.");
        var token = Tokens.Read() ?? throw new AgentException("The device token is missing: enroll again ('contextindex-agent enroll <server> --code <code>').");
        return new AgentApiClient(server, token, Settings.Settings);
    }

    /// <summary>Closes the state database; the next use of <see cref="State"/> opens it again.</summary>
    public void Dispose()
    {
        state?.Dispose();
        state = null;
    }
}
