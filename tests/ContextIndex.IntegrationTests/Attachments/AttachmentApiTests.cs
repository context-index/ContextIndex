// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using ContextIndex.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Attachments;

/// <summary>
/// The attachment endpoints over HTTP and MCP: details and the file for readers of the project (session or API key, 404 for others), inline
/// previews of images with a sandbox, short-lived download links (issued audited, usable without credentials, refused when forged), and MCP
/// get_document of a PDF returning its text, its metadata and a download link (no bytes).
/// </summary>
public sealed class AttachmentApiTests : IClassFixture<AttachmentApiTests.Fixture>
{
    private readonly Fixture fixture;

    public AttachmentApiTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string ReaderKey { get; private set; } = "";
        public string StrangerKey { get; private set; } = "";
        public byte[] Pdf { get; } = AttachmentFixtures.Pdf(["Cover", "Escalation matrix zqxescalation"], title: "Support manual");
        public byte[] Png { get; } = AttachmentFixtures.Png(64, 48);

        public async ValueTask InitializeAsync()
        {
            await EnsureAdminAsync();
            var folder = Path.Combine(Root, "sources", "manuals");
            Directory.CreateDirectory(Path.Combine(folder, "img"));
            await File.WriteAllBytesAsync(Path.Combine(folder, "support.pdf"), Pdf);
            await File.WriteAllBytesAsync(Path.Combine(folder, "img", "matrix.png"), Png);
            await File.WriteAllTextAsync(Path.Combine(folder, "index.md"), "# Manuals\n\n![Escalation matrix](img/matrix.png)\n");
            using (var scope = Services.CreateScope())
                await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(Admin, new Project
                {
                    Id = "manuals", Name = "manuals", IndexingMode = IndexingMode.Manual,
                    Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
                });
            var run = await IndexAsync("manuals");
            Assert.True(run.Status is Core.Indexing.IndexRunStatus.Succeeded, run.Summary + run.Error);
            await CreateIndexedProjectAsync("other", new Dictionary<string, string> { ["other.md"] = "# Other\n" });
            var reader = await CreateUserAsync("attachment-reader", Roles.Reader);
            await GrantAsync("manuals", PrincipalType.User, reader, AccessLevel.Read);
            ReaderKey = await CreateKeyAsync(reader);
            var stranger = await CreateUserAsync("attachment-stranger", Roles.Reader);
            await GrantAsync("other", PrincipalType.User, stranger, AccessLevel.Read);
            StrangerKey = await CreateKeyAsync(stranger);
        }
    }

    private async Task<long> DocumentIdAsync(HttpClient client, string path)
    {
        var document = await client.GetFromJsonAsync<JsonElement>($"/api/v1/projects/manuals/document?path={Uri.EscapeDataString(path)}&maxLines=1");
        return document.GetProperty("document").GetProperty("documentId").GetInt64();
    }

    [Fact]
    public async Task Readers_get_details_and_the_original_file_others_get_404()
    {
        var client = fixture.CreateKeyClient(fixture.ReaderKey);
        var pdf = await DocumentIdAsync(client, "docs/support.pdf");
        var details = await client.GetFromJsonAsync<JsonElement>($"/api/v1/documents/{pdf}/attachment");
        Assert.Equal("pdf", details.GetProperty("attachment").GetProperty("format").GetString());
        Assert.Equal(2, details.GetProperty("parts").GetArrayLength());

        var download = await client.GetAsync($"/api/v1/documents/{pdf}/file");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("nosniff", download.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(fixture.Pdf, await download.Content.ReadAsByteArrayAsync());

        var png = await DocumentIdAsync(client, "docs/img/matrix.png");
        var preview = await client.GetAsync($"/api/v1/documents/{png}/file?inline=true");
        Assert.Equal("inline", preview.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Contains("sandbox", preview.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Equal(fixture.Png, await preview.Content.ReadAsByteArrayAsync());

        var stranger = fixture.CreateKeyClient(fixture.StrangerKey);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/documents/{pdf}/file")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/documents/{pdf}/attachment")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/v1/documents/{pdf}/download-link", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.CreateClient().GetAsync($"/api/v1/documents/{pdf}/file")).StatusCode);
    }

    [Fact]
    public async Task Download_links_work_without_credentials_are_audited_and_refuse_forged_tokens()
    {
        var client = fixture.CreateKeyClient(fixture.ReaderKey);
        var pdf = await DocumentIdAsync(client, "docs/support.pdf");
        var response = await client.PostAsync($"/api/v1/documents/{pdf}/download-link", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var link = await response.Content.ReadFromJsonAsync<JsonElement>();
        var url = link.GetProperty("url").GetString()!;
        Assert.StartsWith("/api/v1/attachments/download?token=", url, StringComparison.Ordinal);
        Assert.StartsWith("http://localhost/api/v1/attachments/download?token=", link.GetProperty("absoluteUrl").GetString(), StringComparison.Ordinal);
        Assert.Equal("support.pdf", link.GetProperty("fileName").GetString());

        var anonymous = fixture.CreateClient();
        var file = await anonymous.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal(fixture.Pdf, await file.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.GetAsync(url[..^6] + "AAAAAA")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.GetAsync("/api/v1/attachments/download?token=")).StatusCode);

        using var scope = fixture.Services.CreateScope();
        var audit = scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking();
        var issued = await audit.Where(a => a.Action == "attachment.download-link-issued" && a.Target == "manuals/docs/support.pdf").ToListAsync();
        Assert.Contains(issued, a => a.Actor == "attachment-reader" && a.Details!.Contains("valid 10 min", StringComparison.Ordinal));
        Assert.Contains(await audit.Where(a => a.Action == "attachment.downloaded").ToListAsync(), a => a.Details!.Contains("link", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Mcp_get_document_of_an_attachment_returns_text_metadata_and_a_link_not_bytes()
    {
        var client = fixture.CreateKeyClient(fixture.ReaderKey);
        var response = await WebTestFactory.CallMcpToolAsync(client, "get_document", new { projectId = "manuals", path = "docs/support.pdf" });
        var text = WebTestFactory.McpText(response, out var isError);
        Assert.False(isError, text);
        using var json = JsonDocument.Parse(text);
        var root = json.RootElement;
        Assert.Contains("zqxescalation", root.GetProperty("content").GetString(), StringComparison.Ordinal);
        Assert.Equal("application/pdf", root.GetProperty("attachment").GetProperty("mediaType").GetString());
        var link = root.GetProperty("downloadLink");
        Assert.StartsWith("/api/v1/attachments/download?token=", link.GetProperty("url").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await fixture.CreateClient().GetAsync(link.GetProperty("url").GetString())).StatusCode);

        // Search over MCP lists the image the Markdown passage shows.
        var search = WebTestFactory.McpText(await WebTestFactory.CallMcpToolAsync(client, "search_knowledge", new { query = "Escalation matrix", mode = "keyword", projectIds = new[] { "manuals" } }), out _);
        using var results = JsonDocument.Parse(search);
        Assert.Contains(results.RootElement.GetProperty("results").EnumerateArray(), r =>
            r.GetProperty("attachments").EnumerateArray().Any(a => a.GetProperty("attachment").GetProperty("format").GetString() == "png"));
    }
}
