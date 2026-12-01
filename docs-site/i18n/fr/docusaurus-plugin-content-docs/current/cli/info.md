---
title: "contextindex info et version"
description: "Les informations sur une installation affichées par contextindex info et les deux formes de la commande version."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

## info {#info}

`contextindex info` affiche les caractéristiques de l'installation que voit cet appel de la CLI, au format JSON sur la sortie standard. C'est la première commande à exécuter
lorsque la CLI, le serveur MCP et l'application web semblent fournir des informations contradictoires : elle indique quel répertoire de données et quelle base de données la CLI
utilise réellement.

```text
contextindex info [--json] [--data <data-directory>]
```

JSON est le seul format ; vous pouvez passer `--json` pour l'indiquer explicitement (les scripts qui passent cette option continuent de fonctionner). Tous les noms de propriétés sont en
camelCase.

```json
{
  "version": "0.9.0-dev+4be403cf29bb",
  "channel": "dev",
  "commit": "4be403cf29bb1f767a1f6c7edcdb452a9f5295aa",
  "buildTime": "2026-11-22T20:41:12Z",
  "buildTimeApproximate": true,
  "runtime": ".NET 11.0.0",
  "runtimeIdentifier": "linux-x64",
  "pluginApi": 1,
  "dataDirectory": "/home/ada/.local/share/contextindex",
  "database": "Sqlite",
  "databaseSource": "default",
  "connection": "Data Source=/home/ada/.local/share/contextindex/contextindex.db;Foreign Keys=True",
  "projects": 1,
  "models": [
    { "id": "multilingual-e5-small", "displayName": "multilingual-e5-small (int8, 384 dimensions)", "installed": true },
    { "id": "multilingual-e5-small-fp16", "displayName": "multilingual-e5-small (fp16, 384 dimensions, GPU)", "installed": false }
  ]
}
```

(La liste `models` est abrégée ici ; elle contient une entrée par modèle du catalogue.)

| Champ | Signification |
|---|---|
| `version` | La version du produit, écrite telle quelle (le `+` d'une version de développement n'est plus échappé sous la forme `\u002B`). |
| `channel` | `stable`, `prerelease` ou `dev` (une compilation de développement). |
| `commit` | Le commit Git à partir duquel la compilation a été effectuée. |
| `buildTime` | La date et l'heure de la compilation (UTC, ISO 8601). |
| `buildTimeApproximate` | `true` lorsque la compilation n'a pas enregistré d'horodatage et que `buildTime` correspond à l'horodatage du fichier de l'assembly (compilations de développement) ; `contextindex version` affiche alors `(file time)`. |
| `runtime` | L'environnement d'exécution .NET, par exemple `.NET 11.0.0`. |
| `runtimeIdentifier` | L'identifiant de l'environnement d'exécution de la compilation : `win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`, … |
| `pluginApi` | La version de l'API de plugins utilisée pour vérifier la compatibilité des plugins. |
| `dataDirectory` | Le répertoire de données utilisé (voir [le répertoire de données](./index.md#the-data-directory)). |
| `database` | `Sqlite` ou `PostgreSql`. |
| `databaseSource` | L'origine du choix : `configuration` (variables d'environnement), `database.json` (enregistré par la configuration au premier démarrage ou *Administration → Base de données*) ou `default` (SQLite dans le répertoire de données). |
| `connection` | La chaîne de connexion à la base de données de gestion, avec le mot de passe **masqué**. |
| `projects` | Le nombre de projets. |
| `models` | Chaque modèle d'embedding du catalogue, avec ses propriétés `id`, `displayName` et l'indication de son état `installed` dans ce répertoire de données. |

Les champs de `buildTime` à `pluginApi` correspondent aux informations affichées par `contextindex version` ; `info` suffit donc à décrire une installation dans un rapport
de bogue. Les versions antérieures ne les incluaient pas, écrivaient `"Id"` à côté de `"installed"` et échappaient le `+` de la version.

`info` nécessite une base de données qu'il peut ouvrir : si le schéma est obsolète, la commande s'arrête avec le [message relatif au schéma](./index.md#schema-rules) ; utilisez
alors `contextindex migrate status`.

:::tip[Comparez avec l'application web]

Exécutez `info` dans le même environnement que le processus que vous vérifiez, par exemple avec les variables de la configuration
du client MCP, ou à l'intérieur du conteneur (`docker compose exec contextindex contextindex info`). Si `dataDirectory` ou `connection`
diffèrent des valeurs affichées dans *Administration → Base de données* dans l'application web, la CLI ou le serveur MCP utilise d'autres données.

:::

## version {#version}

```text
contextindex version
contextindex --version
```

`contextindex version` affiche trois lignes :

```text
ContextIndex 0.9.0-dev+4be403cf29bb (dev, commit 4be403cf29bb, built 2026-11-22T20:41:12Z (file time))
Runtime: .NET 11.0.0 (win-x64)
Plugin API: 1
```

- Ligne 1 : version, canal, identifiant abrégé du commit et horodatage de la compilation. `(file time)` signifie que l'horodatage de la compilation correspond à celui du fichier de l'assembly,
  car la compilation n'en a pas enregistré (compilations de développement).
- `Runtime` : l'environnement d'exécution .NET et l'identifiant de l'environnement d'exécution de la compilation.
- `Plugin API` : la version de l'API de plugins utilisée pour vérifier la compatibilité des plugins.

`contextindex --version` (sans commande) affiche **uniquement le numéro de version**, pour les scripts :

```text
0.9.0-dev+4be403cf29bb
```

Aucune des deux formes ne nécessite de répertoire de données ni de base de données ; toutes deux se terminent avec le code de sortie `0`. La version est identique dans chaque partie d'une installation :
l'application web, l'API HTTP, les deux transports MCP et la CLI indiquent la même valeur.

## Pages connexes {#related-pages}

- [Référence de la CLI](./index.md) : configuration, répertoire de données et base de données.
- [contextindex migrate](./migrate.md) : l'état du schéma.
- [Mises à jour](../administration/updates.mdx) : nouvelles versions.
