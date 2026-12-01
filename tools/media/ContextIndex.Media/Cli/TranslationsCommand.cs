// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Catalog;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;
using ContextIndex.Media.Translations;

namespace ContextIndex.Media.Cli;

/// <summary>
/// <c>media translations status|stale|context|check|confirm|note|export|import|docs|glossary</c>: the translation catalog
/// (tools/media/README.md, "Translation catalog").
/// </summary>
public sealed partial class MediaCli
{
    /// <summary>
    /// Updates the translation state from the resource files (stale marks for translations of changed English texts) and rebuilds the
    /// context of every key. Shared by <c>sync</c> and <c>translations check</c>.
    /// </summary>
    private (ResourceStrings Strings, TranslationReport Report, List<DocsQuote> Quotes) UpdateTranslations(CatalogSet set, IRepoFiles files, UiModel model, ShotSet shots)
    {
        var strings = new ResourceStrings(files, config, model.Languages);
        var report = TranslationTracker.Update(set.Translations, strings, DateTime.UtcNow, Git.CurrentCommit(root)?[..12]);
        var quotes = DocsQuotes.Scan(files, config.Translations, strings.Languages);
        var shotKeys = shots.Deps.ToDictionary(p => p.Key, p => (IReadOnlySet<string>)p.Value.Keys, StringComparer.Ordinal);
        set.TranslationContexts = TranslationContextBuilder.Build(strings, model, shotKeys, set.Features, quotes, new Glossary(set.Glossary), config.Translations.ScreenshotsPerKey);
        return (strings, report, quotes);
    }

    private void PrintTranslationReport(TranslationReport report, CatalogSet set, ResourceStrings strings)
    {
        var stale = set.Translations.Sum(e => e.Stale.Count);
        output($"translations: {set.Translations.Count} keys, {report.NewKeys.Count} new, {report.RemovedKeys.Count} removed, {report.EnglishChanged.Count} English text(s) changed; "
               + $"stale marks raised {report.BecameStale.Count}, cleared {report.Cleared.Count}, open {stale}");
        foreach (var key in report.EnglishChanged.Take(Has("--all") ? int.MaxValue : 20))
        {
            var raised = report.BecameStale.Where(c => c.Key == key).Select(c => c.Language).ToList();
            var with = report.UpdatedWithEnglish.Where(c => c.Key == key).Select(c => c.Language).ToList();
            output($"  English changed {key}: {(raised.Count > 0 ? "stale in " + string.Join(",", raised) : "no stale translation")}{(with.Count > 0 ? "; translated with it: " + string.Join(",", with) : "")}");
        }
        foreach (var group in report.Cleared.GroupBy(c => c.What).OrderBy(g => g.Key, StringComparer.Ordinal))
            output($"  cleared ({group.Key}): {group.Count()}: {string.Join(", ", group.Take(10).Select(c => $"{c.Key} {c.Language}"))}{(group.Count() > 10 ? " ..." : "")}");
        var glossary = new Glossary(set.Glossary).Check(strings).Count;
        if (glossary > 0) output($"  glossary: {glossary} translation(s) without an approved form of a term (media translations glossary)");
    }

    private int Translations()
    {
        var sub = args.SkipWhile(a => a != "translations").Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? "status";
        var argument = args.SkipWhile(a => a != sub).Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        var files = new WorkingTreeFiles(root);
        var set = CatalogSet.Load(root, config);
        var languages = LanguageCatalog.Discover(files, config);
        var strings = new ResourceStrings(files, config, languages);
        var selected = List("--lang");
        switch (sub)
        {
            case "status":
            {
                var behind = TranslationCatalog.Check(set, strings, []).Where(f => f.Severity == "warning").ToList();
                output($"{set.Translations.Count} keys ({string.Join(", ", set.Translations.GroupBy(e => strings.SetOf(e.Key)).Select(g => $"{g.Key} {g.Count()}"))}); "
                       + $"{set.Glossary.Count} glossary terms; {set.Translations.Count(e => e.Note is not null)} notes");
                // Pending: a key the language lacks (status "missing"; tickets write English only and the UI shows the English text).
                var counts = TranslationTracker.Counts(set.Translations, strings);
                var pages = PendingWork.PendingDocsPages(files, config.Translations, strings.Languages);
                output("language  current  stale  pending  docs pages pending");
                foreach (var (language, (c, s, m)) in counts)
                    output($"{language,-8}  {c,7}  {s,5}  {m,7}  {pages.GetValueOrDefault(language)?.Count ?? 0,18}");
                foreach (var f in behind) output(f.ToString());
                var pending = counts.Values.Sum(v => v.Missing);
                var stale = counts.Values.Sum(v => v.Stale);
                var pendingPages = pages.Values.Sum(p => p.Count);
                output($"pre-public translation pass: {pending} pending and {stale} stale translation(s), {pendingPages} pending documentation page(s) "
                       + "(work list: media translations export --pending --stale --out <file>)");
                var strict = Has("--strict") || PendingWork.Strict;
                if (strict && pending + stale + pendingPages > 0)
                {
                    output($"error: pending or stale translations ({PendingWork.StrictVariable}=1 or --strict: the pre-public gate)");
                    return 1;
                }
                return 0;
            }
            case "stale":
            {
                var rows = set.Translations.SelectMany(e => e.Stale.Where(p => selected is null || selected.Contains(p.Key)).Select(p => (Entry: e, Language: p.Key, Mark: p.Value)))
                    .OrderBy(r => r.Entry.Key, StringComparer.Ordinal).ThenBy(r => r.Language, StringComparer.Ordinal).ToList();
                foreach (var group in rows.GroupBy(r => r.Entry.Key).Take(Has("--all") ? int.MaxValue : 50))
                {
                    var e = group.First().Entry;
                    output($"{e.Key} [{string.Join(",", group.Select(r => r.Language))}] since {group.First().Mark.Since}");
                    output($"  English was: {group.First().Mark.EnglishWas}");
                    output($"  English now: {e.English}");
                    foreach (var r in group) output($"  {r.Language}: {strings.Value(r.Language, e.Key)}");
                }
                if (!Has("--all") && rows.Select(r => r.Entry.Key).Distinct().Count() > 50) output("… (--all lists every one)");
                output($"{rows.Count} stale translation(s) in {rows.Select(r => r.Entry.Key).Distinct().Count()} key(s)");
                return 0;
            }
            case "context":
            {
                var key = argument ?? throw new ArgumentException("translations context <key>");
                var entry = set.Translations.FirstOrDefault(e => e.Key == key) ?? throw new ArgumentException($"unknown key {key} (keys of further resource sets are Set:Key)");
                var context = set.TranslationContexts.FirstOrDefault(c => c.Key == key);
                output($"{key} ({strings.SetOf(key)}, {strings.FileOf(config, strings.SetOf(key), strings.Neutral)})");
                output($"  en: {strings.English.GetValueOrDefault(key) ?? entry.English}");
                foreach (var language in strings.LanguagesOf(key).Where(l => selected is null || selected.Contains(l)))
                {
                    var status = entry.StatusOf(language);
                    output($"  {language}: {strings.Value(language, key) ?? "(missing)"}{(status == "stale" ? $"   [stale since {entry.Stale[language].Since}; made for: {entry.Stale[language].EnglishWas}]" : "")}");
                }
                if (entry.Note is not null) output($"  note: {entry.Note}");
                if (context is not null)
                {
                    void Line(string name, IReadOnlyList<string> values, int total = 0)
                    {
                        if (values.Count > 0) output($"  {name}: {string.Join(", ", values)}{(total > values.Count ? $" (+{total - values.Count} more)" : "")}");
                    }
                    Line("placeholders", context.Placeholders);
                    Line("plural arguments", context.Plural);
                    Line("components", context.Components);
                    Line("data-ui-id", context.UiIds);
                    Line("features", context.Features);
                    Line("screenshots", context.Screenshots, context.ScreenshotsTotal);
                    Line("docs pages", context.Docs);
                    foreach (var term in set.Glossary.Where(t => context.Terms.Contains(t.Id)))
                        output($"  term {term.Id} ({string.Join("/", term.English)}): {string.Join("; ", term.Translations.Where(p => selected is null || selected.Contains(p.Key)).Select(p => $"{p.Key} {string.Join("/", p.Value)}"))}"
                               + (term.Note is null ? "" : $" — {term.Note}"));
                }
                return 0;
            }
            case "check":
            {
                var registry = ScreenshotRegistry.Load(RegistryPath);
                var model = Model(files, registry);
                var shots = new ShotSet(model, registry);
                set.Screenshots = registry;
                var (current, report, quotes) = UpdateTranslations(set, files, model, shots);
                PrintTranslationReport(report, set, current);
                var findings = DocsQuotes.Check(quotes, current);
                output($"docs: {quotes.Count(q => q.Key is not null)} of {quotes.Count} quotes carry a resource key; {findings.Count} differ from their text");
                if (!DryRun) set.Save(root, config);
                return 0;
            }
            case "confirm":
            {
                var pattern = argument ?? throw new ArgumentException("translations confirm <key|Prefix*> [--lang l,..]");
                var cleared = TranslationTracker.Confirm(set.Translations, pattern, selected);
                foreach (var c in cleared.Take(Has("--all") ? int.MaxValue : 40)) output($"  confirmed {c.Key} {c.Language}");
                output($"{pattern}: {cleared.Count} stale mark(s) cleared");
                if (!DryRun) set.Save(root, config);
                return 0;
            }
            case "note":
            {
                var key = argument ?? throw new ArgumentException("translations note <key> \"<text>\" | --clear");
                var entry = set.Translations.FirstOrDefault(e => e.Key == key) ?? throw new ArgumentException($"unknown key {key} (run media sync after adding it)");
                var text = args.SkipWhile(a => a != key).Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
                entry.Note = Has("--clear") ? null : text ?? throw new ArgumentException("translations note <key> \"<text>\" | --clear");
                output($"{key}: note {(entry.Note is null ? "removed" : "set")}");
                if (!DryRun) set.Save(root, config);
                return 0;
            }
            case "export":
                return ExportTranslations(set, strings, selected);
            case "import":
                return ImportTranslations(set, strings, argument ?? throw new ArgumentException("translations import <file.jsonl> [--dry-run]"));
            case "docs":
                return DocsCommand(files, strings, argument, selected);
            case "glossary":
            {
                var findings = new Glossary(set.Glossary).Check(strings).Where(f => selected is null || selected.Contains(f.Language)).ToList();
                foreach (var t in set.Glossary.OrderBy(t => t.Id, StringComparer.Ordinal))
                    output($"{t.Id} ({string.Join("/", t.English)}): {set.TranslationContexts.Count(c => c.Terms.Contains(t.Id))} key(s), "
                           + $"{findings.Count(f => f.Term == t.Id)} translation(s) with another wording");
                foreach (var f in findings.Take(Has("--all") ? int.MaxValue : 40))
                    output($"  {f.Term} {f.Language} {f.Key}: \"{f.Translation}\" (approved: {string.Join(", ", f.Approved)})");
                if (!Has("--all") && findings.Count > 40) output($"  … {findings.Count - 40} more (--all)");
                output($"glossary: {set.Glossary.Count} terms, {findings.Count} translation(s) without an approved form (exceptions: the term's \"exceptions\" in glossary.jsonl)");
                return 0;
            }
            default:
                return Help();
        }
    }

    /// <summary>JSON Lines for translators: per key the English text (and the one the translation was made for), the translations of the
    /// selected languages with their status, the note, placeholders, glossary terms with their approved translations and where it appears.</summary>
    private int ExportTranslations(CatalogSet set, ResourceStrings strings, IReadOnlyCollection<string>? selected)
    {
        var pattern = Value("--keys");
        // --stale: every translation that is not current (stale or pending); --pending alone: the pending ones (the language lacks the key:
        // the work list of the pre-public translation pass, with --stale also the stale ones).
        var onlyStale = Has("--stale");
        var onlyPending = Has("--pending");
        bool Wanted(TranslationEntry entry, string language) => entry.StatusOf(language) switch
        {
            "current" => !onlyStale && !onlyPending,
            "missing" => true,
            _ => onlyStale || !onlyPending,
        };
        var contexts = set.TranslationContexts.ToDictionary(c => c.Key, StringComparer.Ordinal);
        var lines = new List<string>();
        foreach (var entry in set.Translations.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            if (pattern is not null && !TranslationTracker.Matches(entry.Key, pattern)) continue;
            var languages = strings.LanguagesOf(entry.Key).Where(l => selected is null || selected.Contains(l))
                .Where(l => Wanted(entry, l)).ToList();
            if (languages.Count == 0) continue;
            var context = contexts.GetValueOrDefault(entry.Key);
            var o = new JsonObject
            {
                ["key"] = entry.Key,
                ["en"] = strings.English.GetValueOrDefault(entry.Key) ?? entry.English,
                ["status"] = new JsonObject(languages.Select(l => KeyValuePair.Create(l, (JsonNode?)JsonValue.Create(entry.StatusOf(l))))),
                ["translations"] = new JsonObject(languages.Select(l => KeyValuePair.Create(l, (JsonNode?)JsonValue.Create(strings.Value(l, entry.Key))))),
            };
            var was = languages.Where(entry.Stale.ContainsKey).Select(l => entry.Stale[l].EnglishWas).Distinct(StringComparer.Ordinal).ToList();
            if (was.Count > 0) o["en_was"] = was.Count == 1 ? was[0] : new JsonArray(was.Select(w => (JsonNode?)JsonValue.Create(w)).ToArray());
            if (entry.Note is not null) o["note"] = entry.Note;
            if (context is not null)
            {
                JsonArray A(IEnumerable<string> v) => new(v.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
                if (context.Placeholders.Count > 0) o["placeholders"] = A(context.Placeholders);
                if (context.Plural.Count > 0) o["plural"] = A(context.Plural);
                if (context.Terms.Count > 0)
                    o["terms"] = new JsonObject(set.Glossary.Where(t => context.Terms.Contains(t.Id)).Select(t => KeyValuePair.Create(t.Id, (JsonNode?)new JsonObject(
                        languages.Where(t.Translations.ContainsKey).Select(l => KeyValuePair.Create(l, (JsonNode?)A(t.Translations[l])))))));
                if (context.UiIds.Count > 0) o["ui_ids"] = A(context.UiIds);
                if (context.Features.Count > 0) o["features"] = A(context.Features);
                if (context.Screenshots.Count > 0) o["screenshots"] = A(context.Screenshots);
                if (context.Docs.Count > 0) o["docs"] = A(context.Docs);
            }
            lines.Add(o.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }
        var text = CatalogText.Join(lines);
        if (Value("--out") is { } file)
        {
            WriteText(Path.GetFullPath(file), text);
            output($"exported {lines.Count} key(s) to {file}");
        }
        else foreach (var line in lines) output(line);
        return 0;
    }

    /// <summary>Writes the translations of an export file (edited by a translator) into the resource files, then updates the state.</summary>
    private int ImportTranslations(CatalogSet set, ResourceStrings strings, string path)
    {
        var changes = new List<(string Key, string Language, string Value)>();
        foreach (var o in CatalogText.ReadLines(File.ReadAllText(Path.GetFullPath(path)), Path.GetFileName(path)))
        {
            var key = o["key"]?.GetValue<string>() ?? throw new InvalidDataException("import line without key");
            if (!strings.English.ContainsKey(key)) throw new InvalidDataException($"unknown key {key}");
            if (o["translations"] is not JsonObject translations) continue;
            foreach (var (language, node) in translations)
            {
                if (node is not JsonValue v || !v.TryGetValue<string>(out var value)) continue;
                if (!strings.LanguagesOf(key).Contains(language)) throw new InvalidDataException($"{key}: {language} is not a translated language of its resource set");
                if (strings.Value(language, key) != value) changes.Add((key, language, value));
            }
        }
        foreach (var c in changes.Take(Has("--all") ? int.MaxValue : 40)) output($"  {c.Language} {c.Key}: {c.Value}");
        output($"import: {changes.Count} translation(s) changed");
        if (DryRun || changes.Count == 0) return 0;
        foreach (var group in changes.GroupBy(c => strings.FileOf(config, strings.SetOf(c.Key), c.Language)))
        {
            var file = Path.Combine(root, group.Key);
            var bytes = File.ReadAllBytes(file);
            var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var text = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            foreach (var (key, _, value) in group) text = ResxEdit.SetValue(text, ResourceStrings.NameOf(key), value);
            File.WriteAllBytes(file, (bom ? [0xEF, 0xBB, 0xBF] : System.Array.Empty<byte>()).Concat(Encoding.UTF8.GetBytes(text)).ToArray());
        }
        // The changed values clear the stale marks they answer (re-translated).
        var files = new WorkingTreeFiles(root);
        var updated = new ResourceStrings(files, config, LanguageCatalog.Discover(files, config));
        var report = TranslationTracker.Update(set.Translations, updated, DateTime.UtcNow, Git.CurrentCommit(root)?[..12]);
        PrintTranslationReport(report, set, updated);
        set.Save(root, config);
        return 0;
    }

    private int DocsCommand(IRepoFiles files, ResourceStrings strings, string? action, IReadOnlyCollection<string>? selected)
    {
        var quotes = DocsQuotes.Scan(files, config.Translations, strings.Languages);
        if (action == "annotate")
        {
            var annotations = DocsQuotes.Annotate(files, quotes, strings, selected);
            var languageOf = quotes.GroupBy(q => q.File).ToDictionary(g => g.Key, g => g.First().Language, StringComparer.Ordinal);
            foreach (var group in annotations.GroupBy(a => languageOf[a.File]).OrderBy(g => g.Key, StringComparer.Ordinal))
                output($"  {group.Key}: {group.Sum(a => a.Added)} quote(s) in {group.Count()} page(s) get a resource key");
            output($"annotate: {annotations.Sum(a => a.Added)} of {quotes.Count(q => q.Key is null && (selected is null || selected.Contains(q.Language)))} unkeyed quotes "
                   + $"{(Has("--write") && !DryRun ? "annotated" : "can be annotated (--write writes them)")}");
            var write = Has("--write") && !DryRun;
            if (write)
                foreach (var a in annotations) File.WriteAllText(Path.Combine(root, a.File), a.Text, new UTF8Encoding(a.ByteOrderMark));
            // Then the translated quotes that stand for a keyed English quote (positions of the files as written above).
            var current = write ? new WorkingTreeFiles(root) : files;
            var rescanned = write ? DocsQuotes.Scan(current, config.Translations, strings.Languages) : quotes;
            var alignment = DocsQuotes.Align(rescanned, strings);
            var fix = Has("--fix");
            var aligned = DocsQuotes.AnnotateAligned(current, alignment.Quotes, fix, selected);
            var keyed = alignment.Quotes.Where(a => !a.Drift && (selected is null || selected.Contains(a.Quote.Language))).ToList();
            var fixedQuotes = fix ? alignment.Drifted.Where(a => a.Fixable && (selected is null || selected.Contains(a.Quote.Language))).ToList() : [];
            foreach (var group in keyed.Concat(fixedQuotes).GroupBy(a => a.Quote.Language).OrderBy(g => g.Key, StringComparer.Ordinal))
                output($"  {group.Key}: {group.Count(a => !a.Drift)} quote(s) get the key of the English quote they stand for{(fix ? $", {group.Count(a => a.Drift)} drifted quote(s) get the product's text" : "")}");
            output($"annotate: {keyed.Count} translated quote(s) keyed like the English page{(fix ? $", {fixedQuotes.Count} drifted quote(s) fixed" : "")} "
                   + $"{(write ? "written" : "(--write writes them)")}");
            if (write)
                foreach (var a in aligned) File.WriteAllText(Path.Combine(root, a.File), a.Text, new UTF8Encoding(a.ByteOrderMark));
            return 0;
        }
        var findings = DocsQuotes.Check(quotes, strings).Where(f => selected is null || selected.Contains(f.Quote.Language)).ToList();
        var alignedQuotes = DocsQuotes.Align(quotes, strings);
        var drifted = alignedQuotes.Drifted.Where(a => selected is null || selected.Contains(a.Quote.Language)).ToList();
        var keyable = alignedQuotes.Quotes.Where(a => !a.Drift && (selected is null || selected.Contains(a.Quote.Language))).ToList();
        foreach (var group in quotes.Where(q => selected is null || selected.Contains(q.Language)).GroupBy(q => q.Language).OrderBy(g => strings.Languages.ToList().IndexOf(g.Key)))
            output($"  {group.Key}: {group.Count()} quotes, {group.Count(q => q.Key is not null)} with a resource key, {findings.Count(f => f.Quote.Language == group.Key)} differ"
                   + (group.Key == strings.Neutral ? "" : $"; unkeyed: {keyable.Count(a => a.Quote.Language == group.Key)} match the English page's key, "
                                                          + $"{drifted.Count(a => a.Quote.Language == group.Key)} drifted"));
        foreach (var f in findings.Take(Has("--all") ? int.MaxValue : 40))
            output($"  {f.Quote.File}:{f.Quote.Line} {f.Quote.Key}: {f.Problem}: \"{f.Quote.Text}\"{(f.Expected is null ? "" : $" (expected \"{f.Expected}\")")}");
        foreach (var a in drifted.Take(Has("--all") ? int.MaxValue : 40))
            output($"  {a.Quote.File}:{a.Quote.Line} stands for {a.Key} (English line {a.English.Line}) but differs: \"{a.Quote.Text}\" (expected \"{a.Expected}\")"
                   + (a.QuotesOtherText ? " [quotes another text]" : a.Fixable ? "" : " [fix by hand]"));
        var unquoted = DocsQuotes.NotQuotedInTranslation(quotes, strings.Neutral).Where(u => selected is null || selected.Contains(u.Language)).ToList();
        foreach (var u in unquoted.Take(Has("--all") ? int.MaxValue : 20))
            output($"  {u.Language} {u.Page}: the English page quotes {u.Key}, this page does not quote it by key");
        output($"docs: {findings.Count} keyed quote(s) differ from the product, {drifted.Count} unkeyed translated quote(s) drifted from the English page's key "
               + $"({keyable.Count} match it: annotate keys them), {unquoted.Count} key(s) quoted in English but not by key in a translation");
        return findings.Count > 0 || drifted.Count > 0 ? 1 : 0;
    }
}

/// <summary>Changes one value of a resx file in place (the rest of the file stays byte for byte); adds the entry when it is missing.</summary>
public static partial class ResxEdit
{
    public static string SetValue(string resx, string name, string value)
    {
        var escaped = System.Security.SecurityElement.Escape(value)!.Replace("&apos;", "'", StringComparison.Ordinal).Replace("&quot;", "\"", StringComparison.Ordinal);
        var entry = new Regex($@"(<data\s+name=""{Regex.Escape(name)}""[^>]*>.*?<value>)(.*?)(</value>)", RegexOptions.Singleline);
        var match = entry.Match(resx);
        if (match.Success && !match.Value.Contains("</data>", StringComparison.Ordinal))
            return resx[..match.Groups[2].Index] + escaped + resx[(match.Groups[2].Index + match.Groups[2].Length)..];
        var newline = resx.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var end = resx.LastIndexOf("</root>", StringComparison.Ordinal);
        if (end < 0) throw new InvalidDataException("not a resx file (no </root>)");
        return resx[..end] + $"  <data name=\"{System.Security.SecurityElement.Escape(name)}\" xml:space=\"preserve\"><value>{escaped}</value></data>{newline}" + resx[end..];
    }
}
