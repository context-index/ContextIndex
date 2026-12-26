// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>
/// Reads the counters of closed UTC hours from telemetry the product already stores, so nothing is instrumented twice and no request
/// path does extra work:
/// <list type="bullet">
/// <item>HTTP API and MCP: the hourly request analytics of the monitoring module (<c>RequestMetrics</c>, channels api, mcp, mcp-http;
/// operations are route templates or built-in MCP tool names, never raw paths). Absent while monitoring collection is off.</item>
/// <item>Searches: the usage events of operation <c>search</c> (mode, channel, success, duration; never the query text).</item>
/// <item>Indexing and embeddings: the finished index runs (counts, durations, chunks, embedded chunks and their tokens), the embedding
/// model from the project's profile.</item>
/// <item>Embedding throughput and the indexing time per device class: the hourly classes the embedding speed recorder stores while the statistics
/// are on (<see cref="EmbeddingThroughputUsage"/>).</item>
/// <item>Indexing load: minutes with concurrent index runs and the database write speed while writing, from the system monitor's minute buckets
/// (<see cref="IndexingLoadUsage"/>; absent while monitoring collection is off).</item>
/// <item>Chat: the chat usage records (model, status, token counts, tool counts; no question or answer text).</item>
/// <item>Token analytics: the measured calls by channel (calls, returned tokens, estimate without the index), the totals of the Token
/// analytics page.</item>
/// <item>Local models: the model runtime events (loads with their placement and its classes: outcome, choice, needed memory, fit across
/// GPUs) and the audited installs of chat models and embedding models (by source: catalog or Hugging Face).</item>
/// </list>
/// Only catalog ids and built-in names are kept; anything else is reduced to a kind (<c>custom</c>, <c>other</c>).
/// </summary>
public sealed class UsageSourceReader(ContextIndexDbContext db)
{
    private static readonly string[] RequestChannelsRead = [RequestChannels.Api, RequestChannels.Mcp, RequestChannels.McpHttp];
    private static readonly string[] LoadKinds = [ModelRuntimeEventKinds.Loaded, ModelRuntimeEventKinds.AutoLoaded, ModelRuntimeEventKinds.Reloaded, ModelRuntimeEventKinds.LoadFailed];
    public const string ModelInstalledAction = "chat.model-installed";
    public const string EmbeddingCatalogInstalledAction = "model.download-completed";
    public const string EmbeddingHuggingFaceInstalledAction = "model.hf-installed";

    /// <summary>The counters of every hour in [<paramref name="from"/>, <paramref name="to"/>) (both on hour boundaries).</summary>
    public async Task<Dictionary<DateTimeOffset, UsageCounterSet>> ReadAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var hours = new Dictionary<DateTimeOffset, UsageCounterSet>();
        UsageCounterSet For(DateTimeOffset at)
        {
            var hour = Resolution.Floor(at, Resolution.Hour);
            if (!hours.TryGetValue(hour, out var set)) hours[hour] = set = new UsageCounterSet();
            return set;
        }

        var requests = await db.RequestMetrics.AsNoTracking()
            .Where(r => r.ResolutionMinutes == Resolution.Hour && r.BucketStart >= from && r.BucketStart < to && RequestChannelsRead.Contains(r.Channel))
            .Select(r => new { r.BucketStart, r.Channel, r.Transport, r.Operation, r.StatusCode, r.Count, r.Failures })
            .ToListAsync(cancellationToken);
        foreach (var r in requests)
        {
            var set = For(r.BucketStart);
            switch (r.Channel)
            {
                case RequestChannels.Api:
                    set.Add(UsageMetrics.ApiRequests, r.Count, ("group", UsageClasses.RouteGroup(r.Operation)), ("status", UsageClasses.StatusClass(r.StatusCode)));
                    break;
                case RequestChannels.Mcp:
                    var tool = ToolName(r.Operation);
                    var transport = r.Transport is "stdio" ? "stdio" : "http";
                    set.Add(UsageMetrics.McpToolCalls, r.Count, ("tool", tool), ("transport", transport));
                    set.Add(UsageMetrics.McpToolErrors, r.Failures, ("tool", tool), ("transport", transport));
                    break;
                case RequestChannels.McpHttp:
                    set.Add(UsageMetrics.McpHttpRequests, r.Count, ("status", UsageClasses.StatusClass(r.StatusCode)));
                    break;
            }
        }

        var searches = await db.UsageEvents.AsNoTracking()
            .Where(u => u.Operation == "search" && u.Channel != SearchQualityService.EvaluationChannel && u.Timestamp >= from && u.Timestamp < to)
            .Select(u => new { u.Timestamp, u.Channel, u.Mode, u.Success, u.DurationMs })
            .ToListAsync(cancellationToken);
        foreach (var s in searches)
        {
            var set = For(s.Timestamp);
            var mode = UsageClasses.SearchMode(s.Mode);
            var channel = UsageClasses.SearchChannel(s.Channel);
            set.Add(UsageMetrics.SearchRequests, 1, ("channel", channel), ("mode", mode));
            if (!s.Success) set.Add(UsageMetrics.SearchFailures, 1, ("channel", channel), ("mode", mode));
            else set.Add(UsageMetrics.SearchLatency, 1, ("le", UsageClasses.Le(s.DurationMs, UsageClasses.SearchLatencyBoundsMs)), ("mode", mode));
        }

        var runs = await db.IndexRuns.AsNoTracking()
            .Where(r => r.FinishedAt != null && r.FinishedAt >= from && r.FinishedAt < to)
            .Select(r => new
            {
                r.ProjectId, r.Trigger, r.Status, r.StartedAt, r.FinishedAt, r.FilesAdded, r.FilesChanged, r.FilesDeleted, r.FilesRenamed, r.ChunksWritten,
                r.ChunksEmbedded, r.TokensEmbedded,
            })
            .ToListAsync(cancellationToken);
        if (runs.Count > 0)
        {
            var models = await EmbeddingModelsByProjectAsync(cancellationToken);
            foreach (var r in runs)
            {
                var set = For(r.FinishedAt!.Value);
                set.Add(UsageMetrics.IndexRuns, 1, ("trigger", TriggerName(r.Trigger)));
                if (r.Status is IndexRunStatus.Failed or IndexRunStatus.Interrupted) set.Add(UsageMetrics.IndexRunsFailed, 1);
                if (r.StartedAt is { } started) set.Add(UsageMetrics.IndexDurationMs, (long)Math.Max(0, (r.FinishedAt.Value - started).TotalMilliseconds));
                set.Add(UsageMetrics.IndexFiles, (long)r.FilesAdded + r.FilesChanged + r.FilesDeleted + r.FilesRenamed);
                set.Add(UsageMetrics.IndexChunks, r.ChunksWritten);
                var model = models.GetValueOrDefault(r.ProjectId, "custom");
                set.Add(UsageMetrics.EmbeddingChunks, r.ChunksEmbedded, ("model", model));
                set.Add(UsageMetrics.EmbeddingTokens, r.TokensEmbedded, ("model", model));
            }
        }

        await EmbeddingThroughputUsage.AddAsync(db, from, to, For, cancellationToken);
        await IndexingLoadUsage.AddAsync(db, from, to, For, cancellationToken);

        var answers = await db.ChatUsage.AsNoTracking()
            .Where(u => u.Timestamp >= from && u.Timestamp < to)
            .Select(u => new
            {
                u.Timestamp, u.Model, u.Status, u.NewConversation, u.ProjectSearch, u.DocumentationOnly, u.PromptTokens, u.CompletionTokens, u.DurationMs, u.FirstTokenMs,
                u.ToolCalls, u.WebSearches,
            })
            .ToListAsync(cancellationToken);
        foreach (var a in answers)
        {
            var set = For(a.Timestamp);
            var model = UsageClasses.ChatModel(a.Model);
            set.Add(UsageMetrics.ChatAnswers, 1, ("model", model), ("status", UsageClasses.ChatStatus(a.Status)));
            if (a.NewConversation) set.Add(UsageMetrics.ChatConversations, 1, ("model", model));
            set.Add(UsageMetrics.ChatTokensGenerated, a.CompletionTokens, ("model", model));
            set.Add(UsageMetrics.ChatPromptTokens, a.PromptTokens, ("model", model));
            var generationMs = a.DurationMs - a.FirstTokenMs;
            if (a.CompletionTokens > 0 && generationMs > 0)
                set.Add(UsageMetrics.ChatTokensPerSecond, 1, ("le", UsageClasses.Le(a.CompletionTokens * 1000.0 / generationMs, UsageClasses.TokensPerSecondBounds)), ("model", model));
            set.Add(UsageMetrics.ChatTools, a.ToolCalls, ("kind", "project_tools"));
            set.Add(UsageMetrics.ChatTools, a.WebSearches, ("kind", "web_search"));
            if (a.ProjectSearch) set.Add(UsageMetrics.ChatTools, 1, ("kind", "project_search"));
            if (a.DocumentationOnly) set.Add(UsageMetrics.ChatTools, 1, ("kind", "documentation_mode"));
        }

        // The day bounds keep the read on the (Day, Id) index.
        var firstDay = DateOnly.FromDateTime(from.UtcDateTime).DayNumber;
        var lastDay = DateOnly.FromDateTime(to.UtcDateTime).DayNumber;
        var measured = await db.TokenUsage.AsNoTracking()
            .Where(u => u.Day >= firstDay && u.Day <= lastDay && u.Timestamp >= from && u.Timestamp < to)
            .Select(u => new { u.Timestamp, u.Channel, u.ReturnedTokens, u.NaiveTokens })
            .ToListAsync(cancellationToken);
        foreach (var m in measured)
        {
            var set = For(m.Timestamp);
            var channel = UsageClasses.TokenChannel(m.Channel);
            set.Add(UsageMetrics.AnalyticsCalls, 1, ("channel", channel));
            set.Add(UsageMetrics.AnalyticsReturnedTokens, m.ReturnedTokens, ("channel", channel));
            if (m.NaiveTokens is not { } baseline) continue;
            set.Add(UsageMetrics.AnalyticsBaselineTokens, baseline, ("channel", channel));
            set.Add(UsageMetrics.AnalyticsBaselineReturnedTokens, m.ReturnedTokens, ("channel", channel));
        }

        var loads = await db.ChatModelEvents.AsNoTracking()
            .Where(e => e.At >= from && e.At < to && LoadKinds.Contains(e.Kind) && e.InstanceId == null)
            .Select(e => new { e.At, e.Model, e.Kind, e.Detail, e.LoadOutcome, e.LoadChoice, e.LoadNeededBytes, e.LoadGpuFit, e.LoadUsableGpus })
            .ToListAsync(cancellationToken);
        foreach (var e in loads)
        {
            var set = For(e.At);
            var model = UsageClasses.ChatModel(e.Model);
            if (e.Kind == ModelRuntimeEventKinds.LoadFailed)
            {
                set.Add(UsageMetrics.ModelLoadFailures, 1, ("model", model));
                continue;
            }
            set.Add(UsageMetrics.ModelLoads, 1, ("device", UsageClasses.LoadDevice(e.Detail)), ("model", model));
            // Loads recorded before the placement classes existed have none: they add no placement counter.
            if (e.LoadOutcome is null) continue;
            var outcome = UsageClasses.LoadOutcome(e.LoadOutcome);
            var size = UsageClasses.ModelMemory(e.LoadNeededBytes);
            set.Add(UsageMetrics.ModelLoadPlacements, 1, ("choice", UsageClasses.PlacementChoice(e.LoadChoice)), ("outcome", outcome), ("size", size));
            if (outcome is not (ModelLoadOutcomes.GpuPartial or ModelLoadOutcomes.CpuNoFit)) continue;
            var gpus = UsageClasses.GpuCount(e.LoadUsableGpus);
            set.Add(UsageMetrics.ModelLoadNoSingleGpuFit, 1, ("fit", UsageClasses.FitClass(e.LoadGpuFit)), ("gpus", gpus), ("outcome", outcome), ("size", size));
            if (UsageClasses.CombinedFit(e.LoadGpuFit) is { } memory)
                set.Add(UsageMetrics.ModelLoadFitsCombinedGpus, 1, ("gpus", gpus), ("memory", memory), ("outcome", outcome), ("size", size));
        }

        var installs = await db.AuditEvents.AsNoTracking()
            .Where(a => a.Action == ModelInstalledAction && a.Success && a.Timestamp >= from && a.Timestamp < to)
            .Select(a => new { a.Timestamp, a.Target })
            .ToListAsync(cancellationToken);
        foreach (var i in installs)
        {
            var id = i.Target is { } target && target.StartsWith("chat-model:", StringComparison.Ordinal) ? target["chat-model:".Length..] : null;
            For(i.Timestamp).Add(UsageMetrics.ModelDownloads, 1, ("model", UsageClasses.ChatModel(id is null ? null : "local:" + id)));
        }

        // Embedding model installations by source (the audited completions of catalog and Hugging Face downloads; no model names).
        var embeddingInstalls = await db.AuditEvents.AsNoTracking()
            .Where(a => (a.Action == EmbeddingCatalogInstalledAction || a.Action == EmbeddingHuggingFaceInstalledAction) && a.Success && a.Timestamp >= from && a.Timestamp < to)
            .Select(a => new { a.Timestamp, a.Action })
            .ToListAsync(cancellationToken);
        foreach (var i in embeddingInstalls)
            For(i.Timestamp).Add(UsageMetrics.EmbeddingModelDownloads, 1, ("source", i.Action == EmbeddingHuggingFaceInstalledAction ? "huggingface" : "catalog"));
        return hours;
    }

    /// <summary>The embedding model (catalog id, <c>custom</c> or <c>none</c>) of every project.</summary>
    public async Task<Dictionary<string, string>> EmbeddingModelsByProjectAsync(CancellationToken cancellationToken)
    {
        var profiles = await db.EmbeddingProfiles.AsNoTracking().ToListAsync(cancellationToken);
        var fallback = profiles.FirstOrDefault(p => p.IsDefault) ?? profiles.FirstOrDefault();
        var projects = await db.Projects.AsNoTracking().Select(p => new { p.Id, p.EmbeddingProfileId }).ToListAsync(cancellationToken);
        return projects.ToDictionary(p => p.Id, p =>
        {
            var profile = p.EmbeddingProfileId is null ? fallback : profiles.FirstOrDefault(x => x.Id == p.EmbeddingProfileId) ?? fallback;
            return profile is null || !profile.Enabled ? "none" : UsageClasses.EmbeddingModel(profile.Provider, profile.Model);
        }, StringComparer.Ordinal);
    }

    /// <summary>A built-in MCP tool name (the monitoring module already records unknown tools as "(unknown)").</summary>
    internal static string ToolName(string operation)
    {
        if (operation.Length is 0 or > 64 || operation[0] is < 'a' or > 'z') return "other";
        foreach (var c in operation)
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')) return "other";
        return operation;
    }

    internal static string TriggerName(IndexTrigger trigger) => trigger switch
    {
        IndexTrigger.Manual => "manual",
        IndexTrigger.Schedule => "schedule",
        IndexTrigger.Watch => "watch",
        IndexTrigger.Startup => "startup",
        IndexTrigger.Api => "api",
        IndexTrigger.Cli => "cli",
        IndexTrigger.ConfigurationChange => "configuration-change",
        IndexTrigger.StorageMigration => "storage-migration",
        IndexTrigger.ClientSync => "client-sync",
        _ => "other",
    };
}
