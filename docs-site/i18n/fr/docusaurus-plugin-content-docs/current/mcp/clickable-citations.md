---
title: Sources cliquables dans les assistants de programmation
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

Dans Claude Code ou Codex CLI, demandez des sources numérotées et ouvrez le lien vers le fichier et la ligne dans la réponse du terminal. Dans Cursor ou VS Code Copilot, ouvrez le lien dans la conversation. Le terminal ou l’éditeur détermine comment ouvrir le fichier et si la ligne est sélectionnée. Un client qui affiche les ressources MCP peut ouvrir directement le passage indexé.

Si le client communique ses dossiers de travail, ContextIndex associe la source à une copie locale. En l’absence de métadonnées du dépôt, un nom de dossier unique peut suffire. Sans correspondance, le lien du tableau de bord ouvre les lignes indexées. Pour obtenir ce lien avec stdio, définissez `ContextIndex:PublicBaseUrl`.

Sur votre profil, choisissez le fichier local, le tableau de bord ou les deux (par défaut). HTTP utilise le choix enregistré. Stdio propose les deux destinations. L’invite `cite_sources` demande des liens Markdown numérotés.

<Screenshot name="profile/citation-links" alt="Liens vers les sources dans les assistants de programmation" />

Avec stdio, `changedSinceIndexing` indique que le commit et les lignes citées ont changé. Avec `deletedLocally`, le lien local disparaît. HTTP indique `unverified` car la copie se trouve sur la machine cliente.

[Connecter le client](./connect-a-client.md)
