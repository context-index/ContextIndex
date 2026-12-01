// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.Shared;

public partial class PluginSettingsSection
{
    private bool IsDirty => this.view?.Form.Fields.Any(f => !f.Values.SequenceEqual(this.draft[f.Key])) == true;
    private string FirstInvalidId => this.Contribution.UiId + "-" + this.FieldErrors.Keys.FirstOrDefault();

    private void Discard()
    {
        this.FieldErrors.Clear();
        if (this.view is null) return;
        foreach (var field in this.view.Form.Fields) this.draft[field.Key] = [.. field.Values];
    }

}
