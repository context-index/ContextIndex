---
title: "ContextIndex no se inicia"
description: "El host web se cierra al iniciarse o no se puede acceder a la página: puertos, nombres de host, actualizaciones de la base de datos, errores de configuración, el directorio de datos y bibliotecas del sistema que faltan."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Cuando ContextIndex no se inicia, el motivo aparece en el **registro** del host web: la ventana de la consola (inícielo desde un terminal para que
no se cierre), el registro de systemd (`journalctl -u contextindex`), el archivo de registro del agente de inicio o `docker compose logs contextindex`.
Un ContextIndex en ejecución guarda además su registro en `<data>/logs` ([almacén de registros local](../administration/observability#local-log-store)), pero un inicio que falla
pronto puede no dejar nada allí, así que consulte primero las salidas anteriores.

## Las primeras líneas de un inicio correcto {#the-first-lines-of-a-healthy-start}

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: <folder>; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
info: Microsoft.Hosting.Lifetime[0]
      Application started. Press Ctrl+C to shut down.
```

Compruebe el directorio de datos y la base de datos en la primera línea: muchos casos de «pérdida de datos» se deben a un proceso que se ejecuta con otra cuenta o
con otro valor de `ContextIndex__DataDirectory` y, por tanto, accede a otra instalación (vacía). `database:` indica el proveedor y de dónde procede
la elección: `default`, `database.json` (elegido durante la configuración inicial) o `configuration`.

## Mensajes al iniciarse {#messages-at-start}

| Mensaje en el registro | Causa | Solución |
|---|---|---|
| *Failed to bind to address http://127.0.0.1:5184: address already in use.* | Otro programa, o una segunda instancia de ContextIndex, utiliza el puerto. | Deténgalo o inicie ContextIndex con `--urls http://127.0.0.1:<port>` (o `ASPNETCORE_URLS`). |
| `The PostgreSQL management database needs an upgrade to this ContextIndex version (…)` | Se ha iniciado una nueva versión con una base de datos PostgreSQL: el host web no actualiza PostgreSQL sin una copia de seguridad. | [Cree una copia de seguridad y migre](../installation/upgrading#postgresql-direct-installation-or-server). |
| `The management database was upgraded by a newer ContextIndex version: …` | Se ha iniciado una versión anterior con una base de datos más reciente. | Inicie la versión más reciente o [vuelva a la versión anterior](../installation/upgrading#rollback). |
| `The database schema needs an upgrade (…), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.` | `AutomaticUpgrade=Never`. | `contextindex migrate`. |
| `The configured database contains tables but no ContextIndex migration history. …` | La cadena de conexión apunta a la base de datos de otra aplicación. | Utilice una base de datos vacía. |
| Un error de actualización que indica cuánto espacio falta | Una actualización de SQLite necesita una copia de seguridad verificada y no hay suficiente espacio libre en el disco. | Libere espacio en la unidad del directorio de datos (o de la carpeta de copias de seguridad) y vuelva a iniciar ContextIndex. |
| `ContextIndex:Oidc requires Authority and ClientId when enabled.` | El inicio de sesión único está activado, pero su configuración está incompleta. | Complete la configuración de `ContextIndex:Oidc` o desactívelo. |
| `ContextIndex:TrustedProxies: '…' is not an IP address.` / `ContextIndex:TrustedNetworks: '…' is not a CIDR network (e.g. 10.0.0.0/8).` | Una entrada de proxy no válida. | Corríjala. |
| `Couldn't find a valid ICU package installed on the system.` | Linux sin ICU. | Instale el paquete ICU de la distribución. |
| *Central mode is serving plain HTTP on a non-loopback address. Use HTTPS or a TLS-terminating reverse proxy (and set ContextIndex:AllowInsecureHttp=true only behind such a proxy).* (crítico, el inicio continúa) | El modo central escucha en una dirección de red a través de HTTP. | Coloque un proxy inverso TLS delante; el inicio de sesión no funciona a través de HTTP sin cifrar en el modo central. |
| Una advertencia que indica que el emisor de OAuth se obtendría del encabezado de host de la solicitud (modo central) | No se ha establecido ni `PublicBaseUrl` ni un valor explícito de `AllowedHosts`. En ese caso, el inicio de sesión remoto de MCP (OAuth) responde con *503*. | Establezca `ContextIndex:PublicBaseUrl` (o `AllowedHosts`) y reinicie ContextIndex. |

Los errores de permisos del directorio de datos (*Access to the path … is denied*) significan que la cuenta que ejecuta ContextIndex no puede escribir
en su directorio de datos: corrija el propietario y los permisos, o haga que `ContextIndex__DataDirectory` apunte a una carpeta que pertenezca a esa cuenta.

## Se ejecuta, pero la página no se abre {#it-runs-but-the-page-does-not-open}

| Síntoma | Causa | Solución |
|---|---|---|
| *No se puede acceder a este sitio web* desde otro equipo | El modo local solo escucha en `127.0.0.1`. | Utilice el propio equipo, un túnel SSH (`ssh -L 5184:127.0.0.1:5184 server`) o configure un servidor ([Modos de implementación](../administration/deployment-modes)). |
| *400 Bad Request* | El modo local solo acepta `localhost`, `127.0.0.1` y `[::1]` como nombres de host. | Utilice `http://127.0.0.1:5184` o establezca `AllowedHosts`. |
| Docker: no se puede acceder a la página | El puerto se publica en `127.0.0.1` del **host**; por diseño, no es accesible desde otro equipo. O bien el contenedor aún no está en buen estado. | `docker compose ps` (estado), `docker compose logs contextindex`. |
| La página se carga, pero no responde a las interacciones detrás de un proxy | El proxy no permite el paso de las conexiones WebSocket. | Configure el cambio de protocolo a WebSocket (encabezados `Upgrade` y `Connection`). Consulte [Linux](../installation/linux#a-team-server-central-mode-behind-a-reverse-proxy). |
| Todas las páginas muestran la configuración inicial | No existe ningún usuario en **este** directorio de datos y su base de datos. | Compruebe la primera línea del registro; consulte [Problemas de inicio de sesión → La configuración inicial](./sign-in-problems#the-first-run-setup). |

`/health` responde sin iniciar sesión y es la dirección adecuada para la supervisión y las comprobaciones de estado de los contenedores.

## Páginas relacionadas {#related-pages}

- [Actualización](../installation/upgrading)
- [Instalar en Windows](../installation/windows), [Linux](../installation/linux), [macOS](../installation/macos), [Docker](../installation/docker)
- [El directorio de datos](../administration/data-directory)
