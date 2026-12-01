// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations
{
    /// <summary>Knowledge tables, FTS5 index and triggers (provider-specific SQL).</summary>
    public partial class KnowledgeSchemaV1 : Migration
    {
        // FROZEN: the exact SQL this migration ran when it was released. Never edit it (MigrationHistoryTests compares its hash);
        // schema changes belong in a new migration or knowledge schema step (docs/UPGRADING.md).
        private const string FrozenV1 = """
        CREATE TABLE IF NOT EXISTS kn_documents (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            project_id TEXT NOT NULL,
            source_id TEXT NOT NULL,
            source_name TEXT NOT NULL,
            path TEXT NOT NULL,
            document_key TEXT NOT NULL,
            title TEXT NOT NULL,
            kind TEXT NOT NULL,
            numbering TEXT NULL,
            language TEXT NULL,
            content TEXT NOT NULL,
            content_hash TEXT NOT NULL,
            size_bytes INTEGER NOT NULL,
            line_count INTEGER NOT NULL,
            modified_at INTEGER NULL,
            change_token TEXT NULL,
            git_branch TEXT NULL,
            git_commit TEXT NULL,
            uncommitted INTEGER NOT NULL DEFAULT 0,
            scope TEXT NOT NULL,
            analyzer_fingerprint TEXT NOT NULL,
            analysis_status TEXT NOT NULL,
            indexed_at INTEGER NOT NULL,
            UNIQUE (project_id, source_id, path)
        );
        CREATE INDEX IF NOT EXISTS ix_kn_documents_project_kind ON kn_documents(project_id, kind);
        CREATE INDEX IF NOT EXISTS ix_kn_documents_project_path ON kn_documents(project_id, path);

        CREATE TABLE IF NOT EXISTS kn_chunks (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            document_id INTEGER NOT NULL REFERENCES kn_documents(id) ON DELETE CASCADE,
            project_id TEXT NOT NULL,
            ordinal INTEGER NOT NULL,
            start_line INTEGER NOT NULL,
            end_line INTEGER NOT NULL,
            heading_path TEXT NULL,
            text TEXT NOT NULL,
            search_text TEXT NOT NULL,
            text_hash TEXT NOT NULL,
            token_estimate INTEGER NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_kn_chunks_document ON kn_chunks(document_id);
        CREATE INDEX IF NOT EXISTS ix_kn_chunks_project_hash ON kn_chunks(project_id, text_hash);
        CREATE INDEX IF NOT EXISTS ix_kn_chunks_hash ON kn_chunks(text_hash);

        CREATE VIRTUAL TABLE IF NOT EXISTS kn_chunks_fts USING fts5(
            search_text, content='kn_chunks', content_rowid='id', tokenize='unicode61 remove_diacritics 2');
        CREATE TRIGGER IF NOT EXISTS kn_chunks_ai AFTER INSERT ON kn_chunks BEGIN
            INSERT INTO kn_chunks_fts(rowid, search_text) VALUES (new.id, new.search_text);
        END;
        CREATE TRIGGER IF NOT EXISTS kn_chunks_ad AFTER DELETE ON kn_chunks BEGIN
            INSERT INTO kn_chunks_fts(kn_chunks_fts, rowid, search_text) VALUES ('delete', old.id, old.search_text);
        END;
        CREATE TRIGGER IF NOT EXISTS kn_chunks_au AFTER UPDATE OF search_text ON kn_chunks BEGIN
            INSERT INTO kn_chunks_fts(kn_chunks_fts, rowid, search_text) VALUES ('delete', old.id, old.search_text);
            INSERT INTO kn_chunks_fts(rowid, search_text) VALUES (new.id, new.search_text);
        END;

        CREATE TABLE IF NOT EXISTS kn_embeddings (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            model_key TEXT NOT NULL,
            text_hash TEXT NOT NULL,
            dimensions INTEGER NOT NULL,
            vector BLOB NOT NULL,
            created_at INTEGER NOT NULL,
            UNIQUE (model_key, text_hash)
        );
        CREATE INDEX IF NOT EXISTS ix_kn_embeddings_model_id ON kn_embeddings(model_key, id);

        CREATE TABLE IF NOT EXISTS kn_sections (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            document_id INTEGER NOT NULL REFERENCES kn_documents(id) ON DELETE CASCADE,
            project_id TEXT NOT NULL,
            source_id TEXT NOT NULL,
            numbering TEXT NULL,
            title TEXT NOT NULL,
            level INTEGER NOT NULL,
            start_line INTEGER NOT NULL,
            end_line INTEGER NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_kn_sections_project ON kn_sections(project_id, numbering);
        CREATE INDEX IF NOT EXISTS ix_kn_sections_document ON kn_sections(document_id);

        CREATE TABLE IF NOT EXISTS kn_entities (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            document_id INTEGER NOT NULL REFERENCES kn_documents(id) ON DELETE CASCADE,
            project_id TEXT NOT NULL,
            key TEXT NOT NULL,
            kind TEXT NOT NULL,
            name TEXT NOT NULL,
            name_lower TEXT NOT NULL,
            qualified_name TEXT NULL,
            container_key TEXT NULL,
            start_line INTEGER NOT NULL,
            end_line INTEGER NOT NULL,
            certainty INTEGER NOT NULL,
            signature TEXT NULL,
            description TEXT NULL,
            properties TEXT NULL,
            origin TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_kn_entities_key ON kn_entities(key, project_id);
        CREATE INDEX IF NOT EXISTS ix_kn_entities_name ON kn_entities(name_lower, project_id);
        CREATE INDEX IF NOT EXISTS ix_kn_entities_container ON kn_entities(container_key);
        CREATE INDEX IF NOT EXISTS ix_kn_entities_document ON kn_entities(document_id, origin);
        CREATE INDEX IF NOT EXISTS ix_kn_entities_project_kind ON kn_entities(project_id, kind);

        CREATE TABLE IF NOT EXISTS kn_relations (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            document_id INTEGER NOT NULL REFERENCES kn_documents(id) ON DELETE CASCADE,
            project_id TEXT NOT NULL,
            from_key TEXT NOT NULL,
            to_key TEXT NOT NULL,
            kind TEXT NOT NULL,
            certainty INTEGER NOT NULL,
            line INTEGER NOT NULL,
            description TEXT NULL,
            properties TEXT NULL,
            origin TEXT NOT NULL,
            resolved_key TEXT NULL,
            resolved_project_id TEXT NULL,
            resolution TEXT NOT NULL DEFAULT 'pending'
        );
        CREATE INDEX IF NOT EXISTS ix_kn_relations_from ON kn_relations(from_key, project_id);
        CREATE INDEX IF NOT EXISTS ix_kn_relations_to ON kn_relations(to_key, project_id);
        CREATE INDEX IF NOT EXISTS ix_kn_relations_target ON kn_relations(COALESCE(resolved_key, to_key));
        CREATE INDEX IF NOT EXISTS ix_kn_relations_document ON kn_relations(document_id, origin);
        CREATE INDEX IF NOT EXISTS ix_kn_relations_project ON kn_relations(project_id, resolution);

        CREATE TABLE IF NOT EXISTS kn_meta (
            key TEXT PRIMARY KEY,
            value TEXT NOT NULL
        );
        INSERT OR IGNORE INTO kn_meta(key, value) VALUES ('generation', '0');
        INSERT OR IGNORE INTO kn_meta(key, value) VALUES ('schema_version', '1');
        """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FrozenV1);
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
