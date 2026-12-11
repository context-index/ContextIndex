---
title: "Plugins"
description: "Les plugins de ContextIndex, une page chacun : ce que chacun ajoute, s’il est gratuit, ce dont il a besoin, comment l’installer depuis le catalogue de plugins, ses paramètres et ce qui a été mesuré."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex fonctionne sans aucun plugin. Les **plugins de ContextIndex** ajoutent l’accélération matérielle
et le thème sombre. Ils sont publiés par ContextIndex, signés avec
sa clé d’éditeur et publiés avec chaque version de ContextIndex sous exactement la même version
([alignement des versions](../administration/plugins.mdx#version-lockstep)).

Le chargement, l’approbation, les licences des plugins et leur raccordement aux points d’extension relèvent du système de plugins
lui-même, décrit sous Administration : [Plugins](../administration/plugins.mdx), [Données des plugins](../administration/plugin-data.mdx) et
[Pages, cartes et thèmes des plugins](../administration/plugin-ui.mdx).

Pour connaître la prochaine étape pour une extension installée, exécutez `contextindex plugins status <plugin-id>`.

Ouvrez le nom d’un plugin pour consulter sa présentation, ses autorisations, sa licence, ses données et ses détails techniques.

Recherchez par nom, éditeur ou contribution. Utilisez les filtres pour repérer les plugins à traiter, puis ouvrez l’action suivante dans la ligne. Le bouton de téléversement permet d’installer un paquet.

## Les plugins {#the-plugins}

| Plugin | Ce qu’il ajoute |
|---|---|
| [Accélération NVIDIA](./nvidia-acceleration.mdx) | CUDA et TensorRT for RTX de NVIDIA pour les modèles d’embedding, la version CUDA de llama.cpp pour les modèles de chat. |
| [Accélération AMD](./amd-acceleration.mdx) | MIGraphX d’AMD pour les modèles d’embedding sur les GPU Radeon. |
| [Accélération Intel](./intel-acceleration.mdx) | OpenVINO d’Intel pour les modèles d’embedding sur les GPU Intel. |
| [Dark Mode](./dark-mode.mdx) | Le thème sombre de ContextIndex. |

[Prise en charge des GPU par système](./gpu-support.mdx) · [Rapport de performances](https://performance.contextindex.ch/fr/)

Chaque page commence par le même aperçu (**En bref**) : compatibilité, installation, paramètres, mesures et
statistiques d’utilisation.

## Installer depuis le catalogue de plugins {#install}

1. Ouvrez [<span class="ci-ui" data-key="PluginStoreTitle">Boutique de plugins</span>](../administration/plugin-store.mdx) et recherchez le plugin par nom ou identifiant. Vérifiez que le serveur répond aux exigences du paquet.
2. Sélectionnez <span class="ci-ui" data-key="PluginCatalogInstall">Installer</span>. Avant le téléchargement, lisez les [conditions des plugins gratuits](../administration/plugins.mdx#free-plugin-terms) si elles s’affichent.
3. Vérifiez l’éditeur, les autorisations et le paquet, puis sélectionnez <span class="ci-ui" data-key="PluginApprove">Approuver</span>. Pour un plugin qui a besoin de sa propre licence, ajoutez la [licence](../administration/plugins.mdx#licenses).
4. Dans <span class="ci-ui" data-key="PluginFeatures">Fonctionnalités</span>, activez les fonctions indiquées sur la page du plugin.

La même chose fonctionne avec un paquet envoyé et avec la CLI (`contextindex plugins catalog-plugins`,
`contextindex plugins catalog-install <plugin-id>`) ; voir [CLI : plugins](../cli/plugins.md).

## Plugins gratuits et licences {#pricing}

- Les **plugins gratuits** (les packs d’accélération et Dark Mode) ne coûtent rien. Avant l’installation, vous confirmez leurs
  [conditions de plugin gratuit](../administration/plugins.mdx#free-plugin-terms) ; votre confirmation est enregistrée avec l’installation.
  Ils reçoivent automatiquement une [licence gratuite pour cet ordinateur](../administration/plugins.mdx#free-licence), usage commercial
  compris ; sans elle, ils restent inactifs.
- Les **autres plugins** demandent leur propre licence ; certains proposent une licence **Personal** gratuite pour un usage non commercial.
- Sans licence utilisable, un tel plugin ne fait rien : ContextIndex se comporte comme sans lui.

## Statistiques d’utilisation {#usage-statistics}

Lorsque les statistiques d’utilisation anonymes sont activées, les plugins de ContextIndex comptent leur utilisation sous
`feature:plugin.<plugin>.*` : uniquement des comptages et des classes, jamais de noms, de textes, de chemins ou d’utilisateurs
([Compteurs des plugins](../administration/usage-statistics.mdx#plugin-meters)).

Après l’approbation, le statut indique si l’extension est prête, nécessite une licence ou attend un redémarrage.

Filtrez les paquets installés ou les mises à jour disponibles. Après l’installation, vérifiez et approuvez le paquet dans le même volet.

[Extensions de code](../administration/settings.mdx#analyzer-registry) · [Matériel](../user-guide/local-ai-models.mdx#gpu-acceleration) · [Espaces vectoriels](../user-guide/projects.mdx#vector-spaces)
