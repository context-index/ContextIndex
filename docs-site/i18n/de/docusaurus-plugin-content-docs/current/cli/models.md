---
title: "contextindex models"
description: "Lokale Embedding-Modelle über die Kommandozeile auflisten, herunterladen, überprüfen und löschen, einschliesslich Lizenzannahme, Mirrors und Offline-Installation."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex models` verwaltet die **Embedding-Modelle** des Katalogs: die Modelle, die Text für die semantische und
hybride Suche in Vektoren umwandeln. Diese Modelle laufen lokal mit der integrierten ONNX Runtime. Der Befehl ist das Gegenstück zu *KI → Modelle &
Embeddings* auf der Kommandozeile.

```text
contextindex models [list]
contextindex models download [model] [--accept-license]
contextindex models verify [model]
contextindex models delete [model]
```

`[model]` ist eine Katalog-ID; ohne diese Angabe verwendet jeder Unterbefehl das Standardmodell **`multilingual-e5-small`**. `contextindex models`
allein entspricht `models list`.

:::note[Nur Embedding-Modelle]

Die Chat-Modelle des KI-Chats (GGUF-Dateien für llama.cpp) werden nicht über die CLI verwaltet: Lade sie in der Web-App unter
[Lokale KI-Modelle](../user-guide/local-ai-models) herunter und weise sie dort zu.

:::

## models list {#models-list}

```text
multilingual-e5-small  not installed  129 MB  multilingual-e5-small (int8, 384 dimensions)  [Fast; MIT]
multilingual-e5-small-fp16  not installed  240 MB  multilingual-e5-small (fp16, 384 dimensions, GPU)  [None; MIT]
embeddinggemma-300m  not installed  207 MB  EmbeddingGemma 300M (4-bit, 768 dimensions)  [BestQuality; Gemma Terms of Use, needs --accept-license]
qwen3-embedding-0.6b  not installed  2300 MB  Qwen3-Embedding 0.6B (fp32, 1024 dimensions)  [Large; Apache-2.0]
bge-m3  not installed  2178 MB  BGE-M3 (fp32, 1024 dimensions)  [Large; MIT]
snowflake-arctic-embed-l-v2.0  not installed  559 MB  Snowflake Arctic Embed L v2.0 (int8, 1024 dimensions)  [Large; Apache-2.0]
```

Jede Zeile enthält: ID, `installed` oder `not installed` (in diesem Datenverzeichnis), die Downloadgrösse in MB, den Anzeigenamen und in Klammern die
Empfehlung und die Lizenz. Die Empfehlungen sind `Fast` (am kleinsten und schnellsten, der Standard), `BestQuality` (höchste gemessene
Qualität, auch für Quellcode), `Large` (hohe Qualität, grosser Download und langsam auf der CPU) und `None`. Modelle mit der Kennzeichnung
`needs --accept-license` haben Lizenzbedingungen, die vor dem Download akzeptiert werden müssen. Welches Modell zu welchem Projekt passt, erfährst du
unter [Modelle und Embeddings](../user-guide/models-and-embeddings.mdx).

## models download {#models-download}

Lädt die Dateien des Modells herunter, prüft jede Datei anhand der im Katalog festgelegten **SHA-256** und Grösse und installiert die Dateien in
`<data>/models/<model>`. Der Fortschritt wird in Prozent auf stderr angezeigt. Bei Erfolg:
<span class="ci-msg">Model '&lt;model&gt;' installed and verified. A running server embeds pending chunks with its next indexing run.</span>

- Die Dateien werden in einen temporären Ordner neben dem Zielordner geschrieben und erst an ihren Zielort verschoben, nachdem alle überprüft wurden. Ein fehlgeschlagener
  oder unterbrochener Download lässt die installierte Version (falls vorhanden) unverändert; Überreste früherer Versuche werden beim nächsten
  Download entfernt.
- Vor der Überprüfung wird keine Datei über ihre Kataloggrösse (zuzüglich eines kleinen Spielraums) hinaus geschrieben.
- Ein erneuter Download ersetzt die installierten Dateien.
- Eine laufende Web-App mit demselben Datenverzeichnis verwendet das Modell beim nächsten Indizierungslauf. Für bestehende Chunks von Projekten, die das
  Modell verwenden, werden dann Embeddings erzeugt (oder durch [`contextindex index`](./index-command.md)).

### Lizenzannahme {#license-acceptance}

Modelle mit Lizenzbedingungen (derzeit **EmbeddingGemma**, Gemma Terms of Use) erfordern `--accept-license`. Ohne diese Option:

<span class="ci-msg">error: 'embeddinggemma-300m' is licensed under the Gemma Terms of Use (https://ai.google.dev/gemma/terms). Read the
terms and repeat with --accept-license to accept them.</span> (Exitcode `2`)

Mit `--accept-license` wird die Annahme vor Beginn des Downloads im Audit-Protokoll festgehalten (`model.license-accepted`, Akteur `cli`, mit der Lizenz und ihrer
URL).

### Mirrors und Offline-Installation {#mirrors-and-offline-installation}

Standardmässig stammen die Dateien aus dem ursprünglichen Repository des Modells auf Hugging Face. Setze für Unternehmensnetzwerke
`ContextIndex__Models__DownloadBaseUrl` auf einen mit Hugging Face kompatiblen Mirror (gleiche Pfadstruktur,
`{base}/{organization}/{repository}/resolve/{revision}/{file}`). Die SHA-256-Prüfung erfolgt in beiden Fällen.

Kopiere ohne Netzwerkzugriff die Modelldateien (beim Standardmodell `model.onnx` und `tokenizer.json`) nach
`<data>/models/<model>` und führe `contextindex models verify <model>` aus.

### Fehler {#download-errors}

| Meldung | Exitcode | Ursache und Lösung |
|---|---|---|
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` | Keine Katalog-ID. `contextindex models list` zeigt die verfügbaren IDs an. |
| <span class="ci-msg">error: Checksum mismatch for &lt;file&gt;: expected &lt;sha256&gt;, got &lt;sha256&gt;.</span> | `2` | Der Download (oder der Mirror) hat andere Bytes geliefert. Es wurde nichts installiert; versuche es erneut und prüfe den Mirror. |
| <span class="ci-msg">error: &lt;file&gt; is larger than expected (…).</span> | `2` | Der Server hat mehr Daten gesendet, als der Katalog erlaubt. Es wurde nichts installiert. |
| `Unhandled exception. System.Net.Http.HttpRequestException: …` | anderer | Keine Verbindung zum Downloadserver (offline, Proxy, Firewall, falsche Mirror-URL). Prüfe das Netzwerk oder verwende einen Mirror oder die Offline-Installation. |

## models verify {#models-verify}

Prüft, ob jede Datei eines installierten Modells vorhanden ist und die erwartete SHA-256 aufweist.

| Ausgabe | Exitcode |
|---|---|
| <span class="ci-msg">All model files are present and verified.</span> | `0` |
| <span class="ci-msg">&lt;file&gt; is missing in &lt;data&gt;/models/&lt;model&gt;.</span> | `1` |
| <span class="ci-msg">&lt;file&gt; has an unexpected checksum.</span> | `1` |
| <span class="ci-msg">Unknown catalog model; custom models are not verified.</span> | `1` |

## models delete {#models-delete}

Löscht den Ordner des Modells in `<data>/models`.

| Ausgabe | Exitcode |
|---|---|
| <span class="ci-msg">Model '&lt;model&gt;' deleted. Its vectors are removed by maintenance once no profile uses it.</span> | `0` |
| <span class="ci-msg">Model '&lt;model&gt;' is not installed.</span> | `1` |
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` |

Projekte, deren Embedding-Profil ein gelöschtes Modell verwendet, greifen auf die Stichwortsuche zurück (mit einer Warnung), bis das Modell wieder installiert
ist. Die gespeicherten Vektoren bleiben erhalten, bis kein Embedding-Profil das Modell mehr verwendet.

## Beispiele {#examples}

```bash
contextindex models                                        # list
contextindex models download                               # the default model (129 MB)
contextindex models download qwen3-embedding-0.6b
contextindex models download embeddinggemma-300m --accept-license
contextindex models verify multilingual-e5-small
```

Docker:

```bash
docker compose exec contextindex contextindex models download
```

## Verwandte Seiten {#related-pages}

- [Modelle und Embeddings](../user-guide/models-and-embeddings.mdx): Modellauswahl, Profile und erneutes Erzeugen von Embeddings.
- [Lokale KI-Modelle](../user-guide/local-ai-models): die Chat-Modelle.
- [contextindex search](./search.md) und [contextindex index](./index-command.md).
