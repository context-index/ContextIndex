using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261125202523_IndexDiagnosticSeverityIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_ci_index_diagnostics_ProjectId_Severity_Id",
            table: "ci_index_diagnostics",
            columns: new[] { "ProjectId", "Severity", "Id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_ci_index_diagnostics_ProjectId_Severity_Id",
            table: "ci_index_diagnostics");
    }
}
