// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ModelContextProtocol;

namespace ContextIndex.Mcp;

/// <summary>
/// An expected error of a tool call caused by the request (unknown project, document or entity, no access, invalid or
/// ambiguous arguments). The tool-call filter (<see cref="McpTelemetry.WithContextIndexToolCalls"/>) answers it as a tool
/// result with <c>isError</c> and the message, logs it at Information without a stack trace and counts it in the MCP
/// analytics with <see cref="StatusCode"/>. Unexpected exceptions stay exceptions: the SDK logs them at Error.
/// </summary>
public sealed class McpToolUserException(string message, int statusCode, Exception? innerException = null) : McpException(message, innerException)
{
    public const int Invalid = 400;
    public const int Unauthenticated = 401;
    public const int Forbidden = 403;
    public const int NotFound = 404;
    public const int Conflict = 409;

    /// <summary>The HTTP-like status the MCP analytics record for the call (4xx, like the HTTP API for the same error).</summary>
    public int StatusCode { get; } = statusCode;
}
