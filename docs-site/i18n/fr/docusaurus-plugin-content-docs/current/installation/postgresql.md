---
title: "PostgreSQL avec pgvector"
description: "Utilisez un serveur PostgreSQL pour la base de données de gestion et les bases de données de projet : prérequis du serveur, rôle de provisionnement avec CREATEDB, rôle d'exécution facultatif, pgvector dans template1, TLS, budget de connexions et connexion de ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex peut conserver ses données sur un serveur PostgreSQL plutôt que dans des fichiers SQLite. Cette configuration est recommandée pour les serveurs d'équipe, pour de nombreux
utilisateurs simultanés et pour les très grands projets : les vecteurs restent dans la base de données avec un index HNSW (pgvector) au lieu d'être chargés
en mémoire. La recherche par mots-clés trouve et classe les résultats exactement comme avec SQLite ([Recherche par mots-clés sur
PostgreSQL](../administration/database#keyword-search-on-postgresql)), un projet donne donc les mêmes résultats avec les deux.

PostgreSQL est utilisé à deux endroits indépendants :

| Élément | Où le choisir | Remarques |
|---|---|---|
| **Base de données de gestion** (utilisateurs, paramètres, projets, exécutions) | Dans la [configuration au premier démarrage](../getting-started/first-run-setup#postgresql), par configuration, ou ultérieurement sous Administration → Base de données | Une seule base de données, `contextindex` par défaut. La modifier ultérieurement fait repartir d'une base de données vide. |
| **Bases de données de projet** (une par projet) | Le serveur enregistré sous **Administration → Connexions aux bases de données** ; pour chaque projet dans l'assistant de projet ou avec *Changer de base de données* | Chaque projet dispose de sa propre base de données `ci_<project-id>_<hash>` sur ce serveur. |

Vous pouvez les combiner : une base de données de gestion SQLite avec des bases de données de projet PostgreSQL, ou l'inverse. La configuration au premier démarrage
enregistre également le serveur indiqué sous Connexions aux bases de données, afin que les nouveaux projets puissent l'utiliser immédiatement.

## Prérequis du serveur {#server-requirements}

| Prérequis | Pourquoi | Vérifié par |
|---|---|---|
| PostgreSQL **13 ou version ultérieure** | Fonctionnalités nécessaires au schéma | <span class="ci-ui" data-key="CheckServerVersion">Version de PostgreSQL</span> |
| L'extension **pgvector** installée sur le serveur | Vecteurs et leur index HNSW | <span class="ci-ui" data-key="CheckPgvectorAvailable">pgvector disponible</span> |
| pgvector activé dans `template1` (ou un superutilisateur, ou pgvector marqué comme extension de confiance) | Une nouvelle base de données de projet doit pouvoir activer pgvector ; pgvector n'est pas une extension de confiance | <span class="ci-ui" data-key="CheckPgvectorInstallable">pgvector dans les nouvelles bases de données</span> |
| Un rôle avec **CREATEDB** (l'utilisateur de provisionnement) | Chaque projet dispose de sa propre base de données, créée et détenue par ce rôle | <span class="ci-ui" data-key="CheckCreateDatabase">Privilège de création de base de données</span> |
| Un nombre suffisant de connexions (`max_connections`) | Chaque processus ContextIndex conserve des pools de connexions | La section *Connexions* de Connexions aux bases de données |

L'installation de pgvector sur Windows, Debian/Ubuntu, Red Hat, macOS, Docker et les services cloud gérés est décrite étape par étape sur la page
[pgvector n'est pas disponible](../troubleshooting/pgvector-not-available#install-pgvector).

## 1. Installer PostgreSQL et pgvector {#1-install-postgresql-and-pgvector}

| Plateforme | PostgreSQL | pgvector |
|---|---|---|
| Debian, Ubuntu | `sudo apt install postgresql-17` depuis le [dépôt APT de PostgreSQL](https://wiki.postgresql.org/wiki/Apt) | `sudo apt install postgresql-17-pgvector` |
| Red Hat, Rocky, Alma, Fedora | Le [dépôt Yum de PostgreSQL](https://www.postgresql.org/download/linux/redhat/) | `sudo dnf install pgvector_17` |
| Windows | Le programme d'installation EDB | Compilez-le avec les outils C++ de Visual Studio ([étapes](../troubleshooting/pgvector-not-available#windows-edb-installer)) |
| macOS | Homebrew ou Postgres.app | `brew install pgvector` ; Postgres.app l'inclut |
| Docker | L'image `pgvector/pgvector:pg17` (ou une autre version majeure) | Inclus ; la surcouche Compose de ContextIndex prépare tout ([Docker](./docker#postgresql-composereleasepostgresyaml)) |
| Service cloud géré | PostgreSQL 13+ du fournisseur | Activez l'extension `vector` dans les paramètres du fournisseur |

Remplacez `17` par votre version majeure. Toutes les versions à partir de 13 fonctionnent ; utilisez une version récente.

## 2. Créer les rôles {#2-create-the-roles}

Connectez-vous en tant que superutilisateur (par exemple avec `sudo -u postgres psql`) et exécutez :

```sql
-- The provisioning user: creates and owns the project databases and their schema. Not a superuser.
CREATE ROLE contextindex LOGIN CREATEDB PASSWORD 'choose-a-long-password';

-- Optional, recommended: the runtime user for all reads and writes. No CREATEDB.
CREATE ROLE contextindex_runtime LOGIN PASSWORD 'choose-another-long-password';

-- pgvector for every database created from now on (new databases are copies of template1).
\c template1
CREATE EXTENSION IF NOT EXISTS vector;
```

| Rôle | Privilèges | Utilisation |
|---|---|---|
| Utilisateur de provisionnement (`contextindex`) | `LOGIN CREATEDB` | Création des bases de données de projet, propriété de celles-ci, migration de leur schéma (schéma de connaissances, index HNSW par modèle d'embedding). Lorsque PostgreSQL sert de base de données de gestion, ce rôle en est également propriétaire. |
| Utilisateur d'exécution (`contextindex_runtime`, facultatif) | `LOGIN` uniquement | Toutes les lectures et écritures des bases de données de projet. Pour chaque nouvelle base de données de projet, ContextIndex lui accorde `CONNECT` (révoqué pour `PUBLIC`), `SELECT, INSERT, UPDATE, DELETE` sur les tables et `USAGE, SELECT` sur les séquences, également en tant que privilèges par défaut. Aucun DDL. |

Sans utilisateur d'exécution, l'utilisateur de provisionnement fait tout. Un superutilisateur peut également servir d'utilisateur de provisionnement, mais la vérification affiche alors
<span class="ci-ui">'postgres' est un superutilisateur (un rôle disposant uniquement de CREATEDB suffit et est plus sûr).</span> ContextIndex n'accorde jamais
`CREATEDB` ni de droits de superutilisateur à qui que ce soit.

## 3. Autoriser la connexion {#3-allow-the-connection}

Lorsque ContextIndex s'exécute sur une autre machine que PostgreSQL :

```ini title="postgresql.conf"
listen_addresses = '*'          # or the server's address
ssl = on                        # with ssl_cert_file and ssl_key_file
```

```text title="pg_hba.conf"
# TYPE   DATABASE  USER                               ADDRESS          METHOD
hostssl  all       contextindex,contextindex_runtime  10.0.0.20/32     scram-sha-256
```

`all` est nécessaire, car chaque projet crée une nouvelle base de données (`ci_…`), et les vérifications se connectent également à la base de données de maintenance
`postgres` et à `template1`. Rechargez ensuite PostgreSQL (`SELECT pg_reload_conf();`).

## 4. TLS {#4-tls}

| Mode | Signification |
|---|---|
| <span class="ci-ui" data-key="TlsRequire">Exiger</span> | Chiffré. Avec la validation du certificat <span class="ci-ui" data-key="ValidateFull">Autorité de certification et nom d'hôte</span> (par défaut), <span class="ci-ui" data-key="ValidateCa">Autorité de certification</span> ou <span class="ci-ui" data-key="ValidateNone">Aucune (chiffrement uniquement)</span>. |
| <span class="ci-ui" data-key="TlsPrefer">Préférer (TLS lorsqu'il est proposé)</span> | Chiffré lorsque le serveur propose TLS ; le certificat n'est pas validé. |
| <span class="ci-ui" data-key="TlsDisable">Désactiver (non chiffré)</span> | Sans TLS. Uniquement sur la même machine ou à l'intérieur d'un réseau Docker. |

Pour un certificat de serveur issu de votre propre autorité de certification, placez le certificat racine (`.crt`, `.pem` ou `.cer`) dans le
dossier `certificates` du [répertoire de données](../administration/data-directory) et sélectionnez-le comme <span class="ci-ui" data-key="RootCertificate">Certificat racine</span>. Sinon, le magasin de certificats de confiance du système d'exploitation est utilisé. La configuration au premier démarrage propose les trois modes avec une validation complète
par rapport au magasin de certificats de confiance du système d'exploitation ; un certificat racine peut être choisi ultérieurement sous Connexions aux bases de données.

## 5. Connecter ContextIndex {#5-connect-contextindex}

### Dans la configuration au premier démarrage {#in-the-first-run-setup}

Choisissez <span class="ci-ui" data-key="SetupUsePostgres">Utiliser PostgreSQL à la place</span>, saisissez l'hôte, le port, l'utilisateur de provisionnement, son mot de passe, le nom de la base de données
de gestion et le mode TLS, puis sélectionnez <span class="ci-ui" data-key="SetupUsePostgresSubmit">Tester et utiliser PostgreSQL</span>. Chaque champ et chaque vérification sont expliqués sur la page
[Configuration au premier démarrage](../getting-started/first-run-setup#postgresql).

### Par configuration {#by-configuration}

Pour les déploiements automatisés ou en conteneur, définissez la base de données de gestion dans l'environnement :

```bash
ContextIndex__Database__Provider=PostgreSql
ContextIndex__Database__ConnectionString="Host=db.example.org;Port=5432;Database=contextindex;Username=contextindex;Password=<password>;SSL Mode=VerifyFull;Maximum Pool Size=20"
```

La chaîne de connexion utilise le format Npgsql. Si la base de données n'existe pas, les migrations la créent au premier démarrage.
La configuration prend alors le pas sur la page de configuration au premier démarrage et sur Administration → Base de données. Conservez le mot de passe dans des variables d'environnement ou dans un
magasin de secrets, pas dans un fichier du dépôt. La CLI lit les mêmes variables d'environnement.

### Bases de données de projet : Connexions aux bases de données {#project-databases-database-connections}

Sous **Administration → Connexions aux bases de données**, l'unique connexion PostgreSQL de l'installation comporte les champs suivants :

| Champ | Valeur par défaut | Signification |
|---|---|---|
| <span class="ci-ui" data-key="HostOrIp">Nom d'hôte ou adresse IP</span> | – | Le serveur |
| <span class="ci-ui" data-key="Port">Port</span> | 5432 | 1 à 65535 |
| <span class="ci-ui" data-key="ProvisioningUser">Utilisateur de provisionnement</span> | – | <span class="ci-ui" data-key="ProvisioningUserHint">Nécessite CREATEDB ; possède les bases de données de projet et leur schéma.</span> |
| <span class="ci-ui" data-key="Password">Mot de passe</span> | – | <span class="ci-ui" data-key="PasswordRequiredHint">Stocké chiffré ; n'est plus jamais affiché.</span> Vide lors de la modification : le mot de passe enregistré est conservé. |
| <span class="ci-ui" data-key="RuntimeUser">Utilisateur d'exécution (recommandé)</span> | vide | <span class="ci-ui" data-key="RuntimeUserHint">Un rôle restreint sans CREATEDB pour toutes les lectures et écritures ; vide = l'utilisateur de provisionnement.</span> |
| <span class="ci-ui" data-key="RuntimePassword">Mot de passe d'exécution</span> | – | Activé lorsqu'un utilisateur d'exécution est saisi |
| <span class="ci-ui" data-key="TlsMode">Mode SSL/TLS</span> | Exiger | <span class="ci-ui" data-key="TlsModeHint">Exigez TLS pour les serveurs accessibles via un réseau.</span> |
| <span class="ci-ui" data-key="CertificateValidation">Validation du certificat</span> | Autorité de certification et nom d'hôte | Uniquement avec Exiger |
| <span class="ci-ui" data-key="RootCertificate">Certificat racine</span> | Magasin de certificats de confiance du système d'exploitation | Fichiers du dossier `certificates` |
| <span class="ci-ui" data-key="ConnectionTimeout">Délai de connexion</span> | 15 s | 1 à 300 s |
| <span class="ci-ui" data-key="MaintenanceDatabase">Base de données de maintenance</span> | `postgres` | <span class="ci-ui" data-key="MaintenanceDatabaseHint">Utilisée pour les vérifications au niveau du serveur et pour CREATE DATABASE (généralement postgres).</span> |

<span class="ci-ui" data-key="TestConnection">Tester la connexion</span> exécute onze vérifications et ne modifie rien sur le serveur. <span class="ci-ui" data-key="AllowProvisioningProbe">Autoriser un test de provisionnement</span> crée en plus une base de données temporaire `ci_probe_…`, active pgvector, utilise une table (en tant qu'utilisateur d'exécution)
et supprime ensuite cette base. <span class="ci-ui" data-key="SaveChanges">Enregistrer les modifications</span> (dans la barre d’enregistrement qui apparaît après une modification) effectue d'abord un test et refuse d'enregistrer un utilisateur de provisionnement sans CREATEDB.
Chaque vérification et chaque message avec sa solution : [Échec des vérifications de connexion à PostgreSQL](../troubleshooting/postgresql-connection). La page
elle-même : [Connexions aux bases de données](../administration/database-connections).

Choisissez ensuite PostgreSQL comme valeur par défaut pour les nouveaux projets dans la section *Nouveaux projets* de la même page, ou pour chaque projet dans l'assistant
de projet (<span class="ci-ui" data-key="KnowledgeDatabase">Base de connaissances</span>).

## Le budget de connexions {#the-connection-budget}

Chaque processus ContextIndex (l'hôte web, chaque commande CLI et chaque serveur MCP local) dispose de ses propres pools de connexions :

| Pool | Taille par défaut |
|---|---|
| Base de données de gestion | **Maximum Pool Size de 100**, la valeur par défaut de Npgsql, sauf si la chaîne de connexion en définit une |
| Bases de données de projet | `PostgresMaxOpenDatabases` (14) × (`PostgresMaxPoolSizePerDatabase` (5) + 1 pour le propriétaire du schéma avec un utilisateur d'exécution) = **84** par processus (70 sans utilisateur d'exécution) |

PostgreSQL accepte 100 connexions par défaut (`max_connections`), dont 3 réservées aux superutilisateurs. Plusieurs processus peuvent dépasser
cette limite ; les nouvelles connexions échouent alors avec `sorry, too many clients already`. Connexions aux bases de données affiche le pire cas de votre configuration dans la
section *Connexions* (<span class="ci-ui" data-key="DbConnBudgetExceeded">Le serveur peut manquer de connexions</span>), avec les modifications à apporter :

- définissez `Maximum Pool Size=20` (ou une valeur similaire) dans la chaîne de connexion de la base de données de gestion ;
- réduisez `ContextIndex:Storage:PostgresMaxPoolSizePerDatabase` ou `ContextIndex:Storage:PostgresMaxOpenDatabases` ;
- augmentez `max_connections` sur le serveur (la surcouche Docker Compose le définit à 200), ou placez un gestionnaire de pools tel que PgBouncer en amont ;
- exécutez moins de processus ContextIndex connectés au serveur en même temps.

## Mises à niveau et sauvegardes {#upgrades-and-backups}

- ContextIndex **ne sauvegarde pas les bases de données PostgreSQL**. Sauvegardez-les avec `pg_dump` (ou les sauvegardes ou la restauration à un instant donné
  de votre plateforme) : la base de données de gestion et chaque base de données de projet (`ci_…`).
- Par défaut, l'hôte web **refuse** de mettre à niveau le schéma d'une base de données PostgreSQL. Effectuez une sauvegarde, puis exécutez
  `contextindex migrate --confirm-backup` avec la nouvelle version. Consultez [Mise à niveau](./upgrading#postgresql-direct-installation-or-server).
- La **version 2 du schéma de connaissances** (recherche par mots-clés qui trouve et classe les résultats exactement comme SQLite) nécessite également cette mise à niveau confirmée :
  `contextindex migrate --confirm-backup`. Cette étape ajoute seulement deux colonnes ; les fragments existants sont renseignés en arrière-plan, et
  la recherche fonctionne pendant toute l'opération. Consultez [Recherche par mots-clés sur PostgreSQL](../administration/database#keyword-search-on-postgresql).
- Le trousseau de clés du répertoire de données déchiffre les mots de passe enregistrés : sauvegardez-le avec les exports de base de données. Consultez
  [Sauvegarde et restauration](./backup-and-restore#postgresql).

## Pages connexes {#related-pages}

- [pgvector n'est pas disponible](../troubleshooting/pgvector-not-available)
- [Échec des vérifications de connexion à PostgreSQL](../troubleshooting/postgresql-connection)
- [Docker et Docker Compose](./docker)
- [Connexions aux bases de données](../administration/database-connections) et [Base de données](../administration/database)
