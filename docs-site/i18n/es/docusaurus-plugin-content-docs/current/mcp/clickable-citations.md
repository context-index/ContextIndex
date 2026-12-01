---
title: Fuentes con enlaces en asistentes de programación
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

import Screenshot from '@site/src/components/Screenshot';

En Claude Code o Codex CLI, solicite fuentes numeradas y abra el enlace al archivo y la línea en la respuesta del terminal. En Cursor o VS Code Copilot, abra el enlace en el chat. El terminal o el editor determina cómo abrir el archivo y si se respeta el número de línea. Los clientes que muestran recursos MCP también permiten abrir el pasaje indexado.

Si el cliente comparte las carpetas de trabajo, ContextIndex asocia la fuente con una copia local. Cuando faltan los metadatos del repositorio, puede bastar un nombre de carpeta único. Sin coincidencias, el enlace del panel abre las líneas indexadas. Para obtener ese enlace con stdio, configure `ContextIndex:PublicBaseUrl`.

En el perfil, seleccione el archivo local, el panel o ambos (opción predeterminada). HTTP utiliza la opción guardada. Stdio ofrece ambos destinos. La instrucción `cite_sources` solicita enlaces Markdown numerados.

<Screenshot name="profile/citation-links" alt="Enlaces a fuentes en asistentes de programación" />

Con stdio, `changedSinceIndexing` indica que han cambiado tanto la confirmación del repositorio como las líneas citadas. Con `deletedLocally` se omite el enlace local. HTTP indica `unverified` porque la copia está en el equipo cliente.

[Conectar el cliente](./connect-a-client.md)
