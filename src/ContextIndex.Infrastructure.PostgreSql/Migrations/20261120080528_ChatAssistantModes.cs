// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations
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
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MemoryJson",
                table: "ci_chat_messages",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MemoryProposal",
                table: "ci_chat_messages",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WebSourcesJson",
                table: "ci_chat_messages",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Memory",
                table: "ci_chat_conversations",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MemoryEnabled",
                table: "ci_chat_conversations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "MemoryUpdatedAt",
                table: "ci_chat_conversations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                // Existing conversations keep searching their projects (the behavior before this migration).
                name: "ProjectSearch",
                table: "ci_chat_conversations",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "WebSearch",
                table: "ci_chat_conversations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ci_chat_user_settings",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    LastModel = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    MemoryEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    Memory = table.Column<string>(type: "text", nullable: true),
                    MemoryUpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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
