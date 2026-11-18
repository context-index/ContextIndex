# Database providers

| | SQLite (default) | PostgreSQL + pgvector |
|---|---|---|
| Setup | none (file in the data directory) | PostgreSQL 15+ with the `vector` extension |
| Full-text | FTS5 (BM25), identifier-aware | `tsvector` (`simple` config) + GIN |
| Vectors | exact in-process SIMD search (cached, incremental) | pgvector, HNSW index per embedding model |
| Concurrency | WAL readers, one writer | concurrent indexing and search |
| Use case | individual developers, small teams | central team deployments, large corpora |

Schema versioning uses EF Core migrations per provider (`src/ContextIndex.Infrastructure.*/Migrations`); they are applied
automatically at startup (or with `contextindex migrate`).

## Selecting a provider

- **UI:** *Administration → Database* (choose provider, enter and test the connection string, save). The connection string is
  encrypted at rest with ASP.NET Core Data Protection. **A restart is required.**
- **Configuration (takes precedence):** `ContextIndex__Database__Provider=PostgreSql` and
  `ContextIndex__Database__ConnectionString="Host=...;Database=contextindex;Username=...;Password=..."`.

## Switching providers — what happens to the data

Switching **does not migrate data automatically**. The new database starts empty. Recommended workflow:

1. Note your projects/folders (or export them via `GET /api/v1/manage/projects`).
2. Configure the new provider, test the connection, save, restart.
3. Complete first-run setup again (or create the administrator with `contextindex setup-admin`).
4. Recreate projects (UI, `POST /api/v1/manage/projects`, or `contextindex projects add`), re-create API keys and permissions.
5. Run a full index for every project. Embeddings are recomputed (download the model again only if the data directory changed).

Original sources are never touched, so re-indexing is always safe and reproduces the knowledge base.

## PostgreSQL preparation

```sql
CREATE DATABASE contextindex;
CREATE USER contextindex WITH PASSWORD '...';
GRANT ALL ON DATABASE contextindex TO contextindex;
\c contextindex
CREATE EXTENSION IF NOT EXISTS vector;   -- requires superuser once, or a pre-installed extension
GRANT ALL ON SCHEMA public TO contextindex;
```

The Docker overlay `compose.postgres.yaml` uses the `pgvector/pgvector:pg17` image.
