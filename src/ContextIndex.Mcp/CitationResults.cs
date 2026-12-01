// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Git;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Documents;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

#pragma warning disable MCP9005 // Roots are supported by clients negotiating the 2025 MCP protocol.
namespace ContextIndex.Mcp;

internal sealed class CitationResults(IServiceProvider services, AccessScope access, IList<Root> roots, bool local, string style)
{
    private readonly Dictionary<string, Project?> projects = new(StringComparer.Ordinal);
    private readonly Dictionary<long, DocumentSummary> documents = [];
    private readonly Dictionary<Guid, IndexedRepository?> repositories = [];
    private readonly HashSet<string> seen = new(StringComparer.Ordinal);
    private readonly List<SourceCitation> citations = [];
    private readonly Dictionary<long, ChunkRecord> excerptChunks = [];
    private readonly IKnowledgeIndexReader index = services.GetRequiredService<IKnowledgeIndexReader>();
    private readonly DocumentService reader = services.GetRequiredService<DocumentService>();
    private readonly string? baseUrl = KnowledgeTools.McpBaseUrl(services);

    internal static async Task AddAsync(RequestContext<CallToolRequestParams> context, CallToolResult result, string transport, CancellationToken ct)
    {
        var name = context.Params?.Name;
        if (name is null) return;
        var plugin = !PluginMcpTools.BuiltInTools.Contains(name);
        if (!plugin && name is not ("search_knowledge" or "get_document" or "get_json_value" or "get_document_hierarchy"
            or "get_table_details" or "find_entities" or "get_entity_relationships" or "trace_dependencies" or "analyze_impact"
            or "get_impact_diagram" or "get_project_structure" or "get_architecture_map" or "get_file_dependencies" or "get_cross_project_map")) return;
        if (result.Content.FirstOrDefault() is not TextContentBlock text) return;
        var diagram = name == "get_impact_diagram";
        JsonObject? evidence;
        if (plugin)
        {
            // Plugins may return arbitrary text. A plugin opts in by supplying an explicit citations array.
            if (!text.Text.AsSpan().TrimStart().StartsWith("{")) return;
            try { evidence = JsonNode.Parse(text.Text) as JsonObject; }
            catch (JsonException) { return; }
            if (evidence?["citations"] is not JsonArray) return;
        }
        else evidence = diagram ? result.StructuredContent?.Deserialize<JsonObject>() : JsonNode.Parse(text.Text) as JsonObject;
        if (evidence is null) return;
        var payload = diagram ? new JsonObject { ["mermaid"] = text.Text } : evidence;

        using var scope = context.Services!.CreateScope();
        var sp = scope.ServiceProvider;
        var access = await sp.GetRequiredService<IMcpAccessContext>().GetScopeAsync(ct);
        var local = transport == "stdio";
        var style = local ? CitationLinkPreferences.Both : await sp.GetRequiredService<CitationLinkPreferences>().GetAsync(access, ct);
        IList<Root> roots = style == CitationLinkPreferences.Dashboard ? [] : await CitationRoots.ListAsync(context.Server, ct);
        var collector = new CitationResults(sp, access, roots, local, style);
        if (plugin)
            await collector.AddPluginCitationsAsync((JsonArray)evidence["citations"]!, ct);
        else
        {
            // Number primary search hits before alternative locations of the same passage.
            if (name == "search_knowledge" && evidence["results"] is JsonArray hits)
                foreach (var hit in hits.OfType<JsonObject>()) await collector.AddLocationAsync(hit, hit, null, null, ct);
            await collector.VisitAsync(evidence, null, null, ct);
        }
        payload["citations"] = JsonSerializer.SerializeToNode(collector.citations, KnowledgeTools.Json);
        var structured = JsonSerializer.SerializeToElement(payload);
        result.StructuredContent = structured;
        result.Content = [diagram ? text : new TextContentBlock { Text = structured.GetRawText() }, .. collector.citations.Take(20).Select(c =>
            new ResourceLinkBlock { Uri = c.ResourceUri!, Name = $"{c.Path}:{c.StartLine}", MimeType = "text/plain", Description = c.Excerpt })];
    }

    private async Task AddPluginCitationsAsync(JsonArray locations, CancellationToken ct)
    {
        // Resolve the referenced document with the caller's scope. Never trust plugin-supplied links, excerpts or paths.
        foreach (var location in locations.OfType<JsonObject>())
        {
            if (location["documentId"] is not JsonValue doc || !doc.TryGetValue<long>(out var id) || id <= 0 ||
                location["startLine"] is not JsonValue first || !first.TryGetValue<int>(out var start) || start <= 0) continue;
            var end = start;
            if (location["endLine"] is JsonValue last && (!last.TryGetValue<int>(out end) || end < start)) continue;
            try
            {
                var summary = await this.reader.GetSummaryAsync(access, id, ct);
                if (Str(location, "projectId") != summary.ProjectId || start > summary.LineCount) continue;
                var canonical = JsonSerializer.SerializeToNode(summary, KnowledgeTools.Json)!.AsObject();
                var range = new JsonObject { ["startLine"] = start, ["endLine"] = Math.Min(end, summary.LineCount) };
                await this.AddLocationAsync(canonical, range, summary.ProjectId, null, ct);
            }
            catch (NotFoundException) { /* The plugin may reference stale or inaccessible evidence. */ }
        }
    }

    private static string? Str(JsonObject obj, string key) =>
        obj[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private async Task VisitAsync(JsonNode? node, string? projectId, string? symbol, CancellationToken ct)
    {
        if (node is JsonArray array)
        {
            foreach (var item in array) await this.VisitAsync(item, projectId, symbol, ct);
            return;
        }
        if (node is not JsonObject obj) return;
        projectId = Str(obj, "projectId") ?? projectId;
        symbol = Str(obj, "qualifiedName") ?? Str(obj, "name") ?? symbol;
        if (obj["document"] is JsonObject doc)
        {
            var range = obj["value"] as JsonObject ?? obj;
            if (range["startLine"] is not null) await this.AddLocationAsync(doc, range, projectId, Str(range, "pointer"), ct);
            return;
        }
        if (obj["documentId"] is JsonValue && obj["startLine"] is not null)
            await this.AddLocationAsync(obj, obj, projectId, symbol, ct);
        else if (projectId is not null && (Str(obj, "manifest") ?? Str(obj, "location")) is { } manifest)
        {
            var line = (int?)obj["manifestLine"] ?? 1;
            if (manifest.LastIndexOf(':') is > 0 and var colon && int.TryParse(manifest[(colon + 1)..], out var parsed))
            {
                line = parsed;
                manifest = manifest[..colon];
            }
            if (CitationFormatter.IsRelativePath(manifest))
            {
                var record = await this.index.FindDocumentByPathAsync(projectId, manifest, false, ct);
                if (record is not null)
                {
                    var location = new JsonObject { ["documentId"] = record.Id, ["projectId"] = projectId, ["source"] = record.SourceName,
                        ["path"] = record.Path, ["startLine"] = line, ["branch"] = record.GitBranch, ["commit"] = record.GitCommit };
                    await this.AddLocationAsync(location, location, projectId, symbol, ct);
                }
            }
        }
        foreach (var (key, value) in obj)
        {
            if (key is "properties" or "metadata" or "attachments") continue;
            if (value is JsonArray or JsonObject) await this.VisitAsync(value, projectId, symbol, ct);
        }
    }

    private async Task<string?> ExcerptAsync(long id, int start, int end, CancellationToken ct)
    {
        // Read only the relevant indexed chunk. Internal citation decoration is not a get_document tool invocation.
        if (!this.excerptChunks.TryGetValue(id, out var chunk) || chunk.StartLine > start || chunk.EndLine < start)
        {
            chunk = (await this.index.GetDocumentChunkPageAsync(id, start, 0, 1, ct)).FirstOrDefault();
            if (chunk is null || chunk.StartLine > end || chunk.EndLine < start) return null;
            this.excerptChunks[id] = chunk;
        }
        using var lines = new StringReader(chunk.Text);
        for (var i = chunk.StartLine; i < start; i++) lines.ReadLine();
        var excerpt = new System.Text.StringBuilder();
        for (var i = Math.Max(start, chunk.StartLine); i <= end && excerpt.Length < 240 && lines.ReadLine() is { } line; i++)
        {
            if (excerpt.Length > 0) excerpt.Append('\n');
            excerpt.Append(line.AsSpan(0, Math.Min(line.Length, 240 - excerpt.Length)));
        }
        return excerpt.ToString();
    }

    private async Task AddLocationAsync(JsonObject obj, JsonObject range, string? inheritedProject, string? symbol, CancellationToken ct)
    {
        if ((long?)obj["documentId"] is not > 0) return;
        var id = (long)obj["documentId"]!;
        var projectId = Str(obj, "projectId") ?? inheritedProject;
        var source = Str(obj, "source");
        var path = Str(obj, "path");
        var branch = Str(obj, "branch");
        var commit = Str(obj, "commit");
        if (source is null)
        {
            if (!this.documents.TryGetValue(id, out var doc))
                this.documents[id] = doc = await this.reader.GetSummaryAsync(access, id, ct);
            (projectId, source, path, branch, commit) = (doc.ProjectId, doc.Source, doc.Path, doc.Branch, doc.Commit);
        }
        if (projectId is null || path is null || !CitationFormatter.IsRelativePath(path) || !CitationFormatter.IsRelativePath(source)) return;
        var start = Math.Max(1, (int?)range["startLine"] ?? 1);
        var end = Math.Max(start, (int?)range["endLine"] ?? start);
        if (!this.seen.Add(CitationFormatter.Location(projectId, source, path, start, end))) return;
        if (!this.projects.TryGetValue(projectId, out var project))
            this.projects[projectId] = project = await services.GetRequiredService<ProjectService>().GetAsync(access, projectId, ct);
        if (project is not { Enabled: true }) return;
        var excerpt = Str(range, "excerpt") ?? Str(range, "content") ?? Str(range, "json");
        excerpt ??= await this.ExcerptAsync(id, start, end, ct);
        var cite = new SourceCitation
        {
            Id = CitationFormatter.PassageId(this.citations.Count + 1), DocumentId = id, ProjectId = projectId, ProjectName = project.Name,
            Source = source, Path = path, StartLine = start, EndLine = end, Branch = branch, Commit = commit,
            Freshness = "unverified", Symbol = symbol, Column = (int?)range["column"], Excerpt = excerpt?[..Math.Min(excerpt.Length, 240)],
            DashboardUrl = this.baseUrl is null ? null : this.baseUrl + CitationFormatter.DashboardPath(id, start),
        };
        var folder = project.Folders.FirstOrDefault(f => f.Name == source);
        IndexedRepository? repo = null;
        if (folder is not null && !this.repositories.TryGetValue(folder.Id, out repo) && folder.GitMode != GitMode.None)
            this.repositories[folder.Id] = repo = await services.GetRequiredService<IndexedRepositoryStore>().GetAsync(folder, ct);
        cite = cite with { RepositoryRelativePath = string.IsNullOrEmpty(repo?.Prefix) ? path : repo.Prefix + "/" + path };
        if (roots.Count > 0 && folder is not null && CitationRoots.Match(roots, folder, path, local, repo) is { } match)
        {
            var (uri, freshness) = local ? await CitationCheckout.InspectAsync(match.Root, match.Relative, cite, async () =>
                (await this.reader.GetAsync(access, id, null, null, start, end, 2000, false, ct)).Content, ct)
                : (CitationRoots.FileUri(match.Root, match.Relative), "unverified");
            cite = cite with { LocalUri = uri, Freshness = freshness };
        }
        if (style == CitationLinkPreferences.Local && cite.LocalUri is not null) cite = cite with { DashboardUrl = null };
        this.citations.Add(CitationFormatter.WithLinks(cite));
    }
}
