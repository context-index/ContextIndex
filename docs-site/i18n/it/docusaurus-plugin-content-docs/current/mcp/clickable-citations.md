---
title: Fonti cliccabili negli assistenti di programmazione
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

import Screenshot from '@site/src/components/Screenshot';

In Claude Code o Codex CLI chiedi fonti numerate e apri il collegamento al file e alla riga nella risposta del terminale. In Cursor o VS Code Copilot apri il collegamento nella chat. Il terminale o l’editor decide come aprire il file e se posizionarsi sulla riga indicata. Un client che visualizza le risorse MCP può aprire direttamente il passaggio indicizzato.

Se il client comunica le cartelle di lavoro, ContextIndex associa la fonte a una copia locale. In assenza dei metadati del repository può bastare un nome di cartella univoco. Senza corrispondenze, il collegamento al pannello apre le righe indicizzate. Per ottenere questo collegamento con stdio imposta `ContextIndex:PublicBaseUrl`.

Nel profilo scegli il file locale, il pannello di controllo o entrambi (impostazione predefinita). HTTP usa la scelta salvata. Stdio offre entrambe le destinazioni. Il prompt `cite_sources` richiede collegamenti Markdown numerati.

<Screenshot name="profile/citation-links" alt="Collegamenti alle fonti negli assistenti di programmazione" />

Con stdio, `changedSinceIndexing` indica che sono cambiati sia il commit sia le righe citate. Con `deletedLocally` il collegamento locale viene omesso. HTTP indica `unverified` perché la copia si trova sul computer del client.

[Collega il client](./connect-a-client.md)
