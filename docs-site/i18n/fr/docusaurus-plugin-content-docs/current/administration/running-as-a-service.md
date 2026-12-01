---
title: Exécution en tant que service
description: "Exécutez l'hôte web de ContextIndex en tant que service Windows, service systemd ou agent launchd : comportement de l'hôte sous un gestionnaire de services, répertoire de données d'un service, unité systemd avec son durcissement et l'accès au GPU, mises à jour et utilisation de la CLI avec un service."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

L'hôte web s'exécute nativement en tant que **service Windows** et **service systemd**, et l'archive macOS fournit un exemple pour **launchd**. L'hôte
détecte le gestionnaire de services qui l'a démarré. Démarré depuis une console, dans Docker, par launchd ou par des tests, il se comporte exactement comme
auparavant.

| Plateforme | Enregistrement avec | Exemple dans l'archive de version |
|---|---|---|
| Windows | [`contextindex service install`](../cli/service.md) dans un terminal avec élévation de privilèges | – |
| Linux (systemd) | [`contextindex service install`](../cli/service.md) en tant que root, ou installation manuelle de l'exemple d'unité | `contrib/systemd/contextindex.service` |
| macOS (launchd) | installation manuelle de l'exemple (pas de commande `service`) | `contrib/launchd/local.contextindex.plist` |
| Docker | le conteneur constitue le service : [Docker](../installation/docker.md) | – |

## Sous un gestionnaire de services {#under-a-service-manager}

- **Service Windows** (nom du service `ContextIndex`) : l'hôte signale son démarrage et son arrêt au gestionnaire de contrôle des services. Sa racine de contenu
  est le dossier de `ContextIndex.Web.exe` (son fichier `appsettings.json` et ses fichiers statiques), et non le répertoire de travail du service,
  `C:\Windows\System32`. Les avertissements et les erreurs sont également consignés dans le journal des événements (*Journaux Windows → Application*, source `ContextIndex`, enregistrée par
  `service install`), y compris le jeton de configuration à usage unique d'une nouvelle installation ([ci-dessous](#the-setup-token-of-a-new-service)).
- **systemd** (`Type=notify`) : l'hôte signale qu'il est prêt lorsqu'il commence à traiter les requêtes, ce que `systemctl start` et `systemctl enable --now`
  attendent, puis signale `STOPPING` lorsqu'il s'arrête. Ses journaux sont consignés dans le journal avec les priorités appropriées
  (`journalctl -u contextindex -p warning` affiche uniquement les avertissements et les erreurs).
- **L'arrêt** (`sc.exe stop`, `systemctl stop`, arrêt du système) est ordonné : les exécutions d'indexation en cours se terminent avec l'état *Interrompue* et les exécutions en file d'attente
  y restent jusqu'au prochain démarrage, dans le délai d'arrêt de 30 secondes de l'hôte (`TimeoutStopSec=45` dans l'unité laisse
  le temps nécessaire). Lors de son arrêt, Windows peut mettre fin à un service plus tôt ; les exécutions encore en cours sont marquées *Interrompue* au démarrage suivant.
- **Un redémarrage demandé par la configuration au premier démarrage** (après le choix de la base de données) termine le processus avec le code de sortie `75`, puis le gestionnaire
  de services le redémarre : sous Windows, au moyen des actions de récupération avec les *actions en cas d'échec sans blocage*
  (`sc.exe failureflag ContextIndex 1`), et sous systemd, au moyen de `Restart=on-failure`. `service install` et l'exemple d'unité définissent ces deux mécanismes. Un
  service configuré sans eux reste arrêté après cette étape : redémarrez-le.

## Le jeton de configuration d'un nouveau service {#the-setup-token-of-a-new-service}

Une nouvelle installation demande un **jeton de configuration** à usage unique sur sa page de configuration, y compris dans un navigateur sur la même machine
([Configuration au premier démarrage](../getting-started/first-run-setup#the-setup-token)). Un service ne dispose pas d'une console consultable ; lisez donc le jeton
dans ses journaux :

| Gestionnaire de services | Emplacement du jeton |
|---|---|
| Service Windows | Observateur d'événements → *Journaux Windows → Application*, source `ContextIndex` (un avertissement : `ContextIndex has no users yet. First-run setup token: …`) |
| systemd | `journalctl -u contextindex` |
| launchd | le fichier journal indiqué dans le plist (`StandardOutPath` / `StandardErrorPath`) |
| Docker | `docker logs <container>` ou `docker compose logs contextindex` |

Le jeton est valide pendant 30 minutes. Pour en obtenir un nouveau, sélectionnez <span class="ci-ui" data-key="SetupTokenRequest">Demander un nouveau jeton</span> sur la page de configuration (il apparaît dans
les journaux), ou générez-en un sur le serveur **sous le compte du service**, avec le répertoire de données du service, afin de cibler la bonne
installation :

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # Linux
docker compose exec contextindex contextindex setup-token --new                                                  # Docker
```

Sous Windows, exécutez `contextindex setup-token --new` en définissant `ContextIndex__DataDirectory` sur le répertoire de données du service, sous un
compte autorisé à le lire. Vous pouvez aussi créer l'administrateur sans navigateur : `contextindex setup-admin <user>` (la commande affiche les
codes de récupération de l'administrateur une seule fois). Détails : [Récupération du mot de passe → Le jeton de configuration](./password-recovery#the-setup-token).

## Répertoire de données d'un service {#data-directory-of-a-service}

Sans configuration, le [répertoire de données](./data-directory.md) est un dossier du **compte** sous lequel le processus s'exécute :
`%LOCALAPPDATA%\ContextIndex` (Windows), `~/.local/share/contextindex` (Linux) ou `~/Library/Application Support/ContextIndex` (macOS).
Un service s'exécute sous un autre compte (Windows : *LocalService* ; Linux : l'utilisateur système `contextindex`) ; son répertoire par défaut serait donc un autre
dossier (`C:\Windows\ServiceProfiles\LocalService\AppData\Local\ContextIndex`, le répertoire personnel de l'utilisateur système), avec une **nouvelle installation
vide** : les projets, utilisateurs et paramètres que vous avez créés de manière interactive ne s'y trouveraient pas. Par conséquent :

- `service install`, l'exemple systemd et l'exemple launchd définissent toujours explicitement le répertoire de données (`ContextIndex__DataDirectory`) :
  `%ProgramData%\ContextIndex` sous Windows, `/var/lib/contextindex` sous Linux (`--data <dir>` permet d'en choisir un autre).
- `service install` indique si ce répertoire contient déjà une installation et, lorsqu'il n'en contient pas alors que le répertoire de données par défaut de votre
  compte en contient une, précise que le service **n'utilisera pas** votre installation.
- Un service qui s'exécute sans répertoire de données configuré consigne un avertissement à chaque démarrage (journal des événements ou journal). Il indique le répertoire
  utilisé et précise si une nouvelle installation vide y a été créée.

### Installation existante {#existing-installation}

Pour continuer à utiliser l'installation que vous avez créée de manière interactive, exécutez le service sous votre propre compte avec votre répertoire de données,
ou déplacez l'installation dans le répertoire de données du service.

**Votre propre compte :**

- **Windows :** `contextindex service install --data "$env:LOCALAPPDATA\ContextIndex" --no-start` (PowerShell, avec élévation de privilèges), puis définissez votre
  compte dans l'onglet *Connexion* du service dans `services.msc` (cela accorde également le droit *Ouvrir une session en tant que service*) et démarrez-le. Ne
  le démarrez pas avant : seul votre compte peut lire le trousseau de clés de ce dossier.
- **Linux :** `sudo contextindex service install --user <you> --data /home/<you>/.local/share/contextindex --web …`. L'unité maintient ce
  dossier accessible en écriture malgré `ProtectHome=read-only`.
- **macOS :** l'agent launchd s'exécute de toute façon sous votre compte ([ci-dessous](#macos-launchd)).

**Déplacement :** arrêtez l'hôte interactif et copiez l'intégralité du répertoire de données dans celui du service. Linux :

```bash
sudo cp -a ~/.local/share/contextindex/. /var/lib/contextindex/ && sudo chown -R contextindex: /var/lib/contextindex
```

Sous Windows, le trousseau de clés (`keys\`) est chiffré avec DPAPI pour le compte qui l'a créé ; après sa copie vers un autre compte, les utilisateurs
doivent donc se reconnecter et les mots de passe enregistrés des connecteurs de base de données doivent être saisis à nouveau. Avec un certificat Data Protection
(`ContextIndex__DataProtection__CertificatePath`), le trousseau de clés peut être déplacé avec le dossier sur toutes les plateformes.

### Utilisation de la CLI avec un service {#the-cli-next-to-a-service}

Les commandes CLI destinées à une installation exécutée en tant que service nécessitent son répertoire de données : `contextindex --data <service data directory> …`. Sous Linux, exécutez-les
sous l'utilisateur du service afin que les nouveaux fichiers lui appartiennent :

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info
```

Sous Windows, le trousseau de clés appartient au compte du service ; utilisez l'interface web pour toute opération impliquant des secrets enregistrés. Consultez la
[Référence de la CLI](../cli/index.md#the-data-directory).

## Service Windows {#windows-service}

Dans un terminal **avec élévation de privilèges** (*Exécuter en tant qu'administrateur* ; sans cela, la commande s'arrête et l'indique), après avoir extrait l'archive de version dans un
dossier accessible à l'échelle de la machine (le compte du service ne peut pas lire les dossiers situés dans les profils utilisateur) :

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status       # state, start type, account, executable, data directory, Event Log source (exit code 0 = running)
contextindex service uninstall    # stops it (gracefully) and removes it; the data directory is kept
```

`service install` utilise `web\ContextIndex.Web.exe` à côté du dossier `cli\` (`--web <path>` pour en choisir un autre) et :

1. crée le répertoire de données (`--data`, par défaut `C:\ProgramData\ContextIndex`) avec un accès réservé à SYSTEM, aux administrateurs et au
   compte du service (un répertoire existant conserve ses autorisations et le compte du service y est ajouté) ;
2. enregistre le service avec `sc.exe create` : démarrage *Automatique (début différé)*, compte `NT AUTHORITY\LocalService` (`--account
   NetworkService` ou `LocalSystem` ; un compte utilisateur peut être défini ensuite dans l'onglet *Connexion* de `services.msc`), et actions de récupération : redémarrage après
   5 s, 30 s, puis toutes les 60 s (`sc.exe failure ContextIndex reset= 86400 actions= restart/5000/restart/30000/restart/60000`,
   `sc.exe failureflag ContextIndex 1`) ;
3. définit la variable d'environnement du service `ContextIndex__DataDirectory=<data directory>` (la valeur de registre `Environment` du service) ;
4. enregistre la source `ContextIndex` du journal des événements et démarre le service.

Ajoutez les autres paramètres à cette même valeur `Environment` (un `NAME=value` par ligne, par exemple `ASPNETCORE_URLS=http://127.0.0.1:5200`) ou
dans `web\appsettings.json`.

- **Partages réseau.** *LocalService* accède au réseau de manière anonyme ; les dossiers sources situés sur un partage réseau nécessitent `--account NetworkService`
  (le compte de l'ordinateur) ou un compte utilisateur.
- **Les dossiers sources locaux** qui ne sont pas lisibles par tous les utilisateurs nécessitent un accès en lecture pour le compte du service :
  `icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`.
- **Mise à jour :** extrayez la nouvelle version dans son propre dossier, puis

  ```powershell
  sc.exe stop ContextIndex
  sc.exe config ContextIndex binPath= "\"C:\Program Files\ContextIndex\contextindex-1.2.4-win-x64\web\ContextIndex.Web.exe\""
  sc.exe start ContextIndex
  ```

## Linux (systemd) {#linux-systemd}

Extrayez chaque version dans son propre dossier et faites pointer `/opt/contextindex/current` vers la version utilisée, puis, en tant que root :

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-linux-x64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                 # or: systemctl status contextindex
journalctl -u contextindex -f               # the log, with the one-time setup token of a new installation
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # a new setup token
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install` crée l'utilisateur système `contextindex` s'il n'existe pas (`--user` pour en choisir un autre ; `useradd --system`, sans shell
de connexion), l'ajoute au groupe `render` (accès au GPU, voir ci-dessous ; `video` sur les systèmes sans `render`), crée le répertoire de données
(`--data`, par défaut `/var/lib/contextindex`, mode `0700`), écrit `/etc/systemd/system/contextindex.service` à partir de l'exemple d'unité avec
les chemins de cette installation, puis exécute `systemctl daemon-reload` et `systemctl enable --now contextindex.service`. Sans les droits root, la commande écrit
l'unité dans le dossier courant et affiche ces commandes à exécuter avec `sudo`. Passez `--web` avec le lien `current` comme ci-dessus : sans cela,
l'unité pointe vers le dossier versionné depuis lequel la CLI s'exécute.

**Mise à jour :** extrayez la nouvelle version, modifiez la cible du lien, puis exécutez `sudo systemctl restart contextindex`.

### L'unité {#the-unit}

Vous pouvez également installer `contrib/systemd/contextindex.service` manuellement ; ses commentaires indiquent les commandes. Ses principaux paramètres :

| Paramètre | Raison |
|---|---|
| `Type=notify` | L'hôte signale qu'il est prêt et qu'il s'arrête. |
| `User=contextindex`, `Group=contextindex` | Un utilisateur système dédié sans shell de connexion. |
| `WorkingDirectory=/opt/contextindex/current/web`, `ExecStart=/opt/contextindex/current/web/ContextIndex.Web` | L'hôte web de la version utilisée. |
| `Environment=ContextIndex__DataDirectory=/var/lib/contextindex` | Toujours explicite (voir [ci-dessus](#data-directory-of-a-service)). |
| `StateDirectory=contextindex`, `StateDirectoryMode=0700` | systemd crée le répertoire de données pour l'utilisateur du service. |
| `CacheDirectory=contextindex`, `Environment=XDG_CACHE_HOME=/var/cache/contextindex` | Caches des bibliothèques natives, par exemple le cache des shaders Vulkan du chat IA. |
| `Restart=on-failure`, `RestartSec=5` | Redémarre après un plantage et après le redémarrage demandé par la configuration au premier démarrage. |
| `TimeoutStopSec=45` | Laisse le temps nécessaire à l'arrêt ordonné de 30 secondes. |

**Durcissement :** `NoNewPrivileges`, `ProtectSystem=strict` avec `ReadWritePaths=` défini sur le répertoire de données, `ProtectHome=read-only`,
`PrivateTmp`, `UMask=0077`, aucune capacité (`CapabilityBoundingSet=`), `ProtectKernelTunables`, `ProtectKernelModules`,
`ProtectKernelLogs`, `ProtectControlGroups`, `ProtectHostname`, `RestrictNamespaces`, `RestrictRealtime`, `RestrictSUIDSGID`,
`LockPersonality` et `RestrictAddressFamilies=AF_UNIX AF_INET AF_INET6 AF_NETLINK`. `systemd-analyze security contextindex` lui attribue la note
3.8, *OK*.

Ajoutez les autres paramètres dans des lignes `Environment=` ; les secrets tels qu'une chaîne de connexion PostgreSQL doivent être placés dans un `EnvironmentFile=`
lisible uniquement par root (l'unité contient une ligne commentée `EnvironmentFile=-/etc/contextindex/contextindex.env`). Après une modification :
`sudo systemctl daemon-reload && sudo systemctl restart contextindex`.

- **Les dossiers sources** doivent être lisibles par l'utilisateur du service : utilisez `/srv/...` avec les autorisations appropriées, ou accordez-lui l'accès
  (`setfacl -R -m u:contextindex:rX /srv/repos`). Les répertoires personnels restent en lecture seule pour cet utilisateur et sont souvent privés (mode `0750`).
- **Port et mode :** `Environment=ASPNETCORE_URLS=http://127.0.0.1:5200`, `Environment=ContextIndex__DeploymentMode=Central`, … (voir
  [Modes de déploiement](./deployment-modes.mdx)).
- **PostgreSQL sur la même machine :** ajoutez `After=postgresql.service` à la section `[Unit]`.

### Accès au GPU {#gpu-access}

Le chat IA exécute des modèles locaux sur un GPU via Vulkan ([Le GPU n'est pas utilisé](../troubleshooting/gpu-not-used.mdx)). L'unité
n'utilise délibérément **pas** `PrivateDevices=`, `ProtectClock=` (les anciennes versions de systemd le mettent en œuvre avec une liste de périphériques autorisés) ni
`DevicePolicy=`, qui masqueraient `/dev/dri` et `/dev/nvidia*`, ni `MemoryDenyWriteExecute=` (le compilateur JIT de .NET exige que ce paramètre soit désactivé).

- L'utilisateur du service doit appartenir au groupe propriétaire des nœuds de rendu : généralement `render`, ou `video` sur les systèmes plus anciens (`ls -l /dev/dri` ;
  `sudo usermod -aG render contextindex`, ou `SupplementaryGroups=render` dans l'unité si le groupe existe). `service install` s'en charge.
- Le pilote propriétaire de NVIDIA utilise `/dev/nvidia*`, qui est normalement accessible à tous les utilisateurs.
- Si vous restreignez tout de même les périphériques (`DevicePolicy=closed`), autorisez explicitement le GPU :

  ```ini
  DeviceAllow=char-drm rw
  DeviceAllow=/dev/nvidiactl rw
  DeviceAllow=/dev/nvidia0 rw
  DeviceAllow=/dev/nvidia-uvm rw
  ```

## macOS (launchd) {#macos-launchd}

`contrib/launchd/local.contextindex.plist` est un **agent launchd** : il s'exécute sous votre compte tant que votre session est ouverte, utilise votre répertoire de données
(défini explicitement dans le fichier) et peut lire vos dépôts. Remplacez-y `YOUR-USER` (launchd ne développe ni `~` ni les variables),
puis :

```bash
cp local.contextindex.plist ~/Library/LaunchAgents/
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/local.contextindex.plist
launchctl print gui/$(id -u)/local.contextindex          # the state
launchctl bootout gui/$(id -u)/local.contextindex        # stop and unload
```

launchd le redémarre après un plantage ou une sortie avec un code non nul (`KeepAlive` avec `SuccessfulExit=false`) et l'arrête avec `SIGTERM` (arrêt ordonné,
dans le délai `ExitTimeOut`, 45 secondes). Le journal se trouve dans `~/Library/Logs/contextindex.log`. L'exemple attend l'archive sous
`/opt/contextindex/current` ; modifiez les chemins si vous l'avez extraite ailleurs.

Un démon à l'échelle du système (`/Library/LaunchDaemons`, démarre sans ouverture de session) nécessite également une clé `UserName` et un répertoire de données appartenant à cet
utilisateur ; les [règles du répertoire de données](#data-directory-of-a-service) ci-dessus s'appliquent. Il n'existe pas de commande `service` pour launchd.

## Pages connexes {#related-pages}

- [contextindex service](../cli/service.md) : la commande, ses options, sa sortie et ses codes de sortie.
- [Le répertoire de données](./data-directory.md) et les [Modes de déploiement](./deployment-modes.mdx).
- Installation sous [Windows](../installation/windows.md), [Linux](../installation/linux.md) et [macOS](../installation/macos.md).
- [Mise à niveau](../installation/upgrading.md).
