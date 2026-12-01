// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Modules.Monitoring.Diagnostics;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web;

/// <summary>
/// The diagnostics report labels from the UI resources (keys <c>DiagRpt</c> + <see cref="DiagnosticsReportText.Keys"/>) in the current
/// UI culture; Arabic lays the report out right to left. Missing translations fall back to English.
/// </summary>
internal sealed class DiagnosticsReportLocalizer(IStringLocalizer<SharedResource> localizer) : IDiagnosticsReportLocalizer
{
    public DiagnosticsReportText Create()
    {
        var culture = CultureInfo.CurrentUICulture;
        return new DiagnosticsReportText(key =>
        {
            var text = localizer["DiagRpt" + key];
            return text.ResourceNotFound ? null : text.Value;
        }, CultureInfo.CurrentCulture, culture.TextInfo.IsRightToLeft);
    }
}
