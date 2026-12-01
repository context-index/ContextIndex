---
title: "contextindex index"
description: "Indexez des projets en ligne de commande : exécutions incrémentielles et complètes, verrou partagé avec l'application web, ligne de synthèse et codes de sortie."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex index` indexe les projets **dans ce processus**, avec le même pipeline d'indexation que l'application web : il lit les dossiers
sources, analyse les fichiers modifiés, établit les liens du graphe de connaissances et calcule les embeddings des nouveaux textes lorsque le modèle d'embedding est installé. Il est destiné
aux scripts, aux tâches CI, aux serveurs sans interface graphique et aux premières exécutions volumineuses en dehors de l'application web.

```text
contextindex index [project ...] [--full] [--data <data-directory>]
```

| Argument / option | Valeur par défaut | Effet |
|---|---|---|
| `project ...` | tous les projets **activés** | Identifiants des projets à indexer, l'un après l'autre, dans l'ordre indiqué. Un projet explicitement nommé est indexé même s'il est désactivé. |
| `--full` | désactivé (incrémentiel) | Une reconstruction complète : chaque fichier est analysé à nouveau, pas seulement les fichiers modifiés. |

## Déroulement d'une exécution {#what-a-run-does}

Pour chaque projet :

1. La commande acquiert le **verrou d'indexation** du projet (un fichier dans `<data>/locks`). Si un autre processus le détient, par exemple l'application web, le
   projet est ignoré avec le message <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the
   ContextIndex web host); try again later.</span>
2. Elle enregistre une exécution d'indexation avec le déclencheur **CLI** et le demandeur `cli`. L'exécution apparaît dans l'application web, dans
   l'historique d'indexation du projet, comme toute autre exécution.
3. Elle affiche `Indexing <project>...`, exécute le pipeline et affiche la **ligne de synthèse** :

   ```text
   shop: Succeeded — 4 added, 0 changed, 0 renamed, 0 deleted, 0 unchanged, 0 failed; 6 unresolved relations; 0 chunks embedded, 17 pending
   ```

   Le statut est `Succeeded`, `CompletedWithErrors`, `Failed` ou `Cancelled` ; il est suivi de la synthèse de l'exécution ou de son erreur.

Les exécutions **incrémentielles** (par défaut) utilisent les empreintes de contenu et les identifiants de blobs Git : les fichiers inchangés sont ignorés, les fichiers renommés et supprimés sont
reconnus, et les embeddings des textes inchangés ne sont jamais recalculés. Une deuxième exécution sans modification ne signale donc que des fichiers `unchanged`. Utilisez
`--full` après avoir modifié les paramètres liés aux analyseurs ou lorsque vous souhaitez reconstruire entièrement l'index d'un projet.

**Embeddings :** l'exécution calcule les embeddings des nouveaux fragments avec le modèle d'embedding du projet lorsque ce modèle est installé dans le répertoire de données.
Sinon, les fragments restent en attente (`… chunks embedded, N pending`) et la recherche par mots-clés fonctionne déjà ; installez le modèle avec
[`contextindex models download`](./models.md) et relancez l'indexation.

La planification d'un projet (*Manuel*, *Intervalle*, *Surveillance*) n'intervient pas ici : la CLI lance l'indexation lorsque vous l'appelez.

## Annulation {#cancelling}

**Ctrl+C** annule proprement l'indexation du projet en cours : l'exécution est enregistrée avec le statut `Cancelled`, et l'exécution suivante reprend de manière incrémentielle. Les
projets restants du même appel sont tout de même lancés ; appuyez à nouveau sur Ctrl+C pour chacun d'eux ou arrêtez le processus.

## Codes de sortie {#exit-codes}

| Code | Condition |
|---|---|
| `0` | Tous les projets se sont terminés avec le statut `Succeeded` ou `CompletedWithErrors` (les problèmes propres à chaque fichier sont enregistrés dans les diagnostics de l'exécution). |
| `1` | Au moins un projet s'est terminé avec le statut `Failed` ou `Cancelled`, ou a été ignoré parce qu'un autre processus l'indexait. Les autres projets ont tout de même été traités. |
| `2` | <span class="ci-msg">error: No projects to index. Create one with 'contextindex projects add'.</span> : aucun projet n'est activé et aucun identifiant n'a été fourni. Également toute [erreur générale](./index.md#exit-codes), par exemple un schéma obsolète. |

## Messages {#messages}

| Sortie | Cause | Solution |
|---|---|---|
| <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.</span> | L'application web (ou une deuxième CLI) indexe actuellement ce projet. | Patientez et relancez la commande, ou suivez l'exécution dans l'application web. |
| <span class="ci-msg">nope: Failed — Project 'nope' no longer exists.</span> (avec une entrée de journal `fail:`) | L'identifiant du projet est incorrect. | `contextindex projects list` affiche les identifiants. |
| <span class="ci-msg">Failed — Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.</span> | Les dossiers du projet combinent des worktrees ou des branches d'un même dépôt, ce que la politique du serveur interdit. | Modifiez les dossiers dans l'application web (*Projets → Modifier*). |
| Un diagnostic <span class="ci-msg">The project has no enabled source folders.</span> dans l'exécution | Tous les dossiers du projet sont désactivés. | Activez un dossier dans l'application web. |

Les détails d'une exécution (diagnostics par fichier, durées) se trouvent dans l'application web, sous le projet et dans [Tâches d'indexation](../user-guide/indexing-jobs.mdx).
Pour les exécutions lentes ou en échec, consultez [Problèmes d'indexation](../troubleshooting/indexing-problems.md).

## Exemples {#examples}

```bash
contextindex index                      # all enabled projects, incremental
contextindex index shop billing         # two projects
contextindex index shop --full          # full rebuild of one project
```

Une tâche nocturne qui échoue lorsque l'indexation échoue (bash) :

```bash
contextindex index --data /srv/contextindex || echo "indexing failed" >&2
```

PowerShell :

```powershell
contextindex index --data C:\ContextIndex
if ($LASTEXITCODE -ne 0) { Write-Error "indexing failed" }
```

:::tip[Premières exécutions volumineuses]

La première exécution sur un dépôt volumineux est limitée par la puissance du processeur. L'exécuter avec la CLI permet de garder l'application web réactive et fournit un journal en texte brut ; ajoutez
`Logging__LogLevel__ContextIndex=Information` pour voir la durée de chaque phase. Privilégiez une compilation Release à une session de débogage.

:::

## Pages connexes {#related-pages}

- [contextindex projects](./projects.md) : créez les projets à indexer.
- [contextindex models](./models.md) : le modèle d'embedding pour la recherche sémantique.
- [Tâches d'indexation](../user-guide/indexing-jobs.mdx) et [Projets](../user-guide/projects.mdx) dans le guide utilisateur.
- [Référence de la CLI](./index.md) : configuration, répertoire de données, codes de sortie.
