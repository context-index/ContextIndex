---
title: El directorio de datos
description: Dónde guarda ContextIndex sus bases de datos, modelos, claves, plugins y registros, qué es cada archivo y carpeta, cómo mover el directorio, sus permisos y de qué hacer una copia de seguridad.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

El **directorio de datos** contiene todo lo que ContextIndex almacena en disco: la base de datos de gestión (con SQLite), las bases de datos de los proyectos,
los modelos descargados, el anillo de claves que cifra los secretos almacenados, los plugins, las réplicas de Git y las copias de seguridad. La carpeta del programa solo contiene el
programa; puedes sustituirla al actualizar sin afectar a tus datos.

Los administradores pueden ver la ruta en [Diagnóstico](./diagnostics) y en [Base de datos](./database).

## Dónde se encuentra {#where-it-is}

ContextIndex utiliza la primera de estas opciones que esté definida:

1. la clave de configuración `ContextIndex:DataDirectory` (variable de entorno `ContextIndex__DataDirectory`; la CLI también acepta
   `--data <folder>`);
2. la variable de entorno `CONTEXTINDEX_DATA`;
3. la ubicación predeterminada del sistema operativo:

| Sistema | Predeterminado |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` (por ejemplo, `C:\Users\<you>\AppData\Local\ContextIndex`) |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, o `~/.local/share/contextindex` cuando `XDG_DATA_HOME` no está definida |
| Imagen de Docker | `/data` (`ContextIndex__DataDirectory=/data`, un volumen) |

Las variables de entorno de una ruta configurada se expanden (`%ProgramData%\ContextIndex`). La carpeta se crea si no existe.

:::warning[Un servicio tiene su propio directorio de datos]

La ubicación predeterminada es una carpeta de la **cuenta** que ejecuta el proceso. Un servicio de Windows (*LocalService*) o un servicio de systemd (el usuario
`contextindex`) se ejecuta con una cuenta distinta de la tuya, por lo que, sin configuración, iniciaría una instalación nueva y vacía en la
carpeta de esa cuenta. Por ello, `contextindex service install` y los ejemplos establecen el directorio de datos de forma explícita:
`%ProgramData%\ContextIndex` en Windows, `/var/lib/contextindex` en Linux. Un servicio sin un directorio de datos configurado registra una advertencia
en cada inicio. Para ejecutar como servicio la instalación que creaste de forma interactiva, consulta
[Ejecución como servicio](./running-as-a-service.md#data-directory-of-a-service).

:::

:::warning[Un único directorio de datos para el servidor web, la CLI y el servidor MCP]

La herramienta de línea de comandos y un servidor MCP iniciado por un cliente de IA (`contextindex mcp`) solo leen las variables de entorno, no
`appsettings.json`. Cuando muevas el directorio de datos, defina `ContextIndex__DataDirectory` o `CONTEXTINDEX_DATA` como variable de
entorno para la cuenta de usuario o de servicio, de modo que todos utilicen los mismos datos. Una CLI con otro directorio de datos vería una
instalación vacía.

:::

## Qué contiene {#what-is-in-it}

| Archivo o carpeta | Contenido |
|---|---|
| `contextindex.db` (con `-wal` y `-shm`) | La base de datos de gestión SQLite: usuarios, proyectos, configuración, ejecuciones de indexación, registro de auditoría, datos de supervisión y conversaciones de chat. No se utiliza cuando la base de datos de gestión es PostgreSQL. |
| `contextindex.db.schema.lock` | Se mantiene bloqueado mientras un proceso comprueba o actualiza el esquema, para que dos procesos nunca lo actualicen a la vez. |
| `database.json` | La base de datos elegida en la configuración inicial o en [Base de datos](./database) (la conexión PostgreSQL cifrada con el anillo de claves). La configuración (`ContextIndex:Database:*`) tiene prioridad sobre este archivo. |
| `setup-connector.json` | Solo entre la configuración inicial y el reinicio: la conexión PostgreSQL para las bases de datos de los proyectos, cifrada y pendiente de guardarse. |
| `projects/` | Una base de datos SQLite por proyecto (`ContextIndex:Storage:SqliteDirectory` cambia su ubicación). Los proyectos que utilizan PostgreSQL tienen su base de datos en el servidor. |
| `models/` | Los modelos de embeddings, con una carpeta por modelo (`model.onnx`, `tokenizer.json`, …). |
| `chat-models/` | Los modelos de chat locales (archivos GGUF), los resultados de la prueba automática de la GPU (`.gpu-selftest.json`) y los kernels de CUDA compilados una sola vez con el paquete de aceleración NVIDIA (`.cuda-cache/`); `ContextIndex:Chat:ModelsDirectory` cambia su ubicación. |
| `chat-attachments/` | Imágenes y archivos adjuntos a preguntas del chat, una carpeta por conversación, que se elimina con la conversación; `ContextIndex:Chat:AttachmentsDirectory` cambia su ubicación. |
| `keys/` | El anillo de claves de Data Protection y las claves de firma y cifrado de OAuth generadas. **Secreto.** |
| `certificates/` | Certificados raíz a los que las conexiones de base de datos pueden hacer referencia por nombre de archivo ([Conexiones de base de datos](./database-connections), TLS). |
| `plugins/` | Los plugins instalados (`ContextIndex:Plugins:Directory` cambia su ubicación); `plugin-native/` contiene sus bibliotecas nativas. |
| `plugin-data/` | Valores protegidos de plugins (por ejemplo, el reloj de licencias), una carpeta por plugin. |
| `git-mirrors/` | Clones de repositorios Git remotos que los proyectos leen. |
| `locks/` | Un archivo de bloqueo por proyecto mientras se indexa, para que dos procesos nunca indexen el mismo proyecto al mismo tiempo. El sistema operativo libera el bloqueo cuando finaliza un proceso. |
| `backups/` | Copias de seguridad verificadas (`contextindex backup`, y antes de cada actualización del esquema de SQLite). **Contienen el anillo de claves.** `ContextIndex:Database:Migrations:BackupDirectory` cambia su ubicación. |
| `updates/` | Descargas verificadas de la comprobación de actualizaciones (`ContextIndex:Updates:DownloadDirectory`). |
| `logs/` | El [almacén de registros](./logs#the-log-store-on-disk): el registro de la aplicación como `contextindex-yyyyMMdd-NNN.jsonl` (los archivos antiguos se comprimen en `.jsonl.gz`) y el registro de seguridad en `logs/security/`. Se conservan indefinidamente salvo que se establezcan límites; puedes elegir otra carpeta o un recurso compartido en [Observabilidad](./observability#local-log-store). |
| `setup-token.json` | Solo hasta que exista el primer administrador: el hash y la validez del token de configuración de un solo uso de la [configuración inicial](../getting-started/first-run-setup) (nunca el propio token; solo el propietario puede leerlo). Se elimina al finalizar la configuración. |
| `contextindex.running` | Existe mientras el servidor web está en ejecución. Si sigue presente en el siguiente inicio, significa que la ejecución anterior no terminó correctamente (fallo, corte de suministro eléctrico, proceso terminado de forma forzada), y se notifica a los administradores. |

## El anillo de claves {#the-key-ring}

Los secretos almacenados (las contraseñas de PostgreSQL de `database.json` y de Conexiones de base de datos, los secretos de los canales de notificación, los secretos de los
plugins y las claves de OAuth) se cifran con ASP.NET Core Data Protection. Sus claves se encuentran en `keys/`:

- **Windows**: las propias claves se cifran con DPAPI para la cuenta que ejecuta ContextIndex. Solo esa cuenta de Windows puede
  leerlas, por lo que debes ejecutar la CLI (`contextindex backup`, `migrate`, `index`) con la misma cuenta que el servicio.
- **Linux y macOS**: sin un certificado, las claves se almacenan sin cifrar, protegidas por los permisos de la carpeta. Configura un certificado PFX
  con `ContextIndex:DataProtection:CertificatePath` y `…:CertificatePassword` para cifrarlas.
- **Con un certificado** (cualquier sistema): las claves se cifran con él; guarda el certificado y su contraseña fuera del directorio de
  datos.

Sin el anillo de claves no se pueden leer los secretos cifrados: en una base de datos restaurada habría que volver a introducir todas las contraseñas de PostgreSQL y todos los
secretos de los canales. Haz una copia de seguridad de `keys/` junto con las bases de datos y nunca lo copies a una ubicación que otras personas puedan leer.

## Permisos {#permissions}

En sistemas distintos de Windows, ContextIndex permite el acceso al directorio de datos y a `keys/` únicamente a su propietario (modo `0700`) cuando los crea o
abre; una carpeta que no pertenezca al proceso (un volumen montado) conserva los permisos que le haya asignado el operador. En Windows, la carpeta
predeterminada hereda los permisos de `%LOCALAPPDATA%` (solo el usuario); una cuenta de servicio necesita un directorio de datos con control total para
esa cuenta. `contextindex service install` crea `%ProgramData%\ContextIndex` con acceso únicamente para SYSTEM, Administradores y la
cuenta de servicio.

Las carpetas de origen de los proyectos nunca pueden estar dentro del directorio de datos: las carpetas que se encuentren en él se rechazan.

## Mover el directorio de datos {#moving-the-data-directory}

1. Detén ContextIndex (el servidor web y cualquier servidor MCP que haya iniciado un cliente de IA).
2. Haz una copia de seguridad: `contextindex backup` (o copia la carpeta mientras todo esté detenido).
3. Mueve toda la carpeta, incluido `keys/`, a la nueva ubicación.
4. Establece `ContextIndex__DataDirectory` (o `CONTEXTINDEX_DATA`) con la nueva ruta para la cuenta que ejecuta ContextIndex y para los usuarios
   que ejecutan la CLI.
5. Inicia ContextIndex y comprueba la ruta en [Diagnóstico](./diagnostics).

En Windows, el anillo de claves protegido por DPAPI solo puede leerlo la misma cuenta de Windows: muévelo dentro de esa cuenta o configura
primero un certificado.

## Copias de seguridad {#backups}

`contextindex backup` escribe una copia coherente y verificada de la base de datos de gestión SQLite, opcionalmente de las bases de datos de los proyectos SQLite
(sin `--management-only`), del anillo de claves y de `database.json` en `backups/` (o `--output <dir>`); `contextindex backup verify
<dir>` vuelve a comprobar una copia. Una copia de seguridad se escribe como `<name>.partial` y solo se cambia su nombre después de verificarla, de modo que una copia interrumpida nunca
se confunda con una completa. ContextIndex nunca copia las bases de datos PostgreSQL (así se indica en el archivo `manifest.json` de la copia de seguridad): haga copias de seguridad de ellas
con `pg_dump` o con las copias de seguridad de tu servicio de base de datos. Los modelos y las réplicas de Git no necesitan copia de seguridad: se descargan y se clonan de nuevo.
Los archivos de registro (`logs/`, o la carpeta establecida en [Observabilidad](./observability#local-log-store)) no forman parte de `contextindex backup`:
incluye esa carpeta en tus copias de seguridad de archivos cuando deban conservarse los registros, por ejemplo, para el registro de seguridad.
Consulta [Copia de seguridad y restauración](../installation/backup-and-restore).

## Espacio en disco {#disk-space}

Las partes que más ocupan son las bases de datos de los proyectos (el índice y los vectores crecen con los orígenes indexados), `chat-models/` (de 0.5 GB a decenas de GB por
modelo) y `models/` (entre unos 0.1 y 2.3 GB por modelo de embeddings). `logs/` crece con la cantidad de registros y, de forma predeterminada, nunca se reduce:
supervisa su tamaño en [Observabilidad](./observability#the-status-cards), que también avisa cuando queda poco espacio en el volumen que lo contiene. [Configuración de supervisión](./monitoring) estima el crecimiento de los
datos de supervisión y auditoría, y una alerta avisa cuando el volumen del directorio de datos se queda sin espacio libre.

## Páginas relacionadas {#related-pages}

- [Referencia de configuración](./configuration-reference): todas las claves que cambian la ubicación de una parte del directorio de datos.
- [Ejecución como servicio](./running-as-a-service.md): el directorio de datos de un servicio de Windows o systemd.
- [Refuerzo de la seguridad](./security-hardening).
- [Copia de seguridad y restauración](../installation/backup-and-restore).
