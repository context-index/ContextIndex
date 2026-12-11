---
title: "contextindex service"
description: "Enregistrez l'hôte web comme service Windows, service systemd ou daemon launchd, supprimez-le et affichez son état : options, effet de chaque étape, sortie, remarques sur le répertoire de données et codes de sortie."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex service` enregistre l'**hôte web** d'une archive de version comme service du système d'exploitation, le supprime et affiche son
état. La commande prend en charge les **services Windows**, **systemd** (Linux) et **launchd** (macOS).

```text
contextindex service install [--web <path>] [--data <dir>] [--name <name>] [--account LocalService|NetworkService|LocalSystem]
                             [--user <user>] [--no-start]
contextindex service uninstall [--name <name>]
contextindex service status [--name <name>]
```

Contrairement aux autres commandes, `service` n'ouvre aucune base de données et n'a pas besoin de son propre répertoire de données. Elle exécute les outils du système d'exploitation
(`sc.exe`, le registre, `useradd`, `systemctl`, `dscl`, `launchctl`). Le fonctionnement du service une fois démarré et les règles qui déterminent les répertoires de données
par défaut sont décrits dans [Exécution en tant que service](../administration/running-as-a-service.md).

## Options {#options}

| Option | Effet | Valeur par défaut |
|---|---|---|
| `--web <path>` | L'exécutable de l'hôte web que le service démarre. | `web/ContextIndex.Web[.exe]` à côté du dossier `cli/` de l'archive de version à laquelle appartient cette CLI |
| `--data <dir>` | Le répertoire de données du service, défini explicitement dans l'environnement du service (`ContextIndex__DataDirectory`). | Windows `%ProgramData%\ContextIndex` (`C:\ProgramData\ContextIndex`) ; Linux `/var/lib/contextindex` ; macOS `/Library/Application Support/ContextIndex` |
| `--name <name>` | Le nom du service. L'unité systemd porte ce nom en minuscules, le label launchd est `local.` suivi de ce nom en minuscules. | `ContextIndex` (unité `contextindex.service`, label `local.contextindex`) |
| `--account <account>` | Windows : le compte du service, `LocalService`, `NetworkService` ou `LocalSystem`. | `LocalService` |
| `--user <user>` | Linux et macOS : l'utilisateur système dédié (créé s'il n'existe pas). | Linux `contextindex` ; macOS `_contextindex` |
| `--no-start` | Enregistrez (et activez) le service sans le démarrer, par exemple pour changer d'abord son compte. | le service est démarré |

`--data` est l'option globale de chaque commande ; pour `service install`, elle désigne le répertoire de données **du service**, et non celui sur lequel
cet appel de la CLI travaille. Toute autre option provoque une erreur (voir [Arguments et options](./index.md#arguments-and-options)). `contextindex service`
sans `install`, `uninstall` ou `status` affiche la syntaxe ci-dessus et se termine avec le code de sortie `2`.

## Windows {#windows}

Exécutez la commande dans un terminal **avec élévation de privilèges** (*Exécuter en tant qu'administrateur*). Sans droits d'administrateur, `install` et `uninstall` s'arrêtent avec
<span class="ci-msg">error: Installing a Windows service requires administrator rights. Run this command in an elevated terminal (Run as
administrator).</span> (ou <span class="ci-msg">Removing a Windows service …</span>). Extrayez l'archive de version dans un
dossier accessible à l'échelle de la machine, tel que `C:\Program Files\ContextIndex` : le compte du service ne peut généralement pas lire les dossiers d'un profil utilisateur, et la commande
émet un avertissement lorsque l'hôte web se trouve sous `C:\Users\`.

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status
contextindex service uninstall
```

### install {#windows-install}

1. **Le répertoire de données** (`--data`, par défaut `C:\ProgramData\ContextIndex`) est créé avec un accès réservé à SYSTEM, aux administrateurs et au
   compte du service. Un répertoire existant conserve ses autorisations, auxquelles le compte du service est ajouté. Un répertoire de données situé dans un
   profil utilisateur reste inchangé : la commande indique que le service doit être exécuté sous l'identité de cet utilisateur (`services.msc`, onglet *Connexion*) avant d'être démarré.
2. **Le service** est enregistré avec `sc.exe create` : type de démarrage *Automatique (début différé)*, compte `NT AUTHORITY\LocalService`
   (ou celui de `--account`) et **actions de récupération** : redémarrage après 5 secondes, 30 secondes, puis toutes les 60 secondes, remise à zéro du
   compteur d'échecs après un jour, y compris en cas de code de sortie d'erreur (`sc.exe failure … reset= 86400 actions= restart/5000/restart/30000/restart/60000`
   et `sc.exe failureflag … 1`).
3. **L'environnement** du service reçoit `ContextIndex__DataDirectory=<data directory>` (la valeur de registre `Environment` du
   service).
4. **La source du journal des événements** `ContextIndex` (journal *Application*) est enregistrée, afin que les avertissements et les erreurs apparaissent dans l'Observateur d'événements.
5. **Le service est démarré**, sauf si `--no-start` est indiqué.

```text
Installed the Windows service 'ContextIndex': C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe
  account NT AUTHORITY\LocalService, start automatic (delayed), restarts after failures, data directory C:\ProgramData\ContextIndex
  logs: Event Viewer > Windows Logs > Application, source ContextIndex (warnings and errors)
Started. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Un service du même nom existe déjà : <span class="ci-msg">error: A service named 'ContextIndex' already exists. Remove it first:
contextindex service uninstall</span>. Si un service a été enregistré mais n'a pas démarré, la commande affiche
<span class="ci-msg">error: the service was installed but did not start: …</span> et conseille de consulter le journal *Application* (sources
`ContextIndex` et `.NET Runtime`) et de le démarrer avec `sc.exe start ContextIndex`.

### uninstall {#windows-uninstall}

Arrête le service (proprement : les exécutions d'indexation en cours se terminent avec le statut *Interrompue*), le supprime avec `sc.exe delete` et retire la source du journal
des événements lorsqu'aucun autre service ContextIndex ne l'utilise. Les événements déjà enregistrés restent dans le journal *Application*, et **le répertoire de données est
conservé** : <span class="ci-msg">The data directory C:\ProgramData\ContextIndex was kept; delete it yourself if it is no longer needed.</span>

### status {#windows-status}

```text
Service 'ContextIndex': Running
  start:          automatic (delayed)
  account:        NT AUTHORITY\LocalService
  executable:     "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe"
  data directory: C:\ProgramData\ContextIndex
  Event Log:      source ContextIndex (Application)
```

`status` ne nécessite aucune élévation de privilèges. Un service enregistré sans la variable affiche `data directory: not configured (the service account's
default)`.

## Linux (systemd) {#linux}

Exécutée en tant que **root**, la commande installe et démarre le service. Sans droits root, elle écrit le fichier d'unité dans le dossier courant et affiche les
commandes à exécuter avec `sudo` :

```text
Wrote /home/ada/contextindex.service. Installing a systemd service needs root; run:
  sudo useradd --system --user-group --home-dir /var/lib/contextindex --no-create-home --shell /usr/sbin/nologin contextindex
  sudo usermod --append --groups render contextindex
  sudo install -d -m 0700 -o contextindex -g contextindex /var/lib/contextindex
  sudo install -m 0644 /home/ada/contextindex.service /etc/systemd/system/contextindex.service
  sudo systemctl daemon-reload
  sudo systemctl enable --now contextindex.service
Then: systemctl status contextindex.service; journalctl -u contextindex.service -f (the log shows the one-time setup token of a new installation).
```

Indiquez `--web` avec un chemin stable, par exemple le lien `current` de l'[organisation recommandée](../administration/running-as-a-service.md#linux-systemd) :
sans cette option, l'unité pointe vers le dossier versionné depuis lequel la CLI est exécutée, et une mise à jour nécessiterait une nouvelle unité.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#linux-install}

1. **L'utilisateur du service** `contextindex` (ou `--user`) est créé s'il n'existe pas : un utilisateur système avec son propre groupe, sans shell de connexion
   et avec le répertoire de données comme répertoire personnel (`useradd --system`).
2. **Accès au GPU :** l'utilisateur est ajouté au groupe `render` (sur les systèmes où ce groupe n'existe pas : `video`), propriétaire des nœuds de rendu GPU utilisés par le
   backend Vulkan du chat IA.
3. **Le répertoire de données** (`--data`, par défaut `/var/lib/contextindex`) est créé avec le mode `0700` pour l'utilisateur du service. Les dossiers parents
   d'un répertoire de données situé dans le répertoire personnel d'un utilisateur existant sont créés pour cet utilisateur.
4. **L'unité** `/etc/systemd/system/contextindex.service` est écrite à partir de l'exemple d'unité de l'archive de version
   (`contrib/systemd/contextindex.service`), avec l'hôte web, l'utilisateur, le groupe et le répertoire de données de cette installation. Pour un répertoire de données
   autre que `/var/lib/contextindex`, la directive `ReadWritePaths=` de l'unité le désigne afin qu'il reste accessible en écriture malgré `ProtectHome=read-only`.
5. `systemctl daemon-reload` et `systemctl enable --now contextindex.service` (avec `--no-start` : `enable` uniquement). Chaque commande est
   affichée avec un `+` initial.

```text
Installed and started contextindex.service as user 'contextindex' with the data directory /var/lib/contextindex.
Log: journalctl -u contextindex.service -f. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

La commande s'arrête lorsque systemd n'est pas en cours d'exécution (<span class="ci-msg">error: systemd is not running on this machine. Run the web host
directly or under your init system (docs/DEPLOYMENT.md).</span>), lorsque l'unité existe déjà (<span class="ci-msg">error:
/etc/systemd/system/contextindex.service already exists. Remove the service first: contextindex service uninstall</span>) et lorsqu'une
étape `systemctl` échoue (elle indique l'étape et son code de sortie et suggère `systemctl status` et `journalctl -xeu`). Elle émet un avertissement lorsque
l'hôte web se trouve sous `/home` ou `/root`, où l'utilisateur du service peut ne pas avoir accès en lecture.

### uninstall {#linux-uninstall}

En tant que root : `systemctl disable --now contextindex.service`, `rm -f /etc/systemd/system/contextindex.service` et
`systemctl daemon-reload`. **L'utilisateur du service et le répertoire de
données sont conservés** (supprimez-les avec `userdel` et `rm -r` lorsque vous n'en avez plus besoin). Sans droits root, la commande affiche les commandes à exécuter avec
`sudo`.

### status {#linux-status}

```text
Service contextindex.service: active (running)
  enabled:        enabled
  unit file:      /etc/systemd/system/contextindex.service
  user:           contextindex
  main process:   48213 (last exit status 0, restarts 0)
  data directory: /var/lib/contextindex
  log:            journalctl -u contextindex.service
```

`status` ne nécessite pas de droits root.

## macOS (launchd) {#macos}

La commande nécessite les droits **root** : exécutez-la avec `sudo`. Sans droits root, `install` et `uninstall` s'arrêtent avec
<span class="ci-msg">error: Installing a launchd daemon needs root. Run: sudo contextindex service install (with the same options).</span>
(ou <span class="ci-msg">Removing a launchd daemon needs root. …</span>) et n'écrivent rien. Extrayez l'archive de version sous
`/opt/contextindex` et indiquez `--web` avec le lien `current` de l'[organisation recommandée](../administration/running-as-a-service.md#macos-launchd) :
l'utilisateur du service ne peut pas lire les dossiers situés dans votre dossier personnel, et la commande émet un avertissement lorsque l'hôte web se trouve sous `/Users`.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#macos-install}

1. **L'utilisateur du service** `_contextindex` (ou `--user`) est créé avec `dscl` s'il n'existe pas : un utilisateur système masqué avec un groupe du
   même nom et du même identifiant (l'identifiant libre le plus élevé inférieur à 500), sans shell de connexion (`/usr/bin/false`), sans mot de passe et avec le
   répertoire de données comme répertoire personnel.
2. **Le répertoire de données** (`--data`, par défaut `/Library/Application Support/ContextIndex`) est créé avec le mode `0700` pour l'utilisateur du
   service. Les dossiers parents d'un répertoire de données situé dans le répertoire personnel d'un utilisateur existant sont créés pour cet utilisateur.
3. **Le fichier journal** `/Library/Logs/ContextIndex/contextindex.log` est créé pour l'utilisateur du service uniquement (mode `0600`) dans un dossier
   appartenant à root. Il reçoit la sortie console de l'hôte, y compris le jeton de configuration à usage unique d'une nouvelle installation.
4. **Le daemon** `/Library/LaunchDaemons/local.contextindex.plist` est écrit à partir de l'exemple de l'archive de version
   (`contrib/launchd/local.contextindex.plist`), avec l'hôte web, l'utilisateur, le groupe, le répertoire de données et le fichier journal de cette installation.
5. `launchctl enable system/local.contextindex` et `launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`, qui le
   démarre (avec `--no-start` : `enable` uniquement ; le daemon démarre alors au prochain démarrage de l'ordinateur). Chaque commande est affichée avec un `+` initial.

```text
Installed and started the launchd daemon local.contextindex as user '_contextindex' with the data directory /Library/Application Support/ContextIndex.
Log: sudo tail -f /Library/Logs/ContextIndex/contextindex.log. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

La commande s'arrête lorsque la liste de propriétés existe déjà (<span class="ci-msg">error: /Library/LaunchDaemons/local.contextindex.plist
already exists. Remove the service first: contextindex service uninstall</span>) et lorsqu'une étape échoue (elle indique l'étape et son code de
sortie et suggère `launchctl print system/local.contextindex` ainsi que le fichier journal).

### uninstall {#macos-uninstall}

`launchctl bootout system/local.contextindex` (arrête le daemon proprement et attend son arrêt) et
`rm -f /Library/LaunchDaemons/local.contextindex.plist`. **L'utilisateur du service, le répertoire de données et le journal sont conservés** (supprimez-les avec
`dscl . -delete /Users/_contextindex`, `dscl . -delete /Groups/_contextindex` et `rm -r` lorsque vous n'en avez plus besoin).

### status {#macos-status}

```text
Service local.contextindex: running
  property list:  /Library/LaunchDaemons/local.contextindex.plist
  user:           _contextindex
  executable:     /opt/contextindex/current/web/ContextIndex.Web
  main process:   48213 (last exit code (never exited))
  data directory: /Library/Application Support/ContextIndex
  log:            /Library/Logs/ContextIndex/contextindex.log
```

`status` ne nécessite pas de droits root. Un daemon installé mais non chargé (après `--no-start`) affiche `not loaded`.

## Installation utilisée par le service {#which-installation}

Le service n'utilise jamais le répertoire de données de **votre** compte utilisateur. `install` indique ce que le service trouvera dans son répertoire de données :

- <span class="ci-msg">The data directory … already contains a ContextIndex installation; the service serves it.</span> Sous Windows, la commande
  ajoute que le trousseau de clés de ce dossier est chiffré avec DPAPI pour le compte qui l'a créé : s'il ne s'agit pas du compte du service,
  les utilisateurs doivent se reconnecter et les mots de passe enregistrés des connecteurs de base de données doivent être saisis à nouveau.
- <span class="ci-msg">The service uses the data directory …. It contains no installation yet: the first start creates a new one with
  its own first-run setup.</span> Lorsque votre propre compte possède une installation dans son répertoire de données par défaut, la ligne suivante le précise :
  <span class="ci-msg">Your user account's installation in … is NOT used by the service.</span>

Pour que le service utilise l'installation que vous avez créée de manière interactive, exécutez-le sous votre propre compte avec votre répertoire de données, ou déplacez
l'installation : [Installation existante](../administration/running-as-a-service.md#existing-installation).

## Codes de sortie {#exit-codes}

| Code | `install`, `uninstall` | `status` |
|---|---|---|
| `0` | Terminé (également : rien à supprimer) | Le service est en cours d'exécution (systemd : `active` ; launchd : `running`) |
| `2` | Une ligne `error:` indique la raison : absence de droits d'administrateur ou de droits root (macOS), service déjà existant, hôte web introuvable, systemd non démarré, échec d'une étape | L'état n'a pas pu être lu |
| `3` | – | Installé, mais arrêté |
| `4` | – | Non installé |

Les codes de `status` suivent ceux de `systemctl status` et la convention LSB, afin que les scripts puissent les tester directement.

## Pages connexes {#related-pages}

- [Exécution en tant que service](../administration/running-as-a-service.md) : l'intégration au gestionnaire de services, les règles du répertoire de données,
  l'unité systemd et son durcissement, l'accès au GPU et le daemon launchd.
- [Le répertoire de données](../administration/data-directory.md).
- Installation sur [Windows](../installation/windows.md), [Linux](../installation/linux.md) et [macOS](../installation/macos.md).
- [Référence de la CLI](./index.md).
