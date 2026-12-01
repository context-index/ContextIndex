// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Cli.Framework;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// The read views of the knowledge pages (documents, hierarchy, entities, tables, trace, impact, graph explorer) and the reports, over the HTTP
/// API: any API key reads them (only the projects its owner may read). Locally, the same views are the tools of <c>contextindex mcp</c>.
/// </summary>
public static class KnowledgeCommands
{
    private static readonly CliOption[] GraphFilter =
    [
        CliOption.Text("project", "id", "Only these projects (repeatable).", repeatable: true), CliOption.Text("branch", "name", "Only evidence from this Git branch."),
        CliOption.Flag("approved-only", "Only evidence from approved folders."), CliOption.Flag("committed-only", "Only committed content."),
        CliOption.Text("certainty", "level", "Minimum certainty: verified, documented (default) or inferred."),
    ];

    private static (string, object?)[] Filter(CliContext c) =>
    [
        ("project", c.Values("project")), ("branch", c.Value("branch")), ("approvedOnly", c.Has("approved-only") ? true : null),
        ("committedOnly", c.Has("committed-only") ? true : null), ("minimumCertainty", c.Value("certainty")),
    ];

    public static IEnumerable<CliCommand> All()
    {
        yield return Api.Get("documents show", "<id>", "Read an indexed document by its id (line ranges for long documents).", "GET /api/v1/documents/{id}",
            c => RemoteApi.Query($"api/v1/documents/{E(c.Argument(0, "document id"))}", ("startLine", c.IntValue("start")), ("endLine", c.IntValue("end")),
                ("maxLines", c.IntValue("max-lines")), ("outline", c.Has("outline") ? true : null)), null, DocumentOptions);
        yield return Api.Get("documents get", "<project> <path>", "Read an indexed document by project and path.", "GET /api/v1/projects/{projectId}/document",
            c => RemoteApi.Query($"api/v1/projects/{E(c.Argument(0, "project id"))}/document", ("path", c.Argument(1, "path")), ("startLine", c.IntValue("start")),
                ("endLine", c.IntValue("end")), ("maxLines", c.IntValue("max-lines")), ("outline", c.Has("outline") ? true : null)), null, DocumentOptions);
        yield return Api.Get("documents json", "<id> [pointer]", "A value of an indexed JSON document by JSON Pointer (e.g. /cases/12/result), without reading the whole file.",
            "GET /api/v1/documents/{id}/json",
            c => RemoteApi.Query($"api/v1/documents/{E(c.Argument(0, "document id"))}/json", ("pointer", c.OptionalArgument(1) ?? ""),
                ("maxCharacters", c.IntValue("max-chars")), ("maxChildren", c.IntValue("max-children"))), null, JsonValueOptions);
        yield return Api.Get("documents json-get", "<project> <path> [pointer]", "A value of an indexed JSON document by project, path and JSON Pointer.",
            "GET /api/v1/projects/{projectId}/document/json",
            c => RemoteApi.Query($"api/v1/projects/{E(c.Argument(0, "project id"))}/document/json", ("path", c.Argument(1, "path")),
                ("pointer", c.OptionalArgument(2) ?? ""), ("maxCharacters", c.IntValue("max-chars")), ("maxChildren", c.IntValue("max-children"))), null, JsonValueOptions);
        yield return Api.Get("documents list", "<project>", "List the indexed documents of a project.", "GET /api/v1/projects/{projectId}/documents",
            c => RemoteApi.Query($"api/v1/projects/{E(c.Argument(0, "project id"))}/documents", ("pathPrefix", c.Value("path-prefix")), ("kind", c.Value("kind")),
                ("offset", c.IntValue("offset")), ("limit", c.IntValue("limit"))),
            ["id", "path", "kind", "title"],
            [
                CliOption.Text("path-prefix", "path", "Only paths starting with this prefix."), CliOption.Text("kind", "kind", "Only this document kind."),
                CliOption.Text("offset", "n", "Skip n documents."), CliOption.Text("limit", "n", "At most n documents (default 100)."),
            ]);
        yield return Api.Get("documents attachment", "<id>", "Details of an attachment (PDF, Word, PowerPoint, Excel file or image): format, pages or slides, the documents that show it.",
            "GET /api/v1/documents/{id}/attachment", c => $"api/v1/documents/{E(c.Argument(0, "document id"))}/attachment");
        yield return Api.Send("documents download-link", "<id>", "Issue a short-lived download link of an attachment (audited; valid for the minutes of the settings).",
            "POST /api/v1/documents/{id}/download-link", ["attachment.download-link-issued"],
            c => RemoteApi.Query($"api/v1/documents/{E(c.Argument(0, "document id"))}/download-link", ("inline", c.Has("inline") ? true : null)),
            options: [CliOption.Flag("inline", "The link opens images and PDF files in the browser instead of downloading them.")]);
        yield return new CliCommand("documents download", "<id>", "Download the original file of an attachment (audited).", CliModes.Remote,
            [Output], "GET /api/v1/documents/{id}/file", ["attachment.downloaded"],
            c => DownloadAsync(c, $"api/v1/documents/{E(c.Argument(0, "document id"))}/file", $"attachment-{c.Argument(0, "document id")}"));
        yield return Api.Get("documents hierarchy", "<project>", "The documentation hierarchy of a project (numbering, missing or ambiguous parents).",
            "GET /api/v1/projects/{projectId}/hierarchy",
            c => RemoteApi.Query($"api/v1/projects/{E(c.Argument(0, "project id"))}/hierarchy", ("documentId", c.Value("document")),
                ("numberingPrefix", c.Value("prefix")), ("maxDepth", c.IntValue("depth"))), null,
            [CliOption.Text("document", "id", "One document."), CliOption.Text("prefix", "number", "Below this numbering prefix (e.g. 4.2)."), CliOption.Text("depth", "n", "Depth (default 6).")]);
        yield return Api.Get("entities find", "[name]", "Find entities (classes, tables, endpoints, ...) by name and kind.", "GET /api/v1/entities",
            c => RemoteApi.Query("api/v1/entities", [("name", c.OptionalArgument(0)), ("kind", c.Values("kind")), ("exact", c.Has("exact") ? true : null),
                ("page", c.IntValue("page")), ("pageSize", c.IntValue("limit")), .. Filter(c)]),
            ["key", "kind", "name", "projectId"],
            [
                CliOption.Text("kind", "kind", "Only this kind (repeatable).", repeatable: true), CliOption.Flag("exact", "Exact name."), CliOption.Text("page", "n", "The page."),
                CliOption.Text("limit", "n", "Per page (default 25)."), .. GraphFilter,
            ]);
        yield return Api.Get("entities show", "<key>", "An entity's definitions and direct relationships.", "GET /api/v1/entities/details",
            c => RemoteApi.Query("api/v1/entities/details", [("key", c.Argument(0, "entity key")), ("limit", c.IntValue("limit")), .. Filter(c)]), null,
            [CliOption.Text("limit", "n", "At most n relationships (default 50)."), .. GraphFilter]);
        yield return Api.Get("tables show", "<name>", "Consolidated details of a database table or view.", "GET /api/v1/tables/{name}",
            c => RemoteApi.Query($"api/v1/tables/{E(c.Argument(0, "table name"))}", Filter(c)), null, GraphFilter);
        yield return Api.Get("graph trace", "<key>", "Multi-level dependency traversal of an entity.", "GET /api/v1/graph/trace",
            c => RemoteApi.Query("api/v1/graph/trace", [("key", c.Argument(0, "entity key")), ("direction", c.Value("direction")), ("depth", c.IntValue("depth")),
                ("maxNodes", c.IntValue("max-nodes")), .. Filter(c)]), null,
            [CliOption.Text("direction", "direction", "downstream (default), upstream or both."), CliOption.Text("depth", "n", "Depth."), CliOption.Text("max-nodes", "n", "At most n nodes."), .. GraphFilter]);
        yield return Api.Get("graph impact", "<key>", "Impact analysis: what depends on an entity, with paths, certainty and completeness.", "GET /api/v1/graph/impact",
            c => RemoteApi.Query("api/v1/graph/impact", [("key", c.Argument(0, "entity key")), ("depth", c.IntValue("depth")), ("maxNodes", c.IntValue("max-nodes")),
                ("diagram", c.Has("diagram") ? true : null), .. Filter(c)]), null,
            [CliOption.Text("depth", "n", "Depth."), CliOption.Text("max-nodes", "n", "At most n nodes."), CliOption.Flag("diagram", "Include a Mermaid diagram."), .. GraphFilter]);
        yield return Api.Get("graph mermaid", "<key>", "A Mermaid diagram of an entity's relationships.", "GET /api/v1/graph/mermaid",
            c => RemoteApi.Query("api/v1/graph/mermaid", [("key", c.Argument(0, "entity key")), ("direction", c.Value("direction")), ("depth", c.IntValue("depth")), .. Filter(c)]),
            null, [CliOption.Text("direction", "direction", "upstream (default), downstream or both."), CliOption.Text("depth", "n", "Depth."), .. GraphFilter]);
        yield return Api.Get("graph explore", "<view>", "A view of the graph explorer: files, architecture, knowledge or cross-project.",
            "GET /api/v1/graph/explorer/files, GET /api/v1/graph/explorer/architecture, GET /api/v1/graph/explorer/knowledge, GET /api/v1/graph/explorer/cross-project",
            c => RemoteApi.Query($"api/v1/graph/explorer/{E(c.Argument(0, "view"))}", ("project", c.Values("project")), ("expand", c.Values("expand")),
                ("depth", c.IntValue("depth")), ("kind", c.Values("kind")), ("maxNodes", c.IntValue("max-nodes"))), null, ExplorerOptions);
        yield return Api.Get("graph explore-mermaid", "<view>", "A graph explorer view as a Mermaid diagram.", "GET /api/v1/graph/explorer/{view}/mermaid",
            c => RemoteApi.Query($"api/v1/graph/explorer/{E(c.Argument(0, "view"))}/mermaid", ("project", c.Values("project")), ("expand", c.Values("expand")),
                ("depth", c.IntValue("depth")), ("kind", c.Values("kind")), ("maxNodes", c.IntValue("max-nodes"))), null, ExplorerOptions);
        yield return Api.Get("reports statistics", "", "Index and usage statistics of your projects (the Reports page).", "GET /api/v1/reports/statistics",
            c => RemoteApi.Query("api/v1/reports/statistics", ("projectId", c.Value("project")), ("days", c.IntValue("days"))), null,
            [CliOption.Text("project", "id", "One project."), CliOption.Text("days", "n", "The period in days (default 30).")]);
        yield return new("reports summary", "", "Download the summary report as HTML or PDF.", CliModes.Remote,
            [CliOption.Text("format", "format", "html (default) or pdf."), CliOption.Text("project", "id", "One project."), CliOption.Text("days", "n", "The period (default 30)."), Api.Output],
            "GET /api/v1/reports/summary.html, GET /api/v1/reports/summary.pdf", ["reports.summary-exported"],
            c =>
            {
                var format = c.Value("format") ?? "html";
                if (format is not ("html" or "pdf")) throw new CliException("--format must be html or pdf.");
                return DownloadAsync(c, RemoteApi.Query($"api/v1/reports/summary.{format}", ("projectId", c.Value("project")), ("days", c.IntValue("days"))),
                    $"contextindex-report.{format}");
            });
    }

    private static readonly CliOption[] ExplorerOptions =
    [
        CliOption.Text("project", "id", "Projects (repeatable).", repeatable: true), CliOption.Text("expand", "node", "Expand this node (repeatable).", repeatable: true),
        CliOption.Text("depth", "n", "Depth."), CliOption.Text("kind", "kind", "Only these node kinds (repeatable).", repeatable: true),
        CliOption.Text("max-nodes", "n", "At most n nodes."),
    ];

    private static readonly CliOption[] DocumentOptions =
    [
        CliOption.Text("start", "line", "First line."), CliOption.Text("end", "line", "Last line."), CliOption.Text("max-lines", "n", "At most n lines."),
        CliOption.Flag("outline", "Only the outline (headings, symbols)."),
    ];

    private static readonly CliOption[] JsonValueOptions =
    [
        CliOption.Text("max-chars", "n", "At most n characters of the value (default 20000)."),
        CliOption.Text("max-children", "n", "List at most n members or elements (default 50)."),
    ];
}
