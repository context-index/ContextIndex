// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

namespace ContextIndex.Web.Components.Shared;

public partial class DarkModePluginDialog
{
    [Inject]
    private IStringLocalizer<SharedResource> L { get; set; } = default!;

    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    /// <summary>The plugin id of Dark Mode (the plugin that offers the dark theme).</summary>
    public const string PluginId = "contextindex.dark-mode";

    // The dialog's states (data-state; the suffix of DarkModeDialogTitle_* and DarkModeDialogText_*).
    public const string None = "none";
    public const string NotApproved = "not-approved";
    public const string Ready = "ready";
    public const string Hidden = "hidden";
    public const string Licence = "licence";
    public const string Unavailable = "unavailable";
    public const string Done = "done";
    public const string User = "user";

    /// <summary>The plugin's detail view in the plugin store (Administration › Plugin store).</summary>
    public static string CatalogLink => PluginStoreLinks.For(PluginId);

    /// <summary>
    /// Where an administrator sees or changes why the installed plugin offers no theme (PluginStoreLinks; the page scrolls there and highlights
    /// it): the ui-contributions selection under Extension points, the hide list under UI contributions, or the plugin's row under Plugin
    /// assemblies (not approved yet, its licence, its own answer).
    /// </summary>
    public static string SettingsLink(string? withheld) => withheld switch
    {
        UiThemeWithheld.NotSelected or UiThemeWithheld.Hidden => PluginStoreLinks.ExtensionPoint(PluginExtensionPoints.UiContributions),
        _ => PluginStoreLinks.Installed(PluginId),
    };

    [Parameter]
    public bool Open { get; set; }
    [Parameter]
    public EventCallback<bool> OpenChanged { get; set; }
    /// <summary>Administrators get the actions; other users read that an administrator switches it on and copy a request.</summary>
    [Parameter]
    public bool Administrator { get; set; }
    /// <summary>The state of the installed plugin (null or not active: it is not installed, the dialog offers the plugin catalog).</summary>
    [Parameter]
    public UiThemePluginState? Installed { get; set; }
    /// <summary>The plugin's themes were switched on or shown again: the theme switch reads the themes and applies Dark for this user.</summary>
    [Parameter]
    public Func<Task<bool>> OnThemeAvailable { get; set; } = default!;
    /// <summary>The switch-on was undone: the theme switch applies the theme this user had before.</summary>
    [Parameter]
    public EventCallback OnThemeWithdrawn { get; set; }

    private bool shown;
    private bool left;
    private bool busy;
    private bool done;
    private bool applied;
    private bool undone;
    private bool copied;
    private string? error;
    /// <summary>The key "Switch on and use it" added (Undo removes it); null after "Show it again" (nothing to undo there).</summary>
    private string? undoKey;

    /// <summary>The plugin's state (what the steps show; for other users too).</summary>
    private string State => Installed switch
    {
        { InstalledNotApproved: true } => NotApproved,
        { Active: true, Withheld: UiThemeWithheld.NotSelected } => Ready,
        { Active: true, Withheld: UiThemeWithheld.Hidden } => Hidden,
        { Active: true, Withheld: UiThemeWithheld.Licence } => Licence,
        { Active: true } => Unavailable,
        _ => None,
    };

    /// <summary>What the dialog shows now.</summary>
    private string Phase => this.done ? (this.applied ? Done : Unavailable) : !Administrator ? User : State;

    private IReadOnlyList<PluginLifecycleSteps.Step> StepsOf(string state)
    {
        const string ok = PluginLifecycleSteps.StepState.Done, now = PluginLifecycleSteps.StepState.Current, todo = PluginLifecycleSteps.StepState.Todo;
        PluginLifecycleSteps.Step Install(string s) => new("install", L[s == ok ? "PluginLifecycleStep_installed" : "PluginLifecycleStep_install"], s);
        PluginLifecycleSteps.Step Approve(string s) => new("approve", L[s == ok ? "PluginLifecycleStep_approved" : "PluginLifecycleStep_approve"], s);
        PluginLifecycleSteps.Step SwitchOn(string s) => new("switch-on", L[s == ok ? "PluginLifecycleStep_switched-on" : "PluginLifecycleStep_switch-on"], s);
        return state switch
        {
            None => [Install(now), Approve(todo), SwitchOn(todo)],
            NotApproved => [Install(ok), Approve(now), SwitchOn(todo)],
            Ready => [Install(ok), Approve(ok), SwitchOn(now)],
            Hidden => [Install(ok), Approve(ok), SwitchOn(ok), new("hidden", L["PluginLifecycleStep_hidden"], PluginLifecycleSteps.StepState.Blocked)],
            Done => [Install(ok), Approve(ok), SwitchOn(ok)],
            _ => [],
        };
    }

    /// <summary>The page an administrator opens for the request of another user (absolute, to paste anywhere).</summary>
    private string RequestLink => Navigation.ToAbsoluteUri((State switch
    {
        None => CatalogLink,
        Ready => SettingsLink(UiThemeWithheld.NotSelected),
        Hidden => SettingsLink(UiThemeWithheld.Hidden),
        _ => PluginStoreLinks.Installed(PluginId),
    }).TrimStart('/')).ToString();

    private string RequestText => L["DarkModeDialogRequestText", RequestLink];

    protected override void OnParametersSet()
    {
        if (Open && !this.shown)
        {
            (this.left, this.done, this.undone, this.copied, this.error, this.undoKey) = (false, false, false, false, null, null);
            Count("theme.dark-mode-dialog.shown");
            if (Installed is { Active: true } or { InstalledNotApproved: true }) Count("theme.dark-mode-dialog.installed-shown." + (Installed.Withheld ?? "offered"));
        }
        // Closed without leaving for another page or changing anything (Cancel, Escape, the close button).
        if (!Open && this.shown && !this.left && !this.done) Count("theme.dark-mode-dialog.dismissed");
        this.shown = Open;
    }

    private void Count(string key) => (Services.GetService(typeof(FeatureUsageCounters)) as FeatureUsageCounters)?.Count(FeatureUsageKeys.Feature, key);

    private Task OpenChangedAsync(bool open) => OpenChanged.InvokeAsync(open);

    private Task CancelAsync() => OpenChanged.InvokeAsync(false);

    private Task CloseDoneAsync() => OpenChanged.InvokeAsync(false);

    /// <summary>Closes the dialog first, then opens <paramref name="link"/> (counted).</summary>
    private async Task LeaveAsync(string counter, string link)
    {
        this.left = true;
        Count(counter);
        await OpenChanged.InvokeAsync(false);
        Navigation.NavigateTo(link);
    }

    private Task OpenStoreAsync() => LeaveAsync("theme.dark-mode-dialog.install-clicked", CatalogLink);

    private Task OpenApproveAsync() => LeaveAsync("theme.dark-mode-dialog.approve-opened", SettingsLink(UiThemeWithheld.NotApproved));

    private Task OpenWhereAsync() => LeaveAsync("theme.dark-mode-dialog.settings-opened", SettingsLink(Installed?.Withheld));

    private Task OpenPluginAsync() => LeaveAsync("theme.dark-mode-dialog.settings-opened", SettingsLink(Installed?.Withheld));

    /// <summary>"Switch on and use it": adds the plugin to the selection of ui-contributions (audited, via theme-dialog), then applies Dark.</summary>
    private async Task SwitchOnAsync()
    {
        if (this.busy || Installed?.SelectionKey is not { } key) return;
        bool changed = false;
        if (await RunAsync(async (sp, scope, ct) =>
            {
                changed = await sp.GetRequiredService<ExtensionPointHost>().AddToSelectionAsync(scope, PluginExtensionPoints.UiContributions, key, ExtensionSelectionSources.ThemeDialog, ct);
                this.applied = await OnThemeAvailable();
            }))
        {
            Count("theme.dark-mode-dialog.switch-on");
            (this.done, this.undoKey, this.undone) = (true, changed ? key : null, false);
        }
    }

    /// <summary>Undo: removes the key again (audited, via theme-dialog); other selections made meanwhile stay. The theme switch goes back.</summary>
    private async Task UndoAsync()
    {
        if (this.busy || this.undoKey is not { } key) return;
        if (await RunAsync((sp, scope, ct) => sp.GetRequiredService<ExtensionPointHost>()
                .RemoveFromSelectionAsync(scope, PluginExtensionPoints.UiContributions, key, ExtensionSelectionSources.ThemeDialog, ct)))
        {
            Count("theme.dark-mode-dialog.undo");
            (this.done, this.undoKey, this.undone) = (false, null, true);
            await OnThemeWithdrawn.InvokeAsync();
        }
    }

    /// <summary>"Show it again": shows the hidden themes for everyone (audited ui-contribution.visibility-changed), then applies Dark.</summary>
    private async Task ShowAgainAsync()
    {
        if (this.busy || Installed is not { HiddenKeys.Count: > 0 } state) return;
        if (await RunAsync(async (sp, scope, ct) =>
            {
                var ui = sp.GetRequiredService<IUiContributions>();
                foreach (var key in state.HiddenKeys) await ui.SetHiddenAsync(scope, new UiVisibilityRequest(key, false), ct);
                this.applied = await OnThemeAvailable();
            }))
        {
            Count("theme.dark-mode-dialog.show-again");
            (this.done, this.undoKey) = (true, null);
        }
    }

    /// <summary>Other users: copies "Please switch on Dark Mode: &lt;link&gt;" (the text stays in the field when the browser refuses).</summary>
    private async Task CopyRequestAsync()
    {
        Count("theme.dark-mode-dialog.copy-request");
        try
        {
            this.copied = await JS.InvokeAsync<bool>("ci.copyText", this.RequestText);
        }
        catch (JSException)
        {
            this.copied = false;
        }
        catch (JSDisconnectedException)
        {
            this.copied = false;
        }
    }

    /// <summary>
    /// Runs an administrator's change with the caller's scope, resolved again from the database (not from the circuit's claims), and shows a
    /// failure in the dialog. Returns true on success.
    /// </summary>
    private async Task<bool> RunAsync(Func<IServiceProvider, AccessScope, CancellationToken, Task> action)
    {
        this.busy = true;
        this.error = null;
        try
        {
            var session = Services.GetService<UiSession>() ?? throw new AccessDeniedException(L["AdministratorRequired"]);
            session.Invalidate();
            var scope = await session.GetScopeAsync();
            if (!scope.IsAdministrator) throw new AccessDeniedException(L["AdministratorRequired"]);
            await using var services = Services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
            await action(services.ServiceProvider, scope, CancellationToken.None);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            this.error = SafeErrors.IsUserFacing(ex) ? L.Localize(ex.Message) : L["UnexpectedError"];
            return false;
        }
        finally
        {
            this.busy = false;
        }
    }
}
