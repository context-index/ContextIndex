// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;

namespace ContextIndex.Web;

/// <summary>A UI language: culture code, name in its own language, flag (self-hosted SVG) and writing direction.</summary>
/// <param name="Code">Two-letter culture name (also the resource file suffix and the culture cookie value).</param>
/// <param name="NativeName">Name of the language in that language (shown in the language picker).</param>
/// <param name="Flag">File name of the flag under <c>wwwroot/lib/flag-icons/flags/4x3</c> (lipis/flag-icons, MIT).</param>
/// <param name="RightToLeft">True for right-to-left scripts (Arabic): the page is rendered with <c>dir="rtl"</c>.</param>
public sealed record UiLanguage(string Code, string NativeName, string Flag, bool RightToLeft)
{
    /// <summary>Short code shown on the picker button (EN, DE, AR …).</summary>
    public string ShortCode => Code.ToUpperInvariant();

    /// <summary>Web path of the flag image.</summary>
    public string FlagUrl => "lib/flag-icons/flags/4x3/" + Flag;

    /// <summary><c>rtl</c> or <c>ltr</c> for the <c>dir</c> attribute.</summary>
    public string Direction => RightToLeft ? "rtl" : "ltr";
}

/// <summary>
/// The UI languages (docs/LOCALIZATION.md). English is the neutral resource language and the fallback for missing keys;
/// adding a language means adding a <c>SharedResource.&lt;code&gt;.resx</c> with every key and an entry here.
/// </summary>
public static class UiLanguages
{
    public const string DefaultCode = "en";

    /// <summary>All UI languages in the order of the language picker.</summary>
    public static IReadOnlyList<UiLanguage> All { get; } =
    [
        new("en", "English", "us.svg", false),
        new("de", "Deutsch", "ch.svg", false),
        new("ar", "العربية", "sy.svg", true),
        new("tr", "Türkçe", "tr.svg", false),
        new("fr", "Français", "fr.svg", false),
        new("es", "Español", "es.svg", false),
        new("it", "Italiano", "it.svg", false),
        new("pt", "Português", "pt.svg", false),
        new("el", "Ελληνικά", "gr.svg", false),
    ];

    /// <summary>The language with this code (case-insensitive), or null for an unsupported code.</summary>
    public static UiLanguage? Find(string? code) =>
        string.IsNullOrEmpty(code) ? null : All.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>The language of a culture (its two-letter language), falling back to English.</summary>
    public static UiLanguage For(CultureInfo culture) => Find(culture.TwoLetterISOLanguageName) ?? All[0];

    /// <summary>The language of the current UI culture.</summary>
    public static UiLanguage Current => For(CultureInfo.CurrentUICulture);

    /// <summary>UI cultures (resource lookup): the plain neutral cultures.</summary>
    public static IList<CultureInfo> UiCultures() => All.Select(l => new CultureInfo(l.Code)).ToList();

    /// <summary>
    /// Formatting cultures (dates, numbers). Arabic keeps the Gregorian calendar and uses Latin digits with "." and ","
    /// separators and numeric dates with 24-hour times: the UI shows mostly technical data (sizes, latencies, versions, line numbers) that users compare with
    /// logs, code and other tools.
    /// </summary>
    public static IList<CultureInfo> FormattingCultures() => All.Select(l => FormattingCulture(l.Code)).ToList();

    /// <summary>The formatting culture of a language code (see <see cref="FormattingCultures"/>).</summary>
    public static CultureInfo FormattingCulture(string code)
    {
        var culture = new CultureInfo(code);
        if (!string.Equals(code, "ar", StringComparison.OrdinalIgnoreCase)) return culture;
        culture.DateTimeFormat.Calendar = new GregorianCalendar();
        // Day/month/year and 24-hour times without bidirectional marks: "20/11/2026 19:05" reads the same in Arabic text and in
        // left-to-right content (tables, chart axes).
        culture.DateTimeFormat.DateSeparator = "/";
        culture.DateTimeFormat.TimeSeparator = ":";
        culture.DateTimeFormat.ShortDatePattern = "dd/MM/yyyy";
        culture.DateTimeFormat.ShortTimePattern = "HH:mm";
        culture.DateTimeFormat.LongTimePattern = "HH:mm:ss";
        var number = culture.NumberFormat;
        number.NumberDecimalSeparator = number.CurrencyDecimalSeparator = number.PercentDecimalSeparator = ".";
        number.NumberGroupSeparator = number.CurrencyGroupSeparator = number.PercentGroupSeparator = ",";
        number.PercentSymbol = "%";
        number.PerMilleSymbol = "‰";
        number.NegativeSign = "-";
        number.PositiveSign = "+";
        number.DigitSubstitution = DigitShapes.None;
        return culture;
    }
}
