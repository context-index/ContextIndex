// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;

namespace ContextIndex.Modules.Reports;

/// <summary>Font run of a text in visual order: which embedded font family draws it.</summary>
internal readonly record struct TextRun(string Text, bool Arabic);

/// <summary>
/// Prepares user text (project names and other values) for PDFsharp, which neither shapes Arabic letters nor reorders
/// right-to-left text: Arabic letters are replaced by their contextual presentation forms (including the lam-alef
/// ligatures), the text is put into visual order with a simplified bidirectional algorithm (right-to-left runs reversed,
/// numbers and Latin/Greek words kept left-to-right) and split into runs for the Latin/Greek and the Arabic font.
/// </summary>
internal static class ReportText
{
    private enum Joining { None, Right, Dual, Transparent }

    // Isolated, final, initial, medial presentation forms (0 = the form does not exist: right-joining letters).
    private static readonly Dictionary<char, (char Isolated, char Final, char Initial, char Medial)> Forms = new()
    {
        ['ء'] = ('ﺀ', '\0', '\0', '\0'),
        ['آ'] = ('ﺁ', 'ﺂ', '\0', '\0'),
        ['أ'] = ('ﺃ', 'ﺄ', '\0', '\0'),
        ['ؤ'] = ('ﺅ', 'ﺆ', '\0', '\0'),
        ['إ'] = ('ﺇ', 'ﺈ', '\0', '\0'),
        ['ئ'] = ('ﺉ', 'ﺊ', 'ﺋ', 'ﺌ'),
        ['ا'] = ('ﺍ', 'ﺎ', '\0', '\0'),
        ['ب'] = ('ﺏ', 'ﺐ', 'ﺑ', 'ﺒ'),
        ['ة'] = ('ﺓ', 'ﺔ', '\0', '\0'),
        ['ت'] = ('ﺕ', 'ﺖ', 'ﺗ', 'ﺘ'),
        ['ث'] = ('ﺙ', 'ﺚ', 'ﺛ', 'ﺜ'),
        ['ج'] = ('ﺝ', 'ﺞ', 'ﺟ', 'ﺠ'),
        ['ح'] = ('ﺡ', 'ﺢ', 'ﺣ', 'ﺤ'),
        ['خ'] = ('ﺥ', 'ﺦ', 'ﺧ', 'ﺨ'),
        ['د'] = ('ﺩ', 'ﺪ', '\0', '\0'),
        ['ذ'] = ('ﺫ', 'ﺬ', '\0', '\0'),
        ['ر'] = ('ﺭ', 'ﺮ', '\0', '\0'),
        ['ز'] = ('ﺯ', 'ﺰ', '\0', '\0'),
        ['س'] = ('ﺱ', 'ﺲ', 'ﺳ', 'ﺴ'),
        ['ش'] = ('ﺵ', 'ﺶ', 'ﺷ', 'ﺸ'),
        ['ص'] = ('ﺹ', 'ﺺ', 'ﺻ', 'ﺼ'),
        ['ض'] = ('ﺽ', 'ﺾ', 'ﺿ', 'ﻀ'),
        ['ط'] = ('ﻁ', 'ﻂ', 'ﻃ', 'ﻄ'),
        ['ظ'] = ('ﻅ', 'ﻆ', 'ﻇ', 'ﻈ'),
        ['ع'] = ('ﻉ', 'ﻊ', 'ﻋ', 'ﻌ'),
        ['غ'] = ('ﻍ', 'ﻎ', 'ﻏ', 'ﻐ'),
        ['ـ'] = ('ـ', 'ـ', 'ـ', 'ـ'),
        ['ف'] = ('ﻑ', 'ﻒ', 'ﻓ', 'ﻔ'),
        ['ق'] = ('ﻕ', 'ﻖ', 'ﻗ', 'ﻘ'),
        ['ك'] = ('ﻙ', 'ﻚ', 'ﻛ', 'ﻜ'),
        ['ل'] = ('ﻝ', 'ﻞ', 'ﻟ', 'ﻠ'),
        ['م'] = ('ﻡ', 'ﻢ', 'ﻣ', 'ﻤ'),
        ['ن'] = ('ﻥ', 'ﻦ', 'ﻧ', 'ﻨ'),
        ['ه'] = ('ﻩ', 'ﻪ', 'ﻫ', 'ﻬ'),
        ['و'] = ('ﻭ', 'ﻮ', '\0', '\0'),
        ['ى'] = ('ﻯ', 'ﻰ', '\0', '\0'),
        ['ي'] = ('ﻱ', 'ﻲ', 'ﻳ', 'ﻴ'),
        ['پ'] = ('ﭖ', 'ﭗ', 'ﭘ', 'ﭙ'),
        ['چ'] = ('ﭺ', 'ﭻ', 'ﭼ', 'ﭽ'),
        ['ژ'] = ('ﮊ', 'ﮋ', '\0', '\0'),
        ['ک'] = ('ﮎ', 'ﮏ', 'ﮐ', 'ﮑ'),
        ['گ'] = ('ﮒ', 'ﮓ', 'ﮔ', 'ﮕ'),
        ['ی'] = ('ﯼ', 'ﯽ', 'ﯾ', 'ﯿ'),
    };

    // Lam + alef variants: (isolated, final) ligature.
    private static readonly Dictionary<char, (char Isolated, char Final)> LamAlef = new()
    {
        ['آ'] = ('ﻵ', 'ﻶ'),
        ['أ'] = ('ﻷ', 'ﻸ'),
        ['إ'] = ('ﻹ', 'ﻺ'),
        ['ا'] = ('ﻻ', 'ﻼ'),
    };

    private static readonly Dictionary<char, char> Mirrored = new()
    {
        ['('] = ')', [')'] = '(', ['['] = ']', [']'] = '[', ['{'] = '}', ['}'] = '{', ['<'] = '>', ['>'] = '<', ['«'] = '»', ['»'] = '«',
    };

    /// <summary>Arabic script (letters, marks, Arabic digits and punctuation, presentation forms).</summary>
    public static bool IsArabic(char c) => c is (>= '؀' and <= 'ۿ') or (>= 'ݐ' and <= 'ݿ') or (>= 'ﭐ' and <= '﷿')
        or (>= 'ﹰ' and <= '﻿');

    public static bool ContainsArabic(string? text) => text is not null && text.Any(IsArabic);

    /// <summary>The text in visual order, split into font runs. Text without Arabic is returned unchanged as one run.</summary>
    public static IReadOnlyList<TextRun> Runs(string? text)
    {
        if (string.IsNullOrEmpty(text)) return [];
        if (!ContainsArabic(text)) return [new TextRun(text, false)];
        var visual = Visual(Shape(text));
        var runs = new List<TextRun>();
        var current = new StringBuilder();
        bool? arabic = null;
        foreach (var c in visual)
        {
            // Spaces and neutral punctuation stay in the current run (fewer font switches).
            var isArabic = IsArabic(c) ? true : char.IsWhiteSpace(c) || char.IsPunctuation(c) ? arabic ?? false : false;
            if (arabic is { } open && open != isArabic)
            {
                runs.Add(new TextRun(current.ToString(), open));
                current.Clear();
            }
            arabic = isArabic;
            current.Append(c);
        }
        if (current.Length > 0) runs.Add(new TextRun(current.ToString(), arabic ?? false));
        return runs;
    }

    /// <summary>Replaces Arabic letters by their contextual presentation forms (logical order is kept).</summary>
    public static string Shape(string text)
    {
        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (!Forms.TryGetValue(c, out var forms))
            {
                result.Append(c);
                continue;
            }
            var joinsPrevious = Type(Previous(text, i)) == Joining.Dual;
            var nextIndex = NextIndex(text, i);
            var next = nextIndex < text.Length ? text[nextIndex] : '\0';
            if (c == 'ل' && LamAlef.TryGetValue(next, out var ligature))
            {
                result.Append(joinsPrevious ? ligature.Final : ligature.Isolated);
                // Keep marks between lam and alef, drop the alef (it is part of the ligature).
                result.Append(text, i + 1, nextIndex - i - 1);
                i = nextIndex;
                continue;
            }
            var joinsNext = Type(c) == Joining.Dual && Type(next) is Joining.Dual or Joining.Right;
            result.Append((joinsPrevious, joinsNext) switch
            {
                (true, true) => forms.Medial,
                (true, false) => forms.Final,
                (false, true) => forms.Initial,
                _ => forms.Isolated,
            });
        }
        return result.ToString();
    }

    /// <summary>
    /// Simplified bidirectional reordering of one line: the paragraph direction is the first strong character's;
    /// neutrals between runs of the same direction join them, other neutrals take the paragraph direction. Combining
    /// marks stay after their base letter.
    /// </summary>
    public static string Visual(string text)
    {
        var types = text.Select(c => IsRtl(c) ? 'R' : char.IsLetterOrDigit(c) ? 'L' : 'N').ToArray();
        var baseRtl = types.FirstOrDefault(t => t != 'N') == 'R';
        for (var i = 0; i < types.Length; i++)
        {
            if (types[i] != 'N') continue;
            var before = Strong(types, i, -1);
            var after = Strong(types, i, 1);
            types[i] = before == after && before != 'N' ? before : baseRtl ? 'R' : 'L';
        }
        var runs = new List<(bool Rtl, string Text)>();
        for (var start = 0; start < text.Length;)
        {
            var end = start;
            while (end < text.Length && types[end] == types[start]) end++;
            runs.Add((types[start] == 'R', text[start..end]));
            start = end;
        }
        if (baseRtl) runs.Reverse();
        var result = new StringBuilder(text.Length);
        foreach (var (rtl, run) in runs) result.Append(rtl ? Reverse(run) : run);
        return result.ToString();
    }

    private static string Reverse(string run)
    {
        // Reverse by clusters (a letter and its combining marks) and mirror brackets.
        var clusters = new List<string>();
        for (var i = 0; i < run.Length;)
        {
            var end = i + 1;
            while (end < run.Length && Type(run[end]) == Joining.Transparent) end++;
            var cluster = run[i..end];
            clusters.Add(Mirrored.TryGetValue(cluster[0], out var mirror) ? mirror + cluster[1..] : cluster);
            i = end;
        }
        clusters.Reverse();
        return string.Concat(clusters);
    }

    private static char Strong(char[] types, int index, int step)
    {
        for (var i = index + step; i >= 0 && i < types.Length; i += step)
            if (types[i] != 'N') return types[i];
        return 'N';
    }

    private static bool IsRtl(char c) => IsArabic(c) && !char.IsDigit(c) && c is not ('٠' or '١' or '٢' or '٣' or '٤' or '٥'
        or '٦' or '٧' or '٨' or '٩');

    private static char Previous(string text, int index)
    {
        for (var i = index - 1; i >= 0; i--)
            if (Type(text[i]) != Joining.Transparent) return text[i];
        return '\0';
    }

    private static int NextIndex(string text, int index)
    {
        var i = index + 1;
        while (i < text.Length && Type(text[i]) == Joining.Transparent) i++;
        return i;
    }

    private static Joining Type(char c)
    {
        if (c is (>= 'ً' and <= 'ٟ') or 'ٰ') return Joining.Transparent;
        if (!Forms.TryGetValue(c, out var forms)) return Joining.None;
        return forms.Initial != '\0' ? Joining.Dual : forms.Final != '\0' ? Joining.Right : Joining.None;
    }
}
