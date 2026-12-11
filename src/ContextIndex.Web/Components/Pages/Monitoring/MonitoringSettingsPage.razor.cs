// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
namespace ContextIndex.Web.Components.Pages.Monitoring;

public partial class MonitoringSettingsPage
{
    private string? savedDraft;
    private bool IsDirty => this.edit is not null && this.savedDraft != JsonSerializer.Serialize(this.edit);

}
