// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Infrastructure.Sqlite;

/// <summary>
/// Knowledge-store DDL for SQLite (project databases and the shared knowledge tables of the management database).
/// <para><b>Frozen:</b> <see cref="V1"/> is the released version-1 schema; existing databases were created from exactly this text and it
/// must never change (a regression test compares its hash). Schema changes are added to <see cref="Steps"/> (version N to N+1) and
/// <see cref="Storage.KnowledgeSchemaVersion.Current"/> is raised; <see cref="SqliteKnowledgeSchemaManager"/> applies them after a
/// verified backup. The EF Core migration "KnowledgeSchemaV1" keeps its own frozen copy of this text.</para>
/// </summary>
public static class SqliteKnowledgeSchema
{
    /// <summary>Upgrade steps after version 1, in order (the step at index i upgrades version i+1 to i+2).</summary>
    public static IReadOnlyList<Storage.KnowledgeSchemaStep> Steps { get; } = [new(1, V2, RequiresBackup: false), new(2, V3, RequiresBackup: false), new(3, V4, RequiresBackup: false), new(4, V5, RequiresBackup: false), new(5, V6, RequiresBackup: false)];

    /// <summary>
    /// FROZEN version-2 step: no change. Version 2 adds PostgreSQL's FTS5-equivalent keyword index (<c>PostgresKnowledgeSchema.V2</c>);
    /// the version is shared by both providers, so SQLite databases only record it (without a backup: nothing is modified).
    /// </summary>
    public const string V2 = "SELECT 1;";

    /// <summary>
    /// FROZEN version-3 step: covering indexes for the project statistics (dashboards, project lists, the Indexing page). Documents per
    /// kind with their size and newest indexing time, and relations per certainty, were counted from the table rows: SQLite reads a
    /// document's whole content to reach the columns after it, and every relation row, which took 15 to 40 seconds on a project with
    /// 47 000 documents and a million relations. From the indexes the same counts take milliseconds (documents) and well under a
    /// second (relations). Only indexes are added (no data changes, so no backup copy); building them on such a project takes about
    /// half a minute once.
    /// </summary>
    public const string V3 = """
        CREATE INDEX IF NOT EXISTS ix_kn_documents_project_kind_stats ON kn_documents(project_id, kind, size_bytes, indexed_at);
        CREATE INDEX IF NOT EXISTS ix_kn_relations_project_kind_certainty ON kn_relations(project_id, kind, certainty);
        """;

    /// <summary>Version 5 adds the optional analyzer-supplied target project. Existing rows keep their prior resolution rules.</summary>
    public const string V5 = "ALTER TABLE kn_relations ADD COLUMN target_project_id TEXT NULL;";

    /// <summary>Version 6 adds the tokenizer token counts (null: not counted). Existing rows stay without a count.</summary>
    public const string V6 = """
        ALTER TABLE kn_documents ADD COLUMN token_count INTEGER NULL;
        ALTER TABLE kn_embeddings ADD COLUMN token_count INTEGER NULL;
        """;

    /// <summary>
    /// FROZEN version-4 step: indexes for searches on large projects. <c>ix_kn_entities_name_rank</c> (name, project, kind, certainty) lets an
    /// entity lookup by name match and rank its candidates in the index alone and read only the rows of the page it returns (a substring
    /// search over 900 000 entities read every entity row: 17 seconds with a cold cache). <c>ix_kn_chunks_document_hash</c> (document, text
    /// hash) gives a filtered semantic search (kinds, paths, branches) the hashes of the chunks that pass without reading the chunk rows and
    /// their text (22 to 40 seconds with a cold cache on 500 000 chunks). Only indexes are added (no backup copy); building them on such a
    /// project (500 000 chunks, 900 000 entities) takes about a minute once.
    /// </summary>
    public const string V4 = """
        CREATE INDEX IF NOT EXISTS ix_kn_entities_name_rank ON kn_entities(name_lower, project_id, kind, certainty);
        CREATE INDEX IF NOT EXISTS ix_kn_chunks_document_hash ON kn_chunks(document_id, text_hash);
        """;

    /// <summary>FROZEN version-1 schema (idempotent statements; also used to repair a partially created version-1 database).</summary>
    public const string V1 = """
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
}
