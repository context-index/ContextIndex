---
title: "Solución de problemas"
description: "Encuentre la solución por mensaje, pantalla o síntoma y recopile la información adecuada antes de pedir ayuda."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Cada mensaje que muestra ContextIndex tiene una causa y una solución en esta documentación. Busque el texto exacto del mensaje con el
cuadro de búsqueda situado en la parte superior de la página o empiece por uno de los síntomas que se indican a continuación.

## Por síntoma {#by-symptom}

| Síntoma | Página |
|---|---|
| ContextIndex se cierra al iniciarse, no se puede acceder a la página, *400 Bad Request*, se rechaza una actualización | [ContextIndex no se inicia](./troubleshooting/startup-problems) |
| Contraseña incorrecta, una cuenta bloqueada, *El inicio de sesión externo ha fallado*, sesión cerrada, el token de configuración | [Problemas de inicio de sesión](./troubleshooting/sign-in-problems) |
| Falla una prueba de conexión PostgreSQL (conectividad, autenticación, TLS, CREATEDB, rol en tiempo de ejecución) | [Fallan las comprobaciones de la conexión PostgreSQL](./troubleshooting/postgresql-connection) |
| Falla *pgvector disponible* o *pgvector en bases de datos nuevas* | [pgvector no está disponible](./troubleshooting/pgvector-not-available) |
| Una ejecución de indexación falla, se completa con errores, permanece en cola, faltan archivos o carpetas | [Problemas de indexación](./troubleshooting/indexing-problems) |
| El chat de IA local se ejecuta en la CPU aunque hay una GPU | [No se utiliza la GPU](./troubleshooting/gpu-not-used) |
| Un agente de programación no puede iniciar ContextIndex o acceder a él, no ve ningún proyecto, recibe un 401 | [El agente de programación no puede utilizar ContextIndex](./troubleshooting/mcp-connection) |

## Por pantalla {#by-screen}

| Pantalla | Dónde se explican los problemas |
|---|---|
| Configuración inicial | [Configuración inicial → Mensajes y soluciones](./getting-started/first-run-setup#messages-and-solutions) |
| Iniciar sesión | [Problemas de inicio de sesión](./troubleshooting/sign-in-problems#the-messages) |
| Supervisión → Trabajos de indexación | [Problemas de indexación](./troubleshooting/indexing-problems) |
| IA → Modelos de IA locales | [Modelos de IA locales](./user-guide/local-ai-models), [No se utiliza la GPU](./troubleshooting/gpu-not-used) |
| Administración → Conexiones de base de datos | [Fallan las comprobaciones de la conexión PostgreSQL](./troubleshooting/postgresql-connection) |
| Administración → Base de datos | [Fallan las comprobaciones de la conexión PostgreSQL → Administración → Base de datos](./troubleshooting/postgresql-connection#administration--database-the-management-database) |
| Administración → Diagnóstico → Directiva de carpetas de origen | [Problemas de indexación → La directiva de origen](./troubleshooting/indexing-problems#the-source-policy) |

## Recopile información antes de pedir ayuda {#collect-information-before-asking-for-help}

1. **El mensaje exacto**, copiado como texto (no solo una captura de pantalla), y dónde apareció.
2. **La versión**: `contextindex version` (versión, entorno de ejecución, plataforma).
3. **La instalación**: archivo de versión, Docker o una compilación a partir del código fuente; la plataforma; modo local o central; SQLite o PostgreSQL.
4. **El registro** correspondiente al momento del problema: la consola, `journalctl -u contextindex` o `docker compose logs contextindex`.
5. **`contextindex info`**: versión, directorio de datos, base de datos y modelos en formato JSON (la cadena de conexión se oculta).
6. Para la indexación: el diagnóstico de la ejecución (Supervisión → Trabajos de indexación, seleccione la ejecución). Para la GPU: el motivo y el detalle técnico
   del panel de GPU.

Los administradores también pueden descargar un paquete de diagnóstico en **Administración → Diagnóstico** (consulte
[Diagnóstico](./administration/diagnostics)).

:::danger[Nunca comparta secretos]

Antes de publicar un registro, una configuración o un mensaje, elimine las contraseñas, las cadenas de conexión con contraseñas, las claves de API (`cix_…`), los tokens,
el token de configuración y los nombres de host privados. Las copias de seguridad y la carpeta `keys` contienen secretos: nunca los adjunte.

:::

## Páginas relacionadas {#related-pages}

- [Instalación](./installation)
- [Administración y configuración](./administration)
