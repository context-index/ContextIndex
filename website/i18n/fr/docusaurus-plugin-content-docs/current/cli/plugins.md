---
title: "contextindex plugins"
description: "Listez, installez, mettez à jour et désinstallez des paquets de plugins en ligne de commande, avec les mêmes validations, la même politique de signature et le même journal d'audit que dans Administration → Plugins."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex plugins` permet aux opérateurs ayant accès au serveur d'effectuer les opérations sur les paquets de *Administration → Plugins* :
les mêmes validations, la même politique de signature et le même journal d'audit. Cette commande est utile lorsque les paquets sont déployés par des scripts, ou lorsque
le téléversement via le navigateur n'est pas souhaité.

```text
contextindex plugins [list]
contextindex plugins install <package.cipkg>
contextindex plugins uninstall <plugin-id>
```

Toute autre sous-commande, ou l'absence d'un argument, affiche <span class="ci-msg">error: Usage: contextindex plugins list | install
&lt;package.cipkg&gt; | uninstall &lt;plugin-id&gt;</span> (code de sortie `2`).

:::danger[Les plugins s'exécutent avec les autorisations de ContextIndex]

ContextIndex accepte uniquement les extensions signées par ContextIndex. Un administrateur vérifie les autorisations demandées et approuve l’installation ou la mise à jour avant l’exécution de l’extension. Les extensions non signées sont autorisées uniquement dans l’environnement `Development`.

:::

## plugins list {#plugins-list}

```text
Plugin loading: enabled; directory: /srv/contextindex/plugins
Installation id: fc535d39-c8b6-4e56-88a7-157cc5ab74f3
acme.proto  1.2.0  not-approved  publisher: trusted ContextIndex  acme.proto/Acme.Proto.dll
```

- Ligne 1 : indique si le chargement des plugins est activé. Dans le cas contraire, la ligne indique la variable qui permet de l'activer. Vient ensuite le répertoire des plugins.
- `Installation id` : l'identifiant de cette installation, auquel sont liés les plugins sous licence.
- Une ligne par paquet de plugin : identifiant du plugin, version, **statut**, vérification de l'éditeur et chemin dans le répertoire des plugins.
- En l'absence de paquets : <span class="ci-msg">No plugins installed.</span>

| Statut | Signification |
|---|---|
| `blocked-by-configuration` | Le chargement des plugins est désactivé (`ContextIndex:Plugins:Enabled = false`). |
| `not-approved` | Installé, en attente de l'approbation d'un administrateur. |
| `changed` | Un fichier diffère de celui qui a été approuvé : examinez-le et approuvez-le à nouveau. |
| `approved` | Approuvé, mais pas encore chargé. |
| `active` | Chargé et en cours d'exécution. |
| `failed` | Le chargement ou l'enregistrement a échoué ; l'application web en affiche la raison. |
| `requires-restart` | L'activation ou la désactivation prend effet après un redémarrage. |
| `update-available` | Une nouvelle version est installée ; la version active continue de s'exécuter jusqu'à l'approbation de la nouvelle version. |

| Éditeur | Signification |
|---|---|
| `trusted <publisher>` | Signé avec une clé d'éditeur de confiance. |
| `untrusted` | Signé, mais avec une clé à laquelle cette installation ne fait pas confiance. |
| `unsigned` | Aucune signature. |
| `invalid` | La signature ne correspond pas au paquet. |
| `no manifest` | Il ne s'agit pas d'un paquet avec un manifeste (par exemple, un assembly isolé). |

## plugins install {#plugins-install}

Installe un paquet `.cipkg`, ou **met à jour** un plugin installé vers la version du paquet.

| Argument / option | Effet |
|---|---|
| `<package.cipkg>` | Chemin du fichier du paquet (les chemins relatifs sont résolus à partir du dossier courant). |

Le paquet est vérifié exactement comme lors d'un téléversement dans l'application web : limite de taille, manifeste, correspondance du SHA-256 de chaque fichier avec le manifeste,
présence d'un seul assembly de plugin à la racine du paquet avec un identifiant constant correspondant au manifeste, compatibilité avec cette version de ContextIndex et
signature de l'éditeur. Les fichiers sont ensuite déplacés dans `<plugins>/<plugin-id>/`. Une application web en cours d'exécution affiche immédiatement le paquet, sans
redémarrage.

Sortie en cas de réussite :

```text
installed: acme.proto 1.2.0
Publisher: trusted 'ContextIndex', key 1a2b …
SHA-256: 3f…
Acme Proto 1.2.0 was installed. Review and approve it to activate it.
Approve it under Administration → Plugins; it runs only after the approval.
```

Le premier mot indique le résultat : `installed`, `updated` (avec `(was <version>)`) ou `unchanged`
(<span class="ci-msg">This exact package is already installed.</span>). Pour la mise à jour d'un plugin actif, le message est
<span class="ci-msg">Version &lt;new&gt; was installed. Version &lt;old&gt; stays active until you approve the update; approving switches
without a restart.</span> Les avertissements suivent sur stderr, par exemple <span class="ci-msg">warning: Another copy of this plugin is in the
plugins directory (&lt;path&gt;); remove it so that only one version can be approved.</span>

### Erreurs d'installation {#install-errors}

Toutes renvoient le code de sortie `2` ; le rejet d'un paquet est consigné dans le journal d'audit.

| Message | Cause et solution |
|---|---|
| <span class="ci-msg">error: '&lt;path&gt;' does not exist.</span> | Chemin de fichier incorrect. |
| <span class="ci-msg">… The package signature is invalid - the package was modified after it was signed or the signature is damaged: …</span> | Le paquet a été modifié ou endommagé. Récupérez-le à nouveau auprès de l'éditeur. |
| <span class="ci-msg">… The plugin is not compatible with this ContextIndex: …</span> | Le plugin nécessite une autre version de l'API des plugins ou de ContextIndex. |
| <span class="ci-msg">… The package is empty.</span> / <span class="ci-msg">The package is larger than &lt;n&gt; MB (ContextIndex:Plugins:MaxPackageSizeMegabytes).</span> | Fichier endommagé ou trop volumineux. |
| <span class="ci-msg">… The manifest lists '&lt;file&gt;', which is not in the package.</span>, <span class="ci-msg">'&lt;file&gt;' does not match the SHA-256 in the manifest.</span>, <span class="ci-msg">'&lt;file&gt;' is in the package but not listed in the manifest's files.</span> | Le paquet ne correspond pas à son manifeste. |
| <span class="ci-msg">… The package contains no assembly with a public IContextIndexPlugin implementation.</span> et les autres vérifications de l'assembly | Le paquet de plugin n'est pas valide ; contactez l'éditeur. |
| <span class="ci-msg">… The folder for this plugin id already exists in the plugins directory and does not contain this plugin. Remove it first.</span> | Un dossier étranger portant l'identifiant du plugin se trouve dans le répertoire et empêche l'installation. |

## plugins uninstall {#plugins-uninstall}

Révoque les approbations du plugin, le désactive et déplace son dossier hors du répertoire des plugins. Sa licence et ses données protégées sont
conservées, de sorte qu'une réinstallation restaure un plugin sous licence.

| Sortie | Signification |
|---|---|
| <span class="ci-msg">The plugin was removed and deactivated without a restart. Its license and protected data are kept.</span> | Terminé. |
| <span class="ci-msg">The plugin was removed. It contributes source connectors or embedding providers and stays active until ContextIndex is restarted.</span> | Redémarrez l'application web pour le décharger. |

| Erreur (code de sortie `2`) | Cause |
|---|---|
| <span class="ci-msg">error: No installed plugin has this id.</span> | Identifiant incorrect ; `plugins list` affiche les identifiants. |
| <span class="ci-msg">error: This plugin lies directly in the plugins directory (not in its own folder); remove its files manually.</span> | Un plugin copié manuellement à la racine du répertoire. |
| <span class="ci-msg">error: The folder '&lt;folder&gt;' also contains other plugins (&lt;path&gt;); remove the files manually.</span> | Plusieurs plugins partagent un dossier. |

## Autorisations et identifiants {#permissions-and-credentials}

Les autorisations qu'un plugin déclare (API de plugins 1.6 : hôtes réseau, points de terminaison réseau, identifiants, capacités sensibles), avec les
mêmes contrôles et le même journal d'audit qu'*Administration → Plugins* ([Autorisations](../administration/plugins.mdx#permissions)). Elles
s'exécutent localement sur le répertoire de données ou, avec `--server`, sur un serveur en cours d'exécution.

```text
contextindex plugins permissions [plugin-id] [--json]
contextindex plugins permission-grant <plugin-id> <permission-id[,permission-id…]|all> [--address <url>|network:@<name>=<url>,…]
contextindex plugins permission-deny <plugin-id> <permission-id[,permission-id…]|all> [--yes]
contextindex plugins credential-set <plugin-id> <name>
contextindex plugins credential-remove <plugin-id> <name> [--yes]
contextindex plugins approve <plugin-id> --grant <ids|all> [--deny <ids>] [--address <url>]
```

| Commande | Ce qu'elle fait |
|---|---|
| `permissions` | Un bloc par plugin : son résumé (`none`, `granted`, `limited`, `pending`, `denied`), puis une ligne par autorisation avec son état, son identifiant (`network:<host>`, `network:@<endpoint>`, `credential:<name>`, `capability:<name>`), les schémas et ports ou l'adresse du point de terminaison, si une valeur est enregistrée pour un identifiant de connexion (jamais la valeur) et l'objet. |
| `permission-grant` | Accorde des autorisations ; un point de terminaison réseau a besoin de son adresse (`--address http://search.internal:8080` ; relancez la commande avec une autre adresse pour le déplacer). Un plugin dont toutes les autorisations obligatoires sont désormais accordées est activé s'il est approuvé. |
| `permission-deny` | Refuse des autorisations (demande d'abord confirmation) ; une autorisation obligatoire refusée maintient le plugin désactivé. |
| `credential-set` | Saisit ou remplace un identifiant : la valeur provient d'une invite (sans écho) ou de `CONTEXTINDEX_SECRET`, est chiffrée sur le serveur et n'est jamais affichée. |
| `credential-remove` | Supprime un identifiant enregistré (demande d'abord confirmation). |
| `approve --grant/--deny/--address` | Décide des autorisations en même temps que l'approbation ; chaque autorisation en attente a besoin d'une décision. |

Les erreurs s'affichent sous la forme `error: …` avec un code de sortie non nul, par exemple `error: Grant or deny every permission the plugin asks for: …`
ou `error: Enter the address of network:@search (Search service) to grant it.` Voir [Extensions](../administration/plugins).

## Licences et postes {#licenses-and-seats}

Les actions de licence d'*Administration → Plugins* ([Licences](../administration/plugins.mdx#licenses)), avec les mêmes contrôles et le
même journal d'audit (l'acteur est `cli:<utilisateur du système>`). Elles s'exécutent localement sur le répertoire de données ou, avec
`--server`, sur un serveur en cours d'exécution ([référence de la CLI](./reference.mdx#plugins)). Les postes sont activés en ligne : la
machine qui active a besoin d'une connexion Internet (le serveur en mode distant).

```text
contextindex plugins licenses
contextindex plugins license <plugin-id> [--json]
contextindex plugins license-set <plugin-id> <license.cilic>
contextindex plugins license-remove <plugin-id>
contextindex plugins license-settings [--warning-days n] [--email-rule any-administrator|specific-user] [--user <user-id>]
contextindex plugins seat-activate-online <plugin-id> --email <e-mail> [--seat n]
contextindex plugins seat-transfer <plugin-id> --email <e-mail>
contextindex plugins seat-deactivate <plugin-id> --out <file.ciseatrcpt> [--certificate <id>] [--reason <text>] [--online | --no-online] [--yes]
contextindex plugins seat-receipt <plugin-id> <receipt-id> --out <file.ciseatrcpt>
# Activation hors ligne uniquement (ContextIndex:Plugins:Licensing:AllowOfflineActivation et une licence émise pour un usage hors ligne) :
contextindex plugins seat-claim <plugin-id> <seat>
contextindex plugins seat-request <plugin-id> --email <e-mail> --out <file.ciseatreq> [--seat n] [--replaces <receipt.ciseatrcpt>]
contextindex plugins seat-import <plugin-id> <seat.ciseat>
```

| Commande | Ce qu'elle fait |
|---|---|
| `licenses` | Une ligne par licence installée : plugin, état (`valid`, `expiring-soon`, `grace`, `expired`, `seat-not-activated`, `email-mismatch`, `hardware-changed`, …), identifiant de licence, titulaire, expiration avec les jours restants, postes et poste de cette installation. |
| `license` | Une licence : état et motif, durée, e-mail du client et sa correspondance avec un compte (`MISMATCH: …` avec le motif), plugins, filiation, mode d'activation des postes, postes, ce poste, la liaison matérielle (`HARDWARE CHANGED` lorsque le poste est lié à un autre matériel), certificats et reçus. `--json` affiche le même document que l'API HTTP. |
| `license-set` | Installe, remplace ou **renouvelle** une licence ; un renouvellement s'applique sans réinstaller le plugin. |
| `license-settings` | Affiche ou modifie l'avertissement d'expiration (jours) et la règle de correspondance des e-mails ; indique si l'activation hors ligne est autorisée sur ce serveur (un paramètre serveur, qui ne se modifie pas ici). |
| `seat-activate-online` | Active un poste via le service de licences indiqué par la licence (un poste réservé avec `--seat`) : la demande ne contient que des empreintes des composants matériels de cette machine ; le certificat de poste est vérifié puis importé. Sans connexion : `error: No connection to the license service …` après les nouvelles tentatives. |
| `seat-transfer` | Transfère en ligne vers cette machine le poste de cette installation lié à un autre matériel (`hardware-changed`) ; l'éditeur limite les transferts par période. |
| `seat-deactivate` | Libère le poste de cette machine (demande d'abord confirmation ; `--yes` pour les scripts), écrit le reçu signé et le signale au service de licences si la licence en indique un (`--no-online` : non). |
| `seat-receipt` | Réécrit un reçu créé précédemment. |
| `seat-claim`, `seat-request`, `seat-import` | Activation hors ligne uniquement, en accord avec l'éditeur : activer localement un poste réservé, écrire une demande d'activation signée avec la clé d'installation (`--replaces` joint le reçu d'un poste libéré), importer le certificat de poste. Refusé sinon : `error: Offline activation is switched off on this server: …`. |

Les erreurs (aucune licence, un e-mail sans compte, un certificat pour une autre installation, un refus du service de licences avec son
code) s'affichent sous la forme `error: …` avec un code de sortie non nul.

## Exemples {#examples}

```bash
contextindex plugins install ./acme-proto-1.2.0.cipkg
contextindex plugins list
contextindex plugins uninstall acme.proto
```

PowerShell :

```powershell
contextindex plugins install .\acme-proto-1.2.0.cipkg
```

## Pages connexes {#related-pages}

- [Plugins](../administration/plugins.mdx) : approbation, éditeurs de confiance et licences dans l'application web.
- [Référence de la CLI](./index.md).