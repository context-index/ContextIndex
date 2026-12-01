// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>
/// "Get or create" for rows with a natural key (one row per user, per user and type, ...) without a check-then-insert race: the row is
/// inserted with <c>INSERT ... ON CONFLICT (key) DO NOTHING</c> - one atomic statement on SQLite and PostgreSQL - so requests that create
/// it at the same time neither fail on the unique key nor overwrite each other; the caller then reads the stored row.
/// </summary>
internal static class KeyedInsert
{
    /// <summary>
    /// Inserts <paramref name="row"/> unless a row with its primary key exists; true when this call inserted it. The statement runs at once
    /// (in the current transaction, if any) and does not use the change tracker: pending changes are neither saved nor discarded. Every
    /// mapped column with a value is written (through the column's value converter); null values are left to the column's default.
    /// </summary>
    public static async Task<bool> InsertIfMissingAsync<TEntity>(DbContext db, TEntity row, CancellationToken cancellationToken) where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(row);
        var type = db.Model.FindEntityType(typeof(TEntity)) ?? throw new InvalidOperationException($"{typeof(TEntity).Name} is not mapped.");
        var key = type.FindPrimaryKey() ?? throw new InvalidOperationException($"{typeof(TEntity).Name} has no primary key.");
        var table = StoreObjectIdentifier.Table(type.GetTableName() ?? throw new InvalidOperationException($"{typeof(TEntity).Name} has no table."), type.GetSchema());
        var sql = db.GetService<ISqlGenerationHelper>();
        var columns = new List<string>();
        var values = new List<object>();
        foreach (var property in type.GetProperties())
        {
            if (property.IsShadowProperty()) continue;
            var value = property.GetGetter().GetClrValue(row);
            if (value is not null && property.GetTypeMapping().Converter is { } converter) value = converter.ConvertToProvider(value);
            if (value is null) continue;
            columns.Add(sql.DelimitIdentifier(Column(property, table)));
            values.Add(value);
        }
        var keyColumns = key.Properties.Select(p => sql.DelimitIdentifier(Column(p, table)));
        var statement = $"INSERT INTO {sql.DelimitIdentifier(table.Name, table.Schema)} ({string.Join(", ", columns)}) "
                        + $"VALUES ({string.Join(", ", values.Select((_, i) => "{" + i + "}"))}) "
                        + $"ON CONFLICT ({string.Join(", ", keyColumns)}) DO NOTHING";
        return await db.Database.ExecuteSqlRawAsync(statement, values, cancellationToken) > 0;
    }

    private static string Column(IProperty property, StoreObjectIdentifier table) =>
        property.GetColumnName(table) ?? throw new InvalidOperationException($"{property.DeclaringType.DisplayName()}.{property.Name} has no column.");
}
