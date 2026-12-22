---
title: Le répertoire de données
description: Où ContextIndex conserve ses bases de données, modèles, clés, plugins et journaux, le rôle de chaque fichier et dossier, comment déplacer ce répertoire, ses autorisations et les éléments à sauvegarder.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Le **répertoire de données** contient tout ce que ContextIndex stocke sur disque : la base de données de gestion (avec SQLite), les bases de données des projets,
les modèles téléchargés, le trousseau de clés qui chiffre les secrets stockés, les plugins, les miroirs Git et les sauvegardes. Le dossier du programme ne contient que le
programme ; vous pouvez le remplacer lors d'une mise à niveau sans toucher à vos données.

Les administrateurs peuvent consulter le chemin sur les pages [Diagnostics](./diagnostics) et [Base de données](./database).

## Emplacement {#where-it-is}

ContextIndex utilise le premier des éléments suivants qui est défini :

1. la clé de configuration `ContextIndex:DataDirectory` (variable d'environnement `ContextIndex__DataDirectory` ; la CLI accepte également
   `--data <folder>`) ;
2. la variable d'environnement `CONTEXTINDEX_DATA` ;
3. la valeur par défaut du système d'exploitation :

| Système | Valeur par défaut |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` (par exemple `C:\Users\<you>\AppData\Local\ContextIndex`) |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, ou `~/.local/share/contextindex` lorsque `XDG_DATA_HOME` n'est pas définie |
| Image Docker | `/data` (`ContextIndex__DataDirectory=/data`, un volume) |

Les variables d'environnement présentes dans un chemin configuré sont remplacées par leur valeur (`%ProgramData%\ContextIndex`). Le dossier est créé s'il n'existe pas.

:::warning[Un service possède son propre répertoire de données]

Par défaut, le dossier appartient au **compte** qui exécute le processus. Un service Windows (*LocalService*) ou un service systemd (l'utilisateur
`contextindex`) s'exécute sous un autre compte que le vôtre ; sans configuration, il démarrerait donc une nouvelle installation vide dans le
dossier de ce compte. `contextindex service install` et les exemples définissent donc explicitement le répertoire de données :
`%ProgramData%\ContextIndex` sous Windows, `/var/lib/contextindex` sous Linux. Un service sans répertoire de données configuré consigne un avertissement
à chaque démarrage. Pour exécuter en tant que service l'installation que vous avez créée de manière interactive, consultez
[Exécution en tant que service](./running-as-a-service.md#data-directory-of-a-service).

:::

:::warning[Un seul répertoire de données pour le serveur web, la CLI et le serveur MCP]

L'outil en ligne de commande et un serveur MCP démarré par un client IA (`contextindex mcp`) lisent uniquement les variables d'environnement, et non
`appsettings.json`. Lorsque vous déplacez le répertoire de données, définissez `ContextIndex__DataDirectory` ou `CONTEXTINDEX_DATA` comme variable d'environnement
pour le compte utilisateur ou le compte de service, afin qu'ils utilisent tous les mêmes données. Une CLI utilisant un autre répertoire de données verrait une
installation vide.

:::

## Contenu {#what-is-in-it}

| Fichier ou dossier | Contenu |
|---|---|
| `contextindex.db` (avec `-wal` et `-shm`) | La base de données de gestion SQLite : utilisateurs, projets, paramètres, exécutions d'indexation, journal d'audit, données de supervision, conversations de chat. Non utilisée lorsque la base de données de gestion est PostgreSQL. |
| `contextindex.db.schema.lock` | Verrou détenu pendant qu'un processus vérifie ou met à niveau le schéma, afin que deux processus ne le mettent jamais à niveau simultanément. |
| `database.json` | La base de données choisie lors de la configuration au premier démarrage ou sur la page [Base de données](./database) (la connexion PostgreSQL chiffrée avec le trousseau de clés). La configuration (`ContextIndex:Database:*`) est prioritaire sur ce fichier. |
| `setup-connector.json` | Présent uniquement entre la configuration au premier démarrage et le redémarrage : la connexion PostgreSQL pour les bases de données des projets, chiffrée, en attente d'enregistrement. |
| `projects/` | Une base de données SQLite par projet (`ContextIndex:Storage:SqliteDirectory` permet de déplacer ce dossier). Les projets utilisant PostgreSQL ont leur base de données sur le serveur. |
| `models/` | Les modèles d'embedding, un dossier par modèle (`model.onnx`, `tokenizer.json`, …). |
| `chat-models/` | Les modèles de chat locaux (fichiers GGUF), les résultats de l'autotest du GPU (`.gpu-selftest.json`) et les noyaux CUDA compilés une seule fois avec le pack d’accélération NVIDIA (`.cuda-cache/`) ; `ContextIndex:Chat:ModelsDirectory` permet de déplacer ce dossier. |
| `chat-attachments/` | Images et fichiers joints aux questions du chat, un dossier par conversation, supprimé avec la conversation ; `ContextIndex:Chat:AttachmentsDirectory` permet de déplacer ce dossier. |
| `keys/` | Le trousseau de clés Data Protection et les clés de signature et de chiffrement OAuth générées. **Secret.** |
| `certificates/` | Les certificats racines que les connexions aux bases de données peuvent référencer par leur nom de fichier ([Connexions aux bases de données](./database-connections), TLS). |
| `plugins/` | Les plugins installés (`ContextIndex:Plugins:Directory` permet de déplacer ce dossier) ; `plugin-native/` contient leurs bibliothèques natives. |
| `plugin-data/` | Valeurs protégées des plugins (par exemple l’horloge des licences), un dossier par plugin. |
| `git-mirrors/` | Les clones des dépôts Git distants que les projets lisent. |
| `locks/` | Un fichier de verrouillage par projet pendant son indexation, afin que deux processus n'indexent jamais le même projet simultanément. Le système d'exploitation libère le verrou lorsqu'un processus se termine. |
| `backups/` | Les sauvegardes vérifiées (`contextindex backup`, et avant chaque mise à niveau du schéma SQLite). **Elles contiennent le trousseau de clés.** `ContextIndex:Database:Migrations:BackupDirectory` permet de les déplacer. |
| `updates/` | Les téléchargements vérifiés effectués lors de la vérification des mises à jour (`ContextIndex:Updates:DownloadDirectory`). |
| `logs/` | Le [stockage des journaux](./logs#the-log-store-on-disk) : le journal de l'application sous la forme `contextindex-yyyyMMdd-NNN.jsonl` (les fichiers plus anciens sont compressés en `.jsonl.gz`) et le journal de sécurité dans `logs/security/`. Conservés indéfiniment sauf si des limites sont définies ; vous pouvez choisir un autre dossier ou un partage sur la page [Observabilité](./observability#local-log-store). |
| `setup-token.json` | Présent uniquement jusqu'à la création du premier administrateur : le hachage et la validité du jeton de configuration à usage unique de la [configuration au premier démarrage](../getting-started/first-run-setup) (jamais le jeton lui-même ; lisible uniquement par le propriétaire). Supprimé une fois la configuration terminée. |
| `contextindex.running` | Présent pendant l'exécution du serveur web. S'il est encore présent au démarrage suivant, cela signifie que l'exécution précédente ne s'est pas terminée correctement (plantage, coupure de courant, processus arrêté de force), et les administrateurs en sont informés. |

## Le trousseau de clés {#the-key-ring}

Les secrets stockés (les mots de passe PostgreSQL de `database.json` et des Connexions aux bases de données, les secrets des canaux de notification, les secrets des
plugins, les clés OAuth) sont chiffrés avec ASP.NET Core Data Protection. Ses clés se trouvent dans `keys/` :

- **Windows** : les clés sont elles-mêmes chiffrées avec DPAPI pour le compte qui exécute ContextIndex. Seul ce compte Windows peut
  les lire ; exécutez donc la CLI (`contextindex backup`, `migrate`, `index`) sous le même compte que le service.
- **Linux et macOS** : sans certificat, les clés sont stockées sans chiffrement, protégées par les autorisations du dossier. Configurez un certificat PFX
  avec `ContextIndex:DataProtection:CertificatePath` et `…:CertificatePassword` pour les chiffrer.
- **Avec un certificat** (tout système) : les clés sont chiffrées avec ce certificat ; conservez le certificat et son mot de passe en dehors du répertoire
  de données.

Sans le trousseau de clés, les secrets chiffrés ne peuvent pas être lus : après la restauration d'une base de données, il faudrait saisir à nouveau chaque mot de passe PostgreSQL et chaque secret
de canal. Sauvegardez `keys/` avec les bases de données et ne le copiez jamais dans un emplacement accessible en lecture à d'autres personnes.

## Autorisations {#permissions}

Sur les systèmes autres que Windows, ContextIndex rend le répertoire de données et `keys/` accessibles uniquement à leur propriétaire (mode `0700`) lorsqu'il les crée ou
les ouvre ; un dossier dont le processus n'est pas propriétaire (un volume monté) conserve les autorisations que l'opérateur lui a attribuées. Sous Windows, le dossier par défaut
hérite des autorisations de `%LOCALAPPDATA%` (l'utilisateur uniquement) ; un compte de service a besoin d'un répertoire de données sur lequel
ce compte dispose du contrôle total. `contextindex service install` crée `%ProgramData%\ContextIndex` avec un accès réservé à SYSTEM, à Administrators et au
compte de service.

Les dossiers sources des projets ne doivent jamais se trouver dans le répertoire de données : un tel dossier est refusé.

## Déplacement du répertoire de données {#moving-the-data-directory}

1. Arrêtez ContextIndex (le serveur web et tout serveur MCP démarré par un client IA).
2. Effectuez une sauvegarde : `contextindex backup` (ou copiez le dossier lorsque tout est arrêté).
3. Déplacez le dossier entier, y compris `keys/`, vers le nouvel emplacement.
4. Définissez `ContextIndex__DataDirectory` (ou `CONTEXTINDEX_DATA`) sur le nouveau chemin pour le compte qui exécute ContextIndex et pour les utilisateurs
   qui exécutent la CLI.
5. Démarrez ContextIndex et vérifiez le chemin sur la page [Diagnostics](./diagnostics).

Sous Windows, le trousseau de clés protégé par DPAPI ne peut être lu que par le même compte Windows : déplacez-le en conservant ce compte, ou configurez d'abord un
certificat.

## Sauvegardes {#backups}

`contextindex backup` écrit une copie cohérente et vérifiée de la base de données de gestion SQLite, éventuellement des bases de données SQLite des projets
(sans `--management-only`), du trousseau de clés et de `database.json` dans `backups/` (ou `--output <dir>`) ; `contextindex backup verify
<dir>` vérifie à nouveau une sauvegarde. Une sauvegarde est écrite sous le nom `<name>.partial` et renommée uniquement après vérification, afin qu'une sauvegarde interrompue ne soit jamais
confondue avec une sauvegarde complète. Les bases de données PostgreSQL ne sont jamais copiées par ContextIndex (le fichier `manifest.json` de la sauvegarde le précise) : sauvegardez-les
avec `pg_dump` ou les sauvegardes de votre service de base de données. Les modèles et les miroirs Git n'ont pas besoin d'être sauvegardés : ils sont téléchargés et clonés à nouveau.
Les fichiers journaux (`logs/`, ou le dossier défini sur la page [Observabilité](./observability#local-log-store)) ne sont pas inclus dans `contextindex backup` :
incluez ce dossier dans vos sauvegardes de fichiers lorsque les journaux doivent être conservés, par exemple pour le journal de sécurité.
Consultez [Sauvegarde et restauration](../installation/backup-and-restore).

## Espace disque {#disk-space}

Les éléments les plus volumineux sont les bases de données des projets (l'index et les vecteurs augmentent avec les sources indexées), `chat-models/` (de 0,5 Go à plusieurs dizaines de Go par
modèle) et `models/` (environ 0,1 à 2,3 Go par modèle d'embedding). `logs/` augmente avec le volume des journaux et n'est jamais purgé par défaut :
surveillez-le sur la page [Observabilité](./observability#the-status-cards), qui avertit également lorsque l'espace disponible sur son volume devient faible. La page [Paramètres de supervision](./monitoring) estime la croissance des
données de supervision et d'audit, et une alerte avertit lorsque le volume du répertoire de données n'a plus d'espace libre.

## Pages connexes {#related-pages}

- [Référence de configuration](./configuration-reference) : toutes les clés qui permettent de déplacer une partie du répertoire de données.
- [Exécution en tant que service](./running-as-a-service.md) : le répertoire de données d'un service Windows ou systemd.
- [Renforcement de la sécurité](./security-hardening).
- [Sauvegarde et restauration](../installation/backup-and-restore).
