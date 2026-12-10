---
title: "Instalar en Windows"
description: "Instale ContextIndex desde el archivo de versión en Windows x64: descarga, verificación, inicio, incorporación de la CLI al PATH, inicio automático al iniciar sesión, ejecución como servicio, cortafuegos, configuración y controladores de GPU."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Esta página explica cómo instalar el archivo de versión en **Windows 10 u 11 (x64 o ARM64)** para uso personal. Para un servidor de equipo, léala junto con
[Modos de implementación](../administration/deployment-modes).

## Requisitos {#requirements}

- Windows x64, o Windows en ARM (ARM64). En Windows en ARM, utilice los archivos `win-arm64` en lugar de `win-x64` (archivo comprimido y MSI); todos
  los pasos son iguales. Allí, el chat de IA local se ejecuta en la CPU ([Windows ARM64 y Mac con Intel](../getting-started/system-requirements#windows-arm64-and-intel-macs)).
- No es necesario instalar .NET: el archivo comprimido contiene el entorno de ejecución.
- Opcional: [Git for Windows](https://git-scm.com/download/win) en el `PATH`, para la indexación con reconocimiento de Git (ramas, commits, cambios
  sin confirmar, referencias de Git, réplicas remotas).
- Opcional: un controlador de GPU actualizado para la aceleración por GPU del chat de IA local (consulte [Controladores de GPU](#gpu-drivers)).

## Paquete de instalación (recomendado para un servicio) {#installer-package}

El **MSI** instala ContextIndex para todo el equipo y lo ejecuta como servicio de Windows. Es la opción adecuada para un PC que ofrece
ContextIndex de forma permanente. Los pasos 1 a 5 siguientes describen el archivo comprimido, que sigue siendo la opción para el uso con su propia cuenta.

1. Descargue `contextindex-0.9.0-beta.3-win-x64.msi` y `SHA256SUMS.txt` de la página de GitHub Releases del proyecto y compare la
   suma de comprobación con su línea en `SHA256SUMS.txt` ([Verificar una descarga](./verify-download)):

   ```powershell
   (Get-FileHash .\contextindex-0.9.0-beta.3-win-x64.msi -Algorithm SHA256).Hash.ToLower()
   ```

2. Instálelo en una ventana de PowerShell **con privilegios de administrador** (o haga doble clic en el archivo y acepte la solicitud de administrador):

   ```powershell
   msiexec /i contextindex-0.9.0-beta.3-win-x64.msi
   ```

   El paquete no está firmado con Authenticode, así que SmartScreen puede mostrar una advertencia al abrirlo ([SmartScreen](#smartscreen)).
3. Abra un terminal **nuevo** (el `PATH` ha cambiado) y compruebe el servicio:

   ```powershell
   contextindex service status
   ```

4. Abra **http://127.0.0.1:5184** y complete la [configuración inicial](../getting-started/first-run-setup). Esta pide un token de configuración de un solo uso,
   que el servicio escribe en el registro de eventos (véase más abajo).

| Qué | Dónde |
|---|---|
| El programa | `C:\Program Files\ContextIndex` (el contenido del archivo comprimido) |
| La CLI | La carpeta `cli` se añade al `PATH` del sistema: `contextindex` funciona en cada terminal nuevo |
| El servicio | `ContextIndex`, inicio *Automático (inicio retrasado)*, cuenta *LocalService*; se inicia al final de la instalación |
| El directorio de datos | `C:\ProgramData\ContextIndex`, no su `%LOCALAPPDATA%\ContextIndex` |
| El registro y el token de configuración | Visor de eventos → *Registros de Windows → Aplicación*, origen `ContextIndex` (el token aparece en una advertencia: `ContextIndex has no users yet. First-run setup token: …`) |

El servicio se comporta como se describe en [Ejecutar como servicio de Windows](#run-as-a-windows-service): su propio directorio de datos, carpetas de origen
que su cuenta debe poder leer y el chat de IA en la CPU. El instalador se niega a continuar si ya existe un servicio `ContextIndex` que
no instaló él (por ejemplo, uno registrado desde un archivo comprimido): quítelo antes con `contextindex service uninstall`
en un terminal con privilegios de administrador. El directorio de datos se conserva.

**Actualización:** ejecute el MSI de la nueva versión; elimina la versión anterior con su servicio, instala los archivos nuevos y vuelve a iniciar el
servicio. El instalador rechaza una versión anterior. [Actualización](./upgrading#installer-packages) detalla los pasos, y el actualizador
de la aplicación solo muestra el comando ([Actualizaciones](../administration/updates)).

**Desinstalación:** *Configuración → Aplicaciones → Aplicaciones instaladas → ContextIndex → Desinstalar*, o en un terminal con privilegios de administrador:

```powershell
msiexec /x contextindex-0.9.0-beta.3-win-x64.msi
```

Esto elimina el programa, el servicio y la entrada del `PATH`. El directorio de datos `C:\ProgramData\ContextIndex` se conserva; bórrelo
usted mismo si ya no lo necesita ([Desinstalación](./uninstall)).

## 1. Descargar y verificar {#1-download-and-verify}

Descargue `contextindex-<version>-win-x64.zip` y `SHA256SUMS.txt` de la página de versiones del proyecto en GitHub. Compare la suma de comprobación en
PowerShell:

```powershell
$expected = (Select-String -Path .\SHA256SUMS.txt -Pattern 'win-x64.zip').Line.Split(' ')[0]
$actual   = (Get-FileHash .\contextindex-<version>-win-x64.zip -Algorithm SHA256).Hash.ToLower()
$expected -eq $actual   # True
```

Recomendado: compruebe la firma de `SHA256SUMS.txt` con cosign y, opcionalmente, la procedencia de la compilación con la CLI de GitHub
(`gh attestation verify .\contextindex-<version>-win-x64.zip --repo context-index/ContextIndex`); ambos comandos figuran en
[Verificar una descarga](./verify-download#signature).

## 2. Extraer {#2-extract}

Extraiga el archivo comprimido en una carpeta propia, por ejemplo, dentro de `%LOCALAPPDATA%\Programs`:

```powershell
$target = "$env:LOCALAPPDATA\Programs\ContextIndex"
New-Item -ItemType Directory -Force $target | Out-Null
Expand-Archive .\contextindex-<version>-win-x64.zip -DestinationPath $target
# result: %LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\web and \cli
```

Mantenga una carpeta por versión: una [actualización](./upgrading) extrae la nueva versión junto a la anterior y nunca sobrescribe los archivos en ejecución.
No se necesitan permisos de administrador si realiza la instalación en su propio perfil.

## 3. Iniciar {#3-start}

Inicie el host web:

```powershell
& "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\web\ContextIndex.Web.exe"
```

o haga doble clic en `web\ContextIndex.Web.exe` en el Explorador de archivos. Una ventana de consola muestra el registro:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: C:\Users\<you>\AppData\Local\ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Abra **http://127.0.0.1:5184** y complete la [configuración inicial](../getting-started/first-run-setup). Al cerrar la ventana de consola (o pulsar
<kbd>Ctrl</kbd>+<kbd>C</kbd>), ContextIndex se detiene; las ejecuciones de indexación en curso se marcan como <span class="ci-ui" data-key="ChatStatusInterrupted">Interrumpida</span> y, en el siguiente
inicio, la indexación continúa de forma incremental.

### SmartScreen {#smartscreen}

Los binarios de Windows no están firmados con Authenticode. Al iniciar `ContextIndex.Web.exe` por primera vez desde un archivo comprimido descargado,
Microsoft Defender SmartScreen puede mostrar *Windows protegió su PC*. Compruebe primero la descarga con `SHA256SUMS.txt` y, después, seleccione
*Más información* → *Ejecutar de todas formas*. También puede quitar la marca de descarga del archivo comprimido antes de extraerlo:
`Unblock-File .\contextindex-<version>-win-x64.zip`. Para obtener información sobre Control inteligente de aplicaciones y otros detalles, consulte:
[Verificar una descarga](./verify-download#windows-smartscreen).

## 4. Añadir la CLI al PATH {#4-put-the-cli-on-the-path}

La herramienta de línea de comandos es `cli\contextindex.exe`. Añada la carpeta al `PATH` de su usuario para que `contextindex` funcione en cualquier terminal y
los agentes de programación puedan iniciar `contextindex mcp`:

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
[Environment]::SetEnvironmentVariable('Path', [Environment]::GetEnvironmentVariable('Path', 'User') + ";$cli", 'User')
# open a new terminal, then:
contextindex info
```

`contextindex info` muestra la versión, el directorio de datos, la base de datos y los modelos instalados en formato JSON. Después de una actualización, cambie
la entrada del `PATH` para que apunte a la nueva carpeta (o utilice la ruta absoluta en su configuración de MCP). Para usar el cuadro de diálogo de la
configuración en lugar de PowerShell, o si `contextindex` *no se reconoce*, consulte [Instalar la CLI](../cli/install.md#windows).

## 5. Iniciar automáticamente al iniciar sesión {#5-start-automatically-at-sign-in}

ContextIndex no tiene icono en la bandeja del sistema ni ajuste de inicio automático. Utilice el Programador de tareas para iniciarlo cuando inicie sesión:

```powershell
$exe = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\web\ContextIndex.Web.exe"
$action  = New-ScheduledTaskAction -Execute $exe -WorkingDirectory (Split-Path $exe)
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
$settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
Register-ScheduledTask -TaskName 'ContextIndex' -Action $action -Trigger $trigger -Settings $settings
```

- `-ExecutionTimeLimit 0` elimina el límite predeterminado de tres días, tras el cual Windows detendría la tarea.
- La tarea se ejecuta con su cuenta, en su sesión: el directorio de datos, el anillo de claves y la GPU son los mismos que cuando la inicia
  manualmente. Se abre una ventana de consola al iniciar sesión; minimícela.
- Deténgala con `Stop-ScheduledTask ContextIndex` y quítela con `Unregister-ScheduledTask ContextIndex`.

## Ejecutar como servicio de Windows {#run-as-a-windows-service}

El host web se ejecuta de forma nativa como servicio de Windows: informa de su estado al Administrador de control de servicios, utiliza la carpeta de
`ContextIndex.Web.exe` como raíz de contenido y también escribe las advertencias y los errores en el registro de eventos. Extraiga el archivo comprimido en una
carpeta para todos los usuarios del equipo (por ejemplo, `C:\Program Files\ContextIndex`) y, después, en una ventana de PowerShell **con privilegios de administrador**, ejecute:

```powershell
& "C:\Program Files\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe" service install
contextindex service status
```

[`contextindex service install`](../cli/service.md) registra el servicio `ContextIndex` (inicio *Automático (inicio retrasado)*, cuenta
*LocalService*, reinicio tras errores), le asigna el directorio de datos `C:\ProgramData\ContextIndex`, registra el origen del registro de eventos y
lo inicia. Para obtener detalles, opciones e información sobre actualizaciones, consulte: [Ejecución como servicio](../administration/running-as-a-service.md#windows-service).

| Aspecto | Motivo |
|---|---|
| El servicio tiene su **propio directorio de datos** | El directorio de datos predeterminado pertenece a la cuenta que ejecuta el proceso. El servicio utiliza `C:\ProgramData\ContextIndex`, en lugar de su `%LOCALAPPDATA%\ContextIndex`: su primer inicio constituye una nueva instalación con su propia configuración inicial. Para utilizar su instalación existente con el servicio, consulte [Instalación existente](../administration/running-as-a-service.md#existing-installation). |
| Mantenga siempre la misma cuenta | En Windows, el anillo de claves se protege con DPAPI para la cuenta que ejecuta ContextIndex. Otra cuenta no puede descifrarlo: los usuarios deben volver a iniciar sesión y no se pueden leer las contraseñas de bases de datos guardadas ni la conexión PostgreSQL de la base de datos de gestión. |
| Ejecute la CLI con el directorio de datos del servicio | `contextindex --data C:\ProgramData\ContextIndex …`. Los comandos que requieren secretos almacenados necesitan el anillo de claves de la cuenta del servicio; utilice la interfaz web para ellos. |
| La cuenta del servicio debe poder leer las carpetas de origen | *LocalService* no puede leer su perfil de usuario y lee los recursos compartidos de red de forma anónima. Conceda acceso de lectura (`icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`) o utilice `--account NetworkService`. |
| Tenga en cuenta que el chat de IA se ejecutará en la CPU | Los servicios se ejecutan sin una sesión de escritorio; a menudo, el cargador de Vulkan del controlador de GPU no se puede utilizar en ese entorno (*No se pudo inicializar el controlador Vulkan*). |
| Registros | Advertencias y errores (incluido el token de configuración de un solo uso) en el Visor de eventos: *Registros de Windows → Aplicación*, origen `ContextIndex`. |

Para una instalación personal, la [tarea programada](#5-start-automatically-at-sign-in) es más sencilla y conserva su directorio de datos y el uso de la
GPU.

## Cortafuegos y red {#firewall-and-network}

En modo local, ContextIndex solo escucha en `127.0.0.1:5184`. No se puede acceder desde otros equipos y Windows no solicita ninguna
regla de cortafuegos.

**Otro puerto.** Inícielo con `--urls`:

```powershell
.\ContextIndex.Web.exe --urls http://127.0.0.1:5185
```

o establezca la variable de entorno `ASPNETCORE_URLS`. Si el puerto está ocupado, el inicio falla con un error *address already in use* del
servidor web; seleccione otro puerto.

**Acceso desde otros equipos.** Esto convierte una instalación personal en un servidor. Es preferible una configuración adecuada para equipos (modo central detrás de un
proxy inverso con HTTPS; consulte [Modos de implementación](../administration/deployment-modes)). Si aun así desea probarlo en una red de
confianza:

1. Configure la escucha en todas las interfaces: `--urls http://0.0.0.0:5184`.
2. Permita el nombre de host que utilizan los demás: en modo local solo se aceptan `localhost`, `127.0.0.1` y `[::1]`; cualquier otro nombre de host recibe
   *400 Bad Request*. Establezca `AllowedHosts`, por ejemplo, `$env:AllowedHosts = 'localhost;127.0.0.1;mypc.lan'`.
3. Permita el puerto en el cortafuegos (como administrador):
   `New-NetFirewallRule -DisplayName 'ContextIndex' -Direction Inbound -Protocol TCP -LocalPort 5184 -Action Allow -Profile Private`.
4. La configuración inicial necesita el token de configuración de la consola o del registro (desde cualquier equipo); los intentos de inicio de sesión desde otro equipo cuentan
   para el bloqueo (5 contraseñas incorrectas bloquean la cuenta durante 15 minutos).

## Configuración {#configuration}

Los ajustes que no están en la interfaz web son claves de configuración (consulte la
[referencia de configuración](../administration/configuration-reference)). En Windows, establézcalos como **variables de entorno de usuario**, con
`__` como separador:

```powershell
[Environment]::SetEnvironmentVariable('ContextIndex__DataDirectory', 'C:\ContextIndex\data', 'User')
```

Las variables de entorno se conservan tras las actualizaciones y las leen **tanto** el host web **como** la CLI. `web\appsettings.json` también funciona para el host
web, pero se sustituye con cada nueva versión y la CLI no lo lee.

## Controladores de GPU {#gpu-drivers}

El chat de IA local utiliza una GPU a través de **Vulkan**, que se instala con cualquier controlador de GPU actual (`C:\Windows\System32\vulkan-1.dll`). Instale
el controlador actualizado del fabricante de su GPU (NVIDIA, AMD o Intel); no se necesita CUDA ni ningún otro SDK. La página **IA → Modelos de IA locales** muestra
si se utiliza la GPU y, en caso contrario, por qué. Las sesiones de Escritorio remoto y las cuentas sin acceso a la GPU utilizan la CPU como alternativa. Consulte
[No se utiliza la GPU](../troubleshooting/gpu-not-used).

El archivo de versión también genera embeddings en una GPU a través de **DirectML**, en cualquier GPU compatible con DirectX 12, con el DirectML de Windows (Windows 11). En
Windows 10, el DirectML del sistema es demasiado antiguo: **IA → Modelos y embeddings → Hardware** ofrece el redistribuible DirectML de Microsoft (unos
193 MB que se descargan una sola vez de nuget.org o de su réplica, unos 18 MB que se conservan en el directorio de datos; HTTPS saliente a `api.nuget.org`, o establezca
`ContextIndex__Embeddings__DirectMlFeed` en `off`). Consulte [DirectML en Windows 10](../user-guide/models-and-embeddings#directml-on-windows-10).
Si se produce cualquier fallo de la GPU, se utiliza la CPU como alternativa.

## Archivos y carpetas {#files-and-folders}

| Ruta | Contenido |
|---|---|
| `%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\` | El programa (donde lo haya extraído) |
| `%LOCALAPPDATA%\ContextIndex\` | El [directorio de datos](../administration/data-directory): bases de datos, anillo de claves, modelos, copias de seguridad |

ContextIndex no escribe entradas en el registro ni nada en `Program Files`. Consulte [Desinstalar](./uninstall).

## Solución de problemas {#troubleshooting}

| Síntoma | Causa | Solución |
|---|---|---|
| La ventana de consola se cierra inmediatamente | Un error de inicio; el mensaje desaparece con la ventana. | Inícielo desde una ventana de PowerShell para leer el error. |
| *address already in use* | Otro programa (o una segunda instancia de ContextIndex) utiliza el puerto 5184. | Detenga el otro proceso o utilice `--urls` con otro puerto. |
| El navegador muestra *400 Bad Request* | La página se ha abierto con un nombre de host distinto de `localhost` o `127.0.0.1` en modo local. | Utilice `http://127.0.0.1:5184` o establezca `AllowedHosts`. |
| No se reconoce `contextindex` | La carpeta `cli` no está en el `PATH`, o el terminal se abrió antes del cambio. | Añádala (paso 4) y abra un nuevo terminal. |
| Tras cambiar a otra cuenta, todos deben volver a iniciar sesión y las contraseñas guardadas de PostgreSQL fallan | El anillo de claves está vinculado a la cuenta de Windows (DPAPI). | Mantenga la cuenta o vuelva a introducir las contraseñas. Consulte [Copia de seguridad y restauración](./backup-and-restore#restore-on-another-machine). |

Más información: [Solución de problemas](../troubleshooting/).

## Páginas relacionadas {#related-pages}

- [Inicio rápido](../getting-started/quick-start)
- [Actualización](./upgrading), [Copia de seguridad y restauración](./backup-and-restore), [Desinstalar](./uninstall)
- [El directorio de datos](../administration/data-directory)
