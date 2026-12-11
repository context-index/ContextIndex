// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1

namespace ContextIndex.Infrastructure.Storage;

/// <summary>Pins SQLite entries accessed by this operation, up to the configured open database budget.</summary>
internal sealed class SqliteOperationLeases : IDisposable
{
    private readonly AsyncLocal<SqliteOperationLeases?> current;
    private readonly SqliteOperationLeases? parent;
    private readonly int limit;
    private readonly Lock gate = new();
    private HashSet<KnowledgeStorePool.Entry>? entries = [];

    public SqliteOperationLeases(AsyncLocal<SqliteOperationLeases?> current, int limit)
    {
        this.current = current;
        this.parent = current.Value;
        this.limit = limit;
        current.Value = this;
    }

    public void Retain(KnowledgeStorePool.Entry entry)
    {
        lock (this.gate)
        {
            if (this.entries is { } active && active.Count < this.limit && active.Add(entry))
                entry.RetainLease();
        }
    }

    public void Dispose()
    {
        this.current.Value = this.parent;
        HashSet<KnowledgeStorePool.Entry>? retained;
        lock (this.gate)
        {
            retained = this.entries;
            this.entries = null;
        }
        if (retained is null) return;
        foreach (var entry in retained) entry.Release();
    }
}
