---
title: "Mode distant et clés d'API"
description: "Exécuter contextindex sur l'API HTTP d'un serveur en cours d'exécution avec une clé d'API : --server, CONTEXTINDEX_API_KEY, portées des clés, émission de clés sur le serveur et commandes qui nécessitent un serveur en cours d'exécution."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

En **mode distant**, une commande appelle l'API HTTP d'un serveur ContextIndex en cours d'exécution au lieu de travailler elle-même sur le répertoire de données. Utilisez-le
depuis une autre machine, depuis des pipelines de CI et des scripts, et pour tout ce qu'un serveur en cours d'exécution conserve en mémoire : les appareils des modèles
chargés, le runtime du chat, les exécutions d'indexation, le stockage des journaux, la politique de connexion, les canaux de notification et la supervision.

```bash
export CONTEXTINDEX_SERVER=https://contextindex.example.org
export CONTEXTINDEX_API_KEY=cix_...            # or: --api-key-file ~/.config/contextindex/key
contextindex projects list
contextindex embedding hardware pin multilingual-e5-small gpu:nvidia-0
contextindex runs show 3f2c... --watch
```

## Choix du mode {#choosing-the-mode}

| Ce que vous fournissez | Mode |
|---|---|
| Rien | **Local** : le répertoire de données (`--data`, `ContextIndex__DataDirectory` ou la valeur par défaut) et sa base de données. |
| `--server <url>` ou `CONTEXTINDEX_SERVER` | **Distant** pour chaque commande qui dispose d'un mode distant. Les commandes uniquement locales (`migrate`, `backup`, `setup-admin`, `setup-token`, `service`, `mcp`, `info`, `version`, `support`) ignorent `CONTEXTINDEX_SERVER` et refusent `--server`. |

`--server` et `--data` s'excluent mutuellement. Une commande uniquement distante exécutée sans serveur s'arrête avec
<span class="ci-msg">error: '&lt;command&gt;' changes or reads the live state of a running server: pass --server &lt;url&gt; (or set
CONTEXTINDEX_SERVER) and an API key (CONTEXTINDEX_API_KEY or --api-key-file &lt;file&gt;).</span> La référence indique le mode de chaque
commande : [référence des commandes](./reference.mdx).

## La clé d'API {#the-api-key}

La clé provient de **`CONTEXTINDEX_API_KEY`** ou d'un fichier indiqué avec **`--api-key-file <file>`** (le fichier contient uniquement la clé). Il n'existe
volontairement aucune option contenant la clé elle-même : elle se retrouverait dans l'historique du shell et dans la liste des processus. Faites en sorte que le fichier ne soit lisible que
par vous (`chmod 600`). La CLI l'envoie sous la forme `Authorization: Bearer cix_…` ; les requêtes avec une clé ne nécessitent pas d'en-tête CSRF.

La clé détermine ce que les commandes distantes peuvent faire, jamais plus que ce que son propriétaire peut faire dans l'interface web :

| Portée | Commandes distantes |
|---|---|
| `read` (toutes les clés) | `search`, `documents …`, `entities …`, `tables show`, `graph …`, `projects stats`, `projects structure`, `indexing status` |
| `write` | En plus, les actions non administratives du propriétaire : `projects show/update/enable/disable/folders/links/git`, `index`, `runs …`, `chat …`, `account …`, `alerts …`, `reports …`, `monitoring project/quality/usage` |
| `admin` | En plus, l'administration : `users …`, `permissions …`, `sign-in …`, `settings …`, `models …`, `embedding …`, `chat models …`, `monitoring …`, `logs …`, `audit …`, `notifications …`, `updates …`, `plugins …`, `projects add/remove`, `api-keys create` pour d'autres utilisateurs. Uniquement les clés d'administrateurs. |

Les portées sont expliquées sur la page [Authentification](../http-api/authentication.md#key-scopes). Une clé refusée termine la commande avec le code de sortie `4` :
<span class="ci-msg">error: Forbidden (403): … An API key needs the write scope for management and the admin scope for administration
(contextindex api-keys create --scope ...).</span>

## Émission de clés {#api-keys}

| Où | Comment |
|---|---|
| Interface web | *Accès API* (le menu de votre compte) : nom, projets, expiration et **Accès** : lecture seule, lecture et écriture, ou administration. |
| Sur le serveur (mode local) | `contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90`. Le mode local peut émettre une clé pour n'importe quel utilisateur existant, de même que `reset-password` peut réinitialiser n'importe quel mot de passe : toute personne qui peut exécuter la CLI sur le répertoire de données bénéficie déjà d'une confiance totale. Le mode local exige donc les trois : `--user`, `--scope` et `--expires-in-days` (ou `--no-expiry`). |
| Distant | `contextindex api-keys create --name ci --scope write` crée une clé pour le propriétaire de la clé utilisée ; avec la portée `admin`, également pour d'autres utilisateurs (`--user`), jamais avec plus de portées que la clé appelante. |

Le secret est affiché **une seule fois**, seul sur la sortie standard (le reste va sur la sortie d'erreur standard), afin de pouvoir être capturé :

```bash
contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90 > ci.key
chmod 600 ci.key
contextindex projects list --server https://contextindex.example.org --api-key-file ci.key
```

`api-keys list` affiche l'identifiant, le préfixe, le propriétaire, les portées, les projets, l'expiration et la dernière utilisation ; `api-keys revoke <id or prefix>` révoque immédiatement une clé.
Chaque création et révocation de clé est consignée dans le journal d'audit (`apikey.created` avec les portées, le propriétaire et l'expiration ; `apikey.revoked`).

## Qui est l'acteur {#actor}

| Mode | Acteur d'audit | Canal |
|---|---|---|
| Local | `cli:<operating-system user>` | `cli` |
| Distant | Le propriétaire de la clé d'API (avec l'identifiant de la clé) | `api` |

Chaque commande qui modifie l'état écrit la même entrée d'audit que la même action dans l'interface web ; la référence les répertorie par commande.

## Erreurs et codes de sortie {#errors}

Les réponses d'erreur du serveur deviennent une ligne `error:` contenant le message du serveur et les champs d'une erreur de validation, par exemple
<span class="ci-msg">error: Validation failed. name: A name of 1-100 characters is required. (400)</span>. Codes de sortie : `2` pour les requêtes
refusées (`400`, `404`, `409`), `3` lorsque le serveur ne peut pas être joint ou répond `5xx` ou `429`, `4` pour `401` et `403`
([tous les codes de sortie](./index.md#exit-codes)).

## Pages connexes {#related-pages}

- [Référence de la CLI](./index.md) et la [référence des commandes](./reference.mdx).
- [Authentification](../http-api/authentication.md) : sessions, clés d'API, portées et qui peut appeler quels points d'accès.
- `docs/CLI-API-PARITY.md` dans le code source : chaque action de l'interface web avec son point d'accès et sa commande.
