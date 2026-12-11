// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Settings;

/// <summary>Locations of application-owned data. Nothing here ever points into indexed source folders.</summary>
public interface IDataPaths
{
    string DataDirectory { get; }
    string ModelsDirectory { get; }
    string GitMirrorsDirectory { get; }
    string PluginsDirectory { get; }
    string KeysDirectory { get; }
    string ReportsDirectory { get; }
}
