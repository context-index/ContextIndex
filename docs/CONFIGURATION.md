# Configuration — ContextIndex

## Database provider

The default is a local SQLite file at `./data/contextindex.db`.

The administrator can choose **SQLite** or **PostgreSQL** on the web Settings page.
The chosen provider is saved in `data/storage.json` and takes effect on restart.
The server environment variable `CONTEXTINDEX_STORAGE` takes priority over this setting.
Switching databases does **not** migrate index contents. Reindex every configured source folder after switching; the original documents remain unchanged.

### PostgreSQL + pgvector

Install PostgreSQL with pgvector and create a dedicated database user. Configure:

```bash
CONTEXTINDEX_STORAGE=postgres
CONTEXTINDEX_POSTGRES_CONNECTION='Host=localhost;Database=contextindex;Username=contextindex;Password=...'
```

Only put credentials in environment variables / secrets management, never in tracked configuration.
For Docker Compose, a separate `compose.postgres.yaml` overlay is provided:

```bash
docker compose -f compose.yaml -f compose.postgres.yaml up --build -d
```

Provide `CONTEXTINDEX_DB_PASSWORD` via a local, untracked `.env` file (see `.gitignore`).

## Local embeddings (optional)

By default embeddings are disabled and the text search fallback works with no AI model.
To turn on local multilingual semantic search, install Ollama and download a multilingual model, such as `bge-m3`:

```bash
ollama pull bge-m3
```

Configure the web and/or MCP processes:

```bash
CONTEXTINDEX_EMBEDDING_MODEL=bge-m3
CONTEXTINDEX_EMBEDDING_ENDPOINT=http://127.0.0.1:11434
```

The endpoint must be on loopback; no remote embedding service is allowed. The first indexing pass may be slow on CPU-only computers. Queries and changed chunks are embedded on demand. If Ollama is unavailable, lexical indexing/search continues; missing vectors are retried in a later indexing pass. Changing the model requires re-embedding the chunks (which happens incrementally on subsequent passes). The SQLite implementation currently computes exact cosine similarity in process over stored float vectors, not an approximate ANN index (`sqlite-vec` is **not integrated**). PostgreSQL uses pgvector's native cosine distance and an exact scan; ANN index tuning remains outstanding.

## External company SSO (optional)

Set the following **on the server**:

```bash
CONTEXTINDEX_OIDC_AUTHORITY=https://identity.example.org
CONTEXTINDEX_OIDC_CLIENT_ID=contextindex
CONTEXTINDEX_OIDC_CLIENT_SECRET=<secret>
CONTEXTINDEX_OIDC_ALLOWED_SUBJECTS=<subject-id-1>,<subject-id-2>
```

Register the HTTPS redirect URL `<external-base>/signin-oidc` with the identity provider. The external HTTPS host and reverse-proxy forwarded headers must be configured and security-reviewed. The OIDC sign-in button is optional; local account sign-in remains available. Unlisted subject IDs are rejected by default. OpenIddict can serve as an **external** OIDC provider; an embedded OpenIddict authorization server is not part of this build.

**Security limitations:** The current API does not enforce per-project authorization and treats approved SSO identities as administrators. Do **not** publish it to a company network or the Internet until a multi-user RBAC model, proper TLS/reverse-proxy configuration, and end-to-end security validation are completed.

## Source folders and Git

Set a project folder path in the web UI. Only files within registered folders are read. Markdown and TXT are supported in documentation folders. `.cs`, `.sql`, and `.dart` are additionally supported for code or mixed folders. In a Git repository, the indexer uses `git ls-files --cached --others --exclude-standard -z` to honor `.gitignore`; a regular filesystem traversal is used elsewhere. Git worktrees can be registered as independent source folders. Git branch, commit and tracked-dirty state can be viewed using authenticated `/api/projects/{id}/git`. File and relationship citations do not yet carry a persisted per-chunk Git revision.

The application does not modify source files. Deleted-source documents are removed from the index only after a successful scan. If a folder becomes inaccessible, the previous index is preserved.

## Run / verification

Windows: `VERIFY_ON_WINDOWS.cmd` (not a PowerShell script; avoids PowerShell execution policy restrictions).

Linux/macOS: `scripts/verify.sh`.

The scripts restore dependencies, compile the solution and run in-process SQLite integration assertions. They do not replace browser, authorization, MCP, PostgreSQL, Docker, or Aspire acceptance tests. The authoring environment had no installed .NET SDK, so no successful build is asserted.
