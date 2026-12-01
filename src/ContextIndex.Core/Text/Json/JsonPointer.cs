// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ContextIndex.Core.Text.Json;

/// <summary>JSON Pointer (RFC 6901): <c>/cases/12/result</c>; "" is the whole document, <c>~0</c> is '~' and <c>~1</c> is '/'.</summary>
public static class JsonPointer
{
    public static string Escape(string token) =>
        token.Contains('~', StringComparison.Ordinal) || token.Contains('/', StringComparison.Ordinal)
            ? token.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal)
            : token;

    public static string Append(string pointer, string token) => pointer + "/" + Escape(token);

    public static string Append(string pointer, int index) => pointer + "/" + index.ToString(CultureInfo.InvariantCulture);

    /// <summary>The reference tokens of a pointer; throws <see cref="FormatException"/> for a pointer that is not "" and does not start with '/'.</summary>
    public static IReadOnlyList<string> Parse(string pointer)
    {
        ArgumentNullException.ThrowIfNull(pointer);
        if (pointer.Length == 0) return [];
        // A URI fragment form ("#/a/b") is accepted as well.
        if (pointer.StartsWith("#", StringComparison.Ordinal)) pointer = Uri.UnescapeDataString(pointer[1..]);
        if (pointer.Length == 0) return [];
        if (pointer[0] != '/') throw new FormatException("A JSON Pointer is empty or starts with '/', e.g. /cases/12/result.");
        return pointer[1..].Split('/').Select(t => t.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal)).ToList();
    }

    /// <summary>Normalized form of a pointer (parsed and escaped again).</summary>
    public static string Normalize(string pointer) => string.Concat(Parse(pointer).Select(t => "/" + Escape(t)));
}

/// <summary>Kinds of JSON values (the <c>type</c> of a JSON value entity).</summary>
public static class JsonValueKinds
{
    public const string Object = "object";
    public const string Array = "array";
    public const string String = "string";
    public const string Number = "number";
    public const string Boolean = "boolean";
    public const string Null = "null";

    public static string Of(JsonTokenType token) => token switch
    {
        JsonTokenType.StartObject or JsonTokenType.EndObject => Object,
        JsonTokenType.StartArray or JsonTokenType.EndArray => Array,
        JsonTokenType.String => String,
        JsonTokenType.Number => Number,
        JsonTokenType.True or JsonTokenType.False => Boolean,
        _ => Null,
    };
}

/// <summary>
/// The value hash of a JSON value: SHA-256 over its token stream (token types, property names and raw scalar values), so it ignores
/// formatting (indentation, line breaks) and identifies equal values across files. Shown as its first 16 hex digits.
/// </summary>
internal sealed class JsonValueHasher : IDisposable
{
    private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly byte[] pending = new byte[8192];
    private int length;

    public void Add(JsonTokenType type, ReadOnlySpan<byte> raw)
    {
        if (length + raw.Length + 5 > pending.Length) Flush();
        if (raw.Length + 5 > pending.Length)
        {
            hash.AppendData([(byte)type]);
            hash.AppendData(raw);
            return;
        }
        pending[length++] = (byte)type;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(pending.AsSpan(length), raw.Length);
        length += 4;
        raw.CopyTo(pending.AsSpan(length));
        length += raw.Length;
    }

    private void Flush()
    {
        if (length == 0) return;
        hash.AppendData(pending.AsSpan(0, length));
        length = 0;
    }

    public string Finish()
    {
        Flush();
        return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
    }

    public void Dispose() => hash.Dispose();
}

/// <summary>A JSON value of a document (<see cref="JsonStructureChunker"/>): what a JSON value entity records.</summary>
/// <param name="Pointer">JSON Pointer of the value.</param>
/// <param name="Kind">object, array, string, number, boolean or null.</param>
/// <param name="Depth">1 for the members or elements of the root value.</param>
/// <param name="ChildCount">Members or elements (containers), 0 for scalars.</param>
/// <param name="Hash">Value hash (<see cref="JsonValueHasher"/>, 16 hex digits).</param>
/// <param name="Preview">The first characters of a scalar value.</param>
public sealed record JsonNodeInfo(string Pointer, string Kind, int Depth, int StartLine, int EndLine, long SizeBytes, int ChildCount, string Hash, string? Preview);

/// <summary>A JSON value read by pointer (<see cref="JsonPointerReader"/>).</summary>
public sealed record JsonPointerValue
{
    public required string Pointer { get; init; }
    public bool Found { get; init; }
    public string? Kind { get; init; }
    public int? StartLine { get; init; }
    public int? EndLine { get; init; }
    /// <summary>The value's JSON text exactly as in the file (cut at the character limit, see <see cref="Truncated"/>).</summary>
    public string? Json { get; init; }
    public bool Truncated { get; init; }
    public long SizeBytes { get; init; }
    /// <summary>Members or elements of a container.</summary>
    public int? ChildCount { get; init; }
    /// <summary>Pointers of the first members or elements (to drill down without reading the whole value).</summary>
    public IReadOnlyList<string> Children { get; init; } = [];
    public bool ChildrenTruncated { get; init; }
    public string? Hash { get; init; }
    /// <summary>Why nothing was found: the pointer does not exist, or the JSON is invalid before the value (with the line).</summary>
    public string? Error { get; init; }
}

/// <summary>A pull buffer over a stream of UTF-8 JSON: keeps the bytes from a retained position, grows for a single large token.</summary>
internal sealed class JsonByteWindow(Stream stream, int initialSize, long maxBytes)
{
    public byte[] Buffer = new byte[initialSize];
    /// <summary>Absolute offset of <see cref="Buffer"/>[0].</summary>
    public long Start;
    public int Filled;
    public bool Eof;
    /// <summary>Bytes read from the stream so far (after a skipped byte order mark).</summary>
    public long TotalRead;
    private bool bomChecked;
    public Action<ReadOnlySpan<byte>>? OnRead;

    /// <summary>Drops the bytes before <paramref name="keepFrom"/> (absolute) and reads more; false at the end of the stream.</summary>
    public bool Refill(long keepFrom, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var drop = (int)(keepFrom - Start);
        if (drop > 0)
        {
            System.Buffer.BlockCopy(Buffer, drop, Buffer, 0, Filled - drop);
            Filled -= drop;
            Start = keepFrom;
        }
        if (Filled == Buffer.Length)
        {
            if (Buffer.Length * 2L > maxBytes) throw new JsonTokenTooLargeException();
            Array.Resize(ref Buffer, Buffer.Length * 2);
        }
        var read = stream.Read(Buffer, Filled, Buffer.Length - Filled);
        if (read == 0)
        {
            Eof = true;
            return false;
        }
        if (!bomChecked)
        {
            bomChecked = true;
            if (Filled == 0 && read >= 3 && Buffer[0] == 0xEF && Buffer[1] == 0xBB && Buffer[2] == 0xBF)
            {
                System.Buffer.BlockCopy(Buffer, 3, Buffer, 0, read - 3);
                read -= 3;
            }
        }
        OnRead?.Invoke(Buffer.AsSpan(Filled, read));
        Filled += read;
        TotalRead += read;
        return true;
    }

    public ReadOnlySpan<byte> Slice(long from, long to) => Buffer.AsSpan((int)(from - Start), (int)(to - from));
}

/// <summary>A single JSON token larger than the analyzer's window (64 MB by default).</summary>
public sealed class JsonTokenTooLargeException() : Exception("A single JSON value is larger than the structure analyzer's limit.");

/// <summary>Reads one value of a JSON document by JSON Pointer from a stream, without loading the document (read-only).</summary>
public static class JsonPointerReader
{
    private static readonly JsonReaderOptions ReaderOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 512 };

    public static JsonPointerValue Read(Stream utf8, string pointer, int maxCharacters, int maxChildren, CancellationToken cancellationToken)
    {
        var tokens = JsonPointer.Parse(pointer);
        var normalized = string.Concat(tokens.Select(t => "/" + JsonPointer.Escape(t)));
        var window = new JsonByteWindow(utf8, 1 << 16, 256L * 1024 * 1024);
        var state = new JsonReaderState(ReaderOptions);
        var readerStart = 0L;
        var lines = new LineCounter();
        // Path matching: for each open container its depth and whether it is still on the pointer's path.
        var stack = new List<(bool Array, int NextIndex, string? Key, bool OnPath)>();
        var matched = 0; // tokens of the pointer matched by the open containers on the path
        long valueStart = -1;
        var valueDepth = -1;
        string? kind = null;
        int startLine = 0, childCount = 0;
        var children = new List<string>();
        var childrenTruncated = false;
        var capture = new MemoryStream();
        var captureLimit = Math.Max(1, maxCharacters) * 4L;
        long captured = -1; // absolute offset up to which bytes were copied into the capture
        using var hasher = new JsonValueHasher();
        try
        {
            while (true)
            {
                var keep = Math.Min(readerStart, lines.Position);
                if (valueStart >= 0 && captured >= 0 && captured < valueStart + captureLimit) keep = Math.Min(keep, captured);
                window.Refill(keep, cancellationToken);
                var reader = new Utf8JsonReader(window.Buffer.AsSpan((int)(readerStart - window.Start), window.Filled - (int)(readerStart - window.Start)), window.Eof, state);
                var baseOffset = readerStart;
                while (reader.Read())
                {
                    var tokenStart = baseOffset + reader.TokenStartIndex;
                    var tokenEnd = baseOffset + reader.BytesConsumed;
                    var type = reader.TokenType;
                    if (valueStart >= 0)
                    {
                        // Inside the value: hash, count children, find its end.
                        hasher.Add(type, reader.ValueSpan);
                        var depthNow = stack.Count;
                        if (depthNow == valueDepth + 1 && type != JsonTokenType.EndArray && type != JsonTokenType.EndObject)
                        {
                            var top = stack[^1];
                            if (type == JsonTokenType.PropertyName)
                            {
                                childCount++;
                                if (children.Count < maxChildren) children.Add(JsonPointer.Append(normalized, reader.GetString() ?? ""));
                                else childrenTruncated = true;
                            }
                            else if (top.Array)
                            {
                                childCount++;
                                if (children.Count < maxChildren) children.Add(JsonPointer.Append(normalized, childCount - 1));
                                else childrenTruncated = true;
                            }
                        }
                        if (type is JsonTokenType.StartObject or JsonTokenType.StartArray) stack.Add((type == JsonTokenType.StartArray, 0, null, false));
                        else if (type is JsonTokenType.EndObject or JsonTokenType.EndArray)
                        {
                            stack.RemoveAt(stack.Count - 1);
                            if (stack.Count == valueDepth) return Finish(tokenEnd);
                        }
                        else if (type != JsonTokenType.PropertyName && stack.Count == valueDepth) return Finish(tokenEnd);
                        continue;
                    }
                    if (type == JsonTokenType.PropertyName)
                    {
                        var top = stack[^1];
                        stack[^1] = top with { Key = reader.GetString() };
                        continue;
                    }
                    if (type is JsonTokenType.EndObject or JsonTokenType.EndArray)
                    {
                        var closed = stack[^1];
                        stack.RemoveAt(stack.Count - 1);
                        if (closed.OnPath) return NotFound(pointer, normalized, null); // the container on the path ended without the next token
                        continue;
                    }
                    // A value starts: is it the next value on the pointer's path?
                    var onPath = stack.Count == 0 ? matched == 0 : stack[^1].OnPath && Matches(stack[^1], tokens[matched]);
                    if (stack.Count > 0)
                    {
                        var parent = stack[^1];
                        if (parent.Array) stack[^1] = parent with { NextIndex = parent.NextIndex + 1 };
                    }
                    if (onPath && stack.Count > 0) matched++;
                    if (onPath && matched == tokens.Count)
                    {
                        valueStart = tokenStart;
                        valueDepth = stack.Count;
                        kind = JsonValueKinds.Of(type);
                        startLine = lines.LineAt(window, tokenStart);
                        captured = tokenStart;
                        hasher.Add(type, reader.ValueSpan);
                        if (type is JsonTokenType.StartObject or JsonTokenType.StartArray)
                        {
                            stack.Add((type == JsonTokenType.StartArray, 0, null, false));
                            continue;
                        }
                        return Finish(tokenEnd);
                    }
                    if (type is JsonTokenType.StartObject or JsonTokenType.StartArray) stack.Add((type == JsonTokenType.StartArray, 0, null, onPath));
                    else if (onPath && stack.Count == 0) return NotFound(pointer, normalized, null); // the root is a scalar
                }
                state = reader.CurrentState;
                var consumed = baseOffset + reader.BytesConsumed;
                if (valueStart >= 0 && captured >= 0) CopyCapture(consumed);
                lines.LineAt(window, consumed);
                readerStart = consumed;
                if (window.Eof) break;
            }
        }
        catch (JsonException ex)
        {
            return NotFound(pointer, normalized, $"The JSON is invalid at line {(ex.LineNumber ?? 0) + 1}: {ex.Message}");
        }
        catch (JsonTokenTooLargeException ex)
        {
            return NotFound(pointer, normalized, ex.Message);
        }
        return NotFound(pointer, normalized, null);

        JsonPointerValue Finish(long end)
        {
            CopyCapture(end);
            var bytes = capture.ToArray();
            var text = Encoding.UTF8.GetString(bytes);
            var truncated = end - valueStart > bytes.Length || text.Length > maxCharacters;
            if (text.Length > maxCharacters) text = text[..maxCharacters];
            if (text.Length > 0 && char.IsHighSurrogate(text[^1])) text = text[..^1];
            return new JsonPointerValue
            {
                Pointer = normalized, Found = true, Kind = kind, StartLine = startLine, EndLine = lines.LineAt(window, Math.Max(valueStart, end - 1)),
                Json = text, Truncated = truncated, SizeBytes = end - valueStart,
                ChildCount = kind is JsonValueKinds.Object or JsonValueKinds.Array ? childCount : null,
                Children = children, ChildrenTruncated = childrenTruncated, Hash = hasher.Finish(),
            };
        }

        void CopyCapture(long upTo)
        {
            var limit = valueStart + captureLimit;
            var to = Math.Min(upTo, limit);
            if (captured < 0 || to <= captured) return;
            capture.Write(window.Slice(captured, to));
            captured = to;
        }

        static bool Matches((bool Array, int NextIndex, string? Key, bool OnPath) parent, string token) =>
            parent.Array ? int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index == parent.NextIndex : parent.Key == token;
    }

    private static JsonPointerValue NotFound(string pointer, string normalized, string? error) => new()
    {
        Pointer = normalized.Length == 0 && pointer.Length > 0 ? pointer : normalized, Found = false,
        Error = error ?? $"The JSON Pointer '{normalized}' does not exist in this document.",
    };
}

/// <summary>Line numbers (1-based, by '\n') of increasing absolute byte offsets of a <see cref="JsonByteWindow"/>.</summary>
internal sealed class LineCounter
{
    /// <summary>Absolute offset up to which line breaks are counted (the window keeps its bytes from here on).</summary>
    public long Position;
    private int line = 1;

    public int LineAt(JsonByteWindow window, long offset)
    {
        if (offset > Position)
        {
            var span = window.Slice(Position, Math.Min(offset, window.Start + window.Filled));
            line += System.MemoryExtensions.Count(span, (byte)'\n');
            Position = window.Start + window.Filled < offset ? window.Start + window.Filled : offset;
        }
        return line;
    }
}
