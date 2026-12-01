// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.Chat;

/// <summary>Persisted chat settings (cached).</summary>
public interface IChatSettingsStore
{
    Task<ChatSettings> GetAsync(CancellationToken cancellationToken = default);
    /// <summary>Validates, stores and audits the settings.</summary>
    Task SaveAsync(ChatSettings settings, string actor, string? actorId, CancellationToken cancellationToken = default);
    /// <summary>
    /// Changes the stored settings atomically (one write at a time, also against <see cref="SaveAsync"/>): <paramref name="change"/> gets the
    /// settings as stored now; its result is validated, stored and audited. Returns the settings before and after.
    /// </summary>
    Task<(ChatSettings Previous, ChatSettings Saved)> UpdateAsync(Func<ChatSettings, ChatSettings> change, string actor, string? actorId,
        CancellationToken cancellationToken = default);
}

/// <summary>Names of the encrypted chat secrets.</summary>
public static class ChatSecrets
{
    /// <summary>Optional Hugging Face access token for gated repositories (sent only to huggingface.co).</summary>
    public const string HuggingFaceToken = "huggingface-token";
    /// <summary>Optional API key of the OpenAI-compatible endpoint.</summary>
    public const string OpenAiApiKey = "openai-api-key";
}

/// <summary>Secrets of the chat module, encrypted at rest with ASP.NET Core Data Protection; they are never returned to clients or put into prompts.</summary>
public interface IChatSecretStore
{
    Task<string?> GetAsync(string name, CancellationToken cancellationToken = default);
    Task<bool> HasAsync(string name, CancellationToken cancellationToken = default);
    /// <summary>Stores (or with null removes) a secret; audited without the value.</summary>
    Task SetAsync(string name, string? value, string actor, string? actorId, CancellationToken cancellationToken = default);
}

/// <summary>Running generations per conversation (one at a time), so that "stop" works from any request of the owner.</summary>
public sealed class ChatGenerationRegistry
{
    private readonly ConcurrentDictionary<Guid, (string UserId, CancellationTokenSource Cancellation)> running = new();

    /// <exception cref="InvalidOperationException">A generation is already running in the conversation.</exception>
    public CancellationTokenSource Begin(Guid conversationId, string userId, CancellationToken cancellationToken)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (!running.TryAdd(conversationId, (userId, cts)))
        {
            cts.Dispose();
            throw new InvalidOperationException(ServiceMessages.ChatGenerationRunning);
        }
        return cts;
    }

    public void End(Guid conversationId, CancellationTokenSource cts)
    {
        if (running.TryGetValue(conversationId, out var entry) && ReferenceEquals(entry.Cancellation, cts))
            running.TryRemove(conversationId, out _);
        cts.Dispose();
    }

    public bool IsRunning(Guid conversationId) => running.ContainsKey(conversationId);

    /// <summary>Stops the conversation's generation when it belongs to <paramref name="userId"/>.</summary>
    public bool Stop(Guid conversationId, string userId)
    {
        if (!running.TryGetValue(conversationId, out var entry) || !string.Equals(entry.UserId, userId, StringComparison.Ordinal)) return false;
        try { entry.Cancellation.Cancel(); }
        catch (ObjectDisposedException) { return false; }
        return true;
    }

    public int Count => running.Count;
}
