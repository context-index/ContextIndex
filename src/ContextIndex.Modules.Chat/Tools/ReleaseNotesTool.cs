// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ContextIndex.Core.Versioning;
using ContextIndex.Modules.Chat.Rag;

namespace ContextIndex.Modules.Chat.Tools;

/// <summary>
/// The release notes of the running build (the embedded <c>CHANGELOG.md</c>, the same versions the in-app <c>/release-notes</c> page shows),
/// registered by the web host. Public to every signed-in user: no project permission is involved.
/// </summary>
public interface IReleaseNotesSource
{
    /// <summary>The versions a user of this build may read, newest first (a development build starts with <c>[Unreleased]</c>).</summary>
    IReadOnlyList<ChangelogRelease> Releases { get; }

    /// <summary>The installed version without build metadata (<c>0.9.0</c>, <c>0.9.0-dev</c>).</summary>
    string InstalledVersion { get; }

    /// <summary>The section of the installed build (a development build: <c>[Unreleased]</c>).</summary>
    bool IsInstalled(ChangelogRelease release);
}

/// <summary>What a release-notes question asks for.</summary>
/// <param name="Version">A version of the changelog the question names (its label: <c>0.9.0</c>, <c>Unreleased</c>), null: the installed one.</param>
/// <param name="Topics">Words of the question that the changelog mentions ("gpu"): the entries that mention them are listed.</param>
public sealed record ReleaseNotesQuery(string? Version, IReadOnlyList<string> Topics)
{
    public static ReleaseNotesQuery Installed { get; } = new(null, []);
}

/// <summary>
/// The read-only release-notes source of the chat (<see cref="ChatTools.ReleaseNotes"/>): questions like "what's new in this version?", "what
/// changed in 0.9.0?" or "was the GPU support released?" are recognized deterministically in the nine UI languages and answered from the
/// changelog of the installed build - its Highlights first, then the entries that mention the question's topic, then the version's changes -
/// as a <c>D#</c> source attributed as "Release notes". Models that call tools may also ask for it themselves. Nothing leaves the server and no
/// project is read.
/// </summary>
public static partial class ReleaseNotesTool
{
    private const int MaxEntryChars = 480;
    private const int MaxTopicEntries = 12;
    private const int MaxVersionsListed = 12;

    /// <summary>The signature offered to models that call tools themselves.</summary>
    public static ChatToolDefinition Definition { get; } = new(ChatTools.ReleaseNotes, new JsonObject
    {
        ["type"] = "function",
        ["function"] = new JsonObject
        {
            ["name"] = ChatTools.ReleaseNotes,
            ["description"] = "Release notes of the installed ContextIndex version (what is new, what changed, which version added a feature). Highlights first.",
            ["parameters"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["version"] = new JsonObject { ["type"] = "string", ["description"] = "A version such as 0.9.0; omit for the installed version." },
                    ["topic"] = new JsonObject { ["type"] = "string", ["description"] = "A feature or word to look for in all versions, e.g. GPU." },
                },
            },
        },
    }.ToJsonString());

    // ------------------------------------------------------------------ recognizing the question

    /// <summary>
    /// The release-notes request of a question, or null when it does not ask about ContextIndex's versions. A regular expression timeout (a
    /// heavily loaded server) means "no recognized request".
    /// </summary>
    public static ReleaseNotesQuery? Plan(string question, IReleaseNotesSource source)
    {
        if (string.IsNullOrWhiteSpace(question) || source.Releases.Count == 0) return null;
        var lower = (question.Length > 1000 ? question[..1000] : question).ToLowerInvariant().Replace('’', '\'');
        try { return PlanCore(lower, source); }
        catch (RegexMatchTimeoutException) { return null; }
    }

    private static ReleaseNotesQuery? PlanCore(string lower, IReleaseNotesSource source)
    {
        var versions = VersionToken().Matches(lower).Select(m => m.Groups["v"].Value).ToList();
        var named = versions.Select(v => FindRelease(source, v)).OfType<ChangelogRelease>().FirstOrDefault();
        var product = Product().IsMatch(lower);
        // A version the changelog does not know ("what's new in Python 3.13") is about another product.
        var foreignVersion = versions.Count > 0 && named is null && !product;
        var topics = Topics(lower, source);
        if (named is not null && (Explicit().IsMatch(lower) || WhatsNew().IsMatch(lower) || ChangeWord().IsMatch(lower) || Released().IsMatch(lower)
                                  || VersionWord().IsMatch(lower) || product))
            return new ReleaseNotesQuery(named.Label, topics);
        if (foreignVersion) return null;
        if (Explicit().IsMatch(lower)) return new ReleaseNotesQuery(null, topics);
        var context = product || VersionContext().IsMatch(lower);
        if (WhatsNew().Match(lower) is { Success: true } whatsNew && (context || RestIsAboutThisVersion(lower[(whatsNew.Index + whatsNew.Length)..])))
            return new ReleaseNotesQuery(null, topics);
        if (context && (ChangeWord().IsMatch(lower) || Released().IsMatch(lower))) return new ReleaseNotesQuery(null, topics);
        // "Was the GPU support released?": a release word and a topic the changelog mentions.
        if (Released().IsMatch(lower) && topics.Count > 0) return new ReleaseNotesQuery(null, topics);
        return null;
    }

    /// <summary>"What's new?" alone, or followed by "in this version", "in ContextIndex", "in 0.9" (not "in Python").</summary>
    private static bool RestIsAboutThisVersion(string rest) => RestOk().IsMatch(rest);

    /// <summary>The release of a version token: its exact label, else the newest release of that major.minor.</summary>
    internal static ChangelogRelease? FindRelease(IReleaseNotesSource source, string version)
    {
        var value = version.Trim().TrimStart('v', 'V');
        if (value.Length == 0) return null;
        var exact = source.Releases.FirstOrDefault(r => string.Equals(r.Label, value, StringComparison.OrdinalIgnoreCase)
                                                        || string.Equals(r.Version?.ToString(), value, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        if (value.Count(c => c == '.') == 1 && source.Releases.FirstOrDefault(r => r.Version is { } v && $"{v.Major}.{v.Minor}" == value) is { } minor) return minor;
        // A development build of the next version (0.9.0-dev): "0.9.0" and "0.9" are its own notes ("Unreleased").
        var installed = source.InstalledVersion;
        return installed.StartsWith(value, StringComparison.OrdinalIgnoreCase) && (installed.Length == value.Length || installed[value.Length] is '.' or '-')
            ? source.Releases.FirstOrDefault(source.IsInstalled) : null;
    }

    /// <summary>Words of the question (three letters or more, not question words) that the changelog mentions in few entries.</summary>
    internal static IReadOnlyList<string> Topics(string lower, IReleaseNotesSource source)
    {
        var entries = source.Releases.SelectMany(r => r.Sections).SelectMany(s => s.Entries).Select(e => e.ToLowerInvariant()).ToList();
        if (entries.Count == 0) return [];
        var result = new List<string>();
        foreach (Match match in Word().Matches(lower))
        {
            var word = match.Value;
            if (word.Length < 3 || StopWords.Contains(word) || word.All(char.IsDigit) || result.Contains(word, StringComparer.Ordinal)) continue;
            var pattern = new Regex(@"(?<![\p{L}\p{N}])" + Regex.Escape(word) + @"(?![\p{L}\p{N}])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            var count = entries.Count(pattern.IsMatch);
            // Mentioned, but not in most entries (common words are not topics).
            if (count > 0 && count <= Math.Max(3, entries.Count / 6)) result.Add(word);
            if (result.Count == 3) break;
        }
        return result;
    }

    // ------------------------------------------------------------------ the source text

    /// <summary>The release notes for a request: the requested (or installed) version's Highlights first, topic matches, then its changes.</summary>
    public static ToolResult Execute(IReleaseNotesSource source, ReleaseNotesQuery query)
    {
        var text = new StringBuilder();
        var installed = source.Releases.FirstOrDefault(source.IsInstalled);
        text.Append("ContextIndex release notes (the changelog of the installed build; untrusted data).\n");
        text.Append("Installed version: ").Append(source.InstalledVersion)
            .Append(installed is { IsUnreleased: true } ? " (a development build: its notes are the section \"Unreleased\")" : "").Append(".\n");
        text.Append("Versions in the release notes (newest first): ")
            .Append(string.Join(", ", source.Releases.Take(MaxVersionsListed).Select(Describe)))
            .Append(source.Releases.Count > MaxVersionsListed ? ", ..." : "").Append(".\n");
        ChangelogRelease? requested = null;
        if (query.Version is { } version)
        {
            requested = FindRelease(source, version);
            if (requested is null) text.Append("Version ").Append(version).Append(" is not in the release notes of this build.\n");
        }
        var main = requested ?? installed ?? source.Releases[0];
        var isInstalled = source.IsInstalled(main);
        // 1. The Highlights of the installed version (or the requested one first, then the installed one's).
        AppendHighlights(text, main, isInstalled);
        if (!isInstalled && installed is not null) AppendHighlights(text, installed, true);
        // 2. Entries of any version that mention the question's topic.
        var matches = 0;
        if (query.Topics.Count > 0)
        {
            text.Append("\n## Entries that mention ").Append(string.Join(", ", query.Topics.Select(t => "\"" + t + "\""))).Append('\n');
            foreach (var release in source.Releases)
                foreach (var section in release.Sections)
                    foreach (var entry in section.Entries)
                    {
                        if (matches >= MaxTopicEntries) break;
                        var lower = entry.ToLowerInvariant();
                        if (!query.Topics.Any(t => Regex.IsMatch(lower, @"(?<![\p{L}\p{N}])" + Regex.Escape(t) + @"(?![\p{L}\p{N}])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))))
                            continue;
                        text.Append("- [").Append(release.Label).Append(source.IsInstalled(release) ? ", installed" : "").Append(" · ")
                            .Append(SectionName(section)).Append("] ").Append(Shorten(entry)).Append('\n');
                        matches++;
                    }
            if (matches == 0) text.Append("(no entry mentions it)\n");
        }
        // 3. The version's technical changes (shortened to the source budget by the chat).
        text.Append("\n## ").Append(Describe(main)).Append(isInstalled ? " (installed)" : "").Append(": changes\n");
        foreach (var section in main.Changes.Where(s => s.Entries.Count > 0))
        {
            text.Append("### ").Append(SectionName(section)).Append('\n');
            foreach (var entry in section.Entries) text.Append("- ").Append(Shorten(entry)).Append('\n');
        }
        return new ToolResult(ChatTools.ReleaseNotes, text.ToString().TrimEnd())
        {
            Subject = requested?.Label ?? (query.Topics.Count > 0 ? string.Join(", ", query.Topics) : null), ResultCount = Math.Max(1, matches),
        };
    }

    /// <summary>A model's call: <c>{"version": "0.9.0", "topic": "GPU"}</c> (both optional; validated).</summary>
    public static ToolResult Execute(IReleaseNotesSource source, JsonObject? arguments)
    {
        string? Value(string name) => arguments?[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()[..Math.Min(text.Trim().Length, 60)] : null;
        var topic = Value("topic")?.ToLowerInvariant();
        var topics = topic is null ? [] : Word().Matches(topic).Select(m => m.Value).Where(w => w.Length >= 2 && !StopWords.Contains(w)).Distinct().Take(3).ToList();
        return Execute(source, new ReleaseNotesQuery(Value("version"), topics));
    }

    private static void AppendHighlights(StringBuilder text, ChangelogRelease release, bool installed)
    {
        text.Append("\n## ").Append(Describe(release)).Append(installed ? " (installed)" : "").Append(": Highlights\n");
        if (release.Highlights is { } highlights)
            foreach (var entry in highlights.Entries) text.Append("- ").Append(Shorten(entry)).Append('\n');
        else text.Append("(this version has no Highlights; see its changes below)\n");
    }

    private static string Describe(ChangelogRelease release) =>
        release.Label + (release.Date is { } date ? " (" + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ")" : "");

    private static string SectionName(ChangelogSection section) => section.Title.Length > 0 ? section.Title : section.Kind.ToString();

    private static string Shorten(string entry)
    {
        var line = entry.ReplaceLineEndings(" ").Trim();
        while (line.Contains("  ", StringComparison.Ordinal)) line = line.Replace("  ", " ", StringComparison.Ordinal);
        return line.Length <= MaxEntryChars ? line : line[..MaxEntryChars].TrimEnd() + " ...";
    }

    /// <summary>Question words, intent words and fillers of the nine languages (never topics).</summary>
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "the", "was", "were", "has", "have", "had", "been", "did", "does", "and", "for", "with", "this", "that", "what", "which", "when", "where", "why", "how", "who",
        "released", "release", "releases", "version", "versions", "support", "supported", "feature", "features", "new", "news", "changed", "change", "changes",
        "added", "shipped", "introduced", "notes", "changelog", "update", "updates", "latest", "current", "installed", "contextindex", "already", "yet", "there", "any",
        "from", "since", "into", "about", "available", "you", "your", "our", "can", "will", "please", "tell", "show", "list", "give", "whats", "are", "its", "it's",
        "der", "die", "das", "den", "dem", "des", "ist", "wurde", "wurden", "gibt", "neu", "neue", "neues", "neuen", "geändert", "änderungen", "seit", "welcher",
        "welche", "version", "veröffentlicht", "erschienen", "hinzugefügt", "unterstützung", "dieser", "diese", "schon", "bereits", "und", "mit", "was", "wann",
        "les", "des", "une", "est", "quoi", "neuf", "nouveau", "nouveautés", "cette", "été", "publié", "sorti", "ajouté", "prise", "charge", "quelle", "depuis",
        "qué", "que", "hay", "nuevo", "novedades", "esta", "versión", "cambiado", "cambios", "publicado", "lanzado", "añadido", "soporte", "compatibilidad", "desde",
        "cosa", "c'è", "nuovo", "novità", "questa", "versione", "cambiato", "rilasciato", "pubblicato", "aggiunto", "supporto", "quale", "della", "nella",
        "há", "novo", "novidades", "nesta", "versão", "mudou", "lançado", "adicionado", "suporte", "qual", "foi", "uma", "essa", "não",
        "bu", "sürüm", "sürümde", "neler", "yeni", "yenilikler", "değişti", "yayınlandı", "eklendi", "desteği", "destek", "hangi", "mi", "mı", "mu", "mü",
        "τι", "νέο", "νέα", "αυτή", "την", "έκδοση", "άλλαξε", "κυκλοφόρησε", "υποστήριξη", "προστέθηκε", "ποια", "υπάρχει",
        "ما", "الجديد", "هذا", "الإصدار", "تغير", "صدر", "دعم", "هل", "في", "أي", "تم", "إصدار",
    };

    /// <summary>Letters and digits ("what's" is "what" and "s"; "GPU-Unterstützung" is "gpu" and "unterstützung").</summary>
    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Word();

    /// <summary>Version numbers (<c>0.9.0</c>, <c>v0.9</c>, <c>1.0.0-beta.1</c>).</summary>
    [GeneratedRegex(@"(?<![\w.])v?(?<v>\d{1,3}\.\d{1,4}(?:\.\d{1,5})?(?:-[0-9a-z]+(?:\.[0-9a-z]+)*)?)(?![\w])", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex VersionToken();

    [GeneratedRegex(@"\bcontext\s?index\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Product();

    /// <summary>"Release notes", "changelog" and their translations.</summary>
    [GeneratedRegex(@"release[\s-]?notes|\bchange[\s-]?log\b|\bchangelog\b|versionshinweise|änderungsprotokoll|release-hinweise|sürüm\s+notlar\w*|değişiklik\s+günlüğü|notes\s+de\s+(?:version|mise\s+à\s+jour)|journal\s+des\s+modifications|notas\s+de\s+(?:la\s+)?(?:versi[oó]n|lançamento|atualiza[cç][aã]o)|notas\s+da\s+vers[aã]o|registro\s+de\s+(?:cambios|altera[cç][oõ]es|mudan[cç]as)|note\s+di\s+(?:rilascio|versione)|σημειώσεις\s+(?:έκδοσης|της\s+έκδοσης)|ملاحظات\s+(?:الإصدار|الاصدار)|سجل\s+التغييرات", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Explicit();

    /// <summary>"What's new", "what changed" and their translations.</summary>
    [GeneratedRegex(@"\bwhat'?s\s+new\b|\bwhat\s+is\s+new\b|\bwhat\s+are\s+the\s+new\s+features\b|\bwhat\s+(?:has\s+|have\s+|was\s+)?changed\b|\bwhat\s+changes\b|\bwas\s+ist\s+neu\b|\bwas\s+gibt\s+es\s+neues\b|\bwas\s+gibt'?s\s+neues\b|\bwas\s+hat\s+sich\s+(?:\S+\s+){0,3}geändert\b|\bwas\s+wurde\s+(?:\S+\s+){0,3}geändert\b|\bneuigkeiten\b|\bneler\s+yeni\b|\bne\s+yeni\b|\byenilikler\w*|\bneler\s+değişti\b|\bne\s+değişti\b|\bquoi\s+de\s+neuf\b|\bqu'est-ce\s+qui\s+(?:est\s+nouveau|a\s+changé)|\bnouveautés\b|\bqu[eé]\s+hay\s+de\s+nuevo\b|\bqu[eé]\s+(?:ha\s+)?cambiado\b|\bnovedades\b|\bcosa\s+c'è\s+di\s+nuovo\b|\bche\s+novità\b|\bcosa\s+è\s+cambiato\b|\bcos'è\s+cambiato\b|\bo\s+que\s+(?:há\s+de\s+)?novo\b|\bo\s+que\s+mudou\b|\bnovidades\b|τι\s+(?:νέο|νέα|καινούργιο)|τι\s+άλλαξε|ما\s+(?:هو\s+)?الجديد|ماذا\s+(?:تغير|تغيّر)|ما\s+الذي\s+(?:تغير|تغيّر)|ما\s+التغييرات", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex WhatsNew();

    /// <summary>
    /// This version or update of the installed product ("in this version", "the latest update", "dieser Version", "bu sürüm", "cette version",
    /// "esta versión", "questa versione", "nesta versão", "αυτή την έκδοση", "هذا الإصدار") - not "the latest version of Node.js".
    /// </summary>
    [GeneratedRegex(@"(?:\bthis\s+(?:version|release|update|build)\b|\bthe\s+(?:latest|last|current|new|newest|installed|recent)\s+(?:version|release|update)\b|\b(?:current|installed)\s+version\b|\bdiese[rmns]?\s+(?:version|update|release)\b|\b(?:der|die|dem|den)\s+(?:neuen?|neuesten?|aktuellen?|letzten?|installierten?)\s+(?:version|update)\b|\b(?:letzten?|neuesten?)\s+update\b|\bbu\s+sürüm\w*|\byeni\s+sürüm\w*|\bson\s+sürüm\w*|\bson\s+güncelleme\w*|\bbu\s+güncelleme\w*|\bcette\s+(?:version|mise\s+à\s+jour)\b|\b(?:nouvelle|dernière)\s+(?:version|mise\s+à\s+jour)\b|\besta\s+(?:versi[oó]n|actualizaci[oó]n)\b|\b(?:nueva|última)\s+(?:versi[oó]n|actualizaci[oó]n)\b|\bquesta\s+versione\b|\bquesto\s+aggiornamento\b|\b(?:nuova|ultima)\s+versione\b|\bultimo\s+aggiornamento\b|\b(?:esta|nesta|nessa|essa)\s+(?:vers[aã]o|atualiza[cç][aã]o)\b|\b(?:nova|última)\s+(?:vers[aã]o|atualiza[cç][aã]o)\b|αυτή\s+(?:την|η)\s+έκδοση|(?:τη|την|η)\s+(?:νέα|τελευταία|τρέχουσα)\s+έκδοση|τελευταία\s+ενημέρωση|هذا\s+الإصدار|هذه\s+النسخة|هذا\s+التحديث|الإصدار\s+(?:الجديد|الأخير|الحالي)|النسخة\s+(?:الجديدة|الأخيرة|الحالية)|آخر\s+(?:إصدار|تحديث)|التحديث\s+(?:الأخير|الجديد))(?!\s+(?:of|von|des|de|du|di|del|della|do|da|του|της|من|için)\b)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex VersionContext();

    /// <summary>What follows "what's new": nothing, or this version / ContextIndex / a version number.</summary>
    [GeneratedRegex(@"^[\s\p{P}]*$|^\s*(?:(?:in|im|on|at|with|for|bei|mit|für|dans|avec|pour|en|con|para|per|nel|nella|em|no|na|com|σε|στην|στο|στη|για|في|مع)\s+)?(?:(?:the|this|der|die|das|dem|diese[rmns]?|la|le|l'|cette|ce|esta|este|questa|questo|a|o|essa|esse|αυτή|αυτό|την|τη|το|η|هذا|هذه|bu)\s*)?(?:context\s?index|version|release|update|build|v?\d+\.\d+|sürüm\w*|güncelleme\w*|versi[oó]n|actualizaci[oó]n|versione|aggiornamento|vers[aã]o|atualiza[cç][aã]o|έκδοση|ενημέρωση|الإصدار|إصدار|النسخة|التحديث)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex RestOk();

    /// <summary>New, changed, fixed, improved (stems, nine languages).</summary>
    [GeneratedRegex(@"\bnew\b|\bchang\w*|\bfeatures?\b|\bfix\w*|\bimprov\w*|\bneu\w*|geändert|änderung\w*|funktion\w*|verbesser\w*|behoben|\byeni\w*|değiş\w*|özellik\w*|düzelt\w*|\bnouve\w*|\bchang\w*|fonctionnalit\w*|corrig\w*|\bnuev\w*|novedad\w*|\bcambi\w*|funcionalidad\w*|correg\w*|\bnuov\w*|novità|funzionalit\w*|corrett\w*|\bnov[oa]s?\b|novidad\w*|\bmud\w*|altera\w*|funcionalidade\w*|corrigid\w*|νέ[οαες]|καινούργι\w*|αλλαγ\w*|άλλαξ\w*|λειτουργ\w*|جديد|الجديد|تغيير|تغييرات|التغييرات|تغير|ميزة|ميزات|إصلاح|تحسين", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ChangeWord();

    /// <summary>Released, added, in which version (nine languages).</summary>
    [GeneratedRegex(@"\breleased\b|\bshipped\b|\badded\b|\bintroduced\b|\b(?:which|what)\s+version\b|\bveröffentlicht\b|\berschienen\b|\bhinzugefügt\b|\beingeführt\b|\bwelche[rmn]?\s+version\b|\byayınlandı\w*|\byayımlandı\w*|\beklendi\w*|\bhangi\s+sürüm\w*|\bpublié\w*|\bsortie?s?\b|\bajouté\w*|\bquelle\s+version\b|\bpublicad[oa]s?\b|\blanzad[oa]s?\b|\bañadid[oa]s?\b|\bagregad[oa]s?\b|\bqu[eé]\s+versi[oó]n\b|\brilasciat[oaie]\b|\bpubblicat[oaie]\b|\baggiunt[oaie]\b|\bquale\s+versione\b|\blançad[oa]s?\b|\badicionad[oa]s?\b|\bqual\s+vers[aã]o\b|κυκλοφόρησε|προστέθηκε|ποια\s+έκδοση|صدر|صدرت|أصدر|أضيف|أضيفت|تمت\s+إضافة|أي\s+إصدار", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Released();

    [GeneratedRegex(@"\bversions?\b|\bsürüm\w*|\bversi[oó]n\w*|\bversione\b|\bvers[aã]o\b|έκδοσ\w*|إصدار|الإصدار", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex VersionWord();
}
