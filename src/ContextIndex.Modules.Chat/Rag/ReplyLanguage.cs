// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Chat.Rag;

/// <summary>Which language an answer is written in, and why (shown nowhere; used for the prompt and tests).</summary>
public sealed record ReplyLanguageChoice(string Language, string Reason)
{
    /// <summary>The user asked for this language in this or an earlier message of the conversation.</summary>
    public const string Requested = "requested";
    /// <summary>The language of the question is clearly identifiable.</summary>
    public const string Question = "question";
    /// <summary>The question is short or ambiguous ("hi", "ok"): the user's UI language.</summary>
    public const string Interface = "ui";
}

/// <summary>
/// The language rule of the chat: (1) a language the user explicitly asked for ("answer in English", "auf Deutsch bitte", "بالعربية") is
/// kept for the rest of the conversation until the user asks for another one; (2) otherwise the language of the question when it is clearly
/// identifiable (a non-Latin script, or enough distinctive words); (3) short or ambiguous messages (greetings, "ok", code) use the user's
/// current UI language. Detection is deterministic and offline (scripts, function words and diacritics; no model involved).
/// </summary>
public static partial class ReplyLanguage
{
    /// <summary>English names used in the prompt ("Answer in German").</summary>
    public static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["en"] = "English", ["de"] = "German", ["ar"] = "Arabic", ["el"] = "Greek", ["es"] = "Spanish", ["fr"] = "French", ["it"] = "Italian",
        ["pt"] = "Portuguese", ["tr"] = "Turkish", ["nl"] = "Dutch", ["pl"] = "Polish", ["ru"] = "Russian", ["uk"] = "Ukrainian", ["fa"] = "Persian",
        ["he"] = "Hebrew", ["zh"] = "Chinese", ["ja"] = "Japanese", ["ko"] = "Korean", ["hi"] = "Hindi", ["th"] = "Thai",
    };

    private static readonly Dictionary<string, HashSet<string>> FunctionWords = new(StringComparer.Ordinal)
    {
        ["en"] = Set("the", "is", "are", "was", "what", "how", "which", "where", "why", "and", "of", "to", "does", "do", "for", "with", "an", "on", "when",
            "who", "can", "could", "would", "should", "you", "your", "my", "me", "i", "it", "this", "that", "there", "have", "has", "many", "much", "please",
            "explain", "describe", "show", "tell", "give", "see", "about", "from", "all", "any", "not", "be", "will", "if", "or", "in"),
        ["de"] = Set("der", "die", "das", "und", "ist", "sind", "nicht", "wie", "was", "welche", "welcher", "welches", "wo", "warum", "wieso", "ich", "du",
            "für", "mit", "eine", "ein", "einen", "auf", "wird", "werden", "können", "kann", "gibt", "es", "im", "dem", "den", "des", "zu", "von", "bei",
            "wann", "wer", "wofür", "erkläre", "beschreibe", "zeige", "funktioniert", "passiert", "mein", "meine", "meinen", "viele", "bitte", "hast", "habe",
            "mir", "mich", "dir", "auch", "noch", "oder", "aber", "nur", "sich", "uns", "kannst", "siehst", "geht", "geht's", "gehts"),
        ["fr"] = Set("le", "la", "les", "et", "est", "sont", "une", "des", "du", "pour", "avec", "dans", "que", "qui", "quoi", "comment", "pourquoi", "où",
            "je", "tu", "vous", "mon", "mes", "ce", "cette", "pas", "combien", "quel", "quelle", "quels", "peux", "pouvez", "fichiers", "projets", "sur", "au"),
        ["es"] = Set("el", "los", "las", "es", "son", "una", "uno", "del", "para", "con", "que", "qué", "cómo", "como", "por", "dónde", "cuántos", "cuántas",
            "yo", "tú", "usted", "mis", "este", "esta", "pero", "muy", "puedes", "hay", "proyectos", "archivos", "y", "al", "lo"),
        ["it"] = Set("il", "lo", "gli", "le", "è", "sono", "una", "uno", "del", "della", "per", "con", "che", "come", "perché", "dove", "quanti", "quante",
            "io", "tu", "mio", "miei", "questo", "questa", "non", "puoi", "ci", "progetti", "file", "e", "di", "nel"),
        ["pt"] = Set("o", "os", "as", "é", "são", "uma", "um", "do", "da", "dos", "das", "para", "com", "que", "como", "porque", "onde", "quantos", "quantas",
            "eu", "você", "meu", "meus", "minha", "este", "esta", "não", "pode", "há", "projetos", "arquivos", "e", "em", "no", "na"),
        ["tr"] = Set("ve", "bir", "bu", "şu", "ne", "nasıl", "neden", "nerede", "kaç", "mı", "mi", "mu", "mü", "için", "ile", "ben", "sen", "benim",
            "projelerim", "projeler", "dosya", "dosyalar", "var", "yok", "değil", "lütfen", "hangi", "kadar", "gibi"),
        ["nl"] = Set("de", "het", "een", "en", "is", "zijn", "niet", "hoe", "wat", "welke", "waar", "waarom", "ik", "jij", "mijn", "voor", "met", "van",
            "op", "kun", "kan", "hoeveel", "bestanden", "projecten"),
    };

    /// <summary>Greetings and acknowledgements used in many languages: never decide the language on their own.</summary>
    private static readonly HashSet<string> Ambiguous = Set("hi", "hello", "hey", "hallo", "ok", "okay", "k", "yes", "no", "yeah", "yep", "nope", "thanks",
        "thank", "thx", "ty", "cool", "nice", "great", "super", "test", "testing", "ping", "yo", "sup", "lol", "hmm", "ah", "oh", "bye", "ciao", "salut", "hola",
        "servus", "moin", "please", "sorry", "good", "morning", "evening", "you", "u", "there", "again", "help");

    /// <summary>Single words that identify a language even in a one-word message.</summary>
    private static readonly Dictionary<string, string> Distinctive = new(StringComparer.OrdinalIgnoreCase)
    {
        ["danke"] = "de", ["bitte"] = "de", ["tschüss"] = "de", ["guten"] = "de", ["morgen"] = "de", ["moin"] = "de",
        ["bonjour"] = "fr", ["bonsoir"] = "fr", ["merci"] = "fr", ["oui"] = "fr",
        ["gracias"] = "es", ["buenos"] = "es", ["buenas"] = "es", ["¿qué"] = "es",
        ["grazie"] = "it", ["buongiorno"] = "it", ["buonasera"] = "it",
        ["obrigado"] = "pt", ["obrigada"] = "pt", ["olá"] = "pt", ["bom"] = "pt",
        ["merhaba"] = "tr", ["teşekkürler"] = "tr", ["teşekkür"] = "tr", ["selam"] = "tr", ["günaydın"] = "tr",
        ["hoi"] = "nl", ["bedankt"] = "nl", ["dank"] = "nl",
    };

    private static HashSet<string> Set(params string[] words) => new(words, StringComparer.OrdinalIgnoreCase);

    /// <summary>The language for the answer (see the type's rules).</summary>
    /// <param name="question">The current question.</param>
    /// <param name="earlierQuestions">Earlier questions of the conversation, newest first.</param>
    /// <param name="uiLanguage">The user's UI culture (two-letter code; null or unknown: English).</param>
    public static ReplyLanguageChoice Resolve(string question, IEnumerable<string> earlierQuestions, string? uiLanguage)
    {
        if (ExplicitRequest(question) is { } now) return new ReplyLanguageChoice(now, ReplyLanguageChoice.Requested);
        var detected = Detect(question);
        // A request made earlier in the conversation stays in force ("answer in English" ... later questions in English or German).
        foreach (var earlier in earlierQuestions)
            if (ExplicitRequest(earlier) is { } requested) return new ReplyLanguageChoice(requested, ReplyLanguageChoice.Requested);
        if (detected is not null) return new ReplyLanguageChoice(detected, ReplyLanguageChoice.Question);
        return new ReplyLanguageChoice(Normalize(uiLanguage) ?? "en", ReplyLanguageChoice.Interface);
    }

    /// <summary>Two-letter code of a culture name ("de-CH" → "de"); null when unknown.</summary>
    public static string? Normalize(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture)) return null;
        var code = culture.Trim().Split('-', '_')[0].ToLowerInvariant();
        return Names.ContainsKey(code) ? code : null;
    }

    /// <summary>The prompt name of a language code ("de" → "German"); unknown codes: the language of the user's message.</summary>
    public static string NameOf(string? language) =>
        language is not null && Names.TryGetValue(language, out var name) ? name : "the language of the user's last message";

    /// <summary>The language of a text when it is clearly identifiable, otherwise null (short, ambiguous, code, numbers).</summary>
    public static string? Detect(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        // Code blocks and inline code say nothing about the language of the question.
        var prose = CodeLike().Replace(text, " ");
        if (Script(prose) is { } script) return script;
        var words = Word().Matches(prose).Select(m => m.Value).Where(w => !w.All(char.IsDigit)).ToList();
        if (words.Count == 0) return null;
        var meaningful = words.Where(w => !Ambiguous.Contains(w)).ToList();
        foreach (var word in meaningful)
            if (Distinctive.TryGetValue(word, out var language) && meaningful.Count <= 3) return language;
        if (meaningful.Count == 0) return null;

        var scores = FunctionWords.ToDictionary(p => p.Key, p => (double)meaningful.Count(p.Value.Contains), StringComparer.Ordinal);
        // Letters that only some of the languages use.
        void Hint(string language, double weight) => scores[language] += weight;
        if (prose.Any(c => c is 'ß')) Hint("de", 3);
        if (prose.Any(c => c is 'ä' or 'Ä')) Hint("de", 2);
        if (prose.Any(c => c is 'ö' or 'ü' or 'Ö' or 'Ü')) { Hint("de", 1.5); Hint("tr", 1); }
        if (prose.Any(c => c is 'ı' or 'ğ' or 'ş' or 'İ' or 'Ş' or 'Ğ')) Hint("tr", 3);
        if (prose.Any(c => c is 'ñ' or '¿' or '¡')) Hint("es", 3);
        if (prose.Any(c => c is 'ã' or 'õ')) Hint("pt", 3);
        if (prose.Any(c => c is 'ç')) { Hint("fr", 0.5); Hint("pt", 0.5); Hint("tr", 0.5); }
        if (prose.Any(c => c is 'è' or 'ê' or 'à' or 'ù' or 'û' or 'ô' or 'î' or 'œ')) { Hint("fr", 1); Hint("it", 0.5); }
        if (prose.Any(c => c is 'ì' or 'ò')) Hint("it", 1.5);
        var ranked = scores.OrderByDescending(s => s.Value).ToList();
        var best = ranked[0];
        var second = ranked[1].Value;
        // Two short words ("my projects") are not enough; one strong signal (diacritics) plus a function word is.
        var required = meaningful.Count <= 2 ? 2.0 : 1.5;
        if (best.Value < required || best.Value - second < 1) return null;
        return best.Key;
    }

    /// <summary>A language the message explicitly asks the assistant to use, or null.</summary>
    public static string? ExplicitRequest(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var value = text.Trim();
        if (value.Length > 400) value = value[..400];
        foreach (var (pattern, names) in Requests)
        {
            Match match;
            // A timeout (very long input on a busy machine) means "no request recognized", never a failed answer.
            try { match = pattern.Match(value); }
            catch (RegexMatchTimeoutException) { continue; }
            if (!match.Success) continue;
            var name = match.Groups["lang"].Value.ToLower(CultureInfo.InvariantCulture);
            if (names.TryGetValue(name, out var code)) return code;
        }
        return null;
    }

    private static string? Script(string text)
    {
        int letters = 0, arabic = 0, persian = 0, greek = 0, cyrillic = 0, ukrainian = 0, hebrew = 0, han = 0, kana = 0, hangul = 0, devanagari = 0, thai = 0;
        foreach (var c in text)
        {
            if (!char.IsLetter(c)) continue;
            letters++;
            switch (c)
            {
                case >= '؀' and <= 'ۿ' or >= 'ݐ' and <= 'ݿ' or >= 'ﭐ' and <= '﷿' or >= 'ﹰ' and <= '﻿':
                    arabic++;
                    if (c is 'پ' or 'چ' or 'ژ' or 'گ' or 'ک' or 'ی') persian++;
                    break;
                case >= 'Ͱ' and <= 'Ͽ' or >= 'ἀ' and <= '῿': greek++; break;
                case >= 'Ѐ' and <= 'ӿ':
                    cyrillic++;
                    if (c is 'і' or 'ї' or 'є' or 'ґ' or 'І' or 'Ї' or 'Є' or 'Ґ') ukrainian++;
                    break;
                case >= '֐' and <= '׿': hebrew++; break;
                case >= '぀' and <= 'ヿ': kana++; break;
                case >= '가' and <= '힯' or >= 'ᄀ' and <= 'ᇿ': hangul++; break;
                case >= '一' and <= '鿿' or >= '㐀' and <= '䶿': han++; break;
                case >= 'ऀ' and <= 'ॿ': devanagari++; break;
                case >= '฀' and <= '๿': thai++; break;
            }
        }
        if (letters < 2) return null;
        bool Major(int count) => count >= 2 && count * 2 >= letters;
        if (Major(arabic)) return persian * 3 > arabic ? "fa" : "ar";
        if (Major(greek)) return "el";
        if (Major(cyrillic)) return ukrainian > 0 ? "uk" : "ru";
        if (Major(hebrew)) return "he";
        if (kana >= 1 && Major(kana + han)) return "ja";
        if (Major(hangul)) return "ko";
        if (Major(han)) return "zh";
        if (Major(devanagari)) return "hi";
        if (Major(thai)) return "th";
        return null;
    }

    private static readonly IReadOnlyList<(Regex Pattern, IReadOnlyDictionary<string, string> Names)> Requests =
    [
        (EnglishRequest(), Map(("english", "en"), ("german", "de"), ("arabic", "ar"), ("greek", "el"), ("spanish", "es"), ("french", "fr"), ("italian", "it"),
            ("portuguese", "pt"), ("turkish", "tr"), ("dutch", "nl"), ("polish", "pl"), ("russian", "ru"), ("ukrainian", "uk"), ("persian", "fa"), ("farsi", "fa"),
            ("hebrew", "he"), ("chinese", "zh"), ("japanese", "ja"), ("korean", "ko"), ("hindi", "hi"), ("thai", "th"))),
        (GermanRequest(), Map(("englisch", "en"), ("deutsch", "de"), ("arabisch", "ar"), ("griechisch", "el"), ("spanisch", "es"), ("französisch", "fr"),
            ("italienisch", "it"), ("portugiesisch", "pt"), ("türkisch", "tr"), ("niederländisch", "nl"), ("polnisch", "pl"), ("russisch", "ru"))),
        (FrenchRequest(), Map(("anglais", "en"), ("allemand", "de"), ("arabe", "ar"), ("grec", "el"), ("espagnol", "es"), ("français", "fr"), ("francais", "fr"),
            ("italien", "it"), ("portugais", "pt"), ("turc", "tr"))),
        (SpanishRequest(), Map(("inglés", "en"), ("ingles", "en"), ("alemán", "de"), ("aleman", "de"), ("árabe", "ar"), ("arabe", "ar"), ("griego", "el"),
            ("español", "es"), ("espanol", "es"), ("francés", "fr"), ("frances", "fr"), ("italiano", "it"), ("portugués", "pt"), ("portugues", "pt"), ("turco", "tr"))),
        (ItalianRequest(), Map(("inglese", "en"), ("tedesco", "de"), ("arabo", "ar"), ("greco", "el"), ("spagnolo", "es"), ("francese", "fr"), ("italiano", "it"),
            ("portoghese", "pt"), ("turco", "tr"))),
        (PortugueseRequest(), Map(("inglês", "en"), ("ingles", "en"), ("alemão", "de"), ("alemao", "de"), ("árabe", "ar"), ("arabe", "ar"), ("grego", "el"),
            ("espanhol", "es"), ("francês", "fr"), ("frances", "fr"), ("italiano", "it"), ("português", "pt"), ("portugues", "pt"), ("turco", "tr"))),
        (TurkishRequest(), Map(("ingilizce", "en"), ("almanca", "de"), ("arapça", "ar"), ("yunanca", "el"), ("ispanyolca", "es"), ("fransızca", "fr"),
            ("italyanca", "it"), ("portekizce", "pt"), ("türkçe", "tr"))),
        (GreekRequest(), Map(("αγγλικά", "en"), ("γερμανικά", "de"), ("αραβικά", "ar"), ("ελληνικά", "el"), ("ισπανικά", "es"), ("γαλλικά", "fr"),
            ("ιταλικά", "it"), ("πορτογαλικά", "pt"), ("τουρκικά", "tr"))),
        (ArabicRequest(), Map(("الإنجليزية", "en"), ("الانجليزية", "en"), ("الإنكليزية", "en"), ("الانكليزي", "en"), ("الانجليزي", "en"), ("الإنجليزي", "en"),
            ("الألمانية", "de"), ("الالمانية", "de"), ("الألماني", "de"), ("العربية", "ar"), ("العربي", "ar"), ("اليونانية", "el"), ("الإسبانية", "es"),
            ("الاسبانية", "es"), ("الفرنسية", "fr"), ("الفرنسي", "fr"), ("الإيطالية", "it"), ("الايطالية", "it"), ("البرتغالية", "pt"), ("التركية", "tr"),
            ("التركي", "tr"))),
    ];

    private static IReadOnlyDictionary<string, string> Map(params (string Name, string Code)[] names) =>
        names.ToDictionary(n => n.Name, n => n.Code, StringComparer.OrdinalIgnoreCase);

    // "answer in German", "please reply in English", "switch to Arabic", "from now on in Spanish", "in English please", "English please",
    // "can you answer in German?", "speak French" - but not "how do I say hello in German?".
    [GeneratedRegex(@"(?:^|[\s,.!?(])(?:(?:please\s+|pls\s+|can\s+you\s+|could\s+you\s+|would\s+you\s+)?(?:answer|reply|respond|write|talk|speak|continue|chat)(?:\s+(?:to\s+me|me|back))?(?:\s+only)?\s+(?:in|using)\s+(?<lang>[a-z]+)|(?:switch|change)\s+(?:the\s+language\s+)?to\s+(?<lang>[a-z]+)|from\s+now\s+on\s+(?:only\s+)?(?:in\s+)?(?<lang>[a-z]+)|^(?:in\s+)?(?<lang>[a-z]+)\s+(?:please|pls)[.!]?$|^in\s+(?<lang>[a-z]+)(?:\s+please)?[.!]?$|^(?:speak|use)\s+(?<lang>[a-z]+)[.!?]?$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex EnglishRequest();

    [GeneratedRegex(@"(?:(?:antworte|antwortest|antworten|schreib|schreibe|schreibst|sprich|sprichst|sprechen|rede|redest|erkläre|erklär)(?:\s+(?:mir|du|bitte|ab\s+jetzt|nur|ruhig))*\s+(?:auf|in)\s+(?<lang>\p{L}+)|(?:wechsle|wechsel|wechseln)\s+(?:bitte\s+)?(?:zu|auf|ins)\s+(?<lang>\p{L}+)|^(?:bitte\s+)?(?:auf|in)\s+(?<lang>\p{L}+)(?:\s+bitte)?[.!]?$|ab\s+jetzt\s+(?:bitte\s+)?(?:auf|in)\s+(?<lang>\p{L}+)|(?:auf|in)\s+(?<lang>\p{L}+)\s+(?:antworten|antwortest|schreiben|sprechen|weiter|weitermachen))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex GermanRequest();

    [GeneratedRegex(@"(?:(?:réponds|répondez|reponds|repondez|écris|écrivez|parle|parlez)(?:\s+(?:moi|-moi|s'il\s+te\s+plaît|s'il\s+vous\s+plaît|uniquement))*\s+en\s+(?<lang>\p{L}+)|^(?:en\s+)(?<lang>\p{L}+)(?:\s+s'il\s+(?:te|vous)\s+pla[iî]t)?[.!]?$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex FrenchRequest();

    [GeneratedRegex(@"(?:(?:responde|respóndeme|respondeme|contesta|escribe|escríbeme|habla|háblame)(?:\s+(?:me|por\s+favor|solo|sólo))*\s+en\s+(?<lang>\p{L}+)|^en\s+(?<lang>\p{L}+)(?:\s+por\s+favor)?[.!]?$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex SpanishRequest();

    [GeneratedRegex(@"(?:(?:rispondi|rispondimi|risponda|scrivi|scrivimi|parla|parlami)(?:\s+(?:mi|per\s+favore|solo))*\s+in\s+(?<lang>\p{L}+)|^in\s+(?<lang>\p{L}+)(?:\s+per\s+favore)?[.!]?$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex ItalianRequest();

    [GeneratedRegex(@"(?:(?:responda|responde|escreva|escreve|fale|fala)(?:\s+(?:me|por\s+favor|só|apenas))*\s+em\s+(?<lang>\p{L}+)|^em\s+(?<lang>\p{L}+)(?:\s+por\s+favor)?[.!]?$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex PortugueseRequest();

    [GeneratedRegex(@"(?:\b(?<lang>ingilizce|almanca|arapça|yunanca|ispanyolca|fransızca|italyanca|portekizce|türkçe)\s+(?:cevap\s+ver|cevapla|yanıtla|yanıt\s+ver|yaz|konuş)|^(?<lang>ingilizce|almanca|arapça|yunanca|ispanyolca|fransızca|italyanca|portekizce|türkçe)\s+lütfen[.!]?$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex TurkishRequest();

    [GeneratedRegex(@"(?:(?:απάντησε|απαντήστε|γράψε|γράψτε|μίλα|μιλήστε)(?:\s+(?:μου|παρακαλώ))*\s+(?:στα|σε)\s+(?<lang>\p{L}+)|^στα\s+(?<lang>\p{L}+)(?:\s+παρακαλώ)?[.!]?$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex GreekRequest();

    // "أجب بالعربية", "تكلم بالإنجليزية", "بالعربي من فضلك", "باللغة الألمانية" (a message that is only the request, or a verb + the language).
    [GeneratedRegex(@"(?:(?:أجب|اجب|أجبني|اجبني|رد|ردّ|تكلم|تحدث|اكتب|جاوب|جاوبني)(?:\s+(?:علي|عليّ|معي|لي))?\s+(?:ب|باللغة\s+)(?<lang>ال\p{L}+)|^(?:من\s+فضلك\s+|رجاء\s+)?(?:ب|باللغة\s+)(?<lang>ال\p{L}+)(?:\s+(?:من\s+فضلك|رجاء|لو\s+سمحت))?[.!؟]?$)",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex ArabicRequest();

    [GeneratedRegex(@"[\p{L}\p{N}_'’]+", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    [GeneratedRegex(@"```[\s\S]*?(?:```|$)|`[^`\n]*`|\b[\w.]+\.(?:cs|js|ts|py|sql|md|json|ya?ml|xml)\b|\b[A-Za-z]+[A-Z_][A-Za-z0-9_]*\b", RegexOptions.CultureInvariant)]
    private static partial Regex CodeLike();
}
