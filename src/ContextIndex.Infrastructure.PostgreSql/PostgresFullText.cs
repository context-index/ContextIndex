// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using ContextIndex.Infrastructure.Persistence;

namespace ContextIndex.Infrastructure.PostgreSql;

/// <summary>
/// Full-text tokenization of the PostgreSQL knowledge store, equivalent to the SQLite store's FTS5 tokenizer
/// (<c>unicode61 remove_diacritics 2</c>): a token is a run of letters, digits, private-use or unassigned characters (Unicode
/// categories L*, N*, Co, Cn); everything else separates tokens, so <c>System.Text.Json</c>, <c>src/Foo/Bar.cs</c>,
/// <c>customer_id</c>, <c>user@mail.com</c>, <c>v1.2.3</c> and <c>List&lt;string&gt;</c> are split into their words like
/// in SQLite. Tokens are case-folded and Latin letters lose their diacritics (<c>Müller</c> → <c>muller</c>, <c>Café</c> →
/// <c>cafe</c>); the combining diacritics FTS5 removes are dropped inside a token.
/// <para>The tokens are computed here, not by PostgreSQL's text-search parser: <c>to_tsvector('simple', …)</c> keeps dotted
/// names, paths, URLs, e-mail addresses and version numbers as single lexemes, drops <c>&lt;string&gt;</c> as an HTML tag, does
/// not remove diacritics without the <c>unaccent</c> extension, and lower-cases non-ASCII letters only when the database's
/// LC_CTYPE is not <c>C</c>. The store writes the lexemes with their positions as a <c>tsvector</c> literal and queries with
/// <c>tsquery</c> literals, so neither the parser nor the database locale is involved.</para>
/// </summary>
internal static class PostgresFullText
{
    /// <summary>Longest lexeme PostgreSQL accepts in a tsvector (bytes, UTF-8): longer tokens are skipped like <c>to_tsvector</c> does.</summary>
    internal const int MaxLexemeBytes = 2046;
    /// <summary>Highest tsvector position (later tokens share it).</summary>
    internal const int MaxPosition = 16383;
    /// <summary>Positions kept per lexeme (PostgreSQL's limit).</summary>
    internal const int MaxPositionsPerLexeme = 256;
    /// <summary>Upper bound of the lexeme text of one tsvector (PostgreSQL rejects 1 MB); further new lexemes are skipped.</summary>
    internal const int MaxVectorLexemeBytes = 1_000_000;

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
    internal static bool IsRemovedMark(int codePoint) => codePoint is (>= 0x300 and <= 0x304) or (>= 0x306 and <= 0x30C) or 0x30F or 0x311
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
    internal static List<string> Tokenize(string text)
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

    /// <summary>
    /// The <c>tsvector</c> literal of a chunk's search text (every lexeme with its token positions, 1-based) and its token count
    /// (BM25's document length, as FTS5 counts it).
    /// </summary>
    internal static (string Vector, int Tokens) BuildVector(string searchText)
    {
        var tokens = Tokenize(searchText);
        var positions = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var bytes = 0;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (!positions.TryGetValue(token, out var list))
            {
                var size = Encoding.UTF8.GetByteCount(token);
                if (size > MaxLexemeBytes || bytes + size > MaxVectorLexemeBytes) continue;
                bytes += size;
                positions[token] = list = [];
            }
            var position = Math.Min(i + 1, MaxPosition);
            if (list.Count < MaxPositionsPerLexeme && (list.Count == 0 || list[^1] != position)) list.Add(position);
        }
        var vector = new StringBuilder(bytes + positions.Count * 8);
        foreach (var (lexeme, list) in positions)
        {
            if (vector.Length > 0) vector.Append(' ');
            vector.Append('\'').Append(lexeme).Append("':");
            for (var p = 0; p < list.Count; p++)
            {
                if (p > 0) vector.Append(',');
                vector.Append(list[p].ToString(CultureInfo.InvariantCulture));
            }
        }
        return (vector.ToString(), tokens.Count);
    }

    /// <summary>
    /// The query terms of <see cref="KnowledgeRows.QueryTerms"/> (the SQLite store's terms) as <c>tsquery</c> operands, one per term
    /// that has tokens: a single lexeme, or the term's tokens as a phrase (<c>customer_id</c> → <c>'customer' &lt;-&gt; 'id'</c>), the
    /// last one prefix-matched when the term has four or more characters — FTS5's <c>"term"*</c>.
    /// </summary>
    internal static List<string> BuildQueryTerms(string query)
    {
        var operands = new List<string>();
        foreach (var term in KnowledgeRows.QueryTerms(query))
        {
            var tokens = Tokenize(term).Where(t => Encoding.UTF8.GetByteCount(t) <= MaxLexemeBytes).ToList();
            if (tokens.Count == 0) continue;
            // Terms that fold to the same tokens ("müller muller") stay separate operands: FTS5 sums BM25 over all phrases as well.
            operands.Add(string.Join(" <-> ", tokens.Select(t => "'" + t + "'")) + (term.Length >= 4 ? ":*" : ""));
        }
        return operands;
    }
}
