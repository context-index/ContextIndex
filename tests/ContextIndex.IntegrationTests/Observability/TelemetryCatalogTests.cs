using System.Diagnostics.Metrics;
using ContextIndex.Core.Diagnostics;

namespace ContextIndex.IntegrationTests.Observability;

/// <summary>Every application instrument belongs to a selectable metric set, and the recording methods emit what the docs list.</summary>
public sealed class TelemetryCatalogTests
{
    [Fact]
    public void Every_instrument_of_the_meter_belongs_to_a_documented_set()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == ContextIndexTelemetry.MeterName)
            {
                lock (names) names.Add(instrument.Name);
            }
        };
        listener.Start();
        ProductMetrics.EnsureGauges();
        // Instruments of the static classes are created when the class is first used.
        ProductMetrics.Search("hybrid", "api", true, 3, 0.01);
        Assert.Contains("contextindex.search.queries", names);

        var expected = new Dictionary<string, string>
        {
            ["contextindex.api.request.duration"] = "api.endpoints",
            ["contextindex.api.key.requests"] = "api.keys",
            ["mcp.server.operation.duration"] = "mcp.tools",
            ["contextindex.ratelimit.rejections"] = "auth.ratelimit",
            ["contextindex.auth.signins"] = "auth.signin",
            ["contextindex.auth.oauth.tokens"] = "auth.oauth",
            ["contextindex.search.queries"] = "search.queries",
            ["contextindex.search.quality.score"] = "search.quality",
            ["gen_ai.client.token.usage"] = "chat.answers",
            ["contextindex.chat.consent.decisions"] = "chat.consent",
            ["contextindex.chat.model.events"] = "chat.models",
            ["contextindex.model.download.completed"] = "chat.models",
            ["contextindex.indexing.runs"] = "indexing.runs",
            ["contextindex.indexing.runs.queued"] = "indexing.runs",
            ["contextindex.indexing.files.processed"] = "indexing.files",
            ["contextindex.indexing.chunks"] = "indexing.files",
            ["contextindex.indexing.watch.events"] = "indexing.watch",
            ["contextindex.knowledge.chunks"] = "knowledge.size",
            ["contextindex.embeddings.generated"] = "embeddings.throughput",
            ["contextindex.embeddings.pending"] = "embeddings.throughput",
            ["contextindex.notifications.deliveries"] = "notifications.delivery",
            ["contextindex.plugins.loads"] = "plugins.lifecycle",
            ["contextindex.backups.runs"] = "operations.maintenance",
            ["contextindex.migrations.last_applied"] = "operations.maintenance",
            ["contextindex.usage_statistics.reports"] = "operations.maintenance",
            ["db.client.connection.count"] = "database.pool",
            ["contextindex.database.size"] = "database.size",
            ["process.uptime"] = "process.runtime",
            ["contextindex.health.status"] = "process.runtime",
            ["contextindex.build.info"] = "process.runtime",
            ["system.cpu.utilization"] = "system.resources",
            ["hw.gpu.utilization"] = "system.resources",
            ["contextindex.requests"] = "http.server",
        };
        foreach (var (name, set) in expected) Assert.Equal(set, TelemetryCatalog.SetOf(ContextIndexTelemetry.MeterName, name));
        foreach (var name in names)
            Assert.True(TelemetryCatalog.IsKnownSet(TelemetryCatalog.SetOf(ContextIndexTelemetry.MeterName, name)), name);
        Assert.Equal("http.server", TelemetryCatalog.SetOf("Microsoft.AspNetCore.Hosting", "http.server.request.duration"));
        Assert.Equal("database.queries", TelemetryCatalog.SetOf("Npgsql", "db.client.operation.duration"));
        // Each set of the UI has an id and every group at least one set.
        Assert.All(TelemetryCatalog.Groups, g => Assert.NotEmpty(g.Sets));
        Assert.Equal(TelemetryCatalog.Sets.Count(), TelemetryCatalog.Sets.Select(s => s.Id).Distinct().Count());
    }

    [Fact]
    public void Recorded_values_carry_low_cardinality_labels_and_user_names_only_when_allowed()
    {
        var recorded = new List<(string Name, double Value, Dictionary<string, object?> Tags)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == ContextIndexTelemetry.MeterName && instrument.Name is "contextindex.api.request.duration" or "gen_ai.client.token.usage"
                    or "contextindex.chat.generated_tokens" or "contextindex.chat.generation.time" or "mcp.server.operation.duration")
                l.EnableMeasurementEvents(instrument);
        };
        void Add(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
        {
            var copy = new Dictionary<string, object?>();
            foreach (var tag in tags) copy[tag.Key] = tag.Value;
            lock (recorded) recorded.Add((instrument.Name, value, copy));
        }
        listener.SetMeasurementEventCallback<double>((i, v, t, _) => Add(i, v, t));
        listener.SetMeasurementEventCallback<long>((i, v, t, _) => Add(i, v, t));
        listener.Start();

        var before = TelemetryLabels.IncludeUserNames;
        try
        {
            TelemetryLabels.IncludeUserNames = false;
            ProductMetrics.ApiRequest("GET", "/api/v1/search", 200, 0.02, "shop", "alice", null);
            TelemetryLabels.IncludeUserNames = true;
            ProductMetrics.McpToolCall("search_knowledge", "http", false, false, 0.03, 120, "shop", "alice", null, 200);
        }
        finally
        {
            TelemetryLabels.IncludeUserNames = before;
        }
        ProductMetrics.ChatAnswer("local:qwen3-4b", "ui", "complete", 1200, 301, 6000, 1000, true, 4, 1, 0);

        var api = Assert.Single(recorded, r => r.Name == "contextindex.api.request.duration" && Equals(r.Tags.GetValueOrDefault("contextindex.project"), "shop"));
        Assert.False(api.Tags.ContainsKey("user.name"));
        Assert.Equal("/api/v1/search", api.Tags["http.route"]);
        var mcp = Assert.Single(recorded, r => r.Name == "mcp.server.operation.duration" && Equals(r.Tags.GetValueOrDefault("gen_ai.tool.name"), "search_knowledge")
                                               && Equals(r.Tags.GetValueOrDefault("user.name"), "alice"));
        Assert.Equal("tools/call", mcp.Tags["mcp.method.name"]);
        // Tokens per second as the chat analytics computes them: (completion - 1) / (duration - first token).
        Assert.Contains(recorded, r => r.Name == "contextindex.chat.generated_tokens" && r.Value == 300);
        Assert.Contains(recorded, r => r.Name == "contextindex.chat.generation.time" && Math.Abs(r.Value - 5.0) < 1e-9);
        Assert.Contains(recorded, r => r.Name == "gen_ai.client.token.usage" && Equals(r.Tags["gen_ai.token.type"], "input") && r.Value == 1200);
    }
}
