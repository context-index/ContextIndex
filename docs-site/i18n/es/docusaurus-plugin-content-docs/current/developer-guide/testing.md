---
title: "Pruebas"
description: "Los cuatro conjuntos de pruebas, cómo ejecutarlos y filtrarlos, todas las variables de entorno para activar pruebas opcionales, la política sobre pruebas inestables, las convenciones para crear pruebas fiables y la ubicación de las pruebas de regresión de seguridad."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex tiene cuatro conjuntos de pruebas, todos basados en **xUnit v3** con **Microsoft.Testing.Platform** (`global.json`). Cada cambio pasa por los cuatro
antes de llegar a `main` ([Contribuir](./contributing.md#workflow)). Los primeros pasos (compilar, instalar Chromium, la variable de PostgreSQL)
se explican en [Ejecutar desde Visual Studio](./visual-studio#tests); esta página sirve como referencia.

## Los cuatro conjuntos de pruebas {#the-four-suites}

| Suite | Qué comprueba | Notas |
|---|---|---|
| `tests/ContextIndex.UnitTests` | Los analizadores (C#, SQL, Markdown, Mermaid, HTML, Dart, el analizador estructural de código, configuración, manifiestos), el control de versiones y pequeñas utilidades de seguridad | **No debe hacer referencia a EF Core**: las pruebas del analizador de C# dependen de que los tipos de EF Core no se puedan resolver. Por ello, las pruebas rápidas de los módulos se encuentran en las pruebas de integración (`Modules/`). |
| `tests/ContextIndex.IntegrationTests` | Módulos, búsqueda y relevancia, almacenes de conocimiento en SQLite y PostgreSQL, MCP (también el servidor stdio real), Git, plugins, OAuth, seguridad, el documento OpenAPI, actualizaciones y migraciones, chat, notificaciones, supervisión, estadísticas de uso | Inicia la CLI como proceso secundario; la aplicación web se ejecuta en el mismo proceso (`WebTestFactory`). Las carpetas llevan el nombre del área (`Mcp/`, `Git/`, `Upgrades/`, `Relevance/`, `Performance/`, …). |
| `tests/ContextIndex.Web.Tests` | Componentes de Blazor con bUnit, los archivos de recursos de los nueve idiomas | Rápidas, sin navegador. |
| `tests/ContextIndex.E2ETests` | La aplicación web real en Chromium sin interfaz gráfica con Playwright para .NET | Cada clase de pruebas inicia su propio servidor (la composición de producción en un puerto de bucle local libre, un directorio de datos temporal y embeddings de prueba deterministas, salvo que una prueba necesite el modelo real); cada prueba obtiene un contexto de navegador nuevo. Ejecuta las colecciones de pruebas en paralelo con un máximo de 4 hilos (`xunit.runner.json`). |

`tests/ContextIndex.TestIdentityProvider` es un proveedor de OpenID Connect simulado que se utiliza en las pruebas de inicio de sesión y para probar el inicio de sesión único
manualmente ([Ejecutar desde Visual Studio](./visual-studio#contextindextestidentityprovider)); no es un conjunto de pruebas.

## Ejecutar las pruebas {#running-the-tests}

```bash
dotnet build ContextIndex.sln -c Release
dotnet test --project tests/ContextIndex.UnitTests -c Release --no-build
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build
dotnet test --project tests/ContextIndex.Web.Tests -c Release --no-build
dotnet test --project tests/ContextIndex.E2ETests -c Release --no-build
```

Todas de una vez: `pwsh ./scripts/verify.ps1` (Windows PowerShell 5.1: `powershell -ExecutionPolicy Bypass -File scripts\verify.ps1`) o
`bash scripts/verify.sh`. Los scripts restauran las herramientas, compilan en Release y ejecutan los conjuntos de pruebas; se detienen con una indicación si Chromium para
Playwright no está instalado. `CONTEXTINDEX_SKIP_E2E=1` omite las pruebas de navegador.

Los filtros son opciones de Microsoft.Testing.Platform y se indican después de `--`:

```bash
dotnet test --project tests/ContextIndex.E2ETests -- --filter-class "*SearchTests"
dotnet test --project tests/ContextIndex.E2ETests -- --filter-method "*Folders*"
dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-not-trait "Category=Performance"
```

Las pruebas de rendimiento llevan el rasgo `Category=Performance`; exclúyelas si el equipo tiene mucha carga.

### Qué ejecuta la CI {#what-ci-runs}

`.github/workflows/ci.yml` compila en Release y ejecuta los cuatro conjuntos de pruebas en `ubuntu-latest`, `windows-latest`, `macos-latest` (Apple Silicon)
y `ubuntu-24.04-arm`. Solo en `ubuntu-latest`, también:

- inicia un servicio `pgvector/pgvector:pg17` y establece `CONTEXTINDEX_TEST_POSTGRES` y `CONTEXTINDEX_TEST_POSTGRES_ADMIN` para que se
  ejecuten las pruebas de PostgreSQL;
- descarga el modelo de embeddings predeterminado con `contextindex models download` y establece `CONTEXTINDEX_TEST_MODEL_DIR` para que se ejecuten las pruebas
  con el modelo real;
- comprueba que no se incluyan datos de ejecución ni secretos en los commits.

Cuando falla una prueba de navegador, se suben sus capturas de pantalla y trazas como el artefacto `playwright-artifacts-<os>`. GitHub Actions se ejecutará cuando
el repositorio sea público; hasta entonces, la misma verificación se ejecuta localmente ([Contribuir](./contributing.md#workflow)).

## Pruebas opcionales y sus variables {#opt-in-variables}

Las pruebas que necesitan algo que el equipo no tiene de forma predeterminada se **omiten indicando el motivo** cuando su variable no está establecida (por ejemplo,
<span class="ci-msg">Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL (with pgvector) connection string to run this test.</span>). Una
prueba omitida no es una prueba superada: indique en la solicitud de incorporación de cambios qué conjuntos de pruebas opcionales se han ejecutado.

### Pruebas de PostgreSQL {#postgresql-tests}

| Variable | Efecto |
|---|---|
| `CONTEXTINDEX_TEST_POSTGRES` | Una cadena de conexión de PostgreSQL (un usuario con CREATEDB que pueda habilitar pgvector). Ejecuta también en PostgreSQL las pruebas del almacén de PostgreSQL, las pruebas de actualización de PostgreSQL y el flujo completo (`EndToEndIndexingTests`, `CrossProjectImpactTests`, indexación y búsqueda simultáneas); en el conjunto de pruebas E2E, la prueba de selección de base de datos. Cada clase de pruebas crea su propia base de datos `ci_test_<random>` y la elimina después. |
| `CONTEXTINDEX_TEST_POSTGRES_ADMIN` | Una conexión de **superusuario** a un servidor con autenticación por contraseña para las pruebas del conector y de roles (crean y eliminan sus propios roles) y `DockerInitScriptTests`. |
| `CONTEXTINDEX_TEST_POSTGRES_ROOT_CERT` | Opcional: el certificado raíz para las comprobaciones de TLS de las pruebas del conector. |
| `CONTEXTINDEX_TEST_EVAL_POSTGRES=1` | Ejecuta también la evaluación de la calidad de recuperación en PostgreSQL (con `CONTEXTINDEX_TEST_MODEL_DIR`). |

Un servidor local: `docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=<password> pgvector/pgvector:pg17`. Nunca apunte estas variables a una
base de datos con datos reales.

### Modelos de embeddings y relevancia {#embedding-models-and-relevance}

| Variable | Efecto |
|---|---|
| `CONTEXTINDEX_TEST_MODEL_DIR` | Una carpeta con `model.onnx` y `tokenizer.json` de multilingual-e5-small. Ejecuta las pruebas del modelo de embeddings real, las comprobaciones de los límites de calidad de recuperación y, en el conjunto de pruebas E2E, la prueba de descarga del modelo (servido desde una réplica local mediante `ContextIndex:Models:DownloadBaseUrl`, sin Internet). |
| `CONTEXTINDEX_TEST_MODELS_ROOT` | Una carpeta con una subcarpeta por cada ID de modelo del catálogo: los ID de referencia del tokenizador y los vectores de referencia de los demás modelos del catálogo. |
| `CONTEXTINDEX_TEST_COMPARE_MODELS` | Los ID de modelos del catálogo, separados por comas, para la comparación de modelos (`EmbeddingModelComparisonTests`); necesita `CONTEXTINDEX_TEST_MODELS_ROOT` y `CONTEXTINDEX_TEST_EFCORE_DIR`. Solo realiza mediciones, sin umbrales; escribe `eval-<id>.json` y `throughput.txt` en `CONTEXTINDEX_TEST_EVAL_REPORT_DIR` (de forma predeterminada: el directorio temporal). Ejecuta cada método de prueba por separado para obtener una medida significativa de la tasa de procesamiento. |
| `CONTEXTINDEX_TEST_EFCORE_DIR` | Una copia de trabajo de `https://github.com/dotnet/efcore` (las cifras se registraron en el commit `f1dcd5a7bea8d821c39f3784fbd95e4e9a81a98c`): el corpus del control de calidad de recuperación (`RetrievalQualityTests`, con `CONTEXTINDEX_TEST_MODEL_DIR`; Recall@10 y MRR@10 no deben desviarse más de un punto de `TestData/retrieval-eval/baseline.json`) y de la comparación de modelos. Su indexación tarda unos minutos. |
| `CONTEXTINDEX_TEST_EVAL_REPORT` | Un archivo para el informe por consulta de la evaluación de la calidad de recuperación. |
| `CONTEXTINDEX_TEST_COMPARE_PRECISION=1` | Compara las precisiones de los modelos (con `CONTEXTINDEX_TEST_FP16_MODEL_DIR` para el modelo fp16). |
| `CONTEXTINDEX_TEST_EMBEDDINGS_ACCELERATION` | El hardware del proveedor ONNX integrado en las pruebas de relevancia: `Auto` (predeterminado), `Cpu` o `DirectML`. |
| `CONTEXTINDEX_MEASURE_SEARCH_QUALITY=1` | Ejecuta la medición de la calidad de búsqueda. |

### Modelos de chat de IA y GPU {#ai-chat-models-and-gpu}

| Variable | Efecto |
|---|---|
| `CONTEXTINDEX_TEST_CHAT_MODEL` | Un archivo GGUF (por ejemplo, `qwen2.5-0.5b-instruct-q4_k_m.gguf` del catálogo): generación local real en las pruebas de integración y E2E. `CONTEXTINDEX_TEST_CHAT_TRANSCRIPT` escribe la transcripción en un archivo. |
| `CONTEXTINDEX_TEST_REASONING_MODELS_DIR` | Una carpeta con modelos de chat del catálogo para las pruebas reales del asistente; `CONTEXTINDEX_TEST_REASONING_MODEL` elige el modelo (predeterminado: `qwen3-4b-q4km`; `qwen3-1.7b-q8` para la prueba de captura de pantalla del estado de la GPU). |
| `CONTEXTINDEX_TEST_GPU=1` | Ejecuta las pruebas con GPU real. `CONTEXTINDEX_TEST_GPU_MODE` (`auto` de forma predeterminada, u `off`), `CONTEXTINDEX_TEST_GPU_LAYERS`, `CONTEXTINDEX_TEST_GPU_FORCE=1` y `CONTEXTINDEX_TEST_GPU_RESULTS` (un archivo para los resultados JSON) permiten ajustarlas. |
| `CONTEXTINDEX_TEST_GPU_PLACEMENT=1` | Ejecuta las pruebas de ubicación de modelos; `CONTEXTINDEX_TEST_SECOND_MODEL` indica el segundo modelo (predeterminado: `qwen3-4b-q4km`). |
| `CONTEXTINDEX_TEST_PINNED_MODELS_DIR` | Una carpeta con los archivos de Qwen3 4B y Gemma 3 4B del catálogo: asignación fija de dispositivos por modelo. |
| `CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR` | Una carpeta con los archivos de Qwen3 1.7B y Gemma 3 4B del catálogo: dos modelos y chats en paralelo. |
| `CONTEXTINDEX_TEST_VISION_MODELS_DIR` | Una carpeta con los archivos de Qwen3-VL 2B del catálogo (modelo y proyector); junto con `CONTEXTINDEX_TEST_VISION_IMAGE` (un PNG que muestra el número 4417): un modelo real lee una imagen adjunta. `CONTEXTINDEX_TEST_VISION_CPU=1` la ejecuta sin la GPU. |
| `CONTEXTINDEX_TEST_LOAD_PROGRESS=1` | Las pruebas de progreso de carga de modelos (`CONTEXTINDEX_TEST_LOAD_PROGRESS_RESULTS` para los resultados). |

Estas pruebas no descargan nada: coloca tú mismo los archivos de los modelos en esas carpetas (por ejemplo, con la CLI, [`contextindex models`](../cli/models.md), o
la página *Modelos de IA locales* de una instalación de pruebas).

### Mediciones, pruebas de rendimiento y capturas de pantalla {#measurements-benchmarks-and-screenshots}

| Variable | Efecto |
|---|---|
| `CONTEXTINDEX_BENCHMARK` | Cantidades de proyectos para la prueba de rendimiento con varios proyectos, por ejemplo, `1,10,30`; `CONTEXTINDEX_BENCHMARK_STORAGE`, `…_LAYOUT`, `…_DATABASE`, `…_CONNECTOR` y `…_OUT` eligen la configuración y el archivo de informe. |
| `CONTEXTINDEX_TEST_VECTOR_DB`, `CONTEXTINDEX_TEST_VECTOR_PROJECT` | Medición de memoria de los vectores con una base de datos SQLite de proyecto existente. |
| `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS=1` | Ejecuta las pruebas de estrés de los contextos de carga de los plugins (`PluginLoadContextStressTests`: 200 activaciones y seis hosts de prueba en un solo proceso); `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS_ROUNDS` cambia el número de activaciones. |
| `CONTEXTINDEX_OVERHEAD_REPORT` | Un archivo para el informe de sobrecarga de la supervisión. |
| `CONTEXTINDEX_PERF_REPORT` | Un archivo para el informe de rendimiento del explorador de grafos. |
| `CONTEXTINDEX_API_EXAMPLES` | Un archivo para los ejemplos registrados de la API de almacenamiento. |
| `CONTEXTINDEX_E2E_SCREENSHOTS` | Una carpeta: ejecuta las pruebas de capturas de pantalla del conjunto de pruebas E2E. `CONTEXTINDEX_GS_SCREENSHOTS` hace lo mismo para la búsqueda global. |
| `CONTEXTINDEX_E2E_HEADED=1` | Muestra el navegador mientras se ejecutan las pruebas E2E. |
| `CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1` | Registra los hashes de las migraciones ([Migraciones de bases de datos](./database-migrations.md#the-recorded-migration-history)). |

Las capturas de pantalla de la documentación no son pruebas: proceden del generador de `tools/showcase` ([Documentación y
capturas de pantalla](./documentation.md)).

## Escribir pruebas fiables {#writing-reliable-tests}

- **Aislamiento.** Cada prueba dispone de sus propios datos: un directorio de datos temporal, su propia base de datos PostgreSQL (`ci_test_<random>`) y su propio servidor
  en el conjunto de pruebas E2E. Nunca dependas del orden de las pruebas ni del directorio de datos del desarrollador. Elimina lo que crees (bases de datos, roles,
  archivos), también cuando falle la prueba.
- **Sin esperas fijas.** En las pruebas de navegador, espera mediante aserciones de Playwright (`Expect(…).ToHaveTextAsync`), nunca mediante `Task.Delay`.
  `GotoAsync`, de la infraestructura E2E, espera a que Blazor esté en modo interactivo (`#ci-interactive[data-interactive=true]`). En las pruebas de integración,
  espere a que se cumpla una condición con un tiempo de espera máximo, no a que transcurra un tiempo fijo.
- **Selectores.** Dé preferencia a los selectores por rol y etiqueta (`GetByRole`, `GetByLabel`) con los textos de la interfaz en inglés; añada atributos `data-testid` a
  los elementos estructurales que no tengan un nombre accesible.
- **El conjunto de pruebas E2E falla si se producen errores inesperados en la consola, fallan solicitudes o aparece el aviso de error de Blazor.** Corrige la causa en lugar de filtrar
  el mensaje.
- **Embeddings deterministas.** Las pruebas E2E y la mayoría de las pruebas de integración utilizan embeddings de prueba deterministas; solo las pruebas marcadas para el modelo real
  necesitan `CONTEXTINDEX_TEST_MODEL_DIR`.
- **Los límites de las aserciones de tiempo** son amplios (equipos de CI con mucha carga); los valores medidos deben ir en una variable de informe, no en la
  aserción.
- **Las pruebas de analizadores** comprueban los números de línea exactos y el grado de certeza; cuando cambies un analizador, incrementa su `Version` ([Analizadores y
  lenguajes](./analyzers.md#where-the-code-is)).
- **Los fallos de las pruebas de navegador** generan una captura de pantalla de la página completa y una traza de Playwright en
  `tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright-artifacts/`; abra una traza con
  `pwsh tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright.ps1 show-trace <file>.trace.zip`.

## Pruebas inestables {#flaky-tests}

Una prueba que falla a veces sin que haya cambios en el código indica un defecto, ya sea en la prueba o en el producto. La política es la siguiente:

1. **Trata inicialmente cada fallo como real.** Lee el fallo y examina la captura de pantalla y la traza antes de volver a ejecutar nada.
2. **Vuelve a ejecutar la prueba que falla de forma aislada** (`--filter-class` / `--filter-method`). Si se supera de forma aislada y solo falla junto con otras o
   bajo carga, es inestable: hay una suposición sobre los tiempos, un estado compartido o una espera que falta.
3. **Informa de ello.** La descripción de la solicitud de incorporación de cambios debe enumerar las repeticiones de pruebas inestables conocidas e indicar cuántas veces se han repetido (la plantilla lo solicita en
   *Verification*). Abre una incidencia si detectas una nueva prueba inestable.
4. **Corrige la causa** (una espera que falta, un recurso compartido, una condición de carrera en el producto). No añadas reintentos, esperas fijas más largas ni omisiones
   indiscriminadas; una prueba que no se pueda corregir de inmediato solo se omite con un motivo explícito que indique la incidencia.
5. Un fallo que se reproduce de forma aislada es un fallo real: bloquea la integración.

## Pruebas de regresión de seguridad {#security-regression-tests}

Pruebas de integración en `tests/ContextIndex.IntegrationTests`, salvo que se indique el conjunto de pruebas:

| Área | Clases de pruebas |
|---|---|
| Cuentas locales, política de contraseñas, bloqueo, recuperación mediante CLI | `AuthenticationSecurityTests`, `CentralModeAuthenticationTests`, `CliAccountRecoveryTests` |
| Configuración inicial | `SetupSecurityTests` |
| Sesiones, cookies, CSRF, protección contra falsificación de solicitudes | `SessionSecurityTests`, `HttpHardeningTests`, `CentralModeHardeningTests`, `AuthenticationSecurityTests` |
| Autorización, aislamiento de proyectos, nuevas comprobaciones de administrador | `ProjectIsolationTests`, `AuthorizationMatrixTests`, `WebSecurityTests`, `LinkAndPathExposureTests`, `Reports/ReportTests`, UnitTests `Security/AccessScopeTests` |
| Claves de API | `ApiKeySecurityTests`, `WebSecurityTests` |
| Servidor OAuth, OpenID Connect externo | `OAuth/OAuthAuthorizationServerTests`, `OAuth/OAuthDynamicRegistrationTests`, `OAuth/ExternalOidcSignInTests` |
| Encabezados, CSP, HSTS, filtrado de hosts, encabezados reenviados | `HttpHardeningTests`, `CentralModeHardeningTests`, `ExplicitAllowedHostsTests`, `SetupSecurityTests`, E2E `ContentSecurityPolicyTests` |
| Limitación de solicitudes, límites de las solicitudes | `RateLimitingTests`, `AnonymousRateLimitingTests`, `HttpHardeningTests`, `ProjectIsolationTests` |
| Saneamiento de errores | `ErrorSanitizingTests`, UnitTests `Security/SafeErrorsTests` |
| Directiva de orígenes, refuerzo de la seguridad de Git, orígenes de solo lectura, archivos abiertos | `SourcePolicyTests`, `Git/GitHardeningTests`, `Git/GitSourceTests`, `IndexingRobustnessTests`, `Indexing/IndexingLeaseAndReadOnlyTests`, UnitTests `Security/OpenedFilesTests` |
| Herramientas MCP de solo lectura | `Mcp/McpHttpProtocolTests`, `Mcp/McpStdioProtocolTests` |
| Plugins | `PluginLoaderTests`, `PluginIntegrityTests`, `Indexing/SecureDefaultsTests` |
| Protección del anillo de claves, secretos en los registros, auditoría | `DataProtectionKeyTests`, `OAuth/SecretLoggingTests`, `Audit/AuditCoverageTests`, `Audit/ConfigurationAuditTests` |
| Conexiones salientes (modelos, embeddings) | `OutboundConnectionTests`, `Indexing/SecureDefaultsTests` |
| Chat de IA: aislamiento, autorización, citas, inyección de prompts, ocultación de información, descargas, consentimiento para endpoints remotos | `Chat/ChatPipelineTests`, `Chat/ChatDownloadTests`, `Chat/ChatRagUnitTests`, `Chat/ChatConcurrencyTests`, `OpenApi/OpenApiDocumentTests`, Web.Tests `ChatUiTests` |
| Chat de IA: modos de respuesta, atribución, búsqueda web, memoria | `Chat/ChatModesTests`, `Chat/ChatWebSearchTests`, `Chat/ChatAttributionTests`, `OutboundConnectionTests` |
| Scripts de roles de PostgreSQL en Docker | `PostgreSql/DockerInitScriptTests` |
| Archivos incluidos en commits (sin datos de ejecución, secretos ni notas de IA; el flujo de trabajo CCA indica la versión y el hash del acuerdo) | `RepositoryHygieneTests` |

Un cambio en una de estas áreas añade o amplía una prueba en las clases indicadas.

## Páginas relacionadas {#related-pages}

- [Ejecutar desde Visual Studio: pruebas](./visual-studio#tests)
- [Migraciones de bases de datos: probar las actualizaciones](./database-migrations.md#testing-upgrades)
- [Contribuciones y versiones](./contributing.md)
- [Localización](./localization.md): las pruebas de recursos
