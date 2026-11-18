using ContextIndex.Application;
using ContextIndex.Domain;
using Npgsql;

namespace ContextIndex.Infrastructure;

/// <summary>PostgreSQL/pgvector adapter. Requires an installed pgvector extension in the target database.</summary>
public sealed class PostgresKnowledgeStore(string connectionString, IEmbeddingProvider? embedding = null) : IKnowledgeStore, IEmbeddingBackfill, IIndexMaintenance, IIndexStatistics, ISearchModeStore, IHierarchyStore
{
    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var db = new NpgsqlConnection(connectionString);
        await db.OpenAsync(ct);
        return db;
    }
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            CREATE EXTENSION IF NOT EXISTS vector;
            CREATE TABLE IF NOT EXISTS documents (
                id TEXT PRIMARY KEY, project_id TEXT NOT NULL, path TEXT NOT NULL,
                title TEXT NOT NULL, numbering TEXT, content TEXT NOT NULL,
                sha256 TEXT NOT NULL, updated_at TIMESTAMPTZ NOT NULL);
            CREATE TABLE IF NOT EXISTS chunks (
                id TEXT PRIMARY KEY, document_id TEXT NOT NULL REFERENCES documents(id) ON DELETE CASCADE,
                project_id TEXT NOT NULL, text TEXT NOT NULL,
                start_line INT NOT NULL, end_line INT NOT NULL);
            CREATE TABLE IF NOT EXISTS entities (
                id TEXT PRIMARY KEY, project_id TEXT NOT NULL, document_id TEXT NOT NULL,
                kind TEXT NOT NULL, name TEXT NOT NULL, line INT NOT NULL);
            CREATE TABLE IF NOT EXISTS relations (
                id TEXT PRIMARY KEY, project_id TEXT NOT NULL, from_entity_id TEXT NOT NULL,
                to_entity_id TEXT NOT NULL, kind TEXT NOT NULL, evidence_document_id TEXT NOT NULL,
                line INT NOT NULL, confirmed BOOLEAN NOT NULL);
            CREATE TABLE IF NOT EXISTS vectors (
                chunk_id TEXT PRIMARY KEY REFERENCES chunks(id) ON DELETE CASCADE,
                model_id TEXT NOT NULL, dimensions INT NOT NULL, embedding VECTOR NOT NULL);
            CREATE INDEX IF NOT EXISTS ix_pg_entities ON entities(project_id,name);
            CREATE INDEX IF NOT EXISTS ix_pg_relations_from ON relations(from_entity_id);
            CREATE INDEX IF NOT EXISTS ix_pg_relations_to ON relations(to_entity_id);
            CREATE INDEX IF NOT EXISTS ix_pg_chunks_search ON chunks USING gin(to_tsvector('simple',text));
            CREATE INDEX IF NOT EXISTS ix_pg_documents_project ON documents(project_id);
            """, db);
        await cmd.ExecuteNonQueryAsync(ct);
    }
    private static void Add(NpgsqlCommand cmd, string name, object? value) =>
        cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
    public async Task UpsertDocumentAsync(SourceDocument doc, IReadOnlyList<DocumentChunk> chunks,
        IReadOnlyList<KnowledgeEntity> entities, IReadOnlyList<KnowledgeRelation> relations, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        await using (var transaction = await db.BeginTransactionAsync(ct))
        {
            async Task Exec(string sql, params (string, object?)[] args)
            {
                await using var cmd = new NpgsqlCommand(sql, db, (NpgsqlTransaction)transaction);
                foreach (var (name, value) in args) Add(cmd, name, value);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            await Exec("DELETE FROM chunks WHERE document_id=@id", ("id", doc.Id));
            await Exec("DELETE FROM entities WHERE document_id=@id", ("id", doc.Id));
            await Exec("DELETE FROM relations WHERE evidence_document_id=@id", ("id", doc.Id));
            await Exec("""
                INSERT INTO documents(id,project_id,path,title,numbering,content,sha256,updated_at)
                VALUES(@id,@project,@path,@title,@numbering,@content,@hash,@updated)
                ON CONFLICT(id) DO UPDATE SET title=excluded.title,numbering=excluded.numbering,
                    content=excluded.content,sha256=excluded.sha256,updated_at=excluded.updated_at
                """, ("id",doc.Id),("project",doc.ProjectId),("path",doc.Path),("title",doc.Title),
                    ("numbering",doc.Numbering),("content",doc.Content),("hash",doc.Sha256),("updated",doc.UpdatedAt));
            foreach(var c in chunks) await Exec("""
                INSERT INTO chunks(id,document_id,project_id,text,start_line,end_line)
                VALUES(@id,@doc,@project,@text,@start,@end)
                """, ("id",c.Id),("doc",c.DocumentId),("project",c.ProjectId),("text",c.Text),
                    ("start",c.StartLine),("end",c.EndLine));
            foreach(var e in entities) await Exec("""
                INSERT INTO entities(id,project_id,document_id,kind,name,line)
                VALUES(@id,@project,@doc,@kind,@name,@line)
                ON CONFLICT(id) DO UPDATE SET document_id=excluded.document_id,line=excluded.line
                """, ("id",e.Id),("project",e.ProjectId),("doc",e.DocumentId),("kind",e.Kind),
                    ("name",e.Name),("line",e.Line));
            foreach(var r in relations) await Exec("""
                INSERT INTO relations(id,project_id,from_entity_id,to_entity_id,kind,evidence_document_id,line,confirmed)
                VALUES(@id,@project,@from,@to,@kind,@doc,@line,@confirmed)
                ON CONFLICT(id) DO UPDATE SET line=excluded.line,confirmed=excluded.confirmed
                """, ("id",r.Id),("project",r.ProjectId),("from",r.FromEntityId),("to",r.ToEntityId),
                    ("kind",r.Kind),("doc",r.EvidenceDocumentId),("line",r.Line),("confirmed",r.Confirmed));
            await transaction.CommitAsync(ct);
        }
        if (embedding is null) return;
        foreach (var chunk in chunks)
        {
            try
            {
                var vector = await embedding.EmbedAsync(chunk.Text, ct);
                var vectorLiteral = "[" + string.Join(",", vector.Select(x => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture))) + "]";
                await using var cmd = new NpgsqlCommand("""
                    INSERT INTO vectors(chunk_id,model_id,dimensions,embedding)
                    VALUES(@id,@model,@dim,CAST(@vec AS vector))
                    ON CONFLICT(chunk_id) DO UPDATE SET model_id=excluded.model_id,
                        dimensions=excluded.dimensions, embedding=excluded.embedding
                    """, db);
                Add(cmd,"id",chunk.Id);Add(cmd,"model",embedding.ModelId);Add(cmd,"dim",vector.Length);Add(cmd,"vec",vectorLiteral);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
            { System.Diagnostics.Trace.TraceWarning("Local embedding unavailable: " + ex.Message); break; }
        }
    }
    public async Task<IReadOnlyList<ProjectIndexStatistics>> ReadProjectStatisticsAsync(CancellationToken ct=default)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT d.project_id,COUNT(*) AS documents,
            (SELECT COUNT(*) FROM chunks c WHERE c.project_id=d.project_id),
            (SELECT COUNT(*) FROM entities e WHERE e.project_id=d.project_id),
            (SELECT COUNT(*) FROM relations r WHERE r.project_id=d.project_id),
            (SELECT COUNT(*) FROM vectors v JOIN chunks c ON c.id=v.chunk_id WHERE c.project_id=d.project_id)
            FROM documents d GROUP BY d.project_id ORDER BY d.project_id
            """,db);
        var result = new List<ProjectIndexStatistics>();
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct)) result.Add(new ProjectIndexStatistics(reader.GetString(0),reader.GetInt64(1),
            reader.GetInt64(2),reader.GetInt64(3),reader.GetInt64(4),reader.GetInt64(5)));
        return result;
    }

    public async Task<IReadOnlyList<string>> ListDocumentIdsAsync(string projectId, string sourceId, CancellationToken ct=default)
    {
        await using var db=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("SELECT id FROM documents WHERE project_id=@project AND left(path,@size)=@prefix",db);
        var prefix=sourceId+"/";
        Add(cmd,"project",projectId);Add(cmd,"size",prefix.Length);Add(cmd,"prefix",prefix);
        var ids=new List<string>();await using var reader=await cmd.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct))ids.Add(reader.GetString(0));
        return ids;
    }
    public async Task DeleteDocumentsAsync(IReadOnlyList<string> documentIds, CancellationToken ct=default)
    {
        await using var db=await OpenAsync(ct);
        await using var tx=await db.BeginTransactionAsync(ct);
        foreach(var id in documentIds)
        {
            foreach(var sql in new[] { "DELETE FROM relations WHERE evidence_document_id=@id",
                "DELETE FROM entities WHERE document_id=@id", "DELETE FROM documents WHERE id=@id" })
            {
                await using var cmd=new NpgsqlCommand(sql,db,(NpgsqlTransaction)tx);
                Add(cmd,"id",id);await cmd.ExecuteNonQueryAsync(ct);
            }
        }
        await tx.CommitAsync(ct);
    }

    public async Task<int> BackfillAsync(string documentId, CancellationToken ct = default)
    {
        if (embedding is null) return 0;
        await using var db = await OpenAsync(ct);
        var pending = new List<(string Id,string Text)>();
        await using (var select=new NpgsqlCommand("""
            SELECT c.id,c.text FROM chunks c LEFT JOIN vectors v ON v.chunk_id=c.id AND v.model_id=@model
            WHERE c.document_id=@doc AND v.chunk_id IS NULL ORDER BY c.start_line
            """,db))
        {
            Add(select,"model",embedding.ModelId);Add(select,"doc",documentId);
            await using var reader=await select.ExecuteReaderAsync(ct);
            while(await reader.ReadAsync(ct))pending.Add((reader.GetString(0),reader.GetString(1)));
        }
        var count=0;
        foreach(var (id,text) in pending)
        {
            try
            {
                var vector=await embedding.EmbedAsync(text,ct);
                var literal="["+string.Join(",",vector.Select(x=>x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)))+"]";
                await using var insert=new NpgsqlCommand("""
                    INSERT INTO vectors(chunk_id,model_id,dimensions,embedding)
                    VALUES(@id,@model,@dim,CAST(@vec AS vector))
                    ON CONFLICT(chunk_id) DO UPDATE SET model_id=excluded.model_id,
                        dimensions=excluded.dimensions,embedding=excluded.embedding
                    """,db);
                Add(insert,"id",id);Add(insert,"model",embedding.ModelId);
                Add(insert,"dim",vector.Length);Add(insert,"vec",literal);
                count+=await insert.ExecuteNonQueryAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
            { System.Diagnostics.Trace.TraceWarning("Embedding backfill unavailable: "+ex.Message); break; }
        }
        return count;
    }

    public async Task<SourceDocument?> FindDocumentAsync(string id, CancellationToken ct = default)
    {
        await using var db=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("SELECT id,project_id,path,title,numbering,content,sha256,updated_at FROM documents WHERE id=@id",db);
        Add(cmd,"id",id);
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new SourceDocument(reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.GetString(3),
            reader.IsDBNull(4)?null:reader.GetString(4),reader.GetString(5),reader.GetString(6),reader.GetFieldValue<DateTimeOffset>(7)) : null;
    }
    public Task<IReadOnlyList<SearchHit>> SearchAsync(string query, string? projectId, int limit, CancellationToken ct = default)
        => SearchWithModeAsync(query, projectId, limit, "hybrid", ct);

    public async Task<IReadOnlyList<SearchHit>> SearchWithModeAsync(string query, string? projectId, int limit, string mode, CancellationToken ct = default)
    {
        if (mode is not ("keyword" or "semantic" or "hybrid"))
            throw new ArgumentException("Search mode must be keyword, semantic or hybrid.", nameof(mode));
        limit=Math.Clamp(limit,1,50);
        var lexical=new List<SearchHit>();
        await using var db=await OpenAsync(ct);
        await using(var cmd=new NpgsqlCommand("""
            SELECT d.id,d.project_id,d.path,d.title,c.text,c.start_line,c.end_line,
                ts_rank_cd(to_tsvector('simple',c.text),plainto_tsquery('simple',@q))
            FROM chunks c JOIN documents d ON d.id=c.document_id
            WHERE (to_tsvector('simple',c.text) @@ plainto_tsquery('simple',@q)
                OR POSITION(lower(@q) IN lower(c.text))>0)
                AND (@project IS NULL OR d.project_id=@project)
            ORDER BY 8 DESC LIMIT @limit
            """,db))
        {
            Add(cmd,"q",query);
            Add(cmd,"project",projectId);Add(cmd,"limit",Math.Max(50,limit*3));
            await using var reader=await cmd.ExecuteReaderAsync(ct);
            while(await reader.ReadAsync(ct)) lexical.Add(new SearchHit(reader.GetString(0),reader.GetString(1),reader.GetString(2),
                reader.GetString(3),reader.GetString(4),reader.GetInt32(5),reader.GetInt32(6),reader.GetDouble(7),"postgres-fts"));
        }
        if (mode == "keyword") return lexical.Take(limit).ToArray();
        if (embedding is null) return mode == "semantic" ? [] : lexical.Take(limit).ToArray();
        float[] vector;
        try { vector=await embedding.EmbedAsync(query,ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
        { System.Diagnostics.Trace.TraceWarning("Semantic search unavailable: "+ex.Message); return mode == "semantic" ? [] : lexical.Take(limit).ToArray(); }
        var literal="["+string.Join(",",vector.Select(x=>x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)))+"]";
        var semantic=new List<SearchHit>();
        await using(var cmd=new NpgsqlCommand("""
            SELECT d.id,d.project_id,d.path,d.title,c.text,c.start_line,c.end_line,
                1-(v.embedding <=> CAST(@vec AS vector))
            FROM vectors v JOIN chunks c ON c.id=v.chunk_id JOIN documents d ON d.id=c.document_id
            WHERE v.model_id=@model AND v.dimensions=@dim AND (@project IS NULL OR d.project_id=@project)
            ORDER BY v.embedding <=> CAST(@vec AS vector) LIMIT @limit
            """,db))
        {
            Add(cmd,"vec",literal);Add(cmd,"model",embedding.ModelId);Add(cmd,"dim",vector.Length);
            Add(cmd,"project",projectId);Add(cmd,"limit",Math.Max(50,limit*3));
            await using var reader=await cmd.ExecuteReaderAsync(ct);
            while(await reader.ReadAsync(ct))semantic.Add(new SearchHit(reader.GetString(0),reader.GetString(1),reader.GetString(2),
                reader.GetString(3),reader.GetString(4),reader.GetInt32(5),reader.GetInt32(6),reader.GetDouble(7),"semantic"));
        }
        if (mode == "semantic") return semantic.Take(limit).ToArray();
        var scores=new Dictionary<string,(SearchHit Hit,double Score)>();
        void Merge(IEnumerable<SearchHit> hits)
        {
            var rank=0;
            foreach(var hit in hits)
            {
                var key=$"{hit.DocumentId}:{hit.StartLine}:{hit.EndLine}";
                scores.TryGetValue(key,out var old);
                scores[key]=(hit with {Source="hybrid"},old.Score+1.0/(60+ ++rank));
            }
        }
        Merge(lexical);Merge(semantic);
        return scores.Values.OrderByDescending(x=>x.Score).Take(limit).Select(x=>x.Hit with{Score=x.Score}).ToArray();
    }
    public async Task<IReadOnlyList<HierarchyDocument>> ListHierarchyAsync(string projectId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(projectId)) throw new ArgumentException("Project is required.", nameof(projectId));
        await using var db = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT id,project_id,path,title,numbering FROM documents WHERE project_id=@project AND numbering IS NOT NULL ORDER BY numbering,path", db);
        Add(cmd,"project",projectId);
        var result = new List<HierarchyDocument>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) result.Add(new HierarchyDocument(reader.GetString(0),reader.GetString(1),
            reader.GetString(2),reader.GetString(3),reader.GetString(4)));
        return result;
    }

    public async Task<IReadOnlyList<KnowledgeEntity>> FindEntitiesAsync(string name,string? projectId,CancellationToken ct=default)
    {
        await using var db=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("""
            SELECT id,project_id,document_id,kind,name,line FROM entities
            WHERE POSITION(lower(@name) IN lower(name))>0 AND (@project IS NULL OR project_id=@project) LIMIT 100
            """,db);
        Add(cmd,"name",name);Add(cmd,"project",projectId);
        var result=new List<KnowledgeEntity>();await using var reader=await cmd.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct))result.Add(new KnowledgeEntity(reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.GetString(3),reader.GetString(4),reader.GetInt32(5)));
        return result;
    }
    public async Task<IReadOnlyList<KnowledgeRelation>> FindRelationsAsync(string entityId,CancellationToken ct=default)
    {
        await using var db=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("""
            SELECT id,project_id,from_entity_id,to_entity_id,kind,evidence_document_id,line,confirmed
            FROM relations WHERE from_entity_id=@id OR to_entity_id=@id LIMIT 1000
            """,db);
        Add(cmd,"id",entityId);
        var result=new List<KnowledgeRelation>();await using var reader=await cmd.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct))result.Add(new KnowledgeRelation(reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.GetString(3),
            reader.GetString(4),reader.GetString(5),reader.GetInt32(6),reader.GetBoolean(7)));
        return result;
    }
    public async Task<int> DocumentCountAsync(CancellationToken ct=default)
    {
        await using var db=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("SELECT COUNT(*) FROM documents",db);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }
}
