// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261124135347_EmbeddingPrefixLength : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // SQLite does not enforce text lengths: the query and passage prefixes (now up to 256 characters) change only the model.
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
