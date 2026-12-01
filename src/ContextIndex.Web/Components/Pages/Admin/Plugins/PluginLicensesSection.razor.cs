// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginLicensesSection
{
    private bool IsDirty => this.settings is { Options: var options } &&
        (this.warningDays != options.ExpiryWarningDays.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
         this.emailRule != options.EmailRule || this.userId != options.UserId);

    private void Discard()
    {
        this.FieldErrors.Clear();
        if (this.settings is not null) this.Apply(this.settings);
    }

}
