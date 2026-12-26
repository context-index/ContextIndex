// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <summary>Adds the nullable tokenizer token counts to the shared knowledge tables.</summary>
[DbContext(typeof(ContextIndexDbContext))]
[Migration("20261226120001_KnowledgeSchemaV6")]
public sealed class _20261226120001_KnowledgeSchemaV6 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE kn_documents ADD COLUMN token_count bigint NULL;
        ALTER TABLE kn_embeddings ADD COLUMN token_count integer NULL;
        UPDATE kn_meta SET value = '6' WHERE key = 'schema_version' AND value = '5';
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE kn_documents DROP COLUMN token_count;
        ALTER TABLE kn_embeddings DROP COLUMN token_count;
        UPDATE kn_meta SET value = '5' WHERE key = 'schema_version' AND value = '6';
        """);
}
