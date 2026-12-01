---
title: "Localización"
description: "Los nueve idiomas de la interfaz: archivos de recursos, cómo se elige el idioma, árabe de derecha a izquierda, formatos, fuentes, cómo añadir textos e idiomas y las pruebas que los verifican."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

La interfaz web está disponible en nueve idiomas. Esta página explica dónde se encuentran los textos, cómo se determina el idioma de una solicitud, qué implica
la disposición de derecha a izquierda para el marcado y los estilos, y cómo añadir un texto o un idioma completo sin que fallen las pruebas.

La API HTTP, las herramientas MCP y los registros se mantienen en **inglés** de forma deliberada: sus mensajes son estables y fáciles de buscar. La interfaz muestra
esos mismos mensajes del servicio traducidos (consulte [Mensajes del servicio](#service-messages)).

## Los nueve idiomas {#the-nine-languages}

La lista es `UiLanguages.All`, en `src/ContextIndex.Web/UiLanguages.cs`, y sigue el orden del selector de idioma. El middleware de
localización de solicitudes, el endpoint `/culture/set` y el selector la consultan.

| Código | Idioma (nombre nativo) | Bandera en el selector | Dirección | Notas |
|---|---|---|---|---|
| `en` | English | Estados Unidos (`us.svg`) | de izquierda a derecha | Predeterminado y de reserva (los recursos neutros) |
| `de` | Deutsch | Suiza (`ch.svg`) | de izquierda a derecha | Tratamiento informal «du», ortografía del alemán estándar de Suiza |
| `ar` | العربية | Siria (`sy.svg`, la bandera actual adoptada en 2025) | **de derecha a izquierda** | Árabe estándar moderno |
| `tr` | Türkçe | Turquía (`tr.svg`) | de izquierda a derecha | |
| `fr` | Français | Francia (`fr.svg`) | de izquierda a derecha | |
| `es` | Español | España (`es.svg`) | de izquierda a derecha | España |
| `it` | Italiano | Italia (`it.svg`) | de izquierda a derecha | |
| `pt` | Português | Portugal (`pt.svg`) | de izquierda a derecha | Portugués europeo |
| `el` | Ελληνικά | Grecia (`gr.svg`) | de izquierda a derecha | |

:::note[Traducciones asistidas por ordenador]

El proyecto mantiene las versiones en inglés y alemán. Los demás idiomas se tradujeron con asistencia de IA y se comprueban
automáticamente (conjunto completo de claves, marcadores de posición, ausencia de valores vacíos) y mediante la revisión de la interfaz, pero aún no los han revisado hablantes nativos.
Se agradecen las correcciones de hablantes nativos: modifique `SharedResource.<code>.resx` en una solicitud de incorporación de cambios (consulte
[Contribuciones y versiones](./contributing.md)).

:::

## Dónde se encuentran los textos {#where-the-texts-live}

Todos los archivos de recursos están en `src/ContextIndex.Web/Resources/`. El inglés es el archivo de recursos neutro (sin sufijo de idioma); cada uno de los demás
idiomas tiene un archivo por conjunto de recursos.

| Conjunto de recursos | Archivos | Se lee mediante | Contenido |
|---|---|---|---|
| `SharedResource` | `SharedResource.resx` y `SharedResource.<code>.resx` (ocho archivos) | `IStringLocalizer<SharedResource>` (el `L[...]` de los componentes) | Todos los textos de la interfaz y las traducciones `Svc_<Code>` de los mensajes del servicio |
| `ApiDocs` | `ApiDocs.resx` y `ApiDocs.<code>.resx` (ocho archivos) | `ApiDocsLocalizer` | El texto legible por personas del documento OpenAPI para la referencia de la API en `/api/docs` |
| `ScalarUi` | `ScalarUi.resx`, `ScalarUi.it.resx`, `ScalarUi.tr.resx`, `ScalarUi.el.resx` | `ApiReferenceLocalization` | Los textos de la interfaz de la referencia de la API (Scalar) para los idiomas que Scalar no incluye |

Cuando falta una clave en un idioma, se utiliza el texto en inglés como alternativa, en todas las referencias culturales del idioma (`pt-PT` y `pt-BR` usan `pt`,
`de-CH` usa `de`). Hasta que el proyecto se haga público, una clave así es una **traducción pendiente**: los cambios añaden los textos nuevos solo en inglés,
las pruebas informan de las claves pendientes (su número y las primeras) en lugar de fallar, y las traducciones se hacen una sola vez, en la pasada de
traducción previa a la publicación. Esa pasada termina con las pruebas ejecutadas con `CONTEXTINDEX_STRICT_TRANSLATIONS=1`, donde una traducción pendiente
vuelve a fallar, de modo que ninguna llega a una versión publicada (consulte [Pruebas](#tests)).

### Nombres de las claves {#key-names}

Las claves usan PascalCase y suelen comenzar con el prefijo de su área, para que los textos relacionados queden juntos al ordenarlos. Los prefijos más habituales son:
`Ai` (modelos de IA locales), `Chat`, `Ntf` (notificaciones), `Plugin`, `Mon` (supervisión), `Gx` (explorador de grafos), `Model`, `Project`,
`Upd` (actualizaciones), `Diag` (diagnóstico), `Db`, `Database` y `Storage`, `Rn` (notas de la versión), `Gs` (búsqueda global), `Nav`
(navegación), `Setup` y `Svc_` para los mensajes del servicio. Elija el prefijo de la página o del componente al que pertenece el texto.

### Cantidades y plurales {#counts-and-plurals}

Un texto con una cantidad usa un argumento de plural de estilo ICU, de modo que se lea «1 proyecto» y «2 proyectos», y el árabe disponga de sus seis formas:

```xml
<value>{0, plural, one {# project} other {# projects}}</value>                         <!-- en -->
<value>{0, plural, zero {# مشروع} one {مشروع واحد} two {مشروعان} few {# مشاريع} many {# مشروعًا} other {# مشروع}}</value>  <!-- ar -->
```

- `IStringLocalizer<SharedResource>` es `PluralStringLocalizer` (`AddUiLocalization()`): `L["ProjectCount", n]` elige la forma según
  las reglas de plural del idioma de la interfaz (`Localization/PluralFormat.cs`, CLDR). El inglés, el alemán, el turco, el español, el italiano, el portugués
  europeo y el griego tienen `one` (exactamente 1) y `other`; el francés tiene `one` (0 y 1) y `other`; el árabe tiene `zero`, `one`, `two`,
  `few` (3–10), `many` (11–99) y `other`. Una forma exacta `=0 {…}` tiene prioridad sobre las categorías.
- `#` es la cantidad tal como se ha pasado (con el mismo formato que `{0}`); una forma puede contener otros marcadores de posición (`{1}`). Use un argumento por
  sustantivo cuantificado: `{0, plural, …} · {1, plural, …}`. El argumento puede ser un número o un número ya formateado («1234»).
- Cada idioma incluye exactamente sus categorías y cada forma muestra `#` (el árabe puede escribir cero, uno y dos con palabras: «مشروع واحد»,
  «مشروعان»). Haga que los verbos y adjetivos concuerden dentro de la forma («1 archivo falló» / «2 archivos fallaron»). Nunca escriba «(s)».
- Las notificaciones usan las mismas reglas en el idioma del destinatario (`ResxNotificationTextLocalizer`). Los mensajes del servicio (`Svc_*`) conservan
  exactamente el texto en inglés del servidor, porque se utiliza para encontrar la traducción mediante una coincidencia. Los textos a los que otro módulo aplica el formato por sí mismo
  (el informe de diagnóstico, `DiagRpt*`) siguen siendo cadenas de formato simples.

### Mensajes del servicio {#service-messages}

Los errores de validación y de dominio de los servicios son plantillas en inglés en `ContextIndex.Core.Text.ServiceMessages`, por ejemplo,
`A project with id '{0}' already exists.` La API HTTP los devuelve en inglés. La interfaz los traduce mediante
`ServiceMessageLocalizer`: el mensaje se compara con las plantillas en inglés y se aplica formato al recurso `Svc_<Code>` (en este caso,
`Svc_ProjectIdExists`) con los argumentos capturados. Un mensaje sin plantilla o sin recurso se muestra
sin cambios. Por tanto, una nueva plantilla en `ServiceMessages` necesita `Svc_<Code>` en los nueve archivos `SharedResource`.

## Cómo se determina el idioma de una solicitud {#how-a-request-gets-its-language}

`ContextIndexWebHost` llama a `UseRequestLocalization` con el inglés como referencia cultural predeterminada y los nueve idiomas como referencias culturales
admitidas, y con un único proveedor de referencia cultural para las solicitudes: la cookie de referencia cultural `.AspNetCore.Culture` que establece el selector de idioma. Sin
la cookie, la interfaz está en inglés. Ni el encabezado `Accept-Language` del navegador ni `?culture=` / `?ui-culture=` en la cadena de
consulta cambian el idioma, por lo que un navegador configurado en alemán muestra inglés hasta que el usuario elige un idioma. El paquete de diagnóstico
también sigue la cookie; no tiene parámetros de referencia cultural.

Una referencia cultural que no sea una de las nueve (por ejemplo, `ja`) recurre al inglés; una referencia cultural regional utiliza su idioma (`de-CH` utiliza
`de`, `ar-SY` utiliza `ar`).

### El selector de idioma {#the-language-picker}

El selector (`Components/UI/LanguageSwitch.razor`) está en la barra superior y en las páginas de inicio de sesión, configuración inicial y consentimiento. Cada idioma es un
enlace a `/culture/set?culture=<code>&returnUrl=…` (`Security/AccountEndpoints.cs`), que:

- almacena la cookie de referencia cultural `.AspNetCore.Culture` durante **un año** (HttpOnly, `SameSite=Lax`, marcada como esencial);
- si el usuario ha iniciado sesión, también guarda el idioma como su **idioma de las notificaciones**: las notificaciones por correo electrónico, Telegram y webhook
  se escriben en el último idioma que eligió el usuario;
- vuelve a `returnUrl` (solo direcciones locales). Un código desconocido no cambia nada.

El selector es un elemento desplegable `<details>`: el botón muestra la bandera actual y el código abreviado (`EN`, `AR` …) y tiene el nombre
«Idioma: English» (`LanguagePickerLabel`) para los lectores de pantalla; la lista muestra la bandera y el nombre nativo de cada idioma. Funciona
sin scripts; `wwwroot/js/ci.js` añade las teclas de flecha, Inicio/Fin, Escape y el cierre al hacer clic fuera. Las banderas son decorativas
(`alt=""`), archivos SVG alojados en el propio servidor procedentes de [flag-icons](https://github.com/lipis/flag-icons) (MIT, `wwwroot/lib/flag-icons`, incluidos en
`THIRD-PARTY-NOTICES.md`), porque Windows no representa los emojis de banderas.

### Las actualizaciones en tiempo real conservan la referencia cultural del usuario {#live-updates-keep-the-users-culture}

La referencia cultural se propaga con el contexto de ejecución. De lo contrario, un evento generado por un hilo en segundo plano (el progreso del indexador, el muestreador del sistema, una
descarga, un temporizador, un cambio de otro usuario) renderizaría una página con la referencia cultural de ese hilo: el idioma y el formato de hora del
servidor en lugar de los del usuario. `CircuitCulture` captura las referencias culturales del circuito cuando se crea un componente, y
`CultureAwareComponentBase` y `CultureAwareLayoutComponentBase` (en `Components/UI`) las aplican en cada `InvokeAsync`. Las páginas obtienen
este comportamiento mediante `AppComponentBase`. Derive los componentes nuevos que rendericen eventos en segundo plano de una de estas clases base
(`CircuitCultureTests`).

## Formatos {#formats}

Las fechas y los números usan la referencia cultural de formato del idioma de la interfaz (`UiLanguages.FormattingCulture`). El árabe es la excepción para
los datos técnicos: dígitos latinos (0-9), `.` como separador decimal y `,` como separador de grupos, el calendario gregoriano, fechas numéricas
`dd/MM/yyyy` (`20/11/2026`) y horas en formato de 24 horas (`HH:mm`, `HH:mm:ss`) sin caracteres de control bidireccional. La interfaz muestra principalmente
tamaños, latencias, versiones, números de línea y marcas de tiempo que los usuarios comparan con registros, código y otras herramientas.

## De derecha a izquierda (árabe) {#right-to-left-arabic}

`Components/App.razor` renderiza `<html lang="@UiLanguages.Current.Code" dir="@UiLanguages.Current.Direction">`, por lo que las páginas en árabe tienen
`dir="rtl"`. La disposición se refleja automáticamente siempre que los estilos sigan estas reglas:

- **Solo propiedades lógicas.** `margin-inline-start/end`, `padding-inline`, `inset-inline-start/end`, `border-inline-start/end`,
  `text-align: start/end`, `float: inline-end`, nunca `left`/`right` para la disposición. Así, la cuadrícula de la estructura general sitúa la barra lateral a la derecha,
  y los paneles deslizantes, menús, notificaciones emergentes y desplegables se abren desde el lado opuesto. Los valores físicos solo se conservan cuando la geometría no debe
  reflejarse (números de línea del código, el área del grafo, las áreas de trazado de los gráficos, una descripción emergente centrada).
- **Los iconos direccionales se reflejan.** `Icon` añade `ci-icon-flip` a las flechas, los chevrones y los iconos de contraer/expandir, enviar y cerrar sesión
  (`Icons.IsDirectional`), y `css/rtl.css` los refleja. Use `ci-flip-rtl` para las flechas de texto que apuntan «hacia delante». El separador de la ruta de
  navegación también se refleja.
- **Zonas de izquierda a derecha.** El código (`code`, `pre`, `kbd`, `samp`, los bloques de código y el visor de código fuente), los valores monoespaciados (`ci-mono`:
  rutas, identificadores, claves, versiones), los números de las tablas (`ci-num`), el indicador de recursos, el lienzo del grafo y las áreas de trazado de los gráficos mantienen
  la dirección de izquierda a derecha (`direction: ltr; unicode-bidi: isolate`). Añada `ci-ltr` a otros elementos cuyo orden no deba alterarse. Los extractos de
  búsqueda y las líneas de los documentos usan `unicode-bidi: plaintext`, de modo que cada línea adopta la dirección de su propio texto.
- **Sin espaciado entre letras** en el texto árabe: separaría las letras enlazadas. `css/rtl.css` establece `letter-spacing: 0` para
  todo excepto el código y `ci-mono`, y una altura de línea ligeramente mayor. El logotipo tipográfico «ContextIndex» mantiene las letras latinas y su espaciado.
- **Los gráficos y grafos** mantienen sus ejes y su disposición de izquierda a derecha; las leyendas, las barras de herramientas y las etiquetas siguen la dirección de la página.

`css/rtl.css` contiene únicamente lo que las propiedades lógicas no pueden expresar. Se carga después de los estilos de ámbito de los componentes.

## Fuentes {#fonts}

Las fuentes se alojan en el propio servidor, en `src/ContextIndex.Web/wwwroot/fonts` (SIL Open Font License 1.1, archivos de licencia `OFL-*.txt`); la
interfaz no carga nada desde un servicio de fuentes. `css/fonts.css` las declara con un `unicode-range`, de modo que el navegador descarga un subconjunto
solo cuando una página contiene sus caracteres.

| Fuente | Subconjuntos | Uso |
|---|---|---|
| Inter | Latino, latino extendido (turco), griego | Texto de la interfaz (`--ci-font-ui`) |
| JetBrains Mono | Latino, latino extendido, griego | Código y valores monoespaciados (`--ci-font-mono`); la lista de fuentes incluye Noto Sans Arabic inmediatamente después, para que el texto árabe dentro de un elemento monoespaciado conserve sus letras enlazadas mientras las letras latinas y los dígitos siguen siendo monoespaciados |
| Noto Sans Arabic | Árabe | Texto árabe |
| Space Grotesk | Latino, latino extendido | El logotipo tipográfico y el texto destacado (`--ci-font-display`) |

Los demás sistemas de escritura recurren a las fuentes del sistema. El texto que no es código ni un identificador (cantidades, etiquetas) usa la fuente de la interfaz; use
`font-variant-numeric: tabular-nums` donde los dígitos deban alinearse.

## Reglas de traducción {#translation-rules}

- Mantenga exactamente los marcadores de posición `{0}`, `{1}` … (reordénelos para conseguir un orden de palabras natural), los nombres de productos y protocolos, los identificadores de código,
  las claves de configuración, los nombres de archivo, las URL, los `<tokens>` y las teclas (`Ctrl+K`, `Enter`).
- **Alemán**: tratamiento informal («du», «dein», «dir»; imperativos como «Wähle», «Speichere»; «du» en minúscula) y ortografía
  suiza: nunca «ß» («Grösse», «schliessen»). No se permiten «Sie», «Ihr» ni «Ihnen» con mayúscula en ningún lugar: una frase que empiece
  por «Sie» con el sentido de «ellos» debe nombrar su sujeto en su lugar («Diese Ordner werden …»), para que no pueda interpretarse como tratamiento formal.
- **Italiano**: se dirige al usuario con «tu» (imperativos como «Seleziona», «puoi», «tuo»); las etiquetas y las instrucciones de las
  páginas de administración pueden usar el infinitivo impersonal.
- **Francés, español, portugués, griego y turco**: usan el registro formal (vous, usted, la tercera persona «Selecione»/«pode»,
  εσείς, siz). **Árabe**: árabe estándar moderno en la segunda persona del singular masculino (los botones usan sustantivos verbales: حذف، حفظ).
  `pt` usa vocabulario del portugués europeo. **Turco**: nunca añada un sufijo de caso a un marcador de posición; reformule la frase.
- Los textos que el usuario envía a un asistente de IA (indicaciones de chat sugeridas, la indicación generada para pgvector) pueden dirigirse al asistente
  de manera informal.
- Puntuación propia del idioma: español `¿…?`, griego `;` como signo de interrogación, árabe `؟ ؛ ،`, francés con espacio de no separación antes de
  `: ; ? !` en los textos de la interfaz, «…» donde lo tenga el inglés.
- Mantenga la terminología de las traducciones existentes (proyecto, carpeta de origen, ejecución de indexación, entidad, evidencia, fragmento, embedding …).
  El **árabe** tiene sus propias reglas de estilo, a continuación.

### Estilo del árabe {#arabic-style}

La interfaz en árabe debe leerse como si se hubiera escrito en árabe, no traducida palabra por palabra del inglés:

- **«Code»** es «الكود البرمجي» en su primera mención en un texto y «الكود» después; **«source code»** es «الكود المصدري».
  Nunca «شيفرة» en ninguna forma (الشيفرة، الشيفرة البرمجية، الشيفرة المصدرية، شيفرته): `TranslationStyleTests` falla si la encuentra. Las
  etiquetas muy cortas con poco espacio pueden usar «الكود» o «كود» solos (la etiqueta de tipo «كود», el botón «نسخ الكود», `{0} كود`).
  «الكود» es masculino: los adjetivos, los verbos y los pronombres concuerdan con él («الكود المصدري متاح»، «الكود البرمجي والتوثيق
  المفهرسَين»، «كوده المصدري»).
- **Sin posesivos literales.** No traduzca «your» de forma mecánica: nada de «الخاص بك / الخاصة بك», ni «كودك», «شيفرتك»,
  «وكيلك». Omita el posesivo cuando el contexto está claro («ربط وكلاء البرمجة»، «أضف أول مشروع»، «اسم المستخدم»); mantenga un pronombre
  enclítico solo donde importa la propiedad (sus proyectos frente a los de otros usuarios: «مشاريعك»، «محادثاتك»، «كلمة مرورك»).
- **Oraciones verbales.** En los mensajes, prefiera un verbo a «تم + sustantivo verbal»: «حُفظت الإعدادات»، «أُنشئ المشروع»، «أُبطل المفتاح»
  en lugar de «تم حفظ / تم إنشاء / تم إبطال». Prefiera un verbo o una oración de relativo a «بواسطة» («يستخدمه» para «Used by»,
  «طلبه» para «Requested by»).
- **Conectores naturales.** Una las afirmaciones relacionadas con «و» «ف» «لذا» «إذ» «لكن» en lugar de enlazarlas con dos puntos y
  punto y coma; evite «كـ» para «as» («بوصفه»، «في صورة»), «بشكل + adjetivo» (use el adverbio: «تطابقًا تامًا»، «على نحو سليم»)
  y «بدون» (use «دون»).
- **Las etiquetas son cortas.** Los botones y los elementos de menú son sustantivos verbales («حذف»، «حفظ»، «تعيينه افتراضيًا»); las etiquetas de
  estado son adjetivos que concuerdan con lo que describen («ناجح»، «فاشل»، «ملغى»; una tarea o una base de datos: «مكتملة»، «فاشلة»). No
  añada palabras que un botón no necesita.
- Solo **árabe estándar moderno**, sin formas coloquiales; la segunda persona del singular masculino cuando se dirige al usuario.
- **Términos coherentes**: «الرسم البياني للمعرفة / للملفات» (no «رسم المعرفة البياني»)، «الملف التعريفي» para todo perfil, también el del
  propio usuario (nunca «الملف الشخصي» ni «ملفك الشخصي»)، «دلو الرموز (token bucket)» en la primera mención del límite de velocidad y «دلو الرموز»
  después، «حلقة المفاتيح» para el anillo de claves de Data Protection، «عن بُعد» para el acceso remoto por MCP y HTTP («MCP عن بُعد»، «عن بُعد · HTTP»)، «تشغيل الفهرسة» / «تشغيلات الفهرسة» para las ejecuciones de indexación، «متقاعدة» para una base de datos
  retirada، «الوحدات النصية» para los tokens de LLM y de embeddings (los recuentos son textos de plural, «وحدة نصية/ث» para las velocidades; «الرموز» se mantiene para los
  símbolos del código, «رمز الوصول» / «رمز الإعداد» para los tokens de seguridad)، «البناء» para una compilación y «الإصدار» para una versión publicada، «عوامل التصفية» para los filtros، «الإحصاءات»، «المعلمات» para los parámetros.
- Mantenga gramaticales todas las formas de plural (uno y dos con palabras, el sustantivo contado en el caso que requiera la oración) y reordene los
  marcadores de posición para un orden natural de las palabras. Una cantidad en un mensaje del servicio (`Svc_…`) o en el informe de diagnóstico (`DiagRpt…`) no puede
  ser un texto de plural: formúlela de modo que cualquier número se lea correctamente («المهلة المحددة (بالثواني: {0})»، «إجابات قيد الكتابة عددها {0}»).

## Añadir o modificar un texto {#adding-or-changing-a-text}

1. Añada o modifique el texto en inglés en `SharedResource.resx`, con una clave que tenga el prefijo de su área.
2. No toque los demás idiomas: allí la clave está pendiente y muestra el texto en inglés hasta la pasada de traducción previa a la publicación
   (`media translations export --pending`, `tools/media/README.md`). Las pruebas informan de un idioma al que le falta la clave y fallan cuando un
   idioma tiene una clave adicional, un valor vacío o marcadores de posición diferentes (y, con `CONTEXTINDEX_STRICT_TRANSLATIONS=1`, también por la
   clave que falta). Una prueba que comprueba el texto en todos los idiomas omite los idiomas en los que está pendiente:
   `PendingTranslations.SkipIfUiTextPending(code, "Key")` (`tests/Shared/PendingTranslations.cs`).
3. Use el texto en el componente mediante `L["Key"]` o `L["Key", argument]` (`@inject IStringLocalizer<SharedResource> L`). Nunca
   escriba texto en inglés en el marcado: `LocalizationTests` falla si lo encuentra (los nombres de productos y protocolos figuran en una breve lista de permitidos). `TranslationStyleTests`
   falla cuando una traducción conserva prosa en inglés, un idioma mezcla formas de tratamiento, al español, al griego o al árabe les faltan sus propios
   signos de interrogación (al árabe también su coma y su punto y coma) o el árabe usa «شيفرة» en lugar de «الكود» (consulte
   [Estilo del árabe](#arabic-style)).
4. Ejecute las comprobaciones de recursos:

   ```bash
   dotnet test --project tests/ContextIndex.Web.Tests -c Release -- --filter-class "ContextIndex.Web.Tests.LanguageTests"
   ```

Un texto de la **referencia de la API** (un resumen o una descripción de un endpoint, una descripción de un parámetro o de un esquema) se mantiene en inglés en el código
(resúmenes de endpoints, `ApiParameterCatalog`, `ApiRequestExamples`, `OpenApiDocumentation`, `OpenApiSecurity`). Su clave en
`ApiDocs.resx` se deriva del texto en inglés (sus primeras palabras más un hash, `ApiDocsLocalizer.KeyOf`), de modo que cambiar el texto en inglés
cambia la clave; `ApiDocs.resx` enumera cada texto en inglés bajo su clave, y `ApiDocsLocalizationTests` indica los textos que necesitan
traducción. Consulte [La referencia de la API](#the-api-reference).

## Añadir un idioma {#adding-a-language}

1. Copie `SharedResource.resx` a `SharedResource.<code>.resx` (código de dos letras) y traduzca cada valor. Haga lo mismo con
   `ApiDocs.resx` y con `ScalarUi.resx` si Scalar no incluye el idioma.
2. Añada el idioma a `UiLanguages.All` (código, nombre nativo, archivo de bandera, dirección de derecha a izquierda) y copie su bandera SVG sin modificar desde
   flag-icons a `wwwroot/lib/flag-icons/flags/4x3/` (registre su SHA-256 en `THIRD-PARTY-NOTICES.md`).
3. Si las fuentes alojadas en el propio servidor no cubren el sistema de escritura (latino, griego, árabe), añada un subconjunto de fuente web con licencia OFL a `wwwroot/fonts`, una
   declaración `@font-face` con su `unicode-range` a `css/fonts.css` y la familia a las listas de fuentes de `css/tokens.css`; registre la
   licencia.
4. Para un idioma de derecha a izquierda, consulte las [reglas de derecha a izquierda](#right-to-left-arabic) y amplíe `css/rtl.css` si es necesario.
   Las excepciones de formato (dígitos, calendario) se incluyen en `UiLanguages.FormattingCulture`.
5. Actualice los valores esperados de `LanguageTests` (la lista de idiomas, los nombres nativos y las banderas) y ejecute las pruebas Web y E2E.
6. El sitio de documentación tiene su propia lista de idiomas (`LOCALES` en `docs-site/docusaurus.config.ts`); consulte
   [Traducir páginas](./documentation.md#translating-pages).

## La referencia de la API {#the-api-reference}

La referencia de la API en `/api/docs` (Scalar) sigue el idioma de la interfaz de la solicitud (`ApiReferenceLocalization`):

- **El contenido**: la página carga el documento OpenAPI como `/openapi/v1.json?lang=<code>`. `ApiDocsLocalizer` traduce el
  texto legible por personas (introducción, nombres visibles de las etiquetas, resúmenes y descripciones de operaciones, descripciones de parámetros y esquemas,
  resúmenes de ejemplos, descripciones de respuestas y de esquemas de seguridad). Las partes destinadas al procesamiento automático (rutas, identificadores de operación, nombres de etiquetas, nombres de
  esquemas, valores de enumeraciones, nombres de parámetros, ejemplos JSON) nunca cambian; las etiquetas conservan sus nombres y reciben un `x-displayName`.
- **El documento sin parámetros se mantiene en inglés**: `/openapi/v1.json` sin `lang` (o con `lang=en` o un código no admitido) está en inglés, y
  ni la cookie de referencia cultural ni `Accept-Language` lo cambian, por lo que los generadores de código reciben un documento estable.
- **La propia interfaz de Scalar**: Scalar incluye por sí mismo inglés, alemán, francés, español, portugués y árabe (de derecha a izquierda). Para
  italiano, turco y griego, todos los textos de la interfaz proceden de `ScalarUi.<code>.resx` (las claves son las rutas de traducción de Scalar;
  `ScalarUi.resx` enumera los textos en inglés de la versión de Scalar incluida). Los textos que añade una versión más reciente de Scalar recurren al inglés
  hasta que se traducen.

## Pruebas {#tests}

| Clase de pruebas | Conjunto de pruebas | Comprobaciones |
|---|---|---|
| `LanguageTests` | Web (bUnit) | Nueve idiomas con banderas, nombres nativos y un archivo de recursos para cada uno; para cada idioma, ninguna clave que no tenga el inglés (una clave que le falta al idioma está pendiente), sin valores vacíos y con los mismos marcadores de posición; cada cadena de formato se renderiza con argumentos de ejemplo (sin `FormatException`; los textos de plural también con las cantidades 0, 1, 2, 3, 11, 100 y 1234); cada texto de plural incluye exactamente las categorías de su idioma; todos los mensajes del servicio están traducidos; el alemán usa «du» y ortografía suiza; las claves que faltan recurren al inglés; el árabe aplica formato con dígitos latinos y el calendario gregoriano; el selector enumera todos los idiomas y muestra el actual; `<html>` tiene el idioma y la dirección; los iconos direccionales se reflejan; las fuentes cubren el griego y el árabe |
| `LocalizationTests` | Web (bUnit) | Los mensajes del servicio tienen recursos con los mismos marcadores de posición y se muestran con la referencia cultural de la interfaz; el marcado de los componentes no contiene texto en inglés escrito directamente |
| `PageAndResourceTests` | Web (bUnit) | Todas las claves utilizadas en un componente existen en inglés (en otro idioma, una que falta está pendiente) |
| `ApiDocsResourceTests` | Web (bUnit) | `ApiDocs.*.resx` en los nueve idiomas sin claves sobrantes (una que falta está pendiente), con fragmentos de código, marcadores de posición y líneas de Markdown coincidentes; ortografía suiza en alemán; interfaz de Scalar integrada o proporcionada para cada idioma |
| `CircuitCultureTests` | Web (bUnit) | Las actualizaciones en tiempo real procedentes de hilos en segundo plano se renderizan con las referencias culturales del circuito |
| `PendingTranslationTests` | Web (bUnit) | Una clave que solo tiene el inglés (un elemento de prueba) se muestra en inglés en todas las referencias culturales (incluidas las regionales como `pt-PT` y las no admitidas), también como texto de plural, nunca como su clave; las pruebas informan de ella y el modo estricto (`CONTEXTINDEX_STRICT_TRANSLATIONS=1`) falla por ella |
| `ApiDocsLocalizationTests` | Integración | El documento OpenAPI traducido para cada idioma; el documento sin parámetros se mantiene en inglés |
| `LanguageE2ETests` (archivo `Tests/LanguageTests.cs`) | E2E (Playwright) | Se puede elegir cada idioma y se recuerda la elección; el selector funciona con el teclado y en la página de inicio de sesión; el árabe se dispone de derecha a izquierda a 1440 px y 390 px (barra lateral a la derecha, panel deslizante desde la derecha en teléfonos, sin desplazamiento horizontal, contenido monoespaciado de izquierda a derecha); el griego, el turco y el árabe usan las fuentes alojadas en el propio servidor |

## Páginas relacionadas {#related-pages}

- [Sistema de diseño](./design-system.md): tokens, componentes y reglas de la interfaz.
- [Documentación y capturas de pantalla](./documentation.md): el sitio de documentación y sus traducciones.
- [Pruebas](./testing.md): ejecución de los conjuntos de pruebas.
- [Contribuciones y versiones](./contributing.md).
