---
title: "Paquets de l'agent client pour macOS et Linux"
description: "Installez l'agent client avec le paquet macOS ou les paquets Debian et RPM, exécutez-le en arrière-plan pour chaque utilisateur et déployez-le avec un MDM (Jamf Pro, Intune) ou un outil de gestion de parc (Ansible)."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Outre les archives décrites dans [Agent client](./client-agent), chaque version contient des paquets d'installation de l'agent client pour
macOS et Linux. Ils installent l'agent pour tous les utilisateurs de l'ordinateur, le démarrent en arrière-plan dans la session de chaque
utilisateur et lisent une **configuration machine** que le service informatique définit une seule fois pour tous les utilisateurs. Chaque
utilisateur connecte néanmoins lui-même l'ordinateur à son propre compte ; rien de ce qu'installe un paquet ne peut lire les dossiers d'un
autre utilisateur.

| Plateforme | Paquet | Installe |
|---|---|---|
| macOS (Apple Silicon ; Intel : `osx-x64`) | `contextindex-agent-<version>-osx-arm64.pkg`, `…-osx-x64.pkg` | `/usr/local/contextindex-agent/`, la commande `/usr/local/bin/contextindex-agent`, le LaunchAgent `/Library/LaunchAgents/local.contextindex.agent.plist` |
| Debian, Ubuntu (x64, ARM64) | `contextindex-agent-<version>-linux-x64.deb`, `…-linux-arm64.deb` | `/usr/bin/contextindex-agent`, l'unité utilisateur systemd `contextindex-agent.service`, `/etc/contextindex-agent/agent.json` |
| Fedora, RHEL, AlmaLinux, Rocky Linux (x64, ARM64) | `contextindex-agent-<version>-linux-x64.rpm`, `…-linux-arm64.rpm` | la même chose que le paquet Debian |

Vérifiez d'abord le téléchargement à l'aide du fichier `SHA256SUMS.txt` de la version ([Vérifier un téléchargement](./verify-download)).
L'installation des paquets nécessite des droits d'administrateur ; l'agent lui-même s'exécute toujours en tant qu'utilisateur connecté,
jamais en tant que root.

## macOS {#macos}

Sur un Mac Intel, prenez `contextindex-agent-<version>-osx-x64.pkg` ; tout le reste est identique.

```bash
sudo installer -pkg contextindex-agent-<version>-osx-arm64.pkg -target /
contextindex-agent --version
```

Le paquet n'est pas signé avec un Developer ID d'Apple et l'exécutable porte une signature ad hoc. `sudo installer`, un MDM et les
téléchargements avec `curl` l'installent sans poser de question. Un paquet téléchargé avec un navigateur et ouvert dans le Finder est bloqué
par Gatekeeper la première fois : ouvrez-le avec clic droit > **Ouvrir**, ou retirez d'abord la marque de quarantaine avec
`xattr -d com.apple.quarantine contextindex-agent-<version>-osx-arm64.pkg` ([macOS Gatekeeper](./verify-download#macos-gatekeeper)).

Après l'installation, l'agent s'exécute dans la session de chaque utilisateur (il démarre à l'ouverture de session, et immédiatement pour
les utilisateurs connectés pendant l'installation). Tant qu'un utilisateur n'a pas connecté l'ordinateur, il attend l'inscription. Chaque
utilisateur exécute ensuite une seule fois :

```bash
contextindex-agent enroll https://contextindex.example.org     # demande le code d'inscription affiché dans le tableau de bord
contextindex-agent add ~/src/my-app
```

**Fichier de paramètres à côté du paquet.** Lorsqu'un fichier nommé `contextindex-agent.json` se trouve dans le même dossier que le paquet,
l'installation reprend ses paramètres dans la configuration machine. Il utilise le format de `agent.json` (voir
[Paramètres](#settings)) ; un `enrollmentCode` facultatif connecte l'ordinateur pour l'utilisateur connecté à l'écran pendant
l'installation et n'est jamais écrit dans un fichier. Un code ne fonctionne qu'une seule fois et uniquement pour le compte pour lequel il a
été créé : utilisez-le donc pour un seul ordinateur, jamais dans un fichier que vous remettez à plusieurs personnes :

```json
{ "server": "https://contextindex.example.org", "enrollmentCode": "XXXX-XXXX-XXXX" }
```

**Désinstallation.** Exécutez d'abord `contextindex-agent logout` pour chaque utilisateur si l'appareil doit aussi disparaître du serveur
(ou révoquez-le plus tard dans le tableau de bord), puis :

```bash
sudo /usr/local/contextindex-agent/uninstall.sh                                  # conserve la configuration machine
sudo /usr/local/contextindex-agent/uninstall.sh --remove-machine-configuration   # la supprime aussi
```

Le script de désinstallation ne supprime jamais les données d'un utilisateur : l'inscription, l'état et les journaux restent dans le dossier
personnel de chacun (les chemins figurent dans [Agent client](./client-agent#settings)).

## Debian et Ubuntu {#debian}

```bash
sudo apt install ./contextindex-agent-<version>-linux-x64.deb
contextindex-agent --version
```

## Fedora, RHEL et distributions compatibles {#rpm}

```bash
sudo dnf install ./contextindex-agent-<version>-linux-x64.rpm
contextindex-agent --version
```

### Ce que font les paquets Linux {#linux-background}

- L'unité utilisateur systemd `contextindex-agent.service` (dans `/usr/lib/systemd/user`) est **activée pour tous les utilisateurs** lors
  de la première installation (`systemctl --global enable`). Elle démarre à la prochaine ouverture de session de chaque utilisateur, et
  immédiatement pour les utilisateurs connectés pendant l'installation. Elle s'exécute avec les droits de l'utilisateur et écrit son journal
  dans le journal de systemd et dans `~/.local/state/contextindex-agent/logs`.
- Pour empêcher l'agent de démarrer pour tout le monde, exécutez `sudo systemctl --global disable contextindex-agent.service` ; les mises à
  jour respectent ce choix. Un utilisateur le désactive pour lui seul avec `systemctl --user disable --now contextindex-agent.service`.
- L'agent ne continue à synchroniser pendant qu'un utilisateur est déconnecté qu'avec le « lingering » (`sudo loginctl enable-linger <user>`).
- `/etc/contextindex-agent/agent.json` est un fichier de configuration du paquet : les mises à jour n'écrasent jamais vos modifications.
- Les mises à jour redémarrent les agents en cours d'exécution sur le nouvel exécutable. La suppression du paquet (`apt remove`,
  `dnf remove`) les arrête et supprime l'exécutable et l'unité ; `apt purge` supprime aussi `/etc/contextindex-agent`. Aucune étape du
  paquet ne touche aux données d'un utilisateur.

## L'icône sous Linux et macOS {#tray-icon}

Les paquets ajoutent l'entrée de démarrage automatique XDG `/etc/xdg/autostart/contextindex-agent-tray.desktop` :
l'[icône](./client-agent#tray-icon) apparaît à la prochaine ouverture de session sur le bureau ; `autostart install` écrit la même entrée
pour l'exécutable installé. Un utilisateur la désactive avec un fichier du même nom dans `~/.config/autostart/` contenant
`Hidden=true`. L'icône nécessite GTK 3 et `libayatana-appindicator3` (ou `libappindicator3`) ; GNOME ne l'affiche qu'avec une
extension AppIndicator. Sans eux, et sur les serveurs, l'agent fonctionne comme avant et `contextindex-agent tray` explique pourquoi
il n'y a pas d'icône. Sous macOS, le démarrage en arrière-plan de l'agent affiche l'icône dans la barre des menus.

## Paramètres pour tous les utilisateurs {#settings}

La configuration machine contient les paramètres que le service informatique fixe pour tous les utilisateurs ; son format est celui de
`agent.json` :

```json
{
  "server": "https://contextindex.example.org",
  "proxy": "http://proxy.example.org:8080",
  "tls": { "extraRootCertificate": "/etc/ssl/certs/company-root-ca.pem" },
  "extraExcludePatterns": ["*.log", "tmp/"],
  "locked": true
}
```

| Paramètre | Signification |
|---|---|
| `server` | L'adresse du serveur qu'utilise `enroll` lorsque l'utilisateur n'en indique aucune. |
| `deviceName` | Le nom d'appareil affiché dans le tableau de bord (par défaut : le nom de l'ordinateur). |
| `proxy` | Un proxy explicite à la place du proxy du système. |
| `tls.extraRootCertificate` | Un certificat racine approuvé en plus de ceux du système (un proxy qui inspecte TLS, une autorité de certification privée). |
| `extraExcludePatterns` | Des motifs exclus en plus des règles du serveur (l'agent peut seulement être plus strict que le serveur). |
| `debounceSeconds`, `rescanMinutes`, `heartbeatMinutes` | Cadence de la synchronisation en arrière-plan. |
| `locked` | `true` : ces paramètres l'emportent sur les paramètres propres aux utilisateurs, sur l'environnement et sur les options de ligne de commande. |

Le fichier se trouve à l'emplacement `/Library/Application Support/ContextIndex Agent/agent.json` sous macOS et
`/etc/contextindex-agent/agent.json` sous Linux. Tous les utilisateurs peuvent le lire ; il ne doit donc contenir aucun secret (ni code
d'inscription, ni mot de passe de proxy). Écrivez-le avec votre outil de déploiement, ou avec
`sudo contextindex-agent configure --scope machine --server https://contextindex.example.org`. `contextindex-agent configure` indique à
chaque utilisateur quelle valeur l'emporte et d'où elle provient.

## Déployer avec un MDM (macOS) {#mdm}

1. **Paquet.** Téléversez `contextindex-agent-<version>-osx-arm64.pkg` dans votre MDM en tant que paquet d'installation : dans Jamf Pro
   comme paquet d'une policy, dans Microsoft Intune comme app macOS (PKG), dans Kandji ou Mosyle comme app personnalisée. Les installations
   par MDM ne sont pas bloquées par Gatekeeper.
2. **Paramètres.** Déployez un profil de configuration pour le domaine de préférences `com.contextindex.agent`. Le dépôt contient un
   exemple :
   [`contrib/mdm/com.contextindex.agent.mobileconfig`](https://github.com/context-index/ContextIndex/blob/main/contrib/mdm/com.contextindex.agent.mobileconfig)
   (indiquez l'adresse de votre serveur et de nouvelles valeurs `PayloadUUID` générées avec `uuidgen`). Dans Jamf Pro, vous pouvez à la
   place téléverser uniquement les paramètres sous **Application & Custom Settings**, dans Intune sous forme de **Preference file** pour le
   domaine `com.contextindex.agent`. Les clés sont celles du tableau ci-dessus. Les paramètres issus d'un profil sont imposés : ils
   l'emportent sur toute autre source, comme une configuration machine verrouillée.
3. **Inscription.** Chaque utilisateur connecte l'ordinateur une seule fois avec `contextindex-agent enroll` et un code du tableau de bord
   (<span class="ci-ui" data-key="NavClientAgent">Agent client</span>) ; l'adresse du serveur provient du profil. Un code d'inscription
   appartient à un seul utilisateur et ne fonctionne qu'une seule fois : ne le placez donc jamais dans un profil ni dans un fichier de
   paramètres partagé.

**Autorisations de confidentialité.** Les dossiers situés dans Bureau, Documents et Téléchargements sont protégés par macOS : l'agent peut
avoir besoin de l'autorisation de l'utilisateur ; comme il porte une signature ad hoc, un profil de confidentialité (PPPC) ne peut pas
l'autoriser à l'avance, et macOS peut redemander l'autorisation après une mise à jour. Recommandez de conserver les dossiers synchronisés
ailleurs, par exemple dans `~/src` ou `~/Projects`.

## Déployer avec un outil de gestion de parc (Linux) {#fleet}

Installez le paquet depuis votre propre dépôt ou partage de fichiers, écrivez la configuration machine et laissez l'inscription à chaque
utilisateur. Un exemple Ansible :

```yaml
- name: Agent client ContextIndex
  hosts: workstations
  become: true
  tasks:
    - name: Paquet (Debian et Ubuntu ; utilisez ansible.builtin.dnf pour le RPM)
      ansible.builtin.apt:
        deb: "https://files.example.org/contextindex/contextindex-agent-{{ version }}-linux-x64.deb"
    - name: Configuration machine pour tous les utilisateurs
      ansible.builtin.copy:
        dest: /etc/contextindex-agent/agent.json
        mode: "0644"
        content: |
          { "server": "https://contextindex.example.org", "locked": true }
```

Puppet, Salt ou Chef procèdent de la même manière : la ressource du paquet, puis le fichier `/etc/contextindex-agent/agent.json`. Dans les
images construites sans systemd en cours d'exécution, l'unité est également activée ; elle démarre à la première ouverture de session.

## Dépannage {#troubleshooting}

| Symptôme | Que faire |
|---|---|
| macOS : *« contextindex-agent-….pkg » ne peut pas être ouvert* | Ouvrez le paquet avec clic droit > **Ouvrir**, ou retirez la marque de quarantaine avec `xattr` (voir [macOS](#macos)). |
| macOS : le fichier de paramètres n'a pas été pris en compte | Il doit s'appeler exactement `contextindex-agent.json` et se trouver à côté du paquet. Le journal du programme d'installation en indique la raison : `grep contextindex-agent /var/log/install.log`. |
| L'agent ne s'exécute pas en arrière-plan | macOS : `launchctl print gui/$(id -u)/local.contextindex.agent`. Linux : `systemctl --user status contextindex-agent.service` et `systemctl --global is-enabled contextindex-agent.service`. |
| Un paramètre n'a aucun effet | `contextindex-agent configure` affiche chaque valeur avec sa provenance : une configuration machine verrouillée ou un profil MDM l'emporte sur les paramètres propres de l'utilisateur. |
| L'appareil est toujours listé après la désinstallation | La suppression du paquet conserve l'inscription sur le serveur. Révoquez l'appareil dans le tableau de bord, ou exécutez `contextindex-agent logout` avant la désinstallation. |
