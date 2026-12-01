// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>
/// The knowledge tables inside the management database (storage slot 0). Projects without a dedicated database live here:
/// installations created before per-project databases and projects placed here in compatibility mode.
/// </summary>
public sealed class SharedKnowledgeStore(IKnowledgeStore store, DatabaseProvider provider)
{
    public IKnowledgeStore Store { get; } = store;
    public DatabaseProvider Provider { get; } = provider;
    public StorageProviderKind ProviderKind => Provider == DatabaseProvider.PostgreSql ? StorageProviderKind.PostgreSql : StorageProviderKind.Sqlite;
}
