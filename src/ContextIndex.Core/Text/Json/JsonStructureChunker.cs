// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Core.Text.Json;

/// <summary>Limits of <see cref="JsonStructureChunker"/>.</summary>
public sealed record JsonChunkerOptions
{
    public int TargetCharacters { get; init; } = 1200;
    public int MaxCharacters { get; init; } = 2400;
    /// <summary>Values down to this depth become JSON value entities (1: the members or elements of the root).</summary>
    public int EntityDepth { get; init; } = 3;
    public int MaxEntities { get; init; } = 10_000;
    /// <summary>Containers down to this depth become sections (the document outline).</summary>
    public int SectionDepth { get; init; } = 2;
    public int MaxSections { get; init; } = 2_000;
    /// <summary>A single token larger than this ends the structure analysis (the rest is chunked by size).</summary>
    public long MaxTokenBytes { get; init; } = 64L * 1024 * 1024;
}

/// <summary>What <see cref="JsonStructureChunker"/> found besides the chunks.</summary>
public sealed class JsonStructureResult
{
    public List<JsonNodeInfo> Nodes { get; } = [];
    public List<ExtractedSection> Sections { get; } = [];
    public int LineCount { get; set; }
    public long ByteCount { get; set; }
    public int ChunkCount { get; set; }
    /// <summary>SHA-256 (hex) of the document's UTF-8 bytes (without a byte order mark): the content hash of the indexed text.</summary>
    public string ContentHash { get; set; } = "";
    /// <summary>The document is not valid JSON from this line on (null: valid); the rest was chunked by size.</summary>
    public int? ErrorLine { get; set; }
    public string? Error { get; set; }
    public bool EntitiesCapped { get; set; }
    public bool SectionsCapped { get; set; }
    public string? RootKind { get; set; }
}

/// <summary>
/// Streaming structure analysis and chunking of JSON (<see cref="Utf8JsonReader"/> over a stream; memory stays bounded by the chunk size and the
/// largest single token, whatever the document's size). Chunks are exact, contiguous slices of the text (their concatenation is the document)
/// cut at value boundaries: a chunk ends after a value once it reaches the target size, at the shallowest level where possible (an element of
/// a large array, a member of a large object), a value larger than the maximum is split at its children, and a single huge string at line or
/// word boundaries. Each chunk's heading path is the JSON Pointer of where it starts (and ends), e.g. <c>/cases/12 … /cases/14</c>.
/// Values down to <see cref="JsonChunkerOptions.EntityDepth"/> are reported with pointer, type, line range, size, child count and value hash
/// (JSON value entities), containers down to <see cref="JsonChunkerOptions.SectionDepth"/> as sections. Comments and trailing commas (JSONC)
/// are accepted; invalid JSON keeps the structure found before the error and chunks the rest by size.
/// </summary>
public sealed class JsonStructureChunker
{
    private static readonly JsonReaderOptions ReaderOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 512 };
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly JsonChunkerOptions options;
    private readonly Action<ExtractedChunk> onChunk;
    private readonly JsonStructureResult result = new();
    private readonly List<Frame> stack = [];
    private JsonByteWindow window = null!;
    private readonly LineCounter lines = new();
    private long chunkStart;
    private int chunkStartLine = 1;
    private string chunkHeading = "";
    /// <summary>The fewest open containers since the chunk started: values of that depth are the children of the shallowest container the chunk is in.</summary>
    private int chunkMinDepth = 1;
    private long pendingCut = -1;
    private string? pendingTail;
    private int entitiesReserved;

    private JsonStructureChunker(JsonChunkerOptions options, Action<ExtractedChunk> onChunk)
    {
        this.options = options;
        this.onChunk = onChunk;
    }

    private sealed class Frame
    {
        public required bool IsArray;
        public required string Pointer;
        public required int Depth;
        public required long Start;
        public required int StartLine;
        public int NextIndex;
        public string? PendingKey;
        public int ChildCount;
        public JsonValueHasher? Hasher;
    }

    /// <summary>Chunks and analyzes the UTF-8 JSON of <paramref name="utf8"/> (a leading byte order mark is skipped).</summary>
    /// <exception cref="DecoderFallbackException">The bytes are not valid UTF-8 (read the text with its real encoding and transcode it).</exception>
    public static JsonStructureResult Run(Stream utf8, JsonChunkerOptions options, Action<ExtractedChunk> onChunk, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(utf8);
        var chunker = new JsonStructureChunker(options, onChunk);
        chunker.Execute(utf8, cancellationToken);
        return chunker.result;
    }

    private void Execute(Stream utf8, CancellationToken cancellationToken)
    {
        using var contentHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        window = new JsonByteWindow(utf8, 1 << 16, Math.Max(1 << 20, options.MaxTokenBytes)) { OnRead = bytes => contentHash.AppendData(bytes) };
        var state = new JsonReaderState(ReaderOptions);
        long readerStart = 0;
        var structured = true;
        try
        {
            while (true)
            {
                window.Refill(Math.Min(Math.Min(readerStart, chunkStart), lines.Position), cancellationToken);
                var offset = (int)(readerStart - window.Start);
                var reader = new Utf8JsonReader(window.Buffer.AsSpan(offset, window.Filled - offset), window.Eof, state);
                while (reader.Read()) OnToken(ref reader, readerStart);
                state = reader.CurrentState;
                readerStart += reader.BytesConsumed;
                // The window keeps the bytes of the current chunk; anything before it is done.
                if (window.Eof) break;
            }
        }
        catch (JsonException ex)
        {
            structured = false;
            result.ErrorLine = (int)(ex.LineNumber ?? 0) + 1;
            result.Error = $"The JSON is invalid at line {result.ErrorLine}: {FirstSentence(ex.Message)}";
        }
        catch (JsonTokenTooLargeException ex)
        {
            structured = false;
            result.Error = ex.Message;
            result.ErrorLine = lines.LineAt(window, chunkStart);
        }
        if (!structured)
        {
            // Close the structure found so far and chunk everything after the current chunk start by size.
            stack.Clear();
            pendingCut = -1;
            ChunkRestBySize(cancellationToken);
        }
        else
        {
            if (pendingCut >= 0) Cut(pendingCut, null, window.Start + window.Filled, keyFollows: false);
            Emit(window.Start + window.Filled);
        }
        result.ByteCount = window.TotalRead;
        result.LineCount = window.TotalRead == 0 ? 0 : LineCountOfAll();
        result.ContentHash = Convert.ToHexStringLower(contentHash.GetHashAndReset());
        result.Sections.Sort((a, b) => a.StartLine != b.StartLine ? a.StartLine.CompareTo(b.StartLine) : a.Level.CompareTo(b.Level));
        result.Nodes.Sort((a, b) => a.StartLine != b.StartLine ? a.StartLine.CompareTo(b.StartLine) : a.Depth.CompareTo(b.Depth));
    }

    /// <summary>The line after the last emitted chunk: the document's line count (lines as split at '\n').</summary>
    private int lastLine = 1;

    private int LineCountOfAll() => lastLine;

    private void OnToken(ref Utf8JsonReader reader, long baseOffset)
    {
        var type = reader.TokenType;
        var tokenStart = baseOffset + reader.TokenStartIndex;
        var tokenEnd = baseOffset + reader.BytesConsumed;
        if (pendingCut >= 0) Cut(pendingCut, NextPointer(type), tokenStart, keyFollows: type == JsonTokenType.PropertyName);

        // Hash the token into the open values that are entities.
        var raw = reader.ValueSpan;
        for (var i = 0; i < stack.Count; i++) stack[i].Hasher?.Add(type, raw);

        switch (type)
        {
            case JsonTokenType.PropertyName:
                stack[^1].PendingKey = reader.GetString() ?? "";
                stack[^1].ChildCount++;
                if (headingNeedsKey)
                {
                    // The chunk that starts at this member is named after the member.
                    chunkHeading = JsonPointer.Append(stack[^1].Pointer, stack[^1].PendingKey!);
                    headingNeedsKey = false;
                }
                return;
            case JsonTokenType.StartObject:
            case JsonTokenType.StartArray:
            {
                var parent = stack.Count > 0 ? stack[^1] : null;
                var pointer = parent is null ? "" : ChildPointer(parent);
                var depth = parent is null ? 0 : parent.Depth + 1;
                var frame = new Frame { IsArray = type == JsonTokenType.StartArray, Pointer = pointer, Depth = depth, Start = tokenStart, StartLine = lines.LineAt(window, tokenStart) };
                if (parent is null) result.RootKind = JsonValueKinds.Of(type);
                if (depth >= 1 && depth <= options.EntityDepth && Reserve(depth))
                {
                    frame.Hasher = new JsonValueHasher();
                    frame.Hasher.Add(type, raw);
                }
                stack.Add(frame);
                return;
            }
            case JsonTokenType.EndObject:
            case JsonTokenType.EndArray:
            {
                var frame = stack[^1];
                stack.RemoveAt(stack.Count - 1);
                var endLine = lines.LineAt(window, tokenStart);
                var kind = frame.IsArray ? JsonValueKinds.Array : JsonValueKinds.Object;
                if (frame.Hasher is { } hasher)
                {
                    result.Nodes.Add(new JsonNodeInfo(frame.Pointer, kind, frame.Depth, frame.StartLine, endLine, tokenEnd - frame.Start, frame.IsArray ? frame.NextIndex : frame.ChildCount,
                        hasher.Finish(), null));
                    hasher.Dispose();
                }
                if (frame.Depth >= 1 && frame.Depth <= options.SectionDepth)
                {
                    if (result.Sections.Count < options.MaxSections)
                        result.Sections.Add(new ExtractedSection(null, frame.Pointer, frame.Depth, frame.StartLine, endLine));
                    else result.SectionsCapped = true;
                }
                chunkMinDepth = Math.Min(chunkMinDepth, stack.Count);
                ValueEnded(frame.Depth, tokenEnd, () => frame.Pointer);
                return;
            }
            default:
            {
                // A scalar value (string, number, true, false, null).
                var parent = stack.Count > 0 ? stack[^1] : null;
                if (parent is null)
                {
                    result.RootKind = JsonValueKinds.Of(type);
                    return;
                }
                var depth = parent.Depth + 1;
                string? pointer = null;
                if (depth <= options.EntityDepth && Reserve(depth))
                {
                    pointer = ChildPointer(parent);
                    using var hasher = new JsonValueHasher();
                    hasher.Add(type, raw);
                    var line = lines.LineAt(window, tokenStart);
                    result.Nodes.Add(new JsonNodeInfo(pointer, JsonValueKinds.Of(type), depth, line, line, tokenEnd - tokenStart, 0, hasher.Finish(), Preview(ref reader)));
                }
                else if (parent.IsArray) parent.NextIndex++;
                if (depth == 1 && options.SectionDepth >= 1)
                {
                    // Members of the root are sections even when they are scalars (the outline of a configuration file).
                    pointer ??= parent.IsArray ? JsonPointer.Append(parent.Pointer, parent.NextIndex - 1) : JsonPointer.Append(parent.Pointer, parent.PendingKey ?? "");
                    var line = lines.LineAt(window, tokenStart);
                    if (result.Sections.Count < options.MaxSections) result.Sections.Add(new ExtractedSection(null, pointer, 1, line, line));
                    else result.SectionsCapped = true;
                }
                var resolved = pointer;
                var key = parent.PendingKey;
                var index = parent.NextIndex - 1;
                ValueEnded(depth, tokenEnd, () => resolved ?? (parent.IsArray ? JsonPointer.Append(parent.Pointer, index) : JsonPointer.Append(parent.Pointer, key ?? "")));
                return;
            }
        }
    }

    /// <summary>The pointer of the child that starts now in <paramref name="parent"/> (advances an array's index).</summary>
    private static string ChildPointer(Frame parent) =>
        parent.IsArray ? JsonPointer.Append(parent.Pointer, parent.NextIndex++) : JsonPointer.Append(parent.Pointer, parent.PendingKey ?? "");

    /// <summary>Where the next token belongs (the heading of a chunk that starts at it).</summary>
    private string NextPointer(JsonTokenType type)
    {
        if (stack.Count == 0) return "";
        var top = stack[^1];
        return type switch
        {
            JsonTokenType.EndObject or JsonTokenType.EndArray => top.Pointer,
            JsonTokenType.PropertyName => top.Pointer, // refined below: the key is not read yet
            _ => top.IsArray ? JsonPointer.Append(top.Pointer, top.NextIndex) : JsonPointer.Append(top.Pointer, top.PendingKey ?? ""),
        };
    }

    /// <summary>
    /// Takes one entity of the budget: at most <see cref="JsonChunkerOptions.MaxEntities"/> in total, and half as many on each deeper level
    /// (10,000, 5,000, 2,500, ...), so a large array of records keeps its records (depth 2) before the fields of the first ones (depth 3).
    /// </summary>
    private bool Reserve(int depth)
    {
        var levelBudget = options.MaxEntities >> Math.Min(30, depth - 1);
        while (perDepth.Count <= depth) perDepth.Add(0);
        if (entitiesReserved >= options.MaxEntities || perDepth[depth] >= levelBudget)
        {
            result.EntitiesCapped = true;
            return false;
        }
        entitiesReserved++;
        perDepth[depth]++;
        return true;
    }

    private readonly List<int> perDepth = [];

    private static string? Preview(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var text = reader.ValueSpan.Length > 1024 ? Encoding.UTF8.GetString(reader.ValueSpan[..1024]) : reader.GetString() ?? "";
            return text.Length > 80 ? text[..80] : text;
        }
        var rawText = Encoding.UTF8.GetString(reader.ValueSpan.Length > 80 ? reader.ValueSpan[..80] : reader.ValueSpan);
        return rawText;
    }

    /// <summary>A value of <paramref name="depth"/> ended at <paramref name="end"/>: cut the chunk after it when it is large enough.</summary>
    private void ValueEnded(int depth, long end, Func<string> pointer)
    {
        if (pendingCut >= 0) return;
        var size = end - chunkStart;
        // After a child of the shallowest container the chunk is in (an element of a large array, a member of a large object) a chunk ends once
        // it is halfway between the target and the maximum, so neighbours are packed together; after a grandchild (the elements of a large
        // member) a little later; deeper inside a value only at the maximum.
        var half = (options.TargetCharacters + options.MaxCharacters) / 2;
        var threshold = depth <= chunkMinDepth ? half : depth == chunkMinDepth + 1 ? (half + options.MaxCharacters) / 2 : options.MaxCharacters;
        if (size < threshold) return;
        pendingCut = end;
        pendingSize = size;
        pendingTail = pointer();
    }

    /// <summary>
    /// Ends the current chunk before the next token: after the line break that precedes it (so chunks of indented JSON start at a line), else
    /// right before it (the separating comma stays with the previous chunk).
    /// </summary>
    private void Cut(long valueEnd, string? nextPointer, long nextToken, bool keyFollows)
    {
        // The bytes between the value's end and the next token are whitespace, commas and comments.
        var gap = window.Slice(valueEnd, Math.Max(valueEnd, Math.Min(window.Start + window.Filled, nextToken)));
        var newline = gap.LastIndexOf((byte)'\n');
        if (newline >= 0) sawLineBreak = true;
        if (!sawLineBreak && window.Slice(chunkStart, valueEnd).Contains((byte)10)) sawLineBreak = true;
        if (newline < 0 && pendingSize < options.MaxCharacters + options.TargetCharacters / 2 && sawLineBreak)
        {
            // Indented JSON with the next value on the same line (a small object written in one line): end the chunk at a later value that is
            // followed by a line break, so chunks start at a line; minified JSON (no line breaks) and full chunks are cut here.
            pendingCut = -1;
            pendingTail = null;
            return;
        }
        var cut = newline >= 0 ? valueEnd + newline + 1 : valueEnd + gap.Length;
        var tail = pendingTail;
        pendingCut = -1;
        pendingTail = null;
        Emit(cut, tail);
        chunkHeading = nextPointer ?? "";
        headingNeedsKey = keyFollows;
        chunkMinDepth = stack.Count;
    }

    private bool headingNeedsKey;
    private long pendingSize;
    /// <summary>The document has line breaks between values (indented JSON): chunks end at a line break where possible.</summary>
    private bool sawLineBreak;

    private void Emit(long end, string? tail = null)
    {
        if (end <= chunkStart) return;
        var bytes = window.Slice(chunkStart, end);
        var text = StrictUtf8.GetString(bytes);
        var startLine = chunkStartLine;
        var heading = chunkHeading;
        if (tail is not null && tail.Length > 0 && !string.Equals(tail, heading, StringComparison.Ordinal))
            heading = heading.Length == 0 ? tail : heading + " … " + tail;
        EmitText(text, startLine, heading.Length == 0 ? null : heading);
        chunkStartLine = lines.LineAt(window, end);
        chunkStart = end;
    }

    /// <summary>Hands a chunk on, split at line or word boundaries when it is much larger than the maximum (a single huge value).</summary>
    private void EmitText(string text, int startLine, string? heading)
    {
        var line = startLine;
        var hardMax = options.MaxCharacters * 2;
        var position = 0;
        while (position < text.Length)
        {
            var length = text.Length - position;
            if (length > hardMax)
            {
                length = options.MaxCharacters;
                var window = text.AsSpan(position, length);
                var split = window.LastIndexOf('\n');
                if (split < options.TargetCharacters / 2) split = window.LastIndexOfAny(' ', ',', '\t');
                if (split >= options.TargetCharacters / 2) length = split + 1;
                if (char.IsHighSurrogate(text[position + length - 1])) length--;
            }
            var piece = text.Substring(position, length);
            var breaks = piece.AsSpan().Count('\n');
            var endLine = line + breaks - (piece.EndsWith('\n') ? 1 : 0);
            if (piece.Length > 0)
            {
                onChunk(new ExtractedChunk(line, Math.Max(line, endLine), piece, heading));
                result.ChunkCount++;
            }
            line += breaks;
            position += length;
        }
        lastLine = line;
    }

    /// <summary>After invalid JSON: the rest of the document from the current chunk start, chunked by size at line boundaries.</summary>
    private void ChunkRestBySize(CancellationToken cancellationToken)
    {
        var decoder = StrictUtf8.GetDecoder();
        var chars = new char[1 << 16];
        var pending = new StringBuilder();
        var line = chunkStartLine;
        var heading = chunkHeading.Length == 0 ? null : chunkHeading;
        var first = true;
        while (true)
        {
            var available = window.Slice(chunkStart, window.Start + window.Filled);
            var count = decoder.GetChars(available, chars, flush: window.Eof);
            pending.Append(chars, 0, count);
            chunkStart = window.Start + window.Filled;
            while (pending.Length >= options.MaxCharacters)
            {
                var text = pending.ToString(0, options.MaxCharacters);
                var split = text.LastIndexOf('\n');
                var length = split >= options.TargetCharacters / 2 ? split + 1 : text.Length;
                if (char.IsHighSurrogate(text[length - 1])) length--;
                EmitPiece(pending.ToString(0, length));
                pending.Remove(0, length);
            }
            if (window.Eof) break;
            window.Refill(chunkStart, cancellationToken);
            lines.Position = chunkStart;
        }
        if (pending.Length > 0) EmitPiece(pending.ToString());

        void EmitPiece(string piece)
        {
            var breaks = piece.AsSpan().Count('\n');
            var endLine = line + breaks - (piece.EndsWith('\n') ? 1 : 0);
            onChunk(new ExtractedChunk(line, Math.Max(line, endLine), piece, first ? heading : null));
            first = false;
            result.ChunkCount++;
            line += breaks;
            lastLine = line;
        }
    }

    private static string FirstSentence(string message)
    {
        var end = message.IndexOf(". ", StringComparison.Ordinal);
        return end > 0 ? message[..(end + 1)] : message;
    }
}
