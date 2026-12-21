---
title: "Testes"
description: "Os quatro conjuntos de testes, como os executar e filtrar, todas as variáveis de ambiente para testes opcionais, a política para testes instáveis, as convenções para testes fiáveis e onde se encontram os testes de regressão de segurança."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

O ContextIndex tem quatro conjuntos de testes, todos com **xUnit v3** e **Microsoft.Testing.Platform** (`global.json`). Cada alteração passa pelos quatro
antes de chegar a `main` ([Contribuir](./contributing.md#workflow)). Os primeiros passos (compilação, instalação do Chromium, variável
do PostgreSQL) encontram-se em [Executar a partir do Visual Studio](./visual-studio#tests); esta página serve de referência.

## Os quatro conjuntos de testes {#the-four-suites}

| Conjunto de testes | O que testa | Notas |
|---|---|---|
| `tests/ContextIndex.UnitTests` | Os analisadores (C#, SQL, Markdown, Mermaid, HTML, Dart, o analisador estrutural de código, configuração, manifestos), controlo de versões, pequenos utilitários de segurança | **Não pode referenciar o EF Core**: os testes do analisador de C# dependem de os tipos do EF Core não poderem ser resolvidos. Por isso, os testes rápidos dos módulos encontram-se nos testes de integração (`Modules/`). |
| `tests/ContextIndex.IntegrationTests` | Módulos, pesquisa e relevância, os armazenamentos de conhecimento em SQLite e PostgreSQL, MCP (incluindo o servidor stdio real), Git, plugins, OAuth, segurança, o documento OpenAPI, atualizações e migrações, chat, notificações, monitorização, estatísticas de utilização | Inicia a CLI como processo subordinado; a aplicação web é executada no próprio processo (`WebTestFactory`). As pastas têm o nome da área (`Mcp/`, `Git/`, `Upgrades/`, `Relevance/`, `Performance/`, …). |
| `tests/ContextIndex.Web.Tests` | Componentes Blazor com bUnit, os ficheiros de recursos dos nove idiomas | Rápidos, sem navegador. |
| `tests/ContextIndex.E2ETests` | A aplicação web real no Chromium sem interface gráfica com Playwright para .NET | Cada classe de testes inicia o seu próprio servidor (a composição de produção numa porta de loopback livre, um diretório de dados temporário, embeddings de teste determinísticos, salvo se um teste precisar do modelo real); cada teste recebe um novo contexto de navegador. Executa coleções de testes em paralelo com um máximo de 4 threads (`xunit.runner.json`). |

`tests/ContextIndex.TestIdentityProvider` é um fornecedor OpenID Connect simulado, utilizado pelos testes de início de sessão e para experimentar o início de sessão único
manualmente ([Executar a partir do Visual Studio](./visual-studio#contextindextestidentityprovider)); não é um conjunto de testes.

## Executar os testes {#running-the-tests}

```bash
dotnet build ContextIndex.sln -c Release
dotnet test --project tests/ContextIndex.UnitTests -c Release --no-build
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build
dotnet test --project tests/ContextIndex.Web.Tests -c Release --no-build
dotnet test --project tests/ContextIndex.E2ETests -c Release --no-build
```

Tudo de uma vez: `pwsh ./scripts/verify.ps1` (Windows PowerShell 5.1: `powershell -ExecutionPolicy Bypass -File scripts\verify.ps1`) ou
`bash scripts/verify.sh`. Os scripts restauram as ferramentas, compilam em Release e executam os conjuntos de testes; param com uma indicação quando o Chromium para
Playwright não está instalado. `CONTEXTINDEX_SKIP_E2E=1` ignora os testes de navegador.

Os filtros são opções do Microsoft.Testing.Platform, após `--`:

```bash
dotnet test --project tests/ContextIndex.E2ETests -- --filter-class "*SearchTests"
dotnet test --project tests/ContextIndex.E2ETests -- --filter-method "*Folders*"
dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-not-trait "Category=Performance"
```

Os testes de desempenho têm o atributo `Category=Performance`; exclua-os numa máquina com muita carga.

### O que a CI executa {#what-ci-runs}

`.github/workflows/ci.yml` compila em Release e executa os quatro conjuntos de testes em `ubuntu-latest`, `windows-latest`, `macos-latest` (Apple Silicon)
e `ubuntu-24.04-arm`. Apenas em `ubuntu-latest`, também:

- inicia um serviço `pgvector/pgvector:pg17` e define `CONTEXTINDEX_TEST_POSTGRES` e `CONTEXTINDEX_TEST_POSTGRES_ADMIN`, para que os
  testes de PostgreSQL sejam executados;
- transfere o modelo de embedding predefinido com `contextindex models download` e define `CONTEXTINDEX_TEST_MODEL_DIR`, para que os testes
  com o modelo real sejam executados;
- verifica que não são incluídos dados de execução nem segredos nos commits.

Quando um teste de navegador falha, as suas capturas de ecrã e os seus rastreios são carregados como o artefacto `playwright-artifacts-<os>`. O GitHub Actions é executado assim que o
repositório for público; até lá, a mesma verificação é executada localmente ([Contribuir](./contributing.md#workflow)).

## Testes opcionais e respetivas variáveis {#opt-in-variables}

Os testes que precisam de algo que a máquina predefinida não tem são **ignorados com indicação do motivo** quando a respetiva variável não está definida (por exemplo,
<span class="ci-msg">Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL (with pgvector) connection string to run this test.</span>). Um
teste ignorado não é um teste aprovado: indique no pull request quais os conjuntos de testes opcionais que foram executados.

### Testes de PostgreSQL {#postgresql-tests}

| Variável | Efeito |
|---|---|
| `CONTEXTINDEX_TEST_POSTGRES` | Uma cadeia de ligação ao PostgreSQL (um utilizador com CREATEDB que possa ativar o pgvector). Executa também no PostgreSQL os testes do armazenamento PostgreSQL, os testes de atualização do PostgreSQL e todo o pipeline (`EndToEndIndexingTests`, `CrossProjectImpactTests`, indexação e pesquisa em simultâneo); no conjunto E2E, o teste de seleção da base de dados. Cada classe de testes cria a sua própria base de dados `ci_test_<random>` e elimina-a no final. |
| `CONTEXTINDEX_TEST_POSTGRES_ADMIN` | Uma ligação de **superutilizador** a um servidor com autenticação por palavra-passe, para os testes do conector e das funções (que criam e eliminam as suas próprias funções) e `DockerInitScriptTests`. |
| `CONTEXTINDEX_TEST_POSTGRES_ROOT_CERT` | Opcional: o certificado de raiz para as verificações de TLS dos testes do conector. |
| `CONTEXTINDEX_TEST_EVAL_POSTGRES=1` | Executa também a avaliação da qualidade da recuperação no PostgreSQL (com `CONTEXTINDEX_TEST_MODEL_DIR`). |

Um servidor local: `docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=<password> pgvector/pgvector:pg17`. Nunca aponte estas variáveis para uma
base de dados com dados reais.

### Modelos de embedding e relevância {#embedding-models-and-relevance}

| Variável | Efeito |
|---|---|
| `CONTEXTINDEX_TEST_MODEL_DIR` | Uma pasta com `model.onnx` e `tokenizer.json` do multilingual-e5-small. Executa os testes com o modelo de embedding real, os limites de qualidade da recuperação e, no conjunto E2E, o teste de transferência do modelo (servido a partir de um espelho local através de `ContextIndex:Models:DownloadBaseUrl`, sem Internet). |
| `CONTEXTINDEX_TEST_MODELS_ROOT` | Uma pasta com uma subpasta por ID de modelo do catálogo: IDs de referência do tokenizador e vetores de referência dos outros modelos do catálogo. |
| `CONTEXTINDEX_TEST_COMPARE_MODELS` | IDs de modelos do catálogo separados por vírgulas para a comparação de modelos (`EmbeddingModelComparisonTests`); requer `CONTEXTINDEX_TEST_MODELS_ROOT` e `CONTEXTINDEX_TEST_EFCORE_DIR`. Apenas medição, sem limiares; escreve `eval-<id>.json` e `throughput.txt` em `CONTEXTINDEX_TEST_EVAL_REPORT_DIR` (predefinição: o diretório temporário). Executa cada método de teste individualmente para obter um débito significativo. |
| `CONTEXTINDEX_TEST_EFCORE_DIR` | Um checkout de `https://github.com/dotnet/efcore` (os valores foram registados no commit `f1dcd5a7bea8d821c39f3784fbd95e4e9a81a98c`): o corpus do critério de aprovação da qualidade da recuperação (`RetrievalQualityTests`, com `CONTEXTINDEX_TEST_MODEL_DIR`; Recall@10 e MRR@10 devem manter-se a menos de um ponto dos valores de `TestData/retrieval-eval/baseline.json`) e da comparação de modelos. A sua indexação demora alguns minutos. |
| `CONTEXTINDEX_TEST_EVAL_REPORT` | Um ficheiro para o relatório por consulta da avaliação da qualidade da recuperação. |
| `CONTEXTINDEX_TEST_COMPARE_PRECISION=1` | Compara as precisões dos modelos (com `CONTEXTINDEX_TEST_FP16_MODEL_DIR` para o modelo fp16). |
| `CONTEXTINDEX_TEST_EMBEDDINGS_ACCELERATION` | O hardware do fornecedor ONNX integrado nos testes de relevância: `Auto` (predefinição), `Cpu` ou `DirectML`. |
| `CONTEXTINDEX_MEASURE_SEARCH_QUALITY=1` | Executa a medição da qualidade da pesquisa. |

### Modelos de Chat de IA e GPU {#ai-chat-models-and-gpu}

| Variável | Efeito |
|---|---|
| `CONTEXTINDEX_TEST_CHAT_MODEL` | Um ficheiro GGUF (por exemplo, `qwen2.5-0.5b-instruct-q4_k_m.gguf` do catálogo): geração local real nos testes de integração e E2E. `CONTEXTINDEX_TEST_CHAT_TRANSCRIPT` escreve a transcrição num ficheiro. |
| `CONTEXTINDEX_TEST_REASONING_MODELS_DIR` | Uma pasta com modelos de chat do catálogo para os testes do assistente real; `CONTEXTINDEX_TEST_REASONING_MODEL` seleciona o modelo (predefinição: `qwen3-4b-q4km`, `qwen3-1.7b-q8` para o teste de captura de ecrã do estado da GPU). |
| `CONTEXTINDEX_TEST_GPU=1` | Executa os testes com a GPU real. `CONTEXTINDEX_TEST_GPU_MODE` (`auto` por predefinição, ou `off`), `CONTEXTINDEX_TEST_GPU_LAYERS`, `CONTEXTINDEX_TEST_GPU_FORCE=1` e `CONTEXTINDEX_TEST_GPU_RESULTS` (um ficheiro para os resultados JSON) ajustam esses testes. |
| `CONTEXTINDEX_TEST_GPU_PLACEMENT=1` | Executa os testes de colocação dos modelos; `CONTEXTINDEX_TEST_SECOND_MODEL` indica o segundo modelo (predefinição: `qwen3-4b-q4km`). |
| `CONTEXTINDEX_TEST_PINNED_MODELS_DIR` | Uma pasta com os ficheiros dos modelos Qwen3 4B e Gemma 3 4B do catálogo: fixação do dispositivo por modelo. |
| `CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR` | Uma pasta com os ficheiros dos modelos Qwen3 1.7B e Gemma 3 4B do catálogo: dois modelos e conversas em paralelo. |
| `CONTEXTINDEX_TEST_VISION_MODELS_DIR` | Uma pasta com os ficheiros do Qwen3-VL 2B do catálogo (modelo e projetor); com `CONTEXTINDEX_TEST_VISION_IMAGE` (um PNG que mostra o número 4417): um modelo real lê uma imagem anexada. `CONTEXTINDEX_TEST_VISION_CPU=1` executa-o sem a GPU. |
| `CONTEXTINDEX_TEST_LOAD_PROGRESS=1` | Os testes de progresso do carregamento do modelo (`CONTEXTINDEX_TEST_LOAD_PROGRESS_RESULTS` para os resultados). |

Estes testes não transferem nada: coloque os ficheiros dos modelos nessa pasta (por exemplo, com a CLI, [`contextindex models`](../cli/models.md), ou
a página *Modelos de IA locais* de uma instalação de teste).

### Medições, benchmarks e capturas de ecrã {#measurements-benchmarks-and-screenshots}

| Variável | Efeito |
|---|---|
| `CONTEXTINDEX_BENCHMARK` | Quantidades de projetos para o benchmark com vários projetos, por exemplo, `1,10,30`; `CONTEXTINDEX_BENCHMARK_STORAGE`, `…_LAYOUT`, `…_DATABASE`, `…_CONNECTOR` e `…_OUT` selecionam a configuração e o ficheiro de relatório. |
| `CONTEXTINDEX_TEST_VECTOR_DB`, `CONTEXTINDEX_TEST_VECTOR_PROJECT` | Medição da memória dos vetores numa base de dados SQLite de um projeto existente. |
| `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS=1` | Executa os testes de stress dos contextos de carregamento dos plugins (`PluginLoadContextStressTests`: 200 ativações e seis anfitriões de teste num único processo); `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS_ROUNDS` altera o número de ativações. |
| `CONTEXTINDEX_OVERHEAD_REPORT` | Um ficheiro para o relatório do custo adicional da monitorização. |
| `CONTEXTINDEX_PERF_REPORT` | Um ficheiro para o relatório de desempenho do explorador de grafos. |
| `CONTEXTINDEX_API_EXAMPLES` | Um ficheiro para os exemplos registados da API de armazenamento. |
| `CONTEXTINDEX_E2E_SCREENSHOTS` | Uma pasta: executa os testes de captura de ecrã do conjunto E2E. `CONTEXTINDEX_GS_SCREENSHOTS` faz o mesmo para a pesquisa global. |
| `CONTEXTINDEX_E2E_HEADED=1` | Mostra o navegador durante a execução dos testes E2E. |
| `CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1` | Regista os hashes das migrações ([Migrações da base de dados](./database-migrations.md#the-recorded-migration-history)). |

As capturas de ecrã da documentação não são testes: são produzidas pelo gerador em `tools/showcase` ([Documentação e
capturas de ecrã](./documentation.md)).

## Escrever testes fiáveis {#writing-reliable-tests}

- **Isolamento.** Cada teste tem os seus próprios dados: um diretório de dados temporário, a sua própria base de dados PostgreSQL (`ci_test_<random>`), o seu próprio servidor
  no conjunto E2E. Nunca dependas da ordem dos testes nem do diretório de dados do programador. Elimina o que criares (bases de dados, funções,
  ficheiros), mesmo quando o teste falhar.
- **Sem atrasos fixos.** Nos testes de navegador, aguarda com asserções do Playwright (`Expect(…).ToHaveTextAsync`), nunca com `Task.Delay`.
  O `GotoAsync` da infraestrutura E2E aguarda pela interatividade do Blazor (`#ci-interactive[data-interactive=true]`). Nos testes de integração,
  aguarde por uma condição com um tempo limite, e não por um período de tempo.
- **Seletores.** Prefira seletores de função e de etiqueta (`GetByRole`, `GetByLabel`) com os textos da interface em inglês; adicione atributos `data-testid` aos
  elementos estruturais que não tenham um nome acessível.
- **O conjunto E2E falha perante erros inesperados na consola, pedidos falhados ou a faixa de erro do Blazor.** Corrige a causa em vez de filtrar
  a mensagem.
- **Embeddings determinísticos.** Os testes E2E e a maioria dos testes de integração utilizam embeddings de teste determinísticos; apenas os testes assinalados para o modelo real
  precisam de `CONTEXTINDEX_TEST_MODEL_DIR`.
- **Os limites das asserções temporais** são generosos (máquinas de CI com muita carga); os valores medidos devem ficar numa variável de relatório, e não na
  asserção.
- **Os testes dos analisadores** verificam números de linha exatos e o grau de certeza; quando um analisador mudar, incrementa a sua `Version` ([Analisadores e
  linguagens](./analyzers.md#where-the-code-is)).
- **As falhas dos testes de navegador** produzem uma captura de ecrã da página completa e um rastreio do Playwright em
  `tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright-artifacts/`; abra um rastreio com
  `pwsh tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright.ps1 show-trace <file>.trace.zip`.

## Testes instáveis {#flaky-tests}

Um teste que falha por vezes sem uma alteração ao código é um erro, no teste ou no produto. A política:

1. **Trata primeiro cada falha como real.** Lê a falha, a captura de ecrã e o rastreio antes de voltar a executar o que quer que seja.
2. **Volta a executar apenas o teste que falhou** (`--filter-class` / `--filter-method`). Se passar isoladamente e falhar apenas em conjunto com outros ou
   sob carga, é instável: um pressuposto sobre os tempos, estado partilhado ou uma espera em falta.
3. **Comunique-o.** A descrição do pull request enumera as novas execuções de testes instáveis conhecidos, com as respetivas contagens (o modelo pede esta informação em
   *Verificação*). Abre uma issue para um novo teste instável.
4. **Corrige a causa** (uma espera em falta, um recurso partilhado, uma condição de corrida no produto). Não adiciones tentativas automáticas, atrasos fixos mais longos nem
   exclusões indiscriminadas; um teste que não possa ser corrigido de imediato só é ignorado com um motivo explícito que identifique a issue.
5. Uma falha que se reproduz isoladamente é uma falha real: bloqueia a integração.

## Testes de regressão de segurança {#security-regression-tests}

Testes de integração em `tests/ContextIndex.IntegrationTests`, salvo quando é indicado o conjunto de testes:

| Área | Classes de testes |
|---|---|
| Contas locais, política de palavras-passe, bloqueio, recuperação pela CLI | `AuthenticationSecurityTests`, `CentralModeAuthenticationTests`, `CliAccountRecoveryTests` |
| Configuração inicial | `SetupSecurityTests` |
| Sessões, cookies, CSRF, proteção contra falsificação de pedidos | `SessionSecurityTests`, `HttpHardeningTests`, `CentralModeHardeningTests`, `AuthenticationSecurityTests` |
| Autorização, isolamento de projetos, novas verificações de administrador | `ProjectIsolationTests`, `AuthorizationMatrixTests`, `WebSecurityTests`, `LinkAndPathExposureTests`, `Reports/ReportTests`, UnitTests `Security/AccessScopeTests` |
| Chaves de API | `ApiKeySecurityTests`, `WebSecurityTests` |
| Servidor OAuth, OpenID Connect externo | `OAuth/OAuthAuthorizationServerTests`, `OAuth/OAuthDynamicRegistrationTests`, `OAuth/ExternalOidcSignInTests` |
| Cabeçalhos, CSP, HSTS, filtragem de anfitriões, cabeçalhos encaminhados | `HttpHardeningTests`, `CentralModeHardeningTests`, `ExplicitAllowedHostsTests`, `SetupSecurityTests`, E2E `ContentSecurityPolicyTests` |
| Limitação de frequência, limites dos pedidos | `RateLimitingTests`, `AnonymousRateLimitingTests`, `HttpHardeningTests`, `ProjectIsolationTests` |
| Remoção de informações sensíveis dos erros | `ErrorSanitizingTests`, UnitTests `Security/SafeErrorsTests` |
| Política de origens, reforço da segurança do Git, origens só de leitura, ficheiros abertos | `SourcePolicyTests`, `Git/GitHardeningTests`, `Git/GitSourceTests`, `IndexingRobustnessTests`, `Indexing/IndexingLeaseAndReadOnlyTests`, UnitTests `Security/OpenedFilesTests` |
| Ferramentas MCP só de leitura | `Mcp/McpHttpProtocolTests`, `Mcp/McpStdioProtocolTests` |
| Plugins | `PluginLoaderTests`, `PluginIntegrityTests`, `Indexing/SecureDefaultsTests` |
| Proteção do conjunto de chaves, segredos nos registos, auditoria | `DataProtectionKeyTests`, `OAuth/SecretLoggingTests`, `Audit/AuditCoverageTests`, `Audit/ConfigurationAuditTests` |
| Ligações de saída (modelos, embeddings) | `OutboundConnectionTests`, `Indexing/SecureDefaultsTests` |
| Chat de IA: isolamento, autorização, citações, injeção de prompts, ocultação de informações sensíveis, transferências, consentimento para endpoints remotos | `Chat/ChatPipelineTests`, `Chat/ChatDownloadTests`, `Chat/ChatRagUnitTests`, `Chat/ChatConcurrencyTests`, `OpenApi/OpenApiDocumentTests`, Web.Tests `ChatUiTests` |
| Chat de IA: modos de resposta, atribuição, pesquisa na web, memória | `Chat/ChatModesTests`, `Chat/ChatWebSearchTests`, `Chat/ChatAttributionTests`, `OutboundConnectionTests` |
| Scripts de funções do PostgreSQL em Docker | `PostgreSql/DockerInitScriptTests` |
| Ficheiros incluídos nos commits (sem dados de execução, segredos nem notas de IA; o workflow CCA indica a versão e o hash do acordo) | `RepositoryHygieneTests` |

Uma alteração a uma destas áreas adiciona ou alarga um teste nas classes indicadas.

## Páginas relacionadas {#related-pages}

- [Executar a partir do Visual Studio: testes](./visual-studio#tests)
- [Migrações da base de dados: testar atualizações](./database-migrations.md#testing-upgrades)
- [Contribuições e versões](./contributing.md)
- [Localização](./localization.md): os testes de recursos
