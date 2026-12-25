---
title: "Lokalisierung"
description: "Die neun UI-Sprachen: Ressourcendateien, Sprachauswahl, Arabisch von rechts nach links, Formate, Schriftarten, neue Texte und Sprachen sowie die Tests, die sie absichern."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Die Weboberfläche ist in neun Sprachen verfügbar. Diese Seite erklärt, wo die Texte liegen, wie eine Anfrage ihre Sprache erhält, was
ein Layout von rechts nach links für Markup und Stile bedeutet und wie du einen Text oder eine ganze Sprache hinzufügst, ohne dass Tests fehlschlagen.

Die HTTP-API, die MCP-Tools und die Protokolle bleiben bewusst **Englisch**: Deren Meldungen sind stabil und durchsuchbar. Die Oberfläche zeigt
dieselben Dienstmeldungen übersetzt an (siehe [Dienstmeldungen](#service-messages)).

## Die neun Sprachen {#the-nine-languages}

Die Liste steht in `UiLanguages.All` in `src/ContextIndex.Web/UiLanguages.cs`, in der Reihenfolge der Sprachauswahl. Die Middleware für die
Anfragelokalisierung, der Endpunkt `/culture/set` und die Sprachauswahl lesen alle diese Liste.

| Code | Sprache (Eigenbezeichnung) | Flagge in der Auswahl | Richtung | Hinweise |
|---|---|---|---|---|
| `en` | English | Vereinigte Staaten (`us.svg`) | von links nach rechts | Standard und Rückfalloption (die neutralen Ressourcen) |
| `de` | Deutsch | Schweiz (`ch.svg`) | von links nach rechts | Informelles „du“, Schweizer Standardschreibung |
| `ar` | العربية | Syrien (`sy.svg`, die 2025 eingeführte aktuelle Flagge) | **von rechts nach links** | Modernes Hocharabisch |
| `tr` | Türkçe | Türkei (`tr.svg`) | von links nach rechts | |
| `fr` | Français | Frankreich (`fr.svg`) | von links nach rechts | |
| `es` | Español | Spanien (`es.svg`) | von links nach rechts | Spanien |
| `it` | Italiano | Italien (`it.svg`) | von links nach rechts | |
| `pt` | Português | Portugal (`pt.svg`) | von links nach rechts | Europäisches Portugiesisch |
| `el` | Ελληνικά | Griechenland (`gr.svg`) | von links nach rechts | |

:::note[Maschinell unterstützte Übersetzungen]

Englisch und Deutsch werden vom Projekt gepflegt. Die anderen Sprachen wurden mit KI-Unterstützung übersetzt und werden
automatisch (vollständiger Schlüsselsatz, Platzhalter, keine leeren Werte) sowie durch Prüfung der Oberfläche kontrolliert, bisher jedoch nicht durch Muttersprachler.
Korrekturen durch Muttersprachler sind willkommen: Ändere `SharedResource.<code>.resx` in einem Pull Request (siehe
[Mitwirken](./contributing.md)).

:::

## Wo die Texte liegen {#where-the-texts-live}

Alle Ressourcendateien liegen in `src/ContextIndex.Web/Resources/`. Englisch ist die neutrale Ressourcendatei (ohne Sprachsuffix); jede andere
Sprache hat eine Datei pro Ressourcensatz.

| Ressourcensatz | Dateien | Zugriff über | Inhalt |
|---|---|---|---|
| `SharedResource` | `SharedResource.resx` und `SharedResource.<code>.resx` (acht Dateien) | `IStringLocalizer<SharedResource>` (das `L[...]` der Komponenten) | Alle Texte der Oberfläche und die `Svc_<Code>`-Übersetzungen der Dienstmeldungen |
| `ApiDocs` | `ApiDocs.resx` und `ApiDocs.<code>.resx` (acht Dateien) | `ApiDocsLocalizer` | Die menschenlesbaren Texte des OpenAPI-Dokuments für die API-Referenz unter `/api/docs` |
| `ScalarUi` | `ScalarUi.resx`, `ScalarUi.it.resx`, `ScalarUi.tr.resx`, `ScalarUi.el.resx` | `ApiReferenceLocalization` | Die Oberflächentexte der API-Referenz (Scalar) für die Sprachen, die Scalar nicht mitliefert |

Fehlt ein Schlüssel in einer Sprache, wird der englische Text verwendet, in jeder Kultur der Sprache (`pt-PT` und `pt-BR` verwenden `pt`,
`de-CH` verwendet `de`).
Jede Änderung fügt ihre Texte in derselben Änderung in allen neun Sprachen hinzu. Ein Schlüssel, den nur Englisch hat, ist eine
**ausstehende Übersetzung**: Standardmässig melden die Tests die ausstehenden Schlüssel (ihre Anzahl und die ersten) statt fehlzuschlagen. Die CI
führt sie mit `CONTEXTINDEX_STRICT_TRANSLATIONS=1` aus, wo eine ausstehende Übersetzung fehlschlägt, sodass keine `main` oder eine
Veröffentlichung erreicht (siehe [Tests](#tests)).

### Schlüsselnamen {#key-names}

Schlüssel verwenden PascalCase und beginnen normalerweise mit dem Präfix ihres Bereichs, damit zusammengehörige Texte gemeinsam einsortiert werden. Die häufigsten Präfixe:
`Ai` (lokale KI-Modelle), `Chat`, `Ntf` (Benachrichtigungen), `Plugin`, `Mon` (Überwachung), `Gx` (Graph-Explorer), `Model`, `Project`,
`Upd` (Updates), `Diag` (Diagnose), `Db`, `Database` und `Storage`, `Rn` (Versionshinweise), `Gs` (globale Suche), `Nav`
(Navigation), `Setup` und `Svc_` für die Dienstmeldungen. Wähle das Präfix der Seite oder Komponente, zu der der Text gehört.

### Anzahlen und Pluralformen {#counts-and-plurals}

Ein Text mit einer Anzahl verwendet ein Pluralargument im ICU-Stil, damit „1 Projekt“ und „2 Projekte“ erscheinen und Arabisch seine sechs Formen erhält:

```xml
<value>{0, plural, one {# project} other {# projects}}</value>                         <!-- en -->
<value>{0, plural, zero {# مشروع} one {مشروع واحد} two {مشروعان} few {# مشاريع} many {# مشروعًا} other {# مشروع}}</value>  <!-- ar -->
```

- `IStringLocalizer<SharedResource>` ist `PluralStringLocalizer` (`AddUiLocalization()`): `L["ProjectCount", n]` wählt die Form nach
  den Pluralregeln der UI-Sprache (`Localization/PluralFormat.cs`, CLDR). Englisch, Deutsch, Türkisch, Spanisch, Italienisch, europäisches
  Portugiesisch und Griechisch haben `one` (genau 1) und `other`; Französisch hat `one` (0 und 1) und `other`; Arabisch hat `zero`, `one`, `two`,
  `few` (3–10), `many` (11–99) und `other`. Eine exakte Form `=0 {…}` hat Vorrang vor den Kategorien.
- `#` ist die Anzahl wie übergeben (formatiert wie `{0}`); eine Form kann weitere Platzhalter enthalten (`{1}`). Verwende ein Argument pro
  gezähltem Substantiv: `{0, plural, …} · {1, plural, …}`. Das Argument kann eine Zahl oder eine bereits formatierte Zahl sein („1,234“).
- Jede Sprache enthält genau ihre Kategorien, und jede Form zeigt `#` an (Arabisch darf null, eins und zwei als Wörter schreiben: „مشروع واحد“,
  „مشروعان“). Passe Verben und Adjektive innerhalb der Form an („1 Datei ist fehlgeschlagen“ / „2 Dateien sind fehlgeschlagen“). Schreibe niemals „(s)“.
- Benachrichtigungen verwenden dieselben Regeln in der Sprache des Empfängers (`ResxNotificationTextLocalizer`). Dienstmeldungen (`Svc_*`) behalten
  den englischen Text des Servers exakt bei, da dieser abgeglichen wird, um die Übersetzung zu finden. Texte, die ein anderes Modul selbst formatiert
  (der Diagnosebericht, `DiagRpt*`), bleiben einfache Formatzeichenfolgen.

### Dienstmeldungen {#service-messages}

Validierungs- und Domänenfehler der Dienste sind englische Vorlagen in `ContextIndex.Core.Text.ServiceMessages`, zum Beispiel
`A project with id '{0}' already exists.` Die HTTP-API gibt sie auf Englisch zurück. Die Oberfläche übersetzt sie mit
`ServiceMessageLocalizer`: Die Meldung wird mit den englischen Vorlagen abgeglichen, und die Ressource `Svc_<Code>` (hier
`Svc_ProjectIdExists`) wird mit den erfassten Argumenten formatiert. Eine Meldung ohne Vorlage oder ohne Ressource wird
unverändert angezeigt. Eine neue Vorlage in `ServiceMessages` benötigt deshalb `Svc_<Code>` in allen neun `SharedResource`-Dateien.

## Wie eine Anfrage ihre Sprache erhält {#how-a-request-gets-its-language}

`ContextIndexWebHost` ruft `UseRequestLocalization` mit Englisch als Standardkultur und den neun Sprachen als unterstützten
Kulturen auf. Dabei wird ein einziger Anbieter für die Anfragekultur verwendet: das Kultur-Cookie `.AspNetCore.Culture`, das die Sprachauswahl setzt. Ohne
dieses Cookie ist die Oberfläche auf Englisch. Weder der Header `Accept-Language` des Browsers noch `?culture=` / `?ui-culture=` in der
Abfragezeichenfolge ändern die Sprache. Ein auf Deutsch eingestellter Browser zeigt deshalb Englisch an, bis der Benutzer eine Sprache wählt. Das Diagnosepaket
richtet sich ebenfalls nach dem Cookie; es hat keine Kulturparameter.

Eine Kultur, die nicht zu den neun gehört (zum Beispiel `ja`), fällt auf Englisch zurück; eine regionale Kultur verwendet ihre Sprache (`de-CH` verwendet
`de`, `ar-SY` verwendet `ar`).

### Die Sprachauswahl {#the-language-picker}

Die Auswahl (`Components/UI/LanguageSwitch.razor`) befindet sich in der oberen Leiste sowie auf den Seiten für Anmeldung, Einrichtung und Zustimmung. Jede Sprache ist ein
Link auf `/culture/set?culture=<code>&returnUrl=…` (`Security/AccountEndpoints.cs`), der:

- das Kultur-Cookie `.AspNetCore.Culture` für **ein Jahr** speichert (HttpOnly, `SameSite=Lax`, als essenziell markiert);
- bei einem angemeldeten Benutzer die Sprache auch als dessen **Benachrichtigungssprache** speichert: E-Mail-, Telegram- und Webhook-Benachrichtigungen
  werden in der Sprache verfasst, die der Benutzer zuletzt gewählt hat;
- zu `returnUrl` zurückkehrt (nur lokale Adressen). Ein unbekannter Code ändert nichts.

Die Auswahl ist ein aufklappbares `<details>`-Element: Die Schaltfläche zeigt die aktuelle Flagge und den Kurzcode (`EN`, `AR` …) und heisst
für Screenreader „Sprache: English“ (`LanguagePickerLabel`); die Liste zeigt die Flagge und die Eigenbezeichnung jeder Sprache. Die Auswahl funktioniert
ohne Skript; `wwwroot/js/ci.js` ergänzt die Pfeiltasten, Home/End, Escape und das Schliessen bei einem Klick ausserhalb. Die Flaggen sind dekorative
(`alt=""`), lokal bereitgestellte SVGs aus [flag-icons](https://github.com/lipis/flag-icons) (MIT, `wwwroot/lib/flag-icons`, aufgeführt in
`THIRD-PARTY-NOTICES.md`), da Windows keine Flaggen-Emojis darstellt.

### Live-Aktualisierungen behalten die Kultur des Benutzers bei {#live-updates-keep-the-users-culture}

Die Kultur wird mit dem Ausführungskontext weitergegeben. Ein von einem Hintergrundthread ausgelöstes Ereignis (der Fortschritt der Indizierung, die Erfassung von Systemwerten, ein
Download, ein Timer, eine Änderung durch einen anderen Benutzer) würde eine Seite sonst mit der Kultur dieses Threads rendern: mit der Sprache und dem Zeitformat
des Servers statt denen des Benutzers. `CircuitCulture` erfasst die Kulturen des Circuits beim Erstellen einer Komponente, und
`CultureAwareComponentBase` und `CultureAwareLayoutComponentBase` (in `Components/UI`) wenden sie bei jedem `InvokeAsync` an. Seiten erhalten
dies über `AppComponentBase`. Leite neue Komponenten, die Hintergrundereignisse rendern, von einer dieser Basisklassen ab
(`CircuitCultureTests`).

## Formate {#formats}

Datumsangaben und Zahlen verwenden die Formatierungskultur der UI-Sprache (`UiLanguages.FormattingCulture`). Arabisch bildet bei
technischen Daten die Ausnahme: lateinische Ziffern (0-9), `.` als Dezimal- und `,` als Gruppentrennzeichen, der gregorianische Kalender, numerische Datumsangaben
`dd/MM/yyyy` (`20/11/2026`) und Uhrzeiten im 24-Stunden-Format (`HH:mm`, `HH:mm:ss`) ohne bidirektionale Steuerzeichen. Die Oberfläche
zeigt hauptsächlich Grössen, Latenzen, Versionen, Zeilennummern und Zeitstempel an, die Benutzer mit Protokollen, Code und anderen Tools vergleichen.

## Von rechts nach links (Arabisch) {#right-to-left-arabic}

`Components/App.razor` rendert `<html lang="@UiLanguages.Current.Code" dir="@UiLanguages.Current.Direction">`, sodass arabische Seiten
`dir="rtl"` haben. Das Layout spiegelt sich von selbst, solange die Stile diese Regeln einhalten:

- **Nur logische Eigenschaften.** `margin-inline-start/end`, `padding-inline`, `inset-inline-start/end`, `border-inline-start/end`,
  `text-align: start/end`, `float: inline-end`, niemals `left`/`right` für das Layout. Das Raster des Grundlayouts platziert die Seitenleiste dann rechts,
  und ausziehbare Bereiche, Menüs, Toast-Benachrichtigungen und Dropdowns öffnen sich von der gespiegelten Seite. Physische Werte bleiben nur dort erhalten, wo sich die Geometrie nicht
  spiegeln darf (Codezeilennummern, die Graphenfläche, Diagrammflächen, ein zentrierter Tooltip).
- **Richtungsabhängige Symbole werden gespiegelt.** `Icon` fügt Pfeilen, Winkeln sowie Symbolen zum Ein-/Ausklappen, Senden und Abmelden
  `ci-icon-flip` hinzu (`Icons.IsDirectional`), und `css/rtl.css` spiegelt sie. Verwende `ci-flip-rtl` für Textpfeile, die „vorwärts“ zeigen. Das Trennzeichen
  der Breadcrumb-Navigation wird ebenfalls gespiegelt.
- **Bereiche von links nach rechts.** Code (`code`, `pre`, `kbd`, `samp`, Codeblöcke und die Quelltextansicht), Werte mit fester Zeichenbreite (`ci-mono`:
  Pfade, Bezeichner, Schlüssel, Versionen), Zahlen in Tabellen (`ci-num`), die Ressourcenanzeige, die Graphenfläche und Diagrammflächen bleiben
  von links nach rechts ausgerichtet (`direction: ltr; unicode-bidi: isolate`). Füge anderen Elementen, deren Reihenfolge nicht geändert werden darf, `ci-ltr` hinzu. Suchauszüge
  und Dokumentzeilen verwenden `unicode-bidi: plaintext`, sodass jede Zeile die Richtung ihres eigenen Textes annimmt.
- **Kein Zeichenabstand** in arabischem Text: Er würde die verbundenen Buchstaben auseinanderreissen. `css/rtl.css` setzt `letter-spacing: 0` für
  alles ausser Code und `ci-mono` und erhöht die Zeilenhöhe leicht. Die Wortmarke „ContextIndex“ bleibt lateinisch und behält ihren Zeichenabstand.
- **Diagramme und Graphen** behalten ihre von links nach rechts verlaufenden Achsen und ihr Layout bei; Legenden, Werkzeugleisten und Beschriftungen richten sich nach der Seite.

`css/rtl.css` enthält nur das, was logische Eigenschaften nicht ausdrücken können. Die Datei wird nach den auf Komponenten begrenzten Stilen geladen.

## Schriftarten {#fonts}

Die Schriftarten werden lokal in `src/ContextIndex.Web/wwwroot/fonts` bereitgestellt (SIL Open Font License 1.1, Lizenzdateien `OFL-*.txt`); die
Oberfläche lädt nichts von einem Schriftdienst. `css/fonts.css` deklariert sie mit einem `unicode-range`, sodass der Browser eine Teilmenge
nur herunterlädt, wenn eine Seite deren Zeichen enthält.

| Schriftart | Teilmengen | Verwendet für |
|---|---|---|
| Inter | Lateinisch, Lateinisch erweitert (Türkisch), Griechisch | Oberflächentext (`--ci-font-ui`) |
| JetBrains Mono | Lateinisch, Lateinisch erweitert, Griechisch | Code und Werte mit fester Zeichenbreite (`--ci-font-mono`); im Schriftstapel folgt direkt danach Noto Sans Arabic, sodass arabischer Text in einem Element mit fester Zeichenbreite seine verbundenen Buchstaben behält, während lateinische Buchstaben und Ziffern weiterhin eine feste Zeichenbreite haben |
| Noto Sans Arabic | Arabisch | Arabischer Text |
| Space Grotesk | Lateinisch, Lateinisch erweitert | Die Wortmarke und hervorgehobener Text (`--ci-font-display`) |

Andere Schriftsysteme greifen auf die Systemschriftarten zurück. Text, der weder Code noch ein Bezeichner ist (Anzahlen, Beschriftungen), verwendet die Oberflächenschrift; verwende
`font-variant-numeric: tabular-nums`, wo Ziffern bündig untereinander stehen müssen.

## Übersetzungsregeln {#translation-rules}

- Behalte die Platzhalter `{0}`, `{1}` … (ordne sie für einen natürlichen Satzbau um), Produkt- und Protokollnamen, Codebezeichner,
  Konfigurationsschlüssel, Dateinamen, URLs, `<tokens>` und Tastaturtasten (`Ctrl+K`, `Enter`) exakt bei.
- **Deutsch**: die informelle Anrede („du“, „dein“, „dir“; Imperative wie „Wähle“, „Speichere“; „du“ kleingeschrieben) und Schweizer
  Rechtschreibung: niemals Eszett („Grösse“, „schliessen“). Die grossgeschriebenen Anredeformen „Sie“, „Ihr“ und „Ihnen“ sind nirgends zulässig: Ein Satz, der
  mit „Sie“ im Sinn von „they“ beginnt, nennt stattdessen sein Subjekt („Diese Ordner werden …“), damit er nicht als formelle Anrede gelesen werden kann.
- **Jede Sprache spricht den Benutzer informell an**, im Dashboard, in der API- und CLI-Referenz, in der Dokumentation, auf der Website,
  im Store und in den E-Mails: Deutsch „du“, Italienisch „tu“, Französisch „tu“, Spanisch „tú“, Portugiesisch „tu“, Griechisch „εσύ“, Türkisch „sen“; Arabisch
  bleibt modernes Hocharabisch in der männlichen zweiten Person Singular. Die zulässigen Formen stehen im Glossareintrag `you`:
  - **Italienisch**: „tu“ (Imperative wie „Seleziona“, „puoi“, „tuo“); Beschriftungen und Anweisungen auf Administrationsseiten dürfen den
    unpersönlichen Infinitiv verwenden. Niemals „Lei“, „Suo“ oder der formelle Imperativ („Selezioni“).
  - **Spanisch**: „tú“ (Imperative „Elige“, „Introduce“, „Haz clic“, „Consulta“; „puedes“, „tu proyecto“; verneint „No cierres“;
    „¿Quieres…?“, „Asegúrate“, „Inténtalo“). Niemals „usted“, „Elija“, „Haga clic“, „¿Desea…?“, „Asegúrese“. „Su“ bleibt, wo es
    „its“, „his“ oder „their“ bedeutet.
  - **Französisch**: „tu“ („Sélectionne“, „tu peux“, „ton projet“), niemals „vous“, „votre“ oder Imperative auf „-ez“.
  - **Portugiesisch** (europäisch): „tu“ („Seleciona“, „podes“, „o teu projeto“, „Tens a certeza?“), niemals „você“, „o seu“
    im Sinn von „dein“ oder der Imperativ der dritten Person („Selecione“).
  - **Griechisch**: „εσύ“ („Επίλεξε“, „μπορείς“, „το έργο σου“), niemals „εσείς“, „σας“ oder „Επιλέξτε“.
  - **Türkisch**: „sen“ („Seç“, „seçebilirsin“, „projen“), niemals „siz“, „-iniz“ oder Imperative auf „-in“. Hänge niemals ein
    Kasussuffix an einen Platzhalter an; formuliere stattdessen um.
  - **Arabisch**: Schaltflächen als Verbalsubstantive (حذف، حفظ). `pt` verwendet europäisch-portugiesischen Wortschatz.

  Alle Sprachen sind umgestellt und verwenden in jedem Text dieselbe Anrede, damit keine Seite beide mischt. `FormOfAddressTests` schlägt bei
  einem Merkmal der formellen Anrede in jedem UI-Text, jedem Text der API- und CLI-Referenz und jeder Dokumentationsseite jeder Sprache in
  `FormOfAddressTests.Converted` fehl (de, it, es, fr, el, pt, tr; eine neue Sprache kommt mit ihrer Umstellung in die Liste, und
  `CONTEXTINDEX_ADDRESS_LANGUAGES=<code>` prüft sie schon während der Umstellung) und zählt die verbleibenden Merkmale pro Sprache
  (`Formal_markers_left_per_language`, zusätzlich in die Datei geschrieben, die `CONTEXTINDEX_ADDRESS_REPORT` angibt).
  Er liest auch die Texte ausserhalb dieser Dateien: den API-Explorer (`ScalarUi`), das Tray-Menü (`tray-strings.json`) und die Gruppenrichtlinientexte (`.adml`) des Client-Agenten sowie die README-Dateien mit einem Absatz pro Sprache. Wörter, die auch die
  dritte Person sind („puede“, „su“, „pode“), sind keine Merkmale: Prüfe sie, indem du den Satz liest.
- Texte, die der Benutzer an einen KI-Assistenten sendet (vorgeschlagene Chat-Prompts, der generierte pgvector-Prompt), dürfen den Assistenten
  informell ansprechen.
- Sprachspezifische Zeichensetzung: Spanisch `¿…?`, Griechisch `;` als Fragezeichen, Arabisch `؟ ؛ ،`, Französisch mit geschütztem Leerzeichen vor
  `: ; ? !` in den UI-Texten, „…“, wo es im Englischen steht.
- Behalte die Terminologie der bestehenden Übersetzungen bei (Projekt, Quellordner, Indizierungslauf, Entität, Beleg, Chunk, Embedding …).
  **Arabisch** hat unten eigene Stilregeln.

### Arabischer Stil {#arabic-style}

Die arabische Oberfläche muss sich lesen, als wäre sie auf Arabisch geschrieben, nicht Wort für Wort aus dem Englischen übersetzt:

- **„Code“** ist „الكود البرمجي“ bei der ersten Erwähnung in einem Text und danach „الكود“; **„Quellcode“** ist „الكود المصدري“.
  Nie „شيفرة“ in irgendeiner Form (الشيفرة، الشيفرة البرمجية، الشيفرة المصدرية، شيفرته): `TranslationStyleTests` schlägt dabei fehl. Sehr
  kurze Beschriftungen, wo der Platz knapp ist, dürfen „الكود“ oder „كود“ allein verwenden (der Art-Chip „كود“, die Schaltfläche „نسخ الكود“, `{0} كود`).
  „الكود“ ist maskulin: Adjektive, Verben und Pronomen richten sich danach („الكود المصدري متاح“، „الكود البرمجي والتوثيق
  المفهرسَين“، „كوده المصدري“).
- **Keine wörtlichen Possessive.** Übersetze „your“ nicht mechanisch: kein „الخاص بك / الخاصة بك“, kein „كودك“, „شيفرتك“,
  „وكيلك“. Lass das Possessiv weg, wenn der Zusammenhang klar ist („ربط وكلاء البرمجة“، „أضف أول مشروع“، „اسم المستخدم“); behalte ein angehängtes
  Pronomen nur, wo der Besitz wichtig ist (deine Projekte im Gegensatz zu den Projekten anderer Benutzer: „مشاريعك“، „محادثاتك“، „كلمة مرورك“).
- **Verbalsätze.** Ziehe in Meldungen ein Verb einem „تم + Verbalnomen“ vor: „حُفظت الإعدادات“، „أُنشئ المشروع“، „أُبطل المفتاح“
  statt „تم حفظ / تم إنشاء / تم إبطال“. Ziehe ein Verb oder einen Relativsatz einem „بواسطة“ vor („يستخدمه“ für „Used by“,
  „طلبه“ für „Requested by“).
- **Natürliche Verbindungen.** Verbinde zusammengehörige Aussagen mit „و“ „ف“ „لذا“ „إذ“ „لكن“, statt sie mit Doppelpunkten und
  Semikolons aneinanderzureihen; vermeide „كـ“ für „als“ („بوصفه“، „في صورة“), „بشكل + Adjektiv“ (verwende das Adverb: „تطابقًا تامًا“، „على نحو سليم“)
  und „بدون“ (verwende „دون“).
- **Beschriftungen sind kurz.** Schaltflächen und Menüeinträge sind Verbalnomen („حذف“، „حفظ“، „تعيينه افتراضيًا“); Status-Chips sind Adjektive,
  die sich nach dem Beschriebenen richten („ناجح“، „فاشل“، „ملغى“; ein Job oder eine Datenbank: „مكتملة“، „فاشلة“). Füge keine Wörter hinzu, die eine
  Schaltfläche nicht braucht.
- **Modernes Standardarabisch** allein, keine umgangssprachlichen Formen; die maskuline zweite Person Singular, wenn der Benutzer angesprochen wird.
- **Einheitliche Begriffe**: „الرسم البياني للمعرفة / للملفات“ (nicht „رسم المعرفة البياني“)، „الملف التعريفي“ für jedes Profil, auch das eigene des
  Benutzers (nie „الملف الشخصي“ oder „ملفك الشخصي“)، „دلو الرموز (token bucket)“ bei der ersten Erwähnung des Ratenlimits und danach „دلو الرموز“،
  „حلقة المفاتيح“ für den Schlüsselring von Data Protection، „عن بُعد“ für Remote-MCP- und HTTP-Zugriff („MCP عن بُعد“، „عن بُعد · HTTP“)، „تشغيل الفهرسة“ / „تشغيلات الفهرسة“ für Indizierungsläufe، „متقاعدة“ für eine ausgemusterte
  Datenbank، „الوحدات النصية“ für LLM- und Embedding-Tokens (Anzahlen sind Pluraltexte, „وحدة نصية/ث“ für Raten; „الرموز“ bleibt für Code-Symbole,
  „رمز الوصول“ / „رمز الإعداد“ für Sicherheitstokens)، „البناء“ für einen Build und „الإصدار“ für ein Release، „عوامل التصفية“ für Filter، „الإحصاءات“، „المعلمات“ für Parameter.
- Halte jede Pluralform grammatisch korrekt (eins und zwei als Wörter, das gezählte Nomen im Kasus, den der Satz verlangt), und ordne die
  Platzhalter in natürlicher Wortfolge an. Eine Anzahl in einer Dienstmeldung (`Svc_…`) oder im Diagnosebericht (`DiagRpt…`) kann kein
  Pluraltext sein: Formuliere sie so, dass jede Zahl korrekt gelesen wird („المهلة المحددة (بالثواني: {0})“، „إجابات قيد الكتابة عددها {0}“).

## Einen Text hinzufügen oder ändern {#adding-or-changing-a-text}

1. Füge den englischen Text in `SharedResource.resx` hinzu oder ändere ihn dort, mit einem Schlüssel, der das Präfix seines Bereichs hat.
2. Übersetze ihn in derselben Änderung in jede `SharedResource.<code>.resx` (lies zuerst `media translations context <key>` und halte dich an das
   Glossar, `tools/media/README.md`). Die Tests schlagen fehl, wenn einer Sprache der Schlüssel fehlt (die CI führt sie mit
   `CONTEXTINDEX_STRICT_TRANSLATIONS=1` aus) oder wenn sie einen zusätzlichen Schlüssel, einen leeren Wert oder andere Platzhalter enthält. Ein Test,
   der den Text in jeder Sprache prüft, überspringt die Sprachen, in denen ein älterer Schlüssel noch aussteht:
   `PendingTranslations.SkipIfUiTextPending(code, "Key")` (`tests/Shared/PendingTranslations.cs`).
3. Verwende den Text in der Komponente über `L["Key"]` oder `L["Key", argument]` (`@inject IStringLocalizer<SharedResource> L`). Schreibe niemals
   englischen Text direkt ins Markup: `LocalizationTests` schlägt dabei fehl (Produkt- und Protokollnamen stehen auf einer kurzen Ausnahmeliste). `TranslationStyleTests`
   schlägt fehl, wenn eine Übersetzung englischen Fliesstext beibehält, eine Sprache Anredeformen mischt (`FormOfAddressTests`: eine umgestellte Sprache
   verwendet eine formelle Form), im Spanischen, Griechischen oder Arabischen die eigenen
   Fragezeichen fehlen (im Arabischen auch Komma und Semikolon) oder das Arabische „شيفرة“ statt „الكود“ verwendet (siehe
   [Arabischer Stil](#arabic-style)).
4. Führe die Ressourcenprüfungen aus:

   ```bash
   dotnet test --project tests/ContextIndex.Web.Tests -c Release -- --filter-class "ContextIndex.Web.Tests.LanguageTests"
   ```

Ein Text der **API-Referenz** (eine Zusammenfassung oder Beschreibung eines Endpunkts, eine Parameter- oder Schemabeschreibung) bleibt im Code auf Englisch
(Endpunktzusammenfassungen, `ApiParameterCatalog`, `ApiRequestExamples`, `OpenApiDocumentation`, `OpenApiSecurity`). Sein Schlüssel in
`ApiDocs.resx` wird aus dem englischen Text abgeleitet (seine ersten Wörter plus ein Hash, `ApiDocsLocalizer.KeyOf`), sodass eine Änderung des englischen Textes
den Schlüssel ändert; `ApiDocs.resx` führt jeden englischen Text unter seinem Schlüssel auf, und `ApiDocsLocalizationTests` nennt die Texte, die eine
Übersetzung benötigen. Siehe [Die API-Referenz](#the-api-reference).

## Eine Sprache hinzufügen {#adding-a-language}

1. Kopiere `SharedResource.resx` nach `SharedResource.<code>.resx` (zweistelliger Code) und übersetze jeden Wert. Mache dasselbe für
   `ApiDocs.resx` und für `ScalarUi.resx`, falls Scalar die Sprache nicht mitliefert.
2. Füge die Sprache zu `UiLanguages.All` hinzu (Code, Eigenbezeichnung, Flaggendatei, rechts nach links) und kopiere ihre Flaggen-SVG unverändert aus
   flag-icons nach `wwwroot/lib/flag-icons/flags/4x3/` (halte ihren SHA-256 in `THIRD-PARTY-NOTICES.md` fest).
3. Falls das Schriftsystem nicht von den lokal bereitgestellten Schriftarten abgedeckt wird (Lateinisch, Griechisch, Arabisch), füge eine OFL-Webschrift-Teilmenge zu `wwwroot/fonts` hinzu, ein
   `@font-face` mit ihrem `unicode-range` zu `css/fonts.css` und die Schriftfamilie zu den Schriftstapeln in `css/tokens.css`; dokumentiere die
   Lizenz.
4. Prüfe für eine Sprache von rechts nach links die [Regeln für rechts nach links](#right-to-left-arabic) und erweitere bei Bedarf `css/rtl.css`.
   Formatierungsausnahmen (Ziffern, Kalender) gehören in `UiLanguages.FormattingCulture`.
5. Aktualisiere die Erwartungen von `LanguageTests` (Sprachenliste, Eigenbezeichnungen und Flaggen) und führe die Web- und E2E-Tests aus.
6. Die Dokumentationswebsite hat eine eigene Sprachenliste (`LOCALES` in `docs-site/docusaurus.config.ts`); siehe
   [Seiten übersetzen](./documentation.md#translating-pages).

## Die API-Referenz {#the-api-reference}

Die API-Referenz unter `/api/docs` (Scalar) richtet sich nach der UI-Sprache der Anfrage (`ApiReferenceLocalization`):

- **Der Inhalt**: Die Seite lädt das OpenAPI-Dokument als `/openapi/v1.json?lang=<code>`. `ApiDocsLocalizer` übersetzt die
  menschenlesbaren Texte (Einleitung, Anzeigenamen von Tags, Zusammenfassungen und Beschreibungen von Operationen, Parameter- und Schemabeschreibungen,
  Beispielzusammenfassungen, Beschreibungen von Antworten und Sicherheitsschemata). Maschinenrelevante Teile (Pfade, Operations-IDs, Tag-Namen, Schemanamen,
  Enum-Werte, Parameternamen, JSON-Beispiele) ändern sich nie; Tags behalten ihre Namen und erhalten ein `x-displayName`.
- **Das Dokument ohne Sprachparameter bleibt auf Englisch**: `/openapi/v1.json` ohne `lang` (oder mit `lang=en` oder einem nicht unterstützten Code) ist auf Englisch, und
  weder das Kultur-Cookie noch `Accept-Language` ändern dies, sodass Codegeneratoren ein stabiles Dokument erhalten.
- **Die eigene Oberfläche von Scalar**: Scalar liefert Englisch, Deutsch, Französisch, Spanisch, Portugiesisch und Arabisch (von rechts nach links) selbst mit. Für
  Italienisch, Türkisch und Griechisch stammt jeder Oberflächentext aus `ScalarUi.<code>.resx` (die Schlüssel sind die Übersetzungspfade von Scalar;
  `ScalarUi.resx` führt die englischen Texte der mitgelieferten Scalar-Version auf). Texte, die eine neuere Scalar-Version hinzufügt, fallen auf Englisch zurück,
  bis sie übersetzt sind.

## Tests {#tests}

| Testklasse | Testsuite | Prüfungen |
|---|---|---|
| `LanguageTests` | Web (bUnit) | Neun Sprachen mit Flaggen, Eigenbezeichnungen und je einer Ressourcendatei; für jede Sprache kein Schlüssel, den das Englische nicht hat (ein Schlüssel, der der Sprache fehlt, ist ausstehend), keine leeren Werte und dieselben Platzhalter; jede Formatzeichenfolge wird mit Beispielargumenten gerendert (keine `FormatException`; Pluraltexte auch mit den Anzahlen 0, 1, 2, 3, 11, 100 und 1234); jeder Pluraltext enthält genau die Kategorien seiner Sprache; jede Dienstmeldung ist übersetzt; Deutsch verwendet „du“ und Schweizer Rechtschreibung; fehlende Schlüssel fallen auf Englisch zurück; Arabisch formatiert mit lateinischen Ziffern und dem gregorianischen Kalender; die Auswahl listet jede Sprache auf und zeigt die aktuelle an; `<html>` hat die Sprache und Richtung; richtungsabhängige Symbole werden gespiegelt; die Schriftarten decken Griechisch und Arabisch ab |
| `FormOfAddressTests` | Web (bUnit) | Jede umgestellte Sprache (`Converted` sowie `CONTEXTINDEX_ADDRESS_LANGUAGES`) verwendet in ihren UI-Texten, den Texten der API- und CLI-Referenz und ihren Dokumentationsseiten kein Merkmal der formellen Anrede; die Merkmale jeder Sprache finden die formellen Formen und lassen die informellen unberührt; die verbleibenden Merkmale pro Sprache werden gezählt |
| `LocalizationTests` | Web (bUnit) | Dienstmeldungen haben Ressourcen mit denselben Platzhaltern und werden in der UI-Kultur angezeigt; das Komponenten-Markup enthält kein fest codiertes Englisch |
| `PageAndResourceTests` | Web (bUnit) | Jeder in einer Komponente verwendete Schlüssel existiert im Englischen (in einer anderen Sprache ist ein fehlender ausstehend) |
| `ApiDocsResourceTests` | Web (bUnit) | `ApiDocs.*.resx` in allen neun Sprachen ohne übrig gebliebene Schlüssel (ein fehlender ist ausstehend), Code-Spans, Platzhaltern und Markdown-Zeilen; Schweizer Rechtschreibung im Deutschen; die Oberfläche von Scalar ist für jede Sprache integriert oder wird bereitgestellt |
| `CircuitCultureTests` | Web (bUnit) | Live-Aktualisierungen aus Hintergrundthreads werden mit den Kulturen des Circuits gerendert |
| `PendingTranslationTests` | Web (bUnit) | Ein Schlüssel, den nur das Englische hat (eine Test-Fixture), wird in jeder Kultur auf Englisch angezeigt (auch regionale wie `pt-PT` und nicht unterstützte), auch als Pluraltext, nie als sein Schlüssel; die Tests melden ihn, und der strikte Modus (`CONTEXTINDEX_STRICT_TRANSLATIONS=1`) schlägt dabei fehl |
| `ApiDocsLocalizationTests` | Integration | Das übersetzte OpenAPI-Dokument pro Sprache; das Dokument ohne Sprachparameter bleibt auf Englisch |
| `LanguageE2ETests` (Datei `Tests/LanguageTests.cs`) | E2E (Playwright) | Jede Sprache kann gewählt werden und wird gespeichert; die Auswahl funktioniert mit der Tastatur und auf der Anmeldeseite; Arabisch wird bei 1440 px und 390 px von rechts nach links angeordnet (Seitenleiste rechts, ausziehbarer Bereich auf Mobiltelefonen von rechts, kein horizontales Scrollen, Inhalt mit fester Zeichenbreite von links nach rechts); Griechisch, Türkisch und Arabisch verwenden die lokal bereitgestellten Schriftarten |

## Verwandte Seiten {#related-pages}

- [Designsystem](./design-system.md): Token, Komponenten und die Regeln der Oberfläche.
- [Dokumentation und Screenshots](./documentation.md): die Dokumentationswebsite und ihre Übersetzungen.
- [Tests](./testing.md): die Testsuiten ausführen.
- [Mitwirken und Releases](./contributing.md).
