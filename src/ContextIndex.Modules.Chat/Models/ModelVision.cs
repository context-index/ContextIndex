// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.Chat.Models;

/// <summary>
/// Where the statement "this model accepts images" comes from (<see cref="ChatModelOption.VisionSource"/>, <see cref="InstalledChatModel.VisionSource"/>,
/// the Hugging Face hits). The value is shown in the badge's tooltip, so that every claim names its source.
/// </summary>
public static class VisionSources
{
    /// <summary>A local GGUF model: a multimodal projector file (<c>mmproj</c>) is in the model's folder, or not.</summary>
    public const string Projector = "projector";
    /// <summary>The model catalog says so (<see cref="ChatCatalogModel.Vision"/>).</summary>
    public const string Catalog = "catalog";
    /// <summary>Hugging Face: the pipeline tag (<c>image-text-to-text</c>), a <c>vision_config</c> in the configuration or a projector file in the repository.</summary>
    public const string HuggingFace = "huggingface";
    /// <summary>Ollama: the model's capabilities from <c>/api/show</c>.</summary>
    public const string Ollama = "ollama";
    /// <summary>An OpenAI-compatible endpoint: the model metadata of <c>/v1/models</c> (input modalities, capabilities).</summary>
    public const string Endpoint = "endpoint";

    public static readonly IReadOnlyList<string> All = [Projector, Catalog, HuggingFace, Ollama, Endpoint];
}

/// <summary>
/// Whether a model accepts images: <see cref="Accepts"/> true (it does), false (known not to) or null (unknown: nothing says so; no badge is
/// shown). Never a guess from the model's name.
/// </summary>
public sealed record ModelVision(bool? Accepts, string? Source)
{
    public static ModelVision Unknown { get; } = new(null, null);

    public static ModelVision Yes(string source) => new(true, source);

    public static ModelVision No(string source) => new(false, source);

    /// <summary>
    /// A local GGUF model reads images only through its multimodal projector (llama.cpp's <c>mmproj</c> file next to the model file): with it the
    /// model accepts images, without it it does not, whatever the model family could do.
    /// </summary>
    public static ModelVision OfInstalled(InstalledChatModel model) =>
        model.ProjectorFileName is not null ? Yes(VisionSources.Projector) : No(VisionSources.Projector);

    /// <summary>The catalog's statement (operator catalog entries without the field: unknown).</summary>
    public static ModelVision OfCatalog(ChatCatalogModel model) => model.Vision is { } vision ? new(vision, VisionSources.Catalog) : Unknown;

    /// <summary>A catalog model that reads images, installed without its projector file: it can read images once the projector is next to it.</summary>
    public static bool NeedsProjector(ChatCatalogModel model, InstalledChatModel? installed) =>
        model.Vision == true && installed is { ProjectorFileName: null };

    /// <summary>
    /// A file name of a multimodal projector (<c>mmproj-model-f16.gguf</c>, <c>gemma-3-4b-it-mmproj-Q8_0.gguf</c>, ...): a GGUF file whose name
    /// contains "mmproj".
    /// </summary>
    public static bool IsProjectorFile(string fileName) =>
        fileName.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) && fileName.Contains("mmproj", StringComparison.OrdinalIgnoreCase);
}
