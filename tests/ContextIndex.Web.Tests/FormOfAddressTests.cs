// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Every language addresses the user informally (developer guide, Localization, "Translation rules"): du, tu, tú, εσύ, sen, and Arabic in
/// the masculine singular second person. Every language with formal markers is converted: a language in <see cref="Converted"/> fails on
/// every formal marker in its UI texts (<c>SharedResource</c>), API reference (<c>ApiDocs</c>), CLI reference texts and documentation pages,
/// and in the texts outside those files: the API explorer (<c>ScalarUi</c>), the tray menu and the Group Policy texts of the client agent,
/// and the READMEs with one paragraph per language. <see cref="Formal_markers_left_per_language"/> counts the markers per language. German
/// is also checked in <see cref="LanguageTests"/>.
/// While converting a new language, set <c>CONTEXTINDEX_ADDRESS_LANGUAGES=&lt;code&gt;</c> to enforce it before it joins <see cref="Converted"/>.
/// </summary>
public sealed partial class FormOfAddressTests
{
    /// <summary>The languages whose texts are informal everywhere (German: <see cref="LanguageTests"/>).</summary>
    public static readonly IReadOnlySet<string> Converted = new HashSet<string>(StringComparer.Ordinal) { "de", "it", "es", "fr", "el", "pt", "tr" };

    /// <summary>Environment variable with more languages to enforce (comma-separated) while they are being converted.</summary>
    public const string ExtraLanguagesVariable = "CONTEXTINDEX_ADDRESS_LANGUAGES";

    /// <summary>
    /// The start of a sentence, a list item, a table cell, a heading, a quote or a label: where an imperative stands. A lookbehind, so the
    /// match is the word itself.
    /// </summary>
    private const string SentenceStart = @"(?<=(?:^|[.!?:;¿¡]\s+|[«""“„'(\[|>*#–—→]\s*|\n\s*(?:[-+*]|\d+\.)\s+|\n\s*))";

    /// <summary>Spanish formal imperatives (usted); the tú form is the third person indicative (Elige, Introduce, Consulta, Haz).</summary>
    private static readonly string[] SpanishImperatives =
    [
        "Abra", "Acepte", "Active", "Actualice", "Agregue", "Añada", "Aplique", "Apruebe", "Arrastre", "Asigne", "Busque", "Cambie",
        "Cancele", "Cargue", "Compruebe", "Conceda", "Configure", "Confirme", "Conecte", "Consulte", "Copie", "Corrija", "Cree",
        "Defina", "Descargue", "Descarte", "Desactive", "Deshabilite", "Detenga", "Edite", "Ejecute", "Elija", "Elimine", "Envíe",
        "Escriba", "Espere", "Establezca", "Evite", "Exporte", "Genere", "Guarde", "Habilite", "Haga", "Indique", "Inicie", "Instale",
        "Introduzca", "Lea", "Limpie", "Mantenga", "Marque", "Mueva", "Pegue", "Pida", "Ponga", "Pruebe", "Pulse", "Quite", "Rechace",
        "Recargue", "Reconstruya", "Registre", "Reinicie", "Renueve", "Repita", "Restablezca", "Revise", "Seleccione", "Siga", "Solicite",
        "Sustituya", "Tenga", "Utilice", "Use", "Verifique", "Visite", "Vuelva", "Acorte", "Agrupe", "Anote", "Apoye", "Apunte",
        "Autorice", "Aumente", "Averigüe", "Cite", "Coloque", "Compare", "Complete", "Conserve", "Contacte", "Continúe", "Deje",
        "Describa", "Eleve", "Enumere", "Escanee", "Excluya", "Exija", "Expanda", "Explore", "Extraiga", "Filtre", "Formule",
        "Implemente", "Incluya", "Libere", "Muestre", "Notifique", "Obtenga", "Ofrezca", "Omita", "Ordene", "Pase", "Permita",
        "Planifique", "Pregunte", "Proporcione", "Reduzca", "Rellene", "Resuelva", "Responda", "Restaure", "Revoque", "Suba", "Suelte",
        "Acote", "Administre", "Cifre", "Compile", "Compre", "Convierta", "Fusione", "Incremente", "Intente", "Invite", "Limite", "Lleve",
        "Modifique", "Pagine", "Publique", "Regenere", "Restrinja", "Sitúe", "Vacíe", "Vea", "Vincule",
    ];

    /// <summary>Spanish formal imperatives with a pronoun attached (tú: Inténtalo, Ábrelo, Déjalo, Úsalo).</summary>
    private static readonly string[] SpanishImperativesWithPronoun =
    [
        "Inténtelo", "Omítalo", "Omítala", "Ábralo", "Ábrala", "Concédalo", "Concédale", "Concédaselo", "Déjelo", "Actívelo", "Actívela",
        "Compruébelo", "Utilícelo", "Instálelo", "Instálela", "Descárguelo", "Úselo", "Úsela", "Guárdela", "Guárdelo", "Escanéelo",
        "Ejecútela", "Ejecútelo", "Deténgalo", "Envíela", "Envíelo", "Envíele", "Revíselo", "Cárguelo", "Configúrelo", "Cámbielo",
        "Solicítelo", "Añádala", "Añádalo", "Inícielo", "Pídaselo", "Pídale", "Dígale", "Habilítelo", "Habilítela", "Conviértalo",
        "Edítela", "Edítelo", "Trasládelo", "Actualícela", "Actualícelo", "Péguelo", "Introdúzcalo", "Apruébelo", "Establézcalo",
        "Auméntelo", "Léala", "Léalo", "Corríjala", "Corríjalo", "Elimínelo", "Elimínela", "Cópielo", "Selecciónelo", "Ejecútelos",
        "Trasládelos", "Compruébela", "Descárguelos", "Créela", "Guárdelos", "Aplíquelos", "Revíselas", "Confírmelas", "Desactívelo",
        "Hágala", "Apruébelas", "Modifíquela", "Léalas",
    ];

    /// <summary>European Portuguese formal imperatives (the third person); the tu form: Seleciona, Clica, Introduz, Escolhe, Abre.</summary>
    private static readonly string[] PortugueseImperatives =
    [
        "Abra", "Adicione", "Aguarde", "Altere", "Aplique", "Aprove", "Arraste", "Atualize", "Ative", "Cancele", "Carregue",
        "Clique", "Cole", "Conceda", "Configure", "Confirme", "Consulte", "Contacte", "Copie", "Corrija", "Crie", "Defina", "Descarregue",
        "Desative", "Edite", "Elimine", "Envie", "Escolha", "Escreva", "Evite", "Execute", "Exporte", "Faça", "Feche", "Guarde",
        "Indique", "Inicie", "Instale", "Introduza", "Leia", "Limpe", "Mantenha", "Marque", "Mova", "Peça", "Pesquise", "Prima",
        "Procure", "Registe", "Reinicie", "Rejeite", "Remova", "Repita", "Retire", "Reveja", "Saiba", "Selecione", "Siga", "Solicite",
        "Substitua", "Tenha", "Tente", "Transfira", "Use", "Utilize", "Veja", "Verifique", "Visite", "Volte",
        "Apague", "Associe", "Atribua", "Aumente", "Avance", "Coloque", "Comece", "Compare", "Conclua", "Continue", "Convide", "Corra",
        "Deixe", "Descreva", "Desinstale", "Desligue", "Desmarque", "Diga", "Diminua", "Digite", "Encontre", "Especifique",
        "Espere", "Experimente", "Explique", "Filtre", "Forneça", "Importe", "Inclua", "Insira", "Interrompa", "Ligue", "Mude", "Navegue",
        "Obtenha", "Ordene", "Pare", "Partilhe", "Pergunte", "Ponha", "Preencha", "Pressione", "Queira", "Reconstrua", "Reduza", "Regresse",
        "Renomeie", "Reponha", "Resolva", "Responda", "Restaure", "Retome", "Revogue", "Solte", "Submeta", "Toque", "Traga", "Lembre",
        "Abandone", "Acrescente", "Ajude", "Analise", "Anote", "Considere", "Desbloqueie", "Desfaça", "Efetue", "Elabore", "Expanda",
        "Garanta", "Identifique", "Ignore", "Informe", "Modifique", "Monitorize", "Reindexe", "Repare",
        "Aceda", "Acompanhe", "Administre", "Agrupe", "Amplie", "Aponte", "Assinale", "Autorize", "Bloqueie", "Comunique", "Confie",
        "Decida", "Declare", "Encripte", "Encurte", "Esvazie", "Examine", "Exclua", "Exija", "Exponha", "Extraia", "Fale", "Fique",
        "Integre", "Invoque", "Liberte", "Liste", "Oculte", "Omita", "Permita", "Planeie", "Prefira", "Proíba", "Publique", "Recarregue",
        "Refine", "Reformule", "Regenere", "Restrinja", "Sobreponha", "Subscreva", "Traduza", "Vincule",
    ];

    /// <summary>
    /// Imperatives that are also a noun or a participle (a label "Aceite" = accepted, "Limite de nós", "Recolha", "Teste de ligação"): markers
    /// only with a pronoun attached ("Aceite-a").
    /// </summary>
    private static readonly string[] PortugueseNounImperatives = ["Aceite", "Limite", "Recolha", "Teste"];

    /// <summary>Imperatives that are also a noun in the middle of a sentence ("um clique", "à escolha", "uma peça").</summary>
    private static readonly string[] PortugueseNotMidSentence =
    [
        "clique", "escolha", "peça", "prima", "ignore", "informe", "repare", "anote", "considere", "use", "continue", "pare", "corra",
        "importe", "garanta", "ligue", "deixe", "ajude", "lembre", "compare", "conclua", "fale", "declare",
    ];

    /// <summary>Formal reflexive imperatives (tu: certifica-te, lembra-te, regista-te).</summary>
    private static readonly string[] PortugueseReflexives =
    [
        "Certifique", "Lembre", "Assegure", "Dirija", "Registe", "Autentique", "Inscreva", "Desligue", "Ligue", "Mantenha", "Informe",
        "Esqueça", "Sinta", "Junte", "Prepare", "Identifique", "Despache", "Sirva",
    ];

    /// <summary>
    /// Italian formal imperatives (Lei) of the second and third conjugation; the tu form: Inserisci, Scegli, Apri. The first conjugation
    /// ("Selezioni", "Confermi") is also the tu indicative and an adjective ("Attivi"), so it is not a marker.
    /// </summary>
    private static readonly string[] ItalianImperatives =
    [
        "Inserisca", "Scelga", "Apra", "Esegua", "Aggiunga", "Attenda", "Definisca", "Scriva", "Faccia", "Chieda", "Prema", "Riavvii",
    ];

    /// <summary>
    /// Turkish formal imperatives (-In) of verbs whose stem ends in a consonant; the sen form is the stem (Seç, Aç, Kaydet, Git). They
    /// are spelled like a genitive ("modelin"), so only verbs are listed, not words that are also nouns or adjectives ("sorun", "kesin",
    /// "kalın", "satın"). The stems that end in a vowel take -yIn and are found by their ending (Tıklayın, Deneyin, Kullanmayın).
    /// </summary>
    private static readonly string[] TurkishImperatives =
    [
        "seçin", "açın", "edin", "girin", "çalıştırın", "bakın", "başlatın", "oluşturun", "verin", "kurun", "gönderin", "bırakın",
        "kaldırın", "değiştirin", "kaydedin", "yapın", "tutun", "indirin", "düzeltin", "etkinleştirin", "aktarın", "silin", "yazın",
        "yükseltin", "alın", "kapatın", "durdurun", "yapılandırın", "artırın", "belirtin", "başvurun", "basın", "karşılaştırın",
        "yapıştırın", "geçin", "koyun", "çıkarın", "olun", "dağıtın", "bulun", "bildirin", "genişletin", "azaltın", "gösterin",
        "yerleştirin", "getirin", "görün", "giderin", "yönlendirin", "geçirin", "boşaltın", "düşürün", "daraltın", "kısaltın", "yönetin",
        "sayın", "sınırlandırın", "doldurun", "keşfedin", "bulundurun", "iletin", "gruplandırın", "paylaşın", "çağırın", "kılın",
        "gevşetin", "önerin", "çekin", "çevirin", "değerlendirin", "anlatın", "gömün", "kaydolun", "birleştirin", "reddedin", "yazdırın",
        "uzatın", "atın", "uzaklaştırın", "küçültün", "sürdürün", "gidin", "ayırın", "çizin", "dönüştürün", "sığdırın", "barındırın",
        "dönün", "uyun", "yakınlaştırın", "eşleştirin", "türetin", "danışın", "döndürün", "kullanın", "edinin", "öğrenin", "bağlanın",
    ];

    /// <summary>A Turkish word in lower case and with a capital first letter (İ for i, I for ı), without culture-dependent case folding.</summary>
    private static string TurkishWords(string[] words) => string.Join("|", words.SelectMany(w => new[]
    {
        w, (w[0] switch { 'i' => "İ", 'ı' => "I", var c => char.ToUpperInvariant(c).ToString() }) + w[1..],
    }).OrderByDescending(w => w.Length));

    private static string Imperatives(string[] words) =>
        SentenceStart + @"(?:(?-i:" + string.Join("|", words) + @")|(?-i:No|Não|Non|Nunca)\s+(?:(?:o|a|os|as|lo|la|los|las|le|les|lhe|lhes|se|me|nos|te|ti|ci|vi|gli|ne)\s+)?(?-i:" + string.Join("|", words.Select(w => w.ToLowerInvariant())) + @"))(?!\p{L})";

    /// <summary>
    /// The formal markers of each language: words that only the formal register uses. Words that are also the third person of a
    /// sentence about something else ("puede", "su", "o seu", "pode") are not markers: they are converted by reading the text.
    /// </summary>
    private static readonly Dictionary<string, Regex[]> FormalMarkers = new(StringComparer.Ordinal)
    {
        ["es"] =
        [
            new(@"\b(?:usted|ustedes|haga clic)\b", RegexOptions.IgnoreCase),
            new(@"(?<!\p{L})(?:" + string.Join("|", SpanishImperativesWithPronoun) + @")(?!\p{L})", RegexOptions.IgnoreCase),
            new(Imperatives(SpanishImperatives)),
            // After "y", "o" or a comma: "Abra la página y haga …", but not a subjunctive after "que" ("pide a un administrador que
            // instale y active …"), and not the words that are also nouns or English ("arrastre", "active").
            new(@"(?<=(?:\b[yo]|,)\s+)(?<!\bque\b(?:[^.;:!?¿]|[.:](?!\s+\p{Lu}))*)(?:" + string.Join("|", SpanishImperatives.Select(w => w.ToLowerInvariant())
                .Where(w => w is not ("cree" or "lea" or "use" or "siga" or "pase" or "complete" or "deje" or "suba" or "arrastre" or "active" or "configure"))) + @")(?!\p{L})"),
            // After a colon, a semicolon or an opening parenthesis: "No se detecta: elija …", "(consulte …)"; not the words that are also
            // English or a parameter name ("use = …", "active").
            new(@"(?<=[:;]\s+|\()(?:" + string.Join("|", SpanishImperatives.Select(w => w.ToLowerInvariant())
                .Where(w => w is not ("use" or "active" or "complete" or "arrastre"))) + @")(?!\p{L})"),
            // Reflexive formal imperatives: asegúrese, conéctese, regístrese (tú: asegúrate).
            new(@"(?<!\p{L})\p{L}*[áéíóú]\p{L}*[ae]se(?!\p{L})", RegexOptions.IgnoreCase),
            new(@"¿\s*(?:Desea|Quiere|Necesita|Está segur[oa])\b|\b(?:[Ss]i (?:lo )?desea|le (?:recomendamos|aconsejamos|sugerimos|pedimos|rogamos))\b"),
        ],
        ["fr"] =
        [
            new(@"\b(?:vous|votre|vos|vôtre|vôtres)\b", RegexOptions.IgnoreCase),
            // Second person plural: Sélectionnez, cliquez, veuillez (not chez, assez, nez).
            new(@"(?<!\p{L})(?!(?:chez|assez|nez|rez)(?!\p{L}))\p{L}{2,}ez(?!\p{L})", RegexOptions.IgnoreCase),
            // The two imperatives without -ez: Faites, Dites (not the participles "les modifications faites").
            new(SentenceStart + @"(?:Faites|Dites)(?!\p{L})|(?<!\p{L})(?i:faites|dites)-(?i:le|la|les|moi|nous|en|y)(?!\p{L})"),
        ],
        ["pt"] =
        [
            new(@"\b(?:você|vocês|o senhor|a senhora)\b", RegexOptions.IgnoreCase),
            new(Imperatives(PortugueseImperatives)),
            // Questions to the user (tu: Queres, Pretendes, Tens a certeza) and "if you want" (tu: se quiseres, caso prefiras).
            new(SentenceStart + @"(?:Deseja|Pretende|Quer|Precisa)\b(?=[^.!?\n]*\?)|\b[Tt]em a certeza\b|\b(?:[Ss]e|[Cc]aso|[Qq]uando|[Ss]empre que)\s+"
                + @"(?:o\s+|a\s+)?(?:desejar|pretender|preferir|quiser|deseje|pretenda|queira|prefira|precisar)(?!\p{L})"),
            // After "e", "ou" or a comma: "Abra a página e clique …", but not a subjunctive after "que" ("peça a um administrador que
            // instale e reinicie …"), and not the words that are also nouns ("um clique", "à escolha", "foi aceite").
            new(@"(?<=(?:\b(?:e|ou|depois|por favor)|,)\s+)(?<!\bque\b(?:[^.;:!?]|[.:](?!\s+\p{Lu}))*)(?:" + string.Join("|", PortugueseImperatives
                .Select(w => w.ToLowerInvariant()).Except(PortugueseNotMidSentence)) + @")(?!\p{L})"),
            // After a colon, a semicolon or an opening parenthesis: "Não é detetada: verifique …", "(consulte …)".
            new(@"(?<=[:;]\s+|\()(?:" + string.Join("|", PortugueseImperatives.Select(w => w.ToLowerInvariant()).Except(PortugueseNotMidSentence))
                + @")(?!\p{L})"),
            // With a pronoun attached (tu: Instala-o, Abre-a, Pede-lhe) and the reflexive (tu: Certifica-te).
            new(@"(?<!\p{L})(?:" + string.Join("|", PortugueseImperatives.Concat(PortugueseNounImperatives)) + @")-(?:o|a|os|as|lo|la|los|las|lhe|lhes|nos|me)(?!\p{L})", RegexOptions.IgnoreCase),
            new(@"(?<!\p{L})(?:" + string.Join("|", PortugueseReflexives) + @")-se(?!\p{L})", RegexOptions.IgnoreCase),
        ],
        ["el"] =
        [
            new(@"(?<!\p{L})(?:σας|σάς|εσείς|εσάς)(?!\p{L})", RegexOptions.IgnoreCase),
            // Second person plural: Επιλέξτε, μπορείτε, έχετε, χρειάζεστε, ξεχάσατε. Not the words that only end like it: είτε, ούτε, τότε,
            // ώστε, έκτοτε, the "-ποτε" words (οπότε, κάποτε, τίποτε, οποιοδήποτε, οπουδήποτε), πέντε, the imperfect απέρριπτε and the first
            // person plural "-μαστε" (είμαστε, χρειαζόμαστε, ισχυριζόμαστε).
            new(@"(?<!\p{L})(?!(?:είτε|ούτε|μήτε|τότε|ώστε|έκτοτε|εκάστοτε|ενίοτε|απέρριπτε|\p{IsGreek}*(?:ποτε|πότε|πέντε|μαστε))(?!\p{L}))\p{IsGreek}{2,}τε(?!\p{L})", RegexOptions.IgnoreCase),
        ],
        ["tr"] =
        [
            // The pronouns; not the English "size" of an anchor, a file name or a setting ("request-size-limits", "Maximum Pool Size").
            new(@"(?<![\p{L}\-_.])(?<!Pool\s)(?:siz|sizin|size|sizi|sizde|sizden|sizinle|sizler|sizlere|sizce|sizinki)(?![\p{L}\-_=])", RegexOptions.IgnoreCase),
            // Second person plural endings: projeniz, seçebilirsiniz, seçtiğiniz, deneyiniz (not yalnız, henüz, deniz, önizleme or
            // English words such as tokenizer, organization; nor a suffix cited as a word: "-iniz").
            new(@"(?<!\p{L})(?<!(?:^|[^\p{L}])-)(?!(?i:yalnız|henüz|deniz|önizle|mekaniz|senkroniz|organiz|recogniz|unrecogniz|tokeniz))\p{L}+(?:n[iıuü]z|s[iıuü]n[iıuü]z)\p{L}*(?!\p{L})"),
            // -In imperatives of consonant stems: Seçin, Açın, Kaydedin, kontrol edin (not after an apostrophe: ContextIndex'in).
            new(@"(?<![\p{L}'’])(?:" + TurkishWords(TurkishImperatives) + @")(?!\p{L})"),
            // -yIn imperatives of vowel stems: Tıklayın, Deneyin, Bekleyin, Kullanmayın (not the genitives uzayın, düzeyin, olayın,
            // onayın, adayın …; one-syllable words such as oyun, koyun, şeyin are too short to match).
            new(@"(?<![\p{L}'’])\p{L}{2,}[aeıioöuü]y[ıiuü]n(?<!(?i:uzay|düzey|olay|onay|yüzey|aday|kolay|saray|alay|dikey|yatay|güney)[ıiuü]n)(?!\p{L})"),
        ],
        ["it"] =
        [
            // Lei, Suo … mid-sentence (capitalised: the polite pronoun, not "lei" = she).
            new(@"(?<![.!?:]\s)(?<!^)(?<!\n\s*)\b(?:Lei|Suo|Sua|Suoi|Sue)\b"),
            new(Imperatives(ItalianImperatives)),
        ],
    };

    /// <summary>
    /// Formal words that stay: a quoted text that is not the product's own (a legal name, a third-party message). Each entry is the
    /// source as the finding prints it (file or "Set key") and the matched word.
    /// </summary>
    private static readonly HashSet<(string Source, string Word)> Allowed =
    [
        // Grafana Cloud's own English button, quoted as it is shown.
        ("docs-site/i18n/es/docusaurus-plugin-content-docs/current/administration/observability.mdx", "Configure"),
        // The CLI's own English validation messages, quoted as the CLI prints them.
        ("docs-site/i18n/es/docusaurus-plugin-content-docs/current/cli/projects.md", "Use"),
        // The Windows dialog "Modifier les variables d'environnement pour votre compte", quoted as Windows shows it.
        ("docs-site/i18n/fr/docusaurus-plugin-content-docs/current/cli/install.md", "votre"),
        ("docs-site/i18n/fr/docusaurus-plugin-content-docs/current/installation/uninstall.md", "votre"),
        // Windows and macOS texts quoted as the operating system shows them (Control Panel item, SmartScreen, Gatekeeper).
        ("docs-site/i18n/el/docusaurus-plugin-content-docs/current/cli/install.md", "σας"),
        ("docs-site/i18n/el/docusaurus-plugin-content-docs/current/installation/uninstall.md", "σας"),
        ("docs-site/i18n/el/docusaurus-plugin-content-docs/current/installation/verify-download.md", "σας"),
        ("docs-site/i18n/el/docusaurus-plugin-content-docs/current/installation/windows.md", "σας"),
        // Grafana Cloud's own English button and the CLI's own English validation messages, quoted as they are shown.
        ("docs-site/i18n/pt/docusaurus-plugin-content-docs/current/administration/observability.mdx", "Configure"),
        ("docs-site/i18n/pt/docusaurus-plugin-content-docs/current/cli/projects.md", "Use"),
        // GitHub's own English field "Use workflow from", quoted as it is shown.
        ("docs-site/i18n/pt/docusaurus-plugin-content-docs/current/developer-guide/contributing.md", "Use"),
        // Windows' own Turkish wording, quoted as Windows shows it (a Control Panel link, the SmartScreen message).
        ("docs-site/i18n/tr/docusaurus-plugin-content-docs/current/installation/uninstall.md", "Hesabınız"),
        ("docs-site/i18n/tr/docusaurus-plugin-content-docs/current/installation/uninstall.md", "düzenleyin"),
        ("docs-site/i18n/tr/docusaurus-plugin-content-docs/current/installation/windows.md", "bilgisayarınızı"),
        // The English reason code "size" of the file limits (with binary, generated, encoding …), as the CLI prints it.
        ("CLI 'Reasons: size (larger than the limit: raise it wit'", "size"),
        ("docs-site/i18n/tr/docusaurus-plugin-content-docs/current/cli/reference.mdx", "size"),
    ];

    /// <summary>The culture folder of the Group Policy texts and the name that starts a language's paragraph in a multilingual README.</summary>
    private static readonly Dictionary<string, (string Culture, string Name)> Locales = new(StringComparer.Ordinal)
    {
        ["es"] = ("es-ES", "Español"),
        ["fr"] = ("fr-FR", "Français"),
        ["pt"] = ("pt-PT", "Português"),
        ["el"] = ("el-GR", "Ελληνικά"),
        ["tr"] = ("tr-TR", "Türkçe"),
        ["it"] = ("it-IT", "Italiano"),
    };

    /// <summary>Pages outside the documentation site that carry one paragraph or table row per language.</summary>
    private static readonly string[] MultilingualReadmes = ["deploy/grafana/native/README.md", "tools/benchmarks/realhw/README.md"];

    public static IEnumerable<string> EnforcedLanguages()
    {
        var extra = (Environment.GetEnvironmentVariable(ExtraLanguagesVariable) ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Converted.Concat(extra).Where(FormalMarkers.ContainsKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
    }

    public static TheoryData<string> ConvertedLanguages() => new(Converted.Where(FormalMarkers.ContainsKey).Order(StringComparer.Ordinal));

    [Theory]
    [MemberData(nameof(ConvertedLanguages))]
    public void Converted_languages_address_the_user_informally_everywhere(string code)
    {
        var findings = Findings(code).Where(f => !Allowed.Contains((f.Source, f.Word))).Select(f => f.ToString()).ToList();
        Assert.True(findings.Count == 0, $"{code}: formal address ({findings.Count}):\n" + string.Join("\n", findings.Take(400)));
    }

    /// <summary>The languages being converted (<see cref="ExtraLanguagesVariable"/>); nothing to do when the variable is not set.</summary>
    [Fact]
    public void Languages_being_converted_address_the_user_informally()
    {
        var findings = EnforcedLanguages().Where(c => !Converted.Contains(c))
            .SelectMany(c => Findings(c).Where(f => !Allowed.Contains((f.Source, f.Word))).Select(f => $"{c} {f}")).ToList();
        Assert.True(findings.Count == 0, $"formal address ({findings.Count}):\n" + string.Join("\n", findings.Take(400)));
    }

    /// <summary>Proves that the markers find the old formal forms and leave the informal ones and ordinary words alone.</summary>
    [Theory]
    [InlineData("es", "Elija un modelo para el chat.", true)]
    [InlineData("es", "No elija esta opción.", true)]
    [InlineData("es", "Abra la página y haga clic en «Guardar».", true)]
    [InlineData("es", "¿Desea eliminar el proyecto?", true)]
    [InlineData("es", "Asegúrese de que el servidor está en marcha.", true)]
    [InlineData("es", "El índice que usted creó.", true)]
    [InlineData("es", "Elige un modelo para el chat.", false)]
    [InlineData("es", "No cierres esta ventana. Haz clic en «Guardar».", false)]
    [InlineData("es", "¿Quieres eliminar el proyecto? Asegúrate de que el servidor está en marcha.", false)]
    [InlineData("es", "El servidor puede tardar; su índice se reconstruye. Proyecto creado con sus carpetas.", false)]
    [InlineData("es", "Introduce `Elija` en la terminal.", false)]
    [InlineData("fr", "Sélectionnez votre projet.", true)]
    [InlineData("fr", "Vous pouvez le supprimer.", true)]
    [InlineData("fr", "Sélectionne ton projet chez toi, assez vite.", false)]
    [InlineData("fr", "Faites glisser le fichier ici.", true)]
    [InlineData("fr", "Connectez-vous, puis choisissez un modèle.", true)]
    [InlineData("fr", "Le serveur envoie un lien à votre adresse.", true)]
    [InlineData("fr", "Veuillez patienter.", true)]
    [InlineData("fr", "Connecte-toi, puis fais glisser le fichier. Es-tu sûr de vouloir supprimer ce projet\u00a0?", false)]
    [InlineData("fr", "Les modifications faites hier sont enregistrées\u00a0; dites-le à l'administrateur.", true)]
    [InlineData("fr", "Les modifications faites hier sont enregistrées chez l'hébergeur.", false)]
    [InlineData("fr", "Jamais «\u00a0vous\u00a0», «\u00a0votre\u00a0» ni d'impératifs en «\u00a0-ez\u00a0».", false)]
    [InlineData("pt", "Selecione o modelo.", true)]
    [InlineData("pt", "Tem a certeza de que pretende eliminar?", true)]
    [InlineData("pt", "Seleciona o modelo. Tens a certeza?", false)]
    [InlineData("pt", "Abra a página e clique em «Guardar».", true)]
    [InlineData("pt", "Instale-o e reinicie o servidor.", true)]
    [InlineData("pt", "Certifique-se de que o servidor está em execução.", true)]
    [InlineData("pt", "Se preferir, pode alterar isto mais tarde.", true)]
    [InlineData("pt", "Deseja eliminar o projeto?", true)]
    [InlineData("pt", "Não feche esta janela.", true)]
    [InlineData("pt", "Por favor, aguarde.", true)]
    [InlineData("pt", "- Exija TLS e prefira chaves de acesso. Nunca publique as portas.", true)]
    [InlineData("pt", "Não o coloque em scripts.", true)]
    [InlineData("pt", "Não o coloques em scripts.", false)]
    [InlineData("pt", "Guarde a chave e aceite-a no cliente.", true)]
    [InlineData("pt", "O servidor recusou o pedido. Peça a um administrador que instale e ative o plugin.", true)]
    [InlineData("pt", "Abre a página e clica em «Guardar». Instala-o e certifica-te de que o servidor está em execução.", false)]
    [InlineData("pt", "Se preferires, podes alterar isto mais tarde. Não feches esta janela. Queres eliminar o projeto?", false)]
    [InlineData("pt", "Pede a um administrador que instale e ative o plugin e reinicie o servidor.", false)]
    [InlineData("pt", "Limite de nós predefinido. Aceite. Recolha de dados. Teste de ligação. Com um clique, à escolha.", false)]
    [InlineData("pt", "O servidor pode demorar; o seu índice é reconstruído.", false)]
    [InlineData("pt", "Introduz `Selecione` no terminal. Nunca «Selecione» nem «você».", false)]
    [InlineData("el", "Επιλέξτε το έργο σας.", true)]
    [InlineData("el", "Μπορείτε να το διαγράψετε.", true)]
    [InlineData("el", "Επίλεξε το έργο σου, είτε τώρα είτε τότε.", false)]
    [InlineData("el", "Ξεχάσατε τον κωδικό πρόσβασης;", true)]
    [InlineData("el", "Βεβαιωθείτε ότι ο διακομιστής εκτελείται.", true)]
    [InlineData("el", "Αν χρειάζεστε βοήθεια, στείλτε μήνυμα.", true)]
    [InlineData("el", "Σας ευχαριστούμε. Εσείς αποφασίζετε.", true)]
    [InlineData("el", "Μην κλείσετε αυτό το παράθυρο.", true)]
    [InlineData("el", "Ξέχασες τον κωδικό πρόσβασης; Βεβαιώσου ότι ο διακομιστής εκτελείται.", false)]
    [InlineData("el", "Αν χρειάζεσαι βοήθεια, στείλε μήνυμα. Σε ευχαριστούμε. Μην κλείσεις αυτό το παράθυρο.", false)]
    [InlineData("el", "Ο διακομιστής απέρριπτε το αίτημα, οπότε δεν άλλαξε τίποτε σε οποιοδήποτε έργο εδώ και πέντε λεπτά.", false)]
    [InlineData("el", "Το έργο και οι φάκελοί του: οπουδήποτε, οπωσδήποτε, έκτοτε, ώστε να μην αλλάξει ούτε ένα.", false)]
    [InlineData("el", "Ποτέ «Επιλέξτε» ή «σας».", false)]
    [InlineData("el", "Είμαστε έτοιμοι· δεν ισχυριζόμαστε ότι χρειαζόμαστε κάτι άλλο.", false)]
    [InlineData("tr", "Projenizi seçin ve kaydedebilirsiniz.", true)]
    [InlineData("tr", "Size bir bağlantı gönderdik.", true)]
    [InlineData("tr", "Projeni seç; yalnızca yöneticiler görebilir.", false)]
    [InlineData("tr", "Bir model seçin.", true)]
    [InlineData("tr", "Ayarları kaydedin ve sunucuyu yeniden başlatın.", true)]
    [InlineData("tr", "İndirin, ardından «Kaydet» düğmesine tıklayın.", true)]
    [InlineData("tr", "Bu pencereyi kapatmayın.", true)]
    [InlineData("tr", "Projeyi silmek istediğinizden emin misiniz?", true)]
    [InlineData("tr", "Hoş geldiniz.", true)]
    [InlineData("tr", "Bir model seç. Ayarları kaydet ve sunucuyu yeniden başlat. Bu pencereyi kapatma.", false)]
    [InlineData("tr", "Projeyi silmek istediğinden emin misin? Hoş geldin.", false)]
    [InlineData("tr", "Modelin adı, projenin sahibi ve sunucunun sürümü henüz görünmüyor; önizleme yalnızca yöneticilere açık.", false)]
    [InlineData("tr", "Vektör uzayının boyutu, olayın düzeyi ve onayın durumu; ContextIndex'in sorun listesi.", false)]
    [InlineData("tr", "`seçin` komutunu tokenizer ile çalıştır.", false)]
    [InlineData("tr", "Asla \"siz\", \"-iniz\" veya \"-in\" emir kipleri kullanılmaz.", false)]
    [InlineData("tr", "Kodu e-postanıza gönderdik.", true)]
    [InlineData("it", "Per continuare, scelga il Suo progetto.", true)]
    [InlineData("it", "Inserisca la chiave.", true)]
    [InlineData("it", "Seleziona il tuo progetto. Lei è qui. Confermi di nuovo l'uso. Attivi nelle ultime 24 ore.", false)]
    [InlineData("es", "Pide a un administrador que instale y active el plugin y reinicie el servidor.", false)]
    [InlineData("es", "Cuando muevas el directorio, defina la variable.", true)]
    [InlineData("es", "Pide a un administrador que la añada a ContextIndex:AllowedSourceRoots, p. ej., la carpeta, y reinicie el servidor.", false)]
    [InlineData("es", "Nunca «usted», «Elija», «Haga clic» ni «¿Desea…?».", false)]
    [InlineData("es", "El servidor registra: Use HTTPS or a TLS-terminating reverse proxy and set the base URL.", false)]
    [InlineData("es", "## Cierre de sesión inesperado", false)]
    [InlineData("es", "La GPU no se detecta en este servidor: elija otra.", true)]
    [InlineData("es", "No se pudo abrir (consulte el registro del servidor).", true)]
    [InlineData("es", "La GPU no se detecta en este servidor: elige otra (consulta el registro).", false)]
    [InlineData("fr", "Message\u00a0: <span class=\"ci-ui\">Vos conversations sont supprimées.</span>", true)]
    [InlineData("pt", "A autenticação falhou: verifique o nome de utilizador.", true)]
    [InlineData("pt", "A autenticação falhou: verifica o nome de utilizador (consulta o registo).", false)]
    [InlineData("el", "[Εγκαταστήστε το πρόγραμμα](#how-to-install-the-driver-on-linux-or-in-docker).", true)]
    [InlineData("tr", "Boş bir veritabanı kullanın.", true)]
    [InlineData("tr", "Boş bir veritabanı kullan.", false)]
    public void The_markers_find_the_formal_forms(string code, string text, bool formal) =>
        Assert.Equal(formal, Scan(code, "test", "test", text).Any());

    /// <summary>
    /// How many texts and documentation pages still carry a formal marker, per language (written to the test output, and to the file
    /// named by <c>CONTEXTINDEX_ADDRESS_REPORT</c>): the size of each language's conversion.
    /// </summary>
    [Fact]
    public void Formal_markers_left_per_language()
    {
        var table = new StringBuilder("| Language | UI texts | API texts | CLI texts | Docs pages | Docs markers |\n|---|---|---|---|---|---|\n");
        foreach (var code in FormalMarkers.Keys.Order(StringComparer.Ordinal))
        {
            var findings = Findings(code).ToList();
            int Texts(string kind) => findings.Where(f => f.Kind == kind).Select(f => f.Source).Distinct(StringComparer.Ordinal).Count();
            table.Append($"| {code} | {Texts("ui")} | {Texts("api")} | {Texts("cli")} | {Texts("docs")} | {findings.Count(f => f.Kind == "docs")} |\n");
        }
        Xunit.TestContext.Current.TestOutputHelper?.WriteLine(table.ToString());
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_ADDRESS_REPORT") is { Length: > 0 } report) File.WriteAllText(report, table.ToString());
        Assert.Contains("| es |", table.ToString(), StringComparison.Ordinal);
    }

    private sealed record Finding(string Kind, string Source, string Word, string Excerpt)
    {
        public override string ToString() => $"{Source}: '{Word}' in '…{Excerpt}…'";
    }

    /// <summary>Every formal marker of a language in its UI texts, API reference, CLI reference texts and documentation pages.</summary>
    private static IEnumerable<Finding> Findings(string code)
    {
        var root = TestHost.RepositoryRoot();
        foreach (var (set, kind) in new[] { ("SharedResource", "ui"), ("ApiDocs", "api") })
        {
            var file = Path.Join(root, "src", "ContextIndex.Web", "Resources", $"{set}.{code}.resx");
            foreach (var data in XDocument.Load(file).Root!.Elements("data"))
                foreach (var finding in Scan(code, kind, $"{set} {(string)data.Attribute("name")!}", (string?)data.Element("value") ?? ""))
                    yield return finding;
        }
        foreach (var (source, text) in OtherUiTexts(root, code))
            foreach (var finding in Scan(code, "ui", source, text)) yield return finding;
        foreach (var file in MultilingualReadmes)
            foreach (var finding in Scan(code, "docs", file, ReadmeParagraph(root, file, code))) yield return finding;
        var cli = Path.Join(root, "tests", "ContextIndex.IntegrationTests", "CliReference", "Translations", $"{code}.json");
        foreach (var (english, text) in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(cli))!)
            foreach (var finding in Scan(code, "cli", $"CLI '{english[..Math.Min(50, english.Length)]}'", text)) yield return finding;
        // As in the German check: the generated release notes quote the changelog and the cut versions are frozen copies.
        var site = Path.Join(root, "docs-site");
        foreach (var file in Directory.EnumerateFiles(Path.Join(site, "i18n", code), "*", SearchOption.AllDirectories)
            .Where(f => !GeneratedDocsPages.IsGenerated(site, f) && !f.Replace('\\', '/').Contains("/docusaurus-plugin-content-docs/version-", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal))
        {
            var shown = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var (key, message) in DocusaurusMessages(JsonNode.Parse(File.ReadAllText(file)), ""))
                    foreach (var finding in Scan(code, "docs", shown, message)) yield return finding with { Source = shown };
            }
            else if (file.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase))
                foreach (var finding in Scan(code, "docs", shown, File.ReadAllText(file))) yield return finding;
        }
    }

    /// <summary>
    /// The interface texts that are not in <c>SharedResource</c> or <c>ApiDocs</c>: the API explorer (only the languages Scalar does not ship),
    /// the tray menu of the client agent and its Group Policy texts.
    /// </summary>
    private static IEnumerable<(string Source, string Text)> OtherUiTexts(string root, string code)
    {
        var scalar = Path.Join(root, "src", "ContextIndex.Web", "Resources", $"ScalarUi.{code}.resx");
        if (File.Exists(scalar))
            foreach (var data in XDocument.Load(scalar).Root!.Elements("data"))
                yield return ($"ScalarUi {(string)data.Attribute("name")!}", (string?)data.Element("value") ?? "");
        var tray = Path.Join(root, "src", "ContextIndex.Agent", "Cli", "Tray", "tray-strings.json");
        foreach (var (key, text) in JsonNode.Parse(File.ReadAllText(tray))![code]!.AsObject())
            yield return ($"Tray {key}", (string?)text ?? "");
        var hostTray = Path.Join(root, "src", "ContextIndex.Cli", "Tray", "host-tray-strings.json");
        foreach (var (key, text) in JsonNode.Parse(File.ReadAllText(hostTray))![code]!.AsObject())
            yield return ($"Host tray {key}", (string?)text ?? "");
        var policies = Path.Join(root, "contrib", "policies", Locales[code].Culture, "ContextIndexAgent.adml");
        foreach (var element in XDocument.Load(policies).Descendants().Where(e => !e.HasElements))
            yield return ($"ADML {code} {(string?)element.Attribute("id") ?? element.Name.LocalName}", element.Value);
    }

    /// <summary>The paragraph or table row of a language in a multilingual README; a missing one fails instead of passing unread.</summary>
    private static string ReadmeParagraph(string root, string file, string code)
    {
        var name = Locales[code].Name;
        var paragraph = File.ReadLines(Path.Join(root, file)).SingleOrDefault(l =>
            l.StartsWith($"**{name}.**", StringComparison.Ordinal) || l.StartsWith($"| {name} |", StringComparison.Ordinal));
        Assert.True(paragraph is not null, $"{file}: no paragraph of {name}");
        return paragraph!;
    }

    private static IEnumerable<Finding> Scan(string code, string kind, string source, string value)
    {
        var text = Prose(value);
        foreach (var marker in FormalMarkers[code])
            foreach (Match match in marker.Matches(text))
            {
                // A word quoted as a word («usted», «Haga clic», „Sie“) is not an address, nor is a quoted English message ("Use HTTPS
                // or …", a server log line that is shown in English).
                var end = match.Index + match.Length;
                // French puts a no-break space inside the guillemets: « vous ».
                var from = match.Index - 1;
                if (from > 0 && text[from] is '\u00a0' or '\u202f' or ' ' && text[from - 1] == '«') from--;
                if (QuotedWord().IsMatch(text[Math.Max(0, from)..Math.Min(text.Length, end + 20)])) continue;
                if (EnglishWords().Matches(text[Math.Max(0, match.Index - 60)..Math.Min(text.Length, end + 60)]).Count >= 2) continue;
                yield return new(kind, source, match.Value, text[Math.Max(0, match.Index - 50)..Math.Min(text.Length, end + 50)].ReplaceLineEndings(" "));
            }
    }

    /// <summary>
    /// The prose of a text: fenced code blocks, code spans, URLs, link targets, heading ids, HTML comments, tags and placeholders are
    /// removed. An opening tag becomes "&gt;", the start of a label or a quoted message, so a word right after it is still found.
    /// </summary>
    private static string Prose(string value) => NotProse().Replace(value.ReplaceLineEndings("\n"), m => m.Value switch
    {
        var v when v.StartsWith("```", StringComparison.Ordinal) => "\n\n",
        ['<', var c, ..] v when char.IsLetter(c) && !v.EndsWith("/>", StringComparison.Ordinal) => ">",
        [']', ..] => "]",
        ['{', '#', ..] => "",
        _ => "0",
    });

    /// <summary>A word at the start of a short quotation of words: «Elija», «Haga clic», „Sie“, « vous ».</summary>
    [GeneratedRegex(@"^[«„“""][\u00a0\u202f ]?[^«»„“”""\n]{1,20}[»“”""]")]
    private static partial Regex QuotedWord();

    /// <summary>English function words: a sentence around the match is an English message quoted as it is shown.</summary>
    [GeneratedRegex(@"\b(?:the|is|are|or|an|not|to|of|and|be|in|it|by|with|from|for|this|that|on)\b")]
    private static partial Regex EnglishWords();

    [GeneratedRegex(@"```[\s\S]*?```|`[^`\n]*`|\]\([^)\s]*\)|\{#[^}\n]*\}|https?://[^\s)\]>""']+|<!--[\s\S]*?-->|</?[A-Za-z][^<>]*>|\{\d+(?:[,:][^{}]*)?\}")]
    private static partial Regex NotProse();

    /// <summary>The translated texts of a Docusaurus translation file: every "message" value with its key.</summary>
    private static IEnumerable<(string Key, string Message)> DocusaurusMessages(JsonNode? node, string key)
    {
        switch (node)
        {
            case JsonObject entry:
                foreach (var (name, child) in entry)
                {
                    if (name == "message" && child is JsonValue message) yield return (key, (string?)message ?? "");
                    else if (name != "description") foreach (var nested in DocusaurusMessages(child, name)) yield return nested;
                }
                break;
            case JsonArray items:
                foreach (var item in items) foreach (var nested in DocusaurusMessages(item, key)) yield return nested;
                break;
        }
    }
}
