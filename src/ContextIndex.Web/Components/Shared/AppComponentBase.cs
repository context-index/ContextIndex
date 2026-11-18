using System.Runtime.CompilerServices;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Projects;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using MudBlazor;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Base class for interactive pages. Every service call runs in its own DI scope (and therefore with its own
/// DbContext), so concurrent UI activity in one circuit (live progress events, timers, user clicks) never shares a
/// context instance. Exceptions are reported in a snackbar instead of tearing down the circuit.
/// </summary>
public abstract class AppComponentBase : ComponentBase, IDisposable
{
    // One gate per circuit: UiSession resolves permissions with the circuit's DbContext.
    private static readonly ConditionalWeakTable<UiSession, SemaphoreSlim> SessionGates = new();
    private readonly CancellationTokenSource disposal = new();
    private readonly CancellationToken aborted;
    private bool disposed;

    protected AppComponentBase() => aborted = disposal.Token;

    [Inject] protected IStringLocalizer<SharedResource> L { get; set; } = default!;
    [Inject] protected UiSession Session { get; set; } = default!;
    [Inject] protected IServiceScopeFactory ScopeFactory { get; set; } = default!;
    [Inject] protected ISnackbar Snackbar { get; set; } = default!;
    [Inject] protected NavigationManager Navigation { get; set; } = default!;
    [Inject] private ILoggerFactory LoggerFactory { get; set; } = default!;
    [Inject] private InteractiveOperationLimiter Limiter { get; set; } = default!;

    /// <summary>Cancelled when the component is disposed (navigation away, circuit closed).</summary>
    protected CancellationToken Aborted => aborted;

    /// <summary>The caller's permissions as of the last service call.</summary>
    protected AccessScope? CurrentScope { get; private set; }

    /// <summary>Per-field validation messages of the last failed operation (keys as reported by the services).</summary>
    protected Dictionary<string, string[]> FieldErrors { get; } = new(StringComparer.OrdinalIgnoreCase);

    protected async Task<AccessScope> GetScopeAsync()
    {
        var gate = SessionGates.GetValue(Session, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(Aborted);
        try
        {
            CurrentScope = await Session.GetScopeAsync(Aborted);
            return CurrentScope;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Re-resolves the caller's permissions from the database (not from the circuit's cookie claims) and throws
    /// <see cref="AccessDeniedException"/> unless the caller is an administrator. Every administrative page action uses this.
    /// </summary>
    protected async Task<AccessScope> RequireAdministratorAsync()
    {
        Session.Invalidate();
        var scope = await GetScopeAsync();
        if (!scope.IsAdministrator) throw new AccessDeniedException(L["AdministratorRequired"]);
        return scope;
    }

    /// <summary><see cref="QueryAsync{T}"/> for administrative pages (checks administrator permission first).</summary>
    protected async Task<T> QueryAdminAsync<T>(Func<IServiceProvider, AccessScope, CancellationToken, Task<T>> action)
    {
        var scope = await RequireAdministratorAsync();
        await using var services = ScopeFactory.CreateAsyncScope();
        return await action(services.ServiceProvider, scope, Aborted);
    }

    /// <summary><see cref="ExecuteAsync"/> for administrative pages (checks administrator permission first).</summary>
    protected async Task ExecuteAdminAsync(Func<IServiceProvider, AccessScope, CancellationToken, Task> action)
    {
        var scope = await RequireAdministratorAsync();
        await using var services = ScopeFactory.CreateAsyncScope();
        await action(services.ServiceProvider, scope, Aborted);
    }

    /// <summary>
    /// Runs a query with services from a fresh DI scope and the caller's access scope. Queries (search, impact analysis,
    /// reports) are limited per user by <see cref="InteractiveOperationLimiter"/>.
    /// </summary>
    protected async Task<T> QueryAsync<T>(Func<IServiceProvider, AccessScope, CancellationToken, Task<T>> action)
    {
        var scope = await GetScopeAsync();
        using var lease = await Limiter.AcquireAsync(scope.UserId ?? "anonymous", Aborted);
        await using var services = ScopeFactory.CreateAsyncScope();
        return await action(services.ServiceProvider, scope, Aborted);
    }

    /// <summary>Runs a command with services from a fresh DI scope and the caller's access scope.</summary>
    protected async Task ExecuteAsync(Func<IServiceProvider, AccessScope, CancellationToken, Task> action)
    {
        var scope = await GetScopeAsync();
        await using var services = ScopeFactory.CreateAsyncScope();
        await action(services.ServiceProvider, scope, Aborted);
    }

    /// <summary>
    /// Executes <paramref name="action"/> and reports failures in a snackbar. Validation errors are also stored per field
    /// in <see cref="FieldErrors"/>. Returns true on success.
    /// </summary>
    protected async Task<bool> TryAsync(Func<Task> action, string? successMessage = null)
    {
        if (FieldErrors.Count > 0)
        {
            // Render the cleared state first: MudBlazor inputs reset their error display when edited, so a field whose
            // Error parameter stays true across two failed attempts would not show the second message otherwise.
            FieldErrors.Clear();
            StateHasChanged();
            await Task.Yield();
        }
        try
        {
            await action();
            if (successMessage is not null) Snackbar.Add(successMessage, Severity.Success);
            return true;
        }
        catch (ValidationException ex)
        {
            // Service messages are English; show them in the UI culture (see ServiceMessageLocalizer).
            foreach (var (key, messages) in ex.Errors) FieldErrors[key] = messages.Select(m => L.Localize(m)).ToArray();
            Snackbar.Add(L["ValidationFailedMessage"] + " " + string.Join(" ", FieldErrors.Values.SelectMany(v => v).Distinct()), Severity.Error);
        }
        catch (OperationCanceledException) when (disposed || Aborted.IsCancellationRequested)
        {
            // The page was closed while the operation was running.
        }
        catch (Exception ex) when (ex is AmbiguousEntityException || SafeErrors.IsUserFacing(ex))
        {
            Snackbar.Add(L.Localize(ex.Message), Severity.Error);
        }
        catch (Exception ex)
        {
            // Messages of framework/library exceptions (SQL, paths, internals) are logged, not shown.
            LoggerFactory.CreateLogger(GetType()).LogError(ex, "UI operation failed");
            Snackbar.Add(L["UnexpectedError"], Severity.Error);
        }
        return false;
    }

    /// <summary>First validation message for a field key (exact or "…key" suffix match), or null.</summary>
    protected string? ErrorFor(string key)
    {
        if (FieldErrors.TryGetValue(key, out var messages) && messages.Length > 0) return string.Join(" ", messages);
        // Suffix matches ("Project.Name") must not pick up errors of collection items ("Folders[docs].Name").
        var match = FieldErrors.FirstOrDefault(e => e.Key.EndsWith("." + key, StringComparison.OrdinalIgnoreCase) && !e.Key.Contains('['));
        return match.Value is { Length: > 0 } m ? string.Join(" ", m) : null;
    }

    protected bool HasError(string key) => ErrorFor(key) is not null;

    /// <summary>Validation messages whose keys start with a prefix (e.g. a folder's "Folders[docs]").</summary>
    protected IReadOnlyDictionary<string, string> ErrorsWithPrefix(string prefix) =>
        FieldErrors.Where(e => e.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(e => e.Key[prefix.Length..].TrimStart('.'), e => string.Join(" ", e.Value), StringComparer.OrdinalIgnoreCase);

    /// <summary>Called when the component is disposed; unsubscribe from events here.</summary>
    protected virtual void OnDispose()
    {
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        OnDispose();
        // Not disposed on purpose: operations still running may observe the token after disposal.
        disposal.Cancel();
        GC.SuppressFinalize(this);
    }
}

public static class ServiceProviderExtensions
{
    public static T Get<T>(this IServiceProvider services) where T : notnull => services.GetRequiredService<T>();
}
