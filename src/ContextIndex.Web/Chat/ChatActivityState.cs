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
public sealed class ChatActivityState(AuthenticationStateProvider authentication, ChatAnswerManager answers, ChatOptions options, IServiceScopeFactory scopes,
    ILogger<ChatActivityState> logger) : IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private IDisposable? subscription;
    private bool started;

    /// <summary>The signed-in user (null until started, or without a user).</summary>
    public string? UserId { get; private set; }

    /// <summary>Conversations whose last answer the user has not seen.</summary>
    public int UnseenCount { get; private set; }

    /// <summary>Raised when <see cref="UnseenCount"/> changed (off the circuit's dispatcher; use InvokeAsync).</summary>
    public event Action? Changed;

    /// <summary>Every activity event of the user (off the circuit's dispatcher; use InvokeAsync).</summary>
    public event Func<ChatActivityEvent, Task>? Received;

    /// <summary>Subscribes once per circuit (later calls return at once). Failures leave the badge off.</summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (started || !options.Allowed) return;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (started) return;
            started = true;
            var user = (await authentication.GetAuthenticationStateAsync()).User;
            if (user.Identity?.IsAuthenticated != true) return;
            UserId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
            if (UserId is null) return;
            subscription = answers.SubscribeUser(UserId, OnEventAsync);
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
        if (UserId is not { } id) return;
        try
        {
            var count = await CircuitWork.RunAsync(async ct =>
            {
                await using var scope = scopes.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<IChatDb>().ChatConversations.UnseenBy(id).CountAsync(ct);
            }, cancellationToken);
            if (count == UnseenCount) return;
            UnseenCount = count;
            Changed?.Invoke();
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

    public void Dispose()
    {
        subscription?.Dispose();
        gate.Dispose();
    }
}
