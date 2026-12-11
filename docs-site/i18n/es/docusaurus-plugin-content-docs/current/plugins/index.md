---
title: "Plugins"
description: "Los plugins de ContextIndex, una página cada uno: qué añade cada uno, si es gratuito, qué necesita, cómo instalarlo desde el catálogo de plugins, sus ajustes y lo que se ha medido."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex funciona sin ningún plugin. Los **plugins de ContextIndex** añaden aceleración por hardware
y el tema oscuro. Los publica ContextIndex, están firmados con su clave de editor y
se publican con cada versión de ContextIndex con exactamente la misma versión
([sincronización de versiones](../administration/plugins.mdx#version-lockstep)).

Cómo se cargan, se aprueban, se licencian y se conectan los plugins a los puntos de extensión es el propio sistema de plugins, descrito en
Administración: [Plugins](../administration/plugins.mdx), [Datos de los plugins](../administration/plugin-data.mdx) y
[Páginas, tarjetas y temas de los plugins](../administration/plugin-ui.mdx).

Para ver el siguiente paso de un complemento instalado, ejecuta `contextindex plugins status <plugin-id>`.

Abre el nombre de un plugin para ver su resumen, permisos, licencia, datos y detalles técnicos.

Busca por nombre, editor o aportación. Usa los filtros para encontrar los plugins que requieren atención y abre la siguiente acción en la fila. Usa el botón de subida para instalar un paquete.

## Los plugins {#the-plugins}

| Plugin | Qué añade |
|---|---|
| [Aceleración NVIDIA](./nvidia-acceleration.mdx) | CUDA y TensorRT for RTX de NVIDIA para modelos de embeddings, la compilación CUDA de llama.cpp para modelos de chat. |
| [Aceleración AMD](./amd-acceleration.mdx) | MIGraphX de AMD para modelos de embeddings en GPU Radeon. |
| [Aceleración Intel](./intel-acceleration.mdx) | OpenVINO de Intel para modelos de embeddings en GPU Intel. |
| [Dark Mode](./dark-mode.mdx) | El tema oscuro de ContextIndex. |

[Compatibilidad con GPU por sistema operativo](./gpu-support.mdx) · [Informe de rendimiento](https://performance.contextindex.ch/es/)

Cada página empieza con el mismo resumen (**De un vistazo**): compatibilidad, instalación, ajustes, mediciones y estadísticas de uso.

## Instalar desde el catálogo de plugins {#install}

1. Abre [<span class="ci-ui" data-key="PluginStoreTitle">Tienda de plugins</span>](../administration/plugin-store.mdx) y busca el plugin por nombre o identificador. Comprueba si el servidor cumple los requisitos del paquete.
2. Selecciona <span class="ci-ui" data-key="PluginCatalogInstall">Instalar</span>. Antes de la descarga, lee las [condiciones de los plugins gratuitos](../administration/plugins.mdx#free-plugin-terms) si aparecen.
3. Revisa el editor, los permisos y el paquete y selecciona <span class="ci-ui" data-key="PluginApprove">Aprobar</span>. Para un plugin que necesita una licencia propia, añade la [licencia](../administration/plugins.mdx#licenses).
4. En <span class="ci-ui" data-key="PluginFeatures">Funciones</span>, activa las funciones indicadas en la página del plugin.

Lo mismo funciona con un paquete subido y con la CLI (`contextindex plugins catalog-plugins`,
`contextindex plugins catalog-install <plugin-id>`); consulta [CLI: plugins](../cli/plugins.md).

## Plugins gratuitos y licencias {#pricing}

- Los **plugins gratuitos** (los paquetes de aceleración y Dark Mode) no cuestan nada. Antes de instalarlos confirma sus
  [condiciones de plugin gratuito](../administration/plugins.mdx#free-plugin-terms); la confirmación se guarda con el registro de instalación.
  Reciben automáticamente una [licencia gratuita para este equipo](../administration/plugins.mdx#free-licence), uso comercial incluido; sin
  ella permanecen inactivos.
- Los **demás plugins** necesitan una licencia propia; algunos ofrecen una licencia **Personal** gratuita para uso no comercial.
- Sin una licencia utilizable, un plugin de este tipo no hace nada: ContextIndex se comporta como sin él.

## Estadísticas de uso {#usage-statistics}

Cuando las estadísticas de uso anónimas están activadas, los plugins de ContextIndex cuentan su uso como `feature:plugin.<plugin>.*`: solo
recuentos y clases, nunca nombres, textos, rutas ni usuarios ([Contadores de plugins](../administration/usage-statistics.mdx#plugin-meters)).

Tras la aprobación, el estado indica si el complemento está listo, necesita una licencia o requiere reiniciar.

Filtra por paquetes instalados o actualizaciones disponibles. Tras instalar un paquete, revísalo y apruébalo en el mismo panel lateral.

[Extensiones de código](../administration/settings.mdx#analyzer-registry) · [Hardware](../user-guide/local-ai-models.mdx#gpu-acceleration) · [Espacios vectoriales](../user-guide/projects.mdx#vector-spaces)
