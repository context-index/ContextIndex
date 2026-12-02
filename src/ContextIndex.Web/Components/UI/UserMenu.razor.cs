// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Usage;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.UI;

public partial class UserMenu
{
    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    private static string PerformanceUrl => $"https://performance.contextindex.ch/{UiLanguages.Current.Code}/";

    private void CountGitHubOpen() =>
        this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "user-menu.github.opened");

    private void CountPerformanceOpen() =>
        this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "user-menu.performance-report.opened");
}
