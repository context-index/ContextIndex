// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Web.Components.Pages.Admin;

namespace ContextIndex.Web.Tests;

public sealed class ModelCatalogListTests
{
    private static readonly IReadOnlyList<CatalogModel> Catalog = ModelCatalog.Models;

    [Fact]
    public void A_not_downloaded_model_is_shown_even_when_every_other_model_is_downloaded()
    {
        var notDownloaded = Catalog[^1];
        bool IsDownloaded(CatalogModel m) => m.Id != notDownloaded.Id;

        var visible = ModelsPage.VisibleCatalogModels(Catalog, IsDownloaded, downloadedShown: 0).ToList();

        Assert.Contains(visible, m => m.Id == notDownloaded.Id);
        Assert.Equal(notDownloaded.Id, visible[0].Id);
    }

    [Fact]
    public void The_downloaded_list_is_capped_and_load_more_reveals_the_rest()
    {
        var downloaded = Catalog.Take(Catalog.Count - 1).ToList();
        bool IsDownloaded(CatalogModel m) => downloaded.Any(d => d.Id == m.Id);

        var firstPage = ModelsPage.VisibleCatalogModels(Catalog, IsDownloaded, downloadedShown: 2).ToList();
        Assert.Equal(1 + 2, firstPage.Count);

        var afterLoadMore = ModelsPage.VisibleCatalogModels(Catalog, IsDownloaded, downloadedShown: 2 + ModelsPage.DownloadedModelsPageSize).ToList();
        Assert.Equal(1 + Math.Min(downloaded.Count, 2 + ModelsPage.DownloadedModelsPageSize), afterLoadMore.Count);
    }
}
