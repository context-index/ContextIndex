---
title: "Installation sous Windows"
description: "Installe ContextIndex à partir de l'archive de version sous Windows x64 : téléchargement, vérification, démarrage, ajout de la CLI au PATH, démarrage à la connexion, exécution en tant que service, pare-feu, configuration et pilotes GPU."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Cette page explique comment installer l'archive de version sous **Windows 10 ou 11 (x64 ou ARM64)** pour ton usage personnel. Pour un serveur d'équipe, consulte-la avec la page
[Modes de déploiement](../administration/deployment-modes).

## Prérequis {#requirements}

- Windows x64, ou Windows sur ARM (ARM64). Sous Windows sur ARM, prends les fichiers `win-arm64` au lieu de `win-x64` (archive et MSI) ; toutes
  les étapes sont identiques. Le chat IA local s'y exécute sur le CPU ([Windows ARM64 et Mac Intel](../getting-started/system-requirements#windows-arm64-and-intel-macs)).
- Aucune installation de .NET n'est nécessaire : l'archive contient l'environnement d'exécution.
- Facultatif : [Git for Windows](https://git-scm.com/download/win) dans le `PATH`, pour une indexation qui tient compte de Git (branches, commits, modifications non commitées,
  références Git, miroirs distants).
- Facultatif : un pilote GPU récent pour l'accélération GPU du chat IA local (voir [Pilotes GPU](#gpu-drivers)).

## Paquet d'installation (recommandé pour un service) {#installer-package}

Le **MSI** installe ContextIndex pour tout l'ordinateur et l'exécute comme service Windows. C'est le bon choix pour un PC qui fournit
ContextIndex en permanence. Les étapes 1 à 5 ci-dessous décrivent l'archive, qui reste le choix pour un usage sous ton propre compte.

1. Télécharge `contextindex-0.9.0-beta.4-win-x64.msi` et `SHA256SUMS.txt` depuis la page GitHub Releases du projet, puis compare la
   somme de contrôle avec sa ligne dans `SHA256SUMS.txt` ([Vérifier un téléchargement](./verify-download)) :

   ```powershell
   (Get-FileHash .\contextindex-0.9.0-beta.4-win-x64.msi -Algorithm SHA256).Hash.ToLower()
   ```

2. Installe-le dans une fenêtre PowerShell **avec élévation de privilèges** (ou double-clique sur le fichier et valide la demande d'administrateur) :

   ```powershell
   msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
   ```

   Le paquet n'est pas signé avec Authenticode : SmartScreen peut donc afficher un avertissement à l'ouverture ([SmartScreen](#smartscreen)).
3. Ouvre un **nouveau** terminal (le `PATH` a changé) et vérifie le service :

   ```powershell
   contextindex service status
   ```

4. Ouvre **http://127.0.0.1:5184** et termine la [configuration initiale](../getting-started/first-run-setup). Elle demande un jeton de configuration à usage unique,
   que le service écrit dans le journal des événements (voir ci-dessous).

| Quoi | Où |
|---|---|
| Le programme | `C:\Program Files\ContextIndex` (le contenu de l'archive) |
| La CLI | Le dossier `cli` est ajouté au `PATH` du système : `contextindex` fonctionne dans chaque nouveau terminal |
| Le service | `ContextIndex`, démarrage *Automatique (début différé)*, compte *LocalService* ; il est démarré à la fin de l'installation |
| Le répertoire de données | `C:\ProgramData\ContextIndex`, et non ton `%LOCALAPPDATA%\ContextIndex` |
| Le journal et le jeton de configuration | Observateur d'événements → *Journaux Windows → Application*, source `ContextIndex` (le jeton figure dans un avertissement : `ContextIndex has no users yet. First-run setup token: …`) |

Le service se comporte comme décrit dans [Exécuter en tant que service Windows](#run-as-a-windows-service) : son propre répertoire de données, des dossiers sources
que son compte doit pouvoir lire, et le chat IA sur le CPU. L'installateur refuse de s'exécuter si un service `ContextIndex` qu'il
n'a pas installé existe déjà (par exemple un service enregistré depuis une archive) : supprime-le d'abord avec `contextindex service uninstall`
dans un terminal avec élévation de privilèges. Le répertoire de données est conservé.

**Mise à niveau :** exécute le MSI de la nouvelle version ; il supprime l'ancienne version avec son service, installe les nouveaux fichiers et redémarre le
service. L'installateur refuse une version plus ancienne. [Mise à niveau](./upgrading#installer-packages) détaille les étapes, et la mise à jour
intégrée à l'application affiche seulement la commande ([Mises à jour](../administration/updates)).

**Suppression :** *Paramètres → Applications → Applications installées → ContextIndex → Désinstaller*, ou dans un terminal avec élévation de privilèges :

```powershell
msiexec /x contextindex-0.9.0-beta.4-win-x64.msi
```

Cela supprime le programme, le service et l'entrée du `PATH`. Le répertoire de données `C:\ProgramData\ContextIndex` est conservé ; supprime-le
toi-même si tu n'en as plus besoin ([Désinstallation](./uninstall)).

**Après une installation interactive**, une fenêtre affiche le jeton de configuration et l'adresse de la page de configuration, chacun avec un bouton de copie. Si le service n'a pas écrit le jeton au bout de 20 secondes, la fenêtre indique où chercher. Une installation silencieuse (`/qn`, `/passive`) n'affiche aucune fenêtre.

**Une icône de notification au lieu d'un service** (pour un ordinateur sur lequel tu travailles) : ajoute `CONTEXTINDEX_MODE=tray`. Aucun service n'est enregistré ; le programme d'installation exécute [`contextindex tray install`](#5-start-automatically-at-sign-in) pour l'utilisateur qui installe, avec son répertoire de données. Les mises à niveau conservent ce choix. La désinstallation ne supprime que la tâche d'ouverture de session de l'utilisateur qui désinstalle ; les autres utilisateurs exécutent d'abord `contextindex tray uninstall`.

```powershell
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi CONTEXTINDEX_MODE=tray
```

## 1. Télécharger et vérifier {#1-download-and-verify}

Télécharge `contextindex-<version>-win-x64.zip` et `SHA256SUMS.txt` depuis la page GitHub Releases du projet. Compare la somme de contrôle dans
PowerShell :

```powershell
$expected = (Select-String -Path .\SHA256SUMS.txt -Pattern 'win-x64.zip').Line.Split(' ')[0]
$actual   = (Get-FileHash .\contextindex-<version>-win-x64.zip -Algorithm SHA256).Hash.ToLower()
$expected -eq $actual   # True
```

Recommandé : vérifie la signature de `SHA256SUMS.txt` avec cosign et, si tu le souhaites, la provenance de la compilation avec la CLI GitHub
(`gh attestation verify .\contextindex-<version>-win-x64.zip --repo context-index/ContextIndex`) ; les deux commandes figurent sur la page
[Vérifier un téléchargement](./verify-download#signature).

## 2. Extraire {#2-extract}

Extrais l'archive dans un dossier dédié, par exemple sous `%LOCALAPPDATA%\Programs` :

```powershell
$target = "$env:LOCALAPPDATA\Programs\ContextIndex"
New-Item -ItemType Directory -Force $target | Out-Null
Expand-Archive .\contextindex-<version>-win-x64.zip -DestinationPath $target
# result: %LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\web and \cli
```

Conserve un dossier par version : une [mise à niveau](./upgrading) extrait la nouvelle version à côté de l'ancienne, sans jamais écraser les fichiers en cours d'exécution.
Aucun droit d'administrateur n'est nécessaire lorsque tu installes le programme dans ton propre profil.

## 3. Démarrer {#3-start}

Démarre l'hôte web :

```powershell
& "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\web\ContextIndex.Web.exe"
```

ou double-clique sur `web\ContextIndex.Web.exe` dans l'Explorateur. Une fenêtre de console affiche le journal :

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: C:\Users\<you>\AppData\Local\ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Ouvre **http://127.0.0.1:5184** et effectue la [configuration au premier démarrage](../getting-started/first-run-setup). La fermeture de la fenêtre de console (ou
<kbd>Ctrl</kbd>+<kbd>C</kbd>) arrête ContextIndex ; les exécutions d'indexation en cours passent à l'état <span class="ci-ui" data-key="ChatStatusInterrupted">Interrompue</span> et le démarrage
suivant reprend l'indexation de manière incrémentale.

### SmartScreen {#smartscreen}

Les binaires Windows ne sont pas signés avec Authenticode. Lorsque tu démarres `ContextIndex.Web.exe` pour la première fois depuis une archive téléchargée,
Microsoft Defender SmartScreen peut afficher *Windows protected your PC*. Vérifie d'abord le téléchargement avec `SHA256SUMS.txt`, puis choisis
*Informations complémentaires* → *Exécuter quand même*. Tu peux également retirer la marque de téléchargement de l'archive avant de l'extraire :
`Unblock-File .\contextindex-<version>-win-x64.zip`. Pour Smart App Control et les autres détails, consulte :
[Vérifier un téléchargement](./verify-download#windows-smartscreen).

## 4. Ajouter la CLI au PATH {#4-put-the-cli-on-the-path}

L'outil en ligne de commande est `cli\contextindex.exe`. Ajoute son dossier à ton `PATH` utilisateur pour que `contextindex` fonctionne dans tous les terminaux et
que les agents de programmation puissent démarrer `contextindex mcp` :

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
[Environment]::SetEnvironmentVariable('Path', [Environment]::GetEnvironmentVariable('Path', 'User') + ";$cli", 'User')
# open a new terminal, then:
contextindex info
```

`contextindex info` affiche la version, le répertoire de données, la base de données et les modèles installés au format JSON. Après une mise à niveau, modifie
l'entrée du `PATH` pour qu'elle pointe vers le nouveau dossier (ou utilise le chemin absolu dans ta configuration MCP).
La boîte de dialogue des paramètres au lieu de PowerShell, et que faire lorsque `contextindex` n'est *pas reconnu* : [Installer la CLI](../cli/install.md#windows).

## 5. Démarrer automatiquement à la connexion {#5-start-automatically-at-sign-in}

`contextindex tray install` démarre ContextIndex à chaque ouverture de session, avec une icône dans la zone de notification. Aucun droit d'administrateur n'est nécessaire ([la CLI dans le PATH](#4-put-the-cli-on-the-path)) :

```powershell
contextindex tray install --start
```

L'hôte web s'exécute sous ton compte sans fenêtre de console : le répertoire de données, le trousseau de clés et le GPU sont les mêmes que lorsque tu le démarres à la main. Le menu de l'icône affiche l'état et la santé du serveur et propose :

- **Arrêter le serveur** / **Démarrer le serveur**
- **Ouvrir le tableau de bord**
- **Afficher le jeton de configuration** (nouvelle installation ; la fenêtre s'ouvre aussi une fois d'elle-même)
- **Masquer cette icône** : le serveur continue de s'exécuter ; `contextindex tray` réaffiche l'icône

`contextindex tray status` indique s'il s'exécute et démarre à l'ouverture de session, `contextindex tray uninstall` arrête le serveur et supprime la tâche. Après avoir extrait une nouvelle version, exécute `tray uninstall` avec l'ancienne et `tray install` avec la nouvelle.

## Exécuter en tant que service Windows {#run-as-a-windows-service}

L'hôte web fonctionne nativement en tant que service Windows : il signale son état au gestionnaire de contrôle des services, utilise le dossier de
`ContextIndex.Web.exe` comme racine de contenu et écrit également les avertissements et les erreurs dans le journal des événements. Extrais l'archive dans un
dossier commun à toute la machine (par exemple `C:\Program Files\ContextIndex`), puis, dans une fenêtre PowerShell **avec élévation de privilèges** :

```powershell
& "C:\Program Files\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe" service install
contextindex service status
```

[`contextindex service install`](../cli/service.md) enregistre le service `ContextIndex` (démarrage *Automatique (début différé)*, compte
*LocalService*, redémarrage après un échec), lui attribue le répertoire de données `C:\ProgramData\ContextIndex`, enregistre la source du journal des événements et
le démarre. Détails, options et mises à jour : [Exécution en tant que service](../administration/running-as-a-service.md#windows-service).

| Point | Pourquoi |
|---|---|
| Le service possède son **propre répertoire de données** | Le répertoire de données par défaut appartient au compte qui exécute le processus. Le service utilise `C:\ProgramData\ContextIndex`, et non ton `%LOCALAPPDATA%\ContextIndex` : son premier démarrage correspond à une nouvelle installation avec sa propre configuration au premier démarrage. Pour utiliser ton installation existante, consulte [Installation existante](../administration/running-as-a-service.md#existing-installation). |
| Conserve définitivement le même compte | Sous Windows, le trousseau de clés est protégé par DPAPI pour le compte qui exécute ContextIndex. Un autre compte ne peut pas le déchiffrer : les utilisateurs doivent se reconnecter, et les mots de passe de bases de données enregistrés ainsi que la connexion PostgreSQL de la base de données de gestion ne peuvent pas être lus. |
| Exécute la CLI avec le répertoire de données du service | `contextindex --data C:\ProgramData\ContextIndex …`. Les commandes qui nécessitent des secrets enregistrés ont besoin du trousseau de clés du compte de service ; utilise l'interface web pour ces commandes. |
| Les dossiers sources doivent être lisibles par le compte de service | *LocalService* ne peut pas lire ton profil utilisateur et lit les partages réseau de manière anonyme. Accorde un accès en lecture (`icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`) ou utilise `--account NetworkService`. |
| Prévois une exécution du chat IA sur le CPU | Les services s'exécutent sans session de bureau ; le chargeur Vulkan du pilote GPU est souvent inutilisable dans ce contexte (*The Vulkan driver could not be initialized*). |
| Journaux | Avertissements et erreurs (y compris le jeton de configuration à usage unique) dans l'Observateur d'événements : *Windows Logs → Application*, source `ContextIndex`. |

Pour une installation personnelle, la [tâche planifiée](#5-start-automatically-at-sign-in) est plus simple et conserve ton répertoire de données ainsi que l'accès au
GPU.

## Pare-feu et réseau {#firewall-and-network}

En mode Local, ContextIndex écoute uniquement sur `127.0.0.1:5184`. Rien n'est accessible depuis d'autres ordinateurs, et Windows ne demande pas de
règle de pare-feu.

**Autre port.** Démarre-le avec `--urls` :

```powershell
.\ContextIndex.Web.exe --urls http://127.0.0.1:5185
```

ou définis la variable d'environnement `ASPNETCORE_URLS`. Si le port est occupé, le démarrage échoue avec une erreur *address already in use* du
serveur web ; choisis un autre port.

**Accès depuis d'autres ordinateurs.** Cela transforme une installation personnelle en serveur. Privilégie une véritable configuration d'équipe (mode Central derrière un
proxy inverse avec HTTPS, voir [Modes de déploiement](../administration/deployment-modes)). Si tu souhaites tout de même essayer sur un réseau de
confiance :

1. Écoute sur toutes les interfaces : `--urls http://0.0.0.0:5184`.
2. Autorise le nom d'hôte utilisé par les autres : en mode Local, seuls `localhost`, `127.0.0.1` et `[::1]` sont acceptés ; tout autre nom d'hôte reçoit
   *400 Bad Request*. Définis `AllowedHosts`, par exemple `$env:AllowedHosts = 'localhost;127.0.0.1;mypc.lan'`.
3. Autorise le port dans le pare-feu (en tant qu'administrateur) :
   `New-NetFirewallRule -DisplayName 'ContextIndex' -Direction Inbound -Protocol TCP -LocalPort 5184 -Action Allow -Profile Private`.
4. La configuration au premier démarrage nécessite le jeton de configuration affiché dans la console ou le journal (depuis n'importe quel ordinateur) ; une tentative de connexion depuis un autre ordinateur compte
   dans le déclenchement du verrouillage (5 mots de passe incorrects verrouillent le compte pendant 15 minutes).

## Configuration {#configuration}

Les paramètres qui ne figurent pas dans l'interface web sont des clés de configuration (voir la
[référence de configuration](../administration/configuration-reference)). Sous Windows, définis-les comme **variables d'environnement utilisateur**, avec
`__` comme séparateur :

```powershell
[Environment]::SetEnvironmentVariable('ContextIndex__DataDirectory', 'C:\ContextIndex\data', 'User')
```

Les variables d'environnement sont conservées lors des mises à niveau et sont lues par l'hôte web **et** la CLI. `web\appsettings.json` fonctionne également pour l'hôte
web, mais il est remplacé à chaque nouvelle version et la CLI ne le lit pas.

## Pilotes GPU {#gpu-drivers}

Le chat IA local utilise un GPU via **Vulkan**, que tout pilote GPU récent installe (`C:\Windows\System32\vulkan-1.dll`). Installe
le pilote actuel du fabricant de ton GPU (NVIDIA, AMD ou Intel) ; aucun SDK CUDA ou autre n'est nécessaire. La page **IA → Modèles d'IA locaux** indique
si le GPU est utilisé et, dans le cas contraire, pourquoi. Les sessions Bureau à distance et les comptes sans accès au GPU se rabattent sur le CPU. Consulte
[Le GPU n'est pas utilisé](../troubleshooting/gpu-not-used).

L'archive de version permet également de calculer des embeddings sur un GPU via **DirectML**, sur tout GPU DirectX 12, avec le DirectML de Windows (Windows 11). Sous
Windows 10, le DirectML du système est trop ancien : **IA → Modèles et embeddings → Matériel** propose le redistribuable DirectML de Microsoft (environ
193 Mo téléchargés une seule fois depuis nuget.org ou ton miroir, environ 18 Mo conservés dans le répertoire de données ; connexion HTTPS sortante vers `api.nuget.org`, ou définis
`ContextIndex__Embeddings__DirectMlFeed` sur `off`). Consulte [DirectML sous Windows 10](../user-guide/models-and-embeddings#directml-on-windows-10).
Tout échec du GPU entraîne un repli sur le CPU.

## Fichiers et dossiers {#files-and-folders}

| Chemin | Contenu |
|---|---|
| `%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\` | Le programme (là où tu l'as extrait) |
| `%LOCALAPPDATA%\ContextIndex\` | Le [répertoire de données](../administration/data-directory) : bases de données, trousseau de clés, modèles, sauvegardes |

ContextIndex n'écrit aucune entrée dans le Registre ni aucun fichier dans `Program Files`. Consulte [Désinstallation](./uninstall).

## Dépannage {#troubleshooting}

| Symptôme | Cause | Solution |
|---|---|---|
| La fenêtre de console se ferme immédiatement | Une erreur de démarrage ; le message disparaît avec la fenêtre. | Démarre le programme depuis une fenêtre PowerShell pour lire l'erreur. |
| *address already in use* | Un autre programme (ou une deuxième instance de ContextIndex) utilise le port 5184. | Arrête l'autre processus ou utilise `--urls` avec un autre port. |
| Le navigateur affiche *400 Bad Request* | La page a été ouverte avec un nom d'hôte autre que `localhost` ou `127.0.0.1` en mode Local. | Utilise `http://127.0.0.1:5184` ou définis `AllowedHosts`. |
| `contextindex` n'est pas reconnu | Le dossier `cli` ne figure pas dans le `PATH`, ou le terminal a été ouvert avant la modification. | Ajoute-le (étape 4) et ouvre un nouveau terminal. |
| Après le passage à un autre compte, tout le monde doit se reconnecter et les mots de passe PostgreSQL enregistrés ne fonctionnent plus | Le trousseau de clés est lié au compte Windows (DPAPI). | Conserve le compte ou saisis à nouveau les mots de passe. Consulte [Sauvegarde et restauration](./backup-and-restore#restore-on-another-machine). |

Pour en savoir plus : [Dépannage](../troubleshooting/).

## Pages connexes {#related-pages}

- [Démarrage rapide](../getting-started/quick-start)
- [Mise à niveau](./upgrading), [Sauvegarde et restauration](./backup-and-restore), [Désinstallation](./uninstall)
- [Le répertoire de données](../administration/data-directory)
