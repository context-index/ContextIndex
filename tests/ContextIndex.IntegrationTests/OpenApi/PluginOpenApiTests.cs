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
    public void Plugin_package_trust_and_license_operations_are_session_only_and_documented()
    {
        var operations = Operations();
        string[] keys =
        [
            "POST /api/v1/admin/plugins/packages", "DELETE /api/v1/admin/plugins/packages/{pluginId}", "GET /api/v1/admin/plugins/publishers",
            "POST /api/v1/admin/plugins/publishers/preview", "POST /api/v1/admin/plugins/publishers", "DELETE /api/v1/admin/plugins/publishers/{fingerprint}",
            "PUT /api/v1/admin/plugins/package-policy", "GET /api/v1/admin/plugins/licenses/{pluginId}", "PUT /api/v1/admin/plugins/licenses/{pluginId}",
            "DELETE /api/v1/admin/plugins/licenses/{pluginId}",
        ];
        foreach (var key in keys)
        {
            Assert.True(operations.TryGetValue(key, out var operation), key + " is missing");
            var schemes = operation.GetProperty("security").EnumerateArray().SelectMany(r => r.EnumerateObject().Select(p => p.Name)).ToList();
            Assert.Equal(["Cookie"], schemes);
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
