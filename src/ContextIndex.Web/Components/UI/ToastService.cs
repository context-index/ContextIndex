// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.UI;

/// <summary>A notification shown by <see cref="ToastHost"/>.</summary>
/// <param name="LinkText">An optional link after the message (where to go next, e.g. the plugin's row to approve it).</param>
/// <param name="LinkHref">The link's address (same-site paths only).</param>
public sealed record Toast(long Id, string Message, ToastLevel Level, string? LinkText = null, string? LinkHref = null);

/// <summary>
/// Notifications (per circuit). Messages are announced in a polite live region; errors in
/// an assertive one. Success messages are only raised after the operation completed.
/// </summary>
public sealed class ToastService
{
    private readonly List<Toast> items = [];
    private readonly Lock gate = new();
    private long next;

    public event Action? Changed;

    public IReadOnlyList<Toast> Items
    {
        get
        {
            lock (gate) return items.ToList();
        }
    }

    public void Add(string message, ToastLevel level = ToastLevel.Info) => Add(message, level, null, null);

    /// <summary>A notification with a link to where the user goes next (a same-site path; other addresses are dropped).</summary>
    public void Add(string message, ToastLevel level, string? linkText, string? linkHref)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        if (linkHref is not null && !(linkHref.StartsWith('/') && !linkHref.StartsWith("//", StringComparison.Ordinal))) linkHref = null;
        lock (gate)
        {
            items.Add(new Toast(++next, message, level, linkHref is null ? null : linkText, linkHref));
            if (items.Count > 5) items.RemoveAt(0);
        }
        Changed?.Invoke();
    }

    public void Success(string message) => Add(message, ToastLevel.Success);
    public void Info(string message) => Add(message, ToastLevel.Info);
    public void Warning(string message) => Add(message, ToastLevel.Warning);
    public void Error(string message) => Add(message, ToastLevel.Error);

    public void Dismiss(long id)
    {
        lock (gate) items.RemoveAll(t => t.Id == id);
        Changed?.Invoke();
    }
}
