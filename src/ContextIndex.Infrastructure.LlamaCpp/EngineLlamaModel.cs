// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.CompilerServices;
using ContextIndex.Core.Text;
using ContextIndex.Engine;
using ContextIndex.Engine.Chat;
using ContextIndex.Engine.Chat.LlamaCpp;
using ContextIndex.Engine.Resources;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging;
using EngineLimits = ContextIndex.Engine.Resources.ResourceLimits;

namespace ContextIndex.Infrastructure.LlamaCpp;

/// <summary>
/// A model that ContextIndex Engine loads and runs, for text on the CPU or on one GPU. Everything around it stays with the product: the native
/// library, the choice of the device, the self-test, the fallback to the CPU and the models held in memory. Models the engine would run
/// differently are left to <see cref="LlamaSession"/> (<see cref="TryLoadAsync"/>).
/// </summary>
internal sealed class EngineLlamaModel : ILlamaModel
{
    /// <summary>More than the parallel chats of a model (<see cref="ChatRuntimeSettings.MaxParallelLimit"/>): the shared runtime makes answers wait, not the engine.</summary>
    private const int ParallelAnswers = 64;
    /// <summary>llama.cpp's own maximum; <see cref="AnswerThreads"/> gives every answer its number.</summary>
    private const int MostThreads = 512;
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The marks the prompt rules write into messages themselves. The engine changes control tokens in the text of a message to ordinary text; a
    /// model that has one of these as a control token would no longer see its tools as it was trained to.
    /// </summary>
    internal static readonly IReadOnlyList<string> PromptMarks =
        ["<tools>", "</tools>", "<tool_call>", "</tool_call>", "<tool_response>", "</tool_response>", "<think>", "</think>"];

    private readonly LlamaCppChatModel model;
    private readonly AnswerThreads threads;

    private EngineLlamaModel(LlamaCppChatModel model, AnswerThreads threads, LlamaLoadOptions options)
    {
        this.model = model;
        this.threads = threads;
        Path = options.Path;
        GpuLayers = options.GpuLayers;
        Device = options.Device;
        // The engine counts the output layer too.
        LayerCount = Math.Max(0, model.Status.ModelLayers - 1);
    }

    public string Path { get; }
    public int GpuLayers { get; }
    public string? Device { get; }
    public bool ReadsImages => false;
    public int LayerCount { get; }

    /// <summary>
    /// Loads the model, or returns null when the previous runtime has to: a model split across GPUs, one that reads images, one whose control
    /// tokens are marks of the prompt rules, one without a chat template llama.cpp knows, a context longer than the model was trained for, and
    /// a device the engine does not list like llama.cpp. A failure while the weights load is thrown, as by <see cref="LlamaSession"/>.
    /// </summary>
    public static async Task<EngineLlamaModel?> TryLoadAsync(LlamaLoadOptions options, IReadOnlyList<LlamaDevice> devices, IModelLoadProgress? progress, ILogger logger,
        CancellationToken cancellationToken)
    {
        if (Unsuited(options) is { } reason) return Previous(reason);
        var threads = new AnswerThreads();
        LlamaCppChatModel model;
        try
        {
            var gpu = options.GpuLayers > 0 ? GpuId(options.Device, devices, LlamaCppGpus.List(configureNativeLibrary: false)) : null;
            if (gpu is null && options.GpuLayers > 0) return Previous("the engine does not list the device " + options.Device);
            model = await LlamaCppChatModel.OpenAsync(new LlamaCppModelOptions(options.Path)
            {
                ContextTokens = options.ContextLength, GpuLayers = options.GpuLayers, GpuId = gpu, Threads = MostThreads, Budget = threads,
                MaxParallelGenerations = ParallelAnswers, IdleUnloadDelay = Timeout.InfiniteTimeSpan, ConfigureNativeLibrary = false,
                LoadProgress = progress is null ? null : new NativeProgress(progress),
            }, cancellationToken);
        }
        catch (ChatFailureException ex)
        {
            return Previous(ex.ErrorCode);
        }
        var loaded = false;
        try
        {
            if (model.Info.ContextTokens < options.ContextLength) return Previous($"it was trained for {model.Info.ContextTokens} tokens of context");
            await model.LoadAsync(cancellationToken);
            if (model.Status.UsesGpu != options.GpuLayers > 0) return Previous(model.Status.Warning?.Code ?? "it is not on the device");
            loaded = true;
            logger.LogDebug("ContextIndex Engine runs {Path}", options.Path);
            return new EngineLlamaModel(model, threads, options);
        }
        finally
        {
            if (!loaded) await model.DisposeAsync();
        }

        EngineLlamaModel? Previous(string why)
        {
            logger.LogDebug("The previous runtime runs {Path}: {Reason}", options.Path, why);
            return null;
        }
    }

    /// <summary>Why the engine cannot run the model like the previous runtime, as far as the file and the options say it; null: it can.</summary>
    internal static string? Unsuited(LlamaLoadOptions options)
    {
        if (options.IsSplit) return "it is split across GPUs";
        if (options.ReadsImages) return "it reads images";
        if (options.ContextLength < 64) return "the context length is not known";
        if (options is { GpuLayers: > 0, Device: null }) return "no device is named";
        if (GgufHeader.TryRead(options.Path, PromptMarks) is not { } header) return "its header cannot be read";
        return header.ControlTokens.Count > 0 ? "control tokens in the prompt: " + string.Join(' ', header.ControlTokens) : null;
    }

    /// <summary>
    /// The engine's id of a ggml device. Both lists are in the order of ggml; null when they do not have the same GPUs (a card two backends offer
    /// is in the engine's list only once).
    /// </summary>
    internal static string? GpuId(string? device, IReadOnlyList<LlamaDevice> devices, IReadOnlyList<GpuAdapter> gpus)
    {
        var listed = devices.Where(d => d.Type is "gpu" or "igpu").ToList();
        if (listed.Count != gpus.Count || listed.Where((d, i) => d.Description != gpus[i].Name).Any()) return null;
        var index = listed.FindIndex(d => d.Name == device);
        return index < 0 ? null : gpus[index].Id;
    }

    public int CountTokens(string text) => model.CountTokens(text);

    /// <summary>Empty: the engine renders the messages of the request with the model's chat template.</summary>
    public string ApplyTemplate(IReadOnlyList<ChatPromptMessage> messages) => "";

    public async IAsyncEnumerable<string> GenerateAsync(string prompt, LlamaGenerateOptions options, GenerationRequest request, GenerationStats stats,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (request.Messages.Any(m => m.Images is { Count: > 0 }))
            throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatAttachmentImagesUnsupported, request.Model.Name));
        // Read by the engine when the answer starts, in the flow of the first MoveNextAsync.
        threads.Current = options.Threads;
        await using var updates = model.GenerateAsync(ToEngine(request), cancellationToken).GetAsyncEnumerator(cancellationToken);
        var thinking = false;
        while (await NextAsync(updates, request))
        {
            switch (updates.Current)
            {
                // The product reads the reasoning from the text of the model: the engine took the marks away.
                case ChatModelReasoning reasoning:
                    stats.CompletionTokens++;
                    yield return thinking ? reasoning.Text : "<think>\n" + reasoning.Text;
                    thinking = true;
                    break;
                case ChatModelText text:
                    stats.CompletionTokens++;
                    yield return thinking ? "\n</think>\n\n" + text.Text : text.Text;
                    thinking = false;
                    break;
                // The last one, with the exact numbers.
                case ChatModelUsage usage:
                    stats.PromptTokens = usage.PromptTokens;
                    stats.CompletionTokens = usage.OutputTokens;
                    break;
            }
        }
    }

    /// <summary>A prompt that does not fit is no failure of the device: it would not fit on the CPU either.</summary>
    private static async ValueTask<bool> NextAsync(IAsyncEnumerator<ChatModelUpdate> updates, GenerationRequest request)
    {
        try
        {
            return await updates.MoveNextAsync();
        }
        catch (ChatFailureException ex) when (ex.ErrorCode == EngineMessageCodes.ChatPromptTooLong)
        {
            throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, request.Model, ex.Message));
        }
    }

    /// <summary>The request with the defaults of the previous runtime. The engine refuses values out of range, and top-p, top-k and min-p without a temperature.</summary>
    internal static ChatModelRequest ToEngine(GenerationRequest request)
    {
        var greedy = !(request.Temperature > 0);
        return new ChatModelRequest([.. request.Messages.Select(m => new ChatMessage(Role(m.Role), m.Content))])
        {
            Temperature = greedy ? 0 : request.Temperature,
            MaxOutputTokens = Math.Max(1, request.MaxOutputTokens),
            // What values out of range mean to llama.cpp: a top-p of 0 keeps the most likely token, one above 1 and a top-k of 0 keep all.
            TopP = greedy ? null : Math.Clamp(request.TopP ?? 0.9, 1e-6, 1),
            TopK = greedy ? null : request.TopK is <= 0 ? int.MaxValue : request.TopK ?? 40,
            MinP = greedy ? null : Math.Clamp(request.MinP ?? 0.05, 0, 1),
            RepeatPenalty = request.RepeatPenalty is <= 0 ? 1 : request.RepeatPenalty ?? 1.1,
            Seed = request.Seed is { } seed ? (int)(seed & int.MaxValue) : null,
            IncludeReasoning = true,
        };
    }

    private static ChatRole Role(string role) => role switch
    {
        ChatPromptMessage.System => ChatRole.System,
        ChatPromptMessage.Assistant => ChatRole.Assistant,
        _ => ChatRole.User,
    };

    /// <summary>Waits until the memory is free, as the disposal of <see cref="LlamaSession"/> does: the next model may need it.</summary>
    public void Dispose() => Task.Run(async () => await model.DisposeAsync()).Wait(DisposeTimeout);

    /// <summary>The engine's load progress (at most once per percent, on the native loading thread) to the load's progress.</summary>
    private sealed class NativeProgress(IModelLoadProgress progress) : IProgress<LlamaCppLoadProgress>
    {
        public void Report(LlamaCppLoadProgress value) => progress.Report(value.Share);
    }

    /// <summary>
    /// The CPU threads of each answer: the product decides them per answer (parallel answers, CPU limit), the engine asks for its limits when an
    /// answer starts. The pauses and GPU limits of the product stay outside the engine.
    /// </summary>
    internal sealed class AnswerThreads : IResourceBudget
    {
        private readonly AsyncLocal<int> current = new();

        public int Current { set => current.Value = value; }

        public EngineLimits GetLimits(WorkKind kind) => new() { MaxThreads = current.Value > 0 ? current.Value : LlamaCppChatBackend.DefaultThreads() };

        public ValueTask WaitAsync(WorkKind kind, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }
}
