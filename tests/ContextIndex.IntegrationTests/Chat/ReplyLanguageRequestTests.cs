// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Chat.Rag;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Requests for a reply language in the nine UI languages: commands, polite and question forms and short forms, messages that carry a question
/// besides the request, and questions that only mention a language.
/// </summary>
public sealed class ReplyLanguageRequestTests
{
    [Theory]
    // English
    [InlineData("can you answer in Arabic", "ar")]
    [InlineData("Could you reply in German?", "de")]
    [InlineData("Please respond in French.", "fr")]
    [InlineData("answer in Spanish please", "es")]
    [InlineData("Would you please answer me in Italian?", "it")]
    [InlineData("Is it possible to answer in Portuguese?", "pt")]
    [InlineData("Hi, can you speak Turkish?", "tr")]
    [InlineData("I want you to reply in Greek from now on", "el")]
    [InlineData("could we continue in English, please?", "en")]
    [InlineData("switch to Arabic please", "ar")]
    [InlineData("from now on in Spanish", "es")]
    [InlineData("German, please", "de")]
    [InlineData("in French please?", "fr")]
    [InlineData("Can you answer in Deutsch?", "de")]
    // German
    [InlineData("kannst du auf Deutsch antworten?", "de")]
    [InlineData("Könntest du mir bitte auf Englisch antworten?", "en")]
    [InlineData("Antworte ab jetzt auf Französisch", "fr")]
    [InlineData("Können wir auf Deutsch weitermachen?", "de")]
    [InlineData("Wechsle bitte zu Arabisch", "ar")]
    [InlineData("Kannst du Deutsch sprechen?", "de")]
    [InlineData("Auf Türkisch, bitte.", "tr")]
    // French
    [InlineData("peux-tu répondre en français ?", "fr")]
    [InlineData("Pouvez-vous me répondre en anglais, s'il vous plaît ?", "en")]
    [InlineData("Est-ce que tu peux répondre en arabe ?", "ar")]
    [InlineData("réponds-moi en allemand stp", "de")]
    [InlineData("Peux-tu parler espagnol ?", "es")]
    [InlineData("passe à l'italien", "it")]
    [InlineData("en français s'il te plaît", "fr")]
    // Spanish
    [InlineData("¿puedes responder en español?", "es")]
    [InlineData("¿Podrías contestarme en inglés, por favor?", "en")]
    [InlineData("Respóndeme en árabe", "ar")]
    [InlineData("¿Puedes hablar alemán?", "de")]
    [InlineData("Quiero que respondas en francés", "fr")]
    [InlineData("cambia al italiano", "it")]
    [InlineData("en español, por favor", "es")]
    // Italian
    [InlineData("puoi rispondere in italiano?", "it")]
    [InlineData("Potresti rispondermi in inglese, per favore?", "en")]
    [InlineData("Rispondi in arabo", "ar")]
    [InlineData("Puoi parlare tedesco?", "de")]
    [InlineData("passa allo spagnolo", "es")]
    [InlineData("in italiano per favore", "it")]
    // Portuguese
    [InlineData("podes responder em português?", "pt")]
    [InlineData("Você pode responder em inglês, por favor?", "en")]
    [InlineData("Responde-me em árabe", "ar")]
    [InlineData("Podes falar francês?", "fr")]
    [InlineData("muda para alemão", "de")]
    [InlineData("em português, por favor", "pt")]
    // Turkish
    [InlineData("Türkçe cevap verebilir misin?", "tr")]
    [InlineData("İngilizce cevap verir misin lütfen?", "en")]
    [InlineData("Bana Arapça yanıt ver", "ar")]
    [InlineData("Almanca konuşabilir misin?", "de")]
    [InlineData("Bundan sonra Fransızca yazın", "fr")]
    [InlineData("Türkçe'ye geç", "tr")]
    [InlineData("Türkçe lütfen", "tr")]
    // Greek
    [InlineData("μπορείς να απαντήσεις στα ελληνικά;", "el")]
    [InlineData("Μπορείτε να μου απαντήσετε στα αγγλικά, παρακαλώ;", "en")]
    [InlineData("απαντησε στα αραβικα", "ar")]
    [InlineData("Μπορείς να μιλήσεις γερμανικά;", "de")]
    [InlineData("στα γαλλικά παρακαλώ", "fr")]
    // Arabic
    [InlineData("جاوب بالعربي", "ar")]
    [InlineData("هل يمكنك الإجابة بالعربية؟", "ar")]
    [InlineData("ممكن ترد بالإنجليزي لو سمحت؟", "en")]
    [InlineData("هل تستطيع أن تجيب باللغة الألمانية؟", "de")]
    [InlineData("أَجِبْني بالفرنسية من فضلك", "fr")]
    [InlineData("تكلم عربي", "ar")]
    [InlineData("أريد الإجابة بالتركية", "tr")]
    [InlineData("بالعربي من فضلك", "ar")]
    [InlineData("حول إلى الإسبانية", "es")]
    public void A_message_that_is_only_a_request_switches_the_language(string text, string expected) =>
        Assert.Equal(new LanguageRequest(expected, IsWholeMessage: true), ReplyLanguage.FindRequest(text));

    [Theory]
    [InlineData("How does indexing work? Answer in German.", "de")]
    [InlineData("Explain the parser, and answer in Spanish please", "es")]
    [InlineData("Explain the parser and reply in German", "de")]
    [InlineData("answer in French how the parser works", "fr")]
    [InlineData("Can you explain in Arabic what a mutex is?", "ar")]
    [InlineData("Antworte auf Englisch: wie funktioniert der Index?", "en")]
    [InlineData("Wie funktioniert der Index? Kannst du auf Englisch antworten?", "en")]
    [InlineData("Réponds en italien et explique l'indexation", "it")]
    [InlineData("¿Cómo funciona el índice? Responde en portugués.", "pt")]
    [InlineData("Πώς λειτουργεί το ευρετήριο; Απάντησε στα ελληνικά.", "el")]
    [InlineData("كيف يعمل الفهرس؟ أجب بالعربية", "ar")]
    [InlineData("answer in German `OrderService.CancelAsync`", "de")]
    public void A_request_next_to_a_question_is_recognized_but_the_question_is_answered(string text, string expected) =>
        Assert.Equal(new LanguageRequest(expected, IsWholeMessage: false), ReplyLanguage.FindRequest(text));

    [Theory]
    // English
    [InlineData("how do I parse Arabic text in C#?")]
    [InlineData("is the German translation complete?")]
    [InlineData("Is the answer in German?")]
    [InlineData("How do I make my bot respond in German?")]
    [InlineData("How do I log a request and respond in German?")]
    [InlineData("Why does the API reply in English?")]
    [InlineData("Can you explain how to write in Arabic with LaTeX?")]
    [InlineData("Can I answer in German?")]
    [InlineData("Don't answer in German")]
    [InlineData("Can you translate this page into French?")]
    [InlineData("Can you write a letter in German?")]
    [InlineData("Do we use German variable names?")]
    [InlineData("speak German with the customer service module")]
    [InlineData("Which files are written in Python?")]
    [InlineData("and in German?")]
    [InlineData("German")]
    [InlineData("the button says \"answer in German\"")]
    [InlineData("```\nanswer in German\n```")]
    // German
    [InlineData("Wie parse ich arabischen Text in C#?")]
    [InlineData("Ist die deutsche Übersetzung vollständig?")]
    [InlineData("Wie kann ich auf Deutsch antworten?")]
    [InlineData("Welche Dienste antworten auf Englisch?")]
    // French
    [InlineData("Comment écrire en arabe dans un fichier ?")]
    [InlineData("La traduction française est-elle complète ?")]
    [InlineData("Pourquoi le serveur répond en anglais ?")]
    // Spanish
    [InlineData("¿Cómo escribir en árabe en HTML?")]
    [InlineData("¿Está completa la traducción al alemán?")]
    [InlineData("¿Por qué el servidor responde en inglés?")]
    // Italian
    [InlineData("Come scrivere in arabo in HTML?")]
    [InlineData("La traduzione in tedesco è completa?")]
    [InlineData("Perché il server risponde in inglese?")]
    // Portuguese
    [InlineData("Como escrever em árabe em HTML?")]
    [InlineData("A tradução para alemão está completa?")]
    [InlineData("Porque é que o servidor responde em inglês?")]
    // Turkish
    [InlineData("C# ile Arapça metin nasıl ayrıştırılır?")]
    [InlineData("Almanca çeviri tamamlandı mı?")]
    [InlineData("Projede Türkçe yazılmış dosyalar var mı?")]
    [InlineData("Türkçe yazar kimdir?")]
    // Greek
    [InlineData("Πώς γράφω στα αραβικά σε HTML;")]
    [InlineData("Είναι πλήρης η γερμανική μετάφραση;")]
    [InlineData("Γιατί ο διακομιστής απαντά στα αγγλικά;")]
    // Arabic
    [InlineData("كيف أكتب بالعربية في C#؟")]
    [InlineData("هل الترجمة الألمانية مكتملة؟")]
    [InlineData("لماذا يرد الخادم بالإنجليزية؟")]
    [InlineData("هل يمكنني الإجابة بالعربية؟")]
    public void A_question_that_only_mentions_a_language_is_no_request(string text) => Assert.Null(ReplyLanguage.FindRequest(text));

    [Fact]
    public void Long_and_unusual_text_is_handled()
    {
        Assert.Null(ReplyLanguage.FindRequest("   "));
        Assert.Null(ReplyLanguage.FindRequest("\ud83d" + new string('a', 5000)));
        // The cut at 400 characters falls inside a surrogate pair.
        Assert.Null(ReplyLanguage.FindRequest(new string('x', 399) + "😀"));
        Assert.Equal(new LanguageRequest("de", false), ReplyLanguage.FindRequest("Answer in German. " + new string('x', 500)));
        Assert.Equal(new LanguageRequest("de", true), ReplyLanguage.FindRequest("answer in German 😀"));
    }
}
