---
title: Declaración de accesibilidad
description: Qué tan accesible es la interfaz web de ContextIndex. La norma (WCAG 2.2 nivel AA, que incluye el nivel AA de las WCAG 2.1 que exige eCH-0059), la conformidad alcanzada, las carencias conocidas y sus correcciones previstas, cómo se hizo la auditoría y cómo informar de una barrera.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex debe funcionar para todas las personas que lo administran o lo usan, también solo con el teclado, con un lector de
pantalla, con una lupa o en un idioma que se escribe de derecha a izquierda. Esta declaración indica hasta dónde llega hoy la interfaz
web, sin maquillar nada.

## Norma y alcance {#scope}

El objetivo es el **nivel AA de las WCAG 2.2**. Incluye todos los criterios del nivel AA de las WCAG 2.1, el nivel al que remiten la
norma suiza de accesibilidad **eCH-0059** (versión 3) y la norma europea EN 301 549, y añade seis criterios de los niveles A y AA.

La declaración abarca la interfaz web de ContextIndex tal como se describe en esta versión de la documentación: las páginas de la
aplicación (espacio de trabajo, supervisión, IA, desarrolladores y administración) con sus pestañas, cuadros de diálogo y paneles
laterales, las páginas de inicio de sesión y la configuración inicial, en el tema claro de ContextIndex y en el tema oscuro del
complemento [Dark Mode](../plugins/dark-mode.mdx). La interfaz se probó en inglés y en árabe (de derecha a izquierda); los otros siete
idiomas usan las mismas páginas y la misma disposición y no se probaron uno por uno. No se incluyen:

- las páginas y los ajustes que los [complementos](../administration/plugins) añaden a la interfaz (solo se comprobó el marco que los
  rodea, con un complemento de ejemplo);
- la referencia interactiva de la API en `/api/docs`, un componente de terceros;
- este sitio de documentación, la línea de comandos y las interfaces MCP y HTTP.

## Estado de conformidad {#conformance-status}

**ContextIndex es parcialmente conforme con el nivel AA de las WCAG 2.2.** *Parcialmente conforme* significa que algunas partes de la
interfaz aún no son plenamente conformes. Las que conocemos figuran en [Carencias conocidas](#known-gaps). No se probaron todos los
criterios (véase [Cómo se probó](#how-it-was-tested)), así que no afirmamos que todo lo demás sea conforme.

Qué comprobó la auditoría y encontró que funciona:

- **Teclado:** los recorridos principales funcionan solo con el teclado: la navegación por la barra lateral, el menú de las ventanas
  estrechas, guardar y descartar ajustes, los cuadros de diálogo y paneles laterales, la búsqueda global, el menú de usuario y la
  tienda de complementos. La primera pulsación de <kbd>Tab</kbd> al principio de una página llega a <span class="ci-ui" data-key="SkipToContent">Saltar al contenido</span>. Tras cambiar de página, el
  foco pasa al título de la página nueva o se queda en la entrada de menú usada. <kbd>Esc</kbd> cierra cuadros de diálogo, paneles
  laterales, menús y la búsqueda global, y el foco vuelve al control que los abrió. Mientras el menú de una ventana estrecha está
  abierto, no se puede acceder a la página que queda detrás. Después de guardar o descartar ajustes, el foco vuelve a donde estabas.
  Las teclas se describen en [Teclado](../user-guide/interface#keyboard).
- **Estructura:** cada página tiene un título principal, puntos de referencia para la navegación, la barra superior y el contenido
  principal, y el idioma y el sentido de escritura del idioma elegido (`lang`, y `dir="rtl"` en árabe).
- **Nombres y estados:** los botones que solo muestran un icono tienen un nombre accesible, los campos de formulario tienen etiquetas,
  y las ayudas y los mensajes de error están vinculados a sus campos. Los avisos, el progreso y los resultados de búsqueda se anuncian
  mediante regiones activas.
- **Color:** el texto alcanza el contraste exigido en ambos temas, y los bordes de los controles y los indicadores de foco alcanzan
  al menos 3:1 sobre todas las superficies en ambos temas. Un estado nunca se indica solo con el color, y los enlaces dentro del texto
  están subrayados.
- **Zoom y pantallas pequeñas:** las páginas se reorganizan a 640 y 320 píxeles CSS (una ventana de 1280 píxeles con zoom del 200 % y
  del 400 %) sin desplazamiento horizontal; las tablas anchas y el código se desplazan dentro de su propio cuadro.
- **Movimiento:** las animaciones siguen el ajuste *reducir movimiento* del sistema operativo; con él, nada sigue moviéndose
  ([Animaciones y movimiento reducido](../user-guide/interface#reduced-motion)).
- **De derecha a izquierda:** en árabe la disposición se refleja (barra lateral a la derecha, flechas invertidas), mientras que el
  código, las rutas y los números siguen de izquierda a derecha.
- **Los criterios que añadieron las WCAG 2.2:**
  - *2.4.11 Foco no oculto:* la barra superior fija y la barra de guardado fija nunca tapan el control que tiene el foco; la página deja
    espacio para ambas cuando se desplaza hasta él.
  - *2.5.7 Movimientos de arrastre:* nada requiere arrastrar. El lienzo del grafo también se puede mover sin arrastrar: haga clic en un
    nodo y use los botones de zoom, que llevan el nodo seleccionado al centro; <span class="ci-ui" data-key="FitToView">Ajustar a la vista</span> muestra todo el grafo.
  - *2.5.8 Tamaño del objetivo:* los botones y los campos miden al menos 32 píxeles de alto; los enlaces más pequeños y la (i) de una
    explicación miden al menos 24 píxeles o mantienen esa distancia con sus vecinos.
  - *3.2.6 Ayuda consistente:* la ayuda y la documentación están siempre en el mismo lugar, en la barra superior y en el menú de usuario.
  - *3.3.7 Entrada redundante:* la configuración inicial y los pasos de un proyecto nuevo conservan lo que haya introducido cuando vuelve
    atrás; solo la contraseña nueva se pide dos veces, para confirmarla.
  - *3.3.8 Autenticación accesible:* iniciar sesión no exige ningún acertijo ni prueba de memoria. Los gestores de contraseñas pueden
    rellenar el nombre de usuario, la contraseña y el código de un solo uso, se permite pegar, y las claves de acceso y los enlaces de
    inicio de sesión por correo no necesitan ninguna contraseña.

## Carencias conocidas {#known-gaps}

| Barrera | Criterio WCAG | Corrección prevista |
|---|---|---|
| Ninguna persona ha recorrido todavía la interfaz con lectores de pantalla (NVDA, JAWS, VoiceOver, TalkBack) u otras tecnologías de apoyo, y personas con discapacidad no la han probado. Las comprobaciones automáticas y la revisión del código fuente no encuentran todas las barreras. | Todos | Una prueba con lectores de pantalla y con usuarios antes de la primera versión pública. |
| No se probaron de forma sistemática: el espaciado del texto, el contenido que aparece al pasar el puntero o al recibir el foco, los límites de tiempo, la redacción de las alternativas textuales, de los títulos y de las sugerencias de error, la ampliación solo del texto y el manejo con teclado fuera de los recorridos principales (por ejemplo en el grafo interactivo). | Entre otros 1.4.12, 1.4.13, 2.2.1, 2.1.1 | Parte de la prueba con lectores de pantalla y con usuarios. |

La parte «Index» del logotipo de ContextIndex en la barra lateral usa el color de la marca, por debajo de 4,5:1 en el tema claro. No
es una carencia: las WCAG eximen el texto que forma parte de un logotipo, y el enlace que lo rodea tiene su propio nombre accesible.

## Cómo se probó {#how-it-was-tested}

La auditoría se hizo por primera vez el 28 de noviembre de 2026, se amplió y repitió el 3 de diciembre de 2026 y se extendió a los
criterios de las WCAG 2.2 el **11 de diciembre de 2026** en la versión de desarrollo de ContextIndex. Consiste por completo en pruebas automáticas en un navegador real y en una revisión del código fuente; no
incluye ninguna prueba manual hecha por una persona.

- **Reglas:** [axe-core](https://github.com/dequelabs/axe-core) 4.13 con las reglas de los niveles A y AA de las WCAG 2.0, 2.1 y 2.2,
  ejecutado en Chromium mediante Playwright en 78 direcciones de página (69 con sesión de administrador, 9 sin iniciar sesión) y en
  cada pestaña adicional de las páginas con pestañas, la configuración inicial, el segundo paso de inicio de sesión con una aplicación
  de autenticación, la página de consentimiento para aplicaciones, una conversación con respuesta, la tienda de complementos con
  complementos y su panel de detalle, dos cuadros de diálogo, el panel de notificaciones, la búsqueda global y el menú de usuario. En
  cada caso en inglés y en árabe (algunos pasos intermedios solo en inglés), en el tema claro y en el oscuro. El tema oscuro se probó
  con un sustituto que tiene los valores de color del complemento Dark Mode.
- **Comprobaciones en el navegador** de lo que axe no puede decidir: idioma y dirección de las páginas, el enlace para saltar al
  contenido y los puntos de referencia, un foco visible en los 40 primeros controles que alcanza el teclado en tres páginas, sin
  trampas de teclado, <kbd>Esc</kbd> y el retorno del foco en cuadros de diálogo y ventanas emergentes, los recorridos con teclado
  citados arriba, ningún desplazamiento horizontal a 640 y 320 píxeles CSS en cada página y pestaña, y ningún movimiento continuo con
  movimiento reducido.
- **Revisión del código fuente** de los componentes compartidos (diálogos, menús, campos, avisos, barras de progreso, gráficos,
  tablas) y de la hoja de estilos de derecha a izquierda, y cálculo del contraste de los tokens de color. Los criterios de las WCAG 2.2
  que axe no puede decidir (foco no oculto, arrastre, ayuda consistente, entrada redundante, autenticación accesible) se comprobaron en
  el código fuente: las barras fijas, cada interacción de arrastre, los enlaces de ayuda de la estructura de la aplicación, los pasos de
  los formularios de varios pasos y las páginas de inicio de sesión.

Los hallazgos están en el documento de auditoría del repositorio (`docs/ACCESSIBILITY-AUDIT.md`).

## Comprobar la accesibilidad usted mismo {#check-yourself}

Las **WCAG** (Web Content Accessibility Guidelines del W3C) son la norma internacional que hace que el software web se pueda usar por
personas con baja visión, personas que solo usan el teclado, personas daltónicas y usuarios de lectores de pantalla. La norma suiza
eCH-0059 se basa en ellas. La mayoría de las barreras se encuentran sin herramientas especiales:

1. **Solo el teclado:** deje el ratón a un lado. <kbd>Tab</kbd> y <kbd>Mayús</kbd>+<kbd>Tab</kbd> pasan de un control a otro,
   <kbd>Intro</kbd> abre o activa, <kbd>Esc</kbd> cierra cuadros de diálogo y menús. Un marco de foco visible debe mostrar siempre dónde
   está, y nunca debe quedarse atascado.
2. **Lector de pantalla:** en Windows, inicie el Narrador con <kbd>Ctrl</kbd>+<kbd>Win</kbd>+<kbd>Intro</kbd>; en macOS, VoiceOver con
   <kbd>Cmd</kbd>+<kbd>F5</kbd>; en Linux, Orca. Cada botón, campo y mensaje debe leerse con un nombre que tenga sentido.
3. **Zoom y ventanas estrechas:** amplíe al 200 % (<kbd>Ctrl</kbd> o <kbd>Cmd</kbd> y <kbd>+</kbd>) o haga la ventana muy estrecha
   (320 píxeles). Nada debe desaparecer, quedar cortado ni superponerse.
4. **Análisis automático:** instale la extensión gratuita para el navegador *axe DevTools*, abra su pestaña en las herramientas de
   desarrollo del navegador y elija *Scan all of my page*. Encuentra nombres que faltan, contraste insuficiente y ARIA no válido.

**Para desarrolladores:** la auditoría automática se ejecuta con las pruebas de extremo a extremo:

```bash
dotnet test --project tests/ContextIndex.E2ETests -c Release --filter-class "ContextIndex.E2ETests.Tests.Accessibility*"
```

Una nueva infracción grave o crítica de axe-core hace fallar las pruebas, igual que una página que se desplaza en horizontal con
zoom del 200 % o del 400 % o que sigue moviéndose con movimiento reducido. Las infracciones de axe conocidas, revisadas y aceptadas por
ahora, figuran en `tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json`, cada una con la regla, la página, el elemento, el
motivo y la corrección prevista; el cambio que corrige una elimina su entrada, de modo que la lista solo puede acortarse.

Si encuentra una barrera, comuníquela como se describe en [Comentarios y contacto](#feedback).

## Comentarios y contacto {#feedback}

Si algo de ContextIndex le resulta difícil o imposible de usar, díganoslo. Abra una incidencia en el
[repositorio de ContextIndex](https://github.com/context-index/ContextIndex/issues) y añada la etiqueta `accessibility`. Describa la
página, lo que intentaba hacer, lo que ocurrió, y su navegador y su tecnología de apoyo (por ejemplo, *Firefox con NVDA*). Una barrera
que impide una tarea se corrige como cualquier otro error que impide una tarea.

## Páginas relacionadas {#related}

- [La interfaz](../user-guide/interface): las partes que comparten todas las páginas, el teclado y el diseño en el teléfono
- [Localización](../developer-guide/localization): los nueve idiomas y el diseño de derecha a izquierda
- [Sistema de diseño](../developer-guide/design-system): los tokens de color y los componentes
