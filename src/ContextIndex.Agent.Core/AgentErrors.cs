// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Agent;

/// <summary>The exit codes of <c>contextindex-agent</c>; the same values as those of the <c>contextindex</c> tool.</summary>
public static class AgentExitCodes
{
    public const int Success = 0;
    /// <summary>The command ran but its outcome is negative (a folder could not be synced completely, not enrolled for <c>status</c>).</summary>
    public const int Negative = 1;
    /// <summary>The command could not run: wrong usage, validation, not found, conflict.</summary>
    public const int Failed = 2;
    /// <summary>The server could not be reached or did not answer in time (also 429/5xx after the retries).</summary>
    public const int Unreachable = 3;
    /// <summary>The server refused the device (401: revoked, unknown or expired token, disabled owner) or the action (403).</summary>
    public const int Forbidden = 4;
}

/// <summary>An error that ends a command with an <c>error:</c> line and an exit code.</summary>
public class AgentException(string message, int exitCode = AgentExitCodes.Failed, Exception? inner = null) : Exception(message, inner)
{
    public int ExitCode { get; } = exitCode;
}
