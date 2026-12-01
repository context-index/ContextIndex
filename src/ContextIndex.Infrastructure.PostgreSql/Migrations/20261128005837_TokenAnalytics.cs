// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261128005837_TokenAnalytics : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ci_token_usage",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Day = table.Column<int>(type: "integer", nullable: false),
                Channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Operation = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                ProjectId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                UserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                ClientKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                ClientId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                ClientName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                ReturnedTokens = table.Column<long>(type: "bigint", nullable: false),
                NaiveTokens = table.Column<long>(type: "bigint", nullable: true),
                EstimationMethod = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                EstimationVersion = table.Column<int>(type: "integer", nullable: false),
                CountingMethod = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                ResultCount = table.Column<int>(type: "integer", nullable: false),
                DurationMs = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_token_usage", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ci_token_usage_daily",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Day = table.Column<int>(type: "integer", nullable: false),
                Channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Operation = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                ProjectId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                UserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                ClientKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                ClientId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                ClientName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                CountingMethod = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Calls = table.Column<long>(type: "bigint", nullable: false),
                ReturnedTokens = table.Column<long>(type: "bigint", nullable: false),
                NaiveTokens = table.Column<long>(type: "bigint", nullable: false),
                NaiveCalls = table.Column<long>(type: "bigint", nullable: false),
                NaiveReturnedTokens = table.Column<long>(type: "bigint", nullable: false),
                Results = table.Column<long>(type: "bigint", nullable: false),
                DurationMs = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_token_usage_daily", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ci_token_usage_Day_Id",
            table: "ci_token_usage",
            columns: new[] { "Day", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_ci_token_usage_UserId_Day",
            table: "ci_token_usage",
            columns: new[] { "UserId", "Day" });

        migrationBuilder.CreateIndex(
            name: "IX_ci_token_usage_daily_Day",
            table: "ci_token_usage_daily",
            column: "Day");

        migrationBuilder.CreateIndex(
            name: "IX_ci_token_usage_daily_UserId_Day",
            table: "ci_token_usage_daily",
            columns: new[] { "UserId", "Day" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ci_token_usage");

        migrationBuilder.DropTable(
            name: "ci_token_usage_daily");
    }
}
