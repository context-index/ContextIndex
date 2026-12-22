---
title: "contextindex mcp"
description: "Le serveur MCP local en lecture seule sur stdio : son fonctionnement, ses prérequis, son démarrage par un agent de programmation et la signification de ses messages."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex mcp` exécute le **serveur MCP local** : il utilise le protocole Model Context Protocol sur **stdin et stdout**, afin qu'un agent de programmation
(Claude Code, Codex CLI, VS Code, Cursor et d'autres) puisse le démarrer comme processus enfant et interroger l'index local. Il propose le
même ensemble d'outils que le point de terminaison distant `/mcp` de l'application web, sans connexion réseau, clé d'API ni connexion à un compte.

```text
contextindex mcp [--data <data-directory>]
```

La commande n'a aucune option propre. En général, vous ne l'exécutez pas vous-même dans un terminal : l'agent la démarre et communique avec elle.

## Fonctionnement {#what-it-does}

| Aspect | Comportement |
|---|---|
| Transport | stdio. **stdout transporte uniquement le protocole** ; chaque ligne de journal est envoyée sur stderr. |
| Nom du serveur | `contextindex`, avec la version du produit (identique à celle de `contextindex --version`). |
| Outils | Les outils intégrés en lecture seule de la [référence des outils](../mcp/tools.md) : `search_documentation`, `search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`, `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`, `get_project_information`, `get_indexing_status`, `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`, `get_token_usage_summary`, `get_build_state`, `list_ui_contributions`, `list_plugin_data`, `export_plugin_data`. Chaque outil intégré est annoté comme étant en lecture seule, non destructif, idempotent et limité à un monde fermé. Les outils en lecture seule des plugins activés s'y ajoutent ; les outils de plugins qui modifient des données ne sont jamais proposés sur stdio. |
| Prompt et ressources | Le prompt `cite_sources` et le modèle de ressource des passages cités (`contextindex://project/{projectId}/file/{+path}`) ; voir [Prompt et ressources](../mcp/tools.md#prompt-and-resources). |
| Accès | Un **lecteur local** : tous les projets de l'index sont lisibles. Les autorisations des comptes utilisateurs sur les projets ne s'appliquent pas, car toute personne pouvant démarrer le processus peut de toute façon lire le répertoire de données. |
| Base de données | Ouverte **en lecture seule pour ce qui concerne le schéma** : le serveur ne crée, ne met à niveau ni ne migre jamais de base de données. |
| Indexation | Aucune. Le serveur répond à partir de l'index existant. Maintenez l'index à jour avec les planifications de l'application web ou [`contextindex index`](./index-command.md). |
| Durée de vie | Jusqu'à ce que le client ferme stdin ou arrête le processus. |

Le serveur envoie également des **instructions** au client au démarrage, qui indiquent à l'agent par où commencer :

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

## Prérequis {#requirements}

- Un répertoire de données **initialisé** : l'application web l'a utilisé une première fois (configuration au premier démarrage), ou `contextindex migrate` a créé la
  base de données. Si le dossier est vide, le serveur s'arrête (voir [Messages](#messages)).
- Les **mêmes répertoire de données et base de données** que l'installation qui effectue l'indexation : les [règles de configuration](./index.md#configuration) de
  la CLI s'appliquent. L'environnement de l'agent détermine le dossier utilisé par le serveur ; définissez donc `ContextIndex__DataDirectory` dans la configuration
  du client si l'index ne se trouve pas dans le dossier par défaut de cet utilisateur.
- La **même version du schéma** : la commande `mcp` d'une version plus récente de ContextIndex refuse une base de données plus ancienne tant que l'application web ou `contextindex migrate`
  ne l'a pas mise à niveau, et toute version refuse une base de données provenant d'une version plus récente.
- Pour la recherche sémantique et hybride, le modèle d'embedding des projets doit être installé dans le répertoire de données ; sinon, la recherche
  se rabat sur les mots-clés et le signale dans ses avertissements.

## Configuration du client {#client-configuration}

La forme habituelle, avec `command` et `args` :

```json
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "/path/to/data" }
    }
  }
}
```

- Avec une archive de version, utilisez le chemin complet de `cli/contextindex` (Windows : `cli\\contextindex.exe` en JSON), sauf si le dossier figure dans
  le `PATH`. Omettez `env` si le répertoire de données par défaut convient.
- Depuis une copie de travail des sources : `"command": "dotnet"`, `"args": ["run", "--project", "<repo>/src/ContextIndex.Cli", "--", "mcp"]`. Le premier
  démarrage compile le projet, ce qui peut dépasser le délai d'attente du client ; compilez-le une fois au préalable ou publiez la CLI.
- Avec l'[outil .NET](./index.md#net-tool), `contextindex` figure dans le `PATH` après `dotnet tool install -g` ; conservez la même
  version que l'application web (un outil plus ancien ou plus récent refuse une base de données dont la version du schéma est différente).
- Claude Code : `claude mcp add contextindex -- contextindex mcp`.
- Codex CLI : `codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp`, ou la
  table `[mcp_servers.contextindex]` dans `~/.codex/config.toml` ; Codex attend 10 secondes que le serveur démarre
  (`startup_timeout_sec` augmente ce délai).

Les extraits de configuration exacts pour chaque client (Claude Code, Codex CLI, VS Code et GitHub Copilot, Cursor et d'autres), pour stdio comme pour HTTP,
figurent dans [Connecter un agent de programmation](../mcp/connect-a-client.md).

## Essai manuel {#trying-it-by-hand}

Le serveur attend des messages JSON-RPC sur stdin. Pour vérifier qu'il démarre, exécutez-le dans un terminal : il n'affiche rien sur stdout tant qu'un
client n'envoie pas `initialize`, et s'arrête lorsque vous fermez stdin (Ctrl+Z puis Entrée sous Windows, Ctrl+D sous Linux et macOS) ou appuyez sur Ctrl+C.
Pour effectuer de véritables tests, utilisez un client MCP ou MCP Inspector avec la commande `contextindex` et l'argument `mcp`.

## Messages {#messages}

| Message (stderr) | Cause | Solution |
|---|---|---|
| <span class="ci-msg">error: ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Le répertoire de données (ou la base de données configurée) est vide. Souvent, le client démarre le serveur avec un autre utilisateur ou un autre répertoire de données que l'application web. | Vérifiez le dossier avec `contextindex info` dans le même environnement ; définissez `ContextIndex__DataDirectory` dans la configuration du client. Sur une nouvelle installation, exécutez une première fois l'application web ou `contextindex migrate`. |
| <span class="ci-msg">error: The database schema is older than this ContextIndex version (&lt;version&gt;; pending migrations: &lt;list&gt;). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | La CLI a été mise à jour avant la base de données. | Démarrez la nouvelle application web ou exécutez [`contextindex migrate`](./migrate.md). |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: …</span> | La CLI est plus ancienne que la base de données. | Utilisez la CLI de la version installée (mettez à jour le chemin dans la configuration du client). |

Ces trois messages entraînent l'arrêt du processus avec le code de sortie `2` ; le client signale généralement que le serveur s'est arrêté ou n'a pas pu démarrer, et affiche les
lignes de stderr dans son journal MCP.

:::tip[L'agent ne voit aucun projet]

Le serveur lit uniquement les projets de **son** répertoire de données et de sa base de données. Si `get_project_information` n'en renvoie aucun, le serveur
utilise un autre répertoire de données que l'application web : comparez `dataDirectory` et `database` de `contextindex info`, exécuté dans le même
environnement que le client, avec les valeurs de la page *Administration → Base de données* de l'application web.

:::

## Pages connexes {#related-pages}

- [MCP](../mcp/index.md) : MCP local et distant.
- [Connecter un agent de programmation](../mcp/connect-a-client.md) et [Référence des outils](../mcp/tools.md).
- [MCP distant sur HTTP](../mcp/remote-mcp.md) : le point de terminaison `/mcp` de l'application web.
- [Référence de la CLI](./index.md) : configuration, répertoire de données, codes de sortie.
