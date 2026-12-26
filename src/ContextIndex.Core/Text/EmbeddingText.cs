// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using System.Text;

namespace ContextIndex.Core.Text;

/// <summary>
/// Composes the text that is embedded for a chunk and its content hash. Vectors are cached by
/// (model, hash), so unchanged chunks are never re-embedded — even after edits elsewhere in the file.
/// </summary>
public static class EmbeddingText
{
    public const int MaxCharacters = 4000;

    public static string Compose(string documentTitle, string? headingPath, string chunkText)
    {
        var sb = new StringBuilder(Math.Min(MaxCharacters, documentTitle.Length + (headingPath?.Length ?? 0) + chunkText.Length + 8));
        sb.Append(documentTitle.Trim());
        if (!string.IsNullOrWhiteSpace(headingPath) && !string.Equals(headingPath.Trim(), documentTitle.Trim(), StringComparison.Ordinal))
            sb.Append(" > ").Append(headingPath.Trim());
        sb.Append('\n').Append(chunkText);
        return sb.Length > MaxCharacters ? sb.ToString(0, MaxCharacters) : sb.ToString();
    }

    /// <summary>
    /// The title and heading line of a composed input, with its line break (null when the input is not a composed one, or was cut at
    /// <see cref="MaxCharacters"/>, so that the chunk text in it is incomplete).
    /// </summary>
    public static string? HeaderOf(string composed)
    {
        if (composed.Length >= MaxCharacters) return null;
        var end = composed.IndexOf('\n', StringComparison.Ordinal);
        return end < 0 ? null : composed[..(end + 1)];
    }

    /// <summary>
    /// Rough token count of an embedding input (about four characters per token, at least one): the chunks' stored token estimate,
    /// and the embedding token count when a server returns no usage.
    /// </summary>
    public static int EstimateTokens(string text) => Math.Max(1, text.Length / 4);

    public static string Hash(string text) => Sha256Hex(text);

    public static string Sha256Hex(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
