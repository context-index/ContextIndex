// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261210211100_ClientAgentAreas : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "DeletionDueAt",
            table: "ci_client_storage",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Groups",
            table: "ci_client_storage",
            type: "TEXT",
            maxLength: 8000,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "GroupsUpdatedAt",
            table: "ci_client_storage",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "SuspendedAt",
            table: "ci_client_storage",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "SuspendedBy",
            table: "ci_client_storage",
            type: "TEXT",
            maxLength: 256,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "SuspensionReason",
            table: "ci_client_storage",
            type: "TEXT",
            maxLength: 24,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_ci_client_storage_DeletionDueAt",
            table: "ci_client_storage",
            column: "DeletionDueAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_ci_client_storage_DeletionDueAt",
            table: "ci_client_storage");

        migrationBuilder.DropColumn(
            name: "DeletionDueAt",
            table: "ci_client_storage");

        migrationBuilder.DropColumn(
            name: "Groups",
            table: "ci_client_storage");

        migrationBuilder.DropColumn(
            name: "GroupsUpdatedAt",
            table: "ci_client_storage");

        migrationBuilder.DropColumn(
            name: "SuspendedAt",
            table: "ci_client_storage");

        migrationBuilder.DropColumn(
            name: "SuspendedBy",
            table: "ci_client_storage");

        migrationBuilder.DropColumn(
            name: "SuspensionReason",
            table: "ci_client_storage");
    }
}
