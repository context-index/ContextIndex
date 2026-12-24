// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>
/// The tokens of keyword search, equivalent to the SQLite store's FTS5 tokenizer (<c>unicode61 remove_diacritics 2</c>): a token is a run of
/// letters, digits, private-use or unassigned characters; everything else separates tokens. Tokens are case-folded, Latin letters lose their
/// diacritics. Used where FTS5 does not split the text itself: by the PostgreSQL store and by the search index of ContextIndex Engine.
/// </summary>
public static class KeywordTokenizer
{
    private const char Separator = '\0';
    private const char Removed = '\u0001';

    /// <summary>Case folds of FTS5 that differ from simple lower-casing.</summary>
    private static readonly Dictionary<char, char> SpecialFolds = new()
    {
        ['\u00B5'] = '\u03BC', ['\u017F'] = 's', ['\u1E9B'] = 's', ['\u0130'] = 'i', ['\u03C2'] = '\u03C3', ['\u03D0'] = '\u03B2',
        ['\u03D1'] = '\u03B8', ['\u03D5'] = '\u03C6', ['\u03D6'] = '\u03C0', ['\u03F0'] = '\u03BA', ['\u03F1'] = '\u03C1',
        ['\u03F5'] = '\u03B5', ['\u1FBE'] = '\u03B9',
    };

    /// <summary>Per BMP character: <see cref="Separator"/>, <see cref="Removed"/> (a diacritic dropped inside a token) or the folded character.</summary>
    /// <remarks>Declared after <see cref="SpecialFolds"/>: static fields are initialized in order.</remarks>
    private static readonly char[] Fold = BuildFoldTable();

    /// <summary>The combining diacritics FTS5 treats as part of a token and removes (it splits tokens at every other mark).</summary>
    public static bool IsRemovedMark(int codePoint) => codePoint is (>= 0x300 and <= 0x304) or (>= 0x306 and <= 0x30C) or 0x30F or 0x311
        or 0x31B or (>= 0x323 and <= 0x328) or 0x32D or 0x32E or 0x330 or 0x331;

    private static char[] BuildFoldTable()
    {
        var table = new char[0x10000];
        for (var cp = 0; cp < 0x10000; cp++)
        {
            if (cp is >= 0xD800 and <= 0xDFFF) continue;
            var ch = (char)cp;
            if (IsRemovedMark(cp)) { table[cp] = Removed; continue; }
            if (!IsTokenCategory(CharUnicodeInfo.GetUnicodeCategory(ch))) continue;
            table[cp] = FoldLetter(ch);
        }
        return table;
    }

    private static bool IsTokenCategory(UnicodeCategory category) => category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter
        or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber
        or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned;

    private static char FoldLetter(char ch)
    {
        if (SpecialFolds.TryGetValue(ch, out var special)) return special;
        var lower = char.ToLowerInvariant(ch);
        // FTS5 keeps these Latin letters with two diacritics as they are (lower-cased).
        if (ch is >= '\u01E0' and <= '\u01E3' or >= '\u01FC' and <= '\u01FF') return lower;
        if (lower < '\u00C0' || (lower >= '\u0250' && lower is < '\u1E00' or > '\u1EFF')) return lower;
        var decomposed = lower.ToString().Normalize(NormalizationForm.FormD);
        if (decomposed.Length < 2 || decomposed[0] >= '\u0250') return lower;
        for (var i = 1; i < decomposed.Length; i++)
            if (!IsRemovedMark(decomposed[i])) return lower;
        return decomposed[0];
    }

    /// <summary>The tokens of <paramref name="text"/> in order (FTS5 unicode61 with remove_diacritics 2).</summary>
    public static List<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        var token = new StringBuilder();
        var inToken = false;
        void Flush()
        {
            if (inToken && token.Length > 0) tokens.Add(token.ToString());
            token.Clear();
            inToken = false;
        }
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (!char.IsSurrogate(ch))
            {
                var folded = Fold[ch];
                if (folded == Separator) { Flush(); continue; }
                inToken = true;
                if (folded != Removed) token.Append(folded);
                continue;
            }
            if (char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                var rune = new Rune(ch, text[i + 1]);
                i++;
                if (IsTokenCategory(Rune.GetUnicodeCategory(rune)))
                {
                    inToken = true;
                    token.Append(Rune.ToLowerInvariant(rune).ToString());
                    continue;
                }
            }
            Flush();
        }
        Flush();
        return tokens;
    }
}
