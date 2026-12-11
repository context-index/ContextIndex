// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.Indexing.Pipeline;

/// <summary>
/// Optional resource budget for indexing: the pipeline awaits it before reading each changed file, so an implementation
/// can delay indexing while the process exceeds its CPU or memory budget. Not registered by default (no throttling).
/// </summary>
public interface IIndexingThrottle
{
    ValueTask WaitAsync(CancellationToken cancellationToken);
}
