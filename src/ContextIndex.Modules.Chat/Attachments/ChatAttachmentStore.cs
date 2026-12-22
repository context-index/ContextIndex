// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Chat.Attachments;

/// <summary>An image or file of a conversation. <see cref="MessageId"/> is the question it was sent with (null: waiting in the composer).</summary>
public sealed record ChatAttachment(Guid Id, string Name, string Kind, string MediaType, long SizeBytes, long? MessageId, DateTimeOffset CreatedAt);

/// <summary>
/// The attachment files: <c>&lt;directory&gt;/&lt;conversation id&gt;/&lt;attachment id&gt;</c> (the bytes) with <c>&lt;attachment id&gt;.json</c>
/// (name, type, question). Only ids name files and folders: nothing a user or a plugin typed reaches the file system. Callers check who may
/// use the conversation (<see cref="ChatAttachmentService"/>).
/// </summary>
public sealed class ChatAttachmentStore(string directory, ILogger<ChatAttachmentStore> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Taken while the quota and the number of attachments are checked and a file is written.</summary>
    internal SemaphoreSlim Gate { get; } = new(1, 1);

    private string Folder(Guid conversationId) => Path.Combine(directory, conversationId.ToString("N"));

    private string DataFile(Guid conversationId, Guid id) => Path.Combine(Folder(conversationId), id.ToString("N"));

    public IReadOnlyList<ChatAttachment> List(Guid conversationId)
    {
        var folder = Folder(conversationId);
        if (!Directory.Exists(folder)) return [];
        var result = new List<ChatAttachment>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
        {
            try
            {
                if (JsonSerializer.Deserialize<ChatAttachment>(File.ReadAllBytes(file), Json) is { } attachment && File.Exists(DataFile(conversationId, attachment.Id)))
                    result.Add(attachment);
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "An attachment of conversation {Conversation} cannot be read", conversationId);
            }
        }
        return result.OrderBy(a => a.CreatedAt).ToList();
    }

    internal byte[] Read(Guid conversationId, Guid id) => File.ReadAllBytes(DataFile(conversationId, id));

    internal async Task SaveAsync(Guid conversationId, ChatAttachment attachment, byte[] content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Folder(conversationId));
        await File.WriteAllBytesAsync(DataFile(conversationId, attachment.Id), content, cancellationToken);
        Update(conversationId, attachment);
    }

    internal void Update(Guid conversationId, ChatAttachment attachment) =>
        File.WriteAllBytes(DataFile(conversationId, attachment.Id) + ".json", JsonSerializer.SerializeToUtf8Bytes(attachment, Json));

    internal void Delete(Guid conversationId, Guid id)
    {
        File.Delete(DataFile(conversationId, id) + ".json");
        File.Delete(DataFile(conversationId, id));
    }

    /// <summary>Removes everything of a deleted conversation.</summary>
    public void DeleteConversation(Guid conversationId)
    {
        try
        {
            if (Directory.Exists(Folder(conversationId))) Directory.Delete(Folder(conversationId), recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The conversation is gone either way; the folder is named for the operator.
            logger.LogWarning(ex, "The attachments of the deleted conversation {Conversation} could not be removed: {Folder}", conversationId, Folder(conversationId));
        }
    }

    // ponytail: walks the user's folders for every upload; keep a running total if a user ever has thousands of conversations.
    internal long BytesOf(IEnumerable<Guid> conversationIds) => conversationIds.Sum(id => List(id).Sum(a => a.SizeBytes));
}

/// <summary>What bytes are, decided by their content: the name a browser sends is never trusted.</summary>
internal static class ChatAttachmentContent
{
    /// <summary>
    /// The kind and media type, or null when the chat does not take the bytes. The extension only tells the Office formats apart (one ZIP
    /// signature) and refuses a document or image extension whose content is something else.
    /// </summary>
    public static (string Kind, string MediaType)? Detect(string extension, ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return (ChatAttachmentKinds.Image, "image/png");
        if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return (ChatAttachmentKinds.Image, "image/jpeg");
        if (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8)) return (ChatAttachmentKinds.Image, "image/gif");
        if (data.Length >= 12 && data.StartsWith("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return (ChatAttachmentKinds.Image, "image/webp");
        var format = AttachmentFormats.ForPath(extension);
        if (data.StartsWith("%PDF-"u8)) return format?.Id == "pdf" ? (ChatAttachmentKinds.File, format.MediaType) : null;
        if (data.StartsWith((ReadOnlySpan<byte>)[0x50, 0x4B, 0x03, 0x04]))
            return format?.Id is "docx" or "pptx" or "xlsx" ? (ChatAttachmentKinds.File, format.MediaType) : null;
        if (format is not null || data.Contains((byte)0)) return null;
        try { new UTF8Encoding(false, throwOnInvalidBytes: true).GetCharCount(data); }
        catch (DecoderFallbackException) { return null; }
        return (ChatAttachmentKinds.File, "text/plain");
    }
}
