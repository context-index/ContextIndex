// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Infrastructure.Cloud;

namespace ContextIndex.Web.Components.UI;

public partial class UserMenuCloudItem
{
    private string? linkState;

    // Menu mounts its children only while open. Read the store's local snapshot once per opening.
    protected override Task OnInitializedAsync() => TryAsync(async () =>
    {
        var overview = await QueryAdminAsync((services, scope, ct) =>
            services.GetRequiredService<ICloudOverviewReader>().GetAsync(scope, refresh: false, ct));
        if (!overview.Enabled) return;

        var email = overview.AccountEmail ?? "–";
        if (CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft) email = $"\u2066{email}\u2069";
        this.linkState = overview.PendingLink is not null ? L["CloudLinkPending"]
            : overview.Linked ? L["CloudLinked", email] : L["CloudNotLinked"];
    });

    private void CountOpen() => CountFeature("user-menu.cloud.opened");
}
