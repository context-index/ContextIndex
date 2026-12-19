// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Core.Plugins;

public static partial class PluginExtensionPoints
{
    /// <summary>
    /// Images and files attached to chat questions (<see cref="IChatAttachmentHandler"/>; plugin API 1.10,
    /// <see cref="PluginApiRevisions.ChatAttachments"/>).
    /// </summary>
    public const string ChatAttachments = "chat-attachments";

    /// <summary>The licence feature of handlers of <see cref="ChatAttachmentKinds.Image"/>.</summary>
    public const string ChatImagesFeature = "chat-images";

    /// <summary>The licence feature of handlers of <see cref="ChatAttachmentKinds.File"/>.</summary>
    public const string ChatFilesFeature = "chat-files";
}

/// <summary>What a chat attachment handler takes: the composer has one button for each.</summary>
public static class ChatAttachmentKinds
{
    /// <summary>"Add image": PNG, JPEG, GIF and WebP pictures.</summary>
    public const string Image = "image";

    /// <summary>"Add file": PDF, Word, PowerPoint, Excel and text files.</summary>
    public const string File = "file";
}

/// <summary>
/// Takes the images or files a user attaches to a chat question (extension point <c>chat-attachments</c>, plugin API 1.10, several at once).
/// A plugin that offers both registers one handler per kind; two plugins can offer one kind each. For one kind, the first selected handler
/// that lists the file's extension takes it.
/// </summary>
/// <remarks>
/// <para>
/// The host keeps the security rules: it checks the type by the content (not by the name), limits size, number per question and quota per
/// user, stores the bytes per conversation under names of its own, never serves them back to a browser, deletes them with the conversation,
/// audits adding and removing, and sends the model only what <see cref="PrepareAsync"/> returns, marked as untrusted data.
/// </para>
/// <para>
/// The host calls the handler with a time limit. A handler that fails or does not answer makes the upload fail, or leaves the attachment out
/// of the answer with a notice; the chat itself keeps working. Calls can run concurrently.
/// </para>
/// </remarks>
public interface IChatAttachmentHandler : IPluginExtension
{
    /// <summary><see cref="ChatAttachmentKinds.Image"/> or <see cref="ChatAttachmentKinds.File"/>.</summary>
    string Kind { get; }

    /// <summary>The extensions taken (lowercase, with the dot): the file picker offers them.</summary>
    IReadOnlyList<string> Extensions { get; }

    /// <summary>Accepts or rejects an upload, and may replace what is stored (for example a smaller image).</summary>
    Task<ChatAttachmentDecision> AcceptAsync(ChatAttachmentFile file, CancellationToken cancellationToken);

    /// <summary>
    /// What the model gets for a stored attachment. <paramref name="extractTextAsync"/> returns the text the host's attachment analyzers read
    /// from the file (PDF, Office, text; installed text recognition included), or null.
    /// </summary>
    Task<ChatAttachmentInput> PrepareAsync(ChatAttachmentFile file, Func<CancellationToken, Task<string?>> extractTextAsync,
        CancellationToken cancellationToken);
}

/// <summary>An attached file as the handler sees it: never a path.</summary>
/// <param name="Name">The file name the user's browser gave (no folders, no control characters; untrusted).</param>
/// <param name="MediaType">The media type the host detected from the content.</param>
/// <param name="Content">The file's bytes.</param>
public sealed record ChatAttachmentFile(string Name, string MediaType, ReadOnlyMemory<byte> Content);

/// <summary>A handler's answer to an upload.</summary>
/// <param name="Rejection">Why the file is not taken (shown to the user), or null to take it.</param>
/// <param name="Replacement">Bytes to store instead of the upload (the same kind; checked again by the host), or null.</param>
public sealed record ChatAttachmentDecision(string? Rejection = null, byte[]? Replacement = null);

/// <summary>What one attachment adds to a question: text, images or both.</summary>
public sealed record ChatAttachmentInput(string? Text = null, IReadOnlyList<ChatAttachmentImage>? Images = null);

/// <summary>A picture for a model that reads images.</summary>
/// <param name="MediaType">image/png, image/jpeg, image/gif or image/webp.</param>
public sealed record ChatAttachmentImage(string MediaType, byte[] Data);
