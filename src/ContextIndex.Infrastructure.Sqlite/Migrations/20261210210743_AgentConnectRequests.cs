// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261210210743_AgentConnectRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ci_agent_connect_requests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                DeviceCodeHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                UserCodeHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                DeviceName = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Platform = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                OsDescription = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                AgentVersion = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                RequestIp = table.Column<string>(type: "TEXT", maxLength: 45, nullable: true),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ExpiresAt = table.Column<long>(type: "INTEGER", nullable: false),
                IntervalSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                LastPolledAt = table.Column<long>(type: "INTEGER", nullable: true),
                State = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                DecidedByUserId = table.Column<string>(type: "TEXT", maxLength: 450, nullable: true),
                DecidedAt = table.Column<long>(type: "INTEGER", nullable: true),
                DeviceId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_agent_connect_requests", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ci_agent_connect_requests_DeviceCodeHash",
            table: "ci_agent_connect_requests",
            column: "DeviceCodeHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ci_agent_connect_requests_ExpiresAt",
            table: "ci_agent_connect_requests",
            column: "ExpiresAt");

        migrationBuilder.CreateIndex(
            name: "IX_ci_agent_connect_requests_UserCodeHash",
            table: "ci_agent_connect_requests",
            column: "UserCodeHash",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ci_agent_connect_requests");
    }
}
