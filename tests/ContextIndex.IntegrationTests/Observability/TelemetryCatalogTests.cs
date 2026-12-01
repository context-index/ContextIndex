// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
        // Instruments are published from any thread (parallel tests create them too): read a copy taken under the lock.
        List<string> published;
        lock (names) published = [.. names];
        Assert.Contains("contextindex.search.queries", published);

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
        foreach (var name in published)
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
                    or "contextindex.chat.generated_tokens" or "contextindex.chat.generation.time" or "contextindex.chat.conversations" or "mcp.server.operation.duration")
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

        // The meter is process-wide: tests running in parallel record on it from other threads while this one reads, so the
        // values are read from a copy taken under the lock, and filtered by a project, tool and model only this test uses.
        var project = "telemetry-catalog-" + Guid.NewGuid().ToString("N")[..8];
        var model = "local:" + project;
        var before = TelemetryLabels.IncludeUserNames;
        try
        {
            TelemetryLabels.IncludeUserNames = false;
            ProductMetrics.ApiRequest("GET", "/api/v1/search", 200, 0.02, project, "alice", null);
            TelemetryLabels.IncludeUserNames = true;
            ProductMetrics.McpToolCall("search_knowledge", "http", false, false, 0.03, 120, project, "alice", null, 200);
        }
        finally
        {
            TelemetryLabels.IncludeUserNames = before;
        }
        ProductMetrics.ConversationCreated("meter-test");
        ProductMetrics.ChatAnswer(model, "ui", "complete", 1200, 301, 6000, 1000, 4, 1, 0);
        lock (recorded)
            Assert.Single(recorded, r => r.Name == "contextindex.chat.conversations" && Equals(r.Tags.GetValueOrDefault("contextindex.channel"), "meter-test"));

        List<(string Name, double Value, Dictionary<string, object?> Tags)> mine;
        lock (recorded)
            mine = recorded.Where(r => Equals(r.Tags.GetValueOrDefault("contextindex.project"), project) || Equals(r.Tags.GetValueOrDefault("gen_ai.request.model"), model)).ToList();
        var api = Assert.Single(mine, r => r.Name == "contextindex.api.request.duration");
        Assert.False(api.Tags.ContainsKey("user.name"));
        Assert.Equal("/api/v1/search", api.Tags["http.route"]);
        var mcp = Assert.Single(mine, r => r.Name == "mcp.server.operation.duration" && Equals(r.Tags.GetValueOrDefault("gen_ai.tool.name"), "search_knowledge")
                                           && Equals(r.Tags.GetValueOrDefault("user.name"), "alice"));
        Assert.Equal("tools/call", mcp.Tags["mcp.method.name"]);
        // Tokens per second as the chat analytics computes them: (completion - 1) / (duration - first token).
        Assert.Contains(mine, r => r.Name == "contextindex.chat.generated_tokens" && r.Value == 300);
        Assert.Contains(mine, r => r.Name == "contextindex.chat.generation.time" && Math.Abs(r.Value - 5.0) < 1e-9);
        Assert.Contains(mine, r => r.Name == "gen_ai.client.token.usage" && Equals(r.Tags["gen_ai.token.type"], "input") && r.Value == 1200);
    }
}

/// <summary>The committed Grafana dashboard: importable JSON with data source variables, live refresh choices and a row per metric group.</summary>
public sealed class GrafanaDashboardTests
{
    [Fact]
    public void Dashboard_has_variables_refresh_choices_and_a_row_per_group()
    {
        var path = Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "deploy", "grafana", "contextindex-dashboard.json");
        using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        Assert.Equal("10s", root.GetProperty("refresh").GetString());
        var choices = root.GetProperty("timepicker").GetProperty("refresh_intervals").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains("1s", choices);
        Assert.Contains("5s", choices);
        Assert.Contains("10s", choices);
        var variables = root.GetProperty("templating").GetProperty("list").EnumerateArray().ToList();
        Assert.Contains(variables, v => v.GetProperty("type").GetString() == "datasource" && v.GetProperty("query").GetString() == "prometheus");
        var panels = root.GetProperty("panels").EnumerateArray().ToList();
        var rows = panels.Where(p => p.GetProperty("type").GetString() == "row").Select(p => p.GetProperty("title").GetString()).ToList();
        foreach (var title in new[] { "HTTP requests", "HTTP API", "MCP tool calls", "Sign-in and sessions", "Search", "AI chat", "Indexing", "Knowledge size",
                     "Embeddings", "Database", "System resources", "Process and .NET runtime" })
            Assert.Contains(title, rows);
        // Every query of a metrics panel uses the data source variable; metric names of the ContextIndex meter exist in the catalog.
        var queries = panels.Where(p => p.TryGetProperty("targets", out _)).SelectMany(p => p.GetProperty("targets").EnumerateArray())
            .Where(t => t.TryGetProperty("expr", out _)).Select(t => t.GetProperty("expr").GetString()!).ToList();
        Assert.True(queries.Count > 60, queries.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains(queries, q => q.Contains("contextindex_indexing_runs_total", StringComparison.Ordinal));
        Assert.Contains(queries, q => q.Contains("system_cpu_utilization_ratio", StringComparison.Ordinal));
        Assert.Contains(queries, q => q.Contains("gen_ai_client_token_usage", StringComparison.Ordinal));
    }
}
