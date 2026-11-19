using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.UI;

/// <summary>A confirmation request shown by <see cref="ConfirmHost"/>.</summary>
public sealed record ConfirmRequest
{
    public required string Title { get; init; }
    public required string Message { get; init; }
    public required string ConfirmText { get; init; }
    public string? CancelText { get; init; }
    /// <summary>Destructive or security-sensitive operation (danger button, alertdialog).</summary>
    public bool Destructive { get; init; } = true;
    public string? Icon { get; init; }
    /// <summary>Extra content (e.g. what will be removed, which hash is approved).</summary>
    public RenderFragment? Details { get; init; }
}

/// <summary>
/// Confirmation dialogs for destructive or internal operations (per circuit):
/// <c>if (await Confirm.AskAsync(...))</c>.
/// </summary>
public sealed class ConfirmService
{
    private TaskCompletionSource<bool>? pending;

    internal ConfirmRequest? Current { get; private set; }

    internal event Action? Changed;

    public Task<bool> AskAsync(ConfirmRequest request)
    {
        pending?.TrySetResult(false);
        pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Current = request;
        Changed?.Invoke();
        return pending.Task;
    }

    public Task<bool> AskAsync(string title, string message, string confirmText, string? cancelText = null, bool destructive = true) =>
        AskAsync(new ConfirmRequest { Title = title, Message = message, ConfirmText = confirmText, CancelText = cancelText, Destructive = destructive });

    internal void Complete(bool result)
    {
        var completion = pending;
        pending = null;
        Current = null;
        Changed?.Invoke();
        completion?.TrySetResult(result);
    }
}
