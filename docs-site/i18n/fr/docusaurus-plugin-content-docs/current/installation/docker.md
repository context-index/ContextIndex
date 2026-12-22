---
title: "Docker et Docker Compose"
description: "Exécutez ContextIndex dans un conteneur : l'image, les fichiers Compose pour SQLite et PostgreSQL avec pgvector, toutes les variables .env, le rôle PostgreSQL dédié, les ports, les volumes, les sources, les modèles, les sauvegardes et les problèmes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

## Toute la pile avec un seul fichier de démarrage {#the-full-stack}

Un seul fichier de démarrage lance tout, sans fichier à modifier :

| Élément | Ce que vous obtenez |
|---|---|
| ContextIndex | L'image publiée de la version, renforcée (système de fichiers racine en lecture seule, aucune capability), uniquement sur **http://127.0.0.1:5184**. |
| PostgreSQL avec pgvector | Un conteneur à part, avec des mots de passe aléatoires dans `.env` ; chaque nouveau projet reçoit sa propre base de données. |
| Vos dossiers | Au premier démarrage, une boîte de dialogue de dossier (Windows) ou une question (Linux, macOS) : *Quel dossier contient vos projets ?* Le dossier est monté **en lecture seule** ; relancez le fichier de démarrage pour en ajouter un autre. |
| GPU | Avec une carte NVIDIA qui fonctionne dans Docker, l'image `<version>-gpu-nvidia` avec les mêmes données ; sinon le CPU. |

Lancez `start-contextindex.ps1` (Windows) ou `start-contextindex.sh` (Linux, macOS) depuis `contextindex-<version>-docker.zip` de la
version : voir [Le plus simple](#start-file).

L'image de conteneur exécute l'hôte web (interface, API, MCP distant, indexation en arrière-plan) et contient la CLI. Le dépôt contient cinq
fichiers Compose :

| Fichier | Utilisation |
|---|---|
| `compose.release.yaml` | Une image **publiée** avec une version explicite, SQLite et des mesures de durcissement (système de fichiers racine en lecture seule, aucune capacité). Pour un usage quotidien. |
| `compose.release.postgres.yaml` | Surcouche pour `compose.release.yaml` : PostgreSQL avec pgvector, avec un rôle applicatif dédié. |
| `compose.release.gpu.yaml` | Surcouche pour `compose.release.yaml` : l'image GPU NVIDIA `<version>-gpu-nvidia` avec les **mêmes** volumes de données et de modèles. Le fichier de démarrage l'ajoute de lui-même. |
| `compose.yaml` | L'image **construite à partir des sources** (`docker/Dockerfile`), SQLite. Pour le développement et les tests. |
| `compose.postgres.yaml` | Surcouche pour `compose.yaml` : PostgreSQL avec pgvector. |

Les surcouches PostgreSQL montent le script d'initialisation `docker/postgres/initdb/10-contextindex.sh` du dépôt : conservez le dossier `docker/`
à côté des fichiers Compose.
L'archive `contextindex-<version>-docker.zip` de la version contient ces fichiers au bon endroit, avec les
[fichiers de démarrage](#start-file) ; un clone du dépôt au tag de la version convient également.

## Le plus simple : un fichier de démarrage (PostgreSQL) {#start-file}

Il vous faut Docker : Docker Desktop sous Windows et macOS, ou Docker Engine avec le plugin Compose 2.17 ou plus récent sous Linux.
Téléchargez `contextindex-<version>-docker.zip` depuis la version, décompressez-le et lancez le fichier de démarrage dans le dossier obtenu.

Windows (PowerShell) :

```powershell
powershell -ExecutionPolicy Bypass -File .\start-contextindex.ps1
```

Linux et macOS :

```bash
sh start-contextindex.sh
```

Le fichier de démarrage :

1. écrit `.env` avec la version du téléchargement et des mots de passe aléatoires pour la base de données, lisible par votre seul utilisateur ; il ne les affiche jamais ;
2. demande quel dossier contient vos projets : sous Windows, une boîte de dialogue de dossier s'ouvre (*Quel dossier contient vos
   projets ?* ; Annuler passe l'étape), sous Linux et macOS vous saisissez le chemin (vide : étape passée). Il monte le dossier **en lecture
   seule** sous `/sources/<nom>`. Il refuse un lecteur entier, les dossiers du système d'exploitation et un dossier qui contient le dossier
   de démarrage (avec `.env`), et demande confirmation avant de partager tout votre dossier utilisateur ;
3. utilise le GPU lorsqu'une carte NVIDIA fonctionne dans Docker (un court conteneur de test décide) : l'image `<version>-gpu-nvidia`
   avec `compose.release.gpu.yaml` et les mêmes volumes de données ; sinon, ou si ce démarrage échoue, le CPU. `CONTEXTINDEX_GPU=off`
   reste sur le CPU ;
4. télécharge les images et démarre ContextIndex avec PostgreSQL (`compose.release.yaml` avec `compose.release.postgres.yaml`) ;
5. attend que ContextIndex réponde, ouvre **http://127.0.0.1:5184** et affiche les commandes pour le
   [jeton de configuration](../getting-started/first-run-setup#the-setup-token) et pour l'arrêt.

Relancez-le à tout moment : il conserve `.env` et vos données. Les mots de passe de `.env` ouvrent votre base de données : sans ce
fichier, le fichier de démarrage s'arrête au lieu d'en créer de nouveaux. Si le port 5184 est occupé, définissez
`CONTEXTINDEX_PORT` dans `.env` et relancez-le. Pour mettre à niveau, copiez `.env` dans le dossier du nouveau téléchargement et
suivez [Mise à niveau](./upgrading#docker).

PostgreSQL contient la base de données d'administration de ContextIndex et, sur une installation faite avec le fichier de
démarrage, les bases de données de vos projets : chaque nouveau projet reçoit sa propre base de données, sans aucune étape
supplémentaire. Au premier démarrage, le serveur fourni est enregistré dans **Administration → Connexions aux bases de données** (le
rôle `contextindex` crée les bases de données ; `contextindex_runtime`, qui ne peut en créer aucune, les lit et y écrit) et devient
le choix par défaut des nouveaux projets. Modifiez-le à cet endroit quand vous le souhaitez : un démarrage ultérieur n'écrase pas
votre choix et les projets existants restent où ils sont. Un dossier dont vous avez écrit vous-même le fichier `.env` n'est pas
modifié ; consultez [Bases de données de projet sur PostgreSQL](#project-databases-on-postgresql).

**Vos dossiers.** Chaque démarrage suivant demande s'il faut ajouter un autre dossier (Entrée : non) ; avec un nouveau dossier, le
conteneur ContextIndex est recréé, les volumes de données restent. Sans console (une tâche planifiée, `-NonInteractive`), il ne demande
rien ; `CONTEXTINDEX_ADD_FOLDER=<chemin>` ajoute un dossier depuis un script. Les dossiers sont listés dans `host-folders.txt`, un par ligne
(supprimez une ligne et relancez le fichier de démarrage pour en retirer un) ; le fichier de démarrage en tire `compose.host-folders.yaml`.

Dans ContextIndex, <span class="ci-ui" data-key="FolderBrowse">Parcourir</span> à côté de chaque champ de dossier (ajout d'un projet, sources d'un projet) ouvre <span class="ci-ui" data-key="FolderBrowseTitle">Choisir un dossier</span> : les dossiers que
vous avez partagés, avec leurs chemins sur votre ordinateur (`C:\Users\me\source\shop`), noms de dossiers uniquement. Un chemin de
votre ordinateur que vous collez est traduit en son chemin dans le conteneur (`/sources/source/shop`). Pour un dossier que vous n'avez pas
partagé, le message est <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs est un dossier de votre ordinateur que ContextIndex dans Docker ne voit pas. Relancez le fichier de démarrage (start-contextindex) et ajoutez ce dossier ou un dossier parent, ou montez-le dans votre fichier Compose ; puis choisissez-le à nouveau.</span> Les dossiers de Windows montés dans Docker ne signalent aucune modification de fichier : les projets en mode
*Surveillance* les vérifient donc chaque minute.

:::warning
`contextindex backup` n'inclut pas les projets stockés dans PostgreSQL : sauvegardez-les avec `pg_dump` ([Sauvegarde et restauration](./backup-and-restore#docker)).
:::

:::info[Moins de processeurs ou aucune carte graphique dans Docker sous Windows]

ContextIndex dans Docker voit les processeurs, la mémoire et la carte graphique de la machine virtuelle Linux de Docker, et non ceux du
PC. S'il affiche moins de processeurs que le PC n'en a, ou aucune carte graphique, la limite vient très probablement de Docker :
- **Processeurs et mémoire** (Docker Desktop avec WSL 2, la valeur par défaut) : définissez-les dans `%UserProfile%\.wslconfig`, section
  `[wsl2]`, clés `processors=` et `memory=`, puis exécutez `wsl --shutdown` et redémarrez Docker Desktop. Sans ce fichier, WSL 2 reçoit
  tous les processeurs logiques et la moitié de la mémoire. Avec le backend Hyper-V : Docker Desktop, **Settings → Resources → Advanced**.
- **Carte graphique :** le fichier de démarrage utilise de lui-même une carte NVIDIA lorsqu'elle fonctionne dans Docker (un pilote NVIDIA
  récent, Docker Desktop avec WSL 2). Docker Desktop ne transmet que les cartes NVIDIA aux conteneurs ; avec une carte graphique AMD ou
  Intel, le conteneur reste sur le CPU.
- **Ou exécutez ContextIndex directement sous Windows**, où il voit chaque processeur et la carte graphique : l'archive lancée à
  l'ouverture de session ([tâche planifiée](./windows#5-start-automatically-at-sign-in)) conserve le GPU pour le chat IA ; le MSI installe
  un service Windows, qui exécute souvent le chat IA sur le CPU ([Exécuter en tant que service Windows](./windows#run-as-a-windows-service)).

:::

## Démarrage rapide {#quick-start}

Pour essayer ContextIndex, un seul `docker run` suffit. Téléchargez l'image de la version actuelle (`linux/amd64` et `linux/arm64`) :

```bash
docker pull ghcr.io/context-index/contextindex:0.9.0-beta.4
```

Démarrez-la avec un volume nommé pour les données et l'un de vos dossiers, en lecture seule, sous `/sources` :

```bash
docker run -d --name contextindex --restart unless-stopped \
  -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data \
  -v /home/me/src/shop:/sources/shop:ro \
  ghcr.io/context-index/contextindex:0.9.0-beta.4
```

Dans PowerShell, terminez les lignes par un accent grave (`` ` ``) au lieu de `\` et indiquez le dossier de l'hôte sous la forme `C:\src\shop`.

Lisez dans le journal le jeton de configuration à usage unique, ouvrez **http://127.0.0.1:5184** et saisissez-le dans la configuration au premier démarrage :

```bash
docker logs contextindex     # ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)
```

Le jeton est valable 30 minutes ; `docker exec contextindex contextindex setup-token --new` en émet un nouveau (voir [Le jeton de configuration](../getting-started/first-run-setup#the-setup-token)). Dans ContextIndex, enregistrez le dossier par son chemin dans le conteneur (`/sources/shop`). `docker ps` affiche le conteneur comme `healthy` dès qu'il répond.

Pour un usage quotidien, utilisez [`compose.release.yaml`](#sqlite-composereleaseyaml) : il fixe la version dans `.env`, stocke les modèles dans un volume dédié et durcit le conteneur (système de fichiers racine en lecture seule, aucune capacité). Compose crée ses propres volumes et démarre donc une nouvelle installation ; supprimez d'abord le conteneur du démarrage rapide (`docker rm -f contextindex`), car les deux utilisent le port 5184.

## L'image {#the-image}

| Propriété | Valeur |
|---|---|
| Nom | `ghcr.io/context-index/contextindex`, tags `X.Y.Z` (ainsi que `X.Y` et `latest` pour la version stable la plus récente ; les fichiers Compose n'utilisent jamais `latest`), `X.Y.Z-beta.N` pour une préversion, par exemple `0.9.0-beta.4` |
| Plateformes | `linux/amd64`, `linux/arm64` |
| GPU NVIDIA | `X.Y.Z-gpu-nvidia` (`linux/amd64`) : la même image pour les cartes NVIDIA, signée et attestée comme les autres ; le [fichier de démarrage](#start-file) la choisit de lui-même |
| Base | `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04), figée par empreinte |
| Utilisateur | l'utilisateur non root `app` (UID 1654) |
| Port | `8080` dans le conteneur (`ASPNETCORE_URLS=http://+:8080`) |
| Données | le volume `/data` (`ContextIndex__DataDirectory=/data`) |
| Mode | `ContextIndex__DeploymentMode=Local` |
| Paquets | `git`, `curl` (contrôle de santé), `libgomp1` (chat IA local), `libvulkan1` et `mesa-vulkan-drivers` (Vulkan pour les GPU) |
| Contrôle de santé | `curl -fsS http://localhost:8080/api/v1/health` toutes les 30 s (les fichiers Compose vérifient `/health`) |
| CLI | `contextindex` (`/usr/local/bin/contextindex`), avec le même répertoire de données |

Par défaut, les embeddings et le chat local utilisent le CPU dans le conteneur. Pour utiliser un GPU physique AMD ou Intel, choisissez le profil `gpu-vulkan`. Pour NVIDIA, utilisez `gpu-nvidia` avec NVIDIA Container Toolkit et un pilote ICD Vulkan.

Par défaut, le NVIDIA Container Toolkit utilise `compute,utility`. Ainsi, `nvidia-smi` peut détecter le GPU même si le pilote Vulkan de NVIDIA et son manifeste (ICD) manquent. Le chat local et les embeddings WebGPU ont besoin de ce pilote. À la création du conteneur, ajoutez `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` à `docker run`. Sur Kaggle ou dans un cluster Kubernetes qui impose ces capacités, utilisez le module d’accélération NVIDIA (CUDA) lorsqu’il est disponible.

Avec le [fichier de démarrage](#start-file), rien de tout cela n'est nécessaire : il détecte une carte NVIDIA qui fonctionne dans Docker
et ajoute `compose.release.gpu.yaml` (image `<version>-gpu-nvidia`, tous les GPU, le pilote Vulkan). Il conserve les volumes de données
et de modèles de `compose.release.yaml` : passer du CPU au GPU conserve donc tout (`compose.gpu.yaml` construit depuis les sources et a ses
propres volumes).

Vérifiez une image publiée avant de l'utiliser (facultatif) :

```bash
gh attestation verify oci://ghcr.io/context-index/contextindex:<version> --repo context-index/ContextIndex
cosign verify ghcr.io/context-index/contextindex@sha256:<digest> \
  --certificate-identity-regexp '^https://github.com/context-index/ContextIndex/' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

## SQLite : `compose.release.yaml` {#sqlite-composereleaseyaml}

### 1. Le fichier `.env` {#1-the-env-file}

Créez `.env` à côté des fichiers Compose. Ne le commitez jamais.

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
# CONTEXTINDEX_PORT=5184
```

### 2. Monter vos sources {#2-mount-your-sources}

Modifiez les `volumes` du service `contextindex` et montez chaque dossier à indexer **en lecture seule** sous `/sources` :

```yaml
    volumes:
      - contextindex-data:/data
      - contextindex-models:/data/models
      - /home/me/src/shop:/sources/shop:ro
      - /home/me/docs:/sources/docs:ro
```

Dans ContextIndex, enregistrez ensuite les **chemins du conteneur** (`/sources/shop`), et non ceux de l'hôte.

### 3. Démarrer {#3-start}

```bash
docker compose -f compose.release.yaml up -d
docker compose -f compose.release.yaml logs contextindex        # the one-time setup token
```

Ouvrez **http://127.0.0.1:5184**. Les requêtes atteignent le conteneur via le mappage de ports de Docker et ne sont donc jamais considérées comme locales : la
configuration au premier démarrage demande le jeton de configuration, comme toute configuration au premier démarrage. Copiez-le depuis le bandeau encadré ou la ligne de journal
`ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)`. Il est valable 30 minutes ; pour obtenir un nouveau
jeton : <span class="ci-ui" data-key="SetupTokenRequest">Demander un nouveau jeton</span> sur la page de configuration, ou
`docker compose -f compose.release.yaml exec contextindex contextindex setup-token --new` (le jeton précédent cesse de fonctionner). Consultez
[Le jeton de configuration](../getting-started/first-run-setup#the-setup-token).

Vous pouvez aussi créer l'administrateur dans le conteneur, sans navigateur :

```bash
docker compose -f compose.release.yaml exec contextindex contextindex setup-admin admin
```

### 4. Télécharger le modèle d'embedding {#4-download-the-embedding-model}

Dans l'interface (IA → Modèles et embeddings), ou :

```bash
docker compose -f compose.release.yaml exec contextindex contextindex models download
```

Les modèles sont stockés dans leur propre volume, `contextindex-models`, et sont donc conservés lors d'une réinitialisation du volume de données et des mises à niveau.

### Ce que définit le fichier de version publiée {#what-the-release-file-sets}

| Paramètre | Valeur | Raison |
|---|---|---|
| `ports` | `127.0.0.1:${CONTEXTINDEX_PORT:-5184}:8080` | Publication uniquement sur l'interface de bouclage de l'hôte. |
| `volumes` | `contextindex-data:/data`, `contextindex-models:/data/models` | Les données et les modèles sont conservés. |
| `read_only: true`, `tmpfs: /tmp` | | Le système de fichiers racine est en lecture seule ; les écritures s'effectuent dans `/data` et `/tmp`. |
| `security_opt: no-new-privileges:true`, `cap_drop: ALL` | | Aucune élévation de privilèges, aucune capacité Linux. |
| `restart: unless-stopped`, `stop_grace_period: 30s` | | Redémarrage après un plantage ou un redémarrage de la machine ; 30 s pour s'arrêter proprement. |
| Contrôle de santé | `/health`, intervalle de 30 s, délai de démarrage de 60 s | |

:::danger[Ports : ne publiez jamais sur toutes les interfaces par inadvertance]

Dans le conteneur, le serveur écoute sur toutes les interfaces du conteneur (ce qui est nécessaire pour la publication des ports). Ce que l'**hôte**
expose dépend du mappage de ports : `docker run -p 8080:8080 …` publie ContextIndex sur **toutes** les interfaces de l'hôte, et
les règles de pare-feu propres à Docker contournent les pare-feu de l'hôte tels que `ufw`. Liez toujours le port à l'interface de bouclage (`-p 127.0.0.1:5184:8080`), comme le font les fichiers
Compose, et placez un proxy inverse avec HTTPS devant le service pour une utilisation en équipe.

:::

## PostgreSQL : `compose.release.postgres.yaml` {#postgresql-composereleasepostgresyaml}

La surcouche ajoute un service `postgres` (l'image officielle `pgvector/pgvector`, version `0.8.7-pg17`, figée par empreinte) et
configure ContextIndex pour qu'il y utilise sa base de données de gestion.

### Le fichier `.env` {#the-env-file}

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
CONTEXTINDEX_DB_PASSWORD=<random password of the application role>
CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<a different random password of the superuser postgres>
```

Générez les mots de passe, par exemple avec `openssl rand -hex 24`. Les deux sont obligatoires : Compose refuse de démarrer sans eux
(`Set CONTEXTINDEX_DB_PASSWORD in .env`, `Set CONTEXTINDEX_DB_SUPERUSER_PASSWORD in .env`).

| Variable | Valeur par défaut | Signification |
|---|---|---|
| `CONTEXTINDEX_IMAGE` | – (obligatoire) | Nom de l'image, par exemple `ghcr.io/context-index/contextindex` |
| `CONTEXTINDEX_VERSION` | – (obligatoire) | Une version publiée explicite, jamais `latest` |
| `CONTEXTINDEX_PORT` | `5184` | Le port sur l'interface de bouclage de l'hôte |
| `CONTEXTINDEX_DB_PASSWORD` | – (obligatoire) | Mot de passe du **rôle applicatif** avec lequel ContextIndex se connecte |
| `CONTEXTINDEX_DB_SUPERUSER_PASSWORD` | – (obligatoire) | Mot de passe du superutilisateur `postgres`, uniquement pour l'administration (`psql`, `pg_dump`) ; ContextIndex ne l'utilise jamais |
| `CONTEXTINDEX_DB_USER` | `contextindex` | Nom du rôle applicatif |
| `CONTEXTINDEX_DB_RUNTIME_USER`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | `contextindex_runtime`, sans mot de passe (le [fichier de démarrage](#start-file) en génère un) | Un rôle d'exécution facultatif sans CREATEDB, créé lorsque le mot de passe est défini (voir ci-dessous) |
| `CONTEXTINDEX_PROJECTS_ON_POSTGRES` | `false` (le [fichier de démarrage](#start-file) écrit `true`) | `true` : au premier démarrage, le serveur fourni devient la base de données par défaut des nouveaux projets |

### Démarrer {#start}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F up -d
docker compose $F logs contextindex          # the setup token
```

ContextIndex attend que PostgreSQL soit opérationnel. La configuration au premier démarrage affiche l'étape de base de données en lecture seule :
<span class="ci-msg">La base de données est définie par la configuration (appsettings ou variables d'environnement) : PostgreSQL + pgvector.</span>
(voir [Configuration au premier démarrage](../getting-started/first-run-setup#when-the-database-is-set-by-configuration)).

### Ce que crée le script d'initialisation {#what-the-init-script-creates}

`docker/postgres/initdb/10-contextindex.sh` s'exécute **une seule fois**, en tant que superutilisateur, lorsque PostgreSQL initialise un volume **vide** :

1. le rôle applicatif `contextindex` (ou `CONTEXTINDEX_DB_USER`) : `LOGIN CREATEDB`, **sans** privilège de superutilisateur, sans `CREATEROLE`, sans
   réplication, sans `BYPASSRLS`, avec `CONTEXTINDEX_DB_PASSWORD` ;
2. pgvector dans `template1`, pour que chaque base de données de projet créée par la suite en dispose ;
3. la base de données de gestion `contextindex`, appartenant au rôle applicatif, avec pgvector ;
4. avec `CONTEXTINDEX_DB_RUNTIME_PASSWORD` : un rôle d'exécution (`contextindex_runtime` ou `CONTEXTINDEX_DB_RUNTIME_USER`), avec uniquement `LOGIN`.

Le script refuse de s'exécuter lorsque le rôle applicatif est identique au superutilisateur, lorsque les deux mots de passe sont identiques ou lorsqu'un nom n'est pas composé
de `a-z`, `0-9` et `_` (63 caractères au maximum, sans commencer par un chiffre). Les mots de passe peuvent aussi être fournis sous forme de fichiers
(`CONTEXTINDEX_DB_PASSWORD_FILE`, secrets Docker). Modifier les variables ultérieurement ne change rien : le script ne s'exécute plus sur un
volume existant.

:::info[Volumes créés avant le rôle dédié]

Les volumes créés avec les anciens fichiers Compose n'ont pas de rôle applicatif : ContextIndex s'y connecte en tant que superutilisateur `contextindex`.
Ils continuent de fonctionner. Pour les migrer vers un rôle applicatif distinct, suivez
[Mise à niveau → PostgreSQL dans Docker : passer à un rôle applicatif dédié](./upgrading#postgresql-in-docker-switch-to-a-dedicated-application-role).

:::

### Bases de données de projet sur PostgreSQL {#project-databases-on-postgresql}

Sur une nouvelle installation faite avec le [fichier de démarrage](#start-file), c'est déjà fait.

La surcouche définit uniquement la base de données de **gestion**. Les nouveaux projets utilisent des bases de données SQLite dans `/data` tant que vous n'avez pas enregistré le serveur PostgreSQL
dans **Administration → Connexions aux bases de données** :

| Champ | Valeur |
|---|---|
| <span class="ci-ui" data-key="HostOrIp">Nom d'hôte ou adresse IP</span> | `postgres` (le nom du service dans le réseau Compose) |
| <span class="ci-ui" data-key="Port">Port</span> | `5432` |
| <span class="ci-ui" data-key="ProvisioningUser">Utilisateur de provisionnement</span> | `contextindex` (le rôle applicatif) |
| <span class="ci-ui" data-key="Password">Mot de passe</span> | `CONTEXTINDEX_DB_PASSWORD` |
| <span class="ci-ui" data-key="RuntimeUser">Utilisateur d'exécution (recommandé)</span> | `contextindex_runtime` si vous l'avez créé, sinon vide |
| <span class="ci-ui" data-key="TlsMode">Mode SSL/TLS</span> | <span class="ci-ui" data-key="TlsDisable">Désactiver (non chiffré)</span> : le trafic reste à l'intérieur du réseau Compose |
| <span class="ci-ui" data-key="MaintenanceDatabase">Base de données de maintenance</span> | `postgres` |

Sélectionnez <span class="ci-ui" data-key="ObsTestConnection">Tester la connexion</span> : chaque vérification doit afficher <span class="ci-ui" data-key="CheckVerified">Vérifié</span> (TLS affiche
<span class="ci-ui" data-key="CheckUnknown">Inconnu – non testé</span> lorsque TLS est désactivé). Choisissez ensuite PostgreSQL comme valeur par défaut pour les nouveaux projets sur la même
page. Consultez [PostgreSQL avec pgvector](./postgresql) et [Échec des vérifications de connexion à PostgreSQL](../troubleshooting/postgresql-connection).

Le port PostgreSQL n'est pas publié sur l'hôte. Administrez le serveur via le conteneur :

```bash
docker compose $F exec postgres psql -U postgres -d contextindex
```

## À partir des sources : `compose.yaml` {#from-source-composeyaml}

```bash
docker compose up --build -d                                              # SQLite
docker compose -f compose.yaml -f compose.postgres.yaml up --build -d     # PostgreSQL (the same .env variables for the database)
docker compose logs contextindex                                          # the setup token
```

`compose.yaml` construit l'image `contextindex:local` à partir de `docker/Dockerfile` et la publie sur `127.0.0.1:5184`. Il ne comporte aucune
option de durcissement ni de volume distinct pour les modèles ; utilisez-le pour le développement et les tests.

## Sources et Git {#sources-and-git}

- Montez les sources **en lecture seule** (`:ro`) et enregistrez les chemins du conteneur (`/sources/...`).
- Git refuse les dépôts dont les fichiers appartiennent à un autre utilisateur que celui du conteneur (UID 1654), avec le message « dubious ownership ». Dans ce cas, un
  dossier en mode arbre de travail est lu comme de simples fichiers (sans branches, commits ni indicateurs de modifications non commitées). Exécutez le conteneur avec
  l'UID du propriétaire (`user: "1000:1000"` dans le service) ou, **uniquement pour les dépôts de confiance**, ajoutez
  `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES: "true"` à la section `environment` du service. L'image ne définit pas cette variable.
- Le mode de surveillance a besoin des événements du système de fichiers de l'hôte. Les dossiers d'un lecteur Windows montés dans Docker
  Desktop n'en envoient pas : les dossiers que le [fichier de démarrage](#start-file) monte sous Windows sont donc vérifiés chaque minute en
  mode *Surveillance*. Pour les dossiers que vous montez vous-même sous Windows, et sous macOS si les modifications ne sont pas détectées,
  utilisez le mode *Intervalle*.

## Configuration {#configuration}

Les clés de configuration sont des variables d'environnement du service `contextindex`, avec `__` comme séparateur :

```yaml
    environment:
      ContextIndex__DeploymentMode: Local
      ContextIndex__Chat__Allowed: "false"          # example: remove the AI chat
```

La CLI dans le conteneur (`docker compose exec contextindex contextindex …`) voit les mêmes variables. Pour les noms d'hôte autres que
`localhost` et `127.0.0.1` en mode Local, définissez `AllowedHosts`. Un serveur d'équipe s'exécute en mode Central derrière un proxy inverse : consultez
[Modes de déploiement](../administration/deployment-modes).

### Catalogue de plugins {#plugin-catalog}

Dans l'image officielle (`DOTNET_RUNNING_IN_CONTAINER=true`), l'adresse du catalogue de plugins signé provient uniquement de la configuration : définissez `ContextIndex__Plugins__Catalog__Url` (https). Les administrateurs ne peuvent alors ni définir ni modifier l'adresse dans l'interface, l'API ou la CLI (`409`, code de problème `plugin-catalog-locked`) ; activer ou désactiver le catalogue reste possible, sauf si `ContextIndex__Plugins__Catalog__Enabled` le définit aussi. Les adresses http locales de développement ne sont jamais acceptées dans le conteneur. Voir [Plugins](../administration/plugins#plugin-catalog-by-configuration).

```yaml
    environment:
      ContextIndex__Plugins__Catalog__Url: https://plugins.example.org/index.json
      ContextIndex__Plugins__Catalog__Enabled: "true"
```

## Mises à niveau, sauvegardes et mises à jour {#upgrades-backups-and-updates}

- **Mise à niveau :** définissez `CONTEXTINDEX_VERSION` sur la nouvelle version, puis exécutez `pull` et `up -d`. SQLite est sauvegardé et mis à niveau au démarrage ;
  PostgreSQL nécessite d'abord un `pg_dump` et `contextindex migrate --confirm-backup`. Consultez [Mise à niveau](./upgrading#docker).
- **Sauvegarde :** `docker compose -f compose.release.yaml exec contextindex contextindex backup` écrit une sauvegarde vérifiée dans
  `/data/backups` ; copiez-la hors du conteneur avec `docker compose -f compose.release.yaml cp contextindex:/data/backups ./backups`. Consultez
  [Sauvegarde et restauration](./backup-and-restore#docker).
- **Administration → Mises à jour** affiche les nouvelles versions, mais ne peut pas les télécharger dans un conteneur (il détecte le conteneur) ; vous effectuez
  toujours la mise à jour avec les commandes ci-dessus. ContextIndex n'a pas accès au socket Docker.

## Dépannage {#troubleshooting}

| Symptôme | Cause | Solution |
|---|---|---|
| `Set CONTEXTINDEX_IMAGE in .env (e.g. ghcr.io/<owner>/contextindex)` ou `Set CONTEXTINDEX_VERSION in .env to an explicit release version` | La variable est absente de `.env`. | Ajoutez-la ; le fichier doit se trouver à côté des fichiers Compose (ou utilisez `--env-file`). |
| <span class="ci-msg" data-key="SetupTokenInvalid">Le jeton de configuration n'est pas valide.</span> | Le jeton a été remplacé par un plus récent, ou mal saisi. | Copiez le jeton le plus récent depuis le journal, ou générez-en un : `docker compose $F exec contextindex contextindex setup-token --new`. |
| <span class="ci-msg" data-key="SetupTokenExpired">Le jeton de configuration a expiré. Demandez-en un nouveau et saisissez-le.</span> | Le jeton date de plus de 30 minutes. | Sélectionnez <span class="ci-ui" data-key="SetupTokenRequest">Demander un nouveau jeton</span> sur la page de configuration et copiez-le depuis le journal. |
| Le test de connexion de la configuration échoue avec `localhost` ou `127.0.0.1` comme hôte | Dans le conteneur, `localhost` désigne le conteneur ContextIndex lui-même, pas PostgreSQL. | PostgreSQL dans le même projet Compose : saisissez le nom de son service, `postgres`. PostgreSQL sur la machine hôte : saisissez `host.docker.internal` ; sous Linux, ajoutez aussi `extra_hosts: ["host.docker.internal:host-gateway"]` au service `contextindex` (`docker run` : `--add-host=host.docker.internal:host-gateway`). ContextIndex installé directement sur la machine (msi, pkg, deb, rpm, archive) : `localhost` est correct. Consultez [Configuration au premier démarrage → Quel hôte ?](../getting-started/first-run-setup#which-host-docker-and-localhost). |
| `contextindex init: CONTEXTINDEX_DB_PASSWORD must differ from the superuser password` dans le journal de `postgres` | Les deux mots de passe sont identiques. | Choisissez deux mots de passe différents, supprimez le volume (`docker volume rm <project>_contextindex-postgres`, uniquement s'il est nouveau et vide) et redémarrez. |
| ContextIndex attend `postgres` indéfiniment | Le script d'initialisation a échoué, donc le contrôle de santé ne réussit jamais. | Exécutez `docker compose $F logs postgres` ; corrigez les variables ; une initialisation échouée laisse un volume incomplet, supprimez-le. |
| La modification de `CONTEXTINDEX_DB_PASSWORD` bloque l'accès de ContextIndex | Le mot de passe du rôle a été défini une seule fois à l'initialisation. | Modifiez-le aussi dans PostgreSQL : `ALTER ROLE contextindex PASSWORD '…'` (en tant que `postgres`), puis redémarrez. |
| Un dossier monté n'est pas indexé | Il n'est pas monté, le chemin du conteneur est incorrect, ou l'UID 1654 n'a pas l'autorisation de lecture. | Vérifiez les `volumes`, enregistrez `/sources/...`, vérifiez les autorisations. |
| <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs est un dossier de votre ordinateur que ContextIndex dans Docker ne voit pas. Relancez le fichier de démarrage (start-contextindex) et ajoutez ce dossier ou un dossier parent, ou montez-le dans votre fichier Compose ; puis choisissez-le à nouveau.</span> | Le dossier de votre ordinateur n'est pas monté dans le conteneur. | Relancez le [fichier de démarrage](#start-file) et ajoutez-le (ou un dossier parent), ou montez-le dans votre fichier Compose. |
| `Not added: … holds this folder with the database passwords (.env)` ou `… is a whole drive` | Le fichier de démarrage refuse un lecteur, un dossier du système d'exploitation et un dossier qui contient le dossier de démarrage. | Choisissez le dossier qui contient vos projets. |
| Informations Git manquantes pour un dépôt | Contrôle de propriété de Git. | Consultez [Sources et Git](#sources-and-git). |
| *400 Bad Request* | Accès sous un autre nom d'hôte en mode Local. | Utilisez `http://127.0.0.1:5184` ou définissez `AllowedHosts`. |

Pour en savoir plus : [Dépannage](../troubleshooting/).

## Pages connexes {#related-pages}

- [Configuration au premier démarrage](../getting-started/first-run-setup)
- [PostgreSQL avec pgvector](./postgresql)
- [Mise à niveau](./upgrading), [Sauvegarde et restauration](./backup-and-restore), [Désinstallation](./uninstall)
