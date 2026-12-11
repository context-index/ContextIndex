// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;

namespace ContextIndex.Core.Extensions;

/// <summary>Who made a measured call: the kind (<see cref="TokenClientKinds"/>), the credential's id and the MCP client's name.</summary>
/// <param name="Id">The API key id, OAuth client id or MCP client name; null for the UI, chat and anonymous callers.</param>
/// <param name="Name">The MCP client's self-reported name (an untrusted label), or null.</param>
public sealed record TokenUsageClient(string Kind, string? Id = null, string? Name = null);

/// <summary>
/// The caller of the current asynchronous flow for the token analytics. Entry points set it (the HTTP pipeline for the API and the MCP
/// endpoint, the MCP tool-call filter for every transport); the resolver runs only when a call is measured, so requests that return no
/// context cost nothing. Flows without an entry point (the web UI, chat answers) are attributed by their channel.
/// </summary>
public static class TokenUsageClientContext
{
    private static readonly AsyncLocal<Func<TokenUsageClient?>?> Current = new();

    /// <summary>Sets the caller until the returned scope is disposed (an inner scope overrides an outer one).</summary>
    public static IDisposable Begin(Func<TokenUsageClient?> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        var previous = Current.Value;
        Current.Value = resolve;
        return new Scope(previous);
    }

    /// <summary>The caller of the current flow, or null when no entry point set one.</summary>
    public static TokenUsageClient? Resolve()
    {
        try { return Current.Value?.Invoke(); }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException) { return null; }
    }

    /// <summary>The caller of a call: the ambient caller, else by channel (chat answers, the UI, local callers).</summary>
    public static TokenUsageClient For(string channel, string? userId) => Resolve() ?? channel switch
    {
        "chat" => new TokenUsageClient(TokenClientKinds.Chat),
        "ui" => new TokenUsageClient(TokenClientKinds.Ui),
        _ when userId is null => new TokenUsageClient(TokenClientKinds.Anonymous),
        _ when userId == "local" => new TokenUsageClient(TokenClientKinds.Local),
        _ => new TokenUsageClient(TokenClientKinds.Session),
    };

    private sealed class Scope(Func<TokenUsageClient?>? previous) : IDisposable
    {
        private bool disposed;

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Current.Value = previous;
        }
    }
}
