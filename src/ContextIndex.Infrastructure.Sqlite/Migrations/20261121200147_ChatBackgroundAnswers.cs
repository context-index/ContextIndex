// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class ChatBackgroundAnswers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "AnswerStartedAt",
                table: "ci_chat_conversations",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "LastAnswerAt",
                table: "ci_chat_conversations",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastAnswerStatus",
                table: "ci_chat_conversations",
                type: "TEXT",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "LastViewedAt",
                table: "ci_chat_conversations",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PartialAnswer",
                table: "ci_chat_conversations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PartialProjectIdsJson",
                table: "ci_chat_conversations",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AnswerStartedAt",
                table: "ci_chat_conversations");

            migrationBuilder.DropColumn(
                name: "LastAnswerAt",
                table: "ci_chat_conversations");

            migrationBuilder.DropColumn(
                name: "LastAnswerStatus",
                table: "ci_chat_conversations");

            migrationBuilder.DropColumn(
                name: "LastViewedAt",
                table: "ci_chat_conversations");

            migrationBuilder.DropColumn(
                name: "PartialAnswer",
                table: "ci_chat_conversations");

            migrationBuilder.DropColumn(
                name: "PartialProjectIdsJson",
                table: "ci_chat_conversations");
        }
    }
}
