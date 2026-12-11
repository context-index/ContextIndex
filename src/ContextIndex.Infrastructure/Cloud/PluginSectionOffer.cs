// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Extensions;

namespace ContextIndex.Infrastructure.Cloud;

public sealed record PluginSectionOffer(string Id, string Name, string StoreUrl, string CatalogOrigin,
    IReadOnlyDictionary<string, CloudPluginTeaserText> Translations, PluginCatalogImage? Logo, IReadOnlyList<PluginCatalogImage> Screenshots);
