// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <summary>Adds the tokenizer-counted part of the token analytics baseline (0 for earlier records: all estimated).</summary>
[DbContext(typeof(ContextIndexDbContext))]
[Migration("20261226120101_TokenBaselineCounts")]
public sealed class _20261226120101_TokenBaselineCounts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(name: "NaiveCountedTokens", table: "ci_token_usage", type: "bigint", nullable: false, defaultValue: 0L);
        migrationBuilder.AddColumn<long>(name: "NaiveCountedTokens", table: "ci_token_usage_daily", type: "bigint", nullable: false, defaultValue: 0L);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "NaiveCountedTokens", table: "ci_token_usage");
        migrationBuilder.DropColumn(name: "NaiveCountedTokens", table: "ci_token_usage_daily");
    }
}
