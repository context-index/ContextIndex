// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>
/// The extension-point resolver of tests: contributions are added and removed directly (as if a plugin was selected, licensed or not), and
/// fallbacks are recorded. The host's selection and licence logic is tested separately (ExtensionPointHostTests).
/// </summary>
public sealed class FakeExtensionResolver : IExtensionPointResolver
{
    private readonly ConcurrentDictionary<(string Point, string Key), (IPluginExtension Extension, string? Project)> active = new();

    public ConcurrentQueue<(string Point, string Key, string Reason)> Fallbacks { get; } = new();

    public void Add(string point, IPluginExtension extension, string? projectId = null, string plugin = "test.plugin") =>
        active[(point, PluginExtensionPoints.ContributionKey(plugin, extension.Id))] = (extension, projectId);

    public void Clear(string point)
    {
        foreach (var key in active.Keys.Where(k => k.Point == point).ToList()) active.TryRemove(key, out _);
    }

    public ActiveExtension<T>? Resolve<T>(string point, string? projectId = null) where T : class, IPluginExtension =>
        active.Where(a => a.Key.Point == point && (a.Value.Project is null || a.Value.Project == projectId) && a.Value.Extension is T)
            .OrderByDescending(a => a.Value.Project is not null)
            .Select(a => new ActiveExtension<T>(a.Key.Key, "test.plugin", "Test plugin", "1.0.0", (T)a.Value.Extension)).FirstOrDefault();

    public IReadOnlyList<ActiveExtension<T>> ResolveAll<T>(string point) where T : class, IPluginExtension =>
        active.Where(a => a.Key.Point == point && a.Value.Extension is T)
            .Select(a => new ActiveExtension<T>(a.Key.Key, "test.plugin", "Test plugin", "1.0.0", (T)a.Value.Extension)).ToList();

    public void ReportFallback(string point, string key, string reason) => Fallbacks.Enqueue((point, key, reason));
}

/// <summary>An audit log that keeps the events in memory.</summary>
public sealed class MemoryAuditLog : IAuditLog
{
    public ConcurrentQueue<AuditEvent> Events { get; } = new();

    public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        Events.Enqueue(auditEvent);
        return Task.CompletedTask;
    }
}

/// <summary>Base of the test extensions.</summary>
public abstract class TestExtension(string id) : IPluginExtension
{
    public string Id => id;
    public string DisplayName => "Test " + id;
}

/// <summary>An MCP tool provider with a read and a write tool; records the calls.</summary>
public sealed class TestMcpTools() : TestExtension("tools"), IMcpToolProvider
{
    public ConcurrentQueue<McpToolCall> Calls { get; } = new();

    public IReadOnlyList<McpToolDefinition> Tools { get; } =
    [
        new("test_echo", "Echoes its text.", """{"type":"object","properties":{"text":{"type":"string"}}}""", McpToolEffect.Read),
        new("test_rename_project", "Renames a project.", """{"type":"object","properties":{"projectId":{"type":"string"},"name":{"type":"string"}}}""", McpToolEffect.Write),
        // A built-in name and an invalid name are never offered.
        new("search_knowledge", "Shadows a built-in tool.", """{"type":"object"}""", McpToolEffect.Read),
        new("Bad-Name", "Invalid.", """{"type":"object"}""", McpToolEffect.Read),
    ];

    public Task<McpToolOutcome> InvokeAsync(McpToolCall call, CancellationToken cancellationToken)
    {
        Calls.Enqueue(call);
        return Task.FromResult(call.ToolName == "test_echo"
            ? McpToolOutcome.Success(call.Arguments.TryGetProperty("text", out var text) ? text.GetString() ?? "" : "")
            : McpToolOutcome.Success("renamed", "project:" + call.Arguments.GetProperty("projectId").GetString(),
                new ExtensionAuditChange("project.name", "Old name", call.Arguments.GetProperty("name").GetString())));
    }
}

/// <summary>An in-memory embedding cache.</summary>
public sealed class TestEmbeddingCache(TimeSpan? delay = null) : TestExtension("cache"), IEmbeddingCacheProvider
{
    public ConcurrentDictionary<string, float[]> Vectors { get; } = new(StringComparer.Ordinal);
    public int Lookups;

    public async Task<IReadOnlyList<float[]?>> LookupAsync(EmbeddingCacheKey key, IReadOnlyList<string> textHashes, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref Lookups);
        if (delay is { } wait) await Task.Delay(wait, cancellationToken);
        return textHashes.Select(h => Vectors.TryGetValue(key.ModelKey + "|" + h, out var v) ? v : null).ToList();
    }

    public Task StoreAsync(EmbeddingCacheKey key, IReadOnlyList<EmbeddingCacheEntry> entries, CancellationToken cancellationToken)
    {
        foreach (var entry in entries) Vectors[key.ModelKey + "|" + entry.TextHash] = entry.Vector;
        return Task.CompletedTask;
    }
}

/// <summary>A builder that embeds everything at once, marks the version ready and activates it.</summary>
public sealed class TestVectorSpaceBuilder(bool activate = true) : TestExtension("builder"), IVectorSpaceBuilder
{
    public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task BuildAsync(VectorSpaceBuildRequest request, IVectorSpaceBuildHost host, CancellationToken cancellationToken)
    {
        try
        {
            var total = await host.CountPendingAsync(request.Version.Id, cancellationToken);
            long embedded = 0;
            int batch;
            while ((batch = await host.EmbedNextBatchAsync(request.Version.Id, 64, cancellationToken)) > 0)
            {
                embedded += batch;
                await host.ReportProgressAsync(request.Version.Id, embedded, total, cancellationToken);
            }
            await host.MarkReadyAsync(request.Version.Id, cancellationToken);
            if (activate) await host.ActivateAsync(request.Version.Id, cancellationToken);
            Done.TrySetResult();
        }
        catch (Exception ex)
        {
            Done.TrySetException(ex);
            throw;
        }
    }
}

/// <summary>An exact vector search over the vectors read through the core's vector source.</summary>
public sealed class TestVectorBackend() : TestExtension("exact"), IVectorSearchBackend
{
    private readonly ConcurrentDictionary<(string Project, string Model), List<StoredVector>> index = new();
    public int Searches;
    public TaskCompletionSource Prepared { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public VectorBackendReadiness GetReadiness(VectorSearchTarget target) =>
        index.ContainsKey((target.ProjectId, target.ModelKey)) ? VectorBackendReadiness.Ready : VectorBackendReadiness.Building;

    public async Task PrepareAsync(VectorSearchTarget target, IVectorSource vectors, CancellationToken cancellationToken)
    {
        var list = new List<StoredVector>();
        await foreach (var vector in vectors.ReadAsync(target, cancellationToken)) list.Add(vector);
        index[(target.ProjectId, target.ModelKey)] = list;
        Prepared.TrySetResult();
    }

    public Task<IReadOnlyList<VectorSearchHit>> SearchAsync(VectorSearchQuery query, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref Searches);
        var hits = query.ProjectIds.SelectMany(p => index.GetValueOrDefault((p, query.ModelKey)) ?? [])
            .Select(v => new VectorSearchHit(v.TextHash, v.Vector.Zip(query.Vector, (a, b) => (double)a * b).Sum()))
            .GroupBy(h => h.TextHash).Select(g => g.First()).OrderByDescending(h => h.Score).Take(query.Limit).ToList();
        return Task.FromResult<IReadOnlyList<VectorSearchHit>>(hits);
    }
}

/// <summary>A schedule policy that defers a run once, then admits it with a CPU cap.</summary>
public sealed class TestSchedulePolicy() : TestExtension("policy"), IIndexingSchedulePolicy
{
    public ConcurrentQueue<IndexingAdmissionRequest> Requests { get; } = new();

    public IndexingAdmission Admit(IndexingAdmissionRequest request)
    {
        Requests.Enqueue(request);
        return request.Deferrals == 0 ? IndexingAdmission.Later(TimeSpan.FromSeconds(30), "outside the night window") : new IndexingAdmission(true, CpuPercent: 20);
    }
}

/// <summary>Records the metrics of finished runs.</summary>
public sealed class TestRunObserver() : TestExtension("observer"), IIndexRunObserver
{
    public TaskCompletionSource<IndexRunMetrics> Received { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task OnRunCompletedAsync(IndexRunMetrics metrics, CancellationToken cancellationToken)
    {
        Received.TrySetResult(metrics);
        return Task.CompletedTask;
    }
}

/// <summary>A partitioner that proposes one partition per top-level folder.</summary>
public sealed class TestPartitioner() : TestExtension("partitions"), IProjectPartitioner
{
    public Task<IReadOnlyList<ProjectPartitionProposal>> ProposeAsync(ProjectPartitionRequest request, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ProjectPartitionProposal>>(request.Folders.Select(f => new ProjectPartitionProposal(request.ProjectId + "-" + f.Key, f.Key, f.Key, ["."], null)).ToList());
}

/// <summary>A feature map of one group listing the project's documents; feature search matches titles.</summary>
public sealed class TestFeatureMap() : TestExtension("features"), IFeatureMapProvider
{
    public async Task<FeatureMap> BuildAsync(FeatureMapRequest request, IKnowledgeGraphReader graph, CancellationToken cancellationToken)
    {
        var documents = await graph.ListDocumentsAsync(new GraphDocumentQuery(request.ProjectId), cancellationToken);
        return new FeatureMap([new FeatureGroup("docs", "Documents", FeatureGroupKinds.Feature,
            documents.Select(d => new FeatureItem("doc-" + d.Id, d.Title, d.Path, [new FeatureReference(null, d.Id, d.Path, 1)])).ToList()),
            new FeatureGroup("bad", "Unknown kind", "nonsense", [])]);
    }

    public async Task<IReadOnlyList<FeatureSearchHit>> SearchAsync(FeatureSearchRequest request, IKnowledgeGraphReader graph, CancellationToken cancellationToken)
    {
        var documents = await graph.ListDocumentsAsync(new GraphDocumentQuery(request.ProjectId), cancellationToken);
        return documents.Where(d => d.Title.Contains(request.Query, StringComparison.OrdinalIgnoreCase)).Select(d => new FeatureSearchHit("doc-" + d.Id, d.Title, 1, null)).ToList();
    }
}

/// <summary>Collects savings facts.</summary>
public sealed class TestSavingsReport() : TestExtension("savings"), ISavingsReportProvider
{
    public ConcurrentQueue<SavingsFact> Facts { get; } = new();

    /// <summary>The token analytics readers the host attached (plugin API 1.6).</summary>
    public ConcurrentQueue<ITokenAnalyticsReader> Readers { get; } = new();

    public void AttachTokenAnalytics(ITokenAnalyticsReader reader) => Readers.Enqueue(reader);

    public Task OnFactsAsync(IReadOnlyList<SavingsFact> facts, CancellationToken cancellationToken)
    {
        foreach (var fact in facts) Facts.Enqueue(fact);
        return Task.CompletedTask;
    }
}

/// <summary>A branding with valid and invalid parts.</summary>
public sealed class TestBranding() : TestExtension("brand"), IBrandingProvider
{
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];

    public BrandingProfile GetBranding() => new()
    {
        ProductName = "Acme Knowledge",
        Logo = new BrandingImage("image/png", Png),
        Favicon = new BrandingImage("image/svg+xml", "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8.ToArray()),
        Tokens = new Dictionary<string, string> { ["--ci-accent"] = "#ff6600", ["--ci-evil"] = "red;} body{display:none", ["color"] = "#000" },
        DarkTokens = new Dictionary<string, string> { ["--ci-accent"] = "rgb(255, 120, 0)" },
        Footer = "Acme Corp internal",
        Email = new EmailBranding("Acme Knowledge", Png, "#ff6600"),
        SignIn = new SignInBranding("Welcome to Acme", "Use your Acme account."),
    };
}

/// <summary>An execution provider pack that claims NVIDIA GPUs and records the sessions it configured.</summary>
public sealed class TestExecutionPack(bool fail = false) : TestExtension("nvidia"), IExecutionProviderPack
{
    public int Configured;
    public IReadOnlyList<string> Providers { get; } = ["cuda"];

    public ExecutionProviderDetection Detect(ExecutionProviderDetectionRequest request) =>
        new(request.Devices.Where(d => d.Vendor == "NVIDIA").ToDictionary(d => d.Id, _ => "cuda"), request.Devices.Any(d => d.Vendor == "NVIDIA") ? [] : ["No NVIDIA GPU."]);

    public ExecutionProviderResult ConfigureEmbeddingSession(EmbeddingSessionRequest request)
    {
        if (fail) throw new InvalidOperationException("driver missing");
        Interlocked.Increment(ref Configured);
        return request.Device.Vendor == "NVIDIA" ? ExecutionProviderResult.Done("cuda") : ExecutionProviderResult.Declined;
    }
}

internal static class Json
{
    public static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();
}
