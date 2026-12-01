// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Web.Observability;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class ExportedSignalsSection
{
    private string metricSearch = "";

    private IEnumerable<ExportedMetricGroup> FilteredGroups
    {
        get
        {
            foreach (var group in this.Signals!.Groups)
            {
                var search = this.metricSearch.Trim();
                if (this.L["ObsGroup_" + group.Id].Value.Contains(search, StringComparison.CurrentCultureIgnoreCase))
                {
                    yield return group;
                    continue;
                }
                var matches = group.Metrics.Where(m => m.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || m.Meter.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || m.Description?.Contains(search, StringComparison.CurrentCultureIgnoreCase) == true).ToList();
                if (matches.Count > 0) yield return group with { Metrics = matches };
            }
        }
    }
}
