---
title: "Configuration requise"
description: "Systèmes d'exploitation, processeur, mémoire et disque pour l'indexation et les modèles d'IA locaux, accélération GPU et bases de données facultatives, avec des mesures chiffrées."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex fonctionne sur une machine de développement ordinaire. Seul le programme lui-même est nécessaire : aucune installation de .NET (les archives de version
incluent l'environnement d'exécution), aucun serveur de base de données, aucun GPU, aucun Docker ni aucun service cloud. Cette page indique les besoins de chaque composant, avec
les chiffres mesurés pendant le développement.

## En un coup d'œil {#at-a-glance}

| | Minimum | Recommandé |
|---|---|---|
| Système d'exploitation | Windows x64 ou ARM64, Linux x64 ou ARM64, macOS sur Apple Silicon (voir [ci-dessous](#operating-systems)) | Windows 10/11 x64 ou une distribution Linux x64 récente |
| Processeur | Tout processeur x64 ou ARM64 | 8 cœurs ou plus pour les grands dépôts et le chat IA local |
| Mémoire (RAM) | 4 Go pour l'indexation et la recherche | 16 Go avec le chat IA local (modèles 4B) |
| Disque | Environ 1 Go pour le programme, le modèle d'embedding par défaut et les petits projets | Plusieurs Go par grand dépôt, plus les modèles de chat (0,5 à 5 Go chacun) |
| GPU | Aucun | Un GPU avec Vulkan 1.2 et un pilote récent accélère le chat IA local de 5 à 6 fois |
| Base de données | Aucune (SQLite est intégré) | PostgreSQL 13 ou version ultérieure avec pgvector pour les serveurs d'équipe et les très grands projets |
| Navigateur | Un navigateur récent | – |

## Systèmes d'exploitation {#operating-systems}

| Plateforme | Archive de distribution | Statut |
|---|---|---|
| Windows x64 | `win-x64` (`.zip`) | Vérifié : compilation complète et suites de tests |
| Linux x64 (glibc) | `linux-x64` (`.tar.gz`) | Vérifié sur Ubuntu 26.04 |
| Linux ARM64 | `linux-arm64` (`.tar.gz`) | Compilé et testé en intégration continue |
| macOS sur Apple Silicon | `osx-arm64` (`.tar.gz`) | Compilé et testé en intégration continue |
| Windows ARM64 | `win-arm64` (`.zip`) | Compilé, installé et démarré en intégration continue (Windows 11 sur ARM) ; [limites](#windows-arm64-and-intel-macs) |
| macOS sur Intel | Aucune : uniquement l'[agent client](../installation/client-agent.md) (`osx-x64`) | Le serveur ne fonctionne pas sur les Mac Intel ; [pourquoi](#windows-arm64-and-intel-macs) |
| Docker | Image pour `linux/amd64` et `linux/arm64` | Compilé et testé en intégration continue |

Linux avec musl (comme Alpine) ne dispose pas d'archive de version. Il peut être compilé à partir des sources avec `dotnet publish -r <runtime>`
et le SDK .NET 11 ; il n'est pas testé.

### Windows ARM64 et Mac Intel {#windows-arm64-and-intel-macs}

| | Windows ARM64 (`win-arm64`) | macOS sur Intel (`osx-x64`) |
|---|---|---|
| Serveur et CLI | Oui : archive, MSI et CLI en tant qu'outil .NET | Non |
| Embeddings (ONNX) | GPU via DirectML, comme sous Windows x64, ou CPU | - |
| Chat IA local (llama.cpp) | CPU uniquement : llama.cpp n'a pas de compilation Vulkan pour ARM64 | - |
| Agent client | Archive, MSI et outil .NET | Archive, pkg et outil .NET |

**Windows ARM64** dispose de toutes les fonctionnalités : indexation, recherche, outils MCP, embeddings et chat IA local. Seul le chat IA local s'exécute
sur le CPU. Le tableau de bord l'indique : sous **IA → Modèles d'IA locaux**, l'état du GPU signale que l'accélération GPU n'est pas disponible sur ce
système et que les modèles s'exécutent sur le CPU. Windows sur ARM exécute aussi l'archive `win-x64` par émulation ; l'archive native `win-arm64`
est plus rapide et utilise moins de mémoire.

**Les Mac Intel** ne disposent que de l'agent client. ONNX Runtime, qui calcule les embeddings, n'est plus compilé pour les Mac Intel après la version 1.23.2,
et ContextIndex ne livre pas une ancienne version d'ONNX Runtime privée de mises à jour de sécurité. L'agent n'a pas besoin d'ONNX Runtime : il se contente
de téléverser des fichiers, et c'est le serveur qui les indexe. Exécutez le serveur sur un autre ordinateur (Windows, Linux, un Mac avec Apple Silicon ou Docker)
et connectez le Mac Intel avec l'[agent client](../installation/client-agent.md).

Les archives de version sont **autonomes** : elles contiennent l'environnement d'exécution .NET 11. Une compilation à partir des sources qui n'est pas autonome nécessite
l'environnement d'exécution ASP.NET Core 11 sur la machine. La [CLI en tant qu'outil .NET](../cli/index.md#net-tool), facultative, dépend elle aussi du framework : elle
nécessite le SDK .NET 11 (qui inclut les environnements d'exécution .NET 11 et ASP.NET Core 11 sur lesquels elle s'exécute) et existe pour `win-x64`, `win-arm64`,
`linux-x64`, `linux-arm64` et `osx-arm64`.

Sous Linux, quelques bibliothèques système sont utilisées :

| Bibliothèque | Nécessaire pour | Paquet (Debian/Ubuntu) |
|---|---|---|
| ICU | Prise en charge des langues et des cultures dans .NET (toujours) | `libicu*` (installé sur presque toutes les distributions) |
| Environnement d'exécution OpenMP | Chat IA local (facultatif) | `libgomp1` |
| Chargeur Vulkan et pilote GPU | Accélération GPU du chat IA local (facultatif) | `libvulkan1` et Mesa ou le pilote NVIDIA |
| Git | Indexation tenant compte de Git : branches, commits, modifications non commitées, refs Git et miroirs distants (facultatif, recommandé) | `git` |

Git est également facultatif sous Windows et macOS. Sans lui, les dossiers sont lus comme de simples dossiers : la page affiche
<span class="ci-ui" data-key="GitNotAvailableHint">Installez Git et rendez-le disponible dans le PATH pour indexer des refs Git et afficher les informations du dépôt.</span>

## Processeur {#processor}

Aucun jeu d'instructions minimal n'est requis. L'environnement d'exécution de l'IA locale sélectionne au démarrage la variante CPU la plus rapide (AVX-512, AVX2, AVX ou aucune sur x64 ;
ARM64 dispose de sa propre compilation).

Utilisation du processeur :

- **L'indexation** utilise au maximum une partie des threads du processeur, par défaut **50 %** (paramètre <span class="ci-ui" data-key="IndexingMaxCpuPercent">Limite CPU de l'indexation</span>
  sous Administration → Paramètres, de 10 à 100 %). La recherche, le chat et l'interface ne sont pas limités, ce qui permet à la machine de rester
  réactive pendant l'indexation d'un grand dépôt.
- **Le calcul des embeddings** (calcul des vecteurs pour la recherche sémantique) est limité par la puissance du CPU et exécute un worker par cœur physique dans cette limite.
- **Le chat IA local** utilise par défaut la moitié des processeurs logiques lorsqu'il y en a plus de 4 (paramètre *Threads*).
- **Au repos**, l'hôte web utilise environ 1 % du CPU.

## Mémoire {#memory}

### Indexation et recherche {#indexing-and-search}

Mesures réalisées avec un grand dépôt (dotnet/efcore : 6 386 fichiers, dont 5 530 indexés ; SQLite ; AMD Ryzen AI 9 HX 370 avec 12 cœurs) :

| Opération | Durée | Pic de mémoire du processus |
|---|---|---|
| Indexation complète, sans modèle d'embedding | 180 à 220 s | 2,0 Go |
| Exécution incrémentale, sans modification | 11 à 13 s | 0,36 Go |
| Exécution incrémentale, 10 fichiers C# modifiés | 18 s | 1,2 Go |
| Calcul des embeddings avec le modèle par défaut (multilingual-e5-small int8) sur le CPU | ≈ 56 fragments/s | 0,8 Go |

Comme point de départ pour un serveur : **2 vCPU et 4 Go de RAM** pour des dizaines de milliers de documents et environ 20 utilisateurs simultanés. Il s'agit d'une
estimation, pas d'une mesure à cette échelle ; effectuez des mesures avec vos propres sources avant de dimensionner un serveur d'équipe.

Avec SQLite, les vecteurs d'un projet sont chargés en mémoire lors de la première recherche sémantique : environ un quart de leur taille en flottants (int8),
par exemple ≈ 90 Mo pour 117 000 vecteurs de 768 dimensions. Ils sont libérés après 15 minutes sans recherche sémantique, ou après une
minute en cas de pression mémoire. Les très grands projets sont mieux adaptés à [PostgreSQL avec pgvector](../installation/postgresql), qui conserve les
vecteurs dans la base de données.

### Chat IA local (facultatif) {#local-ai-chat-optional}

Un modèle de langage a besoin de mémoire pour son fichier et son cache de contexte, **en plus de** ContextIndex. Estimations avec le contexte par défaut de
8 192 jetons :

| Modèle (catalogue) | Paramètres | Téléchargement | Mémoire avec un contexte de 8k |
|---|---|---|---|
| Qwen2.5 0.5B Instruct Q4_K_M | 0,5 B | 0,46 Go | ≈ 1,0 Go |
| IBM Granite 3.3 2B Instruct Q4_K_M | 2,5 B | 1,44 Go | ≈ 2,5 Go |
| Qwen3-VL 2B Instruct Q4_K_M | 2 B | 1,45 Go | ≈ 2,8 Go |
| Qwen3 1.7B Q8_0 | 1,7 B | 1,71 Go | ≈ 3,0 Go |
| IBM Granite 4.0 Micro Q4_K_M | 3 B | 1,96 Go | ≈ 3,0 Go |
| Gemma 3 4B Instruct Q4_K_M | 3,9 B | 2,32 Go | ≈ 3,1 Go |
| Phi-4-mini Instruct Q4_K_M | 3,8 B | 2,32 Go | ≈ 3,8 Go |
| Qwen3 4B Q4_K_M (recommandé) | 4,0 B | 2,33 Go | ≈ 3,9 Go |
| Qwen3 8B Q4_K_M | 8,2 B | 4,68 Go | ≈ 6,2 Go |
| Qwen3-VL 8B Instruct Q4_K_M | 8 B | 5,38 Go | ≈ 6,9 Go |

- **16 Go de RAM** constituent un minimum confortable pour les modèles 4B en plus de ContextIndex lui-même ; Qwen3 8B nécessite 16 Go ou plus.
- Chaque chat parallèle supplémentaire utilisant un modèle nécessite un cache de contexte supplémentaire (par exemple 0,75 Go pour Qwen3 1.7B à 8 192 jetons).
- ContextIndex vérifie la mémoire avant de charger un modèle. Par défaut, les modèles chargés peuvent utiliser **75 %** de la mémoire (paramètre <span class="ci-ui" data-key="AiRtBudget">Budget mémoire pour les modèles</span>,
  de 20 à 95 %), et au maximum 2 modèles sont chargés en même temps. Dans un conteneur, c'est la limite de mémoire du conteneur
  qui compte, et non la mémoire de l'hôte.
- Le catalogue de modèles indique pour chaque modèle <span class="ci-ui" data-key="AiFits">Adapté à cette machine</span>, <span class="ci-ui" data-key="AiTight">Mémoire juste</span>
  (plus de 75 % de la mémoire disponible) ou <span class="ci-ui" data-key="AiTooLarge">Trop volumineux pour cette machine</span>.

## GPU (facultatif) {#gpu-optional}

Un GPU n'est **jamais requis**. ContextIndex l'utilise à deux endroits :

| Composant | Prise en charge du GPU | Sans GPU |
|---|---|---|
| **Chat IA local** (llama.cpp) | Windows x64, Linux x64 · Vulkan / macOS (Apple Silicon) · Metal. [Prise en charge des GPU par système](../plugins/gpu-support.mdx) | CPU |
| **Embeddings** (ONNX) | Windows (x64 et ARM64) · DirectML / macOS (Apple Silicon) · CoreML / Linux (glibc) · WebGPU (Vulkan). [Prise en charge des GPU par système](../plugins/gpu-support.mdx) | CPU |

Mesures réalisées avec un ordinateur portable de référence (AMD Ryzen AI 9 HX 370, 32 Go, NVIDIA GeForce RTX 5080 Laptop GPU avec 16 Go) :

| Modèle | Génération sur le CPU | Génération sur le GPU | Mémoire vidéo |
|---|---|---|---|
| Qwen3 1.7B Q8_0 | 25 à 28 jetons/s | 144 à 156 jetons/s | 2,5 Go |
| Qwen3 4B Q4_K_M | 21 à 23 jetons/s | 116 jetons/s | 3,3 Go |
| Qwen3 8B Q4_K_M | 12 à 13 jetons/s | 61 à 63 jetons/s | 5,4 Go |

- **Les GPU intégrés** partagent la mémoire système. Ils ne sont utilisés que lorsqu'aucun GPU dédié n'est utilisable, ou lorsque vous les sélectionnez, et uniquement
  si un bref autotest montre qu'ils atteignent au moins 90 % de la vitesse du CPU. Certains GPU intégrés sont plus lents que le CPU ou rencontrent des erreurs avec leur
  pilote ; ContextIndex continue alors à utiliser le CPU et en indique la raison.
- **Les petits GPU** (2 à 4 Go) exécutent une partie d'un modèle lorsqu'au moins la moitié de ses couches tiennent dans la mémoire vidéo libre.
- La première réponse après l'installation de ContextIndex ou d'un nouveau pilote est plus lente, une seule fois (environ 13 s mesurées), pendant que le pilote compile ses
  shaders.

Lorsque le GPU n'est pas utilisé alors qu'il est installé, consultez [Le GPU n'est pas utilisé](../troubleshooting/gpu-not-used).

## Disque {#disk}

| Élément | Taille |
|---|---|
| Le programme (archive de version, extraite) | Application .NET autonome avec les bibliothèques natives de sa plateforme. L'environnement d'exécution de l'IA locale ajoute de 6 Mo (macOS ARM64) à 30 Mo (Linux x64) ; le backend GPU Vulkan ajoute 52 Mo (Windows x64) ou 55 Mo (Linux x64). |
| Modèle d'embedding par défaut (multilingual-e5-small, int8) | Environ 135 Mo à télécharger |
| Autres modèles d'embedding du catalogue | De 217 Mo (EmbeddingGemma 300M) à 2,4 Go (Qwen3-Embedding 0.6B) |
| Modèles de chat | De 0,46 Go à 4,68 Go chacun (voir le tableau ci-dessus) |
| Index d'un projet | Dépend des sources et du modèle d'embedding. Mesures : dotnet/efcore avec 5 530 documents et 72 340 fragments (vecteurs à 384 dimensions) = base de données SQLite de **853 Mo** ; un projet avec 16 000 documents et 117 000 fragments (vecteurs à 768 dimensions) = **1,4 Go** |
| Sauvegardes | Une sauvegarde avant chaque mise à niveau de la base de données et à chaque `contextindex backup` : une copie complète des bases de données SQLite. Les sauvegardes ne sont jamais supprimées automatiquement. |

Tout est stocké dans le [répertoire de données](../administration/data-directory). Assurez-vous que son disque dispose de suffisamment d'espace pour les index, les
modèles et au moins une copie supplémentaire des bases de données : une mise à niveau ne s'exécute pas sans sauvegarde vérifiée, et le message indique l'espace
manquant.

## Bases de données {#databases}

| | SQLite (par défaut) | PostgreSQL avec pgvector |
|---|---|---|
| Installation | Aucune : intégré | PostgreSQL **13 ou version ultérieure** avec l'extension **pgvector** |
| Rôle | – | Un rôle avec **CREATEDB** (chaque projet dispose de sa propre base de données) |
| Adapté à | Une machine ; projets jusqu'à environ 50 000 fragments ou 1 Go par base de données de projet | Serveurs d'équipe, nombreux utilisateurs, très grands projets |

ContextIndex recommande PostgreSQL lorsqu'un projet SQLite dépasse 50 000 fragments ou 1 Go (il l'indique sur la page du projet et
en avertit les administrateurs une fois). Consultez [SQLite](../installation/sqlite) et [PostgreSQL avec pgvector](../installation/postgresql).

## Réseau {#network}

- **Le mode Local** (par défaut) écoute uniquement sur `127.0.0.1:5184` : rien n'est accessible depuis d'autres ordinateurs, aucune règle de pare-feu n'est
  nécessaire.
- **Un serveur d'équipe** fonctionne en mode Central derrière un proxy inverse avec HTTPS. L'interface web maintient une connexion persistante (WebSocket) ;
  le proxy doit transmettre les demandes de mise à niveau WebSocket.
- **Les téléchargements** de modèles nécessitent un accès HTTPS à `huggingface.co` et à son CDN (`*.hf.co`), ou à un miroir configuré par un administrateur.
  Les modèles peuvent également être copiés manuellement sur les machines sans accès à Internet.

## Pages connexes {#related-pages}

- [Démarrage rapide](./quick-start)
- [Installation](../installation/)
- [Modèles d'IA locaux](../user-guide/local-ai-models)
- [Le GPU n'est pas utilisé](../troubleshooting/gpu-not-used)
