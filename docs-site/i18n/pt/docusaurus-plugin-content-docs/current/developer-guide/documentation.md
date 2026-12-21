---
title: "Documentação e capturas de ecrã"
description: "Como este site de documentação é construído, escrito e traduzido, como o componente Screenshot verifica a sua numeração e como o gerador de capturas de ecrã cria as imagens do site e do README a partir da aplicação real."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Este site faz parte do repositório: as páginas, as capturas de ecrã e o gerador que as cria são versionados juntamente com o código, pelo que uma
alteração a um ecrã e a alteração à respetiva documentação podem integrar o mesmo pull request. Esta página explica como funcionam os vários elementos. A versão
resumida para quem escreve está em `docs-site/README.md`.

## O site {#the-site}

| Elemento | Detalhes |
|---|---|
| Gerador | [Docusaurus](https://docusaurus.io/) 3 com TypeScript, em `docs-site/`. As versões são fixadas com exatidão (`.npmrc` contém `save-exact=true`) e incluídas nos commits com `package-lock.json`. |
| Node.js | 20 ou posterior (`engines` em `package.json`; utiliza-se Node 24 no desenvolvimento). O site é a única parte do repositório que precisa de Node. |
| Idiomas | Os nove idiomas do produto (`LOCALES` em `docusaurus.config.ts`): o inglês é o idioma de origem e o árabe escreve-se da direita para a esquerda. |
| Offline | O site não carrega tipos de letra, scripts nem serviços de pesquisa de terceiros; apenas as capturas de ecrã provêm do respetivo repositório público no GitHub (consulte [Onde ficam as imagens](#where-the-images-live)). Os tipos de letra são os ficheiros do próprio produto (incluídos durante a compilação a partir de `src/ContextIndex.Web/wwwroot/fonts`), a pesquisa utiliza um índice local criado com o site ([@easyops-cn/docusaurus-search-local](https://github.com/easyops-cn/docusaurus-search-local)), não há análise de tráfego. |
| Indexação | `noIndex: true` enquanto o site é uma pré-visualização: pede-se aos motores de pesquisa que não o indexem. |
| Rigor | `onBrokenLinks`, `onBrokenAnchors`, `onDuplicateRoutes` e os hooks de ligações e imagens Markdown estão todos definidos como `throw`: uma ligação ou âncora inválida faz falhar a compilação. |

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

O servidor de desenvolvimento mostra um idioma de cada vez; o site compilado inclui todos (alemão em `/de/`, árabe em `/ar/` …). Execute
`npm run build -- --locale en` antes de cada commit e a compilação completa com `npm run build` antes de um pull request.

### Configuração {#configuration}

No início de `docs-site/docusaurus.config.ts`:

| Definição | Significado |
|---|---|
| `LICENSE_URL` | O destino da ligação **Licença** no cabeçalho e no rodapé: o texto publicado da licença, `https://github.com/context-index/ContextIndex/blob/main/LICENSE.md` (CISAL 1.1). |
| `SITE_URL` | O URL público do site, `https://docs.contextindex.ch` (GitHub Pages); variável de ambiente `DOCS_URL` para outra implementação. |
| `BASE_URL` | O caminho base, `/` (o site é `https://docs.contextindex.ch/`); variável de ambiente `DOCS_BASE_URL`. |
| `LOCALES` | Os idiomas; `localeConfigs` define as respetivas etiquetas, o idioma HTML (`de-CH` para alemão) e a direção (`rtl` para árabe). |

### Estrutura {#structure}

| Caminho | Conteúdo |
|---|---|
| `docs/` | As páginas em inglês, com uma pasta por secção: `getting-started`, `installation`, `user-guide`, `administration`, `plugins`, `developer-guide`, `cli`, `mcp`, `http-api`, `troubleshooting`, `benchmarks`, `about` |
| `sidebars.ts` | A arquitetura da informação: uma barra lateral por separador de secção, todas as páginas por ordem de leitura. Cada nova página tem de ser adicionada aqui. |
| `i18n/<locale>/` | Traduções (consulte [Traduzir páginas](#translating-pages)) |
| `src/css/` | O aspeto do site (contextindex.ch), copiado 1:1: `fonts.css` (os tipos de letra, carregados de `src/ContextIndex.Web/wwwroot/fonts`), `tokens.css` (os tokens de cor, claro e escuro) e `site.css` (barra superior e rodapé); `custom.css` associa o tema do Docusaurus a esses tokens e estiliza a navegação, as tabelas, os avisos, o código e os estilos `ci-ui` e `ci-msg` |
| `src/components/` | `Screenshot` (capturas de ecrã adaptadas ao tema e ao idioma que verificam as suas marcações numeradas) e `MadeInSwitzerland` (a linha do rodapé) |
| `src/theme/` | Duas extensões do tema: `Navbar` (a barra superior do site, os separadores de secção que ficam visíveis durante o deslocamento e a pesquisa) e `Footer` (o rodapé do site) |
| `src/pages/` | A página inicial; `/docs` redireciona para ela |
| `src/data/screenshots.json` | Escrito pelo gerador de capturas de ecrã: dimensões, tipo e marcações numeradas de cada captura de ecrã. Nunca o edite manualmente. |
| `screenshots/` | Ignorado pelo Git, apenas para trabalhar nas capturas de ecrã: as imagens do gerador, obtidas do ramo `docs-screenshots` (consulte [Onde ficam as imagens](#where-the-images-live)) |
| `scripts/` | Entre outros, as verificações das capturas de ecrã, `check-screenshots.mjs` e `check-built-images.mjs`, e `fetch-screenshots.mjs` (consulte [Onde ficam as imagens](#where-the-images-live)) |
| `static/img/brand/` | Cópias dos logótipos de `docs/brand` |

## Escrever páginas {#writing-pages}

A documentação é escrita como o manual de um dispositivo: todos os ecrãs, controlos, definições e mensagens, com a respetiva
causa e solução, de forma compreensível para os utilizadores e para os novos programadores.

- **Front matter**: `title` e `description`. A descrição é uma frase; é também o excerto apresentado na pesquisa. Utilize `.mdx` quando a
  página importa componentes (as capturas de ecrã) e `.md` nos restantes casos.
- **Uma página por ecrã** no guia do utilizador, pela ordem da navegação do produto: para que serve o ecrã e onde o encontrar, uma
  captura de ecrã com marcações numeradas, uma lista numerada que explica cada número e, em seguida, detalhes, definições, mensagens e soluções, casos
  de utilização e páginas relacionadas. As páginas de referência (CLI, MCP, HTTP API) seguem o código: todos os comandos, opções, ferramentas e erros.
- **Cite o produto com exatidão.** As etiquetas vêm de `src/ContextIndex.Web/Resources/SharedResource.resx` (os textos em inglês) e as mensagens
  do código (`ServiceMessages.cs`, os ficheiros de recursos, as exceções). Marque as etiquetas da interface com `<span class="ci-ui">…</span>`
  e as mensagens citadas com `<span class="ci-msg">…</span>`. Nunca invente comportamentos, limites, predefinições ou mensagens: verifique cada um em
  `src/` e `tests/`.
- **Avisos**: `:::tip`, `:::info`, `:::note`, `:::warning`, `:::danger`, com um título entre parênteses retos: `:::warning[Choose now]`.
- **Os títulos** recebem âncoras explícitas, `## The data directory {#the-data-directory}`, para que as ligações continuem a funcionar quando um título é
  reformulado ou traduzido.
- **As ligações** entre páginas são ligações Markdown relativas (`../troubleshooting/pgvector-not-available`, `./testing#tests`). A compilação falha
  se houver ligações ou âncoras inválidas.
- **As páginas por escrever** mantêm a caixa de informação «Esta página está a ser escrita» e a lista do que irão abordar, para que a barra lateral mostre
  o plano completo.
- **MDX**: as páginas são MDX, pelo que `{` e `<` fora do código são interpretados como expressões JavaScript e etiquetas. Coloque marcadores de posição como `{0}`,
  `<path>` ou `<plugin>` em código em linha.

## O componente Screenshot {#the-screenshot-component}

```mdx
import Screenshot from '@site/src/components/Screenshot';

<Screenshot
  name="ai-models/card-pinned"
  alt="A second model pinned to the integrated GPU"
  marks={[{n: 1, region: 'pinned'}, {n: 2, region: 'pin-fallback'}, {n: 3, region: 'device'}, {n: 4, region: 'one-slot'}]}
/>
```

| Prop | Significado |
|---|---|
| `name` | Uma captura de ecrã do gerador, por exemplo `setup/page`. Tem de existir em `src/data/screenshots.json`. |
| `alt` | O texto alternativo (traduzido com a página). |
| `marks` | As marcações numeradas desenhadas na imagem, com `n` a partir de 1, por ordem, cada uma com o nome da respetiva região. |
| `caption` | Legenda opcional por baixo da imagem. |
| `width` | Largura máxima de apresentação opcional em píxeis CSS (predefinição: a largura da própria imagem, limitada pela coluna). |

O que faz:

- Apresenta ambas as variantes do tema e deixa o CSS mostrar a que corresponde ao modo de cor do site (`ci-only-light`, `ci-only-dark`).
- A página apresenta uma captura no idioma do leitor quando o registo a indica como atual e as regiões numeradas correspondem a `marks`. Se a variante estiver em falta, estiver desatualizada ou não corresponder, a página apresenta um aviso traduzido e mantém a legenda. Se não for possível carregar uma imagem, surge no seu lugar um texto traduzido com o texto alternativo.
- Cada imagem contém uma ligação para o respetivo ficheiro em tamanho real.

## O gerador de capturas de ecrã {#the-screenshot-generator}

Todas as capturas de ecrã vêm da **aplicação real**: `tools/showcase` (que não faz parte da solução) aloja a aplicação web real da
compilação deste repositório numa porta de loopback livre, com diretórios de dados novos, controla-a com Playwright (Chromium) e compõe as imagens.
Tem dois cenários.

### Capturas de ecrã da documentação (`--scenario docs`) {#documentation-screenshots}

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --postgres-admin "Host=127.0.0.1;Port=5432;Username=postgres"
```

| Opção | Efeito |
|---|---|
| `--work <dir>` | Pasta de trabalho: diretórios de dados, clones dos projetos de exemplo, as capturas em bruto (`docs-captures`). Predefinição: `artifacts/docs-screenshots` (ignorada pelo Git). |
| `--cache <dir>` | Cache dos modelos (o modelo de embedding e os modelos de chat, mantidos entre execuções). Predefinição: `<work>/cache`. |
| `--site <dir>` | O site de documentação. Predefinição: `docs-site`: dimensões e marcações em `src/data/screenshots.json`. |
| `--screenshots <dir>` | O checkout do ramo `docs-screenshots` em que as imagens são escritas (`<dir>/img/docs`). Predefinição: `<site>/screenshots` (`npm run fetch-screenshots -- --worktree`). |
| `--langs a,b` | Apenas alguns dos nove idiomas (`en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`). As imagens e as entradas JSON dos restantes idiomas são mantidas. Sem esta opção, são executados todos os idiomas. |
| `--docs-steps a,b` | Apenas alguns passos, executados por esta ordem: `setup`, `models`, `admin` (o resto do guia do utilizador e da administração, numa cópia dos dados de `models`), `workspace` (a parte Área de trabalho do guia do utilizador, com os dados de `models`), `troubleshooting`. `admin` e `workspace` precisam de uma pasta de trabalho em que `models` tenha sido executado. Sem esta opção, são executados todos os passos. As capturas e as entradas JSON dos restantes passos são mantidas. |
| `--reuse-data` | Mantém os projetos de exemplo indexados da execução anterior em vez de os indexar novamente (trabalho de captura e de modelos de composição). |
| `--compose-only` | Não inicia a aplicação: volta a renderizar as imagens a partir das últimas capturas. `--only setup/,ai-models/card` limita a operação aos nomes que começam por estes prefixos. |
| `--postgres-admin <connection string>` | Uma ligação de superutilizador PostgreSQL com pgvector instalado. Sem ela, as capturas de ecrã de falhas do PostgreSQL são ignoradas. |
| `--chat-models id,id` | Identificadores de catálogo dos modelos de chat. Predefinição: `granite-3.3-2b-instruct-q4km` e `qwen2.5-0.5b-instruct-q4km`. |
| `--hash-embeddings` | Alternativa offline para o modelo de embedding (determinística, não semântica). |

O que é real:

- Os dados são **projetos públicos reais** (eShop, OpenIddict, MudBlazor, Spring PetClinic, FastAPI e Gin), clonados com histórico reduzido em
  commits fixados (`Docs/RealRepositories.cs`) e indexados com o modelo de embedding real; os modelos de chat são modelos locais reais; os
  estados de falha são reais (por exemplo, uma função PostgreSQL sem CREATEDB). Consulte [Projetos de exemplo](../about/example-projects.md).
- As falhas do PostgreSQL utilizam **funções temporárias** (`Docs/PostgresFixtures.cs`): nada é desinstalado, as funções com o mesmo nome que a ferramenta
  não criou nunca são alteradas, tudo o que cria é eliminado no fim e o servidor nunca é parado nem reconfigurado.
- Cada captura de ecrã é feita nos nove idiomas do produto, nos modos claro e escuro, numa janela de 1200 × 900 com um fator de escala do dispositivo de 2.
  O idioma da interface é alterado com o cookie de cultura, tal como faz o seletor de idioma; o árabe escreve-se da direita para a esquerda e as suas marcações
  são espelhadas.
- Podem ser executados vários processos do gerador em simultâneo, cada um com a sua própria pasta `--work` (e, por isso, com os seus próprios diretórios de dados) e o
  seu próprio `--langs`: os anfitriões utilizam portas de loopback livres, cada processo tem o seu próprio navegador, a cache dos modelos pode ser partilhada, as funções
  PostgreSQL têm um sufixo da pasta de trabalho (apresentadas sem ele) e `screenshots.json` é integrado sob um ficheiro de bloqueio. Compile a ferramenta uma vez
  (`dotnet build tools/showcase -c Release`) e inicie os processos a partir do resultado dessa compilação, para que não compilem ao mesmo tempo.
- Uma captura de ecrã que mostrasse o nome de utilizador do Windows, o caminho do perfil do utilizador ou a pasta de trabalho é **recusada**
  (`Screenshot … would show '…' (a local path or the user name).`). O administrador é `admin` / *Administrador*, como a configuração
  sugere; não aparecem pessoas inventadas.

### Onde ficam as imagens {#where-the-images-live}

As imagens **não estão no main nem fazem parte do site**: cerca de 9000 ficheiros (nove idiomas, dois temas) que mudam a cada alteração da
interface tornariam cada clone mais pesado e o site maior do que o GitHub Pages permite. Ficam no repositório público
`context-index/contextindex-docs-screenshots`, que contém apenas `img/docs/<name>.<lang>.<theme>.webp`, um README e a licença, com uma tag por
publicação. Cada página aponta para as suas imagens nesse repositório e o navegador carrega-as na página. O main mantém
`src/data/screenshots.json` (dimensões e marcações), para que o texto não salte enquanto uma imagem é carregada.

`docs-site/docs-images.config.json` é o único local que indica onde estão as imagens: `repository`, `base` (o endereço, com os marcadores de posição
`{repository}`, `{owner}`, `{name}` e `{tag}`) e `tags` (a tag de cada versão; `current` é *Próxima*). `src/components/imageUrl.ts` constrói todos os
endereços a partir dele.

| Comando (em `docs-site/`) | Utilização |
|---|---|
| `npm run check-images` | Verifica sem compilação que cada página só refere capturas de ecrã registadas que têm imagem. `-- --images <dir>` compara uma pasta com as somas de verificação registadas; `-- --remote` procura as imagens nas tags do repositório das imagens. |
| `npm run check-built-images` | Abre no Chrome cinco páginas da compilação concluída, uma delas em árabe e com o tema escuro, e verifica se as respetivas imagens são carregadas. |
| `npm run check-screenshots` | Conta as capturas de ecrã que cada versão apresenta antes de cada compilação de produção. |
| `npm run fetch-screenshots` | Uma cópia das imagens do gerador (`img/docs` do ramo `docs-screenshots`) em `docs-site/screenshots/`, para examinar as novas capturas antes de serem publicadas: enquanto a pasta existir, o servidor de desenvolvimento apresenta-as em *Próxima*. Utiliza o ramo local quando este está mais avançado. Opções: `--remote`, `--branch`, `--depth 1`, `--ref <ref>`. |
| `npm run fetch-screenshots -- --worktree` | Uma worktree do Git do ramo, para o gerador: faça aí o commit das novas imagens. |

O fluxo de trabalho `.github/workflows/docs-site.yml` executa as verificações, compila todos os idiomas e implementa no GitHub Pages enquanto o
repositório for público. Num pull request, limita-se a compilar e a verificar.

### Tipos de imagem {#image-types}

| Tipo | Capturada com | Composição |
|---|---|---|
| Vista de página | `shots.PageAsync(page, variant, name, url, regions, marks, until, below, fade)`: a janela desde o início da página até ao fim da página ou do elemento `until` | A página numa janela do navegador (barra de título com o endereço, contorno fino, sombra suave) sobre o fundo das imagens do README, com 1100 píxeis CSS de largura. `fade`: a janela prolonga-se para além do limite inferior e desvanece-se onde a página continua. |
| Vista de detalhe | `shots.DetailAsync(page, variant, name, selector, regions, marks, pad, focus)`: um elemento, recortado com exatidão | Sobreposta ao fundo com as dimensões da própria aplicação e margens internas generosas. `pad`: o elemento faz parte de uma superfície maior e recebe um painel da cor dessa superfície; `focus`: apenas a parte em redor das regiões marcadas, com as margens recortadas a desvanecerem-se. |
| Anotada | `regions` e `marks` de qualquer um dos tipos | Até cinco marcações: um anel afastado do texto e dos controlos da região, um distintivo com o número no início e um véu claro sobre o restante conteúdo. Seis ou mais: apenas distintivos, junto ao início de cada região. Os distintivos nunca cobrem texto, controlos ou outros distintivos. |

`regions` é uma lista de nomes de regiões e seletores CSS dentro da página ou do elemento. `marks` é a lista de nomes de regiões a numerar, por
ordem; sem ela, todas as regiões são numeradas pela ordem indicada.

### Adicionar uma captura de ecrã {#adding-a-screenshot}

1. Coloque o código de captura no cenário: um método de passo em `Docs/DocsScenario.cs` ou num ficheiro próprio em `tools/showcase/Docs/`
   (um ficheiro por área mantém separado o trabalho em paralelo) e registe o passo com uma linha em `RunAsync`:
   `if (Runs("<step>")) await MyAreaAsync(browser);`.
2. No passo, inicie um anfitrião, percorra `DocsVariant.All` (os idiomas da execução, claro e escuro), abra a página e chame `PageAsync` ou
   `DetailAsync` com um nome `<area>/<shot>`, as regiões e as marcações. Utilize atributos `data-testid` ou seletores estáveis para as
   regiões.
3. Execute apenas o seu passo: `--docs-steps <step>`. O gerador integra as respetivas entradas em `src/data/screenshots.json` e mantém as restantes
   intactas.
4. Utilize a imagem com `<Screenshot name="<area>/<shot>" marks={…} />` e explique cada número numa lista numerada por baixo dela.
5. Examine as variantes de cada imagem (`screenshots/img/docs/<name>.<lang>.<theme>.webp`) antes de as incluir num commit: as imagens em
   `docs-site/screenshots` (ramo `docs-screenshots`), `screenshots.json` no main; faça primeiro o push do ramo.

Para trabalhar nos modelos de composição, `--compose-only --only <area>/` volta a renderizar as imagens a partir das capturas em segundos. O modelo de composição é
`tools/showcase/templates/docs/shot.html`, renderizado por `Docs/DocsComposer.cs` e codificado como WebP
(qualidade 80, cor completa: um PNG com paleta produziria bandas no fundo e nas sombras).

### Imagens de apresentação do README (cenário predefinido) {#readme-showcase-images}

Sem `--scenario`, o gerador cria as imagens de marketing do README do repositório em `docs/images/showcase`:

```bash
dotnet run --project tools/showcase -c Release
```

Preenche os dados com sete projetos de demonstração **inventados** (`Corpus/`, `demo-content/`: código-fonte gerado por stack, mais ADRs, procedimentos operacionais e
código escritos à mão), indexa-os, faz pesquisas REST e chamadas MCP reais e captura o painel, a pesquisa, o grafo, a página Programadores, os modelos, o chat
e uma página em árabe. O Chat de IA nestas imagens segue um guião (`ShowcaseChatBackend.cs`, etiqueta do modelo «Scripted demo answers»); as suas
citações apontam para as passagens devolvidas pela recuperação real.

| Opção | Efeito |
|---|---|
| `--work <dir>` | Predefinição: `artifacts/showcase` |
| `--out <dir>` | Pasta de saída dos PNGs. Predefinição: `docs/images/showcase` |
| `--reuse-data` | Inicia com o diretório de dados existente na pasta de trabalho |
| `--steps a,b` | Captura apenas alguns passos (`dashboard`, `search`, `graph`, `developers`, `models`, `chat`, `arabic`) |
| `--compose-only`, `--only hero,bento` | Renderiza apenas as composições, ou apenas algumas delas |
| `--hash-embeddings`, `--cache <dir>` | Como no cenário de documentação |

As composições são `hero`, `devices`, `perspective`, `floating`, `highlight` e `bento`, cada uma como `<name>-light.png` e
`<name>-dark.png`; `tools/showcase/README.example.md` mostra como um README as incorpora com `<picture>` e fontes claras e escuras. Os
modelos de composição utilizam as cores da marca, os tipos de letra do produto e as combinações de símbolo e logótipo de `docs/brand`.

## Traduzir páginas {#translating-pages}

O inglês é o idioma de origem. Uma tradução é uma cópia do ficheiro em inglês no mesmo caminho dentro de `i18n/<locale>/`:

```text
docs-site/docs/getting-started/first-run-setup.mdx
docs-site/i18n/de/docusaurus-plugin-content-docs/current/getting-started/first-run-setup.mdx
```

| Ficheiro | Traduz |
|---|---|
| `i18n/<locale>/docusaurus-plugin-content-docs/current/…` | As páginas |
| `i18n/<locale>/docusaurus-plugin-content-docs/current.json` | As etiquetas da barra lateral |
| `i18n/<locale>/docusaurus-theme-classic/navbar.json`, `footer.json` | O cabeçalho e o rodapé |
| `i18n/<locale>/code.json` | Os textos dos componentes e das páginas React |

Uma página sem tradução é apresentada em inglês nesse idioma, pelo que cada idioma pode ser concluído página a página. Depois de alterar os
textos dos componentes, da barra de navegação ou do rodapé, atualize os ficheiros JSON com `npm run write-translations -- --locale de` (mantém as
traduções existentes e adiciona novas chaves com o texto em inglês).

Convenções:

- **Todos os idiomas tratam o leitor de forma informal**, tal como o produto (consulte [Localização](./localization.md#translation-rules)):
  alemão «du» e ortografia suíça (sem «ß»), italiano «tu», espanhol «tú», francês «tu», grego «εσύ»; o português e o turco mantêm o seu registo
  formal atual até à respetiva conversão. **Árabe**: árabe padrão moderno.
- **As etiquetas da interface** são escritas exatamente como o produto as apresenta nesse idioma: obtenha-as de
  `SharedResource.<lang>.resx`, para que a documentação corresponda ao ecrã.
- Mantenha inalterados o código, os comandos, os identificadores, as chaves de configuração, os nomes de ficheiros, os URLs, as chaves do front matter, as props dos componentes (`name`, `region`),
  as âncoras dos títulos, os tipos de aviso e a estrutura Markdown. Traduza `title`, `description`, `alt`, `caption`, os
  títulos dos avisos e o texto.
- Reveja todas as traduções: estrutura intacta, ligações e âncoras a funcionar (`npm run build` verifica-as), sem nada acrescentado nem omitido.

## Versões {#versions}

O site mantém uma versão da documentação por versão secundária (0.9, 0.10, …). `/docs/…` é a versão mais recente, `/docs/0.9/…` uma mais antiga e `/docs/next/…` as páginas de `main` (*Próxima*). O menu de versões, por baixo da barra superior, alterna entre elas e permanece na mesma página quando ambas a têm. Enquanto nenhuma versão tiver sido criada, o site não tem versões e `/docs` é `main`.

- **O que edita** é sempre `main`: `docs/` e `i18n/<code>/docusaurus-plugin-content-docs/current/`. Uma versão criada é uma cópia congelada; altere-a apenas para corrigir um erro numa versão já publicada e altere também `main`.
- **A criação** faz-se uma vez por versão publicada, no pull request com as respetivas notas de versão ([Criar a versão da documentação](./contributing.md#documentation-version)): `npm run docs-version -- cut <release>` copia as páginas, as traduções, as barras laterais e as capturas de ecrã que as páginas mostram. Uma versão posterior da mesma versão secundária (uma beta, a versão estável, uma correção) atualiza essa cópia.
- **Os componentes** (`src/components`, `src/theme`) são partilhados por todas as versões, porque uma versão criada não é compilada a partir do seu próprio código-fonte: mantenha as respetivas propriedades retrocompatíveis.
- **As capturas de ecrã** não fazem parte do site, pelo que uma versão acrescenta apenas as suas páginas. `docs-images.config.json` indica a tag do repositório das imagens que cada versão apresenta; uma versão mantém as suas imagens quando as de `main` mudam.
- **O tamanho.** O GitHub Pages aceita um site até 1 GB. Cada compilação mostra onde estão os bytes e falha acima de 950 MB (`DOCS_MAX_SITE_MB`); compile então menos versões (`DOCS_ONLY_VERSIONS`, lista separada por vírgulas; `current` é *Próxima*).
- **A aplicação** abre as páginas da sua própria versão (`ContextIndex:Documentation:Version` altera isso; [Referência de configuração](../administration/configuration-reference#documentation)).

## Atualizar o Docusaurus {#upgrading-docusaurus}

Atualize de forma ponderada: escolha versões publicadas há pelo menos duas semanas, altere `package.json`, execute `npm install`, `npm run build` e
verifique as páginas nos modos claro e escuro e em árabe.

## Páginas relacionadas {#related-pages}

- [Sistema de design](./design-system.md): os tokens, os tipos de letra e a marca do produto que o site reutiliza.
- [Localização](./localization.md): as traduções do produto.
- [Contribuições e versões](./contributing.md).
- [Projetos de exemplo](../about/example-projects.md).
