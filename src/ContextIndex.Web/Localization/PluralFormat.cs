// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;

namespace ContextIndex.Web.Localization;

/// <summary>
/// CLDR plural categories (cardinal numbers) of the nine UI languages (docs/LOCALIZATION.md, "Counts and plurals").
/// </summary>
public static class PluralRules
{
    public const string Zero = "zero";
    public const string One = "one";
    public const string Two = "two";
    public const string Few = "few";
    public const string Many = "many";
    public const string Other = "other";

    /// <summary>
    /// The categories a language distinguishes; a plural message of that language gives a form for each of them. Arabic has six,
    /// the other UI languages two. The "many" form CLDR defines for millions in French, Spanish, Italian and Portuguese
    /// ("1 000 000 de projets") is not used: the UI never writes counts in words, and the "other" form reads correctly with digits.
    /// </summary>
    public static IReadOnlyList<string> Categories(string language) => Language(language) switch
    {
        "ar" => [Zero, One, Two, Few, Many, Other],
        _ => [One, Other],
    };

    /// <summary>The plural category of <paramref name="value"/> in <paramref name="language"/> (two-letter code or culture name).</summary>
    public static string Select(string language, decimal value)
    {
        var n = Math.Abs(value);
        var integer = decimal.Truncate(n);
        var isInteger = integer == n;
        switch (Language(language))
        {
            case "ar":
                if (!isInteger) return Other;
                var mod100 = integer % 100;
                return integer switch
                {
                    0 => Zero,
                    1 => One,
                    2 => Two,
                    _ when mod100 is >= 3 and <= 10 => Few,
                    _ when mod100 is >= 11 and <= 99 => Many,
                    _ => Other,
                };
            case "fr":
                // French: 0 and 1 (also 0.5 and 1.5) take the singular.
                return integer is 0 or 1 ? One : Other;
            default:
                // English, German, Turkish, Spanish, Italian, Greek and European Portuguese: only the integer 1 is singular.
                return isInteger && integer == 1 ? One : Other;
        }
    }

    private static string Language(string language)
    {
        var dash = language.IndexOfAny(['-', '_']);
        return (dash < 0 ? language : language[..dash]).ToLowerInvariant();
    }
}

/// <summary>
/// Composite format strings with ICU-style plural arguments, as in the UI resources:
/// <c>{0, plural, one {# project} other {# projects}}</c>. The argument's number selects the form (<see cref="PluralRules"/>; an
/// exact form <c>=0 {…}</c> wins over the categories), <c>#</c> stands for the argument as it was passed (formatted like
/// <c>{0}</c>), and the forms may contain further placeholders (<c>{1}</c>). Everything outside plural arguments is an ordinary
/// <see cref="string.Format(IFormatProvider, string, object[])"/> pattern.
/// </summary>
public static class PluralFormat
{
    private const string Marker = "plural,";

    /// <summary>True when the text contains a plural argument.</summary>
    public static bool HasPlural(string? text) => text is not null && text.Contains(Marker, StringComparison.Ordinal);

    /// <summary>
    /// Formats <paramref name="pattern"/> (a text of <paramref name="language"/>): plural arguments are resolved first, then the composite
    /// format is applied with <paramref name="culture"/>.
    /// </summary>
    public static string Format(CultureInfo culture, string language, string pattern, params object?[] arguments) =>
        string.Format(culture, Resolve(culture, language, pattern, arguments), arguments);

    /// <summary>
    /// Replaces every plural argument by the form its number selects (with <c>#</c> turned into the argument's placeholder); the
    /// result is a plain composite format string.
    /// </summary>
    public static string Resolve(CultureInfo culture, string language, string pattern, IReadOnlyList<object?> arguments)
    {
        if (!HasPlural(pattern)) return pattern;
        var result = new StringBuilder(pattern.Length);
        var i = 0;
        while (i < pattern.Length)
        {
            var c = pattern[i];
            if (c == '{' && i + 1 < pattern.Length && pattern[i + 1] == '{')
            {
                result.Append("{{");
                i += 2;
                continue;
            }
            if (c == '{' && TryParsePlural(pattern, i, out var index, out var forms, out var end))
            {
                var number = index < arguments.Count ? Number(arguments[index], culture) : null;
                var form = Choose(language, forms, number);
                result.Append(Hash(form, index));
                i = end;
                continue;
            }
            result.Append(c);
            i++;
        }
        return result.ToString();
    }

    /// <summary>The forms of every plural argument of the text, by argument index (for resource checks).</summary>
    public static IReadOnlyList<(int Index, IReadOnlyDictionary<string, string> Forms)> Arguments(string pattern)
    {
        var found = new List<(int, IReadOnlyDictionary<string, string>)>();
        for (var i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] != '{') continue;
            if (TryParsePlural(pattern, i, out var index, out var forms, out var end))
            {
                found.Add((index, forms));
                i = end - 1;
            }
        }
        return found;
    }

    private static string Choose(string language, IReadOnlyDictionary<string, string> forms, decimal? number)
    {
        if (number is { } n)
        {
            if (forms.TryGetValue("=" + n.ToString(CultureInfo.InvariantCulture), out var exact)) return exact;
            if (forms.TryGetValue(PluralRules.Select(language, n), out var form)) return form;
        }
        return forms.TryGetValue(PluralRules.Other, out var other) ? other : forms.Values.First();
    }

    /// <summary><c>#</c> becomes the argument's placeholder; braces of nested placeholders stay as they are.</summary>
    private static string Hash(string form, int index) => form.Replace("#", "{" + index.ToString(CultureInfo.InvariantCulture) + "}", StringComparison.Ordinal);

    /// <summary>The number of an argument: numeric types, or a number formatted in the format culture or invariantly ("1,234", "12").</summary>
    private static decimal? Number(object? argument, CultureInfo culture)
    {
        switch (argument)
        {
            case null: return null;
            case int v: return v;
            case long v: return v;
            case short v: return v;
            case byte v: return v;
            case uint v: return v;
            case ulong v: return v;
            case decimal v: return v;
            case double v when double.IsFinite(v): return (decimal)v;
            case float v when float.IsFinite(v): return (decimal)v;
        }
        var text = (argument is IFormattable formattable ? formattable.ToString(null, culture) : argument.ToString())?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        const NumberStyles styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint;
        if (decimal.TryParse(text, styles, culture, out var value)) return value;
        if (decimal.TryParse(text, styles, CultureInfo.InvariantCulture, out value)) return value;
        return null;
    }

    /// <summary>Parses <c>{index, plural, key {form} key {form} …}</c> starting at <paramref name="start"/>.</summary>
    private static bool TryParsePlural(string text, int start, out int index, out IReadOnlyDictionary<string, string> forms, out int end)
    {
        index = 0;
        forms = new Dictionary<string, string>();
        end = start;
        var i = start + 1;
        var digits = i;
        while (i < text.Length && char.IsAsciiDigit(text[i])) i++;
        if (i == digits || !int.TryParse(text.AsSpan(digits, i - digits), NumberStyles.None, CultureInfo.InvariantCulture, out index)) return false;
        i = SkipSpace(text, i);
        if (i >= text.Length || text[i] != ',') return false;
        i = SkipSpace(text, i + 1);
        if (string.CompareOrdinal(text, i, Marker, 0, Marker.Length) != 0) return false;
        i += Marker.Length;
        var parsed = new Dictionary<string, string>(StringComparer.Ordinal);
        while (true)
        {
            i = SkipSpace(text, i);
            if (i >= text.Length) return false;
            if (text[i] == '}')
            {
                end = i + 1;
                forms = parsed;
                return parsed.ContainsKey(PluralRules.Other);
            }
            var keyStart = i;
            while (i < text.Length && text[i] != '{' && !char.IsWhiteSpace(text[i])) i++;
            var key = text[keyStart..i];
            i = SkipSpace(text, i);
            if (key.Length == 0 || i >= text.Length || text[i] != '{') return false;
            // The form runs to the matching brace (forms may contain placeholders such as {1}).
            var depth = 1;
            var formStart = ++i;
            while (i < text.Length && depth > 0)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}') depth--;
                i++;
            }
            if (depth != 0) return false;
            parsed[key] = text[formStart..(i - 1)];
        }
    }

    private static int SkipSpace(string text, int i)
    {
        while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
        return i;
    }
}
