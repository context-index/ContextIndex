// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Translations;

/// <summary>A quote of the product in a documentation page: <c>&lt;span class="ci-ui" data-key="Key"&gt;…&lt;/span&gt;</c> (or <c>ci-msg</c>).</summary>
public sealed record DocsQuote(string Language, string Page, string File, int Line, string Class, string? Key, string Text, bool Partial)
{
    /// <summary>Where <c> data-key="…"</c> goes in the file (after the span's attributes).</summary>
    internal int InsertAt { get; init; }

    /// <summary>Where the quoted text (the span's content) starts in the file, and its length.</summary>
    internal int TextAt { get; init; }

    internal int TextLength { get; init; }

    /// <summary>The quote's position among the quotes of its page (0 for the first).</summary>
    public int Index { get; init; }
}

public sealed record DocsQuoteFinding(DocsQuote Quote, string Problem, string? Expected);

/// <summary>
/// An unkeyed quote of a translated page set against the keyed quote of the English page it stands for: <see cref="Key"/> is the English
/// quote's key; <see cref="Drift"/> is true when the text is not that key's text in the page's language (<see cref="Expected"/>).
/// </summary>
public sealed record AlignedQuote(DocsQuote Quote, DocsQuote English, string Key, bool Drift, string Expected)
{
    /// <summary>A drifted quote whose text is exactly another text of the product in its language (another quote, never rewritten).</summary>
    public bool QuotesOtherText { get; init; }

    /// <summary>
    /// Whether the drift can be fixed as it is: a quote that is a part of the key's text becomes a partial quote; any other whole quote
    /// gets the key's text when that has no placeholders or markup.
    /// </summary>
    public bool Fixable => Drift && !QuotesOtherText && !Quote.Partial && !English.Partial && Expected.Length > 0
                           && (Quote.Text.Length > 0 && Expected.Contains(Quote.Text, StringComparison.Ordinal)
                               || Expected.IndexOfAny(['{', '}', '<', '>', '&', '*', '_', '`', '[', ']', '\\']) < 0);
}

/// <summary>
/// UI quotes in the documentation, by resource key. A page quotes a label or message of the product with
/// <c>&lt;span class="ci-ui" data-key="AiModelsTitle"&gt;Local AI models&lt;/span&gt;</c>; the key names the resource entry, and the
/// quoted text must be that entry's text in the page's language (placeholders <c>{0}</c> and plural counts <c>#</c> match any text; with
/// <c>data-quote="partial"</c> the quote may be a part of the text). So a changed or re-translated string shows every page that quotes it,
/// and a page that drifted from the product fails <c>media validate</c>. Spans without a key are not checked; <c>media translations docs
/// annotate</c> gives the key to every quote whose text is exactly one resource text of its language.
/// </summary>
public static partial class DocsQuotes
{
    public static string PageRoot(TranslationConfig config, string language, string neutral) =>
        language == neutral ? config.Docs : config.TranslatedDocs.Replace("{lang}", language, StringComparison.Ordinal);

    /// <summary>Every <c>ci-ui</c> and <c>ci-msg</c> quote of the documentation in every language (the neutral language first).</summary>
    public static List<DocsQuote> Scan(IRepoFiles files, TranslationConfig config, IReadOnlyList<string> languages)
    {
        var quotes = new List<DocsQuote>();
        var neutral = languages.Count > 0 ? languages[0] : "en";
        foreach (var language in languages)
        {
            var root = PageRoot(config, language, neutral);
            foreach (var file in files.List(root).Where(f => f.EndsWith(".md", StringComparison.Ordinal) || f.EndsWith(".mdx", StringComparison.Ordinal)))
                if (files.ReadText(file) is { } text)
                    quotes.AddRange(Parse(text, language, PageOf(file, root), file));
        }
        return quotes;
    }

    private static string PageOf(string file, string root)
    {
        var page = file[root.Length..];
        return page.EndsWith(".mdx", StringComparison.Ordinal) ? page[..^4] : page.EndsWith(".md", StringComparison.Ordinal) ? page[..^3] : page;
    }

    public static IEnumerable<DocsQuote> Parse(string text, string language, string page, string file)
    {
        var lines = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++) if (text[i] == '\n') lines.Add(i + 1);
        var index = 0;
        foreach (Match m in Span().Matches(text))
        {
            var attributes = m.Groups["attrs"].Value;
            var @class = ClassAttribute().Match(attributes) is { Success: true } c ? c.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) : [];
            var kind = @class.FirstOrDefault(x => x is "ci-ui" or "ci-msg");
            if (kind is null) continue;
            var key = KeyAttribute().Match(attributes) is { Success: true } k ? k.Groups[1].Value : null;
            var line = lines.BinarySearch(m.Index) is var b && b >= 0 ? b + 1 : ~b;
            yield return new DocsQuote(language, page, file, line, kind, key, Normalize(m.Groups["text"].Value), PartialAttribute().IsMatch(attributes))
            {
                InsertAt = m.Groups["attrs"].Index + m.Groups["attrs"].Length,
                TextAt = m.Groups["text"].Index,
                TextLength = m.Groups["text"].Length,
                Index = index++,
            };
        }
    }

    /// <summary>The visible text of a quote or a resource text: tags removed, entities and Markdown escapes decoded, white space collapsed.</summary>
    public static string Normalize(string text)
    {
        var plain = WebUtility.HtmlDecode(MarkdownEscape().Replace(Tag().Replace(text, ""), "$1"));
        return string.Join(' ', plain.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Whether a quoted text is the resource text (placeholders and plural counts match any text; partial: a part of it).</summary>
    public static bool Matches(string quote, string value, bool partial)
    {
        var normal = Normalize(value);
        if (!partial && quote == normal) return true;
        if (partial && normal.Contains(quote, StringComparison.Ordinal)) return true;
        // "#" is the count only inside a plural form ("C#" elsewhere is text).
        var plural = PluralStart().IsMatch(normal);
        if (!plural && !normal.Contains('{')) return false;
        foreach (var candidate in PluralForms(normal))
        {
            var pattern = new StringBuilder(partial ? "" : "^");
            var last = 0;
            foreach (Match p in (plural ? PlaceholderOrCount() : Placeholder()).Matches(candidate))
            {
                pattern.Append(Regex.Escape(candidate[last..p.Index])).Append("(?:.+?)");
                last = p.Index + p.Length;
            }
            pattern.Append(Regex.Escape(candidate[last..])).Append(partial ? "" : "$");
            if (Regex.IsMatch(quote, pattern.ToString(), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200))) return true;
        }
        return false;
    }

    /// <summary>The texts of a value with every plural argument replaced by one of its forms (at most 64 combinations).</summary>
    public static IReadOnlyList<string> PluralForms(string value)
    {
        var start = PluralStart().Match(value);
        if (!start.Success) return [value];
        // The argument runs to its matching brace; the forms are "selector {text}".
        var depth = 0;
        var end = -1;
        for (var i = start.Index; i < value.Length; i++)
        {
            if (value[i] == '{') depth++;
            else if (value[i] == '}' && --depth == 0) { end = i; break; }
        }
        if (end < 0) return [value];
        var body = value[(start.Index + start.Length)..end];
        var forms = new List<string>();
        for (var i = 0; i < body.Length; i++)
        {
            if (body[i] != '{') continue;
            var d = 0;
            for (var j = i; j < body.Length; j++)
            {
                if (body[j] == '{') d++;
                else if (body[j] == '}' && --d == 0)
                {
                    forms.Add(body[(i + 1)..j]);
                    i = j;
                    break;
                }
            }
        }
        var prefix = value[..start.Index];
        var rest = PluralForms(value[(end + 1)..]);
        return forms.Distinct(StringComparer.Ordinal).SelectMany(f => rest.Select(r => prefix + f + r)).Distinct(StringComparer.Ordinal).Take(64).ToList();
    }

    /// <summary>The keyed quotes whose text is not their resource text in the page's language, or whose key does not exist.</summary>
    public static List<DocsQuoteFinding> Check(IEnumerable<DocsQuote> quotes, ResourceStrings strings)
    {
        var findings = new List<DocsQuoteFinding>();
        foreach (var quote in quotes.Where(q => q.Key is not null))
        {
            if (!strings.English.ContainsKey(quote.Key!))
            {
                findings.Add(new DocsQuoteFinding(quote, "unknown resource key", null));
                continue;
            }
            var value = strings.Shown(quote.Language, quote.Key!)!;
            if (!Matches(quote.Text, value, quote.Partial)) findings.Add(new DocsQuoteFinding(quote, "differs from the resource text", Normalize(value)));
        }
        return findings;
    }

    /// <summary>Keys an English page quotes that the same page in another language does not quote by key (drift or a missing key).</summary>
    public static List<(string Language, string Page, string Key)> NotQuotedInTranslation(IReadOnlyList<DocsQuote> quotes, string neutral)
    {
        var byPage = quotes.Where(q => q.Key is not null).GroupBy(q => (q.Language, q.Page))
            .ToDictionary(g => g.Key, g => g.Select(q => q.Key!).ToHashSet(StringComparer.Ordinal));
        var pages = quotes.Select(q => (q.Language, q.Page)).ToHashSet();
        var result = new List<(string, string, string)>();
        foreach (var ((language, page), keys) in byPage.Where(p => p.Key.Language == neutral).OrderBy(p => p.Key.Page, StringComparer.Ordinal))
            foreach (var other in pages.Where(p => p.Language != neutral && p.Page == page).Select(p => p.Language).Distinct().Order(StringComparer.Ordinal))
            {
                var translated = byPage.GetValueOrDefault((other, page)) ?? [];
                result.AddRange(keys.Where(k => !translated.Contains(k)).Order(StringComparer.Ordinal).Select(k => (other, page, k)));
            }
        return result;
    }

    /// <summary>
    /// The unkeyed quotes of the translated pages set against the keyed quotes of the English page, and the English keyed quotes no quote of
    /// a translated page stands for (<see cref="Unpaired"/>).
    /// </summary>
    public sealed record Alignment(List<AlignedQuote> Quotes, List<(string Language, string Page, string Key)> Unpaired)
    {
        public IEnumerable<AlignedQuote> Drifted => Quotes.Where(q => q.Drift);
    }

    /// <summary>
    /// Sets every unkeyed quote of a translated page against the keyed quote of the English page it stands for, so a translated quote
    /// that drifted from the product is found even without its own key. Per page: a keyed translated quote stands for the English quote of
    /// its key; an unkeyed one whose text is the page language's text of a key the English page quotes stands for that quote (the nearest
    /// by position when the key is quoted more than once); the English quotes left over pair by position when both pages have as many
    /// quotes, and an unkeyed translated quote at that position has drifted: its text is not the key's text in its language. The rest
    /// (pages with a different number of quotes) is <see cref="Alignment.Unpaired"/>.
    /// </summary>
    public static Alignment Align(IReadOnlyList<DocsQuote> quotes, ResourceStrings strings)
    {
        var neutral = strings.Neutral;
        var english = quotes.Where(q => q.Language == neutral).GroupBy(q => q.Page, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(q => q.Index).ToList(), StringComparer.Ordinal);
        var exact = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        HashSet<string> ExactTexts(string language)
        {
            if (exact.TryGetValue(language, out var set)) return set;
            set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in strings.English.Keys)
                if (strings.Value(language, key) is { } value) set.Add(Normalize(value));
            return exact[language] = set;
        }
        // The keys of each English text, the key itself first.
        var byEnglish = strings.English.GroupBy(p => Normalize(p.Value), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(p => p.Key).ToList(), StringComparer.Ordinal);
        var same = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string> Same(string key)
        {
            if (same.TryGetValue(key, out var list)) return list;
            list = [key];
            if (strings.English.TryGetValue(key, out var text) && byEnglish.TryGetValue(Normalize(text), out var others))
                list.AddRange(others.Where(k => k != key).OrderBy(k => k.Contains(':') ? 1 : 0).ThenBy(k => k, StringComparer.Ordinal));
            return same[key] = list;
        }
        var aligned = new List<AlignedQuote>();
        var unpaired = new List<(string, string, string)>();
        foreach (var group in quotes.Where(q => q.Language != neutral).GroupBy(q => (q.Language, q.Page))
                     .OrderBy(g => g.Key.Language, StringComparer.Ordinal).ThenBy(g => g.Key.Page, StringComparer.Ordinal))
        {
            if (!english.TryGetValue(group.Key.Page, out var pageQuotes)) continue;
            var language = group.Key.Language;
            var translated = group.OrderBy(q => q.Index).ToList();
            var pool = pageQuotes.Where(q => q.Key is not null && strings.English.ContainsKey(q.Key)).ToList();
            DocsQuote? Take(Func<DocsQuote, bool> fits, int index)
            {
                var best = pool.Where(fits).OrderBy(e => Math.Abs(e.Index - index)).ThenBy(e => e.Index).FirstOrDefault();
                if (best is not null) pool.Remove(best);
                return best;
            }
            foreach (var t in translated.Where(t => t.Key is not null)) Take(e => e.Key == t.Key || Same(e.Key!).Contains(t.Key!), t.Index);
            var done = new HashSet<int>();
            foreach (var t in translated.Where(t => t.Key is null))
            {
                // The English page's key, or another key with the same English text whose translation the quote is (equal English texts
                // can be translated differently in context: the translated page tells which of them the English quote means).
                string? KeyFor(DocsQuote e) => Same(e.Key!).FirstOrDefault(k => strings.Shown(language, k) is not null && Matches(t.Text, strings.Shown(language, k)!, t.Partial || e.Partial));
                var e = Take(e => KeyFor(e) is not null, t.Index);
                if (e is null) continue;
                var key = KeyFor(e)!;
                aligned.Add(new AlignedQuote(t, e, key, false, Normalize(strings.Shown(language, key)!)));
                done.Add(t.Index);
            }
            if (translated.Count == pageQuotes.Count)
            {
                foreach (var e in pool.OrderBy(e => e.Index))
                {
                    var t = translated[e.Index];
                    if (t.Key is not null || done.Contains(t.Index) || t.Class != e.Class)
                    {
                        unpaired.Add((language, group.Key.Page, e.Key!));
                        continue;
                    }
                    var expected = Normalize(strings.Shown(language, e.Key!)!);
                    // A quote that is exactly another text of the product is another quote, not a drifted one: reported, never rewritten.
                    var other = ExactTexts(language).Contains(t.Text);
                    aligned.Add(new AlignedQuote(t, e, e.Key!, true, expected) { QuotesOtherText = other });
                    done.Add(t.Index);
                }
            }
            else
                unpaired.AddRange(pool.OrderBy(e => e.Index).Select(e => (language, group.Key.Page, e.Key!)));
        }
        return new Alignment(aligned, unpaired);
    }

    /// <summary>
    /// Gives the unkeyed quotes of the translated pages the key of the English quote they stand for (<see cref="Align"/>): every quote whose
    /// text is that key's text, and with <paramref name="fix"/> every drifted quote that can be fixed as it is (<see cref="AlignedQuote.Fixable"/>),
    /// whose text becomes the key's text in its language. Returns the changed files with their new text and line ends.
    /// </summary>
    public static List<Annotation> AnnotateAligned(IRepoFiles files, IEnumerable<AlignedQuote> aligned, bool fix, IReadOnlyCollection<string>? languages = null)
    {
        var result = new List<Annotation>();
        foreach (var group in aligned.Where(a => (!a.Drift || fix && a.Fixable && !a.QuotesOtherText) && (languages is null || languages.Contains(a.Quote.Language)))
                     .GroupBy(a => a.Quote.File).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            if (files.ReadBytes(group.Key) is not { } raw) continue;
            var text = IRepoFiles.Decode(raw);
            var bom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
            var crlf = Encoding.UTF8.GetString(raw).Contains("\r\n", StringComparison.Ordinal);
            var builder = new StringBuilder(text);
            foreach (var a in group.OrderByDescending(a => a.Quote.InsertAt))
            {
                // A drifted quote that is a part of the key's text becomes a partial quote; any other gets the key's text.
                var part = a.Drift && a.Expected.Contains(a.Quote.Text, StringComparison.Ordinal);
                if (a.Drift && !part) builder.Remove(a.Quote.TextAt, a.Quote.TextLength).Insert(a.Quote.TextAt, a.Expected);
                builder.Insert(a.Quote.InsertAt, $" data-key=\"{a.Key}\"" + (part ? " data-quote=\"partial\"" : ""));
            }
            var annotated = builder.ToString();
            result.Add(new Annotation(group.Key, crlf ? annotated.Replace("\n", "\r\n", StringComparison.Ordinal) : annotated, group.Count(), bom));
        }
        return result;
    }

    /// <summary>A changed page: its new text with the file's own line ends, and whether the file starts with a byte order mark.</summary>
    public sealed record Annotation(string File, string Text, int Added, bool ByteOrderMark);

    /// <summary>
    /// Gives a key to every unkeyed quote whose text is exactly the text of one resource entry in its language (texts without placeholders).
    /// When several entries have that text, the key the English page quotes wins, else (when all candidates have the same English text
    /// too) a key of the first resource set (the UI strings) before the API reference's, then the first by name; otherwise the quote stays
    /// unkeyed. Returns the changed files with their new text.
    /// </summary>
    public static List<Annotation> Annotate(IRepoFiles files, IReadOnlyList<DocsQuote> quotes, ResourceStrings strings, IReadOnlyCollection<string>? languages = null)
    {
        var neutral = strings.Neutral;
        var index = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.Ordinal);
        Dictionary<string, List<string>> IndexOf(string language)
        {
            if (index.TryGetValue(language, out var map)) return map;
            map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var key in strings.English.Keys)
            {
                var value = language == neutral ? strings.English[key] : strings.Value(language, key);
                if (value is null || value.Contains('{')) continue;
                var normal = Normalize(value);
                if (normal.Length == 0) continue;
                if (!map.TryGetValue(normal, out var list)) map[normal] = list = [];
                list.Add(key);
            }
            return index[language] = map;
        }
        var englishKeys = quotes.Where(q => q.Language == neutral && q.Key is not null).GroupBy(q => q.Page)
            .ToDictionary(g => g.Key, g => g.Select(q => q.Key!).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
        // The English pages first, so their keys can decide between equal texts of a translation.
        var chosenEnglish = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var result = new List<Annotation>();
        foreach (var group in quotes.Where(q => languages is null || languages.Contains(q.Language)).GroupBy(q => q.File)
                     .OrderBy(g => g.First().Language == neutral ? 0 : 1).ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            var language = group.First().Language;
            var page = group.First().Page;
            var map = IndexOf(language);
            var known = (englishKeys.GetValueOrDefault(page) ?? []).Union(chosenEnglish.GetValueOrDefault(page) ?? []).ToHashSet(StringComparer.Ordinal);
            var inserts = new List<(int At, string Key)>();
            foreach (var quote in group.Where(q => q.Key is null))
            {
                if (!map.TryGetValue(quote.Text, out var candidates)) continue;
                static string? Preferred(IEnumerable<string> keys) =>
                    keys.OrderBy(k => k.Contains(':') ? 1 : 0).ThenBy(k => k, StringComparer.Ordinal).FirstOrDefault();
                var key = candidates.Count == 1 ? candidates[0]
                    : Preferred(candidates.Where(known.Contains))
                      ?? (candidates.Select(c => strings.English[c]).Distinct(StringComparer.Ordinal).Count() == 1 ? Preferred(candidates) : null);
                if (key is null) continue;
                inserts.Add((quote.InsertAt, key));
                if (language == neutral)
                {
                    if (!chosenEnglish.TryGetValue(page, out var set)) chosenEnglish[page] = set = new HashSet<string>(StringComparer.Ordinal);
                    set.Add(key);
                }
            }
            if (inserts.Count == 0 || files.ReadBytes(group.Key) is not { } raw) continue;
            // The positions are in the text with LF line ends (IRepoFiles.ReadText); the file keeps its own line ends and byte order mark.
            var text = IRepoFiles.Decode(raw);
            var bom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
            var crlf = Encoding.UTF8.GetString(raw).Contains("\r\n", StringComparison.Ordinal);
            var builder = new StringBuilder(text);
            foreach (var (at, key) in inserts.OrderByDescending(i => i.At)) builder.Insert(at, $" data-key=\"{key}\"");
            var annotated = builder.ToString();
            result.Add(new Annotation(group.Key, crlf ? annotated.Replace("\n", "\r\n", StringComparison.Ordinal) : annotated, inserts.Count, bom));
        }
        return result;
    }

    [GeneratedRegex(@"<span\b(?<attrs>[^>]*)>(?<text>.*?)</span>", RegexOptions.Singleline)]
    private static partial Regex Span();

    [GeneratedRegex(@"\bclass(?:Name)?=""([^""]*)""")]
    private static partial Regex ClassAttribute();

    [GeneratedRegex(@"\bdata-key=""([^""]+)""")]
    private static partial Regex KeyAttribute();

    [GeneratedRegex(@"\bdata-quote=""partial""")]
    private static partial Regex PartialAttribute();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\\([\\`*_{}\[\]()#+\-.!<>|])")]
    private static partial Regex MarkdownEscape();

    [GeneratedRegex(@"\{\d+(?:[,:][^{}]*)?\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\{\d+(?:[,:][^{}]*)?\}|#")]
    private static partial Regex PlaceholderOrCount();

    [GeneratedRegex(@"\{\d+\s*,\s*plural\s*,")]
    private static partial Regex PluralStart();
}
