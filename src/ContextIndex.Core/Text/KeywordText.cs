// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text;

namespace ContextIndex.Core.Text;

/// <summary>
/// The normalization of keyword-search text, applied alike to the text a chunk is indexed with and to the words of a query, so that
/// every store's full-text index (SQLite FTS5, PostgreSQL) matches Arabic words with and without their optional marks. FTS5's
/// <c>unicode61</c> tokenizer (and the PostgreSQL store's copy of it) removes only Latin diacritics and splits a word at every other
/// combining mark: <c>كَتَبَ</c> became the single letters ك, ت and ب, and the tatweel stayed inside the word (<c>كتـــب</c>).
/// <para><b>Removed:</b> the combining marks of the Arabic blocks (harakat, tanween, shadda, sukun, the superscript alef, the Quranic
/// annotation signs) and the tatweel. A hamza or madda written as a combining mark (U+0653 to U+0655) is joined to the letter before it
/// where Unicode has that letter (ا with ◌ٔ is أ), so decomposed text equals the usual precomposed text; otherwise it is removed.</para>
/// <para><b>Kept:</b> every letter, also the forms that distinguish words (أ إ آ ٱ ا, ى ي, ة ه), and the marks of every other script
/// (Latin diacritics are FTS5's to remove; Hebrew, Indic and Thai marks are unchanged).</para>
/// </summary>
public static class KeywordText
{
    /// <summary><paramref name="text"/> without Arabic marks and tatweel (the same instance when it has none).</summary>
    public static string Normalize(string text)
    {
        var i = 0;
        while (i < text.Length && !IsArabicMark(text[i])) i++;
        if (i == text.Length) return text;
        var result = new StringBuilder(text.Length).Append(text, 0, i);
        for (; i < text.Length; i++)
        {
            var c = text[i];
            if (!IsArabicMark(c))
            {
                result.Append(c);
                continue;
            }
            // Hamza above or below, madda: part of the letter (أ إ آ ؤ ئ ۀ ۂ ۓ) when written decomposed.
            if (c is >= 'ٓ' and <= 'ٕ' && result.Length > 0 && new string([result[^1], c]).Normalize(NormalizationForm.FormC) is { Length: 1 } letter)
                result[^1] = letter[0];
        }
        return result.ToString();
    }

    /// <summary>Tatweel, or a nonspacing mark of the Arabic blocks (Arabic, Supplement, Extended-A and -B; not Syriac or Thaana).</summary>
    private static bool IsArabicMark(char c) =>
        c == 'ـ' || (c is (>= 'ؐ' and <= 'ۿ') or (>= 'ݐ' and <= 'ݿ') or (>= 'ࡰ' and <= 'ࣿ')
            && CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark);
}
