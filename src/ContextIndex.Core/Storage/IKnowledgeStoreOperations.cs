// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Storage;

/// <summary>Keeps databases used by successive stages of one search or index run available until the operation ends.</summary>
public interface IKnowledgeStoreOperations
{
    IDisposable BeginOperation();
}
