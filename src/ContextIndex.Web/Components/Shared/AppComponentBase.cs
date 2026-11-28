using System.Runtime.CompilerServices;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Projects;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Base class for interactive pages. Every service call runs in its own DI scope (and therefore with its own
/// DbContext), so concurrent UI activity in one circuit (live progress events, timers, user clicks) never shares a
/// context instance. Exceptions are reported as toasts instead of tearing down the circuit.
/// </summary>
public abstract class AppComponentBase : CultureAwareComponentBase, IDisposable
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
    [Inject] protected ToastService Toast { get; set; } = default!;
    [Inject] protected ConfirmService Confirm { get; set; } = default!;
    [Inject] protected ShellState Shell { get; set; } = default!;
    [Inject] protected NavigationManager Navigation { get; set; } = default!;
    [Inject] private ILoggerFactory LoggerFactory { get; set; } = default!;
    [Inject] private InteractiveOperationLimiter Limiter { get; set; } = default!;
    [Inject] private IServiceProvider ComponentServices { get; set; } = default!;

    /// <summary>Cancelled when the component is disposed (navigation away, circuit closed).</summary>
    protected CancellationToken Aborted => aborted;

    /// <summary>
    /// True while the page is prerendered for an interactive render mode: the HTML is sent before the circuit starts, and the circuit
    /// initializes the page again. Pages whose data takes noticeable time render their skeletons then and load nothing: the prerender
    /// waits for <c>OnInitializedAsync</c>, so slow queries there hold back the whole response (opening the page, a reload, a language
    /// switch) and run twice.
    /// </summary>
    protected bool Prerendering => AssignedRenderMode is not null && !RendererInfo.IsInteractive;

    /// <summary>The caller's permissions as of the last service call.</summary>
    protected AccessScope? CurrentScope { get; private set; }

    /// <summary>Per-field validation messages of the last failed operation (keys as reported by the services).</summary>
    protected Dictionary<string, string[]> FieldErrors { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Incremented whenever an operation failed with validation errors (<see cref="TryAsync"/> or <see cref="ValidationFailed"/>):
    /// a <see cref="ErrorSummary"/> bound to it then moves the focus to the first invalid field.
    /// </summary>
    protected int ValidationAttempt { get; private set; }

    /// <summary>Marks a failed submit after the page filled <see cref="FieldErrors"/> itself (client-side checks).</summary>
    protected void ValidationFailed() => ValidationAttempt++;

    protected async Task<AccessScope> GetScopeAsync()
    {
        var gate = SessionGates.GetValue(Session, _ => new SemaphoreSlim(1, 1));
        var session = Session;
        // Off the circuit's dispatcher: resolving the permissions reads the database (synchronously on SQLite) whenever the cached scope
        // has expired, and every page and section load asks for it; on the dispatcher, a busy database (a large project's counts being
        // read, an indexing run writing) would hold navigation and clicks for as long. The gate is released by the work itself, so a page
        // left meanwhile never lets a second resolution use the circuit's database context at the same time.
        CurrentScope = await CircuitWork.RunAsync(async ct =>
        {
            await gate.WaitAsync(ct);
            try
            {
                return await session.GetScopeAsync(ct);
            }
            finally
            {
                gate.Release();
            }
        }, Aborted);
        return CurrentScope;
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
        return await WithServicesAsync((sp, ct) => action(sp, scope, ct));
    }

    /// <summary><see cref="ExecuteAsync"/> for administrative pages (checks administrator permission first).</summary>
    protected async Task ExecuteAdminAsync(Func<IServiceProvider, AccessScope, CancellationToken, Task> action)
    {
        var scope = await RequireAdministratorAsync();
        await WithServicesAsync((sp, ct) => action(sp, scope, ct));
    }

    /// <summary>
    /// Runs a query with services from a fresh DI scope and the caller's access scope, off the circuit's dispatcher (see
    /// <see cref="CircuitWork"/>). Queries (search, impact analysis, reports) are limited per user by
    /// <see cref="InteractiveOperationLimiter"/>; the slot is held until the work has ended, also when the page was left before.
    /// </summary>
    protected async Task<T> QueryAsync<T>(Func<IServiceProvider, AccessScope, CancellationToken, Task<T>> action)
    {
        var scope = await GetScopeAsync();
        var lease = await Limiter.AcquireAsync(scope.UserId ?? "anonymous", Aborted);
        return await CircuitWork.RunAsync(async ct =>
        {
            using (lease)
            {
                ct.ThrowIfCancellationRequested();
                await using var services = ScopeFactory.CreateAsyncScope();
                return await action(services.ServiceProvider, scope, ct);
            }
        }, Aborted);
    }

    /// <summary>Runs a command with services from a fresh DI scope and the caller's access scope, off the circuit's dispatcher.</summary>
    protected async Task ExecuteAsync(Func<IServiceProvider, AccessScope, CancellationToken, Task> action)
    {
        var scope = await GetScopeAsync();
        await WithServicesAsync((sp, ct) => action(sp, scope, ct));
    }

    /// <summary>
    /// Runs service work with a fresh DI scope off the circuit's dispatcher (see <see cref="CircuitWork"/>): the page stays
    /// responsive (navigation, clicks, live updates) while it runs, and stops waiting for it when it is disposed. The work must
    /// not touch the component (no StateHasChanged, toasts or JS interop); assign its result after the await.
    /// </summary>
    protected Task<T> WithServicesAsync<T>(Func<IServiceProvider, CancellationToken, Task<T>> work) =>
        CircuitWork.RunAsync(async ct =>
        {
            ct.ThrowIfCancellationRequested();
            await using var services = ScopeFactory.CreateAsyncScope();
            return await work(services.ServiceProvider, ct);
        }, Aborted);

    /// <inheritdoc cref="WithServicesAsync{T}(Func{IServiceProvider, CancellationToken, Task{T}})"/>
    protected Task WithServicesAsync(Func<IServiceProvider, CancellationToken, Task> work) =>
        CircuitWork.RunAsync(async ct =>
        {
            ct.ThrowIfCancellationRequested();
            await using var services = ScopeFactory.CreateAsyncScope();
            await work(services.ServiceProvider, ct);
        }, Aborted);

    /// <summary>
    /// Runs work with injected (singleton) services off the circuit's dispatcher, like <see cref="WithServicesAsync{T}"/>.
    /// </summary>
    protected Task<T> InBackgroundAsync<T>(Func<CancellationToken, Task<T>> work) => CircuitWork.RunAsync(work, Aborted);

    /// <summary>How long a page waits for a project deletion before it reports that the deletion continues in the background.</summary>
    protected static readonly TimeSpan ProjectDeletionWait = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Deletes a project (the deletion runs in the background and is never stopped by leaving the page) and reports the outcome: deleted,
    /// still running (it continues on the server) or failed with the reason. True when the project is gone or being deleted.
    /// </summary>
    protected async Task<bool> DeleteProjectAsync(string projectId, string name)
    {
        Modules.Projects.ProjectDeletionStatus? status = null;
        if (!await TryAsync(async () =>
            {
                var scope = await GetScopeAsync();
                status = await WithServicesAsync((sp, ct) => sp.GetRequiredService<Modules.Projects.ProjectService>().DeleteAndWaitAsync(scope, projectId, ProjectDeletionWait, ct));
            }) || status is null)
            return false;
        switch (status.State)
        {
            case Modules.Projects.ProjectDeletionStates.Completed:
                Toast.Success(L["ProjectDeleted", name]);
                return true;
            case Modules.Projects.ProjectDeletionStates.Failed:
                Toast.Error(L["ProjectDeletionFailedToast", name, L.Localize(status.Error ?? "")]);
                return true;
            default:
                Toast.Info(L["ProjectDeletionContinues", name]);
                return true;
        }
    }

    private bool inlineValidation;

    /// <summary>
    /// Like <see cref="TryAsync"/>, for a dialog that shows the validation messages itself (<see cref="ErrorFor"/> next to its controls): a
    /// validation error is shown there only - no toast, so a message that names no form field is neither prefixed with "Please correct the
    /// highlighted fields" nor shown twice. Other errors are reported as toasts as usual.
    /// </summary>
    protected async Task<bool> TryInlineAsync(Func<Task> action, string? successMessage = null)
    {
        inlineValidation = true;
        try { return await TryAsync(action, successMessage); }
        finally { inlineValidation = false; }
    }

    /// <summary>
    /// Executes <paramref name="action"/> and reports failures as toasts. Validation errors are also stored per field
    /// in <see cref="FieldErrors"/>. Returns true on success.
    /// </summary>
    protected async Task<bool> TryAsync(Func<Task> action, string? successMessage = null)
    {
        if (FieldErrors.Count > 0)
        {
            // Render the cleared state first so a field that fails again shows (and announces) its new message.
            FieldErrors.Clear();
            StateHasChanged();
            await Task.Yield();
        }
        try
        {
            await action();
            if (successMessage is not null) Toast.Success(successMessage);
            return true;
        }
        catch (ValidationException ex)
        {
            // Service messages are English; show them in the UI culture (see ServiceMessageLocalizer).
            foreach (var (key, messages) in ex.Errors) FieldErrors[key] = messages.Select(m => L.Localize(m)).ToArray();
            ValidationAttempt++;
            CountError("validation");
            if (!inlineValidation) Toast.Error(L["ValidationFailedMessage"] + " " + string.Join(" ", FieldErrors.Values.SelectMany(v => v).Distinct()));
        }
        catch (OperationCanceledException) when (disposed || Aborted.IsCancellationRequested)
        {
            // The page was closed while the operation was running.
        }
        catch (Exception ex) when (ex is AmbiguousEntityException || SafeErrors.IsUserFacing(ex))
        {
            CountError(ex switch
            {
                AmbiguousEntityException => "ambiguous",
                NotFoundException => "not-found",
                AccessDeniedException => "access-denied",
                _ => "rejected",
            });
            Toast.Error(L.Localize(ex.Message));
        }
        catch (Exception ex)
        {
            // Messages of framework/library exceptions (SQL, paths, internals) are logged, not shown.
            LoggerFactory.CreateLogger(GetType()).LogError(ex, "UI operation failed");
            CountError("unexpected");
            Toast.Error(L["UnexpectedError"]);
        }
        return false;
    }

    /// <summary>The kind of an error shown to the user, for the feature usage of the anonymous usage statistics (never its message).</summary>
    private void CountError(string kind) =>
        ComponentServices.GetService<ContextIndex.Core.Usage.FeatureUsageCounters>()?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Error, kind);

    /// <summary>
    /// Counts a use of a feature for the anonymous usage statistics (<c>feature:name</c> from the allow-list
    /// src/ContextIndex.Core/Usage/feature-usage-keys.json; hosts without the counters count nothing).
    /// </summary>
    protected void CountFeature(string name) =>
        ComponentServices.GetService<ContextIndex.Core.Usage.FeatureUsageCounters>()?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, name);

    /// <summary>First validation message for a field key (exact or "…key" suffix match), or null.</summary>
    protected string? ErrorFor(string key)
    {
        if (FieldErrors.TryGetValue(key, out var messages) && messages.Length > 0) return string.Join(" ", messages);
        // Suffix matches ("Project.Name") must not pick up errors of collection items ("Folders[docs].Name").
        var match = FieldErrors.FirstOrDefault(e => e.Key.EndsWith("." + key, StringComparison.OrdinalIgnoreCase) && !e.Key.Contains('['));
        return match.Value is { Length: > 0 } m ? string.Join(" ", m) : null;
    }

    protected bool HasError(string key) => ErrorFor(key) is not null;

    /// <summary>
    /// The current validation errors as summary entries, in the order of <paramref name="fields"/> (the form's order): each
    /// field's message with its label and element id. Errors of keys that no field shows (e.g. a whole-form rule) follow
    /// without a link. Key matching is the same as <see cref="ErrorFor"/>.
    /// </summary>
    protected IReadOnlyList<ValidationIssue> IssuesFor(params ValidationField[] fields) => Issues(fields, includeOther: true);

    /// <summary><see cref="IssuesFor"/> without the errors of other keys (one of several forms on a page).</summary>
    protected IReadOnlyList<ValidationIssue> IssuesOnlyFor(params ValidationField[] fields) => Issues(fields, includeOther: false);

    private List<ValidationIssue> Issues(ValidationField[] fields, bool includeOther)
    {
        if (FieldErrors.Count == 0) return [];
        var issues = new List<ValidationIssue>();
        var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            var key = FieldErrors.Keys.FirstOrDefault(k => string.Equals(k, field.Key, StringComparison.OrdinalIgnoreCase))
                ?? FieldErrors.Keys.FirstOrDefault(k => k.EndsWith("." + field.Key, StringComparison.OrdinalIgnoreCase) && !k.Contains('['));
            if (key is null || !shown.Add(key) || FieldErrors[key] is not { Length: > 0 } messages) continue;
            issues.Add(new ValidationIssue(string.Join(" ", messages), field.Label, field.TargetId, field.Group));
        }
        foreach (var (key, messages) in FieldErrors)
        {
            if (!includeOther || shown.Contains(key) || messages.Length == 0) continue;
            issues.Add(new ValidationIssue(string.Join(" ", messages)));
        }
        return issues;
    }

    /// <summary>Number of current validation errors among the given keys (a section's error count).</summary>
    protected int ErrorCountFor(params string[] keys) => keys.Count(HasError);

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
