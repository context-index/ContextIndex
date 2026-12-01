// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;

namespace ContextIndex.Infrastructure.Plugins;

public sealed record PluginLifecycleContribution(
    string Point, string Key, string Title, bool Selected, bool InUse, IReadOnlyList<UiContributionView> Items);
