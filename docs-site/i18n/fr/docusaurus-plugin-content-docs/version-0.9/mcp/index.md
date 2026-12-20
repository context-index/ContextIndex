---
title: MCP
description: Comment ContextIndex fournit aux agents de programmation des connaissances sur les projets via le Model Context Protocol, localement sur stdio ou à distance sur Streamable HTTP, avec des outils intégrés en lecture seule.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex est un **serveur MCP**. Un agent de programmation (Claude Code, Codex CLI, GitHub Copilot dans VS Code, Cursor et tout autre
client MCP) s'y connecte et appelle ses outils au lieu de lire des milliers de fichiers : recherche hybride avec références aux lignes, documents
complets, tables de base de données, relations entre entités, traces de dépendances, analyse d'impact, architecture et structure du projet.

Les mêmes outils intégrés (répertoriés dans la [référence des outils](./tools.md)) sont proposés sur deux transports. Ils sont en **lecture seule** : aucun
outil intégré ne peut modifier un fichier source, la documentation, l'historique Git, l'index ou la configuration de ContextIndex. Des outils de plugins
qui modifient des données ne sont possibles que sur `/mcp`, après leur activation par un administrateur et avec la portée `mcp:write` ; voir
[Outils des plugins](./tools.md#plugin-tools).

## En local ou à distance {#local-or-remote}

| | Local (stdio) | Distant (Streamable HTTP) |
|---|---|---|
| Fonctionnement | L'agent lance `contextindex mcp`, une commande de la [CLI](../cli/mcp.md), en tant que processus enfant et communique avec lui via stdin et stdout | L'agent se connecte à `http(s)://<host>/mcp` sur un hôte web ContextIndex en cours d'exécution |
| Emplacement | Sur la machine où s'exécute l'agent, à côté de l'index (le répertoire de données) | Toute machine pouvant accéder au serveur |
| Authentification | Aucune : toute personne pouvant lire le répertoire de données peut lire tous les projets qu'il contient | Une [clé d'API](./remote-mcp.md#api-keys) ou un [jeton d'accès OAuth](./remote-mcp.md#oauth) d'un utilisateur |
| Visibilité | Tous les projets activés de l'index local | Les projets activés que l'utilisateur peut lire (une clé d'API peut être limitée davantage à certains projets) |
| Base de données | Ouvre l'index en lecture seule ; ne crée, ne met à niveau et ne modifie jamais de base de données | La connexion propre à l'hôte web |
| Limitation du débit | Aucune | Seau de jetons par clé d'API, utilisateur ou adresse (`RemoteMcp:RequestsPerMinute`, valeur par défaut 240) |
| Analyse | Les appels d'outils sont enregistrés avec le transport `stdio` et l'appelant `local` | Les appels d'outils sont enregistrés avec le transport `http` et l'utilisateur, l'identifiant de la clé d'API ou l'identifiant du client OAuth |
| Utilisation courante | La machine personnelle d'un développeur avec ContextIndex installé localement | Un serveur d'équipe (mode Central) ou un conteneur |

Les deux transports proposent les mêmes outils avec les mêmes arguments et résultats ; la [référence des outils](./tools.md) s'applique aux deux. Ils peuvent
être utilisés simultanément : plusieurs agents peuvent exécuter leur propre serveur stdio pendant que l'hôte web dessert `/mcp`.

:::tip[Lequel choisir ?]

Si ContextIndex s'exécute sur votre ordinateur, utilisez le **transport local (stdio)** : aucune clé, aucun réseau, rien à configurer hormis la commande. Si
ContextIndex s'exécute sur un serveur, dans Docker ou pour une équipe, utilisez le **transport distant (HTTP)** avec une clé d'API, ou OAuth si votre client le prend en charge.
La page [Connecter un agent de programmation](./connect-a-client.md) fournit une configuration prête à l'emploi pour chaque client.

:::

## Ce que le serveur indique à l'agent {#what-the-server-tells-the-agent}

Lorsqu'un client se connecte (`initialize`), ContextIndex indique :

| Champ | Valeur |
|---|---|
| `serverInfo.name` | `contextindex` |
| `serverInfo.version` | La version du produit, identique à celle de `contextindex --version` et de l'interface web (par exemple `0.9.0-beta.1`) |
| `capabilities` | `tools`, `prompts`, `resources` et `logging` : le prompt `cite_sources` et le modèle de ressource des passages cités, voir [Prompt et ressources](./tools.md#prompt-and-resources). |
| `instructions` | Les instructions du serveur ci-dessous. La plupart des agents les ajoutent à leur prompt système. |

Les instructions du serveur, mot pour mot :

> ContextIndex provides read-only, source-backed knowledge about indexed software projects (documentation, source code, database
> schemas and their relationships). For questions about ContextIndex itself (its dashboard, settings and features)
> call search_documentation first and do not guess a feature it does not describe. For the indexed projects
> start with search_knowledge; open full text with get_document; use get_table_details,
> get_entity_relationships, trace_dependencies and analyze_impact for structural questions. For sub-projects, solutions, workspaces,
> modules, layers and how a project is organized call get_project_structure (get_project_information lists source folders, not
> sub-projects). For one value of a large JSON file call get_json_value with its JSON Pointer (e.g. /cases/12/result) instead of
> reading the whole document. Cite numbered sources in evidence order. Use the supplied clickable file:line Markdown links, preferring
> the local file when available, then the indexed dashboard. Relationship certainty: verified (proven by a parser/compiler),
> documented (stated in documentation), inferred (potential; only when includeInferred=true).

Chaque outil intégré porte les annotations MCP `readOnlyHint: true`, `destructiveHint: false`, `idempotentHint: true` et
`openWorldHint: false`. Les clients qui demandent une confirmation avant d'exécuter des outils d'« écriture » peuvent donc les laisser s'exécuter sans demande de confirmation.

### Versions du protocole et détails des transports {#protocol-versions}

Les clients utilisant `initialize` peuvent ouvrir une session HTTP pour les dossiers de travail. À partir de la version 2026-07-28 du protocole, HTTP fonctionne sans état. [Sources cliquables dans les assistants de programmation](./clickable-citations.md)

- la requête doit accepter à la fois `application/json` et `text/event-stream`, sinon la réponse est `406 Not Acceptable` ;
- les réponses portent `Cache-Control: no-store` (le flux : `no-cache,no-store`).

## Ce qu'il ne fait jamais {#what-it-never-does}

- **Aucune écriture par les outils intégrés.** Aucun outil intégré ne modifie les fichiers sources, la documentation, l'historique Git, l'index, les paramètres, les utilisateurs ou
  les clés ; seuls les [outils de plugins](./tools.md#plugin-tools) activés avec la portée `mcp:write` peuvent modifier des données. L'indexation, la
  configuration des projets et l'administration sont disponibles uniquement dans l'interface web, via l'API HTTP (avec une session de navigateur) et dans la CLI.
- **Rien en dehors de l'index.** Les outils renvoient ce qui a été indexé. Ils n'ouvrent pas de fichiers arbitraires, n'exécutent pas de commandes et n'accèdent pas au réseau.
- **Ni chat ni modèles.** MCP n'expose ni le chat IA ni l'administration des modèles.
- **Aucun secret.** Les résultats ne contiennent jamais de clés d'API, de jetons ou de chaînes de connexion. Les chemins des dossiers sources sur le serveur sont visibles uniquement par
  les appelants autorisés à gérer le projet ; les clés d'API, les jetons OAuth et le serveur stdio local n'y donnent jamais accès.
- **Aucune information sur les autres projets.** Les résultats se limitent aux projets que l'appelant peut lire. Un projet que l'appelant ne peut pas
  lire est signalé exactement comme un projet inexistant : <span class="ci-msg">Project '…' was not found or you do not have access
  to it.</span>
- **Aucun argument conservé.** L'analyse MCP enregistre le nom de l'outil, la durée, le résultat de l'appel et les tailles, jamais les arguments ni les résultats renvoyés.
- **Le serveur local ne modifie jamais une base de données.** `contextindex mcp` refuse de démarrer lorsque la base de données est absente ou plus ancienne que le
  programme ; consultez [contextindex mcp](../cli/mcp.md).

## Certitude et connaissances locales en bref {#certainty}

Chaque entité et chaque relation d'un résultat porte un **niveau de certitude** :

| Certitude | Signification | Inclus par défaut |
|---|---|---|
| `verified` | Prouvé par un analyseur ou un compilateur à partir d'un artefact source (une contrainte DDL, un symbole C# résolu, un manifeste de compilation) | Oui |
| `documented` | Énoncé explicitement dans la documentation (tableaux structurés, diagrammes, métadonnées d'en-tête, liens) | Oui |
| `inferred` | Déduit par heuristique (correspondances de noms, mentions dans le texte, conventions de nommage) : une relation potentielle uniquement | Non : passez `includeInferred=true` ou `minimumCertainty=inferred` |
| `unknown` | La cible n'a pas pu être déterminée (une référence non résolue ou ambiguë) | Non : signalé sous forme de références non résolues |

Les preuves indiquent également l'origine d'un fait : `scope` (une copie de travail `local` ou une source `approved`), les valeurs Git `branch` et `commit`,
et `uncommitted` pour les fichiers comportant des modifications locales. Les agents qui doivent s'appuyer sur des connaissances vérifiées passent `approvedOnly=true` et/ou
`committedOnly=true`. La [référence des outils](./tools.md#common-filters) explique ces filtres.

## Cas d'utilisation {#use-cases}

- **Avant de modifier une table :** « Quelles applications, quels services, quelles tables et quels déclencheurs peuvent être affectés si je modifie la table Orders ? »
  L'agent appelle `analyze_impact` et obtient une réponse regroupée avec les chemins de dépendance, le niveau de certitude et les références aux fichiers et aux lignes.
- **Prise en main :** « Comment ce dépôt est-il organisé, et qu'est-ce qui dépend du module de facturation ? » → `get_project_structure`,
  `get_architecture_map`, `trace_dependencies`.
- **Réponses étayées :** l'agent effectue une recherche avec `search_knowledge`, ouvre les lignes citées avec `get_document` et les cite
  au lieu de deviner.
- **Plusieurs dépôts :** une instance de ContextIndex contient de nombreux projets, chacun dans sa propre base de données ; `search_knowledge` effectue une recherche dans tous les projets
  à la fois et indique le projet d'origine de chaque résultat.

## Pages connexes {#related-pages}

- [Connecter un agent de programmation](./connect-a-client.md) : configuration pour chaque client.
- [MCP distant sur HTTP](./remote-mcp.md) : clés d'API, OAuth, limites et erreurs.
- [Référence des outils](./tools.md) : chaque outil, argument et champ de résultat.
- [contextindex mcp](../cli/mcp.md) : le serveur stdio local.
- [Analyse MCP](../user-guide/mcp-analytics.mdx) : qui appelle quel outil, à quelle fréquence et avec quelle rapidité.
