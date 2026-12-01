// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class ChatAssistantModes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AttributionJson",
                table: "ci_chat_messages",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MemoryJson",
                table: "ci_chat_messages",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MemoryProposal",
                table: "ci_chat_messages",
                type: "TEXT",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WebSourcesJson",
                table: "ci_chat_messages",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Memory",
                table: "ci_chat_conversations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MemoryEnabled",
                table: "ci_chat_conversations",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "MemoryUpdatedAt",
                table: "ci_chat_conversations",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                // Existing conversations keep searching their projects (the behavior before this migration).
                name: "ProjectSearch",
                table: "ci_chat_conversations",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "WebSearch",
                table: "ci_chat_conversations",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ci_chat_user_settings",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "TEXT", maxLength: 450, nullable: false),
                    LastModel = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    MemoryEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Memory = table.Column<string>(type: "TEXT", nullable: true),
                    MemoryUpdatedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ci_chat_user_settings", x => x.UserId);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ci_chat_user_settings");

            migrationBuilder.DropColumn(
                name: "AttributionJson",
                table: "ci_chat_messages");

            migrationBuilder.DropColumn(
                name: "MemoryJson",
                table: "ci_chat_messages");

            migrationBuilder.DropColumn(
                name: "MemoryProposal",
                table: "ci_chat_messages");

            migrationBuilder.DropColumn(
                name: "WebSourcesJson",
                table: "ci_chat_messages");

            migrationBuilder.DropColumn(
                name: "Memory",
                table: "ci_chat_conversations");

            migrationBuilder.DropColumn(
                name: "MemoryEnabled",
                table: "ci_chat_conversations");

            migrationBuilder.DropColumn(
                name: "MemoryUpdatedAt",
                table: "ci_chat_conversations");

            migrationBuilder.DropColumn(
                name: "ProjectSearch",
                table: "ci_chat_conversations");

            migrationBuilder.DropColumn(
                name: "WebSearch",
                table: "ci_chat_conversations");
        }
    }
}
