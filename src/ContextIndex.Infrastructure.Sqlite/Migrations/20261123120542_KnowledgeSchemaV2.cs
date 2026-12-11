// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations;

/// <summary>
/// Knowledge schema version 2 of the shared knowledge tables. Version 2 changes only PostgreSQL's keyword index; SQLite records the
/// version (as <c>SqliteKnowledgeSchema.V2</c> does in project databases).
/// </summary>
public partial class KnowledgeSchemaV2 : Migration
{
    // FROZEN: the exact SQL this migration runs. Never edit it (MigrationHistoryTests compares its hash).
    private const string FrozenV2 = "UPDATE kn_meta SET value = '2' WHERE key = 'schema_version' AND value = '1';";
    private const string FrozenDropV2 = "UPDATE kn_meta SET value = '1' WHERE key = 'schema_version' AND value = '2';";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(FrozenV2);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(FrozenDropV2);
    }
}
