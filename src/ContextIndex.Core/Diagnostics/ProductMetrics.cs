// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ContextIndex.Core.Diagnostics;

/// <summary>Values of gauges that need the database (refreshed every few seconds by the web host while metrics are exported).</summary>
public sealed record ProductGaugeSnapshot
{
    public int QueuedIndexingRuns { get; init; }
    public long PendingEmbeddings { get; init; }
    public long? DatabaseSizeBytes { get; init; }
    public long? LastVerifiedBackupUnixSeconds { get; init; }
    /// <summary>1 healthy, 0.5 degraded, 0 unhealthy.</summary>
    public double? Health { get; init; }
    public IReadOnlyList<ProjectKnowledgeSize> Projects { get; init; } = [];
    /// <summary>Latest reference query scores (metric → value 0-1).</summary>
    public IReadOnlyDictionary<string, double> SearchQuality { get; init; } = new Dictionary<string, double>();
    public int PluginsLoaded { get; init; }
    public int PluginsFailed { get; init; }
    public int WatchProblems { get; init; }
}

public sealed record ProjectKnowledgeSize(string ProjectId, long Documents, long Chunks, long Entities, long Relations);

/// <summary>A connection pool's use (PostgreSQL; SQLite has none).</summary>
public sealed record PoolSnapshot(string Pool, int Used, int Idle, int Max);

/// <summary>
/// The application metrics of the <c>ContextIndex</c> meter, recorded by every module (docs/OBSERVABILITY.md lists them). Names follow
/// the OpenTelemetry semantic conventions where one exists (gen_ai.*, mcp.*, db.client.*, system.*, process.*, hw.*); durations are in
/// seconds. Labels are low-cardinality: project ids, models, channels, outcomes; never query texts, prompts, file contents or secrets,
/// and user names only when an administrator allows them (<see cref="TelemetryLabels.IncludeUserNames"/>).
/// </summary>
public static class ProductMetrics
{
    private static readonly Meter M = ContextIndexTelemetry.Meter;

    // ---------------------------------------------------------------- HTTP API, MCP, rate limits
    private static readonly Histogram<double> ApiDuration = ContextIndexTelemetry.Seconds("contextindex.api.request.duration", "Duration of HTTP API requests by route.");
    private static readonly Counter<long> ApiKeyRequests = M.CreateCounter<long>("contextindex.api.key.requests", "{request}", "HTTP API and MCP requests per API key id.");
    private static readonly Histogram<double> McpDuration = ContextIndexTelemetry.Seconds("mcp.server.operation.duration", "Duration of MCP tool calls (OpenTelemetry MCP semantic conventions).");
    private static readonly Counter<long> McpTokens = M.CreateCounter<long>("contextindex.mcp.tool.tokens", "{token}", "Estimated tokens returned by MCP tool calls (characters / 4).");
    private static readonly Counter<long> RateLimited = M.CreateCounter<long>("contextindex.ratelimit.rejections", "{request}", "Requests rejected by the rate limits (HTTP 429).");

    public static void ApiRequest(string method, string route, int status, double seconds, string? projectId, string? userName, string? apiKeyId)
    {
        if (ApiDuration.Enabled)
        {
            var tags = new TagList { { "http.request.method", method }, { "http.route", route }, { "http.response.status_code", status } };
            if (projectId is not null) tags.Add("contextindex.project", projectId);
            if (TelemetryLabels.IncludeUserNames) tags.Add("user.name", TelemetryLabels.UserName(userName));
            ApiDuration.Record(seconds, tags);
        }
        ApiKey(apiKeyId, "api", status);
        if (status == 429) RateLimitRejected("api");
    }

    public static void McpToolCall(string tool, string transport, bool failed, bool cancelled, double seconds, long tokens, string? projectId, string? userName,
        string? apiKeyId, int status)
    {
        if (McpDuration.Enabled)
        {
            var tags = new TagList
            {
                { "mcp.method.name", "tools/call" }, { "gen_ai.tool.name", tool }, { "gen_ai.operation.name", "execute_tool" },
                { "network.transport", transport == "stdio" ? "pipe" : "tcp" },
            };
            if (cancelled) tags.Add("error.type", "cancelled");
            else if (failed) tags.Add("error.type", "tool_error");
            if (projectId is not null) tags.Add("contextindex.project", projectId);
            if (TelemetryLabels.IncludeUserNames) tags.Add("user.name", TelemetryLabels.UserName(userName));
            McpDuration.Record(seconds, tags);
        }
        if (tokens > 0) McpTokens.Add(tokens, new KeyValuePair<string, object?>("gen_ai.tool.name", tool));
        ApiKey(apiKeyId, "mcp", status);
    }

    public static void RateLimitRejected(string channel) =>
        RateLimited.Add(1, new KeyValuePair<string, object?>("contextindex.channel", channel));

    public static void McpHttpRejected(int status)
    {
        if (status == 429) RateLimitRejected("mcp");
    }

    private static void ApiKey(string? apiKeyId, string channel, int status)
    {
        if (apiKeyId is null || !ApiKeyRequests.Enabled) return;
        ApiKeyRequests.Add(1, new TagList { { "contextindex.api_key.id", apiKeyId }, { "contextindex.channel", channel }, { "http.response.status_class", StatusClass(status) } });
    }

    public static string StatusClass(int status) => status switch { >= 500 => "5xx", >= 400 => "4xx", >= 300 => "3xx", >= 200 => "2xx", _ => "other" };

    // ---------------------------------------------------------------- sign-in, sessions, OAuth (from the audit events)
    private static readonly Counter<long> SignIns = M.CreateCounter<long>("contextindex.auth.signins", "{attempt}", "Sign-in attempts by outcome and method.");
    private static readonly Counter<long> AuthEvents = M.CreateCounter<long>("contextindex.auth.events", "{event}", "Security-relevant audit events by action (password changes, resets, unlocks, permissions, API keys, setup).");
    private static readonly Counter<long> OAuthTokens = M.CreateCounter<long>("contextindex.auth.oauth.tokens", "{token}", "OAuth tokens issued, refreshed, revoked or rejected.");

    /// <summary>Counts an audit event (called by the audit log for every event; the action names are a fixed set).</summary>
    public static void AuditEvent(string action, bool success)
    {
        if (action.StartsWith("login.", StringComparison.Ordinal))
        {
            var outcome = action is "login.succeeded" or "login.external-succeeded" ? "success" : "failure";
            SignIns.Add(1, new TagList { { "contextindex.auth.outcome", outcome }, { "contextindex.auth.method", action.Contains("external", StringComparison.Ordinal) ? "external" : "local" } });
            return;
        }
        if (action.StartsWith("oauth.token-", StringComparison.Ordinal) || action == "oauth.code-issued")
        {
            OAuthTokens.Add(1, new KeyValuePair<string, object?>("contextindex.oauth.event", action["oauth.".Length..]));
            return;
        }
        if (action.StartsWith("user.", StringComparison.Ordinal) || action.StartsWith("apikey.", StringComparison.Ordinal) || action.StartsWith("permission.", StringComparison.Ordinal)
            || action.StartsWith("setup.", StringComparison.Ordinal) || action.Contains("recovery", StringComparison.Ordinal) || action == "logout"
            || action.Contains("password", StringComparison.Ordinal) || action.Contains("lockout", StringComparison.Ordinal))
            AuthEvents.Add(1, new TagList { { "contextindex.audit.action", action.Length <= 64 ? action : action[..64] }, { "contextindex.audit.success", success } });
    }

    // ---------------------------------------------------------------- search
    private static readonly Counter<long> SearchQueries = M.CreateCounter<long>("contextindex.search.queries", "{query}", "Knowledge searches by mode, channel and outcome (ok, empty, failed).");
    private static readonly Histogram<double> SearchDuration = ContextIndexTelemetry.Seconds("contextindex.search.duration", "Duration of knowledge searches.");
    private static readonly Histogram<long> SearchResults = M.CreateHistogram("contextindex.search.results", "{result}", "Results returned per search.", tags: null,
        advice: new InstrumentAdvice<long> { HistogramBucketBoundaries = [0, 1, 3, 5, 10, 20, 50, 100] });

    public static void Search(string? mode, string channel, bool success, int results, double seconds)
    {
        var tags = new TagList { { "contextindex.search.mode", mode ?? "none" }, { "contextindex.channel", channel } };
        SearchDuration.Record(seconds, tags);
        if (success) SearchResults.Record(results, tags);
        tags.Add("contextindex.search.outcome", !success ? "failed" : results == 0 ? "empty" : "ok");
        SearchQueries.Add(1, tags);
    }

    // ---------------------------------------------------------------- chat
    private static readonly Histogram<long> TokenUsage = M.CreateHistogram("gen_ai.client.token.usage", "{token}", "Tokens per chat answer (input = prompt, output = answer).",
        tags: null, advice: new InstrumentAdvice<long> { HistogramBucketBoundaries = [1, 4, 16, 64, 256, 1024, 4096, 16384, 65536, 262144, 1048576] });
    private static readonly Histogram<double> ChatDuration = ContextIndexTelemetry.Seconds("gen_ai.client.operation.duration", "Duration of chat answers.",
        ContextIndexTelemetry.LongDurationBuckets);
    private static readonly Histogram<double> FirstToken = ContextIndexTelemetry.Seconds("contextindex.chat.time_to_first_token", "Time to the first answer token.");
    private static readonly Counter<long> GeneratedTokens = M.CreateCounter<long>("contextindex.chat.generated_tokens", "{token}",
        "Answer tokens after the first one (rate / rate of contextindex.chat.generation.time = tokens per second, as the chat analytics).");
    private static readonly Counter<double> GenerationTime = M.CreateCounter<double>("contextindex.chat.generation.time", "s", "Generation time after the first token.");
    private static readonly Counter<long> Answers = M.CreateCounter<long>("contextindex.chat.answers", "{answer}", "Chat answers by model, status and channel.");
    private static readonly Counter<long> Conversations = M.CreateCounter<long>("contextindex.chat.conversations", "{conversation}", "New chat conversations.");
    private static readonly Histogram<long> Passages = M.CreateHistogram("contextindex.chat.retrieval.passages", "{passage}", "Retrieved passages (project evidence and web sources) per answer.",
        tags: null, advice: new InstrumentAdvice<long> { HistogramBucketBoundaries = [0, 1, 2, 4, 8, 16, 32, 64] });
    private static readonly Counter<long> ChatTools = M.CreateCounter<long>("contextindex.chat.tool_calls", "{call}", "Tool calls and web searches of chat answers.");
    private static readonly Histogram<double> WebDuration = ContextIndexTelemetry.Seconds("contextindex.chat.web.duration", "Duration of web searches and page reads of the chat.");
    private static readonly Counter<long> WebBytes = M.CreateCounter<long>("contextindex.chat.web.received", "By", "Bytes read from the search provider and from web pages (decompressed).");
    private static readonly Counter<long> Consents = M.CreateCounter<long>("contextindex.chat.consent.decisions", "{decision}", "Project access requests answered (allowed, allowed-once, declined).");
    private static readonly Counter<long> ModelEvents = M.CreateCounter<long>("contextindex.chat.model.events", "{event}",
        "Model runtime events: load, unload, failure, reload, device or placement fallback, energy-saving unload, refusal.");
    private static readonly Histogram<double> ModelLoad = ContextIndexTelemetry.Seconds("contextindex.chat.model.load.duration", "Duration of model loads.", ContextIndexTelemetry.LongDurationBuckets);
    private static readonly Counter<long> Downloads = M.CreateCounter<long>("contextindex.model.download.completed", "{download}", "Model downloads (chat and embedding) by outcome.");

    public static void ConversationCreated(string channel) =>
        Conversations.Add(1, new KeyValuePair<string, object?>("contextindex.channel", channel));

    public static void ChatAnswer(string model, string channel, string status, int promptTokens, int completionTokens, int durationMs, int firstTokenMs,
        int passages, int toolCalls, int webSearches)
    {
        var modelTag = new KeyValuePair<string, object?>("gen_ai.request.model", model.Length <= 128 ? model : model[..128]);
        var operation = new KeyValuePair<string, object?>("gen_ai.operation.name", "chat");
        if (promptTokens > 0) TokenUsage.Record(promptTokens, new TagList { operation, modelTag, { "gen_ai.token.type", "input" } });
        if (completionTokens > 0) TokenUsage.Record(completionTokens, new TagList { operation, modelTag, { "gen_ai.token.type", "output" } });
        var durationTags = new TagList { operation, modelTag };
        if (status == "error") durationTags.Add("error.type", "generation_failed");
        ChatDuration.Record(durationMs / 1000.0, durationTags);
        if (firstTokenMs > 0) FirstToken.Record(firstTokenMs / 1000.0, new TagList { modelTag });
        if (completionTokens > 1 && durationMs > firstTokenMs && firstTokenMs > 0)
        {
            GeneratedTokens.Add(completionTokens - 1, modelTag);
            GenerationTime.Add((durationMs - firstTokenMs) / 1000.0, modelTag);
        }
        Answers.Add(1, new TagList { modelTag, { "contextindex.chat.status", status }, { "contextindex.channel", channel } });
        Passages.Record(passages, new TagList { modelTag });
        if (toolCalls > 0) ChatTools.Add(toolCalls, new TagList { { "contextindex.chat.tool", "project_data" } });
        if (webSearches > 0) ChatTools.Add(webSearches, new TagList { { "contextindex.chat.tool", "web_search" } });
    }

    /// <summary>One web search or one page read for the chat; <paramref name="error"/> is a fixed error code. No address, host, query or text.</summary>
    public static void WebOperation(string operation, string outcome, string? error, double seconds, long bytes)
    {
        var operationTag = new KeyValuePair<string, object?>("contextindex.chat.web.operation", operation);
        var tags = new TagList { operationTag, { "contextindex.outcome", outcome } };
        if (error is not null) tags.Add("error.type", error);
        WebDuration.Record(seconds, tags);
        if (bytes > 0) WebBytes.Add(bytes, operationTag);
    }

    public static void ConsentDecided(string decision) => Consents.Add(1, new KeyValuePair<string, object?>("contextindex.chat.consent.decision", decision));

    public static void ModelEvent(string model, string kind, int? loadMs)
    {
        var modelTag = new KeyValuePair<string, object?>("gen_ai.request.model", model.Length <= 128 ? model : model[..128]);
        ModelEvents.Add(1, new TagList { modelTag, { "contextindex.model.event", kind } });
        if (loadMs is > 0) ModelLoad.Record(loadMs.Value / 1000.0, new TagList { modelTag });
    }

    public static void ModelDownload(string kind, bool success) =>
        Downloads.Add(1, new TagList { { "contextindex.model.kind", kind }, { "contextindex.outcome", success ? "success" : "failure" } });

    // ---------------------------------------------------------------- indexing
    private static readonly Counter<long> RunsStarted = M.CreateCounter<long>("contextindex.indexing.runs.started", "{run}", "Indexing runs started by trigger.");
    private static readonly Counter<long> RunsFinished = M.CreateCounter<long>("contextindex.indexing.runs", "{run}", "Indexing runs finished by trigger and status.");
    private static readonly Histogram<double> RunDuration = ContextIndexTelemetry.Seconds("contextindex.indexing.run.duration", "Duration of indexing runs.", ContextIndexTelemetry.LongDurationBuckets);
    private static readonly Histogram<double> PhaseDuration = ContextIndexTelemetry.Seconds("contextindex.indexing.phase.duration",
        "Time of the phases of a run (scan, read, parse, store, corpus, link, embed).", ContextIndexTelemetry.LongDurationBuckets);
    private static readonly Counter<long> FilesProcessed = M.CreateCounter<long>("contextindex.indexing.files.processed", "{file}", "Files processed (live; rate = files per second).");
    private static readonly Counter<long> FileOutcomes = M.CreateCounter<long>("contextindex.indexing.files", "{file}", "Files of finished runs by outcome (added, changed, renamed, unchanged, deleted, failed, skipped).");
    private static readonly Counter<long> Chunks = M.CreateCounter<long>("contextindex.indexing.chunks", "{chunk}", "Chunks written and embedded by indexing.");
    private static readonly Counter<long> IndexErrors = M.CreateCounter<long>("contextindex.indexing.errors", "{error}", "Indexing errors by stage.");
    private static readonly Counter<long> WatchEvents = M.CreateCounter<long>("contextindex.indexing.watch.events", "{event}", "File-system changes that triggered watch indexing.");
    private static readonly Counter<long> WatchFailures = M.CreateCounter<long>("contextindex.indexing.watch.failures", "{failure}", "Folders whose watching could not be set up or stopped.");
    private static int activeRuns;

    public static void RunStarted(string projectId, string trigger)
    {
        Interlocked.Increment(ref activeRuns);
        RunsStarted.Add(1, new TagList { { "contextindex.project", projectId }, { "contextindex.indexing.trigger", trigger } });
    }

    public static void RunFinished(string projectId, string trigger, string status, double seconds, IReadOnlyDictionary<string, int> files,
        IReadOnlyDictionary<string, double> phaseSeconds, int chunksEmbedded)
    {
        Interlocked.Decrement(ref activeRuns);
        var tags = new TagList { { "contextindex.project", projectId }, { "contextindex.indexing.trigger", trigger }, { "contextindex.indexing.status", status } };
        RunsFinished.Add(1, tags);
        RunDuration.Record(seconds, tags);
        foreach (var (outcome, count) in files)
            if (count > 0) FileOutcomes.Add(count, new TagList { { "contextindex.project", projectId }, { "contextindex.indexing.file_outcome", outcome } });
        foreach (var (phase, value) in phaseSeconds)
            if (value > 0) PhaseDuration.Record(value, new TagList { { "contextindex.indexing.phase", phase } });
        if (chunksEmbedded > 0) Chunks.Add(chunksEmbedded, new TagList { { "contextindex.project", projectId }, { "contextindex.indexing.chunk_state", "embedded" } });
    }

    public static void FileProcessed(string projectId) => FilesProcessed.Add(1, new KeyValuePair<string, object?>("contextindex.project", projectId));

    public static void ChunksWritten(string projectId, int count)
    {
        if (count > 0) Chunks.Add(count, new TagList { { "contextindex.project", projectId }, { "contextindex.indexing.chunk_state", "written" } });
    }

    public static void IndexingError(string stage) => IndexErrors.Add(1, new KeyValuePair<string, object?>("contextindex.indexing.stage", stage));

    public static void WatchEvent(string projectId) => WatchEvents.Add(1, new KeyValuePair<string, object?>("contextindex.project", projectId));

    public static void WatchFailure(string projectId) => WatchFailures.Add(1, new KeyValuePair<string, object?>("contextindex.project", projectId));

    // ---------------------------------------------------------------- embeddings
    private static readonly Counter<long> Embedded = M.CreateCounter<long>("contextindex.embeddings.generated", "{embedding}", "Embeddings computed (rate = embeddings per second).");
    private static readonly Histogram<double> EmbedDuration = ContextIndexTelemetry.Seconds("contextindex.embeddings.batch.duration", "Duration of embedding batches.");
    private static readonly Counter<long> EmbedFailures = M.CreateCounter<long>("contextindex.embeddings.failures", "{batch}", "Embedding batches that failed.");

    public static void EmbeddingBatch(string model, string purpose, int inputs, double seconds, bool success)
    {
        var tags = new TagList { { "contextindex.embedding.model", model.Length <= 128 ? model : model[..128] }, { "contextindex.embedding.purpose", purpose } };
        if (success) Embedded.Add(inputs, tags);
        else EmbedFailures.Add(1, tags);
        EmbedDuration.Record(seconds, tags);
    }

    // ---------------------------------------------------------------- notifications, plugins, operations
    private static readonly Counter<long> Deliveries = M.CreateCounter<long>("contextindex.notifications.deliveries", "{delivery}", "Notification delivery attempts by channel and outcome.");
    private static readonly Histogram<double> DeliveryDuration = ContextIndexTelemetry.Seconds("contextindex.notifications.delivery.duration", "Duration of notification delivery attempts (e-mail, Telegram, webhooks).");
    private static readonly Counter<long> PluginLoads = M.CreateCounter<long>("contextindex.plugins.loads", "{load}", "Plugin loads and reloads by outcome.");
    private static readonly Counter<long> Backups = M.CreateCounter<long>("contextindex.backups.runs", "{backup}", "Installation backups by outcome.");
    private static readonly Histogram<double> BackupDuration = ContextIndexTelemetry.Seconds("contextindex.backups.duration", "Duration of installation backups.", ContextIndexTelemetry.LongDurationBuckets);
    private static readonly Counter<long> UsageReports = M.CreateCounter<long>("contextindex.usage_statistics.reports", "{report}", "Usage statistics reports sent by outcome.");
    private static (int Applied, double Seconds, bool Success, DateTimeOffset At)? lastMigration;

    public static void Delivery(string channel, string outcome, double seconds)
    {
        var tags = new TagList { { "contextindex.notification.channel", channel }, { "contextindex.outcome", outcome } };
        Deliveries.Add(1, tags);
        DeliveryDuration.Record(seconds, tags);
    }

    public static void PluginLoad(bool success, bool reload) =>
        PluginLoads.Add(1, new TagList { { "contextindex.outcome", success ? "success" : "failure" }, { "contextindex.plugin.reload", reload } });

    public static void Backup(bool success, double seconds)
    {
        var outcome = new KeyValuePair<string, object?>("contextindex.outcome", success ? "success" : "failure");
        Backups.Add(1, outcome);
        BackupDuration.Record(seconds, outcome);
    }

    /// <summary>Migrations run at startup, before an export can listen: the last result is kept for gauges.</summary>
    public static void Migrations(int applied, double seconds, bool success) => lastMigration = (applied, seconds, success, DateTimeOffset.UtcNow);

    public static void UsageReport(bool success) => UsageReports.Add(1, new KeyValuePair<string, object?>("contextindex.outcome", success ? "success" : "failure"));

    // ---------------------------------------------------------------- gauges (snapshot, pools, process)
    private static volatile ProductGaugeSnapshot? snapshot;
    private static Func<IReadOnlyList<PoolSnapshot>>? pools;
    private static readonly long StartTimestamp = Stopwatch.GetTimestamp();

    public static ProductGaugeSnapshot? Snapshot { get => snapshot; set => snapshot = value; }

    /// <summary>The pool statistics source (set by the PostgreSQL provider; SQLite has no pool metrics).</summary>
    public static void SetPoolSource(Func<IReadOnlyList<PoolSnapshot>>? source) => pools = source;

    /// <summary>Removes <paramref name="source"/> if it is still the pool statistics source (its host stopped).</summary>
    public static void ReleasePoolSource(Func<IReadOnlyList<PoolSnapshot>> source) => Interlocked.CompareExchange(ref pools, null, source);

    /// <summary>Running indexing runs as the coordinator counts them (set by the coordinator).</summary>
    public static Func<int>? ActiveRunsSource { get; set; }

    private static readonly Lazy<bool> Gauges = new(() =>
    {
        M.CreateObservableGauge("contextindex.indexing.runs.active", () => ActiveRunsSource?.Invoke() ?? Math.Max(0, Volatile.Read(ref activeRuns)), "{run}", "Indexing runs running now.");
        M.CreateObservableGauge("contextindex.indexing.runs.queued", () => Measure(s => s.QueuedIndexingRuns), "{run}", "Indexing runs waiting in the queue.");
        M.CreateObservableGauge("contextindex.indexing.watch.problems", () => Measure(s => s.WatchProblems), "{folder}", "Folders of watched projects that are not watched now.");
        M.CreateObservableGauge("contextindex.embeddings.pending", () => Measure(s => s.PendingEmbeddings), "{chunk}", "Chunks waiting for their embedding (queue).");
        M.CreateObservableGauge("contextindex.knowledge.documents", () => PerProject(p => p.Documents), "{document}", "Indexed documents per project.");
        M.CreateObservableGauge("contextindex.knowledge.chunks", () => PerProject(p => p.Chunks), "{chunk}", "Chunks per project.");
        M.CreateObservableGauge("contextindex.knowledge.entities", () => PerProject(p => p.Entities), "{entity}", "Entities per project.");
        M.CreateObservableGauge("contextindex.knowledge.relations", () => PerProject(p => p.Relations), "{relation}", "Relations per project.");
        M.CreateObservableGauge("contextindex.search.quality.score", () => snapshot?.SearchQuality.Select(q => new Measurement<double>(q.Value,
            new KeyValuePair<string, object?>("contextindex.search.quality.metric", q.Key))) ?? [], "1", "Latest scores of the search quality reference queries.");
        M.CreateObservableGauge("contextindex.plugins.loaded", () => PluginGauge(), "{plugin}", "Plugins loaded and failed.");
        M.CreateObservableGauge("contextindex.database.size", () => snapshot?.DatabaseSizeBytes is { } size ? [new Measurement<long>(size)] : Array.Empty<Measurement<long>>(), "By",
            "Size of the management database (where the provider reports it).");
        M.CreateObservableGauge("contextindex.backups.last_verified", () => snapshot?.LastVerifiedBackupUnixSeconds is { } timestamp
            ? [new Measurement<long>(timestamp)] : Array.Empty<Measurement<long>>(), "s", "Unix timestamp of the most recent verified installation backup.");
        M.CreateObservableGauge("db.client.connection.count", () => PoolMeasurements(), "{connection}", "Open connections of the PostgreSQL pools by state.");
        M.CreateObservableGauge("db.client.connection.max", () => pools?.Invoke().Select(p => new Measurement<int>(p.Max,
            new KeyValuePair<string, object?>("db.client.connection.pool.name", p.Pool))) ?? [], "{connection}", "Maximum connections of the PostgreSQL pools.");
        M.CreateObservableGauge("contextindex.health.status", () => snapshot?.Health is { } health ? [new Measurement<double>(health)] : Array.Empty<Measurement<double>>(), "{status}",
            "Health check status (1 healthy, 0.5 degraded, 0 unhealthy).");
        M.CreateObservableGauge("process.uptime", () => Stopwatch.GetElapsedTime(StartTimestamp).TotalSeconds, "s", "Time since the process started.");
        M.CreateObservableGauge("contextindex.build.info", () => new Measurement<int>(1, new KeyValuePair<string, object?>("service.version", Versioning.ProductInfo.Current.Version),
            new KeyValuePair<string, object?>("contextindex.release_channel", Versioning.ProductInfo.Current.Channel)), "{info}", "Version of this process (always 1).");
        M.CreateObservableGauge("contextindex.migrations.last_applied", () => lastMigration is { } m
            ? [new Measurement<int>(m.Applied, new KeyValuePair<string, object?>("contextindex.outcome", m.Success ? "success" : "failure"))] : Array.Empty<Measurement<int>>(),
            "{migration}", "Database migrations applied at the last start.");
        M.CreateObservableGauge("contextindex.migrations.last_duration", () => lastMigration is { } m ? [new Measurement<double>(m.Seconds)] : Array.Empty<Measurement<double>>(), "s",
            "Duration of the database migrations at the last start.");
        return true;
    });

    /// <summary>Creates the observable gauges (once per process).</summary>
    public static void EnsureGauges() => _ = Gauges.Value;

    private static IEnumerable<Measurement<long>> Measure(Func<ProductGaugeSnapshot, long> value) =>
        snapshot is { } s ? [new Measurement<long>(value(s))] : [];

    private static IEnumerable<Measurement<long>> PerProject(Func<ProjectKnowledgeSize, long> value) =>
        snapshot?.Projects.Select(p => new Measurement<long>(value(p), new KeyValuePair<string, object?>("contextindex.project", p.ProjectId))) ?? [];

    private static IEnumerable<Measurement<int>> PluginGauge() => snapshot is { } s
        ? [new Measurement<int>(s.PluginsLoaded, new KeyValuePair<string, object?>("contextindex.plugin.state", "loaded")),
           new Measurement<int>(s.PluginsFailed, new KeyValuePair<string, object?>("contextindex.plugin.state", "failed"))]
        : [];

    private static IEnumerable<Measurement<int>> PoolMeasurements()
    {
        foreach (var pool in pools?.Invoke() ?? [])
        {
            yield return new Measurement<int>(pool.Used, new("db.client.connection.pool.name", pool.Pool), new("db.client.connection.state", "used"));
            yield return new Measurement<int>(pool.Idle, new("db.client.connection.pool.name", pool.Pool), new("db.client.connection.state", "idle"));
        }
    }
}
