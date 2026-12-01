// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Usage;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class DevelopmentMailNotice
{
    [Parameter, EditorRequired]
    public Uri? Inbox { get; set; }

    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender && this.Inbox is not null) this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "dev-mail.capture-notice");
    }

    private void OpenInbox() => this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "dev-mail.open-inbox");
}
