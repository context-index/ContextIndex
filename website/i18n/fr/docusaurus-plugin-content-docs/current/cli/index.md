---
title: "Référence de la CLI"
description: "La commande contextindex : sa provenance, la façon dont elle trouve le répertoire de données et la base de données, ses options, sa sortie et ses codes de sortie."
---

`contextindex` est l'outil en ligne de commande de ContextIndex. Il exécute le serveur MCP local pour les agents de programmation, indexe les
projets et y effectue des recherches, crée le premier administrateur, récupère les comptes, gère les modèles d'embedding et les plugins, migre les bases de données et
réalise des sauvegardes vérifiées.

La CLI fonctionne **dans son propre processus, directement sur le répertoire de données et la base de données**. Elle ne communique pas avec une application web en cours d'exécution par HTTP et
ne nécessite ni clé d'API ni connexion : toute personne qui peut l'exécuter avec un accès au répertoire de données agit en tant qu'administrateur local. Une application web qui s'exécute
simultanément sur le même répertoire de données voit les modifications (projets, modèles, plugins), et les deux n'indexent jamais le même projet
en même temps (voir [Exécution en parallèle de l'application web](#running-next-to-the-web-app)).

## Commandes {#commands}

| Commande | Fonction | Page |
|---|---|---|
| `mcp` | Le serveur MCP local en lecture seule sur stdin/stdout pour les agents de programmation | [contextindex mcp](./mcp.md) |
| `index [project ...] [--full]` | Indexe les projets dans ce processus | [contextindex index](./index-command.md) |
| `search <query> [--project id] [--mode …] [--limit n]` | Effectue une recherche dans l'index | [contextindex search](./search.md) |
| `projects list`, `projects add`, `projects remove` | Répertorie, crée et retire des projets | [contextindex projects](./projects.md) |
| `setup-admin`, `reset-password`, `unlock` | Crée le premier administrateur, réinitialise un mot de passe, lève un verrouillage | [Utilisateurs](./users.md) |
| `models list`, `download`, `verify`, `delete` | Gère les modèles d'embedding locaux | [contextindex models](./models.md) |
| `plugins list`, `install`, `uninstall` | Gère les paquets de plugins | [contextindex plugins](./plugins.md) |
| `migrate [status]` | Affiche ou applique les migrations de schéma | [contextindex migrate](./migrate.md) |
| `backup`, `backup verify` | Réalise et contrôle des sauvegardes vérifiées | [contextindex backup](./backup.md) |
| `info`, `version`, `--version` | Détails de l'installation et version | [info et version](./info.md) |
| `service install`, `uninstall`, `status` | Exécute l'hôte web en tant que service Windows ou service systemd | [contextindex service](./service.md) |
| `help`, `--help`, `-h` | Affiche le texte d'aide | [ci-dessous](#usage-text) |

## Où l'obtenir {#where-to-get-it}

| Installation | La CLI | Commande d'exécution |
|---|---|---|
| Archive de version (Windows, Linux, macOS) | Le dossier `cli/` de l'archive, à côté de `web/`. Autonome : aucune installation de .NET nécessaire. | `cli/contextindex` (Windows : `cli\contextindex.exe`) |
| Outil .NET (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | Les paquets `ContextIndex.Cli*.nupkg` de la version, installés avec `dotnet tool install` ([ci-dessous](#net-tool)). Dépend du framework : nécessite le SDK .NET 11. | `contextindex` (dans le `PATH` après une installation globale) |
| Image Docker | Incluse dans `/app/cli`, avec un script de lancement `contextindex` dans le `PATH` du conteneur | `docker compose exec contextindex contextindex <command>` |
| À partir du code source | Le projet `src/ContextIndex.Cli` (nom de l'assembly `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Compilation personnelle | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (dépend du framework : nécessite le runtime ASP.NET Core 11) | `<dir>/contextindex` |

### En tant qu'outil .NET {#net-tool}

Sur les machines où le SDK .NET 11 est installé (postes de développement), la CLI peut être installée en tant qu'outil .NET, sous la commande `contextindex`. Il s'agit du
même programme que celui du dossier `cli/` des archives, mais il dépend du framework : il s'exécute avec les runtimes .NET 11 et ASP.NET Core 11 du SDK, et
`dotnet tool update` le remplace.

Chaque version contient cinq paquets : `ContextIndex.Cli.<version>.nupkg` (le paquet dont vous indiquez le nom à l'installation) et un paquet par
plateforme, `ContextIndex.Cli.<rid>.<version>.nupkg` pour `win-x64`, `linux-x64`, `linux-arm64` et `osx-arm64`, contenant uniquement les
bibliothèques natives de cette plateforme (ONNX Runtime, SQLite). `dotnet tool install` sélectionne le bon paquet ; téléchargez donc les cinq (ou au moins le
premier et celui de votre plateforme) dans un même dossier et vérifiez-les (`sha256sum -c SHA256SUMS.txt --ignore-missing` et la signature de `SHA256SUMS.txt`,
[Vérifier un téléchargement](../installation/verify-download.md#net-tool)).

| Tâche | Commande |
|---|---|
| Installation | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (les préversions nécessitent la valeur exacte de `--version`) |
| Mise à jour | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| Vérification | `contextindex --version` |
| Désinstallation | `dotnet tool uninstall -g ContextIndex.Cli` |

Utilisez **`--source <folder>`** : l'installation utilise uniquement les paquets téléchargés, fonctionne hors ligne et ne peut pas récupérer un paquet du même
nom depuis un autre flux. `--add-source <folder>` fonctionne également, mais interroge aussi les flux configurés, tels que nuget.org ; les paquets
n'y sont pas publiés. `--tool-path <dir>` à la place de `-g` installe l'outil dans un dossier de votre choix.

L'outil utilise le même répertoire de données que l'hôte web et la CLI de l'archive (`--data`, `ContextIndex__DataDirectory` ou la valeur
par défaut de la plateforme). Maintenez l'outil et l'hôte web à la **même version** : les commandes ordinaires et le serveur MCP sur stdio ne mettent jamais à niveau un
schéma de base de données existant et refusent un schéma plus récent ([Règles de schéma](#schema-rules), [Mise à niveau](../installation/upgrading.md)). Les autres
plateformes (par exemple `win-arm64` ou Alpine/musl) ne disposent d'aucun paquet d'outil ; utilisez les archives ou compilez à partir du code source.

:::tip[Ajoutez-le au PATH]

Les agents de programmation lancent eux-mêmes `contextindex mcp`. Indiquez-leur le chemin complet de l'exécutable ou ajoutez le dossier `cli` de
l'installation au `PATH`, afin que la simple commande `contextindex` fonctionne dans tous les interpréteurs de commandes.

:::

Dans l'image Docker, le script de lancement exécute `dotnet /app/cli/contextindex.dll` avec l'environnement du conteneur. Le répertoire de données y
est `/data` (`ContextIndex__DataDirectory=/data`) ; une commande exécutée dans le conteneur travaille donc sur les mêmes données que l'application web :

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Utilisation {#usage}

```text
contextindex <command> [arguments] [--data <data-directory>]
```

### Arguments et options {#arguments-and-options}

L'analyseur est volontairement simple et ne comporte aucune dépendance :

- Le **premier** mot qui ne commence pas par `--` est la commande ; tous les mots suivants de ce type sont des arguments positionnels (par exemple les
  identifiants de projet de `index`, ou les mots d'une requête `search`).
- `--name value` et `--name=value` définissent une option. Une option est un **indicateur** (sans valeur) uniquement s'il s'agit de `--full`, `--help`,
  `--accept-license`, `--version`, `--status`, `--confirm-backup`, `--skip-backup`, `--management-only`, `--allow-unverified`,
  `--json` ou `--no-start`. Toute autre option prend le mot suivant comme valeur, sauf si ce mot commence par `--`.
- Une option fournie deux fois conserve sa **dernière** valeur. L'option `--folder` de `projects add` fait exception : elle peut être répétée.
- **Les options inconnues sont des erreurs.** Chaque commande accepte uniquement ses propres options (ainsi que `--data` et `--help`). Toute autre option, ainsi qu'une
  option sans sa valeur (`--project` à la fin, `--data` sans répertoire), arrête la commande avant toute action, avec
  le texte d'aide et le code de sortie `2` :
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit.</span>,
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> ou
  <span class="ci-msg">error: The option '--project' needs a value.</span> Les versions précédentes ignoraient les options inconnues ; ainsi,
  `contextindex index --project shop` indexait tous les projets.
- `--help` (ou `-h`) après une commande affiche également le texte d'aide, avec le code de sortie `0`.
- Les options peuvent être placées n'importe où, avant ou après la commande et ses arguments.

| Commande | Ses options |
|---|---|
| `mcp`, `reset-password`, `unlock`, `version` | aucune |
| `index` | `--full` |
| `search` | `--project`, `--mode`, `--limit` |
| `projects` | `--name`, `--schedule`, `--folder` |
| `setup-admin` | `--display-name`, `--email` |
| `models` | `--accept-license` |
| `plugins` | `--allow-unverified` |
| `migrate` | `--status`, `--confirm-backup`, `--skip-backup` |
| `backup` | `--output`, `--management-only` |
| `info` | `--json` |
| `service` | `--web`, `--name`, `--account`, `--user`, `--no-start` |

:::warning[Mettez les chemins et les requêtes entre guillemets]

Mettez entre guillemets les valeurs qui contiennent des espaces, des points-virgules ou des caractères interprétés par le shell, par exemple `--folder "docs=C:\My docs;kind=documentation"`. Dans
PowerShell et bash, un `;` sans guillemets termine la commande.

:::

### Option globale {#global-option}

| Option | Effet |
|---|---|
| `--data <dir>` | Le répertoire de données pour cet appel. Il remplace `ContextIndex__DataDirectory` et `CONTEXTINDEX_DATA`. |

### Texte d'aide {#usage-text}

`contextindex help`, `contextindex --help` et `contextindex -h` affichent le texte d'aide ci-dessous et se terminent avec le code de sortie `0`.
`contextindex` sans commande l'affiche également, mais se termine avec le code de sortie `1`. Une commande inconnue affiche
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> suivi du texte d'aide, avec le code de sortie `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [--data <data-directory>]

Commands:
  mcp                                   Run the local read-only MCP server on stdio (for coding agents).
  index [project ...] [--full]          Index projects in-process (all enabled projects by default).
  search <query> [--project id] [--mode hybrid|keyword|semantic] [--limit n]
  projects list
  projects add <id> [--name N] [--schedule Manual|Interval|Watch|Inherit]
               --folder name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
                                        Repeat --folder for more folders. After name=path the parts may come in any
                                        order: ref= indexes a branch, tag or commit; remote= (with ref=) a mirror of a
                                        remote repository (path empty: name=); git= sets the Git mode explicitly
                                        (Auto|WorkingTree|Ref|RemoteMirror|None).
  projects remove <id>                  Remove a project and its index data (source files are never touched).
  setup-admin [user] [--display-name N] [--email E]   Create the first administrator (password via prompt
                                        or CONTEXTINDEX_ADMIN_PASSWORD).
  reset-password <user>                 Reset a user's password (also unlocks the account).
  unlock <user>                         Clear a sign-in lockout.
  models list|download|verify|delete [model] [--accept-license]
                                        Manage local embedding models (default: multilingual-e5-small). Models with
                                        license terms (EmbeddingGemma: Gemma Terms of Use) need --accept-license.
  plugins list                          List plugin packages with status and publisher verification.
  plugins install <package.cipkg> [--allow-unverified]
                                        Install or update a plugin package (validated and signature-checked like an
                                        upload in the UI; a running server picks it up without a restart). It runs
                                        only after an administrator approved it (Administration > Plugins).
  plugins uninstall <plugin-id>         Revoke, deactivate and remove an installed plugin package.
  migrate [status] [--confirm-backup] [--skip-backup]
                                        Show or apply pending schema migrations of the management database and the
                                        project databases (SQLite: verified backup first; PostgreSQL: back up with
                                        pg_dump, then confirm with --confirm-backup). See docs/UPGRADING.md.
  backup [--output dir] [--management-only]
                                        Verified backup of the SQLite databases, the key ring and database.json.
  backup verify <dir>                   Check a backup against its manifest (hashes, SQLite integrity).
  info [--json]                         Show version, build, runtime, data directory, database and model status as
                                        JSON (the only format; --json may be given explicitly).
  service install|uninstall|status      Run the web host as a Windows service or systemd service ('contextindex service'
                                        shows the options). See docs/DEPLOYMENT.md, "Running as a service".
  version | --version                   Show the version (--version prints only the version number).

Configuration: --data or ContextIndex__DataDirectory; database: ContextIndex__Database__Provider (Sqlite|PostgreSql)
and ContextIndex__Database__ConnectionString.

Exit codes: 0 success; 1 see the command (e.g. a project failed to index); 2 the command could not run (an "error:" line
says why); 3 a server could not be reached or did not answer in time (database server, model download host).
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
| `ContextIndex__Plugins__Enabled` | Doit valoir `true` pour `plugins install`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | Les racines sources autorisées par rapport auxquelles `projects add` vérifie les dossiers. |
| `ContextIndex__Models__DownloadBaseUrl` | Un miroir pour `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | Le mot de passe pour `setup-admin` et `reset-password`, sans invite de saisie. |
| `Logging__LogLevel__ContextIndex` | Davantage de journaux, par exemple `Information` ou `Debug` (par défaut : avertissements et erreurs uniquement). |

### Le répertoire de données {#the-data-directory}

Il est choisi dans cet ordre :

1. `--data <dir>` ;
2. `ContextIndex__DataDirectory` ;
3. `CONTEXTINDEX_DATA` ;
4. la valeur par défaut de la plateforme : Windows `%LOCALAPPDATA%\ContextIndex`, macOS `~/Library/Application Support/ContextIndex`, Linux
   `$XDG_DATA_HOME/contextindex`, sinon `~/.local/share/contextindex`.

La valeur par défaut dépend de l'**utilisateur** qui exécute la commande. Lorsque l'application web s'exécute en tant que service sous un autre compte, ou avec un répertoire de données
défini dans sa configuration, indiquez le même répertoire à la CLI avec `--data` ou `ContextIndex__DataDirectory`. Consultez
[Le répertoire de données](../administration/data-directory.md) pour connaître le contenu du dossier.

### La base de données {#the-database}

La CLI utilise la même base de données que l'application web, choisie dans cet ordre :

1. **Configuration** : `ContextIndex__Database__Provider` et/ou `ContextIndex__Database__ConnectionString` sont définis ;
2. **`database.json`** dans le répertoire de données : la sélection enregistrée lors de la configuration au premier démarrage ou sous *Administration → Base de données*. Sa
   chaîne de connexion est chiffrée avec le trousseau de clés dans `<data>/keys` ;
3. **Par défaut** : SQLite dans `<data>/contextindex.db`.

`contextindex info` indique lequel des trois cas s'applique (`databaseSource` : `configuration`, `database.json` ou `default`).

:::warning[Même compte, mêmes clés]

La CLI déchiffre `database.json` avec le trousseau de clés de l'installation. Sous Windows, les clés sont protégées par DPAPI pour le **compte
utilisateur** qui les a créées (sauf si un certificat est configuré) : exécutez la CLI sous le compte du service de l'application web, sinon
le trousseau de clés ne peut pas être lu. Sous Linux et macOS, configurez le même `ContextIndex__DataProtection__CertificatePath` que pour l'application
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

- Les résultats sont envoyés sur la **sortie standard** : du texte brut, un élément par ligne, et du JSON pour `info`.
- Les **avertissements** (lignes commençant par `warning: `), les **erreurs** (`error: `), la progression (`models download`), les invites de saisie et tous les journaux sont envoyés sur
  la **sortie d'erreur standard**. La redirection de la sortie standard capture donc uniquement les résultats.
- Niveau de journalisation : avertissements et erreurs par défaut. Pour plus de détails : `Logging__LogLevel__ContextIndex=Information`.
- Les textes sont en anglais ; la CLI n'utilise pas les langues de l'interface.

## Codes de sortie {#exit-codes}

| Code | Signification |
|---|---|
| `0` | Réussite. Également : `help`, `--help`, `-h` ; une recherche sans résultats ; `index` lorsque chaque projet s'est terminé avec l'état *Succeeded* ou *CompletedWithErrors*. |
| `1` | Aucune commande fournie (le texte d'aide est affiché). `index` : au moins un projet a échoué, a été annulé ou était en cours d'indexation par un autre processus. `models verify` : un fichier est manquant ou sa somme de contrôle est incorrecte. `models delete` : le modèle n'est pas installé. `migrate` : une base de données de projet n'a pas pu être vérifiée ou mise à niveau. |
| `2` | La commande n'a pas pu s'exécuter ; une ligne `error: …` explique pourquoi (commande inconnue, option inconnue ou option sans sa valeur, argument manquant, erreur de validation, utilisateur ou modèle inconnu, migration refusée, sauvegarde échouée, autre erreur de base de données, statut d'erreur HTTP d'un hôte de téléchargement, …). `migrate status` : la base de données provient d'une version plus récente. |
| `3` | Un **serveur n'a pas pu être joint** ou n'a pas répondu à temps : le serveur de base de données PostgreSQL ou l'hôte de téléchargement des modèles. Une ligne `error:` indique ce qui n'a pas pu être joint et les vérifications à effectuer, par exemple <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> ou <span class="ci-msg">error: Network error: …. Check the network connection and the proxy settings (HTTPS_PROXY), then try again.</span> Réessayer plus tard peut aider. |
| `service status` | `3` : installé mais arrêté ; `4` : non installé (voir [contextindex service](./service.md#exit-codes)). |

Les erreurs réseau ne provoquent plus d'exception non gérée accompagnée d'une trace de pile. Les scripts peuvent se fier à `0` pour la réussite, réessayer sur `3` et lire
la sortie pour tout autre code.

## Exécution en parallèle de l'application web {#running-next-to-the-web-app}

- L'**indexation** prend le même verrou par projet que l'application web (un fichier dans `<data>/locks`), ce qui empêche deux
  processus d'indexer un projet en même temps. `contextindex index` ignore un projet que l'application web est en train d'indexer et le signale.
- Les modifications apportées par la CLI aux **projets, modèles et plugins** sont visibles dans l'application web en cours d'exécution : un modèle téléchargé est utilisé lors de sa prochaine
  exécution d'indexation, un paquet de plugin installé apparaît sous *Administration → Plugins* sans redémarrage.
- Les **modifications de schéma** sont sérialisées par un verrou (SQLite : `<database file>.schema.lock` ; PostgreSQL : un verrou consultatif).
- Avec **PostgreSQL**, chaque processus CLI possède ses propres pools de connexions. Prévoyez une marge pour eux dans le paramètre `max_connections` du serveur.
- Les modifications de comptes (`unlock`, `reset-password`), les acceptations de licences de modèles et les modifications de paquets de plugins sont consignées dans le journal d'audit
  avec l'acteur `cli`.

## Pages connexes {#related-pages}

- [Exécuter ContextIndex depuis Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server) : exécution de la CLI
  depuis la solution.
- [Connecter un agent de programmation](../mcp/connect-a-client.md) : configurations des clients pour `contextindex mcp`.
- [Référence de configuration](../administration/configuration-reference.mdx).
- [Mise à niveau](../installation/upgrading.md) et [Sauvegarde et restauration](../installation/backup-and-restore.md).
