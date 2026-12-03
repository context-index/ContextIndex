---
title: "Usuarios: setup-admin, setup-token, reset-password, reset-sign-in-methods, unlock"
description: "Cree el primer administrador sin navegador, emita un nuevo token de configuración, restablezca una contraseña olvidada o los métodos de inicio de sesión perdidos y quite un bloqueo de inicio de sesión desde la línea de comandos."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Estos comandos gestionan cuentas locales con acceso directo al directorio de datos: para instalaciones sin interfaz gráfica, configuraciones mediante scripts y
cuando un administrador pierde el acceso. Están destinados a **cuentas locales** (nombre de usuario y contraseña); los usuarios que inician sesión con
el SSO de la empresa se gestionan en el proveedor de identidad.

```text
contextindex setup-admin [user] [--display-name <name>] [--email <address>]
contextindex setup-token [--new]
contextindex reset-password <user>
contextindex reset-sign-in-methods <user>
contextindex unlock <user>
```

`reset-password`, `unlock` y `reset-sign-in-methods` existen también como comandos `users …` ([referencia de comandos](./reference.mdx#users)), que
además funcionan contra un servidor en ejecución.

Como todos los comandos, aceptan `--data <folder>` para indicar el directorio de datos ([Referencia de la CLI](./index.md)). Ejecútelos con la cuenta que
ejecuta el host web y con su directorio de datos: de lo contrario, modificarán otra instalación, que podría estar vacía.

## Contraseñas {#passwords}

`setup-admin` y `reset-password` obtienen la contraseña de la variable de entorno **`CONTEXTINDEX_ADMIN_PASSWORD`** cuando está
definida; de lo contrario, la solicitan en el terminal sin mostrar lo que se escribe (la tecla Retroceso funciona e Intro finaliza la entrada).

- Mensajes de solicitud: <span class="ci-msg">Administrator password (min. 12 characters):</span> y <span class="ci-msg">New password (min. 12
  characters):</span>. La contraseña se solicita **una sola vez**; no hay confirmación, así que escríbala con cuidado.
- Cuando la entrada está redirigida (un script, una tubería, `docker compose exec -T`), no se solicita la contraseña y el comando se detiene con
  <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span>
- Las reglas de contraseña son las mismas que en la aplicación web: al menos **12 caracteres** con al menos **4 caracteres diferentes**; no
  se exige ningún tipo de carácter. Puede utilizar una frase de contraseña larga.

:::warning[Evite que la contraseña quede en el historial y los registros]

Una variable de entorno definida en la línea de comandos queda en el historial del intérprete de comandos. En las sesiones interactivas, es preferible introducirla cuando se solicite; en los scripts,
lea el valor de un almacén de secretos y elimine la variable después.

:::

## setup-admin {#setup-admin}

Crea el **primer administrador** de una instalación que aún no tiene usuarios: la misma cuenta que se crea en el paso de cuenta de la
[configuración inicial](../getting-started/first-run-setup).

| Argumento / opción | Valor predeterminado | Efecto |
|---|---|---|
| `user` | `admin` | El nombre de usuario del administrador. |
| `--display-name <name>` | el nombre de usuario | El nombre que se muestra en la interfaz. |
| `--email <address>` | ninguna | Dirección de correo electrónico opcional. Si se proporciona, se guarda como confirmada. |

Si se completa correctamente: <span class="ci-msg">Administrator '&lt;user&gt;' created.</span> (y la línea de registro
<span class="ci-msg">First-run setup completed: administrator '&lt;user&gt;' created</span>), seguido de los **10
códigos de recuperación** del administrador, que se muestran solo esta vez:

```text
Administrator 'admin' created.

Recovery codes (shown only now - save them somewhere safe, e.g. a password manager or a printout):

   1. k7m2q-xr4td
   2. …
  10. …

If you forget your password, you can reset it only with one of these codes (each works once; sign-in page:
'Use a recovery code'), by another administrator, or on the server with 'contextindex reset-password'.
A reset link by e-mail exists only when e-mail (SMTP) is set up under Administration > Notifications.
```

Después, la aplicación web muestra la página de inicio de sesión en lugar de la página de configuración inicial; el token de configuración ya no es necesario. En los scripts, guarde los códigos
en su almacén de secretos en lugar de en un registro de compilación.

:::info[Qué más se habría solicitado en la configuración desde el navegador]

`setup-admin` solo crea la cuenta. Las demás opciones de la configuración inicial conservan sus valores predeterminados: la base de datos es la que la CLI
[utiliza siempre](./index.md#the-database) (fijada por configuración; si no, guardada en `database.json`; si no, SQLite en el directorio de datos), y el resto de los ajustes se
modifican más adelante en *Administración*. Para utilizar PostgreSQL desde el principio, defina `ContextIndex__Database__Provider` y
`ContextIndex__Database__ConnectionString` tanto para la CLI como para la aplicación web antes de ejecutar `setup-admin`.

:::

| Mensaje | Código de salida | Causa y solución |
|---|---|---|
| <span class="ci-msg">error: An administrator already exists.</span> | `2` | La instalación ya tiene usuarios. Inicie sesión o utilice `reset-password`. |
| <span class="ci-msg">error: Validation failed: password: Passwords must be at least 12 characters.</span> | `2` | La contraseña es demasiado corta. Las demás reglas de contraseña se indican del mismo modo, por ejemplo, <span class="ci-msg">Passwords must use at least 4 different characters.</span> |
| <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span> | `2` | No hay un terminal en el que solicitar la contraseña. |

Docker, sin terminal:

```bash
docker compose exec -T -e CONTEXTINDEX_ADMIN_PASSWORD='<password>' contextindex contextindex setup-admin admin
```

Con terminal (solicita la contraseña):

```bash
docker compose exec contextindex contextindex setup-admin admin --display-name "Ada Admin" --email ada@example.org
```

## setup-token {#setup-token}

Muestra o renueva el **token de configuración** de un solo uso de una instalación nueva ([Configuración inicial](../getting-started/first-run-setup#the-setup-token)).
Resulta útil cuando el token del registro ha caducado o no se puede acceder al registro.

| Comando | Efecto |
|---|---|
| `contextindex setup-token` | Indica si hay un token válido: <span class="ci-msg">A setup token is valid until ….</span>, <span class="ci-msg">The last setup token has expired.</span> o <span class="ci-msg">No setup token has been issued yet.</span>, y dónde lo muestra el servidor. Solo se almacena el hash, por lo que el token en sí no se puede volver a mostrar. |
| `contextindex setup-token --new` | Emite un nuevo token y lo muestra en el mismo recuadro que utiliza el servidor (con la dirección de configuración inicial cuando se ha definido `ContextIndex:PublicBaseUrl`). El token anterior deja de funcionar. Se registra en la auditoría como `setup.token-issued` (nunca su valor). |

```bash
sudo -u contextindex contextindex setup-token --new --data /var/lib/contextindex   # Linux service
docker compose exec contextindex contextindex setup-token --new                    # Docker
```

| Mensaje | Código de salida | Causa |
|---|---|---|
| <span class="ci-msg">error: Setup is complete: an administrator exists, so no setup token is needed or accepted.</span> | `2` | La configuración inicial ya se ha completado; inicie sesión. |

## reset-password {#reset-password}

Establece una nueva contraseña para un usuario local, **quita el bloqueo** y restablece el contador de intentos fallidos de inicio de sesión. Se
cierran las sesiones existentes del usuario (cambia el sello de seguridad) y el restablecimiento se anota en el registro de auditoría (`user.password-reset`, actor `cli`).

Salida: <span class="ci-msg">Password reset; the account is unlocked and existing sessions are signed out.</span> Para una cuenta local,
también <span class="ci-msg">At the next sign-in the user saves a new set of recovery codes (the old ones no longer work).</span> Los segundos
factores y las claves de acceso se conservan; consulte [reset-sign-in-methods](#reset-sign-in-methods).

| Mensaje | Código de salida | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-password &lt;user&gt;</span> | `2` | Falta el nombre de usuario. |
| <span class="ci-msg">error: User not found.</span> | `2` | No hay ningún usuario con este nombre de usuario (el nombre de usuario, no el nombre para mostrar ni el correo electrónico). |
| <span class="ci-msg">error: Passwords must be at least 12 characters.</span> | `2` | La nueva contraseña incumple una regla de contraseña (se enumeran varias reglas en una sola línea). |

```bash
contextindex reset-password admin
```

PowerShell 7, con la contraseña obtenida mediante una solicitud del intérprete de comandos que oculta lo que se escribe (por ejemplo, en una sesión remota sin consola para la
CLI):

```powershell
$env:CONTEXTINDEX_ADMIN_PASSWORD = Read-Host -Prompt "New password" -MaskInput
contextindex reset-password admin
Remove-Item Env:CONTEXTINDEX_ADMIN_PASSWORD
```

## reset-sign-in-methods {#reset-sign-in-methods}

El último recurso cuando un usuario ha perdido todos sus segundos factores (teléfono, llave de seguridad) **y** los códigos de recuperación, y ningún administrador puede hacerlo desde
la interfaz ([Restablecer los métodos de inicio de sesión](../administration/users-and-access#reset-sign-in-methods)). Quita todas las claves de acceso y los segundos
factores de una cuenta local, cierra sus sesiones y elimina los dispositivos recordados; en el próximo inicio de sesión, el usuario guardará nuevos códigos de recuperación y volverá a configurar un
segundo factor si es obligatorio. La contraseña no cambia. Se registra en la auditoría como `user.sign-in-methods-reset`.

Salida: <span class="ci-msg">The second factors and passkeys of '&lt;user&gt;' were removed; existing sessions are signed out.</span>
<span class="ci-msg">At the next sign-in the user saves a new set of recovery codes and sets up a second factor again if one is
required.</span>

| Mensaje | Código de salida | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-sign-in-methods &lt;user&gt;</span> | `2` | Falta el nombre de usuario. |
| <span class="ci-msg">error: User not found.</span> | `2` | Nombre de usuario incorrecto. |
| <span class="ci-msg">error: The account signs in with an identity provider; its sign-in methods are managed there.</span> | `2` | Es una cuenta de inicio de sesión único. |

## unlock {#unlock}

Quita un **bloqueo de inicio de sesión** sin cambiar la contraseña. Tras 5 intentos fallidos de inicio de sesión, una cuenta queda bloqueada durante 15 minutos; `unlock`
quita el bloqueo de inmediato y restablece el contador. Se anota en el registro de auditoría como `user.unlocked`. En la interfaz web, los administradores hacen lo
mismo con el botón [Desbloquear](../administration/users-and-access.mdx#unlock-an-account) de una cuenta bloqueada.

Salida: <span class="ci-msg">User '&lt;user&gt;' unlocked.</span> El comando también se completa correctamente si la cuenta no estaba bloqueada.

| Mensaje | Código de salida | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex unlock &lt;user&gt;</span> | `2` | Falta el nombre de usuario. |
| <span class="ci-msg">error: User not found.</span> | `2` | Nombre de usuario incorrecto. |

`unlock` no habilita una cuenta **deshabilitada**; un administrador debe habilitarla en *Administración → Usuarios y acceso*.

## Quién puede ejecutar estos comandos {#who-may-run-these-commands}

Cualquier persona que pueda ejecutar la CLI con acceso al directorio de datos y a la base de datos. Es una decisión de diseño: los comandos son la vía de recuperación
cuando ningún administrador puede iniciar sesión. Proteja el directorio de datos (y las credenciales de PostgreSQL) en consecuencia; consulte
[Seguridad y auditoría](../administration/security-and-audit.mdx).

## Páginas relacionadas {#related-pages}

- [Configuración inicial](../getting-started/first-run-setup).
- [Recuperación de contraseña](../administration/password-recovery.mdx): todas las formas de recuperar el acceso a una cuenta.
- [Usuarios y acceso](../administration/users-and-access.mdx).
- [Problemas de inicio de sesión](../troubleshooting/sign-in-problems.mdx).
- [Referencia de la CLI](./index.md): directorio de datos, base de datos y códigos de salida.
