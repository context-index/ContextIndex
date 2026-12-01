// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests;

public sealed class RequestBodyLimitTests
{
    [Fact]
    public async Task Body_limit_returns_a_problem_and_logs_one_warning_per_request()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = new WebTestFactory();
        host.UseKestrel(options => options.Limits.MaxRequestBodySize = 1024);
        await host.EnsureAdminAsync();
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { BaseAddress = host.ClientOptions.BaseAddress };
        using var login = await WebTestFactory.PostLoginAsync(client, "admin", WebTestFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        client.DefaultRequestHeaders.Add("X-Requested-With", "ContextIndex");
        using var logs = new LogCapture();
        host.Services.GetRequiredService<ILoggerFactory>().AddProvider(logs);
        foreach (var path in new[] { "/mcp", "/api/v1/account/api-keys" })
        foreach (var chunked in new[] { false, true })
        {
            var before = logs.Entries.Count;
            using var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = new StringContent(new string(' ', 1100) + "{}", Encoding.UTF8, "application/json"),
            };
            request.Headers.Accept.ParseAdd("application/json, text/event-stream");
            request.Headers.TransferEncodingChunked = chunked;
            using var response = await client.SendAsync(request, ct);

            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            Assert.Equal(413, problem.GetProperty("status").GetInt32());
            Assert.Equal("The request body is too large.", problem.GetProperty("detail").GetString());
            Assert.Single(logs.Entries.Skip(before), e => e.StartsWith("Warning ", StringComparison.Ordinal) && e.Contains("Request body exceeded the size limit", StringComparison.Ordinal));
        }
    }
}
