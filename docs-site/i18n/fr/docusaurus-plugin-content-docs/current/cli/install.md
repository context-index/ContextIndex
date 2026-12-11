---
title: "Installer la CLI"
description: "Ajoutez la commande contextindex au PATH sous Windows, Linux et macOS, exécutez-la dans le conteneur Docker, installez-la depuis les sources en tant qu'outil .NET et corrigez les erreurs « not recognized » et « command not found »."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Chaque installation de ContextIndex contient l'outil en ligne de commande `contextindex`, mais un terminal ne trouve la simple commande que si
son dossier figure dans le **`PATH`**. Les archives de version ne modifient pas le `PATH` : tant que vous n'y avez pas ajouté la CLI, `contextindex --help`
échoue avec l'un de ces messages :

- Windows PowerShell : <span class="ci-msg">The term 'contextindex' is not recognized as the name of a cmdlet, function, script file, or operable program.</span>
- Invite de commandes Windows : <span class="ci-msg">'contextindex' is not recognized as an internal or external command, operable program or batch file.</span>
- Linux et macOS : <span class="ci-msg">contextindex: command not found</span> (bash) ou <span class="ci-msg">zsh: command not found: contextindex</span>

Le `PATH` compte aussi pour les agents de programmation : les configurations MCP de la page **Intégrations et MCP** et de cette documentation lancent
`contextindex mcp` ; le processus de l'agent doit donc lui-même trouver `contextindex` (ou recevoir son chemin complet).

## Emplacement de la CLI {#where-the-cli-is}

| Installation | La CLI | Dans le `PATH` ? |
|---|---|---|
| Archive de version pour Windows (`contextindex-<version>-win-x64.zip`) | `cli\contextindex.exe`, à côté de `web\` | Non : [ajoutez le dossier](#windows) |
| Archive de version pour Linux (`contextindex-<version>-linux-x64.tar.gz`, `linux-arm64`) | `cli/contextindex`, à côté de `web/` | Non : [créez un lien](#linux) |
| Archive de version pour macOS (`contextindex-<version>-osx-arm64.tar.gz`) | `cli/contextindex`, à côté de `web/` | Non : [créez un lien](#macos) |
| Image Docker | `/usr/local/bin/contextindex` dans le conteneur | Dans le conteneur : oui ([Docker](#docker)) |
| Outil .NET (`dotnet tool install -g`) | `~/.dotnet/tools` (Windows : `%USERPROFILE%\.dotnet\tools`) | Oui, si le SDK .NET a ajouté ce dossier au `PATH` ([Outil .NET](#net-tool)) |
| Copie des sources | Le projet `src/ContextIndex.Cli` | Non : [installez-le en tant qu'outil .NET](#from-source) ou utilisez `dotnet run` |

Le dossier `cli` d'une archive est **autonome** : il apporte son propre environnement d'exécution .NET, aucune installation de .NET n'est donc nécessaire. Il ne
s'agit pas d'un fichier unique : l'environnement d'exécution, les pilotes de base de données et les bibliothèques natives (ONNX Runtime, SQLite) se trouvent à côté
de l'exécutable. Ajoutez le **dossier** au `PATH` ou créez un lien vers l'exécutable ; ne copiez pas l'exécutable seul à un autre emplacement.

Après toute modification du `PATH`, ouvrez un **nouveau** terminal. Les terminaux, éditeurs et agents de programmation déjà en cours d'exécution conservent
l'ancien `PATH` jusqu'à leur redémarrage. Vérifiez ensuite :

```bash
contextindex --version   # the version, for example 0.9.0
contextindex --help      # the usage text with every command
contextindex info        # the version, the data directory and the database as JSON
```

## Windows {#windows}

L'[installation sous Windows](../installation/windows.md) extrait l'archive dans
`%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64` ; la CLI se trouve dans son dossier `cli`. Ajoutez ce dossier à votre `PATH`
**utilisateur** (aucun droit d'administrateur nécessaire).

**Dans les paramètres :**

1. Ouvrez *Démarrer*, tapez *variables d'environnement* et choisissez **Modifier les variables d'environnement pour votre compte**. (La même boîte de
   dialogue : *Paramètres → Système → Informations système → Paramètres avancés du système → Variables d'environnement…*, qui peut demander des droits
   d'administrateur.)
2. Sous *Variables utilisateur*, sélectionnez **Path** et choisissez **Modifier…** (pas encore de `Path` : **Nouvelle…** avec le nom `Path`).
3. Choisissez **Nouveau**, collez le chemin complet du dossier `cli`, par exemple
   `C:\Users\<you>\AppData\Local\Programs\ContextIndex\contextindex-<version>-win-x64\cli`, et validez chaque boîte de dialogue avec **OK**.
4. Ouvrez un nouveau terminal et exécutez `contextindex --help`.

**Dans PowerShell** (la même modification, sans boîte de dialogue ; une entrée existante du même dossier n'est pas ajoutée une deuxième fois) :

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
$path = [Environment]::GetEnvironmentVariable('Path', 'User')
$entries = @("$path".Split(';') | Where-Object { $_ -and $_ -ne $cli }) + $cli
[Environment]::SetEnvironmentVariable('Path', ($entries -join ';'), 'User')
$env:Path += ";$cli"   # this terminal too; every new terminal reads the user PATH
contextindex --help
```

`Get-Command contextindex` (PowerShell) ou `where.exe contextindex` (Invite de commandes) indique le fichier qui s'exécute. Remarques :

- **Mises à niveau :** le nom du dossier contient la version. Après une [mise à niveau](../installation/upgrading.md), faites pointer l'entrée vers le
  nouveau dossier, sinon l'ancienne CLI continue de s'exécuter (`contextindex --version` vous l'indique).
- **Fichiers bloqués :** retirez la marque de téléchargement de l'archive **avant** de l'extraire (`Unblock-File .\contextindex-<version>-win-x64.zip`),
  sinon SmartScreen peut également bloquer `contextindex.exe` ([SmartScreen](../installation/windows.md#smartscreen)).
- **winget, Scoop, Chocolatey :** ContextIndex n'y dispose d'aucun paquet. Utilisez l'archive de version, ou l'[outil .NET](#net-tool) si le
  SDK .NET 11 est installé.
- **Service Windows :** le service n'a pas besoin du `PATH` (il démarre `web\ContextIndex.Web.exe` par son chemin complet). Son répertoire de
  données est `C:\ProgramData\ContextIndex`, et non le vôtre : exécutez la CLI pour ce service dans un terminal avec élévation de privilèges, avec
  `contextindex --data C:\ProgramData\ContextIndex info` ([contextindex service](./service.md)).

## Linux {#linux}

Pour votre propre compte (l'[installation sous Linux](../installation/linux.md) extrait l'archive dans `~/.local/opt`), créez un lien vers l'exécutable dans
`~/.local/bin` :

```bash
mkdir -p ~/.local/bin
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex --help
```

La plupart des distributions ajoutent `~/.local/bin` au `PATH` à la connexion lorsque le dossier existe (Debian et Ubuntu via `~/.profile`). Si
`contextindex` reste introuvable, ajoutez-le vous-même et rechargez le fichier (zsh : `~/.zprofile`) :

```bash
echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.profile
. ~/.profile
```

Pour tous les comptes, et pour un serveur installé en tant que [service systemd](../installation/linux.md#3-install-as-a-server-systemd-system-service),
créez le lien dans `/usr/local/bin`. Grâce au lien `current` de cette organisation des dossiers, la commande suit chaque mise à niveau :

```bash
sudo ln -sf /opt/contextindex/current/cli/contextindex /usr/local/bin/contextindex
sudo -u contextindex contextindex --data /var/lib/contextindex info
```

Remarques :

- **Rendez-le exécutable :** l'archive conserve le bit d'exécution. Si le fichier l'a perdu (par exemple après une copie via Windows),
  le shell affiche <span class="ci-msg">Permission denied</span> : `chmod +x <folder>/cli/contextindex`.
- **Créez un lien, ne copiez pas** l'exécutable : il charge l'environnement d'exécution et les bibliothèques depuis son propre dossier.
- **L'utilisateur du service :** le service systemd s'exécute sous l'utilisateur `contextindex` avec le répertoire de données `/var/lib/contextindex`.
  L'unité démarre l'hôte web par son chemin complet et n'a pas besoin du `PATH`. La CLI ne lit que les variables d'environnement et `--data` : exécutez-la
  sous l'utilisateur du service avec `--data /var/lib/contextindex`, comme ci-dessus
  ([Exécutez la CLI sous l'utilisateur du service](../installation/linux.md#3-install-as-a-server-systemd-system-service)).
- `ls -l "$(command -v contextindex)"` indique la cible du lien ; après une mise à niveau sans le lien `current`, créez un lien vers le nouveau dossier.

## macOS {#macos}

L'archive macOS est destinée aux Mac avec **Apple Silicon** (`osx-arm64`, M1 ou ultérieur ; `uname -m` affiche `arm64`). Il n'existe ni archive ni paquet
d'outil .NET pour les Mac Intel : ONNX Runtime n'est plus compilé pour les Mac Intel après la version 1.23.2, si bien que le serveur et sa CLI ne sont pas
compilés pour eux. Un Mac Intel peut utiliser l'[agent client](../installation/client-agent.md) avec un serveur installé sur un autre ordinateur
([Configuration requise](../getting-started/system-requirements.md#windows-arm64-and-intel-macs)).

1. **Retirez l'attribut de quarantaine.** Un navigateur marque les fichiers téléchargés, et Gatekeeper refuse alors d'exécuter la CLI et ses bibliothèques
   natives (les binaires portent une signature ad hoc, mais ne sont pas notariés). Après avoir [vérifié le téléchargement](../installation/verify-download.md),
   retirez l'attribut de l'ensemble du dossier :

   ```bash
   xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
   ```

   Les archives téléchargées avec `curl` ou `gh release download` ne portent pas cet attribut ([Gatekeeper et quarantaine](../installation/macos.md#gatekeeper-and-quarantine)).
2. **Créez un lien vers l'exécutable** dans un dossier du `PATH` :

   ```bash
   mkdir -p ~/.local/bin
   ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
   ```

3. **Ajoutez `~/.local/bin` au `PATH`** s'il n'y figure pas encore (zsh est le shell par défaut de macOS), ouvrez un nouveau terminal et vérifiez :

   ```bash
   echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.zprofile
   contextindex --help
   ```

   Pour tous les comptes, créez plutôt le lien dans `/usr/local/bin` (`sudo mkdir -p /usr/local/bin`, puis `sudo ln -sf … /usr/local/bin/contextindex`) ;
   ce dossier figure dans le `PATH` de tous les terminaux.

Les applications démarrées depuis le Dock ou le Finder (Claude Desktop, éditeurs) ne lisent pas `~/.zprofile`. Si une telle application ne trouve pas
`contextindex`, indiquez le chemin complet de l'exécutable dans sa configuration MCP.

## Docker {#docker}

L'image du conteneur contient la CLI dans son `PATH` : `/usr/local/bin/contextindex` exécute `dotnet /app/cli/contextindex.dll` avec l'environnement du
conteneur ; elle utilise donc le même répertoire de données (`/data`) et la même base de données que l'application web. Exécutez-la dans le conteneur, et non
sur l'hôte :

```bash
# in the folder of the Compose file (service name contextindex)
docker compose exec contextindex contextindex --help
docker compose exec contextindex contextindex info

# any container (docker ps shows its name)
docker exec -it <container> contextindex info
```

Avec `compose.release.yaml`, ajoutez `-f compose.release.yaml` après `docker compose`. Pour le serveur MCP stdio d'un agent de programmation situé sur
l'hôte, désactivez le pseudo-terminal avec `-T` (`docker compose exec -T contextindex contextindex mcp`), ou connectez l'agent à distance
([ContextIndex dans Docker](../mcp/connect-a-client.md#docker)). Pour disposer d'une commande courte sur l'hôte, définissez un alias :

```bash
alias contextindex='docker compose -f /path/to/compose.yaml exec contextindex contextindex'
```

## En tant qu'outil .NET {#net-tool}

Lorsque le SDK .NET 11 est installé, la CLI peut être installée en tant qu'outil .NET à partir des paquets `ContextIndex.Cli*.nupkg` de la version
([Référence de la CLI : En tant qu'outil .NET](./index.md#net-tool)) :

```bash
dotnet tool install -g ContextIndex.Cli --version <version> --source <folder with the packages>
```

Les outils globaux se trouvent dans `~/.dotnet/tools` (Windows : `%USERPROFILE%\.dotnet\tools`). Le programme d'installation du SDK .NET pour Windows ajoute
ce dossier au `PATH` ; sous Linux et macOS, `dotnet tool install -g` indique comment l'ajouter lorsqu'il en est absent. Ajoutez-le si nécessaire
(`export PATH="$PATH:$HOME/.dotnet/tools"` dans `~/.profile` ou `~/.zprofile`) et ouvrez un nouveau terminal.

## Développeurs : compiler à partir des sources {#from-source}

Depuis une copie des sources, `dotnet run --project src/ContextIndex.Cli -- <command>` exécute la CLI sans l'installer. Pour disposer de la simple
commande `contextindex` (et pour les agents de programmation, qui abandonnent lorsque `dotnet run` commence par compiler), créez le paquet du projet et
installez-le en tant qu'outil .NET global. Une compilation à partir des sources porte la version de développement `<next version>-dev` (par exemple
`0.9.0-dev` ; `contextindex --version` y ajoute le commit : `0.9.0-dev+<commit>`).

**Windows :**

```powershell
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

Sous Windows, la compilation utilise la version DirectML d'ONNX Runtime (embeddings sur GPU), qui n'existe que pour Windows. `dotnet pack` n'écrit donc
que `ContextIndex.Cli.win-x64.<version>.nupkg` et signale des erreurs pour les autres plateformes (`win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`) ; le
paquet est néanmoins utilisable. Installez-le sous son propre nom, `ContextIndex.Cli.win-x64`. Avec `-p:ContextIndexDirectML=false`, la création des
paquets écrit les six paquets (avec la version CPU d'ONNX Runtime), et `dotnet tool install -g ContextIndex.Cli …` fonctionne comme avec une version
publiée.

**Linux et macOS :**

```bash
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

Ici, la compilation utilise la version CPU d'ONNX Runtime, et la création des paquets écrit le paquet principal `ContextIndex.Cli.<version>.nupkg`, qui
renvoie aux autres, ainsi qu'un paquet par plateforme ; `dotnet tool install` choisit celui de cet ordinateur.

**Après une recompilation :** `dotnet tool update` n'installe qu'une version différente ; avec la même version `-dev`, il répond
<span class="ci-msg">Tool 'contextindex.cli.win-x64' (version '0.9.0-dev') is already installed.</span> Désinstallez l'outil, puis réinstallez-le :

```bash
dotnet tool uninstall -g ContextIndex.Cli.win-x64     # Linux and macOS: ContextIndex.Cli
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
```

Lorsque la version change (une version publiée, ou un nouveau préfixe de version), `dotnet tool update -g <package> --source <folder> --version <version>`
remplace l'outil. Un seul paquet peut fournir la commande : installer `ContextIndex.Cli` alors que `ContextIndex.Cli.win-x64` est installé échoue avec
<span class="ci-msg">Command 'contextindex' conflicts with an existing command from another tool.</span>
`dotnet tool list -g` indique ce qui est installé. Maintenez l'outil à la version de l'hôte web avec lequel vous l'utilisez
([Règles de schéma](./index.md#schema-rules)).

## Dépannage {#troubleshooting}

| Problème | Cause | Solution |
|---|---|---|
| <span class="ci-msg">'contextindex' is not recognized …</span> ou <span class="ci-msg">command not found</span> | La CLI ne figure pas dans le `PATH`, ou le terminal a été ouvert avant la modification. | Ajoutez-la ([Windows](#windows), [Linux](#linux), [macOS](#macos)) et ouvrez un nouveau terminal. Ou appelez-la par son chemin complet. |
| Le terminal la trouve, mais pas l'agent de programmation (*command not found*, *ENOENT*, *failed to start*) | L'agent (ou l'application dans laquelle il s'exécute) a été démarré avant la modification, ou, en tant qu'application de bureau, il ne lit pas le profil du shell. | Redémarrez l'agent. Sinon, indiquez le chemin complet de `contextindex(.exe)` dans sa configuration MCP ([Connecter un agent de programmation](../mcp/connect-a-client.md)). |
| Une ancienne version s'exécute | Une ancienne entrée du `PATH` ou un ancien lien, ou deux installations (archive et outil .NET) : la première trouvée dans le `PATH` l'emporte. | `contextindex --version` ; `Get-Command contextindex -All` (PowerShell), `where.exe contextindex` ou `type -a contextindex` affichent toutes les correspondances. Supprimez l'ancienne. |
| <span class="ci-msg">Permission denied</span> (Linux, macOS) | Le bit d'exécution est absent. | `chmod +x <folder>/cli/contextindex` |
| macOS refuse de l'ouvrir, ou ses bibliothèques ne se chargent pas | L'attribut de quarantaine du téléchargement. | `xattr -dr com.apple.quarantine <folder>` ([macOS](#macos)) |
| La CLI voit d'autres projets que l'application web, ou aucun projet | Elle utilise un autre répertoire de données ou une autre base de données. | `contextindex info` affiche `dataDirectory` et `database` ; voir [Quel répertoire de données](#data-directory). |

### Quel répertoire de données la CLI utilise-t-elle ? {#data-directory}

La CLI travaille sur le **même répertoire de données** que le serveur, choisi dans le même ordre : `--data <dir>`, puis
`ContextIndex__DataDirectory`, puis `CONTEXTINDEX_DATA`, puis la valeur par défaut de la plateforme (Windows : `%LOCALAPPDATA%\ContextIndex`, macOS :
`~/Library/Application Support/ContextIndex`, Linux : `~/.local/share/contextindex`). Elle ne lit que les variables d'environnement et `--data`,
pas `appsettings.json`. Un serveur doté d'un autre répertoire de données (un service, un dossier configuré, PostgreSQL) nécessite les mêmes valeurs pour
la CLI : `--data`, ou les variables ([Le répertoire de données](./index.md#the-data-directory), [Configuration](./index.md#configuration)).

### Mode local ou distant {#local-or-remote}

Sans autre option, la CLI s'exécute en **mode local**, directement sur le répertoire de données de cet ordinateur. Pour travailler avec un serveur situé sur
un autre ordinateur (ou avec ce qu'un serveur en cours d'exécution conserve en mémoire), utilisez le **mode distant** : `--server <url>` (ou
`CONTEXTINDEX_SERVER`) et une clé d'API dans `CONTEXTINDEX_API_KEY` ou dans un fichier indiqué avec `--api-key-file` :

```bash
export CONTEXTINDEX_API_KEY=cix_…        # PowerShell: $env:CONTEXTINDEX_API_KEY = 'cix_…'
contextindex --server https://contextindex.example.com projects list
```

Détails : [Mode distant et clés d'API](./remote-mode.md).

### Agents de programmation {#coding-agents}

Les configurations MCP qu'affiche la page **Intégrations et MCP**, ainsi que celles de [Connecter un agent de programmation](../mcp/connect-a-client.md),
lancent `contextindex mcp` : soit par le chemin complet de la CLI trouvée à côté du serveur, soit sous la forme de la simple commande `contextindex`. La
simple commande ne fonctionne que si la CLI figure dans le `PATH` du processus de l'**agent**. Après l'avoir ajoutée, redémarrez l'agent (ainsi que
l'éditeur ou l'application dans lequel il s'exécute). Voir [contextindex mcp](./mcp.md).

## Pages connexes {#related-pages}

- [Référence de la CLI](./index.md) et la [référence des commandes](./reference.mdx)
- [Installation sous Windows](../installation/windows.md), [Linux](../installation/linux.md), [macOS](../installation/macos.md), [Docker](../installation/docker.md)
- [Connecter un agent de programmation](../mcp/connect-a-client.md)
- [Désinstallation](../installation/uninstall.md) : supprimer l'entrée du `PATH` ou le lien
