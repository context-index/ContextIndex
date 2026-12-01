// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Mcp;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.Telemetry;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;

namespace ContextIndex.IntegrationTests.Mcp;

/// <summary>The web host with the shop-system corpus, a log capture and an access context that can be made to fail unexpectedly.</summary>
public sealed class McpToolErrorFixture : ContextIndexWebFactory, IAsyncLifetime
{
    public LogCapture Logs { get; } = new();
    public string AdminKey { get; private set; } = "";
    public string DocsOnlyKey { get; private set; } = "";

    /// <summary>While set, resolving the caller throws an exception no ContextIndex code expects (a genuine server error).</summary>
    public volatile bool FailUnexpectedly;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        McpTestSupport.ConfigureTestKeys(builder);
        // The SDK's own Information entries ("completed. IsError = True") are filtered by the base factory; the tool-call filter's
        // Information entry is what an expected error leaves in the log.
        builder.UseSetting("Logging:LogLevel:ContextIndex.Mcp", "Information");
        builder.ConfigureTestServices(services =>
        {
            services.AddLogging(b => b.AddProvider(Logs));
            services.AddScoped<IMcpAccessContext>(sp => new FaultyAccessContext(this, ActivatorUtilities.CreateInstance<HttpMcpAccessContext>(sp)));
        });
    }

    public async ValueTask InitializeAsync()
    {
        var admin = await EnsureInitializedAsync();
        await ShopSystemCorpus.CreateAndIndexAsync(Services, Path.Combine(Root, "sources", "shop-system"));
        AdminKey = await CreateApiKeyAsync(admin);
        DocsOnlyKey = await CreateApiKeyAsync(admin, ["shop-docs"]);
    }

    public Task<McpClient> ConnectAsync(string key) =>
        McpTestSupport.ConnectHttpAsync(CreateClient(), new Dictionary<string, string> { ["X-Api-Key"] = key }, "contextindex-error-test");

    private sealed class FaultyAccessContext(McpToolErrorFixture fixture, IMcpAccessContext inner) : IMcpAccessContext
    {
        public Task<ContextIndex.Core.Security.AccessScope> GetScopeAsync(CancellationToken cancellationToken) =>
            fixture.FailUnexpectedly ? throw new NotSupportedException("simulated server fault") : inner.GetScopeAsync(cancellationToken);
    }
}

/// <summary>
/// Expected errors of MCP clients (unknown document or project, no access, invalid or missing arguments) are error results with the
/// message and leave no Error entry (no stack trace) in the log; a genuine server error is still logged at Error with its stack trace.
/// </summary>
public sealed class McpToolErrorLoggingTests(McpToolErrorFixture host) : IClassFixture<McpToolErrorFixture>
{
    public static TheoryData<string, string, string, string, int> UserErrors => new()
    {
        // key, tool, arguments (JSON), expected message part, expected analytics status
        { "admin", "get_document", """{"projectId":"shop-db","path":"docs/routing.md"}""", "not found", 404 },
        { "admin", "get_document_hierarchy", """{"projectId":"no-such-project"}""", "not found", 404 },
        { "docs", "get_document", """{"projectId":"shop-db","path":"schema.sql"}""", "not found", 404 },
        { "admin", "search_knowledge", """{"query":"orders","mode":"fuzzy"}""", "Mode", 400 },
        { "admin", "trace_dependencies", """{"entity":"table:sales.orders","direction":"sideways"}""", "direction", 400 },
        { "admin", "get_entity_relationships", """{"entity":"table:does.not_exist"}""", "No indexed entity", 404 },
        // Arguments the SDK cannot bind: a missing required argument and a value of the wrong type.
        { "admin", "find_entities", """{}""", "name", 400 },
        { "admin", "get_document", """{"documentId":"not-a-number"}""", "Invalid arguments", 400 },
    };

    [Theory]
    [MemberData(nameof(UserErrors))]
    public async Task Expected_errors_are_error_results_without_an_error_log_entry(string key, string tool, string arguments, string message, int status)
    {
        await using var client = await host.ConnectAsync(key == "docs" ? host.DocsOnlyKey : host.AdminKey);
        var before = host.Logs.Entries.Count;

        var text = await McpTestSupport.CallErrorAsync(client, tool,
            System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object?>>(arguments)!);

        Assert.StartsWith($"An error occurred invoking '{tool}': ", text, StringComparison.Ordinal);
        Assert.Contains(message, text, StringComparison.Ordinal);
        Assert.DoesNotContain(SafeErrorsGeneric, text, StringComparison.Ordinal);
        var entries = host.Logs.Entries.Skip(before).ToList();
        Assert.DoesNotContain(entries, e => e.StartsWith("Error ", StringComparison.Ordinal) || e.StartsWith("Critical ", StringComparison.Ordinal));
        var logged = Assert.Single(entries, e => e.Contains($"MCP tool {tool} returned an error to the client ({status})", StringComparison.Ordinal));
        Assert.StartsWith("Information ", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", logged, StringComparison.Ordinal);

        // The MCP analytics count the call as a failed call with the status of the error (like the HTTP API), not as a server error.
        var analytics = await AnalyticsAsync(tool);
        Assert.Contains(analytics.StatusCodes, s => s.Name == status.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(analytics.Totals.Failures >= 1);
    }

    [Fact]
    public async Task Unexpected_exceptions_are_still_logged_at_error_with_the_stack_trace()
    {
        await using var client = await host.ConnectAsync(host.AdminKey);
        var before = host.Logs.Entries.Count;
        host.FailUnexpectedly = true;
        string text;
        try
        {
            text = await McpTestSupport.CallErrorAsync(client, "get_indexing_status", new());
        }
        finally
        {
            host.FailUnexpectedly = false;
        }

        // The client gets the generic message, never the internal one.
        Assert.Contains(SafeErrorsGeneric, text, StringComparison.Ordinal);
        Assert.DoesNotContain("simulated server fault", text, StringComparison.Ordinal);
        var errors = host.Logs.Entries.Skip(before).Where(e => e.StartsWith("Error ", StringComparison.Ordinal)).ToList();
        Assert.Contains(errors, e => e.Contains("MCP tool get_indexing_status failed", StringComparison.Ordinal)
                                     && e.Contains("simulated server fault", StringComparison.Ordinal) && e.Contains("   at ", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("ModelContextProtocol", StringComparison.Ordinal) && e.Contains("threw an unhandled exception", StringComparison.Ordinal));

        var analytics = await AnalyticsAsync("get_indexing_status");
        Assert.Contains(analytics.StatusCodes, s => s.Name == "500");
    }

    private const string SafeErrorsGeneric = ContextIndex.Core.Security.SafeErrors.GenericMessage;

    private async Task<RequestAnalytics> AnalyticsAsync(string tool)
    {
        using var scope = host.Services.CreateScope();
        Assert.True(scope.ServiceProvider.GetRequiredService<RequestTelemetry>().Enabled);
        var analytics = scope.ServiceProvider.GetRequiredService<RequestAnalyticsService>();
        await analytics.FlushPendingAsync(TestContext.Current.CancellationToken);
        return await analytics.GetAsync(new RequestQuery { Channels = [RequestChannels.Mcp], Operation = tool, Range = "1h" }, TestContext.Current.CancellationToken);
    }
}
