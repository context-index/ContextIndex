---
title: Connecter un agent de programmation
description: La page Intégrations et MCP et les configurations MCP prêtes à copier pour Claude Code, Claude Desktop, Codex CLI, VS Code avec GitHub Copilot, Cursor et d'autres clients, en local (stdio) et à distance (HTTP), ainsi que la procédure de test de la connexion.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Cette page explique comment connecter un client MCP à ContextIndex. L'interface web génère pour toi la configuration sur la
page **Intégrations et MCP**, avec l'adresse et le répertoire de données de ton installation ; cette page décrit cette interface
et fournit les mêmes extraits pour chaque client, ainsi que pour des clients qui n'y figurent pas.

Avant de commencer, choisis entre **local (stdio)** et **distant (HTTP)** ; la page [MCP](./index.md#local-or-remote) les compare.

## La page Intégrations et MCP {#the-integrations-mcp-page}

Ouvre-la dans la navigation latérale sous <span class="ci-ui" data-key="NavDevelopers">Développeurs</span> → <span class="ci-ui" data-key="NavIntegrations">Intégrations et MCP</span>
(adresse `/developers`). Tout utilisateur connecté peut l'ouvrir. Son titre est <span class="ci-ui" data-key="ConnectAgentsTitle">Connecte tes agents de code</span>.

| Partie | Contenu affiché |
|---|---|
| Badge <span class="ci-ui" data-key="AllToolsReadOnly">Tous les outils sont en lecture seule pour tes dépôts</span> | Affiché lorsque chaque outil répertorié porte l'annotation de lecture seule : toujours pour les outils intégrés ; masqué tant qu'un plugin activé propose un outil qui modifie des données. |
| Onglets <span class="ci-ui" data-key="LocalStdioTab">Local · stdio</span> et <span class="ci-ui" data-key="RemoteHttpTab">Distant · HTTP</span> | Les deux transports, chacun avec trois étapes numérotées. |
| <span class="ci-ui" data-key="Client">Client</span> | Permet de sélectionner le client dont les étapes affichent la configuration. Local : <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui" data-key="AnyMcpClientJson">Tout client MCP (JSON)</span>, <span class="ci-ui" data-key="FromSource">Depuis les sources (dotnet run)</span>. Distant : <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui">VS Code</span>, <span class="ci-ui">Cursor</span>. |
| <span class="ci-ui" data-key="YourCredentials">Tes identifiants</span> | Tes clés d'API actives (jusqu'à cinq, les plus récemment utilisées en premier), avec leur nom, leur préfixe public, leur périmètre de projets et leur dernière utilisation ; des liens vers <span class="ci-ui" data-key="ManageApiKeys">Gérer les clés d'API</span> et, pour les administrateurs, <span class="ci-ui" data-key="OAuthClients">Clients OAuth</span>. Les secrets ne sont jamais affichés ici. |
| <span class="ci-ui" data-key="AuditChannelApi">API HTTP</span> | L'<span class="ci-ui" data-key="DevApiBaseUrl">URL de base</span> de l'API REST (`…/api/v1`), la <span class="ci-ui" data-key="DevApiDocsUrl">Documentation interactive</span> (`…/api/docs`) et les boutons <span class="ci-ui" data-key="NavApiDocs">Documentation de l'API</span> et <span class="ci-ui">OpenAPI (JSON)</span>. |
| <span class="ci-ui" data-key="McpTools">Outils MCP</span> | Chaque outil enregistré par le serveur, avec une courte description et le badge <span class="ci-ui" data-key="ReadOnly">lecture seule</span>, suivi des instructions du serveur. La liste est lue directement depuis le serveur : elle correspond donc toujours à ce que voient les agents. |
| <span class="ci-ui" data-key="HttpApiExamples">Exemples d'API HTTP</span> | Des exemples `curl` et C# pour la recherche, un document et l'analyse d'impact. |

Chaque extrait dispose d'un bouton de copie. Les adresses utilisent `ContextIndex:PublicBaseUrl` lorsqu'il est défini, sinon l'adresse
avec laquelle tu as ouvert la page : ouvre la page via l'URL que tes agents utiliseront (pas `localhost` sur un serveur).

### Local · stdio {#local-stdio-tab}

<span class="ci-ui" data-key="LocalMcpHint">Exécute ContextIndex comme serveur MCP stdio sur cette machine. Aucun accès réseau ni aucune clé d'API requis.</span>

1. **<span class="ci-ui" data-key="StepUseCli">Utiliser la CLI ContextIndex</span>** : <span class="ci-ui" data-key="StepUseCliHint">Le serveur MCP s'exécute via la commande « mcp » de la CLI,
   sur la machine où s'exécute ton agent.</span> Le bloc de code <span class="ci-ui" data-key="CliLocation">CLI ContextIndex sur ce serveur</span> affiche le
   chemin complet de `contextindex(.exe)` lorsque la CLI est installée avec l'hôte web (à côté de celui-ci, dans son sous-dossier `cli/`, ou dans le
   dossier `cli/` à côté de `web/` dans l'archive de version), sinon simplement `contextindex` (la commande présente dans le `PATH`, telle que la fournissent l'outil .NET et
   l'image de conteneur), avec une note indiquant comment installer la CLI.
2. **<span class="ci-ui" data-key="StepRegisterServer">Enregistrer le serveur dans ton client</span>** : la configuration du client sélectionné (ci-dessous).
3. **<span class="ci-ui" data-key="AiVerify">Vérifier</span>** : <span class="ci-ui" data-key="StepVerifyHint">Demande à ton agent de lister les projets ContextIndex
   (get_project_information). L'appel apparaît dans les statistiques des requêtes MCP.</span>

Sous les étapes : <span class="ci-ui">Le serveur local lit l'index dans &lt;répertoire de données&gt; (lecture seule, tous les projets).</span> Les
extraits transmettent ce répertoire de données au serveur via `ContextIndex__DataDirectory`, afin que l'agent lise le même index que l'interface
web.

### Distant · HTTP {#remote-http-tab}

<span class="ci-ui" data-key="RemoteMcpHint">Point de terminaison Streamable HTTP pour les assistants IA d'autres machines. Authentifie-toi avec une clé d'API personnelle.</span>

- <span class="ci-ui" data-key="Endpoint">Point de terminaison</span> : l'adresse MCP, `<base URL>/mcp`, avec <span class="ci-ui" data-key="CopyUrl">Copier l'URL</span>.
- Lorsque le point de terminaison est désactivé, un avertissement indique <span class="ci-msg" data-key="RemoteMcpDisabled">Le point de terminaison MCP distant est désactivé
  (ContextIndex:RemoteMcp:Enabled = false).</span>

1. **<span class="ci-ui" data-key="GsActionCreateApiKey">Créer une clé d'API</span>** : <span class="ci-ui" data-key="RemoteMcpKeyHint">Remplace cix_YOUR_API_KEY par une clé de la page Clés d'API,
   ou conserve-la dans une variable d'environnement.</span> Le bouton <span class="ci-ui" data-key="CreateApiKey">Créer une clé d'API</span> ouvre
   [Accès API](../user-guide/api-access.mdx). Lorsque le serveur OAuth est activé (par défaut), l'indication
   <span class="ci-ui" data-key="OAuthAlternative">Les clients compatibles OAuth peuvent se connecter au lieu d'utiliser une clé.</span> apparaît ensuite. Une clé avec l'accès <span class="ci-ui" data-key="ApiKeyAccessRead">Lecture seule</span> suffit : les accès en écriture et d'administration n'ont aucun effet par MCP.
2. **<span class="ci-ui" data-key="StepRegisterServer">Enregistrer le serveur dans ton client</span>** : la configuration du client sélectionné (ci-dessous).
3. **<span class="ci-ui" data-key="AiVerify">Vérifier</span>** : comme ci-dessus.

## Claude Code {#claude-code}

**Local.** La page génère cette commande (`<data directory>` est ton répertoire de données ; les chemins contenant des espaces sont placés entre guillemets) :

```bash
claude mcp add --transport stdio contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

Si `contextindex` n'est pas dans le `PATH`, utilise le chemin complet de la CLI à la place (dans les archives de version :
`<install folder>/cli/contextindex`, sous Windows `cli\contextindex.exe`).

**Distant avec une clé d'API.** La page génère une commande et le fichier de projet équivalent :

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp --header "Authorization: Bearer cix_YOUR_API_KEY"
```

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${CONTEXTINDEX_API_KEY}"
      }
    }
  }
}
```

La variante `.mcp.json` lit la clé dans la variable d'environnement `CONTEXTINDEX_API_KEY`, ce qui permet d'enregistrer le fichier dans le
dépôt sans le secret.

**Distant avec OAuth.** Omets l'en-tête :

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp
```

Exécute ensuite `/mcp` dans Claude Code et choisis de t'authentifier : le navigateur ouvre la page de connexion de ContextIndex et la
[page de consentement](./remote-mcp.md#consent). Cela nécessite un client OAuth enregistré ou l'enregistrement dynamique des clients ; consulte
[MCP distant via HTTP](./remote-mcp.md#oauth).

## Claude Desktop et autres clients JSON {#json-clients}

Le client local <span class="ci-ui" data-key="AnyMcpClientJson">Tout client MCP (JSON)</span> génère le format `mcpServers` que lisent Claude Desktop
(`claude_desktop_config.json`), Claude Code (`.mcp.json`), Cursor (`.cursor/mcp.json`), Windsurf et la plupart des autres clients :

```json title=".mcp.json · claude_desktop_config.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": [
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

En JSON, les barres obliques inverses des chemins Windows sont doublées : `"C:\\Users\\<you>\\AppData\\Local\\ContextIndex"`.

## Codex CLI {#codex-cli}

Codex CLI conserve ses serveurs MCP dans `~/.codex/config.toml` (dans un projet de confiance, également dans `.codex/config.toml` ; l'extension Codex pour IDE
lit le même fichier). La page Intégrations et MCP propose un préréglage **Codex CLI** dans les deux onglets : un bloc <span class="ci-ui" data-key="CodexCommand">Codex CLI (ligne
de commande)</span> avec la commande `codex mcp add`, qui écrit l'entrée pour toi, et la même entrée sous forme de table `~/.codex/config.toml`
à coller. <span class="ci-ui" data-key="CodexConfigHint">Codex lit ~/.codex/config.toml et, dans un projet de confiance, aussi .codex/config.toml ; l'extension Codex pour
IDE utilise le même fichier. Ajoutes-y la table, ou exécute la commande ci-dessus, qui l'écrit pour toi.</span>

**Local (stdio).** La commande est celle de la CLI installée avec l'hôte web (également dans `cli/` à côté de `web/` dans l'archive de version), ou `contextindex` dans le `PATH` (le dossier `cli/` de l'archive ou
l'[outil .NET](../cli/index.md#net-tool)) ; le répertoire de données est celui de cette installation :

```bash
codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

```toml title="~/.codex/config.toml (local)"
[mcp_servers.contextindex]
command = "contextindex"
args = ["mcp"]

[mcp_servers.contextindex.env]
ContextIndex__DataDirectory = "<data directory>"
```

Les chemins Windows sont écrits sous forme de chaînes littérales TOML entre guillemets simples, comme les écrit `codex mcp add` :
`command = 'C:\ContextIndex\cli\contextindex.exe'`. Codex attend 10 secondes qu'un serveur stdio démarre ; sur une machine lente, ajoute
`startup_timeout_sec = 30` à l'entrée (consulte [Problèmes de connexion MCP](../troubleshooting/mcp-connection.md)).

**Distant (Streamable HTTP).** Codex lit la clé d'API dans une variable d'environnement et l'envoie comme jeton bearer :

```bash
codex mcp add contextindex --url https://contextindex.example.org/mcp --bearer-token-env-var CONTEXTINDEX_API_KEY
```

```toml title="~/.codex/config.toml (remote)"
[mcp_servers.contextindex]
url = "https://contextindex.example.org/mcp"
bearer_token_env_var = "CONTEXTINDEX_API_KEY"
```

<span class="ci-ui" data-key="CodexRemoteKeyHint">Codex lit la clé d'API dans la variable d'environnement CONTEXTINDEX_API_KEY et l'envoie comme jeton bearer : la clé
n'est donc jamais enregistrée dans config.toml. Définis la variable dans l'environnement qui démarre Codex.</span> La variable contient une clé `cix_…` provenant de
[Accès API](../user-guide/api-access.mdx).

Les noms des options peuvent changer d'une version de Codex à l'autre ; `codex mcp --help` liste ceux de ta version.

## VS Code et GitHub Copilot {#vs-code}

Le mode agent de GitHub Copilot dans VS Code lit les serveurs MCP dans `.vscode/mcp.json` (format `servers`, et non `mcpServers`).

**Distant.** La page génère une configuration qui demande la clé une seule fois et l'enregistre dans le stockage des secrets de VS Code :

```json title=".vscode/mcp.json"
{
  "inputs": [
    {
      "type": "promptString",
      "id": "contextindex-api-key",
      "description": "ContextIndex API key (cix_...)",
      "password": true
    }
  ],
  "servers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${input:contextindex-api-key}"
      }
    }
  }
}
```

Pour OAuth, omets `inputs` et `headers` ; VS Code propose alors de te connecter.

**Local** (aucun préréglage sur la page ; le même serveur au format de VS Code) :

```json title=".vscode/mcp.json"
{
  "servers": {
    "contextindex": {
      "type": "stdio",
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "<data directory>" }
    }
  }
}
```

Après l'enregistrement, démarre le serveur depuis le fichier (VS Code affiche **Démarrer** au-dessus de l'entrée) ou depuis la liste des outils du chat Copilot.

## Cursor {#cursor}

**Distant.** Généré par la page :

```json title=".cursor/mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer cix_YOUR_API_KEY"
      }
    }
  }
}
```

Remplace `cix_YOUR_API_KEY` par ta clé. N'enregistre pas le fichier dans le dépôt avec une véritable clé ; utilise le fichier global `~/.cursor/mcp.json` à la place du
fichier de projet si d'autres personnes partagent le dépôt.

**Local :** le [format JSON](#json-clients) ci-dessus, dans `.cursor/mcp.json`.

## Depuis une copie des sources {#from-source}

Le client local <span class="ci-ui" data-key="FromSource">Depuis les sources (dotnet run)</span> exécute la CLI depuis un clone du dépôt ; la page
l'intitule <span class="ci-ui" data-key="McpJsonFromSource">Depuis une copie des sources</span>. Le chemin `src/ContextIndex.Cli` est relatif : démarre l'agent à la
racine du dépôt, ou remplace-le par un chemin absolu.

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "src/ContextIndex.Cli",
        "--",
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

`dotnet run` compile d'abord la CLI, ce qui ralentit le premier démarrage ; les agents dont le délai de démarrage est court peuvent abandonner. Publie-la une fois
à la place (`dotnet publish src/ContextIndex.Cli -c Release -o <dir>`) et utilise `<dir>/contextindex mcp`. Consulte également
[Exécuter ContextIndex depuis Visual Studio](../developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server).

## ContextIndex dans Docker {#docker}

L'image de conteneur contient la CLI (`contextindex` dans le `PATH` à l'intérieur du conteneur). Un agent sur l'hôte Docker dispose de deux
options :

- **Distant (recommandé) :** connecte-toi à `http://<host>:<port>/mcp` avec une clé d'API, comme ci-dessus.
- **Local via le conteneur :** laisse l'agent démarrer le serveur stdio à l'intérieur du conteneur en cours d'exécution. `-T` désactive le terminal,
  qui perturberait le protocole ; exécute la commande dans le dossier du fichier Compose :

  ```json
  {
    "mcpServers": {
      "contextindex": {
        "command": "docker",
        "args": ["compose", "exec", "-T", "contextindex", "contextindex", "mcp"]
      }
    }
  }
  ```

## Quel répertoire de données ? {#data-directory}

Le serveur local lit l'index dans son répertoire de données. Sans `ContextIndex__DataDirectory`, il utilise la variable
`CONTEXTINDEX_DATA` ou la valeur par défaut de la plateforme :

| Plateforme | Répertoire de données par défaut |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, sinon `~/.local/share/contextindex` |

Si l'hôte web utilise PostgreSQL, le serveur local a besoin des mêmes paramètres de base de données (`ContextIndex__Database__Provider` et
`ContextIndex__Database__ConnectionString`, ou le fichier `database.json` du répertoire de données). Consulte
[Le répertoire de données](../administration/data-directory.md).

## Tester la connexion {#test-the-connection}

1. **Demande à l'agent** de lister les projets ContextIndex. Il appelle `get_project_information` et répond avec tes projets. Dans
   Claude Code, `/mcp` affiche le serveur comme connecté avec ses outils (la [référence des outils](./tools.md) les répertorie) ; `claude mcp list` vérifie chaque serveur.
2. **Consulte les statistiques.** L'appel apparaît sous <span class="ci-ui" data-key="Monitoring">Supervision</span> → <span class="ci-ui" data-key="NavMcpAnalytics">Analyse
   MCP</span> (administrateurs), avec le transport `stdio` ou `http` ; consulte [Analyse MCP](../user-guide/mcp-analytics.mdx).
3. **Teste manuellement le serveur local.** Il doit démarrer sans erreur et attendre une entrée :

   ```bash
   contextindex mcp
   ```

   Une erreur est affichée sur stderr et la commande se termine (consulte [Problèmes et solutions](#problems-and-solutions)). Arrête-le avec Ctrl+C.
4. **Teste le point de terminaison distant avec curl.** Une requête unique sans l’en-tête `MCP-Protocol-Version` fonctionne sans `initialize`. Un script qui envoie cet en-tête doit d’abord s’initialiser et conserver son `Mcp-Session-Id` ; voir [Clients HTTP scriptés](./remote-mcp.md#scripted-clients) :

   ```bash
   curl -s https://contextindex.example.org/mcp \
     -H "Authorization: Bearer cix_YOUR_API_KEY" \
     -H "Content-Type: application/json" \
     -H "Accept: application/json, text/event-stream" \
     -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
   ```

   La réponse est un flux d'événements : `event: message`, puis `data: {"result":{"tools":[…]}, …}`.
5. **MCP Inspector**, l'outil de test du protocole, fonctionne également avec les deux transports (`npx @modelcontextprotocol/inspector`) : choisis
   *Streamable HTTP* avec l'URL et un en-tête `Authorization`, ou *STDIO* avec la commande `contextindex` et l'argument `mcp`.

## Problèmes et solutions {#problems-and-solutions}

| Problème | Cause | Solution |
|---|---|---|
| Le serveur local se termine immédiatement avec <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Le répertoire de données ou la base de données est vide, ou le serveur cherche dans un autre répertoire de données. | Vérifie `ContextIndex__DataDirectory`. Démarre l'hôte web une fois, ou exécute `contextindex migrate`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | La CLI est plus récente que la base de données (par exemple après une mise à jour de la CLI seule). | Démarre le nouvel hôte web une fois (il met à niveau la base de données) ou exécute `contextindex migrate` ; consulte [contextindex migrate](../cli/migrate.md). |
| L'agent ne liste aucun projet | Les projets sont désactivés, ne sont pas encore indexés, ou le serveur lit un autre répertoire de données (le `%LOCALAPPDATA%` d'un autre utilisateur, par exemple). | Compare le chemin dans <span class="ci-ui">Le serveur local lit l'index dans …</span> avec le `env` de ta configuration. |
| L'agent signale un dépassement du délai au démarrage | `dotnet run` compile d'abord le projet. | Utilise une CLI publiée (consulte [Depuis une copie des sources](#from-source)). |
| `command not found` / `'contextindex' is not recognized` | La CLI n'est pas dans le `PATH` de l'agent. | Utilise le chemin complet de `contextindex(.exe)`. |
| Distant : `401 Unauthorized` | Clé d'API absente, incorrecte, expirée ou révoquée, ou jeton OAuth expiré. | Crée une nouvelle clé ; vérifie que l'en-tête est exactement `Authorization: Bearer cix_…` ou `X-Api-Key: cix_…`. Consulte [MCP distant via HTTP](./remote-mcp.md#errors). |
| Distant : `429 Too Many Requests` | La limite de débit de la clé ou de l'utilisateur est atteinte. | Attends le nombre de secondes indiqué par `Retry-After` ; consulte les [limites de débit](./remote-mcp.md#rate-limits). |
| Distant : `404` sur `/mcp` | Le point de terminaison est désactivé (`ContextIndex:RemoteMcp:Enabled=false`) ou un proxy ne transmet pas le chemin. | Active-le, ou corrige la route du proxy. |
| Distant : `406 Not Acceptable` | Le client (ou un outil de test) n'accepte pas `text/event-stream`. | Envoie `Accept: application/json, text/event-stream`. |
| Les extraits contiennent `http://localhost:…` sur un serveur | La page a été ouverte via `localhost`. | Définis `ContextIndex:PublicBaseUrl`, ou ouvre la page via l'adresse publique. |

## Pages connexes {#related-pages}

- [MCP](./index.md) : local ou distant, ce que le serveur ne fait jamais.
- [MCP distant via HTTP](./remote-mcp.md) : clés d'API, OAuth, limites et erreurs.
- [Référence des outils](./tools.md).
- [Accès API](../user-guide/api-access.mdx) : création et révocation des clés d'API.
- [contextindex mcp](../cli/mcp.md).
