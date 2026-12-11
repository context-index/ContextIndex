---
title: "Installation sous macOS"
description: "Installez ContextIndex à partir de l'archive de version sur un Mac avec Apple Silicon : téléchargement, vérification, Gatekeeper et quarantaine, démarrage à l'ouverture de session avec launchd et répertoire de données."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Cette page décrit l'installation de l'archive de version sur un **Mac avec Apple Silicon** (M1 ou ultérieur ; `uname -m` affiche `arm64`). Il n'existe pas de serveur
pour les **Mac Intel** (`uname -m` affiche `x86_64`) : ONNX Runtime n'est plus compilé pour les Mac Intel après la version 1.23.2. Un Mac Intel peut utiliser
l'[agent client](./client-agent) avec un serveur installé sur un autre ordinateur
([Configuration requise](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

## Prérequis {#requirements}

- macOS sur Apple Silicon (`osx-arm64`).
- Aucune installation de .NET nécessaire : l'archive contient l'environnement d'exécution.
- Facultatif : Git pour l'indexation tenant compte de Git. macOS propose d'installer les outils en ligne de commande la première fois que vous exécutez `git`
  (`xcode-select --install`), ou vous pouvez utiliser Homebrew (`brew install git`).

Le chat IA local s'exécute sur le CPU sous macOS (le CPU d'Apple Silicon est rapide ; ContextIndex ne délègue les calculs aux GPU que via Vulkan, pas Metal). Consultez la
[configuration requise](../getting-started/system-requirements#gpu-optional). Les modèles d'embedding peuvent utiliser CoreML sur Apple Silicon
(*GPU Apple / Neural Engine*) lorsqu'un administrateur le sélectionne dans
[Modèles et embeddings → Matériel](../user-guide/models-and-embeddings#hardware) ; cela n'a pas encore été vérifié sur du matériel réel, et tout
échec entraîne un repli sur le CPU.

## Paquet d'installation {#installer-package}

Le **pkg** installe ContextIndex pour tous les utilisateurs et l'exécute comme démon launchd qui démarre avec l'ordinateur. C'est le bon choix
pour un Mac qui fournit ContextIndex en permanence. Les étapes 1 à 4 ci-dessous décrivent l'archive, qui reste le choix pour un usage sous votre
propre compte.

1. Téléchargez `contextindex-0.9.0-beta.4-osx-arm64.pkg` et `SHA256SUMS.txt` depuis la page GitHub Releases du projet, puis vérifiez le fichier
   ([Vérifier un téléchargement](./verify-download)) :

   ```bash
   grep '  contextindex-0.9.0-beta.4-osx-arm64.pkg$' SHA256SUMS.txt | shasum -a 256 -c
   ```

2. Installez-le dans le Terminal (ou ouvrez le fichier dans le Finder et suivez l'installateur) :

   ```bash
   sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
   ```

3. Ouvrez **http://127.0.0.1:5184** et terminez la [configuration initiale](../getting-started/first-run-setup). Elle demande un jeton de configuration à usage unique,
   que le service écrit dans son fichier journal :

   ```bash
   sudo tail -f /Library/Logs/ContextIndex/contextindex.log
   ```

**Gatekeeper.** Le paquet n'est **pas encore signé** avec un Developer ID (ni notarisé). Lorsqu'un navigateur l'a téléchargé, macOS le bloque
à l'ouverture dans le Finder avec un message du type *« contextindex-… .pkg » n'a pas été ouvert*. Après avoir vérifié le téléchargement avec
`SHA256SUMS.txt`, autorisez-le sous *Réglages Système → Confidentialité et sécurité → Ouvrir quand même*, ou supprimez d'abord la marque de quarantaine :

```bash
xattr -d com.apple.quarantine contextindex-0.9.0-beta.4-osx-arm64.pkg
```

Les fichiers téléchargés avec `curl` ou `gh release download` ne portent pas de marque de quarantaine. Plus d'informations : [Vérifier un téléchargement](./verify-download#macos-gatekeeper).

| Quoi | Où |
|---|---|
| Le programme | `/usr/local/contextindex` (le contenu de l'archive) |
| La CLI | Le lien `/usr/local/bin/contextindex` |
| Le service | Le démon launchd `local.contextindex` (`/Library/LaunchDaemons/local.contextindex.plist`), exécuté par un utilisateur système masqué ; démarré à la fin de l'installation et à chaque démarrage |
| Le répertoire de données | `/Library/Application Support/ContextIndex`, et non votre `~/Library/Application Support/ContextIndex` |
| Le journal et le jeton de configuration | `/Library/Logs/ContextIndex/contextindex.log` |
| Le reçu du paquet | `ch.contextindex.contextindex` (`pkgutil --pkg-info ch.contextindex.contextindex`) |

Les détails du démon se trouvent dans [Exécuter en tant que service](../administration/running-as-a-service.md#macos-launchd).

**Mise à niveau :** installez le pkg de la nouvelle version. Son étape preinstall supprime d'abord l'ancienne version avec son service, afin qu'aucun ancien fichier
ne reste à côté des nouveaux ; le répertoire de données n'est jamais touché. [Mise à niveau](./upgrading#installer-packages) détaille les étapes.

**Suppression :** les paquets macOS n'ont pas de désinstallateur ; le paquet en fournit donc un :

```bash
sudo /usr/local/contextindex/uninstall.sh
```

Il supprime le service, `/usr/local/contextindex`, le lien et le reçu du paquet. Le répertoire de données est conservé.

## 1. Télécharger et vérifier {#1-download-and-verify}

Téléchargez `contextindex-<version>-osx-arm64.tar.gz` et `SHA256SUMS.txt` depuis la page GitHub Releases du projet, puis :

```bash
grep '  contextindex-<version>-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-<version>-osx-arm64.tar.gz: OK
```

Recommandé : vérifiez la signature de `SHA256SUMS.txt` avec cosign ([Vérifier un téléchargement](./verify-download#signature)).

## 2. Extraire {#2-extract}

```bash
mkdir -p ~/Applications/ContextIndex
tar -xzf contextindex-<version>-osx-arm64.tar.gz -C ~/Applications/ContextIndex
```

### Gatekeeper et quarantaine {#gatekeeper-and-quarantine}

Les binaires portent une signature ad hoc, mais **ne sont pas notariés**. Les fichiers téléchargés avec un navigateur portent l'attribut de quarantaine, et Gatekeeper
refuse de les exécuter (*"ContextIndex.Web" cannot be opened because the developer cannot be verified*, ou les bibliothèques natives ne parviennent pas à
se charger). Après avoir vérifié le téléchargement avec `SHA256SUMS.txt`, retirez l'attribut de l'ensemble du dossier :

```bash
xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
```

Retirez-le du dossier, et pas seulement de l'exécutable : les bibliothèques natives (ONNX runtime, llama.cpp) sont également chargées depuis ce dossier.
Les archives téléchargées avec `curl` ou `gh release download` ne portent pas d'attribut de quarantaine.

## 3. Démarrer {#3-start}

```bash
~/Applications/ContextIndex/contextindex-<version>-osx-arm64/web/ContextIndex.Web
```

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /Users/<you>/Library/Application Support/ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Ouvrez **http://127.0.0.1:5184** et effectuez la [configuration au premier démarrage](../getting-started/first-run-setup). <kbd>Ctrl</kbd>+<kbd>C</kbd>
dans le terminal arrête ContextIndex.

Ajoutez la CLI à votre `PATH` pour le terminal et vos agents de programmation :

```bash
mkdir -p ~/.local/bin
ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
# add ~/.local/bin to PATH in ~/.zshrc if it is not there: export PATH="$HOME/.local/bin:$PATH"
contextindex info
```

Plus de détails, notamment pour les applications démarrées depuis le Dock et pour *command not found* : [Installer la CLI](../cli/install.md#macos).

## 4. Démarrer à l'ouverture de session (launchd) {#4-start-at-login-launchd}

ContextIndex n'a ni élément dans la barre des menus ni élément d'ouverture de session propre. Un agent launchd le démarre à l'ouverture de votre session et le redémarre s'il s'arrête.
(L'exemple fourni dans l'archive, `contrib/launchd/local.contextindex.plist`, est un daemon à l'échelle du système, décrit dans
[Exécution en tant que service](../administration/running-as-a-service.md#macos-launchd).) Pour le dossier utilisé sur cette page, créez
l'agent comme suit :

```xml title="~/Library/LaunchAgents/org.contextindex.web.plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>org.contextindex.web</string>
  <key>ProgramArguments</key>
  <array>
    <string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web/ContextIndex.Web</string>
  </array>
  <key>WorkingDirectory</key><string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web</string>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><dict><key>SuccessfulExit</key><false/></dict>
  <key>StandardOutPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
  <key>StandardErrorPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
</dict>
</plist>
```

Remplacez `YOU` et `VERSION`, puis :

```bash
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/org.contextindex.web.plist
launchctl kickstart -k gui/$(id -u)/org.contextindex.web     # restart
launchctl bootout gui/$(id -u)/org.contextindex.web          # stop and unload
tail -f ~/Library/Logs/ContextIndex.log                       # the log
```

L'agent s'exécute sous votre identité : il utilise donc votre répertoire de données et peut lire vos dépôts. launchd l'arrête avec `SIGTERM`, et l'hôte
s'arrête proprement (les exécutions d'indexation en cours se terminent avec le statut *Interrompue*) ; ajoutez `<key>ExitTimeOut</key><integer>45</integer>` pour lui accorder les
30 secondes complètes. Pour démarrer ContextIndex avec l'ordinateur, sans ouverture de session et sous un utilisateur système distinct,
installez-le plutôt comme daemon launchd : `sudo contextindex service install` ([Exécution en tant que service](../administration/running-as-a-service.md#macos-launchd)).

launchd démarre les programmes avec un `PATH` minimal. Si Git a été installé avec Homebrew, ajoutez une entrée `EnvironmentVariables` avec
`PATH` = `/opt/homebrew/bin:/usr/bin:/bin` au fichier plist, sinon l'indexation traitera les dossiers comme de simples dossiers sans tenir compte de Git. Les clés de configuration se placent
dans le même dictionnaire `EnvironmentVariables`, par exemple `ContextIndex__DataDirectory`.

## Dossiers et autorisations {#folders-and-permissions}

| Chemin | Contenu |
|---|---|
| `~/Applications/ContextIndex/contextindex-<version>-osx-arm64/` | Le programme |
| `~/Library/Application Support/ContextIndex/` | Le [répertoire de données](../administration/data-directory) |

macOS protège certains dossiers (Bureau, Documents, Téléchargements, iCloud Drive, volumes externes). Lorsque ContextIndex y indexe des sources,
macOS peut demander au terminal (ou, pour un agent launchd, à ContextIndex) une autorisation d'accès lors de la première utilisation ; sans cet accès, le dossier ne peut pas être lu
et l'exécution d'indexation le signale. Les dépôts situés dans un autre dossier, tel que `~/src`, ne sont pas concernés.

Sous macOS, le trousseau de clés du répertoire de données est stocké sans chiffrement, sauf si un certificat est configuré
(`ContextIndex__DataProtection__CertificatePath`) ; ContextIndex limite l'accès au répertoire de données à votre utilisateur (`0700`).

## Dépannage {#troubleshooting}

| Symptôme | Cause | Solution |
|---|---|---|
| *cannot be opened because the developer cannot be verified*, ou *library load disallowed by system policy* | Attribut de quarantaine | `xattr -dr com.apple.quarantine <folder>` ([ci-dessus](#gatekeeper-and-quarantine)) |
| *address already in use* | Le port 5184 est occupé. | Arrêtez l'autre processus ou démarrez avec `--urls http://127.0.0.1:5185`. |
| Un dossier dans Documents ou Bureau n'est pas indexé | Protection de la confidentialité de macOS | Autorisez l'accès dans Réglages Système → Confidentialité et sécurité → Fichiers et dossiers (ou Accès complet au disque), ou déplacez les sources. |
| Le chat IA local est plus lent que sur un PC avec un GPU | Pas d'accélération GPU sous macOS | Ce comportement est attendu ; choisissez un modèle plus petit. |

Pour en savoir plus : [Dépannage](../troubleshooting/).

## Pages connexes {#related-pages}

- [Démarrage rapide](../getting-started/quick-start)
- [Mise à niveau](./upgrading), [Sauvegarde et restauration](./backup-and-restore), [Désinstallation](./uninstall)
