// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat.Rag;

namespace ContextIndex.Modules.Chat.Tools;

/// <summary>
/// ContextIndex's own documentation (the docs-site pages embedded in the build), searched in memory. Registered by every host; public to
/// every signed-in user (no project is read).
/// </summary>
public interface IDocumentationSearch
{
    /// <summary>
    /// The sections that match the words of <paramref name="query"/>, best first: of <paramref name="language"/> (a UI language code; an
    /// unknown one is English), of English when that language has no match.
    /// </summary>
    IReadOnlyList<DocumentationSection> Search(string query, string? language, int limit);
}

/// <summary>A section of a documentation page.</summary>
/// <param name="Title">"Page › Heading" in the page's language.</param>
/// <param name="Url">Its address on the documentation site (empty when the documentation links are switched off).</param>
/// <param name="Text">The section as plain Markdown.</param>
public sealed record DocumentationSection(string Title, string Url, string Text);

/// <summary>The names of the dashboard's pages and settings in a UI language, registered by the web host.</summary>
public interface IDashboardNames
{
    IReadOnlyList<string> Names(string language);
}

/// <summary>
/// The read-only documentation source of the chat (<see cref="ChatTools.Documentation"/>): a question about ContextIndex or its dashboard is
/// recognized deterministically in the nine UI languages and answered from the product documentation, with links to the pages, as a
/// <c>D#</c> source attributed as "Documentation". Questions about the user's own code are never recognized.
/// </summary>
public static partial class DocumentationTool
{
    public const int MaxSections = 3;
    private const int MaxSectionChars = 1400;

    /// <summary>The signature offered to models that call tools themselves.</summary>
    public static ChatToolDefinition Definition { get; } = new(ChatTools.Documentation, new JsonObject
    {
        ["type"] = "function",
        ["function"] = new JsonObject
        {
            ["name"] = ChatTools.Documentation,
            ["description"] = "ContextIndex's own documentation (how ContextIndex and its dashboard work: pages, settings, features). Only for questions about ContextIndex, never about the user's code.",
            ["parameters"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["query"] = new JsonObject { ["type"] = "string", ["description"] = "Words to look for, e.g. add a project." },
                },
                ["required"] = new JsonArray("query"),
            },
        },
    }.ToJsonString());

    // ------------------------------------------------------------------ recognizing the question

    /// <summary>
    /// True when the question is about ContextIndex or its dashboard: it names the product, "this dashboard" or "the settings page", or a
    /// page or setting of the dashboard (<paramref name="names"/>) together with a word of the user interface. A question with code in it,
    /// about the user's own code or projects, or about other software is not. A regular expression timeout means "no".
    /// </summary>
    public static bool Asks(string question, string language, IDashboardNames? names)
    {
        // ponytail: keyword heuristic. A question it misses is answered as before; a model that calls tools can still ask for the pages.
        if (string.IsNullOrWhiteSpace(question)) return false;
        var text = KeywordText.Normalize(question.Length > 1000 ? question[..1000] : question);
        try
        {
            if (CodeSignal().IsMatch(text)) return false;
            var lower = text.ToLowerInvariant().Replace('’', '\'');
            if (Product().IsMatch(lower)) return true;
            if (ProjectQuestionRouter.AsksAboutOwnProjects(question) || OtherSoftware().IsMatch(lower) || OwnCode().IsMatch(lower)) return false;
            if (ThisDashboard().IsMatch(lower)) return true;
            if (names is null) return false;
            var where = WhereQuestion().IsMatch(lower);
            if (!where && !UiCue().IsMatch(lower)) return false;
            var known = language == "en" ? names.Names("en") : [.. names.Names(language), .. names.Names("en")];
            foreach (var name in known)
            {
                var phrase = KeywordText.Normalize(name).ToLowerInvariant().Replace('’', '\'').Trim();
                if (phrase.Length < 3 || !ContainsPhrase(lower, phrase, language)) continue;
                // The interface word must not be the name itself ("app settings in .NET"): "where is ..." alone only counts for a name of
                // several words or a long compound ("Systemmonitor").
                if (UiCue().IsMatch(lower.Replace(phrase, " ", StringComparison.Ordinal)) || (where && (phrase.Contains(' ') || phrase.Length >= 12))) return true;
            }
            return false;
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static bool ContainsPhrase(string text, string phrase, string language)
    {
        // Arabic joins articles and prepositions to the word, Turkish appends suffixes: no word boundary there.
        var arabic = phrase.Any(c => c is >= '\u0600' and <= '\u06FF');
        for (var index = text.IndexOf(phrase, StringComparison.Ordinal); index >= 0; index = text.IndexOf(phrase, index + 1, StringComparison.Ordinal))
        {
            var end = index + phrase.Length;
            if (arabic || ((index == 0 || !char.IsLetterOrDigit(text[index - 1])) && (language == "tr" || end >= text.Length || !char.IsLetterOrDigit(text[end]))))
                return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ the source

    /// <summary>The sections for a query as a tool result: each with its title, its link and its text.</summary>
    public static ToolResult Execute(IDocumentationSearch documentation, string query, string language)
    {
        var sections = documentation.Search(query, language, MaxSections);
        if (sections.Count == 0)
            return new ToolResult(ChatTools.Documentation, "The ContextIndex documentation has no page about this question.");
        var text = new StringBuilder("Sections of the ContextIndex documentation that match the question:\n");
        foreach (var section in sections)
        {
            text.Append("\n## ").Append(section.Title).Append('\n');
            if (section.Url.Length > 0) text.Append("Link: ").Append(section.Url).Append('\n');
            text.Append('\n').Append(section.Text.Length <= MaxSectionChars ? section.Text : section.Text[..MaxSectionChars] + " …").Append('\n');
        }
        return new ToolResult(ChatTools.Documentation, text.ToString().TrimEnd()) { Subject = sections[0].Title, ResultCount = sections.Count };
    }

    /// <summary>A model's own call: <c>{"query": "..."}</c>.</summary>
    public static ToolResult Execute(IDocumentationSearch documentation, JsonObject? arguments, string language)
    {
        var query = arguments?["query"] is JsonValue value && value.TryGetValue<string>(out var words) ? words.Trim() : "";
        return query.Length == 0
            ? new ToolResult(ChatTools.Documentation, "Error: the argument \"query\" is required.") { Error = "missing query" }
            : Execute(documentation, query.Length > 500 ? query[..500] : query, language);
    }

    /// <summary>The page links of a documentation source's text (title and address, as <see cref="Execute(IDocumentationSearch, string, string)"/> writes them).</summary>
    public static IReadOnlyList<(string Title, string Url)> Links(string text)
    {
        try { return LinkLine().Matches(text).Select(m => (m.Groups["title"].Value, m.Groups["url"].Value)).Distinct().ToList(); }
        catch (RegexMatchTimeoutException) { return []; }
    }

    [GeneratedRegex(@"^## (?<title>[^\n]+)\nLink: (?<url>https?://[^\s""<>]+)$", RegexOptions.Multiline | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex LinkLine();

    [GeneratedRegex(@"\bcontext[\s-]?index\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Product();

    /// <summary>Code in the question (case sensitive): backticks, source file names, calls and type names.</summary>
    [GeneratedRegex(@"`|\b[\w/\\.-]+\.(?:cs|razor|cshtml|ts|tsx|jsx|py|java|kt|go|rs|rb|php|swift|cpp|hpp|sql|csproj|sln)\b|\b\w+\(\)|\b[A-Z][a-z0-9]+[A-Za-z0-9]*(?:Service|Controller|Repository|Manager|Handler|Factory|Exception|Dto|Tests?)\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex CodeSignal();

    [GeneratedRegex(@"\b(?:react|angular|vue|svelte|blazor|django|flask|rails|laravel|wpf|winforms|maui|flutter|android|grafana|kibana|power\s?bi|jira|wordpress|shopify|salesforce|excel|visual\s+studio|vs\s*code|vscode|intellij)\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex OtherSoftware();

    [GeneratedRegex(@"\b(?:my|our)\s+(?:own\s+)?(?:code|class|app|application|website|site|component|function|method|file)\b|\bthis\s+(?:code|class|function|method|component)\b|\b(?:mein|unser)\w*\s+(?:code|klasse|app|anwendung|webseite|komponente|funktion|methode|datei)\b|\b(?:mon|ma|mes|notre)\s+(?:code|classe|appli\w*|site|composant|fonction|fichier)\b|\b(?:mi|mis|nuestr[oa])\s+(?:código|clase|aplicación|app|sitio|componente|función|archivo)\b|\b(?:il\s+mio|la\s+mia|mio|mia)\s+(?:codice|classe|applicazione|app|sito|componente|funzione|file)\b|\b(?:meu|minha|noss[oa])\s+(?:código|classe|aplicação|app|site|componente|função|arquivo|ficheiro)\b|\b(?:kodum|sınıfım|uygulamam|projem)\w*|(?:κώδικ\w*|κλάση|εφαρμογή|αρχείο)\s+μου|الخاص(?:ة)?\s+بي|كودي|تطبيقي|مشروعي|ملفي", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex OwnCode();

    [GeneratedRegex(@"\b(?:the|this)\s+dashboard\b|\b(?:in|on)\s+this\s+app(?:lication)?\b|\b(?:the|this)\s+settings\s+page\b|\b(?:das|dem|des|im|diesem|dieses)\s+dashboard\b|\bdiese[rn]?\s+app\b|\beinstellungsseite\b|\b(?:le|ce|au|du)\s+tableau\s+de\s+bord\b|\bcette\s+appli(?:cation)?\b|\bpage\s+des\s+(?:paramètres|réglages)\b|\b(?:el|este|al|del)\s+(?:panel\s+de\s+control|panel|dashboard)\b|\besta\s+aplicación\b|\bpágina\s+de\s+(?:ajustes|configuración)\b|\b(?:la|questa|nella|sulla|della)\s+dashboard\b|\bquesta\s+app\b|\bpagina\s+delle\s+impostazioni\b|\b(?:o|este|no|neste|do|deste)\s+(?:painel|dashboard)\b|\b(?:este|neste)\s+(?:app|aplicativo)\b|\bpágina\s+de\s+(?:configurações|definições)\b|\b(?:kontrol|gösterge)\s+paneli\w*|\bbu\s+uygulama\w*|\bayarlar\s+sayfa\w*|πίνακα[ς]?\s+ελέγχου|αυτή\w*\s+την\s+εφαρμογή|σελίδα\s+ρυθμίσεων|لوحة\s+(?:التحكم|المعلومات)|هذا\s+التطبيق|صفحة\s+الإعدادات", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ThisDashboard();

    [GeneratedRegex(@"\b(?:page|tab|button|menu|sidebar|settings?|section|dialog|screen|seite|registerkarte|reiter|schaltfläche|knopf|menü|seitenleiste|einstellung(?:en)?|abschnitt|onglet|bouton|paramètres?|réglages|página|pestaña|botón|menú|ajustes|configuración|sección|pagina|scheda|pulsante|impostazion[ei]|sezione|aba|guia|botão|configurações|definições|seção|secção|sayfa\w*|sekme\w*|düğme\w*|buton\w*|menü\w*|ayar\w*|bölüm\w*|σελίδα|καρτέλα|κουμπί|μενού|ρυθμίσεις|ρύθμιση|ενότητα)\b|(?<!\p{L})[وبلف]?(?:ال)?(?:صفحة|تبويب|زر|قائمة|إعدادات|قسم|شاشة)(?!\p{L})", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex UiCue();

    [GeneratedRegex(@"\b(?:where|how\s+do\s+i\s+(?:open|find|get\s+to)|wo|où|dónde|donde|dove|onde|nerede|πού)\b|أين|وين", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex WhereQuestion();
}
