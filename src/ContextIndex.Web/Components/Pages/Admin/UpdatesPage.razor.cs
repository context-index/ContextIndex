// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Web.Components.UI;
using ContextIndex.Infrastructure.Updates;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class UpdatesPage
{
    private void DiscardDraft()
    {
        if (this.status is { } saved) this.Bind(saved);
        this.FieldErrors.Clear();
    }

    private bool IsDirty => this.status is { Settings: var settings } && (this.enabled != settings.Enabled || this.notify != settings.Notify || this.intervalHours != settings.IntervalHours || this.channel != settings.Channel);

    internal static readonly PageTab[] Views =
    [
        new("current", "UpdatesTabCurrent"),
        new("available", "Available"),
        new("history", "ResourceHistory"),
    ];

    private bool countedUpgrade;

    private void OnTabViewed(string tab)
    {
        if (tab != "available" || this.countedUpgrade || this.status?.UpdateAvailable != true || this.install is null) return;
        this.countedUpgrade = true;
        CountUpgradeView();
    }

    private string releaseSearch = "";

    private IReadOnlyList<ReleaseInfo> FilteredTimeline => this.Timeline.Where(release =>
        release.Version.Contains(this.releaseSearch.Trim(), StringComparison.OrdinalIgnoreCase)
        || release.Name.Contains(this.releaseSearch.Trim(), StringComparison.CurrentCultureIgnoreCase)
        || release.Notes.Contains(this.releaseSearch.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
}
