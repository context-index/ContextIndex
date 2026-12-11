---
title: "Utilisateurs : setup-admin, setup-token, reset-password, reset-sign-in-methods, unlock"
description: "Créez le premier administrateur sans navigateur, émettez un nouveau jeton de configuration, réinitialisez un mot de passe oublié ou des méthodes de connexion perdues et levez un verrouillage de connexion en ligne de commande."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Ces commandes gèrent les comptes locaux avec un accès direct au répertoire de données : pour les installations sans interface graphique, les configurations par script et
le jour où un administrateur ne peut plus se connecter. Elles sont destinées aux **comptes locaux** (nom d'utilisateur et mot de passe) ; les utilisateurs qui se connectent avec
le SSO de l'entreprise sont gérés par le fournisseur d'identité.

```text
contextindex setup-admin [user] [--display-name <name>] [--email <address>]
contextindex setup-token [--new]
contextindex reset-password <user>
contextindex reset-sign-in-methods <user>
contextindex unlock <user>
```

`reset-password`, `unlock` et `reset-sign-in-methods` existent aussi sous forme de commandes `users …` ([référence des commandes](./reference.mdx#users)), qui
fonctionnent également avec un serveur en cours d'exécution.

Comme toutes les commandes, elles acceptent `--data <folder>` pour le répertoire de données ([Référence CLI](./index.md)). Exécutez-les avec le compte qui
exécute l'hôte web, en utilisant son répertoire de données : sinon, elles modifient une autre installation, peut-être vide.

## Mots de passe {#passwords}

`setup-admin` et `reset-password` lisent le mot de passe dans la variable d'environnement **`CONTEXTINDEX_ADMIN_PASSWORD`** lorsqu'elle est
définie ; sinon, elles le demandent dans le terminal sans afficher les caractères saisis (Retour arrière fonctionne, Entrée termine la saisie).

- Invites : <span class="ci-msg">Administrator password (min. 12 characters):</span> et <span class="ci-msg">New password (min. 12
  characters):</span>. Le mot de passe est demandé **une seule fois** ; il n'y a pas de confirmation, saisissez-le donc avec soin.
- Lorsque l'entrée est redirigée (un script, un pipe, `docker compose exec -T`), aucune invite ne s'affiche et la commande s'arrête avec
  <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span>
- Les règles de mot de passe sont les mêmes que dans l'application web : au moins **12 caractères**, dont au moins **4 caractères différents** ; aucune
  catégorie de caractères n'est imposée. Une longue phrase secrète convient.

:::warning[Ne laissez pas le mot de passe dans l'historique ni dans les journaux]

Une variable d'environnement définie en ligne de commande se retrouve dans l'historique du shell. Privilégiez l'invite dans les sessions interactives ; dans les scripts,
lisez la valeur depuis un coffre de secrets, puis supprimez la variable.

:::

## setup-admin {#setup-admin}

Crée le **premier administrateur** d'une installation qui ne compte encore aucun utilisateur : le même compte que celui créé à l'étape du compte de la
[configuration au premier démarrage](../getting-started/first-run-setup).

| Argument / option | Valeur par défaut | Effet |
|---|---|---|
| `user` | `admin` | Le nom d'utilisateur de l'administrateur. |
| `--display-name <name>` | le nom d'utilisateur | Le nom affiché dans l'interface. |
| `--email <address>` | aucune | Adresse e-mail facultative. Si elle est fournie, elle est enregistrée comme confirmée. |

En cas de réussite : <span class="ci-msg">Administrator '&lt;user&gt;' created.</span> (et la ligne de journal
<span class="ci-msg">First-run setup completed: administrator '&lt;user&gt;' created</span>), puis les **10
codes de récupération** de l'administrateur, affichés cette seule fois :

```text
Administrator 'admin' created.

Recovery codes (shown only now - save them somewhere safe, e.g. a password manager or a printout):

   1. k7m2q-xr4td
   2. …
  10. …

If you forget your password, you can reset it only with one of these codes (each works once; sign-in page:
'Use a recovery code'), by another administrator, or on the server with 'contextindex reset-password'.
A reset link by e-mail exists only when e-mail (SMTP) is set up under Administration > Notifications.
```

Ensuite, l'application web affiche la page de connexion à la place de la page de configuration ; le jeton de configuration n'est plus nécessaire. Dans les scripts, enregistrez les codes
dans votre coffre de secrets plutôt que dans un journal de compilation.

:::info[Ce que la configuration dans le navigateur aurait également demandé]

`setup-admin` crée uniquement le compte. Les autres choix de la configuration au premier démarrage conservent leurs valeurs par défaut : la base de données est celle que la CLI
[utilise toujours](./index.md#the-database) (définie par la configuration, sinon enregistrée dans `database.json`, sinon SQLite dans le répertoire de données), et les autres paramètres se
modifient ensuite sous *Administration*. Pour utiliser PostgreSQL dès le départ, définissez `ContextIndex__Database__Provider` et
`ContextIndex__Database__ConnectionString` pour la CLI et l'application web avant d'exécuter `setup-admin`.

:::

| Message | Code de sortie | Cause et solution |
|---|---|---|
| <span class="ci-msg">error: An administrator already exists.</span> | `2` | L'installation compte déjà des utilisateurs. Connectez-vous ou utilisez `reset-password`. |
| <span class="ci-msg">error: Validation failed: password: Passwords must be at least 12 characters.</span> | `2` | Mot de passe trop court. Les autres règles de mot de passe sont signalées de la même manière, par exemple <span class="ci-msg">Passwords must use at least 4 different characters.</span> |
| <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span> | `2` | Aucun terminal disponible pour l'invite. |

Docker, sans terminal :

```bash
docker compose exec -T -e CONTEXTINDEX_ADMIN_PASSWORD='<password>' contextindex contextindex setup-admin admin
```

Avec un terminal (demande le mot de passe) :

```bash
docker compose exec contextindex contextindex setup-admin admin --display-name "Ada Admin" --email ada@example.org
```

## setup-token {#setup-token}

Affiche ou renouvelle le **jeton de configuration** à usage unique d'une nouvelle installation ([Configuration au premier démarrage](../getting-started/first-run-setup#the-setup-token)).
Utile lorsque le jeton du journal a expiré ou que le journal est inaccessible.

| Commande | Effet |
|---|---|
| `contextindex setup-token` | Indique si un jeton est valide : <span class="ci-msg">A setup token is valid until ….</span>, <span class="ci-msg">The last setup token has expired.</span> ou <span class="ci-msg">No setup token has been issued yet.</span>, ainsi que l'endroit où le serveur l'affiche. Seule l'empreinte est stockée ; le jeton lui-même ne peut donc pas être affiché à nouveau. |
| `contextindex setup-token --new` | Émet un nouveau jeton et l'affiche dans la même bannière encadrée que le serveur (avec l'adresse de configuration lorsque `ContextIndex:PublicBaseUrl` est défini). Le jeton précédent cesse de fonctionner. Consigné dans le journal d'audit sous `setup.token-issued` (jamais la valeur). |

```bash
sudo -u contextindex contextindex setup-token --new --data /var/lib/contextindex   # Linux service
docker compose exec contextindex contextindex setup-token --new                    # Docker
```

| Message | Code de sortie | Cause |
|---|---|---|
| <span class="ci-msg">error: Setup is complete: an administrator exists, so no setup token is needed or accepted.</span> | `2` | La configuration est terminée ; connectez-vous. |

## reset-password {#reset-password}

Définit un nouveau mot de passe pour un utilisateur local, **lève un verrouillage** et remet à zéro le compteur d'échecs de connexion. Les sessions existantes de l'utilisateur sont
déconnectées (l'estampille de sécurité change), et la réinitialisation est consignée dans le journal d'audit (`user.password-reset`, acteur `cli`).

Sortie : <span class="ci-msg">Password reset; the account is unlocked and existing sessions are signed out.</span> Pour un compte local,
également <span class="ci-msg">At the next sign-in the user saves a new set of recovery codes (the old ones no longer work).</span> Les seconds
facteurs et les clés d'accès sont conservés ; consultez [reset-sign-in-methods](#reset-sign-in-methods).

| Message | Code de sortie | Cause |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-password &lt;user&gt;</span> | `2` | Aucun nom d'utilisateur fourni. |
| <span class="ci-msg">error: User not found.</span> | `2` | Aucun utilisateur ne porte ce nom d'utilisateur (le nom d'utilisateur, et non le nom d'affichage ou l'adresse e-mail). |
| <span class="ci-msg">error: Passwords must be at least 12 characters.</span> | `2` | Le nouveau mot de passe ne respecte pas une règle de mot de passe (plusieurs règles sont indiquées sur une même ligne). |

```bash
contextindex reset-password admin
```

PowerShell 7, avec le mot de passe saisi dans une invite masquée du shell (par exemple dans une session distante sans console pour la
CLI) :

```powershell
$env:CONTEXTINDEX_ADMIN_PASSWORD = Read-Host -Prompt "New password" -MaskInput
contextindex reset-password admin
Remove-Item Env:CONTEXTINDEX_ADMIN_PASSWORD
```

## reset-sign-in-methods {#reset-sign-in-methods}

Le dernier recours lorsqu'un utilisateur a perdu tous ses seconds facteurs (téléphone, clé de sécurité) **et** ses codes de récupération, et qu'aucun administrateur ne peut effectuer la réinitialisation dans
l'interface ([Réinitialiser les méthodes de connexion](../administration/users-and-access#reset-sign-in-methods)). Supprime toutes les clés d'accès et tous les seconds
facteurs d'un compte local, met fin à ses sessions et révoque ses appareils mémorisés ; à la prochaine connexion, l'utilisateur enregistre de nouveaux codes de récupération et configure à nouveau un
second facteur si celui-ci est requis. Le mot de passe n'est pas modifié. Consigné dans le journal d'audit sous `user.sign-in-methods-reset`.

Sortie : <span class="ci-msg">The second factors and passkeys of '&lt;user&gt;' were removed; existing sessions are signed out.</span>
<span class="ci-msg">At the next sign-in the user saves a new set of recovery codes and sets up a second factor again if one is
required.</span>

| Message | Code de sortie | Cause |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-sign-in-methods &lt;user&gt;</span> | `2` | Aucun nom d'utilisateur fourni. |
| <span class="ci-msg">error: User not found.</span> | `2` | Nom d'utilisateur incorrect. |
| <span class="ci-msg">error: The account signs in with an identity provider; its sign-in methods are managed there.</span> | `2` | Un compte à authentification unique. |

## unlock {#unlock}

Lève un **verrouillage de connexion** sans modifier le mot de passe. Après 5 échecs de connexion, un compte est verrouillé pendant 15 minutes ; `unlock`
lève immédiatement ce verrouillage et remet le compteur à zéro. Consigné dans le journal d'audit sous `user.unlocked`. Dans l'interface web, les administrateurs effectuent la
même opération avec le bouton [Déverrouiller](../administration/users-and-access.mdx#unlock-an-account) d'un compte verrouillé.

Sortie : <span class="ci-msg">User '&lt;user&gt;' unlocked.</span> La commande réussit également lorsque le compte n'était pas verrouillé.

| Message | Code de sortie | Cause |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex unlock &lt;user&gt;</span> | `2` | Aucun nom d'utilisateur fourni. |
| <span class="ci-msg">error: User not found.</span> | `2` | Nom d'utilisateur incorrect. |

`unlock` n'active pas un compte **désactivé** ; un administrateur l'active sous *Administration → Utilisateurs et accès*.

## Qui peut exécuter ces commandes {#who-may-run-these-commands}

Toute personne pouvant exécuter la CLI avec un accès au répertoire de données et à la base de données. C'est un choix de conception : ces commandes permettent de récupérer l'accès
lorsqu'aucun administrateur ne peut se connecter. Protégez le répertoire de données (et les identifiants PostgreSQL) en conséquence ; consultez
[Sécurité et audit](../administration/security-and-audit.mdx).

## Pages connexes {#related-pages}

- [Configuration au premier démarrage](../getting-started/first-run-setup).
- [Récupération du mot de passe](../administration/password-recovery.mdx) : tous les moyens de retrouver l'accès à un compte.
- [Utilisateurs et accès](../administration/users-and-access.mdx).
- [Problèmes de connexion](../troubleshooting/sign-in-problems.mdx).
- [Référence CLI](./index.md) : répertoire de données, base de données et codes de sortie.
