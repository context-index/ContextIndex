---
title: "Installation"
description: "Choisissez comment installer ContextIndex : archive de version par plateforme, Docker, SQLite ou PostgreSQL ; emplacement des éléments installés."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex s'installe avec un paquet d'installation natif (Windows, macOS, Debian, Ubuntu, Fedora, RHEL), en extrayant une archive ou en
démarrant un conteneur. L'archive n'exige ni programme d'installation, ni entrée de registre, ni modification de tout le système : le programme est un dossier, et
tout ce qu'il stocke se trouve dans son **répertoire de données**.

## Choisir votre installation {#choose-your-installation}

| Situation | Installation | Base de données | Mode |
|---|---|---|---|
| Votre propre PC Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) | Local |
| Votre propre poste de travail Linux | [Linux](./installation/linux) | SQLite | Local |
| Un Mac avec Apple Silicon | [macOS](./installation/macos) | SQLite | Local |
| Un test rapide, ou si vous utilisez habituellement des conteneurs | [Docker](./installation/docker) | SQLite | Local |
| Un serveur pour une équipe | [Linux](./installation/linux) avec un service systemd, ou [Docker](./installation/docker) avec la surcouche PostgreSQL | [PostgreSQL avec pgvector](./installation/postgresql) | [Central](./administration/deployment-modes) |

Toutes les installations offrent les mêmes fonctionnalités. L'accélération GPU du chat IA local est disponible uniquement dans les archives de version pour
Windows x64 et Linux x64 (voir [Configuration requise](./getting-started/system-requirements#gpu-optional)) ; sous Windows ARM64, le chat s'exécute
sur le CPU. Les Mac Intel ne disposent que de l'[agent client](./installation/client-agent), pas du serveur
([Windows ARM64 et Mac Intel](./getting-started/system-requirements#windows-arm64-and-intel-macs)).

## Emplacement des éléments installés {#what-is-installed-where}

| Élément | Emplacement | Remplacé lors d'une mise à niveau |
|---|---|---|
| Le programme : `web/` (hôte web) et `cli/` (outil en ligne de commande et serveur MCP local) | Le dossier dans lequel vous extrayez l'archive, ou l'image du conteneur | oui : un nouveau dossier par version |
| Les données : bases de données, trousseau de clés, modèles, miroirs Git, plugins, sauvegardes | Le [répertoire de données](./administration/data-directory) | non : elles sont conservées et mises à niveau sur place |
| Les bases de données PostgreSQL (uniquement avec PostgreSQL) | Votre serveur PostgreSQL | non : mises à niveau avec `contextindex migrate --confirm-backup` |

Le répertoire de données par défaut :

| Plateforme | Répertoire de données |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, sinon `~/.local/share/contextindex` |
| Docker | `/data` dans le conteneur (le volume `contextindex-data`) |

L'emplacement par défaut dépend du **compte utilisateur** qui exécute ContextIndex. Pour utiliser un autre dossier, définissez la variable d'environnement
`ContextIndex__DataDirectory` (ou `CONTEXTINDEX_DATA`) pour l'hôte web **et** pour la CLI et le serveur MCP, ou passez `--data <folder>`
à la CLI.

## Paquets d'installation {#installer-packages}

Pour **une machine qui exécute ContextIndex en permanence**, le paquet d'installation est le moyen le plus simple : il installe le programme, place
la commande `contextindex` dans le `PATH`, puis enregistre et démarre le service (`contextindex service install`). Chaque version propose ces
paquets en plus des archives :

| Fichier | Pour | S'installe dans |
|---|---|---|
| `contextindex-<version>-win-x64.msi`, `contextindex-<version>-win-arm64.msi` | Windows x64, Windows ARM64 | `C:\Program Files\ContextIndex` |
| `contextindex-<version>-osx-arm64.pkg` | macOS sur Apple Silicon | `/usr/local/contextindex` |
| `contextindex-<version>-linux-x64.deb`, `contextindex-<version>-linux-arm64.deb` | Debian et Ubuntu | `/opt/contextindex` |
| `contextindex-<version>-linux-x64.rpm`, `contextindex-<version>-linux-arm64.rpm` | Fedora, RHEL et distributions compatibles | `/opt/contextindex` |

Tous les paquets figurent dans `SHA256SUMS.txt` ([Vérifier un téléchargement](./installation/verify-download)). Les commandes et ce que fait chaque paquet
sont décrits sur les pages de chaque plateforme : [Windows](./installation/windows#installer-package), [macOS](./installation/macos#installer-package),
[Linux](./installation/linux#installer-package). Le service dispose de son **propre répertoire de données**, et non de celui de votre compte utilisateur ; la
suppression d'un paquet ne l'efface jamais. Pour un usage personnel sous votre propre compte, où ContextIndex conserve votre répertoire de données (et, sous
Windows, le GPU), l'archive reste le meilleur choix. Les installations par paquet se mettent à jour avec le gestionnaire de paquets ou un installateur plus
récent ([Mise à niveau](./installation/upgrading#installer-packages)) ; la mise à jour intégrée à l'application ne les remplace pas.

## L'archive de version {#the-release-archive}

Chaque version comprend les fichiers suivants :

| Fichier | Contenu |
|---|---|
| `contextindex-<version>-win-x64.zip` | Windows x64 |
| `contextindex-<version>-win-arm64.zip` | Windows ARM64 |
| `contextindex-<version>-linux-x64.tar.gz` | Linux x64 (glibc) |
| `contextindex-<version>-linux-arm64.tar.gz` | Linux ARM64 |
| `contextindex-<version>-osx-arm64.tar.gz` | macOS sur Apple Silicon |
| `contextindex-<version>-docker.zip` | Les [fichiers de démarrage](./installation/docker#start-file) et les fichiers Compose pour Docker avec PostgreSQL |
| `SHA256SUMS.txt` | La somme de contrôle SHA-256 de chaque fichier de la version |
| `SHA256SUMS.txt.sigstore.json` | La signature Sigstore sans clé de `SHA256SUMS.txt` |
| `*.spdx.json` | Nomenclatures logicielles (SPDX 2.3) |
| `ContextIndex.Cli.<version>.nupkg`, `ContextIndex.Cli.<rid>.<version>.nupkg` | La CLI sous forme d'outil .NET : un paquet de redirection et un paquet par plateforme (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`). Facultatif, pour les machines équipées du SDK .NET 11 ; voir [Référence de la CLI](../cli/index.md#net-tool) |

Une archive contient un dossier :

```text
contextindex-<version>-<platform>/
├── web/                    the web host: ContextIndex.Web(.exe), appsettings.json, the native libraries
├── cli/                    the CLI and local MCP server: contextindex(.exe)
├── LICENSE.md
├── THIRD-PARTY-NOTICES.md
├── README.md
├── CHANGELOG.md
└── VERSION
```

Les archives sont **autonomes** (elles incluent le runtime .NET 11 ; rien d'autre n'est à installer) et **ne sont pas monofichiers** : les
bibliothèques natives et les plugins sont chargés depuis le dossier, conservez donc tous ses éléments ensemble.

### Vérifier le téléchargement {#verify-the-download}

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
```

`SHA256SUMS.txt` est signé sans clé avec Sigstore par le pipeline de publication, et chaque fichier dispose d'une attestation de provenance de compilation.
La page [Vérifier un téléchargement](./installation/verify-download) fournit les commandes pour Windows, macOS et Linux, la vérification de la signature avec cosign, ainsi que celles pour
l'outil .NET et l'image Docker :

```bash
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex
```

:::note[Signature du code]

Les binaires macOS sont signés de manière ad hoc, sans notarisation : macOS les bloque tant que vous n'avez pas supprimé l'attribut de quarantaine (voir
[macOS](./installation/macos#gatekeeper-and-quarantine)). Les binaires Windows ne sont pas signés avec Authenticode : Windows SmartScreen peut afficher un avertissement lorsque vous
les démarrez pour la première fois (voir [Windows](./installation/windows#smartscreen)). Les deux avertissements sont expliqués sur la page
[Vérifier un téléchargement](./installation/verify-download#windows-smartscreen).

:::

## Les étapes de chaque installation {#the-steps-of-every-installation}

1. Installez le programme (extrayez l'archive ou récupérez l'image).
2. Démarrez l'hôte web et ouvrez `http://127.0.0.1:5184`.
3. Effectuez la [configuration au premier démarrage](./getting-started/first-run-setup) : choisissez la base de données et créez l'administrateur.
4. Facultatif : téléchargez le modèle d'embedding (IA → Modèles et embeddings) pour la recherche sémantique.
5. Ajoutez des projets, indexez-les, connectez vos agents de programmation ([Démarrage rapide](./getting-started/quick-start)).
6. Pour une utilisation permanente : exécutez ContextIndex [en tant que service](./administration/running-as-a-service) (`contextindex service install` sous
   Windows et Linux) ou à l'ouverture de session, et planifiez des [sauvegardes](./installation/backup-and-restore).

## Pages de cette section {#pages-of-this-section}

- [Windows](./installation/windows), [Linux](./installation/linux), [macOS](./installation/macos) : l'archive de version, le démarrage, l'exécution en arrière-plan, le pare-feu,
  les pilotes GPU.
- [Docker et Docker Compose](./installation/docker) : l'image, les fichiers Compose, les variables `.env`, la surcouche PostgreSQL.
- [Vérifier un téléchargement](./installation/verify-download) : les sommes de contrôle, la signature sans clé, la provenance de compilation, SmartScreen et Gatekeeper.
- [SQLite](./installation/sqlite) et [PostgreSQL avec pgvector](./installation/postgresql) : les bases de données.
- [Mise à niveau](./installation/upgrading), [Sauvegarde et restauration](./installation/backup-and-restore), [Désinstallation](./installation/uninstall).
