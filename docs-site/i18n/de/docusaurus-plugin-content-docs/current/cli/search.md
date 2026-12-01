---
title: "contextindex search"
description: "Den Index über die Befehlszeile durchsuchen: Modi, Projektfilter, Anzahl der Ergebnisse, Ausgabeformat und Warnungen."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex search` führt dieselbe Suche wie die Suchseite der Web-App und `GET /api/v1/search` direkt auf dem lokalen Index aus.
Das ist praktisch, um einen Index in einem Terminal oder Skript ohne Anmeldung zu prüfen.

```text
contextindex search <query> [--project <id>] [--mode hybrid|keyword|semantic] [--limit <n>] [--data <data-directory>]
```

| Argument / Option | Standardwert | Wirkung |
|---|---|---|
| `<query>` | erforderlich | Der Suchtext. Mehrere Wörter bilden eine Suchanfrage (`search order status` sucht nach „order status“); setze sie in Anführungszeichen, um Shell-Zeichen beizubehalten. |
| `--project <id>` | alle Projekte | Ein einzelnes Projekt durchsuchen. Die CLI liest jedes Projekt (sie agiert als lokaler Leser). |
| `--mode <mode>` | `hybrid` | `hybrid` (Stichwörter und Embeddings kombiniert), `keyword` (nur Volltext) oder `semantic` (nur Embeddings). |
| `--limit <n>` | `10` | Anzahl der auszugebenden Ergebnisse: die Seitengrösse der ersten Seite, begrenzt auf 1 … die konfigurierte maximale Seitengrösse (*Einstellungen*, standardmässig `50`). Bei einem Wert, der keine Zahl ist: `10`. |

Nur die erste Seite wird ausgegeben; es gibt keine Option zum Blättern. Die Filter der Web-App und der API (Arten, Branch,
Pfadpräfix, nur freigegebene, nur committete) sind hier nicht verfügbar.

## Ausgabe {#output}

```text
4 result(s), mode keyword, 629 ms

[1.000] shop:docs/database/schema.sql:47-50  (keyword) sales.Customers
    BEGIN
        UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;
        SELECT Id, Status FROM sales.Orders WHERE Id = @OrderId;
    END;

[0.989] shop:docs/backend/Orders.cs:6-13  (keyword) Order
    [Table("Orders", Schema = "sales")]
    public sealed class Order
    …
```

- Die erste Zeile: die **Gesamtzahl** der Treffer (nicht nur der ausgegebenen), der **verwendete** Modus und die Zeit in
  Millisekunden. Solange ein Such-Reranker-Plugin ausgewählt ist, endet sie mit `, reranked by <name>` oder, wenn der Reranker diesmal nicht
  verwendet wurde, mit `, fused order (reranker <name>: <reason>)` (`timeout`, `failed`, `refused`, `invalid-output`). Siehe
  [Neuordnung](../user-guide/search#reranking).
- Jedes Ergebnis: `[score] project:source/path:start-end  (matched by) title`, gefolgt von bis zu **sechs Zeilen** des Auszugs, eingerückt
  um vier Leerzeichen. `source` ist der Name des Quellordners, `start-end` der Zeilenbereich des Auszugs. „Gefunden durch“ ist `keyword`,
  `semantic` oder `hybrid`, wenn beide die Textstelle gefunden haben.
- Warnungen werden vor den Ergebnissen als `warning: …`-Zeilen auf stderr ausgegeben.

Der verwendete Modus kann vom angeforderten abweichen: Wenn für die durchsuchten Projekte keine Embeddings verfügbar sind, greift die
hybride Suche auf die Stichwortsuche zurück.

## Warnungen {#warnings}

| Warnung (stderr) | Ursache | Lösung |
|---|---|---|
| <span class="ci-msg">warning: No readable projects match the request.</span> | Es gibt keine Projekte, oder `--project` gibt eine ID an, die nicht existiert. | `contextindex projects list`. |
| <span class="ci-msg">warning: Embedding model '&lt;profile&gt;' is unavailable: Model files for '&lt;model&gt;' are not installed. Download them under Administration &gt; Embedding models or run 'contextindex models download &lt;model&gt;', or copy model.onnx, tokenizer.json into &lt;data&gt;/models/&lt;model&gt;.</span> | Das Embedding-Modell des Projekts befindet sich nicht in diesem Datenverzeichnis. | [`contextindex models download`](./models.md), danach [`contextindex index`](./index-command.md), um Embeddings für die ausstehenden Chunks zu erstellen. |
| <span class="ci-msg">warning: Semantic search is unavailable for the selected projects; results are keyword-only.</span> | Folgt im hybriden Modus auf die obige Warnung. | Wie oben. Im Modus `semantic` liefert die Suche stattdessen 0 Ergebnisse. |

## Fehler {#errors}

| Meldung | Exitcode | Ursache |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex search &lt;query&gt; [--project id] [--mode hybrid\|keyword\|semantic]</span> | `2` | Keine Suchanfrage. |
| <span class="ci-msg">error: Mode must be hybrid, keyword or semantic.</span> | `2` | Ein anderer Wert für `--mode`. |

Eine Suche ohne Ergebnisse ist kein Fehler: Exitcode `0`.

## Beispiele {#examples}

```bash
contextindex search "token validation"
contextindex search "order status" --project shop --mode keyword --limit 3
contextindex search "Kündigung Vertrag" --mode semantic        # multilingual embeddings
```

PowerShell benötigt keine andere Syntax; setze die Suchanfrage auf dieselbe Weise in Anführungszeichen.

## Verwandte Seiten {#related-pages}

- [Suche](../user-guide/search.mdx) im Benutzerhandbuch: Modi, Filter und Rangfolge.
- [Modelle und Embeddings](../user-guide/models-and-embeddings.mdx).
- [contextindex index](./index-command.md) und [contextindex models](./models.md).
