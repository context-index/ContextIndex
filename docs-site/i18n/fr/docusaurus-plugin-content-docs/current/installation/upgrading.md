---
title: "Mise à niveau"
description: "Mettez ContextIndex à niveau vers une nouvelle version : depuis l'application ou manuellement, politique de migration, sauvegardes, procédure pour chaque type d'installation, transfert du rôle PostgreSQL dans Docker, retour à la version précédente, mises à niveau interrompues et tous les messages de refus."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Une mise à niveau remplace le **programme** et conserve les **données**. La nouvelle version met à niveau le schéma des bases de données si nécessaire,
mais jamais sans sauvegarde : les bases de données SQLite sont sauvegardées et vérifiées automatiquement, tandis que vous devez d'abord sauvegarder
vous-même les bases de données PostgreSQL. Aucun retour à une version antérieure du schéma n'est tenté : une ancienne version refuse une base de données qu'une version plus récente a mise à niveau.

## Avant chaque mise à niveau {#before-every-upgrade}

1. **Lisez les notes de version** (`CHANGELOG.md` dans l'archive, ou **Notes de version** dans la navigation de l'interface) pour connaître les étapes manuelles.
2. **Consultez les changements à venir :** avec la CLI de la **nouvelle** version,

   ```bash
   contextindex migrate status
   ```

   ```text
   ContextIndex <version>
   Management database (Sqlite): upgrade required
     applied migrations: <n>, latest known: <migration>
     pending: <migration>, <migration>
   ```

   L'état est l'un des suivants : `up to date`, `upgrade required`, `new (not initialized)` ou `NEWER than this version` (dans ce dernier cas, le code de sortie est
   2 : la base de données appartient à une version plus récente). Lorsque la base de données de gestion est à jour, la commande répertorie également les bases de données
   de projet dont le schéma de connaissances est à une ancienne version.
3. **Effectuez une sauvegarde** : `contextindex backup` pour SQLite ; `pg_dump` pour PostgreSQL. Consultez [Sauvegarde et restauration](./backup-and-restore).

## Politique de migration {#the-migration-policy}

Seuls deux processus modifient un schéma : l'**hôte web** à son démarrage, et `contextindex migrate`. Toute autre commande, ainsi que le serveur MCP
local, refuse de travailler sur une base de données dont le schéma est ancien.

| Processus | Base de données nouvelle et vide | Base de données existante, schéma ancien | Base de données d'une version plus récente |
|---|---|---|---|
| Hôte web, `AutomaticUpgrade=Safe` (par défaut) | créée | SQLite : mise à niveau après une sauvegarde vérifiée. PostgreSQL : **refusée** avec des instructions | refusée |
| Hôte web, `AutomaticUpgrade=Always` | créée | mise à niveau ; PostgreSQL sans sauvegarde par ContextIndex (sous votre responsabilité, consigné dans les journaux) | refusée |
| Hôte web, `AutomaticUpgrade=Never` | refusée (exécutez `migrate`) | refusée (exécutez `migrate`) | refusée |
| `contextindex migrate` | créée | SQLite : mise à niveau après une sauvegarde vérifiée (`--skip-backup` pour l'omettre). PostgreSQL : nécessite `--confirm-backup` | refusée |
| Autres commandes CLI (`index`, `search`, `projects`, `setup-admin`, `models`, `info`, …) | créée | **refusée** | refusée |
| Serveur MCP local (`contextindex mcp`) | **refusée** | **refusée** | refusée |

La clé est `ContextIndex:Database:Migrations:AutomaticUpgrade` (variable d'environnement
`ContextIndex__Database__Migrations__AutomaticUpgrade`). Deux autres clés appartiennent à la même section : `BackupDirectory` (valeur par défaut :
`<data>/backups`) et `LockTimeoutSeconds` (valeur par défaut : `120`, durée pendant laquelle un processus attend lorsqu'un autre modifie le schéma).

**Déroulement d'une mise à niveau :**

1. L'état du schéma est lu. Les migrations inconnues de cette version (écrites par une version plus récente) arrêtent tous les processus.
2. Un verrou est acquis (SQLite : un fichier de verrouillage `<database>.schema.lock` ; PostgreSQL : un verrou consultatif). Les autres processus attendent.
3. SQLite : une copie cohérente de la base de données, du trousseau de clés et de `database.json` est écrite dans
   `<backups>/<timestamp>-pre-upgrade-<version>/`, d'abord sous le nom `.partial`, puis renommée après vérification (contrôle d'intégrité et historique
   des migrations). **Sans sauvegarde vérifiée, la mise à niveau ne s'exécute pas**, y compris lorsque le disque est trop plein ; l'erreur indique l'espace
   nécessaire.
4. Tout verrou de migration laissé par une précédente mise à niveau dont le processus a été tué est supprimé.
5. Les migrations sont appliquées, chacune dans sa propre transaction, et le résultat est vérifié.

Les **bases de données de projet** suivent les mêmes règles à leur ouverture : un ancien schéma de connaissances est mis à niveau uniquement par l'hôte web ou
`contextindex migrate` (les fichiers SQLite après une copie dans `<data>/projects/backups/`, les bases de données PostgreSQL uniquement avec `--confirm-backup` ou
`AutomaticUpgrade=Always`), chacune dans une seule transaction. Une base de données de projet d'une version plus récente rend uniquement ce projet indisponible ; elle
n'est jamais modifiée.

### Version 5 du schéma de connaissances : relations vers des projets liés {#knowledge-schema-version-5}

La version actuelle du schéma de connaissances est la version 5. Elle ajoute la colonne `target_project_id` aux relations de chaque base de données de projet (et des
tables de connaissances partagées de la base de gestion) : les analyseurs peuvent désigner le projet lié visé par une relation
(API des plugins 1.7, [analyseurs](../developer-guide/analyzers#dropped-relations)). La colonne reste vide pour les relations existantes, qui ne changent pas.

Les bases de données de projet SQLite sont mises à niveau sans copie de sauvegarde, les bases PostgreSQL sans `--confirm-backup`. La base de gestion
reçoit une migration (`KnowledgeSchemaV5`) qui suit les [règles habituelles](#the-migration-policy).

### Version 4 du schéma de connaissances : recherches plus rapides sur les grands projets {#knowledge-schema-version-4}

La version 4 du schéma de connaissances ajoute à chaque base de données de projet (et aux tables de
connaissances partagées de la base de données de gestion) les index dont les grands projets ont besoin pour des recherches rapides :

- `ix_kn_entities_name_rank` (SQLite et PostgreSQL) : les recherches d'entités par nom (`find_entities`, la recherche d'entités de l'API,
  de la CLI et du chat) comparent et classent leurs candidats dans l'index et ne lisent que les entités qu'elles renvoient. Sur un projet
  comptant 900 000 entités, une recherche ne lit plus chaque entité.
- `ix_kn_chunks_document_hash` (SQLite) : une recherche sémantique ou hybride avec des filtres de documents (types, préfixe de chemin,
  branche) trouve les fragments qui les satisfont sans lire leur texte.
- `ix_kn_entities_name_trgm` (PostgreSQL, là où l'extension `pg_trgm` peut être créée ; c'est l'un des modules contrib standard de
  PostgreSQL) : les recherches de sous-chaînes dans les noms d'entité utilisent un index de trigrammes. Sans l'extension, ou sans le droit
  de la créer, l'étape réussit quand même et les recherches par nom parcourent les noms comme auparavant.

L'étape **ajoute uniquement des index** et ne modifie aucune donnée : les bases SQLite sont mises à niveau sans copie de sauvegarde, les
bases de données de projet PostgreSQL sans `--confirm-backup` (y compris avec la valeur par défaut `AutomaticUpgrade=Safe`). Les index sont
construits une seule fois, lorsque la nouvelle version ouvre une base de données de projet : quelques secondes pour les petits projets,
environ une minute pour un projet comptant 500 000 fragments. Tant qu'une base de données n'est pas mise à niveau (le serveur MCP
stdio ne fait jamais de mise à niveau), les recherches fonctionnent comme avant, seulement plus lentement.

### Version 3 du schéma de connaissances : statistiques de projet plus rapides {#knowledge-schema-version-3}

La version 3 du schéma de connaissances ajoute deux index à chaque base de données de projet (et aux tables
de connaissances partagées de la base de données de gestion), et les statistiques des projets (documents par type avec leur taille,
relations par degré de certitude) sont lues dans ces index au lieu des lignes des tables : sur un projet comptant un million de relations,
la page *Indexation*, la vue d'ensemble et les listes de projets n'attendent plus des dizaines de secondes ces décomptes.

- L'étape **ajoute uniquement des index** et ne modifie aucune donnée : les bases SQLite sont mises à niveau sans copie de sauvegarde, les
  bases de données de projet PostgreSQL sans `--confirm-backup` (y compris avec la valeur par défaut `AutomaticUpgrade=Safe`).
- Les index sont construits une seule fois, lorsque la nouvelle version ouvre une base de données de projet : quelques secondes pour les
  petits projets, environ une demi-minute pour un projet comptant un million de relations. Pendant ce temps, les recherches et les
  statistiques de ce projet attendent.

### Version 2 du schéma de connaissances : recherche par mots-clés sur PostgreSQL {#knowledge-schema-version-2}

La version 2 du schéma de connaissances modifie uniquement les bases de données de projet **PostgreSQL** (et les tables de connaissances partagées d'une
base de données de gestion PostgreSQL) : la recherche par mots-clés y effectue désormais la segmentation en tokens et le classement exactement comme SQLite (tokens de FTS5 et BM25), consultez
[Recherche par mots-clés sur PostgreSQL](../administration/database#keyword-search-on-postgresql).

- **PostgreSQL** nécessite la mise à niveau confirmée habituelle : effectuez une sauvegarde, puis exécutez `contextindex migrate --confirm-backup` (ou utilisez
  `AutomaticUpgrade=Always`), comme indiqué [ci-dessous](#postgresql-direct-installation-or-server). D'ici là, l'hôte web refuse les anciennes
  bases de données et la version précédente continue de fonctionner.
- Cette étape **ajoute seulement deux colonnes** ; elle est donc rapide et ne maintient aucun verrou longtemps. Ensuite, le serveur remplit les fragments existants en
  arrière-plan, à raison de 1 000 par transaction, et construit le nouvel index de manière concurrente. La recherche reste opérationnelle pendant toute l'opération : la recherche par mots-clés continue d'utiliser la
  colonne précédente jusqu'à la fin du remplissage. Si le remplissage est interrompu, il reprend avec les fragments encore vides.
- Les bases de données **SQLite** enregistrent la version 2 sans aucune modification ni copie de sauvegarde.
- Aucune extension autre que pgvector n'est nécessaire.

### Changements des analyseurs : Tree-sitter {#tree-sitter-re-analysis}

Une mise à niveau comportant une nouvelle version d'un analyseur entraîne une nouvelle analyse des fichiers de cet analyseur à la prochaine exécution d'un projet (la version de l'analyseur
fait partie de l'empreinte de chaque document) ; aucune intervention manuelle n'est nécessaire, et les clés des entités restent identiques, de sorte que les liens, les recherches enregistrées et les clients MCP
continuent de fonctionner.

- **Tree-sitter (première version) :** les fichiers TypeScript, JavaScript, Python, Java et Go sont analysés à l'aide d'arbres syntaxiques, et leurs appels sont
  ajoutés au graphe ([Analyseurs : Tree-sitter](../developer-guide/analyzers#tree-sitter)). L'exécution suivante analyse à nouveau ces fichiers
  et construit le graphe d'appels de chaque dossier source ; les fonctions locales signalées à tort au niveau du fichier disparaissent. Aucun autre fichier n'est
  analysé à nouveau.
- **Tree-sitter pour tous les langages** (analyseurs `tree-sitter` et `tree-sitter-calls` 1.1.0, analyseur structurel `code` 1.1.0) : les fichiers Rust,
  PHP, Ruby, C, C++, Scala, les scripts shell et les scripts des composants Vue et Svelte sont également analysés à l'aide d'arbres syntaxiques, et
  Haskell (`.hs`) et Julia (`.jl`) sont de nouveaux langages. L'exécution suivante d'un projet analyse à nouveau chaque fichier de code, y compris ceux des
  langages dont l'analyse reste structurelle (Kotlin, Swift, PowerShell, Lua, ... : corrections des génériques imbriqués et des annotations) ; les fichiers de configuration,
  la documentation, C#, SQL et Dart conservent leur empreinte. Les déclarations détectées uniquement en raison d'erreurs des motifs de ligne (dans des
  chaînes, fonctions locales) disparaissent, et les méthodes que les motifs n'avaient pas détectées apparaissent. La révision 5 des valeurs par défaut ajoute `.hs` et `.jl` aux extensions
  de code enregistrées une seule fois (une liste enregistrée par un administrateur avec cette version n'est plus modifiée), de sorte que l'exécution suivante d'un dossier de code
  indexe également ses fichiers Haskell et Julia. Les archives de version compressées augmentent d'environ 4 à 5 Mo par plateforme pour les neuf nouvelles grammaires.
- **Pour conserver l'analyse précédente**, définissez `CONTEXTINDEX_TREE_SITTER=0` pour l'hôte web et la CLI (l'exécution suivante analyse alors à nouveau ces
  fichiers, de manière structurelle). *Administration → Plugins → Langages pris en charge* indique le niveau qui s'applique
  ([Plugins](../administration/plugins#supported-languages)).

## Depuis l'application {#from-the-application}

Une installation directe (une archive de version extraite, exécutée comme service Windows, service systemd, daemon ou agent launchd, ou dans une console)
peut installer elle-même une version plus récente : **Administration → Mises à jour**, <span class="ci-ui" data-key="UpdInstButton">Installer la mise à jour</span>, puis
<span class="ci-ui" data-key="UpdInstRestart">Redémarrer et installer</span> (ou `contextindex updates install <version>` et `contextindex updates install-restart`).
Elle suit les mêmes règles que la procédure manuelle ci-dessous, de manière automatisée :

| Étape manuelle | Installation depuis l'application |
|---|---|
| Vérifier le téléchargement | SHA-256 comparé à `SHA256SUMS.txt` et à l'empreinte fournie par GitHub, puis démarrage de test des deux nouveaux programmes sur cette machine. |
| Installer à côté de l'ancienne version, jamais par-dessus | Extraction dans `<folder>.update-<version>` à côté de l'installation (structure à lien sous Linux/macOS : `contextindex-<version>-<rid>` et le lien `current`). |
| Sauvegarder | La nouvelle version sauvegarde SQLite (sauvegarde vérifiée) avant la mise à niveau ; PostgreSQL nécessite votre `pg_dump` et la confirmation <span class="ci-ui" data-key="UpdInstConfirmBackup">J'ai sauvegardé chaque base de données PostgreSQL (pg_dump)</span>. |
| Arrêter, faire pointer le service vers le nouveau dossier, démarrer | Un seul redémarrage : les dossiers sont permutés pendant qu'aucun processus ContextIndex ne s'exécute (Windows : un script PowerShell auxiliaire une fois le processus terminé) ; le gestionnaire de services (code de sortie 75) ou ContextIndex démarre la nouvelle version. |
| Conserver l'ancien dossier pour pouvoir revenir en arrière | Conservé sous `<folder>.previous-<version>` ; **retour automatique à la version précédente** si la nouvelle version ne démarre pas, y compris pour la base de données SQLite qu'elle a mise à niveau. |

Ce dont elle a besoin, et ce qu'elle ne fait jamais d'elle-même : le compte du serveur doit pouvoir créer et renommer des dossiers à côté de
l'installation, et le gestionnaire de services doit redémarrer le processus. L'unité systemd renforcée par défaut maintient `/opt` en lecture
seule et un service Windows sous `C:\Program Files` ne peut pas y écrire ; la page explique donc ce qui manque et affiche les commandes qu'un
administrateur peut exécuter, ou les commandes manuelles ci-dessous. ContextIndex ne modifie jamais lui-même les autorisations ni les services.
Détails, tous les états et messages : [Mises à jour : Installer une mise à jour](../administration/updates#installing-an-update).

Les conteneurs ne sont jamais mis à jour depuis l'application : voir [Docker](#docker) ci-dessous.

## Paquets d'installation (MSI, pkg, deb, rpm) {#installer-packages}

Les fichiers du programme d'une installation faite avec un paquet d'installation appartiennent au gestionnaire de paquets. La mise à jour intégrée à l'application
ne les remplace pas : **Administration → Mises à jour** affiche la commande à la place ([Mises à jour](../administration/updates)).

**1. Sauvegarder.** Le paquet ne modifie jamais le répertoire de données du service, mais une sauvegarde est votre chemin de retour
([Sauvegarde et restauration](./backup-and-restore)).

**2. Télécharger** le paquet de la nouvelle version et le vérifier ([Vérifier un téléchargement](./verify-download)).

**3. L'installer** avec la même commande que pour la première installation :

```powershell
# Windows (elevated PowerShell)
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
```

```bash
# macOS
sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
# Debian, Ubuntu
sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb
# Fedora, RHEL and compatible
sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm
```

L'installateur remplace le programme et redémarre le service (un service que vous avez arrêté reste arrêté sous Debian, Ubuntu et les systèmes RPM). Dans la
version de paquet des systèmes Debian et RPM, une préversion comme `0.9.0-beta.4` s'écrit `0.9.0~beta.4` ; le paquet Windows la convertit en `0.9.201`.

**4. Contrôler.** Le nouvel hôte web met à niveau les bases de données à son démarrage ([la politique de migration](#the-migration-policy)) ; `contextindex migrate status`
affiche l'état au préalable.

Un paquet plus ancien est une rétrogradation : le MSI la refuse, et une version plus ancienne refuse une base de données qu'une version plus récente a mise à niveau
(restaurez d'abord la sauvegarde, voir [Retour en arrière](#rollback)).

## Installation directe avec SQLite {#direct-installation-with-sqlite}

Il s'agit de l'installation locale par défaut (Windows, Linux, macOS).

1. **Arrêtez** ContextIndex : l'hôte web, ainsi que toute commande `contextindex` ou tout serveur MCP utilisant le même répertoire de données (fermez la session de votre
   agent de programmation).
2. **Effectuez une sauvegarde** (recommandé ; l'hôte web effectue également sa propre sauvegarde avant la mise à niveau) : `contextindex backup`.
3. **Installez la nouvelle version à côté de l'ancienne** : extrayez l'archive dans un nouveau dossier. Ne l'extrayez jamais par-dessus l'installation
   en cours d'exécution.
4. **Faites pointer tous les éléments vers le nouveau dossier** : la tâche planifiée, le service Windows (`sc.exe config ContextIndex binPath= …`, consultez
   [Exécution en tant que service](../administration/running-as-a-service.md#windows-service)), le lien `current` de l'unité systemd ou l'agent launchd ; l'entrée `PATH` ou le lien symbolique de la
   CLI ; la commande dans la configuration de votre client MCP. Si vous utilisez la CLI comme [outil .NET](../cli/index.md#net-tool), mettez-la à jour vers la
   même version à partir des paquets de la nouvelle version (téléchargés dans leur propre dossier) :
   `dotnet tool update -g ContextIndex.Cli --version <new version> --source <folder>`. L'outil et l'hôte web doivent avoir la même version :
   une CLI plus ancienne ou plus récente refuse la base de données.
5. **Démarrez le nouvel hôte web.** Il sauvegarde, vérifie et met à niveau les bases de données, puis consigne ces opérations dans les journaux :

   ```text
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Verified pre-upgrade backup: <data>/backups/<yyyyMMddTHHmmssZ>-pre-upgrade-<version>
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Applying <n> database migration(s): <migration>, …
   ```

   Vous pouvez aussi exécuter d'abord `contextindex migrate` avec la nouvelle CLI, puis démarrer.
6. Conservez l'ancien dossier jusqu'à ce que vous soyez sûr de la mise à niveau ; il vous permet de revenir à la version précédente (consultez [Retour à la version précédente](#rollback)).

Sous Linux, avec l'organisation de l'[installation serveur](./linux#3-install-as-a-server-systemd-system-service) :

```bash
sudo tar -xzf contextindex-<new>-linux-x64.tar.gz -C /opt/contextindex
sudo systemctl stop contextindex
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex backup
sudo ln -sfn /opt/contextindex/contextindex-<new>-linux-x64 /opt/contextindex/current
sudo systemctl start contextindex
sudo journalctl -u contextindex -f
```

## PostgreSQL : installation directe ou serveur {#postgresql-direct-installation-or-server}

ContextIndex ne peut pas sauvegarder PostgreSQL. Par conséquent, l'hôte web **ne met pas à niveau** une base de données PostgreSQL par défaut ; il refuse de démarrer
et vous indique la marche à suivre, tandis que la version précédente continue de fonctionner avec la base de données inchangée.

1. **Arrêtez tous les processus ContextIndex** qui utilisent la base de données.
2. **Sauvegardez** la base de données de gestion et chaque base de données de projet. Leurs noms sont répertoriés sous Administration → Connexions aux bases de données
   → Bases de données de projet, ou avec :

   ```bash
   psql -U contextindex -d postgres -Atc "select datname from pg_database where datname like 'ci_%'"
   pg_dump -U contextindex -Fc -f contextindex.dump contextindex
   pg_dump -U contextindex -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07     # once per project database
   ```

   Sauvegardez également le trousseau de clés et `database.json` : `contextindex backup --management-only` copie les deux et signale que les données PostgreSQL
   ne sont pas incluses.
3. **Effectuez la mise à niveau** avec la CLI de la nouvelle version :

   ```bash
   contextindex migrate --confirm-backup
   ```

4. **Démarrez** le nouvel hôte web.

Pour les bases de données gérées avec restauration à un instant donné, vous pouvez définir `ContextIndex__Database__Migrations__AutomaticUpgrade=Always` au lieu d'effectuer l'étape 3.

### Plusieurs instances ou orchestrateurs {#several-instances-or-orchestrators}

- Exécutez la migration **une seule fois**, dans une étape distincte avant le déploiement des nouveaux hôtes web (par exemple une tâche Kubernetes ou une étape de déploiement
  utilisant la nouvelle image pour exécuter `contextindex migrate --confirm-backup`), et définissez `AutomaticUpgrade=Never` sur les hôtes web.
- Pendant une mise à jour progressive, les anciennes et les nouvelles instances partagent brièvement la base de données. Toute version dont la migration n'est pas rétrocompatible l'indique
  dans ses notes de version ; dans ce cas, arrêtez toutes les anciennes instances avant la migration.
- **Revenir à une image précédente ne restaure pas la base de données.** Restaurez la sauvegarde, puis démarrez l'ancienne version.

## Docker {#docker}

L'image est la version : effectuez la mise à niveau en récupérant le nouveau tag et en recréant le conteneur (les volumes sont conservés).
ContextIndex ne modifie jamais les fichiers à l'intérieur d'un conteneur : ils seraient perdus lors de la recréation du conteneur, et l'ancienne
image s'exécuterait à nouveau sans que personne ne le remarque. La page **Mises à jour** affiche ces commandes pour votre version avec un bouton
de copie. Ne recréez jamais le conteneur avec un tag **plus ancien** après une mise à niveau : l'ancienne version refuse la base de données mise
à niveau ; restaurez d'abord la sauvegarde effectuée avant la mise à niveau ([Retour à la version précédente](#rollback)).

### SQLite (`compose.release.yaml`) {#sqlite-composereleaseyaml}

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup   # optional manual backup into the data volume
# set CONTEXTINDEX_VERSION in .env to the new version (an explicit version, never "latest")
docker compose -f compose.release.yaml pull
docker compose -f compose.release.yaml up -d                                   # recreates the container; the volumes are kept
docker compose -f compose.release.yaml logs contextindex                       # shows the backup and the applied migrations
```

### PostgreSQL (`compose.release.yaml` + `compose.release.postgres.yaml`) {#postgresql-composereleaseyaml--composereleasepostgresyaml}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F stop contextindex
# back up every database (the superuser is postgres on volumes created with the current files, contextindex on older ones)
docker compose $F exec -T postgres psql -U postgres -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex-pre-upgrade.dump   # repeat for every ci_* database
# set CONTEXTINDEX_VERSION in .env to the new version
docker compose $F pull
docker compose $F run --rm --entrypoint contextindex contextindex migrate --confirm-backup
docker compose $F up -d
```

Stockez les fichiers de sauvegarde en dehors des volumes Docker.

### Docker sans Compose {#docker-run}

Un conteneur démarré avec `docker run` ([Démarrage rapide](./docker#quick-start)) est recréé avec le nouveau tag et les **mêmes** options qu'auparavant (ports, volumes, environnement) ; seul le tag change :

```bash
docker pull ghcr.io/context-index/contextindex:<version>
docker exec contextindex contextindex backup                # optional manual backup into the data volume
docker stop contextindex && docker rm contextindex          # the volumes are kept
# start it again with the SAME options as before (ports, volumes, environment), only the tag changes
docker run -d --name contextindex --restart unless-stopped -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data -v contextindex-models:/data/models --read-only --tmpfs /tmp \
  ghcr.io/context-index/contextindex:<version>
docker logs -f contextindex                                 # shows the backup and the applied migrations
```

### PostgreSQL dans Docker : passage à un rôle dédié à l'application {#postgresql-in-docker-switch-to-a-dedicated-application-role}

Les fichiers de surcouche Compose actuels créent un **rôle dédié à l'application** lors de l'initialisation d'un volume PostgreSQL (consultez
[Docker](./docker#what-the-init-script-creates)) : ContextIndex se connecte en tant que `contextindex` avec `CREATEDB`, mais sans droits de superutilisateur,
et le superutilisateur `postgres` possède son propre mot de passe (`CONTEXTINDEX_DB_SUPERUSER_PASSWORD`).

Les volumes créés **avant** ce changement continuent de fonctionner, mais ContextIndex s'y connecte toujours en tant que superutilisateur `contextindex` (le
superutilisateur d'amorçage de l'image ; PostgreSQL ne peut pas lui retirer son droit de superutilisateur, et les scripts d'initialisation ne s'exécutent jamais sur un volume existant). La
vérification <span class="ci-ui" data-key="CheckCreateDatabase">Privilège de création de base de données</span> de la connexion enregistrée affiche alors
<span class="ci-ui">'contextindex' est un superutilisateur (un rôle disposant uniquement de CREATEDB suffit et est plus sûr).</span> Pour faire passer un tel volume à un
rôle distinct pour l'application, par exemple `contextindex_app` :

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"     # from source: F="-f compose.yaml -f compose.postgres.yaml"
docker compose $F stop contextindex
# 1. Back up every database first (pg_dump as above, with -U contextindex).
# 2. The application role (a new, different password) and pgvector in template1, as the existing superuser:
docker compose $F exec -T -e APP_PASSWORD='<new application password>' postgres psql -U contextindex -d postgres -v ON_ERROR_STOP=1 <<'SQL'
\getenv app_password APP_PASSWORD
CREATE ROLE contextindex_app LOGIN CREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'app_password';
\connect template1
CREATE EXTENSION IF NOT EXISTS vector;
SQL
# 3. Hand the management database and every project database (ci_*) to it, with everything ContextIndex created in them.
#    With a runtime role in the saved PostgreSQL connection add: -v runtime_user=<runtime role>
for db in $(docker compose $F exec -T postgres psql -U contextindex -d postgres -Atc "SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%'"); do
  docker compose $F exec -T postgres psql -U contextindex -d "$db" -v ON_ERROR_STOP=1 -v new_owner=contextindex_app < docker/postgres/transfer-ownership.sql
done
```

Ensuite :

1. Définissez dans `.env` : `CONTEXTINDEX_DB_USER=contextindex_app`, `CONTEXTINDEX_DB_PASSWORD=<new application password>` et
   `CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<the previous CONTEXTINDEX_DB_PASSWORD>` (le superutilisateur `contextindex` conserve son mot de passe ; la
   variable n'est lue que lors de l'initialisation d'un volume).
2. Redémarrez : `docker compose $F up -d`.
3. Modifiez la connexion PostgreSQL enregistrée (**Administration → Connexions aux bases de données**) : <span class="ci-ui" data-key="ProvisioningUser">Utilisateur de provisionnement</span>
   `contextindex_app` avec le nouveau mot de passe, puis <span class="ci-ui" data-key="RetestConnection">Retester la connexion enregistrée</span>. Toutes les vérifications réussissent, et la
   remarque concernant le superutilisateur disparaît.
4. Vous pouvez également modifier le mot de passe du superutilisateur (`ALTER ROLE contextindex PASSWORD '…'`), puisque ContextIndex le connaissait jusqu'à présent.

`docker/postgres/transfer-ownership.sql` transfère la propriété de la base de données, de ses tables, vues, séquences, fonctions, types et schémas (pas celle des
objets d'extensions telles que pgvector) et peut être réexécuté sans risque.

## Retour à la version précédente {#rollback}

Un retour à la version précédente restaure l'état antérieur à la mise à niveau ; les modifications effectuées après la mise à niveau sont perdues. L'ancienne version refuse une base de données mise à niveau
(<span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span>), il faut donc commencer par restaurer la
sauvegarde.

**SQLite (installation directe ou Docker) :** arrêtez tous les processus, puis restaurez à partir du dossier de sauvegarde
(`<data>/backups/<timestamp>-pre-upgrade-<version>`) :

```bash
contextindex backup verify <backup-folder>          # hashes and SQLite integrity; works with the new or the old version
cp <backup-folder>/management/contextindex.db <data>/contextindex.db
rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
cp -r <backup-folder>/keys/. <data>/keys/            # only if the key ring changed or was lost
cp <backup-folder>/database.json <data>/             # if present
# project databases from a manual backup: cp <backup-folder>/projects/*.db <data>/projects/ (and remove their -wal/-shm files)
```

Les bases de données de projet mises à niveau ultérieurement possèdent leurs propres copies dans `<data>/projects/backups/<name>.v<version>.<timestamp>.db`. Démarrez ensuite
l'ancienne version (Docker : rétablissez `CONTEXTINDEX_VERSION`, puis exécutez `docker compose up -d`).

**PostgreSQL :** arrêtez tous les processus, restaurez les fichiers de sauvegarde (`pg_restore --clean --if-exists -d contextindex contextindex.dump`, de même pour
chaque base de données de projet), restaurez `keys/` et `database.json` si nécessaire, puis démarrez l'ancienne version.

## Mises à niveau interrompues {#interrupted-upgrades}

| Interruption | État | Marche à suivre |
|---|---|---|
| Pendant la sauvegarde | Un dossier `<name>.partial` dans le dossier de sauvegarde ; la base de données est inchangée | Redémarrez ; supprimez le dossier `.partial`. |
| Après la sauvegarde, pendant la migration | Chaque migration est une transaction : la base de données en est à la dernière migration terminée | Redémarrez ; le verrou de migration obsolète est supprimé automatiquement et une nouvelle sauvegarde est effectuée. |
| Pendant la mise à niveau d'une base de données de projet | La transaction a été annulée : la version précédente est intacte | Redémarrez. |
| Le processus a été tué alors qu'il détenait le verrou de schéma | Le système d'exploitation ou le serveur libère le verrou | Redémarrez. |

## Messages {#messages}

| Message | Affiché par | Solution |
|---|---|---|
| <span class="ci-msg">The PostgreSQL management database needs an upgrade to this ContextIndex version (…; pending migrations: …). ContextIndex cannot back up PostgreSQL itself: back up the database (pg_dump -Fc), then run 'contextindex migrate --confirm-backup' (Docker: docker compose run --rm --entrypoint contextindex contextindex migrate --confirm-backup), or set ContextIndex:Database:Migrations:AutomaticUpgrade=Always if backups are guaranteed otherwise. The previous version keeps working with the unchanged database.</span> | Hôte web au démarrage | [Procédure PostgreSQL](#postgresql-direct-installation-or-server) |
| <span class="ci-msg">Pending migrations: …. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | `contextindex migrate` | Effectuez une sauvegarde, puis ajoutez `--confirm-backup`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host) first.</span> | Autres commandes CLI | Exécutez `contextindex migrate` ou démarrez l'hôte web une fois. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Serveur MCP local | Généralement : l'agent démarre toujours la **nouvelle** CLI alors que l'hôte web de l'ancienne version fonctionne, ou inversement. Démarrez le nouvel hôte web une fois. |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Serveur MCP local | Le serveur MCP utilise un répertoire de données différent de celui de l'hôte web (définissez `ContextIndex__DataDirectory` dans la configuration MCP), ou ContextIndex n'a jamais été démarré. |
| <span class="ci-msg">The database schema needs an upgrade (pending migrations: …), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.</span> | Hôte web avec `AutomaticUpgrade=Never` | Exécutez `contextindex migrate`. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: it contains migrations this version (…) does not know (…). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Tous les processus d'une ancienne version | Utilisez la version plus récente, ou [revenez à la version précédente](#rollback). |
| <span class="ci-msg">The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | Tous les processus | La connexion pointe vers une base de données d'une autre application. Utilisez une base de données vide. |
| `error: project '…' (…): …` et `… project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.` | `contextindex migrate` | La vérification ou la mise à niveau des bases de données de projet indiquées a échoué (inaccessibles, plus récentes, non valides) : consultez le message de chacune. |

## Notes de version sur le changement d'environnement d'exécution {#release-notes-of-the-runtime-change}

ContextIndex fonctionne sur **.NET 11** (il fonctionnait auparavant sur .NET 10). Les archives de version contiennent l'environnement d'exécution, donc rien ne change sur votre
machine. L'image de conteneur est passée d'Ubuntu 24.04 à Ubuntu 26.04 (`mcr.microsoft.com/dotnet/aspnet:11.0`) et fonctionne toujours avec l'UID
1654 sur le port 8080 avec `/data` ; les volumes et les fichiers `.env` ne nécessitent aucune modification. La compilation à partir du code source nécessite le SDK .NET 11.

## Pages connexes {#related-pages}

- [Sauvegarde et restauration](./backup-and-restore)
- [contextindex migrate](../cli/migrate) et [contextindex backup](../cli/backup)
- [Mises à jour](../administration/updates) : la vérification des mises à jour dans l'interface
