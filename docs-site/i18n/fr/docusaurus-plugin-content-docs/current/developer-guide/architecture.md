---
title: "Architecture"
description: "Le monolithe modulaire : les projets et leurs dépendances, le routage du stockage, le pipeline d'indexation, la recherche et le graphe, l'environnement d'exécution du chat, MCP, l'API HTTP et l'hôte des plugins."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex est un **monolithe modulaire** de type Clean Architecture : un SDK de plugins et un noyau de domaine sans dépendances, des modules
applicatifs aux frontières claires, une infrastructure propre à chaque fournisseur et des hôtes légers. Les modules s'appellent directement et communiquent par
des événements de domaine au sein du processus : le produit se déploie donc en un seul processus, mais pourrait être scindé ultérieurement.

Cette page sert de guide aux nouveaux développeurs. Les écrans sont décrits dans le [guide utilisateur](../user-guide/index.md), les paramètres dans
[Administration](../administration/index.md) ; cette page explique comment les éléments s'articulent et où se trouve le code.

## Les projets {#the-projects}

Chaque projet applicatif cible **.NET 11** (`net11.0`, `Directory.Build.props` ; version du SDK fixée par `global.json`). Le SDK de plugins, les
utilitaires de licence, l'outil de développement de plugins et les exemples de plugins se compilent aussi pour `net10.0`, afin que les plugins destinés à la version précédente de .NET
continuent à se compiler.

| Projet | Couche | Responsabilité |
|---|---|---|
| `ContextIndex.Plugins.Sdk` | Contrats | Contrats des plugins (analyseurs, parseurs de diagrammes, connecteurs de sources, fournisseurs d'embeddings, placement des modèles), modèle d'analyse, manifeste, SemVer. Aucune dépendance. |
| `ContextIndex.Plugins.Licensing` | Contrats | Utilitaires pour les plugins sous licence (fichiers de licence, signatures, protection contre le recul de l'horloge). |
| `ContextIndex.Core` | Domaine | Modèle de domaine, ports (interfaces telles que `IKnowledgeIndexReader`), événements de domaine, version du produit (`ProductInfo`), parseur du journal des modifications. Transmet les contrats des plugins au SDK. |
| `ContextIndex.Analyzers` | Domaine | Analyseurs intégrés : Markdown, texte, HTML/SVG, Mermaid, SQL, C# (Roslyn), Dart, analyseur Tree-sitter et son graphe d'appels, analyseur structurel de code, configuration et manifestes de compilation ([Analyseurs et langages](./analyzers.md)). |
| `ContextIndex.Modules.Projects` | Module | Projets, dossiers sources, liens entre projets : validation, audit, événements. |
| `ContextIndex.Modules.Indexing` | Module | Pipeline d'indexation, détection des modifications, registre des analyseurs, composant de liaison, embeddings, coordinateur (file d'attente et planificateur). |
| `ContextIndex.Modules.Knowledge` | Module | Recherche, documents, hiérarchie, parcours du graphe, analyse d'impact, tables, explorateur de graphes. |
| `ContextIndex.Modules.Identity` | Module | Utilisateurs, rôles, autorisations sur les projets, clés d'API, périmètres d'accès, audit, configuration au premier démarrage. |
| `ContextIndex.Modules.Reports` | Module | Métriques d'utilisation, statistiques, rapports HTML et PDF. |
| `ContextIndex.Modules.Monitoring` | Module | Moniteur de ressources, analyse des requêtes et de MCP, journaux d'indexation, qualité de la recherche, alertes, agrégations. |
| `ContextIndex.Modules.Chat` | Module | Chat IA : conversations, pipeline RAG, outils de projet, recherche web, environnement d'exécution partagé des modèles, catalogue de modèles. |
| `ContextIndex.Modules.Notifications` | Module | Catalogue d'événements, abonnements et autorisations, distributeur de la boîte d'envoi, canaux e-mail, Telegram, webhook et intégrés à l'application. |
| `ContextIndex.Modules.ClientSync` | Module | Agent client : appareils, codes d'inscription, projets personnels, sources client et sessions de synchronisation (schéma), la stratégie de l'agent client et l'avis aux administrateurs. |
| `ContextIndex.Infrastructure` | Infrastructure | Contexte EF Core et base de données de gestion, paramètres, diffuseur d'événements, Git, connecteurs, fournisseurs d'embeddings, environnement d'exécution des plugins, routage du stockage, implémentations des points de terminaison du chat, mises à jour, statistiques d'utilisation. |
| `ContextIndex.Infrastructure.Sqlite` | Infrastructure | SQLite : stockage des connaissances (FTS5, recherche vectorielle SIMD au sein du processus) et migrations EF Core du fournisseur SQLite. |
| `ContextIndex.Infrastructure.PostgreSql` | Infrastructure | PostgreSQL : stockage des connaissances (`tsvector`, pgvector HNSW), connecteur au serveur et migrations EF Core du fournisseur PostgreSQL. |
| `ContextIndex.Infrastructure.LlamaCpp` | Infrastructure | Modèles de chat GGUF locaux avec llama.cpp via LLamaSharp ; l'environnement d'exécution natif est chargé à la première génération, jamais au démarrage. |
| `ContextIndex.Api` | Partie d'hôte | API HTTP versionnée (API minimales) et son document OpenAPI ([API HTTP](../http-api/index.md)). |
| `ContextIndex.Mcp` | Partie d'hôte | Outils MCP en lecture seule (`KnowledgeTools`), utilisés par les deux transports ([MCP](../mcp/index.md)). |
| `ContextIndex.Web` | Hôte | Interface Blazor Server, API, point de terminaison MCP distant, authentification, traitements en arrière-plan. |
| `ContextIndex.Cli` | Hôte | Outil en ligne de commande : serveur MCP stdio, indexation sans interface, administration ([Référence de la CLI](../cli/index.md)). |
| `ContextIndex.AppHost` | Hôte | Orchestration .NET Aspire facultative ([Exécuter depuis Visual Studio](./visual-studio#contextindexapphost-net-aspire)). |

### Dépendances entre projets {#project-dependencies}

Les flèches représentent des références `ProjectReference`. Les modules dépendent uniquement de Core et des modules situés en dessous d'eux ; l'infrastructure implémente les ports et
assemble les modules ; les hôtes assemblent uniquement l'infrastructure.

```mermaid
flowchart TD
    Web[ContextIndex.Web] --> Api[ContextIndex.Api]
    Web --> Mcp[ContextIndex.Mcp]
    Web --> Llama[Infrastructure.LlamaCpp]
    Web --> Sqlite[Infrastructure.Sqlite]
    Web --> Pg[Infrastructure.PostgreSql]
    Web --> Analyzers[ContextIndex.Analyzers]
    Cli[ContextIndex.Cli] --> Mcp
    Cli --> Sqlite
    Cli --> Pg
    Cli --> Analyzers
    Api --> Infra[ContextIndex.Infrastructure]
    Mcp --> Infra
    Sqlite --> Infra
    Pg --> Infra
    Llama --> Chat
    Infra --> Projects[Modules.Projects]
    Infra --> Indexing[Modules.Indexing]
    Infra --> Knowledge[Modules.Knowledge]
    Infra --> Identity[Modules.Identity]
    Infra --> Reports[Modules.Reports]
    Infra --> Monitoring[Modules.Monitoring]
    Infra --> Chat[Modules.Chat]
    Infra --> Notifications[Modules.Notifications]
    Infra --> ClientSync[Modules.ClientSync]
    Infra --> Licensing[Plugins.Licensing]
    Chat --> Knowledge
    Knowledge --> Indexing
    Monitoring --> Knowledge
    Monitoring --> Reports
    Reports --> Indexing
    Notifications --> Identity
    Indexing --> Projects
    Identity --> Projects
    ClientSync --> Projects
    Projects --> Core[ContextIndex.Core]
    Analyzers --> Core
    Core --> Sdk[ContextIndex.Plugins.Sdk]
    Licensing --> Sdk
```

Règles qui préservent cette organisation (également dans [Contribuer](./contributing.md#code-guidelines)) :

- Core n'a aucune dépendance hormis le SDK ; les modules dépendent des ports de Core ; l'infrastructure les implémente.
- `ContextIndex.UnitTests` contient les tests des analyseurs et ne doit pas référencer EF Core : les tests de l'analyseur C# reposent sur l'impossibilité
  de résoudre les types EF Core ([Tests](./testing.md#the-four-suites)).
- Aucune écriture n'est effectuée dans les sources indexées : seules les bases de données propres à ContextIndex sont modifiées.

## Hôtes et composition {#hosts-and-composition}

Les trois hôtes appellent la même racine de composition, `AddContextIndex` (`src/ContextIndex.Infrastructure/DependencyInjection.cs`), avec un
type d'hôte (`ContextIndexHostKind`) :

| Type d'hôte | Processus | Éléments assemblés |
|---|---|---|
| `Web` | `ContextIndex.Web` | Tous les éléments, ainsi que les services en arrière-plan (ci-dessous). |
| `Cli` | `contextindex <command>` | Les modules au sein du processus, **sans** planification en arrière-plan : `contextindex index` exécute directement le pipeline. |
| `McpStdio` | `contextindex mcp` | Consultation en lecture seule. Le serveur MCP local ne crée ni ne met à niveau de schéma ([Migrations de bases de données](./database-migrations.md#who-applies-migrations)). |

### Traitements en arrière-plan dans l'hôte web {#background-work-in-the-web-host}

Seul l'hôte web exécute des services hébergés :

| Service | Rôle |
|---|---|
| `IndexingCoordinator` | File d'attente d'indexation persistante (enregistrée sous forme d'exécutions), regroupement des demandes, planificateur à intervalles, observateurs du système de fichiers avec temporisation, reprise des exécutions interrompues au démarrage. Lance deux exécutions d'indexation simultanément par défaut (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`, au maximum 16) : les projets ont leurs propres bases de données, ce qui permet d'indexer différents projets en parallèle. |
| `StorageJobRunner` | Déplacement d'un projet vers une autre base de données et tâches de réindexation. |
| `DatabaseConnectorHealthMonitor`, `FirstRunConnectorImport` | État de la connexion PostgreSQL enregistrée ; import d'une connexion fournie lors de la configuration au premier démarrage. |
| `NotificationDispatcher` | Boîte d'envoi persistante `ci_notification_deliveries` avec nouvelles tentatives et délais d'attente progressifs. |
| `ResourceMonitor`, `AlertEvaluator`, `MetricRollupService`, `TelemetryFlushService` | Ressources système, alertes, agrégations de métriques et télémétrie des requêtes et de MCP. |
| `UsageFlushService`, `UsageStatisticsBackgroundService` | Métriques d'utilisation ; statistiques d'utilisation anonymes. |
| `ChatRuntimeMaintenanceService`, `ModelEventFlushService` | Économie d'énergie et maintenance des modèles de chat chargés ; journal des événements des modèles. |
| `UpdateCheckBackgroundService` | Vérification facultative des mises à jour. |
| `MaintenanceService` | Maintenance quotidienne de la rétention. |
| `PluginAuditFlushService`, `ServiceLifecycleNotifier` | Événements des plugins enregistrés avant que la base de données soit prête ; notifications de démarrage et d'arrêt du service. |

### Événements de domaine {#domain-events}

`ContextIndex.Core.Events` définit les événements internes au processus (`IndexRunQueued`, `IndexRunStarted`, `IndexRunProgressed`,
`IndexRunCompleted`, `ProjectChanged`, `SettingsChanged`, `ModelInstalled`) et le diffuseur `IDomainEventPublisher`. Les gestionnaires
implémentent `IDomainEventHandler<TEvent>` et sont enregistrés dans la méthode `Add…Module` du module ; leurs échecs sont consignés dans les journaux et ne
remontent jamais au diffuseur. Par exemple, le coordinateur d'indexation traite `ProjectChanged` et `SettingsChanged` pour replanifier les projets.

### Blazor Server et le répartiteur du circuit {#blazor-server-and-the-circuit-dispatcher}

L'interface interactive utilise Blazor Server. Le répartiteur d'un circuit traite ses événements, ses rendus et ses navigations un par un, et
Microsoft.Data.Sqlite, EF Core sur SQLite et l'inférence ONNX exécutent les traitements « async » de manière synchrone : une requête lente sur le répartiteur retarderait donc
chaque clic de cet utilisateur. Les pages n'exécutent donc jamais les traitements des services sur le répartiteur :

- Les pages dérivent de `AppComponentBase` et appellent les services via `QueryAsync` / `ExecuteAsync` (avec une limite d'opérations par utilisateur) ou
  `WithServicesAsync` / `InBackgroundAsync`. Elles exécutent le traitement sur le pool de threads (`CircuitWork`) et cessent de l'attendre lorsque l'utilisateur
  quitte la page ; les résultats sont affectés après le `await`, de retour sur le répartiteur.
- La recherche globale de la barre supérieure (`ContextIndex.Web.QuickSearch`) exécute ses groupes de la même manière, avec un jeton d'annulation par
  frappe, de sorte qu'une requête remplacée s'arrête immédiatement (sur SQLite via `sqlite3_interrupt`).

## Stockage : une base de données de gestion, une base de données par projet {#storage}

Une **base de données de gestion** (SQLite ou PostgreSQL, une par installation) contient les utilisateurs, rôles, autorisations, clés d'API, données OAuth
(OpenIddict), projets, dossiers sources, liens entre projets, exécutions d'indexation, diagnostics, données d'audit et d'utilisation, paramètres, approbations de plugins,
profil du connecteur de base de données, affectations des bases de données aux projets et tâches de stockage. Son schéma est versionné par les migrations EF Core
([Migrations de bases de données](./database-migrations.md)).

Les **connaissances d'un projet** (documents, fragments, sections, entités, relations, vecteurs) résident dans une base de données par projet : un fichier SQLite géré
dans `<data>/projects`, ou une base de données PostgreSQL provisionnée via l'unique connexion PostgreSQL enregistrée. Les projets créés
avant l'introduction des bases de données par projet, ainsi que les installations en mode de compatibilité (`ContextIndex:Storage:AllowSharedStorage`), utilisent les tables de connaissances
partagées (`kn_*`) de la base de données de gestion. Les tables de connaissances ont leur propre version de schéma (`kn_meta.schema_version`).

```mermaid
flowchart LR
    Modules["Modules<br/>(search, graph, chat, MCP, API)"] -->|IKnowledgeIndexReader / Writer| Router[KnowledgeStoreRouter]
    Router -->|project id: active database| Pool[KnowledgeStorePool]
    Router -->|id: storage slot| Pool
    Pool --> S1[("SQLite file<br/>data/projects/docs-8f4c1c76.db")]
    Pool --> P1[("PostgreSQL database<br/>ci_orders_3f2a9c1b07")]
    Pool --> Shared[("Shared kn_* tables<br/>in the management database")]
```

- **`KnowledgeStoreRouter`** est l'unique stockage logique visible par les modules (`IKnowledgeIndexReader` / `IKnowledgeIndexWriter`). Les appels ciblant un projet
  sont dirigés vers sa base de données **active** ; les appels par identifiant sont routés selon l'emplacement de stockage encodé dans l'identifiant ; les lectures portant sur plusieurs projets sont réparties
  entre les bases de données des projets avec une concurrence limitée. Les lignes renvoyées proviennent toujours de la base de données active d'un projet : les copies obsolètes
  laissées dans une autre base de données sont donc masquées.
- **Fusion des classements.** Les listes dont les scores sont comparables (même moteur de recherche en texte intégral, ou similarité cosinus du même modèle d'embedding)
  sont fusionnées par score ; les listes de recherche par mots-clés provenant de plusieurs bases de données d'un même moteur sont d'abord réévaluées à l'aide de statistiques couvrant tout le corpus (IDF à l'échelle du corpus,
  longueurs des fragments renormalisées). Les deux moteurs calculent le BM25 de FTS5 sur les mêmes tokens (version 2 du schéma de connaissances), de sorte que les listes de mots-clés de SQLite et
  PostgreSQL produisent les mêmes classements ; les listes aux échelles différentes (recherche par mots-clés et recherche sémantique, modèles d'embedding différents) sont fusionnées selon
  le rang (fusion par rang réciproque). Les bases de données défaillantes ou lentes sont signalées par projet (`failedProjects`) et ignorées.
- **`KnowledgeStorePool`** ouvre les bases de données des projets à la demande (le schéma est vérifié une fois par processus), les partage entre les appelants,
  les ferme après `ContextIndex:Storage:IdleCloseMinutes` (10 par défaut) sans utilisation et ferme les moins récemment utilisées au-delà de
  `ContextIndex:Storage:MaxOpenDatabases` (64 par défaut). La fermeture libère les connexions du pool, les caches et les instantanés vectoriels SQLite en mémoire ; une base de données n'est jamais fermée
  tant qu'elle fait l'objet d'un bail. Pour PostgreSQL, les connexions inactives des bases de données inactives sont fermées lorsque le budget de connexions est dépassé.
- **Les identifiants de connaissances** portent l'emplacement de la base de données dans les bits de poids fort : `id = slot × 2^40 + local id`. Les tables partagées occupent l'emplacement 0 (les identifiants des
  anciennes installations ne changent pas), les bases de données dédiées utilisent les emplacements 1–8191, et les identifiants restent inférieurs à 2^53 (représentation exacte en JavaScript et JSON).
  Après le déplacement d'un projet vers une autre base de données, ses identifiants changent ; les chemins et les clés d'entités restent identiques, les clients citent donc `project/source/path:lines` ou
  les clés d'entités (`KnowledgeIds.cs`).
- **SQLite** utilise WAL, `busy_timeout`, les lectures par projection en mémoire et un seul composant d'écriture au sein du processus par fichier, ce qui permet d'indexer différents projets en parallèle.
  **PostgreSQL** utilise un `tsvector` avec les tokens de FTS5 (`kn_chunks.search_vector`, écrit par `PostgresFullText`, index GIN) classé avec
  le BM25 de FTS5, ainsi que pgvector avec un index HNSW par modèle d'embedding
  ([Recherche par mots-clés sur PostgreSQL](../administration/database.mdx#keyword-search-on-postgresql)).

Le choix entre les deux, la connexion, le provisionnement et le déplacement des projets relèvent de l'administration :
[Base de données](../administration/database.mdx) et [Connexions aux bases de données](../administration/database-connections.mdx).

## Le pipeline d'indexation {#the-indexing-pipeline}

`IndexingPipeline` (`ContextIndex.Modules.Indexing/Pipeline`) transforme les fichiers des dossiers sources d'un projet en connaissances. Un
bail par projet (`ProjectIndexLease`) garantit qu'un projet n'est indexé que par une seule exécution à la fois, y compris entre l'hôte web et la CLI.

```mermaid
flowchart LR
    A[Connector<br/>lists files] --> B[Change detection<br/>blob id, size and mtime, SHA-256]
    B --> C[Analyzers<br/>content, fragment, corpus]
    C --> D[Storage<br/>atomic replace per document]
    D --> E[Linker<br/>resolve relation targets]
    E --> F[Embeddings<br/>missing vectors per model]
    F --> G[(Project database)]
```

1. **Sources.** Un connecteur répertorie les fichiers d'un dossier : un arbre de travail Git (`git ls-files`, respecte `.gitignore`, signale les fichiers non commités,
   prend en charge les worktrees liés), une référence Git ou un miroir privé d'un dépôt distant (lit les blobs commités, jamais l'arbre
   de travail) ou le système de fichiers ordinaire (`.gitignore` analysé). La sélection des fichiers (`FileSelection/FileFilter.cs`) applique les listes d'extensions, les
   exclusions et les règles relatives aux fichiers contenant des secrets.
2. **Détection des modifications.** Les identifiants de blobs Git ou la taille et la date de modification permettent d'ignorer les fichiers inchangés ; un SHA-256 du contenu confirme une modification. Les fichiers
   supprimés ne sont retirés qu'après une analyse complète ; les renommages sont détectés par le hachage du contenu (leurs embeddings sont réutilisés).
3. **Analyse.** Les analyseurs applicables s'exécutent de manière isolée, avec des délais d'expiration et un disjoncteur. Les blocs de code délimités et les blocs HTML de la
   documentation sont dirigés vers les analyseurs de fragments (SQL, Mermaid, HTML). Les analyseurs de corpus (C# avec Roslyn, manifestes de compilation) ont accès à un dossier
   entier. Chaque analyseur signale des entités, des relations avec leur certitude, des sections et des fragments avec des plages de lignes exactes. Les langages dotés d'une
   grammaire Tree-sitter (TypeScript, Python, Java, Go, Rust, C/C++, ...) sont traités par l'analyseur `tree-sitter` et leurs appels entre
   fichiers par l'analyseur de corpus `tree-sitter-calls` ; les autres langages (Kotlin, Swift, PowerShell, ...) par l'analyseur structurel `code`,
   qui sert aussi de solution de repli à l'analyseur Tree-sitter, et les formats de configuration par l'analyseur `config`. La version de l'analyseur
   fait partie de l'empreinte de chaque document : une nouvelle version de l'analyseur entraîne donc une nouvelle analyse de ses fichiers. Détails :
   [Analyseurs et langages](./analyzers.md).
4. **Stockage.** Un document, avec ses fragments, ses sections et ses faits, est remplacé de manière atomique. Les faits sont délimités par origine (`file`,
   `corpus:<analyzer>`, `linker:mentions`).
5. **Liaison** (`KnowledgeLinker`, `EntityResolver`). Les cibles des relations sont résolues au sein du projet et de ses projets liés : clé
   exacte, puis nom unique (`resolution: name`), sinon `ambiguous`, `unresolved` ou `external`. Les relations potentielles (mentions textuelles,
   libellés de diagrammes) sont ajoutées comme *déduites*.
6. **Embeddings** (`EmbeddingIndexer`). Les vecteurs manquants sont calculés par couple (modèle, hachage du texte) ; des modèles différents ne partagent jamais le même espace
   vectoriel, et les embeddings d'un texte inchangé ne sont jamais recalculés. Le fournisseur ONNX intégré effectue l'inférence sur chaque texte sans remplissage (taille de lot 1), avec des
   opérateurs monothreads, et traite simultanément un texte par cœur physique sur une session partagée : les vecteurs ne dépendent donc pas des
   textes regroupés dans un même appel et sont reproductibles ; une requête de recherche pendant l'indexation n'attend pas le lot d'indexation.

Les nouvelles tentatives (`RetryPolicy`), l'annulation, la progression (`IndexProgressTracker`, l'événement `IndexRunProgressed`) et les diagnostics par fichier font partie
du pipeline ; le budget CPU de l'indexation en limite le débit (`IIndexingThrottle`).

### L'analyseur de corpus C# incrémental {#the-incremental-c-corpus-analyzer}

L'analyseur de corpus C# est incrémental (`IIncrementalCorpusAnalyzer`). Il compile toujours tous les fichiers du dossier, mais après une modification, il
n'extrait à nouveau les faits que pour les fichiers modifiés et ceux qui nomment une déclaration modifiée :

- Il compare la **surface de déclaration** précédente et actuelle (signatures, attributs, initialiseurs de champs ; sans les corps, commentaires ni
  espaces). Une modification limitée au corps ne réanalyse que le fichier modifié ; le renommage, le changement de type ou la suppression d'un membre entraîne aussi la réanalyse de chaque fichier qui
  mentionne son nom, de sorte que les appelants perdent leurs relations d'appel ou que celles-ci sont déplacées.
- Les modifications dont l'effet ne peut pas être suivi par nom déclenchent une analyse complète : types de base, opérateurs, indexeurs et délégués, directives using globales,
  membres liés par des motifs du langage (`GetEnumerator`, `Deconstruct`, opérateurs de requête, …), modifications de l'en-tête de types dont d'autres types
  dérivent, et modifications touchant plus de la moitié des fichiers.
- Les faits EF Core (entités, correspondances `ToTable` / `[Table]`) sont conservés par fichier dans l'état de l'analyseur (`kn_meta`, clé
  `corpus-state:<analyzer>:<folder>`) ; lorsqu'ils changent, les fichiers qui les déclarent et tous les DbContexts sont réanalysés. L'état est effacé
  pendant l'écriture des faits et lorsqu'une analyse échoue, de sorte qu'une exécution interrompue est suivie d'une analyse complète ; une reconstruction complète l'ignore.

La sélection par nom est une approximation prudente, dont les résultats sont comparés à ceux d'analyses complètes dans les tests, et non une preuve ; une
reconstruction complète redéduit l'ensemble des faits. Les diagnostics des fichiers qui ne sont pas réanalysés ne sont pas signalés à nouveau.

## Le modèle de connaissances {#the-knowledge-model}

- **Les clés d'entités** sont normalisées et stables par projet : `table:sales.orders`, `column:sales.orders.customerid`,
  `type:myapp.orders.orderservice`, `method:myapp.orders.orderservice.save(order)`, `endpoint:get /api/orders/{id}`,
  `document:docs/orders.md`, `section:docs/orders.md#l12`. Les références par nom uniquement utilisent `any:<name>`.
- **La certitude** est associée à chaque définition d'entité et à chaque relation, et son niveau n'est jamais relevé : `verified` (parseur ou compilateur),
  `documented` (indiqué dans la documentation), `inferred` (potentiel, fondé sur le nom ; uniquement sur demande), `unknown`. Le DDL d'un fichier `.sql` dans un
  dossier de code est *vérifié* ; le DDL dans la documentation est *documenté*. Par défaut, la consultation inclut les faits vérifiés et documentés ; les faits déduits
  nécessitent `includeInferred=true` et sont signalés comme tels.
- **Provenance** : projet, dossier source, chemin, plage de lignes, branche et commit Git, et présence éventuelle de modifications non commitées dans le fichier.

## Recherche et récupération {#search-and-retrieval}

La recherche par mots-clés (FTS5 sur SQLite, `tsvector` sur PostgreSQL) et la recherche sémantique (un parcours SIMD exact d'instantanés vectoriels en mémoire sur
SQLite, pgvector sur PostgreSQL) s'exécutent dans la base de données de chaque projet. Le mode hybride combine les deux listes par fusion des rangs réciproques. Lorsque la requête
nomme un symbole défini par un fichier source présent parmi les résultats (son nom de fichier ou une entité indexée), les résultats provenant des fichiers de test perdent une part faible et
configurable de leur score (*Paramètres → Valeurs par défaut de la recherche → Pénalité des fichiers de test*, 10 % par défaut, 0 = désactivée), afin que la définition soit classée
avant ses tests ; les requêtes portant sur les tests ne sont pas affectées (`TestFiles`, [Les définitions avant leurs tests](../user-guide/search.mdx#definitions-before-tests)).
Les résultats sont regroupés par document et paginés ; entre projets, le routeur fusionne les classements de chaque base de données comme décrit [plus haut](#storage). Les requêtes
sur le graphe (dépendances, analyse d'impact, relations entre entités) parcourent les relations résolues avec des filtres de certitude, en largeur d'abord, avec
des limites de profondeur et de nombre de nœuds.

### L'explorateur de graphes {#the-graph-explorer}

L'explorateur (`/graph` dans l'interface, `/api/v1/graph/explorer/…`, les outils MCP `get_architecture_map`, `get_file_dependencies` et
`get_cross_project_map`) est construit uniquement à partir de faits indexés et étayés par les sources. Ses vues sont décrites dans le guide utilisateur
([Explorateur de graphes](../user-guide/graph-explorer.mdx)) ; voici son fonctionnement interne :

- **Les identifiants des nœuds** sont qualifiés par projet et stables : `e:{project}|{entity key}` (entités), `f:{project}/{source}/{path}` (fichiers), `d:…`
  (répertoires), `s:…` (dossiers sources), `m:…` (modules), `p:{project}` (projets). Les entités de projets différents ne sont jamais fusionnées,
  même lorsqu'elles partagent une clé. Une relation ne sort d'un projet que si le résolveur de liens l'a résolue au moyen d'un lien de projet configuré ;
  les relations résolues entre projets **uniquement par leur nom** sont signalées comme déduites, et les extrémités ayant exactement la même clé dans deux projets
  reliés par un lien *dépend de* apparaissent sous la forme d'une arête `implemented_by` déduite (résolution `link-key`).
- **Les rôles architecturaux** portent un `roleCertainty` : *vérifié* lorsqu'un type de base résolu par le compilateur prouve le rôle (`BackgroundService`,
  `IHostedService`, `DbContext`, `ControllerBase`, `Hub` de SignalR) ou que le type expose un point de terminaison, *documenté* pour les catégories déclarées dans
  la documentation, *déduit* pour les conventions de nommage (`…Service`, `…Repository`, `…Client`, `Program`, `main`). Les limites des modules correspondent aux
  dossiers de premier niveau (déduites).
- **Autorisation.** L'accès à chaque projet demandé est autorisé individuellement, et les données sont lues dans sa propre base de données ; les relations vers des projets que
  l'appelant ne peut pas lire apparaissent comme des références non résolues. Les projets en échec sont répertoriés dans `failedProjects` ; le reste est tout de même renvoyé.
- **Limites.** `depth`, `maxNodes` (150 par défaut, au plus la limite configurée de nœuds du graphe) et `maxEdges` (quatre par nœud par défaut) sont plafonnés
  par les limites du graphe définies dans les paramètres ; au plus 40 nœuds sont développés par requête. Pour chaque requête, le graphe des fichiers répertorie au plus 20 000 fichiers et
  analyse les dépendances d'au plus 600 d'entre eux ; chaque vue lit au plus 30 000 clés d'entités et 60 000 lignes de relations ; la carte d'architecture
  conserve au plus 400 composants par projet. Lorsqu'une limite est atteinte, le résultat le signale (`truncated`, `omittedNodes`, `omittedEdges`,
  `scanLimitReached`, notes).
- **Sans état et avec mise en cache.** La requête contient l'état complet de la vue (les liens sont partageables). Les cycles sont détectés sur le graphe
  renvoyé (composantes fortement connexes, jusqu'à 20 répertoriées, arêtes marquées `inCycle`). Les résultats complets sont mis en cache pendant 90 secondes par
  appelant, projets accessibles en lecture, requête et génération de connaissances ; les résultats partiels et la carte inter-projets ne sont pas mis en cache.
- **Canevas.** Cytoscape.js (MIT), hébergé localement sous `wwwroot/lib/cytoscape`, avec une disposition déterministe. La vue tabulaire constitue
  l'alternative accessible complète et remplace le canevas en dessous de 720 px.

`tests/ContextIndex.IntegrationTests/Performance/GraphExplorerPerformanceTests.cs` vérifie chaque vue à l'aide d'un projet synthétique de
4 000 fichiers (4 000 classes, 20 000 méthodes, 40 000 appels).

## L'environnement d'exécution du chat {#the-chat-runtime}

Le chat IA facultatif (désactivé par défaut) se trouve dans `ContextIndex.Modules.Chat`. Son fonctionnement pour l'utilisateur est décrit dans
[Chat IA](../user-guide/ai-chat.mdx) et [Modèles d'IA locaux](../user-guide/local-ai-models).

```mermaid
flowchart LR
    Q[Question] --> Scope[Scope and model<br/>permissions re-checked]
    Scope --> Ev[EvidenceRetriever<br/>hybrid search, P1 ...]
    Scope --> Tools[Project tools<br/>D1, D2 ...]
    Scope --> Web[Web search<br/>W1 ..., optional]
    Ev --> Prompt[PromptBuilder]
    Tools --> Prompt
    Web --> Prompt
    Prompt --> Rt[ChatModelRuntime<br/>slots, queues, residency]
    Rt --> L[LlamaCppChatBackend]
    Rt --> O[Ollama and OpenAI-compatible<br/>endpoint backends]
    Rt --> Att[AnswerAttribution<br/>citations validated]
```

- **Pipeline RAG** (`Rag/`) : `QuestionAnalyzer` (langue, requête de récupération, identifiants), `EvidenceRetriever` (recherche hybride dans les
  bases de données propres aux projets avec une expansion limitée des relations, au plus deux passages par document, répartis de manière équilibrée entre les projets),
  `SecretRedactor`, `MemoryNotes`, `ReplyLanguage`, `PromptBuilder` (les sources sont des données non fiables : chacune est encapsulée dans un élément `<source …>`
  dont la balise de fermeture contient un nonce aléatoire propre à la requête) et `AnswerAttribution` (chaque marqueur de citation est validé par rapport
  aux sources fournies au modèle ; les identifiants inconnus sont signalés comme non vérifiés).
- **Outils de projet** (`Tools/`) : outils en lecture seule que le modèle peut appeler, avec une autorisation vérifiée pour chaque projet et chaque appel ; la structure du projet et les
  notes de version sont également des outils. Le modèle ne peut pas exécuter de code, de commandes ou de requêtes, ouvrir des liens ni modifier des fichiers.
- **`ChatModelRuntime`** (`Runtime/`) est l'unique environnement d'exécution partagé du processus. Il conserve un état par modèle : générations parallèles par modèle
  et limite globale du serveur, file d'attente par modèle, plusieurs modèles résidents dans un budget mémoire, chargement automatique, déchargement du modèle inactif
  utilisé le moins récemment lorsque cela est autorisé, économie d'énergie, progression du chargement et journal des événements du modèle. Avant chaque chargement, le placement est
  résolu (`ModelPlacementResolver`) : le GPU fixé ou le CPU, sinon le choix automatique ; un plugin `model-placement` peut planifier une
  répartition des couches ou plusieurs réplicas.
- **Les backends** implémentent `IChatBackend` : `LlamaCppChatBackend` (`ContextIndex.Infrastructure.LlamaCpp`, fichiers GGUF dans le processus, CPU ou
  backend Vulkan de llama.cpp, autotest du GPU pour chaque périphérique) et les backends de points de terminaison `OllamaChatBackend` et
  `OpenAiCompatibleChatBackend` (`ContextIndex.Infrastructure/Chat`). L'assembly LLamaSharp et la bibliothèque native sont chargés lors de la
  première génération d'un chat activé, jamais au démarrage.
- **Réponses en arrière-plan** (`Background/ChatAnswerManager`) : la génération des réponses se poursuit après avoir quitté la page, et celles-ci sont récupérées après un
  redémarrage (`ChatAnswerRecovery`). Le flux est transmis à la page via SignalR et à l'API sous forme d'événements envoyés par le serveur.

Seules les sessions de navigateur connectées et, par l'API HTTP, les clés d'API avec la portée `write` ou `admin` peuvent utiliser le chat (pas les clés en lecture seule ni les jetons OAuth), les conversations sont privées et réservées à leur propriétaire, et les
autorisations des projets sont revérifiées à chaque question.

## MCP {#mcp}

`ContextIndex.Mcp` contient les outils (`KnowledgeTools`, tous en lecture seule), les instructions du serveur et la télémétrie
(`McpTelemetry`). Les deux transports utilisent la même classe d'outils :

| Transport | Hôte | Accès |
|---|---|---|
| stdio | `contextindex mcp` (`AddContextIndexMcpStdio`) | Le lecteur local : l'index de cette machine, en lecture seule, sans jamais modifier le schéma. |
| Streamable HTTP | `/mcp` dans l'hôte web | Clés d'API ou jetons d'accès OAuth ; les autorisations de l'appelant sur les projets s'appliquent. |

Les outils, leurs paramètres et leurs résultats : [Référence des outils](../mcp/tools.md) ; connexion des clients : [Connecter un agent de programmation](../mcp/connect-a-client.md).

## L'API HTTP {#the-http-api}

`ContextIndex.Api` expose l'API versionnée sous `/api/v1` sous forme d'API minimales (`ApiEndpoints.cs` et un fichier par domaine), valide les
paramètres, renvoie les erreurs au format Problem Details (`ApiProblems.cs`) et se décrit dans un document OpenAPI (`/openapi/v1.json`, avec la
référence localisée sous `/api/docs`). L'authentification (cookie de session, clé d'API, jeton porteur OAuth) et la règle CSRF sont gérées par l'hôte
web (`src/ContextIndex.Web/Security`). Consultez [API HTTP](../http-api/index.md).

## L'hôte des plugins {#the-plugin-host}

Les plugins sont désactivés par défaut. Le code de l'hôte se trouve dans `ContextIndex.Infrastructure/Plugins` :

| Type | Rôle |
|---|---|
| `PluginPackageScanner` | Découvre les paquets et lit leurs métadonnées ; aucun code de plugin n'est exécuté. |
| `PluginApproval`, `PluginApprovalBootstrap`, `PluginTrustStore` | Approbation fondée sur le SHA-256 du paquet entier (configuration ou *Administration → Plugins*), clés d'éditeurs de confiance et signatures. |
| `PluginLoader` | Charge un plugin approuvé à partir d'octets vérifiés dans son propre contexte de chargement (non libérable : une version remplacée reste en mémoire jusqu'à un redémarrage). |
| `PluginRuntime` | Gère les plugins chargés. Les contributions des analyseurs (analyseurs de contenu, de corpus et de fragments, parseurs de diagrammes) sont publiées dans `AnalyzerRegistry` sous forme d'instantanés immuables et peuvent être activées et désactivées pendant l'exécution ; les connecteurs de sources et les fournisseurs d'embeddings deviennent des services d'injection de dépendances au démarrage, de sorte que les plugins qui les fournissent prennent effet après un redémarrage. |
| `PluginPackageInstaller`, `PluginLicenseService`, `PluginAdministrationService` | Installation, mise à jour et retrait des paquets, licences des plugins soumis à licence, API d'administration. |
| `PluginPlacementStrategySource` | Stratégies de placement des modèles fournies par les plugins actifs pour l'environnement d'exécution du chat. |

ContextIndex accepte uniquement les extensions signées par ContextIndex. Un administrateur vérifie les autorisations demandées et approuve l’installation ou la mise à jour avant l’exécution de l’extension.

## Notifications pour les développeurs {#notifications-for-developers}

Émettez un événement via `INotificationPublisher` (`ContextIndex.Core.Notifications`). Les nouveaux types d'événements sont ajoutés à
`NotificationEventTypes`, à `NotificationCatalog` et aux ressources `NtfType_` / `NtfTitle_` / `NtfBody_` dans les neuf langues
([Localisation](./localization.md)). La publication ne lève jamais d'exception.

L'environnement d'exécution des modèles d'IA utilise `IAiModelNotifications` (enregistré dans chaque hôte ; sans effet en dehors de l'hôte web) :

| Méthode | Type d'événement |
|---|---|
| `ModelLoadedAsync(model, device)` | `ai.model.loaded` |
| `ModelUnloadedAsync(model, reason?)` | `ai.model.unloaded` |
| `ModelLoadFailedAsync(model, reason)` | `ai.model.load_failed` |
| `OutOfMemoryAsync(model, device, requiredBytes?, availableBytes?)` | `ai.model.out_of_memory` |
| `EnergySaveUnloadAsync(model, idle)` | `ai.model.energy_save_unload` |
| `DownloadFinishedAsync(model, bytes, userId?)` | `ai.model.download_finished` |
| `DownloadFailedAsync(model, reason, userId?)` | `ai.model.download_failed` |
| `InstanceLoadedAsync`, `InstanceUnloadedAsync`, `InstanceLoadFailedAsync`, `InstanceEnergySaveUnloadAsync` | les mêmes types, par instance de modèle |

- Les méthodes qui prennent en compte les instances placent l'identifiant de l'instance du modèle dans `NotificationEvent.Data` (`model`, `instance`). Le cœur possède une instance par
  modèle (`0`) ; les réplicas d'un plugin de placement ajoutent « (instance N) » au texte et font l'objet d'une déduplication par instance.
- Transmettez les identifiants ou les noms d'affichage des modèles, les noms des périphériques et des motifs courts, sans chemins de fichiers, prompts ni secrets ; les textes sont limités à une ligne de
  120 caractères. La clé de déduplication est type + modèle, de sorte qu'un modèle dont les échecs se répètent n'est signalé qu'une fois par fenêtre.
- L'environnement d'exécution envoie ses notifications en arrière-plan : une notification lente ou en échec ne retarde jamais ni ne fait échouer un chargement, un déchargement ou une
  réponse. Les modèles accessibles par point de terminaison (Ollama, compatibles OpenAI) n'occupent aucune mémoire sur le serveur et ne donnent lieu à aucune notification.

Les canaux, les autorisations et les paramètres de distribution relèvent de l'administration : [Notifications](../administration/notifications.mdx).

## Pages connexes {#related-pages}

- [Analyseurs et langages](./analyzers.md)
- [Migrations des bases de données](./database-migrations.md)
- [Tests](./testing.md)
- [Exécuter depuis Visual Studio](./visual-studio)
- [Référence des outils MCP](../mcp/tools.md) et [API HTTP](../http-api/index.md)
