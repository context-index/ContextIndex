---
title: "Guide du développeur"
description: "Compilez, exécutez, testez et étendez ContextIndex : par où commencer en tant que nouveau développeur, les pages de ce guide et où trouver les anciennes notes destinées aux développeurs dans docs/."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Le guide du développeur s'adresse aux personnes qui compilent, modifient, testent ou publient ContextIndex. Les utilisateurs et les
administrateurs trouveront les sujets qui les concernent dans le [guide de l'utilisateur](../user-guide/index.md) et dans [Administration](../administration/index.md) ; les sections de référence
([CLI](../cli/index.md), [MCP](../mcp/index.md), [API HTTP](../http-api/index.md)) s'adressent aux deux publics.

## Par où commencer {#where-to-start}

1. **[Exécuter depuis Visual Studio](developer-guide/visual-studio)** : d'un dépôt fraîchement cloné à une instance de ContextIndex en cours d'exécution, les projets exécutables, les ports, le répertoire
   de données, Debug et Release.
2. **[Architecture](./architecture.md)** : les projets et leurs dépendances, le routage du stockage, le pipeline d'indexation, l'environnement d'exécution du chat,
   MCP, l'API et l'hôte de plugins.
3. **[Tests](./testing.md)** : les quatre suites, les variables d'activation des tests optionnels et la politique relative aux tests instables.
4. **[Contributions et versions](./contributing.md)** : la licence et l'accord de contribution, le processus de travail, la gestion des versions et le pipeline
   Release.

## Les pages de ce guide {#pages}

| Page | Consultez-la lorsque vous … |
|---|---|
| [Exécuter depuis Visual Studio](developer-guide/visual-studio) | configurez la solution, démarrez l'application web, l'AppHost Aspire, la CLI ou le fournisseur d'identité de test. |
| [Architecture](./architecture.md) | avez besoin d'une vue d'ensemble du code : modules, hôtes, services en arrière-plan, stockage, pipeline, recherche et graphe, chat, MCP, plugins, notifications. |
| [Analyseurs et langages](./analyzers.md) | travaillez sur un analyseur ou devez savoir ce que ContextIndex extrait d'un langage. |
| [Tests](./testing.md) | exécutez, écrivez ou déboguez des tests, ou configurez PostgreSQL, les modèles ou le GPU pour les suites optionnelles. |
| [Migrations de base de données](./database-migrations.md) | modifiez le schéma de gestion (EF Core, les deux fournisseurs) ou le schéma de connaissances. |
| [Protocole de synchronisation de l'agent client](./client-agent-protocol.md) | travaillez sur l'agent client ou sa partie serveur : sessions, manifestes, paquets, envois reprenables, reprise par un autre appareil, quotas, nettoyage. |
| [Localisation](./localization.md) | ajoutez ou modifiez un texte de l'interface, une langue ou le comportement de droite à gauche. |
| [Système de conception](./design-system.md) | créez ou modifiez des composants d'interface : tokens, composants, thèmes, Content Security Policy. |
| [Documentation et captures d'écran](./documentation.md) | rédigez des pages de ce site ou régénérez ses captures d'écran et les images du README. |
| [Contributions et versions](./contributing.md) | ouvrez une pull request, signez l'accord de contribution ou publiez une version bêta ou stable. |

## Où trouver les anciennes notes de `docs/` {#former-notes}

Les notes Markdown qui se trouvaient dans `docs/` à la racine du dépôt ont été déplacées vers ce site. Les fichiers encore mentionnés dans le code, les scripts, les tests ou
les textes du produit sont conservés sous forme de renvois d'une ligne ; les autres ont été supprimés.

| Ancien fichier | Désormais |
|---|---|
| `ARCHITECTURE.md`, `GRAPH.md` (fonctionnement interne) | [Architecture](./architecture.md) |
| `ANALYZERS.md` | [Analyseurs et langages](./analyzers.md) |
| `LOCALIZATION.md` | [Localisation](./localization.md) |
| `design-system.md` | [Système de conception](./design-system.md) |
| `RELEASING.md`, `VERSIONING.md` | [Contributions et versions](./contributing.md) |
| « Ajouter une modification de schéma » dans `UPGRADING.md`, les parties de `DATABASE.md` consacrées aux migrations | [Migrations de base de données](./database-migrations.md) |
| Couverture des tests de sécurité dans `SECURITY.md` | [Tests](./testing.md#security-regression-tests) |
| « Pour les développeurs » dans `NOTIFICATIONS.md` | [Architecture : notifications pour les développeurs](./architecture.md#notifications-for-developers) |
| `MCP.md` | [MCP](../mcp/index.md), [Référence des outils](../mcp/tools.md), [MCP à distance](../mcp/remote-mcp.md), [`contextindex mcp`](../cli/mcp.md) |
| `API.md` | [API HTTP](../http-api/index.md) et la référence à l'adresse `/api/docs` d'une instance |
| `UPGRADING.md`, `DEPLOYMENT.md` | [Installation](../installation/index.md) et [Mise à niveau](../installation/upgrading.md) ; les commandes dans [`migrate`](../cli/migrate.md) et [`backup`](../cli/backup.md) |
| `CONFIGURATION.md`, `DATABASE.md`, `SECURITY.md`, `OBSERVABILITY.md`, `NOTIFICATIONS.md`, `UPDATES.md`, les parties de `PLUGINS.md` destinées aux administrateurs | [Administration](../administration/index.md) |
| `CHAT.md`, `EMBEDDINGS.md`, l'interface utilisateur de `GRAPH.md` | [Guide de l'utilisateur](../user-guide/index.md) : [Chat IA](../user-guide/ai-chat.mdx), [Modèles d'IA locaux](user-guide/local-ai-models), [Modèles et embeddings](../user-guide/models-and-embeddings.mdx), [Explorateur de graphes](../user-guide/graph-explorer.mdx) |

`docs/brand` (logos) et `docs/images/showcase` (les images du README) restent à leur emplacement actuel.

## Pages connexes {#related-pages}

- [Premiers pas](../getting-started/index.md)
- [Référence de la CLI](../cli/index.md)
- [Dépannage](../troubleshooting/index.md)
