using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations
{
    /// <summary>Knowledge tables, tsvector/GIN full-text index and the pgvector extension (provider-specific SQL).</summary>
    public partial class KnowledgeSchemaV1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(PostgresKnowledgeSchema.V1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(PostgresKnowledgeSchema.DropV1);
        }
    }
}
