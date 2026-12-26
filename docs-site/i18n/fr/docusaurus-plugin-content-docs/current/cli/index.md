---
title: "Référence de la CLI"
description: "La commande contextindex : sa provenance, la façon dont elle trouve le répertoire de données et la base de données, ses options, sa sortie et ses codes de sortie."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex` est l'outil en ligne de commande de ContextIndex. Tout ce qu'un administrateur ou un utilisateur peut faire dans l'interface web peut aussi
être fait avec lui : les projets et leurs dossiers, les exécutions d'indexation, la recherche et les vues de connaissances, les utilisateurs, les autorisations et les clés d'API, les modèles
d'embedding et de chat avec leur matériel, la supervision, les journaux, le journal d'audit, les paramètres, les notifications, les mises à jour et les plugins. Il exécute aussi le serveur
MCP local pour les agents de programmation, crée le premier administrateur, récupère les comptes, migre les bases de données et réalise des sauvegardes vérifiées.

Il fonctionne selon deux modes :

- **Mode local** (par défaut) : dans son propre processus, **directement sur le répertoire de données et la base de données**. Il ne nécessite ni serveur, ni clé d'API, ni
  connexion : toute personne qui peut l'exécuter avec un accès au répertoire de données agit en tant qu'administrateur local. Une application web qui s'exécute simultanément
  sur le même répertoire de données voit les modifications (voir [Exécution en parallèle de l'application web](#running-next-to-the-web-app)).
- **Mode distant** : avec `--server <url>` (ou `CONTEXTINDEX_SERVER`), la commande appelle l'API HTTP d'un serveur en cours d'exécution avec une clé d'API
  ([Mode distant](./remote-mode.md)). Les commandes qui modifient ce qu'un serveur en cours d'exécution conserve en mémoire (appareils, modèles chargés, exécutions d'indexation,
  journaux, politique de connexion, canaux de notification, supervision) ne fonctionnent que de cette manière.

Chaque commande est répertoriée avec ses options, son mode, son point d'accès et ses entrées d'audit dans la [référence des commandes](./reference.mdx), générée à partir
de l'outil lui-même.

## Commandes {#commands}

Les commandes ont la forme `contextindex <noun> <verb> [arguments] [options]`. Les groupes (toutes les commandes : [référence des commandes](./reference.mdx)) :

| Groupe | Couverture | Mode | Page |
|---|---|---|---|
| `mcp` | Le serveur MCP local en lecture seule sur stdin/stdout pour les agents de programmation | local | [contextindex mcp](./mcp.md) |
| `index`, `indexing status`, `runs …` | Indexe les projets (dans ce processus, ou met des exécutions en file d'attente sur le serveur) ; état des exécutions avec progression en direct, journal, diagnostics, annulation, nouvelle tentative | les deux / distant | [contextindex index](./index-command.md) |
| `search`, `documents …`, `entities …`, `tables show`, `graph …`, `reports …` | La recherche et les vues de connaissances | les deux / distant | [contextindex search](./search.md) |
| `projects …` | Crée, affiche, met à jour, active, désactive et supprime des projets ; dossiers, règles de fichiers, liens, Git, structure, modèle d'embedding, base de données | les deux / distant | [contextindex projects](./projects.md) |
| `api-keys …` | Crée (utilisateur, portées, expiration), répertorie et révoque des clés d'API | les deux | [Mode distant](./remote-mode.md#api-keys) |
| `users …`, `permissions …`, `sign-in …`, `oauth-clients …` | Utilisateurs, autorisations sur les projets, politique de connexion, clients OAuth ; `setup-admin`, `reset-password`, `unlock`, `reset-sign-in-methods` | les deux / distant | [Utilisateurs](./users.md) |
| `account …`, `alerts …` | Tes propres notifications, ta langue et ton utilisation ; la cloche des notifications | distant | [référence des commandes](./reference.mdx#account) |
| `models …`, `embedding …` | Modèles d'embedding (catalogue et Hugging Face), profils, matériel (appareils, épinglage, déchargement après inactivité, chargement et déchargement), DirectML | les deux / distant | [contextindex models](./models.md) |
| `chat …` | Les conversations et les modèles de chat (téléchargement, chargement, éjection, appareils, paramètres, secrets) | distant | [référence des commandes](./reference.mdx#chat) |
| `monitoring …`, `logs …`, `observability …`, `audit …` | La supervision, le stockage des journaux, l'export de télémétrie, le journal d'audit | distant (audit : les deux) | [référence des commandes](./reference.mdx#monitoring) |
| `settings …`, `notifications …`, `updates …`, `usage-statistics …`, `database …`, `connectors …`, `storage …`, `source-policy …`, `support` | Administration | les deux / distant | [référence des commandes](./reference.mdx#settings) |
| `plugins …` | Paquets de plugins, approbations, licences, clés d'éditeurs | les deux / distant | [contextindex plugins](./plugins.md) |
| `token-analytics …`, `diagnostics`, `extensions …`, `top-bar …`, `ui-contributions …`, `cloud …` | Analyse des jetons, diagnostics, points d’extension et accélération, la barre supérieure, pages et actions de plugins, ContextIndex Cloud | voir la référence | [référence des commandes](./reference.mdx#token-analytics) |
| `setup-token`, `migrate`, `backup`, `info`, `version`, `service …` | Configuration initiale, migrations de schéma, sauvegardes, détails de l'installation, le service | local | [contextindex migrate](./migrate.md), [backup](./backup.md), [info](./info.md), [service](./service.md) |
| `help`, `--help`, `-h` | Affiche le texte d'aide | – | [ci-dessous](#usage-text) |

## Où l'obtenir {#where-to-get-it}

| Installation | La CLI | Commande d'exécution |
|---|---|---|
| Archive de version (Windows, Linux, macOS) | Le dossier `cli/` de l'archive, à côté de `web/`. Autonome : aucune installation de .NET nécessaire. | `cli/contextindex` (Windows : `cli\contextindex.exe`) |
| Outil .NET (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | Les paquets `ContextIndex.Cli*.nupkg` de la version, installés avec `dotnet tool install` ([ci-dessous](#net-tool)). Dépend du framework : nécessite le SDK .NET 11. | `contextindex` (dans le `PATH` après une installation globale) |
| Image Docker | Incluse dans `/app/cli`, avec un script de lancement `contextindex` dans le `PATH` du conteneur | `docker compose exec contextindex contextindex <command>` |
| À partir du code source | Le projet `src/ContextIndex.Cli` (nom de l'assembly `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Compilation personnelle | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (dépend du framework : nécessite le runtime ASP.NET Core 11) | `<dir>/contextindex` |

### En tant qu'outil .NET {#net-tool}

Sur les machines où le SDK .NET 11 est installé (postes de développement), la CLI peut être installée en tant qu'outil .NET, sous la commande `contextindex`. Il s'agit du
même programme que celui du dossier `cli/` des archives, mais il dépend du framework : il s'exécute avec les runtimes .NET 11 et ASP.NET Core 11 du SDK, et
`dotnet tool update` le remplace.

Chaque version contient six paquets : `ContextIndex.Cli.<version>.nupkg` (le paquet dont tu indiques le nom à l'installation) et un paquet par
plateforme, `ContextIndex.Cli.<rid>.<version>.nupkg` pour `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64` et `osx-arm64`, contenant uniquement les
bibliothèques natives de cette plateforme (ONNX Runtime, SQLite). `dotnet tool install` sélectionne le bon paquet ; télécharge donc les six (ou au moins le
premier et celui de ta plateforme) dans un même dossier et vérifie-les (`sha256sum -c SHA256SUMS.txt --ignore-missing` et la signature de `SHA256SUMS.txt`,
[Vérifier un téléchargement](../installation/verify-download.md#net-tool)).

| Tâche | Commande |
|---|---|
| Installation | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (les préversions nécessitent la valeur exacte de `--version`) |
| Mise à jour | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| Vérification | `contextindex --version` |
| Désinstallation | `dotnet tool uninstall -g ContextIndex.Cli` |

Utilise **`--source <folder>`** : l'installation utilise uniquement les paquets téléchargés, fonctionne hors ligne et ne peut pas récupérer un paquet du même
nom depuis un autre flux. `--add-source <folder>` fonctionne également, mais interroge aussi les flux configurés, tels que nuget.org ; les paquets
n'y sont pas publiés. `--tool-path <dir>` à la place de `-g` installe l'outil dans un dossier de ton choix.

L'outil utilise le même répertoire de données que l'hôte web et la CLI de l'archive (`--data`, `ContextIndex__DataDirectory` ou la valeur
par défaut de la plateforme). Maintiens l'outil et l'hôte web à la **même version** : les commandes ordinaires et le serveur MCP sur stdio ne mettent jamais à niveau un
schéma de base de données existant et refusent un schéma plus récent ([Règles de schéma](#schema-rules), [Mise à niveau](../installation/upgrading.md)). Les autres
plateformes (par exemple `osx-x64` ou Alpine/musl) ne disposent d'aucun paquet d'outil ; utilise les archives ou compile à partir du code source.

:::tip[Ajoute-le au PATH]

Les agents de programmation lancent eux-mêmes `contextindex mcp`. Indique-leur le chemin complet de l'exécutable ou ajoute le dossier `cli` de
l'installation au `PATH`, afin que la simple commande `contextindex` fonctionne dans tous les interpréteurs de commandes.
[Installer la CLI](./install.md) explique comment procéder sous Windows, Linux, macOS et dans Docker, et que faire lorsque la commande n'est
*pas reconnue*.

:::

Dans l'image Docker, le script de lancement exécute `dotnet /app/cli/contextindex.dll` avec l'environnement du conteneur. Le répertoire de données y
est `/data` (`ContextIndex__DataDirectory=/data`) ; une commande exécutée dans le conteneur travaille donc sur les mêmes données que l'application web :

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Utilisation {#usage}

```text
contextindex <command> [arguments] [options]
```

### Arguments et options {#arguments-and-options}

- Une commande compte d'un à trois mots (`index`, `projects add`, `embedding hardware pin`) ; la commande la plus longue qui correspond aux premiers mots
  l'emporte. Tous les mots suivants qui ne commencent pas par `--` sont des arguments positionnels (par exemple les identifiants de projet de `index`, ou les
  mots d'une requête `search`).
- `--name value` et `--name=value` définissent une option. Chaque commande sait lesquelles de ses options sont des **indicateurs** (sans valeur) ; un indicateur
  n'absorbe donc jamais le mot suivant. `--flag=value` est une erreur (<span class="ci-msg">error: The option '--json' takes no value.</span>).
- Une option fournie deux fois conserve sa **dernière** valeur, sauf les options marquées *répétable* dans la référence (par exemple `--folder`).
- **Les options inconnues sont des erreurs.** Chaque commande accepte uniquement ses propres options et les options globales. Toute autre option, ainsi qu'une option
  sans sa valeur, arrête la commande avant toute action, avec l'aide de la commande et le code de sortie `2` :
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit, ….</span>,
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> ou
  <span class="ci-msg">error: The option '--project' needs a value.</span>
- `contextindex <command> --help` affiche l'utilisation, le mode, le point d'accès, les entrées d'audit et les options de la commande (code de sortie `0`) ;
  `contextindex <noun>` seul exécute `<noun> list` lorsque cette commande existe (`projects`, `models`, `plugins`), sinon il répertorie les commandes de ce groupe.
- Les options peuvent être placées n'importe où après la commande ; `--data`, `--server` et `--api-key-file` également avant celle-ci.
- Les commandes destructives demandent confirmation avant d'agir, comme les boîtes de dialogue de confirmation de l'interface web. Sans terminal (scripts, entrée
  redirigée), elles nécessitent `--yes` ; les confirmations saisies de l'interface (un identifiant de projet, `DELETE`, `CHANGE ALL`, un identifiant de plugin) sont saisies
  à l'invite ou fournies par `--yes`.

:::warning[Mets les chemins et les requêtes entre guillemets]

Mets entre guillemets les valeurs qui contiennent des espaces, des points-virgules ou des caractères interprétés par le shell, par exemple `--folder "docs=C:\My docs;kind=documentation"`. Dans
PowerShell et bash, un `;` sans guillemets termine la commande.

:::

### Options globales {#global-option}

| Option | Effet |
|---|---|
| `--data <dir>` | Mode local : le répertoire de données pour cet appel. Il remplace `ContextIndex__DataDirectory` et `CONTEXTINDEX_DATA`. |
| `--server <url>` | Mode distant : l'adresse du serveur (par défaut `CONTEXTINDEX_SERVER`). Incompatible avec `--data`. |
| `--api-key-file <file>` | Mode distant : un fichier contenant la clé d'API (par défaut `CONTEXTINDEX_API_KEY`). La clé n'est jamais une option de la ligne de commande. |
| `--json` | Affiche le résultat au format JSON (en mode distant, le JSON de l'API). Toutes les commandes de lecture le proposent. |
| `--yes` | Confirme une action destructive sans demander (scripts). |
| `--help` | Affiche l'aide de la commande. |

### Texte d'aide {#usage-text}

`contextindex help`, `contextindex --help` et `contextindex -h` affichent le texte d'aide et se terminent avec le code de sortie `0` ; `contextindex`
sans commande l'affiche également, mais se termine avec le code de sortie `1`. Il répertorie chaque commande avec son mode (`L` local, `R` distant, `LR` les deux)
et son résumé, générés à partir des mêmes définitions que la [référence des commandes](./reference.mdx). Une commande inconnue affiche
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> suivi du texte d'aide, avec le code de sortie `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [options]

Commands (contextindex <command> --help shows the options of a command; L = local, R = remote mode):

  mcp                                          L   Run the local read-only MCP server on stdio (for coding agents).

  index [project ...]                          LR  Index projects: in this process (local), or queue runs on the server (remote; --wait follows them).

  search <query>                               LR  Search the index (hybrid, keyword or semantic).
  …
```

## Configuration {#configuration}

La CLI lit sa configuration uniquement dans les **variables d'environnement** et `--data`. Elle ne lit **pas** `appsettings.json` (ni
le sien ni celui de l'application web) et n'accepte aucune substitution `--Section:Key=value`. Les paramètres qu'un administrateur a définis dans le fichier
`appsettings.json` de l'application web doivent être repris sous forme de variables d'environnement pour la CLI ; sinon, la CLI utilise ses valeurs par défaut.

Les variables d'environnement utilisent la forme .NET habituelle : `ContextIndex__Database__Provider` correspond à la clé `ContextIndex:Database:Provider`. Chaque
clé de la [référence de configuration](../administration/configuration-reference.mdx) peut être définie de cette manière. Les plus importantes pour
la CLI sont les suivantes :

| Variable | Utilisation |
|---|---|
| `ContextIndex__DataDirectory` | Le répertoire de données (remplacé par `--data`). Les `%VARIABLES%` qu'il contient sont développées. |
| `CONTEXTINDEX_DATA` | Le répertoire de données lorsque ni `--data` ni `ContextIndex__DataDirectory` n'est défini. |
| `ContextIndex__Database__Provider` | `Sqlite` ou `PostgreSql`. Définir cette variable (ou une chaîne de connexion) rend la base de données « définie par la configuration ». |
| `ContextIndex__Database__ConnectionString` | La base de données de gestion. Obligatoire pour `PostgreSql` ; sans elle, la CLI s'arrête avec <span class="ci-msg">A connection string is required for PostgreSQL (ContextIndex__Database__ConnectionString).</span> |
| `ContextIndex__Database__Migrations__BackupDirectory` | L'emplacement des sauvegardes de `backup` et des sauvegardes avant mise à niveau de `migrate` (par défaut `<data>/backups`). |
| `ContextIndex__Database__Migrations__LockTimeoutSeconds` | La durée pendant laquelle `migrate` attend un autre processus qui modifie le schéma (par défaut `120`). |
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | Le certificat PFX qui chiffre le trousseau de clés au repos. Il doit être identique à celui de l'application web. |
| `ContextIndex__Plugins__Enabled` | Chargement des plugins, activé par défaut ; `plugins install` est refusé tant qu'il vaut `false`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | Les racines sources autorisées par rapport auxquelles `projects add` vérifie les dossiers. |
| `ContextIndex__Models__DownloadBaseUrl` | Un miroir pour `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | Le mot de passe pour `setup-admin` et `reset-password`, sans invite de saisie. |
| `CONTEXTINDEX_USER_PASSWORD` | Le mot de passe de `users create`, sans invite de saisie. |
| `CONTEXTINDEX_SECRET` | La valeur de `sign-in secret-set`, `chat secrets set` et `notifications set --smtp-password`, sans invite de saisie. |
| `CONTEXTINDEX_DB_CONNECTION_STRING` | La chaîne de connexion de `database test` et `database select` avec `--connection-string`. |
| `CONTEXTINDEX_DB_PASSWORD`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | Les mots de passe de `connectors save`, pour qu’ils ne figurent pas dans le fichier du connecteur. |
| `CONTEXTINDEX_SERVER`, `CONTEXTINDEX_API_KEY` | Mode distant : le serveur et la clé d'API ([Mode distant](./remote-mode.md)). |
| `Logging__LogLevel__ContextIndex` | Davantage de journaux, par exemple `Information` ou `Debug` (par défaut : avertissements et erreurs uniquement). |

### Le répertoire de données {#the-data-directory}

Il est choisi dans cet ordre :

1. `--data <dir>` ;
2. `ContextIndex__DataDirectory` ;
3. `CONTEXTINDEX_DATA` ;
4. la valeur par défaut de la plateforme : Windows `%LOCALAPPDATA%\ContextIndex`, macOS `~/Library/Application Support/ContextIndex`, Linux
   `$XDG_DATA_HOME/contextindex`, sinon `~/.local/share/contextindex`.

La valeur par défaut dépend de l'**utilisateur** qui exécute la commande. Lorsque l'application web s'exécute en tant que service sous un autre compte, ou avec un répertoire de données
défini dans sa configuration, indique le même répertoire à la CLI avec `--data` ou `ContextIndex__DataDirectory`. Consulte
[Le répertoire de données](../administration/data-directory.md) pour connaître le contenu du dossier.

Chaque commande locale écrit sur la sortie d'erreur standard le répertoire qu'elle utilise (`Local mode, data directory: …`). La CLI cherche
aussi un service ContextIndex sur cet ordinateur (service Windows, unité systemd ou démon launchd). Si le service utilise un autre répertoire :

- une commande qui modifie des données, sans `--data`, `ContextIndex__DataDirectory` ni `CONTEXTINDEX_DATA`, **n'est pas exécutée** (code de
  sortie `2`) ;
- une commande qui ne fait que lire, et toute commande avec un répertoire que tu as choisi, s'exécute avec un `warning:` indiquant que le
  service ne voit pas ce répertoire.

La valeur par défaut ne bascule pas vers le répertoire du service, car son trousseau de clés et les droits de ses fichiers appartiennent au
compte du service. Pour atteindre l'installation en cours d'exécution, utilise le [mode distant](./remote-mode.md).

### La base de données {#the-database}

La CLI utilise la même base de données que l'application web, choisie dans cet ordre :

1. **Configuration** : `ContextIndex__Database__Provider` et/ou `ContextIndex__Database__ConnectionString` sont définis ;
2. **`database.json`** dans le répertoire de données : la sélection enregistrée lors de la configuration au premier démarrage ou sous *Administration → Base de données*. Sa
   chaîne de connexion est chiffrée avec le trousseau de clés dans `<data>/keys` ;
3. **Par défaut** : SQLite dans `<data>/contextindex.db`.

`contextindex info` indique lequel des trois cas s'applique (`databaseSource` : `configuration`, `database.json` ou `default`).

:::warning[Même compte, mêmes clés]

La CLI déchiffre `database.json` avec le trousseau de clés de l'installation. Sous Windows, les clés sont protégées par DPAPI pour le **compte
utilisateur** qui les a créées (sauf si un certificat est configuré) : exécute la CLI sous le compte du service de l'application web, sinon
le trousseau de clés ne peut pas être lu. Sous Linux et macOS, configure le même `ContextIndex__DataProtection__CertificatePath` que pour l'application
web.

:::

### Règles de schéma {#schema-rules}

La plupart des commandes peuvent **créer** une base de données vide, mais ne **mettent jamais à niveau** une base existante. Si la base de données a été écrite par une version
plus ancienne, elles s'arrêtent avec <span class="ci-msg">The database schema is older than this ContextIndex version (&lt;version&gt;; pending
migrations: &lt;list&gt;). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host)
first.</span> Une base de données provenant d'une version **plus récente** est refusée par toutes les commandes. Seuls `migrate` (et l'application web) effectuent la mise à niveau ;
`migrate status` et `backup` fonctionnent sur les bases de données anciennes, récentes et pas encore initialisées. `mcp` ne crée ni ne modifie jamais de base de données. Plus de détails
sur [contextindex migrate](./migrate.md).

## Sortie {#output}

- Les résultats sont envoyés sur la **sortie standard** : du texte brut (tableaux et lignes `name: value`), ou du JSON avec `--json` (toutes les commandes de lecture ; en mode
  distant, le JSON de l'API). `info` affiche toujours du JSON.
- Les **avertissements** (lignes commençant par `warning: `), les **erreurs** (`error: `), les remarques (`note: `), la progression, les invites de saisie et tous les journaux sont envoyés sur
  la **sortie d'erreur standard**. La redirection de la sortie standard capture donc uniquement les résultats ; `api-keys create` n'y affiche que le secret.
- Niveau de journalisation : avertissements et erreurs par défaut. Pour plus de détails : `Logging__LogLevel__ContextIndex=Information`.
- Les textes sont en anglais ; la CLI n'utilise pas les langues de l'interface.

## Codes de sortie {#exit-codes}

| Code | Signification |
|---|---|
| `0` | Réussite. Également : `help`, `--help`, `-h` ; une recherche sans résultats ; `index` lorsque chaque projet s'est terminé avec l'état *Succeeded* ou *CompletedWithErrors*. |
| `1` | Aucune commande fournie (le texte d'aide est affiché). `index` : au moins un projet a échoué, a été annulé ou était en cours d'indexation par un autre processus. `runs show --watch` : l'exécution n'a pas réussi. `models verify` : un fichier est manquant ou sa somme de contrôle est incorrecte. `models delete` : le modèle n'est pas installé. `migrate` : une base de données de projet n'a pas pu être vérifiée ou mise à niveau. Une confirmation a reçu la réponse non. |
| `2` | La commande n'a pas pu s'exécuter ; une ligne `error: …` explique pourquoi (commande inconnue, option inconnue ou option sans sa valeur, argument manquant, erreur de validation, élément introuvable, conflit, migration refusée, sauvegarde échouée, autre erreur de base de données, `--yes` manquant sans terminal, …). `migrate status` : la base de données provient d'une version plus récente. |
| `3` | Un **serveur n'a pas pu être joint** ou n'a pas répondu à temps : le serveur de base de données PostgreSQL, l'hôte de téléchargement des modèles ou, en mode distant, le serveur ContextIndex (y compris ses réponses `5xx` et `429`). Une ligne `error:` indique ce qui n'a pas pu être joint et les vérifications à effectuer, par exemple <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> Réessayer plus tard peut aider. |
| `4` | Mode distant : le serveur a refusé la clé d'API (`401` : clé inconnue, expirée ou révoquée, propriétaire désactivé) ou son autorisation (`403` : par exemple une clé sans la portée `write` ou `admin`). |
| `service status` | `3` : installé mais arrêté ; `4` : non installé (voir [contextindex service](./service.md#exit-codes)). |

Les scripts peuvent se fier à `0` pour la réussite, réessayer sur `3`, vérifier la clé sur `4` et lire la sortie pour tout autre code.

## Exécution en parallèle de l'application web {#running-next-to-the-web-app}

- L'**indexation** prend le même verrou par projet que l'application web (un fichier dans `<data>/locks`), ce qui empêche deux
  processus d'indexer un projet en même temps. `contextindex index` ignore un projet que l'application web est en train d'indexer et le signale ; `contextindex index --server …`
  met plutôt l'exécution en file d'attente sur le serveur.
- Les modifications des **projets et paramètres** effectuées en mode local sont **signalées** à une application web qui utilise le même répertoire de données : la CLI écrit un petit fichier
  dans `<data>/signals`, l'application web le lit dans les deux secondes et réagit comme si la modification avait été effectuée dans son interface (elle actualise ses
  surveillances de dossiers, met en file d'attente une exécution de changement de configuration, annule les exécutions d'un projet supprimé, recharge les paramètres système). Les utilisateurs,
  les autorisations et les clés d'API sont lus dans la base de données à chaque requête (les autorisations sont mises en cache pendant environ 20 secondes).
- Les modifications apportées par la CLI aux **modèles et plugins** sont visibles dans l'application web en cours d'exécution : un modèle téléchargé est utilisé lors de sa prochaine
  exécution d'indexation, un paquet de plugin installé apparaît sous *Administration → Plugins* sans redémarrage.
- Ce qu'un serveur en cours d'exécution conserve **en mémoire** (appareils des modèles chargés, runtime du chat, indexation en cours, stockage des journaux, politique de
  connexion, canaux de notification, supervision) ne peut pas être modifié depuis un autre processus : ces commandes fonctionnent uniquement en mode distant et l'indiquent
  sans `--server`.
- Les **modifications de schéma** sont sérialisées par un verrou (SQLite : `<database file>.schema.lock` ; PostgreSQL : un verrou consultatif).
- Avec **PostgreSQL**, chaque processus CLI possède ses propres pools de connexions. Prévois une marge pour eux dans le paramètre `max_connections` du serveur.
- Chaque modification effectuée en mode local est consignée dans le journal d'audit avec l'acteur `cli:<operating-system user>` sur le canal `cli` ; en mode
  distant, le propriétaire de la clé d'API est l'acteur, sur le canal `api`.

## Pages connexes {#related-pages}

- [Exécuter ContextIndex depuis Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server) : exécution de la CLI
  depuis la solution.
- [Connecter un agent de programmation](../mcp/connect-a-client.md) : configurations des clients pour `contextindex mcp`.
- [Référence de configuration](../administration/configuration-reference.mdx).
- [Mise à niveau](../installation/upgrading.md) et [Sauvegarde et restauration](../installation/backup-and-restore.md).
