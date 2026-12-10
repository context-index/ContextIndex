---
title: "Verificar una descarga"
description: "Compruebe que una descarga de ContextIndex es exactamente el archivo que generó el flujo de publicación: la suma de comprobación SHA-256, la firma sin clave de SHA256SUMS.txt, la procedencia de la compilación, la firma de la imagen de Docker y las advertencias de SmartScreen y Gatekeeper."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Cada versión de ContextIndex publicada en [GitHub](https://github.com/context-index/ContextIndex/releases) incluye lo necesario para comprobar que un
archivo es exactamente el que generó el flujo de publicación del proyecto:

| Archivo / comprobación | Qué demuestra |
|---|---|
| `SHA256SUMS.txt` | La suma de comprobación SHA-256 de cada archivo de la versión (archivos comprimidos, paquetes de instalación `.msi`, `.pkg`, `.deb` y `.rpm`, paquetes `.nupkg`, SBOM). |
| `SHA256SUMS.txt.sigstore.json` | Una firma sin clave de [Sigstore](https://www.sigstore.dev/) de `SHA256SUMS.txt`, creada por el flujo de publicación de `context-index/ContextIndex`. |
| `SHA256SUMS.txt.sig` | La firma propia del propietario sobre `SHA256SUMS.txt` con la clave de firma de versiones del proyecto, añadida sin conexión después de publicar la versión. El pipeline de publicación nunca tiene esta clave. |
| Procedencia de la compilación (`gh attestation verify`) | Qué repositorio, flujo de trabajo y commit generaron cada archivo. |
| Firma de la imagen de contenedor (`cosign verify`) | Que la imagen `ghcr.io/context-index/contextindex` se subió y firmó mediante el mismo flujo de publicación, identificada por su digest. |

Los programas de ContextIndex **no están firmados con un certificado de firma de código de pago** (no tienen firma Authenticode de Windows, ni Developer ID de Apple
ni certificación notarial). Es una decisión deliberada para un producto gratuito; el programa funciona igual en ambos casos. El efecto visible es una
advertencia de Windows SmartScreen o macOS Gatekeeper la primera vez que inicia un programa desde un archivo comprimido descargado
([más abajo](#windows-smartscreen)). Las comprobaciones de esta página sustituyen la confianza que le proporcionaría un certificado.

Los comandos utilizan la versión `0.9.0` como ejemplo; utilice la versión que haya descargado.

## 1. Descargue solo desde la página de la versión {#download}

Descargue los archivos desde `https://github.com/context-index/ContextIndex/releases`, junto con `SHA256SUMS.txt` (y, para el paso 3,
`SHA256SUMS.txt.sigstore.json`), en una misma carpeta. No utilice copias de otros sitios ni de réplicas.

## 2. Compruebe la suma de comprobación {#checksum}

La suma de comprobación indica que el archivo no se ha modificado ni dañado después de generar la versión. `SHA256SUMS.txt` contiene una línea por archivo:
`<sha256>  <file name>`.

**Windows** (PowerShell 5.1 o 7), en la carpeta de descargas:

```powershell
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '  ', 2
    if (Test-Path -LiteralPath $name) {
        $actual = (Get-FileHash -LiteralPath $name -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -eq $hash) { "OK        $name" } else { "MISMATCH  $name  - do not use this file" }
    }
}
```

Para un solo archivo:

```powershell
Get-FileHash .\contextindex-0.9.0-win-x64.zip -Algorithm SHA256   # compare with the line of that file in SHA256SUMS.txt
```

**macOS** (Terminal), en la carpeta de descargas:

```bash
grep '  contextindex-0.9.0-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-0.9.0-osx-arm64.tar.gz: OK
```

**Linux**, en la carpeta de descargas (comprueba todos los archivos descargados y omite los que no haya descargado):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-0.9.0-linux-x64.tar.gz: OK
```

Cualquier resultado distinto de `OK` (o el resultado `MISMATCH` en PowerShell) significa que debe eliminar el archivo y descargarlo de nuevo desde la página de la versión. Si sigue
sin coincidir, no lo utilice y [comunique el problema](../developer-guide/contributing#reporting-vulnerabilities).

## 3. Compruebe la firma de SHA256SUMS.txt (recomendado) {#signature}

Una suma de comprobación por sí sola únicamente demuestra que el archivo coincide con `SHA256SUMS.txt`. La firma demuestra que el propio `SHA256SUMS.txt` se creó mediante el
flujo de publicación del repositorio, por lo que, juntas, ambas comprobaciones abarcan todos los archivos de la versión. La firma es *sin clave*: se creó con un
certificado de corta duración emitido para la ejecución del flujo de trabajo de GitHub Actions y consta en el registro público de transparencia de Sigstore
([Rekor](https://search.sigstore.dev/)). No hay ninguna clave del proyecto que deba descargar o en la que deba confiar.

Instale [cosign](https://docs.sigstore.dev/cosign/system_config/installation/) 3.0 o posterior (por ejemplo, mediante `brew install cosign`, o descargue el
binario para su plataforma desde las [versiones de cosign](https://github.com/sigstore/cosign/releases)) y, después, en la carpeta de descargas:

```bash
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
# Verified OK
```

Windows PowerShell:

```powershell
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json `
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' `
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

Qué significa la identidad: únicamente el flujo de trabajo `.github/workflows/release.yml` del repositorio `context-index/ContextIndex`, iniciado desde
`main`, desde una rama de mantenimiento `release/X.Y` o mediante una etiqueta de versión preliminar `vX.Y.Z-…`, firmado por GitHub Actions (el emisor OIDC). Una
firma de cualquier otro repositorio, bifurcación, flujo de trabajo o rama no supera la verificación. A continuación, realice el [paso 2](#checksum): un archivo que coincida con un
`SHA256SUMS.txt` firmado correctamente es el archivo que generó el flujo de publicación.

Opcionalmente, con la [CLI de GitHub](https://cli.github.com/): la procedencia de la compilación identifica el repositorio, el flujo de trabajo y el commit exacto:

```bash
gh attestation verify contextindex-0.9.0-linux-x64.tar.gz --repo context-index/ContextIndex
```

## 4. Comprobar la firma del propietario {#owner-signature}

El paso 3 demuestra qué pipeline creó la versión. Además, el propietario del proyecto firma sin conexión el `SHA256SUMS.txt` de cada
versión oficial con la clave de firma de versiones propia del proyecto, después de publicarla. El pipeline de publicación nunca tiene
esta clave, así que esta firma sigue siendo válida aunque se abusara del pipeline o de una cuenta de GitHub. Descarga
`SHA256SUMS.txt.sig` de la página de la versión en la misma carpeta. Si una versión aún no tiene `SHA256SUMS.txt.sig`, el propietario
todavía no la ha firmado: vuelve a comprobarlo más tarde y, mientras tanto, confía en los pasos 2 y 3.

La clave pública (ECDSA P-256) también está en el repositorio como [`keys/release-signing.pem`](https://github.com/context-index/ContextIndex/blob/main/keys/release-signing.pem). Guárdala como
`release-signing.pem`:

```text
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjfqGYChp+AyFZyQQQSelBZzZnffs
ftAYlAurTDpGVdFdrriDUV+aCvSPig/zlZK6/Yi8QhPnziqjeRIPn8/1Dw==
-----END PUBLIC KEY-----
```

Su huella (SHA-256 de la clave) debe ser `8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40`. Compárala con una segunda fuente (esta página y el repositorio) antes de confiar en la clave.

**Linux y macOS** (OpenSSL o LibreSSL), en la carpeta de descarga:

```bash
openssl pkey -pubin -in release-signing.pem -outform DER | shasum -a 256
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40  -
openssl dgst -sha256 -verify release-signing.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt
# Verified OK
```

**Windows** (PowerShell 7), en la carpeta de descarga:

```powershell
$key = [Security.Cryptography.ECDsa]::Create()
$key.ImportFromPem((Get-Content .\release-signing.pem -Raw))
-join ([Security.Cryptography.SHA256]::HashData($key.ExportSubjectPublicKeyInfo()) | ForEach-Object { $_.ToString('x2') })
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40
$key.VerifyData([IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt"), [IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt.sig"), 'SHA256', 'Rfc3279DerSequence')
# True
```

En un clon del repositorio, `scripts/release/verify-owner-signature.sh` (Linux, macOS) y `scripts/release/verify-owner-signature.ps1`
(Windows PowerShell 5.1 y 7) hacen ambas comprobaciones con la clave del repositorio, por ejemplo `scripts/release/verify-owner-signature.sh ~/Downloads/SHA256SUMS.txt`.

`Verification failure` (o `False`) significa: no uses los archivos listados en `SHA256SUMS.txt` e
[infórmalo](../developer-guide/contributing#reporting-vulnerabilities). El formato, para otras herramientas: ECDSA P-256 sobre el SHA-256
de `SHA256SUMS.txt`, codificada en DER.

## Windows SmartScreen {#windows-smartscreen}

Cuando inicie `web\ContextIndex.Web.exe` o `cli\contextindex.exe` desde el archivo comprimido para Windows por primera vez, Windows puede mostrar:

> **Windows protegió su PC**
> SmartScreen de Microsoft Defender impidió el inicio de una aplicación desconocida. Si ejecuta esta aplicación, podría poner en riesgo su PC.
> Aplicación: ContextIndex.Web.exe · Editor: Editor desconocido

Esto ocurre porque el programa no tiene firma Authenticode y SmartScreen aún no lo conoce; no significa que se haya detectado malware. Continúe solo
si ha descargado el archivo comprimido desde la página de la versión **y** la suma de comprobación (e idealmente la firma) se ha verificado correctamente:

- haga clic en **Más información** y, después, en **Ejecutar de todas formas** (una vez por programa y versión), o
- mejor aún, antes de extraerlo: haga clic con el botón derecho en el `.zip` → **Propiedades** → marque **Desbloquear** → **Aceptar** (PowerShell:
  `Unblock-File .\contextindex-0.9.0-win-x64.zip`). Así, los archivos extraídos no tendrán la marca de «descargado de Internet» y
  SmartScreen no preguntará por cada programa.

Con **Control inteligente de aplicaciones** activado (Windows 11), los programas sin firma pueden bloquearse sin que aparezca el botón *Ejecutar de todas formas*. Utilice la
[herramienta de .NET](#net-tool) o la [imagen de Docker](#docker-image) como alternativa; desactivar Control inteligente de aplicaciones es una decisión que afecta a todo el sistema y
no se recomienda hacerlo solo por ContextIndex.

## macOS Gatekeeper {#macos-gatekeeper}

Los programas del archivo comprimido `osx-arm64` tienen una firma ad hoc (como exige Apple Silicon), pero no cuentan con la certificación notarial de Apple. Si un navegador
ha descargado el archivo comprimido, macOS lo marca como en cuarentena, y al iniciar `web/ContextIndex.Web` o `cli/contextindex` aparece un mensaje como este:

> **No se ha abierto «contextindex»** - Apple no ha podido verificar que «contextindex» esté libre de software malicioso que pueda dañar su Mac o poner en riesgo su
> privacidad. (Versiones anteriores: *No se puede abrir «contextindex» porque no se puede verificar el desarrollador.*)

Continúe solo después de verificar correctamente la suma de comprobación (e idealmente la firma). Quite la marca de cuarentena de la carpeta extraída una sola vez:

```bash
xattr -dr com.apple.quarantine ~/Applications/contextindex-0.9.0-osx-arm64
```

Como alternativa, tras el primer inicio bloqueado: **Ajustes del Sistema → Privacidad y seguridad → Abrir igualmente** (macOS 15 y posteriores; en versiones
anteriores, haga clic con el botón derecho en el programa → **Abrir**). El archivo comprimido contiene muchas bibliotecas nativas, por lo que el comando `xattr` es la opción práctica.
Los archivos descargados con `curl` o `gh release download` no se ponen en cuarentena. Más información sobre macOS: [macOS](./macos#gatekeeper-and-quarantine).

## Linux {#linux}

No se muestra nada; el sistema no comprueba las firmas. Verifique de todos modos la suma de comprobación (y la firma) antes de extraer el archivo comprimido.

## Herramienta de .NET {#net-tool}

La CLI como herramienta de .NET (`ContextIndex.Cli*.nupkg`, [instalación de la CLI](../cli/index.md#net-tool)) no pasa por las comprobaciones de SmartScreen ni de
Gatekeeper y no muestra ninguna advertencia: se ejecuta a través de `dotnet` (sin un ejecutable propio sin firma), y los paquetes no tienen firma de NuGet.
Verifique los archivos `.nupkg` que haya descargado con el [paso 2](#checksum) y el [paso 3](#signature) (figuran en `SHA256SUMS.txt`) y, después,
instálelos **únicamente** desde esa carpeta:

```bash
dotnet tool install -g ContextIndex.Cli --version 0.9.0 --source ./contextindex-0.9.0
```

`--source <folder>` garantiza que ningún paquete con el mismo nombre proceda de otra fuente; los paquetes no se publican en nuget.org.

## Imagen de Docker {#docker-image}

La imagen `ghcr.io/context-index/contextindex` se firma por su digest (las notas de la versión indican la etiqueta y el digest). Docker no muestra
ninguna advertencia ni comprueba la firma, por lo que debe verificarla antes de utilizar una nueva versión:

```bash
cosign verify ghcr.io/context-index/contextindex@sha256:<digest from the release notes> \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify oci://ghcr.io/context-index/contextindex:0.9.0 --repo context-index/ContextIndex   # optional: build provenance
```

Después de ejecutar `docker compose … pull`, compruebe que la etiqueta que ejecute corresponda al digest verificado:

```bash
docker image inspect --format '{{index .RepoDigests 0}}' ghcr.io/context-index/contextindex:0.9.0
```

## Despliegue en organizaciones {#enterprise}

Sin certificado de firma de código no hay editor que permitir, así que los dispositivos administrados permiten ContextIndex por hash o por
origen:

- **Comprobar una vez, de forma central.** Un administrador ejecuta los pasos 2 a 4 en un equipo de preproducción y coloca los archivos
  comprobados en un recurso compartido interno o en un repositorio de artefactos. Los dispositivos instalan solo desde allí; la mayoría de
  las herramientas de distribución de software pueden exigir el SHA-256 de `SHA256SUMS.txt`.
- **Windows.** Permite los archivos comprobados por hash, no por editor: un indicador de hash de archivo (Permitir) en Microsoft Defender
  for Endpoint, o una regla de hash en App Control for Business (WDAC) o AppLocker. Cada versión tiene hashes nuevos, así que actualiza
  las reglas con cada versión. Los archivos copiados desde un recurso compartido interno o instalados desde el `.msi` con Intune o
  Configuration Manager no llevan la marca «descargado de Internet», por lo que SmartScreen no pregunta. Smart App Control no tiene
  excepciones por programa; los dispositivos administrados suelen usar App Control for Business en su lugar.
- **macOS.** Los archivos que copia o instala tu herramienta de administración de dispositivos no quedan en cuarentena, por lo que
  Gatekeeper no pregunta. Cuando los usuarios descargan el archivo comprimido ellos mismos, quitan la marca de cuarentena después de las
  comprobaciones ([arriba](#macos-gatekeeper)).
- **Docker y Kubernetes.** Ejecuta la imagen por su digest comprobado (`image@sha256:…`), no por su etiqueta. Una política de admisión
  (por ejemplo el Sigstore policy-controller o Kyverno) puede exigir la firma sin clave con la identidad del [paso 3](#signature).
- **Redes sin acceso a Internet.** Copia `SHA256SUMS.txt`, `SHA256SUMS.txt.sig` y la clave pública junto con los archivos: los pasos 2 y
  4 funcionan sin conexión.

## Qué no le indican las comprobaciones {#limits}

Demuestran que un archivo o una imagen no se ha modificado y que se generó mediante el flujo de publicación de `context-index/ContextIndex` a partir de un commit
del repositorio. No constituyen una revisión de seguridad del código. Cómo se generan y aprueban las versiones:
[Contribuciones y versiones](../developer-guide/contributing#checksums-and-signatures).

## Páginas relacionadas {#related-pages}

- [Instalación](./index.md): los archivos de una versión.
- [Windows](./windows), [Linux](./linux), [macOS](./macos), [Docker](./docker).
- [Actualizaciones](../administration/updates): la función de descarga integrada verifica la suma de comprobación, pero no la firma.
