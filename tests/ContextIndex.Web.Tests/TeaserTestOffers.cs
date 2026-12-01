// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Cloud;

namespace ContextIndex.Web.Tests;

internal sealed class TeaserTestOffers : IPluginOffers
{
    public Task<PluginOffer?> FindAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken) => Task.FromResult<PluginOffer?>(null);

    public Task<IReadOnlyList<PluginSectionOffer>> ForSectionAsync(AccessScope scope, string section, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PluginSectionOffer>>([new("demo", "Demo", "https://store.example.org/store/demo", "https://store.example.org",
            new Dictionary<string, CloudPluginTeaserText> { ["en"] = new("Catalog overview", ["Screenshots"]), ["ar"] = new("نظرة عامة", ["لقطات الشاشة"]) }, null, [])]);

    public Task DismissAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken) => Task.CompletedTask;
}
