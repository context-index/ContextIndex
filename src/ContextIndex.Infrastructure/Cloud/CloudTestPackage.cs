// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Infrastructure.Cloud;

/// <summary>The restricted artifact selected from the linked account's catalog.</summary>
public sealed record CloudTestPackage(string PluginId, string Version, string ArtifactId);
