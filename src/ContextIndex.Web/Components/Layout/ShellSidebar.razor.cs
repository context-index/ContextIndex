// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ContextIndex.Core.Indexing;
using ContextIndex.Modules.Indexing.Coordination;

namespace ContextIndex.Web.Components.Layout;

public partial class ShellSidebar
{
    [Parameter]
    public bool Collapsed { get; set; }

    [Parameter]
    public bool IsAdministrator { get; set; }

    private static readonly IReadOnlySet<string> SupportHidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "/support" };

    [Inject]
    private IServiceScopeFactory Scopes { get; set; } = default!;

    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    [Inject]
    private ContextIndex.Web.Security.UiSession Session { get; set; } = default!;

    [CascadingParameter]
    private Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState>? AuthenticationState { get; set; }

    [Inject]
    private ILogger<ShellSidebar> Logger { get; set; } = default!;

    /// <summary>The entries switched off for this user (<see cref="NavGates"/>); until they are known the gated entries are hidden.</summary>
    private IReadOnlySet<string>? hidden;

    /// <summary>The policy service whose <c>Changed</c> event this component subscribed to (null when the client agent module is absent).</summary>
    private ContextIndex.Modules.ClientSync.ClientAgentPolicyService? policies;

    private Dictionary<string, string> badges = [];

    /// <summary>The caller's permissions for the running badge (null until they are known: no badge).</summary>
    private ContextIndex.Core.Security.AccessScope? scope;

    protected override async Task OnInitializedAsync()
    {
        hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { NavGates.ClientAgent, NavGates.ClientAgentAdministration };
        if (!this.Options.Support.Enabled) ((HashSet<string>)hidden).Add(NavGates.Support);
        // Kept for Dispose: the renderer of a prerendered page is disposed with the request's services, so Dispose must not resolve anything.
        policies = Services.GetService<ContextIndex.Modules.ClientSync.ClientAgentPolicyService>();
        if (policies is not null) policies.Changed += OnGatesChanged;
        await RefreshGatesAsync();
        await RefreshScopeAsync();
        UpdateBadges();
    }

    /// <summary>Cached by the session for a few seconds, so progress events may ask every time and a revoked permission takes effect.</summary>
    private async Task RefreshScopeAsync()
    {
        try
        {
            scope = await Session.GetScopeAsync();
        }
        catch (Exception ex)
        {
            scope = null;
            Logger.LogDebug(ex, "The permissions for the running badge could not be read");
        }
    }

    private async Task RefreshGatesAsync()
    {
        try
        {
            var scope = await Session.GetScopeAsync();
            if (!scope.IsAuthenticated) return;
            if (AuthenticationState is null) return;
            var user = (await AuthenticationState).User;
            var groups = user.FindAll("groups").Concat(user.FindAll("group")).Select(c => c.Value).Distinct(StringComparer.Ordinal).ToList();
            await using var services = Scopes.CreateAsyncScope();
            hidden = await NavGates.HiddenAsync(services.ServiceProvider, this.Options, scope, groups, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The navigation must never fail: the gated entries stay hidden (the pages check access themselves).
            Logger.LogDebug(ex, "The navigation gates could not be evaluated");
        }
    }

    private void OnGatesChanged() => InvokeAsync(async () =>
    {
        Session.Invalidate();
        await RefreshGatesAsync();
        await RefreshScopeAsync();
        UpdateBadges();
        StateHasChanged();
    });

    private string InstanceLabel => this.Options.DeploymentMode == ContextIndex.Core.Settings.DeploymentMode.Central ? this.L["InstanceCentral"] : this.L["InstanceLocal"];

    protected override void OnInitialized()
    {
        this.Progress.Changed += OnProgress;
        this.Progress.Completed += OnProgressCompleted;
        this.Updates.Changed += OnUpdatesChanged;
        this.WhatsNew.Changed += OnWhatsNewChanged;
        this.ChatActivity.Changed += OnBadgesChanged;
        UpdateBadges();
    }

    private void UpdateBadges()
    {
        var running = this.Progress.CurrentFor(scope).Count;
        this.badges = running > 0 ? new Dictionary<string, string> { ["/indexing"] = this.L["RunningCount", running] } : [];
        // Cached result of the last update check (no network); the entry is only rendered for administrators.
        if (this.Updates.Cached is { UpdateAvailable: true }) this.badges["/admin/updates"] = this.L["UpdBadge"];
        // Release notes of the installed version not opened yet (after an upgrade).
        if (this.WhatsNew.HasUnseen) this.badges["/release-notes"] = this.L["UpdBadge"];
        if (this.ChatActivity.UnseenCount > 0) this.badges["/chat"] = this.L["ChatUnseenBadge", this.ChatActivity.UnseenCount];
    }

    private void OnProgress(IndexProgress _) => InvokeAsync(async () =>
    {
        await RefreshScopeAsync();
        var before = this.badges.GetValueOrDefault("/indexing");
        UpdateBadges();
        if (before != this.badges.GetValueOrDefault("/indexing")) StateHasChanged();
    });

    private void OnProgressCompleted(string _) => InvokeAsync(async () =>
    {
        await RefreshScopeAsync();
        UpdateBadges();
        StateHasChanged();
    });

    private void OnUpdatesChanged() => InvokeAsync(() =>
    {
        UpdateBadges();
        StateHasChanged();
    });

    private void OnBadgesChanged() => OnWhatsNewChanged();

    private void OnWhatsNewChanged() => InvokeAsync(() =>
    {
        UpdateBadges();
        StateHasChanged();
    });

    public void Dispose()
    {
        this.Progress.Changed -= OnProgress;
        this.Progress.Completed -= OnProgressCompleted;
        this.Updates.Changed -= OnUpdatesChanged;
        this.WhatsNew.Changed -= OnWhatsNewChanged;
        this.ChatActivity.Changed -= OnBadgesChanged;
        if (policies is not null) policies.Changed -= OnGatesChanged;
        policies = null;
    }

}
