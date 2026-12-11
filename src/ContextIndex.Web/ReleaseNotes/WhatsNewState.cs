// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Claims;
using ContextIndex.Infrastructure.ReleaseNotes;
using ContextIndex.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Authorization;

namespace ContextIndex.Web.ReleaseNotes;

/// <summary>
/// The signed-in user's "What's new" state for the current circuit: whether the installed version is newer than the release notes the
/// user last opened (a dot on the user menu and a "New" mark in the navigation), and whether the one-time update notice is shown.
/// Loaded once per circuit (one row of the management database), written when the page is opened or the notice dismissed.
/// </summary>
/// <remarks>
/// Dispose-safe: the circuit can end (its scope disposes this state) while a load or a write is still running, and a circuit can outlive its
/// host, whose services are then disposed (Components/UI/RenderServices.cs). Disposing stops the waiting at once; a call that is running or
/// comes afterwards returns quietly instead of throwing <see cref="ObjectDisposedException"/> into the layout's render (the gate is never
/// disposed under a holder: it allocates no wait handle, so it needs no disposal).
/// </remarks>
public sealed class WhatsNewState(AuthenticationStateProvider authentication, IServiceScopeFactory scopes, ReleaseNotesCatalog catalog, ILogger<WhatsNewState> logger)
    : IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    // Cancelled when the circuit ends (never disposed: calls still running link to it).
    private readonly CancellationTokenSource lifetime = new();
    private string? userId;
    private bool loaded;
    private bool watchingAuthentication;
    private volatile bool disposed;

    /// <summary>Raised when <see cref="HasUnseen"/> or <see cref="ShowNotice"/> changed.</summary>
    public event Action? Changed;

    public bool HasUnseen { get; private set; }

    public bool ShowNotice { get; private set; }

    /// <summary>
    /// The version whose release notes the user had read last when this circuit loaded the state, while the installed version is newer
    /// (null otherwise). Kept for the circuit after the notes are opened, so the release notes page keeps marking the versions that are
    /// new to the user (<see cref="ReleaseNotesCatalog.IsNewSince"/>); the next circuit starts from the stored, now current, version.
    /// </summary>
    public string? NewSince { get; private set; }

    /// <summary>The installed version as shown ("0.9.0-beta.1", "0.9.0-dev+0123456789ab").</summary>
    public string InstalledVersion => catalog.Installed.Version;

    /// <summary>
    /// Reads the user's state (once per circuit; later calls return at once). Failures leave the indicator off; so does the end of the
    /// circuit or of the host meanwhile (no exception).
    /// </summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (loaded || disposed) return;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        if (!await EnterAsync(linked.Token)) return;
        try
        {
            if (loaded || disposed) return;
            if (!watchingAuthentication)
            {
                // A circuit signed out by the revalidating provider must not keep the previous user's id.
                authentication.AuthenticationStateChanged += OnAuthenticationStateChanged;
                watchingAuthentication = true;
            }
            userId = await UserIdAsync();
            if (userId is null)
            {
                loaded = true;
                return;
            }
            var id = userId;
            var (evaluation, seenVersion) = await CircuitWork.RunAsync(async ct =>
            {
                await using var scope = scopes.CreateAsyncScope();
                var store = scope.ServiceProvider.GetRequiredService<IReleaseNotesSeenStore>();
                var seen = await store.GetAsync(id, ct);
                var result = catalog.Evaluate(seen);
                if (result.RecordBaseline) await store.MarkSeenAsync(id, catalog.InstalledKey, ct);
                return (result, seen?.SeenVersion);
            }, linked.Token);
            loaded = true;
            NewSince = evaluation.HasUnseen ? seenVersion : null;
            Apply(evaluation.HasUnseen, evaluation.ShowNotice);
        }
        catch (OperationCanceledException) when (disposed)
        {
            // The circuit ended while the state was read: nobody shows it any more.
        }
        catch (ObjectDisposedException)
        {
            // The host stopped and disposed its services while this circuit lives on until its teardown; its loggers are disposed too.
            loaded = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            loaded = true;
            logger.LogWarning(ex, "Could not read the release notes state");
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>The user opened the release notes: the installed version's notes are seen (badge and notice disappear).</summary>
    public Task MarkSeenAsync(CancellationToken cancellationToken) =>
        WriteAsync((store, id, ct) => store.MarkSeenAsync(id, catalog.InstalledKey, ct), unseen: false, notice: false, cancellationToken);

    /// <summary>The user dismissed the update notice; the badge stays until the release notes are opened.</summary>
    public Task DismissNoticeAsync(CancellationToken cancellationToken) =>
        WriteAsync((store, id, ct) => store.DismissNoticeAsync(id, catalog.InstalledKey, ct), unseen: HasUnseen, notice: false, cancellationToken);

    private async Task WriteAsync(Func<IReleaseNotesSeenStore, string, CancellationToken, Task> write, bool unseen, bool notice, CancellationToken cancellationToken)
    {
        if (disposed) return;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        // After a running load (which would otherwise show the indicator again); a write before the load makes it unnecessary.
        if (!await EnterAsync(linked.Token)) return;
        try
        {
            // Hide at once; the write follows (a failed write shows the indicator again on the next visit).
            loaded = true;
            Apply(unseen, notice);
            userId ??= await UserIdAsync();
            if (userId is not { } id) return;
            await CircuitWork.RunAsync(async ct =>
            {
                await using var scope = scopes.CreateAsyncScope();
                await write(scope.ServiceProvider.GetRequiredService<IReleaseNotesSeenStore>(), id, ct);
            }, linked.Token);
        }
        catch (OperationCanceledException) when (disposed)
        {
            // The circuit ended: the write itself still runs to its end in the background (CircuitWork).
        }
        catch (ObjectDisposedException)
        {
            // The host stopped and disposed its services (see LoadAsync).
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not save the release notes state");
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Waits for the gate; false (nothing to do) when the circuit ended meanwhile. The caller's own cancellation still throws.</summary>
    private async Task<bool> EnterAsync(CancellationToken cancellationToken)
    {
        try
        {
            await gate.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (disposed)
        {
            return false;
        }
        return true;
    }

    private void Apply(bool unseen, bool notice)
    {
        if (unseen == HasUnseen && notice == ShowNotice) return;
        HasUnseen = unseen;
        ShowNotice = notice;
        if (!disposed) Changed?.Invoke();
    }

    private async Task<string?> UserIdAsync() => IdOf((await authentication.GetAuthenticationStateAsync()).User);

    private static string? IdOf(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated != true ? null : user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");

    private void OnAuthenticationStateChanged(Task<AuthenticationState> state) => _ = ResetForChangedUserAsync(state);

    /// <summary>Another user (or none) on this circuit: the indicator is hidden and the next <see cref="LoadAsync"/> reads the state again.</summary>
    private async Task ResetForChangedUserAsync(Task<AuthenticationState> state)
    {
        try
        {
            if (IdOf((await state).User) == userId || disposed) return;
            if (!await EnterAsync(lifetime.Token)) return;
            try
            {
                userId = null;
                loaded = false;
                NewSince = null;
                Apply(unseen: false, notice: false);
            }
            finally
            {
                gate.Release();
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!disposed) logger.LogDebug(ex, "Resetting the release notes state after an authentication change failed");
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (watchingAuthentication) authentication.AuthenticationStateChanged -= OnAuthenticationStateChanged;
        lifetime.Cancel();
    }
}
