// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>
/// One sealed hour of usage counters (<c>ci_usage_buckets</c>): counters only, never raw events or content. Rows form a hash chain
/// (<see cref="UsageHashChain"/>); a sent row keeps its <see cref="BatchId"/> and <see cref="SentAt"/>, is never selected again and is
/// deleted after the retention.
/// </summary>
public sealed class UsageBucket
{
    public long Id { get; set; }
    /// <summary>Position in the chain (unique, contiguous).</summary>
    public long Sequence { get; set; }
    /// <summary>Start of the UTC hour.</summary>
    public DateTimeOffset HourStart { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    /// <summary>The counters as a JSON object (ordinal key order).</summary>
    public string Counters { get; set; } = "{}";
    public string PreviousHash { get; set; } = UsageHashChain.Genesis;
    public string Hash { get; set; } = "";
    /// <summary>Local HMAC of <see cref="Hash"/> (never sent).</summary>
    public string Mac { get; set; } = "";
    /// <summary>The report this bucket belongs to (set before the first attempt, kept for retries with the same id).</summary>
    public string? BatchId { get; set; }
    /// <summary>When the receiver acknowledged (or definitively rejected) the report.</summary>
    public DateTimeOffset? SentAt { get; set; }

    public const int HashLength = 64;
    public const int BatchIdLength = 36;
}

/// <summary>
/// The metric names of the hourly buckets. A counter key is <c>metric{dim=value,...}</c>; metric names, dimension names and values are
/// lowercase ASCII from the built-in lists below, never user input (names of projects, files, users or custom models never appear).
/// </summary>
public static partial class UsageMetrics
{
    /// <summary>HTTP API requests: <c>group</c> (first literal route segment, e.g. <c>search</c>, <c>documents</c>, <c>admin</c>), <c>status</c> (2xx, 4xx, 5xx).</summary>
    public const string ApiRequests = "api.requests";
    /// <summary>MCP tool calls: <c>tool</c> (built-in tool name), <c>transport</c> (stdio, http).</summary>
    public const string McpToolCalls = "mcp.tool_calls";
    /// <summary>Failed MCP tool calls: <c>tool</c>, <c>transport</c>.</summary>
    public const string McpToolErrors = "mcp.tool_errors";
    /// <summary>HTTP requests to the MCP endpoint: <c>status</c>.</summary>
    public const string McpHttpRequests = "mcp.http_requests";
    /// <summary>Searches: <c>channel</c> (ui, api, mcp, cli), <c>mode</c> (hybrid, keyword, semantic, none).</summary>
    public const string SearchRequests = "search.requests";
    /// <summary>Failed searches: <c>channel</c>, <c>mode</c>.</summary>
    public const string SearchFailures = "search.failures";
    /// <summary>Search latency histogram: <c>le</c> (upper bound in ms: 50, 100, 250, 500, 1000, 2500, inf), <c>mode</c>.</summary>
    public const string SearchLatency = "search.latency";
    /// <summary>Finished index runs: <c>trigger</c>.</summary>
    public const string IndexRuns = "index.runs";
    /// <summary>Failed index runs.</summary>
    public const string IndexRunsFailed = "index.runs_failed";
    /// <summary>Sum of the durations of the finished index runs (ms).</summary>
    public const string IndexDurationMs = "index.duration_ms";
    /// <summary>Files added, changed, renamed or deleted by the finished runs.</summary>
    public const string IndexFiles = "index.files_processed";
    /// <summary>Chunks written by the finished runs.</summary>
    public const string IndexChunks = "index.chunks_written";
    /// <summary>Chunks embedded: <c>model</c> (embedding catalog id or custom).</summary>
    public const string EmbeddingChunks = "embedding.chunks_embedded";
    /// <summary>
    /// Tokens sent to the embedding model for those chunks: <c>model</c> (as <see cref="EmbeddingChunks"/>). Exact for local ONNX models and
    /// servers that return their usage, estimated otherwise (<see cref="ContextIndex.Core.Indexing.EmbeddingTokenSource"/>).
    /// </summary>
    public const string EmbeddingTokens = "embedding.tokens_embedded";
    /// <summary>
    /// Measured indexing throughput of local embedding models: one count per hour with at least 64 embedded chunks, model and device class,
    /// <c>le</c> (chunks per second: <see cref="UsageClasses.ChunksPerSecondBounds"/>, inf), <c>device</c> (<c>cpu</c> or
    /// <c>gpu-&lt;vendor&gt;-&lt;kind&gt;</c>), <c>model</c> (embedding catalog id or custom), <c>precision</c> (int8, q4, fp16, fp32).
    /// </summary>
    public const string EmbeddingThroughput = "embedding.throughput";
    /// <summary>Chat answers: <c>model</c> (chat catalog id, local-custom, ollama, openai-compatible, other), <c>status</c>.</summary>
    public const string ChatAnswers = "chat.answers";
    /// <summary>New chat conversations: <c>model</c>.</summary>
    public const string ChatConversations = "chat.conversations";
    /// <summary>Generated tokens: <c>model</c>.</summary>
    public const string ChatTokensGenerated = "chat.tokens_generated";
    /// <summary>Prompt tokens: <c>model</c>.</summary>
    public const string ChatPromptTokens = "chat.prompt_tokens";
    /// <summary>Generation speed histogram: <c>le</c> (tokens per second: 5, 10, 20, 40, 80, inf), <c>model</c>.</summary>
    public const string ChatTokensPerSecond = "chat.tokens_per_second";
    /// <summary>Tools used by answers: <c>kind</c> (project_tools: tool calls; web_search: searches; project_search: answers that searched projects; documentation_mode: answers of the documentation mode).</summary>
    public const string ChatTools = "chat.tools";
    /// <summary>Local model loads: <c>model</c>, <c>device</c> (cpu, vulkan-nvidia, vulkan-amd, vulkan-intel, vulkan-other, vulkan-split, multi-instance).</summary>
    public const string ModelLoads = "ai.model_loads";
    /// <summary>Failed local model loads: <c>model</c>.</summary>
    public const string ModelLoadFailures = "ai.model_load_failures";
    /// <summary>
    /// Local model loads by placement: <c>choice</c> (<see cref="UsageClasses.PlacementChoice"/>), <c>outcome</c> (<see cref="UsageClasses.LoadOutcome"/>),
    /// <c>size</c> (memory the whole model needs, <see cref="UsageClasses.ModelMemory"/>). No model name, no device name.
    /// </summary>
    public const string ModelLoadPlacements = "ai.model_load_placements";
    /// <summary>
    /// Loads whose model did not fit the chosen single GPU, so layers went to the CPU (<c>outcome</c> <c>gpu-partial</c> or <c>cpu-no-fit</c>):
    /// <c>fit</c> (<see cref="UsageClasses.FitClass"/>: <c>single</c> another GPU alone had room, <c>free</c> / <c>total</c> only the GPUs
    /// together, <c>none</c> not even they, <c>unknown</c> fewer than two usable GPUs or an unknown size), <c>gpus</c> (usable GPUs,
    /// <see cref="UsageClasses.GpuCount"/>), <c>outcome</c>, <c>size</c>.
    /// </summary>
    public const string ModelLoadNoSingleGpuFit = "ai.model_load_no_single_gpu_fit";
    /// <summary>
    /// Those of <see cref="ModelLoadNoSingleGpuFit"/> that no single GPU but the GPUs together would have held (the demand for a split across
    /// GPUs): <c>memory</c> (<see cref="UsageClasses.CombinedFit"/>: <c>free</c> the free memory of all usable GPUs together, <c>total</c> only
    /// their total memory), <c>gpus</c>, <c>outcome</c>, <c>size</c>.
    /// </summary>
    public const string ModelLoadFitsCombinedGpus = "ai.model_load_fits_combined_gpus";
    /// <summary>Chat models downloaded and installed: <c>model</c> (catalog id or custom).</summary>
    public const string ModelDownloads = "ai.model_downloads";
    /// <summary>Embedding models downloaded and installed: <c>source</c> (<c>catalog</c> or <c>huggingface</c>; never a model or repository name).</summary>
    public const string EmbeddingModelDownloads = "embedding.model_downloads";
    /// <summary>
    /// Seconds local embedding models spent embedding for indexing: <c>device</c> (<c>cpu</c> or <c>gpu-&lt;vendor&gt;-&lt;kind&gt;</c>, as
    /// <see cref="EmbeddingThroughput"/>). Gives the share of indexing time on a GPU vs the CPU; from the same hourly sums as the throughput.
    /// </summary>
    public const string EmbeddingIndexingSeconds = "embedding.indexing_seconds";
    /// <summary>Minutes with index runs side by side, by the most runs in the minute: <c>runs</c> (1, 2, 3, 4+). From the system monitor's minute buckets.</summary>
    public const string IndexConcurrencyMinutes = "index.concurrency_minutes";
    /// <summary>
    /// Minutes with writes into the knowledge databases, by the rows written per second while writing: <c>le</c>
    /// (<see cref="UsageClasses.WriteRowsPerSecondBounds"/>, inf). From the system monitor's minute buckets.
    /// </summary>
    public const string IndexDbWriteMinutes = "index.db_write_minutes";

    /// <summary>
    /// Calls measured by the token analytics: <c>channel</c> (ui, api, mcp, chat, other). This and the three token counters below are the
    /// totals of the Token analytics page; all are absent while its collection is off.
    /// </summary>
    public const string AnalyticsCalls = "analytics.calls";
    /// <summary>Tokens returned by those calls: <c>channel</c> (chat: the prompt tokens of the chat model).</summary>
    public const string AnalyticsReturnedTokens = "analytics.returned_tokens";
    /// <summary>Estimated tokens without the index, of the calls that have such an estimate: <c>channel</c>.</summary>
    public const string AnalyticsBaselineTokens = "analytics.baseline_tokens";
    /// <summary>Tokens returned by the calls that have an estimate (saved = baseline minus this): <c>channel</c>.</summary>
    public const string AnalyticsBaselineReturnedTokens = "analytics.baseline_returned_tokens";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        EmbeddingThroughput,
        ApiRequests, McpToolCalls, McpToolErrors, McpHttpRequests, SearchRequests, SearchFailures, SearchLatency, IndexRuns, IndexRunsFailed,
        IndexDurationMs, IndexFiles, IndexChunks, EmbeddingChunks, EmbeddingTokens, ChatAnswers, ChatConversations, ChatTokensGenerated, ChatPromptTokens,
        ChatTokensPerSecond, ChatTools, ModelLoads, ModelLoadFailures, ModelLoadPlacements, ModelLoadNoSingleGpuFit, ModelLoadFitsCombinedGpus, ModelDownloads,
        EmbeddingModelDownloads, EmbeddingIndexingSeconds, IndexConcurrencyMinutes, IndexDbWriteMinutes,
        AnalyticsCalls, AnalyticsReturnedTokens, AnalyticsBaselineTokens, AnalyticsBaselineReturnedTokens,
    };

    /// <summary>The key grammar the receiver enforces.</summary>
    [GeneratedRegex(@"^[a-z][a-z0-9_.]{0,63}(\{[a-z][a-z0-9_]{0,31}=[a-z0-9._+-]{1,64}(,[a-z][a-z0-9_]{0,31}=[a-z0-9._+-]{1,64}){0,5}\})?$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyGrammar();

    public static bool IsValidKey(string key) => key.Length <= 512 && KeyGrammar().IsMatch(key);

    /// <summary><c>metric{a=x,b=y}</c> with the dimensions sorted by name and every value normalized with <see cref="Value"/>.</summary>
    public static string Key(string metric, params (string Name, string? Value)[] dimensions)
    {
        if (!All.Contains(metric)) throw new ArgumentException("Unknown usage metric " + metric, nameof(metric));
        if (dimensions.Length == 0) return metric;
        var text = new StringBuilder(metric).Append('{');
        var first = true;
        foreach (var (name, value) in dimensions.OrderBy(d => d.Name, StringComparer.Ordinal))
        {
            if (!first) text.Append(',');
            text.Append(name).Append('=').Append(Value(value));
            first = false;
        }
        return text.Append('}').ToString();
    }

    /// <summary>A dimension value: lowercase, characters outside <c>[a-z0-9._+-]</c> become <c>-</c>, at most 64 characters, <c>none</c> when empty.</summary>
    public static string Value(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "none";
        var chars = value.Trim().ToLowerInvariant().Select(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '+' or '-' ? c : '-').ToArray();
        var text = new string(chars);
        return text.Length <= 64 ? text : text[..64];
    }
}

/// <summary>Accumulates the counters of one hour (zero values are dropped).</summary>
public sealed class UsageCounterSet
{
    private readonly SortedDictionary<string, long> values = new(StringComparer.Ordinal);

    public void Add(string metric, long value, params (string Name, string? Value)[] dimensions)
    {
        if (value <= 0) return;
        var key = UsageMetrics.Key(metric, dimensions);
        values[key] = checked(values.GetValueOrDefault(key) + value);
    }

    public IReadOnlyDictionary<string, long> Values => values;
}

/// <summary>Bucketing and classification of values that could otherwise identify an installation.</summary>
public static partial class UsageClasses
{
    /// <summary>Logical processor class.</summary>
    public static string CpuCores(int logical) => logical switch
    {
        <= 0 => "unknown",
        < 4 => "1-3",
        < 8 => "4-7",
        < 16 => "8-15",
        < 32 => "16-31",
        < 64 => "32-63",
        _ => "64+",
    };

    /// <summary>Installed memory class (rounded to whole GiB first: 15.8 GiB of a 16 GB machine is 16-31gb).</summary>
    public static string Memory(long? bytes)
    {
        if (bytes is not > 0) return "unknown";
        var gib = Math.Round(bytes.Value / 1024.0 / 1024 / 1024);
        return gib switch
        {
            < 4 => "<4gb",
            < 8 => "4-7gb",
            < 16 => "8-15gb",
            < 32 => "16-31gb",
            < 64 => "32-63gb",
            < 128 => "64-127gb",
            _ => "128gb+",
        };
    }

    /// <summary>Dedicated GPU memory class.</summary>
    public static string GpuMemory(long? bytes)
    {
        if (bytes is not > 0) return "unknown";
        var gib = Math.Round(bytes.Value / 1024.0 / 1024 / 1024);
        return gib switch
        {
            < 2 => "<2gb",
            < 4 => "2-3gb",
            < 8 => "4-7gb",
            < 16 => "8-15gb",
            < 24 => "16-23gb",
            < 48 => "24-47gb",
            _ => "48gb+",
        };
    }

    /// <summary>
    /// The memory a model needs (all layers with the caches of its parallel chats), on the scale of <see cref="GpuMemory"/> so the two compare,
    /// extended above 48 GB (models that need several GPUs) and with labels of the counter key grammar (<c>0-1gb</c> is <c>&lt;2gb</c>):
    /// <c>0-1gb</c>, <c>2-3gb</c>, <c>4-7gb</c>, <c>8-15gb</c>, <c>16-23gb</c>, <c>24-47gb</c>, <c>48-95gb</c>, <c>96gb+</c> or <c>unknown</c>.
    /// </summary>
    public static string ModelMemory(long? bytes)
    {
        if (bytes is not > 0) return "unknown";
        var gib = Math.Round(bytes.Value / 1024.0 / 1024 / 1024);
        return gib switch
        {
            < 2 => "0-1gb",
            < 4 => "2-3gb",
            < 8 => "4-7gb",
            < 16 => "8-15gb",
            < 24 => "16-23gb",
            < 48 => "24-47gb",
            < 96 => "48-95gb",
            _ => "96gb+",
        };
    }

    /// <summary>A placement choice from the built-in list (<see cref="ModelPlacementChoices"/>), else <c>other</c>.</summary>
    public static string PlacementChoice(string? choice) => choice is not null && ModelPlacementChoices.All.Contains(choice) ? choice : "other";

    /// <summary>A load outcome from the built-in list (<see cref="ModelLoadOutcomes"/>), else <c>other</c>.</summary>
    public static string LoadOutcome(string? outcome) => outcome is not null && ModelLoadOutcomes.All.Contains(outcome) ? outcome : "other";

    /// <summary>
    /// Where a load that did not fit the chosen GPU would have fitted (<see cref="GpuFitClasses"/>: <c>single</c>, <c>free</c>, <c>total</c>,
    /// <c>none</c>), else <c>unknown</c> (fewer than two usable GPUs, unknown size).
    /// </summary>
    public static string FitClass(string? fit) => fit is not null && GpuFitClasses.All.Contains(fit) ? fit : "unknown";

    /// <summary>
    /// The GPUs together, but no single one, would have held a load that did not fit the chosen GPU: <c>free</c> or <c>total</c>
    /// (<see cref="GpuFitClasses"/>); null otherwise (not counted as combined).
    /// </summary>
    public static string? CombinedFit(string? fit) => fit is GpuFitClasses.Free or GpuFitClasses.Total ? fit : null;

    /// <summary>Usable GPUs at a load: <c>0</c>, <c>1</c>, <c>2</c>, <c>3</c>, <c>4+</c>.</summary>
    public static string GpuCount(int? gpus) => gpus switch
    {
        null or <= 0 => "0",
        1 => "1",
        2 => "2",
        3 => "3",
        _ => "4+",
    };

    /// <summary>A count as a decade class: <c>0</c>, <c>1-9</c>, <c>10-99</c>, <c>100-999</c>, <c>1k-9k</c>, <c>10k-99k</c>, <c>100k-999k</c>, <c>1m-9m</c>, <c>10m+</c>.</summary>
    public static string Count(long? value) => value switch
    {
        null or < 0 => "unknown",
        0 => "0",
        < 10 => "1-9",
        < 100 => "10-99",
        < 1_000 => "100-999",
        < 10_000 => "1k-9k",
        < 100_000 => "10k-99k",
        < 1_000_000 => "100k-999k",
        < 10_000_000 => "1m-9m",
        _ => "10m+",
    };

    /// <summary>The vendor of a GPU from its adapter name (the name itself is never sent).</summary>
    public static string GpuVendor(string? name)
    {
        var n = (name ?? "").ToLowerInvariant();
        if (n.Contains("nvidia") || n.Contains("geforce") || n.Contains("quadro") || n.Contains("tesla")) return "nvidia";
        if (n.Contains("amd") || n.Contains("radeon") || n.Contains("ati ")) return "amd";
        if (n.Contains("intel")) return "intel";
        if (n.Contains("apple")) return "apple";
        if (n.Contains("qualcomm") || n.Contains("adreno")) return "qualcomm";
        if (n.Contains("microsoft basic") || n.Contains("vmware") || n.Contains("virtualbox") || n.Contains("parallels") || n.Contains("virtio")
            || n.Contains("hyper-v") || n.Contains("llvmpipe")) return "virtual";
        return "other";
    }

    /// <summary>
    /// Discrete or integrated, from the vendor and the product line: NVIDIA is discrete; Intel is integrated except the Arc A/B cards; AMD is
    /// integrated for the "Radeon Graphics", "Vega N Graphics" and "Radeon NNNM" APUs; Apple and Qualcomm are integrated.
    /// </summary>
    public static string GpuKind(string vendor, string? name)
    {
        var n = (name ?? "").ToLowerInvariant();
        return vendor switch
        {
            "nvidia" => "discrete",
            "intel" => IntelDiscrete().IsMatch(n) ? "discrete" : "integrated",
            "amd" => AmdIntegrated().IsMatch(n) ? "integrated" : "discrete",
            "apple" or "qualcomm" => "integrated",
            _ => "unknown",
        };
    }

    [GeneratedRegex(@"\barc(\(tm\))?\s+[ab]\d{3}", RegexOptions.CultureInvariant)]
    private static partial Regex IntelDiscrete();

    [GeneratedRegex(@"(radeon(\(tm\))?\s+graphics|vega\s*\d*\s+graphics|radeon(\(tm\))?\s+\d{3}m\b)", RegexOptions.CultureInvariant)]
    private static partial Regex AmdIntegrated();

    /// <summary>
    /// The route group of an HTTP API operation (<c>GET /api/v1/projects/{projectId}/documents</c> → <c>documents</c>): the first literal
    /// segment after <c>/api/v1</c> (for <c>projects/{id}/x</c> the next literal, for administration <c>admin</c>). Route templates are
    /// code, never request data; unmatched requests are <c>unmatched</c>.
    /// </summary>
    public static string RouteGroup(string? operation)
    {
        if (string.IsNullOrEmpty(operation) || operation == "(unmatched)") return "unmatched";
        if (operation == "(other)") return "other";
        var space = operation.IndexOf(' ', StringComparison.Ordinal);
        var path = space >= 0 ? operation[(space + 1)..] : operation;
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2 || segments[0] != "api") return "other";
        if (segments[1] != "v1") return "other";
        var literals = segments.Skip(2).Where(s => !s.StartsWith('{')).ToList();
        if (literals.Count == 0) return "root";
        var group = literals[0] switch
        {
            "admin" => "admin",
            "projects" when literals.Count > 1 => literals[1],
            var first => first,
        };
        return UsageMetrics.Value(group);
    }

    /// <summary>A chat model reference as a catalog id, or its kind (never a custom model's name or path).</summary>
    public static string ChatModel(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference)) return "default";
        var colon = reference.IndexOf(':', StringComparison.Ordinal);
        var kind = colon < 0 ? "" : reference[..colon];
        var id = colon < 0 ? reference : reference[(colon + 1)..];
        return kind switch
        {
            "local" => ContextIndex.Modules.Chat.Models.ChatModelCatalog.Models.Any(m => m.Id == id) ? id : "local-custom",
            "ollama" => "ollama",
            "openai" => "openai-compatible",
            _ => "other",
        };
    }

    /// <summary>
    /// An embedding model id as a catalog id, <c>huggingface</c> for a model installed from Hugging Face (never its repository: names of
    /// custom or private repositories can be confidential), or <c>custom</c>.
    /// </summary>
    public static string EmbeddingModel(string? provider, string? model) =>
        !string.Equals(provider, "onnx", StringComparison.OrdinalIgnoreCase) || model is null ? "custom"
        : Embeddings.HfEmbeddingModels.IsHuggingFaceId(model) ? HuggingFaceEmbeddingModel
        : Embeddings.ModelCatalog.IsBuiltIn(model) ? Embeddings.ModelCatalog.Find(model)!.Id
        : "custom";

    /// <summary>The class of every embedding model installed from Hugging Face.</summary>
    public const string HuggingFaceEmbeddingModel = "huggingface";

    /// <summary>
    /// The device class of a model load from the runtime event's placement text ("GPU NVIDIA GeForce …, 36/36 layers, 2 parallel; load 812 ms",
    /// "CPU, 2 parallel; …", "GPU split …", "instance a: …; instance b: …"). The GPU name only selects the vendor.
    /// </summary>
    public static string LoadDevice(string? detail)
    {
        var text = detail ?? "";
        if (text.StartsWith("instance ", StringComparison.Ordinal)) return "multi-instance";
        if (text.StartsWith("GPU split", StringComparison.Ordinal)) return "vulkan-split";
        if (text.StartsWith("GPU ", StringComparison.Ordinal))
        {
            var vendor = GpuVendor(text[4..].Split(',')[0]);
            return vendor is "nvidia" or "amd" or "intel" ? "vulkan-" + vendor : "vulkan-other";
        }
        return text.StartsWith("CPU", StringComparison.Ordinal) ? "cpu" : "unknown";
    }

    public static string SearchChannel(string? channel) => channel is "ui" or "api" or "mcp" or "cli" ? channel : "other";

    public static string TokenChannel(string? channel) => channel is "ui" or "api" or "mcp" or "chat" ? channel : "other";

    public static string SearchMode(string? mode) => mode is "hybrid" or "keyword" or "semantic" ? mode : "none";

    public static string ChatStatus(string? status) => status is "complete" or "stopped" or "error" or "no-evidence" or "interrupted" ? status : "other";

    public static string StatusClass(int status) => status switch
    {
        >= 500 => "5xx",
        >= 400 => "4xx",
        >= 300 => "3xx",
        >= 200 => "2xx",
        _ => "other",
    };

    /// <summary>The upper bound of a histogram class (<c>inf</c> above the last bound).</summary>
    public static string Le(double value, IReadOnlyList<double> bounds)
    {
        foreach (var bound in bounds)
            if (value <= bound) return bound.ToString(CultureInfo.InvariantCulture);
        return "inf";
    }

    public static readonly IReadOnlyList<double> SearchLatencyBoundsMs = [50, 100, 250, 500, 1000, 2500];
    public static readonly IReadOnlyList<double> TokensPerSecondBounds = [5, 10, 20, 40, 80];

    /// <summary>Upper bounds of the embedding throughput classes (chunks per second).</summary>
    public static readonly IReadOnlyList<double> ChunksPerSecondBounds = [2, 5, 10, 20, 50, 100, 200, 500];

    /// <summary>Upper bounds of the database write speed classes (rows per second while writing).</summary>
    public static readonly IReadOnlyList<double> WriteRowsPerSecondBounds = [10, 100, 1000, 10000];

    /// <summary>The class of the most index runs side by side in a minute: 1, 2, 3 or 4+ (null for none).</summary>
    public static string? ConcurrentRuns(double runs) => runs switch
    {
        < 1 => null,
        < 2 => "1",
        < 3 => "2",
        < 4 => "3",
        _ => "4+",
    };
}
