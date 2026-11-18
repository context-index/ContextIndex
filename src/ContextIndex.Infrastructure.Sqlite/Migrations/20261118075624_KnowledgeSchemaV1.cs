using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations
{
    /// <summary>Knowledge tables, FTS5 index and triggers (provider-specific SQL).</summary>
    public partial class KnowledgeSchemaV1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqliteKnowledgeSchema.V1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS kn_chunks_au;
                DROP TRIGGER IF EXISTS kn_chunks_ad;
                DROP TRIGGER IF EXISTS kn_chunks_ai;
                DROP TABLE IF EXISTS kn_chunks_fts;
                DROP TABLE IF EXISTS kn_relations;
                DROP TABLE IF EXISTS kn_entities;
                DROP TABLE IF EXISTS kn_sections;
                DROP TABLE IF EXISTS kn_embeddings;
                DROP TABLE IF EXISTS kn_chunks;
                DROP TABLE IF EXISTS kn_documents;
                DROP TABLE IF EXISTS kn_meta;
                """);
        }
    }
}
