---
title: "Sistema de diseño"
description: "Los elementos básicos de la interfaz web: hojas de estilo, temas, tokens, contraste, biblioteca de componentes, búsqueda global, acciones y etiquetas, validación, Content-Security-Policy y reglas de la interfaz."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

La interfaz web (`src/ContextIndex.Web`) es una consola para desarrolladores creada con CSS puro y componentes Razor, sin un
framework de interfaz de usuario. Esta página describe sus elementos básicos y sus reglas. La referencia interactiva es la página **`/ui-kit`**, exclusiva para administradores, que
muestra cada componente con el tema vigente (el tema claro o el tema de plugin elegido en el selector de temas).

## Archivos {#files}

| Archivo | Finalidad |
|---|---|
| `wwwroot/css/tokens.css` | Tokens de diseño (propiedades personalizadas `--ci-*`) del tema claro, el único tema de ContextIndex (`:root`, `[data-theme="light"]`) |
| `wwwroot/css/fonts.css` | Reglas `@font-face` de las fuentes autoalojadas en `wwwroot/fonts` (SIL OFL 1.1, consulte [Localización: Fuentes](./localization.md#fonts)) |
| `wwwroot/css/base.css` | Valores predeterminados de los elementos, contorno de foco, selección, barras de desplazamiento, movimiento reducido (las animaciones terminan de inmediato y las transiciones se desactivan), enlace para saltar al contenido |
| `wwwroot/css/layout.css` | Estructura de la aplicación (barra lateral, panel lateral, barra superior), contenedor de página, cuadrículas de página, tarjeta de inicio de sesión, reglas de impresión |
| `wwwroot/css/forms.css` | Campos, etiquetas, campos de entrada, selectores, casillas de verificación e interruptores, botones de opción, grupos de campos, cuadrículas de formulario |
| `wwwroot/css/utilities.css` | Pequeñas utilidades de disposición y texto (`ci-stack`, `ci-cluster`, `ci-grid`, `ci-mono`, `ci-muted` …) y la regla de Cytoscape del explorador de grafos |
| `wwwroot/css/tables.css` | [Tablas adaptables](#responsive-tables): prioridades de columna (`ci-col-*`), valores combinados (`ci-merge-*`), valores truncados (`Truncated`) y acciones de fila (`RowActions`), según la anchura del contenedor de la tabla |
| `wwwroot/css/rtl.css` | Lo que las propiedades lógicas no pueden expresar para las páginas de derecha a izquierda (consulte [Localización: De derecha a izquierda](./localization.md#right-to-left-arabic)) |
| `wwwroot/css/motion.css` | El [catálogo de movimiento](#motion): las quince animaciones de carga, sus versiones con movimiento reducido y la pausa fuera de pantalla |
| `wwwroot/js/theme-init.js` | Aplica el tema antes del primer renderizado (`data-theme`, `data-ci-theme` en `<html>`: la elección guardada, el tema oscuro de plugin con un sistema operativo oscuro o, en su defecto, el claro; la migración de la antigua elección oscura), y `ci-rm` con `prefers-reduced-motion` |
| `wwwroot/js/motion.js` | Mantiene `ci-rm` actualizado, pausa las animaciones que están fuera de pantalla (`data-offscreen`) o en una pestaña oculta (`ci-tab-hidden`), incluidas las de SMIL |
| `wwwroot/js/ci.js` | Módulo ES: tema, portapapeles, utilidades de `<dialog>`, atajos de teclado, foco itinerante, utilidades para cuadros de lista y paletas, desplazamiento del grafo |
| `wwwroot/js/graph-explorer.js` | El explorador de grafos |
| `wwwroot/js/api-docs-csp.js` | Asigna el nonce de la página a los elementos de estilo que crea la referencia de la API (consulte [Content-Security-Policy](#content-security-policy)) |
| `Components/UI/*` | La biblioteca de componentes (espacio de nombres `ContextIndex.Web.Components.UI`) |
| `*.razor.css` | Estilos de ámbito de componente (aislamiento de CSS). Las páginas envuelven su marcado en `<div class="ci-page">` para que funcione `::deep`. |

`Components/App.razor` carga `tokens.css`, `fonts.css`, `base.css`, `layout.css`, `forms.css` y `utilities.css` en este orden, después
los estilos de ámbito de componente agrupados (`ContextIndex.Web.styles.css`) y, por último, `rtl.css`.

## Temas {#themes}

ContextIndex tiene un único tema propio, el **tema claro** (`tokens.css`). Cualquier otro tema es de un plugin
([Complementos](../administration/plugins), tipo `theme`), por ejemplo el plugin [Dark Mode](../plugins/dark-mode.mdx):
sus tokens de color sustituyen los del tema claro en `<html data-ci-theme="<plugin id>/<theme id>">` (`/plugin-themes.css`, que escribe el host), y
`data-theme` es su base (`light` o `dark`). Por eso cada color que difiere entre temas es un token de color, incluidas las partes de los valores compuestos
(`glow-1`, `glow-2` de `--ci-glow`, `shadow-color` de `--ci-shadow-overlay`).

`App.razor` escribe en `<html>` los temas de plugin que se ofrecen en ese momento (`data-ci-themes="<id>=<base> …"`, `data-ci-dark-theme`: el primero con
base oscura) y el esquema de colores de la etiqueta meta (`light`, o `light dark` con un tema oscuro de plugin). `theme-init.js` aplica, antes del primer
renderizado: el tema de plugin guardado (`localStorage` `ci-theme-plugin`, su base en `ci-theme`) mientras se ofrezca; si no, sin una elección explícita, el
tema oscuro de plugin con un sistema operativo oscuro; si no, el tema claro, también con un sistema operativo oscuro (sin controles de formulario ni barras
de desplazamiento oscuros en páginas claras). Un tema guardado que no se ofrece sigue guardado. El tema oscuro de versiones anteriores (`ci-theme` `dark`
sin tema de plugin) pasa al tema oscuro de plugin, o al tema claro con un aviso único (`ci-theme-notice`, el componente `ThemeNotice`). El selector de
temas (`ThemeToggle`) enumera el tema claro y los temas de plugin y, sin un tema oscuro de plugin, *Tema oscuro*, que abre `DarkModePluginDialog`
(la entrada del plugin en el catálogo de plugins para los administradores); el botón de las páginas de inicio de sesión (`StaticThemeToggle`) solo existe con un tema oscuro de plugin.

El movimiento reducido (`prefers-reduced-motion`, `ci-rm`) y los colores forzados (`forced-colors: active`) se aplican en todos los temas.

## Tokens {#tokens}

| Grupo | Tokens |
|---|---|
| Superficies | `bg`, `sidebar`, `surface`, `surface-2`, `surface-3`, `inset`, `hover`, `selected`; bordes `border`, `border-subtle`, `border-strong`, `border-focus`; `control-border` para los controles de formulario |
| Texto | `text`, `text-strong`, `text-2`, `text-muted`, `text-dim` |
| Acento | `accent` (verde azulado), `accent-2` (violeta, de uso moderado), `on-accent`, variantes suaves y de borde, `inverse-*` |
| Marca | `brand-frame`, `brand-lines`, `brand-dot`, `brand-word`, `brand-word-accent` adaptados al tema (la variante clara del símbolo y el logotipo tipográfico; un tema oscuro define los colores de la variante oscura) y la paleta fija `brand-mint`, `brand-paper`, `brand-violet`, `brand-teal`, `brand-ink`, `brand-violet-deep`. Solo los componentes de marca los utilizan. |
| Estado | `success`, `info`, `warning`, `error`, cada uno con `-text`, `-soft` y `-border` |
| Código y evidencia | `code-bg`, `code-text`, `line-number`, `line-highlight`, `evidence-line`, `mark-*` |
| Gráficos | `chart-1` … `chart-4`, `chart-error`, `chart-grid`, `chart-axis` |
| Tipografía | `font-ui` (Inter), `font-mono` (JetBrains Mono), `font-display` (Space Grotesk); tamaños `text-xs` … `text-xl` |
| Efectos | `grid-line`, `glow-1` y `glow-2` (los colores de `glow`), `hero-bg`, `hero-border`, `scrim`, `shadow-color` (de `shadow-overlay`), `scrollbar` |
| Espaciado, radio, movimiento | `space-1` … `space-8`, `radius-sm` … `radius-xl`, `radius-pill`, `duration`, `ease`; `motion-shine` (el brillo del esqueleto de carga, adaptado al tema) y `motion-glow` (la intensidad del resplandor del aura de las tareas largas) |
| Disposición | `sidebar-w`, `sidebar-w-collapsed`, `topbar-h`, `content-max`, `control-h` (`-sm`, `-lg`) |

Utilice tokens, nunca colores literales, en los estilos de los componentes.

### Contraste (WCAG 2.2 AA) {#contrast}

Cada token de texto se comprueba sobre cada token de superficie (4.5:1), y los elementos no textuales (bordes de controles, contorno de foco, indicadores de estado y
marcas de los gráficos), sobre las superficies en las que se sitúan (3:1): 122 pares, sin incumplimientos. Los valores más bajos:

| Tema | Texto (al menos 4.5) | Elementos no textuales (al menos 3) |
|---|---|---|
| Claro | `text-dim` / `line-number` sobre `surface-3`: 4.77 | `chart-1` sobre `surface`: 3.30 |

Cuando cambie un token, vuelva a comprobar los pares. Un tema de plugin lo comprueba su plugin (el plugin Dark Mode comprueba los mismos pares).

## Marca {#brand}

El símbolo, las composiciones de marca y los iconos están en `docs/brand` (su `README.md` es la guía de marca: archivos, colores, logotipo tipográfico, área de protección y
tamaños mínimos). Utilice los archivos tal como están; no los redibuje, cambie de color ni altere sus proporciones. En la interfaz, los colores de marca son los
tokens `--ci-brand-*`, por lo que el símbolo utiliza la variante clara en el tema claro y la variante oscura en un tema oscuro de plugin. El logotipo tipográfico utiliza
Space Grotesk SemiBold, siempre en alfabeto latino, también en las páginas en árabe.

Las imágenes ráster que sirve la aplicación web (`favicon.ico`, `favicon-*.png`, `apple-touch-icon.png`, `icon-192.png`, `icon-512.png`,
`site.webmanifest` en `wwwroot`) se generan a partir de `favicon.svg` y `app-icon.svg`: cuando cambie un archivo de origen, vuelva a renderizarlas con sus
tamaños exactos en píxeles. El sitio de documentación utiliza copias de las composiciones de marca en `docs-site/static/img/brand`.

## Componentes {#components}

| Grupo | Componentes |
|---|---|
| Estructura | `AppShell`, `SideNav` (`NavCatalog`), `TopBar` (con `GlobalSearch`), `Breadcrumbs` (`ShellState`), `ProjectSwitcher`, `UserMenu` (`HasNews`: un punto en el avatar y *Nuevo* junto a *Notas de la versión* después de una actualización), `ThemeToggle`, `StaticThemeToggle`, `LanguageSwitch`, `MadeInSwitzerland`; `WhatsNewNotice` (`Components/Shared`, el aviso «ContextIndex se actualizó a …» que aparece una sola vez encima de las notificaciones emergentes) |
| Marca | `BrandMark` (variantes `Auto`, `Dark`, `Light`, `Mono` mediante `BrandTheme`), `BrandWordmark`, `BrandLogo` (la composición horizontal), `AssistantMark` (el símbolo del asistente de IA: el símbolo de marca con un destello en lugar del punto; `Simplified` para 20 px o menos, `Active` hace que el destello palpite, salvo con movimiento reducido; el icono de línea `Icons.Assistant` para la navegación) |
| Primitivos | `Button`, `Icon` (`Icons`), `Badge`, `StatusChip`, `CertaintyBadge`, `Callout`, `Kbd`, `Avatar`, `Card`, `Section`, `PageHeader`, `StatTile`, `ProgressBar` (medidores: uso, calidad, memoria), `Tooltip`, `InfoHint` (un botón (i) con una ventana emergente: motivos y explicaciones que de otro modo serían un párrafo por fila), `Disclosure` (una sección cerrada hasta que se pide: detalles de tarjetas, «Mostrar todos los dispositivos»), `Highlight` |
| Movimiento | `IndexScan`, `FrameSweep`, `Breathe`, `Orbit`, `SparkMorph`, `Assemble`, `ThinkingShimmer`, `SourcesFlyIn`, `Constellation`, `StreamCaret` (`StreamText`), `Skeleton`, `TypingIndicator`, `ModelWarmupMeter`, `LogoProgress`, `AuraBorder` - consulte [Movimiento](#motion) |
| Campos de entrada | `TextField`, `NumberField`, `Select`/`SelectOption`, `Checkbox` (también como interruptor), `RadioCards`, `SegmentedControl`, `TabBar`, `Tabs`/`TabPanel`, `FilterChip`, `SearchField`, `PathInput` |
| Datos | `DataTable` con `SortHeader` y `Pagination` (10/25/50), `RowActions`/`RowAction` y `Truncated` ([tablas adaptables](#responsive-tables)), `BarChart`, `LineChart` (`ChartSeries`, `ChartPoint`), `StackedBar` (`StackSegment`), `Sparkline`, `ActivityList` |
| Código y evidencia | `CodeBlock`, `CopyButton`, `SourceRef`, `SearchResultCard`, `EvidencePanel`, `TokenBudgetMeter`, `Stepper` |
| Grafo | `DependencyGraph`: botones de nodo sobre aristas SVG, estilos de certeza (verificado, documentado, inferido, desconocido), zoom, ajuste y desplazamiento, una lista alternativa por debajo de 720 px |
| Superposiciones y mensajes de respuesta | `Dialog` (`<dialog>` nativo; tamaños `Small`, `Medium`, `Large` y `Wide`, un cuadro de diálogo de maestro y detalle que ocupa casi toda el área visible y cuyos paneles se desplazan de forma independiente, a pantalla completa por debajo de 900 px), `ConfirmService` con `ConfirmHost`, `ToastService` con `ToastHost`, `Drawer`, `Menu`/`MenuItem` |
| Validación | `ErrorSummary` (`ValidationIssue`, `ValidationField`), `Section ErrorCount`, `Stepper Invalid`, `Error` de campo con `Id` |
| Chat de IA (`Components/Shared/Chat`) | `ChatAnswer`, `ChatSources`, `ChatOptionRow`, `ChatUsageView`, `ChatMemoryEditor`, `DownloadRow`, `ModelCapabilityBadges`, `ChatThinkToggle`, `ChatThinkHint`, `ChatModelChip`, `ChatModelPicker` (un cuadro de lista ARIA con flechas, Home/End, búsqueda al escribir y `aria-activedescendant`, un panel inferior por debajo de 720 px), `ModelCapabilityIcons`, `HfHitCard`, `HfDetailsPane` |
| Estados | `EmptyState`, `ErrorState`, `AccessDenied`, `StaleIndexNotice`, `DegradedModeNotice` |
| Datos en tiempo real | `PageVisibility` (la API Page Visibility mediante `ci.visibility`) y `Poller` (actualización periódica que se pausa mientras la pestaña está oculta y se ejecuta una vez cuando vuelve a estar visible) |

Nunca abra un cuadro de diálogo encima de otro: muestre el siguiente paso dentro de él.

### Gráficos {#charts}

- `LineChart` dibuja hasta cuatro series temporales en SVG puro: colores de gráfico 1-4 junto con patrones de trazo distintos (nunca solo el color), una
  línea de umbral opcional, una leyenda con los valores más recientes, `role="img"` con un resumen (valor mínimo, medio, máximo y más reciente
  por serie) y una tabla de datos visualmente oculta (como máximo 48 filas distribuidas de manera uniforme, siempre con la muestra más reciente). Las muestras separadas
  por un intervalo superior a `MaxGap` no se conectan, de modo que los datos que faltan se muestran como un hueco. `Fill` sombrea el área bajo cada línea, `Stacked` dibuja cada
  serie sobre las anteriores y `ShowTable` muestra los datos como una tabla visible con desplazamiento en lugar de la representación gráfica. `Resolution`
  indica qué representa un punto («Promedios por hora»). Las columnas que se activan al pasar el puntero (60 por gráfico) muestran los valores de su intervalo temporal, con el mínimo, el máximo
  y el percentil 95 cuando `ChartPoint` los incluye; las series de más de 1200 puntos se reducen por columna de píxeles (se conservan el primer punto, el más bajo, el más alto
  y el último).
- Las tablas ocultas de los gráficos se sitúan dentro de un contenedor `visually-hidden`: las tablas ignoran la anchura y el desbordamiento y, de lo contrario, ensancharían la página en
  los teléfonos.
- `StackedBar` muestra las partes de un todo en una barra, con una leyenda que repite cada parte como texto (los tonos 2 y 4 llevan un patrón de rayado).
- `TimeRangePicker` (`Components/Shared`) es el filtro temporal de todas las páginas de supervisión: intervalos predefinidos de 1 hora a 1 año (los intervalos superiores
  a `MaxDays`, la retención de los datos de la página, se desactivan e indican el motivo en su título; opcionalmente, *En directo*) y *Personalizado*
  con dos campos `datetime-local` limitados a la retención. Las páginas mantienen `TimeRangeSelection` en los parámetros de consulta de la URL y navegan con
  `replace: true`.

Los componentes de supervisión se encuentran en `Components/Shared`: `SystemIndicator` y `NotificationBell` (barra superior), `RequestAnalyticsView`,
los paneles de Monitor del sistema en `Components/Shared/SystemMonitor` y las utilidades de formato de `MonitoringUi`.

## Búsqueda global {#global-search}

El campo de la barra superior (`Components/Shared/GlobalSearch`) busca en todo lo que el usuario que ha iniciado sesión tiene permiso para ver. Ctrl+K o ⌘K (o `/` en
las páginas sin campo de búsqueda propio) sitúa el foco en él.

- **Patrón.** Un cuadro combinado ARIA (`role="combobox"`, `aria-expanded`, `aria-controls`, `aria-autocomplete="list"`,
  `aria-activedescendant`) con un cuadro de lista de secciones `role="group"` y filas `role="option"`. El foco permanece en el campo: ↑ y ↓
  cambian la opción activa (de forma cíclica), Enter la abre, Tab y Shift+Tab pasan a la primera opción del grupo siguiente o anterior y Escape
  cierra (o vuelve de un único grupo a todos los resultados). Enter sin ninguna opción activa y la última opción *Ver todos los resultados de
  «…»* abren la página de búsqueda con la consulta. Una región activa de prioridad baja anuncia el número de resultados cuando todos los grupos han respondido.
  `ci.js` (`ci.palette`) impide las acciones predeterminadas del navegador para estas teclas, cierra al hacer clic o situar el foco fuera, desplaza la
  opción activa hasta hacerla visible y guarda las búsquedas recientes y los elementos abiertos de cada usuario en `localStorage` (`ci-gs-recent:<user>`, seis de cada tipo).
- **Grupos** (`ContextIndex.Web.QuickSearch`), cada uno con los mismos requisitos de autorización que la página que abre: *Páginas y ajustes* (las etiquetas se buscan en el idioma de la
  interfaz y en inglés; las entradas de administración solo están disponibles para administradores), *Acciones*, *Proyectos*, *Código y documentación* (búsqueda por palabras clave
  en los proyectos que el usuario puede leer), *Entidades y símbolos*, *Conversaciones del chat* (las del propio usuario, por título y preguntas, nunca por respuestas),
  *Registros* (entradas del registro de indexación de los proyectos que el usuario puede leer: diagnósticos de las 5000 entradas más recientes y errores de las
  500 ejecuciones más recientes, por mensaje, archivo, etapa o componente; las rutas del servidor se ocultan y no se pueden buscar en los proyectos que el usuario no puede gestionar; una
  entrada abre el registro de su ejecución filtrado por su archivo), *Claves de API*, *Modelos* (administradores: todos los modelos de chat y de embeddings instalados;
  otros usuarios que han iniciado sesión: solo los modelos de chat que pueden elegir en el chat, por nombre para mostrar, mientras el chat esté habilitado), y, para
  los administradores, *Plugins* (solo los plugins activos de un paquete aprobado y sin cambios), *Usuarios*, *Clientes OAuth* y *Registro de auditoría* (las
  5000 entradas más recientes). `QuickSearchService` comprueba todas las reglas en el servidor, no el componente. Como máximo cinco elementos
  por grupo; *Mostrar todo en …* enumera un grupo con hasta 25.
- **Rendimiento.** Las coincidencias de páginas, ajustes y acciones se buscan en memoria de inmediato. Tras una pausa de 150 ms, los grupos de base de datos se ejecutan fuera del
  circuito (`CircuitWork`) y aparecen a medida que responden; cada pulsación cancela la consulta anterior. `QuickSearchPerformanceTests`
  mide cada grupo.
- **Disposición.** Los resultados se abren debajo del campo, con una anchura mínima de 600 px; por debajo de 720 px, el campo y los resultados se convierten en un panel a
  pantalla completa. Los títulos adoptan la dirección de su texto (`dir="auto"`); las rutas y las líneas de código se mantienen de izquierda a derecha en árabe. Las coincidencias se marcan
  con `Highlight`.

## Movimiento {#motion}

Quince animaciones, cada una con **un único significado fijo**: lo mismo siempre se mueve de la misma manera y nada más se mueve. Se construyen a partir de
la geometría real del símbolo (`docs/brand/README.md` en el repositorio: la cuadrícula de 64 unidades, la geometría simplificada del favicon a 32 px o menos) y los tokens,
en CSS puro y SVG (SMIL solo para `Orbit` y `SparkMorph`), en `wwwroot/css/motion.css`, y se utilizan únicamente a través de sus componentes
(`Components/UI`). La página de administración `/ui-kit` muestra cada una, animada y con movimiento reducido, con el tema vigente.

| # | Componente | Significado | Dónde |
|---|---|---|---|
| A1 | `IndexScan` | Carga genérica: se dibujan las líneas del índice | Carga de páginas y secciones (`Block`), la primera carga tras iniciar sesión (`Routes` *Authorizing*), más líneas de un documento, una descarga que se está verificando |
| A2 | `FrameSweep` | Botón ocupado / espera breve en línea | `Button Loading` (monocromo, con el color del botón; también el envío del registro por correo electrónico, las exportaciones y los métodos de inicio de sesión), el botón de envío de las páginas estáticas de cuenta tras una solicitud POST (inicio de sesión, doble factor, enlace de inicio de sesión, recuperación, configuración: `js/motion.js` copia `#ci-busy-mark` de la estructura de la página), comprobaciones de rutas, *Buscando* en la búsqueda global, la cola del chat, la carga de modelos y las búsquedas de herramientas, el cuadro de diálogo de reconexión |
| A3 | `Breathe` | En vivo / correcto | Vista en directo de Monitor del sistema, seguimiento en directo de Registros, *Exportando* en Observabilidad, un proyecto en modo de supervisión (*Supervisando cambios*), el endpoint MCP remoto (*Escuchando a clientes MCP*) |
| A4 | `Orbit` | Actividad en segundo plano | `StatusChip Running` (ejecuciones de indexación, también las programadas; instancias de modelos en proceso de carga) |
| A5 | `SparkMorph` | Empieza una respuesta | El avatar de la respuesta que se está escribiendo: el punto de marca se convierte en el destello del asistente y después palpita |
| A6 | `Assemble` | Inicio de la aplicación | La configuración inicial mientras el servidor se reinicia con la base de datos elegida |
| B1 | `ThinkingShimmer` | El modelo razona | La fase *Pensando* del chat y el panel de razonamiento abierto; el paso actual de la carga de un modelo |
| B2 | `SourcesFlyIn` | Recuperación | Las fases de búsqueda del chat (*Buscando en los orígenes indexados*, *Buscando en la web*, *Leyendo n fuentes*): una tarjeta por fuente recuperada, se reproduce una sola vez |
| B3 | `Constellation` | Se calcula un grafo | Búsqueda en Explorador de conocimiento, análisis de impacto, rastreo, impacto y diagrama de una entidad, el explorador de grafos |
| B4 | `StreamCaret` + `StreamText` | Transmisión | La respuesta que se está escribiendo: un cursor de texto luminoso y las palabras añadidas desde la última actualización aparecen gradualmente |
| B5 | `Skeleton` | Carga de datos | Tablas (`DataTable`), informes, páginas de análisis y supervisión, uso y estadísticas, el registro de auditoría |
| B6 | `TypingIndicator` | El modelo escribe | La línea de fase del chat antes de las primeras palabras, la lista de conversaciones (*Respondiendo…*), el indicador del modelo bajo el campo de entrada, el paso actual de una carga |
| B7 | `ModelWarmupMeter` | Se carga un modelo local | La respuesta en espera y la tarjeta del modelo (fila compacta): una celda por capa, GPU o CPU, según la asignación real de la carga |
| B8 | `LogoProgress` | Progreso determinado | Descargas de modelos y actualizaciones, subidas de plugins, ejecuciones de indexación, embeddings, la carga de un modelo hasta que se conoce su asignación |
| B9 | `AuraBorder` | Una tarea larga | Una respuesta que utiliza herramientas del proyecto, después de 8 s; una a la vez (la de mayor coste) |

- **Palabras, nunca solo movimiento.** Los estados de carga son regiones de estado con su texto (visible o para lectores de pantalla: `IndexScan`,
  `Constellation`, `Assemble`, `Skeleton`, la línea de estado de `SourcesFlyIn`); el progreso utiliza `role="progressbar"` con `aria-valuenow` y un
  `aria-valuetext` con las mismas palabras (`LogoProgress`, `ModelWarmupMeter`); `ThinkingShimmer` es texto real; los símbolos en sí tienen
  `aria-hidden`. Un `Button` ocupado mantiene `aria-busy` y `disabled`; una respuesta en transmisión mantiene `aria-busy`. Las celdas de CPU del medidor de preparación
  llevan un patrón de rayado y la leyenda nombra ambos dispositivos.
- **Movimiento reducido.** Con `prefers-reduced-motion` (`html.ci-rm`, establecido antes del primer renderizado) y dentro de cualquier `.is-reduced` (todos los
  componentes tienen `Reduced`): A1 una onda lenta de brillo, A2 el símbolo estático, A3 el punto se atenúa y recupera su brillo, A4 el punto permanece en su posición inicial, A5 y A6
  el símbolo terminado, B1 texto sin efectos, B2 las tarjetas simplemente aparecen, B3 el grafo completamente dibujado, B4 un cursor de texto inmóvil, B5 y B6 líneas inmóviles, B7 sin
  destellos, B8 sin suavizado (el progreso sigue actualizándose), B9 un anillo inmóvil sin resplandor. Sin scripts, `base.css` detiene todas las animaciones mediante
  la consulta de medios (las animaciones terminan de inmediato y las transiciones se desactivan: `transition-duration: 0s`, no una duración muy corta,
  para que un cambio de estilo se muestre en el mismo fotograma).
- **Rendimiento.** Transformación y opacidad cuando el efecto lo permite (el brillo, las tarjetas, el punto); las animaciones de trazo vuelven a pintar unas pocas
  rutas SVG; B9 vuelve a pintar un anillo y un resplandor difuminado en cada fotograma y se limita a una tarea larga. Ninguna animación modifica la disposición (el aura se dibuja
  fuera de la caja de contenido y la fila de la tarjeta del modelo mantiene su altura). `js/motion.js` marca los elementos raíz `.ci-motion` que están fuera de pantalla (IntersectionObserver)
  y la pestaña oculta: sus animaciones CSS se pausan, al igual que las líneas de tiempo de SMIL. Las partes de una animación que se repiten comparten un mismo periodo (con
  retardos escalonados dentro del mismo periodo), por lo que nunca se desincronizan; el progreso sigue valores reales, nunca un bucle de demostración.
- **De derecha a izquierda.** Los símbolos nunca se reflejan; el efecto de brillo y el brillo del esqueleto de carga avanzan en la dirección de lectura, la constelación
  se refleja y los intervalos de líneas de las fuentes se mantienen de izquierda a derecha.
- **Marca.** Mover partes del símbolo es una excepción aceptada solo para los estados de carga (`docs/brand/README.md`, «Animaciones de carga»);
  el logotipo estático nunca se anima.

## Acciones y etiquetas {#actions-and-labels}

Las acciones y la información nunca deben tener el mismo aspecto:

- **Las acciones son botones.** Cualquier elemento que haga algo (guardar, establecer un valor predeterminado, abrir un panel, navegar como llamada a la acción) es un
  `Button` (con `Href` cuando navega). `Variant` establece el peso visual: primario para la acción principal, secundario para las acciones normales,
  sin fondo para un énfasis bajo y de peligro para las destructivas. Los botones de alternancia establecen `Pressed` (`aria-pressed`, con una marca de verificación o un
  icono distinto en el estado activado, nunca solo el color).
- **La información es una insignia.** `Badge` y `StatusChip` nunca son interactivos: no tienen controlador de clic, enlace ni parada de tabulación. Indican el estado
  junto a las acciones que lo cambian (el modelo predeterminado muestra una insignia «Predeterminado» y todos los demás, un botón «Establecer como predeterminado»). Junto a
  los botones, las insignias utilizan las variantes suave o de contorno.
- **Las etiquetas de filtro solo sirven como filtros.** `FilterChip` es un conmutador de filtro (`Pressed`) o un filtro aplicado con un botón para quitarlo
  (`OnRemove`); una etiqueta sin ninguno de los dos lanza una excepción. No dé a los enlaces ni a los botones forma de cápsula o etiqueta.
- Las etiquetas de origen de los párrafos del chat de IA (`.ci-origin`) son información y nunca pueden recibir el foco; los marcadores de cita del texto (`P1`,
  `W1`) son los enlaces.

## Validación {#validation}

Cada problema de validación se muestra donde se produce y nada depende solo del color:

- **Campo:** `TextField`, `NumberField`, `Select` y `PathInput` reciben `Error` (o un `State` de error): borde de error, mensaje debajo del
  campo con un icono, `aria-invalid="true"` y `aria-describedby` apuntando al mensaje. Asigne un `Id` estable a los campos validados.
- **Sección:** `Section ErrorCount="n"` dibuja el borde de error y un marcador en el borde inicial (a la derecha en árabe) y añade una etiqueta «n
  problemas» al encabezado (consulte [Localización: Recuentos y plurales](./localization.md#counts-and-plurals)).
- **Asistente:** `Stepper Invalid` marca los pasos con problemas («!» y «Requiere atención» en lugar de la marca de verificación).
- **Resumen:** `ErrorSummary Issues=… Attempt=…` es un aviso de alerta que enumera cada problema como un botón «Etiqueta: mensaje» que desplaza la vista hasta
  el campo y sitúa el foco en él (`ci.form.focusField`). Cuando cambia `Attempt` (ha fallado un envío), el campo del primer problema recibe el
  foco una vez.
- Las **páginas** derivadas de `AppComponentBase` disponen de `ValidationAttempt`, `IssuesFor(new ValidationField(key, label, id), …)` (convierte las
  claves de validación del servicio en entradas de resumen en el orden del formulario), `IssuesOnlyFor` y `ErrorCountFor(keys)`.
- **Los botones de envío permanecen habilitados.** En lugar de deshabilitar el botón e indicar el motivo en otro lugar, el envío enumera lo que falta, lo marca
  y desplaza el foco hasta allí. Los valores obligatorios se señalan después del primer intento; los valores no válidos, mientras se escribe.
- Colores: `error` para bordes y marcadores (elementos no textuales 3:1: 8.3 en oscuro, 4.7 en claro sobre `surface`), `error-text` para mensajes (9.4 en oscuro, 5.9
  en claro sobre `error-soft`).

## Reconexión {#reconnection}

Cuando se interrumpe la conexión en vivo con el servidor (el circuito de Blazor), `Components/Layout/ReconnectModal.razor` muestra un
cuadro de diálogo modal en lugar del predeterminado del framework, que ignoraba el tema (un cuadro blanco con el texto claro del tema
oscuro).

- **Funciona sin el servidor.** `App.razor` lo representa de forma estática en cada página, fuera del árbol interactivo: los textos de
  todos los estados están en el marcado en el idioma de la interfaz, la cuenta atrás como un patrón por categoría de plural
  (`data-retrying`) y los colores son tokens del tema, de modo que sigue `data-theme`, también tras un cambio de tema mientras no se
  puede acceder al servidor.
- **Estados.** `wwwroot/js/reconnect.js` sigue los eventos `components-reconnect-state-changed` de `blazor.web.js`: reconexión (A2
  `FrameSweep`), la cuenta atrás hasta el siguiente intento (las reglas de plural de `PluralRules`, reproducidas en el script),
  *Servidor no disponible* con **Reintentar** y **Recargar la página** cuando el framework desiste, *Sesión en pausa* con **Reanudar**;
  un circuito que el servidor ya no tiene recarga la página.
- **Accesibilidad.** Un `<dialog>` nativo abierto con `showModal()` (la página de detrás queda inerte), nombrado por su título y
  descrito por su mensaje. Cada estado se anuncia una vez en una región activa cortés (la cuenta atrás no), el foco pasa a la acción
  principal, Escape no lo cierra mientras falte la conexión y las propiedades lógicas lo reflejan en árabe.
- **Pruebas.** `ReconnectModalTests` (bUnit: los textos en los nueve idiomas, las formas de la cuenta atrás frente al formato de plural
  del servidor) y `ReconnectDialogTests` (E2E: el navegador rechaza las conexiones del circuito; contraste en el tema claro, inglés y
  árabe, el estado fallido y la recuperación).

## Content-Security-Policy {#content-security-policy}

Todas las páginas de la aplicación se sirven con una Content-Security-Policy y un nonce por respuesta
(`src/ContextIndex.Web/Security/ContentSecurityPolicy.cs`):

```text
default-src 'self'; script-src 'self' 'nonce-…';
style-src 'self' 'unsafe-inline'; style-src-elem 'self' 'nonce-…'; style-src-attr 'unsafe-inline';
img-src 'self' data:; font-src 'self' data:; connect-src 'self' ws://<host> wss://<host>; frame-ancestors 'none'; base-uri 'self';
form-action 'self' <form targets>; object-src 'none'
```

Qué significa esto para los componentes:

- **Scripts**: archivos en `wwwroot/js` o scripts en línea que incluyen el nonce (`ContentSecurityPolicy.Nonce(HttpContext)`): lo incluyen el mapa de
  importaciones de Blazor, la página de referencia de la API y la página de configuración. No hay `'unsafe-inline'` para los scripts; cualquier otro script en línea o
  atributo de controlador de eventos se bloquea.
- **Elementos de estilo**: hojas de estilo de este origen, elementos `<style>` en línea **con el nonce**, y nada más. El cuadro de diálogo de reconexión es propio de la aplicación ([Reconexión](#reconnection)), por lo
  que Blazor nunca inserta la hoja de estilo en línea de su cuadro de diálogo predeterminado. La referencia de la API (Scalar) asigna el nonce a los elementos
  de estilo que crea mediante `<meta property="csp-nonce">` y `js/api-docs-csp.js`. Los elementos `<style>` inyectados sin
  el nonce se bloquean.
- Los **atributos de estilo** siguen permitidos (`style-src-attr 'unsafe-inline'`): los componentes establecen anchuras, alturas, colores y posiciones dinámicas
  (barras de progreso, medidores, gráficos, el explorador de grafos) con `style="…"`. El marcado proporcionado por los usuarios o los documentos se sanea antes de
  renderizarlo (sin atributos de estilo; `SafeMarkdown`, `ChatMarkdown`).
- `style-src 'self' 'unsafe-inline'` es solo la alternativa para los navegadores sin `style-src-elem` ni `style-src-attr` (Chromium anterior a
  75, Firefox anterior a 108, Safari anterior a 15.4).
- `form-action` también enumera la autoridad OIDC y el origen de redirección de un cliente OAuth cuando es necesario; `connect-src` permite el
  WebSocket del circuito en el host de la solicitud.

Los informes HTML tienen sus propias políticas, más estrictas: el informe de resumen (`ReportService.HtmlContentSecurityPolicy`) y el informe de
diagnóstico (`DiagnosticsHtmlReport.ContentSecurityPolicy`) solo permiten su propia hoja de estilo mediante su hash
(`ContentSecurityPolicyHash.Sha256`, calculado sobre el texto con finales de línea LF), `img-src data:` y nada más, y se sirven
con `sandbox` (sin scripts ni acceso al mismo origen).

## Reglas {#rules}

- **Solo datos reales.** Los componentes nunca muestran valores de ejemplo; las funciones que el backend no ofrece se ocultan o se deshabilitan con una
  explicación.
- **Nunca solo el color.** El estado, la certeza y la validación utilizan un icono y texto además del color.
- **Teclado.** Todas las acciones son accesibles mediante el teclado; los controles compuestos (controles segmentados, pestañas, menús) desplazan el foco con las
  teclas de flecha; Ctrl/⌘+K abre la búsqueda global, `/` sitúa el foco en el campo de búsqueda de la propia página (o, si no lo hay, en la búsqueda global); los cuadros de diálogo mantienen el foco en su interior
  y lo devuelven al elemento anterior al cerrarse.
- **Nombres.** Los botones que solo muestran un icono requieren `AriaLabel` (de lo contrario, el componente lanza una excepción); los botones de copia indican qué copian.
- **Regiones activas.** Las notificaciones emergentes utilizan una región de estado no intrusiva (para los errores, una región de alerta de anuncio inmediato, que se mantiene hasta que se descarta); las tareas prolongadas muestran
  un progreso determinado cuando se puede medir (`LogoProgress`), y los estados de carga describen su animación con palabras ([Movimiento](#motion)).
- **Títulos de página.** Una página establece el título de su pestaña con `<BrandedPageTitle>…</BrandedPageTitle>`, nunca directamente con
  `PageTitle`: el componente añade `· ContextIndex`, o el nombre de producto de un plugin de imagen de marca (marca blanca). Una prueba
  falla con cualquier otro `PageTitle`.
- **Secretos y rutas.** Los secretos se muestran una sola vez (al crear una clave de API) y nunca más; las rutas del servidor solo se muestran a los administradores.
- **Localización.** Todo el texto procede de los archivos de recursos; la prueba de integridad falla si encuentra texto en inglés escrito directamente en el marcado (consulte
  [Localización](./localization.md)).
- **De derecha a izquierda.** Utilice únicamente propiedades lógicas; los iconos direccionales se reflejan automáticamente; el código, las rutas, los identificadores y los números de las tablas mantienen la dirección
  de izquierda a derecha (consulte [Localización: De derecha a izquierda](./localization.md#right-to-left-arabic)).
- **Diseño adaptable.** La barra lateral se convierte en un panel desplegable por debajo de 1024 px; las páginas no deben presentar desplazamiento horizontal a 390 px. Las tablas se ajustan al contenedor en el que
  se encuentran a partir de 1200 px ([tablas adaptables](#responsive-tables)); el desplazamiento dentro de la región propia de una tabla es el último recurso en
  teléfonos.
- **Páginas sin márgenes interiores.** Una página cuyo elemento raíz tiene `ci-page-fullbleed` (el chat de IA) ocupa toda el área de contenido situada bajo la barra superior sin
  relleno y se desplaza dentro de sus propias regiones; aplique `position: relative` a los contenedores con desplazamiento para que los textos ocultos visualmente permanezcan dentro de
  ellos.

## Tablas adaptables {#responsive-tables}

Un `DataTable` se ajusta al contenedor en el que se encuentra: su región de desplazamiento es un contenedor de tamaño (`css/tables.css`), por lo que las columnas, los valores largos y las acciones de las filas
se adaptan al ancho del contenedor de la tabla, no al de la ventana: la misma tabla se ajusta a una sección de ancho completo a 1200 px, a una tarjeta de la mitad del ancho
a 1440 px y a un teléfono. `ResponsiveTableTests` (E2E) comprueba todas las páginas con tablas a 1200 y 1440 px.

- **Prioridad de las columnas.** Marque las columnas menos importantes en el encabezado y en la celda de cada fila con `ci-col-{tier}`: la columna solo se muestra
  mientras el contenedor tenga al menos el ancho correspondiente: `sm` 480 px, `md` 640 px, `lg` 860 px (una tabla de ancho completo a 1200 px), `xl` 1060 px (una
  tabla de ancho completo a 1440 px), `xxl` 1240 px. Las columnas sin marcar se muestran siempre.
- **Valores combinados.** `ci-merge-{tier}` muestra un elemento solo mientras las columnas `ci-col-{tier}` están ocultas, de modo que el valor de una columna oculta
  pasa a mostrarse debajo del de otra (`<div class="ci-cell-sub ci-merge-lg">…</div>`) en lugar de desaparecer.
- **Valores largos.** `<Truncated Text="…" />` mantiene un valor en una sola línea, lo recorta con puntos suspensivos y muestra el texto completo como
  información emergente; la columna se estrecha antes de que la tabla crezca. Los encabezados se dividen en varias líneas entre palabras cuando se reduce el ancho de la columna.
- **Acciones de las filas.** `<RowActions>` con `<RowAction Icon Label AriaLabel OnClick|Href />`: botones en la fila, que muestran solo sus iconos por debajo de
  `LabelsFrom` (la etiqueta se mantiene como nombre accesible y se convierte en la información emergente; `Labels="false"`: siempre iconos), un único menú *Acciones*
  por debajo de `MenuBelow`. Los atributos adicionales (`data-testid`) se aplican únicamente al botón de la fila.
- **MinWidth.** `DataTable MinWidth` es el recurso para teléfonos (por debajo de ese ancho, la tabla se desplaza dentro de su región), no el ancho para escritorio:
  manténgalo bajo (320 px) y deje que las prioridades ajusten la tabla.

## Pruebas {#tests}

- bUnit (`tests/ContextIndex.Web.Tests`): comportamiento de los componentes (`UiComponentTests`, `SharedComponentTests`, el catálogo de movimiento en
  `MotionComponentTests`), validación de formularios
  (`FormValidationUiTests`), páginas, búsqueda global (`GlobalSearchUiTests`), localización.
- Playwright (`tests/ContextIndex.E2ETests`): localizadores por rol y etiqueta y atributos `data-testid`; `MotionTests` registra qué
  animación muestra cada estado (el atributo `data-motion` de cada componente) y comprueba las versiones reducidas y la pausa fuera de pantalla;
  `ResponsiveAndAccessibilityTests`
  comprueba si hay desbordamiento horizontal en un área de visualización de 390 px y ejecuta comprobaciones estructurales de accesibilidad (nombres, etiquetas, regiones de referencia, referencias ARIA,
  identificadores duplicados) en las páginas principales; `ContentSecurityPolicyTests` comprueba la política en un navegador real.

## Las secciones de la página de componentes {#ui-kit-sections}

La página `/ui-kit` (administradores) se divide en estas secciones: <span class="ci-ui" data-key="KitButtons">Botones e identidad</span>, <span class="ci-ui" data-key="KitInputs">Campos de entrada</span>, <span class="ci-ui" data-key="KitStatus">Estado, certeza e insignias</span>, <span class="ci-ui" data-key="KitFeedback">Respuesta visual y superposiciones</span>, <span class="ci-ui" data-key="KitData">Tabla de datos</span>, <span class="ci-ui" data-key="KitStates">Estados vacío, de error y de acceso denegado</span>, <span class="ci-ui" data-key="KitCharts">Métricas y gráficos</span>, <span class="ci-ui" data-key="KitEvidence">Código, evidencias y grafo</span>, <span class="ci-ui" data-key="KitMotion">Animaciones</span>.

## Páginas relacionadas {#related-pages}

- [Localización](./localization.md).
- [Documentación y capturas de pantalla](./documentation.md): el sitio de documentación utiliza los mismos tokens de color y fuentes.
- [Arquitectura](./architecture.md).
- [Pruebas](./testing.md).
