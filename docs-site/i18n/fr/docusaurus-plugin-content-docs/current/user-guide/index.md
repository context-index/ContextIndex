---
title: "Guide utilisateur"
description: "Chaque écran de ContextIndex, composant par composant."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Le guide utilisateur explique chaque écran de ContextIndex, une page par écran, dans l'ordre de la navigation. Chaque page montre l'écran réel
avec des repères numérotés et explique chaque élément, ses états et ses messages, ainsi que l'équivalent de la même action dans l'API HTTP et la
CLI.

## Qui voit quoi {#roles}

Ce que vous voyez dépend de votre rôle. Les **lecteurs** recherchent, explorent et discutent dans le chat au sein des projets qu'ils peuvent lire ;
les **mainteneurs** ajoutent et modifient aussi des projets et lancent l'indexation ; les **administrateurs** voient tout, y compris les tableaux
de bord, les modèles, les plugins et les [pages d'administration](../administration/index.md). Une page ou une section qu'un rôle ne peut pas
ouvrir n'apparaît pas dans la navigation.

## Les pages {#the-pages}

| Page | À quoi elle sert |
|---|---|
| [L'interface](./interface.mdx) | La barre latérale, la barre supérieure, la recherche globale (Ctrl K), les notifications, la langue, le thème et le menu utilisateur. |
| [Connexion et sécurité du compte](./signing-in.mdx) | La page de connexion, les mots de passe oubliés, les codes de récupération, la vérification en deux étapes, les liens de connexion et votre profil. |
| [Vue d'ensemble](./overview.mdx) | Le tableau de bord après la connexion. |
| [Projets](./projects.mdx) | La liste des projets, l'assistant Ajouter un projet et la page d'un projet. |
| [Fichiers volumineux](./large-files.md) | Les fichiers de plusieurs centaines de mégaoctets : limites, flux, JSON Pointer et fichiers ignorés. |
| [Pièces jointes](./attachments.md) | Fichiers PDF, Word, PowerPoint et Excel et images : recherche, aperçus et liens de téléchargement. |
| [Recherche](./search.mdx) | La page de recherche : modes, filtres, résultats et citations. |
| [Explorateur de connaissances](./knowledge-explorer.mdx) | Les entités avec leurs relations, leurs définitions et leurs utilisations. |
| [Analyse d'impact](./impact-analysis.mdx) | Ce qui casse si une table, une classe ou une fonctionnalité change. |
| [Explorateur d'architecture et de graphes](./graph-explorer.mdx) | La carte d'architecture, le graphe des fichiers, le graphe de connaissances et la carte inter-projets. |
| [Chat IA](./ai-chat.mdx) | Des questions sur vos projets ou sur tout autre sujet, auxquelles un modèle local répond avec des citations. |
| [Soutenir ContextIndex](./support.mdx) | Les moyens de soutenir le projet. |
| [Notes de version](./release-notes.mdx) | Les nouveautés, version par version. |
| [Tâches d'indexation](./indexing-jobs.mdx) | Les tâches en cours, la file d'attente, l'historique des exécutions et le journal d'une exécution. |
| [Rapports](./reports.mdx) | Les statistiques de connaissances, d'indexation et d'utilisation, et le rapport HTML et PDF. |
| [Intégrations et MCP](./integrations.mdx) | Connecter des agents de code (MCP local et distant). |
| [Documentation de l'API](./api-docs.mdx) | La référence interactive de l'API HTTP. |
| [Accès API](./api-access.mdx) | Les clés d'API personnelles. |
| [Mon utilisation](./my-usage.mdx) | Votre propre utilisation du chat et vos appels MCP. |
| [Mes notifications](./my-notifications.mdx) | Quels événements vous parviennent sur quel canal. |
| [Modèles d'IA locaux](./local-ai-models.mdx) | Charger, surveiller et ajuster les modèles de chat locaux ; annuler un chargement. |
| [Modèles et embeddings](./models-and-embeddings.mdx) | Les modèles d'embedding de la recherche sémantique, leur matériel et leur utilisation en direct. |
| [Performances des modèles](./model-performance.mdx) | Couverture, débit et latence de chaque profil d'embedding. |

### Supervision {#monitoring}

| Page | À quoi elle sert |
|---|---|
| [Tableau de bord d'exploitation](./operations-dashboard.mdx) | Projets, état de l'index, activité, ressources, état des services et alertes de l'installation. |
| [Moniteur système](./system-monitor.mdx) | CPU, mémoire, disques, réseau, GPU, NPU et températures de l'ordinateur. |
| [Analyse MCP](./mcp-analytics.mdx) | Les appels d'outils MCP des agents de code. |
| [Analyse du chat IA](./chat-analytics.mdx) | Comment le chat IA est utilisé par tout le monde. |
| [Analyse de l'API](./api-analytics.mdx) | Chaque requête vers l'API HTTP, le point de terminaison MCP et le serveur OAuth. |
| [Qualité de la recherche](./search-quality.mdx) | Dans quelle mesure les recherches trouvent ce que les utilisateurs cherchent. |
