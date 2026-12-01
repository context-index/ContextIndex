// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261126182344_ProjectResourceLimits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "CpuLimitPercent",
            table: "ci_projects",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "GpuLimitPercent",
            table: "ci_projects",
            type: "integer",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CpuLimitPercent",
            table: "ci_projects");

        migrationBuilder.DropColumn(
            name: "GpuLimitPercent",
            table: "ci_projects");
    }
}
