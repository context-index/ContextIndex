// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Modules.Chat.Models;

/// <summary>Where an installed model came from.</summary>
public static class ChatModelSources
{
    public const string Catalog = "catalog";
    /// <summary>A file chosen from a Hugging Face repository or link (checksum from the Hugging Face metadata).</summary>
    public const string HuggingFace = "huggingface";
    /// <summary>Copied into the models folder by an administrator (offline installation); verified only when it matches a catalog checksum.</summary>
    public const string Manual = "manual";
}

/// <summary>
/// A GGUF model in <c>&lt;data&gt;/chat-models/&lt;id&gt;/</c>. Downloads write a <c>manifest.json</c> next to the file (origin, revision,
/// checksum, license acceptance); folders copied manually without a manifest are listed as <see cref="ChatModelSources.Manual"/>.
/// </summary>
public sealed record InstalledChatModel
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string FileName { get; init; }
    /// <summary>Absolute path of the GGUF file (administrators only).</summary>
    public required string FilePath { get; init; }
    public required long SizeBytes { get; init; }
    public required string Source { get; init; }
    public string? CatalogId { get; init; }
    public string? Repository { get; init; }
    public string? Revision { get; init; }
    public string? Sha256 { get; init; }
    /// <summary>The file was verified against <see cref="Sha256"/> after the download.</summary>
    public bool Verified { get; init; }
    public string? License { get; init; }
    public string? LicenseUrl { get; init; }
    public string? LicenseAcceptedBy { get; init; }
    public DateTimeOffset? LicenseAcceptedAt { get; init; }
    public DateTimeOffset InstalledAt { get; init; }
    public string? Quantization { get; init; }
    /// <summary>
    /// The multimodal projector file (<c>mmproj</c>, a GGUF file next to the model file) that lets llama.cpp feed images to the model; null when
    /// the folder has none.
    /// </summary>
    public string? ProjectorFileName { get; init; }
    /// <summary>The model accepts images: its projector file is installed (<see cref="ModelVision.OfInstalled"/>).</summary>
    public bool? Vision => ModelVision.OfInstalled(this).Accepts;
    /// <summary>Where <see cref="Vision"/> comes from (<see cref="VisionSources.Projector"/>).</summary>
    public string? VisionSource => ModelVision.OfInstalled(this).Source;

    public string Ref => "local:" + Id;
}

/// <summary>Installed local models (read from the models directory).</summary>
public interface IChatModelStore
{
    string ModelsDirectory { get; }
    IReadOnlyList<InstalledChatModel> List();
    InstalledChatModel? Find(string id);
}

/// <summary>Configuration of the chat module (<c>ContextIndex:Chat</c>; operators, not the UI).</summary>
public sealed class ChatOptions
{
    /// <summary>False disables the chat and the model administration entirely (nothing can be enabled from the UI).</summary>
    public bool Allowed { get; set; } = true;
    /// <summary>Folder of the local chat models. Default: <c>&lt;data&gt;/chat-models</c>.</summary>
    public string? ModelsDirectory { get; set; }
    /// <summary>
    /// Base URL of a Hugging Face compatible mirror for catalog models (<c>{base}/{org}/{repo}/resolve/{revision}/{file}</c>), e.g. an internal
    /// artifact proxy. When set, only catalog models (pinned checksums) can be downloaded. Plain HTTP is accepted only for loopback mirrors.
    /// </summary>
    public string? DownloadBaseUrl { get; set; }
    /// <summary>
    /// Hosts downloads and their redirects may use: exact names or <c>*.domain</c> for subdomains; HTTPS only; non-public addresses are always
    /// refused. Empty: <see cref="DefaultDownloadHosts"/> (Hugging Face and its CDN).
    /// </summary>
    public List<string> AllowedDownloadHosts { get; set; } = [];

    public static readonly IReadOnlyList<string> DefaultDownloadHosts = ["huggingface.co", "*.huggingface.co", "*.hf.co"];

    public IReadOnlyList<string> EffectiveDownloadHosts => AllowedDownloadHosts.Count > 0 ? AllowedDownloadHosts : DefaultDownloadHosts;
    /// <summary>Largest model file that may be downloaded (default 40 GB).</summary>
    public long MaxDownloadBytes { get; set; } = 40L * 1024 * 1024 * 1024;
    /// <summary>False removes web search entirely (administrators cannot enable it).</summary>
    public bool WebSearchAllowed { get; set; } = true;
    /// <summary>Folder of the images and files attached to chat questions. Default: <c>&lt;data&gt;/chat-attachments</c>.</summary>
    public string? AttachmentsDirectory { get; set; }
    /// <summary>The largest image or file that may be attached (default 20 MB).</summary>
    public long MaxAttachmentBytes { get; set; } = 20L * 1024 * 1024;
    /// <summary>What one user's attachments may use on disk (default 500 MB).</summary>
    public long AttachmentQuotaBytes { get; set; } = 500L * 1024 * 1024;
    /// <summary>
    /// Local models that ContextIndex Engine can run like the previous runtime are run by it (text on the CPU or on one GPU); false: always the
    /// previous runtime, available for this release.
    /// </summary>
    public bool EngineLlamaCppRuntime { get; set; } = true;
    /// <summary>Additional catalog entries maintained by the operator (e.g. internally mirrored models), same fields as the built-in catalog.</summary>
    public List<ChatCatalogModel> AdditionalCatalog { get; set; } = [];
}
