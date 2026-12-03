---
title: "Designsystem"
description: "Die Bausteine der Weboberfläche: Stylesheets, Themes, Tokens, Kontrast, die Komponentenbibliothek, globale Suche, Aktionen und Beschriftungen, Validierung, die Content-Security-Policy und die Regeln der Oberfläche."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Die Weboberfläche (`src/ContextIndex.Web`) ist eine Entwicklerkonsole aus reinem CSS und Razor-Komponenten, ohne UI-Framework.
Diese Seite beschreibt ihre Bausteine und Regeln. Als Live-Referenz dient die nur für Administratoren zugängliche Seite **`/ui-kit`**,
die jede Komponente im geltenden Theme darstellt (dem hellen Theme oder dem im Theme-Umschalter gewählten Plugin-Theme).

## Dateien {#files}

| Datei | Zweck |
|---|---|
| `wwwroot/css/tokens.css` | Design-Tokens (benutzerdefinierte Eigenschaften `--ci-*`) des hellen Themes, des einzigen Themes von ContextIndex (`:root`, `[data-theme="light"]`) |
| `wwwroot/css/fonts.css` | `@font-face`-Regeln der selbst gehosteten Schriftarten in `wwwroot/fonts` (SIL OFL 1.1, siehe [Lokalisierung: Schriftarten](./localization.md#fonts)) |
| `wwwroot/css/base.css` | Elementvorgaben, Fokusring, Auswahl, Scrollleisten, reduzierte Bewegung (Animationen enden sofort, Übergänge sind ausgeschaltet), Sprunglink |
| `wwwroot/css/layout.css` | Der Anwendungsrahmen (Seitenleiste, seitliches Panel, Kopfleiste), Seitencontainer, Seitenraster, Anmeldekarte, Druckregeln |
| `wwwroot/css/forms.css` | Felder, Beschriftungen, Eingabefelder, Auswahllisten, Kontrollkästchen und Schalter, Optionsfelder, Feldgruppen, Formularraster |
| `wwwroot/css/utilities.css` | Kleine Hilfsklassen für Layout und Text (`ci-stack`, `ci-cluster`, `ci-grid`, `ci-mono`, `ci-muted` …) und die Cytoscape-Regel des Graph-Explorers |
| `wwwroot/css/tables.css` | [Responsive Tabellen](#responsive-tables): Spaltenprioritäten (`ci-col-*`), zusammengeführte Werte (`ci-merge-*`), abgeschnittene Werte (`Truncated`) und Zeilenaktionen (`RowActions`), abhängig von der Breite des Tabellencontainers |
| `wwwroot/css/rtl.css` | Was logische Eigenschaften für Seiten mit Schreibrichtung von rechts nach links nicht ausdrücken können (siehe [Lokalisierung: Rechts nach links](./localization.md#right-to-left-arabic)) |
| `wwwroot/css/motion.css` | Der [Bewegungskatalog](#motion): die fünfzehn Ladeanimationen, ihre Varianten mit reduzierter Bewegung und das Pausieren ausserhalb des sichtbaren Bereichs |
| `wwwroot/js/theme-init.js` | Wendet das Theme vor dem ersten Zeichnen an (`data-theme`, `data-ci-theme` auf `<html>`: die gespeicherte Auswahl, das dunkle Plugin-Theme bei dunklem Betriebssystem, sonst hell; die Migration der alten dunklen Auswahl) und setzt `ci-rm` bei `prefers-reduced-motion` |
| `wwwroot/js/motion.js` | Hält `ci-rm` aktuell, pausiert Animationen ausserhalb des sichtbaren Bereichs (`data-offscreen`) oder in einem ausgeblendeten Tab (`ci-tab-hidden`), einschliesslich SMIL |
| `wwwroot/js/ci.js` | ES-Modul: Theme, Zwischenablage, Hilfsfunktionen für `<dialog>`, Tastenkürzel, wandernder Fokus, Hilfsfunktionen für Listbox und Palette, Verschieben des Graphen |
| `wwwroot/js/graph-explorer.js` | Der Graph-Explorer |
| `wwwroot/js/api-docs-csp.js` | Weist den von der API-Referenz erzeugten Stilelementen die Nonce der Seite zu (siehe [Content-Security-Policy](#content-security-policy)) |
| `Components/UI/*` | Die Komponentenbibliothek (Namensraum `ContextIndex.Web.Components.UI`) |
| `*.razor.css` | Auf Komponenten beschränkte Stile (CSS-Isolation). Seiten umschliessen ihr Markup mit `<div class="ci-page">`, damit `::deep` funktioniert. |

`Components/App.razor` lädt `tokens.css`, `fonts.css`, `base.css`, `layout.css`, `forms.css` und `utilities.css` in dieser Reihenfolge,
danach die gebündelten komponentenspezifischen Stile (`ContextIndex.Web.styles.css`) und zuletzt `rtl.css`.

## Themes {#themes}

ContextIndex hat ein einziges eigenes Theme, das **helle Theme** (`tokens.css`). Jedes andere Theme stammt von einem Plugin
([Plugins](../administration/plugins), Art `theme`), zum Beispiel vom Plugin [Dark Mode](../plugins/dark-mode.mdx):
Seine Farb-Tokens ersetzen die des hellen Themes auf `<html data-ci-theme="<plugin id>/<theme id>">` (`/plugin-themes.css`, vom Host
geschrieben), und `data-theme` ist seine Basis (`light` oder `dark`). Deshalb ist jede Farbe, die sich zwischen Themes unterscheidet, ein
Farb-Token, auch die Bestandteile der zusammengesetzten Werte (`glow-1`, `glow-2` von `--ci-glow`, `shadow-color` von `--ci-shadow-overlay`).

`App.razor` schreibt die jetzt angebotenen Plugin-Themes auf `<html>` (`data-ci-themes="<id>=<base> …"`, `data-ci-dark-theme`: das erste
mit dunkler Basis) und das Meta-Farbschema (`light` oder, mit einem dunklen Plugin-Theme, `light dark`). `theme-init.js` wendet vor dem
ersten Zeichnen an: das gespeicherte Plugin-Theme (`localStorage` `ci-theme-plugin`, seine Basis in `ci-theme`), solange es angeboten wird;
sonst, ohne ausdrückliche Auswahl, das dunkle Plugin-Theme bei dunklem Betriebssystem; sonst das helle Theme, auch bei dunklem
Betriebssystem (keine dunklen Formularelemente oder Scrollleisten auf hellen Seiten). Ein gespeichertes Theme, das nicht angeboten wird,
bleibt gespeichert. Das dunkle Theme früherer Versionen (`ci-theme` `dark` ohne Plugin-Theme) wechselt zum dunklen Plugin-Theme oder zum
hellen Theme mit einem einmaligen Hinweis (`ci-theme-notice`, die Komponente `ThemeNotice`). Der Theme-Umschalter (`ThemeToggle`) listet das
helle Theme und die Plugin-Themes und, ohne dunkles Plugin-Theme, *Dunkles Design*, das `DarkModePluginDialog` öffnet (für
Administratoren den Eintrag des Plugins im Plugin-Katalog); die Schaltfläche der Anmeldeseiten (`StaticThemeToggle`) gibt es nur mit
einem dunklen Plugin-Theme.

Reduzierte Bewegung (`prefers-reduced-motion`, `ci-rm`) und erzwungene Farben (`forced-colors: active`) gelten in jedem Theme.

## Tokens {#tokens}

| Gruppe | Tokens |
|---|---|
| Flächen | `bg`, `sidebar`, `surface`, `surface-2`, `surface-3`, `inset`, `hover`, `selected`; Rahmen `border`, `border-subtle`, `border-strong`, `border-focus`; `control-border` für Formularsteuerelemente |
| Text | `text`, `text-strong`, `text-2`, `text-muted`, `text-dim` |
| Akzent | `accent` (Petrol), `accent-2` (Violett, sparsam eingesetzt), `on-accent`, dezente Varianten und Rahmenvarianten, `inverse-*` |
| Marke | Themeabhängige `brand-frame`, `brand-lines`, `brand-dot`, `brand-word`, `brand-word-accent` (die helle Variante der Bild- und Wortmarke; ein dunkles Theme setzt die Farben der dunklen Variante) und die feste Palette `brand-mint`, `brand-paper`, `brand-violet`, `brand-teal`, `brand-ink`, `brand-violet-deep`. Nur die Markenkomponenten verwenden diese Tokens. |
| Status | `success`, `info`, `warning`, `error`, jeweils mit `-text`, `-soft` und `-border` |
| Code und Belege | `code-bg`, `code-text`, `line-number`, `line-highlight`, `evidence-line`, `mark-*` |
| Diagramme | `chart-1` … `chart-4`, `chart-error`, `chart-grid`, `chart-axis` |
| Typografie | `font-ui` (Inter), `font-mono` (JetBrains Mono), `font-display` (Space Grotesk); Grössen `text-xs` … `text-xl` |
| Effekte | `grid-line`, `glow-1` und `glow-2` (die Farben von `glow`), `hero-bg`, `hero-border`, `scrim`, `shadow-color` (von `shadow-overlay`), `scrollbar` |
| Abstände, Radius, Bewegung | `space-1` … `space-8`, `radius-sm` … `radius-xl`, `radius-pill`, `duration`, `ease`; `motion-shine` (der Lichtschimmer des Skeletts, themeabhängig) und `motion-glow` (die Leuchtstärke der Aura für lange Aufgaben) |
| Layout | `sidebar-w`, `sidebar-w-collapsed`, `topbar-h`, `content-max`, `control-h` (`-sm`, `-lg`) |

Verwende in Komponentenstilen Tokens, niemals direkte Farbwerte.

### Kontrast (WCAG 2.2 AA) {#contrast}

Jedes Text-Token wird auf jedem Flächen-Token geprüft (4.5:1), Nicht-Text-Elemente (Rahmen von Steuerelementen, Fokusring, Status- und
Diagrammmarkierungen) auf den Flächen, auf denen sie liegen (3:1): 122 Paare, keine Unterschreitungen. Die niedrigsten Werte:

| Theme | Text (mindestens 4.5) | Nicht-Text (mindestens 3) |
|---|---|---|
| Hell | `text-dim` / `line-number` auf `surface-3`: 4.77 | `chart-1` auf `surface`: 3.30 |

Prüfe die Paare erneut, wenn sich ein Token ändert. Ein Plugin-Theme prüft sein Plugin (das Plugin Dark Mode prüft dieselben Paare).

## Marke {#brand}

Die Bildmarke, die Logo-Kombinationen und die Symbole liegen in `docs/brand` (dessen `README.md` ist der Markenleitfaden: Dateien,
Farben, Wortmarke, Freiraum und Mindestgrössen). Verwende die Dateien unverändert; zeichne sie nicht neu und ändere weder Farben noch
Proportionen. In der Oberfläche entsprechen die Markenfarben den Tokens `--ci-brand-*`, sodass die Bildmarke im hellen Theme in der
hellen und in einem dunklen Plugin-Theme in der dunklen Variante erscheint. Die Wortmarke verwendet Space Grotesk SemiBold, immer in lateinischer
Schrift, auch auf arabischen Seiten.

Die von der Web-App ausgelieferten Rastergrafiken (`favicon.ico`, `favicon-*.png`, `apple-touch-icon.png`, `icon-192.png`, `icon-512.png`,
`site.webmanifest` in `wwwroot`) werden aus `favicon.svg` und `app-icon.svg` erzeugt: Wenn sich eine Quelldatei ändert, rendere sie
erneut in ihren exakten Pixelgrössen. Die Dokumentationswebsite verwendet Kopien der Logo-Kombinationen in `docs-site/static/img/brand`.

## Komponenten {#components}

| Gruppe | Komponenten |
|---|---|
| Anwendungsrahmen | `AppShell`, `SideNav` (`NavCatalog`), `TopBar` (mit `GlobalSearch`), `Breadcrumbs` (`ShellState`), `ProjectSwitcher`, `UserMenu` (`HasNews`: ein Punkt auf dem Avatar und *Neu* bei *Versionshinweise* nach einem Upgrade), `ThemeToggle`, `StaticThemeToggle`, `LanguageSwitch`, `MadeInSwitzerland`; `WhatsNewNotice` (`Components/Shared`, der einmalige Hinweis „ContextIndex wurde aktualisiert“ über den Toast-Meldungen) |
| Marke | `BrandMark` (Varianten `Auto`, `Dark`, `Light`, `Mono` über `BrandTheme`), `BrandWordmark`, `BrandLogo` (die horizontale Logo-Kombination), `AssistantMark` (die Bildmarke des KI-Assistenten: die Markenbildmarke mit einem Funkeln anstelle des Punkts; `Simplified` für 20 px und kleiner, `Active` lässt das Funkeln pulsieren, ausser bei reduzierter Bewegung; das Liniensymbol `Icons.Assistant` für die Navigation) |
| Grundelemente | `Button`, `Icon` (`Icons`), `Badge`, `StatusChip`, `CertaintyBadge`, `Callout`, `Kbd`, `Avatar`, `Card`, `Section`, `PageHeader`, `StatTile`, `ProgressBar` (Messanzeigen: Nutzung, Qualität, Speicher), `Tooltip`, `InfoHint` (eine (i)-Schaltfläche mit einem Popover: Gründe und Erklärungen, die sonst ein Absatz pro Zeile wären), `Disclosure` (ein Bereich, der geschlossen bleibt, bis man ihn öffnet: Kartendetails, „Alle Geräte zeigen“), `Highlight` |
| Bewegung | `IndexScan`, `FrameSweep`, `Breathe`, `Orbit`, `SparkMorph`, `Assemble`, `ThinkingShimmer`, `SourcesFlyIn`, `Constellation`, `StreamCaret` (`StreamText`), `Skeleton`, `TypingIndicator`, `ModelWarmupMeter`, `LogoProgress`, `AuraBorder` – siehe [Bewegung](#motion) |
| Eingaben | `TextField`, `NumberField`, `Select`/`SelectOption`, `Checkbox` (auch als Schalter), `RadioCards`, `SegmentedControl`, `TabBar`, `Tabs`/`TabPanel`, `FilterChip`, `SearchField`, `PathInput` |
| Daten | `DataTable` mit `SortHeader` und `Pagination` (10/25/50), `RowActions`/`RowAction` und `Truncated` ([responsive Tabellen](#responsive-tables)), `BarChart`, `LineChart` (`ChartSeries`, `ChartPoint`), `StackedBar` (`StackSegment`), `Sparkline`, `ActivityList` |
| Code und Belege | `CodeBlock`, `CopyButton`, `SourceRef`, `SearchResultCard`, `EvidencePanel`, `TokenBudgetMeter`, `Stepper` |
| Graph | `DependencyGraph`: Knotenschaltflächen über SVG-Kanten, Stile für den Sicherheitsgrad (verifiziert, dokumentiert, abgeleitet, unbekannt), Zoomen, Einpassen und Verschieben, eine Liste als Ersatz unter 720 px |
| Überlagerungen und Rückmeldungen | `Dialog` (natives `<dialog>`; Grössen `Small`, `Medium`, `Large` und `Wide`, ein Master-Detail-Dialog, der fast den ganzen Viewport ausfüllt und dessen Bereiche unabhängig scrollen, Vollbild unter 900 px), `ConfirmService` mit `ConfirmHost`, `ToastService` mit `ToastHost`, `Drawer`, `Menu`/`MenuItem` |
| Validierung | `ErrorSummary` (`ValidationIssue`, `ValidationField`), `Section ErrorCount`, `Stepper Invalid`, Feld-`Error` mit `Id` |
| KI-Chat (`Components/Shared/Chat`) | `ChatAnswer`, `ChatSources`, `ChatOptionRow`, `ChatUsageView`, `ChatMemoryEditor`, `DownloadRow`, `ModelCapabilityBadges`, `ChatThinkToggle`, `ChatThinkHint`, `ChatModelChip`, `ChatModelPicker` (eine ARIA-Listbox mit Pfeiltasten, Home/End, Auswahl durch Tippen und `aria-activedescendant`, unter 720 px ein Panel am unteren Bildschirmrand), `ModelCapabilityIcons`, `HfHitCard`, `HfDetailsPane` |
| Zustände | `EmptyState`, `ErrorState`, `AccessDenied`, `StaleIndexNotice`, `DegradedModeNotice` |
| Live-Daten | `PageVisibility` (die Page Visibility API über `ci.visibility`) und `Poller` (Aktualisierung in Intervallen, die bei ausgeblendetem Tab pausiert und einmal aktualisiert, wenn er wieder sichtbar wird) |

Öffne niemals einen Dialog über einem anderen: Zeige den nächsten Schritt darin an.

### Diagramme {#charts}

- `LineChart` zeichnet bis zu vier Zeitreihen in reinem SVG: Diagrammfarben 1-4 mit unterschiedlichen Strichmustern (niemals nur
  Farbe), eine optionale Schwellenwertlinie, eine Legende mit den neuesten Werten, `role="img"` mit einer Zusammenfassung (Minimum,
  Durchschnitt, Maximum und neuester Wert pro Reihe) und eine visuell ausgeblendete Datentabelle (höchstens 48 gleichmässig verteilte
  Zeilen, immer einschliesslich des neuesten Messpunkts). Messpunkte, die weiter als `MaxGap` auseinanderliegen, werden nicht
  verbunden, sodass fehlende Daten als Lücke erscheinen. `Fill` schattiert die Fläche unter jeder Linie, `Stacked` zeichnet jede Reihe
  auf die vorherigen gestapelt, und `ShowTable` zeigt die Daten als sichtbare, scrollbare Tabelle anstelle der Grafik. `Resolution`
  benennt, wofür ein Punkt steht („Stundenmittelwerte“). Spalten unter dem Mauszeiger (60 pro Diagramm) zeigen die Werte ihres
  Zeitabschnitts, mit Minimum, Maximum und 95. Perzentil, wenn `ChartPoint` diese enthält; Reihen mit mehr als 1,200 Punkten werden pro
  Pixelspalte ausgedünnt (erster, niedrigster, höchster und letzter Punkt bleiben erhalten).
- Ausgeblendete Diagrammtabellen liegen in einem `visually-hidden`-Container: Tabellen ignorieren Breite und Überlauf und würden
  sonst die Seite auf Mobiltelefonen verbreitern.
- `StackedBar` zeigt die Teile eines Ganzen in einem Balken, mit einer Legende, die jeden Teil als Text wiederholt (Farbtöne 2 und 4
  sind schraffiert).
- `TimeRangePicker` (`Components/Shared`) ist der Zeitfilter jeder Überwachungsseite: Vorgaben von 1 Stunde bis 1 Jahr (Vorgaben, die
  länger als `MaxDays`, die Aufbewahrungsdauer der Seitendaten, sind, werden deaktiviert und zeigen den Grund als Titel; optional
  *Live*) und *Eigener Zeitraum* mit zwei `datetime-local`-Feldern, begrenzt auf die Aufbewahrungsdauer. Seiten halten die
  `TimeRangeSelection` in den URL-Abfrageparametern und navigieren mit `replace: true`.

Die Überwachungskomponenten liegen in `Components/Shared`: `SystemIndicator` und `NotificationBell` (Kopfleiste), `RequestAnalyticsView`,
die Systemmonitor-Panels in `Components/Shared/SystemMonitor` und die Formatierungshilfen `MonitoringUi`.

## Globale Suche {#global-search}

Das Feld in der Kopfleiste (`Components/Shared/GlobalSearch`) durchsucht alles, was der angemeldete Benutzer sehen darf. Ctrl+K oder
⌘K (oder `/` auf Seiten ohne eigenes Suchfeld) setzt den Fokus darauf.

- **Muster.** Eine ARIA-Combobox (`role="combobox"`, `aria-expanded`, `aria-controls`, `aria-autocomplete="list"`,
  `aria-activedescendant`) mit einer Listbox aus Abschnitten mit `role="group"` und Zeilen mit `role="option"`. Der Fokus bleibt im
  Feld: ↑ und ↓ verschieben die aktive Option (mit Umlauf), Enter öffnet sie, Tab und Shift+Tab wechseln zur ersten Option der
  nächsten oder vorherigen Gruppe, Escape schliesst (oder kehrt von einer einzelnen Gruppe zu allen Ergebnissen zurück). Enter ohne
  aktive Option und die letzte Option *Alle Ergebnisse für „…“ anzeigen* öffnen die Suchseite mit der Suchanfrage. Eine Live-Region
  mit höflicher Ansage meldet die Anzahl der Ergebnisse, sobald alle Gruppen geantwortet haben. `ci.js` (`ci.palette`) unterdrückt
  die Standardaktionen des Browsers für diese Tasten, schliesst bei einem Klick oder Fokus ausserhalb, scrollt die aktive Option in
  den sichtbaren Bereich und speichert die letzten Suchanfragen und geöffneten Elemente pro Benutzer in `localStorage`
  (`ci-gs-recent:<user>`, jeweils sechs).
- **Gruppen** (`ContextIndex.Web.QuickSearch`), jeweils mit denselben Zugriffsberechtigungen wie die Seite, die sie öffnen: *Seiten und
  Einstellungen* (Beschriftungen werden in der UI-Sprache und auf Englisch abgeglichen; Administratoreinträge nur für
  Administratoren), *Aktionen*, *Projekte*, *Code und Dokumente* (Stichwortsuche über die lesbaren Projekte), *Entitäten und Symbole*,
  *Chat-Unterhaltungen* (die eigenen des Benutzers, nach Titel und Fragen, niemals Antworten), *Protokolle* (Protokolleinträge der
  Indizierung der lesbaren Projekte: Diagnosen der neuesten 5,000 Einträge und die Fehler der neuesten 500 Läufe, nach Meldung, Datei,
  Phase oder Komponente; Serverpfade werden für Projekte, die der Benutzer nicht verwalten darf, unkenntlich gemacht und sind nicht
  durchsuchbar; ein Eintrag öffnet das Protokoll seines Laufs, gefiltert auf seine Datei), *API-Schlüssel*, *Modelle* (Administratoren:
  jedes installierte Chat- und Embedding-Modell; andere angemeldete Benutzer: nur die Chat-Modelle, die sie im Chat wählen dürfen,
  nach Anzeigename, solange der Chat aktiviert ist) und für Administratoren *Plugins* (nur wirksame Plugins aus einem freigegebenen,
  unveränderten Paket), *Benutzer*, *OAuth-Clients* und *Audit-Protokoll* (die neuesten 5,000 Einträge). Alle Regeln werden durch
  `QuickSearchService` auf dem Server geprüft, nicht durch die Komponente. Höchstens fünf Elemente pro Gruppe; *Alle in … anzeigen*
  listet eine Gruppe mit bis zu 25 auf.
- **Leistung.** Seiten, Einstellungen und Aktionen werden sofort im Arbeitsspeicher abgeglichen. Nach einer Pause von 150 ms laufen
  die Datenbankgruppen ausserhalb des Circuits (`CircuitWork`) und erscheinen, sobald sie antworten; jeder Tastendruck bricht die
  vorherige Abfrage ab. `QuickSearchPerformanceTests` misst jede Gruppe.
- **Layout.** Die Ergebnisse öffnen sich unter dem Feld, mindestens 600 px breit; unter 720 px werden das Feld und die Ergebnisse zu
  einem bildschirmfüllenden Panel. Titel übernehmen die Richtung ihres Texts (`dir="auto"`); Pfade und Codezeilen bleiben auf
  Arabisch von links nach rechts ausgerichtet. Treffer werden mit `Highlight` markiert.

## Bewegung {#motion}

Fünfzehn Animationen, jede mit **einer festen Bedeutung**: Dasselbe bewegt sich immer auf dieselbe Weise, und nichts anderes bewegt
sich. Die Animationen basieren auf der tatsächlichen Geometrie der Bildmarke (`docs/brand/README.md` im Repository: das Raster mit
64 Einheiten, die vereinfachte Favicon-Geometrie bei 32 px und kleiner) und den Tokens, in reinem CSS und SVG (SMIL nur für `Orbit`
und `SparkMorph`), in `wwwroot/css/motion.css`, ausschliesslich über ihre Komponenten verwendet (`Components/UI`). Die
Administratorseite `/ui-kit` zeigt jede Animation, live und mit reduzierter Bewegung, im geltenden Theme.

| # | Komponente | Bedeutung | Einsatzort |
|---|---|---|---|
| A1 | `IndexScan` | Allgemeines Laden: Die Indexlinien werden eingezeichnet | Laden von Seiten und Abschnitten (`Block`), erstes Laden nach der Anmeldung (`Routes` *Autorisierung*), weitere Zeilen eines Dokuments, ein Download während der Überprüfung |
| A2 | `FrameSweep` | Beschäftigte Schaltfläche / kurze Wartezeit im Textfluss | `Button Loading` (einfarbig, in der Farbe der Schaltfläche; auch die Protokoll-E-Mail, Exporte und Anmeldemethoden), die Absenden-Schaltfläche der statischen Kontoseiten nach einem Post (Anmeldung, zweiter Faktor, Anmeldelink, Wiederherstellung, Einrichtung: `js/motion.js` kopiert `#ci-busy-mark` aus dem Layout), Pfadprüfungen, *Suche läuft…* der globalen Suche, die Chat-Warteschlange, Laden von Modellen und Tool-Abfragen, der Dialog für die Wiederverbindung |
| A3 | `Breathe` | Live / fehlerfrei | Live-Ansicht des Systemmonitors, Live-Anzeige neuer Einträge in Protokolle, Observability *Export aktiv*, ein Projekt im Überwachungsmodus (*Überwacht Änderungen*), der Remote-MCP-Endpunkt (*Wartet auf MCP-Clients*) |
| A4 | `Orbit` | Hintergrundaktivität | `StatusChip Running` (Indizierungsläufe, auch geplante; ladende Modellinstanzen) |
| A5 | `SparkMorph` | Eine Antwort beginnt | Der Avatar der gerade geschriebenen Antwort: Der Markenpunkt verwandelt sich in das Funkeln des Assistenten und pulsiert dann |
| A6 | `Assemble` | App-Start | Die Ersteinrichtung, während der Server mit der gewählten Datenbank neu startet |
| B1 | `ThinkingShimmer` | Das Modell denkt nach | Die Chat-Phase *Denke nach* und das geöffnete Panel für den Denkprozess; der aktuelle Schritt beim Laden eines Modells |
| B2 | `SourcesFlyIn` | Abruf | Die Suchphasen des Chats (*Durchsuche die indizierten Quellen*, *Suche im Web*, *Lese n Quellen*): eine Karte pro abgerufener Quelle, einmal abgespielt |
| B3 | `Constellation` | Ein Graph wird berechnet | Suche im Wissens-Explorer, Auswirkungsanalyse, Trace, Auswirkungen und Diagramm einer Entität, der Graph-Explorer |
| B4 | `StreamCaret` + `StreamText` | Streaming | Die gerade geschriebene Antwort: eine leuchtende Einfügemarke und die seit der letzten Aktualisierung hinzugekommenen Wörter, die eingeblendet werden |
| B5 | `Skeleton` | Daten werden geladen | Tabellen (`DataTable`), Berichte, Analyse- und Überwachungsseiten, Nutzung und Statistik, das Audit-Protokoll |
| B6 | `TypingIndicator` | Das Modell schreibt | Die Phasenzeile des Chats vor den ersten Wörtern, die Unterhaltungsliste (*Antwortet…*), der Modell-Chip unter der Eingabe, der aktuelle Schritt eines Ladevorgangs |
| B7 | `ModelWarmupMeter` | Ein lokales Modell wird geladen | Die wartende Antwort und die Modellkarte (kompakte Zeile): eine Zelle pro Schicht, GPU oder CPU, entsprechend der tatsächlichen Zuordnung beim Laden |
| B8 | `LogoProgress` | Bestimmbarer Fortschritt | Modell- und Update-Downloads, Plugin-Uploads, Indizierungsläufe, Embeddings, Laden eines Modells bis seine Zuordnung bekannt ist |
| B9 | `AuraBorder` | Eine lange Aufgabe | Eine Antwort, die Projekt-Tools verwendet, nach 8 s; jeweils nur eine (die aufwendigste) |

- **Worte, niemals nur Bewegung.** Ladezustände sind Statusbereiche mit ihrem Text (sichtbar oder für Screenreader: `IndexScan`,
  `Constellation`, `Assemble`, `Skeleton`, die Statuszeile von `SourcesFlyIn`); Fortschritt verwendet `role="progressbar"` mit
  `aria-valuenow` und einem `aria-valuetext` mit denselben Worten (`LogoProgress`, `ModelWarmupMeter`); `ThinkingShimmer` ist echter
  Text; die Bildmarken selbst sind `aria-hidden`. Ein beschäftigter `Button` behält `aria-busy` und `disabled`; eine gestreamte
  Antwort behält `aria-busy`. Die CPU-Zellen der Aufwärmanzeige sind schraffiert, und die Legende nennt beide Geräte.
- **Reduzierte Bewegung.** Bei `prefers-reduced-motion` (`html.ci-rm`, vor dem ersten Zeichnen gesetzt) und innerhalb jedes
  `.is-reduced` (jede Komponente hat `Reduced`): A1 eine langsame Helligkeitswelle, A2 die statische Bildmarke, A3 der Punkt wird
  dunkler und wieder heller, A4 der Punkt bleibt an seinem Ausgangspunkt, A5 und A6 die fertige Bildmarke, B1 einfacher Text, B2 die
  Karten erscheinen einfach, B3 der vollständig gezeichnete Graph, B4 eine stillstehende Einfügemarke, B5 und B6 stillstehende Linien,
  B7 kein Aufblitzen, B8 kein Easing (der Fortschritt wird weiter aktualisiert), B9 ein stillstehender Ring ohne Leuchten. Ohne
  Skripte stoppt `base.css` alle Animationen unter der Medienabfrage (Animationen enden sofort und Übergänge werden ausgeschaltet:
  `transition-duration: 0s`, keine sehr kurze Dauer, damit eine Stiländerung im selben Frame erscheint).
- **Leistung.** Transformation und Deckkraft, wo der Effekt es erlaubt (der Lichtschimmer, die Karten, der Punkt); die
  Strichanimationen zeichnen einige SVG-Pfade neu; B9 zeichnet in jedem Frame einen Ring und ein unscharfes Leuchten neu und ist auf
  eine lange Aufgabe beschränkt. Keine Animation verändert das Layout (die Aura wird ausserhalb des Inhaltsbereichs gezeichnet,
  die Zeile der Modellkarte behält ihre Höhe). `js/motion.js` markiert `.ci-motion`-Wurzelelemente ausserhalb des sichtbaren Bereichs
  (IntersectionObserver) und den ausgeblendeten Tab: Die CSS-Animationen dieser Elemente pausieren, und SMIL-Zeitachsen werden angehalten.
  Wiederholte Teile einer Animation teilen sich eine Periode (gestaffelte Verzögerungen innerhalb derselben Periode), sodass sie nie
  auseinanderdriften; Fortschritt folgt echten Werten, niemals einer Demo-Schleife.
- **Rechts nach links.** Die Bildmarken werden niemals gespiegelt; der Schimmer und der Lichtschimmer des Skeletts laufen in
  Leserichtung, die Konstellation wird gespiegelt, Zeilenbereiche von Quellen bleiben von links nach rechts.
- **Marke.** Das Bewegen von Teilen der Bildmarke ist ausschliesslich für Ladezustände eine zulässige Ausnahme (`docs/brand/README.md`,
  „Ladeanimationen“); das statische Logo wird niemals animiert.

## Aktionen und Beschriftungen {#actions-and-labels}

Aktionen und Informationen dürfen niemals gleich aussehen:

- **Aktionen sind Schaltflächen.** Alles, was etwas tut (speichert, einen Standard festlegt, ein Panel öffnet, als
  Handlungsaufforderung navigiert), ist ein `Button` (mit `Href`, wenn er navigiert). `Variant` legt die Gewichtung fest: primary für
  die Hauptaktion, secondary für normale Aktionen, ghost für geringe Betonung, danger für destruktive Aktionen. Umschaltflächen
  setzen `Pressed` (`aria-pressed`, mit einem Häkchen oder einem geänderten Symbol im eingeschalteten Zustand, niemals nur Farbe).
- **Information ist ein Badge.** `Badge` und `StatusChip` sind niemals interaktiv: kein Klick-Handler, kein Link, kein Tabstopp.
  Diese Komponenten kennzeichnen den Zustand neben den Aktionen, die ihn ändern (das Standardmodell zeigt ein Badge „Standard“,
  jedes andere Modell eine Schaltfläche „Als Standard festlegen“). Neben Schaltflächen verwenden Badges die Varianten soft oder
  outline.
- **Filter-Chips sind ausschliesslich Filter.** `FilterChip` ist entweder ein Filterschalter (`Pressed`) oder ein angewendeter Filter
  mit einer Schaltfläche zum Entfernen (`OnRemove`); ein Chip ohne beides löst eine Ausnahme aus. Gestalte Links oder Schaltflächen
  nicht als Pillen oder Tags.
- Die Herkunftsbeschriftungen von Absätzen im KI-Chat (`.ci-origin`) sind Informationen und niemals fokussierbar; die
  Zitiermarkierungen im Text (`P1`, `W1`) sind die Links.

## Validierung {#validation}

Jedes Validierungsproblem wird direkt an der betroffenen Stelle angezeigt, und nichts verlässt sich allein auf Farbe:

- **Feld:** `TextField`, `NumberField`, `Select` und `PathInput` akzeptieren `Error` (oder einen Fehler-`State`): Fehlerrahmen, die Meldung unter dem
  Feld mit einem Symbol, `aria-invalid="true"` und `aria-describedby` mit Verweis auf die Meldung. Gib validierten Feldern eine stabile `Id`.
- **Abschnitt:** `Section ErrorCount="n"` zeichnet den Fehlerrahmen und eine Markierung an der Anfangskante (bei Arabisch rechts) und ergänzt die Überschrift
  um die Beschriftung „n Probleme“ (siehe [Lokalisierung: Anzahlen und Pluralformen](./localization.md#counts-and-plurals)).
- **Assistent:** `Stepper Invalid` markiert Schritte mit Problemen („!“ und „Bitte prüfen“ anstelle des Häkchens).
- **Zusammenfassung:** `ErrorSummary Issues=… Attempt=…` ist ein Warnhinweis, der jedes Problem als Schaltfläche „Beschriftung: Meldung“ auflistet. Diese scrollt zum
  Feld und setzt den Fokus darauf (`ci.form.focusField`). Wenn sich `Attempt` ändert (ein Absendeversuch ist fehlgeschlagen), erhält das Feld des ersten Problems
  einmalig den Fokus.
- **Seiten**, die von `AppComponentBase` abgeleitet sind, erhalten `ValidationAttempt`, `IssuesFor(new ValidationField(key, label, id), …)` (wandelt die
  Validierungsschlüssel des Dienstes in Zusammenfassungseinträge in Formularreihenfolge um), `IssuesOnlyFor` und `ErrorCountFor(keys)`.
- **Schaltflächen zum Absenden bleiben aktiviert.** Anstelle einer deaktivierten Schaltfläche mit einer Begründung an anderer Stelle zeigt der Absendeversuch an, was fehlt, markiert
  es und verschiebt den Fokus dorthin. Pflichtwerte werden nach dem ersten Versuch markiert; ungültige Werte während der Eingabe.
- Farben: `error` für Rahmen und Markierungen (Nicht-Text-Kontrast 3:1: 8.3 im dunklen, 4.7 im hellen Modus auf `surface`), `error-text` für Meldungen (9.4 im dunklen, 5.9
  im hellen Modus auf `error-soft`).

## Wiederverbindung {#reconnection}

Bricht die Live-Verbindung zum Server (der Blazor-Circuit) ab, zeigt `Components/Layout/ReconnectModal.razor` einen modalen Dialog
statt des Standarddialogs des Frameworks, der das Theme ignorierte (ein weisser Kasten mit der hellen Schrift des dunklen Themes).

- **Funktioniert ohne Server.** `App.razor` rendert ihn statisch in jede Seite, ausserhalb des interaktiven Baums: Die Texte aller
  Zustände stehen in der UI-Sprache im Markup, der Countdown als ein Muster pro Pluralkategorie (`data-retrying`), und die Farben sind
  Theme-Tokens. So folgt er `data-theme`, auch nach einem Theme-Wechsel, während der Server nicht erreichbar ist.
- **Zustände.** `wwwroot/js/reconnect.js` folgt den Ereignissen `components-reconnect-state-changed` von `blazor.web.js`: Wiederverbindung
  (A2 `FrameSweep`), der Countdown bis zum nächsten Versuch (die Pluralregeln von `PluralRules`, im Skript nachgebildet), *Server nicht
  erreichbar* mit **Erneut versuchen** und **Seite neu laden**, sobald das Framework aufgibt, *Sitzung pausiert* mit **Fortsetzen**; ein
  Circuit, den der Server nicht mehr kennt, lädt die Seite neu.
- **Barrierefreiheit.** Ein natives `<dialog>`, geöffnet mit `showModal()` (die Seite dahinter ist inert), benannt durch seinen Titel
  und beschrieben durch seine Meldung. Jeder Zustand wird einmal in einer höflichen Live-Region angesagt (der Countdown nicht), der Fokus
  geht zur Hauptaktion, Escape schliesst ihn nicht, solange die Verbindung fehlt, und logische Eigenschaften spiegeln ihn auf Arabisch.
- **Tests.** `ReconnectModalTests` (bUnit: die Texte in allen neun Sprachen, die Countdown-Formen gegen die Pluralformatierung des
  Servers) und `ReconnectDialogTests` (E2E: Der Browser verweigert die Verbindungen des Circuits; Kontrast im hellen Theme, Englisch und
  Arabisch, der fehlgeschlagene Zustand und die Wiederherstellung).

## Content-Security-Policy {#content-security-policy}

Jede Seite der Anwendung wird mit einer Content-Security-Policy und einer Nonce pro Antwort ausgeliefert
(`src/ContextIndex.Web/Security/ContentSecurityPolicy.cs`):

```text
default-src 'self'; script-src 'self' 'nonce-…';
style-src 'self' 'unsafe-inline'; style-src-elem 'self' 'nonce-…'; style-src-attr 'unsafe-inline';
img-src 'self' data:; font-src 'self' data:; connect-src 'self' ws://<host> wss://<host>; frame-ancestors 'none'; base-uri 'self';
form-action 'self' <form targets>; object-src 'none'
```

Was das für Komponenten bedeutet:

- **Skripte**: Dateien unter `wwwroot/js` oder Inline-Skripte mit der Nonce (`ContentSecurityPolicy.Nonce(HttpContext)`): Die Blazor-Import-Map,
  die API-Referenzseite und die Einrichtungsseite verwenden sie. Für Skripte gibt es kein `'unsafe-inline'`; alle anderen Inline-Skripte und
  Event-Handler-Attribute werden blockiert.
- **Style-Elemente**: Stylesheets dieses Ursprungs, Inline-`<style>`-Elemente **mit der Nonce**, sonst nichts. Der Dialog für die Wiederverbindung gehört zur Anwendung ([Wiederverbindung](#reconnection)),
  deshalb fügt Blazor das Inline-Stylesheet seines Standarddialogs nie ein. Die API-Referenz (Scalar) übergibt den von ihr
  erzeugten Style-Elementen die Nonce über `<meta property="csp-nonce">` und `js/api-docs-csp.js`. Eingefügte `<style>`-Elemente ohne
  die Nonce werden blockiert.
- **Style-Attribute** bleiben erlaubt (`style-src-attr 'unsafe-inline'`): Komponenten setzen dynamische Breiten, Höhen, Farben und Positionen
  (Fortschrittsbalken, Messanzeigen, Diagramme, Graph-Explorer) mit `style="…"`. Markup aus Benutzereingaben oder Dokumenten wird vor dem
  Rendern bereinigt (keine Style-Attribute; `SafeMarkdown`, `ChatMarkdown`).
- `style-src 'self' 'unsafe-inline'` dient nur als Fallback für Browser ohne `style-src-elem` und `style-src-attr` (Chromium vor
  75, Firefox vor 108, Safari vor 15.4).
- `form-action` führt bei Bedarf auch die OIDC-Authority und den Ursprung der Weiterleitungs-URL eines OAuth-Clients auf; `connect-src` erlaubt den
  WebSocket des Circuits auf dem Host der Anfrage.

Die HTML-Berichte haben eigene, strengere Richtlinien: Der Zusammenfassungsbericht (`ReportService.HtmlContentSecurityPolicy`) und der Diagnosebericht
(`DiagnosticsHtmlReport.ContentSecurityPolicy`) erlauben ausschliesslich ihr eigenes Stylesheet anhand seines Hashes
(`ContentSecurityPolicyHash.Sha256`, berechnet über den Text mit LF-Zeilenenden), `img-src data:` und sonst nichts. Beide Berichte werden
mit `sandbox` ausgeliefert (keine Skripte, kein Zugriff auf denselben Ursprung).

## Regeln {#rules}

- **Nur echte Daten.** Komponenten zeigen niemals Beispielwerte; Funktionen, die das Backend nicht bietet, werden ausgeblendet oder mit einer
  Erklärung deaktiviert.
- **Niemals nur Farbe.** Status, Sicherheit und Validierung verwenden neben der Farbe ein Symbol und Text.
- **Tastatur.** Jede Aktion ist per Tastatur erreichbar; zusammengesetzte Widgets (segmentierte Steuerelemente, Registerkarten, Menüs) verwenden einen mit den
  Pfeiltasten verschiebbaren Fokus; Ctrl/⌘+K öffnet die globale Suche, `/` setzt den Fokus auf das eigene Suchfeld der Seite (sonst auf die globale Suche); Dialoge halten den Fokus
  innerhalb des Dialogs und geben ihn beim Schliessen zurück.
- **Namen.** Schaltflächen, die nur ein Symbol zeigen, benötigen `AriaLabel` (andernfalls löst die Komponente eine Ausnahme aus); Kopierschaltflächen benennen, was sie kopieren.
- **Live-Regionen.** Toasts verwenden eine Statusregion mit höflicher Ankündigung (Fehler: eine Warnregion mit sofortiger Ankündigung, die bis zum Schliessen bestehen bleibt); länger dauernde Vorgänge zeigen
  einen bestimmten Fortschritt an, wenn er messbar ist (`LogoProgress`); Ladezustände beschreiben ihre Animation mit Worten ([Bewegung](#motion)).
- **Seitentitel.** Eine Seite setzt ihren Titel im Browser-Tab mit `<BrandedPageTitle>…</BrandedPageTitle>`, nie direkt mit
  `PageTitle`: Die Komponente hängt `· ContextIndex` an, oder den Produktnamen eines Branding-Plugins (White Label). Ein Test schlägt bei
  jedem anderen `PageTitle` fehl.
- **Geheimnisse und Pfade.** Geheimnisse werden einmal angezeigt (beim Erstellen eines API-Schlüssels) und danach nie wieder; Serverpfade werden nur Administratoren angezeigt.
- **Lokalisierung.** Alle Texte stammen aus den Ressourcendateien; der Vollständigkeitstest schlägt bei fest codiertem Englisch im Markup fehl (siehe
  [Lokalisierung](./localization.md)).
- **Rechts nach links.** Nur logische Eigenschaften verwenden; Richtungssymbole werden automatisch gespiegelt; Code, Pfade, Bezeichner und Zahlen in Tabellen bleiben
  von links nach rechts ausgerichtet (siehe [Lokalisierung: Rechts nach links](./localization.md#right-to-left-arabic)).
- **Responsive Darstellung.** Unter 1024 px wird die Seitenleiste zu einem ausklappbaren Seitenbereich; Seiten dürfen bei 390 px nicht horizontal scrollen. Tabellen passen ab
  1200 px in ihren umgebenden Bereich ([responsive Tabellen](#responsive-tables)); Scrollen innerhalb des eigenen Bereichs einer Tabelle ist auf
  Smartphones die letzte Möglichkeit.
- **Seiten ohne Randabstand.** Eine Seite, deren Wurzelelement `ci-page-fullbleed` hat (der KI-Chat), füllt den Inhaltsbereich unter der oberen Leiste ohne
  Innenabstand und scrollt innerhalb ihrer eigenen Bereiche; gib Scrollcontainern `position: relative`, damit visuell ausgeblendete Texte innerhalb
  dieser Container bleiben.

## Responsive Tabellen {#responsive-tables}

Eine `DataTable` passt sich ihrem umgebenden Bereich an: Der Scrollbereich der Tabelle ist ein Grössencontainer (`css/tables.css`), sodass sich Spalten, lange Werte und Zeilenaktionen
an die Breite des Tabellenbereichs anpassen, nicht an die des Fensters: Dieselbe Tabelle passt in einen Abschnitt mit voller Breite bei 1200 px, eine Karte mit halber Breite
bei 1440 px und auf ein Smartphone. `ResponsiveTableTests` (E2E) prüft jede Seite mit Tabellen bei 1200 und 1440 px.

- **Spaltenpriorität.** Markiere weniger wichtige Spalten in der Kopfzelle und der jeweiligen Zeilenzelle mit `ci-col-{tier}`: Die Spalte wird nur angezeigt,
  wenn der Bereich mindestens so breit ist: `sm` 480 px, `md` 640 px, `lg` 860 px (eine Tabelle mit voller Breite bei 1200 px), `xl` 1060 px (eine
  Tabelle mit voller Breite bei 1440 px), `xxl` 1240 px. Nicht markierte Spalten werden immer angezeigt.
- **Zusammengeführte Werte.** `ci-merge-{tier}` zeigt ein Element nur an, solange die Spalten mit `ci-col-{tier}` ausgeblendet sind. So wandert der Wert einer ausgeblendeten Spalte
  unter einen anderen (`<div class="ci-cell-sub ci-merge-lg">…</div>`), anstatt zu verschwinden.
- **Lange Werte.** `<Truncated Text="…" />` hält einen Wert in einer Zeile, kürzt ihn mit einem Auslassungszeichen und zeigt den vollständigen Text als
  Tooltip; die Spalte wird schmaler, bevor die Tabelle wächst. Überschriften werden zwischen Wörtern umgebrochen, wenn die Spalte verengt wird.
- **Zeilenaktionen.** `<RowActions>` mit `<RowAction Icon Label AriaLabel OnClick|Href />`: Schaltflächen in der Zeile, unterhalb von
  `LabelsFrom` nur ihre Symbole (die Beschriftung bleibt der zugängliche Name und wird zum Tooltip; `Labels="false"`: immer Symbole), ein Menü *Aktionen*
  unterhalb von `MenuBelow`. Zusätzliche Attribute (`data-testid`) werden nur an die Schaltfläche in der Zeile weitergegeben.
- **MinWidth.** `DataTable MinWidth` ist der Fallback für Smartphones (unterhalb dieser Breite scrollt die Tabelle innerhalb ihres Bereichs), nicht die Desktop-Breite:
  Halte den Wert klein (320 px) und lass die Prioritäten die Tabelle einpassen.

## Tests {#tests}

- bUnit (`tests/ContextIndex.Web.Tests`): Komponentenverhalten (`UiComponentTests`, `SharedComponentTests`, der Bewegungskatalog in
  `MotionComponentTests`), Formularvalidierung
  (`FormValidationUiTests`), Seiten, globale Suche (`GlobalSearchUiTests`), Lokalisierung.
- Playwright (`tests/ContextIndex.E2ETests`): Rollen- und Beschriftungs-Locators sowie `data-testid`-Attribute; `MotionTests` zeichnet auf, welche
  Animation jeder Zustand zeigt (das Attribut `data-motion` jeder Komponente), und prüft die reduzierten Varianten sowie das Pausieren ausserhalb des sichtbaren Bereichs;
  `ResponsiveAndAccessibilityTests`
  prüft einen Viewport von 390 px auf horizontalen Überlauf und führt strukturelle Prüfungen der Barrierefreiheit (Namen, Beschriftungen, Orientierungspunkte, ARIA-Verweise,
  doppelte IDs) auf den Hauptseiten durch; `ContentSecurityPolicyTests` prüft die Richtlinie in einem echten Browser.

## Die Abschnitte der Komponentenseite {#ui-kit-sections}

Die Seite `/ui-kit` (Administratoren) ist in diese Abschnitte gegliedert: <span class="ci-ui" data-key="KitButtons">Schaltflächen und Identität</span>, <span class="ci-ui" data-key="KitInputs">Eingaben</span>, <span class="ci-ui" data-key="KitStatus">Status, Sicherheit und Badges</span>, <span class="ci-ui" data-key="KitFeedback">Rückmeldungen und Overlays</span>, <span class="ci-ui" data-key="KitData">Datentabelle</span>, <span class="ci-ui" data-key="KitStates">Leer-, Fehler- und Zugriffszustände</span>, <span class="ci-ui" data-key="KitCharts">Kennzahlen und Diagramme</span>, <span class="ci-ui" data-key="KitEvidence">Code, Belege und Graph</span>, <span class="ci-ui" data-key="KitMotion">Animationen</span>.

## Verwandte Seiten {#related-pages}

- [Lokalisierung](./localization.md).
- [Dokumentation und Screenshots](./documentation.md): Die Dokumentationswebsite verwendet dieselben Farb-Tokens und Schriftarten.
- [Architektur](./architecture.md).
- [Tests](./testing.md).
