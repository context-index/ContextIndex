---
title: "Agent client"
description: "Installez l'agent client sous Windows, macOS ou Linux, connectez-le avec un code d'inscription à usage unique, ajoutez des dossiers, maintenez-les synchronisés et résolvez les problèmes courants."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

L'**agent client** (`contextindex-agent`) s'exécute sur l'ordinateur d'un employé et synchronise les dossiers choisis dans des **projets
personnels** sur un serveur ContextIndex. Seul le propriétaire peut effectuer des recherches dans un projet personnel ; les administrateurs
voient des nombres et l'espace de stockage, jamais de noms, de chemins ni de contenu. Cette page installe l'agent, le connecte et ajoute des
dossiers. Ce qu'affiche le tableau de bord est décrit dans [Agent client](../user-guide/client-agent), chaque commande dans
[Référence de l'agent client](../cli/agent).

Avant de commencer :

- Le serveur fonctionne en mode **Central** et un administrateur a **activé l'agent client** et vous autorise à l'utiliser
  ([Agents client](../administration/client-agents)). Il est désactivé par défaut. Lorsqu'il est activé, <span class="ci-ui" data-key="NavClientAgent">Agent client</span> apparaît dans la
  barre latérale du tableau de bord (adresse `/account/agent`).
- Le serveur est accessible en **HTTPS** depuis votre ordinateur. Le HTTP en clair n'est accepté que pour un serveur situé sur le même
  ordinateur (adresse de bouclage), à des fins de test.

## Téléchargement {#download}

Chaque version de ContextIndex publiée sur [GitHub](https://github.com/context-index/ContextIndex/releases) contient une archive de l'agent
par plateforme. La page du tableau de bord renvoie vers les archives correspondant à la version de votre serveur et propose d'abord celle
habituellement utilisée pour votre système d'exploitation (`win-x64`, `osx-arm64`, `linux-x64`) ; sous Windows sur ARM ou sur un Mac Intel,
choisissez la vôtre dans la liste. L'agent dispose de toutes les fonctionnalités sur les six plateformes. Sur un Mac Intel, l'agent est la
seule partie de ContextIndex : le serveur s'exécute sur un autre ordinateur
([Configuration requise](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

| Plateforme | Archive |
|---|---|
| Windows (x64) | `contextindex-agent-<version>-win-x64.zip` |
| Windows sur ARM (ARM64) | `contextindex-agent-<version>-win-arm64.zip` |
| macOS (Apple Silicon) | `contextindex-agent-<version>-osx-arm64.tar.gz` |
| macOS (Intel) | `contextindex-agent-<version>-osx-x64.tar.gz` |
| Linux (x64) | `contextindex-agent-<version>-linux-x64.tar.gz` |
| Linux (ARM64) | `contextindex-agent-<version>-linux-arm64.tar.gz` |
| Installateur Windows (x64) | `contextindex-agent-<version>-win-x64.msi` |
| Installateur Windows (ARM64) | `contextindex-agent-<version>-win-arm64.msi` |

Pour macOS et Linux, il existe aussi des paquets d'installation (`.pkg`, `.deb`, `.rpm`) qui installent l'agent pour tous les utilisateurs
de l'ordinateur, l'exécutent en arrière-plan et reprennent une configuration machine fournie par le service informatique ou un MDM :
[Paquets de l'agent client pour macOS et Linux](./client-agent-macos-linux).

Chaque archive contient un exécutable autonome (`contextindex-agent`, sous Windows `contextindex-agent.exe` ; aucune installation de .NET
nécessaire), un court `README.md`, les fichiers de licence et `VERSION`. Le fichier `SHA256SUMS.txt` de la version indique la somme de
contrôle de chaque archive ; vérifiez-la avant d'exécuter l'agent ([Vérifier un téléchargement](./verify-download)) :

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing        # Linux ; macOS : shasum -a 256 -c SHA256SUMS.txt --ignore-missing
```

```powershell
Get-FileHash .\contextindex-agent-<version>-win-x64.zip -Algorithm SHA256   # comparez avec sa ligne dans SHA256SUMS.txt
```

### Depuis votre serveur {#download-from-server}

Lorsque votre administrateur a stocké l'agent sur le serveur, la page du tableau de bord propose ses programmes d'installation (`.msi`,
`.pkg`, `.deb`, `.rpm`) et ses archives depuis le serveur, avec le même `SHA256SUMS.txt`. À côté, **Fichier de paramètres pour le programme
d'installation** télécharge `contextindex-agent.json` avec l'adresse du serveur (et, si vous le demandez, un code d'inscription à usage
unique) ; placez-le à côté du programme d'installation avant de l'exécuter.

## Installation {#install}

L'agent s'exécute pour l'utilisateur du système d'exploitation connecté ; il ne nécessite aucun droit d'administrateur.

**Windows, avec l'installateur** : exécutez `contextindex-agent-<version>-win-x64.msi` (ARM64: `contextindex-agent-<version>-win-arm64.msi`). Il installe l'agent pour vous (sans droits
d'administrateur) dans `%LOCALAPPDATA%\Programs\ContextIndex Agent`, l'ajoute à votre `PATH` et le démarre en arrière-plan à chaque
ouverture de session ([Exécution en arrière-plan](#background)). Le paquet n'est pas signé : si SmartScreen demande une confirmation,
vérifiez la somme de contrôle, puis choisissez **Informations complémentaires → Exécuter quand même**. Administrateurs qui l'installent sur
de nombreux ordinateurs : [Déployer l'agent client](./client-agent-rollout).

**Windows, depuis l'archive** (PowerShell) :

```powershell
Unblock-File .\contextindex-agent-<version>-win-x64.zip
Expand-Archive .\contextindex-agent-<version>-win-x64.zip "$env:LOCALAPPDATA\Programs"
$dir = "$env:LOCALAPPDATA\Programs\contextindex-agent-<version>-win-x64"
[Environment]::SetEnvironmentVariable("Path", [Environment]::GetEnvironmentVariable("Path", "User") + ";$dir", "User")
```

Ouvrez ensuite un nouveau terminal. `Unblock-File` retire la marque « téléchargé depuis Internet », de sorte que
[SmartScreen](./verify-download#windows-smartscreen) ne demande pas de confirmation au premier démarrage.

**macOS** (sur un Mac Intel, `osx-x64` au lieu de `osx-arm64`) :

```bash
tar -xzf contextindex-agent-<version>-osx-arm64.tar.gz
mkdir -p ~/.local/bin && cp contextindex-agent-<version>-osx-arm64/contextindex-agent ~/.local/bin/
xattr -d com.apple.quarantine ~/.local/bin/contextindex-agent 2>/dev/null || true
```

L'exécutable porte une signature ad hoc mais n'est pas notarisé ; la commande `xattr` retire la marque de quarantaine qu'un téléchargement
par navigateur ajoute ([macOS Gatekeeper](./verify-download#macos-gatekeeper)). Ajoutez `~/.local/bin` à votre `PATH` s'il n'y figure pas
encore.

**Linux** :

```bash
tar -xzf contextindex-agent-<version>-linux-x64.tar.gz
install -D -m 0755 contextindex-agent-<version>-linux-x64/contextindex-agent ~/.local/bin/contextindex-agent
```

Vérifiez l'installation avec `contextindex-agent --version`.

### En tant qu'outil .NET {#net-tool}

Sur les machines où le SDK .NET 11 est installé (postes de développement), l'agent peut aussi être installé en tant qu'outil .NET, comme la
[CLI](../cli/index.md#net-tool). Chaque version contient `ContextIndex.Agent.<version>.nupkg` (le paquet dont vous indiquez le nom) et un paquet
par plateforme, `ContextIndex.Agent.<rid>.<version>.nupkg` pour `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64` et `osx-arm64`.
Téléchargez le premier et celui de votre plateforme dans un même dossier, vérifiez-les à l'aide de `SHA256SUMS.txt`, puis :

```bash
dotnet tool install -g ContextIndex.Agent --source ./downloads --version <version>
contextindex-agent --version
```

Il s'agit du même programme que celui des archives, mais il dépend du framework : il s'exécute avec le runtime .NET 11 du SDK, et
`dotnet tool update -g ContextIndex.Agent --source ./downloads --version <newer version>` le met à jour. L'inscription, les dossiers et les
paramètres sont les mêmes qu'avec l'archive.

## Connecter l'ordinateur {#enroll}

1. Dans le tableau de bord, ouvrez <span class="ci-ui" data-key="NavClientAgent">Agent client</span> et sélectionnez <span class="ci-ui" data-key="AgentCreateCode">Créer un code d'inscription</span>. Le code n'est affiché
   qu'une seule fois, ne fonctionne qu'une seule fois et expire au bout de quelques minutes (15 par défaut).
2. Exécutez la commande affichée par la page, avec l'adresse de votre serveur :

   ```bash
   contextindex-agent enroll https://contextindex.example.org --code XXXX-XXXX-XXXX
   ```

   `--name` définit le nom d'appareil affiché dans le tableau de bord (par défaut : le nom de l'ordinateur). Sans `--code`, l'agent demande
   le code, afin qu'il ne se retrouve pas dans l'historique du shell.

L'agent enregistre son **jeton d'appareil** dans le magasin protégé de votre utilisateur du système d'exploitation (DPAPI sous Windows, un
fichier que vous seul pouvez lire sous macOS et Linux) et n'enregistre jamais le code. Vous recevez une notification dans le tableau de bord
lorsqu'un appareil est connecté à votre compte ; vos appareils sont listés sous <span class="ci-ui" data-key="AgentDevicesTitle">Mes appareils</span>, où vous pouvez les renommer ou les révoquer.

### Connecter dans le navigateur {#enroll-browser}

Sans code, l'agent se connecte par l'intermédiaire de votre navigateur :

```bash
contextindex-agent enroll https://contextindex.example.org
```

Il affiche un code court et ouvre la page **Approuver un ordinateur** du tableau de bord ; connectez-vous, vérifiez le code et approuvez.
L'agent reçoit alors son jeton d'appareil et poursuit. `--browser` demande explicitement ce mode (par exemple dans un script dont l'entrée
est redirigée), `--no-open` affiche seulement l'adresse et le code (pour un shell distant).

## Ajouter des dossiers {#add-folders}

```bash
contextindex-agent add ~/src/my-app                      # un nouveau projet personnel nommé d'après le dossier
contextindex-agent add ~/notes --project "Team notes"    # un nouveau projet personnel portant ce nom
contextindex-agent add ~/src/api --project u-abcd2345ef  # un autre dossier de l'un de vos projets personnels
```

Seuls le nom du dossier, un identifiant aléatoire et le dépôt distant Git sans identifiants sont envoyés au serveur, jamais le chemin local.
Le serveur décide quels fichiers sont indexés (`.gitignore`, ses exclusions, ses extensions et sa limite de taille) et transmet ces règles à
l'agent ; les fichiers que le serveur n'indexerait pas ne sont donc jamais téléversés.

## Synchronisation {#sync}

```bash
contextindex-agent sync     # téléverse une fois les modifications de chaque dossier, puis quitte
contextindex-agent run      # reste actif : surveille les dossiers, synchronise quelques secondes après la fin des modifications, arrêt avec Ctrl+C
```

La première synchronisation téléverse chaque fichier sélectionné ; les synchronisations suivantes n'envoient que ce qui a été modifié,
renommé ou supprimé. Un contenu que le serveur possède déjà n'est jamais téléversé deux fois, et un téléversement interrompu reprend là où il
s'est arrêté. Après une synchronisation, le serveur indexe le dossier dans sa propre file réservée aux projets personnels (par défaut environ
une minute après la dernière synchronisation) ; vous le trouvez ensuite dans la recherche, le chat IA et via MCP.

**Synchronisation consciente de Git.** Lorsqu'un dossier est une copie de travail Git d'un dépôt qui est aussi un projet de l'entreprise
sur le serveur (indexé à partir de la copie de ce dépôt détenue par le serveur) et que vous pouvez lire ce projet, l'agent indique les
commits sur lesquels repose votre copie de travail, et le serveur prend dans sa propre copie chaque fichier que vous n'avez pas modifié
au lieu de le demander. Seul ce qui diffère (vos modifications, les nouveaux fichiers) est téléversé, ce qui épargne l'essentiel du
premier téléversement d'un grand dépôt. Pour cela, seuls les identifiants des commits quittent votre ordinateur. Rien n'est pris dans un
projet que vous ne pouvez pas lire, ni pour un fichier que ce projet n'indexe pas.

`contextindex-agent status` affiche le serveur, votre compte, l'appareil, chaque dossier avec ses modifications en attente, ses fichiers
ignorés et l'état de son index, ainsi que votre stockage. `contextindex-agent pause` et `resume` suspendent et reprennent la synchronisation
d'un dossier.

**Sans connexion** (pas de réseau, VPN non connecté, serveur arrêté ou occupé), `run` continue de surveiller vos dossiers : il enregistre
sur votre ordinateur les fichiers modifiés (chemins et empreintes uniquement, jamais le contenu), et `status` les affiche comme
modifications en file d'attente, avec l'heure depuis laquelle le serveur ne répond plus. Un dossier dans cet état est *en attente*, pas en
erreur. Lorsque le réseau change (par exemple quand le VPN se connecte), l'agent réessaie aussitôt ; sinon, il réessaie après des pauses
de plus en plus longues, jusqu'à 15 minutes. Avant de téléverser à nouveau quoi que ce soit, il récupère les règles actuelles du serveur,
de sorte que les exclusions ou une analyse des secrets plus stricte définies entre-temps s'appliquent aussi aux modifications en attente.

Ce que l'agent ne téléverse jamais et signale à la place :

- **Les fichiers qui semblent contenir des secrets** (clés, jetons, mots de passe dans des fichiers de configuration). Déplacez le secret hors
  du dossier ou excluez le fichier ; rien de son contenu ne quitte l'ordinateur.
- **Les espaces réservés du cloud** (sous Windows, les fichiers OneDrive et Dropbox disponibles uniquement en ligne), afin qu'une
  synchronisation ne les télécharge pas.
- **Les fichiers verrouillés** (ouverts en exclusivité dans un autre programme) ; ils sont pris en compte lors de la synchronisation
  suivante.
- **Les fichiers dépassant la limite de taille** et les fichiers dont le nom ne peut pas être enregistré par le serveur (par exemple deux noms
  qui ne diffèrent que par leur normalisation Unicode).

## Exécution en arrière-plan {#background}

`run` ne fonctionne que tant que son terminal reste ouvert. Pour synchroniser sans terminal, laissez l'agent démarrer en arrière-plan à
chaque ouverture de session de votre utilisateur du système d'exploitation :

```bash
contextindex-agent autostart install --start   # enregistre le démarrage en arrière-plan et démarre l'agent maintenant
contextindex-agent autostart status            # installé ? en cours d'exécution ? quel exécutable ?
contextindex-agent autostart uninstall         # arrête l'agent et supprime le démarrage en arrière-plan
```

| | Démarrage en arrière-plan |
|---|---|
| Windows | une tâche planifiée `ContextIndex Agent (<your user SID>)` à l'ouverture de session, sans fenêtre (l'installateur Windows l'enregistre) |
| macOS | un LaunchAgent `~/Library/LaunchAgents/local.contextindex.agent.plist` |
| Linux | une unité utilisateur systemd `~/.config/systemd/user/contextindex-agent.service` |

L'agent en arrière-plan exécute `contextindex-agent run --background` : il n'écrit que dans son journal, s'exécute avec une priorité
basse et ne s'arrête jamais de lui-même. Tant que l'ordinateur n'est pas inscrit, il attend l'inscription ; si le serveur a refusé
l'appareil, il attend une nouvelle inscription. Un seul agent s'exécute par utilisateur du système d'exploitation : un `run` lancé dans un
terminal s'arrête donc immédiatement tant que l'agent en arrière-plan s'exécute. Installez le démarrage en arrière-plan depuis
l'emplacement définitif de l'exécutable : c'est ce fichier qu'il démarre. Sous Linux, l'unité utilisateur s'exécute tant que vous êtes
connecté ; `loginctl enable-linger` la maintient active sans session.

Les administrateurs peuvent le configurer pour tous les utilisateurs de l'ordinateur avec `--all-users` (invite avec élévation de
privilèges ou `sudo`) : une tâche planifiée pour le groupe Utilisateurs, un LaunchAgent dans `/Library/LaunchAgents`, une unité dans
`/etc/systemd/user`. L'agent démarre à la prochaine ouverture de session de chaque utilisateur, sous l'identité de cet utilisateur.

## Icône dans la zone de notification {#tray-icon}

Sur un bureau, l'agent en arrière-plan affiche une icône dans la zone de notification de Windows, la barre des menus de macOS ou un
panneau Linux. Son menu indique le serveur, le compte, le nombre de dossiers synchronisés, les modifications en attente et la dernière
synchronisation, et propose **Connecter cet ordinateur…** (l'[approbation dans le navigateur](#enroll-browser), quand une adresse de
serveur est configurée), **Suspendre la synchronisation**, **Reprendre la synchronisation**, **Ouvrir le tableau de bord** et **Masquer
cette icône** (jusqu'à la prochaine ouverture de session). Ses textes suivent la langue d'affichage de l'ordinateur.

```bash
contextindex-agent tray   # affiche l'icône maintenant
```

- `run --background` lance l'icône quand il y a un bureau. Les serveurs et les sessions SSH fonctionnent comme avant, sans icône.
- Pour la désactiver, définissez la variable d'environnement `CONTEXTINDEX_AGENT_TRAY` sur `0`.
- L'icône est un processus à part : elle lit et écrit l'état de l'agent comme les commandes, et une panne du bureau n'arrête jamais la
  synchronisation.

## Configurer vos outils d'IA {#ai-tools}

L'agent peut ajouter le serveur MCP ContextIndex de votre entreprise aux outils d'IA de votre ordinateur, pour qu'ils puissent
rechercher dans les connaissances du serveur avec votre compte. Il ne modifie rien tant que vous n'exécutez pas `tools setup` :

```bash
contextindex-agent tools list                    # les outils trouvés, et s'ils ont l'entrée
contextindex-agent tools setup all --dry-run     # affiche les fichiers qui changeraient, n'écrit rien
contextindex-agent tools setup all               # chaque outil trouvé ; ou un seul : claude, vscode, cursor
contextindex-agent tools remove all              # supprime de nouveau l'entrée
```

| Outil | Fichier |
|---|---|
| Claude Code | `~/.claude.json` (si `CLAUDE_CONFIG_DIR` est définie : `.claude.json` dans ce dossier) |
| VS Code (profil par défaut) | Windows `%APPDATA%\Code\User\mcp.json`, macOS `~/Library/Application Support/Code/User/mcp.json`, Linux `~/.config/Code/User/mcp.json` |
| Cursor | `~/.cursor/mcp.json` |

Seule l'entrée nommée `contextindex` est ajoutée, modifiée ou supprimée ; les autres serveurs et réglages restent, et le fichier
précédent est conservé à côté sous le nom `<file>.contextindex-backup-<time>`. Un fichier qui n'est pas du JSON pur (commentaires
compris) n'est pas modifié ; ajoutez alors le serveur à la main ([Connecter un agent de programmation](../mcp/connect-a-client)). Un serveur nommé
`contextindex` qui pointe ailleurs est laissé tel quel, sauf si vous ajoutez `--replace`.

Les outils ne reçoivent pas le jeton d'appareil de l'agent, qui sert uniquement à synchroniser. Ils se connectent eux-mêmes. Sans
`--auth`, l'agent interroge le serveur : OAuth lorsque les applications peuvent s'enregistrer elles-mêmes (ou avec `--client-id`),
sinon une clé d'API.

- **OAuth** (`--auth oauth`) : l'entrée ne contient que l'adresse. L'outil ouvre le navigateur à sa première connexion (dans Claude
  Code : `/mcp`) et vous autorisez l'accès en lecture. Le serveur doit laisser les applications s'enregistrer elles-mêmes
  (`ContextIndex:RemoteMcp:AllowDynamicClientRegistration`), ou un administrateur enregistre un client et vous indiquez son identifiant avec `--client-id`.
- **Clé d'API** (`--auth api-key`) : aucune clé n'est écrite dans le fichier. Créez une clé avec l'accès <span class="ci-ui" data-key="ApiKeyAccessRead">Lecture seule</span> sous
  <span class="ci-ui" data-key="NavDevelopers">Développeurs</span> → <span class="ci-ui" data-key="NavApiAccess">Accès API</span>. VS Code la demande une fois et la garde dans son stockage de secrets. Claude Code et
  Cursor la lisent dans la variable d'environnement `CONTEXTINDEX_API_KEY` de votre utilisateur : définissez-la et redémarrez l'outil.

Les administrateurs qui enregistrent un seul client pour les trois outils sous [<span class="ci-ui" data-key="OAuthClients">Clients OAuth</span>](../administration/oauth-clients)
saisissent ces URI de redirection : `http://localhost/callback`, `http://127.0.0.1/`, `https://vscode.dev/redirect`
et `http://localhost:8787/callback`.

`logout` ne touche pas à ces fichiers ; utilisez `tools remove`.

## Retirer un dossier ou l'ordinateur {#remove}

```bash
contextindex-agent remove ~/src/my-app                        # arrête la synchronisation ; la copie du serveur est conservée et reste accessible par la recherche
contextindex-agent remove ~/src/my-app --delete-server-copy   # supprime aussi la copie du serveur et son projet personnel
contextindex-agent logout                                     # révoque cet appareil et supprime le jeton et l'état local
```

`logout` arrête d'abord un agent en cours d'exécution ; le démarrage en arrière-plan reste en place et attend une nouvelle inscription.

Révoquer l'appareil dans le tableau de bord a le même effet que `logout` sur le serveur : l'agent s'arrête dès sa requête suivante.

## Paramètres, proxys et certificats {#settings}

`contextindex-agent configure` affiche les paramètres effectifs et la provenance de chacun. L'agent utilise le proxy du système (sous Windows
les paramètres WinHTTP et PAC, ailleurs `HTTPS_PROXY` et `NO_PROXY`) avec les identifiants de l'utilisateur connecté. Pour un proxy qui
inspecte TLS, ou un serveur dont le certificat provient d'une autorité de certification privée, ajoutez ce certificat racine :

```bash
contextindex-agent configure --proxy http://proxy.example.org:8080
contextindex-agent configure --extra-root-certificate /path/to/company-root-ca.pem
```

Les paramètres proviennent, du plus prioritaire au moins prioritaire : de la stratégie Windows de votre organisation (stratégie de groupe
ou Intune) et d'une configuration machine verrouillée, des options de ligne de commande, des variables d'environnement
`CONTEXTINDEX_AGENT_*`, de votre configuration utilisateur, de la configuration machine et des valeurs de l'installateur Windows.
Emplacement des fichiers :

| | Windows | macOS | Linux |
|---|---|---|---|
| Configuration machine | `%ProgramData%\ContextIndex Agent\agent.json` | `/Library/Application Support/ContextIndex Agent/agent.json` | `/etc/contextindex-agent/agent.json` |
| Configuration utilisateur | `%APPDATA%\ContextIndex Agent\agent.json` | `~/Library/Application Support/ContextIndex Agent/agent.json` | `~/.config/contextindex-agent/agent.json` |
| État et jeton d'appareil | `%LOCALAPPDATA%\ContextIndex Agent` | `~/Library/Application Support/ContextIndex Agent` | `~/.local/state/contextindex-agent` |
| Journaux | `%LOCALAPPDATA%\ContextIndex Agent\logs` | `~/Library/Logs/ContextIndex Agent` | `~/.local/state/contextindex-agent/logs` |

L'état contient les chemins, les tailles, les dates et les hachages des fichiers synchronisés, jamais leur contenu.

## Mise à jour et désinstallation {#update}

Pour mettre à jour, installez le paquet plus récent de l'installateur Windows, ou remplacez l'exécutable par celui d'une archive plus
récente (si l'agent en arrière-plan s'exécute, lancez `contextindex-agent autostart uninstall` avant et `autostart install --start`
après) ; l'inscription et les dossiers sont conservés. Lorsque le serveur exige un agent plus récent, l'agent l'indique et cesse de
synchroniser jusqu'à sa mise à jour.

Pour désinstaller le paquet de l'installateur Windows, supprimez **ContextIndex Agent** dans **Paramètres → Applications** : cela supprime
le démarrage en arrière-plan, déconnecte cet appareil et supprime le programme. Sinon, exécutez `contextindex-agent autostart uninstall`
et `contextindex-agent logout`, puis supprimez l'exécutable et les dossiers du tableau ci-dessus.

## Dépannage {#troubleshooting}

Chaque commande se termine par un code de sortie : `0` terminé, `1` terminé avec un résultat négatif (par exemple un dossier n'a pas pu être
entièrement synchronisé), `2` utilisation incorrecte ou refus, `3` le serveur était injoignable, `4` le serveur a refusé l'appareil.

| Message ou symptôme | Que faire |
|---|---|
| *L'agent ne se connecte qu'en HTTPS* | Utilisez l'adresse `https://` du serveur. Le HTTP en clair ne fonctionne que pour un serveur situé sur le même ordinateur. |
| *Le code d'inscription est invalide, expiré ou déjà utilisé* | Créez un nouveau code dans le tableau de bord ; un code ne fonctionne qu'une seule fois et uniquement pour votre compte. |
| *possède déjà 5 appareils connectés* | Révoquez un appareil que vous n'utilisez plus sous <span class="ci-ui" data-key="AgentDevicesTitle">Mes appareils</span>, puis inscrivez à nouveau l'ordinateur. |
| *L'agent client est désactivé* ou code de sortie `4` immédiatement | L'administrateur a désactivé l'agent client ou n'autorise pas votre compte. Adressez-vous à votre administrateur. |
| Code de sortie `4` plus tard, lors de `run` ou `sync` | L'appareil a été révoqué (dans le tableau de bord, par un administrateur ou parce qu'une copie du jeton a été détectée), ou votre compte a été désactivé. Inscrivez à nouveau l'ordinateur avec un nouveau code. |
| Code de sortie `3`, *injoignable* | Vérifiez l'adresse, le réseau et les paramètres du proxy (ci-dessus). `run` conserve vos modifications et réessaie de lui-même. |
| Erreurs TLS ou de certificat | Un proxy inspecte TLS ou le serveur utilise une autorité de certification privée : ajoutez son certificat racine avec `configure --extra-root-certificate`. |
| *quota dépassé* dans `status` | Votre stockage sur le serveur est plein. Retirez les dossiers dont vous n'avez plus besoin avec `--delete-server-copy`, ou demandez un quota plus important. |
| Un fichier est introuvable dans la recherche | Exécutez `contextindex-agent status` : la commande liste les fichiers ignorés avec la raison (secret, espace réservé, verrouillé, trop volumineux, exclu) et l'état de la dernière exécution d'indexation. |
| macOS : *Apple n'a pas pu vérifier « contextindex-agent »* | Retirez la marque de quarantaine (voir [Installation](#install)). Les dossiers situés dans Documents, Bureau ou Téléchargements peuvent nécessiter votre autorisation pour le terminal dans **Réglages Système → Confidentialité et sécurité**. |
| *L'agent s'exécute déjà pour cet utilisateur du système* | L'agent en arrière-plan (ou un `run` dans un autre terminal) s'exécute ; `contextindex-agent autostart status` l'affiche. Arrêtez-le avec `autostart uninstall` avant d'exécuter `run` dans un terminal. |
| L'agent en arrière-plan ne synchronise pas | `contextindex-agent autostart status` indique s'il est installé et s'il s'exécute ; son journal (ci-dessous) indique pourquoi il attend (non inscrit, appareil refusé, serveur injoignable). |
| Linux : `autostart install` échoue avec *Failed to connect to bus* | Il n'y a pas de session utilisateur systemd (par exemple via SSH sans session de connexion) : ouvrez une session sur le bureau, ou exécutez `loginctl enable-linger` et réessayez. |
| Linux : `run` ne détecte les modifications que toutes les quelques minutes | La limite de surveillance des fichiers est atteinte (`fs.inotify.max_user_watches`) et l'agent se rabat sur des analyses complètes ; augmentez la limite ou exécutez `sync` après les modifications. |

L'agent écrit un fichier journal par jour (`agent-YYYYMMDD.log`, conservé 7 jours, dossier indiqué dans le tableau ci-dessus). Il ne contient
jamais de contenu de fichier ni le jeton d'appareil.
