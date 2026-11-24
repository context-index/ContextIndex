---
title: "contextindex plugins"
description: "Enumere, instale, actualice y desinstale paquetes de plugins desde la línea de comandos, con la misma validación, política de firmas y registro de auditoría que Administración → Plugins."
---

`contextindex plugins` realiza las operaciones con paquetes de *Administración → Plugins* para los operadores con acceso al servidor: la
misma validación, la misma política de firmas y el mismo registro de auditoría. Resulta útil cuando los paquetes se despliegan mediante scripts o cuando
no se desea subirlos a través del navegador.

```text
contextindex plugins [list]
contextindex plugins install <package.cipkg> [--allow-unverified]
contextindex plugins uninstall <plugin-id>
```

Cualquier otro subcomando, o la ausencia de un argumento, muestra <span class="ci-msg">error: Uso: contextindex plugins list | install
&lt;package.cipkg&gt; [--allow-unverified] | uninstall &lt;plugin-id&gt;</span> (código de salida `2`).

:::danger[Los plugins se ejecutan con los permisos de ContextIndex]

Un plugin es código .NET que se ejecuta dentro de ContextIndex con su acceso al directorio de datos, la base de datos y los orígenes. Instale
únicamente paquetes de editores en los que confíe. La instalación nunca ejecuta un plugin: solo se ejecuta después de que un administrador lo haya **aprobado** en
*Administración → Plugins*.

:::

## plugins list {#plugins-list}

```text
Plugin loading: disabled (ContextIndex__Plugins__Enabled=true); directory: /srv/contextindex/plugins
Installation id: fc535d39-c8b6-4e56-88a7-157cc5ab74f3
acme.proto  1.2.0  not-approved  publisher: trusted Acme Corp  acme.proto/Acme.Proto.dll
```

- Línea 1: indica si la carga de plugins está habilitada. Si no lo está, la línea muestra la variable que la habilita. A continuación, aparece el directorio de plugins.
- `Installation id`: el identificador de esta instalación, al que están vinculados los plugins con licencia.
- Una línea por paquete de plugin: identificador del plugin, versión, **Estado**, verificación del editor y ruta dentro del directorio de plugins.
- Sin paquetes: <span class="ci-msg">No hay plugins instalados.</span>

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
| `--allow-unverified` | Acepta un paquete sin firmar o firmado con una clave que no es de confianza para esta instalación, salvo que el servidor exija firmas de confianza (`ContextIndex:Plugins:Signing:RequireTrustedSignature`). |

El paquete se comprueba exactamente igual que al subirlo en la aplicación web: límite de tamaño, manifiesto, el SHA-256 de cada archivo cotejado con el manifiesto,
un único ensamblado de plugin en la raíz del paquete con un identificador constante que coincida con el manifiesto, compatibilidad con esta versión de ContextIndex y la
firma del editor. A continuación, los archivos se mueven a `<plugins>/<plugin-id>/`. Si la aplicación web está en ejecución, muestra el paquete de inmediato, sin
reiniciar.

Salida si la operación se completa correctamente:

```text
installed: acme.proto 1.2.0
Publisher: trusted 'Acme Corp', key 1a2b …
SHA-256: 3f…
Acme Proto 1.2.0 was installed. Review and approve it to activate it.
Approve it under Administration → Plugins; it runs only after the approval.
```

La primera palabra indica el resultado: `installed`, `updated` (con `(was <version>)`) o `unchanged`
(<span class="ci-msg">Este mismo paquete ya está instalado.</span>). Al actualizar un plugin activo, el mensaje es
<span class="ci-msg">Se ha instalado la versión &lt;new&gt;. La versión &lt;old&gt; permanece activa hasta que apruebe la actualización; al aprobarla, se cambia de versión
sin reiniciar.</span> Las advertencias aparecen a continuación en stderr, por ejemplo <span class="ci-msg">advertencia: Hay otra copia de este plugin en el
directorio de plugins (&lt;path&gt;); quítela para que solo se pueda aprobar una versión.</span>

### Errores de instalación {#install-errors}

Todos tienen el código de salida `2`; el rechazo de un paquete queda registrado en el registro de auditoría.

| Mensaje | Causa y solución |
|---|---|
| <span class="ci-msg">error: «&lt;path&gt;» no existe.</span> | Ruta de archivo incorrecta. |
| <span class="ci-msg">error: La carga de plugins está deshabilitada (ContextIndex:Plugins:Enabled = false). Habilítela primero en la configuración del despliegue.</span> | Establezca `ContextIndex__Plugins__Enabled=true` para la CLI **y** la aplicación web. |
| <span class="ci-msg">error: Error de validación: paquete: El paquete no está firmado. Confíe en la clave del editor o permita primero los paquetes sin verificar en Administración → Plugins.</span> | Paquete sin firmar. Confíe en el editor, permita los paquetes sin verificar o use `--allow-unverified`. |
| <span class="ci-msg">… El paquete está firmado con una clave de editor que no es de confianza: &lt;fingerprint&gt;. …</span> | Igual que en el caso anterior, para una firma con una clave desconocida. |
| <span class="ci-msg">… Solo se pueden instalar paquetes firmados por un editor de confianza (ContextIndex:Plugins:Signing:RequireTrustedSignature). …</span> | El servidor solo acepta firmas de confianza; `--allow-unverified` no resuelve este caso. |
| <span class="ci-msg">… La firma del paquete no es válida: el paquete se modificó después de firmarse o la firma está dañada: …</span> | El paquete se ha modificado o está dañado. Obtenga otra copia del editor. |
| <span class="ci-msg">… El plugin no es compatible con esta versión de ContextIndex: …</span> | El plugin necesita otra versión de la API de plugins o de ContextIndex. |
| <span class="ci-msg">… El paquete está vacío.</span> / <span class="ci-msg">El paquete supera los &lt;n&gt; MB (ContextIndex:Plugins:MaxPackageSizeMegabytes).</span> | Archivo dañado o demasiado grande. |
| <span class="ci-msg">… El manifiesto incluye «&lt;file&gt;», que no está en el paquete.</span>, <span class="ci-msg">«&lt;file&gt;» no coincide con el SHA-256 del manifiesto.</span>, <span class="ci-msg">«&lt;file&gt;» está en el paquete, pero no figura en la lista de archivos del manifiesto.</span> | El paquete no coincide con su manifiesto. |
| <span class="ci-msg">… El paquete no contiene ningún ensamblado con una implementación pública de IContextIndexPlugin.</span> y las demás comprobaciones de ensamblados | No es un paquete de plugin válido; póngase en contacto con el editor. |
| <span class="ci-msg">… La carpeta correspondiente a este identificador de plugin ya existe en el directorio de plugins y no contiene este plugin. Quítela primero.</span> | Una carpeta ajena con el identificador del plugin impide la instalación. |

## plugins uninstall {#plugins-uninstall}

Revoca las aprobaciones del plugin, lo desactiva y mueve su carpeta fuera del directorio de plugins. Su licencia y sus datos protegidos se
conservan, por lo que la reinstalación restaura un plugin con licencia.

| Salida | Significado |
|---|---|
| <span class="ci-msg">El plugin se ha quitado y desactivado sin reiniciar. Su licencia y sus datos protegidos se conservan.</span> | Listo. |
| <span class="ci-msg">El plugin se ha quitado. Aporta conectores de origen o proveedores de embeddings y permanece activo hasta que se reinicie ContextIndex.</span> | Reinicie la aplicación web para descargarlo de la memoria. |

| Error (código de salida `2`) | Causa |
|---|---|
| <span class="ci-msg">error: Ningún plugin instalado tiene este identificador.</span> | Identificador incorrecto; `plugins list` muestra los identificadores. |
| <span class="ci-msg">error: Este plugin se encuentra directamente en el directorio de plugins (no en su propia carpeta); quite sus archivos manualmente.</span> | Plugin copiado manualmente en la raíz del directorio. |
| <span class="ci-msg">error: La carpeta «&lt;folder&gt;» también contiene otros plugins (&lt;path&gt;); quite los archivos manualmente.</span> | Varios plugins comparten una carpeta. |

## Ejemplos {#examples}

```bash
export ContextIndex__Plugins__Enabled=true
contextindex plugins install ./acme-proto-1.2.0.cipkg
contextindex plugins list
contextindex plugins uninstall acme.proto
```

PowerShell:

```powershell
$env:ContextIndex__Plugins__Enabled = "true"
contextindex plugins install .\acme-proto-1.2.0.cipkg
```

## Páginas relacionadas {#related-pages}

- [Plugins](../administration/plugins.mdx): aprobación, editores de confianza y licencias en la aplicación web.
- [SDK de plugins](../developer-guide/plugin-sdk.md): creación y firma de paquetes (desarrolladores de plugins autorizados).
- [Referencia de la CLI](./index.md).
