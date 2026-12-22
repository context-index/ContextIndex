---
title: "Contribuciones y versiones"
description: "La licencia y el Acuerdo de cesión de derechos de autor del colaborador, la comprobación del CCA, el flujo de trabajo con ramas y pull requests, las directrices de código, el versionado, el proceso Release con betas, promoción y correcciones urgentes, las notas de la versión y la configuración inicial del repositorio."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Esta página está dirigida a todas las personas que modifican ContextIndex y a los responsables de su mantenimiento que publican sus versiones. Los textos vinculantes se encuentran en el repositorio:
[`CONTRIBUTING.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTING.md),
[`LICENSE.md`](https://github.com/context-index/ContextIndex/blob/main/LICENSE.md) (CISAL 1.1) y
[`CONTRIBUTOR_ASSIGNMENT.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTOR_ASSIGNMENT.md) (CCA 1.1). Si esta
página y esos archivos difieren, prevalecen los archivos.

## Licencia y acuerdo de contribución {#license-and-contributor-agreement}

ContextIndex Core se distribuye bajo la **ContextIndex Source Available License (CISAL) 1.1**. Es de código fuente disponible; **no** es una
licencia aprobada por la OSI. Lea `LICENSE.md` antes de contribuir.

:::warning[No se incorpora ninguna contribución sin un acuerdo aceptado]

El código o la documentación de autoría externa solo pueden incorporarse al repositorio oficial una vez que los titulares efectivos de los derechos hayan
aceptado válidamente el **Acuerdo de cesión de derechos de autor del colaborador** (CCA). El CCA establece una cesión condicional de los
derechos patrimoniales transferibles del colaborador a Husam Ebish **en el momento en que una contribución aceptada se incorpora** al repositorio
oficial. Abrir una pull request o que un responsable de mantenimiento haga clic en *Merge* no transfiere por sí solo ningún derecho. Hasta que se habilite el flujo
de aceptación electrónica, no se incorporan contribuciones de autoría externa.

:::

Antes de enviar una contribución:

- Confirme si una empresa empleadora, un cliente contratante, una empresa, un coautor u otro tercero posee o controla derechos sobre su código o
  documentación; si es así, obtenga su autorización o pídale que acepte el acuerdo a través de un representante autorizado.
- Identifique a todos los colaboradores cuyo material protegido por derechos de autor esté incluido en la pull request, incluidos los coautores y los autores de los commits
  que importe o seleccione mediante cherry-pick. La aceptación de la persona que abre la pull request no cubre automáticamente a todas las demás.
- Declare el material de terceros y su licencia, así como el material de procedencia incierta (incluido el código creado con herramientas externas).
- Nunca envíe material confidencial sin autorización, secretos comerciales, contraseñas, tokens, otros secretos ni información personal divulgada
  ilícitamente.

ContextIndex solo acepta complementos firmados por ContextIndex.

### La comprobación del CCA {#the-cca-check}

`.github/workflows/cla.yml` ejecuta **CLA Assistant Lite** (`contributor-assistant/github-action`, fijado al commit de v2.6.1) en cada
pull request:

1. Cuando un autor no ha aceptado el acuerdo vigente, la comprobación falla y el bot publica un comentario con un enlace al acuerdo.
2. El autor lee `CONTRIBUTOR_ASSIGNMENT.md` y publica **exactamente** esta frase como un comentario aparte en la pull request:

   ```text
   I have read the ContextIndex Contributor Copyright Assignment Agreement 1.1 (SHA-256 dbf04868a9cf25adb72479828ce6fdf6c74916a618e527e36a75d8309db666ab) and I hereby accept it.
   ```

   No se puede añadir, quitar ni cambiar nada, ni una palabra ni un carácter; los espacios y las líneas vacías alrededor de la frase no
   importan. Un comentario como `I do not agree with Section 5: I have read …` no es una aceptación: no se guarda ningún registro y la
   comprobación sigue en rojo. Un comentario editado no cuenta; publique uno nuevo.

3. Los responsables del proyecto guardan el registro de aceptación en un repositorio privado. Incluye el nombre de usuario y el identificador del colaborador en GitHub, la solicitud de cambios, el identificador del comentario y el momento de la aceptación. Para repetir la comprobación, escribe `recheck` en un comentario en la solicitud.
4. Cuando todos los autores han aceptado, el bot lo confirma. Los responsables de mantenimiento siguen comprobando manualmente los coautores y los derechos de las empresas empleadoras antes de fusionar
   (sección 9 del CCA); la comprobación no puede detectarlos. La pull request se bloquea después de la fusión.

La frase indica la versión del acuerdo y el SHA-256 de `CONTRIBUTOR_ASSIGNMENT.md` (con finales de línea LF), de modo que cada registro queda vinculado al
texto exacto. Si se modifica el acuerdo, se necesita una nueva versión, un nuevo hash en el flujo de trabajo y una nueva carpeta de firmas;
`RepositoryHygieneTests.The_cca_workflow_names_the_version_and_hash_of_the_agreement` falla en caso contrario. Aceptar una vez una versión que no ha cambiado
suele bastar para las pull requests posteriores, pero todas las pull requests deben superar la comprobación. El flujo de trabajo necesita el secreto
`PERSONAL_ACCESS_TOKEN` (un token de permisos detallados limitado al repositorio de firmas, *Contenido: lectura y escritura*) y se ejecuta con GitHub
Actions.

Las versiones anteriores del acuerdo se conservan en el repositorio byte a byte (`docs/legal/CONTRIBUTOR_ASSIGNMENT-1.0.md`), y sus
registros de aceptación, en su propia carpeta de firmas. Desde el CCA 1.1 (12 de diciembre de 2026; menciona la CISAL 1.1 en lugar de la 1.0
y no cambia nada más), la comprobación solo acepta la frase de la versión vigente: un autor que aceptó la 1.0 acepta la 1.1 una vez.

## Flujo de trabajo {#workflow}

- **Nadie envía cambios directamente a `main`**: ni los responsables de mantenimiento, ni la automatización, ni Dependabot. Cada cambio
  se realiza en una rama y se incorpora mediante una pull request a `main`. Los colaboradores trabajan en un fork; los responsables de
  mantenimiento envían sus ramas a este repositorio bajo `maintainer/…`, el único prefijo con el que el conjunto de reglas de ramas les
  permite crearlas ([configuración inicial](#one-time-setup)); Dependabot usa `dependabot/…`. Para cambios sustanciales, abra primero
  una incidencia.
- **Antes de la revisión, se ejecuta la verificación completa** sobre la rama fusionada con el estado actual de `main`: una compilación Release sin advertencias y las
  cuatro suites de pruebas (unitarias, de integración con PostgreSQL, bUnit y de extremo a extremo; [Pruebas](./testing.md)). GitHub Actions la ejecuta para cada
  pull request en Linux x64, Linux ARM y Windows (macOS también para los pushes a `main`, la puerta de publicación y las ejecuciones manuales),
  y la descripción de la pull request la resume: recuentos, repeticiones de pruebas que se sabe que fallan de forma intermitente
  ([política](./testing.md#flaky-tests)) y capturas de pantalla de los cambios de la interfaz en el tema claro.
- **La plantilla de pull request** (`.github/pull_request_template.md`) solicita un resumen, la verificación y la *Autoría y
  procedencia*: los autores, cualquier empresa empleadora o cliente que pueda poseer derechos, el material de terceros y el material procedente de herramientas externas. Sus
  casillas son meramente informativas; no constituyen una aceptación del CCA.
- **Un responsable de mantenimiento aprueba y fusiona** mediante commits de fusión (`--no-ff`); después se elimina la rama. Una pull request es una propuesta,
  no una contribución aceptada: sin el acuerdo o la autorización requeridos, los responsables de mantenimiento no la incorporan mediante merge, squash, rebase
  ni cherry-pick. Los nuevos commits o autores pueden requerir una nueva comprobación.
- **Las actualizaciones de dependencias** (Dependabot) se agrupan semanalmente por ecosistema (`.github/dependabot.yml`), se verifican como cualquier otro cambio y
  solo llegan a una versión estable tras pasar por una beta. Las actualizaciones de versión mayor se presentan en pull requests independientes y requieren una decisión explícita; las actualizaciones
  de acciones cambian los SHA de los commits fijados y las de imágenes base cambian los resúmenes criptográficos fijados, por lo que debe revisar sus diferencias.
- Los mensajes de commit están en inglés y describen el cambio.

### Configuración inicial {#setup}

1. Instale el SDK de .NET 11 (`global.json` fija 11.0.100 y acepta bandas de características 11.0 posteriores) y Git. Opcional: PostgreSQL con
   pgvector y Docker. Detalles: [Ejecutar desde Visual Studio](./visual-studio#prerequisites).
2. `dotnet tool restore && dotnet build ContextIndex.sln` (las advertencias se tratan como errores).
3. Ejecute las pruebas ([Pruebas](./testing.md#running-the-tests)).

### Directrices de código {#code-guidelines}

- Mantenga los módulos desacoplados: Core no tiene dependencias, los módulos dependen de los puertos de Core y la infraestructura los implementa
  ([Arquitectura](./architecture.md#project-dependencies)).
- Nunca escriba en los orígenes indexados; nunca presente relaciones inferidas como verificadas; mantenga las herramientas MCP en modo de solo lectura y con un uso eficiente de tokens.
- Cambios en analizadores: incremente la `Version` del analizador para que los documentos existentes se vuelvan a analizar, mantenga estables las claves de las entidades y añada pruebas con
  números de línea exactos y grado de certeza ([Analizadores y lenguajes](./analyzers.md)).
- Cambios en la base de datos: migraciones para ambos proveedores y el historial registrado ([Migraciones de bases de datos](./database-migrations.md)).
- Cabecera de licencia: todo archivo nuevo empieza con la cabecera de licencia. Active una vez el hook pre-commit versionado (`git config core.hooksPath scripts/git-hooks`) y cada commit la añade a los archivos preparados; a mano: `python3 tools/release/licence_headers.py --fix <paths>`. La comprobación de licencia (`LicenceHeaderTests` y CI) falla sin ella.
- Textos de la interfaz: en `SharedResource.resx` y en las ocho traducciones ([Localización](./localization.md)); los componentes de la interfaz siguen el
  [sistema de diseño](./design-system.md).
- La versión de cada paquete se encuentra en `Directory.Packages.props` (gestión centralizada de paquetes); las nuevas dependencias necesitan una licencia compatible y una
  entrada en `THIRD-PARTY-NOTICES.md`.
- Los cambios visibles para el usuario deben incluir una entrada en `CHANGELOG.md` bajo `## [Unreleased]` ([notas de la versión](#release-notes)).

## Versionado {#versioning}

ContextIndex sigue el [Versionado Semántico 2.0.0](https://semver.org). Una única versión identifica todo el producto: todos los ensamblados, la interfaz
web, la API HTTP, ambos transportes MCP, la CLI (el archivo y los paquetes de herramientas .NET) y la imagen de contenedor de una
compilación llevan la misma versión.

| Compilación | Versión | Canal | Cómo |
|---|---|---|---|
| Versión preliminar `vX.Y.Z-beta.N` / `-rc.N` (cualquier versión preliminar de SemVer), generada por el proceso Release | `X.Y.Z-beta.N` | `prerelease` | El proceso valida la versión y pasa `-p:ContextIndexReleaseVersion=X.Y.Z-beta.N`. |
| Versión estable `vX.Y.Z`, promovida a partir de una beta probada | `X.Y.Z` | `stable` | Se compila a partir del mismo commit que la beta probada con `-p:ContextIndexReleaseVersion=X.Y.Z`; es reproducible salvo por la versión. |
| Todo lo demás (compilaciones locales, CI, `docker build` a partir del código fuente) | `<prefix>-dev+<commit>` | `dev` | `ContextIndexVersionPrefix` en `Directory.Build.props` más el commit. |

- La única fuente de referencia es `Directory.Build.props` (`ContextIndexVersionPrefix`, la versión prevista para la siguiente publicación) y,
  para las versiones publicadas, la etiqueta. Solo el proceso Release establece `ContextIndexReleaseVersion`; una compilación local de un commit etiquetado sigue siendo una
  compilación de desarrollo. Las versiones de desarrollo son versiones preliminares de SemVer (`0.9.0-dev+f75f9a4244c8` se ordena antes que `0.9.0`), por lo que nunca pueden
  confundirse con una versión publicada. MSBuild rechaza un `ContextIndexReleaseVersion` que no tenga el formato `MAJOR.MINOR.PATCH[-PRERELEASE]`
  (`Directory.Build.targets`).
- El commit se obtiene mediante la compatibilidad con Source Link del SDK de .NET (`SourceRevisionId`, leído de `.git`). Las compilaciones sin `.git` (el contexto de
  compilación del contenedor lo excluye) pasan `-p:SourceRevisionId=<sha>`. Solo cuenta el `.git` del propio repositorio: un ZIP con el código fuente extraído dentro de
  otro repositorio Git se compila como `X.Y.Z-dev` sin commit.
- El proceso también pasa `ContextIndexBuildTimestamp` (la fecha y hora del commit, para que las recompilaciones sean reproducibles) y `ContextIndexRepository`
  (`owner/name`, utilizado por la comprobación opcional de actualizaciones). Las compilaciones de desarrollo muestran la fecha y hora del archivo del ensamblado, indicadas como «(file time)».
- `AssemblyVersion` es `MAJOR.0.0.0` para los ensamblados del producto; los ensamblados del contrato de plugins (`ContextIndex.Plugins.Sdk`,
  `ContextIndex.Core`) utilizan en su lugar la **versión de la API de plugins** (`ContextIndexPluginApiVersion`), de modo que los plugins siguen enlazándose entre las distintas
  versiones del producto. `FileVersion` es `MAJOR.MINOR.PATCH.0`; `InformationalVersion` es la versión SemVer completa con el commit.

En tiempo de ejecución, `ContextIndex.Core.Versioning.ProductInfo.Current` expone la versión, el canal, el commit, la fecha y hora de compilación y el repositorio:

| Superficie | Muestra |
|---|---|
| `contextindex --version` | Solo la versión (utilizable en scripts). |
| `contextindex version` | Versión, canal, commit, fecha y hora de compilación, entorno de ejecución y RID, versión de la API de plugins ([`info` y `version`](../cli/info.md)). |
| `contextindex info` | JSON con `version`, `channel`, `commit` y los datos de la instalación. |
| `GET /api/v1/health` | `version` |
| MCP `initialize` (stdio y HTTP) | `serverInfo.version` |
| Interfaz web | *Administración → Actualizaciones*, *Diagnóstico*, la tarjeta de la instancia en la barra lateral |
| Imagen de contenedor | Etiquetas OCI `org.opencontainers.image.version` y `.revision` |

Las pruebas de `tests/ContextIndex.UnitTests/Versioning`, `tests/ContextIndex.IntegrationTests/Versioning` y las pruebas del protocolo MCP comprueban
que todos estos valores coincidan.

### Plan de versiones {#version-plan}

| Etapa | Etiqueta | Versión | `ContextIndexVersionPrefix` |
|---|---|---|---|
| Ahora (compilaciones de desarrollo) | – | `0.9.0-dev+<commit>` | `0.9.0` |
| Primera versión pública (beta) | `v0.9.0-beta.1` | `0.9.0-beta.1` (canal `prerelease`) | se mantiene en `0.9.0` |
| Betas y versiones candidatas posteriores | `v0.9.0-beta.2`, `v0.9.0-rc.1` | `0.9.0-beta.2`, `0.9.0-rc.1` | se mantiene en `0.9.0` |
| Versión estable 0.9 | `v0.9.0`, promovida a partir de la beta o RC validada | `0.9.0` (canal `stable`) | se incrementa después (`0.9.1`, `0.10.0` o `1.0.0`) |
| Primera versión mayor estable | `v1.0.0`, promovida a partir de `v1.0.0-rc.N` | `1.0.0` | `1.0.0` antes de sus versiones preliminares |

- La etiqueta determina la versión publicada; el prefijo solo identifica las compilaciones de desarrollo. Mantenga el prefijo igual a `MAJOR.MINOR.PATCH` de
  la siguiente etiqueta e increméntelo una vez publicada esa versión.
- Las versiones preliminares solo reciben la etiqueta de imagen `X.Y.Z-PRE`; las etiquetas `X.Y` y `latest` solo avanzan con una versión estable.
- Mientras la versión mayor sea `0`, el producto es una beta pública: todavía pueden introducirse cambios incompatibles en una versión MINOR, que se señalan
  en el registro de cambios. `0.9.x` → `1.0.0` se considera una actualización de versión mayor en la comprobación de actualizaciones. La versión de la API de plugins (`1`) tiene sus propias reglas
 .

### Numeración de versiones {#release-numbering}

- **MAJOR**: cambios incompatibles en la API HTTP, las herramientas MCP, la configuración o la API de plugins; cambios que requieren una
  migración manual.
- **MINOR**: nuevas funciones; se permiten nuevas migraciones de esquema.
- **PATCH**: solo correcciones; una migración únicamente cuando corrija problemas de datos o de esquema.
- **Versiones preliminares** (`-alpha.N`, `-beta.N`, `-rc.N`) se publican en el canal de versiones preliminares; la comprobación de actualizaciones solo las ofrece a
  las instalaciones que hayan optado por ese canal.
- **Volver a versiones anteriores** no se admite una vez que una versión más reciente haya modificado un esquema ([Migraciones de bases de datos](./database-migrations.md#policy)).

## Versiones {#releases}

Las versiones son **etiquetas en `main`** (o en una rama de correcciones urgentes `release/X.Y`), nunca fusiones de una rama de versión, y solo se publican mediante el
**Flujo de publicación de versiones** (`.github/workflows/release.yml`) en tres fases con botones de aprobación. Una versión se publica primero como **beta**
`vX.Y.Z-beta.N`; cuando ha demostrado su fiabilidad, se **promueve** a la versión estable `vX.Y.Z`, compilada a partir del **mismo commit** con el número de versión
estable y probada de nuevo. Por tanto, una versión estable nunca contiene un cambio que no se haya distribuido y probado antes como beta.

Hasta que la [configuración inicial](#one-time-setup) habilite la publicación, cada ejecución del flujo es una ejecución de prueba.

```mermaid
flowchart LR
    start(["Run workflow<br/>action: prerelease<br/>version 0.9.0-beta.2"])
    subgraph test ["Stage test (automatic)"]
        direction TB
        plan["plan: version, commit, branch,<br/>CHANGELOG section"]
        build["CI on the commit, archives (4 RIDs),<br/>CLI tool packages, SBOMs,<br/>SHA256SUMS.txt + keyless signature,<br/>image: build, check, Trivy"]
        plan --> build
    end
    subgraph pre ["Stage prerelease (approval)"]
        prerel["tag v0.9.0-beta.2, image :0.9.0-beta.2,<br/>attestations, image signature, GitHub prerelease"]
    end
    start --> test -->|Approve| pre
    promote(["Run workflow<br/>action: promote<br/>version v0.9.0-beta.2"])
    subgraph test2 ["Stage test (automatic)"]
        direction TB
        verify["plan (CHANGELOG 0.9.0 required),<br/>verify the published beta"]
        rebuild["the beta's commit rebuilt as 0.9.0:<br/>CI, archives, CLI tool, SBOMs, image"]
        verify --> rebuild
    end
    subgraph rel ["Stage release (approval)"]
        stable["tag v0.9.0 on the SAME commit,<br/>image :0.9.0 (+ :0.9 :latest when newest),<br/>attestations, image signature, stable release"]
    end
    pre -.->|beta has proven itself| promote --> test2 -->|Approve| rel
```

| Fase | Entorno | Inicio | Permisos |
|---|---|---|---|
| test | `test` (sin revisores) | automáticamente | `contents: read` (la verificación también requiere `packages: read`, `attestations: read`; el trabajo de firma de `SHA256SUMS.txt` también requiere `id-token: write`) |
| prerelease | `prerelease` (revisores obligatorios) | después de **Aprobar** | `contents`, `packages`, `id-token`, `attestations: write` |
| release | `release` (revisores obligatorios) | después de **Aprobar** en una ejecución de *promote* independiente | los mismos |

La publicación solo se realiza cuando se cumplen **todas** estas condiciones; de lo contrario, la ejecución se detiene después de la fase de pruebas y es una **ejecución de prueba**: *Dry run* no está
marcada, la variable del repositorio `RELEASE_PUBLISHING_ENABLED` es `true` y uno de los revisores obligatorios aprueba el despliegue.

Una ejecución se inicia con **Ejecutar flujo de trabajo** en la pestaña Acciones (siempre para las betas y las promociones) o enviando una etiqueta de versión preliminar `vX.Y.Z-PRE`
(la etiqueta se reutiliza, no se crea). Las etiquetas estables nunca inician el flujo de trabajo; solo se crean mediante una promoción.

### Crear la versión de la documentación {#documentation-version}

La documentación existe una vez por versión menor (`0.9` para 0.9.0-beta.2, 0.9.0 y 0.9.1) y como *Próxima versión* para `main` ([Versiones](./documentation.md#versions)). Cree o actualice la versión de una publicación **en la solicitud de incorporación de cambios que añade sus notas de la versión**: en el primer paso de [Publicar una beta](#publishing-a-beta) y de [Promover una beta a estable](#promoting-a-beta-to-stable), y en la corrección de [Correcciones urgentes desde una rama de versión](#hotfixes). Así, el commit que compila el flujo de publicación lleva su propia documentación. Ejecute el comando sobre el commit que se publica (en una corrección urgente, sobre su rama `release/X.Y`, no sobre `main`):

```bash
cd docs-site
npm ci
npm run docs-version -- cut 0.9.0-beta.2   # creates the version 0.9 or updates it
npm run docs-version -- check
```

Incluya en el commit `versions.json`, `versioned_docs/`, `versioned_sidebars/`, `versioned_screenshots/` y las carpetas `version-0.9` de `i18n/`. Incluya también `docs-images.config.json`: el comando anota en él la etiqueta del repositorio de imágenes que muestra la versión (la de *Próxima versión* o `--images-tag <tag>`). Esa etiqueta debe existir antes de compilar el sitio y nunca se mueve, para que las imágenes sigan disponibles para esta versión. El icono de ayuda de una compilación de versión publicada abre `docs/0.9/…` y el de una compilación de desarrollo `docs/next/…`.

### Publicar una beta {#publishing-a-beta}

1. **Notas de la versión.** En una solicitud de incorporación de cambios a `main`, mueva las entradas de `## [Unreleased]` de `CHANGELOG.md` a
   `## [0.9.0-beta.2] - YYYY-MM-DD`, con `### Highlights` en primer lugar; destaque las migraciones y los pasos manuales de actualización. Fusione la solicitud.
2. **Inicie el flujo de publicación**: *Acciones → Release pipeline → Ejecutar flujo de trabajo* con *Usar flujo de trabajo de* `main` (o `release/X.Y` para una corrección urgente),
   *action* `prerelease`, *version* `0.9.0-beta.2`, *commit* vacío (el último commit de la rama) o un commit anterior de esa rama, y *Dry run*
   sin marcar. La ejecución aparece como «Prerelease 0.9.0-beta.2».
3. **La fase test se ejecuta automáticamente**: el plan; toda la CI sobre ese commit; los archivos de distribución autocontenidos de las cuatro plataformas, del servidor y del agente cliente (cada uno debe
   indicar la versión);; los paquetes de la CLI como herramienta de .NET (trabajo *Test · CLI .NET tool packages*: se empaquetan, se comprueban mediante
   `scripts/release/check-cli-tool-packages.py`, se instalan únicamente a partir de estos paquetes y se ejecutan); las SBOM en formato SPDX; la imagen de contenedor (se compila, se comprueban la versión y el uso de un usuario no root, y se analiza con
   Trivy; los hallazgos corregibles de gravedad alta o crítica provocan un fallo). A continuación, se genera `SHA256SUMS.txt` para todos los artefactos, se comprueba que enumere exactamente
   la versión completa (`scripts/release/check-checksums.py`), se firma sin clave con cosign (`SHA256SUMS.txt.sigstore.json`) y se
   verifica la firma de inmediato ([Sumas de comprobación y firmas](#checksums-and-signatures)). Los archivos, el archivo de sumas de comprobación y su firma
   se suben como artefactos de la ejecución; posteriormente se publican exactamente estos archivos. Nada más sale de la ejecución (la firma se registra en
   el registro público de transparencia de Sigstore).
4. **Revise** el resumen de la ejecución (el plan de publicación y las notas exactas de la versión), los trabajos, la tabla de Trivy y los artefactos.
5. **Aprobar**: *Revisar despliegues* → marque **prerelease** → **Aprobar y desplegar**. *Rechazar* finaliza la ejecución; no se publica nada.
6. **La fase prerelease** vuelve a comprobar los artefactos con el `SHA256SUMS.txt` firmado de la fase de pruebas y verifica su firma,
   certifica la procedencia de compilación de cada artefacto, crea la etiqueta anotada en el commit probado (o reutiliza una etiqueta enviada), envía la
   imagen para varias arquitecturas `ghcr.io/<owner>/contextindex:0.9.0-beta.2` (nunca `latest` ni `0.9`) a partir de la caché de compilación de la fase de pruebas, comprueba
   que indique la versión y se ejecute como usuario no root, certifica su procedencia, la firma por digest (cosign, sin clave), verifica esa firma y
   publica la versión preliminar de GitHub: se crea como borrador, sus artefactos adjuntos se descargan de nuevo y se comprueban con `SHA256SUMS.txt`,
   y solo se publica cuando coinciden, con las notas (lo más destacado en primer lugar) y los comandos de verificación.

El prefijo de `Directory.Build.props` se mantiene (`0.9.0` abarca todas las versiones `v0.9.0-*` y `v0.9.0`; el plan avisa cuando no coincide).

### Promover una beta a estable {#promoting-a-beta-to-stable}

1. **Notas de la versión estable (obligatorias).** En una solicitud de incorporación de cambios a la rama, añada `## [0.9.0] - YYYY-MM-DD`, con lo más destacado en primer lugar; puede
   resumir las betas. El plan falla si falta esta sección.
2. **Inicie la promoción**: *Ejecutar flujo de trabajo* desde `main` (o la rama `release/X.Y` de la beta), *action* `promote`, *version*
   `v0.9.0-beta.2` (la etiqueta de la beta).
3. **La fase test verifica la beta y después vuelve a compilarla y probarla.** La beta existe y es una versión preliminar publicada, su commit está en la rama,
   `v0.9.0` aún no existe (o apunta al mismo commit tras una ejecución fallida), la sección `## [0.9.0]` existe, los artefactos de la beta están
   completos y coinciden con su `SHA256SUMS.txt`, cuya firma de Sigstore corresponde a este flujo de publicación, cada artefacto tiene una certificación válida de procedencia de compilación
   de este repositorio y el digest de la imagen registrado en la versión beta está firmado por este flujo de publicación y también tiene su
   certificación. A continuación, el commit de la beta se vuelve a compilar como `0.9.0` y se prueba exactamente igual que una beta, incluido un nuevo
   `SHA256SUMS.txt` firmado.
4. **Apruebe** el despliegue en **release**.
5. **La fase release** crea la etiqueta `v0.9.0` en el **mismo commit**, publica exactamente los archivos compilados en esta ejecución (con el `SHA256SUMS.txt` y
   la firma de la fase de pruebas de esta ejecución, comprobados de nuevo), envía la imagen como `0.9.0` (además de `0.9` cuando es la versión `0.9.x` más reciente y
   `latest` cuando es la versión estable más reciente), la comprueba, certifica su procedencia, la firma y la verifica, y publica la versión estable (primero como borrador,
   con los artefactos adjuntos comprobados). Solo pasa a ser la *Versión más reciente* del repositorio cuando es la versión estable más reciente.
6. **Después**, aumente `ContextIndexVersionPrefix` a la siguiente versión prevista (mediante una solicitud de incorporación de cambios).

Todos los programas de una versión promovida indican la versión estable (`--version`, la interfaz de usuario, `/api/v1/health`, `serverInfo.version` de MCP, la
etiqueta de la imagen y los nombres de los archivos de distribución `contextindex-0.9.0-<rid>.*`). Las notas de la versión de la aplicación proceden del `CHANGELOG.md` de ese commit; la
versión de GitHub muestra la nueva sección `## [0.9.0]` e identifica la beta cuyo commit se ha compilado.

### Correcciones urgentes desde una rama de versión {#hotfixes}

1. Cree `release/0.9` una sola vez a partir de la etiqueta estable `v0.9.0` (nombres de rama `release/X.Y`; el flujo de publicación solo acepta versiones `X.Y.*`
   de esa rama).
2. Aplique la corrección mediante una solicitud de incorporación de cambios a `release/0.9`, incluyendo `ContextIndexVersionPrefix` `0.9.1` y una sección `## [0.9.1-beta.1] - YYYY-MM-DD`.
   Lleve la corrección a `main` mediante una segunda solicitud de incorporación de cambios.
3. Beta: *Ejecutar flujo de trabajo* desde `release/0.9`, `prerelease`, `0.9.1-beta.1`; apruebe el despliegue.
4. Estable: *Ejecutar flujo de trabajo* desde `release/0.9`, `promote`, `v0.9.1-beta.1`; apruebe el despliegue. `0.9` pasa a apuntar a `0.9.1`; `latest` solo si `0.9.1` es
   la versión estable más reciente de todas.

El flujo de publicación siempre exige una beta, también para las correcciones urgentes. Una rama `release/X.Y` conserva el flujo de trabajo y los scripts de publicación existentes cuando
se creó.

### Reglas que impone el flujo de publicación {#rules-the-pipeline-enforces}

| Regla | Dónde |
|---|---|
| La versión sigue SemVer `MAJOR.MINOR.PATCH[-PRERELEASE]`, sin metadatos de compilación | `scripts/release/validate-tag.sh` |
| Una ejecución de *prerelease* solo acepta una versión preliminar; las versiones estables solo proceden de *promote* | `scripts/release/plan.sh` |
| Las versiones proceden de `main` o de `release/X.Y` con un `X.Y` coincidente, y el commit está en esa rama | `plan.sh`, las reglas de despliegue de los entornos |
| Una etiqueta existente nunca se mueve; al repetir una ejecución, se continúa con el commit de la etiqueta | `plan.sh`, `create-tag.sh` |
| No se permite una versión preliminar de una versión ya publicada | `plan.sh` |
| El commit promovido es el commit de la beta | `plan.sh` |
| Una versión preliminar necesita su sección `## [X.Y.Z-PRE]` en el `CHANGELOG.md` del commit; una promoción necesita una sección `## [X.Y.Z]` en el último commit de la rama | `plan.sh` |
| `latest`, `X.Y` y *Versión más reciente* solo se actualizan para la versión más reciente (según el orden de versiones) | `plan.sh`, `github-release.sh` |
| La sección del registro de cambios no está vacía y comienza con `### Highlights` cuando contiene aspectos destacados | `scripts/release/changelog-notes.sh` |
| Una versión publicada en GitHub nunca se modifica; el borrador de una ejecución fallida se sustituye | `scripts/release/github-release.sh` |
| Solo se promueve una beta publicada cuyos artefactos e imagen incluyan las sumas de comprobación, las firmas y la procedencia de compilación de este repositorio | *Test · verify the beta* |
| `SHA256SUMS.txt` enumera todos los artefactos con su SHA-256, sin que falte ni sobre ninguno, y la versión está completa (4 archivos de distribución, 4 archivos del agente cliente, paquete del SDK, paquetes de la herramienta CLI y una SBOM para cada uno) | `scripts/release/check-checksums.py`: en la fase de pruebas, de nuevo en el trabajo de publicación, sobre los artefactos adjuntos del borrador antes de publicarlo (`github-release.sh`) y sobre la beta antes de una promoción |
| `SHA256SUMS.txt` y la imagen (por digest) se firman sin clave y se verifican en la misma ejecución con la identidad que comprueban los usuarios; una firma incorrecta hace fallar la ejecución antes de que se publique nada | `scripts/release/sigstore.sh`, *Test · SHA256SUMS.txt and its keyless signature*, los trabajos de publicación |
| Todos los programas, paquetes e imágenes compilados indican la versión que se publica | `build-artifact.sh`, los trabajos del SDK y de la imagen |
| Una sola publicación simultánea por etiqueta | `concurrency` del flujo de trabajo y del trabajo |

`scripts/release/self-test.sh` (ejecutado por la CI) prueba estos scripts con un repositorio Git temporal y un sustituto de `gh`: también comprueba las sumas de
comprobación (una carpeta de versión completa supera la prueba; un artefacto modificado, adicional o ausente, un paquete de firma ausente o no válido, una versión incompleta
y cualquier `SHA256SUMS.txt` mal formado fallan), la identidad de firma (referencias del flujo de trabajo aceptadas y rechazadas) y que nunca se publique un borrador cuyos
artefactos adjuntos difieran de los firmados.

| En una ejecución de prueba | |
|---|---|
| **se ejecutan** | todas las compilaciones y pruebas de la fase de pruebas; `SHA256SUMS.txt` y la comprobación de integridad del conjunto; la firma sin clave de `SHA256SUMS.txt` y su verificación (también que un archivo modificado provoque un fallo). El archivo de sumas de comprobación y su paquete de firma son artefactos de la ejecución (`integrity`); la firma se registra en el registro público de transparencia de Sigstore con el repositorio, el flujo de trabajo y la referencia, lo cual es intencionado. |
| **se omiten** (publican contenido) | las certificaciones de procedencia de compilación, el envío de la imagen, la firma de la imagen y su verificación, la etiqueta, la versión de GitHub y la comprobación de sus artefactos adjuntos |

### Ejecuciones de prueba {#dry-runs}

En GitHub: *Ejecutar flujo de trabajo* con **Dry run** marcado ejecuta toda la fase de pruebas y se detiene; hasta que `RELEASE_PUBLISHING_ENABLED` sea `true`, todas las
ejecuciones son de prueba. En local, nada sale del equipo:

```bash
scripts/release/validate-tag.sh v0.9.0-beta.2
scripts/release/plan.sh prerelease 0.9.0-beta.2 main          # needs origin/main; RELEASE_REMOTE= uses local branches
scripts/release/plan.sh promote v0.9.0-beta.2 main            # needs the beta tag and a [0.9.0] section on main
scripts/release/changelog-notes.sh Unreleased                 # or a version
scripts/release/build-artifact.sh 1.2.3-local.1 <rid> dist    # any valid version
scripts/release/checksums.sh dist                             # writes SHA256SUMS.txt
python3 scripts/release/check-checksums.py dist [--version 1.2.3-local.1]   # listed, matching, nothing extra (and complete)
scripts/release/sigstore.sh identity <owner>/<repo>           # the certificate identity the signatures are verified with
scripts/release/self-test.sh
python3 scripts/ci/check-workflows.py
docker buildx build -f docker/Dockerfile --platform linux/amd64 --build-arg CONTEXTINDEX_RELEASE_VERSION=1.2.3-local.1 -t contextindex:local .
```

Al compilar una versión de prueba, esta se escribe en las carpetas compartidas `bin` y `obj`; ejecute un `dotnet build` normal después.

### Notas de la versión {#release-notes}

`CHANGELOG.md` sigue [Keep a Changelog](https://keepachangelog.com/en/1.1.0/): un encabezado `## [X.Y.Z(-PRE)] - YYYY-MM-DD` por versión
(`## [Unreleased]` para el trabajo en curso), con secciones `### Added`, `### Changed`, `### Deprecated`, `### Removed`, `### Fixed` y
`### Security` formadas por elementos de lista `-`, redactados para desarrolladores y administradores. Una sección `### Security` no vacía marca la
versión como una versión de seguridad en la comprobación de actualizaciones: la notificación de actualización de los administradores se convierte en una advertencia
([Actualizaciones](../administration/updates#security-releases)). Utilícela solo para correcciones de seguridad reales, para que la advertencia conserve su significado.

Cada versión puede tener una sección **`### Highlights`**, justo debajo del encabezado de la versión (el flujo de publicación la rechaza en cualquier otra ubicación):

- Entre 3 y 10 puntos en lenguaje sencillo para las personas que usan ContextIndex: qué pueden hacer ahora y qué ha mejorado. Sin nombres de clases, claves
  de configuración, endpoints ni migraciones; una o dos frases por punto.
- Solo cambios visibles para el usuario. Únicamente Markdown en línea (negrita, cursiva, código y enlaces http(s)); sin HTML ni imágenes.
- Siga añadiendo aspectos destacados a `[Unreleased]` mientras trabaja; se trasladan con la versión cuando esta se prepara para su publicación.

Las notas aparecen en la versión de GitHub (`changelog-notes.sh` junto con `release-body.sh`, que añade la etiqueta y el digest de la imagen y los
comandos de verificación), en la aplicación (*Notas de la versión*, `/release-notes`, a partir del `CHANGELOG.md` integrado en `ContextIndex.Web`, por lo que funciona
sin conexión; [Notas de la versión](../user-guide/release-notes.mdx)) y en *Administración → Actualizaciones* para las versiones más recientes. El analizador
(`ContextIndex.Core.Versioning.ChangelogParser`) es tolerante; `ChangelogParserTests` comprueba que el `CHANGELOG.md` del repositorio se analice
sin advertencias y que `[0.9.0-beta.1]` comience con entre 3 y 10 aspectos destacados.

Para la primera beta, revisa las notas de `0.9.0-beta.1` y ejecuta el flujo de prelanzamiento en el commit revisado de `main` con **Dry run** activado. Cuando pasen todas las comprobaciones, vuelve a ejecutarlo en el mismo commit con la publicación habilitada y aprueba la etapa protegida. El flujo crea la etiqueta `v0.9.0-beta.1`. Verifica las sumas de comprobación, la firma y la procedencia de las descargas. Inicia el servidor web extraído y la imagen publicada identificada por su digest. Activa `REQUIRE_BUILD_ATTESTATION=true` en producción cuando el diagnóstico de administrador indique `official` en ambos casos.

### Artefactos de la versión {#release-artifacts}

| Artefacto | Contenido |
|---|---|
| `contextindex-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | `web/` (host web), `cli/` (CLI y MCP mediante stdio), `LICENSE.md`, `THIRD-PARTY-NOTICES.md`, `README.md`, `CHANGELOG.md`, `VERSION`. Autocontenido (no requiere instalar .NET), sin empaquetar en un único archivo. |
| `contextindex-agent-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | El [agente cliente](../installation/client-agent): `contextindex-agent` (`.exe` en Windows), un único ejecutable autocontenido y recortado, con `README.md`, `LICENSE.md`, `THIRD-PARTY-NOTICES.md` y `VERSION` (`scripts/release/build-agent-artifact.sh`, generado por el trabajo de los archivos de distribución, que comprueba la versión que indica). `/account/agent` enlaza a estos nombres. |
| `contextindex-agent-<version>-osx-arm64.pkg`, `contextindex-agent-<version>-<rid>.deb` / `.rpm` (linux-x64, linux-arm64) | Los paquetes de instalación del agente cliente ([Paquetes del agente cliente para macOS y Linux](../installation/client-agent-macos-linux)), generados por el trabajo de los instaladores a partir del archivo de distribución del agente de su plataforma (`scripts/release/package-agent-pkg.sh`, `package-agent-deb.sh`, `package-agent-rpm.sh`) y probados por `installer-agent-pkg.yml`, `installer-agent-deb.yml` e `installer-agent-rpm.yml`. |
| `ContextIndex.Cli.<version>.nupkg` + `ContextIndex.Cli.<rid>.<version>.nupkg` | La CLI como herramienta de .NET (comando `contextindex`): un paquete de referencia más un paquete dependiente del framework por RID (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`), con solo las bibliotecas nativas de esa plataforma (unos 32 MB cada uno; un paquete independiente de la plataforma incluiría las bibliotecas nativas de todas las plataformas, unos 230 MB). Sin apphost: se ejecuta con `dotnet contextindex.dll`. Se instala con `dotnet tool install -g ContextIndex.Cli --version <version> --source <folder>` ([Referencia de la CLI](../cli/index.md#net-tool)); no está en nuget.org. |
| `*.spdx.json` | SBOM en formato SPDX 2.3 de cada archivo de distribución y paquete. |
| `SHA256SUMS.txt` | SHA-256 de cada artefacto (formato `sha256sum`, ordenado); `scripts/release/check-checksums.py` comprueba que enumere exactamente los archivos adjuntos. |
| `SHA256SUMS.txt.sigstore.json` | La firma sin clave de Sigstore de `SHA256SUMS.txt` (paquete de cosign: firma, certificado y entrada del registro de transparencia). |
| `ghcr.io/<owner>/contextindex:<version>` | linux/amd64 y linux/arm64; SBOM y procedencia de BuildKit, certificación de procedencia de GitHub y firma de cosign por digest. |



La guía del usuario, con comandos para Windows, macOS y Linux, SmartScreen y Gatekeeper, la herramienta de .NET y Docker, está en
[Verificar una descarga](../installation/verify-download); el cuerpo de cada versión repite los comandos con el digest de la imagen. Para los responsables de mantenimiento:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify contextindex-1.2.3-linux-x64.tar.gz --repo <owner>/<repo>
gh attestation verify oci://ghcr.io/<owner>/contextindex:1.2.3 --repo <owner>/<repo>
cosign verify ghcr.io/<owner>/contextindex@sha256:<digest> \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

Los binarios de `osx-arm64` tienen una firma ad hoc, pero no están notarizados; los binarios de Windows no tienen firma Authenticode. Ambas son limitaciones
documentadas (no se utiliza firma de código de pago; en su lugar se utilizan sumas de comprobación y firmas sin clave).

### Sumas de comprobación y firmas {#checksums-and-signatures}

- **Un archivo de sumas de comprobación, una firma.** La fase de pruebas genera `SHA256SUMS.txt` (`scripts/release/checksums.sh`) para todos los artefactos: los cuatro
  archivos de distribución, los cuatro archivos del agente cliente, los paquetes de la herramienta CLI y sus SBOM. `scripts/release/check-checksums.py --version <version>`
  exige exactamente ese conjunto: todos los archivos enumerados con un SHA-256 coincidente, ningún archivo sin una línea, ninguna línea sin un archivo y nada que
  no forme parte de la versión. cosign firma el archivo de sumas de comprobación (`cosign sign-blob --yes --bundle SHA256SUMS.txt.sigstore.json`); una sola firma
  abarca todos los archivos enumerados.
- **Sin clave.** cosign obtiene un certificado de corta duración de Fulcio de Sigstore para el token OIDC de GitHub del trabajo; no hay ninguna clave que almacenar,
  rotar o que pueda filtrarse, y la firma se registra en el registro público Rekor. El certificado identifica el flujo de trabajo en la referencia desde la que se inició la
  ejecución. Las publicaciones de versiones se inician desde `main`, una rama `release/X.Y` (*Ejecutar flujo de trabajo*) o una etiqueta de versión preliminar enviada, por lo que la identidad que comprueban los usuarios
  es la expresión regular de `scripts/release/sigstore.sh identity` (para este repositorio:
  `^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$`)
  con el emisor `https://token.actions.githubusercontent.com`. Una identidad restringida a `refs/tags/v…` rechazaría todas las publicaciones de versiones
  iniciadas con *Ejecutar flujo de trabajo*, que se ejecuta en una rama. Antes de firmar, el trabajo comprueba que su propia identidad (`GITHUB_WORKFLOW_REF`)
  coincida con esa expresión.
- **Verificación en la misma ejecución.** Justo después de firmar, la fase de pruebas verifica el paquete de firma con esa identidad y el commit de la ejecución
  (`--certificate-github-workflow-sha`) y comprueba que un `SHA256SUMS.txt` modificado provoque un fallo. El trabajo de publicación comprueba los
  artefactos descargados y vuelve a verificar la firma antes de certificar o etiquetar nada, firma la imagen enviada por digest (`cosign sign --yes
  <image>@sha256:<digest>`, nunca una etiqueta) y la verifica con `cosign verify`, y `scripts/release/github-release.sh` solo publica el borrador
  cuando sus artefactos adjuntos coinciden byte por byte con el archivo de sumas de comprobación firmado. Cualquier fallo detiene la ejecución; no se publica nada.
- **Herramientas.** `sigstore/cosign-installer` (fijado por SHA de commit, instala cosign 3.x y comprueba su suma de comprobación);
  `actions/attest-build-provenance` para las certificaciones de GitHub (solo en los trabajos de publicación).

### Embeddings en GPU en los archivos de versión {#gpu-embeddings-in-the-release-archives}

Qué incluye cada archivo comprimido (decisión del propietario: embeddings en GPU siempre que funcionen sin instalaciones adicionales):

| Archivo comprimido | ONNX Runtime | Embeddings en GPU |
|---|---|---|
| `win-x64` (y `win-arm64` cuando se compila) | Compilación de DirectML, 1.24.4 (`-p:ContextIndexDirectML=true`, también el valor predeterminado de toda compilación en Windows) | DirectML en cualquier GPU DirectX 12. Windows 11 incluye una versión suficientemente reciente de `DirectML.dll`; en Windows 10 (y versiones anteriores de Windows 11) se puede instalar el redistribuible de Microsoft desde la pestaña Hardware. |
| `osx-arm64` | Paquete para CPU, 1.32 (contiene el proveedor de ejecución CoreML) | CoreML (*GPU de Apple / Neural Engine*), solo cuando lo elige un administrador; **aún no se ha verificado en hardware real**, ante cualquier fallo se recurre a la CPU. |
| `linux-x64`, la imagen de contenedor para `linux/amd64` | El núcleo y su biblioteca de puente de proveedores (`libonnxruntime.so`, `libonnxruntime_providers_shared.so`) de la compilación con soporte CUDA, 1.32.0 (`Microsoft.ML.OnnxRuntime.Gpu.Linux`, `-p:ContextIndexOnnxGpuCore=true`, el valor predeterminado en Linux x64); no se distribuyen los proveedores CUDA ni TensorRT de ese paquete ni ninguna biblioteca CUDA | CUDA mediante el plugin de aceleración NVIDIA, que descarga el proveedor CUDA y el runtime de CUDA cuando un administrador lo pide y empareja el proveedor con este núcleo. Sin el plugin o sin una GPU NVIDIA, los mismos archivos se ejecutan en la CPU (el núcleo no depende de ninguna biblioteca CUDA). |
| `linux-arm64`, la imagen de contenedor para `linux/arm64` | Paquete de CPU, 1.32 (no existe un paquete de núcleo con GPU para arm64) | Ninguno: no hay una compilación CUDA de ONNX Runtime para Linux arm64 con la que emparejar un plugin. |
| Paquetes de herramientas .NET de la CLI | Paquete para CPU, 1.32 | Ninguno (paquetes independientes del RID). |

**Por qué el núcleo debe ser de la compilación con soporte CUDA.** Un proveedor de ejecución de un fabricante, como el proveedor CUDA del plugin de NVIDIA, es una biblioteca de *puente de proveedores*: llama de vuelta al núcleo de ONNX Runtime del host mediante una tabla que solo un núcleo de la misma configuración de compilación dispone de la misma manera. El núcleo 1.32.0 del paquete de CPU y el núcleo 1.32.0 de `Microsoft.ML.OnnxRuntime.Gpu.Linux` tienen la misma versión, pero no la misma compilación (el segundo exporta además `OrtSessionOptionsAppendExecutionProvider_CUDA` y `OrtSessionOptionsAppendExecutionProvider_Tensorrt`, y su `libonnxruntime_providers_shared.so` tiene otro contenido). Con el núcleo del paquete de CPU, el servidor terminó con un fallo de acceso a memoria (SIGSEGV) en la primera sesión CUDA (reproducido en una máquina con dos GPU Tesla T4, 2026-12-02); con el otro par, la misma ejecución genera los embeddings en la GPU. El par ocupa 3,2 MB más que el del paquete de CPU, tiene las mismas dependencias (solo las bibliotecas de runtime de C y C++, ninguna biblioteca CUDA: `readelf -d`), arranca en una máquina sin GPU NVIDIA y ejecuta sesiones de CPU como la compilación de CPU (lo comprueban `OnnxRuntimeCoreTests` y la autoprueba de la release).

`scripts/release/onnx-flavor.sh <rid>` decide (`directml` para `win-*`, `gpu-core` para `linux-x64`, `cpu` en el resto); `build-artifact.sh` pasa `-p:ContextIndexDirectML=true|false` y `-p:ContextIndexOnnxGpuCore=true|false` (siempre de forma explícita: los valores predeterminados de la compilación dependen de la máquina que compila, no del identificador de runtime del archivo, y una restauración no ve el identificador de runtime) y después ejecuta `scripts/release/check-onnx-runtime.sh`, que hace fallar la compilación cuando `web/` o `cli/` contiene la otra compilación de la biblioteca nativa, cuando alguna `DirectML*.dll` forma parte del archivo, cuando un archivo de Linux incluye un proveedor CUDA o TensorRT o una biblioteca CUDA, cuando el núcleo de Linux x64 no exporta `OrtSessionOptionsAppendExecutionProvider_CUDA` (es el núcleo del paquete de CPU), depende de una biblioteca CUDA o le falta su `libonnxruntime_providers_shared.so`. El Dockerfile ejecuta la misma comprobación sobre las carpetas publicadas de la imagen. `CONTEXTINDEX_DIRECTML` en el entorno de `build-artifact.sh`: `auto` (predeterminado; lo que establece `release.yml`), `true` (lo mismo) o `false` (la compilación de CPU también para `win-*`, por ejemplo un archivo local para desarrolladores). `CONTEXTINDEX_ONNX_GPU_CORE`: `auto` (predeterminado), `true` (lo mismo) o `false` (el núcleo del paquete de CPU también para `linux-x64`, para un archivo que nunca recibirá el plugin de NVIDIA). `scripts/release/self-test.sh` cubre ambos scripts.

**Las compilaciones desde el código fuente siguen la misma división** (`Directory.Build.props`): una compilación en Windows (`dotnet build`, `dotnet run`, `dotnet test`, Aspire, Visual Studio) y una compilación para un identificador de runtime `win-*` usan la compilación DirectML; una compilación en Linux x64 y una compilación para `linux-x64` usan el núcleo con soporte CUDA (`ContextIndexOnnxGpuCore`, de modo que una compilación de desarrollo lleva los mismos archivos que la release; `-p:ContextIndexOnnxGpuCore=false` le da el núcleo del paquete de CPU; la primera restauración descarga el paquete de 246 MB, del que solo se copian los dos archivos del núcleo); cualquier otra compilación usa la compilación de CPU. La CPU sigue funcionando a través de la compilación DirectML y del núcleo con soporte CUDA, así que una máquina sin una GPU utilizable genera los embeddings en la CPU como antes. `-p:ContextIndexDirectML=false` cambia una compilación de Windows a la compilación de CPU; una compilación para Linux o macOS hecha en Windows también lo necesita, y una compilación para `linux-x64` hecha en Windows necesita además `-p:ContextIndexOnnxGpuCore=true` (las bibliotecas se restauran sin el identificador de runtime; una compilación así se detiene con esa indicación en lugar de producir un archivo sin ONNX Runtime nativo). El código se compila con ambas versiones de ONNX Runtime (1.24.4 y 1.32).

**`DirectML.dll` nunca se distribuye.** El redistribuible (`Microsoft.AI.DirectML`, 18.5 MB por arquitectura) no tiene licencia MIT
(`THIRD-PARTY-NOTICES.md` en el repositorio); se referencia con `ExcludeAssets="all"` únicamente para que NuGet no lo copie.
ONNX Runtime carga `DirectML.dll` por nombre cuando crea la primera sesión de DirectML, por lo que se utiliza la copia del propio Windows, a menos que ya se haya cargado un módulo con
ese nombre.

**Versión mínima de DirectML: 1.14.0**, determinada con ONNX Runtime 1.24.4 en los modelos del catálogo: las versiones de 1.9.0 a 1.13.1 crean la sesión, pero fallan
en la primera inferencia (`LayerNormalization`: `E_INVALIDARG`); 1.14.0, 1.14.1, 1.15.0 y la versión 1.15.6 incluida en Windows 11 funcionan. Windows 10 incluye
DirectML 1.0/1.1; Windows 11 21H2, 1.4. La pestaña Hardware lee la versión de la DLL que se utilizaría y muestra `directml-outdated` si es inferior a
1.14.0: las GPU aparecen en la lista, pero no se pueden elegir, y el modelo se ejecuta en la CPU.

**Windows 10: el redistribuible, instalado en tiempo de ejecución** ([guía del usuario](../user-guide/models-and-embeddings#directml-on-windows-10)):

1. *Descargar* (`POST /api/v1/admin/embedding-hardware/directml/download`, con registro de auditoría `embedding-hardware.directml-downloaded`): el paquete
   `Microsoft.AI.DirectML` 1.15.4 (la versión con la que se compila ONNX Runtime 1.24.4, unos 193 MB) procede del origen de NuGet
   (`ContextIndex:Embeddings:DirectMlFeed`, nuget.org de forma predeterminada; una réplica interna, o `off`). Su SHA-512 se lee de la entrada del catálogo del origen
   (en nuget.org también debe coincidir con el hash fijado), se calcula el hash de la descarga mientras se escribe y se elimina si no coincide.
   La licencia se lee del paquete y se devuelve junto con su SHA-256; el paquete queda a la espera en `<data>/native/directml/download`.
2. *Instalar* (`POST …/directml/install` con `licenseAccepted` y el `licenseSha256` que se mostró; con registro de auditoría
   `embedding-hardware.directml-installed`): se vuelve a calcular el hash del paquete, solo se extraen `bin/<arch>-win/DirectML.dll` y la licencia
   en `<data>/native/directml/1.15.4` junto con un `install.json`, y la DLL se carga mediante su ruta completa. Los embeddings en GPU funcionan entonces sin
   reiniciar, a menos que antes se haya cargado otra versión de DirectML en el proceso.
3. *Quitar* (`DELETE …/directml`, con registro de auditoría `embedding-hardware.directml-removed`): lo elimina junto con cualquier descarga en espera; una copia cargada se
   elimina en el siguiente inicio.

No cambia nada fuera del directorio de datos, el paquete se verifica con el catálogo, la licencia es la del paquete verificado
y se acepta mediante su hash, y ante cualquier fallo de la GPU se sigue recurriendo a la CPU.

Mediciones en un portátil (Ryzen AI 9 HX 370, RTX 5080 Laptop GPU, Radeon 890M; había otros programas en ejecución):

| | Compilación para CPU (1.32.0) | Compilación de DirectML (1.24.4) |
|---|---|---|
| `onnxruntime.dll` (win-x64) | 20.6 MB | 17.3 MB (sin descarga adicional en Windows 11) |
| Modelo int8 en la CPU | 50–55 fragmentos/s | 46–50 fragmentos/s |
| Modelo fp16 en la CPU | 25–32 fragmentos/s | 25–26 fragmentos/s |
| Modelo int8 en la RTX 5080 | – | 146–160 fragmentos/s (se puede seleccionar, con una advertencia) |
| Modelo fp16 en la RTX 5080 | – | 320–470 fragmentos/s |
| Modelo int8 en la Radeon 890M | – | 12–13 fragmentos/s (se puede seleccionar, con una advertencia) |
| Modelo fp16 en la Radeon 890M | – | la GPU se reinicia (`887A0006`); **deshabilitado**: los modelos de media precisión nunca se asignan a una GPU integrada utilizada a través de DirectML |

Los inconvenientes restantes: ONNX Runtime 1.24.4 es la última versión con DirectML, por lo que Windows se mantiene en ella mientras las demás plataformas avanzan (la CI ejecuta
las pruebas de Windows en la compilación de DirectML y compila allí la compilación solo para CPU); y CoreML no se ha probado (se ofrece como un único dispositivo, nunca se elige
automáticamente, se marca como `coreml-unverified` en la interfaz de usuario y la API, y se recurre a la CPU ante cualquier fallo).

**Comprobación local de la compilación de DirectML** (Windows, donde es la compilación predeterminada):

```bash
dotnet build ContextIndex.sln -c Release                                          # the DirectML build on Windows; 0 warnings expected
export CONTEXTINDEX_TEST_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small"
export CONTEXTINDEX_TEST_FP16_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small-fp16"
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build      # GPU equivalence and fallback tests run on a real GPU
CONTEXTINDEX_TEST_DIRECTML_REDIST=1 dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build \
  -- --filter-class "*DirectMlRedistributableHardwareTests"                         # alone: the redistributable from the NuGet cache
CONTEXTINDEX_DIRECTML=auto scripts/release/build-artifact.sh dev win-x64 dist     # the archive as released (checks onnxruntime.dll)
dotnet build ContextIndex.sln -c Release -p:ContextIndexDirectML=false       # the CPU-only build (what Linux and macOS get), 0 warnings
```

Alternativas comprobadas: el proveedor de ejecución del plugin WebGPU (versión preliminar; en el equipo de las mediciones terminó el proceso al crear una sesión
para el modelo fp16; conviene volver a probarlo cuando deje de ser una versión preliminar, también permitiría utilizar una GPU en Linux sin CUDA), CUDA/TensorRT (varios cientos de
MB y CUDA/cuDNN instalados por el usuario) y Windows ML (requiere Windows 11 24H2 y Windows App SDK).

### Seguridad del flujo de publicación {#security-of-the-pipeline}

- **Las solicitudes de incorporación de cambios de forks nunca llegan a la publicación.** `release.yml` no tiene ningún desencadenante `pull_request`; `ci.yml` ejecuta las solicitudes de incorporación de cambios con un token de solo lectura
  y sin secretos. `scripts/ci/check-workflows.py` (CI) exige que se cumpla esto y rechaza las acciones sin fijar, la ausencia de `permissions` en el nivel superior,
  los permisos de escritura fuera de los trabajos protegidos de `release.yml`, los ejecutores autoalojados y los desencadenantes `pull_request_target` / `workflow_run`,
  con una excepción que se indica a continuación.
- **La comprobación del acuerdo de contribución es el único flujo de trabajo `pull_request_target`.** `cla.yml` lo necesita para comentar en las solicitudes de incorporación de cambios de
  forks y establecer un estado, algo que el token de solo lectura de `pull_request` no puede hacer. Como `pull_request_target` se ejecuta con el token del
  repositorio base, `scripts/ci/check-workflows.py` lo permite únicamente mientras `cla.yml` no pueda ejecutar código de la solicitud de incorporación de cambios: solo los desencadenantes
  `issue_comment` y `pull_request_target` (nunca `workflow_run`); un trabajo en `ubuntu-latest` con exactamente un paso,
  `contributor-assistant/github-action` fijado a un SHA de commit; sin `actions/checkout`, sin pasos `run:`, sin referencias al extremo de la rama de la
  solicitud de incorporación de cambios (`github.event.pull_request.head`, `head_ref`, `merge_commit_sha`); sin `contents: write` (las firmas se envían al
  repositorio privado de firmas con `PERSONAL_ACCESS_TOKEN`). Cualquier otro flujo de trabajo con `pull_request_target` no supera la comprobación.
  `scripts/ci/test-check-workflows.py` (CI) demuestra que el `cla.yml` real la supera y que cada cambio prohibido falla.
- **Las credenciales tienen un ámbito limitado a cada trabajo**: el token de nivel superior tiene `contents: read`; solo los trabajos de versión preliminar y de versión, en entornos
  protegidos, obtienen permisos de escritura. Un trabajo de la fase de pruebas, *Test · SHA256SUMS.txt and its keyless signature*, obtiene `id-token: write` y
  nada más: el token OIDC es todo lo que necesita una firma sin clave, y firmar en la fase de pruebas permite que una ejecución de prueba también firme y verifique. Se ejecuta
  en el entorno `test` (sus reglas de despliegue solo admiten `main`, `release/*` y `v*`), no utiliza secretos almacenados y no publica nada;
  se niega a firmar si la identidad de la ejecución no coincide con la documentada. `scripts/ci/check-workflows.py` permite
  `id-token: write` fuera de los entornos protegidos solo para un trabajo de este tipo (sin ningún otro permiso de escritura, entorno `test`, sin secretos,
  `cosign sign-blob` y `cosign verify-blob`), y `scripts/ci/test-check-workflows.py` demuestra que cada ampliación falla. El flujo de publicación de
  versiones no utiliza secretos almacenados: GHCR, las certificaciones y cosign utilizan `GITHUB_TOKEN` y la
  identidad OIDC del flujo de trabajo (el único secreto, `PERSONAL_ACCESS_TOKEN`, pertenece a la comprobación del acuerdo de contribución).
- **Sin secretos en los registros**, sin inyección de scripts (las entradas llegan a los scripts como variables de entorno validadas), extracciones del repositorio sin credenciales
  persistentes, acciones de terceros fijadas a SHA de commit completos con la versión en un comentario.
- **Se distribuye lo que se ha probado**: los archivos publicados son los que se han compilado y probado antes en la misma ejecución; la imagen se sube desde la caché de compilación de la
  fase de pruebas y se comprueba de nuevo antes de certificarla y firmarla.
- **Cadena de suministro**: las imágenes base y la imagen de PostgreSQL de `compose.release.postgres.yaml` están fijadas por digest;
  `scripts/ci/check-vulnerable-packages.sh` hace fallar la CI ante avisos de seguridad de NuGet de gravedad alta o crítica; PDFsharp-MigraDoc se mantiene en la línea 6.2.x con licencia MIT
  (6.5 y posteriores tienen licencia AGPL), y Dependabot ignora las versiones más recientes.

| Flujo de trabajo | Desencadenante | Finalidad |
|---|---|---|
| `ci.yml` | push a `main` / `feature/**`, solicitudes de incorporación de cambios, manual, `workflow_call` | Compilación y todas las conjuntos de pruebas en cuatro plataformas, imagen de Docker y Compose, política de flujos de trabajo, paquetes vulnerables, autocomprobación de los scripts de versión, empaquetado del SDK, paquetes de herramientas de la CLI (empaquetar, comprobar, instalar desde los paquetes y ejecutar; en el trabajo *Dependencies, release scripts, plugin SDK package*). También actúa como control de CI de la fase de pruebas. |
| `codeql.yml` | push y solicitudes de incorporación de cambios a `main`, semanal | CodeQL C#; los resultados solo se envían al análisis de código cuando `CODE_SCANNING_ENABLED` es `true`; de lo contrario, se conservan como el artefacto `codeql-csharp-sarif`. |
| `release.yml` | *Ejecutar flujo de trabajo*, push de una etiqueta de versión preliminar | El flujo de publicación de versiones. |
| `cla.yml` | solicitudes de incorporación de cambios, comentarios | La [comprobación del CCA](#the-cca-check). |
| `rerun-capacity.yml` | cada 15 minutos (en `main`), manual | Vuelve a ejecutar los jobs de CI y de publicación que GitHub canceló porque ningún runner alojado los tomó (*The job was not acquired by Runner…*): solo ejecuciones de push, de etiqueta y manuales de este repositorio, solo cuando cada job fallido es una de esas cancelaciones, como máximo tres veces por ejecución; solo tiene `actions: write` y ningún secreto. |
| Dependabot | semanal | NuGet, GitHub Actions, digests de Dockerfile y Compose (solo solicitudes de incorporación de cambios). |

No hay ningún flujo de trabajo de compilación nocturna ni de otro tipo programado, ni está previsto.

## Configuración inicial del repositorio {#one-time-setup}

Para el propietario del repositorio, en la interfaz web de GitHub (*Configuración* requiere el rol de administrador). Hasta el paso 7, cada ejecución del flujo de publicación de versiones sigue siendo
una ejecución de prueba.

1. **Conjunto de reglas de ramas** `all-branches-pull-requests-only` (*Configuración → Reglas → Conjuntos de reglas → Nuevo conjunto de reglas de ramas*), *Activo*, lista de excepciones
   vacía, destinos *Incluir todas las ramas* y *Excluir por patrón* `dependabot/**`, `docs-screenshots` (las imágenes del generador de capturas, que se
   sustituyen en cada regeneración) y `maintainer/**` (las ramas de trabajo de los responsables de mantenimiento; aun así solo llegan a
   `main` mediante una solicitud de incorporación de cambios con todas las comprobaciones obligatorias).
   Reglas: *Restringir eliminaciones*; *Exigir una solicitud de incorporación de cambios
   antes de fusionar* con *Aprobaciones obligatorias* **0 mientras haya un único responsable de mantenimiento** (GitHub nunca permite que los autores aprueben su propia solicitud de
   incorporación de cambios), **1** en cuanto haya un segundo responsable de mantenimiento (entonces también *Descartar aprobaciones obsoletas*, *Exigir la aprobación del último
   push que se pueda revisar*, *Exigir la resolución de conversaciones*); *Exigir que se superen las comprobaciones de estado* con *Exigir que las ramas estén actualizadas* y las comprobaciones
   `Build & test (ubuntu-latest)`, `Build & test (windows-latest)`, `Build & test (ubuntu-24.04-arm)`,
   `Integration tests (windows-latest, part 2 of 3)`, `Integration tests (windows-latest, part 3 of 3)`,
   `Dependencies, release scripts, plugin SDK package`, `Docker image + Compose (SQLite and PostgreSQL)`, `Aspire AppHost (PostgreSQL
   profile)` y `cca` (la [comprobación del CCA](#the-cca-check)), cada una de GitHub Actions; *Bloquear los pushes forzados*. No exija
   `Build & test (macos-latest)` (macOS solo se ejecuta para los pushes a `main`, la puerta de publicación y las ejecuciones manuales,
   nunca para una solicitud de incorporación de cambios, por lo que una comprobación obligatoria de macOS bloquearía todas ellas) ni
   `CodeQL (C#)` (solo se ejecuta para las solicitudes de incorporación de cambios a `main`).
   Una lista de excepciones vacía significa que las reglas se aplican a todo el mundo, incluido el propietario. Si un único responsable de mantenimiento queda bloqueado, añada al propietario *solo para solicitudes
   de incorporación de cambios*, nunca *Siempre*.
2. **Conjunto de reglas de etiquetas** `release-tags` para `v*`: *Restringir actualizaciones*, *Restringir eliminaciones*, *Bloquear los pushes forzados*; deje *Restringir creaciones*
   sin marcar (el flujo de publicación crea etiquetas con `GITHUB_TOKEN`). Excepción: el propietario, *Siempre*, únicamente para eliminar una etiqueta errónea que nunca se haya
   publicado.
3. **Configuración de Acciones**: *Permisos del flujo de trabajo* **Permisos de lectura del contenido del repositorio y de los paquetes**; *Permitir que GitHub Actions cree y
   apruebe solicitudes de incorporación de cambios* sin marcar; la aprobación más estricta para los flujos de trabajo de solicitudes de incorporación de cambios desde forks de colaboradores externos; solo ejecutores alojados
   en GitHub. Un ejecutor autoalojado conserva el estado entre trabajos, por lo que una solicitud de incorporación de cambios maliciosa podría dejar algo que afectase a un trabajo posterior de publicación
   de versiones; los ejecutores alojados en GitHub se descartan después de cada trabajo.
   GitHub bloquea `pull_request_target` en los repositorios públicos salvo que una política de eventos de Actions lo permita: añada la
   política del repositorio *Allow pull_request_target for the CCA check only* (REST: `POST /repos/{owner}/{repo}/actions/policies`) con
   la ruta del flujo de trabajo `.github/workflows/cla.yml` y los eventos permitidos `issue_comment` y `pull_request_target`. Ningún
   otro flujo de trabajo puede usar `pull_request_target` (`scripts/ci/check-workflows.py`), y sin la política la comprobación del CCA
   nunca se inicia.
4. **Seguridad del código**: alertas y actualizaciones de seguridad de Dependabot, análisis de secretos con protección de push, análisis de código; después, la variable
   del repositorio `CODE_SCANNING_ENABLED` = `true`.
5. **Entornos** `test` (sin revisores), `prerelease` y `release` (revisores obligatorios: el propietario y, más adelante, los responsables de mantenimiento; *Impedir
   la autorrevisión* desactivado mientras haya un único responsable de mantenimiento; los administradores **no** pueden eludir las reglas), cada uno limitado a las ramas `main` y
   `release/*` y a la etiqueta `v*`. Créelos **antes** del paso 7: GitHub crea sin avisar un entorno sin protección cuando un flujo de trabajo hace referencia a
   uno que no existe.
6. **Ejecución de prueba**: *Ejecutar flujo de trabajo*, `prerelease`, la siguiente versión beta, *Dry run* marcado; la fase de pruebas debe aparecer en verde.
7. **Habilitar la publicación**: la variable del repositorio `RELEASE_PUBLISHING_ENABLED` = `true`.
8. **Primera beta** ([Publicar una beta](#publishing-a-beta)): `v0.9.0-beta.1`.
9. **GHCR** después de la primera beta: haga público el paquete `ghcr.io/<owner>/contextindex`, vincúlelo al repositorio y conceda al
   repositorio *Escritura* en *Administrar el acceso de Acciones*.
10. Opcional: **Versiones inmutables** (*Configuración → General → Versiones*, donde esté disponible).
11. **Comprobación de CCA**: el secreto `PERSONAL_ACCESS_TOKEN` para `cla.yml` ([más arriba](#the-cca-check)).

## Notificar vulnerabilidades {#reporting-vulnerabilities}

Notifique las vulnerabilidades de forma privada a los responsables de mantenimiento (consulte la política de seguridad del repositorio) en lugar de abrir una incidencia pública.

## Páginas relacionadas {#related-pages}

- [Pruebas](./testing.md)
- [Migraciones de bases de datos](./database-migrations.md)
- [Actualización](../installation/upgrading.md)
- [Actualizaciones](../administration/updates.mdx)
