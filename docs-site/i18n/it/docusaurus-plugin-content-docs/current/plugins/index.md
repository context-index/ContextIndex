---
title: "Plugin"
description: "I plugin di ContextIndex, una pagina ciascuno: che cosa aggiunge ognuno, se è gratuito, che cosa richiede, come installarlo dal catalogo dei plugin, le sue impostazioni e che cosa è stato misurato."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex funziona senza alcun plugin. I **plugin di ContextIndex** aggiungono l’accelerazione hardware
e il tema scuro. Sono pubblicati da ContextIndex, firmati con la sua chiave di
editore e rilasciati con ogni versione di ContextIndex con esattamente la stessa versione
([allineamento delle versioni](../administration/plugins.mdx#version-lockstep)).

Come i plugin vengono caricati, approvati, concessi in licenza e collegati ai punti di estensione è il sistema dei plugin stesso, descritto
in Amministrazione: [Plugin](../administration/plugins.mdx), [Dati dei plugin](../administration/plugin-data.mdx) e
[Pagine, schede e temi dei plugin](../administration/plugin-ui.mdx).

Per vedere il passo successivo per un plugin installato, esegui `contextindex plugins status <plugin-id>`.

Apri il nome di un plugin per consultarne la panoramica, le autorizzazioni, la licenza, i dati e i dettagli tecnici.

Cerca per nome, editore o contributo. Usa i filtri per trovare i plugin che richiedono attenzione e apri la prossima azione nella riga. Usa il pulsante di caricamento per installare un pacchetto.

## I plugin {#the-plugins}

| Plugin | Che cosa aggiunge |
|---|---|
| [Accelerazione NVIDIA](./nvidia-acceleration.mdx) | CUDA e TensorRT for RTX di NVIDIA per i modelli di embedding, la build CUDA di llama.cpp per i modelli di chat. |
| [Accelerazione AMD](./amd-acceleration.mdx) | MIGraphX di AMD per i modelli di embedding sulle GPU Radeon. |
| [Accelerazione Intel](./intel-acceleration.mdx) | OpenVINO di Intel per i modelli di embedding sulle GPU Intel. |
| [Dark Mode](./dark-mode.mdx) | Il tema scuro di ContextIndex. |

[Supporto GPU per sistema operativo](./gpu-support.mdx) · [Rapporto sulle prestazioni](https://performance.contextindex.ch/it/)

Ogni pagina inizia con la stessa panoramica (**In breve**): compatibilità, installazione, impostazioni, misure e
statistiche di utilizzo.

## Installare dal catalogo dei plugin {#install}

1. Apri [<span class="ci-ui" data-key="PluginStoreTitle">Store dei plugin</span>](../administration/plugin-store.mdx) e cerca il plugin per nome o ID. Verifica che il server soddisfi i requisiti del pacchetto.
2. Seleziona <span class="ci-ui" data-key="PluginCatalogInstall">Installa</span>. Prima di scaricare, leggi le [condizioni dei plugin gratuiti](../administration/plugins.mdx#free-plugin-terms) se vengono mostrate.
3. Controlla editore, autorizzazioni e pacchetto, quindi seleziona <span class="ci-ui" data-key="PluginApprove">Approva</span>. Per un plugin che richiede una propria licenza, aggiungi la [licenza](../administration/plugins.mdx#licenses).
4. In <span class="ci-ui" data-key="PluginFeatures">Funzionalità</span>, attiva le funzionalità elencate nella pagina del plugin.

Lo stesso funziona con un pacchetto caricato e con la CLI (`contextindex plugins catalog-plugins`,
`contextindex plugins catalog-install <plugin-id>`); vedi [CLI: plugins](../cli/plugins.md).

## Plugin gratuiti e licenze {#pricing}

- I **plugin gratuiti** (i pacchetti di accelerazione e Dark Mode) non costano nulla. Prima dell’installazione confermi le
  [condizioni per i plugin gratuiti](../administration/plugins.mdx#free-plugin-terms); la conferma è salvata con il record di installazione.
  Ricevono automaticamente una [licenza gratuita per questo computer](../administration/plugins.mdx#free-licence), uso commerciale
  incluso; senza di essa restano inattivi.
- Gli **altri plugin** richiedono una propria licenza; alcuni offrono una licenza **Personal** gratuita per uso non commerciale.
- Senza una licenza utilizzabile un plugin di questo tipo non fa nulla: ContextIndex si comporta come senza di esso.

## Statistiche di utilizzo {#usage-statistics}

Quando le statistiche di utilizzo anonime sono attive, i plugin di ContextIndex contano il loro utilizzo come `feature:plugin.<plugin>.*`:
solo conteggi e classi, mai nomi, testi, percorsi o utenti ([Contatori dei plugin](../administration/usage-statistics.mdx#plugin-meters)).

Dopo l’approvazione, lo stato indica se il plugin è pronto, richiede una licenza o un riavvio.

Filtra per pacchetti installati o aggiornamenti disponibili. Dopo l’installazione, verifica e approva il pacchetto nello stesso pannello laterale.

[Estensioni del codice](../administration/settings.mdx#analyzer-registry) · [Hardware](../user-guide/local-ai-models.mdx#gpu-acceleration) · [Spazi vettoriali](../user-guide/projects.mdx#vector-spaces)
