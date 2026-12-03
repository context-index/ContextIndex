---
title: "L'agent de programmation ne peut pas utiliser ContextIndex"
description: "Le serveur MCP ne démarre pas, l'agent ne voit aucun outil, aucun projet ou des données anciennes, ou le MCP distant est refusé : causes et solutions pour stdio et HTTP."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Les agents de programmation accèdent à ContextIndex de deux façons : ils démarrent eux-mêmes le **serveur MCP local** (`contextindex mcp`, stdio), ou ils
se connectent au **point de terminaison MCP distant** d'un hôte web en cours d'exécution (`http(s)://<host>/mcp`). Consultez [Connecter un client](../mcp/connect-a-client)
pour la configuration.

## Local (stdio) {#local-stdio}

| Symptôme ou message | Cause | Solution |
|---|---|---|
| L'agent signale que le serveur n'a pas pu démarrer, *command not found* ou *ENOENT* | La commande ne figure pas dans le `PATH` du processus de l'agent. Les archives de version contiennent la CLI dans `cli/`, à côté de `web/` ; les extraits d'**Intégrations et MCP** affichent alors simplement `contextindex`. | Utilisez le **chemin absolu** de `cli/contextindex` (`cli\contextindex.exe` sous Windows) dans la configuration. |
| Codex CLI : le serveur ne démarre pas à temps (un délai de démarrage dépassé dans le journal de Codex ou la liste `/mcp`), alors que la commande fonctionne lorsqu'elle est exécutée manuellement | Codex attend 10 secondes qu'un serveur stdio démarre. Le premier démarrage de la CLI sur une machine lente, sur un disque à froid ou avec `dotnet run` depuis une copie de travail du code source peut prendre plus de temps. | Ajoutez `startup_timeout_sec = 30` à la table `[mcp_servers.contextindex]` dans `~/.codex/config.toml` ; pour une copie de travail du code source, compilez ou publiez la CLI une fois au préalable. |
| `contextindex` est l'outil .NET et refuse la base de données (schéma plus ancien ou plus récent) | L'outil a été mis à jour ou installé dans une version différente de celle de l'hôte web. | `dotnet tool update -g ContextIndex.Cli --version <web host version> --source <folder>` ([Outil .NET](../cli/index.md#net-tool)). |
| macOS : le serveur est arrêté de force au démarrage | Attribut de quarantaine des fichiers téléchargés. | `xattr -dr com.apple.quarantine <folder>` ([macOS](../installation/macos#gatekeeper-and-quarantine)). |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Le serveur MCP utilise un répertoire de données dans lequel ContextIndex n'a jamais été exécuté, généralement parce que l'hôte web en utilise un autre (autre compte, service, `ContextIndex__DataDirectory`). | Indiquez le répertoire de données de l'hôte web : `--env ContextIndex__DataDirectory=<folder>` (Claude Code) ou `"env": { "ContextIndex__DataDirectory": "<folder>" }`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | L'agent démarre une CLI plus récente que le dernier hôte web exécuté. | Démarrez le nouvel hôte web une fois (il effectue la mise à niveau), ou configurez l'agent pour qu'il utilise la CLI de la même version. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span> | L'agent démarre une CLI plus ancienne. | Configurez-le pour qu'il utilise le dossier `cli` de la nouvelle version. |
| Les outils fonctionnent, mais aucun projet n'est répertorié | Un autre répertoire de données est utilisé (voir ci-dessus), ou la base de données est définie uniquement dans la configuration de l'hôte web (`appsettings.json`), que la CLI ne lit pas. | Définissez également la base de données au moyen de variables d'environnement (`ContextIndex__Database__Provider`, `ContextIndex__Database__ConnectionString`) dans la configuration MCP. |
| Les résultats sont obsolètes | Le serveur MCP effectue uniquement des lectures ; il ne réalise pas d'indexation. | Laissez l'hôte web en cours d'exécution (il effectue l'indexation selon sa planification), ou exécutez `contextindex index`. |
| La recherche sémantique ne renvoie rien, la recherche par mots-clés fonctionne | Aucun modèle d'embedding n'est installé, ou les embeddings du projet sont en attente. | Téléchargez le modèle (IA → Modèles et embeddings) et laissez le projet être indexé. |

Testez la commande manuellement, dans le même environnement que l'agent :

```bash
/path/to/cli/contextindex info          # shows the data directory, the database and the projects
```

## Distant (HTTP) {#remote-http}

| Réponse | Cause | Solution |
|---|---|---|
| `401` avec `WWW-Authenticate: Bearer resource_metadata="…"` | Aucun identifiant d'authentification. Les clients prenant en charge OAuth démarrent la connexion à ce stade. | Envoyez une clé d'API (`Authorization: Bearer cix_…`), ou laissez le client se connecter via OAuth. |
| `401` *Authentication is required: …* | La clé d'API est incorrecte, expirée, révoquée, ou son propriétaire est désactivé. | Créez une nouvelle clé dans **Développeurs → Accès API**. |
| `invalid_token` : *The access token is invalid, expired or revoked.* | Le jeton OAuth a expiré ou a été révoqué (mot de passe, rôle ou compte modifié). | Reconnectez-vous dans le client. |
| `400` *HTTPS is required.* | OAuth via HTTP non chiffré depuis un autre ordinateur. | Utilisez HTTPS. |
| `503` *The OAuth authorization server is unavailable: in central mode its issuer and resource must not be taken from the request's Host header. …* | Mode Central sans `PublicBaseUrl` ni `AllowedHosts` explicite. | Définissez `ContextIndex:PublicBaseUrl`. |
| `/mcp` ne répond pas comme un point de terminaison MCP (une page ou *not found* à la place) | Le MCP distant est désactivé (`ContextIndex:RemoteMcp:Enabled=false`). | Activez-le, ou utilisez le serveur local. |
| <span class="ci-msg">The tool '…' changes data: the API key or token needs the scope 'mcp:write'.</span> | Un outil MCP de plugin qui modifie des données a été appelé sans cette portée ; les portées `write` et `admin` ne comptent pas sur `/mcp`. | Créez une clé d'API avec <span class="ci-ui" data-key="ApiKeyMcpWrite">Les outils MCP des plugins peuvent modifier des données (mcp:write)</span>, ou reconnectez-vous via OAuth et donnez votre consentement. |
| `429` *Too many requests. Wait before retrying.* | La limite par clé (240 requêtes par minute par défaut). | Réduisez la fréquence des requêtes, ou augmentez `ContextIndex:RateLimiting:ApiRequestsPerMinute`. |
| La connexion échoue avant toute réponse | L'adresse est incorrecte, le serveur est en mode Local sur une autre machine, ou un proxy bloque la connexion. | Vérifiez l'URL dans un navigateur : `https://<host>/health`. |

Pour en savoir plus sur les clés, les jetons et la connexion : [Problèmes de connexion](./sign-in-problems#api-keys-and-mcp-clients-are-refused).

## Pages connexes {#related-pages}

- [Connecter un client](../mcp/connect-a-client), [MCP distant](../mcp/remote-mcp)
- [Démarrage rapide → Connecter votre agent de programmation](../getting-started/quick-start#7-connect-your-coding-agent-mcp)
