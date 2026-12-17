// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ContextIndex.Web.Security;

/// <summary>What the recommendation of the setup's models step is based on (null: unknown).</summary>
public sealed record SetupHardware(long? MemoryBytes, int Threads, string? GpuName = null, long GpuMemoryBytes = 0, long? FreeDiskBytes = null)
{
    private const long Gi = 1024L * 1024 * 1024;

    /// <summary>Unknown memory, less than 7 GiB of it or fewer than 4 processor threads: the smallest models are recommended.</summary>
    public bool Weak => MemoryBytes is not >= 7 * Gi || Threads < 4;
}

/// <summary>The preselected models and why (resource keys).</summary>
public sealed record SetupRecommendation(string Embedding, string EmbeddingReason, string Chat, string ChatReason);

/// <summary>What the models step offers (<see cref="Chat"/> is empty when the configuration disables the chat).</summary>
public sealed record SetupModelsView(SetupHardware Hardware, SetupRecommendation Recommendation, IReadOnlyList<CatalogModel> Embedding,
    IReadOnlyList<ChatCatalogModel> Chat, IReadOnlySet<string> Installed);

/// <summary>
/// The models step of the first-run setup: the embedding and chat model with a recommendation for this server's hardware. The choice is
/// kept in the browser's draft; only after the administrator is created it becomes the default and the background downloads start, with the
/// same services (licence acceptance, audit, notifications, retry under Administration) as everywhere else.
/// </summary>
public sealed class SetupModels(ContextIndexOptions options, IDataPaths paths, EmbeddingHardwareProbe probe, ModelDownloadService embeddingDownloads,
    ChatModelDownloadService chatDownloads, ChatModelStore chatModels, IChatSettingsStore chatSettings, IEmbeddingProfileStore profiles,
    IEmbeddingService embeddings, IAuditLog audit, FeatureUsageCounters usage, ILogger<SetupModels> logger)
{
    public const string SmallestEmbedding = ModelCatalog.DefaultModelId;
    public const string SmallestChat = "qwen2.5-0.5b-instruct-q4km";
    private const string QualityEmbedding = "snowflake-arctic-embed-l-v2.0";
    private const long Gi = 1024L * 1024 * 1024;
    private const long DiskHeadroom = 512L * 1024 * 1024;

    /// <summary>
    /// The models preselected for this hardware. Never a model with its own licence terms: the administrator picks those deliberately.
    /// </summary>
    // ponytail: fixed thresholds on memory, threads and video memory; measure per model (the benchmark) if they prove too coarse.
    public static SetupRecommendation Recommend(SetupHardware hardware)
    {
        var gpu = hardware.GpuName is not null;
        var (embedding, embeddingReason) = hardware switch
        {
            { Weak: true } => (SmallestEmbedding, "SetupModelsWhySmallest"),
            _ when gpu => (ModelCatalog.Fp16ModelId, "SetupModelsWhyGpu"),
            { MemoryBytes: >= 30 * Gi, Threads: >= 16 } => (QualityEmbedding, "SetupModelsWhyQuality"),
            _ => (SmallestEmbedding, "SetupModelsWhyBalanced"),
        };
        var (chat, chatReason) = hardware switch
        {
            { Weak: true } => (SmallestChat, "SetupModelsWhySmallest"),
            { MemoryBytes: >= 15 * Gi, GpuMemoryBytes: >= 15 * Gi / 2 } when gpu => ("qwen3-8b-q4km", "SetupModelsWhyGpu"),
            { MemoryBytes: >= 15 * Gi, Threads: >= 8 } => ("qwen3-4b-q4km", "SetupModelsWhyBalanced"),
            _ => ("qwen3-1.7b-q8", "SetupModelsWhyBalanced"),
        };
        var needed = ModelCatalog.Find(embedding)!.TotalBytes + ChatModelCatalog.Find(chat)!.SizeBytes + DiskHeadroom;
        return hardware.FreeDiskBytes < needed
            ? new SetupRecommendation(SmallestEmbedding, "SetupModelsWhyDisk", SmallestChat, "SetupModelsWhyDisk")
            : new SetupRecommendation(embedding, embeddingReason, chat, chatReason);
    }

    /// <summary>GPU variants only with a GPU, large downloads only with 16 GB of memory; the recommended one first.</summary>
    public static IReadOnlyList<CatalogModel> EmbeddingChoices(SetupHardware hardware, string recommended) =>
    [
        .. ModelCatalog.Models
            .Where(m => m.Id == recommended || (hardware.GpuName is not null || !m.PreferGpu) && (m.TotalBytes <= 1_000_000_000 || hardware.MemoryBytes >= 15 * Gi))
            .OrderByDescending(m => m.Id == recommended).ThenBy(m => m.TotalBytes),
    ];

    /// <summary>Chat models that fit into three quarters of the memory (all when unknown), and always the smallest and the recommended one.</summary>
    public static IReadOnlyList<ChatCatalogModel> ChatChoices(SetupHardware hardware, string recommended, IEnumerable<ChatCatalogModel> additional) =>
    [
        .. ChatModelCatalog.Models.Concat(additional)
            .Where(m => m.Id == recommended || m.Id == SmallestChat || hardware.MemoryBytes is not { } memory
                        || ChatModelResources.EstimateBytes(m, 8192) <= memory / 4 * 3)
            .OrderByDescending(m => m.Id == recommended).ThenBy(m => m.SizeBytes),
    ];

    /// <summary>The problems of a posted choice (empty: fine).</summary>
    public static IReadOnlyList<SetupIssue> Validate(ContextIndexOptions options, string? embedding, string? chat, bool licensesAccepted)
    {
        var issues = new List<SetupIssue>();
        if (!ModelCatalog.IsBuiltIn(embedding)) issues.Add(new SetupIssue("embeddingModel", "SetupModelsChooseEmbedding", true));
        if (options.Chat.Allowed && ChatModelCatalog.Find(chat, options.Chat.AdditionalCatalog) is null)
            issues.Add(new SetupIssue("chatModel", "SetupModelsChooseChat", true));
        if (!licensesAccepted) issues.Add(new SetupIssue("acceptModelLicenses", "SetupModelsAcceptRequired", true));
        return issues;
    }

    public async Task<SetupModelsView> ViewAsync(CancellationToken cancellationToken)
    {
        var hardware = await HardwareAsync(cancellationToken);
        var recommendation = Recommend(hardware);
        var embedding = EmbeddingChoices(hardware, recommendation.Embedding);
        var chat = options.Chat.Allowed ? ChatChoices(hardware, recommendation.Chat, options.Chat.AdditionalCatalog) : [];
        var installed = embedding.Where(m => embeddingDownloads.GetState(m.Id).Installed).Select(m => m.Id)
            .Concat(chat.Where(m => chatModels.Find(ChatModelCatalog.SafeId(m.Id)) is not null).Select(m => m.Id))
            .ToHashSet(StringComparer.Ordinal);
        return new SetupModelsView(hardware, recommendation, embedding, chat, installed);
    }

    private async Task<SetupHardware> HardwareAsync(CancellationToken cancellationToken)
    {
        long? memory = null, disk = null;
        string? gpuName = null;
        long gpuMemory = 0;
        try
        {
            var machine = HfMachine.Current(paths.ModelsDirectory, options.Chat.MaxDownloadBytes);
            (memory, disk) = (machine.AvailableMemoryBytes > 0 ? machine.AvailableMemoryBytes : null, machine.FreeDiskBytes);
            var environment = await probe.GetAsync(cancellationToken: cancellationToken);
            if (environment is { GpuSelectable: true, AutomaticGpu: { DiscreteLike: true } gpu })
                (gpuName, gpuMemory) = (gpu.Name, gpu.DedicatedMemoryBytes);
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException))
        {
            // Unknown hardware: the smallest models are recommended, the setup goes on.
            logger.LogWarning(ex, "Detecting the hardware for the model recommendation failed");
        }
        return new SetupHardware(memory, Environment.ProcessorCount, gpuName, gpuMemory, disk);
    }

    /// <summary>
    /// Makes the chosen models the defaults and starts their downloads. Call only after the administrator exists and with a validated choice;
    /// a failing part is logged and never fails the setup (it can be done again under Administration).
    /// </summary>
    public async Task ApplyAsync(string actor, string? actorId, string embeddingId, string? chatId)
    {
        var model = ModelCatalog.Find(embeddingId)!;
        var chat = ChatModelCatalog.Find(chatId, options.Chat.AdditionalCatalog);
        await TryAsync("auditing the choice", () => audit.WriteAsync(new AuditEvent
        {
            Actor = actor, ActorId = actorId, Action = "setup.models-chosen", Target = "first-run setup",
            Details = $"embedding={model.Id}; chat={chat?.Id ?? "none"}; model licences accepted; channel=ui",
        }));
        await TryAsync("setting the default embedding model", () => SetDefaultEmbeddingAsync(actor, actorId, model));
        await TryAsync("starting the embedding model download", async () =>
        {
            if (embeddingDownloads.GetState(model.Id).Installed) return;
            if (model.RequiresLicenseAcceptance)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor, ActorId = actorId, Action = "model.license-accepted", Target = model.Id, Details = $"{model.License} ({model.LicenseUrl})",
                });
            await audit.WriteAsync(new AuditEvent { Actor = actor, ActorId = actorId, Action = "model.download-started", Target = model.Id });
            embeddingDownloads.StartDownload(model.Id, licenseAccepted: true);
        });
        // Counts only whether the recommendation was kept, never which model.
        var recommendation = Recommend(await HardwareAsync(CancellationToken.None));
        usage.Count(FeatureUsageKeys.Feature, model.Id == recommendation.Embedding ? "setup.embedding-model.recommended" : "setup.embedding-model.other");
        if (chat is null || !options.Chat.Allowed) return;
        usage.Count(FeatureUsageKeys.Feature, chat.Id == recommendation.Chat ? "setup.chat-model.recommended" : "setup.chat-model.other");
        var installedId = ChatModelCatalog.SafeId(chat.Id);
        // Only the default model: whether the chat is switched on is not part of this choice.
        await TryAsync("setting the default chat model", async () =>
            await chatSettings.UpdateAsync(s => s with { DefaultModel = "local:" + installedId }, actor, actorId, CancellationToken.None));
        await TryAsync("starting the chat model download", async () =>
        {
            if (chatModels.Find(installedId) is not null) return;
            // Accepting the licence and starting are audited by the download service.
            await chatDownloads.StartAsync(new ChatModelDownloadRequest { CatalogId = chat.Id, LicenseAccepted = true }, actor, actorId, CancellationToken.None);
        });
    }

    private async Task SetDefaultEmbeddingAsync(string actor, string? actorId, CatalogModel model)
    {
        var all = await profiles.ListAsync();
        var existing = all.FirstOrDefault(p => ProjectEmbeddingService.UsesModel(p, model));
        if (existing is { IsDefault: true }) return;
        var profile = existing ?? ProjectEmbeddingService.PresetProfile(model, all);
        profile.IsDefault = true;
        profile.Enabled = true;
        await profiles.SaveAsync(profile);
        embeddings.Invalidate();
        await audit.WriteAsync(new AuditEvent
        {
            Actor = actor, ActorId = actorId, Action = existing is null ? "embedding-profile.created" : "embedding-profile.updated", Target = profile.Id,
            Details = $"{profile.ModelKey} (catalog preset, default; first-run setup)",
        });
    }

    private async Task TryAsync(string what, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "First-run setup: {Step} failed", what);
        }
    }

    /// <summary>The models step's post: validated and kept in the draft until the administrator is created.</summary>
    public static void Map(RouteGroupBuilder account) =>
        account.MapPost("/setup/models", async (HttpContext http, SetupService setup, ISetupTokenStore tokens, SetupDrafts drafts, IAuditLog audit,
            ContextIndexOptions options, [FromForm] string? embeddingModel, [FromForm] string? chatModel, [FromForm] string? acceptModelLicenses) =>
        {
            if (!await setup.IsSetupRequiredAsync()) return Results.LocalRedirect("/account/login");
            if (await AccountEndpoints.RejectSetupTokenAsync(tokens.Verify(SetupTokenProof.Candidate(http, null)), audit, "models step") is { } tokenError)
                return Results.LocalRedirect("/account/setup?error=" + tokenError);
            var accepted = SetupSteps.IsChecked(acceptModelLicenses);
            var issues = Validate(options, embeddingModel, chatModel, accepted);
            var draft = drafts.Update(http, d => d with
            {
                Models = new SetupModelsDraft { Embedding = embeddingModel, Chat = chatModel, LicensesAccepted = accepted, Issues = issues },
                Result = d.Result + 1,
            });
            return Results.LocalRedirect(issues.Count == 0
                ? "/account/setup?step=" + SetupSteps.Administrator
                : $"/account/setup?step={SetupSteps.Models}&error=models&result={draft.Result.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        });
}
