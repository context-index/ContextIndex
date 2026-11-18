using ContextIndex.Application;
using ContextIndex.Domain;
using Microsoft.Data.Sqlite;
namespace ContextIndex.Infrastructure;

public sealed class SqliteKnowledgeStore(string connectionString, IEmbeddingProvider? embedding = null) : IKnowledgeStore, IEmbeddingBackfill, IIndexMaintenance, IIndexStatistics, ISearchModeStore, IHierarchyStore
{
    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        db.Open();
        using var pragma = db.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
        pragma.ExecuteNonQuery();
        return db;
    }
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var db = Open();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode=WAL;
            PRAGMA foreign_keys=ON;
            CREATE TABLE IF NOT EXISTS documents (
                id TEXT PRIMARY KEY, project_id TEXT NOT NULL, path TEXT NOT NULL,
                title TEXT NOT NULL, numbering TEXT, content TEXT NOT NULL, sha256 TEXT NOT NULL,
                updated_at TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS chunks (
                id TEXT PRIMARY KEY, document_id TEXT NOT NULL REFERENCES documents(id) ON DELETE CASCADE,
                project_id TEXT NOT NULL, text TEXT NOT NULL, start_line INTEGER NOT NULL, end_line INTEGER NOT NULL);
            CREATE VIRTUAL TABLE IF NOT EXISTS chunks_fts USING fts5(text, content='chunks', content_rowid='rowid');
            CREATE TRIGGER IF NOT EXISTS chunks_ai AFTER INSERT ON chunks BEGIN
                INSERT INTO chunks_fts(rowid,text) VALUES(new.rowid,new.text);
            END;
            CREATE TRIGGER IF NOT EXISTS chunks_ad AFTER DELETE ON chunks BEGIN
                INSERT INTO chunks_fts(chunks_fts,rowid,text) VALUES('delete',old.rowid,old.text);
            END;
            CREATE TABLE IF NOT EXISTS vectors (
                chunk_id TEXT PRIMARY KEY REFERENCES chunks(id) ON DELETE CASCADE,
                model_id TEXT NOT NULL, dimensions INTEGER NOT NULL, value BLOB NOT NULL);
            CREATE INDEX IF NOT EXISTS ix_vectors_model ON vectors(model_id);
            CREATE TABLE IF NOT EXISTS entities (
                id TEXT PRIMARY KEY, project_id TEXT NOT NULL, document_id TEXT NOT NULL,
                kind TEXT NOT NULL, name TEXT NOT NULL, line INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS relations (
                id TEXT PRIMARY KEY, project_id TEXT NOT NULL, from_entity_id TEXT NOT NULL,
                to_entity_id TEXT NOT NULL, kind TEXT NOT NULL, evidence_document_id TEXT NOT NULL,
                line INTEGER NOT NULL, confirmed INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS ix_entities_name ON entities(name,project_id);
            CREATE INDEX IF NOT EXISTS ix_relations_from ON relations(from_entity_id);
            CREATE INDEX IF NOT EXISTS ix_relations_to ON relations(to_entity_id);
            """;
        await cmd.ExecuteNonQueryAsync(ct);
    }
    public async Task UpsertDocumentAsync(SourceDocument doc, IReadOnlyList<DocumentChunk> chunks,
        IReadOnlyList<KnowledgeEntity> entities, IReadOnlyList<KnowledgeRelation> relations, CancellationToken ct = default)
    {
        await using var db = Open();
        await using var tx = await db.BeginTransactionAsync(ct);
        async Task Execute(string sql, params (string, object?)[] args)
        {
            await using var cmd = db.CreateCommand(); cmd.Transaction = (SqliteTransaction)tx; cmd.CommandText = sql;
            foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await Execute("DELETE FROM chunks WHERE document_id=$id", ("$id", doc.Id));
        await Execute("DELETE FROM entities WHERE document_id=$id", ("$id", doc.Id));
        await Execute("DELETE FROM relations WHERE evidence_document_id=$id", ("$id", doc.Id));
        await Execute("""
            INSERT INTO documents(id,project_id,path,title,numbering,content,sha256,updated_at)
            VALUES($id,$project,$path,$title,$numbering,$content,$hash,$updated)
            ON CONFLICT(id) DO UPDATE SET title=excluded.title, numbering=excluded.numbering,
                content=excluded.content,sha256=excluded.sha256,updated_at=excluded.updated_at
            """, ("$id",doc.Id),("$project",doc.ProjectId),("$path",doc.Path),("$title",doc.Title),
            ("$numbering",doc.Numbering),("$content",doc.Content),("$hash",doc.Sha256),("$updated",doc.UpdatedAt.ToString("O")));
        foreach (var c in chunks) await Execute("INSERT INTO chunks VALUES($id,$doc,$project,$text,$start,$end)",
            ("$id",c.Id),("$doc",c.DocumentId),("$project",c.ProjectId),("$text",c.Text),("$start",c.StartLine),("$end",c.EndLine));
        foreach (var e in entities) await Execute("INSERT OR REPLACE INTO entities VALUES($id,$project,$doc,$kind,$name,$line)",
            ("$id",e.Id),("$project",e.ProjectId),("$doc",e.DocumentId),("$kind",e.Kind),("$name",e.Name),("$line",e.Line));
        foreach (var rel in relations) await Execute("INSERT OR REPLACE INTO relations VALUES($id,$project,$from,$to,$kind,$doc,$line,$confirmed)",
            ("$id",rel.Id),("$project",rel.ProjectId),("$from",rel.FromEntityId),("$to",rel.ToEntityId),
            ("$kind",rel.Kind),("$doc",rel.EvidenceDocumentId),("$line",rel.Line),("$confirmed",rel.Confirmed ? 1 : 0));
        await tx.CommitAsync(ct);
        // Embeddings are optional and never block lexical indexing. A failed local model
        // leaves a searchable FTS-only document, and the next changed-file pass retries.
        if (embedding is not null)
        {
            foreach (var chunk in chunks)
            {
                try
                {
                    var vector = await embedding.EmbedAsync(chunk.Text, ct);
                    await using var insert = db.CreateCommand();
                    insert.CommandText = "INSERT OR REPLACE INTO vectors(chunk_id,model_id,dimensions,value) VALUES($id,$model,$dim,$value)";
                    insert.Parameters.AddWithValue("$id", chunk.Id);
                    insert.Parameters.AddWithValue("$model", embedding.ModelId);
                    insert.Parameters.AddWithValue("$dim", vector.Length);
                    insert.Parameters.AddWithValue("$value", Pack(vector));
                    await insert.ExecuteNonQueryAsync(ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
                {
                    // Fail open for lexical indexing; do not upload source text elsewhere.
                    System.Diagnostics.Trace.TraceWarning("Local embedding unavailable: " + ex.Message);
                    break;
                }
            }
        }
    }
    public async Task<SourceDocument?> FindDocumentAsync(string id, CancellationToken ct = default)
    {
        await using var db = Open(); await using var cmd = db.CreateCommand();
        cmd.CommandText="SELECT * FROM documents WHERE id=$id"; cmd.Parameters.AddWithValue("$id",id);
        await using var read = await cmd.ExecuteReaderAsync(ct);
        return await read.ReadAsync(ct) ? ReadDoc(read) : null;
    }
    private static SourceDocument ReadDoc(SqliteDataReader read) => new(
        read.GetString(0),read.GetString(1),read.GetString(2),read.GetString(3),
        read.IsDBNull(4) ? null : read.GetString(4),read.GetString(5),read.GetString(6),DateTimeOffset.Parse(read.GetString(7)));

    public async Task<IReadOnlyList<ProjectIndexStatistics>> ReadProjectStatisticsAsync(CancellationToken ct = default)
    {
        await using var db = Open();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT d.project_id,COUNT(*) AS documents,
            (SELECT COUNT(*) FROM chunks c WHERE c.project_id=d.project_id),
            (SELECT COUNT(*) FROM entities e WHERE e.project_id=d.project_id),
            (SELECT COUNT(*) FROM relations r WHERE r.project_id=d.project_id),
            (SELECT COUNT(*) FROM vectors v JOIN chunks c ON c.id=v.chunk_id WHERE c.project_id=d.project_id)
            FROM documents d GROUP BY d.project_id ORDER BY d.project_id
            """;
        var result = new List<ProjectIndexStatistics>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct)) result.Add(new ProjectIndexStatistics(reader.GetString(0),reader.GetInt64(1),
            reader.GetInt64(2),reader.GetInt64(3),reader.GetInt64(4),reader.GetInt64(5)));
        return result;
    }

    public async Task<IReadOnlyList<string>> ListDocumentIdsAsync(string projectId, string sourceId, CancellationToken ct = default)
    {
        await using var db=Open();await using var cmd=db.CreateCommand();
        var prefix=sourceId+"/";
        cmd.CommandText="SELECT id FROM documents WHERE project_id=$project AND substr(path,1,$size)=$prefix";
        cmd.Parameters.AddWithValue("$project",projectId);
        cmd.Parameters.AddWithValue("$size",prefix.Length);
        cmd.Parameters.AddWithValue("$prefix",prefix);
        var ids=new List<string>();
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct))ids.Add(reader.GetString(0));
        return ids;
    }
    public async Task DeleteDocumentsAsync(IReadOnlyList<string> documentIds, CancellationToken ct = default)
    {
        await using var db=Open();
        await using var tx=await db.BeginTransactionAsync(ct);
        foreach(var id in documentIds)
        {
            await using(var rel=db.CreateCommand())
            { rel.Transaction=(SqliteTransaction)tx;rel.CommandText="DELETE FROM relations WHERE evidence_document_id=$id";
              rel.Parameters.AddWithValue("$id",id);await rel.ExecuteNonQueryAsync(ct); }
            await using(var ents=db.CreateCommand())
            { ents.Transaction=(SqliteTransaction)tx;ents.CommandText="DELETE FROM entities WHERE document_id=$id";
              ents.Parameters.AddWithValue("$id",id);await ents.ExecuteNonQueryAsync(ct); }
            await using(var cmd=db.CreateCommand())
            { cmd.Transaction=(SqliteTransaction)tx;cmd.CommandText="DELETE FROM documents WHERE id=$id";
              cmd.Parameters.AddWithValue("$id",id);await cmd.ExecuteNonQueryAsync(ct); }
        }
        await tx.CommitAsync(ct);
    }

    public async Task<int> BackfillAsync(string documentId, CancellationToken ct = default)
    {
        if (embedding is null) return 0;
        var pending = new List<(string Id,string Text)>();
        await using var db = Open();
        await using (var select = db.CreateCommand())
        {
            select.CommandText = """
                SELECT c.id,c.text FROM chunks c LEFT JOIN vectors v ON v.chunk_id=c.id AND v.model_id=$model
                WHERE c.document_id=$doc AND v.chunk_id IS NULL ORDER BY c.start_line
                """;
            select.Parameters.AddWithValue("$model", embedding.ModelId);
            select.Parameters.AddWithValue("$doc", documentId);
            await using var reader=await select.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) pending.Add((reader.GetString(0),reader.GetString(1)));
        }
        var processed=0;
        foreach(var (id,text) in pending)
        {
            try
            {
                var vector = await embedding.EmbedAsync(text, ct);
                await using var insert=db.CreateCommand();
                insert.CommandText="INSERT OR REPLACE INTO vectors(chunk_id,model_id,dimensions,value) VALUES($id,$model,$dim,$value)";
                insert.Parameters.AddWithValue("$id",id);
                insert.Parameters.AddWithValue("$model",embedding.ModelId);
                insert.Parameters.AddWithValue("$dim",vector.Length);
                insert.Parameters.AddWithValue("$value",Pack(vector));
                processed+=await insert.ExecuteNonQueryAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
            { System.Diagnostics.Trace.TraceWarning("Embedding backfill unavailable: "+ex.Message); break; }
        }
        return processed;
    }

    private static byte[] Pack(float[] values)
    {
        var data = new byte[values.Length * sizeof(float)];
        Buffer.BlockCopy(values, 0, data, 0, data.Length);
        return data;
    }
    private static double Cosine(float[] left, byte[] raw, int count)
    {
        if (left.Length != count || raw.Length != count * sizeof(float)) return -1;
        var right = new float[count]; Buffer.BlockCopy(raw, 0, right, 0, raw.Length);
        double dot = 0, ll = 0, rr = 0;
        for (var i = 0; i < count; i++) { dot += left[i] * right[i]; ll += left[i] * left[i]; rr += right[i] * right[i]; }
        return ll > 0 && rr > 0 ? dot / Math.Sqrt(ll * rr) : -1;
    }

    public Task<IReadOnlyList<SearchHit>> SearchAsync(string query, string? projectId, int limit, CancellationToken ct = default)
        => SearchWithModeAsync(query, projectId, limit, "hybrid", ct);

    public async Task<IReadOnlyList<SearchHit>> SearchWithModeAsync(string query, string? projectId, int limit, string mode, CancellationToken ct = default)
    {
        if (mode is not ("keyword" or "semantic" or "hybrid"))
            throw new ArgumentException("Search mode must be keyword, semantic or hybrid.", nameof(mode));
        limit = Math.Clamp(limit, 1, 50);
        var lexical = new List<SearchHit>();
        var terms = System.Text.RegularExpressions.Regex.Matches(query, @"[\p{L}\p{N}_]{2,}")
            .Select(x => x.Value.Replace("\"", "")).Take(12).ToArray();
        await using var db = Open();
        if (terms.Length > 0)
        {
            await using var cmd = db.CreateCommand();
            cmd.CommandText = """
                SELECT d.id,d.project_id,d.path,d.title,c.text,c.start_line,c.end_line,bm25(chunks_fts)
                FROM chunks_fts JOIN chunks c ON c.rowid=chunks_fts.rowid
                JOIN documents d ON d.id=c.document_id
                WHERE chunks_fts MATCH $query AND ($project IS NULL OR d.project_id=$project)
                ORDER BY bm25(chunks_fts) LIMIT $limit
                """;
            cmd.Parameters.AddWithValue("$query", string.Join(" OR ", terms.Select(t => $"\"{t}\"")));
            cmd.Parameters.AddWithValue("$project", (object?)projectId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$limit", Math.Max(50, limit * 3));
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                lexical.Add(new SearchHit(reader.GetString(0), reader.GetString(1), reader.GetString(2),
                    reader.GetString(3), reader.GetString(4), reader.GetInt32(5), reader.GetInt32(6),
                    -reader.GetDouble(7), "fts5"));
        }
        if (mode == "keyword") return lexical.Take(limit).ToArray();
        if (embedding is null) return mode == "semantic" ? [] : lexical.Take(limit).ToArray();
        float[] vector;
        try { vector = await embedding.EmbedAsync(query, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
        { System.Diagnostics.Trace.TraceWarning("Semantic search unavailable: " + ex.Message); return mode == "semantic" ? [] : lexical.Take(limit).ToArray(); }
        // Exact cosine ranking on SQLite: no external service or sqlite-vec binary is required.
        // A dedicated ANN extension can be plugged in once the corpus is large enough.
        var semantic = new List<(SearchHit Hit, double Similarity)>();
        await using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
                SELECT d.id,d.project_id,d.path,d.title,c.text,c.start_line,c.end_line,v.value,v.dimensions
                FROM vectors v JOIN chunks c ON c.id=v.chunk_id JOIN documents d ON d.id=c.document_id
                WHERE v.model_id=$model AND ($project IS NULL OR d.project_id=$project)
                """;
            cmd.Parameters.AddWithValue("$model", embedding.ModelId);
            cmd.Parameters.AddWithValue("$project", (object?)projectId ?? DBNull.Value);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var similarity = Cosine(vector, (byte[])reader[7], reader.GetInt32(8));
                if (similarity > -1) semantic.Add((new SearchHit(reader.GetString(0), reader.GetString(1),
                    reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetInt32(5),
                    reader.GetInt32(6), similarity, "semantic"), similarity));
            }
        }
        if (mode == "semantic") return semantic.OrderByDescending(x => x.Similarity).Take(limit).Select(x => x.Hit).ToArray();
        // Reciprocal rank fusion (k=60), merged by document + line range.
        var ranks = new Dictionary<string, (SearchHit Hit, double Score)>();
        static string Key(SearchHit h) => $"{h.DocumentId}:{h.StartLine}:{h.EndLine}";
        void Add(IEnumerable<SearchHit> hits)
        {
            var rank = 0;
            foreach (var hit in hits)
            {
                rank++;
                var key = Key(hit);
                ranks.TryGetValue(key, out var old);
                ranks[key] = (hit with { Source = "hybrid" }, old.Score + 1.0 / (60 + rank));
            }
        }
        Add(lexical);
        Add(semantic.OrderByDescending(x => x.Similarity).Take(Math.Max(50, limit * 3)).Select(x => x.Hit));
        return ranks.Values.OrderByDescending(x => x.Score).Take(limit)
            .Select(x => x.Hit with { Score = x.Score }).ToArray();
    }

    public async Task<IReadOnlyList<HierarchyDocument>> ListHierarchyAsync(string projectId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(projectId)) throw new ArgumentException("Project is required.", nameof(projectId));
        await using var db = Open();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT id,project_id,path,title,numbering FROM documents WHERE project_id=$project AND numbering IS NOT NULL ORDER BY numbering,path";
        cmd.Parameters.AddWithValue("$project", projectId);
        var result = new List<HierarchyDocument>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) result.Add(new HierarchyDocument(reader.GetString(0),reader.GetString(1),
            reader.GetString(2),reader.GetString(3),reader.GetString(4)));
        return result;
    }

    public async Task<IReadOnlyList<KnowledgeEntity>> FindEntitiesAsync(string name,string? projectId,CancellationToken ct=default)
    {
        await using var db=Open();await using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT * FROM entities WHERE name LIKE $name ESCAPE '\\' AND ($project IS NULL OR project_id=$project) LIMIT 100";
        cmd.Parameters.AddWithValue("$name","%"+name.Replace("%","\\%").Replace("_","\\_")+"%");
        cmd.Parameters.AddWithValue("$project",(object?)projectId??DBNull.Value);
        var result=new List<KnowledgeEntity>();await using var read=await cmd.ExecuteReaderAsync(ct);
        while(await read.ReadAsync(ct))result.Add(new KnowledgeEntity(read.GetString(0),read.GetString(1),read.GetString(2),read.GetString(3),read.GetString(4),read.GetInt32(5)));
        return result;
    }
    public async Task<IReadOnlyList<KnowledgeRelation>> FindRelationsAsync(string entityId,CancellationToken ct=default)
    {
        await using var db=Open();await using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT * FROM relations WHERE from_entity_id=$id OR to_entity_id=$id LIMIT 1000";
        cmd.Parameters.AddWithValue("$id",entityId);var result=new List<KnowledgeRelation>();
        await using var read=await cmd.ExecuteReaderAsync(ct);
        while(await read.ReadAsync(ct))result.Add(new KnowledgeRelation(read.GetString(0),read.GetString(1),read.GetString(2),
            read.GetString(3),read.GetString(4),read.GetString(5),read.GetInt32(6),read.GetInt32(7)!=0));
        return result;
    }
    public async Task<int> DocumentCountAsync(CancellationToken ct=default)
    {
        await using var db=Open();await using var cmd=db.CreateCommand();cmd.CommandText="SELECT COUNT(*) FROM documents";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }
}
