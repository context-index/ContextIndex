// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <summary>
/// Knowledge schema version 2 of the shared knowledge tables: the keyword index columns <c>kn_chunks.search_vector</c> and
/// <c>search_tokens</c> (provider-specific SQL; project databases get the same change from <c>PostgresKnowledgeSchema.V2</c>).
/// On tables with chunks only the catalog changes; the store fills the chunks in batches and builds the index concurrently.
/// </summary>
public partial class KnowledgeSchemaV2 : Migration
{
    // FROZEN: the exact SQL this migration runs (PostgresKnowledgeSchema.V2 plus the version). Never edit it (MigrationHistoryTests
    // compares its hash); schema changes belong in a new migration or knowledge schema step (docs/UPGRADING.md).
    private const string FrozenV2 = """
        ALTER TABLE kn_chunks ADD COLUMN IF NOT EXISTS search_vector tsvector NULL;
        ALTER TABLE kn_chunks ADD COLUMN IF NOT EXISTS search_tokens integer NULL;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM kn_chunks) THEN
                INSERT INTO kn_meta(key, value) VALUES ('search_vector_backfill', 'pending') ON CONFLICT (key) DO NOTHING;
            ELSE
                CREATE INDEX IF NOT EXISTS ix_kn_chunks_search_vector ON kn_chunks USING gin (search_vector);
                INSERT INTO kn_meta(key, value) VALUES ('search_vector_backfill', 'done') ON CONFLICT (key) DO NOTHING;
            END IF;
        END $$;
        UPDATE kn_meta SET value = '2' WHERE key = 'schema_version' AND value = '1';
        """;
    private const string FrozenDropV2 = """
        DROP INDEX IF EXISTS ix_kn_chunks_search_vector;
        ALTER TABLE kn_chunks DROP COLUMN IF EXISTS search_tokens;
        ALTER TABLE kn_chunks DROP COLUMN IF EXISTS search_vector;
        DELETE FROM kn_meta WHERE key = 'search_vector_backfill';
        UPDATE kn_meta SET value = '1' WHERE key = 'schema_version' AND value = '2';
        """;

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
