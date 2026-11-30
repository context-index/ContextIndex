---
title: "contextindex plugins"
description: "Enumere, instale, actualice y desinstale paquetes de plugins desde la línea de comandos, con la misma validación, política de firmas y registro de auditoría que Administración → Plugins."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex plugins` realiza las operaciones con paquetes de *Administración → Plugins* para los operadores con acceso al servidor: la
misma validación, la misma política de firmas y el mismo registro de auditoría. Resulta útil cuando los paquetes se despliegan mediante scripts o cuando
no se desea subirlos a través del navegador.

```text
contextindex plugins [list]
contextindex plugins install <package.cipkg>
contextindex plugins uninstall <plugin-id>
```

Cualquier otro subcomando, o la ausencia de un argumento, muestra <span class="ci-msg">error: Usage: contextindex plugins list | install
&lt;package.cipkg&gt; | uninstall &lt;plugin-id&gt;</span> (código de salida `2`).

:::danger[Los plugins se ejecutan con los permisos de ContextIndex]

ContextIndex solo acepta complementos firmados por ContextIndex. Un administrador revisa los permisos solicitados y aprueba la instalación o la actualización antes de que se ejecute el complemento. Los complementos sin firma solo se permiten en el entorno `Development`.

:::

## plugins list {#plugins-list}

```text
Plugin loading: enabled; directory: /srv/contextindex/plugins
Installation id: fc535d39-c8b6-4e56-88a7-157cc5ab74f3
acme.proto  1.2.0  not-approved  publisher: trusted ContextIndex  acme.proto/Acme.Proto.dll
```

- Línea 1: indica si la carga de plugins está habilitada. Si no lo está, la línea muestra la variable que la habilita. A continuación, aparece el directorio de plugins.
- `Installation id`: el identificador de esta instalación, al que están vinculados los plugins con licencia.
- Una línea por paquete de plugin: identificador del plugin, versión, **estado**, verificación del editor y ruta dentro del directorio de plugins.
- Sin paquetes: <span class="ci-msg">No plugins installed.</span>

| Estado | Significado |
|---|---|
| `blocked-by-configuration` | La carga de plugins está desactivada (`ContextIndex:Plugins:Enabled = false`). |
| `not-approved` | Instalado, a la espera de la aprobación de un administrador. |
| `changed` | Un archivo difiere del aprobado: revíselo y vuelva a aprobarlo. |
| `approved` | Aprobado, pero aún no cargado. |
| `active` | Cargado y en ejecución. |
| `failed` | Se ha producido un error durante la carga o el registro; la aplicación web muestra el motivo. |
| `requires-restart` | La activación o desactivación surte efecto tras un reinicio. |
| `update-available` | Hay una nueva versión instalada; la versión activa sigue ejecutándose hasta que se apruebe la nueva. |

| Editor | Significado |
|---|---|
| `trusted <publisher>` | Firmado con una clave de editor de confianza. |
| `untrusted` | Firmado, pero con una clave en la que esta instalación no confía. |
| `unsigned` | Sin firma. |
| `invalid` | La firma no coincide con el paquete. |
| `no manifest` | No es un paquete con manifiesto (por ejemplo, un ensamblado suelto). |

## plugins install {#plugins-install}

Instala un paquete `.cipkg` o **actualiza** un plugin instalado a la versión del paquete.

| Argumento / opción | Efecto |
|---|---|
| `<package.cipkg>` | Ruta del archivo del paquete (las rutas relativas se resuelven respecto a la carpeta actual). |

El paquete se comprueba exactamente igual que al subirlo en la aplicación web: límite de tamaño, manifiesto, el SHA-256 de cada archivo cotejado con el manifiesto,
un único ensamblado de plugin en la raíz del paquete con un identificador constante que coincida con el manifiesto, compatibilidad con esta versión de ContextIndex y la
firma del editor. A continuación, los archivos se mueven a `<plugins>/<plugin-id>/`. Si la aplicación web está en ejecución, muestra el paquete de inmediato, sin
reiniciar.

Salida si la operación se completa correctamente:

```text
installed: acme.proto 1.2.0
Publisher: trusted 'ContextIndex', key 1a2b …
SHA-256: 3f…
Acme Proto 1.2.0 was installed. Review and approve it to activate it.
Approve it under Administration → Plugins; it runs only after the approval.
```

La primera palabra indica el resultado: `installed`, `updated` (con `(was <version>)`) o `unchanged`
(<span class="ci-msg">This exact package is already installed.</span>). Al actualizar un plugin activo, el mensaje es
<span class="ci-msg">Version &lt;new&gt; was installed. Version &lt;old&gt; stays active until you approve the update; approving switches without a
restart.</span> Las advertencias aparecen a continuación en stderr, por ejemplo <span class="ci-msg">warning: Another copy of this plugin is in the
plugins directory (&lt;path&gt;); remove it so that only one version can be approved.</span>

### Errores de instalación {#install-errors}

Todos tienen el código de salida `2`; el rechazo de un paquete queda registrado en el registro de auditoría.

| Mensaje | Causa y solución |
|---|---|
| <span class="ci-msg">error: '&lt;path&gt;' does not exist.</span> | Ruta de archivo incorrecta. |
| <span class="ci-msg">… The package signature is invalid - the package was modified after it was signed or the signature is damaged: …</span> | El paquete se ha modificado o está dañado. Obtenga otra copia del editor. |
| <span class="ci-msg">… The plugin is not compatible with this ContextIndex: …</span> | El plugin necesita otra versión de la API de plugins o de ContextIndex. |
| <span class="ci-msg">… The package is empty.</span> / <span class="ci-msg">The package is larger than &lt;n&gt; MB (ContextIndex:Plugins:MaxPackageSizeMegabytes).</span> | Archivo dañado o demasiado grande. |
| <span class="ci-msg">… The manifest lists '&lt;file&gt;', which is not in the package.</span>, <span class="ci-msg">'&lt;file&gt;' does not match the SHA-256 in the manifest.</span>, <span class="ci-msg">'&lt;file&gt;' is in the package but not listed in the manifest's files.</span> | El paquete no coincide con su manifiesto. |
| <span class="ci-msg">… The package contains no assembly with a public IContextIndexPlugin implementation.</span> y las demás comprobaciones de ensamblados | No es un paquete de plugin válido; póngase en contacto con el editor. |
| <span class="ci-msg">… The folder for this plugin id already exists in the plugins directory and does not contain this plugin. Remove it first.</span> | Una carpeta ajena con el identificador del plugin impide la instalación. |

## plugins uninstall {#plugins-uninstall}

Revoca las aprobaciones del plugin, lo desactiva y mueve su carpeta fuera del directorio de plugins. Su licencia y sus datos protegidos se
conservan, por lo que la reinstalación restaura un plugin con licencia.

| Salida | Significado |
|---|---|
| <span class="ci-msg">The plugin was removed and deactivated without a restart. Its license and protected data are kept.</span> | Listo. |
| <span class="ci-msg">The plugin was removed. It contributes source connectors or embedding providers and stays active until ContextIndex is restarted.</span> | Reinicie la aplicación web para descargarlo de la memoria. |

| Error (código de salida `2`) | Causa |
|---|---|
| <span class="ci-msg">error: No installed plugin has this id.</span> | Identificador incorrecto; `plugins list` muestra los identificadores. |
| <span class="ci-msg">error: This plugin lies directly in the plugins directory (not in its own folder); remove its files manually.</span> | Plugin copiado manualmente en la raíz del directorio. |
| <span class="ci-msg">error: The folder '&lt;folder&gt;' also contains other plugins (&lt;path&gt;); remove the files manually.</span> | Varios plugins comparten una carpeta. |

## Permisos y credenciales {#permissions-and-credentials}

Los permisos que declara un plugin (API de plugins 1.6: hosts de red, puntos de conexión de red, credenciales, capacidades sensibles), con las mismas
comprobaciones y el mismo registro de auditoría que *Administración → Plugins* ([Permisos](../administration/plugins.mdx#permissions)). Se ejecutan
localmente sobre el directorio de datos o, con `--server`, contra un servidor en ejecución.

```text
contextindex plugins permissions [plugin-id] [--json]
contextindex plugins permission-grant <plugin-id> <permission-id[,permission-id…]|all> [--address <url>|network:@<name>=<url>,…]
contextindex plugins permission-deny <plugin-id> <permission-id[,permission-id…]|all> [--yes]
contextindex plugins credential-set <plugin-id> <name>
contextindex plugins credential-remove <plugin-id> <name> [--yes]
contextindex plugins approve <plugin-id> --grant <ids|all> [--deny <ids>] [--address <url>]
```

| Comando | Qué hace |
|---|---|
| `permissions` | Un bloque por plugin: su resumen (`none`, `granted`, `limited`, `pending`, `denied`) y, a continuación, una línea por permiso con su estado, su id (`network:<host>`, `network:@<endpoint>`, `credential:<name>`, `capability:<name>`), los esquemas y puertos o la dirección del punto de conexión, si hay un valor guardado para una credencial (nunca el valor) y la finalidad. |
| `permission-grant` | Concede permisos; un punto de conexión de red necesita su dirección (`--address http://search.internal:8080`; vuelva a ejecutarlo con otra dirección para trasladarlo). Un plugin cuyos permisos obligatorios están ahora todos concedidos se activa si está aprobado. |
| `permission-deny` | Deniega permisos (pide confirmación antes); un permiso obligatorio denegado mantiene el plugin deshabilitado. |
| `credential-set` | Introduce o sustituye una credencial: el valor procede de una solicitud interactiva (sin eco) o de `CONTEXTINDEX_SECRET`, se cifra en el servidor y nunca se imprime. |
| `credential-remove` | Elimina una credencial guardada (pide confirmación antes). |
| `approve --grant/--deny/--address` | Decide los permisos junto con la aprobación; cada permiso pendiente necesita una decisión. |

Los errores se muestran como `error: …` con un código de salida distinto de cero, por ejemplo `error: Grant or deny every permission the plugin asks for: …`
o `error: Enter the address of network:@search (Search service) to grant it.` Consulte [Complementos](../administration/plugins).

## Licencias y puestos {#licenses-and-seats}

Las acciones de licencia de *Administración → Plugins* ([Licencias](../administration/plugins.mdx#licenses)), con las mismas comprobaciones y
el mismo registro de auditoría (el actor es `cli:<usuario del sistema operativo>`). Se ejecutan localmente sobre el directorio de datos o, con
`--server`, contra un servidor en ejecución ([referencia de la CLI](./reference.mdx#plugins)). Los puestos se activan en línea: el equipo que
activa necesita una conexión a Internet (en modo remoto, el servidor).

```text
contextindex plugins licenses
contextindex plugins license <plugin-id> [--json]
contextindex plugins license-set <plugin-id> <license.cilic>
contextindex plugins license-remove <plugin-id>
contextindex plugins license-settings [--warning-days n] [--email-rule any-administrator|specific-user] [--user <user-id>]
contextindex plugins seat-activate-online <plugin-id> --email <e-mail> [--seat n]
contextindex plugins seat-transfer <plugin-id> --email <e-mail>
contextindex plugins seat-deactivate <plugin-id> --out <file.ciseatrcpt> [--certificate <id>] [--reason <text>] [--online | --no-online] [--yes]
contextindex plugins seat-receipt <plugin-id> <receipt-id> --out <file.ciseatrcpt>
# Offline activation only (ContextIndex:Plugins:Licensing:AllowOfflineActivation and a license issued for offline use):
contextindex plugins seat-claim <plugin-id> <seat>
contextindex plugins seat-request <plugin-id> --email <e-mail> --out <file.ciseatreq> [--seat n] [--replaces <receipt.ciseatrcpt>]
contextindex plugins seat-import <plugin-id> <seat.ciseat>
```

| Comando | Qué hace |
|---|---|
| `licenses` | Una línea por licencia instalada: plugin, estado (`valid`, `expiring-soon`, `grace`, `expired`, `seat-not-activated`, `email-mismatch`, `hardware-changed`, …), identificador de licencia, licenciatario, vencimiento con los días restantes, puestos y el puesto de esta instalación. |
| `license` | Una licencia: estado y motivo, vigencia, correo del cliente y si coincide con una cuenta (`MISMATCH: …` con el motivo), plugins, linaje, cómo se activan los puestos, puestos, este puesto, la vinculación al hardware (`HARDWARE CHANGED` cuando el puesto está vinculado a otro hardware), certificados y recibos. `--json` imprime el mismo documento que la API HTTP. |
| `license-set` | Instala, sustituye o **renueva** una licencia; una renovación se aplica sin reinstalar el plugin. |
| `license-settings` | Muestra o cambia el aviso de vencimiento (días) y la regla de coincidencia de correos electrónicos; muestra si la activación sin conexión está permitida en este servidor (una configuración del servidor que no se cambia aquí). |
| `seat-activate-online` | Activa un puesto a través del servicio de licencias que indica la licencia (un puesto reservado, con `--seat`): la solicitud solo contiene hashes de los componentes de hardware de esta máquina; el certificado de puesto se comprueba y se importa. Sin conexión: `error: No connection to the license service …` tras los reintentos. |
| `seat-transfer` | Traslada a esta máquina, en línea, el puesto de esta instalación que está vinculado a otro hardware (`hardware-changed`); el editor limita las transferencias por periodo. |
| `seat-deactivate` | Libera el puesto de esta máquina (pide confirmación antes; `--yes` para scripts), escribe el recibo firmado y lo notifica al servicio de licencias cuando la licencia indica uno (`--no-online`: no lo notifica). |
| `seat-receipt` | Vuelve a escribir un recibo creado anteriormente. |
| `seat-claim`, `seat-request`, `seat-import` | Solo activación sin conexión, por acuerdo con el editor: activan localmente un puesto reservado, escriben una solicitud de activación firmada con la clave de la instalación (`--replaces` adjunta el recibo de un puesto liberado) e importan el certificado de puesto. En caso contrario se rechazan: `error: Offline activation is switched off on this server: …`. |

Los errores (ninguna licencia, un correo sin cuenta, un certificado para otra instalación, un rechazo del servicio de licencias con su código) se
muestran como `error: …` con un código de salida distinto de cero.

## Ejemplos {#examples}

```bash
contextindex plugins install ./acme-proto-1.2.0.cipkg
contextindex plugins list
contextindex plugins uninstall acme.proto
```

PowerShell:

```powershell
contextindex plugins install .\acme-proto-1.2.0.cipkg
```

## Páginas relacionadas {#related-pages}

- [Plugins](../administration/plugins.mdx)
- [Referencia de la CLI](./index.md).