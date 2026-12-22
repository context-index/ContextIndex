---
title: "Concepts et glossaire"
description: "Projets, dossiers sources, exécutions d'indexation, fragments, embeddings, entités, relations et leur certitude, bases de données de gestion et de connaissances, modes Local et Central, MCP : la signification de chaque terme dans ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Cette page explique les termes utilisés dans ContextIndex et dans cette documentation. Lisez la première section une fois ; utilisez le
[glossaire](#glossary) pour retrouver un terme par la suite.

## Vue d'ensemble {#the-big-picture}

```text
Project "orders"
├── Source folder "api"     (code, Git working tree)     ─┐
├── Source folder "docs"    (documentation)               ├─ indexing run ─► knowledge database of "orders"
└── Source folder "db"      (code: SQL)                  ─┘                  ├── documents and chunks
                                                                            ├── embeddings (vectors)
Project link: "orders" depends on "billing"                                 └── entities and relationships

Management database: users, roles, permissions, projects, folders, settings, indexing runs, audit
```

1. Un **projet** regroupe les sources qui vont ensemble, par exemple une application avec son code, ses scripts de base de données et sa
   documentation.
2. Chaque projet comporte un ou plusieurs **dossiers sources** : des dossiers sur le serveur ou des dépôts Git. Ils sont uniquement lus.
3. Une **exécution d'indexation** lit les dossiers, découpe chaque fichier en **fragments**, calcule un **embedding** pour chaque fragment et extrait
   les **entités** (classes, tables, points de terminaison, …) et les **relations** entre elles.
4. L'ensemble est stocké dans la **base de connaissances** propre au projet. Les utilisateurs, les paramètres et la liste des projets se trouvent dans la
   **base de données de gestion**.
5. La **recherche**, le **graphe de connaissances**, l'**analyse d'impact**, le **chat IA** et les **outils MCP** lisent les bases de connaissances des
   projets que vous êtes autorisé à consulter.

## Projets et sources {#projects-and-sources}

**Projet.** L'unité d'indexation, d'autorisation et de recherche. Il possède un identifiant (lettres minuscules, chiffres, `-` et `_` ; il ne peut pas être modifié
par la suite), un nom, une description, une planification d'indexation, un profil d'embedding et une base de connaissances. L'accès des utilisateurs est accordé par
projet.

**Dossier source.** Un dossier appartenant à un projet, saisi sous la forme d'un **chemin absolu tel que le voit le serveur** (sur un serveur d'équipe, un
chemin sur le serveur, pas sur votre ordinateur). Chaque dossier possède un **nom de dossier** (un identifiant court utilisé dans les chemins, par exemple `docs`), un
**type** et ses propres règles de fichiers :

| Type | Contenu indexé par défaut |
|---|---|
| <span class="ci-ui" data-key="Documentation">Documentation</span> | Fichiers Markdown, texte, HTML, Mermaid et SVG, ainsi que les scripts SQL |
| <span class="ci-ui" data-key="Code">Code</span> | Code source et fichiers de configuration des langages pris en charge, ainsi que les fichiers Markdown et texte et les noms de fichiers courants tels que `Dockerfile` ou `Makefile` |
| <span class="ci-ui" data-key="KindMixed">Mixte</span> | Les deux |

Les types de fichiers peuvent être modifiés pour chaque dossier (<span class="ci-ui" data-key="IncludeExtensions">Extensions incluses</span>, <span class="ci-ui" data-key="ExcludePatterns">Motifs d'exclusion</span>, <span class="ci-ui" data-key="MaxFileSizeKb">Taille de fichier maximale (Ko)</span>, <span class="ci-ui" data-key="RespectGitIgnore">Respecter .gitignore</span>) et globalement dans
Administration → Paramètres. Les fichiers contenant des secrets (`.env`, clés, certificats, fichiers d'identifiants) ne sont jamais indexés. Les fichiers jusqu'à 256 Mo
sont indexés par défaut (les projets et les dossiers peuvent porter cette limite à 4 Go) ; les fichiers de plus de 16 Mo sont lus sous forme de flux, voir [Fichiers volumineux](../user-guide/large-files.md).

**Mode Git.** La manière dont un dossier qui est un dépôt Git est lu :

| Mode | Signification |
|---|---|
| <span class="ci-ui" data-key="GitModeAuto">Auto</span> | Arbre de travail via Git lorsque le dossier est un dépôt. |
| <span class="ci-ui" data-key="GitModeWorkingTree">Arbre de travail</span> | Inclut les modifications locales non commitées (signalées comme telles). |
| <span class="ci-ui" data-key="GitModeRef">Branche / tag / commit</span> | Contenu commité d'une référence ; l'arbre de travail n'est jamais modifié. |
| <span class="ci-ui" data-key="GitModeRemoteMirror">Miroir distant</span> | Miroir privé sans arbre de travail d'un dépôt distant, dans le répertoire de données. |
| <span class="ci-ui" data-key="GitModeNone">Système de fichiers uniquement</span> | Simple énumération des fichiers, même dans un dépôt. |

**Portée** (<span class="ci-ui" data-key="ScopeLocal">locale</span> ou <span class="ci-ui" data-key="ScopeApproved">approuvée</span>) : le contenu approuvé constitue les connaissances centrales et vérifiées,
par exemple la branche principale d'un dépôt. Les recherches et les outils MCP peuvent être limités au contenu approuvé.

**Lien entre projets.** Une dépendance documentée entre deux projets (<span class="ci-ui" data-key="LinkDependsOn">Dépend de</span>, <span class="ci-ui" data-key="LinkRelated">Associé</span>,
<span class="ci-ui" data-key="LinkSharesDatabase">Partage la base de données</span>). Les liens permettent la recherche entre projets et la résolution des références entre applications, par
exemple un client qui appelle un backend.

**Sous-projet.** Un projet trouvé dans un manifeste de compilation au sein d'un dossier source : un projet .NET d'une solution, un paquet d'un espace de travail npm, un
module Go, un module Maven, etc. Les sous-projets sont reconnus lors de l'indexation ; ils ne sont pas configurés. Un dossier source n'est pas un
sous-projet.

## Indexation {#indexing}

**Exécution d'indexation.** Un passage sur les dossiers d'un projet. Elle détecte les fichiers nouveaux, modifiés, renommés et supprimés, lit et analyse les fichiers
modifiés, établit les relations et calcule les embeddings manquants. Son statut est <span class="ci-ui" data-key="JobQueued">En file d'attente</span>,
<span class="ci-ui" data-key="DeletionRunning">En cours</span>, <span class="ci-ui" data-key="RunStatus_Succeeded">Réussie</span>, <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Terminée avec des erreurs</span> (les recherches sont possibles,
mais certains fichiers ou dossiers n'ont pas pu être traités), <span class="ci-ui" data-key="AccelerationState_failed">Échec</span>, <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">Annulé</span> ou
<span class="ci-ui" data-key="ChatStatusInterrupted">Interrompue</span> (l'application s'est arrêtée pendant l'exécution).

**Indexation incrémentale.** Seuls les fichiers dont le contenu a changé sont relus et analysés à nouveau (empreintes du contenu, identifiants de blobs Git, détection des
renommages). <span class="ci-ui" data-key="FullRebuild">Reconstruction complète</span> relit et réanalyse chaque fichier et recalcule ses embeddings.

**Mode d'indexation** (planification) :

| Mode | Quand une exécution démarre |
|---|---|
| <span class="ci-ui" data-key="IndexingModeManual">Manuel</span> | Uniquement lorsqu'un utilisateur ou l'API la démarre. |
| <span class="ci-ui" data-key="IndexingModeInterval">Intervalle</span> | Réindexe périodiquement les fichiers modifiés (toutes les 30 minutes par défaut). |
| <span class="ci-ui" data-key="IndexingModeWatch">Surveillance</span> | Surveille les dossiers et les réindexe peu après les modifications. |
| <span class="ci-ui" data-key="EmbeddingChoiceDefaultProfile">Par défaut du système</span> | Utilise la valeur par défaut des paramètres d'administration. |

Les exécutions démarrent aussi au démarrage de l'application (<span class="ci-ui" data-key="IndexOnStartup">Indexer au démarrage</span>), à l'enregistrement de la configuration d'un projet
et après le téléchargement d'un modèle d'embedding.

**Diagnostic.** Un message d'une exécution d'indexation concernant un fichier, un dossier ou une étape, avec un niveau de gravité (information, avertissement, erreur). Il s'affiche dans
Supervision → Tâches d'indexation.

**Analyseur.** Le composant qui comprend un type de fichier : Roslyn pour C#, un analyseur syntaxique T-SQL et DDL pour SQL, un analyseur syntaxique Dart, des analyseurs Markdown,
Mermaid et de diagrammes HTML/SVG, un analyseur structurel pour plus de 25 autres langages et un analyseur tenant compte des chemins de clés pour les fichiers de
configuration. Les plugins peuvent ajouter des analyseurs.

## Documents, fragments et embeddings {#documents-chunks-and-embeddings}

**Document.** Un fichier indexé dans un dossier (et, pour les références Git, dans une branche).

**Fragment.** Une section d'un document qui fait l'objet de recherches et de citations indépendantes : une section Markdown, une déclaration de classe ou de méthode, un
chemin de clé d'un fichier de configuration. Chaque fragment conserve ses numéros de ligne, ce qui permet de citer chaque résultat sous la forme `file:line`.

**Embedding.** Un vecteur de nombres (par exemple 384) qui décrit le sens d'un fragment. Deux textes de sens similaire ont des
vecteurs similaires, ce qu'exploite la recherche sémantique. Les embeddings sont calculés localement par un **modèle d'embedding**.

**Modèle d'embedding.** Un petit réseau de neurones qui transforme le texte en vecteurs. Le modèle par défaut est **multilingual-e5-small** (environ 135 Mo,
rapide sur le CPU) ; les modèles plus volumineux du catalogue offrent une meilleure qualité. Les modèles se téléchargent dans IA → Modèles et embeddings.

**Profil d'embedding.** Le modèle (ou le serveur local d'embedding) qu'un projet utilise. Les vecteurs de différents modèles ne sont jamais mélangés :
changer le modèle d'un projet entraîne le recalcul des embeddings du projet lors de sa prochaine exécution d'indexation. Les embeddings d'un texte inchangé ne sont jamais calculés deux fois.

**Embeddings en attente.** Des fragments indexés qui n'ont pas encore de vecteur (le modèle est manquant ou le calcul des embeddings est toujours en cours). La recherche par mots-clés
les trouve ; la recherche sémantique ne les trouve pas tant que leurs embeddings n'ont pas été calculés.

**Modes de recherche.**

| Mode | Comment les résultats sont trouvés |
|---|---|
| Par mots-clés | Mots et identifiants dans le texte (classement BM25). Trouve les noms exacts. |
| Sémantique | Vecteurs proches du vecteur de votre question. Trouve des textes de même sens formulés autrement ou dans une autre langue. |
| Hybride (par défaut) | Les deux, fusionnés en un seul classement (fusion par rangs réciproques). |

## Entités, relations et preuves {#entities-relationships-and-evidence}

**Entité.** Un élément reconnu par les analyseurs : une application, un service, une fonctionnalité, une classe, une méthode, un point de terminaison, une table, une
colonne, une clé, un index, un déclencheur, une procédure, un fichier. Les entités possèdent une clé telle que `table:sales.orders`.

**Relation.** Un lien orienté entre deux entités : un appel, un héritage, un import, une référence, une clé étrangère, un
déclencheur sur une table, un lien de documentation. Chaque relation est accompagnée de ses **preuves** (le fichier et les lignes où elle a été trouvée) et d'un
**degré de certitude** :

| Certitude | Signification | Affichage par défaut |
|---|---|---|
| **vérifiée** | Prouvée par un analyseur syntaxique ou un compilateur à partir d'un artefact source (une contrainte DDL, un symbole C# résolu). | oui |
| **documentée** | Énoncée explicitement dans la documentation (tableaux structurés, diagrammes, métadonnées d'en-tête, liens). | oui |
| **déduite** | Déduite par des heuristiques (correspondances de noms, mentions dans le texte) : une relation seulement *possible*. | non, uniquement sur demande |
| **inconnue** | La cible ou la nature n'a pas pu être déterminée (référence non résolue ou ambiguë). | sous forme de références non résolues |

**Graphe de connaissances.** L'ensemble des entités et des relations des projets que vous êtes autorisé à consulter, reliées entre projets par les liens entre projets.

**Analyse d'impact.** Suit les relations à partir d'une entité, en aval ou en amont, pour montrer ce qui peut être affecté par sa modification,
avec un regroupement par type, les chemins, les cycles et une note sur l'exhaustivité.

## Bases de données et stockage {#databases-and-storage}

**Base de données de gestion.** Une par installation. Elle contient les utilisateurs, les rôles, les autorisations, les clés d'API, les clients OAuth, les paramètres, les projets et
leurs dossiers, les exécutions d'indexation, les notifications, la supervision et le journal d'audit. Il s'agit d'une base SQLite (`contextindex.db` dans le répertoire de données) ou d'une
base PostgreSQL. Elle est choisie lors de la [configuration au premier démarrage](./first-run-setup).

**Base de connaissances** (base de données du projet). Une par projet. Elle contient les documents, les fragments, les vecteurs, les entités et les
relations du projet. Il s'agit de fichiers SQLite dans le répertoire de données (`projects/<project-id>-<hash>.db`) ou de bases PostgreSQL sur le serveur configuré
(`ci_<project-id>_<hash>`). Chaque projet peut utiliser un fournisseur différent ; la recherche fonctionne sur l'ensemble de ces bases.

**Base de données partagée.** Un mode de compatibilité : les connaissances du projet résident dans des tables partagées de la base de données de gestion au lieu d'une
base propre au projet. Les projets créés avant l'introduction des bases de données par projet l'utilisent.

**Connexion à une base de données.** L'unique serveur PostgreSQL enregistré (Administration → Connexions aux bases de données) qui permet de créer et d'ouvrir les
bases de données PostgreSQL des projets. Elle comporte un **utilisateur de provisionnement** (nécessite `CREATEDB` ; possède les bases de données des projets et leur schéma) et un
**utilisateur d'exécution** facultatif (sans `CREATEDB` ; effectue les lectures et les écritures).

**pgvector.** L'extension PostgreSQL qui stocke les vecteurs et permet d'y effectuer des recherches à l'aide d'un index HNSW. Requise sur PostgreSQL.

**Répertoire de données.** Le dossier contenant tout ce que ContextIndex stocke localement : les bases de données SQLite, `database.json` (qui indique la base de données de gestion
utilisée), le **trousseau de clés** (`keys/`, les clés qui chiffrent les mots de passe, les cookies et les clés OAuth), les modèles, les miroirs Git, les plugins et les
sauvegardes. Consultez [Le répertoire de données](../administration/data-directory).

## Déploiement {#deployment}

**Mode Local** (par défaut). Une installation personnelle : l'hôte web écoute uniquement sur `127.0.0.1:5184`, accepte uniquement les noms d'hôte
`localhost`, `127.0.0.1` et `[::1]`, et tout dossier local peut être indexé.

**Mode Central.** Un serveur d'équipe : HTTPS derrière un proxy inverse (cookies sécurisés, HSTS, en-têtes transmis par des proxys de confiance), seuls les
dossiers situés sous les racines sources configurées (`ContextIndex:AllowedSourceRoots`) peuvent être indexés. Consultez [Modes de déploiement](../administration/deployment-modes).

**Jeton de configuration.** Un code à usage unique affiché dans la console et le journal du serveur tant qu'aucun utilisateur n'existe, valable pendant 30 minutes. Toute configuration
au premier démarrage le nécessite, même sur la même machine, afin que seule une personne ayant accès au serveur puisse créer le premier administrateur.

**Hôte web et CLI.** L'hôte web (`ContextIndex.Web`) exécute l'interface, l'API, le point de terminaison MCP distant et l'indexation en
arrière-plan. La CLI (`contextindex`) exécute les mêmes fonctions dans un terminal ainsi que le serveur MCP local. Les deux utilisent le même répertoire de données ; un
fichier de verrouillage par projet garantit qu'un seul des deux indexe un projet à la fois.

## Utilisateurs et accès {#users-and-access}

**Rôles.**

| Rôle | Signification |
|---|---|
| <span class="ci-ui" data-key="RoleAdministrator">Administrateur</span> | Accès complet, y compris aux utilisateurs, aux paramètres et à tous les projets. |
| <span class="ci-ui" data-key="RoleMaintainer">Mainteneur</span> | Gère les projets pour lesquels une autorisation de gestion lui a été accordée ; consulte les projets auxquels il a accès. |
| <span class="ci-ui" data-key="RoleReader">Lecteur</span> | Consulte les projets auxquels il a accès et n'en gère jamais aucun : le rôle plafonne chaque autorisation, y compris les autorisations de gestion accordées à ses groupes du fournisseur d'identité. |

**Autorisation de projet** (droit accordé). Accès en lecture ou en gestion à un projet (ou `*` pour tous les projets), accordé à un utilisateur, un rôle ou un groupe du
fournisseur d'identité.

**Clé d'API.** Une clé (`cix_…`) pour l'API HTTP et le MCP distant, appartenant à un utilisateur et limitée aux projets de cet utilisateur. En lecture seule, sauf si un accès en écriture ou d'administration a été choisi pour l'API HTTP. Révocable.

**Authentification unique (OIDC).** Connexion avec le fournisseur d'identité de l'entreprise via OpenID Connect, en complément des comptes locaux.

## IA {#ai}

**MCP (Model Context Protocol).** L'interface standard que les agents de programmation utilisent pour appeler des outils. ContextIndex propose des outils intégrés en lecture seule (voir la [référence des outils](../mcp/tools.md)),
localement via **stdio** (`contextindex mcp`, démarré par l'agent) et à distance via **Streamable HTTP** sur `/mcp` (clé d'API ou OAuth).

**Chat IA.** Facultatif, activé par défaut ; il nécessite un modèle téléchargé. Un modèle de langage local répond aux questions sur vos projets à partir des preuves trouvées par la
recherche, avec des citations validées.

**Modèle de chat.** Un fichier de modèle de langage au format GGUF, téléchargé depuis le catalogue de modèles sélectionnés (Qwen3, Gemma 3, Phi-4-mini, IBM
Granite) et exécuté par **llama.cpp** dans ContextIndex, sur le CPU ou sur un GPU via **Vulkan**.

**Épinglage.** L'affectation d'un modèle de chat à un appareil (un GPU ou uniquement le CPU) à la place du placement automatique.

## Glossaire {#glossary}

| Terme | Définition courte | Section |
|---|---|---|
| Analyseur | Comprend un type de fichier et en extrait les fragments et les entités | [Indexation](#indexing) |
| Clé d'API | Clé `cix_…` pour l'API et le MCP distant, en lecture seule par défaut | [Utilisateurs et accès](#users-and-access) |
| Approuvée (portée) | Contenu central et vérifié d'un dossier | [Projets et sources](#projects-and-sources) |
| Mode Central | Mode serveur d'équipe derrière HTTPS | [Déploiement](#deployment) |
| Certitude | vérifiée, documentée, déduite, inconnue | [Entités, relations et preuves](#entities-relationships-and-evidence) |
| Fragment | Section d'un document pouvant faire l'objet de recherches et de citations | [Documents, fragments et embeddings](#documents-chunks-and-embeddings) |
| Répertoire de données | Dossier local contenant les bases de données, les clés et les modèles | [Bases de données et stockage](#databases-and-storage) |
| Diagnostic | Message d'une exécution d'indexation | [Indexation](#indexing) |
| Document | Un fichier indexé | [Documents, fragments et embeddings](#documents-chunks-and-embeddings) |
| Embedding | Vecteur décrivant le sens d'un fragment | [Documents, fragments et embeddings](#documents-chunks-and-embeddings) |
| Profil d'embedding | Le modèle dont proviennent les vecteurs d'un projet | [Documents, fragments et embeddings](#documents-chunks-and-embeddings) |
| Entité | Élément reconnu : classe, table, point de terminaison, … | [Entités, relations et preuves](#entities-relationships-and-evidence) |
| Preuves | Fichier et lignes où une relation a été trouvée | [Entités, relations et preuves](#entities-relationships-and-evidence) |
| Mode Git | La manière dont un dossier de dépôt est lu | [Projets et sources](#projects-and-sources) |
| Recherche hybride | Fusion des recherches par mots-clés et sémantique | [Documents, fragments et embeddings](#documents-chunks-and-embeddings) |
| Analyse d'impact | Ce qu'une modification peut affecter | [Entités, relations et preuves](#entities-relationships-and-evidence) |
| Exécution d'indexation | Un passage sur les dossiers d'un projet | [Indexation](#indexing) |
| Trousseau de clés | Clés dans `keys/` qui chiffrent les secrets et les cookies | [Bases de données et stockage](#databases-and-storage) |
| Base de connaissances | La base de données propre à un projet | [Bases de données et stockage](#databases-and-storage) |
| Mode Local | Mode personnel, uniquement sur l'interface de bouclage | [Déploiement](#deployment) |
| Base de données de gestion | Utilisateurs, paramètres, projets, exécutions | [Bases de données et stockage](#databases-and-storage) |
| MCP | Interface d'outils pour les agents de programmation | [IA](#ai) |
| pgvector | Extension PostgreSQL pour les vecteurs | [Bases de données et stockage](#databases-and-storage) |
| Projet | Unité d'indexation, d'autorisation et de recherche | [Projets et sources](#projects-and-sources) |
| Lien entre projets | Dépendance documentée entre projets | [Projets et sources](#projects-and-sources) |
| Utilisateur de provisionnement | Rôle PostgreSQL avec CREATEDB qui possède les bases de données des projets | [Bases de données et stockage](#databases-and-storage) |
| Relation | Lien orienté entre deux entités | [Entités, relations et preuves](#entities-relationships-and-evidence) |
| Utilisateur d'exécution | Rôle PostgreSQL facultatif sans CREATEDB pour les lectures et les écritures | [Bases de données et stockage](#databases-and-storage) |
| Jeton de configuration | Code à usage unique toujours demandé lors de la configuration au premier démarrage | [Déploiement](#deployment) |
| Dossier source | Un dossier ou un dépôt d'un projet | [Projets et sources](#projects-and-sources) |
| Sous-projet | Un projet trouvé dans un manifeste de compilation | [Projets et sources](#projects-and-sources) |

## Pages connexes {#related-pages}

- [Qu'est-ce que ContextIndex ?](./what-is-contextindex)
- [Comment fonctionne l'indexation](./how-indexing-works)
- [Projets](../user-guide/projects) et [Recherche](../user-guide/search)
- [Modes de déploiement](../administration/deployment-modes)
- [Le répertoire de données](../administration/data-directory)
