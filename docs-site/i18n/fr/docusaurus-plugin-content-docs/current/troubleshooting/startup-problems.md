---
title: "ContextIndex ne démarre pas"
description: "L'hôte web s'arrête au démarrage ou la page est inaccessible : ports, noms d'hôte, mises à niveau de la base de données, erreurs de configuration, répertoire de données et bibliothèques système manquantes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Lorsque ContextIndex ne démarre pas, la raison figure dans le **journal** de l'hôte web : la fenêtre de console (lancez-le depuis un terminal pour qu'elle ne se
ferme pas), le journal systemd (`journalctl -u contextindex`), le fichier journal de l'agent launchd ou `docker compose logs contextindex`.
Un ContextIndex en cours d'exécution enregistre aussi son journal dans `<data>/logs` ([stockage local des journaux](../administration/observability#local-log-store)), mais un démarrage qui échoue
tôt peut n'y rien laisser ; consultez donc d'abord les sorties ci-dessus.

## Les premières lignes d'un démarrage normal {#the-first-lines-of-a-healthy-start}

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: <folder>; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
info: Microsoft.Hosting.Lifetime[0]
      Application started. Press Ctrl+C to shut down.
```

Vérifiez le répertoire de données et la base de données dans la première ligne : de nombreux signalements de « données perdues » concernent un processus qui s'exécute avec un autre compte ou
une autre valeur de `ContextIndex__DataDirectory` et qui accède donc à une autre installation (vide). `database:` indique le fournisseur et l'origine du
choix : `default`, `database.json` (choisi lors de la configuration) ou `configuration`.

## Messages au démarrage {#messages-at-start}

| Message dans le journal | Cause | Solution |
|---|---|---|
| *Failed to bind to address http://127.0.0.1:5184: address already in use.* | Un autre programme ou une seconde instance de ContextIndex utilise le port. | Arrêtez-le ou démarrez avec `--urls http://127.0.0.1:<port>` (ou `ASPNETCORE_URLS`). |
| `The PostgreSQL management database needs an upgrade to this ContextIndex version (…)` | Une nouvelle version utilise une base de données PostgreSQL : l'hôte web ne met pas à niveau PostgreSQL sans sauvegarde. | [Sauvegardez et migrez](../installation/upgrading#postgresql-direct-installation-or-server). |
| `The management database was upgraded by a newer ContextIndex version: …` | Une ancienne version a été démarrée sur une base de données plus récente. | Démarrez la version plus récente ou [revenez à la version précédente](../installation/upgrading#rollback). |
| `The database schema needs an upgrade (…), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.` | `AutomaticUpgrade=Never`. | `contextindex migrate`. |
| `The configured database contains tables but no ContextIndex migration history. …` | La chaîne de connexion pointe vers la base de données d'une autre application. | Utilisez une base de données vide. |
| Une erreur de mise à niveau indiquant l'espace manquant | Une mise à niveau SQLite nécessite une sauvegarde vérifiée et le disque est trop plein. | Libérez de l'espace sur le lecteur du répertoire de données (ou du dossier de sauvegarde), puis redémarrez. |
| `ContextIndex:Oidc requires Authority and ClientId when enabled.` | L'authentification unique est activée, mais sa configuration est incomplète. | Complétez `ContextIndex:Oidc` ou désactivez-la. |
| `ContextIndex:TrustedProxies: '…' is not an IP address.` / `ContextIndex:TrustedNetworks: '…' is not a CIDR network (e.g. 10.0.0.0/8).` | Une entrée de proxy est invalide. | Corrigez-la. |
| `Couldn't find a valid ICU package installed on the system.` | Linux sans ICU. | Installez le paquet ICU de la distribution. |
| *Central mode is serving plain HTTP on a non-loopback address. Use HTTPS or a TLS-terminating reverse proxy (and set ContextIndex:AllowInsecureHttp=true only behind such a proxy).* (critique, le démarrage se poursuit) | Le mode Central écoute sur une adresse réseau en HTTP. | Placez un proxy inverse TLS en amont ; la connexion ne fonctionne pas en HTTP non chiffré en mode Central. |
| Un avertissement indiquant que l'émetteur OAuth serait déterminé à partir de l'en-tête d'hôte de la requête (mode Central) | Ni `PublicBaseUrl` ni une valeur explicite de `AllowedHosts` ne sont définis. La connexion MCP à distance (OAuth) renvoie alors *503*. | Définissez `ContextIndex:PublicBaseUrl` (ou `AllowedHosts`) et redémarrez. |

Les erreurs d'autorisation pour le répertoire de données (*Access to the path … is denied*) signifient que le compte exécutant ContextIndex ne peut pas écrire
dans son répertoire de données : corrigez le propriétaire et les autorisations, ou faites pointer `ContextIndex__DataDirectory` vers un dossier appartenant au compte.

## L'application s'exécute, mais la page ne s'ouvre pas {#it-runs-but-the-page-does-not-open}

| Symptôme | Cause | Solution |
|---|---|---|
| *This site can't be reached* depuis un autre ordinateur | Le mode Local écoute uniquement sur `127.0.0.1`. | Utilisez la machine elle-même, un tunnel SSH (`ssh -L 5184:127.0.0.1:5184 server`) ou configurez un serveur ([Modes de déploiement](../administration/deployment-modes)). |
| *400 Bad Request* | Le mode Local accepte uniquement `localhost`, `127.0.0.1` et `[::1]` comme noms d'hôte. | Utilisez `http://127.0.0.1:5184` ou définissez `AllowedHosts`. |
| Docker : la page est inaccessible | Le port est publié sur `127.0.0.1` de l'**hôte** ; il est volontairement inaccessible depuis un autre ordinateur. Ou le conteneur n'est pas encore opérationnel. | `docker compose ps` (état de santé), `docker compose logs contextindex`. |
| La page se charge, mais reste sans interaction derrière un proxy | Le proxy ne transmet pas les connexions WebSocket. | Configurez les mises à niveau WebSocket (en-têtes `Upgrade` et `Connection`). Consultez [Linux](../installation/linux#a-team-server-central-mode-behind-a-reverse-proxy). |
| Chaque page affiche la configuration initiale | Aucun utilisateur n'existe dans **ce** répertoire de données et cette base de données. | Vérifiez la première ligne du journal ; consultez [Problèmes de connexion → Configuration au premier démarrage](./sign-in-problems#the-first-run-setup). |

`/health` répond sans connexion et constitue l'adresse appropriée pour la supervision et les contrôles de santé des conteneurs.

## Pages connexes {#related-pages}

- [Mise à niveau](../installation/upgrading)
- [Installation sous Windows](../installation/windows), [Linux](../installation/linux), [macOS](../installation/macos), [Docker](../installation/docker)
- [Le répertoire de données](../administration/data-directory)
