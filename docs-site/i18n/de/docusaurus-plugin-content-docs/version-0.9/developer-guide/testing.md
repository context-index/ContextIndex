---
title: "Tests"
description: "Die vier Testsuiten, ihre Ausführung und Filterung, alle Umgebungsvariablen zur optionalen Aktivierung, die Richtlinie für instabile Tests, Konventionen für zuverlässige Tests und der Speicherort der Sicherheitsregressionstests."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex hat vier Testsuiten, alle mit **xUnit v3** und **Microsoft.Testing.Platform** (`global.json`). Jede Änderung durchläuft alle vier,
bevor sie `main` erreicht ([Mitwirken](./contributing.md#workflow)). Die ersten Schritte (Build, Installation von Chromium, die PostgreSQL-Variable)
findest du unter [Aus Visual Studio starten](./visual-studio#tests); diese Seite dient als Referenz.

## Die vier Suiten {#the-four-suites}

| Suite | Was sie testet | Hinweise |
|---|---|---|
| `tests/ContextIndex.UnitTests` | Die Analyzer (C#, SQL, Markdown, Mermaid, HTML, Dart, der strukturelle Code-Analyzer, Konfiguration, Manifeste), Versionierung, kleine Sicherheitshilfsfunktionen | **Darf EF Core nicht referenzieren**: Die Tests des C#-Analyzers setzen voraus, dass EF-Core-Typen nicht aufgelöst werden können. Schnelle Tests der Module liegen deshalb in den Integrationstests (`Modules/`). |
| `tests/ContextIndex.IntegrationTests` | Module, Suche und Relevanz, die Wissensspeicher auf SQLite und PostgreSQL, MCP (auch den echten stdio-Server), Git, Plugins, OAuth, Sicherheit, das OpenAPI-Dokument, Upgrades und Migrationen, Chat, Benachrichtigungen, Überwachung, Nutzungsstatistik | Startet die CLI als untergeordneten Prozess; die Webanwendung läuft im selben Prozess (`WebTestFactory`). Die Ordner sind nach dem jeweiligen Bereich benannt (`Mcp/`, `Git/`, `Upgrades/`, `Relevance/`, `Performance/`, …). |
| `tests/ContextIndex.Web.Tests` | Blazor-Komponenten mit bUnit, die Ressourcendateien aller neun Sprachen | Schnell, ohne Browser. |
| `tests/ContextIndex.E2ETests` | Die echte Webanwendung in Chromium ohne sichtbare Oberfläche mit Playwright für .NET | Jede Testklasse startet ihren eigenen Server (die Produktionszusammenstellung auf einem freien Loopback-Port, ein temporäres Datenverzeichnis, deterministische Test-Embeddings, sofern ein Test nicht das echte Modell benötigt); jeder Test erhält einen neuen Browserkontext. Führt Testsammlungen parallel mit höchstens 4 Threads aus (`xunit.runner.json`). |

`tests/ContextIndex.TestIdentityProvider` ist ein simulierter OpenID-Connect-Anbieter für die Anmeldetests und zum manuellen Ausprobieren von Single Sign-on
([Aus Visual Studio starten](./visual-studio#contextindextestidentityprovider)); er ist keine Suite.

## Tests ausführen {#running-the-tests}

```bash
dotnet build ContextIndex.sln -c Release
dotnet test --project tests/ContextIndex.UnitTests -c Release --no-build
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build
dotnet test --project tests/ContextIndex.Web.Tests -c Release --no-build
dotnet test --project tests/ContextIndex.E2ETests -c Release --no-build
```

Alles in einem Durchgang: `pwsh ./scripts/verify.ps1` (Windows PowerShell 5.1: `powershell -ExecutionPolicy Bypass -File scripts\verify.ps1`) oder
`bash scripts/verify.sh`. Die Skripte stellen die Tools wieder her, erstellen den Release-Build und führen die Suiten aus; sie brechen mit einem Hinweis ab, wenn Chromium für
Playwright nicht installiert ist. `CONTEXTINDEX_SKIP_E2E=1` überspringt die Browsertests.

Filter sind Optionen von Microsoft.Testing.Platform und stehen nach `--`:

```bash
dotnet test --project tests/ContextIndex.E2ETests -- --filter-class "*SearchTests"
dotnet test --project tests/ContextIndex.E2ETests -- --filter-method "*Folders*"
dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-not-trait "Category=Performance"
```

Die Leistungstests tragen das Merkmal `Category=Performance`; lasse sie auf einem ausgelasteten Rechner weg.

### Was CI ausführt {#what-ci-runs}

`.github/workflows/ci.yml` erstellt den Release-Build und führt die vier Suiten auf `ubuntu-latest`, `windows-latest`, `macos-latest` (Apple Silicon)
und `ubuntu-24.04-arm` aus. Nur auf `ubuntu-latest` werden zusätzlich folgende Schritte ausgeführt:

- Ein Dienst mit `pgvector/pgvector:pg17` wird gestartet und `CONTEXTINDEX_TEST_POSTGRES` sowie `CONTEXTINDEX_TEST_POSTGRES_ADMIN` werden gesetzt, damit die
  PostgreSQL-Tests laufen;
- das standardmässige Embedding-Modell wird mit `contextindex models download` heruntergeladen und `CONTEXTINDEX_TEST_MODEL_DIR` wird gesetzt, damit die Tests
  mit dem echten Modell laufen;
- es wird geprüft, dass keine Laufzeitdaten oder Geheimnisse eingecheckt sind.

Ein fehlgeschlagener Browsertest lädt seine Screenshots und Traces als Artefakt `playwright-artifacts-<os>` hoch. GitHub Actions läuft, sobald das
Repository öffentlich ist; bis dahin erfolgt dieselbe Überprüfung lokal ([Mitwirken](./contributing.md#workflow)).

## Optional aktivierte Tests und ihre Variablen {#opt-in-variables}

Tests, die etwas benötigen, das auf einem Standardrechner nicht vorhanden ist, werden **mit einer Begründung übersprungen**, wenn ihre Variable nicht gesetzt ist (zum Beispiel
<span class="ci-msg">Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL (with pgvector) connection string to run this test.</span>). Ein
übersprungener Test ist kein bestandener Test: Gib im Pull Request an, welche optionalen Suiten ausgeführt wurden.

### PostgreSQL-Tests {#postgresql-tests}

| Variable | Wirkung |
|---|---|
| `CONTEXTINDEX_TEST_POSTGRES` | Eine PostgreSQL-Verbindungszeichenfolge (ein Benutzer mit CREATEDB, der pgvector aktivieren kann). Führt die PostgreSQL-Speichertests, die PostgreSQL-Upgradetests und die vollständige Pipeline (`EndToEndIndexingTests`, `CrossProjectImpactTests`, gleichzeitige Indizierung und Suche) auch auf PostgreSQL aus; in der E2E-Suite den Test der Datenbankauswahl. Jede Testklasse erstellt ihre eigene Datenbank `ci_test_<random>` und löscht sie anschliessend. |
| `CONTEXTINDEX_TEST_POSTGRES_ADMIN` | Eine **Superuser**-Verbindung zu einem Server mit Passwortauthentifizierung für die Konnektor- und Rollentests (sie erstellen und löschen ihre eigenen Rollen) sowie `DockerInitScriptTests`. |
| `CONTEXTINDEX_TEST_POSTGRES_ROOT_CERT` | Optional: das Stammzertifikat für die TLS-Prüfungen der Konnektortests. |
| `CONTEXTINDEX_TEST_EVAL_POSTGRES=1` | Führt die Bewertung der Retrieval-Qualität auch auf PostgreSQL aus (mit `CONTEXTINDEX_TEST_MODEL_DIR`). |

Ein lokaler Server: `docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=<password> pgvector/pgvector:pg17`. Richte diese Variablen niemals auf eine
Datenbank mit echten Daten.

### Embedding-Modelle und Relevanz {#embedding-models-and-relevance}

| Variable | Wirkung |
|---|---|
| `CONTEXTINDEX_TEST_MODEL_DIR` | Ein Ordner mit `model.onnx` und `tokenizer.json` von multilingual-e5-small. Führt die Tests mit dem echten Embedding-Modell, die Prüfungen der Grenzwerte für die Retrieval-Qualität und in der E2E-Suite den Modell-Downloadtest aus (Bereitstellung über einen lokalen Spiegelserver mittels `ContextIndex:Models:DownloadBaseUrl`, ohne Internet). |
| `CONTEXTINDEX_TEST_MODELS_ROOT` | Ein Ordner mit einem Unterordner pro Modell-ID aus dem Katalog: erwartete Tokenizer-IDs und Referenzvektoren der anderen Katalogmodelle. |
| `CONTEXTINDEX_TEST_COMPARE_MODELS` | Durch Kommas getrennte Modell-IDs aus dem Katalog für den Modellvergleich (`EmbeddingModelComparisonTests`); benötigt `CONTEXTINDEX_TEST_MODELS_ROOT` und `CONTEXTINDEX_TEST_EFCORE_DIR`. Nur Messung, keine Schwellenwerte; schreibt `eval-<id>.json` und `throughput.txt` nach `CONTEXTINDEX_TEST_EVAL_REPORT_DIR` (Standard: das temporäre Verzeichnis). Führe jede Testmethode einzeln aus, um aussagekräftige Durchsatzwerte zu erhalten. |
| `CONTEXTINDEX_TEST_EFCORE_DIR` | Ein Checkout von `https://github.com/dotnet/efcore` (die Zahlen wurden bei Commit `f1dcd5a7bea8d821c39f3784fbd95e4e9a81a98c` erfasst): der Korpus für die Qualitätsprüfung des Retrievals (`RetrievalQualityTests`, mit `CONTEXTINDEX_TEST_MODEL_DIR`; Recall@10 und MRR@10 dürfen höchstens einen Punkt von `TestData/retrieval-eval/baseline.json` abweichen) und für den Modellvergleich. Die Indizierung dauert einige Minuten. |
| `CONTEXTINDEX_TEST_EVAL_REPORT` | Eine Datei für den Bericht mit den einzelnen Abfragen der Bewertung der Retrieval-Qualität. |
| `CONTEXTINDEX_TEST_COMPARE_PRECISION=1` | Vergleicht Modellpräzisionen (mit `CONTEXTINDEX_TEST_FP16_MODEL_DIR` für das fp16-Modell). |
| `CONTEXTINDEX_TEST_EMBEDDINGS_ACCELERATION` | Die Hardware des integrierten ONNX-Anbieters in den Relevanztests: `Auto` (Standard), `Cpu` oder `DirectML`. |
| `CONTEXTINDEX_MEASURE_SEARCH_QUALITY=1` | Führt die Messung der Suchqualität aus. |

### KI-Chat-Modelle und GPU {#ai-chat-models-and-gpu}

| Variable | Wirkung |
|---|---|
| `CONTEXTINDEX_TEST_CHAT_MODEL` | Eine GGUF-Datei (zum Beispiel `qwen2.5-0.5b-instruct-q4_k_m.gguf` aus dem Katalog): echte lokale Generierung in den Integrations- und E2E-Tests. `CONTEXTINDEX_TEST_CHAT_TRANSCRIPT` schreibt das Transkript in eine Datei. |
| `CONTEXTINDEX_TEST_REASONING_MODELS_DIR` | Ein Ordner mit Chat-Modellen aus dem Katalog für die Tests mit dem echten Assistenten; `CONTEXTINDEX_TEST_REASONING_MODEL` wählt das Modell aus (Standard `qwen3-4b-q4km`, `qwen3-1.7b-q8` für den Screenshot-Test des GPU-Status). |
| `CONTEXTINDEX_TEST_GPU=1` | Führt die Tests mit einer echten GPU aus. `CONTEXTINDEX_TEST_GPU_MODE` (standardmässig `auto`, oder `off`), `CONTEXTINDEX_TEST_GPU_LAYERS`, `CONTEXTINDEX_TEST_GPU_FORCE=1` und `CONTEXTINDEX_TEST_GPU_RESULTS` (eine Datei für die JSON-Ergebnisse) passen sie genauer an. |
| `CONTEXTINDEX_TEST_GPU_PLACEMENT=1` | Führt die Tests zur Modellplatzierung aus; `CONTEXTINDEX_TEST_SECOND_MODEL` gibt das zweite Modell an (Standard `qwen3-4b-q4km`). |
| `CONTEXTINDEX_TEST_PINNED_MODELS_DIR` | Ein Ordner mit den Katalogdateien von Qwen3 4B und Gemma 3 4B: feste Gerätezuordnung pro Modell. |
| `CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR` | Ein Ordner mit den Katalogdateien von Qwen3 1.7B und Gemma 3 4B: zwei Modelle und parallele Chats. |
| `CONTEXTINDEX_TEST_VISION_MODELS_DIR` | Ein Ordner mit den Katalogdateien von Qwen3-VL 2B (Modell und Projektor); zusammen mit `CONTEXTINDEX_TEST_VISION_IMAGE` (ein PNG, das die Zahl 4417 zeigt): Ein echtes Modell liest ein angehängtes Bild. `CONTEXTINDEX_TEST_VISION_CPU=1` lässt ihn ohne GPU laufen. |
| `CONTEXTINDEX_TEST_LOAD_PROGRESS=1` | Die Tests des Modellladefortschritts (`CONTEXTINDEX_TEST_LOAD_PROGRESS_RESULTS` für die Ergebnisse). |

Diese Tests laden nichts herunter: Lege die Modelldateien selbst dort ab (zum Beispiel mit der CLI, [`contextindex models`](../cli/models.md), oder
über die Seite *Lokale KI-Modelle* einer Testinstallation).

### Messungen, Benchmarks und Screenshots {#measurements-benchmarks-and-screenshots}

| Variable | Wirkung |
|---|---|
| `CONTEXTINDEX_BENCHMARK` | Projektanzahlen für den Benchmark mit mehreren Projekten, zum Beispiel `1,10,30`; `CONTEXTINDEX_BENCHMARK_STORAGE`, `…_LAYOUT`, `…_DATABASE`, `…_CONNECTOR` und `…_OUT` wählen den Aufbau und die Berichtsdatei aus. |
| `CONTEXTINDEX_TEST_VECTOR_DB`, `CONTEXTINDEX_TEST_VECTOR_PROJECT` | Messung des Vektorspeicherbedarfs anhand einer bestehenden SQLite-Projektdatenbank. |
| `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS=1` | Führt die Belastungstests der Plugin-Ladekontexte aus (`PluginLoadContextStressTests`: 200 Aktivierungen und sechs Test-Hosts in einem Prozess); `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS_ROUNDS` ändert die Anzahl der Aktivierungen. |
| `CONTEXTINDEX_OVERHEAD_REPORT` | Eine Datei für den Bericht zum Mehraufwand durch die Überwachung. |
| `CONTEXTINDEX_PERF_REPORT` | Eine Datei für den Leistungsbericht des Graph-Explorers. |
| `CONTEXTINDEX_API_EXAMPLES` | Eine Datei für die aufgezeichneten Beispiele der Speicher-API. |
| `CONTEXTINDEX_E2E_SCREENSHOTS` | Ein Ordner: führt die Screenshot-Tests der E2E-Suite aus. `CONTEXTINDEX_GS_SCREENSHOTS` tut dasselbe für die globale Suche. |
| `CONTEXTINDEX_E2E_HEADED=1` | Zeigt den Browser während der Ausführung der E2E-Tests an. |
| `CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1` | Zeichnet die Migrations-Hashes auf ([Datenbankmigrationen](./database-migrations.md#the-recorded-migration-history)). |

Die Screenshots der Dokumentation sind keine Tests: Die Bilder stammen aus dem Generator in `tools/showcase` ([Dokumentation und
Screenshots](./documentation.md)).

## Zuverlässige Tests schreiben {#writing-reliable-tests}

- **Isolation.** Jeder Test hat seine eigenen Daten: ein temporäres Datenverzeichnis, eine eigene PostgreSQL-Datenbank (`ci_test_<random>`), einen eigenen Server
  in der E2E-Suite. Verlasse dich niemals auf die Reihenfolge der Tests oder auf das Datenverzeichnis des Entwicklers. Räume alles auf, was du erstellst (Datenbanken, Rollen,
  Dateien), auch wenn der Test fehlschlägt.
- **Keine festen Wartezeiten.** Warte in Browsertests mit Playwright-Assertions (`Expect(…).ToHaveTextAsync`), niemals mit `Task.Delay`.
  `GotoAsync` der E2E-Infrastruktur wartet auf die Blazor-Interaktivität (`#ci-interactive[data-interactive=true]`). Warte in Integrationstests
  mit einem Zeitlimit auf eine Bedingung, nicht für eine bestimmte Dauer.
- **Selektoren.** Bevorzuge Rollen- und Beschriftungsselektoren (`GetByRole`, `GetByLabel`) mit den englischen UI-Texten; ergänze `data-testid`-Attribute für
  strukturelle Elemente, die keinen zugänglichen Namen haben.
- **Die E2E-Suite schlägt bei unerwarteten Konsolenfehlern, fehlgeschlagenen Anfragen oder dem Blazor-Fehlerbanner fehl.** Behebe die Ursache, statt
  die Meldung herauszufiltern.
- **Deterministische Embeddings.** E2E-Tests und die meisten Integrationstests verwenden deterministische Test-Embeddings; nur Tests, die für das echte Modell gekennzeichnet sind,
  benötigen `CONTEXTINDEX_TEST_MODEL_DIR`.
- **Grenzwerte für Zeitmessungs-Assertions** sind grosszügig bemessen (ausgelastete CI-Rechner); gemessene Werte gehören in eine Berichtsvariable, nicht in die
  Assertion.
- **Analyzer-Tests** prüfen exakte Zeilennummern und den Sicherheitsgrad; erhöhe bei einer Änderung eines Analyzers dessen `Version` ([Analyzer und
  Sprachen](./analyzers.md#where-the-code-is)).
- **Fehlgeschlagene Browsertests** schreiben einen Screenshot der gesamten Seite und einen Playwright-Trace nach
  `tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright-artifacts/`; öffne einen Trace mit
  `pwsh tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright.ps1 show-trace <file>.trace.zip`.

## Instabile Tests {#flaky-tests}

Ein Test, der manchmal ohne Codeänderung fehlschlägt, weist auf einen Fehler im Test oder im Produkt hin. Die Richtlinie:

1. **Behandle jeden Fehlschlag zunächst als echt.** Lies die Fehlermeldung und prüfe den Screenshot sowie den Trace, bevor du etwas erneut ausführst.
2. **Führe den fehlgeschlagenen Test allein erneut aus** (`--filter-class` / `--filter-method`). Wenn er allein besteht und nur zusammen mit anderen oder
   unter Last fehlschlägt, ist er instabil: eine Annahme über das Zeitverhalten, ein gemeinsam genutzter Zustand oder eine fehlende Wartebedingung.
3. **Melde es.** Die Beschreibung des Pull Requests führt Wiederholungen bekannter instabiler Tests mit ihrer Anzahl auf (die Vorlage fragt unter
   *Überprüfung* danach). Eröffne für einen neuen instabilen Test ein Issue.
4. **Behebe die Ursache** (eine fehlende Wartebedingung, eine gemeinsam genutzte Ressource, eine Race Condition im Produkt). Füge keine automatischen Wiederholungen, längeren festen Wartezeiten oder pauschalen
   Überspringungen hinzu; ein Test, der nicht sofort behoben werden kann, wird nur mit einer ausdrücklichen Begründung übersprungen, die das Issue nennt.
5. Ein Fehlschlag, der sich allein reproduzieren lässt, ist ein echter Fehlschlag: Er blockiert den Merge.

## Sicherheitsregressionstests {#security-regression-tests}

Integrationstests in `tests/ContextIndex.IntegrationTests`, sofern keine Suite angegeben ist:

| Bereich | Testklassen |
|---|---|
| Lokale Konten, Passwortrichtlinie, Kontosperrung, Wiederherstellung über die CLI | `AuthenticationSecurityTests`, `CentralModeAuthenticationTests`, `CliAccountRecoveryTests` |
| Ersteinrichtung | `SetupSecurityTests` |
| Sitzungen, Cookies, CSRF, Antiforgery | `SessionSecurityTests`, `HttpHardeningTests`, `CentralModeHardeningTests`, `AuthenticationSecurityTests` |
| Autorisierung, Projektisolation, erneute Prüfung der Administratorberechtigungen | `ProjectIsolationTests`, `AuthorizationMatrixTests`, `WebSecurityTests`, `LinkAndPathExposureTests`, `Reports/ReportTests`, UnitTests `Security/AccessScopeTests` |
| API-Schlüssel | `ApiKeySecurityTests`, `WebSecurityTests` |
| OAuth-Server, externes OpenID Connect | `OAuth/OAuthAuthorizationServerTests`, `OAuth/OAuthDynamicRegistrationTests`, `OAuth/ExternalOidcSignInTests` |
| Header, CSP, HSTS, Hostfilterung, weitergeleitete Header | `HttpHardeningTests`, `CentralModeHardeningTests`, `ExplicitAllowedHostsTests`, `SetupSecurityTests`, E2E `ContentSecurityPolicyTests` |
| Ratenbegrenzung, Anfragelimits | `RateLimitingTests`, `AnonymousRateLimitingTests`, `HttpHardeningTests`, `ProjectIsolationTests` |
| Bereinigung von Fehlermeldungen | `ErrorSanitizingTests`, UnitTests `Security/SafeErrorsTests` |
| Quellrichtlinie, Git-Härtung, schreibgeschützte Quellen, geöffnete Dateien | `SourcePolicyTests`, `Git/GitHardeningTests`, `Git/GitSourceTests`, `IndexingRobustnessTests`, `Indexing/IndexingLeaseAndReadOnlyTests`, UnitTests `Security/OpenedFilesTests` |
| Schreibgeschützte MCP-Tools | `Mcp/McpHttpProtocolTests`, `Mcp/McpStdioProtocolTests` |
| Plugins | `PluginLoaderTests`, `PluginIntegrityTests`, `Indexing/SecureDefaultsTests` |
| Schutz des Schlüsselbunds, Geheimnisse in Protokollen, Audit | `DataProtectionKeyTests`, `OAuth/SecretLoggingTests`, `Audit/AuditCoverageTests`, `Audit/ConfigurationAuditTests` |
| Ausgehende Verbindungen (Modelle, Embeddings) | `OutboundConnectionTests`, `Indexing/SecureDefaultsTests` |
| KI-Chat: Isolation, Autorisierung, Quellenangaben, Prompt Injection, Schwärzung, Downloads, Zustimmung zu entfernten Endpunkten | `Chat/ChatPipelineTests`, `Chat/ChatDownloadTests`, `Chat/ChatRagUnitTests`, `Chat/ChatConcurrencyTests`, `OpenApi/OpenApiDocumentTests`, Web.Tests `ChatUiTests` |
| KI-Chat: Antwortmodi, Quellenzuordnung, Websuche, Gedächtnis | `Chat/ChatModesTests`, `Chat/ChatWebSearchTests`, `Chat/ChatAttributionTests`, `OutboundConnectionTests` |
| Rollenskripte für PostgreSQL in Docker | `PostgreSql/DockerInitScriptTests` |
| Eingecheckte Dateien (keine Laufzeitdaten, Geheimnisse oder KI-Notizen; der CCA-Workflow nennt Version und Hash der Vereinbarung) | `RepositoryHygieneTests` |

Bei einer Änderung an einem dieser Bereiche wird ein Test in den aufgeführten Klassen hinzugefügt oder erweitert.

## Verwandte Seiten {#related-pages}

- [Aus Visual Studio starten: Tests](./visual-studio#tests)
- [Datenbankmigrationen: Upgrades testen](./database-migrations.md#testing-upgrades)
- [Mitwirken und Releases](./contributing.md)
- [Lokalisierung](./localization.md): die Ressourcentests
