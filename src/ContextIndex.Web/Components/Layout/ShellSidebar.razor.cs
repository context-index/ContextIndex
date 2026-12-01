// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.AspNetCore.Components;
using ContextIndex.Core.Indexing;

namespace ContextIndex.Web.Components.Layout;

public partial class ShellSidebar
{
    [Parameter]
    public bool Collapsed { get; set; }

    [Parameter]
    public bool IsAdministrator { get; set; }

    private static readonly IReadOnlySet<string> SupportHidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "/support" };

    private Dictionary<string, string> badges = [];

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
        var running = this.Progress.Current.Count;
        this.badges = running > 0 ? new Dictionary<string, string> { ["/indexing"] = this.L["RunningCount", running] } : [];
        // Cached result of the last update check (no network); the entry is only rendered for administrators.
        if (this.Updates.Cached is { UpdateAvailable: true }) this.badges["/admin/updates"] = this.L["UpdBadge"];
        // Release notes of the installed version not opened yet (after an upgrade).
        if (this.WhatsNew.HasUnseen) this.badges["/release-notes"] = this.L["UpdBadge"];
        if (this.ChatActivity.UnseenCount > 0) this.badges["/chat"] = this.L["ChatUnseenBadge", this.ChatActivity.UnseenCount];
    }

    private void OnProgress(IndexProgress _) => InvokeAsync(() =>
    {
        var before = this.badges.GetValueOrDefault("/indexing");
        UpdateBadges();
        if (before != this.badges.GetValueOrDefault("/indexing")) StateHasChanged();
    });

    private void OnProgressCompleted(string _) => InvokeAsync(() =>
    {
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
    }

}
