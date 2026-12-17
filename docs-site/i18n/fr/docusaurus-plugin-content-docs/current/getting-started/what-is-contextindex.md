---
title: "Qu'est-ce que ContextIndex ?"
description: "Un moteur de connaissances conçu pour fonctionner hors ligne, qui indexe votre code et votre documentation et répond à vos agents de programmation avec des preuves issues des sources."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import ThemedImage from '@theme/ThemedImage';
import useBaseUrl from '@docusaurus/useBaseUrl';

ContextIndex est un **moteur de connaissances et de contexte pour les projets logiciels**. Il lit votre code source, votre documentation et votre configuration
dans des dossiers et des dépôts Git, construit un index consultable et un graphe de connaissances à partir de ces éléments, et répond aux questions les concernant :
dans l'interface web, via une API HTTP, en ligne de commande et par le **Model Context Protocol (MCP)**, l'interface que les agents de programmation
tels que Claude Code, VS Code ou Cursor utilisent pour appeler des outils.

Au lieu de lire des milliers de fichiers, un agent peut demander *« Quelles applications, quels services, quelles tables et quels déclencheurs risquent d'être affectés si je
modifie la table Orders ? »* et obtenir une réponse regroupée avec les chemins de dépendance, un degré de certitude pour chaque relation, ainsi que le fichier et
la ligne exacts dont elle provient.

Tout fonctionne sur votre propre machine ou votre propre serveur. Aucun service cloud ni compte n'est nécessaire. Le réseau est utilisé uniquement lorsque vous
téléchargez un modèle, utilisez la recherche web facultative du chat IA ou envoyez les statistiques d'utilisation anonymes, ainsi que pour la vérification des mises à jour (activée
par défaut, une requête par jour à GitHub sans données d'installation ; les administrateurs peuvent la désactiver).

## Ce que fait ContextIndex {#what-it-does}

| Domaine | Fonctionnalités | En savoir plus |
|---|---|---|
| **Indexation** | Un nombre quelconque de dossiers et de dépôts Git en lecture seule par projet : documentation (Markdown, texte, HTML et diagrammes SVG, Mermaid), code (C#, SQL et Dart/Flutter avec des analyseurs sémantiques ; TypeScript, JavaScript, Python, Java, Kotlin, Go, Rust, PHP, Ruby, Swift, C/C++, shell, PowerShell et d'autres langages avec un analyseur structurel) et configuration (YAML, JSON, TOML, INI, Dockerfiles, Makefiles, manifestes de compilation). Indexation incrémentielle : seuls les fichiers modifiés sont relus. | [Projets](../user-guide/projects), [Tâches d'indexation](../user-guide/indexing-jobs) |
| **Recherche** | Recherche hybride : recherche par mots-clés (BM25) et recherche sémantique sur des embeddings locaux, fusionnées en un classement unique, avec des filtres par projet, type, branche et chemin, et des extraits avec numéros de ligne. | [Recherche](../user-guide/search) |
| **Graphe de connaissances** | Applications, services, classes, méthodes, points de terminaison, tables, colonnes, clés, déclencheurs, procédures et leurs relations, chacune avec un degré de certitude : *vérifiée*, *documentée*, *déduite* ou *inconnue*. | [Explorateur de connaissances](../user-guide/knowledge-explorer), [Explorateur d'architecture et de graphes](../user-guide/graph-explorer) |
| **Analyse d'impact** | Les éléments susceptibles d'être affectés par la modification d'une entité, en amont et en aval, y compris entre projets, avec les chemins, les cycles et un diagramme Mermaid. | [Analyse d'impact](../user-guide/impact-analysis) |
| **Chat IA** (facultatif, activé par défaut ; nécessite un modèle téléchargé) | Réponses d'un modèle de langage local (llama.cpp, sur le CPU ou sur un GPU via Vulkan), fondées sur les preuves indexées, avec des citations validées. | [Chat IA](../user-guide/ai-chat), [Modèles d'IA locaux](../user-guide/local-ai-models) |
| **Serveur MCP** | Des outils en lecture seule pour les agents de programmation : recherche, documents, tables, entités, relations, dépendances, impact, architecture, structure du projet, état de l'indexation, utilisation des jetons et données des plugins, avec des sources numérotées et cliquables. En local via stdio, à distance via HTTP avec une clé d'API ou OAuth. | [MCP](../mcp/), [Connecter un client](../mcp/connect-a-client) |
| **API HTTP et CLI** | Une API REST versionnée avec une documentation interactive à l'adresse `/api/docs`, et l'outil en ligne de commande `contextindex` pour l'indexation, la recherche, les utilisateurs, les modèles, les sauvegardes et les migrations. | [API HTTP](../http-api/), [Référence de la CLI](../cli/) |
| **Serveur d'équipe** | Mode Central derrière HTTPS, PostgreSQL avec pgvector, connexion d'entreprise (OpenID Connect), rôles et autorisations par projet, clés d'API, journal d'audit, supervision et notifications. | [Modes de déploiement](../administration/deployment-modes) |

L'interface web est disponible en neuf langues (anglais, allemand, français, espagnol, italien, portugais, turc, grec et arabe)
avec un thème clair ; le thème sombre est le plugin [Dark Mode](../plugins/dark-mode.mdx), gratuit depuis le catalogue de plugins.

## Ce que ContextIndex ne fait pas {#what-it-does-not-do}

- **Il ne modifie jamais vos sources.** Les dossiers et les dépôts sont uniquement lus. ContextIndex écrit uniquement dans ses propres bases de données et dans son
  [répertoire de données](../administration/data-directory).
- **Il ne fait pas de suppositions sans les signaler.** Une relation trouvée par un analyseur syntaxique ou un compilateur est *vérifiée* ; une relation énoncée dans la documentation est
  *documentée* ; une supposition fondée sur les noms est *déduite* et n'est affichée que si vous le demandez. Les références qui ne peuvent pas être résolues sont
  signalées comme non résolues.
- **Il n'indexe pas les secrets.** Les fichiers `.env`, les clés privées, les certificats, les fichiers d'identifiants et les fichiers similaires ne sont jamais indexés,
  quels que soient les paramètres du dossier.
- **Il n'a pas besoin du cloud.** Les modèles d'embedding et les modèles de chat fonctionnent localement. Chaque connexion sortante est déclenchée par vous ou peut être
  désactivée : téléchargements de modèles, recherche de mises à jour (activée par défaut ; les administrateurs la désactivent sous **Administration → Mises à jour**), recherche
  web du chat IA et
  statistiques d'utilisation anonymes (une option de la configuration au premier démarrage, accessible ensuite sous **Administration → Statistiques d'utilisation**).

## Comment les composants s'articulent {#how-the-parts-fit-together}

<ThemedImage
  alt="Fonctionnement de ContextIndex : votre code, votre documentation et vos schémas de base de données sont analysés, vectorisés et indexés dans un graphe de connaissances sur votre machine ; vous et les agents de programmation IA (via MCP et l'API HTTP) obtenez des réponses dont les sources sont citées au fichier et à la ligne près."
  sources={{
    light: useBaseUrl('/img/diagrams/how-it-works-light.svg'),
    dark: useBaseUrl('/img/diagrams/how-it-works-dark.svg'),
  }}
/>

ContextIndex se compose de deux programmes :

- **L'hôte web** (`ContextIndex.Web`) : l'interface web, l'API HTTP, le point de terminaison MCP distant (`/mcp`) et l'indexation
  en arrière-plan. Par défaut, il écoute sur `http://127.0.0.1:5184`, accessible uniquement depuis la même machine.
- **L'outil en ligne de commande** (`contextindex`) : l'indexation, la recherche et l'administration dans un terminal, ainsi que le **serveur MCP local**
  (`contextindex mcp`) qu'un agent de programmation démarre lui-même via stdio.

Les deux utilisent le même répertoire de données et les mêmes bases de données. Les termes utilisés dans cette documentation sont expliqués dans
[Concepts et glossaire](./concepts).

## À qui s'adresse ContextIndex {#who-it-is-for}

| Votre situation | Configuration type |
|---|---|
| Vous développez sur votre propre machine | L'archive de version, SQLite, le mode Local. Votre agent de programmation démarre `contextindex mcp`. |
| Vous travaillez en équipe | Un serveur central en mode Central derrière HTTPS, PostgreSQL avec pgvector, connexion d'entreprise, MCP distant avec des clés d'API. |
| Vous évaluez ContextIndex | L'archive de version ou Docker Compose avec SQLite et un ou deux de vos dépôts. |

## Étapes suivantes {#next-steps}

- [Configuration requise](./system-requirements) : ce dont votre machine a besoin.
- [Démarrage rapide](./quick-start) : du téléchargement à la première recherche et au premier agent de programmation connecté.
- [Installation](../installation/) : chaque plateforme en détail.
