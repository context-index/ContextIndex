// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Chat.Rag;

/// <summary>What the pipeline knows about a question before retrieval.</summary>
public sealed record QuestionAnalysis(string Language, string RetrievalQuery, IReadOnlyList<string> Identifiers);

/// <summary>
/// Light-weight question analysis: language (<see cref="ReplyLanguage.Detect"/>; "other" when it is not clearly identifiable),
/// a retrieval query without question words, and identifiers (CamelCase, snake_case, dotted names, file names) for the relationship
/// expansion.
/// </summary>
public static partial class QuestionAnalyzer
{
    private static readonly HashSet<string> German = new(StringComparer.OrdinalIgnoreCase)
    {
        "der", "die", "das", "und", "ist", "sind", "nicht", "wie", "was", "welche", "welcher", "welches", "wo", "warum", "wieso", "ich", "für",
        "mit", "eine", "ein", "einen", "auf", "wird", "werden", "können", "kann", "gibt", "es", "im", "dem", "den", "des", "zu", "von", "bei",
        "wann", "wer", "wofür", "erkläre", "beschreibe", "zeige", "funktioniert", "passiert",
    };

    private static readonly HashSet<string> English = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "is", "are", "what", "how", "which", "where", "why", "and", "of", "to", "does", "do", "for", "with", "a", "an", "in", "on",
        "when", "who", "explain", "describe", "show", "work", "works", "happens", "can", "there", "this", "that",
    };

    public static QuestionAnalysis Analyze(string question)
    {
        var words = Word().Matches(question).Select(m => m.Value).ToList();
        // The language of the question when it is clearly identifiable (any language, ReplyLanguage); "other" when it is not.
        var language = ReplyLanguage.Detect(question) ?? "other";

        var kept = words.Where(w => !German.Contains(w) && !English.Contains(w)).ToList();
        var retrieval = kept.Count >= 1 ? string.Join(' ', kept) : question;
        if (retrieval.Length > 1000) retrieval = retrieval[..1000];

        var identifiers = Identifier().Matches(question).Select(m => m.Value.Trim('.', ',', ':', ';', '?', '!', '`', '\'', '"'))
            .Where(v => v.Length >= 3 && (HasInnerUpper(v) || v.Contains('_') || v.Contains('.')))
            .Distinct(StringComparer.Ordinal).Take(5).ToList();
        return new QuestionAnalysis(language, retrieval, identifiers);
    }

    private static bool HasInnerUpper(string value) => value.Skip(1).Any(char.IsUpper) && value.Any(char.IsLower);

    [GeneratedRegex(@"[\p{L}\p{N}_]+", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    [GeneratedRegex(@"`?[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*`?", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();
}
