using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ContextIndex.Application;
using ContextIndex.Infrastructure;
var dbPath=Environment.GetEnvironmentVariable("CONTEXTINDEX_DB")??"./data/contextindex.db";
var services=new Microsoft.Extensions.DependencyInjection.ServiceCollection();
services.AddContextIndex(dbPath);
using var provider=services.BuildServiceProvider();
var dataFolder = Environment.GetEnvironmentVariable("CONTEXTINDEX_DATA_DIR") ?? "./data";
var projectRegistry = new ProjectRegistry(Path.Combine(dataFolder, "projects.json"));
var store=provider.GetRequiredService<IKnowledgeStore>();
var explorer=provider.GetRequiredService<RelationExplorer>();
await store.InitializeAsync();
var read=Console.In;
using var output=new StreamWriter(Console.OpenStandardOutput()) { AutoFlush=true };
var tools=new object[] {
    new { name="search_knowledge", description="Read-only text search. Returns source paths and line numbers.",
        inputSchema=new { type="object", properties=new { query=new {type="string"}, projectId=new {type="string"}, allProjects=new {type="boolean"}, limit=new {type="integer"}, mode=new {type="string", @enum=new[]{"hybrid","keyword","semantic"}} },required=new[]{"query"} } },
    new { name="get_document_hierarchy",description="Read virtual numbered documentation hierarchy for a project, including missing/ambiguous parents.",
        inputSchema=new { type="object",properties=new {projectId=new {type="string"}},required=new[]{"projectId"} } },
    new { name="get_document",description="Read a source document by ID with optional line range.",
        inputSchema=new { type="object",properties=new { id=new {type="string"},startLine=new {type="integer"},endLine=new {type="integer"},full=new {type="boolean"}}, required=new[]{"id"} } },
    new { name="find_entities",description="Find indexed SQL table, index and trigger names.",
        inputSchema=new {type="object",properties=new {name=new {type="string"},projectId=new {type="string"}},required=new[]{"name"}} },
    new { name="analyze_impact",description="Bounded graph traversal. Confirmed relations by default; candidates require explicit opt-in. Not proof of runtime impact.",
        inputSchema=new {type="object", properties=new {entityId=new {type="string"}, depth=new {type="integer"}, includeCandidates=new {type="boolean"}, limit=new {type="integer"}},required=new[]{"entityId"}} },
    new { name="get_impact_diagram", description="Get a Mermaid evidence graph for dependencies; candidates excluded by default.",
        inputSchema=new {type="object",properties=new {entityId=new {type="string"},depth=new {type="integer"},includeCandidates=new {type="boolean"},limit=new {type="integer"}},required=new[]{"entityId"}} },
    new { name="get_index_statistics", description="Read per-project document/chunk/entity/relationship/vector counts.",
        inputSchema=new {type="object",properties=new {}} },
    new { name="trace_relations",description="Return documented candidate relations by entity ID.",
        inputSchema=new {type="object",properties=new {entityId=new {type="string"}},required=new[]{"entityId"}} }
};
while(await read.ReadLineAsync() is { } line)
{
    if(string.IsNullOrWhiteSpace(line))continue;
    try
    {
        using var request=JsonDocument.Parse(line);
        var root=request.RootElement;
        var hasId=root.TryGetProperty("id",out var id);
        var method=root.GetProperty("method").GetString();
        if(!hasId)continue; // notifications do not receive responses
        object? result;
        switch(method)
        {
            case "initialize":
                result=new { protocolVersion="2025-03-26",capabilities=new {tools=new {listChanged=false}},serverInfo=new {name="contextindex",version="0.1.0"}};
                break;
            case "ping": result=new {};break;
            case "tools/list": result=new {tools};break;
            case "tools/call":
                var p=root.GetProperty("params");
                var name=p.GetProperty("name").GetString();
                var a=p.GetProperty("arguments");
                string GetString(string key,string fallback="") => a.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.String?value.GetString()??fallback:fallback;
                bool GetBool(string key,bool fallback=false) => a.TryGetProperty(key,out var value) && (value.ValueKind is JsonValueKind.True or JsonValueKind.False) ? value.GetBoolean() : fallback;
                int GetInt(string key,int fallback) => a.TryGetProperty(key,out var value)
                    && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var parsed)?parsed:fallback;
                async Task<object> SearchKnowledge()
                {
                    var scope = GetString("projectId");
                    if (string.IsNullOrWhiteSpace(scope) && !GetBool("allProjects"))
                        return new { error="Set projectId, or explicitly set allProjects=true for global search." };
                    var maximum = Math.Clamp(GetInt("limit",10),1,50);
                    var mode=GetString("mode","hybrid");
                    if (mode is not ("keyword" or "semantic" or "hybrid"))
                        return new { error="mode must be hybrid, keyword or semantic" };
                    Task<IReadOnlyList<ContextIndex.Domain.SearchHit>> Search(string? project,int count) => store is ISearchModeStore capable
                        ? capable.SearchWithModeAsync(GetString("query"),project,count,mode)
                        : store.SearchAsync(GetString("query"),project,count);
                    var primary = await Search(string.IsNullOrWhiteSpace(scope)?null:scope,maximum);
                    if (string.IsNullOrWhiteSpace(scope) || primary.Count >= maximum) return primary;
                    var state = await projectRegistry.ReadAsync();
                    var related = state.Projects.FirstOrDefault(p => p.Id == scope)?.RelatedProjects ?? [];
                    var results = primary.ToList();
                    foreach(var link in related.Distinct(StringComparer.Ordinal).Take(20))
                    {
                        if (!state.Projects.Any(p => p.Id == link && p.Enabled)) continue;
                        var additional = await Search(link,maximum-results.Count);
                        results.AddRange(additional.Select(x => x with {Source="related:"+x.Source}));
                        if(results.Count >= maximum) break;
                    }
                    return results;
                }
                object value=name switch {
                    "search_knowledge" => await SearchKnowledge(),
                    "get_document_hierarchy" => store is IHierarchyStore hierarchy
                        ? (object)DocumentationHierarchy.Build(await hierarchy.ListHierarchyAsync(GetString("projectId")))
                        : new { error="Hierarchy adapter unavailable" },
                    "get_document" => await ReadDocument(GetString("id"),GetInt("startLine",1),GetInt("endLine",45),GetBool("full")),
                    "find_entities" => await store.FindEntitiesAsync(GetString("name"),GetString("projectId") is {Length:>0} project?project:null),
                    "trace_relations" => await store.FindRelationsAsync(GetString("entityId")),
                    "analyze_impact" => await explorer.TraceAsync(GetString("entityId"),GetInt("depth",2),GetBool("includeCandidates"),GetInt("limit",20)),
                    "get_impact_diagram" => RelationDiagramFormatter.ToMermaid(await explorer.TraceAsync(GetString("entityId"),
                        GetInt("depth",2),GetBool("includeCandidates"),GetInt("limit",20))),
                    "get_index_statistics" => store is IIndexStatistics statistics
                        ? (object)await statistics.ReadProjectStatisticsAsync() : new { error="Statistics unavailable" },
                    _ => new { error="Unknown tool" }
                };
                result=new { content=new[]{new {type="text",text=JsonSerializer.Serialize(value)}},isError=name is not
                    ("search_knowledge" or "get_document_hierarchy" or "get_document" or "find_entities" or "trace_relations" or "analyze_impact" or "get_index_statistics" or "get_impact_diagram") };
                break;
            default:
                await output.WriteLineAsync(JsonSerializer.Serialize(new {jsonrpc="2.0",id=id.Clone(),error=new {code=-32601,message="Method not found"}}));
                continue;
        }
        await output.WriteLineAsync(JsonSerializer.Serialize(new {jsonrpc="2.0",id=id.Clone(),result}));
    }
    catch(Exception ex)
    {
        // Protocol responses belong on stdout; diagnostics belong on stderr.
        Console.Error.WriteLine($"ContextIndex MCP: {ex.Message}");
        try
        {
            using var original = JsonDocument.Parse(line);
            if (original.RootElement.TryGetProperty("id", out var requestId))
                await output.WriteLineAsync(JsonSerializer.Serialize(new {jsonrpc="2.0",id=requestId.Clone(),
                    error=new {code=-32603,message="MCP tool request failed; check arguments or server logs."}}));
        }
        catch (JsonException) { /* Malformed notifications may not have a recoverable request ID. */ }
    }
}

async Task<object> ReadDocument(string id,int startLine,int endLine,bool full)
{
    var doc=await store.FindDocumentAsync(id);
    if(doc is null)return new {error="Document not found"};
    var lines=doc.Content.Replace("\r\n","\n").Split('\n');
    var start=full ? 1 : Math.Clamp(startLine,1,lines.Length);
    var end=full ? lines.Length : Math.Clamp(endLine,start,lines.Length);
    return new {doc.Id,doc.ProjectId,doc.Path,startLine=start,endLine=end,
        content=string.Join('\n',lines[(start-1)..end])};
}
