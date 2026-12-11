// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Chat.Rag;

/// <summary>A request in a message to answer in a language.</summary>
/// <param name="Language">Two-letter code of the requested language.</param>
/// <param name="IsWholeMessage">The message is nothing but the request (and politeness): a language switch, not a question.</param>
public sealed record LanguageRequest(string Language, bool IsWholeMessage);

/// <summary>
/// Recognizes requests for a reply language in the nine UI languages: commands ("answer in German"), polite and question forms ("can you
/// answer in Arabic?", "peux-tu répondre en français ?") and short forms ("auf Deutsch bitte"). A request must be addressed to the assistant:
/// in its clause only politeness may precede it, so questions that mention a language ("how do I make my bot reply in German?") are no
/// requests. All patterns and words work on folded text (lower case, without accents, Greek tonos, Arabic vowel marks and hamza).
/// </summary>
public static partial class ReplyLanguage
{
    private const int MaxRequestLength = 400;
    private const RegexOptions PatternOptions = RegexOptions.CultureInvariant;
    private const int PatternTimeoutMilliseconds = 250;

    /// <summary>A language the message explicitly asks the assistant to use, or null.</summary>
    public static string? ExplicitRequest(string? text) => FindRequest(text)?.Language;

    /// <summary>The first request for a reply language in a message, or null.</summary>
    public static LanguageRequest? FindRequest(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var value = text.Trim();
        var truncated = value.Length > MaxRequestLength;
        if (truncated) value = value[..MaxRequestLength];
        try
        {
            // Code says nothing about the reply language; what is left of it keeps the message from being only a request.
            var folded = FillerPhrases.Replace(Fold(CodeBlock().Replace(value, " code ")), " ");
            string? language = null;
            var spans = new List<(int Start, int End)>();
            var start = 0;
            foreach (Match end in SentenceEnd().Matches(folded + "\n"))
            {
                var sentence = folded[start..Math.Min(end.Index, folded.Length)];
                if (FindInSentence(sentence, end.Value.Contains('?') || end.Value.Contains('؟')) is { } found)
                {
                    language ??= found.Language;
                    spans.Add((start + found.Start, start + found.Start + found.Length));
                }
                start = Math.Min(end.Index + end.Length, folded.Length);
            }
            if (language is null) return null;
            var rest = new StringBuilder(folded);
            foreach (var (from, to) in spans)
                for (var i = from; i < to; i++) rest[i] = ' ';
            return new LanguageRequest(language, !truncated && OnlyFillers(rest.ToString()));
        }
        // A timeout (very long input on a busy machine) means "no request recognized", never a failed answer.
        catch (RegexMatchTimeoutException) { return null; }
    }

    private static (string Language, int Start, int Length)? FindInSentence(string sentence, bool question)
    {
        if (ShortForm(sentence, question) is { } whole) return (whole, 0, sentence.Length);
        (string Language, int Start, int Length)? first = null;
        foreach (var (pattern, endsClause) in RequestPatterns)
            foreach (Match match in pattern.Matches(sentence))
            {
                if (!LanguageNames.TryGetValue(match.Groups["lang"].Value, out var code)) continue;
                // Only politeness may precede the request in its clause: "can you ...", never "how do I ...".
                var before = sentence[..match.Index];
                var breaks = ClauseBreak().Matches(before);
                if (breaks.Count > 0) before = before[(breaks[^1].Index + breaks[^1].Length)..];
                // A second command ("explain the parser and answer in Spanish"); in a question, "and" joins two things asked about.
                if (!question && CommandJoin().Matches(before) is { Count: > 0 } joins) before = before[(joins[^1].Index + joins[^1].Length)..];
                if (!OnlyFillers(before)) continue;
                // Short verb forms ("speak German", "Türkçe yaz") only count when nothing but politeness follows ("use German names").
                if (endsClause)
                {
                    var after = sentence[(match.Index + match.Length)..];
                    if (ClauseBreak().Match(after) is { Success: true } next) after = after[..next.Index];
                    if (!OnlyFillers(after)) continue;
                }
                if (first is null || match.Index < first.Value.Start) first = (code, match.Index, match.Length);
            }
        return first;
    }

    /// <summary>A sentence that is only the language: "auf Deutsch bitte", "English please", "in italiano", "بالعربي".</summary>
    private static string? ShortForm(string sentence, bool question)
    {
        string? language = null;
        bool preposition = false, please = false;
        foreach (Match match in Token().Matches(sentence))
        {
            var word = match.Value;
            if (PleaseWords.Contains(word)) please = true;
            else if (ShortFormFillers.Contains(word)) continue;
            else if (Prepositions.Contains(word)) preposition = true;
            else if (language is null && LanguageNames.TryGetValue(word, out var code)) language = code;
            // Arabic writes the preposition as part of the word ("بالعربيه").
            else if (language is null && word.Length > 1 && word[0] == 'ب' && LanguageNames.TryGetValue(word[1..], out var attached))
                (language, preposition) = (attached, true);
            else return null;
        }
        // "German" alone says nothing, and "in German?" asks about the previous answer rather than for a switch.
        return please || preposition && !question ? language : null;
    }

    private static bool OnlyFillers(string text) => Token().Matches(text).All(m => Fillers.Contains(m.Value));

    /// <summary>Lower case without combining marks (accents, tonos, harakat, hamza) and with one form of look-alike letters.</summary>
    private static string Fold(string text)
    {
        // Surrogates (emoji) carry no words here, and a lone one could not be normalized.
        var clean = string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++) span[i] = char.IsSurrogate(source[i]) ? ' ' : source[i];
        });
        var builder = new StringBuilder(clean.Length);
        foreach (var c in clean.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c == 'ـ') continue;
            builder.Append(c switch { 'ة' => 'ه', 'ى' => 'ي', 'ı' => 'i', '’' => '\'', _ => char.ToLowerInvariant(c) });
        }
        return builder.ToString();
    }

    private static HashSet<string> Folded(string words) =>
        new(Fold(words).Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

    /// <summary>Language names as written in each UI language (and in English).</summary>
    private static readonly Dictionary<string, string> LanguageNames = Names9(
        ("en", "english englisch anglais inglés inglês inglese ingilizce αγγλικά الإنجليزية الإنجليزي إنجليزي إنجليزية الإنكليزية الإنكليزي إنكليزي"),
        ("de", "german deutsch allemand alemán alemão tedesco almanca γερμανικά الألمانية الألماني ألماني ألمانية"),
        ("ar", "arabic arabisch arabe árabe arabo arapça αραβικά العربية العربي عربي عربية"),
        ("el", "greek griechisch grec griego greco grego yunanca ελληνικά اليونانية اليوناني يوناني يونانية"),
        ("es", "spanish spanisch espagnol español española spagnolo espanhol ispanyolca ισπανικά الإسبانية الإسباني إسباني إسبانية"),
        ("fr", "french französisch français française francés francês francese fransızca γαλλικά الفرنسية الفرنسي فرنسي فرنسية"),
        ("it", "italian italienisch italien italiano italiana italyanca ιταλικά الإيطالية الإيطالي إيطالي إيطالية"),
        ("pt", "portuguese portugiesisch portugais portugués português portuguesa portoghese portekizce πορτογαλικά البرتغالية البرتغالي برتغالي برتغالية"),
        ("tr", "turkish türkisch turc turco türkçe τουρκικά التركية التركي تركي تركية"),
        ("nl", "dutch niederländisch"), ("pl", "polish polnisch"), ("ru", "russian russisch"), ("uk", "ukrainian"), ("fa", "persian farsi"),
        ("he", "hebrew"), ("zh", "chinese"), ("ja", "japanese"), ("ko", "korean"), ("hi", "hindi"), ("th", "thai"));

    private static Dictionary<string, string> Names9(params (string Code, string Names)[] languages) =>
        languages.SelectMany(l => Folded(l.Names).Select(name => (name, l.Code))).ToDictionary(p => p.name, p => p.Code, StringComparer.Ordinal);

    /// <summary>
    /// Politeness, greetings and modal words that may surround a request. No question words, no first person ("can I ...") and no articles:
    /// those make a message a question about something else.
    /// </summary>
    private static readonly HashSet<string> Fillers = Folded(
        // English
        "please pls plz kindly can could would will you u me now then ok okay so also just only again always from on hi hey hello thanks thank cheers " +
        // German
        "bitte kannst kannste du könntest könnten können könnt sie würdest würden willst magst mir mich mal doch jetzt nun ab sofort nur auch immer wir hallo danke gerne ruhig " +
        // French
        "peux tu pouvez vous pourrais pourriez veux veuillez merci beaucoup bonjour salut s il te plaît stp svp maintenant désormais dorénavant moi uniquement seulement " +
        // Spanish, Italian, Portuguese
        "puedes podrías puede podría quieres por favor favore hola gracias ahora solo siempre " +
        "puoi potresti può potrebbe mi per piacere ciao grazie ora adesso sempre " +
        "podes pode poderia podias poderias consegues consegue você olá obrigado obrigada agora só apenas " +
        // Turkish
        "lütfen bana artık şimdi sadece mısın misin mısınız misiniz musun merhaba teşekkürler peki " +
        // Greek
        "μπορείς μπορείτε θα να μου μας παρακαλώ τώρα μόνο γεια σου σας ευχαριστώ " +
        // Arabic
        "هل يمكنك أيمكنك يمكنكم ممكن تستطيع تقدر بإمكانك فيك من فضلك رجاء رجاءً لو سمحت أرجو منك أريد أود أن الآن فقط مرحبا شكرا فصاعدا طيب حسنا");

    /// <summary>Longer polite openings whose single words would be too general to be fillers (on folded text).</summary>
    private static readonly Regex FillerPhrases = new(
        @"(?<!\p{L})(?:" + string.Join('|', new[]
        {
            "is it possible to", "i want you to", "i would like you to", "i'd like you to", "i need you to", "give me the", "give me your",
            "i want the", "can we", "could we", "let's", "ist es möglich", "est-ce que", "à partir de maintenant", "a partir de ahora",
            "desde ahora", "quiero que", "d'ora in poi", "da ora in poi", "vorrei che", "a partir de agora", "quero que", "bundan sonra",
            "θα ήθελα", "από εδώ και πέρα", "από τώρα",
        }.Select(p => Regex.Escape(Fold(p)).Replace(@"\ ", @"\s+", StringComparison.Ordinal))) + @")(?!\p{L})",
        PatternOptions, TimeSpan.FromMilliseconds(PatternTimeoutMilliseconds));

    private static readonly HashSet<string> PleaseWords = Folded("please pls plz bitte plaît stp svp favor favore lütfen παρακαλώ فضلك رجاء سمحت");
    private static readonly HashSet<string> ShortFormFillers = Folded("s il te vous por per من لو now only just from on ab jetzt nur ok okay hi hey hello hallo then");
    private static readonly HashSet<string> Prepositions = Folded("in auf en em στα باللغة");

    /// <summary>Verb forms with their language; true: only politeness may follow in the same clause. Patterns match folded text.</summary>
    private static readonly IReadOnlyList<(Regex Pattern, bool EndsClause)> RequestPatterns =
    [
        // English: "can you answer in German", "reply to me in Arabic", "switch to Spanish", "speak French".
        (EnglishRequest(), false), (EnglishSwitch(), true),
        // German: "antworte auf Deutsch", "kannst du auf Deutsch antworten", "wechsle zu Deutsch", "kannst du Deutsch sprechen".
        (GermanRequest(), false), (GermanShort(), true),
        // French, Spanish, Italian, Portuguese: "réponds en français", "¿puedes hablar español?", "passa all'italiano", "muda para português".
        (FrenchRequest(), false), (FrenchShort(), true),
        (SpanishRequest(), false), (SpanishShort(), true),
        (ItalianRequest(), false), (ItalianShort(), true),
        (PortugueseRequest(), false), (PortugueseShort(), true),
        // Turkish (the verb comes last): "Türkçe cevap verebilir misin", "Türkçe'ye geç".
        (TurkishRequest(), true),
        // Greek: "μπορείς να απαντήσεις στα ελληνικά", "μίλα ελληνικά".
        (GreekRequest(), false), (GreekShort(), true),
        // Arabic: "جاوب بالعربي", "هل يمكنك الإجابة بالعربية", "تكلم عربي".
        (ArabicRequest(), false), (ArabicShort(), true),
    ];

    [GeneratedRegex(@"\b(?:answer|answering|reply|replying|respond|responding|write|writing|talk|talking|speak|speaking|continue|chat|explain)(?:\s+(?:to\s+me|with\s+me|me|back|only|just|please|pls|now|again|always|this|that|my\s+question))*\s+(?:in|using)\s+(?:the\s+)?(?<lang>\p{L}+)",
        PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex EnglishRequest();

    [GeneratedRegex(@"\b(?:(?:switch|change)(?:\s+(?:the\s+(?:reply\s+)?language|over|back))?\s+to|from\s+now\s+on(?:\s+only)?(?:\s+in)?|speak|use)\s+(?<lang>\p{L}+)",
        PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex EnglishSwitch();

    [GeneratedRegex(@"\b(?:antworte|antwortest|antworten|schreib|schreibe|schreibst|schreiben|sprich|sprichst|sprechen|rede|redest|reden|erklare|erklar|erklarst|erklaren)(?:\s+(?:mir|du|sie|bitte|ab\s+jetzt|ab\s+sofort|nur|ruhig|auch|mit\s+mir|jetzt|doch|mal|kunftig|immer|das|dies))*\s+(?:auf|in)\s+(?<lang>\p{L}+)",
        PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex GermanRequest();

    [GeneratedRegex(@"\b(?:(?:auf|in)\s+(?<lang>\p{L}+)(?:\s+(?:bitte|mit\s+mir))?\s+(?:antworten|antwortest|antworte|schreiben|schreibst|sprechen|sprichst|reden|erklaren|weiter|weitermachen|weiterschreiben|wechseln)|(?:wechsle|wechsel|wechseln|wechselst|schalte|stelle)(?:\s+(?:bitte|jetzt|du|mal))*\s+(?:zu|auf|ins|zum)\s+(?<lang>\p{L}+)(?:\s+um)?|ab\s+(?:jetzt|sofort)(?:\s+bitte)?\s+(?:auf|in)\s+(?<lang>\p{L}+)|(?:sprich|rede)(?:\s+bitte)?\s+(?<lang>\p{L}+)|(?<lang>\p{L}+)\s+(?:sprechen|reden|schreiben))\b",
        PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex GermanShort();

    [GeneratedRegex(@"\b(?:reponds|repondez|repondre|ecris|ecrivez|ecrire|parle|parles|parlez|parler|continue|continuez|continuer|explique|expliquez|expliquer)(?:[\s-]+(?:moi|nous|s'il\s+te\s+plait|s'il\s+vous\s+plait|stp|svp|uniquement|seulement|desormais|maintenant|toujours))*\s+en\s+(?<lang>\p{L}+)",
        PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex FrenchRequest();

    [GeneratedRegex(@"\b(?:(?:parle|parlez|parler)\s+|(?:passe|passez|passer|passons)\s+(?:au\s+|en\s+|a\s+l'))(?<lang>\p{L}+)", PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex FrenchShort();

    [GeneratedRegex(@"\b(?:responde|respondeme|responder|responderme|respondas|respondes|contesta|contestame|contestar|contestarme|contestes|escribe|escribeme|escribir|escribirme|habla|hablame|hablar|hablarme|hablemos|continua|continuar|sigue|explica|explicame|explicar|explicarme)(?:\s+(?:me|por\s+favor|solo|ahora|siempre))*\s+en\s+(?<lang>\p{L}+)",
        PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex SpanishRequest();

    [GeneratedRegex(@"\b(?:(?:habla|hablame|hablar|hablarme|hablemos)|(?:cambia|cambiar|cambiemos|pasa|pasar)\s+(?:a|al))\s+(?<lang>\p{L}+)", PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex SpanishShort();

    [GeneratedRegex(@"\b(?:rispondi|rispondimi|rispondere|rispondermi|risponda|scrivi|scrivimi|scrivere|scrivermi|parla|parlami|parlare|parlarmi|parliamo|continua|continuare|spiega|spiegami|spiegare|spiegarmi)(?:\s+(?:mi|per\s+favore|per\s+piacere|solo|ora|sempre))*\s+in\s+(?<lang>\p{L}+)",
        PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex ItalianRequest();

    [GeneratedRegex(@"\b(?:(?:parla|parlami|parlare|parlarmi|parliamo)\s+|(?:passa|passare|passiamo)\s+(?:a\s+|al\s+|allo\s+|all'))(?<lang>\p{L}+)", PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex ItalianShort();

    [GeneratedRegex(@"\b(?:responde|responda|responder|respondes|respondas|escreve|escreva|escrever|fala|fale|falar|falemos|continua|continue|continuar|explica|explique|explicar)(?:[\s-]+(?:me|por\s+favor|so|apenas|agora|sempre))*\s+em\s+(?<lang>\p{L}+)",
        PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex PortugueseRequest();

    [GeneratedRegex(@"\b(?:(?:fala|fale|falar|falemos)|(?:muda|mude|mudar|passa|passe|passar)\s+para(?:\s+o)?)\s+(?<lang>\p{L}+)", PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex PortugueseShort();

    [GeneratedRegex(@"\b(?<lang>\p{L}+)(?:(?:\s+olarak)?(?:\s+(?:bana|lutfen|sadece))*\s+(?:cevap\s+ver(?:in|iniz|ebilir|ir)?|cevapla(?:yin|yabilir|r)?|yanitla(?:yin|yabilir|r)?|yanit\s+ver(?:in|iniz|ebilir|ir)?|yaz(?:in|abilir|ar)?|konus(?:un|abilir|ur|alim)?|anlat(?:in|abilir|ir)?|devam\s+(?:et(?:in)?|edelim|edebilir|eder))|'?(?:ye|ya)\s+gec(?:elim|in|ebilir|er)?)(?:\s*(?:misin|misiniz|musun|musunuz|miyiz))?(?:iz|sin|siniz)?(?!\p{L})",
        PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex TurkishRequest();

    [GeneratedRegex(@"\b(?:απαντησε|απαντηστε|απαντα|απαντας|απαντατε|απαντησεις|απαντησετε|γραψε|γραψτε|γραψεις|γραφεις|μιλα|μιλησε|μιληστε|μιλας|μιλησεις|μιλησετε|συνεχισε|συνεχισεις|εξηγησε|εξηγησεις)(?:\s+(?:μου|μας|παρακαλω|μονο|τωρα))*\s+(?:στα|σε|στην)\s+(?<lang>\p{L}+)",
        PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex GreekRequest();

    [GeneratedRegex(@"\b(?:(?:μιλα|μιλησε|μιληστε|μιλησεις|μιλησετε)|(?:γυρνα|αλλαξε)\s+(?:στα|σε))\s+(?<lang>\p{L}+)", PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex GreekShort();

    [GeneratedRegex(@"(?<!\p{L})و?(?:اجب|رد|جاوب|تكلم|تحدث|اكتب|احكي|احك|اشرح|تابع|اكمل|تجيب|تجاوب|ترد|تتكلم|تتحدث|تكتب|تحكي|تشرح|تتابع|تكمل|الاجابه|الرد|التحدث|الكلام|الكتابه|الشرح|المتابعه|اجابتي)(?:ني|نا|ي)?(?:\s+(?:علي|عليه|معي|لي|الان|فقط))*\s+(?:باللغه\s+|ب\s*)(?<lang>\p{L}+)",
        PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex ArabicRequest();

    [GeneratedRegex(@"(?<!\p{L})(?:(?:تكلم|تحدث|احكي|احك|تتكلم|تتحدث|تحكي|التحدث)ي?(?:\s+معي)?(?:\s+اللغه)?\s+|(?:حول|غير|انتقل|بدل)(?:\s+اللغه)?\s+(?:الي\s+|لل))(?<lang>\p{L}+)",
        PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex ArabicShort();

    /// <summary>The end of a sentence: a dot only before a space ("ASP.NET" is one word), the Greek question mark is ";".</summary>
    [GeneratedRegex(@"(?:[!?;؟…\n]|\.(?=\s|$))+", PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex SentenceEnd();

    /// <summary>Where a new clause begins inside a sentence: commas, dashes, "but", "and please".</summary>
    [GeneratedRegex(@"[,،]|\s[-–—]\s|(?<!\p{L})(?:but|aber|pero|αλλα|لكن|and\s+(?:please|then)|und\s+bitte)(?!\p{L})", PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex ClauseBreak();

    [GeneratedRegex(@"(?<!\p{L})(?:and|und|et|y|e|και|ve)(?!\p{L})", PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex CommandJoin();

    [GeneratedRegex(@"[\p{L}\p{N}_]+", PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex Token();

    [GeneratedRegex(@"```[\s\S]*?(?:```|$)|`[^`\n]*`", PatternOptions, PatternTimeoutMilliseconds)]
    private static partial Regex CodeBlock();
}
