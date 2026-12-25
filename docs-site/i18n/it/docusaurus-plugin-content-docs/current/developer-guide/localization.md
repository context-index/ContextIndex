---
title: "Localizzazione"
description: "Le nove lingue dell'interfaccia: file di risorse, scelta della lingua, arabo da destra a sinistra, formati, font, aggiunta di testi e lingue e test che ne verificano la correttezza."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

L'interfaccia web è disponibile in nove lingue. Questa pagina spiega dove si trovano i testi, come viene assegnata la lingua a una richiesta, cosa
comporta il layout da destra a sinistra per il markup e gli stili e come aggiungere un testo o un'intera lingua senza far fallire i test.

L'API HTTP, gli strumenti MCP e i log rimangono intenzionalmente **in inglese**: i loro messaggi sono stabili e ricercabili. L'interfaccia mostra
gli stessi messaggi dei servizi tradotti (vedi [Messaggi dei servizi](#service-messages)).

## Le nove lingue {#the-nine-languages}

L'elenco è `UiLanguages.All` in `src/ContextIndex.Web/UiLanguages.cs`, nell'ordine del selettore della lingua. Il middleware di
localizzazione delle richieste, l'endpoint `/culture/set` e il selettore leggono tutti questo elenco.

| Codice | Lingua (nome nativo) | Bandiera nel selettore | Direzione | Note |
|---|---|---|---|---|
| `en` | English | Stati Uniti (`us.svg`) | da sinistra a destra | Predefinita e di ripiego (le risorse neutre) |
| `de` | Deutsch | Svizzera (`ch.svg`) | da sinistra a destra | Forma informale «du», ortografia del tedesco standard svizzero |
| `ar` | العربية | Siria (`sy.svg`, la bandiera attuale adottata nel 2025) | **da destra a sinistra** | Arabo standard moderno |
| `tr` | Türkçe | Turchia (`tr.svg`) | da sinistra a destra | |
| `fr` | Français | Francia (`fr.svg`) | da sinistra a destra | |
| `es` | Español | Spagna (`es.svg`) | da sinistra a destra | Spagna |
| `it` | Italiano | Italia (`it.svg`) | da sinistra a destra | |
| `pt` | Português | Portogallo (`pt.svg`) | da sinistra a destra | Portoghese europeo |
| `el` | Ελληνικά | Grecia (`gr.svg`) | da sinistra a destra | |

:::note[Traduzioni assistite da strumenti automatici]

Le versioni inglese e tedesca sono curate dal progetto. Le altre lingue sono state tradotte con l'assistenza dell'IA e vengono verificate
automaticamente (insieme completo di chiavi, segnaposto, assenza di valori vuoti) e tramite revisione dell'interfaccia, ma non ancora da persone madrelingua.
Le correzioni da parte di persone madrelingua sono benvenute: modifica `SharedResource.<code>.resx` in una pull request (vedi
[Contribuire](./contributing.md)).

:::

## Dove si trovano i testi {#where-the-texts-live}

Tutti i file di risorse si trovano in `src/ContextIndex.Web/Resources/`. L'inglese è il file di risorse neutro (senza suffisso di lingua); ogni altra
lingua ha un file per ciascun insieme di risorse.

| Insieme di risorse | File | Accesso tramite | Contenuto |
|---|---|---|---|
| `SharedResource` | `SharedResource.resx` e `SharedResource.<code>.resx` (otto file) | `IStringLocalizer<SharedResource>` (il `L[...]` dei componenti) | Tutti i testi dell'interfaccia e le traduzioni `Svc_<Code>` dei messaggi dei servizi |
| `ApiDocs` | `ApiDocs.resx` e `ApiDocs.<code>.resx` (otto file) | `ApiDocsLocalizer` | Il testo leggibile del documento OpenAPI per la documentazione di riferimento dell'API in `/api/docs` |
| `ScalarUi` | `ScalarUi.resx`, `ScalarUi.it.resx`, `ScalarUi.tr.resx`, `ScalarUi.el.resx` | `ApiReferenceLocalization` | I testi dell'interfaccia della documentazione di riferimento dell'API (Scalar) per le lingue non incluse in Scalar |

Se manca una chiave in una lingua, viene usato il testo inglese come ripiego, in ogni cultura della lingua (`pt-PT` e `pt-BR` usano `pt`,
`de-CH` usa `de`).
Ogni modifica aggiunge i suoi testi in tutte e nove le lingue nella stessa modifica. Una chiave presente solo in inglese è una **traduzione in
sospeso**: per impostazione predefinita i test riportano le chiavi in sospeso (il loro numero e le prime) invece di fallire. La CI li esegue con
`CONTEXTINDEX_STRICT_TRANSLATIONS=1`, in cui una traduzione in sospeso fa fallire i test, così nessuna arriva su `main` o in una versione rilasciata (vedi [Test](#tests)).

### Nomi delle chiavi {#key-names}

Le chiavi sono in PascalCase e di solito iniziano con il prefisso della propria area, così i testi correlati risultano raggruppati nell'ordinamento. I prefissi più comuni:
`Ai` (modelli di IA locali), `Chat`, `Ntf` (notifiche), `Plugin`, `Mon` (monitoraggio), `Gx` (esplorazione del grafo), `Model`, `Project`,
`Upd` (aggiornamenti), `Diag` (diagnostica), `Db`, `Database` e `Storage`, `Rn` (note di rilascio), `Gs` (ricerca globale), `Nav`
(navigazione), `Setup` e `Svc_` per i messaggi dei servizi. Scegli il prefisso della pagina o del componente a cui appartiene il testo.

### Conteggi e plurali {#counts-and-plurals}

Un testo con un conteggio usa un argomento plurale in stile ICU, così mostra «1 progetto» e «2 progetti», mentre l'arabo dispone delle sue sei forme:

```xml
<value>{0, plural, one {# project} other {# projects}}</value>                         <!-- en -->
<value>{0, plural, zero {# مشروع} one {مشروع واحد} two {مشروعان} few {# مشاريع} many {# مشروعًا} other {# مشروع}}</value>  <!-- ar -->
```

- `IStringLocalizer<SharedResource>` è `PluralStringLocalizer` (`AddUiLocalization()`): `L["ProjectCount", n]` sceglie la forma secondo
  le regole del plurale della lingua dell'interfaccia (`Localization/PluralFormat.cs`, CLDR). Inglese, tedesco, turco, spagnolo, italiano, portoghese
  europeo e greco hanno `one` (esattamente 1) e `other`; il francese ha `one` (0 e 1) e `other`; l'arabo ha `zero`, `one`, `two`,
  `few` (3–10), `many` (11–99) e `other`. Una forma esatta `=0 {…}` ha la precedenza sulle categorie.
- `#` è il conteggio così come è stato passato (formattato come `{0}`); una forma può contenere altri segnaposto (`{1}`). Usa un argomento per
  ciascun sostantivo a cui si riferisce un conteggio: `{0, plural, …} · {1, plural, …}`. L'argomento può essere un numero o un numero già formattato («1,234»).
- Ogni lingua fornisce esattamente le proprie categorie e ogni forma mostra `#` (in arabo zero, uno e due possono essere scritti in lettere: «مشروع واحد»,
  «مشروعان»). Concorda verbi e aggettivi all'interno della forma («1 file non riuscito» / «2 file non riusciti»). Non scrivere mai «(s)».
- Le notifiche usano le stesse regole nella lingua del destinatario (`ResxNotificationTextLocalizer`). I messaggi dei servizi (`Svc_*`) mantengono
  esattamente il testo inglese del server, perché viene confrontato per trovare la traduzione. I testi che un altro modulo formatta autonomamente
  (il rapporto diagnostico, `DiagRpt*`) rimangono semplici stringhe di formato.

### Messaggi dei servizi {#service-messages}

Gli errori di convalida e di dominio dei servizi sono modelli di messaggio in inglese in `ContextIndex.Core.Text.ServiceMessages`, ad esempio
`A project with id '{0}' already exists.` L'API HTTP li restituisce in inglese. L'interfaccia li traduce con
`ServiceMessageLocalizer`: il messaggio viene confrontato con i modelli in inglese e la risorsa `Svc_<Code>` (in questo caso
`Svc_ProjectIdExists`) viene formattata con gli argomenti estratti. Un messaggio senza modello o senza risorsa viene mostrato
invariato. Un nuovo modello in `ServiceMessages` richiede quindi `Svc_<Code>` in tutti e nove i file `SharedResource`.

## Come viene assegnata la lingua a una richiesta {#how-a-request-gets-its-language}

`ContextIndexWebHost` chiama `UseRequestLocalization` con l'inglese come cultura predefinita e le nove lingue come culture
supportate, e con un solo provider della cultura della richiesta: il cookie di cultura `.AspNetCore.Culture` impostato dal selettore della lingua. Senza
il cookie, l'interfaccia è in inglese. Né l'header `Accept-Language` del browser né `?culture=` / `?ui-culture=` nella stringa di
query cambiano la lingua, quindi un browser impostato in tedesco mostra l'inglese finché l'utente non sceglie una lingua. Anche il pacchetto diagnostico
segue il cookie; non ha parametri di cultura.

Una cultura che non rientra nelle nove (ad esempio `ja`) usa l'inglese come ripiego; una cultura regionale usa la propria lingua (`de-CH` usa
`de`, `ar-SY` usa `ar`).

### Il selettore della lingua {#the-language-picker}

Il selettore (`Components/UI/LanguageSwitch.razor`) si trova nella barra superiore e nelle pagine di accesso, configurazione e consenso. Ogni lingua è un
link a `/culture/set?culture=<code>&returnUrl=…` (`Security/AccountEndpoints.cs`), che:

- memorizza il cookie di cultura `.AspNetCore.Culture` per **un anno** (HttpOnly, `SameSite=Lax`, contrassegnato come essenziale);
- per un utente che ha effettuato l'accesso, memorizza anche la lingua come **lingua delle notifiche** dell'utente: le notifiche via e-mail, Telegram e webhook
  sono scritte nell'ultima lingua scelta dall'utente;
- torna a `returnUrl` (solo indirizzi locali). Un codice sconosciuto non modifica nulla.

Il selettore è un elemento espandibile `<details>`: il pulsante mostra la bandiera attuale e il codice breve (`EN`, `AR` …) e ha il nome
«Lingua: Italiano» (`LanguagePickerLabel`) per i lettori di schermo; l'elenco mostra la bandiera e il nome nativo di ogni lingua. Funziona
senza script; `wwwroot/js/ci.js` aggiunge la gestione dei tasti freccia, Home/End, Escape e la chiusura con un clic all'esterno. Le bandiere sono elementi decorativi
(`alt=""`), SVG ospitati localmente da [flag-icons](https://github.com/lipis/flag-icons) (MIT, `wwwroot/lib/flag-icons`, elencati in
`THIRD-PARTY-NOTICES.md`), perché Windows non visualizza le emoji delle bandiere.

### Gli aggiornamenti in tempo reale mantengono la cultura dell'utente {#live-updates-keep-the-users-culture}

La cultura si propaga con il contesto di esecuzione. Un evento generato da un thread in background (l'avanzamento dell'indicizzatore, il campionatore di sistema, un
download, un timer, una modifica di un altro utente) provocherebbe altrimenti il rendering di una pagina con la cultura di quel thread: la lingua e il formato
dell'ora del server anziché quelli dell'utente. `CircuitCulture` acquisisce le culture del circuito quando viene creato un componente, e
`CultureAwareComponentBase` e `CultureAwareLayoutComponentBase` (in `Components/UI`) le applicano a ogni `InvokeAsync`. Le pagine ottengono
questo comportamento tramite `AppComponentBase`. Deriva i nuovi componenti che visualizzano eventi in background da una di queste classi base
(`CircuitCultureTests`).

## Formati {#formats}

Date e numeri usano la cultura di formattazione della lingua dell'interfaccia (`UiLanguages.FormattingCulture`). Per i dati tecnici, l'arabo
fa eccezione: cifre latine (0-9), `.` come separatore decimale e `,` come separatore delle migliaia, calendario gregoriano, date numeriche
`dd/MM/yyyy` (`20/11/2026`) e orari a 24 ore (`HH:mm`, `HH:mm:ss`) senza caratteri di controllo bidirezionale. L'interfaccia mostra soprattutto
dimensioni, latenze, versioni, numeri di riga e timestamp che gli utenti confrontano con log, codice e altri strumenti.

## Da destra a sinistra (arabo) {#right-to-left-arabic}

`Components/App.razor` genera `<html lang="@UiLanguages.Current.Code" dir="@UiLanguages.Current.Direction">`, quindi le pagine in arabo hanno
`dir="rtl"`. Il layout si dispone automaticamente in modo speculare purché gli stili seguano queste regole:

- **Solo proprietà logiche.** `margin-inline-start/end`, `padding-inline`, `inset-inline-start/end`, `border-inline-start/end`,
  `text-align: start/end`, `float: inline-end`, mai `left`/`right` per il layout. La griglia della struttura dell'interfaccia posiziona così la barra laterale a destra,
  mentre pannelli a scomparsa, menu, notifiche toast e menu a discesa si aprono dal lato speculare. I valori fisici si mantengono solo dove la geometria non deve
  essere specchiata (numeri di riga del codice, area del grafo, aree di tracciamento dei grafici, un tooltip centrato).
- **Le icone direzionali vengono specchiate.** `Icon` aggiunge `ci-icon-flip` a frecce, chevron, icone di compressione/espansione, invio e disconnessione
  (`Icons.IsDirectional`), e `css/rtl.css` le specchia. Usa `ci-flip-rtl` per le frecce testuali che indicano «avanti». Anche il separatore del percorso
  di navigazione viene specchiato.
- **Isole da sinistra a destra.** Il codice (`code`, `pre`, `kbd`, `samp`, blocchi di codice e visualizzatore del sorgente), i valori a spaziatura fissa (`ci-mono`:
  percorsi, identificatori, chiavi, versioni), i numeri nelle tabelle (`ci-num`), l'indicatore delle risorse, l'area del grafo e le aree di tracciamento dei grafici mantengono
  la direzione da sinistra a destra (`direction: ltr; unicode-bidi: isolate`). Aggiungi `ci-ltr` agli altri elementi che non devono essere riordinati. Gli estratti
  dei risultati di ricerca e le righe dei documenti usano `unicode-bidi: plaintext`, così ogni riga assume la direzione del proprio testo.
- **Nessuna spaziatura tra le lettere** nel testo arabo: separerebbe le lettere legate. `css/rtl.css` imposta `letter-spacing: 0` per
  tutto tranne il codice e `ci-mono`, e un'interlinea leggermente maggiore. Il logotipo «ContextIndex» rimane in caratteri latini e mantiene la propria spaziatura.
- **Grafici e grafi** mantengono gli assi e la disposizione da sinistra a destra; legende, barre degli strumenti ed etichette seguono la pagina.

`css/rtl.css` contiene solo ciò che le proprietà logiche non possono esprimere. Viene caricato dopo gli stili con ambito limitato ai componenti.

## Font {#fonts}

I font sono ospitati localmente in `src/ContextIndex.Web/wwwroot/fonts` (SIL Open Font License 1.1, file di licenza `OFL-*.txt`); l'interfaccia
non carica nulla da servizi di font. `css/fonts.css` li dichiara con un `unicode-range`, così il browser scarica un sottoinsieme
solo quando una pagina contiene i relativi caratteri.

| Font | Sottoinsiemi | Utilizzo |
|---|---|---|
| Inter | Latino, latino esteso (turco), greco | Testo dell'interfaccia (`--ci-font-ui`) |
| JetBrains Mono | Latino, latino esteso, greco | Codice e valori a spaziatura fissa (`--ci-font-mono`); l'elenco dei font include Noto Sans Arabic subito dopo, così il testo arabo all'interno di un elemento a spaziatura fissa mantiene le lettere legate, mentre lettere latine e cifre rimangono a spaziatura fissa |
| Noto Sans Arabic | Arabo | Testo arabo |
| Space Grotesk | Latino, latino esteso | Logotipo e testi in evidenza (`--ci-font-display`) |

Per gli altri sistemi di scrittura si usano i font di sistema come ripiego. Il testo che non è codice o un identificatore (conteggi, etichette) usa il font dell'interfaccia; usa
`font-variant-numeric: tabular-nums` dove le cifre devono essere allineate.

## Regole di traduzione {#translation-rules}

- Mantieni esattamente i segnaposto `{0}`, `{1}` … (riordinali per ottenere un ordine naturale delle parole), i nomi dei prodotti e dei protocolli, gli identificatori del codice,
  le chiavi di configurazione, i nomi dei file, gli URL, i `<tokens>` e i tasti della tastiera (`Ctrl+K`, `Enter`).
- **Tedesco**: forma informale («du», «dein», «dir»; imperativi come «Wähle», «Speichere»; «du» in minuscolo) e ortografia
  svizzera: mai «ß» («Grösse», «schliessen»). «Sie», «Ihr» e «Ihnen» con l'iniziale maiuscola non sono ammessi in nessun punto: una frase che inizia
  con «Sie» nel senso di «essi» deve invece esplicitare il soggetto («Diese Ordner werden …»), così non può essere interpretata come forma di cortesia.
- **Ogni lingua si rivolge all'utente in modo informale**, nella dashboard, nella documentazione di riferimento dell'API e della CLI, nella
  documentazione, nel sito web, nello store e nelle e-mail: tedesco «du», italiano «tu», francese «tu», spagnolo «tú», portoghese «tu», greco «εσύ»,
  turco «sen»; l'arabo resta arabo standard moderno alla seconda persona singolare maschile. Le forme approvate sono nella voce `you` del glossario:
  - **Italiano**: «tu» (imperativi come «Seleziona», «puoi», «tuo»); le etichette e le istruzioni nelle pagine di amministrazione possono usare
    l'infinito impersonale. Mai «Lei», «Suo» o l'imperativo di cortesia («Selezioni»).
  - **Spagnolo**: «tú» (imperativi «Elige», «Introduce», «Haz clic», «Consulta»; «puedes», «tu proyecto»; alla forma negativa «No cierres»;
    «¿Quieres…?», «Asegúrate», «Inténtalo»). Mai «usted», «Elija», «Haga clic», «¿Desea…?», «Asegúrese». «Su» resta dove significa
    «suo» o «loro».
  - **Francese**: «tu» («Sélectionne», «tu peux», «ton projet»), mai «vous», «votre» o imperativi in «-ez».
  - **Portoghese** (europeo): «tu» («Seleciona», «podes», «o teu projeto», «Tens a certeza?»), mai «você», «o seu»
    nel senso di «tuo» o l'imperativo alla terza persona («Selecione»).
  - **Greco**: «εσύ» («Επίλεξε», «μπορείς», «το έργο σου»), mai «εσείς», «σας» o «Επιλέξτε».
  - **Turco**: «sen» («Seç», «seçebilirsin», «projen»), mai «siz», «-iniz» o imperativi in «-in». Non aggiungere mai un
    suffisso di caso a un segnaposto; riformula invece il testo.
  - **Arabo**: pulsanti con nomi verbali (حذف، حفظ). `pt` usa il lessico del portoghese europeo.

  Tutte le lingue sono convertite e usano un solo registro in ogni testo, così nessuna pagina mescola i due registri. `FormOfAddressTests`
  fallisce in presenza di un indicatore formale in qualsiasi testo dell'interfaccia, testo della documentazione di riferimento dell'API e della CLI
  e pagina della documentazione di ogni lingua dell'elenco `FormOfAddressTests.Converted` (de, it, es, fr, el, pt, tr; una nuova lingua entra
  nell'elenco con la sua conversione, e `CONTEXTINDEX_ADDRESS_LANGUAGES=<code>` la controlla durante la conversione) e conta gli indicatori
  rimasti per lingua (`Formal_markers_left_per_language`, scritto anche nel file indicato da `CONTEXTINDEX_ADDRESS_REPORT`).
  Legge anche i testi che si trovano fuori da quei file: l'esploratore API (`ScalarUi`), il menu dell'area di notifica (`tray-strings.json`) e i testi dei criteri di gruppo (`.adml`) dell'agente client, oltre ai README con un paragrafo per lingua. Le parole che
  sono anche forme di terza persona («puede», «su», «pode») non sono indicatori: controllale leggendo la frase.
- I testi che l'utente invia a un assistente IA (prompt suggeriti per la chat, il prompt pgvector generato) possono rivolgersi all'assistente
  in modo informale.
- Punteggiatura della lingua: spagnolo `¿…?`, greco `;` come punto interrogativo, arabo `؟ ؛ ،`, francese con spazio non separabile prima di
  `: ; ? !` nei testi dell'interfaccia, «…» dove presente in inglese.
- Mantieni la terminologia delle traduzioni esistenti (progetto, cartella sorgente, esecuzione di indicizzazione, entità, evidenze, chunk, embedding …).
  L'**arabo** ha regole di stile proprie, riportate qui sotto.

### Stile dell'arabo {#arabic-style}

L'interfaccia araba deve leggersi come se fosse stata scritta in arabo, non tradotta parola per parola dall'inglese:

- **«Code»** è «الكود البرمجي» alla prima menzione in un testo e «الكود» in seguito; **«source code»** è «الكود المصدري».
  Mai «شيفرة» in nessuna forma (الشيفرة، الشيفرة البرمجية، الشيفرة المصدرية، شيفرته): `TranslationStyleTests` fallisce in questo caso. Le
  etichette molto brevi, dove lo spazio è ridotto, possono usare «الكود» o «كود» da soli (il chip del tipo «كود», il pulsante «نسخ الكود», `{0} كود`).
  «الكود» è maschile: aggettivi, verbi e pronomi concordano con esso («الكود المصدري متاح»، «الكود البرمجي والتوثيق
  المفهرسَين»، «كوده المصدري»).
- **Nessun possessivo letterale.** Non tradurre «your» meccanicamente: niente «الخاص بك / الخاصة بك», niente «كودك», «شيفرتك»,
  «وكيلك». Ometti il possessivo quando il contesto è chiaro («ربط وكلاء البرمجة»، «أضف أول مشروع»، «اسم المستخدم»); mantieni un
  pronome suffisso solo dove la proprietà conta (i tuoi progetti rispetto a quelli di altri utenti: «مشاريعك»، «محادثاتك»، «كلمة مرورك»).
- **Frasi verbali.** Nei messaggi preferisci un verbo a «تم + nome verbale»: «حُفظت الإعدادات»، «أُنشئ المشروع»، «أُبطل المفتاح»
  invece di «تم حفظ / تم إنشاء / تم إبطال». Preferisci un verbo o una relativa a «بواسطة» («يستخدمه» per «Used by»,
  «طلبه» per «Requested by»).
- **Connettivi naturali.** Collega le affermazioni correlate con «و» «ف» «لذا» «إذ» «لكن» invece di metterle in fila con due punti e
  punti e virgola; evita «كـ» per «as» («بوصفه»، «في صورة»), «بشكل + aggettivo» (usa l'avverbio: «تطابقًا تامًا»، «على نحو سليم»)
  e «بدون» (usa «دون»).
- **Le etichette sono brevi.** Pulsanti e voci di menu sono nomi verbali («حذف»، «حفظ»، «تعيينه افتراضيًا»); i chip di stato sono aggettivi
  che concordano con ciò che descrivono («ناجح»، «فاشل»، «ملغى»; un processo o un database: «مكتملة»، «فاشلة»). Non aggiungere parole di cui un
  pulsante non ha bisogno.
- Solo **arabo standard moderno**, nessuna forma colloquiale; la seconda persona singolare maschile quando ci si rivolge all'utente.
- **Termini coerenti**: «الرسم البياني للمعرفة / للملفات» (non «رسم المعرفة البياني»)، «الملف التعريفي» per ogni profilo, compreso quello
  dell'utente (mai «الملف الشخصي» o «ملفك الشخصي»)، «دلو الرموز (token bucket)» alla prima menzione del limite di frequenza e «دلو الرموز»
  in seguito، «حلقة المفاتيح» per il key ring di Data Protection، «عن بُعد» per l'accesso MCP e HTTP remoto («MCP عن بُعد»، «عن بُعد · HTTP»)، «تشغيل الفهرسة» / «تشغيلات الفهرسة» per le esecuzioni di indicizzazione، «متقاعدة» per un database
  dismesso، «الوحدات النصية» per i token di LLM ed embedding (i conteggi sono testi con forme plurali, «وحدة نصية/ث» per le velocità; «الرموز» resta per i simboli
  del codice, «رمز الوصول» / «رمز الإعداد» per i token di sicurezza)، «البناء» per una build e «الإصدار» per una release، «عوامل التصفية» per i filtri، «الإحصاءات»، «المعلمات» per i parametri.
- Mantieni grammaticale ogni forma plurale (uno e due in lettere, il nome contato nel caso richiesto dalla frase) e riordina i
  segnaposto per un ordine naturale delle parole. Un conteggio in un messaggio dei servizi (`Svc_…`) o nel report diagnostico (`DiagRpt…`) non può
  essere un testo con forme plurali: formulalo in modo che qualsiasi numero si legga correttamente («المهلة المحددة (بالثواني: {0})»، «إجابات قيد الكتابة عددها {0}»).

## Aggiungere o modificare un testo {#adding-or-changing-a-text}

1. Aggiungi o modifica il testo inglese in `SharedResource.resx`, con una chiave che abbia il prefisso della propria area.
2. Traducilo nella stessa modifica in ogni `SharedResource.<code>.resx` (leggi prima `media translations context <key>` e rispetta il glossario,
   `tools/media/README.md`). I test falliscono quando a una lingua manca la chiave (la CI li esegue con `CONTEXTINDEX_STRICT_TRANSLATIONS=1`) o
   quando ha una chiave in più, un valore vuoto o segnaposto diversi. Un test che verifica il testo in ogni lingua salta le lingue in cui una chiave
   più vecchia è ancora in sospeso:
   `PendingTranslations.SkipIfUiTextPending(code, "Key")` (`tests/Shared/PendingTranslations.cs`).
3. Usa il testo nel componente tramite `L["Key"]` o `L["Key", argument]` (`@inject IStringLocalizer<SharedResource> L`). Non
   scrivere mai testo inglese nel markup: in questo caso `LocalizationTests` fallisce (i nomi dei prodotti e dei protocolli sono in un breve elenco di eccezioni consentite). `TranslationStyleTests`
   fallisce quando una traduzione mantiene testo in inglese, una lingua mescola forme allocutive (`FormOfAddressTests`: una lingua convertita
   usa una forma di cortesia), in spagnolo, greco o arabo mancano i rispettivi
   punti interrogativi (per l'arabo anche la virgola e il punto e virgola) oppure l'arabo usa «شيفرة» invece di «الكود» (vedi
   [Stile dell'arabo](#arabic-style)).
4. Esegui le verifiche delle risorse:

   ```bash
   dotnet test --project tests/ContextIndex.Web.Tests -c Release -- --filter-class "ContextIndex.Web.Tests.LanguageTests"
   ```

Un testo della **documentazione di riferimento dell'API** (il riepilogo o la descrizione di un endpoint, la descrizione di un parametro o di uno schema) rimane in inglese nel codice
(riepiloghi degli endpoint, `ApiParameterCatalog`, `ApiRequestExamples`, `OpenApiDocumentation`, `OpenApiSecurity`). La relativa chiave in
`ApiDocs.resx` deriva dal testo inglese (le prime parole più un hash, `ApiDocsLocalizer.KeyOf`), quindi modificare il testo inglese
cambia la chiave; `ApiDocs.resx` elenca ogni testo inglese sotto la relativa chiave e `ApiDocsLocalizationTests` indica i testi che richiedono una
traduzione. Vedi [La documentazione di riferimento dell'API](#the-api-reference).

## Aggiungere una lingua {#adding-a-language}

1. Copia `SharedResource.resx` in `SharedResource.<code>.resx` (codice di due lettere) e traduci ogni valore. Fai lo stesso per
   `ApiDocs.resx` e per `ScalarUi.resx` se Scalar non include la lingua.
2. Aggiungi la lingua a `UiLanguages.All` (codice, nome nativo, file della bandiera, direzione da destra a sinistra) e copia il relativo SVG della bandiera senza modificarlo da
   flag-icons in `wwwroot/lib/flag-icons/flags/4x3/` (registra il suo SHA-256 in `THIRD-PARTY-NOTICES.md`).
3. Se il sistema di scrittura non è coperto dai font ospitati localmente (latino, greco, arabo), aggiungi un sottoinsieme di font web con licenza OFL a `wwwroot/fonts`, una
   regola `@font-face` con il relativo `unicode-range` a `css/fonts.css` e la famiglia agli elenchi di font in `css/tokens.css`; registra la
   licenza.
4. Per una lingua con scrittura da destra a sinistra, controlla le [regole per la scrittura da destra a sinistra](#right-to-left-arabic) ed estendi `css/rtl.css` se necessario.
   Le eccezioni di formattazione (cifre, calendario) vanno in `UiLanguages.FormattingCulture`.
5. Aggiorna i risultati attesi di `LanguageTests` (elenco delle lingue, nomi nativi e bandiere) ed esegui i test Web ed E2E.
6. Il sito della documentazione ha un proprio elenco di lingue (`LOCALES` in `docs-site/docusaurus.config.ts`); vedi
   [Tradurre le pagine](./documentation.md#translating-pages).

## La documentazione di riferimento dell'API {#the-api-reference}

La documentazione di riferimento dell'API all'indirizzo `/api/docs` (Scalar) segue la lingua dell'interfaccia della richiesta (`ApiReferenceLocalization`):

- **Il contenuto**: la pagina carica il documento OpenAPI da `/openapi/v1.json?lang=<code>`. `ApiDocsLocalizer` traduce il
  testo destinato alla lettura (introduzione, nomi visualizzati dei tag, riepiloghi e descrizioni delle operazioni, descrizioni dei parametri e degli schemi,
  riepiloghi degli esempi, descrizioni delle risposte e degli schemi di sicurezza). Le parti destinate all'elaborazione automatica (percorsi, ID delle operazioni, nomi dei tag, nomi degli
  schemi, valori delle enumerazioni, nomi dei parametri, esempi JSON) non cambiano mai; i tag mantengono i propri nomi e ricevono un `x-displayName`.
- **Il documento di base resta in inglese**: `/openapi/v1.json` senza `lang` (o con `lang=en` o un codice non supportato) è in inglese e
  né il cookie della cultura né `Accept-Language` ne modificano la lingua, così i generatori di codice ricevono un documento stabile.
- **L'interfaccia di Scalar**: Scalar include direttamente inglese, tedesco, francese, spagnolo, portoghese e arabo (da destra a sinistra). Per
  italiano, turco e greco, ogni testo dell'interfaccia proviene da `ScalarUi.<code>.resx` (le chiavi sono i percorsi di traduzione di Scalar;
  `ScalarUi.resx` elenca i testi inglesi della versione di Scalar inclusa). I testi aggiunti da una versione più recente di Scalar usano l'inglese come ripiego
  finché non vengono tradotti.

## Test {#tests}

| Classe di test | Suite | Verifiche |
|---|---|---|
| `LanguageTests` | Web (bUnit) | Nove lingue con bandiere, nomi nativi e un file di risorse ciascuna; per ogni lingua, nessuna chiave che l'inglese non ha (una chiave che manca alla lingua è in sospeso), nessun valore vuoto e gli stessi segnaposto; ogni stringa di formato viene visualizzata con argomenti di esempio (nessuna `FormatException`; i testi con forme plurali anche con i conteggi 0, 1, 2, 3, 11, 100 e 1234); ogni testo con forme plurali fornisce esattamente le categorie della propria lingua; ogni messaggio dei servizi è tradotto; il tedesco usa «du» e l'ortografia svizzera; le chiavi mancanti usano l'inglese come ripiego; l'arabo usa cifre latine e calendario gregoriano per la formattazione; il selettore elenca tutte le lingue e mostra quella corrente; `<html>` riporta lingua e direzione; le icone direzionali vengono specchiate; i font coprono greco e arabo |
| `FormOfAddressTests` | Web (bUnit) | Ogni lingua convertita (`Converted`, più `CONTEXTINDEX_ADDRESS_LANGUAGES`) non usa alcun indicatore formale nei testi dell'interfaccia, nei testi della documentazione di riferimento dell'API e della CLI e nelle pagine della documentazione; gli indicatori di ogni lingua trovano le forme formali e lasciano quelle informali; gli indicatori rimasti per lingua vengono contati |
| `LocalizationTests` | Web (bUnit) | I messaggi dei servizi hanno risorse con gli stessi segnaposto e vengono mostrati nella cultura dell'interfaccia; il markup dei componenti non contiene testi inglesi inseriti direttamente nel codice |
| `PageAndResourceTests` | Web (bUnit) | Ogni chiave usata in un componente esiste in inglese (in un'altra lingua una chiave mancante è in sospeso) |
| `ApiDocsResourceTests` | Web (bUnit) | `ApiDocs.*.resx` in tutte e nove le lingue senza chiavi superflue (una mancante è in sospeso), segmenti di codice, segnaposto e righe Markdown corrispondenti; ortografia svizzera in tedesco; interfaccia di Scalar integrata o fornita per ogni lingua |
| `CircuitCultureTests` | Web (bUnit) | Gli aggiornamenti in tempo reale dai thread in background vengono visualizzati con le culture del circuito |
| `PendingTranslationTests` | Web (bUnit) | Una chiave che ha solo l'inglese (una fixture di test) viene mostrata in inglese in ogni cultura (comprese quelle regionali come `pt-PT` e quelle non supportate), anche come testo con forme plurali, mai come la sua chiave; i test la segnalano e la modalità rigorosa (`CONTEXTINDEX_STRICT_TRANSLATIONS=1`) fallisce |
| `ApiDocsLocalizationTests` | Integrazione | Il documento OpenAPI tradotto per ogni lingua; il documento di base resta in inglese |
| `LanguageE2ETests` (file `Tests/LanguageTests.cs`) | E2E (Playwright) | Ogni lingua può essere selezionata e viene memorizzata; il selettore funziona con la tastiera e nella pagina di accesso; l'arabo ha un layout da destra a sinistra a 1440 px e 390 px (barra laterale a destra, pannello a scomparsa da destra sui telefoni, nessuno scorrimento orizzontale, contenuti a spaziatura fissa da sinistra a destra); greco, turco e arabo usano i font ospitati localmente |

## Pagine correlate {#related-pages}

- [Sistema di design](./design-system.md): token, componenti e regole dell'interfaccia.
- [Documentazione e screenshot](./documentation.md): il sito della documentazione e le sue traduzioni.
- [Test](./testing.md): esecuzione delle suite.
- [Contributi e rilasci](./contributing.md).
