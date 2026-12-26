// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Infrastructure.PostgreSql;

/// <summary>
/// Knowledge-store DDL for PostgreSQL + pgvector. Tables and columns mirror the SQLite schema (timestamps are unix milliseconds) so
/// both providers share the Dapper row mapping.
/// <para><b>Frozen:</b> <see cref="V1"/> is the released version-1 schema and must never change (regression test); schema changes are
/// added to <see cref="Steps"/> together with the SQLite step and <c>KnowledgeSchemaVersion.Current</c>. The EF Core migration
/// "KnowledgeSchemaV1" keeps its own frozen copy.</para>
/// </summary>
public static class PostgresKnowledgeSchema
{
    /// <summary>Upgrade steps after version 1, in order (the step at index i upgrades version i+1 to i+2).</summary>
    public static IReadOnlyList<Storage.KnowledgeSchemaStep> Steps { get; } = [new(1, V2), new(2, V3, RequiresBackup: false), new(3, V4, RequiresBackup: false), new(4, V5, RequiresBackup: false), new(5, V6, RequiresBackup: false)];

    /// <summary>
    /// FROZEN version-2 step: keyword search reads <c>kn_chunks.search_vector</c>, a tsvector the store builds with the SQLite
    /// store's tokenization (<see cref="PostgresFullText"/>), and <c>search_tokens</c>, the chunk's token count (BM25 document
    /// length). The columns are added without a default, so on a database with chunks the step only changes the catalog: the
    /// store fills the existing chunks afterwards in small batches and then builds the GIN index concurrently
    /// (<c>search_vector_backfill</c> is <c>pending</c> until then, and keyword search keeps using the version-1 <c>tsv</c> column).
    /// An empty database gets the index right away.
    /// </summary>
    public const string V2 = """
        ALTER TABLE kn_chunks ADD COLUMN IF NOT EXISTS search_vector tsvector NULL;
        ALTER TABLE kn_chunks ADD COLUMN IF NOT EXISTS search_tokens integer NULL;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM kn_chunks) THEN
                INSERT INTO kn_meta(key, value) VALUES ('search_vector_backfill', 'pending') ON CONFLICT (key) DO NOTHING;
            ELSE
                CREATE INDEX IF NOT EXISTS ix_kn_chunks_search_vector ON kn_chunks USING gin (search_vector);
                INSERT INTO kn_meta(key, value) VALUES ('search_vector_backfill', 'done') ON CONFLICT (key) DO NOTHING;
            END IF;
        END $$;
        """;

    /// <summary>
    /// FROZEN version-3 step: covering indexes for the project statistics, as in SQLite's version 3 (documents per kind with size and newest
    /// indexing time, relations per kind and certainty), so the counts are read from the indexes (index-only scans) instead of the rows.
    /// Only indexes are added: the step needs no operator-confirmed backup.
    /// </summary>
    public const string V3 = """
        CREATE INDEX IF NOT EXISTS ix_kn_documents_project_kind_stats ON kn_documents(project_id, kind) INCLUDE (size_bytes, indexed_at);
        CREATE INDEX IF NOT EXISTS ix_kn_relations_project_kind_certainty ON kn_relations(project_id, kind, certainty);
        """;

    /// <summary>Version 5 adds the optional analyzer-supplied target project. Existing rows keep their prior resolution rules.</summary>
    public const string V5 = "ALTER TABLE kn_relations ADD COLUMN target_project_id text NULL;";

    /// <summary>Version 6 adds the tokenizer token counts (null: not counted). Existing rows stay without a count.</summary>
    public const string V6 = """
        ALTER TABLE kn_documents ADD COLUMN token_count bigint NULL;
        ALTER TABLE kn_embeddings ADD COLUMN token_count integer NULL;
        """;

    /// <summary>
    /// FROZEN version-4 step, the PostgreSQL side of SQLite's version 4: <c>ix_kn_entities_name_rank</c> (name and project, with kind and
    /// certainty) answers exact name lookups and their ranking from the index, and, where the <c>pg_trgm</c> extension can be created (it is
    /// part of PostgreSQL's standard contrib modules), <c>ix_kn_entities_name_trgm</c> lets substring searches of entity names use a trigram
    /// index instead of scanning every entity. Without the extension (or the right to create it) the step still succeeds and name searches
    /// scan as before. Chunk filters of semantic searches run inside PostgreSQL's vector query, so SQLite's chunk index has no counterpart.
    /// Only indexes are added: no operator-confirmed backup is needed.
    /// </summary>
    public const string V4 = """
        CREATE INDEX IF NOT EXISTS ix_kn_entities_name_rank ON kn_entities(name_lower, project_id) INCLUDE (kind, certainty);
        DO $$
        BEGIN
            CREATE EXTENSION IF NOT EXISTS pg_trgm;
            CREATE INDEX IF NOT EXISTS ix_kn_entities_name_trgm ON kn_entities USING gin (name_lower gin_trgm_ops);
        EXCEPTION WHEN OTHERS THEN
            RAISE NOTICE 'pg_trgm is not available (%): entity name searches scan the name index', SQLERRM;
        END $$;
        """;

    /// <summary>DDL that creates a new database at the current version (version 1 plus every step).</summary>
    public static string CreateCurrent => Steps.Count == 0 ? V1
        : V1 + "\n" + string.Join("\n", Steps.Select(s => s.Sql)) +
          $"\nUPDATE kn_meta SET value = '{1 + Steps.Count}' WHERE key = 'schema_version';";

    /// <summary>FROZEN version-1 schema (idempotent statements; also used to repair a partially created version-1 database).</summary>
    public const string V1 = """
        CREATE EXTENSION IF NOT EXISTS vector;

        CREATE TABLE IF NOT EXISTS kn_documents (
            id bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
            project_id text NOT NULL,
            source_id text NOT NULL,
            source_name text NOT NULL,
            path text NOT NULL,
            document_key text NOT NULL,
            title text NOT NULL,
            kind text NOT NULL,
            numbering text NULL,
            language text NULL,
            content text NOT NULL,
            content_hash text NOT NULL,
            size_bytes bigint NOT NULL,
            line_count integer NOT NULL,
            modified_at bigint NULL,
            change_token text NULL,
            git_branch text NULL,
            git_commit text NULL,
            uncommitted boolean NOT NULL DEFAULT false,
            scope text NOT NULL,
            analyzer_fingerprint text NOT NULL,
            analysis_status text NOT NULL,
            indexed_at bigint NOT NULL,
            CONSTRAINT uq_kn_documents_project_source_path UNIQUE (project_id, source_id, path)
        );
        CREATE INDEX IF NOT EXISTS ix_kn_documents_project_kind ON kn_documents(project_id, kind);
        CREATE INDEX IF NOT EXISTS ix_kn_documents_project_path ON kn_documents(project_id, path);
        CREATE INDEX IF NOT EXISTS ix_kn_documents_source ON kn_documents(source_id);

        CREATE TABLE IF NOT EXISTS kn_chunks (
            id bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
            document_id bigint NOT NULL REFERENCES kn_documents(id) ON DELETE CASCADE,
            project_id text NOT NULL,
            ordinal integer NOT NULL,
            start_line integer NOT NULL,
            end_line integer NOT NULL,
            heading_path text NULL,
            text text NOT NULL,
            search_text text NOT NULL,
            text_hash text NOT NULL,
            token_estimate integer NOT NULL,
            tsv tsvector GENERATED ALWAYS AS (to_tsvector('simple'::regconfig, search_text)) STORED
        );
        CREATE INDEX IF NOT EXISTS ix_kn_chunks_document ON kn_chunks(document_id);
        CREATE INDEX IF NOT EXISTS ix_kn_chunks_project_hash ON kn_chunks(project_id, text_hash);
        CREATE INDEX IF NOT EXISTS ix_kn_chunks_hash ON kn_chunks(text_hash);
        CREATE INDEX IF NOT EXISTS ix_kn_chunks_tsv ON kn_chunks USING gin (tsv);

        CREATE TABLE IF NOT EXISTS kn_embeddings (
            id bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
            model_key text NOT NULL,
            text_hash text NOT NULL,
            dimensions integer NOT NULL,
            embedding vector NOT NULL,
            created_at bigint NOT NULL,
            CONSTRAINT uq_kn_embeddings_model_hash UNIQUE (model_key, text_hash)
        );
        CREATE INDEX IF NOT EXISTS ix_kn_embeddings_model_id ON kn_embeddings(model_key, id);
        CREATE INDEX IF NOT EXISTS ix_kn_embeddings_hash ON kn_embeddings(text_hash);

        CREATE TABLE IF NOT EXISTS kn_sections (
            id bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
            document_id bigint NOT NULL REFERENCES kn_documents(id) ON DELETE CASCADE,
            project_id text NOT NULL,
            source_id text NOT NULL,
            numbering text NULL,
            title text NOT NULL,
            level integer NOT NULL,
            start_line integer NOT NULL,
            end_line integer NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_kn_sections_project ON kn_sections(project_id, numbering);
        CREATE INDEX IF NOT EXISTS ix_kn_sections_document ON kn_sections(document_id);

        CREATE TABLE IF NOT EXISTS kn_entities (
            id bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
            document_id bigint NOT NULL REFERENCES kn_documents(id) ON DELETE CASCADE,
            project_id text NOT NULL,
            key text NOT NULL,
            kind text NOT NULL,
            name text NOT NULL,
            name_lower text NOT NULL,
            qualified_name text NULL,
            container_key text NULL,
            start_line integer NOT NULL,
            end_line integer NOT NULL,
            certainty integer NOT NULL,
            signature text NULL,
            description text NULL,
            properties text NULL,
            origin text NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_kn_entities_key ON kn_entities(key, project_id);
        CREATE INDEX IF NOT EXISTS ix_kn_entities_name ON kn_entities(name_lower, project_id);
        CREATE INDEX IF NOT EXISTS ix_kn_entities_container ON kn_entities(container_key);
        CREATE INDEX IF NOT EXISTS ix_kn_entities_document ON kn_entities(document_id, origin);
        CREATE INDEX IF NOT EXISTS ix_kn_entities_project_kind ON kn_entities(project_id, kind);

        CREATE TABLE IF NOT EXISTS kn_relations (
            id bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
            document_id bigint NOT NULL REFERENCES kn_documents(id) ON DELETE CASCADE,
            project_id text NOT NULL,
            from_key text NOT NULL,
            to_key text NOT NULL,
            kind text NOT NULL,
            certainty integer NOT NULL,
            line integer NOT NULL,
            description text NULL,
            properties text NULL,
            origin text NOT NULL,
            resolved_key text NULL,
            resolved_project_id text NULL,
            resolution text NOT NULL DEFAULT 'pending'
        );
        CREATE INDEX IF NOT EXISTS ix_kn_relations_from ON kn_relations(from_key, project_id);
        CREATE INDEX IF NOT EXISTS ix_kn_relations_to ON kn_relations(to_key, project_id);
        CREATE INDEX IF NOT EXISTS ix_kn_relations_target ON kn_relations((COALESCE(resolved_key, to_key)));
        CREATE INDEX IF NOT EXISTS ix_kn_relations_document ON kn_relations(document_id, origin);
        CREATE INDEX IF NOT EXISTS ix_kn_relations_project ON kn_relations(project_id, resolution);

        CREATE TABLE IF NOT EXISTS kn_meta (
            key text PRIMARY KEY,
            value text NOT NULL
        );
        INSERT INTO kn_meta(key, value) VALUES ('generation', '0') ON CONFLICT (key) DO NOTHING;
        INSERT INTO kn_meta(key, value) VALUES ('schema_version', '1') ON CONFLICT (key) DO NOTHING;
        """;

    /// <summary>Reverts <see cref="V1"/> (the vector extension is left installed; other objects may use it).</summary>
    public const string DropV1 = """
        DROP TABLE IF EXISTS kn_relations;
        DROP TABLE IF EXISTS kn_entities;
        DROP TABLE IF EXISTS kn_sections;
        DROP TABLE IF EXISTS kn_embeddings;
        DROP TABLE IF EXISTS kn_chunks;
        DROP TABLE IF EXISTS kn_documents;
        DROP TABLE IF EXISTS kn_meta;
        """;
}
