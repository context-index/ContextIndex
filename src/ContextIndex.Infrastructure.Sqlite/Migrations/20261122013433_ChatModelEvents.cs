// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations;

/// <inheritdoc />
public partial class ChatModelEvents : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ci_chat_model_events",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                At = table.Column<long>(type: "INTEGER", nullable: false),
                Model = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                Kind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                Actor = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                Reason = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                Detail = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                Minutes = table.Column<int>(type: "INTEGER", nullable: true),
                Schedule = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                ForModel = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                LoadMs = table.Column<int>(type: "INTEGER", nullable: true),
                InstanceId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_chat_model_events", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ci_chat_model_events_At",
            table: "ci_chat_model_events",
            column: "At");

        migrationBuilder.CreateIndex(
            name: "IX_ci_chat_model_events_Kind_At",
            table: "ci_chat_model_events",
            columns: new[] { "Kind", "At" });

        migrationBuilder.CreateIndex(
            name: "IX_ci_chat_model_events_Model_At",
            table: "ci_chat_model_events",
            columns: new[] { "Model", "At" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ci_chat_model_events");
    }
}
