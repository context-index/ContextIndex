---
title: "Dépannage"
description: "Trouvez la solution par message, par écran ou par symptôme, et rassemblez les informations nécessaires avant de demander de l'aide."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Chaque message affiché par ContextIndex a une cause et une solution dans cette documentation. Recherchez le texte exact du message dans le
champ de recherche en haut de la page, ou partez d'un symptôme ci-dessous.

## Par symptôme {#by-symptom}

| Symptôme | Page |
|---|---|
| ContextIndex s'arrête au démarrage, la page est inaccessible, *400 Bad Request*, une mise à niveau est refusée | [ContextIndex ne démarre pas](./troubleshooting/startup-problems) |
| Mot de passe incorrect, compte verrouillé, *La connexion externe a échoué*, déconnexion, jeton de configuration | [Problèmes de connexion](./troubleshooting/sign-in-problems) |
| Un test de connexion PostgreSQL échoue (connectivité, authentification, TLS, CREATEDB, rôle d'exécution) | [Échec des vérifications de connexion à PostgreSQL](./troubleshooting/postgresql-connection) |
| La vérification *pgvector disponible* ou *pgvector dans les nouvelles bases de données* échoue | [pgvector n'est pas disponible](./troubleshooting/pgvector-not-available) |
| Une exécution d'indexation échoue, se termine avec des erreurs, reste en attente, des fichiers ou des dossiers sont manquants | [Problèmes d'indexation](./troubleshooting/indexing-problems) |
| Le chat IA local utilise le CPU alors qu'un GPU est présent | [Le GPU n'est pas utilisé](./troubleshooting/gpu-not-used) |
| Un agent de programmation ne peut pas démarrer ContextIndex ou y accéder, ne voit aucun projet, reçoit une erreur 401 | [L'agent de programmation ne peut pas utiliser ContextIndex](./troubleshooting/mcp-connection) |

## Par écran {#by-screen}

| Écran | Où les problèmes sont expliqués |
|---|---|
| Configuration au premier démarrage | [Configuration au premier démarrage → Messages et solutions](./getting-started/first-run-setup#messages-and-solutions) |
| Se connecter | [Problèmes de connexion](./troubleshooting/sign-in-problems#the-messages) |
| Supervision → Tâches d'indexation | [Problèmes d'indexation](./troubleshooting/indexing-problems) |
| IA → Modèles d'IA locaux | [Modèles d'IA locaux](./user-guide/local-ai-models), [Le GPU n'est pas utilisé](./troubleshooting/gpu-not-used) |
| Administration → Connexions aux bases de données | [Échec des vérifications de connexion à PostgreSQL](./troubleshooting/postgresql-connection) |
| Administration → Base de données | [Échec des vérifications de connexion à PostgreSQL → Administration → Base de données](./troubleshooting/postgresql-connection#administration--database-the-management-database) |
| Administration → Diagnostics → Politique des dossiers sources | [Problèmes d'indexation → La politique des sources](./troubleshooting/indexing-problems#the-source-policy) |

## Rassembler les informations avant de demander de l'aide {#collect-information-before-asking-for-help}

1. **Le message exact**, copié sous forme de texte (pas uniquement une capture d'écran), et l'endroit où il est apparu.
2. **La version** : `contextindex version` (version, environnement d'exécution, plateforme).
3. **L'installation** : archive de version, Docker ou compilation à partir des sources ; la plateforme ; mode Local ou Central ; SQLite ou PostgreSQL.
4. **Le journal** au moment du problème : la console, `journalctl -u contextindex` ou `docker compose logs contextindex`.
5. **`contextindex info`** : version, répertoire de données, base de données et modèles au format JSON (la chaîne de connexion est masquée).
6. Pour l'indexation : les diagnostics de l'exécution (Supervision → Tâches d'indexation, sélectionnez l'exécution). Pour le GPU : la raison et le détail technique
   du panneau GPU.

Les administrateurs peuvent également télécharger un paquet de diagnostic sous **Administration → Diagnostics** (voir
[Diagnostics](./administration/diagnostics)).

:::danger[Ne partagez jamais de secrets]

Avant de publier un journal, une configuration ou un message, retirez les mots de passe, les chaînes de connexion contenant des mots de passe, les clés d'API (`cix_…`), les jetons,
le jeton de configuration et les noms d'hôtes privés. Les sauvegardes et le dossier `keys` contiennent des secrets : ne les joignez jamais.

:::

## Pages connexes {#related-pages}

- [Installation](./installation)
- [Administration et configuration](./administration)
