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
public sealed class WhatsNewState(AuthenticationStateProvider authentication, IServiceScopeFactory scopes, ReleaseNotesCatalog catalog, ILogger<WhatsNewState> logger)
    : IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private string? userId;
    private bool loaded;
    private bool watchingAuthentication;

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

    /// <summary>Reads the user's state (once per circuit; later calls return at once). Failures leave the indicator off.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (loaded) return;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (loaded) return;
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
            }, cancellationToken);
            loaded = true;
            NewSince = evaluation.HasUnseen ? seenVersion : null;
            Apply(evaluation.HasUnseen, evaluation.ShowNotice);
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
        // After a running load (which would otherwise show the indicator again); a write before the load makes it unnecessary.
        await gate.WaitAsync(cancellationToken);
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
            }, cancellationToken);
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

    private void Apply(bool unseen, bool notice)
    {
        if (unseen == HasUnseen && notice == ShowNotice) return;
        HasUnseen = unseen;
        ShowNotice = notice;
        Changed?.Invoke();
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
            if (IdOf((await state).User) == userId) return;
            await gate.WaitAsync();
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
            logger.LogDebug(ex, "Resetting the release notes state after an authentication change failed");
        }
    }

    public void Dispose()
    {
        if (watchingAuthentication) authentication.AuthenticationStateChanged -= OnAuthenticationStateChanged;
        gate.Dispose();
    }
}
