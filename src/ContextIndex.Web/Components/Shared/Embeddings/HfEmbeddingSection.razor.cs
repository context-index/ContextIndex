// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Web.Components.Shared.Embeddings;

public partial class HfEmbeddingSection
{
    private bool showUnusable;

    private async Task ShowUnusableChangedAsync()
    {
        CountFeature("models.hf.show-unusable.toggled");
        if (this.hits is not null) await SearchAsync();
    }

    private void CountSupportRequest() => CountFeature("models.hf.support-request.opened");
}
