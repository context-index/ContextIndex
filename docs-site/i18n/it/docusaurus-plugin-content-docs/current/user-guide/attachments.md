---
title: Allegati
description: "File PDF, Word, PowerPoint, Excel e immagini nella tua documentazione: come ContextIndex li indicizza con ancore di pagina, diapositiva e foglio, li mostra nei risultati di ricerca e nelle risposte della chat e ti permette di visualizzarli in anteprima e scaricarli."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

# Allegati

Le cartelle di documentazione raramente contengono solo Markdown: ci sono manuali PDF, presentazioni, fogli di calcolo e screenshot, e le pagine
Markdown mostrano immagini e rimandano a file. ContextIndex indicizza anche questi **allegati**:

- il **testo** dei file PDF (pagina per pagina), dei file Word (paragrafi, titoli e tabelle), dei file PowerPoint (testo delle diapositive e note
  del relatore) e dei file Excel (le righe di ogni foglio) è ricercabile come qualsiasi documento, e ogni passaggio conosce la sua **pagina,
  diapositiva o foglio**;
- le **immagini** (PNG, JPEG, GIF, WebP, BMP) vengono registrate con nome del file, dimensione e risoluzione, e con i **testi alternativi** delle
  pagine che le mostrano;
- una pagina Markdown o HTML che mostra un'immagine (`![Order flow](img/flow.png)`, `<img>`) o rimanda a un file (`[slides](deck.pptx)`,
  `[handbook](manual.pdf#page=3)`) viene collegata a quell'allegato nel grafo della conoscenza.

Così, quando chiedi alla chat *"mostrami il diagramma del flusso degli ordini"* o cerchi una frase di un manuale PDF, la risposta porta con sé
l'allegato: puoi aprirlo nel browser o scaricarlo.

Il riconoscimento del testo nelle immagini e nelle pagine PDF scansionate (OCR) non è incluso: un PDF
scansionato viene indicizzato solo con il suo nome e la struttura delle pagine (la sua esecuzione lo elenca con la nota che non ha un livello di
testo).

Il testo arabo, ebraico, persiano e urdu dei file PDF viene indicizzato nell'ordine di lettura. Un PDF di solito memorizza una riga di questo tipo
come viene disegnata, da sinistra a destra; ContextIndex ripristina l'ordine e converte le forme di presentazione arabe in lettere normali, in modo
che una ricerca ne trovi le parole.

## Come vengono letti i file PDF {#pdf-reader}

ContextIndex legge ogni file PDF con il lettore PDF di ContextIndex Engine, in un proprio processo di breve durata con limiti di memoria
(1 GB), tempo (il limite di tempo per file), pagine (10.000) e testo (8 milioni di caratteri). Un file danneggiato o malevolo non può quindi
fermare il server: il file viene elencato come <span class="ci-ui" data-key="FileLimitReason_unreadable">Illeggibile</span> con il limite o il
problema (ad esempio un albero di pagine o disegni annidati più in profondità di quanto il lettore li segua) e viene letto il file
successivo. I file allegati nella chat vengono sempre letti in questo modo.

Le cartelle indicizzate condividono questi processi: un processo legge fino a 100 file uno dopo l'altro e poi termina, al più tardi dopo 5
minuti, quindi nelle nostre misurazioni una cartella con molti piccoli file PDF viene indicizzata almeno con la stessa velocità del lettore
precedente all'interno del processo del server. Un file allegato nella chat riceve sempre un nuovo processo proprio, che non legge nessun
altro file. Rispetto a quel lettore:

- Un file PDF con più di 10.000 pagine o 8 milioni di caratteri di testo non viene indicizzato (il lettore precedente ne indicizzava la prima
  parte).
- Le pagine senza testo (pagine scansionate) non sono una parte a sé; il numero di pagine dell'allegato è quello della sua ultima pagina con
  testo. Autore, oggetto e versione PDF del file non vengono registrati.
- Un file con una pagina danneggiata viene saltato come illeggibile (il lettore precedente tralasciava solo quella pagina).

Se disattivi <span class="ci-ui" data-key="AttachmentPdfEngineReader">Leggi i file PDF in un processo separato</span>, il lettore precedente
torna a leggere le cartelle indicizzate, senza questa protezione; resta disponibile in questa versione e poi viene rimosso. Una modifica
rilegge una volta tutti i file PDF indicizzati.

## Come vengono letti i file Word, PowerPoint ed Excel {#office-reader}

ContextIndex legge questi file con i lettori di ContextIndex Engine. Scorrono un file parte per parte e lo rifiutano se il suo contenuto è annidato per più
di 256 livelli o supera un limite: il file viene elencato come
<span class="ci-ui" data-key="FileLimitReason_unreadable">Illeggibile</span> con il limite e viene letto il file successivo. I file allegati nella
chat vengono sempre letti in questo modo. Rispetto ai lettori precedenti:

- **Word:** viene indicizzato anche il testo delle note a piè di pagina (dopo il paragrafo che vi rimanda), dei controlli contenuto e delle
  tabelle dentro altre tabelle. I commenti e il testo eliminato non vengono indicizzati, come prima.
- **PowerPoint:** una riga di tabella è una sola riga, con i valori delle celle separati da ` | `. Le note del relatore seguono il testo della
  diapositiva senza l'etichetta `Notes:`. Le diapositive senza testo non sono una parte a sé.
- **Excel:** i fogli nascosti vengono indicizzati, come prima. I fogli grafico non sono una parte a sé e non vengono contati.
- Un file con più di 8 milioni di caratteri di testo o 2 milioni di celle non viene indicizzato (i lettori precedenti ne indicizzavano la prima
  parte). Autore e oggetto del file non vengono registrati.

Se disattivi <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Leggi i file Office con ContextIndex Engine</span>, i lettori precedenti tornano
a leggere le cartelle indicizzate; restano disponibili in questa versione e poi vengono rimossi. Una modifica rilegge una volta tutti i file
Word, PowerPoint ed Excel indicizzati.

## Cosa viene indicizzato {#what-is-indexed}

| Tipo | File | Indicizzato | Ancora di un passaggio | Dimensione massima predefinita |
|---|---|---|---|---|
| PDF | `.pdf` | Il testo di ogni pagina nell'ordine di lettura | `Page 3` | 100 MB |
| Word | `.docx` | Paragrafi, titoli (come sezioni), tabelle e note a piè di pagina | il percorso dei titoli (`Installation > Requirements`) | 50 MB |
| PowerPoint | `.pptx` | Titolo, testo e note del relatore di ogni diapositiva | `Slide 4 › Title` | 200 MB |
| Excel | `.xlsx` | Le righe di ogni foglio (valori delle celle separati da ` \| `) | `Sheet Revenue` | 50 MB |
| Immagini | `.png` `.jpg` `.jpeg` `.gif` `.webp` `.bmp` | Nome, formato, dimensione, risoluzione; i testi alternativi delle pagine che le mostrano | – | 25 MB |

Gli allegati vengono indicizzati nelle cartelle di **documentazione** e nelle cartelle **miste**. Le cartelle di codice non li indicizzano, a meno
che un amministratore non attivi *Anche nelle cartelle di codice* (le cartelle di codice contengono le icone e le risorse delle applicazioni). Una
cartella con un proprio elenco di estensioni indicizza esattamente quelle estensioni, allegati compresi.

Il testo estratto è il documento dell'allegato: aprilo da un risultato di ricerca per leggerlo pagina per pagina. Ogni pagina, diapositiva o foglio
inizia con una riga come `Page 3`, `Slide 4 › Title` o `Sheet Revenue`, così tu e gli agenti IA vedete sempre dove si trova un passaggio.

## Nei risultati di ricerca e nelle risposte della chat {#in-search-and-chat}

- Un **risultato di ricerca** che è un passaggio di un allegato mostra l'allegato: la sua icona (o l'immagine stessa), il nome, la pagina, la
  diapositiva o il foglio, la dimensione e le azioni <span class="ci-ui" data-key="AttachmentOpen">Apri</span> (immagini, e file PDF alla pagina
  del passaggio) e <span class="ci-ui" data-key="AttachmentDownload">Scarica</span>.
- Un risultato di una pagina Markdown o HTML elenca <span class="ci-ui" data-key="AttachmentReferences" data-quote="partial">Immagini e file in questo passaggio</span>:
  le immagini che il passaggio mostra e i file a cui rimanda, ciascuno con anteprima e download. Un file non indicizzato (mancante, con il tipo
  disattivato, fuori dalle cartelle indicizzate) viene elencato con il suo percorso.
- Nella **Chat IA**, le sorgenti di una risposta riportano le stesse schede, e sotto la risposta
  <span class="ci-ui" data-key="ChatAnswerAttachments">Allegati delle sorgenti</span> raccoglie gli allegati delle sorgenti citate: le pagine PDF e
  le diapositive su cui si basa la risposta e le immagini che mostrano le pagine citate.

Download e anteprime usano la tua sessione e vengono verificati per progetto come ogni sorgente: vedi solo gli allegati dei progetti che puoi
leggere.

## La pagina del documento di un allegato {#document-page}

Aprendo un allegato viene mostrata la sezione <span class="ci-ui" data-key="AttachmentSection">Allegato</span> sopra il suo testo: l'immagine
stessa per le immagini, la scheda del file con apertura e download, e <span class="ci-ui" data-key="AttachmentIssueLink">Crea link di download</span>.
Il pannello laterale elenca le pagine che lo mostrano o vi rimandano (<span class="ci-ui" data-key="AttachmentReferencedBy">Mostrato o collegato in</span>)
con il testo alternativo o il testo del link che usano.

<Screenshot
  name="search/attachment"
  pending
  alt="La pagina del documento di un'immagine della documentazione di FastAPI: l'immagine, la scheda del file con apertura e download, e le pagine che la mostrano"
  marks={[
    {n: 1, region: 'preview'},
    {n: 2, region: 'card'},
    {n: 3, region: 'referenced-by'},
  ]}
/>

1. L'immagine stessa (solo per le immagini); selezionala per aprirla in una nuova scheda.
2. La scheda del file: nome, tipo e dimensione, <span class="ci-ui" data-key="AttachmentOpen">Apri</span> e
   <span class="ci-ui" data-key="AttachmentDownload">Scarica</span>.
3. <span class="ci-ui" data-key="AttachmentReferencedBy">Mostrato o collegato in</span>: ogni pagina che mostra l'immagine o rimanda al file,
   con la riga e il testo alternativo o il testo del link.

## Link di download {#download-links}

Un link di download apre il file senza accedere, ad esempio per passarlo al browser di un collega o a un agente IA:

- è valido per pochi minuti (impostazioni: 10 per impostazione predefinita, da 1 a 60);
- è legato all'utente che lo ha emesso — smette di funzionare quando quell'utente non può più leggere il progetto — e alla versione indicizzata del
  file: dopo che il file è stato indicizzato di nuovo con un altro contenuto, richiedi un nuovo link;
- ogni link emesso viene registrato nell'audit (`attachment.download-link-issued`), così come ogni download (`attachment.downloaded`); le anteprime
  inline di immagini e file PDF non vengono registrate, come l'apertura di un documento.

Nella pagina del documento, <span class="ci-ui" data-key="AttachmentIssueLink">Crea link di download</span> mostra il nuovo link con l'ora di scadenza e <span class="ci-ui" data-key="AttachmentCopyLink">Copia link</span> copia l'indirizzo completo.

<Screenshot
  name="search/attachment-link"
  pending
  alt="Un nuovo link di download con la scadenza e il pulsante per copiarlo"
/>

Le stesse azioni sono disponibili anche al di fuori dell'interfaccia utente:

| | HTTP API | CLI | MCP |
|---|---|---|---|
| Dettagli (formato, pagine, pagine che rimandano) | `GET /api/v1/documents/{id}/attachment` | `contextindex documents attachment <id>` | `get_document` (`attachment`) |
| Il file originale | `GET /api/v1/documents/{id}/file` (`?inline=true` per l'anteprima) | `contextindex documents download <id> [--output file]` | – |
| Un link di download | `POST /api/v1/documents/{id}/download-link` | `contextindex documents download-link <id>` | `get_document` (`downloadLink`) |
| Download con un link | `GET /api/v1/attachments/download?token=…` (senza credenziali) | – | – |

MCP non restituisce mai i byte grezzi di un file: `get_document` di un allegato restituisce il testo estratto, che cosa è (`attachment`: formato,
tipo di media, dimensione, pagine o diapositive, risoluzione dell'immagine) e un `downloadLink` di breve durata. Il link è assoluto quando il server
conosce il proprio indirizzo (`ContextIndex:PublicBaseUrl`, o la richiesta della sessione MCP remota); con il server MCP locale via stdio è relativo
al server web.

## Impostazioni {#settings}

Amministrazione → Impostazioni → <span class="ci-ui" data-key="Attachments">Allegati</span>:

| Impostazione | Predefinito | Intervallo |
|---|---|---|
| <span class="ci-ui" data-key="AttachmentsEnabled">Indicizza allegati</span> | attivo | disattivandolo, l'esecuzione successiva rimuove gli allegati indicizzati |
| File PDF, Word, PowerPoint, Excel, immagini: attivo/disattivo e <span class="ci-ui" data-key="AttachmentMaxSize">Dimensione massima</span> | attivo; 100, 50, 200, 50, 25 MB | da 1 MB a 4 GB |
| <span class="ci-ui" data-key="AttachmentsInCodeFolders">Anche nelle cartelle di codice</span> | disattivato | |
| <span class="ci-ui" data-key="AttachmentPdfEngineReader">Leggi i file PDF in un processo separato</span> | attivo | |
| <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Leggi i file Office con ContextIndex Engine</span> | attivo | |
| <span class="ci-ui" data-key="AttachmentTimeout">Limite di tempo per file</span> | 120 s | da 10 a 1800 s |
| <span class="ci-ui" data-key="AttachmentLinkMinutes">Validità dei link di download</span> | 10 min | da 1 a 60 min |

Si applica anche la dimensione massima dei file del server, del progetto e della cartella ([File di grandi dimensioni](large-files.md)): un
allegato viene indicizzato quando è al di sotto di entrambi i limiti. Ogni modifica delle impostazioni viene registrata nell'audit
(`settings.updated`). Dalla riga di comando:
`contextindex settings set --set attachmentPdfMaxMb=200 --set attachmentExcelEnabled=false`.

## File non indicizzati {#skipped-files}

Un allegato non viene mai ignorato in silenzio. Ognuno è elencato nella pagina dell'esecuzione e nella scheda della qualità del progetto con il
suo motivo:

| Motivo | Significato |
|---|---|
| <span class="ci-ui" data-key="FileLimitReason_encrypted">Protetto da password</span> | Un file PDF o Office che richiede una password (il suo contenuto è crittografato). |
| <span class="ci-ui" data-key="FileLimitReason_unreadable">Illeggibile</span> | Un file danneggiato o troncato, un file che non è ciò che dice la sua estensione, un contenitore sospetto (un file Office che si decomprimerebbe in più di 1 GB, o con un rapporto di compressione estremo: una *zip bomb*), o un'estrazione che ha richiesto più tempo del limite. |
| <span class="ci-ui" data-key="FileLimitReason_attachment-size">Allegato troppo grande</span> | Più grande della dimensione massima del suo tipo. |

Gli allegati molto lunghi vengono indicizzati in parte: al massimo 5.000 pagine, diapositive o fogli per file; l'esecuzione elenca questi file
con il limite applicato. Un file con più di 8 milioni di caratteri di testo o 2 milioni di celle di foglio di calcolo non viene indicizzato (i
lettori precedenti ne indicizzano la prima parte). I file vengono letti come flusso (con una copia in
un file temporaneo quando la sorgente non consente l'accesso casuale, ad esempio un grande blob Git), quindi la memoria resta limitata qualunque sia
la loro dimensione.
