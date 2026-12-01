// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
    private CancellationToken navigationToken;
    private Task<bool>? navigationAnswer;

    internal Task<bool> AskToLeaveAsync(CancellationToken token, string title, string message, string leave, string stay)
    {
        // Several independent settings forms can have drafts during the same navigation.
        if (this.navigationAnswer is null || this.navigationToken != token)
        {
            this.navigationToken = token;
            this.navigationAnswer = this.AskAsync(title, message, leave, stay);
        }
        return this.navigationAnswer;
    }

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
