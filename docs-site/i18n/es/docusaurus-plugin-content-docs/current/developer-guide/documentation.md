---
title: "Documentación y capturas de pantalla"
description: "Cómo se compila, redacta y traduce este sitio de documentación, cómo comprueba el componente Screenshot su numeración y cómo crea el generador de capturas de pantalla las imágenes del sitio y del README a partir de la aplicación real."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Este sitio forma parte del repositorio: las páginas, las capturas de pantalla y el generador que las crea se versionan junto con el código, de modo que
un cambio en una pantalla y el cambio en su documentación pueden incluirse en una sola solicitud de incorporación de cambios. Esta página explica cómo funcionan los distintos elementos. La versión
breve para quienes redactan la documentación está en `docs-site/README.md`.

## El sitio {#the-site}

| Qué | Detalles |
|---|---|
| Generador | [Docusaurus](https://docusaurus.io/) 3 con TypeScript, en `docs-site/`. Las versiones se fijan de forma exacta (`.npmrc` contiene `save-exact=true`) y se incluyen en el repositorio junto con `package-lock.json`. |
| Node.js | 20 o posterior (`engines` en `package.json`; se utiliza Node 24 para el desarrollo). El sitio es la única parte del repositorio que necesita Node. |
| Idiomas | Los nueve idiomas del producto (`LOCALES` en `docusaurus.config.ts`): el inglés es el idioma de origen y el árabe se escribe de derecha a izquierda. |
| Sin conexión | El sitio no carga fuentes, scripts ni servicios de búsqueda de terceros; solo las capturas de pantalla proceden de su repositorio público en GitHub (consulta [Dónde se guardan las imágenes](#where-the-images-live)). Las fuentes son los propios archivos del producto (incluidos durante la compilación desde `src/ContextIndex.Web/wwwroot/fonts`), la búsqueda utiliza un índice local que se genera junto con el sitio ([@easyops-cn/docusaurus-search-local](https://github.com/easyops-cn/docusaurus-search-local)) y no hay analítica. |
| Indexación | `noIndex: true` mientras el sitio sea una versión preliminar: se pide a los motores de búsqueda que no lo indexen. |
| Comprobaciones estrictas | `onBrokenLinks`, `onBrokenAnchors`, `onDuplicateRoutes` y los hooks de enlaces e imágenes de Markdown están todos configurados como `throw`: un enlace o un ancla rotos hacen que falle la compilación. |

### Comandos {#commands}

```bash
cd docs-site
npm ci                            # once, and after package-lock.json changes
npm run start                     # English at http://127.0.0.1:3000/, reloads on every change
npm run start -- --locale ar      # one other language (de, fr, es, it, pt, tr, el, ar)
npm run build -- --locale en      # build English only: fast, and checks every link
npm run build                     # all nine languages into docs-site/build
npm run serve                     # serve the build with the language switcher at http://127.0.0.1:3000/
npm run typecheck                 # TypeScript check of the configuration and components
```

El servidor de desarrollo muestra un solo idioma a la vez; el sitio compilado los incluye todos (alemán en `/de/`, árabe en `/ar/` …). Ejecuta
`npm run build -- --locale en` antes de cada commit y la compilación completa con `npm run build` antes de una solicitud de incorporación de cambios.

### Configuración {#configuration}

Al principio de `docs-site/docusaurus.config.ts`:

| Ajuste | Significado |
|---|---|
| `LICENSE_URL` | El destino del enlace **Licencia** en el encabezado y el pie de página: el texto publicado de la licencia, `https://github.com/context-index/ContextIndex/blob/main/LICENSE.md` (CISAL 1.1). |
| `SITE_URL` | La URL pública del sitio, `https://docs.contextindex.ch` (GitHub Pages); variable de entorno `DOCS_URL` para otro despliegue. |
| `BASE_URL` | La ruta base, `/` (el sitio es `https://docs.contextindex.ch/`); variable de entorno `DOCS_BASE_URL`. |
| `LOCALES` | Los idiomas; `localeConfigs` establece sus etiquetas, el idioma del HTML (`de-CH` para alemán) y la dirección (`rtl` para árabe). |

### Estructura {#structure}

| Ruta | Contenido |
|---|---|
| `docs/` | Las páginas en inglés, con una carpeta por sección: `getting-started`, `installation`, `user-guide`, `administration`, `plugins`, `developer-guide`, `cli`, `mcp`, `http-api`, `troubleshooting`, `benchmarks`, `about` |
| `sidebars.ts` | La arquitectura de la información: una barra lateral por pestaña de sección, todas las páginas en orden de lectura. Cada página nueva debe añadirse aquí. |
| `i18n/<locale>/` | Traducciones (consulta [Traducir páginas](#translating-pages)) |
| `src/css/` | El aspecto del sitio web (contextindex.ch), copiado 1:1: `fonts.css` (las fuentes, cargadas desde `src/ContextIndex.Web/wwwroot/fonts`), `tokens.css` (los tokens de color, claro y oscuro) y `site.css` (barra superior y pie de página); `custom.css` traslada el tema de Docusaurus a esos tokens y da estilo a la navegación, las tablas, los avisos, el código y los estilos `ci-ui` y `ci-msg` |
| `src/components/` | `Screenshot` (capturas de pantalla que se adaptan al tema y al idioma y comprueban sus marcas numeradas) y `MadeInSwitzerland` (la línea del pie de página) |
| `src/theme/` | Dos extensiones del tema: `Navbar` (la barra superior del sitio web, las pestañas de sección que siguen visibles al desplazarse y la búsqueda) y `Footer` (el pie de página del sitio web) |
| `src/pages/` | La página de inicio; `/docs` redirige a ella |
| `src/data/screenshots.json` | Lo escribe el generador de capturas de pantalla: tamaño, tipo y marcas numeradas de cada captura. Nunca lo edites a mano. |
| `screenshots/` | Ignorada por Git, solo para trabajar en las capturas de pantalla: las imágenes del generador, obtenidas de la rama `docs-screenshots` (consulta [Dónde se guardan las imágenes](#where-the-images-live)) |
| `scripts/` | Entre otros, las comprobaciones de las capturas de pantalla, `check-screenshots.mjs` y `check-built-images.mjs`, y `fetch-screenshots.mjs` (consulta [Dónde se guardan las imágenes](#where-the-images-live)) |
| `static/img/brand/` | Copias de los logotipos de `docs/brand` |

## Redactar páginas {#writing-pages}

La documentación se redacta como el manual de un dispositivo: cada pantalla, cada control, cada ajuste y cada mensaje, con su
causa y su solución, de forma comprensible para los usuarios y para los nuevos desarrolladores.

- **Metadatos iniciales**: `title` y `description`. La descripción consta de una sola frase; también se utiliza como fragmento en los resultados de búsqueda. Utiliza `.mdx` cuando la
  página importe componentes (las capturas de pantalla) y `.md` en los demás casos.
- **Una página por pantalla** en la guía del usuario, siguiendo el orden de navegación del producto: para qué sirve la pantalla y dónde encontrarla, una
  captura con marcas numeradas, una lista numerada que explique cada número y, a continuación, detalles, ajustes, mensajes y soluciones, casos de
  uso y páginas relacionadas. Las páginas de referencia (CLI, MCP, API HTTP) siguen el código: cada comando, opción, herramienta y error.
- **Cita el producto con exactitud.** Las etiquetas proceden de `src/ContextIndex.Web/Resources/SharedResource.resx` (los textos en inglés) y los mensajes,
  del código (`ServiceMessages.cs`, los archivos de recursos y las excepciones). Marca las etiquetas de la interfaz con `<span class="ci-ui">…</span>`
  y los mensajes citados con `<span class="ci-msg">…</span>`. Nunca inventes comportamientos, límites, valores predeterminados ni mensajes: comprueba cada uno en
  `src/` y `tests/`.
- **Avisos**: `:::tip`, `:::info`, `:::note`, `:::warning`, `:::danger`, con un título entre corchetes: `:::warning[Choose now]`.
- **Encabezados** con anclas explícitas, `## The data directory {#the-data-directory}`, para que los enlaces sigan funcionando cuando un encabezado se
  reformule o se traduzca.
- **Enlaces** entre páginas mediante enlaces relativos de Markdown (`../troubleshooting/pgvector-not-available`, `./testing#tests`). La compilación falla
  si hay enlaces o anclas rotos.
- **Páginas sin redactar**: conservan el recuadro informativo «Esta página se está redactando» y la lista de los temas que abarcarán, para que la barra lateral muestre
  el plan completo.
- **MDX**: las páginas son MDX, por lo que `{` y `<` fuera del código se interpretan como expresiones de JavaScript y etiquetas. Pon los marcadores de posición como `{0}`,
  `<path>` o `<plugin>` en fragmentos de código en línea.

## El componente Screenshot {#the-screenshot-component}

```mdx
import Screenshot from '@site/src/components/Screenshot';

<Screenshot
  name="ai-models/card-pinned"
  alt="A second model pinned to the integrated GPU"
  marks={[{n: 1, region: 'pinned'}, {n: 2, region: 'pin-fallback'}, {n: 3, region: 'device'}, {n: 4, region: 'one-slot'}]}
/>
```

| Propiedad | Significado |
|---|---|
| `name` | Una captura de pantalla del generador, por ejemplo `setup/page`. Debe existir en `src/data/screenshots.json`. |
| `alt` | El texto alternativo (traducido junto con la página). |
| `marks` | Las marcas numeradas dibujadas en la imagen, con `n` a partir de 1 en orden, cada una con el nombre de su región. |
| `caption` | Pie de imagen opcional debajo de la imagen. |
| `width` | Anchura máxima de visualización opcional en píxeles CSS (valor predeterminado: la anchura de la propia imagen, limitada por la columna). |

Qué hace:

- Renderiza ambas variantes del tema y deja que CSS muestre la que coincide con el modo de color del sitio (`ci-only-light`, `ci-only-dark`).
- La página muestra una captura en su idioma cuando el registro la marca como actual y las regiones numeradas corresponden a `marks`. Si la variante falta, está desactualizada o no coincide, la página muestra un aviso traducido y conserva el pie de imagen. Si una imagen no se puede cargar, en su lugar aparece un texto traducido con el texto alternativo.
- Cada imagen enlaza a su archivo a tamaño completo.

## El generador de capturas de pantalla {#the-screenshot-generator}

Todas las capturas de pantalla proceden de la **aplicación real**: `tools/showcase` (que no forma parte de la solución) aloja la aplicación web real de la
compilación de este repositorio en un puerto de bucle local libre, con directorios de datos nuevos, la controla con Playwright (Chromium) y compone las imágenes.
Tiene dos escenarios.

### Capturas de pantalla de la documentación (`--scenario docs`) {#documentation-screenshots}

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --postgres-admin "Host=127.0.0.1;Port=5432;Username=postgres"
```

| Opción | Efecto |
|---|---|
| `--work <dir>` | Carpeta de trabajo: directorios de datos, clones de los proyectos de ejemplo y capturas sin procesar (`docs-captures`). Valor predeterminado: `artifacts/docs-screenshots` (ignorado por Git). |
| `--cache <dir>` | Caché de modelos (el modelo de embeddings y los modelos de chat, que se conservan entre ejecuciones). Valor predeterminado: `<work>/cache`. |
| `--site <dir>` | El sitio de documentación. Valor predeterminado: `docs-site`: los tamaños y las marcas se guardan en `src/data/screenshots.json`. |
| `--screenshots <dir>` | La copia de trabajo de la rama `docs-screenshots` en la que se escriben las imágenes (`<dir>/img/docs`). Valor predeterminado: `<site>/screenshots` (`npm run fetch-screenshots -- --worktree`). |
| `--langs a,b` | Solo algunos de los nueve idiomas (`en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`). Se conservan las imágenes y las entradas JSON de los demás idiomas. Sin esta opción se ejecutan todos los idiomas. |
| `--docs-steps a,b` | Solo algunos pasos, ejecutados en este orden: `setup`, `models`, `admin` (el resto de la guía del usuario y la administración, sobre una copia de los datos de `models`), `workspace` (la parte de Área de trabajo de la guía del usuario, sobre los datos de `models`), `troubleshooting`. `admin` y `workspace` necesitan una carpeta de trabajo en la que se haya ejecutado `models`. Sin esta opción se ejecutan todos los pasos. Se conservan las capturas y las entradas JSON de los demás pasos. |
| `--reuse-data` | Conserva los proyectos de ejemplo indexados de la ejecución anterior en lugar de volver a indexarlos (para trabajar en las capturas y las plantillas). |
| `--compose-only` | No inicia la aplicación: vuelve a renderizar las imágenes a partir de las últimas capturas. `--only setup/,ai-models/card` limita la operación a los nombres que empiecen por esos prefijos. |
| `--postgres-admin <connection string>` | Una conexión de superusuario de PostgreSQL con pgvector instalado. Sin ella, se omiten las capturas de pantalla de los fallos de PostgreSQL. |
| `--chat-models id,id` | Identificadores de catálogo de los modelos de chat. Valores predeterminados: `granite-3.3-2b-instruct-q4km` y `qwen2.5-0.5b-instruct-q4km`. |
| `--hash-embeddings` | Alternativa sin conexión para el modelo de embeddings (determinista, no semántica). |

Qué es real:

- Los datos son **proyectos públicos reales** (eShop, OpenIddict, MudBlazor, Spring PetClinic, FastAPI y Gin), clonados con un historial reducido en
  commits fijados (`Docs/RealRepositories.cs`) e indexados con el modelo de embeddings real; los modelos de chat son modelos locales reales; los
  estados de fallo son reales (por ejemplo, un rol de PostgreSQL sin CREATEDB). Consulta [Proyectos de ejemplo](../about/example-projects.md).
- Los fallos de PostgreSQL utilizan **roles temporales** (`Docs/PostgresFixtures.cs`): no se desinstala nada, nunca se modifican los roles con el mismo nombre que la herramienta
  no haya creado, todo lo que crea se elimina después y el servidor nunca se detiene ni se reconfigura.
- Cada captura de pantalla se toma en los nueve idiomas del producto, en modo claro y oscuro, en una ventana de 1200 × 900 con un factor de escala del dispositivo de 2.
  El idioma de la interfaz se cambia con la cookie de referencia cultural, igual que hace el selector de idioma; el árabe se escribe de derecha a izquierda y sus marcadores
  se reflejan.
- Pueden ejecutarse varios procesos del generador a la vez, cada uno con su propia carpeta `--work` (y, por tanto, sus propios directorios de datos) y sus
  propios `--langs`: los hosts toman puertos de bucle local libres, cada proceso tiene su propio navegador, la caché de modelos puede compartirse, los roles de
  PostgreSQL llevan un sufijo de la carpeta de trabajo (se muestran sin él) y `screenshots.json` se combina bajo un archivo de bloqueo. Compile la herramienta una vez
  (`dotnet build tools/showcase -c Release`) e inicia los procesos desde su salida, para que no se compilen al mismo tiempo.
- Una captura de pantalla que fuera a mostrar el nombre de usuario de Windows, la ruta del perfil del usuario o la carpeta de trabajo se **rechaza**
  (`Screenshot … would show '…' (a local path or the user name).`). El administrador es `admin` / *Administrator*, como sugiere la configuración
  inicial; no aparecen personas inventadas.

### Dónde se guardan las imágenes {#where-the-images-live}

Las imágenes **no están en main ni forman parte del sitio**: unos 9000 archivos (nueve idiomas, dos temas) que cambian con cada cambio de la
interfaz harían más pesado cada clon y el sitio más grande de lo que permite GitHub Pages. Se guardan en el repositorio público
`context-index/contextindex-docs-screenshots`, que solo contiene `img/docs/<name>.<lang>.<theme>.webp`, un README y la licencia, con una etiqueta por
publicación. Cada página enlaza allí sus imágenes y el navegador las carga en la página. main conserva `src/data/screenshots.json` (tamaños y
marcas), para que el texto no salte mientras se carga una imagen.

`docs-site/docs-images.config.json` es el único lugar que indica dónde están las imágenes: `repository`, `base` (la dirección, con los marcadores de posición
`{repository}`, `{owner}`, `{name}` y `{tag}`) y `tags` (la etiqueta de cada versión; `current` es *Próxima versión*). `src/components/imageUrl.ts`
construye con él todas las direcciones.

| Comando (en `docs-site/`) | Uso |
|---|---|
| `npm run check-images` | Comprueba sin compilar que cada página solo nombra capturas registradas que tienen imagen. `-- --images <dir>` compara una carpeta con las sumas de comprobación registradas; `-- --remote` busca las imágenes en las etiquetas del repositorio de imágenes. |
| `npm run check-built-images` | Abre en Chrome cinco páginas de la compilación terminada, una de ellas en árabe y con el tema oscuro, y comprueba que sus imágenes se cargan. |
| `npm run check-screenshots` | Cuenta las capturas que muestra cada versión antes de cada compilación de producción. |
| `npm run fetch-screenshots` | Una copia de las imágenes del generador (`img/docs` de la rama `docs-screenshots`) en `docs-site/screenshots/`, para revisar las capturas nuevas antes de publicarlas: mientras exista la carpeta, el servidor de desarrollo las muestra en *Próxima versión*. Utiliza la rama local cuando va por delante. Opciones: `--remote`, `--branch`, `--depth 1`, `--ref <ref>`. |
| `npm run fetch-screenshots -- --worktree` | Un worktree de Git de la rama, para el generador: haz allí el commit de las imágenes nuevas. |

El flujo de trabajo `.github/workflows/docs-site.yml` ejecuta las comprobaciones, compila todos los idiomas y despliega el sitio en GitHub Pages
mientras el repositorio sea público. En una solicitud de incorporación de cambios solo compila y comprueba.

### Tipos de imagen {#image-types}

| Tipo | Capturada con | Composición |
|---|---|---|
| Vista de página | `shots.PageAsync(page, variant, name, url, regions, marks, until, below, fade)`: la ventana desde el principio de la página hasta el final de la página o del elemento `until` | La página en una ventana de navegador (barra de título con la dirección, borde fino y sombra suave) sobre el fondo de las imágenes del README, con una anchura de 1100 píxeles CSS. `fade`: la ventana se prolonga más allá del borde inferior y se desvanece donde la página continúa. |
| Vista de detalle | `shots.DetailAsync(page, variant, name, selector, regions, marks, pad, focus)`: un elemento, recortado con exactitud | Se presenta sobre el fondo al tamaño propio de la aplicación, con un amplio espacio alrededor. `pad`: el elemento forma parte de una superficie mayor y se le añade un panel del color de esa superficie; `focus`: solo se muestra la parte que rodea las regiones marcadas y los bordes recortados se desvanecen. |
| Con anotaciones | `regions` y `marks` de cualquiera de las dos | Hasta cinco marcas: un contorno separado del texto y los controles de la región, una insignia numérica al principio y un velo claro sobre el resto. Seis o más: solo insignias, junto al principio de cada región. Las insignias nunca tapan texto, controles ni otras insignias. |

`regions` es una lista de nombres de regiones y selectores CSS dentro de la página o del elemento. `marks` es la lista de nombres de las regiones que se deben numerar, en
orden; sin ella, se numeran todas las regiones en el orden indicado.

### Añadir una captura de pantalla {#adding-a-screenshot}

1. Pon el código de captura en el escenario: un método de paso en `Docs/DocsScenario.cs` o en un archivo propio en `tools/showcase/Docs/`
   (un archivo por área permite mantener separado el trabajo en paralelo), y registra el paso con una línea en `RunAsync`:
   `if (Runs("<step>")) await MyAreaAsync(browser);`.
2. En el paso, inicia un host, recorre `DocsVariant.All` (los idiomas de la ejecución, claro y oscuro), abre la página y llama a `PageAsync` o
   `DetailAsync` con un nombre `<area>/<shot>`, las regiones y las marcas. Utiliza atributos `data-testid` o selectores estables para las
   regiones.
3. Ejecuta solo tu paso: `--docs-steps <step>`. El generador incorpora sus entradas a `src/data/screenshots.json` y deja las demás
   intactas.
4. Utiliza la imagen con `<Screenshot name="<area>/<shot>" marks={…} />` y explica cada número en una lista numerada debajo de ella.
5. Revisa las variantes de cada imagen (`screenshots/img/docs/<name>.<lang>.<theme>.webp`) antes de incluirlas en un commit: las imágenes, en
   `docs-site/screenshots` (rama `docs-screenshots`), y `screenshots.json`, en main; haz primero push de la rama.

Para trabajar en las plantillas, `--compose-only --only <area>/` vuelve a renderizar las imágenes a partir de las capturas en segundos. La plantilla de composición es
`tools/showcase/templates/docs/shot.html`, renderizada por `Docs/DocsComposer.cs` y codificada como WebP
(calidad 80, a todo color: un PNG con paleta produciría bandas en el fondo y las sombras).

### Imágenes de presentación del README (escenario predeterminado) {#readme-showcase-images}

Sin `--scenario`, el generador crea las imágenes promocionales del README del repositorio en `docs/images/showcase`:

```bash
dotnet run --project tools/showcase -c Release
```

Carga siete proyectos de demostración **inventados** (`Corpus/`, `demo-content/`: archivos fuente generados para cada pila tecnológica, además de ADR, manuales de operaciones y
código escritos a mano), los indexa, realiza búsquedas REST y llamadas MCP reales y captura el panel, la búsqueda, el grafo, la página Desarrolladores, los modelos, el chat
y una página en árabe. El chat de IA de estas imágenes sigue un guion (`ShowcaseChatBackend.cs`, etiqueta del modelo «Scripted demo answers»); sus
citas apuntan a los pasajes que devolvió la recuperación real.

| Opción | Efecto |
|---|---|
| `--work <dir>` | Valor predeterminado: `artifacts/showcase` |
| `--out <dir>` | Carpeta de salida de los PNG. Valor predeterminado: `docs/images/showcase` |
| `--reuse-data` | Inicia la aplicación con el directorio de datos existente de la carpeta de trabajo |
| `--steps a,b` | Captura solo algunos pasos (`dashboard`, `search`, `graph`, `developers`, `models`, `chat`, `arabic`) |
| `--compose-only`, `--only hero,bento` | Renderiza solo las composiciones, o solo algunas de ellas |
| `--hash-embeddings`, `--cache <dir>` | Como en el escenario de documentación |

Las composiciones son `hero`, `devices`, `perspective`, `floating`, `highlight` y `bento`, cada una como `<name>-light.png` y
`<name>-dark.png`; `tools/showcase/README.example.md` muestra cómo un README las incorpora con `<picture>` y fuentes para los modos claro y oscuro. Las
plantillas utilizan los colores de la marca, las fuentes del producto y las composiciones de logotipo de `docs/brand`.

## Traducir páginas {#translating-pages}

El inglés es el idioma de origen. Una traducción es una copia del archivo en inglés en la misma ruta dentro de `i18n/<locale>/`:

```text
docs-site/docs/getting-started/first-run-setup.mdx
docs-site/i18n/de/docusaurus-plugin-content-docs/current/getting-started/first-run-setup.mdx
```

| Archivo | Traduce |
|---|---|
| `i18n/<locale>/docusaurus-plugin-content-docs/current/…` | Las páginas |
| `i18n/<locale>/docusaurus-plugin-content-docs/current.json` | Las etiquetas de la barra lateral |
| `i18n/<locale>/docusaurus-theme-classic/navbar.json`, `footer.json` | El encabezado y el pie de página |
| `i18n/<locale>/code.json` | Los textos de los componentes y las páginas de React |

Una página sin traducción se muestra en inglés en ese idioma, de modo que se puede completar un idioma página a página. Después de cambiar los
textos de los componentes, la barra de navegación o el pie de página, actualiza los archivos JSON con `npm run write-translations -- --locale de` (conserva
las traducciones existentes y añade las claves nuevas con el texto en inglés).

Convenciones:

- **Todos los idiomas tratan al lector de manera informal**, como el producto (consulta [Localización](./localization.md#translation-rules)):
  alemán «du» y ortografía suiza (sin «ß»), italiano «tu», español «tú», francés «tu», griego «εσύ»; el portugués y el turco mantienen su registro
  formal actual hasta su conversión. **Árabe**: árabe estándar moderno.
- **Etiquetas de la interfaz**: se escriben exactamente como las muestra el producto en ese idioma; tómalas de
  `SharedResource.<lang>.resx`, para que la documentación coincida con la pantalla.
- Mantén sin cambios el código, los comandos, los identificadores, las claves de configuración, los nombres de archivo, las URL, las claves de los metadatos iniciales, las propiedades de los componentes (`name`, `region`),
  las anclas de los encabezados, los tipos de aviso y la estructura de Markdown. Traduce `title`, `description`, `alt`, `caption`, los
  títulos de los avisos y el texto.
- Revisa cada traducción: estructura intacta, enlaces y anclas que funcionen (`npm run build` los comprueba), sin añadir ni omitir nada.

## Versiones {#versions}

El sitio conserva una versión de la documentación por cada versión menor (0.9, 0.10, …). `/docs/…` es la última publicación, `/docs/0.9/…` una anterior y `/docs/next/…` las páginas de `main` (*Próxima versión*). El menú de versiones, bajo la barra superior, cambia entre ellas y se queda en la misma página cuando ambas versiones la tienen. Mientras no se haya creado ninguna versión, el sitio no tiene versiones y `/docs` es `main`.

- **Lo que se edita** es siempre `main`: `docs/` y `i18n/<code>/docusaurus-plugin-content-docs/current/`. Una versión creada es una copia congelada; modifíquela solo para corregir un error de una publicación ya hecha y modifique también `main`.
- **La creación** se hace una vez por publicación, en la solicitud de incorporación de cambios con sus notas de la versión ([Crear la versión de la documentación](./contributing.md#documentation-version)): `npm run docs-version -- cut <release>` copia las páginas, las traducciones, las barras laterales y las capturas de pantalla que muestran las páginas. Una publicación posterior de la misma versión menor (una beta, la versión estable, una corrección) actualiza esa copia.
- **Los componentes** (`src/components`, `src/theme`) los comparten todas las versiones, porque una versión creada no se compila a partir de su propio código fuente: mantén sus propiedades compatibles con versiones anteriores.
- **Las capturas de pantalla** no forman parte del sitio, de modo que una versión solo añade sus páginas. `docs-images.config.json` indica la etiqueta del repositorio de imágenes que muestra cada versión; una versión conserva sus imágenes cuando cambian las de `main`.
- **El tamaño.** GitHub Pages acepta un sitio de hasta 1 GB. Cada compilación muestra dónde están los bytes y falla por encima de 950 MB (`DOCS_MAX_SITE_MB`); entonces compile menos versiones (`DOCS_ONLY_VERSIONS`, lista separada por comas; `current` es *Próxima versión*).
- **La aplicación** abre las páginas de su propia versión (`ContextIndex:Documentation:Version` lo cambia; [Referencia de configuración](../administration/configuration-reference#documentation)).

## Actualizar Docusaurus {#upgrading-docusaurus}

Actualiza de forma deliberada: elige versiones que tengan al menos dos semanas de antigüedad, modifica `package.json`, ejecuta `npm install`, `npm run build` y
comprueba las páginas en modo claro, oscuro y en árabe.

## Páginas relacionadas {#related-pages}

- [Sistema de diseño](./design-system.md): los tokens, las fuentes y la marca del producto que reutiliza el sitio.
- [Localización](./localization.md): las traducciones del producto.
- [Contribuciones y versiones](./contributing.md).
- [Proyectos de ejemplo](../about/example-projects.md).
