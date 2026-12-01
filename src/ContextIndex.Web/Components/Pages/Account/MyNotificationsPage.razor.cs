// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.Pages.Account;

public partial class MyNotificationsPage
{
    private (bool, string?, string?, string?, string?) savedSettings;
    private (bool, string?, string?, string?, string?) SettingsDraft =>
        (this.quietEnabled, this.quietStart, this.quietEnd, this.timeZone, this.language);

    private void DiscardSettings()
    {
        this.FieldErrors.Clear();
        this.BindSettings(this.view!);
    }

    private void DiscardPreferences()
    {
        this.FieldErrors.Clear();
        this.pending.Clear();
    }

}
