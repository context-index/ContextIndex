---
title: "Dokumentation und Screenshots"
description: "Wie diese Dokumentationswebsite aufgebaut, geschrieben und übersetzt wird, wie die Screenshot-Komponente ihre Nummern prüft und wie der Screenshot-Generator die Bilder der Website und der README aus der echten Anwendung erstellt."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Diese Website ist Teil des Repositorys: Die Seiten, die Screenshots und der Generator, der sie erstellt, werden zusammen mit dem Code versioniert. So können
die Änderung an einer Ansicht und die Änderung an ihrer Dokumentation in einem einzigen Pull Request erfolgen. Diese Seite erklärt, wie die Teile funktionieren. Die Kurzfassung
für Autoren steht in `docs-site/README.md`.

## Die Website {#the-site}

| Was | Details |
|---|---|
| Generator | [Docusaurus](https://docusaurus.io/) 3 mit TypeScript, in `docs-site/`. Die Versionen sind exakt festgelegt (`.npmrc` enthält `save-exact=true`) und zusammen mit `package-lock.json` eingecheckt. |
| Node.js | 20 oder neuer (`engines` in `package.json`; für die Entwicklung wird Node 24 verwendet). Die Website ist der einzige Teil des Repositorys, der Node benötigt. |
| Sprachen | Die neun Sprachen des Produkts (`LOCALES` in `docusaurus.config.ts`): Englisch ist die Ausgangssprache, Arabisch wird von rechts nach links geschrieben. |
| Offline | Die Website lädt keine Schriftarten, Skripte oder Suchdienste von Drittanbietern; nur die Screenshots kommen aus ihrem öffentlichen Repository auf GitHub (siehe [Wo die Bilder liegen](#where-the-images-live)). Die Schriftarten sind die eigenen Dateien des Produkts (beim Build aus `src/ContextIndex.Web/wwwroot/fonts` eingebunden), die Suche verwendet einen lokalen Index, der zusammen mit der Website erstellt wird ([@easyops-cn/docusaurus-search-local](https://github.com/easyops-cn/docusaurus-search-local)), und es gibt keine Nutzungsanalyse. |
| Indizierung | `noIndex: true`, solange die Website eine Vorschau ist: Suchmaschinen werden gebeten, sie nicht zu indizieren. |
| Strenge Prüfungen | `onBrokenLinks`, `onBrokenAnchors`, `onDuplicateRoutes` und die Hooks für Markdown-Links und -Bilder sind alle auf `throw` gesetzt: Ein ungültiger Link oder Anker lässt den Build fehlschlagen. |

### Befehle {#commands}

```bash
cd docs-site
npm ci                            # once, and after package-lock.json changes
npm run start                     # English at http://127.0.0.1:3000/, reloads on every change
npm run start -- --locale ar      # one other language (de, fr, es, it, pt, tr, el, ar)
npm run build -- --locale en      # build English only: fast, and checks every link
npm run build                     # all nine languages into docs-site/build
npm run serve                     # serve the build with the language switcher at http://127.0.0.1:3000/
npm run typecheck                 # TypeScript check of the configuration and components
```

Der Entwicklungsserver zeigt jeweils eine Sprache an; die gebaute Website enthält alle Sprachen (Deutsch unter `/de/`, Arabisch unter `/ar/` …). Führe
`npm run build -- --locale en` vor jedem Commit und den vollständigen Befehl `npm run build` vor einem Pull Request aus.

### Konfiguration {#configuration}

Am Anfang von `docs-site/docusaurus.config.ts`:

| Einstellung | Bedeutung |
|---|---|
| `LICENSE_URL` | Das Ziel des Links **Lizenz** in der Kopf- und Fusszeile: der veröffentlichte Lizenztext, `https://github.com/context-index/ContextIndex/blob/main/LICENSE.md` (CISAL 1.1). |
| `SITE_URL` | Die öffentliche URL der Website, `https://docs.contextindex.ch` (GitHub Pages); Umgebungsvariable `DOCS_URL` für eine andere Bereitstellung. |
| `BASE_URL` | Der Basispfad, `/` (die Website ist `https://docs.contextindex.ch/`); Umgebungsvariable `DOCS_BASE_URL`. |
| `LOCALES` | Die Sprachen; `localeConfigs` legt ihre Bezeichnungen, die HTML-Sprache (`de-CH` für Deutsch) und die Schreibrichtung (`rtl` für Arabisch) fest. |

### Struktur {#structure}

| Pfad | Inhalt |
|---|---|
| `docs/` | Die englischen Seiten, ein Ordner pro Abschnitt: `getting-started`, `installation`, `user-guide`, `administration`, `plugins`, `developer-guide`, `cli`, `mcp`, `http-api`, `troubleshooting`, `benchmarks`, `about` |
| `sidebars.ts` | Die Informationsarchitektur: eine Seitenleiste pro Abschnitts-Tab, alle Seiten in Lesereihenfolge. Eine neue Seite muss hier hinzugefügt werden. |
| `i18n/<locale>/` | Übersetzungen (siehe [Seiten übersetzen](#translating-pages)) |
| `src/css/` | Das Aussehen der Website (contextindex.ch), 1:1 übernommen: `fonts.css` (die Schriftarten, geladen aus `src/ContextIndex.Web/wwwroot/fonts`), `tokens.css` (die Farb-Token, hell und dunkel) und `site.css` (obere Leiste und Fussbereich); `custom.css` bildet das Docusaurus-Theme auf diese Token ab und gestaltet Navigation, Tabellen, Hinweisboxen, Code sowie die Stile `ci-ui` und `ci-msg` |
| `src/components/` | `Screenshot` (Screenshots passend zu Theme und Sprache, deren nummerierte Markierungen geprüft werden) und `MadeInSwitzerland` (die Fusszeile) |
| `src/theme/` | Zwei Theme-Erweiterungen: `Navbar` (die obere Leiste der Website, die Abschnitts-Tabs, die beim Scrollen sichtbar bleiben, und die Suche) und `Footer` (der Fussbereich der Website) |
| `src/pages/` | Die Startseite; `/docs` leitet auf sie weiter |
| `src/data/screenshots.json` | Vom Screenshot-Generator geschrieben: Grösse, Typ und nummerierte Markierungen jedes Screenshots. Bearbeite diese Datei nie von Hand. |
| `screenshots/` | Von Git ignoriert, nur für die Arbeit an den Screenshots: die Bilder des Generators, aus dem Branch `docs-screenshots` geholt (siehe [Wo die Bilder liegen](#where-the-images-live)) |
| `scripts/` | Unter anderem die Prüfungen der Screenshots, `check-screenshots.mjs` und `check-built-images.mjs`, sowie `fetch-screenshots.mjs` (siehe [Wo die Bilder liegen](#where-the-images-live)) |
| `static/img/brand/` | Kopien der Logos aus `docs/brand` |

## Seiten schreiben {#writing-pages}

Die Dokumentation ist wie die Bedienungsanleitung eines Geräts geschrieben: jede Ansicht, jedes Bedienelement, jede Einstellung und jede Meldung mit
ihrer Ursache und ihrer Lösung, verständlich für Benutzer und neue Entwickler.

- **Frontmatter**: `title` und `description`. Die Beschreibung besteht aus einem Satz; sie dient auch als Textauszug in der Suche. Verwende `.mdx`, wenn die
  Seite Komponenten importiert (die Screenshots), andernfalls `.md`.
- **Eine Seite pro Ansicht** im Benutzerhandbuch, in der Reihenfolge der Produktnavigation: wozu die Ansicht dient und wo sie zu finden ist, ein
  Screenshot mit nummerierten Markierungen, eine nummerierte Liste, die jede Nummer erklärt, danach Details, Einstellungen, Meldungen und Lösungen,
  Anwendungsfälle und verwandte Seiten. Referenzseiten (CLI, MCP, HTTP-API) folgen dem Code: jeder Befehl, jede Option, jedes Tool und jeder Fehler.
- **Zitiere das Produkt exakt.** Beschriftungen stammen aus `src/ContextIndex.Web/Resources/SharedResource.resx` (die englischen Texte), Meldungen
  aus dem Code (`ServiceMessages.cs`, den Ressourcendateien, den Ausnahmen). Kennzeichne Beschriftungen der Benutzeroberfläche mit `<span class="ci-ui">…</span>`
  und zitierte Meldungen mit `<span class="ci-msg">…</span>`. Erfinde niemals Verhalten, Grenzen, Standardwerte oder Meldungen: Prüfe alles in
  `src/` und `tests/`.
- **Hinweisboxen**: `:::tip`, `:::info`, `:::note`, `:::warning`, `:::danger`, mit einem Titel in eckigen Klammern: `:::warning[Choose now]`.
- **Überschriften** erhalten explizite Anker, `## The data directory {#the-data-directory}`, damit Links weiterhin funktionieren, wenn eine Überschrift
  umformuliert oder übersetzt wird.
- **Links** zwischen Seiten sind relative Markdown-Links (`../troubleshooting/pgvector-not-available`, `./testing#tests`). Der Build schlägt
  bei ungültigen Links und Ankern fehl.
- **Noch nicht geschriebene Seiten** behalten die Infobox „Diese Seite wird gerade geschrieben“ und die Liste der vorgesehenen Inhalte, damit die Seitenleiste
  den gesamten Plan zeigt.
- **MDX**: Die Seiten sind MDX, daher werden `{` und `<` ausserhalb von Code als JavaScript-Ausdrücke und Tags interpretiert. Setze Platzhalter wie `{0}`,
  `<path>` oder `<plugin>` in Inline-Code.

## Die Screenshot-Komponente {#the-screenshot-component}

```mdx
import Screenshot from '@site/src/components/Screenshot';

<Screenshot
  name="ai-models/card-pinned"
  alt="A second model pinned to the integrated GPU"
  marks={[{n: 1, region: 'pinned'}, {n: 2, region: 'pin-fallback'}, {n: 3, region: 'device'}, {n: 4, region: 'one-slot'}]}
/>
```

| Prop | Bedeutung |
|---|---|
| `name` | Ein Screenshot des Generators, zum Beispiel `setup/page`. Er muss in `src/data/screenshots.json` vorhanden sein. |
| `alt` | Der Alternativtext (wird zusammen mit der Seite übersetzt). |
| `marks` | Die in das Bild eingezeichneten nummerierten Markierungen, `n` der Reihe nach ab 1, jede mit dem Namen ihres Bereichs. |
| `caption` | Optionale Bildunterschrift unter dem Bild. |
| `width` | Optionale maximale Anzeigebreite in CSS-Pixeln (Standard: die eigene Breite des Bildes, begrenzt durch die Spalte). |

Was die Komponente macht:

- Die Komponente rendert beide Theme-Varianten und lässt CSS diejenige anzeigen, die dem Farbmodus der Website entspricht (`ci-only-light`, `ci-only-dark`).
- Die Seite zeigt einen Screenshot in deiner Sprache, wenn das Register ihn als aktuell führt und die nummerierten Bereiche zu `marks` passen. Fehlt eine Variante, ist sie veraltet oder passt sie nicht zur Seite, siehst du einen Hinweis in deiner Sprache. Die Bildunterschrift bleibt sichtbar. Lässt sich ein Bild nicht laden, steht an seiner Stelle ein übersetzter Text mit dem Alternativtext.
- Jedes Bild verlinkt auf seine Datei in voller Grösse.

## Der Screenshot-Generator {#the-screenshot-generator}

Alle Screenshots stammen aus der **echten Anwendung**: `tools/showcase` (nicht Teil der Solution) hostet die echte Webanwendung aus dem
Build dieses Repositorys auf einem freien Loopback-Port mit neuen Datenverzeichnissen, steuert sie mit Playwright (Chromium) und setzt die Bilder zusammen.
Der Generator hat zwei Szenarien.

### Screenshots für die Dokumentation (`--scenario docs`) {#documentation-screenshots}

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --postgres-admin "Host=127.0.0.1;Port=5432;Username=postgres"
```

| Option | Wirkung |
|---|---|
| `--work <dir>` | Arbeitsordner: Datenverzeichnisse, Klone der Beispielprojekte, die Rohaufnahmen (`docs-captures`). Standard `artifacts/docs-screenshots` (von Git ignoriert). |
| `--cache <dir>` | Modell-Cache (das Embedding-Modell und die Chat-Modelle, zwischen den Läufen aufbewahrt). Standard `<work>/cache`. |
| `--site <dir>` | Die Dokumentationswebsite. Standard `docs-site`: Grössen und Markierungen nach `src/data/screenshots.json`. |
| `--screenshots <dir>` | Der Checkout des Branches `docs-screenshots`, in den die Bilder geschrieben werden (`<dir>/img/docs`). Standard `<site>/screenshots` (`npm run fetch-screenshots -- --worktree`). |
| `--langs a,b` | Nur bestimmte der neun Sprachen (`en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`). Die Bilder und JSON-Einträge der anderen Sprachen bleiben erhalten. Ohne diese Option werden alle Sprachen ausgeführt. |
| `--docs-steps a,b` | Nur bestimmte Schritte, in dieser Reihenfolge ausgeführt: `setup`, `models`, `admin` (der Rest des Benutzerhandbuchs und die Administration, auf einer Kopie der Daten von `models`), `workspace` (der Teil Arbeitsbereich des Benutzerhandbuchs, auf den Daten von `models`), `troubleshooting`. `admin` und `workspace` benötigen einen Arbeitsordner, in dem `models` ausgeführt wurde. Ohne diese Option werden alle Schritte ausgeführt. Die Aufnahmen und die JSON-Einträge der anderen Schritte bleiben erhalten. |
| `--reuse-data` | Die indizierten Beispielprojekte des vorherigen Laufs behalten, statt sie erneut zu indizieren (für Arbeiten an Aufnahmen und Vorlagen). |
| `--compose-only` | Die Anwendung nicht starten: die Bilder aus den letzten Aufnahmen erneut rendern. `--only setup/,ai-models/card` beschränkt dies auf Namen, die damit beginnen. |
| `--postgres-admin <connection string>` | Eine PostgreSQL-Superuser-Verbindung mit installiertem pgvector. Ohne sie werden die Screenshots der PostgreSQL-Fehler übersprungen. |
| `--chat-models id,id` | Katalog-IDs der Chat-Modelle. Standard `granite-3.3-2b-instruct-q4km` und `qwen2.5-0.5b-instruct-q4km`. |
| `--hash-embeddings` | Offline-Ersatz für das Embedding-Modell (deterministisch, nicht semantisch). |

Was echt ist:

- Die Daten stammen aus **echten öffentlichen Projekten** (eShop, OpenIddict, MudBlazor, Spring PetClinic, FastAPI und Gin), die mit verkürzter Git-Historie
  an festgelegten Commits geklont (`Docs/RealRepositories.cs`) und mit dem echten Embedding-Modell indiziert werden; die Chat-Modelle sind echte lokale Modelle;
  die Fehlerzustände sind echt (zum Beispiel eine PostgreSQL-Rolle ohne CREATEDB). Siehe [Beispielprojekte](../about/example-projects.md).
- PostgreSQL-Fehler verwenden **temporäre Rollen** (`Docs/PostgresFixtures.cs`): Es wird nichts deinstalliert, gleichnamige Rollen, die das Tool
  nicht erstellt hat, werden niemals verändert, alles vom Tool Erstellte wird anschliessend gelöscht, und der Server wird niemals angehalten oder umkonfiguriert.
- Jeder Screenshot wird in den neun Sprachen des Produkts, hell und dunkel, in einem Fenster mit 1200 × 900 bei einem Geräteskalierungsfaktor von 2 aufgenommen.
  Die Sprache der Benutzeroberfläche wird wie bei der Sprachauswahl über das Kultur-Cookie umgeschaltet; Arabisch wird von rechts nach links geschrieben, und
  seine Markierungen sind gespiegelt.
- Mehrere Generator-Prozesse können gleichzeitig laufen, jeder mit einem eigenen `--work`-Ordner (und damit eigenen Datenverzeichnissen) und eigenen
  `--langs`: Die Hosts belegen freie Loopback-Ports, jeder Prozess hat einen eigenen Browser, der Modell-Cache kann gemeinsam genutzt werden, die PostgreSQL-Rollen
  tragen ein Suffix des Arbeitsordners (das in den Bildern nicht erscheint), und `screenshots.json` wird unter einer Sperrdatei zusammengeführt. Baue das Tool einmal
  (`dotnet build tools/showcase -c Release`) und starte die Prozesse aus seiner Ausgabe, damit sie nicht gleichzeitig bauen.
- Ein Screenshot, der den Windows-Benutzernamen, den Benutzerprofilpfad oder den Arbeitsordner zeigen würde, wird **abgelehnt**
  (`Screenshot … would show '…' (a local path or the user name).`). Der Administrator ist `admin` / *Administrator*, wie bei der Einrichtung
  vorgeschlagen; es erscheinen keine erfundenen Personen.

### Wo die Bilder liegen {#where-the-images-live}

Die Bilder sind **weder in main noch Teil der Website**: Rund 9000 Dateien (neun Sprachen, zwei Themes), die sich mit jeder Änderung der
Benutzeroberfläche ändern, würden jeden Klon schwerer und die Website grösser machen, als GitHub Pages erlaubt. Die Bilder liegen im öffentlichen
Repository `context-index/contextindex-docs-screenshots`, das nur `img/docs/<name>.<lang>.<theme>.webp`, eine README und die Lizenz enthält, mit einem
Tag pro Release. Jede Seite verlinkt ihre Bilder dort, und der Browser lädt sie in die Seite. main behält `src/data/screenshots.json`
(Grössen und Markierungen), damit der Text beim Laden eines Bildes nicht springt.

Nur `docs-site/docs-images.config.json` legt fest, wo die Bilder liegen: `repository`, `base` (die Adresse mit den Platzhaltern
`{repository}`, `{owner}`, `{name}` und `{tag}`) und `tags` (das Tag jeder Version; `current` ist die *Nächste Version*).
`src/components/imageUrl.ts` bildet daraus jede Adresse.

| Befehl (in `docs-site/`) | Verwendung |
|---|---|
| `npm run check-images` | Prüft ohne Build, dass jede Seite nur registrierte Screenshots nennt, zu denen es ein Bild gibt. `-- --images <dir>` vergleicht einen Ordner mit den registrierten Prüfsummen, `-- --remote` sucht die Bilder in den Tags des Bilder-Repositorys. |
| `npm run check-built-images` | Öffnet fünf Seiten des fertigen Builds in Chrome, eine davon arabisch und dunkel, und prüft, ob ihre Bilder laden. |
| `npm run check-screenshots` | Zählt vor jedem Produktions-Build die Screenshots, die jede Version zeigt. |
| `npm run fetch-screenshots` | Eine Kopie der Bilder des Generators (`img/docs` des Branches `docs-screenshots`) in `docs-site/screenshots/`, um neue Aufnahmen vor der Veröffentlichung anzusehen: Solange der Ordner existiert, zeigt der Entwicklungsserver sie in der *Nächsten Version*. Verwendet den lokalen Branch, wenn dieser weiter ist. Optionen: `--remote`, `--branch`, `--depth 1`, `--ref <ref>`. |
| `npm run fetch-screenshots -- --worktree` | Ein Git-Worktree des Branches, für den Generator: Checke die neuen Bilder dort ein. |

Der Workflow `.github/workflows/docs-site.yml` führt die Prüfungen aus, baut alle Sprachen und stellt sie auf GitHub Pages bereit, solange das
Repository öffentlich ist. Bei einem Pull Request baut und prüft er nur.

### Bildtypen {#image-types}

| Typ | Aufgenommen mit | Komposition |
|---|---|---|
| Seitenansicht | `shots.PageAsync(page, variant, name, url, regions, marks, until, below, fade)`: das Fenster vom Anfang der Seite bis zum Ende der Seite oder des Elements `until` | Die Seite in einem Browserfenster (Titelleiste mit der Adresse, haarfeine Linie, weicher Schatten) auf dem Hintergrund der README-Bilder, 1100 CSS-Pixel breit. `fade`: Das Fenster läuft über den unteren Rand hinaus und wird dort ausgeblendet, wo die Seite weitergeht. |
| Detailansicht | `shots.DetailAsync(page, variant, name, selector, regions, marks, pad, focus)`: ein Element, exakt zugeschnitten | In der eigenen Grösse der Anwendung mit grosszügigem Abstand auf dem Hintergrund schwebend. `pad`: Das Element ist Teil einer grösseren Fläche und erhält eine Platte in deren Farbe; `focus`: nur der Ausschnitt um die markierten Bereiche, die Schnittkanten werden ausgeblendet. |
| Mit Markierungen | `regions` und `marks` beider Typen | Bis zu fünf Markierungen: ein Ring mit Abstand zu Text und Bedienelementen des Bereichs, eine Nummernplakette an seinem Anfang, ein heller Schleier über dem Rest. Ab sechs: nur Plaketten, neben dem Anfang jedes Bereichs. Plaketten verdecken niemals Text, Bedienelemente oder andere Plaketten. |

`regions` ist eine Liste aus Bereichsnamen und CSS-Selektoren innerhalb der Seite oder des Elements. `marks` ist die Liste der zu nummerierenden Bereichsnamen in
der gewünschten Reihenfolge; ohne diese Liste wird jeder Bereich in der angegebenen Reihenfolge nummeriert.

### Einen Screenshot hinzufügen {#adding-a-screenshot}

1. Füge den Aufnahmecode dem Szenario hinzu: als Schrittmethode in `Docs/DocsScenario.cs` oder in einer eigenen Datei in `tools/showcase/Docs/`
   (eine Datei pro Bereich hält parallele Arbeiten getrennt), und registriere den Schritt mit einer Zeile in `RunAsync`:
   `if (Runs("<step>")) await MyAreaAsync(browser);`.
2. Starte im Schritt einen Host, durchlaufe `DocsVariant.All` (die Sprachen des Laufs, hell und dunkel), öffne die Seite und rufe `PageAsync` oder
   `DetailAsync` mit einem Namen `<area>/<shot>`, den Bereichen und den Markierungen auf. Verwende `data-testid`-Attribute oder stabile Selektoren für die
   Bereiche.
3. Führe nur deinen Schritt aus: `--docs-steps <step>`. Der Generator fügt seine Einträge in `src/data/screenshots.json` ein und lässt die anderen
   unverändert.
4. Verwende das Bild mit `<Screenshot name="<area>/<shot>" marks={…} />` und erkläre jede Nummer in einer nummerierten Liste darunter.
5. Sieh dir die Varianten jedes Bildes (`screenshots/img/docs/<name>.<lang>.<theme>.webp`) an, bevor du sie eincheckst: die Bilder in
   `docs-site/screenshots` (Branch `docs-screenshots`), `screenshots.json` in main; pushe zuerst den Branch.

Für Arbeiten an Vorlagen rendert `--compose-only --only <area>/` die Bilder in Sekunden aus den Aufnahmen erneut. Die Kompositionsvorlage ist
`tools/showcase/templates/docs/shot.html`, gerendert durch `Docs/DocsComposer.cs` und als WebP kodiert
(Qualität 80, volle Farbtiefe: Ein PNG mit Farbpalette würde im Hintergrund und in den Schatten Farbabstufungen sichtbar machen).

### Präsentationsbilder für die README (Standardszenario) {#readme-showcase-images}

Ohne `--scenario` erstellt der Generator die Marketingbilder für die README des Repositorys in `docs/images/showcase`:

```bash
dotnet run --project tools/showcase -c Release
```

Er legt sieben **erfundene** Demoprojekte an (`Corpus/`, `demo-content/`: generierte Quelldateien pro Technologie-Stack sowie handgeschriebene ADRs, Betriebshandbücher und
Code), indiziert sie, führt echte REST-Suchen und MCP-Aufrufe aus und nimmt das Dashboard, die Suche, den Graphen, die Seite Entwickler, die Modelle, den Chat
und eine arabische Seite auf. Der KI-Chat in diesen Bildern folgt einem Skript (`ShowcaseChatBackend.cs`, Modellkennzeichnung „Vorgegebene Demoantworten“); seine
Quellenverweise zeigen auf die Textstellen, die der echte Abruf geliefert hat.

| Option | Wirkung |
|---|---|
| `--work <dir>` | Standard `artifacts/showcase` |
| `--out <dir>` | Ausgabeordner der PNGs. Standard `docs/images/showcase` |
| `--reuse-data` | Mit dem bestehenden Datenverzeichnis des Arbeitsordners starten |
| `--steps a,b` | Nur bestimmte Schritte aufnehmen (`dashboard`, `search`, `graph`, `developers`, `models`, `chat`, `arabic`) |
| `--compose-only`, `--only hero,bento` | Nur die Kompositionen oder nur einige davon rendern |
| `--hash-embeddings`, `--cache <dir>` | Wie im Dokumentationsszenario |

Die Kompositionen sind `hero`, `devices`, `perspective`, `floating`, `highlight` und `bento`, jeweils als `<name>-light.png` und
`<name>-dark.png`; `tools/showcase/README.example.md` zeigt, wie eine README sie mit `<picture>` und hellen und dunklen Bildquellen einbindet. Die
Vorlagen verwenden die Markenfarben, die Schriftarten des Produkts und die kombinierten Bild- und Wortmarken aus `docs/brand`.

## Seiten übersetzen {#translating-pages}

Englisch ist die Ausgangssprache. Eine Übersetzung ist eine Kopie der englischen Datei unter demselben Pfad in `i18n/<locale>/`:

```text
docs-site/docs/getting-started/first-run-setup.mdx
docs-site/i18n/de/docusaurus-plugin-content-docs/current/getting-started/first-run-setup.mdx
```

| Datei | Übersetzt |
|---|---|
| `i18n/<locale>/docusaurus-plugin-content-docs/current/…` | Die Seiten |
| `i18n/<locale>/docusaurus-plugin-content-docs/current.json` | Die Beschriftungen der Seitenleiste |
| `i18n/<locale>/docusaurus-theme-classic/navbar.json`, `footer.json` | Die Kopf- und Fusszeile |
| `i18n/<locale>/code.json` | Die Texte der React-Komponenten und -Seiten |

Eine Seite ohne Übersetzung wird in der betreffenden Sprache auf Englisch angezeigt. So lässt sich eine Sprache Seite für Seite vervollständigen. Aktualisiere nach Änderungen an den
Texten von Komponenten, der Navigationsleiste oder der Fusszeile die JSON-Dateien mit `npm run write-translations -- --locale de` (bestehende
Übersetzungen bleiben erhalten, und neue Schlüssel werden mit dem englischen Text hinzugefügt).

Konventionen:

- **Jede Sprache spricht die Lesenden informell an**, wie es das Produkt tut (siehe [Lokalisierung](./localization.md#translation-rules)):
  Deutsch „du“ und Schweizer Rechtschreibung (kein Eszett), Italienisch „tu“, Spanisch „tú“, Französisch „tu“, Griechisch „εσύ“, Portugiesisch „tu“; Türkisch behält
  seine bisherige formelle Anrede bis zu seiner Umstellung bei. **Arabisch**: modernes Hocharabisch.
- **Beschriftungen der Benutzeroberfläche** werden exakt so geschrieben, wie das Produkt sie in der jeweiligen Sprache anzeigt: Übernimm sie aus
  `SharedResource.<lang>.resx`, damit die Dokumentation mit der Ansicht übereinstimmt.
- Behalte Code, Befehle, Bezeichner, Konfigurationsschlüssel, Dateinamen, URLs, Frontmatter-Schlüssel, Komponenten-Props (`name`, `region`),
  Überschriftenanker, Hinweisboxtypen und die Markdown-Struktur unverändert bei. Übersetze `title`, `description`, `alt`, `caption`, die
  Titel der Hinweisboxen und den Text.
- Prüfe jede Übersetzung: Struktur intakt, Links und Anker funktionsfähig (`npm run build` prüft sie), nichts hinzugefügt oder ausgelassen.

## Versionen {#versions}

Die Website führt pro Minor-Release eine Version der Dokumentation (0.9, 0.10, …). `/docs/…` ist das neueste Release, `/docs/0.9/…` ein älteres und `/docs/next/…` sind die Seiten von `main` (*Nächste Version*). Das Versionsmenü unter der oberen Leiste wechselt zwischen ihnen und bleibt auf derselben Seite, wenn beide Versionen sie haben. Solange keine Version erstellt ist, hat die Website keine Versionen und `/docs` ist `main`.

- **Bearbeitet** wird immer `main`: `docs/` und `i18n/<code>/docusaurus-plugin-content-docs/current/`. Eine erstellte Version ist eine eingefrorene Kopie; ändere sie nur, um einen Fehler in einem veröffentlichten Release zu korrigieren, und ändere dann auch `main`.
- **Erstellt** wird sie einmal pro Release, im Pull Request mit den Versionshinweisen ([Die Dokumentationsversion erstellen](./contributing.md#documentation-version)): `npm run docs-version -- cut <release>` kopiert die Seiten, die Übersetzungen, die Seitenleisten und die Screenshots, die die Seiten zeigen. Ein späteres Release derselben Minor-Version (eine Beta, das stabile Release, ein Patch) aktualisiert diese Kopie.
- **Komponenten** (`src/components`, `src/theme`) teilen sich alle Versionen, weil eine erstellte Version nicht aus ihrem eigenen Quelltext gebaut wird: Halte ihre Eigenschaften abwärtskompatibel.
- **Screenshots** sind nicht Teil der Website; eine Version kostet daher nur ihre Seiten. `docs-images.config.json` nennt das Tag des Bilder-Repositorys, das jede Version zeigt; eine Version behält ihre Bilder, wenn sich die von `main` ändern.
- **Grösse.** GitHub Pages akzeptiert eine Website bis 1 GB. Jeder Build zeigt, wo die Bytes liegen, und schlägt über 950 MB fehl (`DOCS_MAX_SITE_MB`); baue dann weniger Versionen (`DOCS_ONLY_VERSIONS`, kommagetrennte Liste; `current` ist die *Nächste Version*).
- **Die Anwendung** öffnet die Seiten ihrer eigenen Version (`ContextIndex:Documentation:Version` ändert das; [Konfigurationsreferenz](../administration/configuration-reference#documentation)).

## Docusaurus aktualisieren {#upgrading-docusaurus}

Aktualisiere bewusst: Wähle Versionen, die mindestens zwei Wochen alt sind, ändere `package.json`, führe `npm install` und `npm run build` aus und
prüfe die Seiten im hellen und dunklen Modus sowie auf Arabisch.

## Verwandte Seiten {#related-pages}

- [Designsystem](./design-system.md): die Token, Schriftarten und Marke des Produkts, die die Website wiederverwendet.
- [Lokalisierung](./localization.md): die Übersetzungen des Produkts.
- [Mitwirken und Releases](./contributing.md).
- [Beispielprojekte](../about/example-projects.md).
