// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Claims;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Web.Chat;

/// <summary>
/// The signed-in user's chat activity for the current circuit: one subscription to the background answers' events of this user
/// (<see cref="ChatAnswerManager.SubscribeUser"/>) for the chat page's conversation list, and the number of conversations with an unseen
/// answer for the badge of the navigation (one COUNT query when an answer finishes or a conversation is opened - no polling).
/// </summary>
/// <remarks>
/// Dispose-safe like <see cref="ReleaseNotes.WhatsNewState"/>: a start that runs while or after the circuit ends returns quietly (no
/// <see cref="ObjectDisposedException"/> into the layout's render) and never leaves a subscription behind on the process-wide answer manager.
/// </remarks>
public sealed class ChatActivityState(AuthenticationStateProvider authentication, ChatAnswerManager answers, ChatOptions options, IServiceScopeFactory scopes,
    ILogger<ChatActivityState> logger) : IDisposable
{
    // Never disposed: it allocates no wait handle, and a start still running when the circuit ends releases it afterwards.
    private readonly SemaphoreSlim gate = new(1, 1);
    // Cancelled when the circuit ends (never disposed: calls still running link to it).
    private readonly CancellationTokenSource lifetime = new();
    private IDisposable? subscription;
    private bool started;
    private bool watchingAuthentication;
    private int disposed;

    private bool Disposed => Volatile.Read(ref disposed) != 0;

    /// <summary>The signed-in user (null until started, or without a user).</summary>
    public string? UserId { get; private set; }

    /// <summary>Conversations whose last answer the user has not seen.</summary>
    public int UnseenCount { get; private set; }

    /// <summary>Raised when <see cref="UnseenCount"/> changed (off the circuit's dispatcher; use InvokeAsync).</summary>
    public event Action? Changed;

    /// <summary>Every activity event of the user (off the circuit's dispatcher; use InvokeAsync).</summary>
    public event Func<ChatActivityEvent, Task>? Received;

    /// <summary>Subscribes once per circuit (later calls return at once). Failures leave the badge off; so does the end of the circuit.</summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (started || !options.Allowed || Disposed) return;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        try
        {
            await gate.WaitAsync(linked.Token);
        }
        catch (OperationCanceledException) when (Disposed)
        {
            return;
        }
        try
        {
            if (started || Disposed) return;
            started = true;
            if (!watchingAuthentication)
            {
                // A circuit signed out by the revalidating provider must stop receiving this user's events.
                authentication.AuthenticationStateChanged += OnAuthenticationStateChanged;
                watchingAuthentication = true;
            }
            var user = (await authentication.GetAuthenticationStateAsync()).User;
            if (user.Identity?.IsAuthenticated != true || Disposed) return;
            UserId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
            if (UserId is null) return;
            Interlocked.Exchange(ref subscription, answers.SubscribeUser(UserId, OnEventAsync));
            // Disposed meanwhile (on another thread): the subscription must not outlive the circuit.
            if (Disposed) Interlocked.Exchange(ref subscription, null)?.Dispose();
        }
        finally
        {
            gate.Release();
        }
        await RefreshUnseenAsync(cancellationToken);
    }

    /// <summary>Counts the unseen answers again (after the page marked a conversation as seen).</summary>
    public async Task RefreshUnseenAsync(CancellationToken cancellationToken)
    {
        if (UserId is not { } id || Disposed) return;
        try
        {
            var count = await CircuitWork.RunAsync(async ct =>
            {
                await using var scope = scopes.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<IChatDb>().ChatConversations.UnseenBy(id).CountAsync(ct);
            }, cancellationToken);
            if (count == UnseenCount || Disposed) return;
            UnseenCount = count;
            Changed?.Invoke();
        }
        catch (ObjectDisposedException)
        {
            // The host stopped and disposed its services while this circuit lives on until its teardown; its loggers are disposed too.
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Counting the unseen chat answers failed");
        }
    }

    private async Task OnEventAsync(ChatActivityEvent item)
    {
        if (item.Kind is ChatActivityKinds.Finished or ChatActivityKinds.Seen) await RefreshUnseenAsync(CancellationToken.None);
        if (Received is not { } received) return;
        foreach (var handler in received.GetInvocationList().Cast<Func<ChatActivityEvent, Task>>())
        {
            try { await handler(item); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "A chat activity handler failed"); }
        }
    }

    private void OnAuthenticationStateChanged(Task<AuthenticationState> state) => _ = ResetForChangedUserAsync(state);

    /// <summary>Another user (or none) on this circuit: drops the subscription and the badge; the next <see cref="StartAsync"/> starts over.</summary>
    private async Task ResetForChangedUserAsync(Task<AuthenticationState> state)
    {
        try
        {
            var user = (await state).User;
            var id = user.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub") : null;
            if (id == UserId || Disposed) return;
            await gate.WaitAsync(lifetime.Token);
            try
            {
                Interlocked.Exchange(ref subscription, null)?.Dispose();
                UserId = null;
                started = false;
            }
            finally
            {
                gate.Release();
            }
            if (UnseenCount == 0) return;
            UnseenCount = 0;
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!Disposed) logger.LogDebug(ex, "Resetting the chat activity after an authentication change failed");
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        if (watchingAuthentication) authentication.AuthenticationStateChanged -= OnAuthenticationStateChanged;
        Interlocked.Exchange(ref subscription, null)?.Dispose();
        lifetime.Cancel();
    }
}
