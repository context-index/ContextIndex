// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations;

/// <inheritdoc />
public partial class RecoveryCodes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "RecoveryCodesRequired",
            table: "AspNetUsers",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "ci_recovery_codes",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<string>(type: "TEXT", maxLength: 450, nullable: false),
                Hash = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                BatchId = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UsedAt = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_recovery_codes", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ci_recovery_codes_UserId",
            table: "ci_recovery_codes",
            column: "UserId");

        // Local accounts that existed before recovery codes save a set at their next sign-in (accounts of an identity provider never need one).
        migrationBuilder.Sql(@"UPDATE ""AspNetUsers"" SET ""RecoveryCodesRequired"" = 1 WHERE ""ExternalProvider"" IS NULL;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ci_recovery_codes");

        migrationBuilder.DropColumn(
            name: "RecoveryCodesRequired",
            table: "AspNetUsers");
    }
}
