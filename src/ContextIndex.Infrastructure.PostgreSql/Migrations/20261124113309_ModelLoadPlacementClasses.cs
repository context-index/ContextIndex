// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <inheritdoc />
public partial class ModelLoadPlacementClasses : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "LoadChoice",
            table: "ci_chat_model_events",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LoadGpuFit",
            table: "ci_chat_model_events",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "LoadNeededBytes",
            table: "ci_chat_model_events",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LoadOutcome",
            table: "ci_chat_model_events",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "LoadUsableGpus",
            table: "ci_chat_model_events",
            type: "integer",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "LoadChoice",
            table: "ci_chat_model_events");

        migrationBuilder.DropColumn(
            name: "LoadGpuFit",
            table: "ci_chat_model_events");

        migrationBuilder.DropColumn(
            name: "LoadNeededBytes",
            table: "ci_chat_model_events");

        migrationBuilder.DropColumn(
            name: "LoadOutcome",
            table: "ci_chat_model_events");

        migrationBuilder.DropColumn(
            name: "LoadUsableGpus",
            table: "ci_chat_model_events");
    }
}
