---
title: "Installation sous Linux"
description: "Installez ContextIndex à partir de l'archive de version sous Linux x64 ou ARM64 : paquets, téléchargement et vérification, service systemd avec son propre utilisateur, proxy inverse, pilotes GPU et répertoire de données."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Cette page explique comment installer l'archive de version sous **Linux x64 ou ARM64** : d'abord pour votre usage personnel, puis en tant que **service systemd** sur un serveur.
Les commandes utilisent les noms de paquets de Debian et d'Ubuntu ; les autres distributions proposent les mêmes paquets sous des noms similaires.

## Prérequis {#requirements}

| Paquet | Nécessaire pour | Installation |
|---|---|---|
| ICU | .NET (toujours) | Présent sur presque toutes les distributions (`libicu*`) |
| `libgomp1` | Le chat IA local (environnement d'exécution OpenMP de llama.cpp) | `sudo apt install libgomp1` |
| `git` | L'indexation tenant compte de Git (facultatif, recommandé) | `sudo apt install git` |
| `libvulkan1` et un pilote GPU | L'accélération GPU du chat IA local, **x64 uniquement** (facultatif) | `sudo apt install libvulkan1 mesa-vulkan-drivers` (AMD, Intel) ou le pilote NVIDIA |

Les archives sont compilées pour les distributions basées sur glibc. Alpine et les autres distributions basées sur musl ne sont pas prises en charge par les
archives de version (utilisez l'[image Docker](./docker) sur ces distributions). Sur ARM64, le chat IA local fonctionne uniquement sur le CPU.

```bash
sudo apt update
sudo apt install libgomp1 git
```

## Paquet d'installation (recommandé pour un service) {#installer-package}

Les paquets **deb** (Debian, Ubuntu) et **rpm** (Fedora, RHEL et distributions compatibles) installent ContextIndex comme service systemd en une seule étape.
Ils conviennent à une machine qui fournit ContextIndex en permanence. Les étapes 1 à 3 ci-dessous décrivent l'archive.

| Paquet | Distributions | Architectures |
|---|---|---|
| `contextindex-0.9.0-beta.4-linux-x64.deb`, `contextindex-0.9.0-beta.4-linux-arm64.deb` | Debian 12 et Ubuntu (testés), et compatibles | x86-64, ARM64 |
| `contextindex-0.9.0-beta.4-linux-x64.rpm`, `contextindex-0.9.0-beta.4-linux-arm64.rpm` | Fedora et AlmaLinux 9 (testés), RHEL 9 et compatibles | x86-64, ARM64 |

Les paquets exigent systemd et déclarent leurs bibliothèques comme dépendances (le gestionnaire de paquets les installe) ; les bibliothèques GPU sont seulement
recommandées. **Limite :** sur `linux-arm64`, le chat IA local exige glibc 2.38 (les bibliothèques llama.cpp) ; avec une glibc plus ancienne, comme sur
Debian 12 ou RHEL 9 et ses dérivés, seuls les modèles de chat locaux ne se chargent pas, tout le reste fonctionne.

1. Téléchargez le paquet de votre distribution et de votre architecture, ainsi que `SHA256SUMS.txt`, depuis la page GitHub Releases du projet, puis vérifiez
   le fichier ([Vérifier un téléchargement](./verify-download)) :

   ```bash
   sha256sum -c SHA256SUMS.txt --ignore-missing
   ```

2. Installez-le avec le gestionnaire de paquets. Debian et Ubuntu :

   ```bash
   sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb      # linux-arm64.deb on ARM64
   ```

   Fedora, RHEL et distributions compatibles :

   ```bash
   sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm      # linux-arm64.rpm on ARM64
   ```

3. Vérifiez le service et lisez dans le journal le jeton de configuration à usage unique d'une nouvelle installation :

   ```bash
   contextindex service status
   sudo journalctl -u contextindex -f
   ```

4. Ouvrez **http://127.0.0.1:5184** et terminez la [configuration initiale](../getting-started/first-run-setup).

| Quoi | Où |
|---|---|
| Le programme | `/opt/contextindex` (le contenu de l'archive) |
| La CLI | `/usr/bin/contextindex` |
| Le service | `contextindex.service`, exécuté par l'utilisateur système `contextindex`, créé et démarré par `contextindex service install` ; il démarre au boot |
| Le répertoire de données | `/var/lib/contextindex` (mode `0700`), et non `~/.local/share/contextindex` |
| Le journal et le jeton de configuration | `journalctl -u contextindex` |

Sans systemd en cours d'exécution (par exemple lors de la construction d'une image de conteneur), le paquet n'installe que les fichiers et indique comment démarrer
l'hôte web ou exécuter plus tard `sudo contextindex service install`. L'unité, son durcissement et l'accès au GPU sont les mêmes que dans
[Installer comme serveur](#3-install-as-a-server-systemd-system-service) et dans
[Exécuter en tant que service](../administration/running-as-a-service.md#linux-systemd).

**Mise à niveau :** installez le paquet de la nouvelle version avec la même commande ; les fichiers sont remplacés et le service redémarre (un service
que vous avez arrêté ou désactivé le reste sous Debian et Ubuntu). [Mise à niveau](./upgrading#installer-packages) détaille les étapes.

**Suppression :**

```bash
sudo apt remove contextindex      # Debian, Ubuntu
sudo dnf remove contextindex      # Fedora, RHEL and compatible
```

Cela arrête et supprime le service et le programme. L'utilisateur système `contextindex` et le répertoire de données `/var/lib/contextindex` sont
toujours conservés, y compris avec `apt purge` : supprimez-les vous-même si vous n'en avez plus besoin ([Désinstallation](./uninstall)).

## 1. Télécharger et vérifier {#1-download-and-verify}

Téléchargez `contextindex-<version>-linux-x64.tar.gz` (ou `linux-arm64`) et `SHA256SUMS.txt` depuis la page des versions du projet sur GitHub, puis :

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-<version>-linux-x64.tar.gz: OK
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex   # optional: build provenance
```

Recommandé : vérifiez la signature de `SHA256SUMS.txt` avec cosign ([Vérifier un téléchargement](./verify-download#signature)).

## 2. Installer pour votre usage personnel {#2-install-for-your-own-use}

```bash
mkdir -p ~/.local/opt
tar -xzf contextindex-<version>-linux-x64.tar.gz -C ~/.local/opt
~/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
```

Le journal indique le répertoire de données et l'adresse :

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /home/<you>/.local/share/contextindex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Ouvrez **http://127.0.0.1:5184** et effectuez la [configuration au premier démarrage](../getting-started/first-run-setup). <kbd>Ctrl</kbd>+<kbd>C</kbd>
arrête ContextIndex.

Ajoutez la CLI à votre `PATH`, pour les agents de programmation et le terminal :

```bash
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex info
```

`~/.local/bin` absent du `PATH`, un lien pour tous les comptes, *command not found* : [Installer la CLI](../cli/install.md#linux).

### Démarrage à la connexion (service utilisateur systemd) {#start-at-sign-in-systemd-user-service}

```ini title="~/.config/systemd/user/contextindex.service"
[Unit]
Description=ContextIndex (personal)

[Service]
ExecStart=%h/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
WorkingDirectory=%h/.local/opt/contextindex-<version>-linux-x64/web
Restart=on-failure
TimeoutStopSec=30

[Install]
WantedBy=default.target
```

```bash
systemctl --user daemon-reload
systemctl --user enable --now contextindex
journalctl --user -u contextindex -f        # the log
```

Le service utilisateur s'exécute sous votre compte avec votre répertoire de données (`~/.local/share/contextindex`) et s'arrête lorsque vous vous déconnectez, sauf si
le maintien des services après la déconnexion est activé (`loginctl enable-linger $USER`).

## 3. Installer en tant que serveur (service système systemd) {#3-install-as-a-server-systemd-system-service}

L'hôte web s'intègre à systemd (`Type=notify` : il signale qu'il est prêt et qu'il s'arrête, et écrit dans le journal avec des niveaux de priorité).
[`contextindex service install`](../cli/service.md) configure le service à partir du modèle d'unité à sécurité renforcée fourni dans l'archive
(`contrib/systemd/contextindex.service`). Cette organisation sépare le programme, les données et la configuration :

| Chemin | Contenu |
|---|---|
| `/opt/contextindex/contextindex-<version>-linux-x64/` | Le programme, un dossier par version |
| `/opt/contextindex/current` | Un lien symbolique vers la version utilisée |
| `/var/lib/contextindex/` | Le répertoire de données, appartenant à l'utilisateur du service (mode `0700`) |
| `/etc/systemd/system/contextindex.service` | L'unité |
| `/etc/contextindex/contextindex.env` | Facultatif : paramètres contenant des secrets (variables d'environnement), lisibles uniquement par root |

```bash
# the program
sudo mkdir -p /opt/contextindex
sudo tar -xzf contextindex-<version>-linux-x64.tar.gz -C /opt/contextindex
sudo ln -sfn /opt/contextindex/contextindex-<version>-linux-x64 /opt/contextindex/current

# the service: user, GPU group, data directory, unit, enable and start
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo journalctl -u contextindex -f
```

`service install` crée l'utilisateur système `contextindex` (sans shell de connexion), l'ajoute au groupe `render` pour le GPU, crée
`/var/lib/contextindex`, écrit l'unité avec ces chemins et exécute `systemctl enable --now`. Sans `sudo`, la commande écrit l'unité dans le
dossier courant et affiche les commandes à exécuter. L'unité définit explicitement le répertoire de données
(`Environment=ContextIndex__DataDirectory=/var/lib/contextindex`), redémarre l'hôte après une défaillance et renforce sa sécurité
(`ProtectSystem=strict`, `ProtectHome=read-only`, aucune capacité, …) sans masquer le GPU. Pour tout savoir sur l'unité, son renforcement de sécurité,
l'accès au GPU et les mises à jour : [Exécution en tant que service](../administration/running-as-a-service.md#linux-systemd).

:::warning[Le service possède son propre répertoire de données]

Le service utilise `/var/lib/contextindex`, et non le répertoire `~/.local/share/contextindex` de votre compte : son premier démarrage correspond à une **nouvelle
installation** avec sa propre configuration au premier démarrage. Pour utiliser une installation que vous avez déjà créée, consultez
[Installation existante](../administration/running-as-a-service.md#existing-installation).

:::

Ajoutez les paramètres supplémentaires à l'unité sous forme de lignes `Environment=` (`sudo systemctl edit contextindex`), et les secrets dans un fichier d'environnement
que seul root peut lire :

```bash
sudo install -d -m 0700 /etc/contextindex
sudo install -m 0600 /dev/null /etc/contextindex/contextindex.env
sudoedit /etc/contextindex/contextindex.env      # NAME=value lines, for example the PostgreSQL connection string
sudo systemctl edit contextindex                 # add: [Service] EnvironmentFile=/etc/contextindex/contextindex.env
sudo systemctl restart contextindex
```

Le service écoute sur `127.0.0.1:5184` ; depuis un autre ordinateur, utilisez un tunnel SSH (`ssh -L 5184:127.0.0.1:5184 server`) et
`http://127.0.0.1:5184` dans votre navigateur. Le jeton de configuration pour la configuration au premier démarrage se trouve dans le journal
(`sudo journalctl -u contextindex | grep 'setup token'`) ; pour en créer un nouveau :
`sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex`. Vous pouvez aussi
créer l'administrateur sans navigateur :

```bash
sudo -u contextindex env CONTEXTINDEX_ADMIN_PASSWORD='<password>' \
  /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex setup-admin admin
```

:::warning[Exécutez la CLI sous l'utilisateur du service]

La CLI doit utiliser le même répertoire de données, la même base de données et le même trousseau de clés que le service. Elle lit **uniquement les variables
d'environnement** (et `--data`), ni `appsettings.json` ni l'unité. Exécutez-la sous l'utilisateur du service avec le répertoire de données du service (et
les variables de `contextindex.env`, si vous utilisez ce fichier), par exemple
`sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info`.

:::

### Protéger le trousseau de clés {#protect-the-key-ring}

Sous Linux, le trousseau de clés dans `<data>/keys` (qui chiffre les mots de passe enregistrés des bases de données, la connexion PostgreSQL de `database.json`, les clés
OAuth et les cookies de connexion) est stocké **sans chiffrement**, sauf si vous fournissez un certificat à ContextIndex. ContextIndex définit les autorisations du
répertoire de données et de `keys/` sur `0700`. Sur un serveur, ajoutez un certificat PFX :

```bash
ContextIndex__DataProtection__CertificatePath=/etc/contextindex/dataprotection.pfx
ContextIndex__DataProtection__CertificatePassword=<password>
```

Conservez le certificat avec vos sauvegardes : sans lui, un trousseau de clés restauré ne peut pas être lu.

### Un serveur d'équipe : mode Central derrière un proxy inverse {#a-team-server-central-mode-behind-a-reverse-proxy}

Pour une équipe, ContextIndex s'exécute en **mode Central** derrière un proxy inverse qui assure la terminaison HTTPS. Ajoutez à `contextindex.env` (ou sous forme de
lignes `Environment=` dans l'unité) :

```bash
ContextIndex__DeploymentMode=Central
ContextIndex__PublicBaseUrl=https://contextindex.example.org
ContextIndex__AllowedSourceRoots__0=/srv/sources
ContextIndex__TrustedProxies__0=127.0.0.1
ContextIndex__AllowInsecureHttp=true          # only because the proxy talks plain HTTP to ContextIndex on the same machine
AllowedHosts=contextindex.example.org
ASPNETCORE_URLS=http://127.0.0.1:5184
```

- Le **mode Central** indexe uniquement les dossiers situés sous `AllowedSourceRoots` et refuse tout chemin local tant que les racines ne sont pas configurées. Placez-y les
  dépôts, avec un accès en lecture pour l'utilisateur `contextindex`.
- **Le proxy** doit transmettre les connexions WebSocket (l'interface web maintient une connexion active). Exemple avec nginx :

```nginx
server {
    listen 443 ssl;
    server_name contextindex.example.org;
    # ssl_certificate ... ; ssl_certificate_key ... ;

    location / {
        proxy_pass http://127.0.0.1:5184;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 300s;
    }
}
```

Choisissez ensuite PostgreSQL ([PostgreSQL avec pgvector](./postgresql)), configurez l'authentification unique et les autorisations des projets. Les détails du
mode Central figurent dans [Modes de déploiement](../administration/deployment-modes) et [Renforcement de la sécurité](../administration/security-hardening).

## Dépôts Git d'autres utilisateurs {#git-repositories-of-other-users}

Git refuse de travailler dans un dépôt appartenant à un autre utilisateur du système d'exploitation (*dubious ownership*). Lorsque l'utilisateur du service indexe
des dépôts qui ne lui appartiennent pas, l'indexation tenant compte de Git ne fonctionne pas pour ces dépôts : un dossier d'arbre de travail est alors lu comme de simples fichiers (sans branche,
sans commit, sans indicateurs de modifications non commitées), et un dossier utilisant le mode Git <span class="ci-ui" data-key="GitModeRef">Branche / tag / commit</span> échoue. Faites en sorte que
l'utilisateur du service soit propriétaire des dépôts (ou les clone) ou, **uniquement pour les dépôts de confiance**, définissez
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` pour le service (la vérification de propriété de Git est alors désactivée pour ContextIndex).

## Accélération GPU {#gpu-acceleration}

Par défaut, le NVIDIA Container Toolkit utilise `compute,utility`. Ainsi, `nvidia-smi` peut détecter le GPU même si le pilote Vulkan de NVIDIA et son manifeste (ICD) manquent. Le chat local et les embeddings WebGPU ont besoin de ce pilote. À la création du conteneur, ajoutez `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` à `docker run`. Sur Kaggle ou dans un cluster Kubernetes qui impose ces capacités, utilisez le module d’accélération NVIDIA (CUDA) lorsqu’il est disponible.

Sous **Linux x64**, le chat IA local peut utiliser les GPU NVIDIA, AMD et Intel via Vulkan :

```bash
sudo apt install libvulkan1 mesa-vulkan-drivers vulkan-tools   # AMD and Intel (Mesa)
# NVIDIA: install the proprietary driver of your distribution (it includes its Vulkan driver), plus libvulkan1
vulkaninfo --summary                                            # lists the devices Vulkan sees
```

Un GPU prenant en charge Vulkan 1.2 ou une version ultérieure est nécessaire ; les moteurs de rendu logiciels tels que llvmpipe ne sont pas utilisés. Un service système doit pouvoir accéder aux
nœuds de périphérique du GPU : l'utilisateur du service doit appartenir au groupe qui en est propriétaire, généralement `render` (sur les systèmes plus anciens : `video`) ; `service install` l'y ajoute.
L'unité n'utilise pas les paramètres qui masqueraient le GPU (`PrivateDevices=`, `ProtectClock=`, `DevicePolicy=`), consultez
[Accès au GPU](../administration/running-as-a-service.md#gpu-access). Sur ARM64, le
chat fonctionne sur le CPU. Consultez [Le GPU n'est pas utilisé](../troubleshooting/gpu-not-used).

## Fichiers et dossiers {#files-and-folders}

| Chemin | Contenu |
|---|---|
| L'emplacement où vous avez extrait l'archive | Le programme |
| `~/.local/share/contextindex` (ou `$XDG_DATA_HOME/contextindex`, ou `ContextIndex__DataDirectory`) | Le [répertoire de données](../administration/data-directory) |
| Le journal (`journalctl`) ou votre terminal | Le journal : ContextIndex l'écrit uniquement dans la console |

## Dépannage {#troubleshooting}

| Symptôme | Cause | Solution |
|---|---|---|
| `Couldn't find a valid ICU package installed on the system.` | ICU est absent. | Installez le paquet ICU de votre distribution (`libicu*`). |
| Le chat IA ne peut pas charger de modèle : *the native llama.cpp runtime could not be loaded on this platform* | `libgomp1` est absent. | `sudo apt install libgomp1`, puis redémarrez ContextIndex. |
| *address already in use* | Le port 5184 est occupé. | Arrêtez l'autre processus ou définissez `ASPNETCORE_URLS=http://127.0.0.1:<port>`. |
| L'utilisateur du service ne peut pas lire un dossier source | Autorisations des fichiers. | Accordez à l'utilisateur `contextindex` l'accès en lecture (et en exécution sur les dossiers), ou ajoutez-le au groupe propriétaire. |
| Le mode de surveillance ne réagit pas aux modifications dans les dépôts volumineux | Les limites inotify du noyau sont atteintes. La page du projet affiche un avertissement, les administrateurs reçoivent la notification `indexing.watch_failed`, et le message mentionne `fs.inotify.max_user_watches` et `fs.inotify.max_user_instances`. | Augmentez les deux limites (`sysctl`, consultez [Le mode de surveillance s'est arrêté](../troubleshooting/indexing-problems#watch-failed)), ou utilisez le mode *Intervalle*. |
| Le service démarre avec une installation vide | Il utilise son propre répertoire de données, `/var/lib/contextindex`, et non celui de votre compte. | Consultez [Installation existante](../administration/running-as-a-service.md#existing-installation). |
| Tout le monde doit se reconnecter après une restauration ou un déplacement | Le trousseau de clés est absent ou a été remplacé. | Restaurez `keys/` avec les bases de données (et le certificat, si vous en utilisez un). |

Pour en savoir plus : [Dépannage](../troubleshooting/).

## Pages connexes {#related-pages}

- [Docker et Docker Compose](./docker)
- [Mise à niveau](./upgrading), [Sauvegarde et restauration](./backup-and-restore), [Désinstallation](./uninstall)
- [Modes de déploiement](../administration/deployment-modes)
