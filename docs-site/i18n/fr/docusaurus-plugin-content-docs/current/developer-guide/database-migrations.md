---
title: "Migrations de base de données"
description: "Les deux schémas (gestion et connaissances), les migrations EF Core pour SQLite et PostgreSQL, l'historique enregistré des migrations, les étapes de mise à niveau du schéma de connaissances, les processus qui appliquent les migrations et les règles de modification d'un schéma."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex possède **deux schémas**, chacun existant pour **deux fournisseurs** (SQLite et PostgreSQL). Cette page s'adresse aux contributeurs qui modifient
l'un d'eux. La procédure de mise à niveau destinée aux exploitants est décrite dans [Mise à niveau](../installation/upgrading.md) et [`contextindex migrate`](../cli/migrate.md).

| Schéma | Emplacement | Gestion des versions | Code |
|---|---|---|---|
| **Schéma de gestion** | La base de données de gestion (utilisateurs, projets, exécutions, paramètres, OAuth, audit, …) | Migrations EF Core, un ensemble par fournisseur | `src/ContextIndex.Infrastructure/Persistence` (`ContextIndexDbContext`), `src/ContextIndex.Infrastructure.Sqlite/Migrations`, `src/ContextIndex.Infrastructure.PostgreSql/Migrations` |
| **Schéma de connaissances** | Chaque base de données de projet et les tables `kn_*` partagées de la base de données de gestion | `kn_meta.schema_version` et étapes de mise à niveau | `SqliteKnowledgeSchema`, `PostgresKnowledgeSchema`, leurs `…KnowledgeSchemaManager`, `KnowledgeSchemaVersion` (`src/ContextIndex.Infrastructure/Storage/ProjectStorageProvisioner.cs`) |

La version actuelle du schéma de connaissances est la version 5. Elle ajoute aux relations un identifiant facultatif de projet cible chez les deux fournisseurs. Les relations existantes conservent leurs règles de résolution. L'étape de la version 1 à la version 2 ajoute à PostgreSQL l'index de mots-clés avec la tokenisation et le BM25 du stockage SQLite
(`kn_chunks.search_vector`) ; les bases SQLite se contentent d'enregistrer la nouvelle version, sans sauvegarde, car rien d'autre ne change. L'étape de la version 2 à la
version 3 ajoute, pour les deux fournisseurs, deux index couvrants destinés aux statistiques des projets ; une étape qui n'ajoute que des index déclare
`RequiresBackup: false` : SQLite ne fait alors aucune copie de sauvegarde et PostgreSQL n'exige pas de sauvegarde confirmée. L'étape de la version 3 à la version 4 ajoute des index pour les recherches dans les grands projets : l'index classé des noms d'entité pour les deux fournisseurs, l'index de hachage des fragments de SQLite pour les recherches sémantiques filtrées et, là où l'extension `pg_trgm` peut être créée, l'index de trigrammes des noms d'entité de PostgreSQL (sans elle, l'étape réussit quand même). Le mécanisme est également couvert par des tests utilisant une étape de test (`KnowledgeSchemaUpgradeTests`).

## Qui applique les migrations {#who-applies-migrations}

`SchemaMigrator` (`src/ContextIndex.Infrastructure/Persistence/SchemaMigrator.cs`) est responsable du schéma de gestion. Exactement deux processus responsables
modifient un schéma :

| Processus | Nouvelle base de données vide | Schéma plus ancien | Schéma d'une version **plus récente** |
|---|---|---|---|
| Hôte web (`AutomaticUpgrade=Safe`, valeur par défaut) | créée | SQLite : mise à niveau après une sauvegarde vérifiée ; PostgreSQL : refus avec instructions | refus |
| Hôte web (`AutomaticUpgrade=Always`) | créée | mise à niveau (PostgreSQL sans sauvegarde ContextIndex, avec consignation dans les journaux) | refus |
| Hôte web (`AutomaticUpgrade=Never`) | refus | refus | refus |
| `contextindex migrate` | créée | SQLite : après une sauvegarde vérifiée (`--skip-backup` permet de l'omettre) ; PostgreSQL : nécessite `--confirm-backup` | refus |
| Autres commandes CLI | créée | refus (« exécutez `contextindex migrate` ») | refus |
| `contextindex mcp` (stdio) | refus | refus | refus |

Déroulement d'une mise à niveau :

1. L'état du schéma est lu : migrations appliquées, en attente et **inconnues**. Les migrations inconnues (écrites par une version plus récente de ContextIndex) arrêtent
   chaque processus avec un message indiquant la marche à suivre ; aucune rétrogradation n'est jamais tentée.
2. Un verrou interprocessus est acquis : sur SQLite, un fichier de verrouillage exclusif `<database file>.schema.lock` ; sur PostgreSQL, un verrou consultatif de session.
   Les autres processus attendent (`LockTimeoutSeconds`, valeur par défaut 120), puis constatent que le schéma est à jour. Le système d'exploitation ou le serveur
   libère le verrou lorsqu'un processus se termine brutalement.
3. SQLite : une copie cohérente est écrite avec `VACUUM INTO`, accompagnée de `keys/` et de `database.json`, dans
   `<backups>/<timestamp>-pre-upgrade-<version>/` (d'abord sous la forme `.partial`, puis renommée après vérification avec `PRAGMA integrity_check` et
   comparaison de l'historique des migrations). **Sans sauvegarde vérifiée, la mise à niveau n'est pas exécutée.**
4. Un verrou de migration EF Core laissé par une migration interrompue brutalement (`__EFMigrationsLock`) est supprimé ; cette opération est sûre, car l'étape 2 prouve
   qu'aucune autre migration n'est en cours.
5. Les migrations EF Core sont appliquées, chacune dans sa propre transaction, puis le résultat est vérifié.

Les bases de connaissances suivent les mêmes règles à leur ouverture : une valeur `kn_meta.schema_version` plus récente ou invalide rend uniquement le projet concerné
indisponible (les recherches le répertorient dans `failedProjects` ; la base de données n'est jamais modifiée). Une version plus ancienne n'est mise à niveau que par l'hôte web ou
`contextindex migrate` : les fichiers SQLite après une copie vérifiée avec `VACUUM INTO` dans `<data>/projects/backups/`, les bases de données PostgreSQL uniquement après
`--confirm-backup` (ou avec `AutomaticUpgrade=Always`). Chaque mise à niveau des connaissances s'exécute dans une seule transaction sous verrou ; une mise à niveau interrompue
laisse donc la version précédente intacte.

Les clés de configuration (`ContextIndex:Database:Migrations:AutomaticUpgrade`, `BackupDirectory`, `LockTimeoutSeconds`) sont répertoriées dans la
[référence de configuration](../administration/configuration-reference.mdx).

## Ajouter une migration au schéma de gestion {#adding-a-migration}

Toute modification du modèle EF Core nécessite une migration pour **les deux** fournisseurs. Chaque projet de fournisseur contient sa propre fabrique utilisée lors de la conception
(`SqliteDesignTimeFactory`, `PostgreSqlDesignTimeFactory`) ; le projet du fournisseur est donc aussi le projet de démarrage, et aucune base de données n'est
nécessaire pour créer une migration.

1. Restaurez les outils locaux une seule fois : `dotnet tool restore` (cette commande installe `dotnet-ef` 11.0.0 à partir de `dotnet-tools.json`).
2. Modifiez le modèle (`ContextIndexDbContext` et sa configuration des entités dans `ContextIndex.Infrastructure`).
3. Ajoutez la migration avec **le même nom** pour les deux fournisseurs :

   ```bash
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   Les fichiers sont placés dans le dossier `Migrations` du projet du fournisseur (migration, fichier de conception et instantané du modèle mis à jour). Les identifiants diffèrent
   de quelques secondes entre les fournisseurs (par exemple `20261122170304_UsageBuckets` et `20261122170337_UsageBuckets`) ; ce comportement est
   normal.
4. **Ajoutez l'en-tête de licence aux fichiers générés.** `dotnet ef` écrit la migration, son fichier designer et l'instantané du modèle sans cet en-tête, et la vérification de licence (`LicenceHeaderTests` et CI) échoue sinon. Exécutez le script d'en-têtes à la racine du dépôt ; il ajoute l'en-tête aux nouveaux fichiers et met à jour la plage d'années de l'instantané modifié :

   ```bash
   pwsh scripts/licence-headers.ps1
   # or: python3 tools/release/licence_headers.py
   ```

5. Vérifiez que les deux instantanés correspondent au modèle :

   ```bash
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   `dotnet ef migrations list --no-connect --project <provider project>` répertorie les migrations d'un fournisseur sans base de données.
6. **Enregistrez l'historique des migrations** (section suivante) et incluez le fichier `migration-history.json` dans le même commit que les migrations.
7. Exécutez les tests de mise à niveau (ci-dessous), également sur PostgreSQL (`CONTEXTINDEX_TEST_POSTGRES`, voir [Tests](./testing.md#postgresql-tests)).

### L'historique enregistré des migrations {#the-recorded-migration-history}

Les bases de données existantes ont été créées avec exactement le SQL des migrations publiées ; ce SQL ne doit donc jamais changer. `MigrationHistoryTests`
(`tests/ContextIndex.IntegrationTests/Upgrades`) génère le script SQL de chaque migration des deux fournisseurs, calcule son empreinte (SHA-256,
fins de ligne normalisées) et la compare à `tests/ContextIndex.IntegrationTests/TestData/migration-history.json` (clés telles que
`sqlite/20261118075619_InitialCreate` et `postgresql/20261118085251_InitialCreate`).

Une nouvelle migration fait échouer le test tant qu'elle n'est pas enregistrée :

```bash
# PowerShell: $env:CONTEXTINDEX_RECORD_MIGRATION_HISTORY = "1"
CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-class "*MigrationHistoryTests"
```

Lorsque la variable est définie, le test écrit les empreintes de toutes les migrations dans le fichier source
`tests/ContextIndex.IntegrationTests/TestData/migration-history.json` et est signalé comme ignoré avec le message
<span class="ci-msg">Recorded N migration hashes in …</span>. Exécutez-le à nouveau sans la variable : il doit réussir. Examinez le diff du
fichier JSON : seules les nouvelles entrées doivent apparaître.

Les messages du test et leur signification :

| Message | Cause | Solution |
|---|---|---|
| <span class="ci-msg">New migrations must be recorded (run the test once with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 and commit TestData/migration-history.json): …</span> | Une migration n'a pas encore d'empreinte enregistrée. | Enregistrez-la comme indiqué ci-dessus et incluez le fichier dans un commit. |
| <span class="ci-msg">The SQL of the released migration … changed. Released migrations must never change; add a new migration instead (an EF Core update that changes SQL generation needs a review, then re-record with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1).</span> | Une migration publiée a été modifiée, ou une mise à jour d'EF Core génère un SQL différent. | Annulez la modification et ajoutez une nouvelle migration. Après une mise à jour d'EF Core, examinez les différences du SQL avant de réenregistrer les empreintes. |
| <span class="ci-msg">The released migration … no longer exists. Released migrations must never be removed.</span> | Une migration publiée a été supprimée ou renommée. | Restaurez-la. |

Les informations de suivi propres à EF Core ne font pas partie de la comparaison : le script qui crée `__EFMigrationsHistory` et la version d'EF Core écrite
dans la ligne d'historique sont normalisés sous la forme utilisée lors de l'enregistrement des entrées (EF Core 10.0.15). Une mise à jour d'EF Core laisse donc les
entrées valides, tandis que toute modification du SQL propre à une migration fait toujours échouer le test. (Npgsql 11 protège l'instruction relative à la table d'historique par un bloc `DO` ;
les bases de données existantes possèdent déjà cette table.)

La même classe de tests vérifie que le DDL figé de la version 1 du schéma de connaissances (`SqliteKnowledgeSchema.V1`, `PostgresKnowledgeSchema.V1`,
`PostgresKnowledgeSchema.DropV1`) est identique, octet par octet, au texte publié, que les migrations `KnowledgeSchemaV1` contiennent la même
copie figée et que les deux fournisseurs concordent sur `KnowledgeSchemaVersion.Current` et le nombre d'étapes.

## Modifier le schéma de connaissances {#changing-the-knowledge-schema}

Le schéma de connaissances est défini directement en SQL propre à chaque fournisseur, et non par un modèle EF Core :

1. Ne modifiez jamais `SqliteKnowledgeSchema.V1` ni `PostgresKnowledgeSchema.V1` (figés, vérifiés par empreinte).
2. Ajoutez un `KnowledgeSchemaStep(FromVersion, Sql)` à `SqliteKnowledgeSchema.Steps` **et** à `PostgresKnowledgeSchema.Steps` (l'étape à
   l'indice *i* fait passer de la version *i*+1 à la version *i*+2).
3. Augmentez `KnowledgeSchemaVersion.Current`.

Les étapes s'exécutent dans une seule transaction par base de données, après la sauvegarde vérifiée décrite ci-dessus. Les tables de connaissances partagées de la base de données
de gestion sont mises à niveau par les mêmes étapes. Testez la mise à niveau avec `KnowledgeSchemaUpgradeTests` (cette classe couvre déjà le mécanisme avec une
étape de test : refus des versions plus récentes et invalides, processus responsables, sauvegarde, concurrence, atomicité).

## Règles de modification des schémas {#policy}

- **Ne modifiez, ne renommez, ne réordonnez et ne supprimez jamais une migration publiée.** Ajoutez-en une nouvelle.
- **Les migrations ne doivent pas faire référence à du code susceptible de changer ultérieurement.** Copiez le SQL dans la migration, comme le fait `KnowledgeSchemaV1` avec sa
  constante `FrozenV1` ; n'appelez pas les classes actuelles du schéma ni le modèle EF actuel depuis une migration.
- **Privilégiez les modifications additives et rétrocompatibles** (nouvelles tables, colonnes acceptant les valeurs nulles), afin qu'une mise à jour progressive (anciennes et nouvelles instances utilisant une même
  base de données pendant un moment) et un retour arrière rapide par restauration d'une sauvegarde restent possibles. Une version dont la migration n'est pas rétrocompatible le précise dans
  les notes de version ([CHANGELOG](https://github.com/context-index/ContextIndex/blob/main/CHANGELOG.md)).
- **Les migrations de données doivent être idempotentes** et ne doivent pas dépendre du modèle EF actuel.
- **Les deux fournisseurs, toujours.** Une modification pour un seul fournisseur est un bug ; les tests PostgreSQL s'exécutent en CI.
- **Règles de version.** Les nouvelles migrations sont autorisées dans une version MINOR ; une version PATCH ne peut contenir une migration que si elle corrige des problèmes de données ou
  de schéma ([Contributions et versions](./contributing.md#versioning)).
- **Aucune rétrogradation.** Chaque hôte refuse une base de données contenant des migrations ou une version du schéma de connaissances qu'il ne connaît pas. Revenir en arrière consiste à
  restaurer la sauvegarde effectuée avant la mise à niveau ([Mise à niveau](../installation/upgrading.md)).

## Tester les mises à niveau {#testing-upgrades}

| Classe de tests | Ce qu'elle vérifie |
|---|---|
| `MigrationHistoryTests` | Le SQL des migrations publiées et le DDL figé des connaissances ne changent jamais ; les nouvelles migrations sont enregistrées. |
| `ManagementSchemaUpgradeTests` | Une base de données SQLite contenant des données est mise à niveau depuis **chaque** migration antérieure ; une deuxième mise à niveau ne change rien ; les processus responsables de l'application des règles (hôte web, `migrate`, autres commandes, MCP stdio) ; `AutomaticUpgrade=Never` ; refus d'une base de données plus récente ; des processus concurrents appliquent les migrations exactement une fois ; un verrou détenu fait attendre les autres processus, qui finissent par abandonner ; une mise à niveau interrompue peut reprendre ; aucune mise à niveau sans sauvegarde accessible en écriture ; une sauvegarde restaure la base de données, le trousseau de clés et `database.json`, et détecte les altérations. |
| `PostgresManagementUpgradeTests` | Les règles de mise à niveau sur PostgreSQL (nécessite `CONTEXTINDEX_TEST_POSTGRES`). |
| `KnowledgeSchemaUpgradeTests` | Les versions du schéma de connaissances des bases de données de projet et des tables partagées (avec une étape de test). |

Lorsqu'une nouvelle table doit conserver ses données au fil des mises à niveau, étendez `UpgradeTestHost.PopulateAsync`
(`tests/ContextIndex.IntegrationTests/Upgrades/UpgradeTestHost.cs`) : les tests de mise à niveau la remplissent alors à chaque migration antérieure et vérifient
son contenu ensuite.

## Pages connexes {#related-pages}

- [`contextindex migrate`](../cli/migrate.md) et [`contextindex backup`](../cli/backup.md)
- [Mise à niveau](../installation/upgrading.md)
- [Architecture : stockage](./architecture.md#storage)
- [Tests](./testing.md)
