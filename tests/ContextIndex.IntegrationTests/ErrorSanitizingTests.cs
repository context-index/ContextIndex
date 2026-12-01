// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net.Http.Json;
using System.Net;
using ContextIndex.Core.Security;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// Unexpected (framework/database) errors in production: the details are logged, but API, MCP and UI callers only get a
/// generic message — no SQL, table names, paths or stack traces.
/// </summary>
public sealed class ErrorSanitizingTests : IClassFixture<ErrorSanitizingTests.Fixture>
{
    private static readonly string[] Internals = ["kn_documents", "SQLite", "no such table", "   at ", "Microsoft.Data", ".cs:line"];
    private readonly Fixture fixture;

    public ErrorSanitizingTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public LogCapture Logs { get; } = new();
        public string AdminKey { get; private set; } = "";

        protected override string EnvironmentName => "Production";

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.AddLogging(b => b.AddProvider(Logs).SetMinimumLevel(LogLevel.Information));

        public async ValueTask InitializeAsync()
        {
            var admin = await EnsureAdminAsync();
            await CreateIndexedProjectAsync("alpha", new Dictionary<string, string> { ["alpha.md"] = "# Alpha\n\nThe zanzibar procedure.\n" });
            AdminKey = await CreateKeyAsync(admin);
        }

        /// <summary>Breaks the knowledge store (renames a table) so that queries fail inside the database provider.</summary>
        public async Task<IAsyncDisposable> BreakKnowledgeStoreAsync()
        {
            await RenameAsync("kn_documents", "kn_documents_moved");
            return new Restore(this);
        }

        /// <summary>Breaks (or restores) the shared knowledge tables and every project database.</summary>
        private async Task RenameAsync(string from, string to)
        {
            var projectDatabases = Directory.Exists(Path.Combine(DataDirectory, "projects"))
                ? Directory.EnumerateFiles(Path.Combine(DataDirectory, "projects"), "*.db") : [];
            foreach (var file in projectDatabases.Prepend(Path.Combine(DataDirectory, "contextindex.db")))
            {
                await using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = $"ALTER TABLE {from} RENAME TO {to}";
                await command.ExecuteNonQueryAsync();
            }
        }

        private sealed class Restore(Fixture owner) : IAsyncDisposable
        {
            public async ValueTask DisposeAsync() => await owner.RenameAsync("kn_documents_moved", "kn_documents");
        }
    }

    private static void AssertNoInternals(string text)
    {
        foreach (var fragment in Internals) Assert.DoesNotContain(fragment, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Database_errors_are_not_returned_by_the_http_api()
    {
        var client = fixture.CreateKeyClient(fixture.AdminKey);
        await using (await fixture.BreakKnowledgeStoreAsync())
        {
            var response = await client.GetAsync("/api/v1/projects/alpha/documents");
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            AssertNoInternals(await response.Content.ReadAsStringAsync());

            // A federated search reports the failing project database as a partial failure with a safe reason.
            var search = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/search?mode=keyword&q=zanzibar");
            Assert.True(search.GetProperty("partial").GetBoolean());
            foreach (var failure in search.GetProperty("failedProjects").EnumerateArray()) AssertNoInternals(failure.GetRawText());
            foreach (var warning in search.GetProperty("warnings").EnumerateArray()) AssertNoInternals(warning.GetRawText());
        }
        // ... but the details are in the server log for the operator.
        Assert.Contains(fixture.Logs.Entries, e => e.Contains("no such table", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects/alpha/documents")).StatusCode);
    }

    [Fact]
    public async Task Database_errors_are_not_returned_by_mcp_tools()
    {
        var client = fixture.CreateKeyClient(fixture.AdminKey);
        await using (await fixture.BreakKnowledgeStoreAsync())
        {
            var response = await WebTestFactory.CallMcpToolAsync(client, "get_document", new { projectId = "alpha", path = "src/alpha.md" });
            var text = WebTestFactory.McpText(response, out var isError);
            Assert.True(isError);
            Assert.Contains(SafeErrors.GenericMessage, text, StringComparison.Ordinal);
            AssertNoInternals(response.GetRawText());

            // search_knowledge answers with the failing project listed as a partial failure (safe reason, no internals).
            var search = WebTestFactory.McpText(await WebTestFactory.CallMcpToolAsync(client, "search_knowledge", new { query = "zanzibar", mode = "keyword" }), out var searchError);
            Assert.False(searchError);
            using var json = System.Text.Json.JsonDocument.Parse(search);
            Assert.True(json.RootElement.GetProperty("partial").GetBoolean());
            foreach (var failure in json.RootElement.GetProperty("failedProjects").EnumerateArray()) AssertNoInternals(failure.GetRawText());
        }
    }

    [Fact]
    public async Task Ui_errors_are_generic_in_production()
    {
        // Interactive components: no detailed circuit errors outside development.
        Assert.False(fixture.Services.GetRequiredService<IOptions<CircuitOptions>>().Value.DetailedErrors);
        // Server-rendered pages: an unexpected status renders the generic error page without details.
        var page = await fixture.CreateClientFrom("127.0.0.1").GetAsync("/error");
        AssertNoInternals(await page.Content.ReadAsStringAsync());
    }
}
