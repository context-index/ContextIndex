---
title: Administración y configuración
description: Quién administra ContextIndex, qué se establece en la aplicación y qué en la configuración, y todas las páginas de administración.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Esta sección está dirigida a quienes gestionan ContextIndex: en un portátil, el propio usuario; en un servidor de equipo, los administradores.

## Quién puede administrar {#who-may-administer}

Solo los usuarios con el rol **Administrador** ven las páginas de esta sección y las páginas administrativas de la guía del usuario (los
paneles, los modelos, los plugins y los clientes OAuth). El primer administrador se crea durante la
[configuración inicial](./getting-started/first-run-setup); los demás administradores se designan en [Usuarios y acceso](./administration/users-and-access) o mediante
un grupo del proveedor de identidad ([Inicio de sesión único](./administration/single-sign-on)). Las páginas de administración requieren una sesión iniciada en el navegador. A través de la
API HTTP solo puede administrar una clave de API con el ámbito `admin` cuyo propietario sea administrador ([ámbitos de las claves](./http-api/authentication#key-scopes));
las demás claves de API y los tokens OAuth nunca pueden.

## ¿En la aplicación o en la configuración? {#application-or-configuration}

| | Se establece en la aplicación | Se establece en la configuración |
|---|---|---|
| Dónde | En las páginas de esta sección; se guarda en la base de datos de gestión | `appsettings.json`, variables de entorno `ContextIndex__…`, línea de comandos |
| Quién | Los administradores, mientras ContextIndex está en ejecución; los cambios quedan registrados en el registro de auditoría | El operador, antes de que se inicie el servidor |
| Qué | Valores predeterminados de indexación y búsqueda, retención, usuarios y permisos, canales de notificación, umbrales de supervisión, conexiones de base de datos, aprobaciones de plugins, comprobación de actualizaciones, interruptor de estadísticas de uso, chat de IA | Modo de implementación, directorio de datos, base de datos, dirección pública, proxies, inicio de sesión único, qué se puede descargar o exponer, límites de solicitudes |
| Referencia | La página de cada pantalla | [Referencia de configuración](./administration/configuration-reference) |

Cuando existen ambas opciones, la configuración establece la política y la aplicación permite elegir dentro de sus límites: `ContextIndex:Chat:Allowed=false` deshabilita
el interruptor del chat, `ContextIndex:Updates:Allowed=false` deshabilita la comprobación de actualizaciones y un valor configurado de `ContextIndex:Database:Provider` deshabilita la
selección de base de datos en la página [Base de datos](./administration/database).

## Las páginas {#the-pages}

{/* ContextIndex Cloud (administration/contextindex-cloud) is not listed here on purpose; see docs-site/sidebars.ts. */}

| Página | Para qué sirve |
|---|---|
| [Modos local y central](./administration/deployment-modes) | Un solo equipo o un servidor de equipo. |
| [Ejecución como servicio](./administration/running-as-a-service) | Iniciar ContextIndex con el equipo (servicio de Windows, systemd, launchd). |
| [Usuarios y acceso](./administration/users-and-access) | Cuentas, roles y permisos de proyecto. |
| [Métodos de inicio de sesión](./administration/sign-in-methods) | Segundos factores, claves de acceso, enlaces de inicio de sesión y SMS, y quién debe usarlos. |
| [Recuperación de contraseña](./administration/password-recovery) | Códigos de recuperación, enlaces de restablecimiento por correo electrónico y restablecimientos por un administrador. |
| [Inicio de sesión único](./administration/single-sign-on) | Inicio de sesión con el proveedor de identidad de la empresa (OpenID Connect). |
| [Clientes OAuth](./administration/oauth-clients) | Clientes MCP que inician sesión con OAuth. |
| [Seguridad y auditoría](./administration/security-and-audit) | El registro de auditoría. |
| [Diagnóstico](./administration/diagnostics) | Estado, configuración y paquete de diagnóstico. |
| [Configuración de supervisión](./administration/monitoring) | Recopilación, retención, umbrales de alerta y presupuestos de supervisión. |
| [Observabilidad](./administration/observability) | Métricas, trazas y registros para OpenTelemetry y Prometheus. |
| [Registros](./administration/logs) | El registro del servidor: filtros, entradas, exportación y eliminación. |
| [Notificaciones](./administration/notifications) | Canales de correo electrónico, Telegram y webhooks, y los eventos que transmiten. |
| [Base de datos](./administration/database) | La base de datos de gestión. |
| [Conexiones de base de datos](./administration/database-connections) | El servidor PostgreSQL para las bases de datos de los proyectos. |
| [Búsqueda vectorial](./administration/vector-search) | La búsqueda vectorial integrada y cómo elegir el motor por proyecto. |
| [Configuración](./administration/settings) | Valores predeterminados de indexación, búsqueda, tipos de archivo, adjuntos, grafos y retención. |
| [Rendimiento de la indexación](./administration/indexing-performance) | Workers, lotes y el planificador de embeddings de las ejecuciones de indexación. |
| [Límites de recursos](./administration/resource-limits) | Cuánto del procesador, las GPU y las NPU puede usar ContextIndex. |
| [Plugins](./administration/plugins) | Plugins, editores y paquetes aprobados, puntos de extensión y aceleración por GPU. |
| [Sección Plugins](./plugins) | Los plugins de ContextIndex, una página cada uno: paquetes de aceleración y Dark Mode. |
| [Actualizaciones](./administration/updates) | La comprobación opcional de actualizaciones. |
| [Estadísticas de uso anónimas](./administration/usage-statistics) | Qué se envía, la vista previa y el interruptor. |
| [Referencia de configuración](./administration/configuration-reference) | Todas las claves de configuración. |
| [El directorio de datos](./administration/data-directory) | Dónde se almacenan los datos, el anillo de claves y las copias de seguridad. |
| [Refuerzo de la seguridad](./administration/security-hardening) | La lista de comprobación para un servidor de equipo. |
