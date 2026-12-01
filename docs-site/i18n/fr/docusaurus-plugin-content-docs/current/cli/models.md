---
title: "contextindex models"
description: "Répertoriez, téléchargez, vérifiez et supprimez les modèles d'embedding locaux en ligne de commande, avec acceptation des licences, miroirs et installation hors ligne."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex models` gère les **modèles d'embedding** du catalogue : les modèles qui transforment le texte en vecteurs pour la recherche sémantique et
hybride. Ils s'exécutent localement avec le moteur d'exécution ONNX intégré. Cette commande est l'équivalent en ligne de commande de *IA → Modèles et
embeddings*.

```text
contextindex models [list]
contextindex models download [model] [--accept-license]
contextindex models verify [model]
contextindex models delete [model]
```

`[model]` est un identifiant du catalogue ; sans cet argument, chaque sous-commande utilise le modèle par défaut **`multilingual-e5-small`**. `contextindex models`
seul équivaut à `models list`.

:::note[Modèles d'embedding uniquement]

Les modèles du chat IA (fichiers GGUF pour llama.cpp) ne sont pas gérés par la CLI : téléchargez-les et attribuez-les dans l'application web sous
[Modèles d'IA locaux](../user-guide/local-ai-models).

:::

## models list {#models-list}

```text
multilingual-e5-small  not installed  129 MB  multilingual-e5-small (int8, 384 dimensions)  [Fast; MIT]
multilingual-e5-small-fp16  not installed  240 MB  multilingual-e5-small (fp16, 384 dimensions, GPU)  [None; MIT]
embeddinggemma-300m  not installed  207 MB  EmbeddingGemma 300M (4-bit, 768 dimensions)  [BestQuality; Gemma Terms of Use, needs --accept-license]
qwen3-embedding-0.6b  not installed  2300 MB  Qwen3-Embedding 0.6B (fp32, 1024 dimensions)  [Large; Apache-2.0]
bge-m3  not installed  2178 MB  BGE-M3 (fp32, 1024 dimensions)  [Large; MIT]
snowflake-arctic-embed-l-v2.0  not installed  559 MB  Snowflake Arctic Embed L v2.0 (int8, 1024 dimensions)  [Large; Apache-2.0]
```

Chaque ligne indique : l'identifiant, `installed` ou `not installed` (dans ce répertoire de données), la taille du téléchargement en Mo, le nom d'affichage et, entre crochets,
la recommandation et la licence. Les recommandations sont `Fast` (le plus petit et le plus rapide, utilisé par défaut), `BestQuality` (meilleure qualité
mesurée, y compris pour le code source), `Large` (qualité élevée, téléchargement volumineux et exécution lente sur le CPU) et `None`. Les modèles portant la mention
`needs --accept-license` sont soumis à des conditions de licence qui doivent être acceptées avant le téléchargement. Pour savoir quel modèle convient à quel projet, consultez
[Modèles et embeddings](../user-guide/models-and-embeddings.mdx).

## models download {#models-download}

Télécharge les fichiers du modèle, vérifie chaque fichier par rapport au **SHA-256** et à la taille fixés dans le catalogue, puis les installe dans
`<data>/models/<model>`. La progression s'affiche en pourcentage sur stderr. En cas de réussite :
<span class="ci-msg">Model '&lt;model&gt;' installed and verified. A running server embeds pending chunks with its next indexing run.</span>

- Les fichiers sont écrits dans un dossier temporaire à côté du dossier cible et ne sont déplacés vers leur destination qu'après avoir tous été vérifiés. Un téléchargement échoué
  ou interrompu laisse la version installée (le cas échéant) inchangée ; les fichiers restants des tentatives précédentes sont supprimés lors du
  téléchargement suivant.
- Aucun fichier n'est écrit au-delà de sa taille indiquée dans le catalogue (plus une petite marge) avant sa vérification.
- Un nouveau téléchargement remplace les fichiers installés.
- Une application web en cours d'exécution utilisant le même répertoire de données utilise le modèle lors de sa prochaine exécution d'indexation. Les embeddings des fragments existants des projets qui utilisent le
  modèle sont alors calculés (ou le sont par [`contextindex index`](./index-command.md)).

### Acceptation de la licence {#license-acceptance}

Les modèles soumis à des conditions de licence (actuellement **EmbeddingGemma**, Gemma Terms of Use) nécessitent `--accept-license`. Sans cette option :

<span class="ci-msg">error: 'embeddinggemma-300m' is licensed under the Gemma Terms of Use (https://ai.google.dev/gemma/terms). Read the
terms and repeat with --accept-license to accept them.</span> (code de sortie `2`)

Avec `--accept-license`, l'acceptation est inscrite dans le journal d'audit (`model.license-accepted`, acteur `cli`, avec la licence et son
URL) avant le début du téléchargement.

### Miroirs et installation hors ligne {#mirrors-and-offline-installation}

Par défaut, les fichiers proviennent du dépôt d'origine du modèle sur Hugging Face. Pour les réseaux d'entreprise, définissez
`ContextIndex__Models__DownloadBaseUrl` sur un miroir compatible avec Hugging Face (même structure de chemins,
`{base}/{organization}/{repository}/resolve/{revision}/{file}`). La vérification SHA-256 s'applique dans les deux cas.

Sans aucun accès réseau, copiez les fichiers du modèle (pour le modèle par défaut, `model.onnx` et `tokenizer.json`) dans
`<data>/models/<model>` et exécutez `contextindex models verify <model>`.

### Erreurs {#download-errors}

| Message | Code de sortie | Cause et solution |
|---|---|---|
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` | L'identifiant ne figure pas dans le catalogue. `contextindex models list` affiche les identifiants disponibles. |
| <span class="ci-msg">error: Checksum mismatch for &lt;file&gt;: expected &lt;sha256&gt;, got &lt;sha256&gt;.</span> | `2` | Le téléchargement (ou le miroir) a fourni des octets différents de ceux attendus. Rien n'a été installé ; réessayez et vérifiez le miroir. |
| <span class="ci-msg">error: &lt;file&gt; is larger than expected (…).</span> | `2` | Le serveur a envoyé plus de données que le catalogue ne l'autorise. Rien n'a été installé. |
| `Unhandled exception. System.Net.Http.HttpRequestException: …` | autre | Aucune connexion au serveur de téléchargement (hors ligne, proxy, pare-feu, URL du miroir incorrecte). Vérifiez le réseau ou utilisez un miroir ou l'installation hors ligne. |

## models verify {#models-verify}

Vérifie que chaque fichier d'un modèle installé est présent et possède le SHA-256 attendu.

| Sortie | Code de sortie |
|---|---|
| <span class="ci-msg">All model files are present and verified.</span> | `0` |
| <span class="ci-msg">&lt;file&gt; is missing in &lt;data&gt;/models/&lt;model&gt;.</span> | `1` |
| <span class="ci-msg">&lt;file&gt; has an unexpected checksum.</span> | `1` |
| <span class="ci-msg">Unknown catalog model; custom models are not verified.</span> | `1` |

## models delete {#models-delete}

Supprime le dossier du modèle dans `<data>/models`.

| Sortie | Code de sortie |
|---|---|
| <span class="ci-msg">Model '&lt;model&gt;' deleted. Its vectors are removed by maintenance once no profile uses it.</span> | `0` |
| <span class="ci-msg">Model '&lt;model&gt;' is not installed.</span> | `1` |
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` |

Les projets dont le profil d'embedding utilise un modèle supprimé passent à la recherche par mots-clés (avec un avertissement) jusqu'à ce que le modèle soit
réinstallé. Les vecteurs stockés sont conservés jusqu'à ce qu'aucun profil d'embedding n'utilise plus le modèle.

## Exemples {#examples}

```bash
contextindex models                                        # list
contextindex models download                               # the default model (129 MB)
contextindex models download qwen3-embedding-0.6b
contextindex models download embeddinggemma-300m --accept-license
contextindex models verify multilingual-e5-small
```

Docker :

```bash
docker compose exec contextindex contextindex models download
```

## Pages connexes {#related-pages}

- [Modèles et embeddings](../user-guide/models-and-embeddings.mdx) : choix d'un modèle, profils et recalcul des embeddings.
- [Modèles d'IA locaux](../user-guide/local-ai-models) : les modèles de chat.
- [contextindex search](./search.md) et [contextindex index](./index-command.md).
