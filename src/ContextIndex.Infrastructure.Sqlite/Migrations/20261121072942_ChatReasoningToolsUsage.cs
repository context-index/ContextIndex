// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class ChatReasoningToolsUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProjectDataJson",
                table: "ci_chat_messages",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reasoning",
                table: "ci_chat_messages",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReasoningMs",
                table: "ci_chat_messages",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "ShowReasoning",
                table: "ci_chat_conversations",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ci_chat_usage",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Timestamp = table.Column<long>(type: "INTEGER", nullable: false),
                    UserId = table.Column<string>(type: "TEXT", maxLength: 450, nullable: false),
                    ConversationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MessageId = table.Column<long>(type: "INTEGER", nullable: true),
                    Model = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Channel = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    NewConversation = table.Column<bool>(type: "INTEGER", nullable: false),
                    Regenerated = table.Column<bool>(type: "INTEGER", nullable: false),
                    ProjectSearch = table.Column<bool>(type: "INTEGER", nullable: false),
                    Reasoning = table.Column<bool>(type: "INTEGER", nullable: false),
                    PromptTokens = table.Column<int>(type: "INTEGER", nullable: false),
                    CompletionTokens = table.Column<int>(type: "INTEGER", nullable: false),
                    DurationMs = table.Column<int>(type: "INTEGER", nullable: false),
                    FirstTokenMs = table.Column<int>(type: "INTEGER", nullable: false),
                    ToolCalls = table.Column<int>(type: "INTEGER", nullable: false),
                    WebSearches = table.Column<int>(type: "INTEGER", nullable: false),
                    Feedback = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ci_chat_usage", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ci_chat_usage_MessageId",
                table: "ci_chat_usage",
                column: "MessageId");

            migrationBuilder.CreateIndex(
                name: "IX_ci_chat_usage_Timestamp",
                table: "ci_chat_usage",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_ci_chat_usage_UserId_Timestamp",
                table: "ci_chat_usage",
                columns: new[] { "UserId", "Timestamp" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ci_chat_usage");

            migrationBuilder.DropColumn(
                name: "ProjectDataJson",
                table: "ci_chat_messages");

            migrationBuilder.DropColumn(
                name: "Reasoning",
                table: "ci_chat_messages");

            migrationBuilder.DropColumn(
                name: "ReasoningMs",
                table: "ci_chat_messages");

            migrationBuilder.DropColumn(
                name: "ShowReasoning",
                table: "ci_chat_conversations");
        }
    }
}
