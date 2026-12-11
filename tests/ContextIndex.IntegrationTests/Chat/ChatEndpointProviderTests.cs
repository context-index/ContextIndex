// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Local fake Ollama and OpenAI-compatible servers on loopback: request format (model, messages, streaming, options), streamed parsing, usage,
/// the API key header (OpenAI-compatible only), model listing, and that a model the endpoint does not list is reported as unavailable.
/// </summary>
public sealed class ChatEndpointProviderTests(ChatFixture fixture) : IClassFixture<ChatFixture>, IAsyncLifetime
{
    private WebApplication? server;
    private string baseUrl = "";
    private readonly ConcurrentQueue<(string Path, string Body, string? Authorization)> requests = new();

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(k => k.Listen(IPAddress.Loopback, 0));
        server = builder.Build();
        server.MapGet("/api/tags", () => Results.Text("""{"models":[{"name":"llama3.2:3b"},{"name":"qwen3:4b"}]}""", "application/json"));
        server.MapPost("/api/chat", async (HttpContext http) =>
        {
            var body = await new StreamReader(http.Request.Body).ReadToEndAsync();
            requests.Enqueue(("/api/chat", body, http.Request.Headers.Authorization.ToString()));
            http.Response.ContentType = "application/x-ndjson";
            foreach (var part in new[] { "Orders are cancelled ", "within 14 days [P1]." })
                await http.Response.WriteAsync(JsonSerializer.Serialize(new { message = new { role = "assistant", content = part }, done = false }) + "\n");
            await http.Response.WriteAsync("""{"done":true,"prompt_eval_count":321,"eval_count":12}""" + "\n");
        });
        server.MapGet("/v1/models", () => Results.Text("""{"data":[{"id":"local-model"}]}""", "application/json"));
        server.MapPost("/v1/chat/completions", async (HttpContext http) =>
        {
            var body = await new StreamReader(http.Request.Body).ReadToEndAsync();
            requests.Enqueue(("/v1/chat/completions", body, http.Request.Headers.Authorization.ToString()));
            http.Response.ContentType = "text/event-stream";
            foreach (var part in new[] { "Refunds go to ", "the original payment method [P1]." })
                await http.Response.WriteAsync("data: " + JsonSerializer.Serialize(new { choices = new[] { new { delta = new { content = part } } } }) + "\n\n");
            await http.Response.WriteAsync("data: " + """{"choices":[],"usage":{"prompt_tokens":400,"completion_tokens":9}}""" + "\n\n");
            await http.Response.WriteAsync("data: [DONE]\n\n");
        });
        await server.StartAsync();
        baseUrl = server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/');
    }

    public async ValueTask DisposeAsync()
    {
        await fixture.Factory.ConfigureChatAsync();
        if (server is not null) await server.DisposeAsync();
    }

    [Fact]
    public async Task Ollama_answers_are_streamed_with_usage_and_validated_citations()
    {
        await fixture.Factory.ConfigureChatAsync(s => s with
        {
            DefaultModel = "ollama:qwen3:4b", Ollama = new EndpointSettings { Enabled = true, Endpoint = baseUrl },
        });
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var status = await fixture.WithChatAsync(c => c.GetStatusAsync(alice, CancellationToken.None));
        Assert.Contains(status.Models, m => m.Ref == "ollama:qwen3:4b" && m.Available && !m.Remote);
        var conversation = await fixture.CreateAsync(alice, ChatScopeModes.Project, "orders");
        var events = await fixture.AskAsync(alice, conversation.Conversation.Id, "How are orders cancelled?");
        var done = Assert.Single(events, e => e.IsTerminal);
        Assert.Equal(ChatStreamEventTypes.Done, done.Type);
        Assert.Equal("Orders are cancelled within 14 days [P1].", done.Message!.Content);
        Assert.Equal(321, done.Message.PromptTokens);
        Assert.Equal(12, done.Message.CompletionTokens);
        Assert.Equal(["P1"], done.Message.Citations.Select(c => c.Id));

        var request = JsonDocument.Parse(requests.Last(r => r.Path == "/api/chat").Body).RootElement;
        Assert.Equal("qwen3:4b", request.GetProperty("model").GetString());
        Assert.True(request.GetProperty("stream").GetBoolean());
        Assert.Equal("system", request.GetProperty("messages")[0].GetProperty("role").GetString());
        Assert.Contains("<source id=\"P1\"", request.GetProperty("messages").EnumerateArray().Last().GetProperty("content").GetString(), StringComparison.Ordinal);
        Assert.Equal(new ChatSettings().ContextLength, request.GetProperty("options").GetProperty("num_ctx").GetInt32());
    }

    [Fact]
    public async Task The_stored_api_key_is_removed_when_the_endpoint_moves_to_another_server()
    {
        var ct = TestContext.Current.CancellationToken;
        var secrets = fixture.Factory.Services.GetRequiredService<IChatSecretStore>();
        var store = fixture.Factory.Services.GetRequiredService<IChatSettingsStore>();
        var admin = ContextIndex.Core.Security.AccessScope.LocalAdministrator("test");
        await fixture.Factory.ConfigureChatAsync(s => s with { OpenAiCompatible = new EndpointSettings { Enabled = true, Endpoint = baseUrl + "/v1" } });
        await secrets.SetAsync(ChatSecrets.OpenAiApiKey, "sk-local-test-key-1234567890", "admin", null, ct);
        try
        {
            var service = fixture.Factory.Services.GetRequiredService<ContextIndex.Infrastructure.Chat.ChatAdministrationService>();
            async Task SaveEndpointAsync(string endpoint)
            {
                var current = await store.GetAsync(ct);
                await service.SaveSettingsAsync(admin, new ContextIndex.Infrastructure.Chat.SaveChatSettingsRequest
                {
                    Settings = current with { OpenAiCompatible = current.OpenAiCompatible with { Endpoint = endpoint } },
                }, ct);
            }
            // Another path on the same server keeps the key.
            await SaveEndpointAsync(baseUrl);
            Assert.True(await secrets.HasAsync(ChatSecrets.OpenAiApiKey, ct));
            // Another host name removes it: it has to be entered again for the new server.
            await SaveEndpointAsync(baseUrl.Replace("127.0.0.1", "localhost", StringComparison.Ordinal));
            Assert.False(await secrets.HasAsync(ChatSecrets.OpenAiApiKey, ct));
        }
        finally
        {
            await secrets.SetAsync(ChatSecrets.OpenAiApiKey, null, "admin", null, ct);
        }
    }

    [Fact]
    public async Task OpenAi_compatible_answers_use_the_stored_api_key_and_unknown_models_are_unavailable()
    {
        var secrets = fixture.Factory.Services.GetRequiredService<IChatSecretStore>();
        await secrets.SetAsync(ChatSecrets.OpenAiApiKey, "sk-local-test-key-1234567890", "admin", null);
        try
        {
            await fixture.Factory.ConfigureChatAsync(s => s with
            {
                DefaultModel = "openai:local-model", OpenAiCompatible = new EndpointSettings { Enabled = true, Endpoint = baseUrl + "/v1" },
            });
            var alice = await fixture.ScopeAsync(fixture.AliceId);
            var conversation = await fixture.CreateAsync(alice, ChatScopeModes.Project, "orders");
            var done = Assert.Single(await fixture.AskAsync(alice, conversation.Conversation.Id, "Where do refunds go?"), e => e.IsTerminal);
            Assert.Equal("Refunds go to the original payment method [P1].", done.Message!.Content);
            Assert.Equal(9, done.Message.CompletionTokens);
            var request = requests.Last(r => r.Path == "/v1/chat/completions");
            Assert.Equal("Bearer sk-local-test-key-1234567890", request.Authorization);
            var body = JsonDocument.Parse(request.Body).RootElement;
            Assert.Equal("local-model", body.GetProperty("model").GetString());
            // The key is a transport credential only: never part of the prompt.
            Assert.DoesNotContain("sk-local-test-key", request.Body, StringComparison.Ordinal);

            await fixture.Factory.ConfigureChatAsync(s => s with
            {
                DefaultModel = "openai:not-served", OpenAiCompatible = new EndpointSettings { Enabled = true, Endpoint = baseUrl },
            });
            var missing = await Assert.ThrowsAsync<ContextIndex.Modules.Chat.Runtime.ChatModelUnavailableException>(() =>
                fixture.AskAsync(alice, conversation.Conversation.Id, "Where do refunds go?"));
            Assert.Contains("not-served", missing.Message, StringComparison.Ordinal);
        }
        finally
        {
            await secrets.SetAsync(ChatSecrets.OpenAiApiKey, null, "admin", null);
        }
    }
}
