// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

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
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Model = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Actor = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                Detail = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                Minutes = table.Column<int>(type: "integer", nullable: true),
                Schedule = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                ForModel = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                LoadMs = table.Column<int>(type: "integer", nullable: true),
                InstanceId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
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
