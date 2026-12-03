---
title: Fichiers volumineux
description: "Comment ContextIndex indexe des fichiers de plusieurs centaines de mégaoctets : la taille de fichier maximale (serveur, projet, dossier), la lecture en flux et le découpage selon la structure, JSON Pointer, la limite d'embedding par fichier et la manière dont les fichiers ignorés sont signalés."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

import Screenshot from '@site/src/components/Screenshot';

# Fichiers volumineux

Un projet peut contenir un manuel de 200 Mo, un fichier de preuves exporté de 45 Mo en JSON, du code généré ou des fichiers de données. ContextIndex
les indexe : ils sont trouvables à leur début, en leur milieu et à leur fin, lisibles par plage de lignes, et les valeurs JSON sont adressables par
JSON Pointer. Rien n'est ignoré en silence.

## La taille de fichier maximale {#the-maximum-file-size}

Les fichiers jusqu'à **256 Mo** sont indexés par défaut. La limite a trois niveaux ; le plus spécifique l'emporte :

| Niveau | Où | Par défaut | Plage |
|---|---|---|---|
| Serveur | Administration → Paramètres → <span class="ci-ui" data-key="MaxFileSizeKb">Taille de fichier maximale (Ko)</span> | 262144 Ko (256 Mo) | de 1 Ko à 4 Go |
| Projet | Page du projet → *Performances de l'indexation* → <span class="ci-ui" data-key="LargeFilesTitle">Fichiers volumineux</span> | vide : la valeur par défaut du serveur | de 1 Ko à 4 Go |
| Dossier | La <span class="ci-ui" data-key="MaxFileSizeKb">Taille de fichier maximale (Ko)</span> du dossier | 0 : la limite du projet ou du serveur | 0, ou de 1 Ko à 4 Go |

Pourquoi 256 Mo : cette valeur couvre largement les gros manuels, les preuves exportées et les fichiers de données générés, tandis qu'un vidage
accidentel de plusieurs gigaoctets (un export de base de données, une archive de journaux) reste hors de l'index jusqu'à ce que quelqu'un relève la
limite pour lui. La lecture en flux garde la mémoire bornée : une limite élevée coûte du temps et de l'espace disque, pas de la mémoire. Le plafond de
4 Go correspond à ce qu'une base de données de projet contient encore confortablement.

Au-delà de **50 Mo**, les paramètres affichent un avertissement : les très gros fichiers sont plus longs à indexer, demandent plus d'espace disque
(environ 2,5 fois leur texte) et produisent beaucoup plus de fragments à vectoriser.

Ligne de commande et API : `contextindex projects file-size-limit <project> <size|inherit> [--folder <name>]` (par exemple `512MB`),
`contextindex projects update <project> --max-file-size 1GB`, `contextindex projects folders update <project> <folder> --max-file-size inherit` ;
`PUT /api/v1/manage/projects/{id}/file-size-limit`. Chaque modification est journalisée avec l'ancienne et la nouvelle valeur
(`project.file-size-limit-changed`, `project.updated`, `settings.updated`).

Mise à niveau : les dossiers qui avaient encore l'ancienne valeur par défaut de 2 048 Ko n'avaient jamais choisi de limite ; ils héritent des nouvelles
limites après la mise à niveau. Les paramètres du serveur qui avaient encore 2 048 Ko passent à 256 Mo. Une limite choisie par quelqu'un est conservée.

## Comment les fichiers volumineux sont indexés {#how-large-files-are-indexed}

Les fichiers jusqu'à 16 Mo sont lus en entier et analysés par tous les analyseurs, comme auparavant. Les fichiers de plus de 16 Mo sont lus sous forme
de **flux** : ContextIndex ne garde jamais le fichier entier en mémoire. Mesures sur SQLite (pic de l'ensemble de travail de tout le processus
d'indexation, cache de la base de données compris) : de 230 à 380 Mo pour un manuel de 50 Mo, de 180 à 230 Mo pour un fichier JSON de 45 Mo et environ
410 Mo pour un manuel de 200 Mo ; lire en entier les fichiers de 50 Mo et de 45 Mo demandait 830 et 730 Mo. Le texte est découpé en fragments selon la
structure de son format :

| Format | Les fragments se terminent à |
|---|---|
| Markdown | les titres (hors blocs de code) ; le chemin de titres est la suite des titres, chaque titre est une section |
| JSON | les valeurs : éléments des grands tableaux, membres des grands objets ; le chemin de titres est le JSON Pointer (`/cases/12 … /cases/14`) |
| YAML | les documents (`---`) et les clés de premier et de deuxième niveau |
| XML | les éléments enfants de la racine (XML indenté) |
| CSV, TSV | les lignes ; la ligne d'en-tête est le chemin de titres de chaque fragment |
| Code source | les déclarations de premier niveau (classes, fonctions) ; les symboles ne sont pas extraits des fichiers de plus de 16 Mo (signalé) |
| Texte, journaux | les paragraphes et les entrées de journal qui commencent par un horodatage |

Les fragments sont des tranches exactes et contiguës du fichier : le texte d'un fichier lu en flux n'est donc stocké que dans ses fragments, et toute
plage de lignes est reconstituée à partir d'eux (`get_document`, la page du document). Une ligne plus longue que la taille maximale d'un fragment (JSON
minifié) est découpée. Les fichiers binaires et générés sont reconnus d'après leurs premiers octets, jamais d'après leur taille.

## JSON {#json}

Les fichiers JSON de toute taille sont analysés par le même analyseur en flux (sans limite du nombre de clés) : les valeurs des trois premiers niveaux
deviennent des **entités de valeur JSON** (type `json_value`) avec leur JSON Pointer, leur type, leur plage de lignes, leur taille, leur nombre
d'enfants et un hachage de la valeur qui ignore la mise en forme (des valeurs égales dans des fichiers différents ont le même hachage). Au plus 10 000
sont enregistrées par fichier, deux fois moins à chaque niveau plus profond, de sorte que les enregistrements d'un grand tableau passent avant leurs
champs ; chaque valeur reste trouvable et lisible.

Pour lire une valeur sans le fichier entier, les agents appellent l'outil MCP en lecture seule `get_json_value` avec un pointeur tel que
`/cases/12/result` ; l'API propose `GET /api/v1/documents/{id}/json?pointer=…` et `GET /api/v1/projects/{projectId}/document/json?path=…&pointer=…`,
la ligne de commande `contextindex documents json <id> <pointer>`. La réponse contient le texte JSON de la valeur (tronqué à 20 000 caractères par
défaut), son type, ses lignes, sa taille, son hachage et les pointeurs de ses premiers membres ou éléments.

## Coût des embeddings {#embedding-cost}

Un manuel de 200 Mo compte environ 120 000 fragments. Les fragments d'un fichier au-delà de **Limite d'embedding par fichier (fragments)**
(Administration → Paramètres → *Performances de l'indexation*, 20 000 par défaut, 0 = aucune limite) ne reçoivent pas de vecteur : la recherche par
mots-clés et la recherche hybride trouvent toujours le texte partout dans le fichier ; la recherche sémantique couvre sa première partie. Le résumé de
l'exécution les compte (*… uniquement par mots-clés en raison de la limite d'embedding par fichier*).

Il n'y a pas de limite par modèle d'embedding : ce que coûte un gros fichier, c'est son nombre de fragments multiplié par la vitesse du modèle, que la
limite par fichier plafonne pour chaque modèle ; la limite d'entrée propre au modèle est déjà respectée par la taille des fragments. Une limite par
modèle rendrait aussi l'index dépendant du modèle, et changer de modèle modifierait ce qui est trouvable par la recherche sémantique.

Avant une reconstruction complète d'un projet contenant des fichiers de plus de 50 Mo, la page du projet et la confirmation indiquent ce qu'ils
coûtent : *Fichiers de plus de 50 Mo : 3 (1,2 Go), soit environ 780 000 fragments, dont 60 000 avec des vecteurs. Une exécution complète prend environ
7 min pour ces fichiers et environ 20 min pour calculer leurs embeddings.* La limite CPU de l'indexation et les limites GPU s'appliquent comme pour toute
exécution.

## Fichiers ignorés et limités {#skipped-and-limited-files}

Chaque fichier qu'une exécution a ignoré ou indexé avec une limite donne un diagnostic avec son motif et sa taille, listé sous <span class="ci-ui" data-key="FileLimitsTitle">Fichiers
ignorés et limités</span> sur la page de l'exécution et dans l'onglet qualité du projet (*Statistiques et qualité → Qualité des connaissances*) :

| Motif | Signification |
|---|---|
| <span class="ci-ui" data-key="AiHfTooLarge">Trop grand</span> | Plus grand que la taille de fichier maximale ; <span class="ci-ui" data-key="FileLimitsRaise">Porter à …</span>, à côté du dossier, fixe la limite du dossier à la puissance de deux suivante qui l'inclut |
| <span class="ci-ui" data-key="FileLimitReason_binary">Binaire</span>, <span class="ci-ui" data-key="FileLimitReason_generated">Généré</span> | Exclu d'après son contenu |
| <span class="ci-ui" data-key="FileLimitReason_encoding">Encodage</span> | UTF-8 non valide ; lu en Windows-1252 |
| <span class="ci-ui" data-key="FileLimitReason_analyzer">Limite de l'analyseur</span> | Structure enregistrée en partie (entités JSON, plan), ou code source de plus de 16 Mo indexé comme texte |
| <span class="ci-ui" data-key="FileLimitReason_embedding">Limite d'embedding</span> | Les fragments au-delà de la limite d'embedding par fichier sont trouvables uniquement par mots-clés |
| <span class="ci-ui" data-key="FileLimitReason_streamed">Fichier volumineux</span> | Lu sous forme de flux (information : taille, fragments, lignes) |

<Screenshot
  name="projects/file-limits"
  pending
  alt="Fichiers ignorés et limités dans l'onglet qualité d'un projet : le nombre de fichiers par motif et la taille de fichier maximale de chaque dossier"
  marks={[
    {n: 1, region: 'reasons'},
    {n: 2, region: 'folders'},
  ]}
/>

1. Les fichiers de la dernière exécution comptés par motif, ou <span class="ci-ui" data-key="FileLimitsNone">Aucun fichier n'a été ignoré ni limité.</span>
2. <span class="ci-ui" data-key="FileLimitsFolders">Taille de fichier maximale par dossier</span> : la limite de chaque dossier et son origine, les
   fichiers ignorés en raison de leur taille, et <span class="ci-ui" data-key="FileLimitsRaise">Porter à …</span> lorsqu'une limite plus élevée
   les inclurait. En dessous, les fichiers eux-mêmes (25 par page) avec leur dossier, leur chemin, leur motif, leur taille et leur message.

`contextindex projects file-limits <project> [--run <run>]` et `GET /api/v1/monitoring/projects/{projectId}/file-limits`
(`…/indexing/runs/{runId}/file-limits`) affichent la même chose.
