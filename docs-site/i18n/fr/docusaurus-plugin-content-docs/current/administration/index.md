---
title: Administration et configuration
description: Qui administre ContextIndex, ce qui se règle dans l'application ou dans la configuration, et toutes les pages d'administration.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Cette section s'adresse aux personnes qui exploitent ContextIndex : sur un ordinateur portable, il s'agit de l'utilisateur lui-même ; sur un serveur d'équipe, des administrateurs.

## Qui peut administrer {#who-may-administer}

Seuls les utilisateurs ayant le rôle **Administrateur** voient les pages de cette section et les pages d'administration du guide utilisateur (les
tableaux de bord, les modèles, les plugins, les clients OAuth). Le premier administrateur est créé lors de la
[configuration au premier démarrage](./getting-started/first-run-setup) ; les administrateurs suivants sont désignés dans [Utilisateurs et accès](./administration/users-and-access) ou via
un groupe du fournisseur d'identité ([Authentification unique](./administration/single-sign-on)). Les pages d'administration nécessitent une session connectée dans le navigateur. Via
l'API HTTP, seule une clé d'API avec la portée `admin` dont le propriétaire est administrateur peut administrer ([portées des clés](./http-api/authentication#key-scopes)) ;
les autres clés d'API et les jetons OAuth ne le peuvent jamais.

## Dans l'application ou dans la configuration ? {#application-or-configuration}

| | Réglé dans l'application | Réglé dans la configuration |
|---|---|---|
| Où | Les pages de cette section, avec stockage dans la base de données de gestion | `appsettings.json`, variables d'environnement `ContextIndex__…`, ligne de commande |
| Qui | Les administrateurs, pendant que ContextIndex fonctionne ; les modifications sont consignées dans le journal d'audit | L'opérateur, avant le démarrage du serveur |
| Quoi | Valeurs par défaut de l'indexation et de la recherche, rétention, utilisateurs et autorisations, canaux de notification, seuils de supervision, connexions aux bases de données, approbations des plugins, vérification des mises à jour, activation des statistiques d'utilisation, chat IA | Mode de déploiement, répertoire de données, base de données, adresse publique, proxys, authentification unique, éléments pouvant être téléchargés ou exposés, limites de débit |
| Référence | La page de chaque écran | [Référence de configuration](./administration/configuration-reference) |

Lorsque les deux existent, la configuration définit la politique et l'application permet de choisir dans ce cadre : `ContextIndex:Chat:Allowed=false` désactive
le bouton d'activation du chat, `ContextIndex:Updates:Allowed=false` la vérification des mises à jour, et la définition de `ContextIndex:Database:Provider` le
choix de la base de données sur la page [Base de données](./administration/database).

## Les pages {#the-pages}

{/* ContextIndex Cloud (administration/contextindex-cloud) is not listed here on purpose; see docs-site/sidebars.ts. */}

| Page | À quoi elle sert |
|---|---|
| [Modes Local et Central](./administration/deployment-modes) | Une seule machine ou un serveur d'équipe. |
| [Exécution en tant que service](./administration/running-as-a-service) | Démarrer ContextIndex avec l'ordinateur (service Windows, systemd, launchd). |
| [Utilisateurs et accès](./administration/users-and-access) | Comptes, rôles et autorisations sur les projets. |
| [Méthodes de connexion](./administration/sign-in-methods) | Seconds facteurs, passkeys, liens de connexion et SMS, et qui doit les utiliser. |
| [Récupération du mot de passe](./administration/password-recovery) | Codes de récupération, liens de réinitialisation par e-mail et réinitialisations par un administrateur. |
| [Authentification unique](./administration/single-sign-on) | Connexion avec le fournisseur d'identité de l'entreprise (OpenID Connect). |
| [Clients OAuth](./administration/oauth-clients) | Clients MCP qui se connectent avec OAuth. |
| [Sécurité et audit](./administration/security-and-audit) | Le journal d'audit. |
| [Diagnostics](./administration/diagnostics) | État de santé, configuration et paquet de diagnostic. |
| [Paramètres de supervision](./administration/monitoring) | Collecte, rétention, seuils d'alerte et budgets de supervision. |
| [Observabilité](./administration/observability) | Métriques, traces et journaux pour OpenTelemetry et Prometheus. |
| [Journaux](./administration/logs) | Le journal du serveur : filtres, entrées, export et suppression. |
| [Notifications](./administration/notifications) | Canaux de notification par e-mail, Telegram et webhook, et événements qu'ils transmettent. |
| [Base de données](./administration/database) | La base de données de gestion. |
| [Connexions aux bases de données](./administration/database-connections) | Le serveur PostgreSQL pour les bases de données des projets. |
| [Recherche vectorielle](./administration/vector-search) | La recherche vectorielle intégrée et comment choisir le moteur par projet. |
| [Paramètres](./administration/settings) | Valeurs par défaut pour l'indexation, la recherche, les types de fichiers, les pièces jointes, les graphes et la rétention. |
| [Performances de l'indexation](./administration/indexing-performance) | Workers, lots et planificateur d'embedding des exécutions d'indexation. |
| [Limites de ressources](./administration/resource-limits) | La part du processeur, des GPU et des NPU que ContextIndex peut utiliser. |
| [Plugins](./administration/plugins) | Plugins, éditeurs et paquets approuvés, points d'extension et accélération GPU. |
| [Section Plugins](./plugins) | Les plugins de ContextIndex, une page chacun : packs d’accélération et Dark Mode. |
| [Mises à jour](./administration/updates) | La vérification facultative des mises à jour. |
| [Statistiques d'utilisation anonymes](./administration/usage-statistics) | Les données envoyées, leur aperçu et le bouton d'activation. |
| [Référence de configuration](./administration/configuration-reference) | Toutes les clés de configuration. |
| [Le répertoire de données](./administration/data-directory) | L'emplacement des données, le trousseau de clés, les sauvegardes. |
| [Renforcement de la sécurité](./administration/security-hardening) | La liste de contrôle pour un serveur d'équipe. |
