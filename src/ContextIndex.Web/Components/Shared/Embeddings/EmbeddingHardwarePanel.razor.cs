// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Shared.Embeddings;

public partial class EmbeddingHardwarePanel
{
    private string profileSearch = "";

    [Parameter]
    public bool ShowConsistency { get; set; } = true;

    [Parameter]
    public bool VectorSpacesOnly { get; set; }
}
