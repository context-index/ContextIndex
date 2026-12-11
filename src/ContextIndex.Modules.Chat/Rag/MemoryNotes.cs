// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.Modules.Chat.Rag;

/// <summary>
/// Memory notes: user-controlled Markdown documents (per conversation, optionally per user). Nothing is stored silently: an explicit
/// "remember that ..." in a question only creates a <em>proposal</em> that the user accepts or dismisses; every saved text is redacted
/// (secret-like values are replaced) and limited in size. For the prompt, notes are shortened to the memory budget.
/// </summary>
public static partial class MemoryNotes
{
    public const int MaxProposalLength = 1000;

    /// <summary>The note of an explicit "remember ..." request (English and German), redacted; null when the question is no such request.</summary>
    public static string? DetectProposal(string question)
    {
        var match = RememberRequest().Match(question.Trim());
        if (!match.Success) return null;
        var text = match.Groups["text"].Value.Trim().TrimEnd('.', '!').Trim();
        if (text.Length < 3) return null;
        if (text.Length > MaxProposalLength) text = text[..MaxProposalLength].TrimEnd() + "…";
        try { text = SecretRedactor.Redact(text, out _); }
        catch (RegexMatchTimeoutException) { return null; }
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    /// <summary>Normalizes and redacts a memory document before it is saved.</summary>
    public static string Sanitize(string? memory, out bool redacted)
    {
        redacted = false;
        if (string.IsNullOrWhiteSpace(memory)) return "";
        var text = new string(memory.Replace("\r\n", "\n", StringComparison.Ordinal).Where(c => c is '\n' or '\t' || !char.IsControl(c)).ToArray()).Trim();
        try { return SecretRedactor.Redact(text, out redacted); }
        catch (RegexMatchTimeoutException)
        {
            // Never keep text that could not be checked.
            redacted = true;
            return "";
        }
    }

    /// <summary>Appends a note as a Markdown list item.</summary>
    public static string Append(string? memory, string note)
    {
        var line = "- " + note.Replace("\n", " ", StringComparison.Ordinal).Trim();
        return string.IsNullOrWhiteSpace(memory) ? line : memory.TrimEnd() + "\n" + line;
    }

    /// <summary>The notes for the prompt within <paramref name="budget"/> tokens (the conversation memory first).</summary>
    public static List<ChatMemorySource> ForPrompt(string? conversationMemory, string? userMemory, int budget, Func<string, int>? countTokens = null)
    {
        var count = countTokens ?? TokenEstimator.Estimate;
        var result = new List<ChatMemorySource>();
        var remaining = budget;
        foreach (var (id, scope, text) in new[] { ("M1", ChatMemoryScopes.Conversation, conversationMemory), ("M2", ChatMemoryScopes.User, userMemory) })
        {
            if (string.IsNullOrWhiteSpace(text) || remaining < 32) continue;
            var value = text.Trim();
            var truncated = false;
            if (count(value) > remaining)
            {
                // Keep the most recent notes (the end of the document).
                var length = Math.Min(value.Length, remaining * 3);
                while (length > 0 && count("…\n" + value[^length..]) > remaining) length = length * 3 / 4;
                value = "…\n" + value[^length..];
                truncated = true;
            }
            var tokens = count(value);
            remaining -= tokens;
            result.Add(new ChatMemorySource { Id = id, Scope = scope, Text = value, EstimatedTokens = tokens, Truncated = truncated });
        }
        return result;
    }

    [GeneratedRegex(@"^(?:please\s+|bitte\s+)?(?:remember(?:\s+that)?|note\s+that|merke?\s+dir(?:\s*,)?(?:\s+dass)?|merken)\s*[:,]?\s+(?<text>[\s\S]+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 250)]
    private static partial Regex RememberRequest();
}
