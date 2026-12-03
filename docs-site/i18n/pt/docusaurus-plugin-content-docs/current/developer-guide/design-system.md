---
title: "Sistema de design"
description: "Os elementos fundamentais da interface web: folhas de estilo, temas, tokens, contraste, a biblioteca de componentes, a pesquisa global, ações e etiquetas, validação, a Content-Security-Policy e as regras da interface."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

A interface web (`src/ContextIndex.Web`) é uma consola para programadores construída com CSS simples e componentes Razor, sem uma framework de
interface. Esta página descreve os seus elementos fundamentais e regras. A referência em funcionamento é a página **`/ui-kit`**, exclusiva para administradores, que
apresenta cada componente no tema em vigor (o tema claro ou o tema de plugin escolhido no seletor de temas).

## Ficheiros {#files}

| Ficheiro | Finalidade |
|---|---|
| `wwwroot/css/tokens.css` | Tokens de design (propriedades personalizadas `--ci-*`) do tema claro, o único tema do ContextIndex (`:root`, `[data-theme="light"]`) |
| `wwwroot/css/fonts.css` | Regras `@font-face` dos tipos de letra alojados localmente em `wwwroot/fonts` (SIL OFL 1.1, consulte [Localização: Tipos de letra](./localization.md#fonts)) |
| `wwwroot/css/base.css` | Predefinições dos elementos, contorno de foco, seleção, barras de deslocamento, movimento reduzido (as animações terminam de imediato, as transições são desativadas), ligação para saltar para o conteúdo |
| `wwwroot/css/layout.css` | A estrutura da aplicação (barra lateral, painel deslizante, barra superior), contentor da página, grelhas das páginas, cartão de início de sessão, regras de impressão |
| `wwwroot/css/forms.css` | Campos, etiquetas, caixas de introdução, seletores, caixas de verificação e interruptores, botões de opção, grupos de campos, grelhas de formulários |
| `wwwroot/css/utilities.css` | Pequenos auxiliares de disposição e texto (`ci-stack`, `ci-cluster`, `ci-grid`, `ci-mono`, `ci-muted` …) e a regra Cytoscape do explorador de grafos |
| `wwwroot/css/tables.css` | [Tabelas adaptáveis](#responsive-tables): prioridades das colunas (`ci-col-*`), valores combinados (`ci-merge-*`), valores truncados (`Truncated`) e ações das linhas (`RowActions`), em função da largura da caixa da tabela |
| `wwwroot/css/rtl.css` | O que as propriedades lógicas não conseguem expressar nas páginas da direita para a esquerda (consulte [Localização: Da direita para a esquerda](./localization.md#right-to-left-arabic)) |
| `wwwroot/css/motion.css` | O [catálogo de movimento](#motion): as quinze animações de carregamento, as respetivas versões de movimento reduzido e a pausa fora do ecrã |
| `wwwroot/js/theme-init.js` | Aplica o tema antes da primeira renderização (`data-theme`, `data-ci-theme` em `<html>`: a escolha guardada, o tema de plugin escuro num sistema operativo escuro, caso contrário o claro; a migração da antiga escolha escura) e `ci-rm` quando se aplica `prefers-reduced-motion` |
| `wwwroot/js/motion.js` | Mantém `ci-rm` atualizado, pausa as animações fora do ecrã (`data-offscreen`) ou num separador oculto (`ci-tab-hidden`), incluindo SMIL |
| `wwwroot/js/ci.js` | Módulo ES: tema, área de transferência, auxiliares de `<dialog>`, atalhos de teclado, foco itinerante, auxiliares de caixas de lista e da paleta, deslocamento do grafo |
| `wwwroot/js/graph-explorer.js` | O explorador de grafos |
| `wwwroot/js/api-docs-csp.js` | Atribui o nonce da página aos elementos de estilo criados pela referência da API (consulte [Content-Security-Policy](#content-security-policy)) |
| `Components/UI/*` | A biblioteca de componentes (namespace `ContextIndex.Web.Components.UI`) |
| `*.razor.css` | Estilos limitados ao âmbito do componente (isolamento de CSS). As páginas envolvem a sua marcação em `<div class="ci-page">` para que `::deep` funcione. |

`Components/App.razor` carrega `tokens.css`, `fonts.css`, `base.css`, `layout.css`, `forms.css` e `utilities.css` por esta ordem, depois
os estilos com âmbito limitado agrupados (`ContextIndex.Web.styles.css`) e, por fim, `rtl.css`.

## Temas {#themes}

O ContextIndex tem um único tema próprio, o **tema claro** (`tokens.css`). Qualquer outro tema pertence a um plugin
([Extensões](../administration/plugins), tipo `theme`), por exemplo o plugin [Dark Mode](../plugins/dark-mode.mdx):
os seus tokens de cor substituem os do tema claro em `<html data-ci-theme="<plugin id>/<theme id>">` (`/plugin-themes.css`, escrito pelo
anfitrião), e `data-theme` é a sua base (`light` ou `dark`). Por isso, cada cor que difere entre temas é um token de cor, incluindo as
partes dos tokens compostos (`glow-1`, `glow-2` de `--ci-glow`, `shadow-color` de `--ci-shadow-overlay`).

`App.razor` escreve em `<html>` os temas de plugin disponíveis no momento (`data-ci-themes="<id>=<base> …"`, `data-ci-dark-theme`: o primeiro
com base escura) e o esquema de cores da meta (`light`, ou `light dark` com um tema de plugin escuro). `theme-init.js` aplica, antes da primeira
renderização: o tema de plugin guardado (`localStorage` `ci-theme-plugin`, a sua base em `ci-theme`) enquanto estiver disponível; caso
contrário, sem uma escolha explícita, o tema de plugin escuro num sistema operativo escuro; caso contrário, o tema claro, também num sistema
operativo escuro (sem controlos de formulário nem barras de deslocamento escuros em páginas claras). Um tema guardado que não esteja
disponível continua guardado. O tema escuro das versões anteriores (`ci-theme` `dark` sem tema de plugin) passa para o tema de plugin escuro,
ou para o tema claro com um aviso único (`ci-theme-notice`, o componente `ThemeNotice`). O seletor de temas (`ThemeToggle`) lista o tema
claro e os temas de plugin e, sem um tema de plugin escuro, *Tema escuro*, que abre `DarkModePluginDialog` (a entrada do plugin no
catálogo de plugins para os administradores); o botão das páginas de início de sessão (`StaticThemeToggle`) só existe com um tema de plugin escuro.

O movimento reduzido (`prefers-reduced-motion`, `ci-rm`) e as cores forçadas (`forced-colors: active`) aplicam-se em todos os temas.

## Tokens {#tokens}

| Grupo | Tokens |
|---|---|
| Superfícies | `bg`, `sidebar`, `surface`, `surface-2`, `surface-3`, `inset`, `hover`, `selected`; contornos `border`, `border-subtle`, `border-strong`, `border-focus`; `control-border` para controlos de formulário |
| Texto | `text`, `text-strong`, `text-2`, `text-muted`, `text-dim` |
| Destaque | `accent` (verde-azulado), `accent-2` (violeta, usado com moderação), `on-accent`, variantes suaves e de contorno, `inverse-*` |
| Marca | `brand-frame`, `brand-lines`, `brand-dot`, `brand-word`, `brand-word-accent` adaptados ao tema (a variante clara do símbolo e do logótipo tipográfico; um tema escuro define as cores da variante escura) e a paleta fixa `brand-mint`, `brand-paper`, `brand-violet`, `brand-teal`, `brand-ink`, `brand-violet-deep`. Apenas os componentes da marca os utilizam. |
| Estado | `success`, `info`, `warning`, `error`, cada um com `-text`, `-soft` e `-border` |
| Código e evidências | `code-bg`, `code-text`, `line-number`, `line-highlight`, `evidence-line`, `mark-*` |
| Gráficos | `chart-1` … `chart-4`, `chart-error`, `chart-grid`, `chart-axis` |
| Tipografia | `font-ui` (Inter), `font-mono` (JetBrains Mono), `font-display` (Space Grotesk); tamanhos `text-xs` … `text-xl` |
| Efeitos | `grid-line`, `glow-1` e `glow-2` (as cores de `glow`), `hero-bg`, `hero-border`, `scrim`, `shadow-color` (de `shadow-overlay`), `scrollbar` |
| Espaçamento, raio, movimento | `space-1` … `space-8`, `radius-sm` … `radius-xl`, `radius-pill`, `duration`, `ease`; `motion-shine` (o brilho do esqueleto, adaptado ao tema) e `motion-glow` (a intensidade do brilho da aura das tarefas longas) |
| Disposição | `sidebar-w`, `sidebar-w-collapsed`, `topbar-h`, `content-max`, `control-h` (`-sm`, `-lg`) |

Utilize tokens, nunca cores literais, nos estilos dos componentes.

### Contraste (WCAG 2.2 AA) {#contrast}

Cada token de texto é verificado sobre cada token de superfície (4.5:1), e os elementos não textuais (contornos dos controlos, contorno de foco, indicadores de estado e marcas dos
gráficos) sobre as superfícies em que se encontram (3:1): 122 pares, sem falhas. Os valores mais baixos:

| Tema | Texto (pelo menos 4.5) | Elementos não textuais (pelo menos 3) |
|---|---|---|
| Claro | `text-dim` / `line-number` sobre `surface-3`: 4.77 | `chart-1` sobre `surface`: 3.30 |

Quando um token mudar, verifique novamente os pares. Um tema de plugin é verificado pelo seu plugin (o plugin Dark Mode verifica os mesmos
pares).

## Marca {#brand}

O símbolo, as composições e os ícones encontram-se em `docs/brand` (o respetivo `README.md` é o guia da marca: ficheiros, cores, logótipo tipográfico, área de proteção e
tamanhos mínimos). Utilize os ficheiros tal como estão; não os redesenhe, não altere as cores nem as proporções. Na interface, as cores da marca são os
tokens `--ci-brand-*`, pelo que o símbolo usa a variante clara no tema claro e a variante escura num tema de plugin escuro. O logótipo tipográfico usa
Space Grotesk SemiBold, sempre em caracteres latinos, incluindo nas páginas em árabe.

As imagens raster que a aplicação web disponibiliza (`favicon.ico`, `favicon-*.png`, `apple-touch-icon.png`, `icon-192.png`, `icon-512.png`,
`site.webmanifest` em `wwwroot`) são geradas a partir de `favicon.svg` e `app-icon.svg`: quando uma origem mudar, renderize-as novamente com as suas
dimensões exatas em píxeis. O site de documentação utiliza cópias das composições em `docs-site/static/img/brand`.

## Componentes {#components}

| Grupo | Componentes |
|---|---|
| Estrutura | `AppShell`, `SideNav` (`NavCatalog`), `TopBar` (com `GlobalSearch`), `Breadcrumbs` (`ShellState`), `ProjectSwitcher`, `UserMenu` (`HasNews`: um ponto no avatar e *Novo* em *Notas de versão* após uma atualização), `ThemeToggle`, `StaticThemeToggle`, `LanguageSwitch`, `MadeInSwitzerland`; `WhatsNewNotice` (`Components/Shared`, o aviso único «O ContextIndex foi atualizado» acima das notificações transitórias) |
| Marca | `BrandMark` (variantes `Auto`, `Dark`, `Light`, `Mono` através de `BrandTheme`), `BrandWordmark`, `BrandLogo` (a composição horizontal), `AssistantMark` (o símbolo do assistente de IA: o símbolo da marca com uma centelha em vez do ponto; `Simplified` para 20 px ou menos, `Active` faz pulsar a centelha, exceto com movimento reduzido; o ícone de linhas `Icons.Assistant` para navegação) |
| Primitivos | `Button`, `Icon` (`Icons`), `Badge`, `StatusChip`, `CertaintyBadge`, `Callout`, `Kbd`, `Avatar`, `Card`, `Section`, `PageHeader`, `StatTile`, `ProgressBar` (medidores: utilização, qualidade, memória), `Tooltip`, `InfoHint` (um botão (i) com uma janela pop-up: motivos e explicações que de outro modo seriam um parágrafo por linha), `Disclosure` (uma secção fechada até ser pedida: detalhes de cartões, «Mostrar todos os dispositivos»), `Highlight` |
| Movimento | `IndexScan`, `FrameSweep`, `Breathe`, `Orbit`, `SparkMorph`, `Assemble`, `ThinkingShimmer`, `SourcesFlyIn`, `Constellation`, `StreamCaret` (`StreamText`), `Skeleton`, `TypingIndicator`, `ModelWarmupMeter`, `LogoProgress`, `AuraBorder` - consulte [Movimento](#motion) |
| Introdução de dados | `TextField`, `NumberField`, `Select`/`SelectOption`, `Checkbox` (também como interruptor), `RadioCards`, `SegmentedControl`, `TabBar`, `Tabs`/`TabPanel`, `FilterChip`, `SearchField`, `PathInput` |
| Dados | `DataTable` com `SortHeader` e `Pagination` (10/25/50), `RowActions`/`RowAction` e `Truncated` ([tabelas adaptáveis](#responsive-tables)), `BarChart`, `LineChart` (`ChartSeries`, `ChartPoint`), `StackedBar` (`StackSegment`), `Sparkline`, `ActivityList` |
| Código e evidências | `CodeBlock`, `CopyButton`, `SourceRef`, `SearchResultCard`, `EvidencePanel`, `TokenBudgetMeter`, `Stepper` |
| Grafo | `DependencyGraph`: botões de nós sobre arestas SVG, estilos de certeza (verificado, documentado, inferido, desconhecido), zoom, ajuste e deslocamento, uma lista alternativa abaixo de 720 px |
| Sobreposições e feedback | `Dialog` (`<dialog>` nativo; tamanhos `Small`, `Medium`, `Large` e `Wide`, um diálogo de lista e detalhe que ocupa quase toda a área visível, cujos painéis se deslocam de forma independente, em ecrã inteiro abaixo de 900 px), `ConfirmService` com `ConfirmHost`, `ToastService` com `ToastHost`, `Drawer`, `Menu`/`MenuItem` |
| Validação | `ErrorSummary` (`ValidationIssue`, `ValidationField`), `Section ErrorCount`, `Stepper Invalid`, `Error` do campo com `Id` |
| Chat de IA (`Components/Shared/Chat`) | `ChatAnswer`, `ChatSources`, `ChatOptionRow`, `ChatUsageView`, `ChatMemoryEditor`, `DownloadRow`, `ModelCapabilityBadges`, `ChatThinkToggle`, `ChatThinkHint`, `ChatModelChip`, `ChatModelPicker` (uma caixa de lista ARIA com setas, Home/End, seleção por escrita e `aria-activedescendant`, um painel inferior abaixo de 720 px), `ModelCapabilityIcons`, `HfHitCard`, `HfDetailsPane` |
| Estados | `EmptyState`, `ErrorState`, `AccessDenied`, `StaleIndexNotice`, `DegradedModeNotice` |
| Dados em direto | `PageVisibility` (a Page Visibility API através de `ci.visibility`) e `Poller` (atualização periódica que pausa enquanto o separador está oculto e atualiza uma vez quando este volta a ficar visível) |

Nunca abra um diálogo sobre outro: apresente o passo seguinte dentro dele.

### Gráficos {#charts}

- `LineChart` desenha até quatro séries temporais em SVG simples: cores de gráfico 1-4 e padrões de tracejado distintos (nunca apenas a cor), uma
  linha de limiar opcional, uma legenda com os valores mais recentes, `role="img"` com um resumo (mínimo, média, máximo e valor mais recente
  por série) e uma tabela de dados visualmente oculta (no máximo 48 linhas uniformemente espaçadas, incluindo sempre a amostra mais recente). As amostras separadas
  por um intervalo superior a `MaxGap` não são ligadas, pelo que os dados em falta aparecem como uma lacuna. `Fill` sombreia a área abaixo de cada linha, `Stacked` desenha cada
  série sobre as anteriores e `ShowTable` apresenta os dados numa tabela visível com deslocamento, em vez do gráfico. `Resolution`
  indica o que um ponto representa («Médias horárias»). As colunas apresentadas ao passar o rato (60 por gráfico) mostram os valores do respetivo intervalo temporal, com o mínimo, o máximo
  e o percentil 95 quando `ChartPoint` os contém; as séries com mais de 1 200 pontos são reduzidas por coluna de píxeis (mantêm-se o primeiro ponto, o mais baixo, o mais alto
  e o último).
- As tabelas ocultas dos gráficos ficam dentro de um contentor `visually-hidden`: as tabelas ignoram a largura e o transbordo e, de outra forma, alargariam a página nos
  telemóveis.
- `StackedBar` apresenta as partes de um todo numa única barra, com uma legenda que repete cada parte em texto (os tons 2 e 4 têm um padrão de hachuras).
- `TimeRangePicker` (`Components/Shared`) é o filtro temporal de todas as páginas de monitorização: opções predefinidas de 1 hora a 1 ano (as opções com duração superior
  a `MaxDays`, o período de retenção dos dados da página, são desativadas com o motivo como título; opcionalmente *Em direto*) e *Personalizado*
  com dois campos `datetime-local` limitados ao período de retenção. As páginas mantêm `TimeRangeSelection` nos parâmetros de consulta do URL e navegam com
  `replace: true`.

Os componentes de monitorização encontram-se em `Components/Shared`: `SystemIndicator` e `NotificationBell` (barra superior), `RequestAnalyticsView`,
os painéis do Monitor do sistema em `Components/Shared/SystemMonitor` e os auxiliares de formatação `MonitoringUi`.

## Pesquisa global {#global-search}

O campo na barra superior (`Components/Shared/GlobalSearch`) pesquisa tudo o que o utilizador com sessão iniciada pode ver. Ctrl+K ou ⌘K (ou `/` nas
páginas sem um campo de pesquisa próprio) coloca o foco nesse campo.

- **Padrão.** Uma caixa de combinação ARIA (`role="combobox"`, `aria-expanded`, `aria-controls`, `aria-autocomplete="list"`,
  `aria-activedescendant`) com uma caixa de lista composta por secções `role="group"` e linhas `role="option"`. O foco mantém-se no campo: ↑ e ↓
  mudam a opção ativa (voltando ao início ou ao fim ao atingir os limites), Enter abre-a, Tab e Shift+Tab passam para a primeira opção do grupo seguinte ou anterior, Escape
  fecha (ou regressa de um único grupo a todos os resultados). Enter sem uma opção ativa e a última opção *Ver todos os resultados de
  «…»* abrem a página de pesquisa com a consulta. Uma região dinâmica não intrusiva anuncia o número de resultados quando todos os grupos tiverem respondido.
  `ci.js` (`ci.palette`) suprime as ações predefinidas destas teclas no navegador, fecha ao clicar ou colocar o foco fora, desloca a
  opção ativa para a área visível e guarda as pesquisas recentes e os itens abertos por utilizador em `localStorage` (`ci-gs-recent:<user>`, seis de cada).
- **Grupos** (`ContextIndex.Web.QuickSearch`), cada um com a mesma autorização da página que abre: *Páginas e definições* (etiquetas pesquisadas no idioma da interface
  e em inglês; entradas de administrador apenas para administradores), *Ações*, *Projetos*, *Código e documentação* (pesquisa por palavras-chave
  nos projetos que o utilizador pode ler), *Entidades e símbolos*, *Conversas do chat* (as do próprio utilizador, por título e perguntas, nunca pelas respostas),
  *Registos* (entradas do registo de indexação dos projetos que o utilizador pode ler: diagnóstico das 5 000 entradas mais recentes e erros das 500 execuções mais
  recentes, por mensagem, ficheiro, etapa ou componente; caminhos do servidor ocultados e não pesquisáveis nos projetos que o utilizador não pode gerir; uma
  entrada abre o registo da respetiva execução filtrado pelo seu ficheiro), *Chaves de API*, *Modelos* (administradores: todos os modelos de chat e de embedding instalados;
  outros utilizadores com sessão iniciada: apenas os modelos de chat que podem escolher no Chat de IA, pelo nome a apresentar, enquanto o chat estiver ativado) e, para
  administradores, *Plugins* (apenas os plugins em vigor provenientes de um pacote aprovado e inalterado), *Utilizadores*, *Clientes OAuth* e *Registo de auditoria* (as
  5 000 entradas mais recentes). Todas as regras são verificadas por `QuickSearchService` no servidor, não pelo componente. No máximo cinco itens
  por grupo; *Mostrar tudo em …* lista um grupo com até 25.
- **Desempenho.** As páginas, definições e ações são pesquisadas de imediato em memória. Após uma pausa de 150 ms, os grupos da base de dados são executados fora do
  circuito (`CircuitWork`) e aparecem à medida que respondem; cada tecla premida cancela a consulta anterior. `QuickSearchPerformanceTests`
  mede cada grupo.
- **Disposição.** Os resultados abrem por baixo do campo, com uma largura mínima de 600 px; abaixo de 720 px, o campo e os resultados passam a ocupar um painel de ecrã
  inteiro. Os títulos assumem a direção do respetivo texto (`dir="auto"`); os caminhos e as linhas de código mantêm-se da esquerda para a direita em árabe. As correspondências são assinaladas
  com `Highlight`.

## Movimento {#motion}

Quinze animações, cada uma com **um significado fixo**: a mesma coisa move-se sempre da mesma forma e nada mais se move. São construídas a partir da
geometria real do símbolo (`docs/brand/README.md` no repositório: a grelha de 64 unidades, a geometria simplificada do favicon a 32 px ou menos) e dos tokens,
em CSS e SVG simples (SMIL apenas para `Orbit` e `SparkMorph`), em `wwwroot/css/motion.css`, utilizadas apenas através dos respetivos componentes
(`Components/UI`). A página de administrador `/ui-kit` apresenta cada uma, em movimento e na versão reduzida, no tema em vigor.

| # | Componente | Significado | Onde |
|---|---|---|---|
| A1 | `IndexScan` | Carregamento genérico: as linhas do índice são desenhadas progressivamente | Carregamento de páginas e secções (`Block`), o primeiro carregamento após o início de sessão (`Routes` *A autorizar*), mais linhas de um documento, uma transferência a ser verificada |
| A2 | `FrameSweep` | Botão ocupado / espera breve em linha | `Button Loading` (monocromático, na cor do botão; também no envio de registos por correio eletrónico, nas exportações e nos métodos de início de sessão), o botão de submissão das páginas estáticas da conta após um envio (início de sessão, dois fatores, ligação de início de sessão, recuperação, configuração: `js/motion.js` copia `#ci-busy-mark` da disposição), verificações de caminhos, *A pesquisar* da pesquisa global, a fila do chat, o carregamento de modelos e as pesquisas de ferramentas, o diálogo de restabelecimento de ligação |
| A3 | `Breathe` | Em direto / em bom estado | Vista em direto do Monitor do sistema, acompanhamento em direto dos Registos, *A exportar* da Observabilidade, um projeto em modo de monitorização (*A monitorizar alterações*), o endpoint MCP remoto (*À escuta de clientes MCP*) |
| A4 | `Orbit` | Atividade em segundo plano | `StatusChip Running` (execuções de indexação, incluindo as agendadas; instâncias de modelos a carregar) |
| A5 | `SparkMorph` | Uma resposta começa | O avatar da resposta a ser escrita: o ponto da marca transforma-se na centelha do assistente e depois pulsa |
| A6 | `Assemble` | Arranque da aplicação | A configuração inicial enquanto o servidor reinicia com a base de dados escolhida |
| B1 | `ThinkingShimmer` | O modelo raciocina | A fase *A pensar* do chat e o painel de raciocínio aberto; o passo atual do carregamento de um modelo |
| B2 | `SourcesFlyIn` | Recuperação | As fases de pesquisa do chat (*A pesquisar nas origens indexadas*, *A pesquisar na web*, *A ler n fontes*): um cartão por fonte recuperada, com uma única reprodução |
| B3 | `Constellation` | Um grafo é calculado | Pesquisa do Explorador de conhecimento, Análise de impacto, rastreio, impacto e diagrama de uma entidade, o explorador de grafos |
| B4 | `StreamCaret` + `StreamText` | Transmissão em fluxo | A resposta a ser escrita: um cursor luminoso e as palavras desde a última atualização aparecem gradualmente |
| B5 | `Skeleton` | Carregamento de dados | Tabelas (`DataTable`), relatórios, páginas de análise e monitorização, utilização e estatísticas, o registo de auditoria |
| B6 | `TypingIndicator` | O modelo escreve | A linha de fase do chat antes das primeiras palavras, a lista de conversas (*A responder…*), a etiqueta do modelo por baixo do campo de introdução, o passo atual de um carregamento |
| B7 | `ModelWarmupMeter` | Um modelo local carrega | A resposta em espera e o cartão do modelo (linha compacta): uma célula por camada, GPU ou CPU, de acordo com a colocação real do carregamento |
| B8 | `LogoProgress` | Progresso determinado | Transferências de modelos e atualizações, carregamentos de plugins, execuções de indexação, embeddings, o carregamento de um modelo até a sua colocação ser conhecida |
| B9 | `AuraBorder` | Uma tarefa longa | Uma resposta que utiliza ferramentas do projeto, após 8 s; uma de cada vez (a mais dispendiosa) |

- **Palavras, nunca apenas movimento.** Os estados de carregamento são regiões de estado com o respetivo texto (visível ou para leitores de ecrã: `IndexScan`,
  `Constellation`, `Assemble`, `Skeleton`, a linha de estado de `SourcesFlyIn`); o progresso usa `role="progressbar"` com `aria-valuenow` e um
  `aria-valuetext` com as mesmas palavras (`LogoProgress`, `ModelWarmupMeter`); `ThinkingShimmer` é texto real; os próprios símbolos são
  `aria-hidden`. Um `Button` ocupado mantém `aria-busy` e `disabled`; uma resposta em transmissão mantém `aria-busy`. As células da CPU no medidor de aquecimento
  têm um padrão de hachuras e a legenda identifica ambos os dispositivos.
- **Movimento reduzido.** Quando se aplica `prefers-reduced-motion` (`html.ci-rm`, definido antes da primeira renderização) e dentro de qualquer `.is-reduced` (cada
  componente tem `Reduced`): A1 uma onda lenta de luminosidade, A2 o símbolo estático, A3 o ponto escurece e regressa, A4 o ponto permanece na posição inicial, A5 e A6
  o símbolo completo, B1 texto simples, B2 os cartões aparecem simplesmente, B3 o grafo totalmente desenhado, B4 um cursor imóvel, B5 e B6 linhas imóveis, B7 sem
  clarão, B8 sem suavização (o progresso continua a atualizar), B9 um anel imóvel sem brilho. Sem scripts, `base.css` para todas as animações quando se aplica
  a consulta de média (as animações terminam de imediato e as transições são desativadas: `transition-duration: 0s`, não uma duração muito curta,
  para que uma alteração de estilo apareça no mesmo fotograma).
- **Desempenho.** Transformação e opacidade quando o efeito o permite (o brilho, os cartões, o ponto); as animações de traços voltam a renderizar alguns caminhos
  SVG; B9 volta a renderizar um anel e um brilho desfocado em cada fotograma e está limitado a uma tarefa longa. Nenhuma animação altera a disposição (a aura é desenhada
  fora da caixa de conteúdo, a linha do cartão do modelo mantém a altura). `js/motion.js` assinala os elementos raiz `.ci-motion` fora do ecrã (IntersectionObserver)
  e o separador oculto: as respetivas animações CSS pausam e as linhas temporais SMIL são pausadas. As partes repetitivas de uma animação partilham um período (atrasos
  desfasados dentro do mesmo período), pelo que nunca se dessincronizam; o progresso segue valores reais, nunca um ciclo de demonstração.
- **Da direita para a esquerda.** Os símbolos nunca são espelhados; o brilho móvel e o brilho do esqueleto seguem a direção da leitura, a constelação é
  espelhada, os intervalos de linhas das origens mantêm-se da esquerda para a direita.
- **Marca.** Mover partes do símbolo é uma exceção aceite apenas para estados de carregamento (`docs/brand/README.md`, «Animações de carregamento»);
  o logótipo estático nunca é animado.

## Ações e etiquetas {#actions-and-labels}

As ações e a informação nunca devem ter o mesmo aspeto:

- **As ações são botões.** Tudo o que faz algo (guarda, define uma predefinição, abre um painel, navega como chamada à ação) é um
  `Button` (com `Href` quando navega). `Variant` define a ênfase: primary para a ação principal, secondary para ações normais,
  ghost para pouca ênfase, danger para ações destrutivas. Os botões de alternância definem `Pressed` (`aria-pressed`, com uma marca de verificação ou um
  ícone diferente no estado ativado, nunca apenas a cor).
- **A informação é um distintivo.** `Badge` e `StatusChip` nunca são interativos: sem processador de cliques, sem ligação, sem ponto de paragem na navegação por Tab. Identificam o estado
  junto das ações que o alteram (o modelo predefinido apresenta um distintivo «Predefinido», todos os outros modelos um botão «Definir como predefinido»). Junto dos
  botões, os distintivos utilizam as variantes suaves ou de contorno.
- **As etiquetas de filtro servem apenas para filtrar.** `FilterChip` é um filtro de alternância (`Pressed`) ou um filtro aplicado com um botão de remoção
  (`OnRemove`); uma etiqueta sem nenhum dos dois lança uma exceção. Não dê a ligações ou botões o aspeto de cápsulas ou etiquetas.
- As etiquetas de origem dos parágrafos do Chat de IA (`.ci-origin`) são informação e nunca podem receber o foco; os marcadores de citação no texto (`P1`,
  `W1`) são as ligações.

## Validação {#validation}

Cada problema de validação é apresentado no local onde ocorre, e nada depende apenas da cor:

- **Campo:** `TextField`, `NumberField`, `Select` e `PathInput` aceitam `Error` (ou um `State` de erro): contorno de erro, a mensagem sob o
  campo com um ícone, `aria-invalid="true"` e `aria-describedby` a apontar para a mensagem. Atribua um `Id` estável aos campos validados.
- **Secção:** `Section ErrorCount="n"` desenha o contorno de erro e um marcador na extremidade inicial (à direita em árabe) e acrescenta uma etiqueta «n
  problemas» ao título (consulte [Localização: Contagens e plurais](./localization.md#counts-and-plurals)).
- **Assistente:** `Stepper Invalid` assinala os passos com problemas («!» e «Requer atenção» em vez da marca de verificação).
- **Resumo:** `ErrorSummary Issues=… Attempt=…` é uma caixa de alerta que apresenta cada problema como um botão «Etiqueta: mensagem» que desloca a vista até
  ao campo e lhe dá o foco (`ci.form.focusField`). Quando `Attempt` muda (uma submissão falhou), o campo do primeiro problema recebe o
  foco uma vez.
- **As páginas** derivadas de `AppComponentBase` dispõem de `ValidationAttempt`, `IssuesFor(new ValidationField(key, label, id), …)` (converte as
  chaves de validação do serviço em entradas do resumo pela ordem do formulário), `IssuesOnlyFor` e `ErrorCountFor(keys)`.
- **Os botões de submissão mantêm-se ativados.** Em vez de um botão desativado com um motivo noutro local, a submissão lista o que falta, assinala
  esses elementos e desloca o foco para lá. Os valores obrigatórios são assinalados após a primeira tentativa; os valores inválidos, durante a introdução.
- Cores: `error` para contornos e marcadores (elementos não textuais 3:1: 8.3 no tema escuro, 4.7 no tema claro sobre `surface`), `error-text` para mensagens (9.4 no tema escuro, 5.9
  no tema claro sobre `error-soft`).

## Restabelecimento da ligação {#reconnection}

Quando a ligação em tempo real ao servidor (o circuito Blazor) cai, `Components/Layout/ReconnectModal.razor` mostra um diálogo modal em
vez do predefinido da framework, que ignorava o tema (uma caixa branca com o texto claro do tema escuro).

- **Funciona sem o servidor.** `App.razor` apresenta-o de forma estática em todas as páginas, fora da árvore interativa: os textos de
  todos os estados estão na marcação no idioma da interface, a contagem decrescente como um padrão por categoria de plural
  (`data-retrying`), e as cores são tokens do tema, pelo que segue `data-theme`, também após uma mudança de tema enquanto o servidor
  não está acessível.
- **Estados.** `wwwroot/js/reconnect.js` segue os eventos `components-reconnect-state-changed` de `blazor.web.js`: restabelecimento (A2
  `FrameSweep`), a contagem decrescente até à tentativa seguinte (as regras de plural de `PluralRules`, reproduzidas no script),
  *Servidor indisponível* com **Tentar novamente** e **Recarregar a página** quando a framework desiste, *Sessão em pausa* com
  **Retomar**; um circuito que o servidor já não tem recarrega a página.
- **Acessibilidade.** Um `<dialog>` nativo aberto com `showModal()` (a página por trás fica inerte), nomeado pelo título e descrito pela
  mensagem. Cada estado é anunciado uma vez numa região dinâmica cortês (a contagem decrescente não), o foco passa para a ação principal,
  Escape não o fecha enquanto faltar a ligação e as propriedades lógicas espelham-no em árabe.
- **Testes.** `ReconnectModalTests` (bUnit: os textos nos nove idiomas, as formas da contagem decrescente comparadas com a formatação de
  plurais do servidor) e `ReconnectDialogTests` (E2E: o navegador recusa as ligações do circuito; contraste no tema claro, inglês e
  árabe, o estado de falha e a recuperação).

## Content-Security-Policy {#content-security-policy}

Todas as páginas da aplicação são servidas com uma Content-Security-Policy e um nonce por resposta
(`src/ContextIndex.Web/Security/ContentSecurityPolicy.cs`):

```text
default-src 'self'; script-src 'self' 'nonce-…';
style-src 'self' 'unsafe-inline'; style-src-elem 'self' 'nonce-…'; style-src-attr 'unsafe-inline';
img-src 'self' data:; font-src 'self' data:; connect-src 'self' ws://<host> wss://<host>; frame-ancestors 'none'; base-uri 'self';
form-action 'self' <form targets>; object-src 'none'
```

O que isto significa para os componentes:

- **Scripts**: ficheiros em `wwwroot/js`, ou scripts em linha que incluam o nonce (`ContentSecurityPolicy.Nonce(HttpContext)`): o mapa de importações do Blazor,
  a página de referência da API e a página de configuração fazem-no. Não existe `'unsafe-inline'` para scripts; qualquer outro script em linha ou
  atributo de tratamento de eventos é bloqueado.
- **Elementos de estilo**: folhas de estilo desta origem, elementos `<style>` em linha **com o nonce**, e nada mais. O diálogo de restabelecimento de ligação é o da própria aplicação ([Restabelecimento da ligação](#reconnection)),
  pelo que a Blazor nunca insere a folha de estilo em linha do seu diálogo predefinido. A referência da API (Scalar) atribui o nonce aos elementos de estilo
  que cria através de `<meta property="csp-nonce">` e `js/api-docs-csp.js`. Os elementos `<style>` injetados sem
  o nonce são bloqueados.
- **Os atributos de estilo** continuam permitidos (`style-src-attr 'unsafe-inline'`): os componentes definem larguras, alturas, cores e posições dinâmicas
  (barras de progresso, medidores, gráficos, o explorador de grafos) com `style="…"`. A marcação fornecida pelos utilizadores ou pelos documentos é sanitizada antes de
  ser renderizada (sem atributos de estilo; `SafeMarkdown`, `ChatMarkdown`).
- `style-src 'self' 'unsafe-inline'` é apenas a alternativa para os navegadores sem `style-src-elem` e `style-src-attr` (Chromium anterior à versão
  75, Firefox anterior à versão 108, Safari anterior à versão 15.4).
- `form-action` também lista a autoridade OIDC e a origem de redirecionamento de um cliente OAuth quando necessário; `connect-src` permite o
  WebSocket do circuito no anfitrião do pedido.

Os relatórios HTML têm as suas próprias políticas, mais restritivas: o relatório de resumo (`ReportService.HtmlContentSecurityPolicy`) e o relatório de diagnóstico
(`DiagnosticsHtmlReport.ContentSecurityPolicy`) permitem apenas a sua própria folha de estilo através do respetivo hash
(`ContentSecurityPolicyHash.Sha256`, calculado sobre o texto com finais de linha LF), `img-src data:` e nada mais, e são servidos
com `sandbox` (sem scripts, sem acesso à mesma origem).

## Regras {#rules}

- **Apenas dados reais.** Os componentes nunca apresentam valores de exemplo; as funcionalidades que o backend não tem são ocultadas ou desativadas com uma
  explicação.
- **Nunca apenas a cor.** O estado, a certeza e a validação usam um ícone e texto para além da cor.
- **Teclado.** Todas as ações são acessíveis por teclado; os widgets compostos (controlos segmentados, separadores, menus) usam foco itinerante com as
  teclas de seta; Ctrl/⌘+K abre a pesquisa global, `/` dá o foco ao campo de pesquisa da própria página (ou, na sua ausência, à pesquisa global); os diálogos mantêm o foco no seu interior
  e devolvem-no ao fechar.
- **Nomes.** Os botões que apresentam apenas um ícone exigem `AriaLabel` (caso contrário, o componente lança uma exceção); os botões de cópia identificam o que copiam.
- **Regiões dinâmicas.** As notificações breves usam uma região de estado não intrusiva (erros: uma região de alerta assertiva, mantida até ser dispensada); o trabalho de longa duração apresenta
  progresso determinado quando é mensurável (`LogoProgress`), e os estados de carregamento acompanham a sua animação com palavras ([Movimento](#motion)).
- **Títulos de página.** Uma página define o título do seu separador com `<BrandedPageTitle>…</BrandedPageTitle>`, nunca diretamente com
  `PageTitle`: o componente acrescenta `· ContextIndex`, ou o nome do produto de um plugin de imagem de marca (marca branca). Um teste
  falha com qualquer outro `PageTitle`.
- **Segredos e caminhos.** Os segredos são apresentados uma vez (criação de chaves de API) e nunca mais; os caminhos do servidor são apresentados apenas aos administradores.
- **Localização.** Todo o texto provém dos ficheiros de recursos; o teste de completude falha se existir inglês fixo na marcação (consulte
  [Localização](./localization.md)).
- **Da direita para a esquerda.** Apenas propriedades lógicas; os ícones direcionais são espelhados automaticamente; o código, os caminhos, os identificadores e os números nas tabelas mantêm-se
  da esquerda para a direita (consulte [Localização: Da direita para a esquerda](./localization.md#right-to-left-arabic)).
- **Adaptação ao ecrã.** A barra lateral transforma-se num painel deslizante abaixo de 1024 px; as páginas não devem ter deslocamento horizontal a 390 px. As tabelas ajustam-se à caixa em que
  se encontram a partir de 1200 px ([tabelas adaptáveis](#responsive-tables)); o deslocamento dentro da própria região da tabela é o último recurso nos
  telemóveis.
- **Páginas sem margens interiores.** Uma página cujo elemento raiz tenha `ci-page-fullbleed` (o Chat de IA) preenche a área de conteúdo abaixo da barra superior sem
  espaçamento interior e tem deslocamento dentro das suas próprias regiões; atribua `position: relative` aos contentores com deslocamento para que os textos visualmente ocultos permaneçam dentro
  deles.

## Tabelas adaptáveis {#responsive-tables}

Uma `DataTable` ajusta-se à caixa em que se encontra: a sua região de deslocamento é um contentor de tamanho (`css/tables.css`), pelo que as colunas, os valores longos e as ações
das linhas se adaptam à largura da caixa da tabela, não à da janela: a mesma tabela ajusta-se a uma secção de largura total a 1200 px, a um cartão de meia largura
a 1440 px e a um telemóvel. `ResponsiveTableTests` (E2E) verifica todas as páginas com tabelas a 1200 e 1440 px.

- **Prioridade das colunas.** Assinale as colunas menos importantes no cabeçalho e na célula da linha com `ci-col-{tier}`: a coluna só é apresentada
  enquanto a caixa tiver, pelo menos, essa largura: `sm` 480 px, `md` 640 px, `lg` 860 px (uma tabela de largura total a 1200 px), `xl` 1060 px (uma
  tabela de largura total a 1440 px), `xxl` 1240 px. As colunas não assinaladas são sempre apresentadas.
- **Valores combinados.** `ci-merge-{tier}` apresenta um elemento apenas enquanto as colunas `ci-col-{tier}` estão ocultas, pelo que o valor de uma coluna oculta
  passa para debaixo de outro (`<div class="ci-cell-sub ci-merge-lg">…</div>`) em vez de desaparecer.
- **Valores longos.** `<Truncated Text="…" />` mantém um valor numa única linha, trunca-o com reticências e apresenta o texto completo como
  dica; a coluna estreita antes de a tabela aumentar. Os cabeçalhos quebram a linha entre palavras quando a coluna fica estreita.
- **Ações das linhas.** `<RowActions>` com `<RowAction Icon Label AriaLabel OnClick|Href />`: botões na linha, apenas os respetivos ícones abaixo de
  `LabelsFrom` (a etiqueta mantém-se como nome acessível e passa a ser a dica; `Labels="false"`: sempre ícones), um menu *Ações*
  abaixo de `MenuBelow`. Os atributos adicionais (`data-testid`) são aplicados apenas ao botão na linha.
- **MinWidth.** `DataTable MinWidth` é a alternativa para telemóveis (a tabela tem deslocamento dentro da sua região abaixo desse valor), não a largura para computadores:
  mantenha um valor reduzido (320 px) e deixe que as prioridades ajustem a tabela.

## Testes {#tests}

- bUnit (`tests/ContextIndex.Web.Tests`): comportamento dos componentes (`UiComponentTests`, `SharedComponentTests`, o catálogo de movimentos em
  `MotionComponentTests`), validação de formulários
  (`FormValidationUiTests`), páginas, pesquisa global (`GlobalSearchUiTests`), localização.
- Playwright (`tests/ContextIndex.E2ETests`): localizadores por função e etiqueta e atributos `data-testid`; `MotionTests` regista qual a
  animação apresentada em cada estado (o atributo `data-motion` de cada componente) e verifica as versões reduzidas e a pausa fora do ecrã;
  `ResponsiveAndAccessibilityTests`
  verifica se existe conteúdo a transbordar horizontalmente numa área de visualização de 390 px e executa verificações estruturais de acessibilidade (nomes, etiquetas, regiões de referência, referências ARIA,
  identificadores duplicados) nas páginas principais; `ContentSecurityPolicyTests` verifica a política num navegador real.

## As secções da página de componentes {#ui-kit-sections}

A página `/ui-kit` (administradores) divide-se nestas secções: <span class="ci-ui" data-key="KitButtons">Botões e identidade</span>, <span class="ci-ui" data-key="KitInputs">Campos de entrada</span>, <span class="ci-ui" data-key="KitStatus">Estado, certeza e distintivos</span>, <span class="ci-ui" data-key="KitFeedback">Feedback e sobreposições</span>, <span class="ci-ui" data-key="KitData">Tabela de dados</span>, <span class="ci-ui" data-key="KitStates">Estados vazio, de erro e de acesso negado</span>, <span class="ci-ui" data-key="KitCharts">Métricas e gráficos</span>, <span class="ci-ui" data-key="KitEvidence">Código, evidências e grafo</span>, <span class="ci-ui" data-key="KitMotion">Animações</span>.

## Páginas relacionadas {#related-pages}

- [Localização](./localization.md).
- [Documentação e capturas de ecrã](./documentation.md): o site de documentação usa os mesmos tokens de cor e tipos de letra.
- [Arquitetura](./architecture.md).
- [Testes](./testing.md).
