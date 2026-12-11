// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261128005753_TokenAnalytics : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ci_token_usage",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Timestamp = table.Column<long>(type: "INTEGER", nullable: false),
                Day = table.Column<int>(type: "INTEGER", nullable: false),
                Channel = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                Operation = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                ProjectId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                UserId = table.Column<string>(type: "TEXT", maxLength: 450, nullable: true),
                ClientKind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                ClientId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                ClientName = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                ReturnedTokens = table.Column<long>(type: "INTEGER", nullable: false),
                NaiveTokens = table.Column<long>(type: "INTEGER", nullable: true),
                EstimationMethod = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                EstimationVersion = table.Column<int>(type: "INTEGER", nullable: false),
                CountingMethod = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                ResultCount = table.Column<int>(type: "INTEGER", nullable: false),
                DurationMs = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_token_usage", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ci_token_usage_daily",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Day = table.Column<int>(type: "INTEGER", nullable: false),
                Channel = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                Operation = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                ProjectId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                UserId = table.Column<string>(type: "TEXT", maxLength: 450, nullable: false),
                ClientKind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                ClientId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                ClientName = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                CountingMethod = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                Calls = table.Column<long>(type: "INTEGER", nullable: false),
                ReturnedTokens = table.Column<long>(type: "INTEGER", nullable: false),
                NaiveTokens = table.Column<long>(type: "INTEGER", nullable: false),
                NaiveCalls = table.Column<long>(type: "INTEGER", nullable: false),
                NaiveReturnedTokens = table.Column<long>(type: "INTEGER", nullable: false),
                Results = table.Column<long>(type: "INTEGER", nullable: false),
                DurationMs = table.Column<long>(type: "INTEGER", nullable: false)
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
