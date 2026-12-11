---
title: "Premiers pas"
description: "Commencez ici : découvrez ce que fait ContextIndex, les exigences pour votre machine et le parcours du téléchargement à la première recherche et au premier agent de programmation connecté."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Cette section vous guide de zéro à une installation opérationnelle : un projet est indexé, vous y avez effectué une recherche et votre agent de programmation
interroge ContextIndex au lieu de lire vos fichiers un par un.

## Le parcours {#the-path}

| Étape | Page | Durée |
|---|---|---|
| 1. Découvrez ce qu'est ContextIndex et ce qu'il fait de vos fichiers | [Qu'est-ce que ContextIndex ?](./getting-started/what-is-contextindex) | 3 minutes |
| 2. Vérifiez que votre machine convient | [Configuration requise](./getting-started/system-requirements) | 2 minutes |
| 3. Téléchargez, démarrez, créez l'administrateur, indexez un projet, effectuez une recherche, connectez un agent | [Démarrage rapide](./getting-started/quick-start) | 5 à 10 minutes plus l'indexation |
| 4. La page de configuration en détail : SQLite ou PostgreSQL, le jeton de configuration | [Configuration au premier démarrage](./getting-started/first-run-setup) | selon les besoins |
| 5. Apprenez les termes utilisés partout : projets, dossiers sources, fragments, embeddings, entités | [Concepts et glossaire](./getting-started/concepts) | 5 minutes |

## Quelle installation choisir ? {#which-installation}

| Situation | Installation | Base de données |
|---|---|---|
| Votre propre PC Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) (par défaut) |
| Votre propre poste de travail Linux | [Linux](./installation/linux) | SQLite |
| Un Mac avec Apple Silicon | [macOS](./installation/macos) | SQLite |
| Des conteneurs, ou un essai rapide sans rien installer | [Docker](./installation/docker) | SQLite, ou PostgreSQL avec la surcouche |
| Un serveur pour une équipe | [Linux](./installation/linux) ou [Docker](./installation/docker), mode Central | [PostgreSQL avec pgvector](./installation/postgresql) |

Toutes les installations offrent les mêmes fonctionnalités. Seule l'accélération GPU du chat IA local dépend de la plateforme (Windows et Linux sur
x64 ; consultez la [configuration requise](./getting-started/system-requirements#gpu-optional)).

## Après le démarrage {#after-the-start}

- [Le guide utilisateur](./user-guide) explique chaque écran de l'interface web.
- [Administration et configuration](./administration) couvre les utilisateurs, la connexion, les bases de données, les paramètres et la sécurité.
- [Le dépannage](./troubleshooting) répertorie les problèmes par message et par symptôme.
