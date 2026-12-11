// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
namespace ContextIndex.Web.Components.Pages.Admin;

public partial class SignInPolicyPage
{
    private string? savedDraft;
    private bool IsDirty => this.policy is not null && (this.savedDraft != JsonSerializer.Serialize(this.policy) || !string.IsNullOrEmpty(this.twilioToken) || !string.IsNullOrEmpty(this.httpAuthValue));

}
