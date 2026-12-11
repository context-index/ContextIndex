// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Infrastructure.Cloud;

/// <summary>Section IDs and localized copy supplied by the signed first-party catalog.</summary>
public sealed record CloudPluginTeaser(IReadOnlyList<string> Extends,
    IReadOnlyDictionary<string, CloudPluginTeaserText> Translations);
