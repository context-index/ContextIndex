---
title: "Désinstallation"
description: "Supprimez ContextIndex : arrêtez-le, supprimez le programme et décidez du sort du répertoire de données, des modèles, des sauvegardes, des bases de données PostgreSQL et des volumes Docker."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

La désinstallation de ContextIndex comporte deux parties indépendantes : la suppression du **programme** (un dossier ou un conteneur) et, si vous le souhaitez, la suppression des
**données** (le répertoire de données, les bases de données PostgreSQL, les volumes Docker). Vous pouvez supprimer le programme à tout moment sans perdre de données : une
installation ultérieure utilisant le même répertoire de données reprend là où vous vous étiez arrêté. **Vos dossiers sources ne sont jamais modifiés** : ContextIndex
se contente de les lire.

:::tip[Effectuez d'abord une sauvegarde si vous envisagez de revenir]

`contextindex backup` sauvegarde les utilisateurs, les paramètres, les projets et le trousseau de clés. Consultez [Sauvegarde et restauration](./backup-and-restore).

:::

## 1. Arrêter ContextIndex {#1-stop-contextindex}

| Installation | Arrêt et suppression du démarrage automatique |
|---|---|
| Démarrage manuel | Fermez la fenêtre de console ou appuyez sur <kbd>Ctrl</kbd>+<kbd>C</kbd>. |
| Tâche planifiée Windows | `Stop-ScheduledTask ContextIndex; Unregister-ScheduledTask ContextIndex -Confirm:$false` (ainsi que `'ContextIndex backup'` si vous l'avez créée) |
| Service Windows | `contextindex service uninstall` dans un terminal avec élévation de privilèges (arrête et supprime le service ; le répertoire de données `C:\ProgramData\ContextIndex` est conservé). Pour un service configuré avec un wrapper : supprimez-le avec les outils du wrapper. |
| Service utilisateur Linux | `systemctl --user disable --now contextindex; rm ~/.config/systemd/user/contextindex.service` |
| Service système Linux | `sudo contextindex service uninstall`, ou manuellement `sudo systemctl disable --now contextindex; sudo rm /etc/systemd/system/contextindex.service; sudo systemctl daemon-reload`. Le compte utilisateur du service `contextindex` et `/var/lib/contextindex` sont conservés : exécutez `sudo userdel contextindex` et supprimez le répertoire de données comme indiqué ci-dessous. |
| Agent launchd macOS | `launchctl bootout gui/$(id -u)/org.contextindex.web; rm ~/Library/LaunchAgents/org.contextindex.web.plist` |
| Daemon launchd macOS | `sudo contextindex service uninstall`, ou manuellement `sudo launchctl bootout system/local.contextindex; sudo rm /Library/LaunchDaemons/local.contextindex.plist`. Le compte utilisateur du service `_contextindex`, `/Library/Application Support/ContextIndex` et `/Library/Logs/ContextIndex` sont conservés : exécutez `sudo dscl . -delete /Users/_contextindex; sudo dscl . -delete /Groups/_contextindex` et supprimez le répertoire de données comme indiqué ci-dessous. |
| Docker | `docker compose -f compose.release.yaml down` (ajoutez la surcouche PostgreSQL si vous l'utilisez) |

Retirez également ContextIndex de la configuration MCP de vos agents de programmation (pour Claude Code : `claude mcp remove contextindex`), sinon ils
tenteront de démarrer `contextindex mcp`.

## 2. Supprimer le programme {#2-remove-the-program}

Supprimez le dossier dans lequel vous avez extrait l'archive (toutes les versions) :

| Plateforme | Dossier habituel |
|---|---|
| Windows | `%LOCALAPPDATA%\Programs\ContextIndex\` |
| Linux | `~/.local/opt/contextindex-<version>-<platform>/`, ou `/opt/contextindex/` pour un serveur |
| macOS | `~/Applications/ContextIndex/` |

Supprimez ensuite les éléments que vous aviez ajoutés pour le programme : l'entrée du dossier `cli` dans le `PATH` (Windows : *Modifier les variables d'environnement pour votre compte*), le
lien symbolique `~/.local/bin/contextindex`, les variables d'environnement `ContextIndex__*`, `/etc/contextindex/` et le compte utilisateur du service
(`sudo userdel contextindex`) sur un serveur.

ContextIndex n'écrit aucune entrée dans le registre, n'installe aucun pilote et n'ajoute aucun service système de lui-même. Pour Docker : supprimez l'image avec
`docker image rm ghcr.io/context-index/contextindex:<version>`.

## 3. Supprimer les données (facultatif) {#3-remove-the-data-optional}

:::danger[Cette opération est irréversible]

La suppression du répertoire de données supprime tous les utilisateurs, les clés d'API, les paramètres, les projets, les index, les modèles téléchargés et les **sauvegardes** qui y sont stockés,
ainsi que le trousseau de clés qui permet de les déchiffrer. Les sauvegardes stockées ailleurs ne peuvent pas être déchiffrées sans une copie de ce trousseau de clés.

:::

### Le répertoire de données {#the-data-directory}

| Plateforme | Répertoire de données par défaut |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex` ou `~/.local/share/contextindex` (`/var/lib/contextindex` pour l'organisation des fichiers sur serveur) |
| Autre emplacement | L'emplacement vers lequel pointait `ContextIndex__DataDirectory` ou `CONTEXTINDEX_DATA` |

`contextindex info` affiche le répertoire de données avant que vous ne supprimiez le programme. Voici son contenu :

| Dossier ou fichier | Contenu | Taille |
|---|---|---|
| `contextindex.db` (+ `-wal`, `-shm`) | Base de données de gestion (SQLite) | petite à moyenne |
| `projects/` | Bases de données SQLite des projets et leurs copies antérieures aux mises à niveau | la partie la plus volumineuse : jusqu'à plusieurs Go par grand projet |
| `models/`, `chat-models/` | Modèles d'embedding (135 Mo à 2,4 Go chacun) et modèles de chat (0,5 à 4,7 Go chacun) | volumineuse |
| `backups/` | Sauvegardes de `contextindex backup` et sauvegardes effectuées avant les mises à niveau | une copie des bases de données par sauvegarde |
| `keys/`, `database.json` | Trousseau de clés et sélection de la base de données | minuscule |
| `logs/` | Le [stockage des journaux](../administration/observability#local-log-store) : journal de l’application et journal de sécurité | croît tant qu’aucune limite n’est fixée |
| `git-mirrors/`, `plugins/`, `plugin-data/`, `plugin-native/`, `reports/`, `updates/`, `certificates/`, `locks/` | Miroirs de dépôts distants, plugins, rapports, archives de mise à jour téléchargées, certificats, fichiers de verrouillage | variable |

Certains emplacements peuvent être configurés en dehors du répertoire de données ; vérifiez les paramètres `ContextIndex:Chat:ModelsDirectory`,
`ContextIndex:Storage:SqliteDirectory`, `ContextIndex:Database:Migrations:BackupDirectory`, `ContextIndex:Updates:DownloadDirectory` et
`ContextIndex:Plugins:Directory` dans votre configuration.

```powershell
# Windows
Remove-Item -Recurse -Force "$env:LOCALAPPDATA\ContextIndex"
```

```bash
# Linux (personal installation) / macOS
rm -rf ~/.local/share/contextindex
rm -rf ~/Library/Application\ Support/ContextIndex
```

**Uniquement les modèles :** pour libérer de l'espace tout en conservant le reste, supprimez les modèles dans IA → Modèles et embeddings et IA → Modèles d'IA locaux
(ou avec `contextindex models delete <model>`) ; vous pourrez les télécharger à nouveau.

### Bases de données PostgreSQL {#postgresql-databases}

Avec PostgreSQL, les données se trouvent sur le serveur, pas dans le répertoire de données. Listez les bases de données de cette installation :

```sql
SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%';
```

`contextindex` est le nom par défaut de la base de données de gestion (le vôtre peut être différent) ; `ci_<project>_<hash>` désigne les bases de données des projets,
y compris celles des projets supprimés, que ContextIndex conserve jusqu'à ce qu'un administrateur les supprime. Supprimez-les en tant que superutilisateur ou
propriétaire, ainsi que les rôles si personne d'autre ne les utilise :

```sql
DROP DATABASE "ci_orders_3f2a9c1b07";     -- once per project database
DROP DATABASE contextindex;
DROP ROLE contextindex_runtime;           -- if you created a runtime role
DROP ROLE contextindex;
```

Vérifiez d'abord que les bases de données `ci_` appartiennent à cette installation : plusieurs installations peuvent partager un même serveur.

### Volumes Docker {#docker-volumes}

```bash
docker compose -f compose.release.yaml down --volumes                                         # SQLite: data and models
docker compose -f compose.release.yaml -f compose.release.postgres.yaml down --volumes        # also the PostgreSQL volume
```

`--volumes` supprime les volumes nommés du projet Compose (`contextindex-data`, `contextindex-models`, `contextindex-postgres`).
Sans cette option, `down` les conserve et un `up` ultérieur reprend avec les mêmes données.

## Autres traces {#other-traces}

| Élément | Emplacement | Suppression |
|---|---|---|
| Cookies du navigateur et paramètres enregistrés pour `127.0.0.1:5184` | Votre navigateur | Supprimez les données du site dans le navigateur, si vous le souhaitez. |
| Configuration du client MCP | `.mcp.json`, `.vscode/mcp.json`, `.cursor/mcp.json`, `claude_desktop_config.json`, paramètres de Claude Code | Retirez l'entrée `contextindex`. |
| Clés d'API et jetons OAuth fournis à des agents sur d'autres machines | Leur configuration | Retirez-les ; une fois le serveur supprimé, ils ne fonctionnent de toute façon plus. |
| Journaux | `<data>/logs/` (supprimé avec le répertoire de données, sauf si un autre dossier a été choisi), la console, le journal systemd, `~/Library/Logs/ContextIndex.log` (si vous l'avez configuré), le journal Docker | Supprimez le fichier journal si vous en avez créé un. |

## Pages connexes {#related-pages}

- [Sauvegarde et restauration](./backup-and-restore)
- [Le répertoire de données](../administration/data-directory)
