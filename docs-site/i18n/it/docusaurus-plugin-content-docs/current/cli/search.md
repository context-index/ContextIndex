---
title: "contextindex search"
description: "Cerca nell'indice dalla riga di comando: modalità, filtro per progetto, numero di risultati, formato di output e avvisi."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex search` esegue la stessa ricerca della pagina di ricerca dell'app web e di `GET /api/v1/search`, direttamente sull'indice locale. È
utile per verificare un indice da un terminale o da uno script senza effettuare l'accesso.

```text
contextindex search <query> [--project <id>] [--mode hybrid|keyword|semantic] [--limit <n>] [--data <data-directory>]
```

| Argomento / opzione | Valore predefinito | Effetto |
|---|---|---|
| `<query>` | obbligatorio | Il testo da cercare. Più parole formano un'unica query (`search order status` cerca «order status»); racchiudila tra virgolette per preservare i caratteri della shell. |
| `--project <id>` | tutti i progetti | Cerca in un solo progetto. La CLI legge tutti i progetti (opera come lettore locale). |
| `--mode <mode>` | `hybrid` | `hybrid` (parole chiave ed embedding combinati), `keyword` (solo ricerca full-text) o `semantic` (solo embedding). |
| `--limit <n>` | `10` | Risultati da stampare: la dimensione della prima pagina, limitata all'intervallo da 1 alla dimensione massima della pagina configurata (*Impostazioni*, valore predefinito `50`). Se il valore non è un numero: `10`. |

Viene stampata solo la prima pagina; non è disponibile un'opzione di paginazione. I filtri dell'app web e dell'API (tipi, branch, prefisso del percorso,
solo approvati, solo con commit) non sono disponibili qui.

## Output {#output}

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

- La prima riga: il numero **totale** di corrispondenze (non solo quelle stampate), la modalità **utilizzata** e il tempo in
  millisecondi. Quando è selezionato un plugin di riordinamento della ricerca, termina con `, reranked by <name>` oppure, se questa volta il
  riordinatore non è stato usato, con `, fused order (reranker <name>: <reason>)` (`timeout`, `failed`, `refused`, `invalid-output`). Vedi
  [Riordinamento](../user-guide/search#reranking).
- Ogni risultato: `[score] project:source/path:start-end  (matched by) title`, seguito da un massimo di **sei righe** dell'estratto, con un rientro
  di quattro spazi. `source` è il nome della cartella sorgente, `start-end` l'intervallo di righe dell'estratto. «Corrispondenza tramite» è `keyword`,
  `semantic` o `hybrid` quando entrambe le modalità hanno trovato il passaggio.
- Gli avvisi vengono stampati su stderr come righe `warning: …` prima dei risultati.

La modalità utilizzata può differire da quella richiesta: quando non sono disponibili embedding per i progetti in cui viene eseguita la ricerca, la ricerca ibrida usa
le parole chiave come ripiego.

## Avvisi {#warnings}

| Avviso (stderr) | Causa | Soluzione |
|---|---|---|
| <span class="ci-msg">warning: No readable projects match the request.</span> | Non ci sono progetti, oppure `--project` specifica un ID inesistente. | `contextindex projects list`. |
| <span class="ci-msg">warning: Embedding model '&lt;profile&gt;' is unavailable: Model files for '&lt;model&gt;' are not installed. Download them under Administration &gt; Embedding models or run 'contextindex models download &lt;model&gt;', or copy model.onnx, tokenizer.json into &lt;data&gt;/models/&lt;model&gt;.</span> | Il modello di embedding del progetto non è presente in questa directory dei dati. | [`contextindex models download`](./models.md), poi [`contextindex index`](./index-command.md) per generare gli embedding dei chunk in attesa. |
| <span class="ci-msg">warning: Semantic search is unavailable for the selected projects; results are keyword-only.</span> | Segue l'avviso precedente in modalità ibrida. | Come sopra. In modalità `semantic`, invece, la ricerca restituisce 0 risultati. |

## Errori {#errors}

| Messaggio | Codice di uscita | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex search &lt;query&gt; [--project id] [--mode hybrid\|keyword\|semantic]</span> | `2` | Nessuna query. |
| <span class="ci-msg">error: Mode must be hybrid, keyword or semantic.</span> | `2` | Un altro valore per `--mode`. |

Una ricerca senza risultati non è un errore: codice di uscita `0`.

## Esempi {#examples}

```bash
contextindex search "token validation"
contextindex search "order status" --project shop --mode keyword --limit 3
contextindex search "Kündigung Vertrag" --mode semantic        # multilingual embeddings
```

PowerShell non richiede una sintassi diversa; racchiudi la query tra virgolette nello stesso modo.

## Pagine correlate {#related-pages}

- [Ricerca](../user-guide/search.mdx) nella guida utente: modalità, filtri e ordinamento per rilevanza.
- [Modelli ed embedding](../user-guide/models-and-embeddings.mdx).
- [contextindex index](./index-command.md) e [contextindex models](./models.md).
