// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared.Chat;

/// <summary>The colored state dot of a model: loaded (green), loading or unloading (amber), not loaded (grey), failed (red), endpoint (blue).</summary>
public enum ModelDot { Loaded, Loading, NotLoaded, Failed, Endpoint }

/// <summary>
/// Whether a question would start now: chats free, the last free chat, all chats busy (it would wait), the server's limit reached, the model
/// loads first, an administrator has to load it, it is loading, or it cannot be chosen.
/// </summary>
public enum ModelSlots { Free, Last, Full, ServerFull, LoadsFirst, Manual, Loading, Unavailable }

/// <summary>
/// What a model row says (the chat's model picker, <see cref="ChatModelPicker"/>): the state dot with its explanation, the live chat slots
/// (free of total, the queue, the position a question would get), the capabilities and a short secondary line (device and memory). Every
/// color has a text: the dot, the slots and the icons carry tooltips and the same text for screen readers (<see cref="Description"/>).
/// Built from counts only - never other users' identities or questions.
/// </summary>
public sealed record ModelPickerInfo
{
    public required ModelDot Dot { get; init; }
    /// <summary>The runtime state (<see cref="ModelRuntimeStates"/>), for tests and styles.</summary>
    public required string State { get; init; }
    /// <summary>"Loaded on NVIDIA RTX 5080 · 3.3 GB", "Not loaded — loads automatically when you send", "Failed: …".</summary>
    public required string StateText { get; init; }
    public required ModelSlots Slots { get; init; }
    /// <summary>"2 of 3 chats free — answers start immediately", "All 2 chats busy — you would wait (3 in queue, position 4)".</summary>
    public required string SlotsText { get; init; }
    /// <summary>The short count next to the slot meter ("2/3"); null where no count applies (not loaded, unavailable).</summary>
    public string? SlotsShort { get; init; }
    public int Total { get; init; }
    public int Busy { get; init; }
    public int Free { get; init; }
    public int Queued { get; init; }
    /// <summary>The place a question asked now would get in the queue (only when it would wait).</summary>
    public int? Position { get; init; }
    /// <summary>"Thinks step by step — Think is on", "Can think step by step — Think is off", "Always thinks"; null for models that do not think.</summary>
    public string? ThinkText { get; init; }
    /// <summary><see cref="ThinkKey"/> of the model with the conversation's Think.</summary>
    public string Think { get; init; } = "none";
    /// <summary>"Can use project data" for models that call the project tools; null otherwise.</summary>
    public string? ToolsText { get; init; }
    /// <summary>"Reads images" for models that accept images (a source says so); null otherwise (also when unknown).</summary>
    public string? VisionText { get; init; }
    /// <summary>Muted second line: device and memory, the expected memory of a model that is not loaded, or why it cannot be chosen.</summary>
    public string? Secondary { get; init; }
    public bool Selectable { get; init; }
    /// <summary>The percent of a load in progress (null: not loading).</summary>
    public int? LoadPercent { get; init; }
    /// <summary>"42 %" next to the dot of a loading model (localized; null: not loading).</summary>
    public string? LoadPercentText { get; init; }

    /// <summary>
    /// The page's model states with a live load progress of one model (the answer stream's "load-progress"): the picker shows the percent at
    /// once instead of at its next refresh; a finished load clears it.
    /// </summary>
    /// <remarks>Before the page's first refresh (<paramref name="states"/> null) the options' own states are the base.</remarks>
    public static IReadOnlyDictionary<string, ModelLoadState>? WithProgress(IReadOnlyDictionary<string, ModelLoadState>? states, IEnumerable<ChatModelOption>? options,
        string model, ModelLoadProgress progress)
    {
        var known = states?.GetValueOrDefault(model) ?? options?.FirstOrDefault(o => o.Ref == model)?.Load;
        if (known is null) return states;
        var ready = progress.Phase == ModelLoadPhases.Ready;
        var next = states is null
            ? (options ?? []).Where(o => o.Load is not null).DistinctBy(o => o.Ref).ToDictionary(o => o.Ref, o => o.Load!, StringComparer.Ordinal)
            : new Dictionary<string, ModelLoadState>(states, StringComparer.Ordinal);
        next[model] = known with { State = ready ? known.State : ModelRuntimeStates.Loading, LoadProgress = ready ? null : progress };
        return next;
    }

    /// <summary>A question asked now starts at once.</summary>
    public bool StartsNow => Slots is ModelSlots.Free or ModelSlots.Last;

    /// <summary>Everything in one sentence list (the row's accessible description, the trigger's tooltip).</summary>
    public string Description => string.Join(". ", new[] { StateText, SlotsText, ThinkText, ToolsText, VisionText }.Where(t => !string.IsNullOrEmpty(t)));

    /// <summary>
    /// The one visual language of the thinking icon (picker rows, picker button, composer): "on" filled (a switchable model with Think on),
    /// "always" filled (a model that always thinks), "off" outline (a switchable model with Think off), "none" no icon (cannot think).
    /// </summary>
    public static string ThinkKey(bool reasoning, bool reasoningSwitch, bool thinkOn) =>
        !reasoning ? "none" : !reasoningSwitch ? "always" : thinkOn ? "on" : "off";

    /// <summary>The tooltip and accessible text of the thinking icon (for "none": the text screen readers get instead of an icon).</summary>
    public static string ThinkLabel(IStringLocalizer localizer, string key) => key switch
    {
        "on" => localizer["ModelIconThinkOn"],
        "off" => localizer["ModelIconThinkOff"],
        "always" => localizer["ModelPickerThinksAlways"],
        _ => localizer["ModelIconNoThink"],
    };

    /// <summary>
    /// The tooltip of "Reads images" (badge and icon): what says so - the projector file, the catalog, Hugging Face, Ollama or the endpoint's
    /// model information.
    /// </summary>
    public static string VisionLabel(IStringLocalizer localizer, string? source) => source switch
    {
        VisionSources.Projector => localizer["ModelReadsImagesHint_projector"],
        VisionSources.Catalog => localizer["ModelReadsImagesHint_catalog"],
        VisionSources.HuggingFace => localizer["ModelReadsImagesHint_huggingface"],
        VisionSources.Ollama => localizer["ModelReadsImagesHint_ollama"],
        VisionSources.Endpoint => localizer["ModelReadsImagesHint_endpoint"],
        _ => localizer["ModelReadsImagesHint"],
    };

    public static ModelPickerInfo Describe(IStringLocalizer localizer, ChatModelOption option, ModelLoadState? load, bool thinkOn = false)
    {
        var state = load?.State ?? ModelRuntimeStates.NotLoaded;
        // A load in progress (also while it waits for room) shows as loading, with its percent.
        var progress = load?.LoadProgress is { Phase: not ModelLoadPhases.Ready } running ? running : null;
        if (progress is not null && state is ModelRuntimeStates.NotLoaded or ModelRuntimeStates.Failed) state = ModelRuntimeStates.Loading;
        var percentText = progress is null ? null : localizer["ModelLoadPercent", progress.Percent].Value;
        var total = Math.Max(1, load?.MaxParallel ?? 1);
        var queued = Math.Max(0, load?.Queued ?? 0);
        // Waiting questions mean every chat of the model is taken (or the server is full; then the server's count says so).
        var busy = queued > 0 ? total : Math.Clamp(load?.Running ?? 0, 0, total);
        var free = total - busy;
        var thinkKey = ThinkKey(option.Reasoning, option.ReasoningSwitch, thinkOn);
        var think = option.Reasoning ? ThinkLabel(localizer, thinkKey) : null;
        var tools = option.Tools ? localizer["ModelPickerTools"].Value : null;
        var vision = option.Vision == true ? localizer["ModelReadsImages"].Value : null;
        var size = load?.MemoryBytes is long bytes and > 0 ? Isolated(Ui.Bytes(bytes)) : null;

        if (!option.Available)
        {
            var reason = string.IsNullOrWhiteSpace(option.Message) ? localizer["ModelPickerUnavailable"].Value : option.Message;
            return new ModelPickerInfo
            {
                Dot = ModelDot.NotLoaded, State = state, StateText = localizer["ModelPickerUnavailable"], Slots = ModelSlots.Unavailable, SlotsText = reason,
                Total = total, ThinkText = think, Think = thinkKey, ToolsText = tools, VisionText = vision, Secondary = reason, Selectable = false,
            };
        }

        var dot = state switch
        {
            ModelRuntimeStates.Ready or ModelRuntimeStates.Generating => ModelDot.Loaded,
            ModelRuntimeStates.Loading or ModelRuntimeStates.Unloading => ModelDot.Loading,
            ModelRuntimeStates.Failed => ModelDot.Failed,
            ModelRuntimeStates.External => ModelDot.Endpoint,
            _ => ModelDot.NotLoaded,
        };
        var autoLoad = load?.AutoLoad != false;
        var stateText = state switch
        {
            ModelRuntimeStates.Ready or ModelRuntimeStates.Generating => Join(
                load?.Device is { Length: > 0 } device ? localizer["ModelPickerLoadedOn", Isolated(device)].Value
                : load?.OnCpu == true ? localizer["ModelPickerLoadedCpu"].Value : localizer["ModelPickerLoaded"].Value, size),
            ModelRuntimeStates.Loading => percentText is null ? localizer["ModelPickerLoading"].Value
                : progress!.Phase == ModelLoadPhases.Queued ? localizer["ModelLoadPhase_queued"].Value
                : localizer["ModelPickerLoadingPercent", percentText].Value,
            ModelRuntimeStates.Unloading => localizer["ModelPickerUnloading"].Value,
            ModelRuntimeStates.Failed => load?.Error is { Length: > 0 } error ? localizer["ModelPickerFailed", error].Value : localizer["ModelPickerFailedNoReason"].Value,
            ModelRuntimeStates.External => localizer["ModelPickerEndpoint", option.Provider].Value,
            _ => autoLoad ? localizer["ModelPickerNotLoadedAuto"].Value : localizer["ModelPickerNotLoadedManual"].Value,
        };
        var secondary = state switch
        {
            ModelRuntimeStates.Ready or ModelRuntimeStates.Generating or ModelRuntimeStates.Unloading => Join(
                load?.Device is { Length: > 0 } gpu ? Isolated(gpu) : load?.OnCpu == true ? "CPU" : null, size),
            ModelRuntimeStates.External => null,
            _ => size is null ? null : localizer["ModelPickerAbout", size].Value,
        };
        var slotsAfterLoad = total == 1 ? localizer["ModelPickerSingleSlot"].Value : localizer["ModelPickerSlotsAfterLoad", total].Value;

        ModelSlots slots;
        string slotsText;
        string? slotsShort = $"{free}/{total}";
        int? position = null;
        if (state is ModelRuntimeStates.NotLoaded or ModelRuntimeStates.Failed)
        {
            slots = autoLoad ? ModelSlots.LoadsFirst : ModelSlots.Manual;
            var loadFirst = load?.LastLoadMs is int ms and > 0
                ? localizer["ModelPickerLoadsFirstTime", Math.Max(1, (int)Math.Ceiling(ms / 1000.0))].Value
                : localizer["ModelPickerLoadsFirst"].Value;
            slotsText = autoLoad ? Join(loadFirst, slotsAfterLoad)! : Join(localizer["ModelPickerManual"].Value, slotsAfterLoad)!;
            slotsShort = null;
        }
        else if (state == ModelRuntimeStates.Loading)
        {
            slots = ModelSlots.Loading;
            slotsText = Join(localizer["ModelPickerLoadingWait"].Value, slotsAfterLoad)!;
            slotsShort = null;
        }
        else if (state == ModelRuntimeStates.Unloading)
        {
            slots = ModelSlots.Loading;
            slotsText = localizer["ModelPickerUnloadingWait"];
            slotsShort = null;
        }
        else if (free == 0)
        {
            slots = ModelSlots.Full;
            position = queued + 1;
            slotsText = total == 1
                ? queued > 0 ? localizer["ModelPickerSingleBusyQueue", queued, position].Value : localizer["ModelPickerSingleBusy", position].Value
                : queued > 0 ? localizer["ModelPickerFullQueue", total, queued, position].Value : localizer["ModelPickerFull", total, position].Value;
        }
        else if (load is { ServerMaxConcurrent: > 0 } server && server.ServerRunning >= server.ServerMaxConcurrent)
        {
            // The model has a free chat, but all answers the server runs at the same time are taken (other models).
            slots = ModelSlots.ServerFull;
            slotsText = localizer["ModelPickerServerFull", server.ServerMaxConcurrent];
        }
        else if (free == 1 && total > 1)
        {
            slots = ModelSlots.Last;
            slotsText = localizer["ModelPickerLastFree", total];
        }
        else
        {
            slots = ModelSlots.Free;
            slotsText = total == 1 ? localizer["ModelPickerSingleFree"].Value : localizer["ModelPickerFree", free, total].Value;
        }

        return new ModelPickerInfo
        {
            Dot = dot, State = state, StateText = stateText ?? "", Slots = slots, SlotsText = slotsText, SlotsShort = slotsShort, Total = total, Busy = busy, Free = free,
            Queued = queued, Position = position, ThinkText = think, Think = thinkKey, ToolsText = tools, VisionText = vision, Secondary = secondary, Selectable = true,
            LoadPercent = progress?.Percent, LoadPercentText = percentText,
        };
    }

    /// <summary>The data attribute and style key of the slots ("free", "last", "full", "server-full", "loads-first", "manual", "loading", "unavailable").</summary>
    public string SlotsKey => Slots switch
    {
        ModelSlots.Free => "free",
        ModelSlots.Last => "last",
        ModelSlots.Full => "full",
        ModelSlots.ServerFull => "server-full",
        ModelSlots.LoadsFirst => "loads-first",
        ModelSlots.Manual => "manual",
        ModelSlots.Loading => "loading",
        _ => "unavailable",
    };

    public string DotKey => Dot switch
    {
        ModelDot.Loaded => "loaded",
        ModelDot.Loading => "loading",
        ModelDot.Failed => "failed",
        ModelDot.Endpoint => "endpoint",
        _ => "not-loaded",
    };

    private static string? Join(string? first, string? second) =>
        string.IsNullOrEmpty(second) ? first : string.IsNullOrEmpty(first) ? second : $"{first} · {second}";

    /// <summary>
    /// A left-to-right value (a size such as "2.6 GB", a device name) inside right-to-left text keeps its own order (Unicode isolate: without it
    /// Arabic shows "GB 2.6"); left-to-right languages get the value unchanged.
    /// </summary>
    private static string Isolated(string value) =>
        System.Globalization.CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft ? $"⁦{value}⁩" : value;
}
