// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;

namespace ContextIndex.IntegrationTests.OpenApi;

/// <summary>The plugin package, publisher and license operations are documented and require a browser session (never API keys).</summary>
public sealed class PluginOpenApiTests(OpenApiFixture fixture) : IClassFixture<OpenApiFixture>
{
    private Dictionary<string, JsonElement> Operations() => fixture.Document.GetProperty("paths").EnumerateObject()
        .SelectMany(path => path.Value.EnumerateObject().Where(m => m.Name is "get" or "put" or "post" or "delete")
            .Select(m => (Key: $"{m.Name.ToUpperInvariant()} {path.Name}", m.Value)))
        .ToDictionary(o => o.Key, o => o.Value, StringComparer.Ordinal);

    [Fact]
    public void Plugin_package_trust_and_license_operations_need_an_administrator_and_are_documented()
    {
        var operations = Operations();
        Assert.DoesNotContain(operations.Keys, k => k.Contains("/plugins/publishers", StringComparison.Ordinal) ||
            k.EndsWith("/plugins/package-policy", StringComparison.Ordinal));
        string[] keys =
        [
            "GET /api/v1/admin/plugins/{pluginId}/lifecycle", "POST /api/v1/admin/plugins/packages", "DELETE /api/v1/admin/plugins/packages/{pluginId}",
            "GET /api/v1/admin/plugins/licenses/{pluginId}", "PUT /api/v1/admin/plugins/licenses/{pluginId}",
            "DELETE /api/v1/admin/plugins/licenses/{pluginId}",
        ];
        foreach (var key in keys)
        {
            Assert.True(operations.TryGetValue(key, out var operation), key + " is missing");
            OpenApiDocumentTests.AssertScoped(operation, "admin", key);
            Assert.False(string.IsNullOrWhiteSpace(operation.GetProperty("summary").GetString()), key);
            Assert.True(operation.GetProperty("responses").TryGetProperty("403", out _), key + " documents 403");
        }
        var upload = operations["POST /api/v1/admin/plugins/packages"];
        var content = upload.GetProperty("requestBody").GetProperty("content");
        Assert.True(content.TryGetProperty("application/vnd.contextindex.plugin-package", out _));
        Assert.True(content.TryGetProperty("application/zip", out _));
        Assert.Contains("PluginInstallResult", upload.GetProperty("responses").GetProperty("200").GetProperty("content").GetProperty("application/json")
            .GetProperty("schema").GetProperty("$ref").GetString(), StringComparison.Ordinal);
        Assert.True(upload.GetProperty("responses").TryGetProperty("413", out _));
        Assert.Contains("PluginOverview", operations["GET /api/v1/admin/plugins"].GetProperty("responses").GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString(), StringComparison.Ordinal);
    }
}
