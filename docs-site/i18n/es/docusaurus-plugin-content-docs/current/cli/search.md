---
title: "contextindex search"
description: "Busque en el índice desde la línea de comandos: modos, filtro por proyecto, número de resultados, formato de salida y advertencias."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex search` ejecuta la misma búsqueda que la página Buscar de la aplicación web y `GET /api/v1/search`, directamente sobre el índice local. Resulta
útil para comprobar un índice desde un terminal o un script sin iniciar sesión.

```text
contextindex search <query> [--project <id>] [--mode hybrid|keyword|semantic] [--limit <n>] [--data <data-directory>]
```

| Argumento / opción | Predeterminado | Efecto |
|---|---|---|
| `<query>` | obligatorio | El texto de búsqueda. Varias palabras forman una sola consulta (`search order status` busca «order status»); escríbala entre comillas para conservar los caracteres del shell. |
| `--project <id>` | todos los proyectos | Busca en un proyecto. La CLI lee todos los proyectos (actúa como lector local). |
| `--mode <mode>` | `hybrid` | `hybrid` (palabras clave y embeddings combinados), `keyword` (solo búsqueda de texto completo) o `semantic` (solo embeddings). |
| `--limit <n>` | `10` | Resultados que se muestran: el tamaño de página de la primera página, limitado al intervalo entre 1 y el tamaño máximo de página configurado (*Configuración*, predeterminado `50`). Si no es un número: `10`. |

Solo se muestra la primera página; no hay ninguna opción de paginación. Los filtros de la aplicación web y la API (tipos, rama, prefijo de ruta,
solo aprobados, solo con commit) no están disponibles aquí.

## Salida {#output}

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

- La primera línea: el número **total** de coincidencias (no solo las que se muestran), el modo **utilizado** y el tiempo en
  milisegundos. Mientras hay un plugin reordenador de búsqueda seleccionado, termina con `, reranked by <name>` o, cuando el reordenador no se
  usó esta vez, `, fused order (reranker <name>: <reason>)` (`timeout`, `failed`, `refused`, `invalid-output`). Consulte
  [Reordenación](../user-guide/search#reranking).
- Cada resultado: `[score] project:source/path:start-end  (matched by) title`, seguido de un máximo de **seis líneas** del extracto, con una sangría
  de cuatro espacios. `source` es el nombre de la carpeta de origen y `start-end`, el intervalo de líneas del extracto. «Matched by» es `keyword`,
  `semantic` o `hybrid` cuando ambos métodos han encontrado el pasaje.
- Las advertencias se escriben en stderr como líneas `warning: …` antes de los resultados.

El modo utilizado puede diferir del solicitado: cuando no hay embeddings disponibles para los proyectos en los que se busca, la búsqueda híbrida recurre
a las palabras clave.

## Advertencias {#warnings}

| Advertencia (stderr) | Causa | Solución |
|---|---|---|
| <span class="ci-msg">warning: No readable projects match the request.</span> | No hay proyectos o `--project` especifica un id que no existe. | `contextindex projects list`. |
| <span class="ci-msg">warning: Embedding model '&lt;profile&gt;' is unavailable: Model files for '&lt;model&gt;' are not installed. Download them under Administration &gt; Embedding models or run 'contextindex models download &lt;model&gt;', or copy model.onnx, tokenizer.json into &lt;data&gt;/models/&lt;model&gt;.</span> | El modelo de embeddings del proyecto no se encuentra en este directorio de datos. | [`contextindex models download`](./models.md) y, después, [`contextindex index`](./index-command.md) para generar los embeddings de los fragmentos pendientes. |
| <span class="ci-msg">warning: Semantic search is unavailable for the selected projects; results are keyword-only.</span> | Aparece después de la advertencia anterior en modo híbrido. | Igual que arriba. En modo `semantic`, la búsqueda devuelve 0 resultados en su lugar. |

## Errores {#errors}

| Mensaje | Código de salida | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex search &lt;query&gt; [--project id] [--mode hybrid\|keyword\|semantic]</span> | `2` | Falta la consulta. |
| <span class="ci-msg">error: Mode must be hybrid, keyword or semantic.</span> | `2` | Otro valor para `--mode`. |

Una búsqueda sin resultados no es un error: código de salida `0`.

## Ejemplos {#examples}

```bash
contextindex search "token validation"
contextindex search "order status" --project shop --mode keyword --limit 3
contextindex search "Kündigung Vertrag" --mode semantic        # multilingual embeddings
```

PowerShell no requiere una sintaxis distinta; escriba la consulta entre comillas de la misma forma.

## Páginas relacionadas {#related-pages}

- [Buscar](../user-guide/search.mdx) en la guía del usuario: modos, filtros y ordenación por relevancia.
- [Modelos y embeddings](../user-guide/models-and-embeddings.mdx).
- [contextindex index](./index-command.md) y [contextindex models](./models.md).
