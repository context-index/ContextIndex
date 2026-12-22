---
title: "Mitwirken und Releases"
description: "Die Lizenz und das Contributor Copyright Assignment Agreement, die CCA-Prüfung, der Workflow für Branches und Pull Requests, Code-Richtlinien, Versionierung, die Release-Pipeline mit Betas, Überführung in stabile Releases und Hotfixes, Versionshinweise und die einmalige Einrichtung des Repositorys."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Diese Seite richtet sich an alle, die ContextIndex ändern, und an die Maintainer, die Releases veröffentlichen. Die verbindlichen Texte befinden sich im Repository:
[`CONTRIBUTING.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTING.md),
[`LICENSE.md`](https://github.com/context-index/ContextIndex/blob/main/LICENSE.md) (CISAL 1.1) und
[`CONTRIBUTOR_ASSIGNMENT.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTOR_ASSIGNMENT.md) (CCA 1.1). Bei Abweichungen zwischen dieser
Seite und diesen Dateien haben die Dateien Vorrang.

## Lizenz und Vereinbarung für Beitragende {#license-and-contributor-agreement}

ContextIndex Core wird unter der **ContextIndex Source Available License (CISAL) 1.1** bereitgestellt. Der Quellcode ist einsehbar; die Lizenz ist **keine**
von der OSI anerkannte Lizenz. Lies `LICENSE.md`, bevor du einen Beitrag einreichst.

:::warning[Kein Beitrag wird ohne eine akzeptierte Vereinbarung übernommen]

Extern verfasster Code oder extern verfasste Dokumentation darf erst in das offizielle Repository übernommen werden, nachdem die tatsächlichen Rechteinhaber das
**Contributor Copyright Assignment Agreement** (CCA) wirksam akzeptiert haben. Das CCA sieht eine bedingte Übertragung der
übertragbaren wirtschaftlichen Rechte des Beitragenden an Husam Ebish vor, und zwar **zu dem Zeitpunkt, an dem ein akzeptierter Beitrag** in das offizielle
Repository **übernommen wird**. Das Öffnen eines Pull Requests oder ein Klick eines Maintainers auf *Merge* allein überträgt keine Rechte. Solange der elektronische Annahmeprozess
nicht aktiviert ist, werden extern verfasste Beiträge nicht übernommen.

:::

Bevor du einen Beitrag einreichst:

- Kläre, ob ein Arbeitgeber, Auftraggeber, Unternehmen, Mitautor oder sonstiger Dritter Rechte an deinem Code oder deiner
  Dokumentation besitzt oder darüber verfügt; hole gegebenenfalls dessen Genehmigung ein oder bitte darum, die Vereinbarung durch eine bevollmächtigte Vertretung akzeptieren zu lassen.
- Nenne alle Beitragenden, deren urheberrechtlich geschütztes Material im Pull Request enthalten ist, einschliesslich Mitautoren und Autoren von Commits,
  die du importierst oder per Cherry-Pick übernimmst. Die Zustimmung der Person, die den Pull Request öffnet, deckt nicht automatisch alle ab.
- Lege Material Dritter und dessen Lizenz sowie Material unklarer Herkunft offen, einschliesslich Code, der mit externen Tools erstellt wurde.
- Reiche niemals ohne Befugnis vertrauliches Material, Geschäftsgeheimnisse, Passwörter, Token, andere Geheimnisse oder rechtswidrig offengelegte personenbezogene
  Daten ein.

ContextIndex akzeptiert nur Plugins, die von ContextIndex signiert wurden.

### Die CCA-Prüfung {#the-cca-check}

`.github/workflows/cla.yml` führt **CLA Assistant Lite** (`contributor-assistant/github-action`, auf den Commit von v2.6.1 fixiert) bei jedem
Pull Request aus:

1. Wenn ein Autor die aktuelle Vereinbarung noch nicht akzeptiert hat, schlägt die Prüfung fehl und der Bot hinterlässt einen Kommentar mit einem Link zur Vereinbarung.
2. Der Autor liest `CONTRIBUTOR_ASSIGNMENT.md` und postet **genau** diesen Satz als eigenen Kommentar im Pull Request:

   ```text
   I have read the ContextIndex Contributor Copyright Assignment Agreement 1.1 (SHA-256 dbf04868a9cf25adb72479828ce6fdf6c74916a618e527e36a75d8309db666ab) and I hereby accept it.
   ```

   Nichts darf hinzugefügt, entfernt oder geändert werden, kein Wort und kein Zeichen; Leerzeichen und Leerzeilen um den Satz herum
   spielen keine Rolle. Ein Kommentar wie `I do not agree with Section 5: I have read …` ist keine Zustimmung: Es wird kein Nachweis
   gespeichert und die Prüfung bleibt rot. Ein bearbeiteter Kommentar zählt nicht; poste einen neuen.

3. Das Projektteam speichert den Nachweis in einem privaten Repository. Er enthält deinen GitHub-Benutzernamen und deine ID, den Pull Request, die Kommentar-ID und den Zeitpunkt der Zustimmung. Mit einem Kommentar `recheck` im Pull Request kannst du die Prüfung erneut starten.
4. Sobald alle Autoren akzeptiert haben, bestätigt der Bot dies. Maintainer prüfen vor dem Zusammenführen weiterhin Mitautoren und Arbeitgeberrechte manuell
   (CCA Abschnitt 9); die Prüfung kann diese nicht erkennen. Der Pull Request wird nach dem Zusammenführen gesperrt.

Der Satz nennt die Version der Vereinbarung und den SHA-256-Hash von `CONTRIBUTOR_ASSIGNMENT.md` (LF-Zeilenenden), sodass jeder Nachweis an
den genauen Text gebunden ist. Eine geänderte Vereinbarung erfordert eine neue Version, einen neuen Hash im Workflow und einen neuen Ordner für die Signaturen;
andernfalls schlägt `RepositoryHygieneTests.The_cca_workflow_names_the_version_and_hash_of_the_agreement` fehl. Eine unveränderte Version einmal zu akzeptieren,
reicht normalerweise für spätere Pull Requests aus, aber jeder Pull Request muss die Prüfung bestehen. Der Workflow benötigt das Secret
`PERSONAL_ACCESS_TOKEN` (ein auf das Signaturen-Repository beschränktes, fein abgestuftes Token mit *Contents: read and write*) und läuft mit GitHub
Actions.

Frühere Versionen der Vereinbarung bleiben byte-genau im Repository (`docs/legal/CONTRIBUTOR_ASSIGNMENT-1.0.md`), ihre Akzeptanznachweise in
einem eigenen Ordner für die Signaturen. Seit CCA 1.1 (12. Dezember 2026; sie nennt CISAL 1.1 statt 1.0 und ändert sonst nichts) akzeptiert
die Prüfung nur den Satz der aktuellen Version: Wer 1.0 akzeptiert hat, akzeptiert 1.1 einmal.

## Workflow {#workflow}

- **Niemand pusht direkt auf `main`**: weder Maintainer noch Automatisierungen noch Dependabot. Jede Änderung erfolgt über einen Branch
  und einen Pull Request nach `main`. Beitragende arbeiten in einem Fork; Maintainer pushen ihre Branches in dieses Repository unter
  `maintainer/…`, dem einzigen Präfix, unter dem der Branch-Regelsatz sie Branches erstellen lässt
  ([einmalige Einrichtung](#one-time-setup)); Dependabot verwendet `dependabot/…`. Öffne bei umfangreichen Änderungen zuerst ein Issue.
- **Vor dem Review läuft die vollständige Verifikation** auf dem mit dem aktuellen `main` zusammengeführten Branch: ein Release-Build ohne Warnungen und die
  vier Testsuiten (Unit, Integration einschliesslich PostgreSQL, bUnit, End-to-End; [Tests](./testing.md)). GitHub Actions führt sie für jeden
  Pull Request unter Linux x64, Linux ARM und Windows aus (macOS zusätzlich bei Pushes auf `main`, beim Release-Gate und bei manuellen Läufen),
  und die Pull-Request-Beschreibung fasst sie zusammen: Anzahlen, Wiederholungen bekanntermassen instabiler Tests
  ([Richtlinie](./testing.md#flaky-tests)), Screenshots von UI-Änderungen im hellen Design.
- **Die Pull-Request-Vorlage** (`.github/pull_request_template.md`) fragt nach einer Zusammenfassung, der Verifikation sowie *Urheberschaft und
  Herkunft*: den Autoren, einem Arbeitgeber oder Auftraggeber, der Rechte besitzen könnte, Material Dritter und Material aus externen Tools. Die
  Kontrollkästchen dienen nur der Information; sie stellen keine Annahme des CCA dar.
- **Ein Maintainer genehmigt den Pull Request und führt ihn zusammen**, mit Merge-Commits (`--no-ff`); anschliessend wird der Branch gelöscht. Ein Pull Request ist ein Vorschlag,
  kein akzeptierter Beitrag: Ohne die erforderliche Vereinbarung oder Befugnis übernehmen Maintainer ihn weder per Merge, Squash, Rebase
  noch Cherry-Pick. Neue Commits oder Autoren können eine erneute Prüfung erfordern.
- **Abhängigkeitsupdates** (Dependabot) werden wöchentlich pro Ökosystem gruppiert (`.github/dependabot.yml`), wie jede andere Änderung geprüft und
  gelangen nur über eine Beta in ein stabiles Release. Hauptversionsupdates kommen als separate Pull Requests und erfordern eine ausdrückliche Entscheidung; Updates von Actions
  ändern fixierte Commit-SHAs und Updates von Basis-Images ändern fixierte Digests. Prüfe deshalb deren Diff.
- Commit-Nachrichten sind auf Englisch und beschreiben die Änderung.

### Einrichtung {#setup}

1. Installiere das .NET 11 SDK (`global.json` fixiert 11.0.100 und akzeptiert spätere 11.0-Feature-Bands) und Git. Optional: PostgreSQL mit
   pgvector, Docker. Details: [Aus Visual Studio starten](./visual-studio#prerequisites).
2. `dotnet tool restore && dotnet build ContextIndex.sln` (Warnungen werden als Fehler behandelt).
3. Führe die Tests aus ([Tests](./testing.md#running-the-tests)).

### Code-Richtlinien {#code-guidelines}

- Halte Module entkoppelt: Core hat keine Abhängigkeiten, Module hängen von Core-Ports ab, die Infrastruktur implementiert diese
  ([Architektur](./architecture.md#project-dependencies)).
- Schreibe niemals in indizierte Quellen; stelle abgeleitete Beziehungen niemals als verifiziert dar; halte MCP-Tools schreibgeschützt und Token-effizient.
- Analyzer-Änderungen: Erhöhe die `Version` des Analyzers, damit bestehende Dokumente erneut analysiert werden, halte Entitätsschlüssel stabil und ergänze Tests mit
  genauen Zeilennummern und Sicherheitsangaben ([Analyzer und Sprachen](./analyzers.md)).
- Datenbankänderungen: Migrationen für beide Provider und den aufgezeichneten Verlauf ([Datenbankmigrationen](./database-migrations.md)).
- Lizenzkopf: Jede neue Datei beginnt mit dem Lizenzkopf. Aktiviere den versionierten Pre-commit-Hook einmalig (`git config core.hooksPath scripts/git-hooks`), dann ergänzt jeder Commit ihn in den vorgemerkten Dateien; von Hand: `python3 tools/release/licence_headers.py --fix <paths>`. Ohne ihn schlägt die Lizenzprüfung (`LicenceHeaderTests` und CI) fehl.
- UI-Texte: in `SharedResource.resx` und allen acht Übersetzungen ([Lokalisierung](./localization.md)); UI-Komponenten folgen dem
  [Designsystem](./design-system.md).
- Jede Paketversion steht in `Directory.Packages.props` (zentrale Paketverwaltung); neue Abhängigkeiten benötigen eine kompatible Lizenz und einen
  Eintrag in `THIRD-PARTY-NOTICES.md`.
- Für Benutzer sichtbare Änderungen erhalten einen Eintrag in `CHANGELOG.md` unter `## [Unreleased]` ([Versionshinweise](#release-notes)).

## Versionierung {#versioning}

ContextIndex folgt [Semantic Versioning 2.0.0](https://semver.org). Eine Version beschreibt das gesamte Produkt: Jede Assembly, die Weboberfläche,
die HTTP-API, beide MCP-Transporte, die CLI (Archiv- und .NET-Tool-Pakete) und das Container-Image eines
Builds tragen dieselbe Version.

| Build | Version | Kanal | Verfahren |
|---|---|---|---|
| Vorabversion `vX.Y.Z-beta.N` / `-rc.N` (jede SemVer-Vorabversion), von der Release-Pipeline gebaut | `X.Y.Z-beta.N` | `prerelease` | Die Pipeline validiert die Version und übergibt `-p:ContextIndexReleaseVersion=X.Y.Z-beta.N`. |
| Stabiles Release `vX.Y.Z`, aus einer getesteten Beta überführt | `X.Y.Z` | `stable` | Aus demselben Commit wie die getestete Beta mit `-p:ContextIndexReleaseVersion=X.Y.Z` gebaut; abgesehen von der Version reproduzierbar. |
| Alles andere (lokale Builds, CI, `docker build` aus dem Quellcode) | `<prefix>-dev+<commit>` | `dev` | `ContextIndexVersionPrefix` in `Directory.Build.props` plus Commit. |

- Die verbindliche Quelle ist `Directory.Build.props` (`ContextIndexVersionPrefix`, die geplante Version des nächsten Releases) und,
  bei Releases, das Tag. Nur die Release-Pipeline setzt `ContextIndexReleaseVersion`; ein lokaler Build eines mit einem Tag versehenen Commits ist weiterhin ein
  Entwicklungs-Build. Entwicklungsversionen sind SemVer-Vorabversionen (`0.9.0-dev+f75f9a4244c8` wird vor `0.9.0` einsortiert), sodass sie niemals mit einem
  Release verwechselt werden können. MSBuild weist eine `ContextIndexReleaseVersion` zurück, die nicht `MAJOR.MINOR.PATCH[-PRERELEASE]` entspricht
  (`Directory.Build.targets`).
- Der Commit stammt aus der Source-Link-Unterstützung des .NET SDK (`SourceRevisionId`, aus `.git` gelesen). Builds ohne `.git` (der Build-Kontext des Containers
  schliesst es aus) übergeben `-p:SourceRevisionId=<sha>`. Es zählt nur das eigene `.git` des Repositorys: Ein Quellcode-ZIP, das innerhalb
  eines anderen Git-Repositorys entpackt wurde, wird als `X.Y.Z-dev` ohne Commit gebaut.
- Die Pipeline übergibt ausserdem `ContextIndexBuildTimestamp` (den Commit-Zeitpunkt, damit erneute Builds reproduzierbar sind) und `ContextIndexRepository`
  (`owner/name`, von der optionalen Update-Prüfung verwendet). Entwicklungs-Builds zeigen den Dateizeitstempel der Assembly, gekennzeichnet mit „(Dateizeit des Entwicklungs-Builds)“.
- `AssemblyVersion` ist `MAJOR.0.0.0` für die Produkt-Assemblys; die Assemblys der Plugin-Verträge (`ContextIndex.Plugins.Sdk`,
  `ContextIndex.Core`) verwenden stattdessen die **Plugin-API-Version** (`ContextIndexPluginApiVersion`), damit Plugins über Produkt-Releases hinweg
  gebunden bleiben. `FileVersion` ist `MAJOR.MINOR.PATCH.0`; `InformationalVersion` ist die vollständige SemVer-Version mit dem Commit.

Zur Laufzeit stellt `ContextIndex.Core.Versioning.ProductInfo.Current` Version, Kanal, Commit, Build-Zeitpunkt und Repository bereit:

| Oberfläche | Zeigt |
|---|---|
| `contextindex --version` | Nur die Version (für Skripte geeignet). |
| `contextindex version` | Version, Kanal, Commit, Build-Zeitpunkt, Laufzeit und RID, Plugin-API-Version ([`info` und `version`](../cli/info.md)). |
| `contextindex info` | JSON mit `version`, `channel`, `commit` und den Installationsdaten. |
| `GET /api/v1/health` | `version` |
| MCP `initialize` (stdio und HTTP) | `serverInfo.version` |
| Weboberfläche | *Administration → Updates*, *Diagnose*, die Instanzkarte in der Seitenleiste |
| Container-Image | OCI-Labels `org.opencontainers.image.version` und `.revision` |

Die Tests in `tests/ContextIndex.UnitTests/Versioning`, `tests/ContextIndex.IntegrationTests/Versioning` und die MCP-Protokolltests prüfen,
dass alle diese Angaben übereinstimmen.

### Versionsplan {#version-plan}

| Schritt | Tag | Version | `ContextIndexVersionPrefix` |
|---|---|---|---|
| Jetzt (Entwicklungs-Builds) | – | `0.9.0-dev+<commit>` | `0.9.0` |
| Erstes öffentliches Release (Beta) | `v0.9.0-beta.1` | `0.9.0-beta.1` (Kanal `prerelease`) | bleibt `0.9.0` |
| Weitere Betas und Release Candidates | `v0.9.0-beta.2`, `v0.9.0-rc.1` | `0.9.0-beta.2`, `0.9.0-rc.1` | bleibt `0.9.0` |
| Stabile Version 0.9 | `v0.9.0`, aus der bewährten Beta oder dem RC überführt | `0.9.0` (Kanal `stable`) | wird anschliessend erhöht (`0.9.1`, `0.10.0` oder `1.0.0`) |
| Erste stabile Hauptversion | `v1.0.0`, aus `v1.0.0-rc.N` überführt | `1.0.0` | `1.0.0` vor den zugehörigen Vorabversionen |

- Das Tag bestimmt die Release-Version; das Präfix benennt nur Entwicklungs-Builds. Halte das Präfix gleich dem `MAJOR.MINOR.PATCH` des
  nächsten Tags und erhöhe es, sobald diese Version veröffentlicht ist.
- Vorabversionen erhalten nur das Image-Tag `X.Y.Z-PRE`; die Tags `X.Y` und `latest` werden nur bei einem stabilen Release weitergesetzt.
- Solange die Hauptversion `0` ist, befindet sich das Produkt in einer öffentlichen Beta: Inkompatible Änderungen sind weiterhin in einem MINOR-Release möglich und werden
  im Changelog aufgeführt. `0.9.x` → `1.0.0` gilt für die Update-Prüfung als Hauptversionsupgrade. Die Plugin-API-Version (`1`) hat eigene Regeln
 .

### Release-Nummerierung {#release-numbering}

- **MAJOR**: inkompatible Änderungen an der HTTP-API, den MCP-Tools, der Konfiguration oder der Plugin-API; Änderungen, die eine manuelle
  Migration erfordern.
- **MINOR**: neue Funktionen; neue Schemamigrationen sind erlaubt.
- **PATCH**: nur Korrekturen; eine Migration nur dann, wenn sie Daten- oder Schemaprobleme behebt.
- **Vorabversionen** (`-alpha.N`, `-beta.N`, `-rc.N`) werden im Vorabversionskanal veröffentlicht; die Update-Prüfung bietet sie nur
  Installationen an, die diesen Kanal gewählt haben.
- **Downgrades** werden nicht unterstützt, sobald eine neuere Version ein Schema geändert hat ([Datenbankmigrationen](./database-migrations.md#policy)).

## Releases {#releases}

Releases sind **Tags auf `main`** (oder auf einem Hotfix-Branch `release/X.Y`), niemals Zusammenführungen eines Release-Branches, und werden ausschliesslich von der
**Release pipeline** (`.github/workflows/release.yml`) in drei Phasen mit Freigabeschaltflächen erstellt. Eine Version wird zuerst als **Beta**
`vX.Y.Z-beta.N` veröffentlicht; wenn sie sich bewährt hat, wird sie zur stabilen Version `vX.Y.Z` **hochgestuft**, aus **demselben Commit** mit der stabilen
Versionsnummer gebaut und erneut getestet. Ein stabiles Release enthält daher niemals eine Änderung, die nicht zuerst als Beta ausgeliefert und getestet wurde.

Bis die [einmalige Einrichtung](#one-time-setup) das Veröffentlichen aktiviert, ist jeder Lauf der Pipeline ein Probelauf.

```mermaid
flowchart LR
    start(["Run workflow<br/>action: prerelease<br/>version 0.9.0-beta.2"])
    subgraph test ["Stage test (automatic)"]
        direction TB
        plan["plan: version, commit, branch,<br/>CHANGELOG section"]
        build["CI on the commit, archives (4 RIDs),<br/>CLI tool packages, SBOMs,<br/>SHA256SUMS.txt + keyless signature,<br/>image: build, check, Trivy"]
        plan --> build
    end
    subgraph pre ["Stage prerelease (approval)"]
        prerel["tag v0.9.0-beta.2, image :0.9.0-beta.2,<br/>attestations, image signature, GitHub prerelease"]
    end
    start --> test -->|Approve| pre
    promote(["Run workflow<br/>action: promote<br/>version v0.9.0-beta.2"])
    subgraph test2 ["Stage test (automatic)"]
        direction TB
        verify["plan (CHANGELOG 0.9.0 required),<br/>verify the published beta"]
        rebuild["the beta's commit rebuilt as 0.9.0:<br/>CI, archives, CLI tool, SBOMs, image"]
        verify --> rebuild
    end
    subgraph rel ["Stage release (approval)"]
        stable["tag v0.9.0 on the SAME commit,<br/>image :0.9.0 (+ :0.9 :latest when newest),<br/>attestations, image signature, stable release"]
    end
    pre -.->|beta has proven itself| promote --> test2 -->|Approve| rel
```

| Phase | Umgebung | Start | Berechtigungen |
|---|---|---|---|
| test | `test` (keine Prüfer) | automatisch | `contents: read` (Verifizierung zusätzlich `packages: read`, `attestations: read`; der Signierungsjob für `SHA256SUMS.txt` zusätzlich `id-token: write`) |
| prerelease | `prerelease` (erforderliche Prüfer) | nach **Freigeben** | `contents`, `packages`, `id-token`, `attestations: write` |
| release | `release` (erforderliche Prüfer) | nach **Freigeben** in einem separaten *promote*-Lauf | dieselben |

Die Veröffentlichung erfolgt nur, wenn **alle** folgenden Bedingungen erfüllt sind; andernfalls endet der Lauf nach der Testphase und ist ein **Probelauf**: *Dry run* ist nicht
aktiviert, die Repository-Variable `RELEASE_PUBLISHING_ENABLED` ist `true`, und ein erforderlicher Prüfer gibt die Bereitstellung frei.

Ein Lauf wird mit **Run workflow** im Tab Actions gestartet (immer für Betas und Hochstufungen) oder durch das Pushen eines Prerelease-Tags `vX.Y.Z-PRE`
(der Tag wird wiederverwendet, nicht erstellt). Stabile Tags starten den Workflow niemals; sie werden ausschliesslich durch eine Hochstufung erstellt.

### Die Dokumentationsversion erstellen {#documentation-version}

Die Dokumentation gibt es einmal pro Minor-Release (`0.9` für 0.9.0-beta.2, 0.9.0 und 0.9.1) und als *Nächste Version* für `main` ([Versionen](./documentation.md#versions)). Erstelle oder aktualisiere die Version eines Releases **im Pull Request, der seine Versionshinweise hinzufügt**: im ersten Schritt von [Eine Beta veröffentlichen](#publishing-a-beta) und von [Eine Beta zur stabilen Version hochstufen](#promoting-a-beta-to-stable) sowie bei der Korrektur eines [Hotfixes](#hotfixes). So trägt der Commit, den die Pipeline baut, seine eigene Dokumentation. Führe den Befehl auf dem Commit aus, der veröffentlicht wird (bei einem Hotfix auf seinem Branch `release/X.Y`, nicht auf `main`):

```bash
cd docs-site
npm ci
npm run docs-version -- cut 0.9.0-beta.2   # creates the version 0.9 or updates it
npm run docs-version -- check
```

Committe `versions.json`, `versioned_docs/`, `versioned_sidebars/`, `versioned_screenshots/` und die Ordner `version-0.9` unter `i18n/`. Committe auch `docs-images.config.json`: Der Befehl trägt dort das Tag des Bilder-Repositorys ein, das die Version zeigt (das der *Nächsten Version* oder `--images-tag <tag>`). Dieses Tag muss vorhanden sein, bevor die Website gebaut wird, und wird nie verschoben, damit die Bilder für diese Version verfügbar bleiben. Das Hilfe-Symbol eines Release-Builds öffnet `docs/0.9/…`, das eines Entwicklungs-Builds `docs/next/…`.

### Eine Beta veröffentlichen {#publishing-a-beta}

1. **Versionshinweise.** Verschiebe in einem Pull Request nach `main` die Einträge unter `## [Unreleased]` in `CHANGELOG.md` nach
   `## [0.9.0-beta.2] - YYYY-MM-DD`, mit `### Highlights` zuerst; weise auf Migrationen und manuelle Upgrade-Schritte hin. Führe den Pull Request zusammen.
2. **Pipeline starten**: *Actions → Release pipeline → Run workflow* mit *Use workflow from* `main` (oder `release/X.Y` für einen Hotfix),
   *action* `prerelease`, *version* `0.9.0-beta.2`, *commit* leer (der aktuelle Stand des Branches) oder ein älterer Commit dieses Branches, *Dry run*
   deaktiviert. Der Lauf wird als „Prerelease 0.9.0-beta.2“ aufgeführt.
3. **Die Phase test läuft automatisch**: der Plan; die gesamte CI für diesen Commit; die eigenständig ausführbaren Archive aller vier Plattformen, für Server und Client-Agent (jedes muss
   die Version ausgeben);; die .NET-Tool-Pakete der CLI (Job *Test · CLI .NET tool packages*: gepackt, durch
   `scripts/release/check-cli-tool-packages.py` geprüft, ausschliesslich aus diesen Paketen installiert und ausgeführt); SPDX-SBOMs; das Container-Image (gebaut, auf Version und Nicht-Root-Benutzer geprüft, von
   Trivy gescannt; behebbare Befunde mit Schweregrad High oder Critical führen zum Fehlschlag). Anschliessend wird `SHA256SUMS.txt` für jedes Artefakt geschrieben und darauf geprüft, dass die Datei exakt das
   vollständige Release auflistet (`scripts/release/check-checksums.py`), mit cosign schlüssellos signiert (`SHA256SUMS.txt.sigstore.json`) und die
   Signatur sofort verifiziert ([Prüfsummen und Signaturen](#checksums-and-signatures)). Die Dateien, die Prüfsummendatei und ihre Signatur
   werden als Laufartefakte hochgeladen; genau diese Dateien werden später veröffentlicht. Nichts anderes verlässt den Lauf (die Signatur wird im
   öffentlichen Transparenzprotokoll von Sigstore erfasst).
4. **Überprüfen**: Prüfe die Zusammenfassung des Laufs (den Release-Plan und die genauen Versionshinweise), die Jobs, die Trivy-Tabelle und die Artefakte.
5. **Freigeben**: *Review deployments* → **prerelease** aktivieren → **Approve and deploy**. *Reject* beendet den Lauf; nichts wird veröffentlicht.
6. **Die Phase prerelease** prüft die Artefakte erneut gegen die signierte `SHA256SUMS.txt` der Testphase und verifiziert deren Signatur,
   attestiert die Build-Provenienz jedes Artefakts, erstellt den annotierten Tag auf dem getesteten Commit (oder verwendet einen gepushten Tag wieder), pusht das
   Multi-Arch-Image `ghcr.io/<owner>/contextindex:0.9.0-beta.2` (niemals `latest`, niemals `0.9`) aus dem Build-Cache der Testphase, prüft,
   dass es die Version ausgibt und als Nicht-Root-Benutzer läuft, attestiert es, signiert es anhand des Digests (cosign, schlüssellos), verifiziert diese Signatur und
   veröffentlicht das GitHub-Prerelease: Es wird als Entwurf erstellt, seine angehängten Artefakte werden erneut heruntergeladen und gegen `SHA256SUMS.txt` geprüft,
   und es wird nur bei Übereinstimmung veröffentlicht, mit den Versionshinweisen (Highlights zuerst) und den Verifizierungsbefehlen.

Das Präfix in `Directory.Build.props` bleibt bestehen (`0.9.0` deckt jedes `v0.9.0-*` und `v0.9.0` ab; der Plan warnt, wenn es nicht übereinstimmt).

### Eine Beta zur stabilen Version hochstufen {#promoting-a-beta-to-stable}

1. **Versionshinweise für das stabile Release (erforderlich).** Füge in einem Pull Request in den Branch `## [0.9.0] - YYYY-MM-DD` hinzu, mit den Highlights zuerst; der Abschnitt darf
   die Betas zusammenfassen. Ohne diesen Abschnitt schlägt der Plan fehl.
2. **Hochstufung starten**: *Run workflow* von `main` (oder dem Branch `release/X.Y` der Beta), *action* `promote`, *version*
   `v0.9.0-beta.2` (der Beta-Tag).
3. **Die Phase test verifiziert die Beta, baut sie dann neu und testet sie erneut.** Die Beta existiert und ist ein veröffentlichtes Prerelease, ihr Commit liegt auf dem Branch,
   `v0.9.0` existiert noch nicht (oder zeigt nach einem fehlgeschlagenen Lauf auf denselben Commit), der Abschnitt `## [0.9.0]` existiert, die Artefakte der Beta sind
   vollständig und stimmen mit ihrer `SHA256SUMS.txt` überein, deren Sigstore-Signatur von dieser Pipeline stammt, jedes Artefakt hat eine gültige Attestierung der Build-Provenienz
   dieses Repositorys, und der im Beta-Release erfasste Image-Digest ist von dieser Pipeline signiert und hat ebenfalls seine
   Attestierung. Anschliessend wird der Commit der Beta erneut als `0.9.0` gebaut und genau wie eine Beta getestet, einschliesslich einer neuen signierten
   `SHA256SUMS.txt`.
4. **Freigeben**: Gib die Bereitstellung in **release** frei.
5. **Die Phase release** setzt den Tag `v0.9.0` auf **denselben Commit**, veröffentlicht genau die in diesem Lauf gebauten Dateien (mit der `SHA256SUMS.txt` und
   der Signatur der Testphase dieses Laufs, erneut geprüft), pusht das Image als `0.9.0` (zusätzlich `0.9`, wenn es die neueste Version von `0.9.x` ist, und
   `latest`, wenn es die neueste stabile Version ist), prüft, attestiert, signiert und verifiziert es und veröffentlicht das stabile Release (zuerst als Entwurf,
   mit geprüften angehängten Artefakten). Es wird nur dann zum *Latest release* des Repositorys, wenn es die neueste stabile Version ist.
6. **Anschliessend** erhöhe `ContextIndexVersionPrefix` auf die nächste geplante Version (in einem Pull Request).

Jedes Programm eines hochgestuften Releases gibt die stabile Version aus (`--version`, die Benutzeroberfläche, `/api/v1/health`, MCP `serverInfo.version`, das
Image-Label, die Archivnamen `contextindex-0.9.0-<rid>.*`). Die Versionshinweise in der App stammen aus der `CHANGELOG.md` dieses Commits; das
GitHub-Release zeigt den neuen Abschnitt `## [0.9.0]` und nennt die Beta, deren Commit gebaut wurde.

### Hotfixes aus einem Release-Branch {#hotfixes}

1. Erstelle `release/0.9` einmalig aus dem stabilen Tag `v0.9.0` (Branch-Namen `release/X.Y`; die Pipeline akzeptiert daraus nur Versionen `X.Y.*`).
2. Behebe den Fehler per Pull Request nach `release/0.9`, einschliesslich `ContextIndexVersionPrefix` `0.9.1` und eines Abschnitts `## [0.9.1-beta.1] - YYYY-MM-DD`.
   Übertrage die Korrektur mit einem zweiten Pull Request nach `main`.
3. Beta: *Run workflow* von `release/0.9`, `prerelease`, `0.9.1-beta.1`; freigeben.
4. Stabil: *Run workflow* von `release/0.9`, `promote`, `v0.9.1-beta.1`; freigeben. `0.9` wechselt auf `0.9.1`; `latest` nur, wenn `0.9.1`
   insgesamt die neueste stabile Version ist.

Die Pipeline erfordert immer die Beta, auch für Hotfixes. Ein Branch `release/X.Y` behält den Workflow und die Release-Skripte bei, mit denen er
erstellt wurde.

### Von der Pipeline durchgesetzte Regeln {#rules-the-pipeline-enforces}

| Regel | Wo |
|---|---|
| Die Version entspricht SemVer `MAJOR.MINOR.PATCH[-PRERELEASE]`, ohne Build-Metadaten | `scripts/release/validate-tag.sh` |
| Ein *prerelease*-Lauf akzeptiert nur eine Prerelease-Version; stabile Versionen entstehen ausschliesslich durch *promote* | `scripts/release/plan.sh` |
| Releases stammen von `main` oder `release/X.Y` mit passendem `X.Y`, und der Commit liegt auf diesem Branch | `plan.sh`, die Bereitstellungsregeln der Umgebungen |
| Ein bestehender Tag wird niemals verschoben; ein erneuter Lauf setzt mit dem Commit des Tags fort | `plan.sh`, `create-tag.sh` |
| Kein Prerelease einer bereits veröffentlichten Version | `plan.sh` |
| Der hochgestufte Commit ist der Commit der Beta | `plan.sh` |
| Ein Prerelease benötigt seinen Abschnitt `## [X.Y.Z-PRE]` in der `CHANGELOG.md` des Commits; eine Hochstufung benötigt einen Abschnitt `## [X.Y.Z]` am aktuellen Stand des Branches | `plan.sh` |
| `latest`, `X.Y` und *Latest release* wechseln nur für die neueste Version (nach Versionsreihenfolge) | `plan.sh`, `github-release.sh` |
| Der Changelog-Abschnitt ist nicht leer und beginnt mit `### Highlights`, wenn er Highlights enthält | `scripts/release/changelog-notes.sh` |
| Ein veröffentlichtes GitHub-Release wird niemals geändert; ein Entwurf eines fehlgeschlagenen Laufs wird ersetzt | `scripts/release/github-release.sh` |
| Nur eine veröffentlichte Beta, deren Artefakte und Image die Prüfsummen, Signaturen und Build-Provenienz dieses Repositorys aufweisen, wird hochgestuft | *Test · verify the beta* |
| `SHA256SUMS.txt` führt jedes Artefakt mit seinem SHA-256 auf, ohne fehlende oder zusätzliche Einträge, und das Release ist vollständig (4 Archive, 4 Client-Agent-Archive, SDK-Paket, CLI-Tool-Pakete, jeweils eine SBOM) | `scripts/release/check-checksums.py`: Testphase, erneut im Veröffentlichungsjob, für die angehängten Artefakte des Entwurfs vor der Veröffentlichung (`github-release.sh`) und für die Beta vor einer Hochstufung |
| `SHA256SUMS.txt` und das Image (anhand des Digests) werden im selben Lauf schlüssellos signiert und mit der Identität verifiziert, die Benutzer prüfen; eine fehlerhafte Signatur lässt den Lauf fehlschlagen, bevor etwas veröffentlicht wird | `scripts/release/sigstore.sh`, *Test · SHA256SUMS.txt and its keyless signature*, die Veröffentlichungsjobs |
| Jedes gebaute Programm, Paket und Image gibt die Release-Version aus | `build-artifact.sh`, die SDK- und Image-Jobs |
| Pro Tag jeweils nur eine Veröffentlichung gleichzeitig | `concurrency` von Workflow und Job |

`scripts/release/self-test.sh` (von der CI ausgeführt) testet diese Skripte mit einem temporären Git-Repository und einer Attrappe von `gh`: auch die Prüfsummenprüfung
(ein vollständiger Release-Ordner besteht; ein geändertes, zusätzliches oder fehlendes Artefakt, ein fehlendes oder ungültiges Signatur-Bundle, ein unvollständiges Release
und jede fehlerhaft formatierte `SHA256SUMS.txt` schlagen fehl), die Signierungsidentität (akzeptierte und abgelehnte Workflow-Refs) und dass ein Entwurf, dessen angehängte
Artefakte von den signierten abweichen, niemals veröffentlicht wird.

| In einem Probelauf | |
|---|---|
| **wird ausgeführt** | jeder Build und Test der Testphase; `SHA256SUMS.txt` und die Vollständigkeitsprüfung; die schlüssellose Signatur von `SHA256SUMS.txt` und ihre Verifizierung (auch, dass eine geänderte Datei fehlschlägt). Die Prüfsummendatei und ihr Bundle sind Laufartefakte (`integrity`); die Signatur wird mit Repository, Workflow und Ref im öffentlichen Transparenzprotokoll von Sigstore erfasst, was beabsichtigt ist. |
| **wird übersprungen** (diese Schritte veröffentlichen) | Attestierungen der Build-Provenienz, das Pushen des Images, die Image-Signatur und ihre Verifizierung, der Tag, das GitHub-Release und die Prüfung seiner angehängten Artefakte |

### Probeläufe {#dry-runs}

Auf GitHub: *Run workflow* mit aktiviertem **Dry run** führt die gesamte Testphase aus und stoppt; solange `RELEASE_PUBLISHING_ENABLED` nicht `true` ist, ist jeder
Lauf ein Probelauf. Lokal verlässt nichts den Rechner:

```bash
scripts/release/validate-tag.sh v0.9.0-beta.2
scripts/release/plan.sh prerelease 0.9.0-beta.2 main          # needs origin/main; RELEASE_REMOTE= uses local branches
scripts/release/plan.sh promote v0.9.0-beta.2 main            # needs the beta tag and a [0.9.0] section on main
scripts/release/changelog-notes.sh Unreleased                 # or a version
scripts/release/build-artifact.sh 1.2.3-local.1 <rid> dist    # any valid version
scripts/release/checksums.sh dist                             # writes SHA256SUMS.txt
python3 scripts/release/check-checksums.py dist [--version 1.2.3-local.1]   # listed, matching, nothing extra (and complete)
scripts/release/sigstore.sh identity <owner>/<repo>           # the certificate identity the signatures are verified with
scripts/release/self-test.sh
python3 scripts/ci/check-workflows.py
docker buildx build -f docker/Dockerfile --platform linux/amd64 --build-arg CONTEXTINDEX_RELEASE_VERSION=1.2.3-local.1 -t contextindex:local .
```

Beim Bauen einer Testversion wird diese in die gemeinsam genutzten Ordner `bin` und `obj` geschrieben; führe anschliessend einen normalen `dotnet build` aus.

### Versionshinweise {#release-notes}

`CHANGELOG.md` folgt [Keep a Changelog](https://keepachangelog.com/en/1.1.0/): eine Überschrift `## [X.Y.Z(-PRE)] - YYYY-MM-DD` pro Version
(`## [Unreleased]` für laufende Arbeiten) mit Abschnitten `### Added`, `### Changed`, `### Deprecated`, `### Removed`, `### Fixed` und
`### Security` aus `-`-Listeneinträgen, geschrieben für Entwickler und Administratoren. Ein nicht leerer Abschnitt `### Security` kennzeichnet das
Release bei der Update-Prüfung als Sicherheitsrelease: Die Update-Benachrichtigung für Administratoren wird zu einer Warnung
([Updates](../administration/updates#security-releases)). Verwende ihn nur für tatsächliche Sicherheitskorrekturen, damit die Warnung ihre Bedeutung behält.

Jede Version darf einen Abschnitt **`### Highlights`** direkt unter der Versionsüberschrift haben (die Pipeline lehnt ihn an anderer Stelle ab):

- 3 bis 10 Stichpunkte in einfacher Sprache für die Personen, die ContextIndex nutzen: was sie jetzt tun können, was besser geworden ist. Keine Klassennamen, Einstellungsschlüssel,
  Endpunkte oder Migrationen; jeweils ein oder zwei Sätze.
- Nur Änderungen, die für Benutzer sichtbar sind. Nur Inline-Markdown (fett, kursiv, Code, http(s)-Links); kein HTML, keine Bilder.
- Ergänze während der Arbeit laufend die Highlights unter `[Unreleased]`; beim Erstellen eines Releases werden sie mit der Version verschoben.

Die Hinweise erscheinen im GitHub-Release (`changelog-notes.sh` und `release-body.sh`, das den Image-Tag und -Digest sowie die
Verifizierungsbefehle anhängt), in der App (*Versionshinweise*, `/release-notes`, aus der in `ContextIndex.Web` eingebetteten `CHANGELOG.md`, damit es
offline funktioniert; [Versionshinweise](../user-guide/release-notes.mdx)) und unter *Administration → Updates* für neuere Releases. Der Parser
(`ContextIndex.Core.Versioning.ChangelogParser`) ist tolerant; `ChangelogParserTests` prüft, dass die `CHANGELOG.md` des Repositorys
ohne Warnungen eingelesen wird und dass `[0.9.0-beta.1]` mit 3 bis 10 Highlights beginnt.

Prüfe für die erste Beta die Versionshinweise zu `0.9.0-beta.1` und starte den Prerelease-Workflow für den geprüften Commit auf `main` mit aktivierter Option **Dry run**. Wenn alle Prüfungen erfolgreich sind, starte ihn für denselben Commit mit aktivierter Veröffentlichung und gib die geschützte Phase frei. Der Workflow erstellt das Tag `v0.9.0-beta.1`. Prüfe die heruntergeladenen Dateien anhand der Prüfsummen, der Signatur und des Herkunftsnachweises. Starte den entpackten Webhost und das veröffentlichte Image über seinen Digest. Aktiviere `REQUIRE_BUILD_ATTESTATION=true` in der Produktion erst, wenn die Administratordiagnose für beide `official` meldet.

### Release-Artefakte {#release-artifacts}

| Artefakt | Inhalt |
|---|---|
| `contextindex-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | `web/` (Webhost), `cli/` (CLI und stdio MCP), `LICENSE.md`, `THIRD-PARTY-NOTICES.md`, `README.md`, `CHANGELOG.md`, `VERSION`. Eigenständig ausführbar (keine .NET-Installation erforderlich), keine Einzeldatei. |
| `contextindex-agent-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | Der [Client-Agent](../installation/client-agent): `contextindex-agent` (`.exe` unter Windows), eine eigenständig ausführbare, getrimmte Einzeldatei, mit `README.md`, `LICENSE.md`, `THIRD-PARTY-NOTICES.md` und `VERSION` (`scripts/release/build-agent-artifact.sh`, gebaut vom Archiv-Job, der die ausgegebene Version prüft). `/account/agent` verlinkt auf diese Namen. |
| `contextindex-agent-<version>-osx-arm64.pkg`, `contextindex-agent-<version>-<rid>.deb` / `.rpm` (linux-x64, linux-arm64) | Die Installationspakete des Client-Agents ([Client-Agent-Pakete für macOS und Linux](../installation/client-agent-macos-linux)), gebaut vom Installer-Job aus dem Agent-Archiv ihrer Plattform (`scripts/release/package-agent-pkg.sh`, `package-agent-deb.sh`, `package-agent-rpm.sh`) und getestet von `installer-agent-pkg.yml`, `installer-agent-deb.yml` und `installer-agent-rpm.yml`. |
| `ContextIndex.Cli.<version>.nupkg` + `ContextIndex.Cli.<rid>.<version>.nupkg` | Die CLI als .NET-Tool (Befehl `contextindex`): ein Verweispaket plus ein frameworkabhängiges Paket pro RID (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) mit ausschliesslich den nativen Bibliotheken dieser Plattform (jeweils etwa 32 MB; ein plattformneutrales Paket würde die nativen Bibliotheken aller Plattformen enthalten, etwa 230 MB). Kein apphost: Die CLI läuft mit `dotnet contextindex.dll`. Installation mit `dotnet tool install -g ContextIndex.Cli --version <version> --source <folder>` ([CLI-Referenz](../cli/index.md#net-tool)); nicht auf nuget.org. |
| `*.spdx.json` | SPDX-2.3-SBOM jedes Archivs und Pakets. |
| `SHA256SUMS.txt` | SHA-256 jedes Artefakts (`sha256sum`-Format, sortiert); `scripts/release/check-checksums.py` prüft, dass genau die angehängten Dateien aufgeführt sind. |
| `SHA256SUMS.txt.sigstore.json` | Die schlüssellose Sigstore-Signatur von `SHA256SUMS.txt` (cosign-Bundle: Signatur, Zertifikat, Eintrag im Transparenzprotokoll). |
| `ghcr.io/<owner>/contextindex:<version>` | linux/amd64 und linux/arm64; BuildKit-SBOM und -Provenienz, GitHub-Provenienzattestierung, cosign-Signatur anhand des Digests. |



Die Benutzeranleitung mit Befehlen für Windows, macOS und Linux, SmartScreen und Gatekeeper, dem .NET-Tool und Docker ist
[Download verifizieren](../installation/verify-download); jede Release-Beschreibung wiederholt die Befehle mit dem Image-Digest. Für Maintainer:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify contextindex-1.2.3-linux-x64.tar.gz --repo <owner>/<repo>
gh attestation verify oci://ghcr.io/<owner>/contextindex:1.2.3 --repo <owner>/<repo>
cosign verify ghcr.io/<owner>/contextindex@sha256:<digest> \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

Die `osx-arm64`-Binärdateien sind ad hoc signiert, nicht notarisiert; Windows-Binärdateien sind nicht mit Authenticode signiert. Beides sind dokumentierte
Einschränkungen (keine kostenpflichtige Codesignierung; stattdessen Prüfsummen und schlüssellose Signaturen).

### Prüfsummen und Signaturen {#checksums-and-signatures}

- **Eine Prüfsummendatei, eine Signatur.** Die Testphase schreibt `SHA256SUMS.txt` (`scripts/release/checksums.sh`) für alle Artefakte: die vier
  Archive, die vier Client-Agent-Archive, die CLI-Tool-Pakete und ihre SBOMs. `scripts/release/check-checksums.py --version <version>`
  erfordert genau diese Zusammenstellung: jede Datei mit passendem SHA-256 aufgeführt, keine Datei ohne Zeile, keine Zeile ohne Datei, nichts, was
  nicht zum Release gehört. cosign signiert die Prüfsummendatei (`cosign sign-blob --yes --bundle SHA256SUMS.txt.sigstore.json`); eine Signatur
  deckt jede aufgeführte Datei ab.
- **Schlüssellos.** cosign erhält von Sigstores Fulcio ein kurzlebiges Zertifikat für das GitHub-OIDC-Token des Jobs; es gibt keinen Schlüssel, der gespeichert,
  rotiert oder offengelegt werden könnte, und die Signatur wird im öffentlichen Rekor-Protokoll erfasst. Das Zertifikat nennt den Workflow mit dem Ref, von dem aus der Lauf
  gestartet wurde. Releases werden von `main`, einem Branch `release/X.Y` (*Run workflow*) oder einem gepushten Prerelease-Tag gestartet, daher entspricht die von Benutzern geprüfte Identität
  dem regulären Ausdruck von `scripts/release/sigstore.sh identity` (für dieses Repository:
  `^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$`)
  mit dem Aussteller `https://token.actions.githubusercontent.com`. Eine auf `refs/tags/v…` beschränkte Identität würde jedes Release ablehnen,
  das mit *Run workflow* gestartet wird, da dieser Aufruf auf einem Branch läuft. Vor dem Signieren prüft der Job, dass seine eigene Identität (`GITHUB_WORKFLOW_REF`)
  diesem Ausdruck entspricht.
- **Im selben Lauf verifiziert.** Direkt nach dem Signieren verifiziert die Testphase das Bundle mit dieser Identität und dem Commit des Laufs
  (`--certificate-github-workflow-sha`) und prüft, dass eine geänderte `SHA256SUMS.txt` fehlschlägt. Der Veröffentlichungsjob prüft die heruntergeladenen
  Artefakte und verifiziert die Signatur erneut, bevor er etwas attestiert oder mit einem Tag versieht, signiert das gepushte Image anhand des Digests (`cosign sign --yes
  <image>@sha256:<digest>`, niemals anhand eines Tags) und verifiziert es mit `cosign verify`, und `scripts/release/github-release.sh` veröffentlicht den Entwurf
  nur, wenn seine angehängten Artefakte Byte für Byte mit der signierten Prüfsummendatei übereinstimmen. Jeder Fehler stoppt den Lauf; nichts wird veröffentlicht.
- **Tools.** `sigstore/cosign-installer` (auf einen Commit-SHA festgelegt, installiert cosign 3.x und prüft dessen Prüfsumme);
  `actions/attest-build-provenance` für die GitHub-Attestierungen (nur Veröffentlichungsjobs).

### GPU-Embeddings in den Release-Archiven {#gpu-embeddings-in-the-release-archives}

Was jedes Archiv enthält (Entscheidung des Inhabers: GPU-Embeddings überall dort, wo sie ohne zusätzliche Installationen funktionieren):

| Archiv | ONNX Runtime | GPU-Embeddings |
|---|---|---|
| `win-x64` (und `win-arm64`, wenn erstellt) | DirectML-Build, 1.24.4 (`-p:ContextIndexDirectML=true`, auch der Standard jedes Builds unter Windows) | DirectML auf jeder DirectX 12-GPU. Windows 11 bringt eine ausreichend aktuelle `DirectML.dll` mit; unter Windows 10 (und älteren Windows 11-Versionen) lässt sich Microsofts Redistributable über den Tab Hardware installieren. |
| `osx-arm64` | CPU-Paket, 1.32 (enthält den CoreML-Ausführungsanbieter) | CoreML (*Apple-GPU / Neural Engine*), nur wenn ein Administrator es auswählt; **noch nicht auf echter Hardware überprüft**, bei jedem Fehler wird auf die CPU zurückgegriffen. |
| `linux-x64`, das Container-Image für `linux/amd64` | Der Kern und seine Provider-Bridge-Bibliothek (`libonnxruntime.so`, `libonnxruntime_providers_shared.so`) des CUDA-fähigen Builds, 1.32.0 (`Microsoft.ML.OnnxRuntime.Gpu.Linux`, `-p:ContextIndexOnnxGpuCore=true`, der Standard unter Linux x64); der CUDA- und der TensorRT-Provider dieses Pakets und jede CUDA-Bibliothek werden nicht ausgeliefert | CUDA über das NVIDIA-Beschleunigungs-Plugin, das den CUDA-Provider und die CUDA-Laufzeit auf Wunsch eines Administrators herunterlädt und den Provider mit diesem Kern paart. Ohne das Plugin oder ohne NVIDIA-GPU laufen dieselben Dateien auf der CPU (der Kern hängt von keiner CUDA-Bibliothek ab). |
| `linux-arm64`, das Container-Image für `linux/arm64` | CPU-Paket, 1.32 (für arm64 gibt es kein GPU-Kern-Paket) | Keine: Für Linux arm64 gibt es keinen CUDA-Build der ONNX Runtime, mit dem sich ein Plugin paaren liesse. |
| CLI-.NET-Toolpakete | CPU-Paket, 1.32 | Keine (RID-unabhängige Pakete). |

**Warum der Kern vom CUDA-fähigen Build sein muss.** Ein Execution Provider eines Herstellers, etwa der CUDA-Provider des NVIDIA-Plugins, ist eine *Provider-Bridge*-Bibliothek: Die Bibliothek ruft über eine Tabelle in den Kern der ONNX Runtime des Hosts zurück, die nur ein Kern derselben Build-Konfiguration genauso anlegt. Der 1.32.0-Kern des CPU-Pakets und der 1.32.0-Kern von `Microsoft.ML.OnnxRuntime.Gpu.Linux` haben dieselbe Version, aber nicht denselben Build (der zweite exportiert zusätzlich `OrtSessionOptionsAppendExecutionProvider_CUDA` und `OrtSessionOptionsAppendExecutionProvider_Tensorrt`, und seine `libonnxruntime_providers_shared.so` hat einen anderen Inhalt). Mit dem Kern des CPU-Pakets beendete sich der Server in der ersten CUDA-Sitzung mit einem Speicherzugriffsfehler (SIGSEGV; reproduziert auf einer Maschine mit zwei Tesla-T4-GPUs, 2026-12-02); mit dem anderen Paar bettet derselbe Lauf auf der GPU ein. Das Paar ist 3,2 MB grösser als das des CPU-Pakets, hat dieselben Abhängigkeiten (nur die C- und C++-Laufzeitbibliotheken, keine CUDA-Bibliothek: `readelf -d`), startet auf einer Maschine ohne NVIDIA-GPU und führt CPU-Sitzungen wie der CPU-Build aus (`OnnxRuntimeCoreTests` und der Release-Selbsttest prüfen das).

`scripts/release/onnx-flavor.sh <rid>` entscheidet (`directml` für `win-*`, `gpu-core` für `linux-x64`, sonst `cpu`); `build-artifact.sh` übergibt `-p:ContextIndexDirectML=true|false` und `-p:ContextIndexOnnxGpuCore=true|false` (immer ausdrücklich: Die eigenen Standardwerte des Builds richten sich nach der Build-Maschine, nicht nach dem Runtime Identifier des Archivs, und eine Wiederherstellung sieht den Runtime Identifier nicht) und führt danach `scripts/release/check-onnx-runtime.sh` aus. Dieses Skript lässt den Build fehlschlagen, wenn `web/` oder `cli/` den anderen Build der nativen Bibliothek enthält, wenn eine `DirectML*.dll` Teil des Archivs ist, wenn ein Linux-Archiv einen CUDA- oder TensorRT-Provider oder eine CUDA-Bibliothek ausliefert, wenn der Linux-x64-Kern `OrtSessionOptionsAppendExecutionProvider_CUDA` nicht exportiert (dann ist es der Kern des CPU-Pakets), von einer CUDA-Bibliothek abhängt oder seine `libonnxruntime_providers_shared.so` fehlt. Das Dockerfile führt dieselbe Prüfung auf den veröffentlichten Ordnern des Images aus. `CONTEXTINDEX_DIRECTML` in der Umgebung von `build-artifact.sh`: `auto` (Standard; wird von `release.yml` gesetzt), `true` (dasselbe) oder `false` (CPU-Build auch für `win-*`, zum Beispiel für ein lokales Entwicklerarchiv). `CONTEXTINDEX_ONNX_GPU_CORE`: `auto` (Standard), `true` (dasselbe) oder `false` (der Kern des CPU-Pakets auch für `linux-x64`, für ein Archiv, das das NVIDIA-Plugin nie erhält). `scripts/release/self-test.sh` deckt beide Skripte ab.

**Builds aus dem Quellcode folgen derselben Aufteilung** (`Directory.Build.props`): Ein Build unter Windows (`dotnet build`, `dotnet run`, `dotnet test`, Aspire, Visual Studio) und ein Build für einen `win-*`-Runtime-Identifier verwenden den DirectML-Build; ein Build unter Linux x64 und ein Build für `linux-x64` verwenden den CUDA-fähigen Kern (`ContextIndexOnnxGpuCore`, ein Entwicklungs-Build enthält also dieselben Dateien wie das Release; `-p:ContextIndexOnnxGpuCore=false` gibt ihm den Kern des CPU-Pakets; die erste Wiederherstellung lädt das 246-MB-Paket herunter, von dem nur die beiden Kerndateien kopiert werden); jeder andere Build verwendet den CPU-Build. Die CPU funktioniert auch über den DirectML-Build und über den CUDA-fähigen Kern, sodass eine Maschine ohne nutzbare GPU wie bisher auf der CPU einbettet. `-p:ContextIndexDirectML=false` schaltet einen Windows-Build auf den CPU-Build um; ein unter Windows erstellter Build für Linux oder macOS braucht es ebenfalls, und ein unter Windows erstellter Build für `linux-x64` braucht zusätzlich `-p:ContextIndexOnnxGpuCore=true` (die Bibliotheken werden ohne den Runtime Identifier wiederhergestellt; ein solcher Build bricht mit diesem Hinweis ab, statt ein Archiv ohne native ONNX Runtime zu erzeugen). Der Code lässt sich gegen beide ONNX-Runtime-Versionen kompilieren (1.24.4 und 1.32).

**`DirectML.dll` wird nie mitgeliefert.** Das Redistributable (`Microsoft.AI.DirectML`, 18.5 MB pro Architektur) steht nicht unter der MIT-Lizenz
(`THIRD-PARTY-NOTICES.md` im Repository); es wird nur mit `ExcludeAssets="all"` referenziert, damit NuGet es nicht kopiert.
ONNX Runtime lädt `DirectML.dll` beim Erstellen der ersten DirectML-Sitzung anhand des Namens. Deshalb wird die Windows-eigene Kopie verwendet, sofern nicht bereits ein Modul mit
diesem Namen geladen ist.

**DirectML-Mindestversion: 1.14.0**, gemessen mit ONNX Runtime 1.24.4 anhand der Katalogmodelle: 1.9.0 bis 1.13.1 erstellen die Sitzung, scheitern aber
bei der ersten Inferenz (`LayerNormalization`: `E_INVALIDARG`); 1.14.0, 1.14.1, 1.15.0 und die mit Windows 11 ausgelieferte 1.15.6 funktionieren. Windows 10 enthält
DirectML 1.0/1.1, Windows 11 21H2 enthält 1.4. Der Tab Hardware liest die Version der DLL, die verwendet würde, und zeigt unterhalb von
1.14.0 `directml-outdated` an: Die GPUs werden aufgelistet, lassen sich aber nicht auswählen, und das Modell läuft auf der CPU.

**Windows 10: das Redistributable, zur Laufzeit installiert** ([Benutzerhandbuch](../user-guide/models-and-embeddings#directml-on-windows-10)):

1. *Herunterladen* (`POST /api/v1/admin/embedding-hardware/directml/download`, im Audit-Protokoll als `embedding-hardware.directml-downloaded` erfasst): Das Paket
   `Microsoft.AI.DirectML` 1.15.4 (die Version, gegen die ONNX Runtime 1.24.4 erstellt wird, etwa 193 MB) stammt aus dem NuGet-Feed
   (`ContextIndex:Embeddings:DirectMlFeed`, standardmässig nuget.org; ein interner Mirror oder `off`). Sein SHA-512-Hash wird aus dem Katalogeintrag des Feeds
   gelesen (auf nuget.org muss er zusätzlich mit dem fest hinterlegten Hash übereinstimmen). Beim Schreiben des Downloads wird dessen Hash berechnet; bei einer Abweichung wird der Download gelöscht.
   Die Lizenz wird aus dem Paket gelesen und zusammen mit ihrem SHA-256-Hash zurückgegeben; das Paket wartet in `<data>/native/directml/download`.
2. *Installieren* (`POST …/directml/install` mit `licenseAccepted` und dem angezeigten `licenseSha256`; im Audit-Protokoll als
   `embedding-hardware.directml-installed` erfasst): Der Hash des Pakets wird erneut berechnet, nur `bin/<arch>-win/DirectML.dll` und die Lizenz werden
   zusammen mit einer `install.json` nach `<data>/native/directml/1.15.4` extrahiert, und die DLL wird über ihren vollständigen Pfad geladen. GPU-Embeddings funktionieren dann ohne
   Neustart, sofern nicht zuvor bereits eine andere DirectML-Version im Prozess geladen wurde.
3. *Entfernen* (`DELETE …/directml`, im Audit-Protokoll als `embedding-hardware.directml-removed` erfasst): Löscht die Installation und einen wartenden Download; eine geladene Kopie wird
   beim nächsten Start gelöscht.

Ausserhalb des Datenverzeichnisses ändert sich nichts, das Paket wird anhand des Katalogs überprüft, die Lizenz stammt aus dem überprüften Paket
und wird anhand ihres Hashs akzeptiert, und bei jedem GPU-Fehler wird weiterhin auf die CPU zurückgegriffen.

Gemessen auf einem Laptop (Ryzen AI 9 HX 370, RTX 5080 Laptop GPU, Radeon 890M; andere Programme liefen gleichzeitig):

| | CPU-Build (1.32.0) | DirectML-Build (1.24.4) |
|---|---|---|
| `onnxruntime.dll` (win-x64) | 20.6 MB | 17.3 MB (kein zusätzlicher Download unter Windows 11) |
| int8-Modell auf der CPU | 50–55 chunks/s | 46–50 chunks/s |
| fp16-Modell auf der CPU | 25–32 chunks/s | 25–26 chunks/s |
| int8-Modell auf der RTX 5080 | – | 146–160 chunks/s (auswählbar, mit einer Warnung) |
| fp16-Modell auf der RTX 5080 | – | 320–470 chunks/s |
| int8-Modell auf der Radeon 890M | – | 12–13 chunks/s (auswählbar, mit einer Warnung) |
| fp16-Modell auf der Radeon 890M | – | die GPU wird zurückgesetzt (`887A0006`); **deaktiviert**: Modelle mit halber Genauigkeit werden nie auf einer über DirectML verwendeten integrierten GPU ausgeführt |

Der verbleibende Aufwand: ONNX Runtime 1.24.4 ist die letzte DirectML-Version. Deshalb bleibt Windows dabei, während die anderen Plattformen auf neuere Versionen wechseln (CI führt
die Windows-Tests mit dem DirectML-Build aus und kompiliert dort den reinen CPU-Build); ausserdem ist CoreML ungetestet (wird als ein Gerät angeboten, nie
automatisch ausgewählt, in der Oberfläche und API mit `coreml-unverified` gekennzeichnet, greift bei jedem Fehler auf die CPU zurück).

**Den DirectML-Build lokal überprüfen** (Windows, wo er der Standard-Build ist):

```bash
dotnet build ContextIndex.sln -c Release                                          # the DirectML build on Windows; 0 warnings expected
export CONTEXTINDEX_TEST_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small"
export CONTEXTINDEX_TEST_FP16_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small-fp16"
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build      # GPU equivalence and fallback tests run on a real GPU
CONTEXTINDEX_TEST_DIRECTML_REDIST=1 dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build \
  -- --filter-class "*DirectMlRedistributableHardwareTests"                         # alone: the redistributable from the NuGet cache
CONTEXTINDEX_DIRECTML=auto scripts/release/build-artifact.sh dev win-x64 dist     # the archive as released (checks onnxruntime.dll)
dotnet build ContextIndex.sln -c Release -p:ContextIndexDirectML=false       # the CPU-only build (what Linux and macOS get), 0 warnings
```

Geprüfte Alternativen: der WebGPU-Plugin-Ausführungsanbieter (Vorschauversion; auf dem gemessenen Rechner beendete er den Prozess beim Erstellen einer Sitzung
für das fp16-Modell; ein erneuter Test lohnt sich nach Ende der Vorschauphase, er würde auch unter Linux eine GPU ohne CUDA ermöglichen), CUDA/TensorRT (mehrere hundert
MB und vom Benutzer installierte CUDA/cuDNN) und Windows ML (benötigt Windows 11 24H2 und das Windows App SDK).

### Sicherheit der Pipeline {#security-of-the-pipeline}

- **Pull Requests aus Forks erreichen nie die Veröffentlichung.** `release.yml` hat keinen `pull_request`-Trigger; `ci.yml` führt Pull Requests mit einem Token mit ausschliesslichem Lesezugriff
  und ohne Secrets aus. `scripts/ci/check-workflows.py` (CI) erzwingt dies und lehnt Actions ohne festgelegten Commit, fehlende `permissions` auf oberster Ebene,
  Schreibberechtigungen ausserhalb der geschützten Jobs von `release.yml`, selbst gehostete Runner und die Trigger `pull_request_target` / `workflow_run`
  ab, mit einer unten beschriebenen Ausnahme.
- **Die Prüfung der Mitwirkendenvereinbarung ist der einzige `pull_request_target`-Workflow.** `cla.yml` benötigt diesen Trigger, um Pull Requests aus
  Forks zu kommentieren und einen Status zu setzen, was mit dem schreibgeschützten `pull_request`-Token nicht möglich ist. Da `pull_request_target` mit dem Token des
  Basis-Repositorys läuft, erlaubt `scripts/ci/check-workflows.py` ihn nur, solange `cla.yml` keinen Code aus Pull Requests ausführen kann: ausschliesslich die Trigger
  `issue_comment` und `pull_request_target` (nie `workflow_run`); ein Job auf `ubuntu-latest` mit genau einem Schritt,
  `contributor-assistant/github-action`, auf einen Commit-SHA festgelegt; kein `actions/checkout`, keine `run:`-Schritte, kein Verweis auf den Head des Pull
  Requests (`github.event.pull_request.head`, `head_ref`, `merge_commit_sha`); kein `contents: write` (die Unterschriften werden mit
  `PERSONAL_ACCESS_TOKEN` im privaten Unterschriften-Repository gespeichert). Jeder andere Workflow mit `pull_request_target` besteht die Prüfung nicht.
  `scripts/ci/test-check-workflows.py` (CI) weist nach, dass die tatsächliche `cla.yml` besteht und jede verbotene Änderung fehlschlägt.
- **Zugangsdaten gelten jeweils nur für einen Job**: Das Token auf oberster Ebene hat `contents: read`; nur die Vorabrelease- und Release-Jobs erhalten in geschützten
  Umgebungen Schreibberechtigungen. Ein Job der Testphase, *Test · SHA256SUMS.txt and its keyless signature*, erhält `id-token: write` und
  sonst nichts: Für eine schlüssellose Signatur genügt das OIDC-Token, und das Signieren in der Testphase ermöglicht auch einem Probelauf, zu signieren und zu überprüfen. Der Job läuft
  in der Umgebung `test` (deren Bereitstellungsregeln nur `main`, `release/*` und `v*` zulassen), verwendet keine gespeicherten Secrets und veröffentlicht nichts;
  er verweigert das Signieren, wenn die Identität des Laufs nicht mit der dokumentierten übereinstimmen würde. `scripts/ci/check-workflows.py` erlaubt
  `id-token: write` ausserhalb der geschützten Umgebungen nur für einen solchen Job (keine andere Schreibberechtigung, Umgebung `test`, keine Secrets,
  `cosign sign-blob` und `cosign verify-blob`), und `scripts/ci/test-check-workflows.py` weist nach, dass jede Erweiterung fehlschlägt. Die Release-Pipeline
  verwendet keine gespeicherten Secrets: GHCR, Attestierungen und cosign verwenden `GITHUB_TOKEN` und die
  OIDC-Identität des Workflows (das einzige Secret, `PERSONAL_ACCESS_TOKEN`, gehört zur Prüfung der Mitwirkendenvereinbarung).
- **Keine Secrets in Protokollen**, keine Skriptinjektion (Eingaben erreichen Skripte als validierte Umgebungsvariablen), Checkouts ohne dauerhaft gespeicherte
  Zugangsdaten, Actions von Drittanbietern auf vollständige Commit-SHAs festgelegt, mit der Version als Kommentar.
- **Ausgeliefert wird, was getestet wurde**: Die veröffentlichten Dateien sind dieselben, die zuvor im selben Lauf erstellt und getestet wurden; das Image wird aus dem Build-Cache
  der Testphase gepusht und erneut überprüft, bevor es attestiert und signiert wird.
- **Lieferkette**: Basis-Images und das PostgreSQL-Image von `compose.release.postgres.yaml` sind per Digest festgelegt;
  `scripts/ci/check-vulnerable-packages.sh` lässt CI bei NuGet-Sicherheitsmeldungen der Stufen High oder Critical fehlschlagen; PDFsharp-MigraDoc bleibt auf der MIT-lizenzierten 6.2.x-Linie
  (6.5 und neuer stehen unter AGPL), und Dependabot ignoriert die neueren Versionen.

| Workflow | Auslöser | Zweck |
|---|---|---|
| `ci.yml` | Push auf `main` / `feature/**`, Pull Requests, manuell, `workflow_call` | Build und alle Testsuiten auf vier Plattformen, Docker-Image und Compose, Workflow-Richtlinie, verwundbare Pakete, Selbsttest der Release-Skripte, SDK-Paketierung, CLI-Toolpakete (paketieren, prüfen, aus den Paketen installieren und ausführen; im Job *Dependencies, release scripts, plugin SDK package*). Ausserdem die CI-Freigabeprüfung der Testphase. |
| `codeql.yml` | Push und Pull Requests auf `main`, wöchentlich | CodeQL C#; Ergebnisse gelangen nur dann ins Code-Scanning, wenn `CODE_SCANNING_ENABLED` auf `true` steht, andernfalls werden sie als Artefakt `codeql-csharp-sarif` aufbewahrt. |
| `release.yml` | *Run workflow*, Push eines Vorabrelease-Tags | Die Release-Pipeline. |
| `cla.yml` | Pull Requests, Kommentare | Die [CCA-Prüfung](#the-cca-check). |
| `rerun-capacity.yml` | alle 15 Minuten (auf `main`), manuell | Startet die CI- und Release-Jobs erneut, die GitHub abgebrochen hat, weil kein gehosteter Runner sie übernommen hat (*The job was not acquired by Runner…*): nur Push-, Tag- und manuelle Läufe dieses Repositorys, nur wenn jeder fehlgeschlagene Job ein solcher Abbruch ist, höchstens dreimal pro Lauf; hat nur `actions: write` und keine Secrets. |
| Dependabot | wöchentlich | NuGet, GitHub Actions, Dockerfile- und Compose-Digests (nur Pull Requests). |

Es gibt keinen nächtlichen oder anderen zeitgesteuerten Build-Workflow, und es ist keiner geplant.

## Einmalige Einrichtung des Repositorys {#one-time-setup}

Für den Repository-Inhaber in der GitHub-Weboberfläche (*Settings* erfordert die Administratorrolle). Bis Schritt 7 bleibt jeder Lauf der Release-Pipeline
ein Probelauf.

1. **Branch-Regelsatz** `all-branches-pull-requests-only` (*Settings → Rules → Rulesets → New branch ruleset*), *Active*, leere Ausnahmeliste,
   Ziele *Include all branches* und *Exclude by pattern* `dependabot/**`, `docs-screenshots` (die Bilder des Screenshot-Generators, die bei
   jeder Neuerzeugung ersetzt werden) und `maintainer/**` (Arbeits-Branches der Maintainer; auch sie erreichen `main` nur über einen
   Pull Request mit allen erforderlichen Prüfungen).
   Regeln: *Restrict deletions*; *Require a pull request
   before merging* mit *Required approvals* **0, solange es nur einen Maintainer gibt** (GitHub lässt Autoren nie ihren eigenen Pull
   Request genehmigen), **1**, sobald es einen zweiten gibt (dann auch *Dismiss stale approvals*, *Require approval of the most recent reviewable
   push*, *Require conversation resolution*); *Require status checks to pass* mit *Require branches to be up to date* und den Prüfungen
   `Build & test (ubuntu-latest)`, `Build & test (windows-latest)`, `Build & test (ubuntu-24.04-arm)`,
   `Integration tests (windows-latest, part 2 of 3)`, `Integration tests (windows-latest, part 3 of 3)`,
   `Dependencies, release scripts, plugin SDK package`, `Docker image + Compose (SQLite and PostgreSQL)`, `Aspire AppHost (PostgreSQL
   profile)` und `cca` (die [CCA-Prüfung](#the-cca-check)), jeweils von GitHub Actions; *Block force pushes*. Verlange nicht
   `Build & test (macos-latest)` (macOS läuft nur bei Pushes auf `main`, beim Release-Gate und bei manuellen Läufen, nie für einen Pull
   Request; eine erforderliche macOS-Prüfung würde also jeden Pull Request blockieren) oder `CodeQL (C#)` (es läuft nur für Pull
   Requests nach `main`).
   Eine leere Ausnahmeliste bedeutet, dass die Regeln für alle gelten, auch für den Inhaber. Wenn ein alleiniger Maintainer blockiert wird, füge den Inhaber *for pull
   requests only* hinzu, nie mit *Always*.
2. **Tag-Regelsatz** `release-tags` für `v*`: *Restrict updates*, *Restrict deletions*, *Block force pushes*; lasse *Restrict creations*
   deaktiviert (die Pipeline erstellt Tags mit `GITHUB_TOKEN`). Ausnahme: der Inhaber, *Always*, ausschliesslich um ein irrtümlich erstelltes Tag zu löschen, das nie
   veröffentlicht wurde.
3. **Actions-Einstellungen**: *Workflow permissions* **Read repository contents and packages permissions**; *Allow GitHub Actions to create and
   approve pull requests* deaktiviert; die strengste Genehmigung für Workflows von Pull Requests aus Forks externer Mitwirkender; nur von GitHub gehostete
   Runner. Ein selbst gehosteter Runner behält seinen Zustand zwischen Jobs bei, sodass ein bösartiger Pull Request etwas für einen späteren Release-Job hinterlassen
   könnte; von GitHub gehostete Runner werden nach jedem Job verworfen.
   GitHub blockiert `pull_request_target` in öffentlichen Repositorys, sofern keine Actions-Ereignisrichtlinie es erlaubt: Füge die
   Repository-Richtlinie *Allow pull_request_target for the CCA check only* hinzu (REST: `POST /repos/{owner}/{repo}/actions/policies`)
   mit dem Workflow-Pfad `.github/workflows/cla.yml` und den erlaubten Ereignissen `issue_comment` und `pull_request_target`. Kein
   anderer Workflow darf `pull_request_target` verwenden (`scripts/ci/check-workflows.py`), und ohne die Richtlinie startet die
   CCA-Prüfung nie.
4. **Code-Sicherheit**: Dependabot-Warnungen und Sicherheitsupdates, Secret-Scanning mit Push-Schutz, Code-Scanning; danach die Repository-Variable
   `CODE_SCANNING_ENABLED` = `true`.
5. **Umgebungen** `test` (keine Prüfer), `prerelease` und `release` (erforderliche Prüfer: der Inhaber, später die Maintainer; *Prevent
   self-review* deaktiviert, solange es nur einen Maintainer gibt; Administratoren dürfen die Regeln **nicht** umgehen), jeweils auf die Branches `main` und
   `release/*` und das Tag `v*` beschränkt. Erstelle sie **vor** Schritt 7: GitHub erstellt ohne Hinweis eine ungeschützte Umgebung, wenn ein Workflow auf
   eine nicht vorhandene verweist.
6. **Probelauf**: *Run workflow*, `prerelease`, die nächste Betaversion, *Dry run* aktiviert; die Testphase muss grün sein.
7. **Veröffentlichung aktivieren**: die Repository-Variable `RELEASE_PUBLISHING_ENABLED` = `true`.
8. **Erste Beta** ([Eine Beta veröffentlichen](#publishing-a-beta)): `v0.9.0-beta.1`.
9. **GHCR** nach der ersten Beta: Mache das Paket `ghcr.io/<owner>/contextindex` öffentlich, verknüpfe es mit dem Repository und erteile dem
   Repository unter *Manage Actions access* die Berechtigung *Write*.
10. Optional: **Unveränderliche Releases** (*Settings → General → Releases*, wo angeboten).
11. **CCA-Prüfung**: das Secret `PERSONAL_ACCESS_TOKEN` für `cla.yml` ([oben](#the-cca-check)).

## Sicherheitslücken melden {#reporting-vulnerabilities}

Melde Sicherheitslücken vertraulich an die Maintainer (siehe Sicherheitsrichtlinie des Repositorys), statt ein öffentliches Issue zu eröffnen.

## Verwandte Seiten {#related-pages}

- [Tests](./testing.md)
- [Datenbankmigrationen](./database-migrations.md)
- [Upgrade](../installation/upgrading.md)
- [Updates](../administration/updates.mdx)
