---
title: "contextindex search"
description: "Rechercher dans l'index en ligne de commande : modes, filtre par projet, nombre de résultats, format de sortie et avertissements."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex search` effectue la même recherche que la page de recherche de l'application web et `GET /api/v1/search`, directement sur l'index local. Cette commande est
pratique pour vérifier un index dans un terminal ou un script sans vous connecter.

```text
contextindex search <query> [--project <id>] [--mode hybrid|keyword|semantic] [--limit <n>] [--data <data-directory>]
```

| Argument / option | Valeur par défaut | Effet |
|---|---|---|
| `<query>` | obligatoire | Le texte à rechercher. Plusieurs mots forment une seule requête (`search order status` recherche « order status ») ; placez-la entre guillemets pour préserver les caractères du shell. |
| `--project <id>` | tous les projets | Recherche dans un seul projet. La CLI lit tous les projets (elle agit en tant que lecteur local). |
| `--mode <mode>` | `hybrid` | `hybrid` (mots-clés et embeddings combinés), `keyword` (recherche en texte intégral uniquement) ou `semantic` (embeddings uniquement). |
| `--limit <n>` | `10` | Nombre de résultats à afficher : taille de la première page, limitée à une valeur comprise entre 1 … la taille de page maximale configurée (*Paramètres*, `50` par défaut). Si la valeur n'est pas un nombre : `10`. |

Seule la première page est affichée ; aucune option de pagination n'est disponible. Les filtres de l'application web et de l'API (types, branche, préfixe de chemin,
éléments approuvés uniquement, éléments commités uniquement) ne sont pas disponibles ici.

## Sortie {#output}

```text
4 result(s), mode keyword, 629 ms

[1.000] shop:docs/database/schema.sql:47-50  (keyword) sales.Customers
    BEGIN
        UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;
        SELECT Id, Status FROM sales.Orders WHERE Id = @OrderId;
    END;

[0.989] shop:docs/backend/Orders.cs:6-13  (keyword) Order
    [Table("Orders", Schema = "sales")]
    public sealed class Order
    …
```

- La première ligne : le nombre **total** de correspondances (pas uniquement celles affichées), le mode **utilisé** et la durée en
  millisecondes. Lorsqu'un plugin de réordonnancement de la recherche est sélectionné, elle se termine par `, reranked by <name>` ou, lorsque le
  réordonnanceur n'a pas été utilisé cette fois, par `, fused order (reranker <name>: <reason>)` (`timeout`, `failed`, `refused`, `invalid-output`).
  Voir [Réordonnancement](../user-guide/search#reranking).
- Chaque résultat : `[score] project:source/path:start-end  (matched by) title`, suivi d'un extrait de **six lignes** au maximum, indenté
  de quatre espaces. `source` est le nom du dossier source, `start-end` la plage de lignes de l'extrait. « Correspondance par » vaut `keyword`,
  `semantic`, ou `hybrid` lorsque les deux ont trouvé le passage.
- Les avertissements sont affichés sur stderr sous forme de lignes `warning: …` avant les résultats.

Le mode utilisé peut différer du mode demandé : lorsqu'aucun embedding n'est disponible pour les projets dans lesquels la recherche est effectuée, la recherche hybride se rabat
sur les mots-clés.

## Avertissements {#warnings}

| Avertissement (stderr) | Cause | Solution |
|---|---|---|
| <span class="ci-msg">warning: No readable projects match the request.</span> | Il n'y a aucun projet, ou `--project` désigne un identifiant qui n'existe pas. | `contextindex projects list`. |
| <span class="ci-msg">warning: Embedding model '&lt;profile&gt;' is unavailable: Model files for '&lt;model&gt;' are not installed. Download them under Administration &gt; Embedding models or run 'contextindex models download &lt;model&gt;', or copy model.onnx, tokenizer.json into &lt;data&gt;/models/&lt;model&gt;.</span> | Le modèle d'embedding du projet ne se trouve pas dans ce répertoire de données. | [`contextindex models download`](./models.md), puis [`contextindex index`](./index-command.md) pour générer les embeddings des fragments en attente. |
| <span class="ci-msg">warning: Semantic search is unavailable for the selected projects; results are keyword-only.</span> | Suit l'avertissement ci-dessus en mode hybride. | Comme ci-dessus. En mode `semantic`, la recherche renvoie à la place 0 résultat. |

## Erreurs {#errors}

| Message | Code de sortie | Cause |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex search &lt;query&gt; [--project id] [--mode hybrid\|keyword\|semantic]</span> | `2` | Aucune requête. |
| <span class="ci-msg">error: Mode must be hybrid, keyword or semantic.</span> | `2` | Une autre valeur a été fournie pour `--mode`. |

Une recherche sans résultat n'est pas une erreur : code de sortie `0`.

## Exemples {#examples}

```bash
contextindex search "token validation"
contextindex search "order status" --project shop --mode keyword --limit 3
contextindex search "Kündigung Vertrag" --mode semantic        # multilingual embeddings
```

PowerShell ne nécessite aucune syntaxe différente ; placez la requête entre guillemets de la même manière.

## Pages connexes {#related-pages}

- [Recherche](../user-guide/search.mdx) dans le guide utilisateur : modes, filtres et classement.
- [Modèles et embeddings](../user-guide/models-and-embeddings.mdx).
- [contextindex index](./index-command.md) et [contextindex models](./models.md).
