---
title: "Contribuições e versões"
description: "A licença e o Acordo de Cessão de Direitos de Autor do Colaborador, a verificação do CCA, o fluxo de trabalho com branches e pull requests, as orientações de código, a gestão de versões, o pipeline Release com versões beta, promoção e correções urgentes, as notas de versão e a configuração inicial do repositório."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Esta página destina-se a todos os que alteram o ContextIndex e aos responsáveis pela manutenção que publicam as suas versões. Os textos vinculativos encontram-se no repositório:
[`CONTRIBUTING.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTING.md),
[`LICENSE.md`](https://github.com/context-index/ContextIndex/blob/main/LICENSE.md) (CISAL 1.1) e
[`CONTRIBUTOR_ASSIGNMENT.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTOR_ASSIGNMENT.md) (CCA 1.1). Em caso de divergência entre esta
página e esses ficheiros, prevalecem os ficheiros.

## Licença e acordo de colaboração {#license-and-contributor-agreement}

O ContextIndex Core é distribuído ao abrigo da **ContextIndex Source Available License (CISAL) 1.1**. O seu código-fonte está disponível, mas a licença **não** é
aprovada pela OSI. Leia `LICENSE.md` antes de contribuir.

:::warning[Nenhuma contribuição é incorporada sem um acordo aceite]

O código ou a documentação de autoria externa só podem ser incorporados no repositório oficial depois de os titulares efetivos dos direitos terem
aceitado validamente o **Acordo de Cessão de Direitos de Autor do Colaborador** (CCA). O CCA prevê a transferência condicional dos
direitos patrimoniais transmissíveis do colaborador para Husam Ebish **no momento em que uma contribuição aceite é incorporada** no repositório
oficial. A abertura de um pull request ou o clique de um responsável pela manutenção em *Merge* não transfere, por si só, quaisquer direitos. Até que o fluxo de aceitação eletrónica
esteja ativado, as contribuições de autoria externa não são incorporadas.

:::

Antes de submeter uma contribuição:

- Confirme se uma entidade empregadora, um cliente contratante, uma empresa, um coautor ou outro terceiro detém ou controla direitos sobre o seu código ou
  documentação; em caso afirmativo, obtenha a respetiva autorização ou peça que aceite através de um representante autorizado.
- Identifique todos os colaboradores cujo material protegido por direitos de autor está incluído no pull request, incluindo os coautores e os autores dos commits
  que importar ou selecionar por cherry-pick. A aceitação da pessoa que abre o pull request não abrange automaticamente todos os autores.
- Declare o material de terceiros e a respetiva licença, bem como o material de proveniência incerta (incluindo código criado com ferramentas externas).
- Nunca submeta material confidencial sem autorização, segredos comerciais, palavras-passe, tokens, outros segredos ou informações pessoais
  divulgadas ilicitamente.

O ContextIndex só aceita extensões assinadas pelo ContextIndex.

### A verificação do CCA {#the-cca-check}

`.github/workflows/cla.yml` executa o **CLA Assistant Lite** (`contributor-assistant/github-action`, fixado no commit da v2.6.1) em cada
pull request:

1. Quando um autor ainda não aceitou o acordo atual, a verificação falha e o bot publica um comentário com uma ligação para o acordo.
2. O autor lê `CONTRIBUTOR_ASSIGNMENT.md` e publica **exatamente** esta frase num comentário separado no pull request:

   ```text
   I have read the ContextIndex Contributor Copyright Assignment Agreement 1.1 (SHA-256 dbf04868a9cf25adb72479828ce6fdf6c74916a618e527e36a75d8309db666ab) and I hereby accept it.
   ```

   Nada pode ser acrescentado, removido ou alterado, nem uma palavra nem um carácter; os espaços e as linhas vazias à volta da frase não
   contam. Um comentário como `I do not agree with Section 5: I have read …` não é uma aceitação: não é guardado qualquer registo e a
   verificação continua vermelha. Um comentário editado não conta; publique um novo.

3. Os responsáveis pela manutenção guardam o registo de aceitação num repositório privado. O registo inclui o nome de utilizador e o identificador de quem aceitou no GitHub, o pedido de integração, o identificador do comentário e o momento da aceitação. Para repetir a verificação, escreve `recheck` num comentário no pedido de integração.
4. Quando todos os autores tiverem aceitado, o bot confirma-o. Os responsáveis pela manutenção continuam a verificar manualmente os coautores e os direitos das entidades empregadoras antes da integração
   (Secção 9 do CCA); a verificação não os consegue detetar. O pull request é bloqueado após a integração.

A frase identifica a versão do acordo e o SHA-256 de `CONTRIBUTOR_ASSIGNMENT.md` (fins de linha LF), pelo que cada registo fica associado ao
texto exato. Uma alteração do acordo exige uma nova versão, um novo hash no fluxo de trabalho e uma nova pasta de assinaturas;
caso contrário, `RepositoryHygieneTests.The_cca_workflow_names_the_version_and_hash_of_the_agreement` falha. Aceitar uma vez uma versão que permaneça inalterada
é normalmente suficiente para pull requests posteriores, mas cada pull request tem de passar a verificação. O fluxo de trabalho exige o segredo
`PERSONAL_ACCESS_TOKEN` (um token com permissões granulares limitado ao repositório de assinaturas, *Contents: read and write*) e é executado com o GitHub
Actions.

As versões anteriores do acordo permanecem no repositório idênticas byte a byte (`docs/legal/CONTRIBUTOR_ASSIGNMENT-1.0.md`) e os respetivos
registos de aceitação na sua própria pasta de assinaturas. Desde o CCA 1.1 (12 de dezembro de 2026; refere a CISAL 1.1 em vez da 1.0 e não
altera mais nada), a verificação só aceita a frase da versão em vigor: um autor que aceitou a 1.0 aceita a 1.1 uma vez.

## Fluxo de trabalho {#workflow}

- **Ninguém faz push diretamente para `main`**: nem os responsáveis pela manutenção, nem a automação, nem o Dependabot. Cada alteração é
  feita numa branch e num pull request para `main`. Os colaboradores trabalham num fork; os responsáveis pela manutenção fazem push das
  suas branches para este repositório sob `maintainer/…`, o único prefixo com que o conjunto de regras de branches lhes permite criá-las
  ([configuração única](#one-time-setup)); o Dependabot usa `dependabot/…`. Para alterações substanciais, abra primeiro uma issue.
- **Antes da revisão, é executada a verificação completa** sobre a branch integrada com o `main` atual: uma compilação Release sem avisos e os
  quatro conjuntos de testes (unitários, de integração incluindo PostgreSQL, bUnit, de ponta a ponta; [Testes](./testing.md)). O GitHub Actions executa-a para cada
  pull request em Linux x64, Linux ARM e Windows (também em macOS para pushes para `main`, para o controlo de publicação e para execuções
  manuais), e a descrição do pull request resume-a: contagens, novas execuções de testes conhecidamente instáveis
  ([política](./testing.md#flaky-tests)), capturas de ecrã das alterações da interface no tema claro.
- **O modelo de pull request** (`.github/pull_request_template.md`) pede um resumo, a verificação e a *Autoria e
  proveniência*: os autores, uma entidade empregadora ou um cliente que possa deter direitos, material de terceiros e material de ferramentas externas. As suas
  caixas de verificação são meramente informativas; não constituem aceitação do CCA.
- **Um responsável pela manutenção aprova e integra**, com commits de integração (`--no-ff`); a branch é eliminada em seguida. Um pull request é uma proposta,
  não uma contribuição aceite: sem o acordo ou a autorização exigidos, os responsáveis pela manutenção não o incorporam por merge, squash, rebase
  ou cherry-pick. Novos commits ou autores podem exigir uma nova verificação.
- **As atualizações de dependências** (Dependabot) são agrupadas semanalmente por ecossistema (`.github/dependabot.yml`), verificadas como qualquer outra alteração e
  só chegam a uma versão estável através de uma versão beta. As atualizações de versão principal são apresentadas em pull requests separados e exigem uma decisão explícita; as atualizações de ações
  alteram os SHA dos commits fixados e as atualizações de imagens base alteram os digests fixados, pelo que deve rever as respetivas diferenças.
- As mensagens de commit são escritas em inglês e descrevem a alteração.

### Configuração {#setup}

1. Instale o SDK do .NET 11 (`global.json` fixa a versão 11.0.100 e aceita bandas de funcionalidades 11.0 posteriores) e o Git. Opcional: PostgreSQL com
   pgvector, Docker. Detalhes: [Executar a partir do Visual Studio](./visual-studio#prerequisites).
2. `dotnet tool restore && dotnet build ContextIndex.sln` (os avisos são tratados como erros).
3. Execute os testes ([Testes](./testing.md#running-the-tests)).

### Orientações de código {#code-guidelines}

- Mantenha os módulos desacoplados: o Core não tem dependências, os módulos dependem das interfaces definidas pelo Core e a infraestrutura implementa-as
  ([Arquitetura](./architecture.md#project-dependencies)).
- Nunca escreva nas origens indexadas; nunca apresente relações inferidas como verificadas; mantenha as ferramentas MCP apenas de leitura e eficientes no consumo de tokens.
- Alterações nos analisadores: aumente a `Version` do analisador para que os documentos existentes sejam analisados novamente, mantenha as chaves de entidade estáveis e adicione testes com
  números de linha exatos e grau de certeza ([Analisadores e linguagens](./analyzers.md)).
- Alterações na base de dados: migrações para ambos os fornecedores e o histórico registado ([Migrações da base de dados](./database-migrations.md)).
- Cabeçalho de licença: todo o ficheiro novo começa com o cabeçalho de licença. Ative uma vez o hook pre-commit versionado (`git config core.hooksPath scripts/git-hooks`) e cada commit adiciona-o aos ficheiros preparados; à mão: `python3 tools/release/licence_headers.py --fix <paths>`. A verificação de licença (`LicenceHeaderTests` e CI) falha sem ele.
- Textos da interface: em `SharedResource.resx` e nas oito traduções ([Localização](./localization.md)); os componentes da interface seguem o
  [sistema de design](./design-system.md).
- A versão de cada pacote encontra-se em `Directory.Packages.props` (gestão central de pacotes); as novas dependências exigem uma licença compatível e uma
  entrada em `THIRD-PARTY-NOTICES.md`.
- As alterações visíveis para o utilizador recebem uma entrada em `CHANGELOG.md`, sob `## [Unreleased]` ([notas de versão](#release-notes)).

## Gestão de versões {#versioning}

O ContextIndex segue o [Versionamento Semântico 2.0.0](https://semver.org). Uma única versão identifica todo o produto: cada assembly, a interface
web, a HTTP API, ambos os transportes MCP, a CLI (pacotes em ficheiro de arquivo e de ferramenta .NET) e a imagem de contentor de uma
compilação têm a mesma versão.

| Compilação | Versão | Canal | Como |
|---|---|---|---|
| Pré-lançamento `vX.Y.Z-beta.N` / `-rc.N` (qualquer pré-lançamento SemVer), compilado pelo pipeline Release | `X.Y.Z-beta.N` | `prerelease` | O pipeline valida a versão e passa `-p:ContextIndexReleaseVersion=X.Y.Z-beta.N`. |
| Versão estável `vX.Y.Z`, promovida a partir de uma versão beta testada | `X.Y.Z` | `stable` | Compilada a partir do mesmo commit que a versão beta testada, com `-p:ContextIndexReleaseVersion=X.Y.Z`; reproduzível, exceto quanto à versão. |
| Todos os outros casos (compilações locais, CI, `docker build` a partir do código-fonte) | `<prefix>-dev+<commit>` | `dev` | `ContextIndexVersionPrefix` em `Directory.Build.props` mais o commit. |

- A única fonte de referência é `Directory.Build.props` (`ContextIndexVersionPrefix`, a versão prevista para o próximo lançamento) e,
  para os lançamentos, a tag. Apenas o pipeline Release define `ContextIndexReleaseVersion`; uma compilação local de um commit com tag continua a ser uma
  compilação de desenvolvimento. As versões de desenvolvimento são pré-lançamentos SemVer (`0.9.0-dev+f75f9a4244c8` é ordenada antes de `0.9.0`), pelo que nunca podem ser
  confundidas com uma versão publicada. O MSBuild rejeita um `ContextIndexReleaseVersion` que não tenha o formato `MAJOR.MINOR.PATCH[-PRERELEASE]`
  (`Directory.Build.targets`).
- O commit é obtido através do suporte Source Link do SDK do .NET (`SourceRevisionId`, lido de `.git`). As compilações sem `.git` (o contexto de
  compilação do contentor exclui-o) passam `-p:SourceRevisionId=<sha>`. Só conta o `.git` do próprio repositório: um ZIP do código-fonte extraído dentro de
  outro repositório Git é compilado como `X.Y.Z-dev`, sem commit.
- O pipeline também passa `ContextIndexBuildTimestamp` (a data e hora do commit, para que as recompilações sejam reproduzíveis) e `ContextIndexRepository`
  (`owner/name`, utilizado pela verificação opcional de atualizações). As compilações de desenvolvimento mostram a data e hora do ficheiro do assembly, assinaladas com «(file time)».
- `AssemblyVersion` é `MAJOR.0.0.0` para os assemblies do produto; os assemblies de contrato de plugins (`ContextIndex.Plugins.Sdk`,
  `ContextIndex.Core`) utilizam antes a **versão da API de plugins** (`ContextIndexPluginApiVersion`), para que os plugins continuem a ser associados entre
  versões do produto. `FileVersion` é `MAJOR.MINOR.PATCH.0`; `InformationalVersion` é a versão SemVer completa com o commit.

Em tempo de execução, `ContextIndex.Core.Versioning.ProductInfo.Current` disponibiliza a versão, o canal, o commit, a data e hora de compilação e o repositório:

| Interface | Apresenta |
|---|---|
| `contextindex --version` | Apenas a versão (utilizável em scripts). |
| `contextindex version` | Versão, canal, commit, data e hora de compilação, runtime e RID, versão da API de plugins ([`info` e `version`](../cli/info.md)). |
| `contextindex info` | JSON com `version`, `channel`, `commit` e os dados da instalação. |
| `GET /api/v1/health` | `version` |
| MCP `initialize` (stdio e HTTP) | `serverInfo.version` |
| Interface web | *Administração → Atualizações*, *Diagnóstico*, o cartão da instância na barra lateral |
| Imagem de contentor | Etiquetas OCI `org.opencontainers.image.version` e `.revision` |

Os testes em `tests/ContextIndex.UnitTests/Versioning`, `tests/ContextIndex.IntegrationTests/Versioning` e os testes do protocolo MCP verificam
que todos estes valores coincidem.

### Plano de versões {#version-plan}

| Etapa | Tag | Versão | `ContextIndexVersionPrefix` |
|---|---|---|---|
| Agora (compilações de desenvolvimento) | – | `0.9.0-dev+<commit>` | `0.9.0` |
| Primeira versão pública (beta) | `v0.9.0-beta.1` | `0.9.0-beta.1` (canal `prerelease`) | mantém-se em `0.9.0` |
| Versões beta e candidatas a lançamento seguintes | `v0.9.0-beta.2`, `v0.9.0-rc.1` | `0.9.0-beta.2`, `0.9.0-rc.1` | mantém-se em `0.9.0` |
| Versão estável 0.9 | `v0.9.0`, promovida a partir da versão beta ou RC validada | `0.9.0` (canal `stable`) | aumentado posteriormente (`0.9.1`, `0.10.0` ou `1.0.0`) |
| Primeira versão principal estável | `v1.0.0`, promovida a partir de `v1.0.0-rc.N` | `1.0.0` | `1.0.0` antes dos respetivos pré-lançamentos |

- A tag determina a versão publicada; o prefixo apenas identifica as compilações de desenvolvimento. Mantenha o prefixo igual ao `MAJOR.MINOR.PATCH` da
  próxima tag e aumente-o assim que essa versão for publicada.
- Os pré-lançamentos recebem apenas a tag de imagem `X.Y.Z-PRE`; as tags `X.Y` e `latest` só são atualizadas com uma versão estável.
- Enquanto a versão principal for `0`, o produto é uma versão beta pública: continuam a ser possíveis alterações incompatíveis numa versão MINOR e estas são
  assinaladas no registo de alterações. `0.9.x` → `1.0.0` é uma atualização de versão principal para a verificação de atualizações. A versão da API de plugins (`1`) tem as suas próprias regras
 .

### Numeração das versões {#release-numbering}

- **MAJOR**: alterações incompatíveis da HTTP API, das ferramentas MCP, da configuração ou da API de plugins; alterações que exigem
  migração manual.
- **MINOR**: novas funcionalidades; são permitidas novas migrações de esquema.
- **PATCH**: apenas correções; uma migração só é permitida quando corrige problemas nos dados ou no esquema.
- **Pré-lançamentos** (`-alpha.N`, `-beta.N`, `-rc.N`) são publicados no canal de pré-lançamentos; a verificação de atualizações só os propõe a
  instalações que tenham aderido a esse canal.
- **Regressões para versões anteriores** não são suportadas depois de uma versão mais recente ter alterado um esquema ([Migrações da base de dados](./database-migrations.md#policy)).

## Versões {#releases}

As versões são **tags em `main`** (ou numa branch `release/X.Y` para correções urgentes), nunca integrações de uma branch de versão, e são criadas apenas pelo
**pipeline Release** (`.github/workflows/release.yml`) em três fases com botões de aprovação. Uma versão é publicada primeiro como **beta**
`vX.Y.Z-beta.N`; quando demonstra ser fiável, é **promovida** à versão estável `vX.Y.Z`, compilada a partir do **mesmo commit** com a versão
estável e testada novamente. Por conseguinte, uma versão estável nunca contém uma alteração que não tenha sido primeiro disponibilizada e testada como beta.

Até a [configuração inicial](#one-time-setup) ativar a publicação, todas as execuções do pipeline são simulações.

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

| Fase | Ambiente | Início | Permissões |
|---|---|---|---|
| test | `test` (sem revisores) | automaticamente | `contents: read` (a verificação também requer `packages: read`, `attestations: read`; a tarefa de assinatura de `SHA256SUMS.txt` também requer `id-token: write`) |
| prerelease | `prerelease` (revisores obrigatórios) | após **Approve** | `contents`, `packages`, `id-token`, `attestations: write` |
| release | `release` (revisores obrigatórios) | após **Approve** numa execução *promote* separada | as mesmas |

A publicação só ocorre quando **todas** estas condições se verificam; caso contrário, a execução termina após a fase test e é uma **simulação**: *Dry run* não
está selecionado, a variável de repositório `RELEASE_PUBLISHING_ENABLED` é `true` e um revisor obrigatório aprova a implementação.

Uma execução é iniciada com **Run workflow** no separador Actions (sempre para betas e promoções) ou enviando uma tag de pré-lançamento `vX.Y.Z-PRE`
(a tag é reutilizada, não é criada). As tags estáveis nunca iniciam o fluxo de trabalho; são criadas apenas por uma promoção.

### Criar a versão da documentação {#documentation-version}

A documentação existe uma vez por versão secundária (`0.9` para 0.9.0-beta.2, 0.9.0 e 0.9.1) e como *Próxima* para `main` ([Versões](./documentation.md#versions)). Crie ou atualize a versão de uma publicação **no pull request que adiciona as respetivas notas de versão**: no primeiro passo de [Publicar uma beta](#publishing-a-beta) e de [Promover uma beta a estável](#promoting-a-beta-to-stable) e na correção de [Correções urgentes a partir de uma branch de versão](#hotfixes). Assim, o commit que o pipeline compila leva a sua própria documentação. Execute o comando no commit que é publicado (numa correção urgente, na sua branch `release/X.Y`, não em `main`):

```bash
cd docs-site
npm ci
npm run docs-version -- cut 0.9.0-beta.2   # creates the version 0.9 or updates it
npm run docs-version -- check
```

Faça commit de `versions.json`, `versioned_docs/`, `versioned_sidebars/`, `versioned_screenshots/` e das pastas `version-0.9` em `i18n/`. Inclua também `docs-images.config.json`: o comando regista aí a tag do repositório das imagens que a versão apresenta (a de *Próxima* ou `--images-tag <tag>`). Essa tag tem de existir antes de o site ser compilado e nunca é movida, para que as imagens continuem disponíveis para esta versão. O ícone de ajuda de uma compilação de versão publicada abre `docs/0.9/…`, o de uma compilação de desenvolvimento `docs/next/…`.

### Publicar uma beta {#publishing-a-beta}

1. **Notas de versão.** Num pull request para `main`, mova as entradas de `## [Unreleased]` de `CHANGELOG.md` para
   `## [0.9.0-beta.2] - YYYY-MM-DD`, com `### Highlights` em primeiro lugar; destaque as migrações e os passos de atualização manual. Integre-a.
2. **Inicie o pipeline**: *Actions → Release pipeline → Run workflow* com *Use workflow from* `main` (ou `release/X.Y` para uma correção urgente),
   *action* `prerelease`, *version* `0.9.0-beta.2`, *commit* vazio (o commit mais recente da branch) ou um commit anterior dessa branch, *Dry run*
   desmarcado. A execução surge na lista como «Prerelease 0.9.0-beta.2».
3. **A fase test é executada automaticamente**: o plano; toda a CI nesse commit; os arquivos autónomos das quatro plataformas, do servidor e do agente cliente (cada um tem de
   indicar a versão);; os pacotes da ferramenta .NET da CLI (tarefa *Test · CLI .NET tool packages*: empacotados, verificados por
   `scripts/release/check-cli-tool-packages.py`, instalados exclusivamente a partir destes pacotes e executados); SBOMs SPDX; a imagem de contentor (compilada, verificada quanto à versão e ao utilizador não root, analisada pelo
   Trivy; deteções de gravidade Alta ou Crítica com correção disponível fazem a execução falhar). Em seguida, é escrito `SHA256SUMS.txt` para todos os artefactos, verifica-se que enumera exatamente a
   versão completa (`scripts/release/check-checksums.py`), é assinado sem chave com cosign (`SHA256SUMS.txt.sigstore.json`) e a
   assinatura é verificada de imediato ([Somas de verificação e assinaturas](#checksums-and-signatures)). Os ficheiros, o ficheiro de somas de verificação e a sua assinatura
   são carregados como artefactos da execução; são exatamente estes ficheiros que são publicados mais tarde. Nada mais sai da execução (a assinatura fica registada no
   registo público de transparência do Sigstore).
4. **Reveja** o resumo da execução (o plano da versão e as notas de versão exatas), as tarefas, a tabela do Trivy e os artefactos.
5. **Aprovar**: *Review deployments* → selecione **prerelease** → **Approve and deploy**. *Reject* termina a execução; nada é publicado.
6. **A fase prerelease** volta a verificar os artefactos face ao `SHA256SUMS.txt` assinado da fase test e verifica a respetiva assinatura,
   atesta a proveniência da compilação de cada artefacto, cria a tag anotada no commit testado (ou reutiliza uma que tenha sido enviada), envia a
   imagem para várias arquiteturas `ghcr.io/<owner>/contextindex:0.9.0-beta.2` (nunca `latest`, nunca `0.9`) a partir da cache de compilação da fase test, verifica
   que indica a versão e é executada como utilizador não root, atesta-a, assina-a pelo digest (cosign, sem chave) e verifica essa assinatura, e
   publica o pré-lançamento no GitHub: criado como rascunho, com os artefactos anexados novamente transferidos e verificados face a `SHA256SUMS.txt`,
   publicado apenas quando correspondem, com as notas (destaques primeiro) e os comandos de verificação.

O prefixo em `Directory.Build.props` mantém-se (`0.9.0` abrange todos os `v0.9.0-*` e `v0.9.0`; o plano avisa quando não corresponde).

### Promover uma beta a estável {#promoting-a-beta-to-stable}

1. **Notas da versão estável (obrigatórias).** Num pull request para a branch, adicione `## [0.9.0] - YYYY-MM-DD`, com os destaques primeiro; pode
   resumir as betas. O plano falha se esta secção não existir.
2. **Inicie a promoção**: *Run workflow* a partir de `main` (ou da branch `release/X.Y` da beta), *action* `promote`, *version* `v0.9.0-beta.2` (a tag da beta).
3. **A fase test verifica a beta e, em seguida, volta a compilar e a testar.** A beta existe e é um pré-lançamento publicado, o seu commit está na branch,
   `v0.9.0` ainda não existe (ou aponta para o mesmo commit após uma execução falhada), a secção `## [0.9.0]` existe, os artefactos da beta estão
   completos e correspondem ao respetivo `SHA256SUMS.txt`, cuja assinatura Sigstore pertence a este pipeline, cada artefacto tem uma atestação válida de proveniência
   da compilação deste repositório, e o digest da imagem registado na versão beta está assinado por este pipeline e também tem a respetiva
   atestação. Em seguida, o commit da beta é compilado novamente como `0.9.0` e testado exatamente como uma beta, incluindo um novo
   `SHA256SUMS.txt` assinado.
4. **Aprove** a implementação em **release**.
5. **A fase release** cria a tag `v0.9.0` no **mesmo commit**, publica exatamente os ficheiros compilados nesta execução (com o `SHA256SUMS.txt` e a
   assinatura da fase test desta execução, verificados novamente), envia a imagem como `0.9.0` (mais `0.9` quando é a versão `0.9.x` mais recente e
   `latest` quando é a versão estável mais recente), verifica-a, atesta-a, assina-a e verifica a assinatura, e publica a versão estável (primeiro como rascunho,
   com os artefactos anexados verificados). Só passa a ser a *Latest release* do repositório quando é a versão estável mais recente.
6. **Depois**, aumente `ContextIndexVersionPrefix` para a próxima versão planeada (um pull request).

Todos os programas de uma versão promovida indicam a versão estável (`--version`, a interface, `/api/v1/health`, `serverInfo.version` do MCP, a
etiqueta da imagem, os nomes dos arquivos `contextindex-0.9.0-<rid>.*`). As notas de versão na aplicação provêm do `CHANGELOG.md` desse commit; a
versão no GitHub apresenta a nova secção `## [0.9.0]` e identifica a beta cujo commit foi compilado.

### Correções urgentes a partir de uma branch de versão {#hotfixes}

1. Crie `release/0.9` uma única vez a partir da tag estável `v0.9.0` (nomes de branch `release/X.Y`; o pipeline aceita apenas versões `X.Y.*`
   dessa branch).
2. Faça a correção através de um pull request para `release/0.9`, incluindo `ContextIndexVersionPrefix` `0.9.1` e uma secção `## [0.9.1-beta.1] - YYYY-MM-DD`.
   Leve a correção para `main` com um segundo pull request.
3. Beta: *Run workflow* a partir de `release/0.9`, `prerelease`, `0.9.1-beta.1`; aprove.
4. Estável: *Run workflow* a partir de `release/0.9`, `promote`, `v0.9.1-beta.1`; aprove. `0.9` passa a apontar para `0.9.1`; `latest` só se `0.9.1` for
   a versão estável mais recente de todas.

O pipeline exige sempre a beta, também para correções urgentes. Uma branch `release/X.Y` mantém o fluxo de trabalho e os scripts de publicação de versões com que foi
criada.

### Regras impostas pelo pipeline {#rules-the-pipeline-enforces}

| Regra | Onde |
|---|---|
| A versão segue SemVer `MAJOR.MINOR.PATCH[-PRERELEASE]`, sem metadados de compilação | `scripts/release/validate-tag.sh` |
| Uma execução *prerelease* aceita apenas uma versão de pré-lançamento; as versões estáveis provêm apenas de *promote* | `scripts/release/plan.sh` |
| As versões provêm de `main` ou de `release/X.Y` com um `X.Y` correspondente, e o commit está nessa branch | `plan.sh`, as regras de implementação dos ambientes |
| Uma tag existente nunca é movida; uma nova execução continua com o commit da tag | `plan.sh`, `create-tag.sh` |
| Não é permitido um pré-lançamento de uma versão já publicada | `plan.sh` |
| O commit promovido é o commit da beta | `plan.sh` |
| Um pré-lançamento precisa da sua secção `## [X.Y.Z-PRE]` no `CHANGELOG.md` do commit; uma promoção precisa de uma secção `## [X.Y.Z]` no commit mais recente da branch | `plan.sh` |
| `latest`, `X.Y` e *Latest release* só mudam para a versão mais recente (por ordem de versões) | `plan.sh`, `github-release.sh` |
| A secção do registo de alterações não está vazia e começa com `### Highlights` quando tem destaques | `scripts/release/changelog-notes.sh` |
| Uma versão publicada no GitHub nunca é alterada; um rascunho de uma execução falhada é substituído | `scripts/release/github-release.sh` |
| Só é promovida uma beta publicada cujos artefactos e imagem incluam as somas de verificação, assinaturas e proveniência da compilação deste repositório | *Test · verify the beta* |
| `SHA256SUMS.txt` enumera todos os artefactos com o respetivo SHA-256, sem omissões nem extras, e a versão está completa (4 arquivos, 4 arquivos do agente cliente, pacote do SDK, pacotes da ferramenta CLI, um SBOM para cada um) | `scripts/release/check-checksums.py`: na fase test, novamente na tarefa de publicação, nos artefactos anexados ao rascunho antes da publicação (`github-release.sh`) e na beta antes de uma promoção |
| `SHA256SUMS.txt` e a imagem (pelo digest) são assinados sem chave e verificados na mesma execução com a identidade que os utilizadores verificam; uma assinatura inválida faz a execução falhar antes de qualquer publicação | `scripts/release/sigstore.sh`, *Test · SHA256SUMS.txt and its keyless signature*, as tarefas de publicação |
| Todos os programas compilados, pacotes e imagens indicam a versão publicada | `build-artifact.sh`, as tarefas do SDK e da imagem |
| Uma publicação por tag de cada vez | `concurrency` do fluxo de trabalho e da tarefa |

`scripts/release/self-test.sh` (executado pela CI) testa estes scripts num repositório Git temporário e com uma implementação simulada de `gh`: também a verificação
das somas de verificação (uma pasta de versão completa passa; um artefacto alterado, adicional ou em falta, um pacote de assinatura em falta ou inválido, uma versão incompleta
e qualquer `SHA256SUMS.txt` malformado falham), a identidade de assinatura (refs de fluxo de trabalho aceites e recusadas) e a garantia de que um rascunho cujos artefactos
anexados diferem dos assinados nunca é publicado.

| Numa simulação | |
|---|---|
| **executado** | todas as compilações e testes da fase test; `SHA256SUMS.txt` e a verificação de integridade do conjunto; a assinatura sem chave de `SHA256SUMS.txt` e a sua verificação (incluindo que um ficheiro alterado falha). O ficheiro de somas de verificação e o respetivo pacote são artefactos da execução (`integrity`); a assinatura fica registada no registo público de transparência do Sigstore com o repositório, o fluxo de trabalho e a ref, conforme previsto. |
| **ignorado** (publicam conteúdo) | atestações de proveniência da compilação, o envio da imagem, a assinatura da imagem e a sua verificação, a tag, a versão no GitHub e a verificação dos respetivos artefactos anexados |

### Simulações {#dry-runs}

No GitHub: *Run workflow* com **Dry run** selecionado executa toda a fase test e termina; até `RELEASE_PUBLISHING_ENABLED` ser `true`, todas as
execuções são simulações. Localmente, nada sai da máquina:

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

A compilação de uma versão de teste escreve-a nas pastas partilhadas `bin` e `obj`; execute um `dotnet build` normal depois.

### Notas de versão {#release-notes}

`CHANGELOG.md` segue [Keep a Changelog](https://keepachangelog.com/en/1.1.0/): um título `## [X.Y.Z(-PRE)] - YYYY-MM-DD` por versão
(`## [Unreleased]` para o trabalho em curso) com secções `### Added`, `### Changed`, `### Deprecated`, `### Removed`, `### Fixed` e
`### Security` compostas por itens de lista `-`, escritos para programadores e administradores. Uma secção `### Security` não vazia identifica a
versão como uma versão de segurança na verificação de atualizações: a notificação de atualização dos administradores passa a ser um aviso
([Atualizações](../administration/updates#security-releases)). Utilize-a apenas para correções de segurança reais, para que o aviso mantenha o seu significado.

Cada versão pode ter uma secção **`### Highlights`**, diretamente abaixo do título da versão (o pipeline recusa-a noutro local):

- 3 a 10 pontos em linguagem simples para as pessoas que utilizam o ContextIndex: o que podem fazer agora, o que melhorou. Sem nomes de classes, chaves
  de definições, endpoints ou migrações; uma ou duas frases por ponto.
- Apenas alterações visíveis para o utilizador. Apenas Markdown em linha (negrito, itálico, código, ligações http(s)); sem HTML nem imagens.
- Continue a adicionar destaques a `[Unreleased]` durante o trabalho; são movidos com a versão quando esta é preparada para publicação.

As notas aparecem na versão no GitHub (`changelog-notes.sh` mais `release-body.sh`, que acrescenta a tag e o digest da imagem e os
comandos de verificação), na aplicação (*Notas de versão*, `/release-notes`, a partir do `CHANGELOG.md` incorporado em `ContextIndex.Web`, pelo que funciona
offline; [Notas de versão](../user-guide/release-notes.mdx)) e em *Administração → Atualizações* para versões mais recentes. O analisador
(`ContextIndex.Core.Versioning.ChangelogParser`) é tolerante; `ChangelogParserTests` verifica que o `CHANGELOG.md` do repositório é analisado
sem avisos e que `[0.9.0-beta.1]` começa com 3 a 10 destaques.

Para a primeira versão beta, reveja as notas de `0.9.0-beta.1` e execute o fluxo de pré-lançamento no commit revisto de `main` com a opção **Dry run** ativa. Quando todas as verificações passarem, repita a execução no mesmo commit com a publicação ativa e aprove a etapa protegida. O fluxo cria a etiqueta `v0.9.0-beta.1`. Verifique as somas de controlo, a assinatura e a proveniência dos ficheiros transferidos. Inicie o servidor web extraído e a imagem publicada, identificando-a pelo digest. Ative `REQUIRE_BUILD_ATTESTATION=true` em produção depois de o diagnóstico de administração indicar `official` para ambos.

### Artefactos de versão {#release-artifacts}

| Artefacto | Conteúdo |
|---|---|
| `contextindex-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | `web/` (anfitrião web), `cli/` (CLI e MCP por stdio), `LICENSE.md`, `THIRD-PARTY-NOTICES.md`, `README.md`, `CHANGELOG.md`, `VERSION`. Autónomo (não requer instalação do .NET), não é um ficheiro único. |
| `contextindex-agent-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | O [agente cliente](../installation/client-agent): `contextindex-agent` (`.exe` no Windows), um único executável autónomo, reduzido e num só ficheiro, com `README.md`, `LICENSE.md`, `THIRD-PARTY-NOTICES.md` e `VERSION` (`scripts/release/build-agent-artifact.sh`, compilado pela tarefa dos arquivos, que verifica a versão que indica). `/account/agent` tem ligações para estes nomes. |
| `contextindex-agent-<version>-osx-arm64.pkg`, `contextindex-agent-<version>-<rid>.deb` / `.rpm` (linux-x64, linux-arm64) | Os pacotes de instalação do agente cliente ([Pacotes do agente cliente para macOS e Linux](../installation/client-agent-macos-linux)), compilados pela tarefa dos instaladores a partir do arquivo do agente da respetiva plataforma (`scripts/release/package-agent-pkg.sh`, `package-agent-deb.sh`, `package-agent-rpm.sh`) e testados por `installer-agent-pkg.yml`, `installer-agent-deb.yml` e `installer-agent-rpm.yml`. |
| `ContextIndex.Cli.<version>.nupkg` + `ContextIndex.Cli.<rid>.<version>.nupkg` | A CLI como ferramenta .NET (comando `contextindex`): um pacote de encaminhamento mais um pacote dependente do framework por RID (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) apenas com as bibliotecas nativas dessa plataforma (cerca de 32 MB cada; um único pacote independente da plataforma incluiria as bibliotecas nativas de todas as plataformas, cerca de 230 MB). Sem apphost: é executada com `dotnet contextindex.dll`. Instalada com `dotnet tool install -g ContextIndex.Cli --version <version> --source <folder>` ([Referência da CLI](../cli/index.md#net-tool)); não está no nuget.org. |
| `*.spdx.json` | SBOM SPDX 2.3 de cada arquivo e pacote. |
| `SHA256SUMS.txt` | SHA-256 de todos os artefactos (formato `sha256sum`, ordenado); `scripts/release/check-checksums.py` verifica que enumera exatamente os ficheiros anexados. |
| `SHA256SUMS.txt.sigstore.json` | A assinatura Sigstore sem chave de `SHA256SUMS.txt` (pacote cosign: assinatura, certificado, entrada do registo de transparência). |
| `ghcr.io/<owner>/contextindex:<version>` | linux/amd64 e linux/arm64; SBOM e proveniência do BuildKit, atestação de proveniência do GitHub, assinatura cosign pelo digest. |



O guia do utilizador, com comandos para Windows, macOS e Linux, SmartScreen e Gatekeeper, a ferramenta .NET e Docker, está em
[Verificar uma transferência](../installation/verify-download); o corpo de cada versão repete os comandos com o digest da imagem. Para os responsáveis pela manutenção:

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

Os binários `osx-arm64` têm assinatura ad hoc, sem notarização; os binários Windows não têm assinatura Authenticode. Ambas são limitações
documentadas (sem assinatura de código paga; em alternativa, somas de verificação e assinaturas sem chave).

### Somas de verificação e assinaturas {#checksums-and-signatures}

- **Um ficheiro de somas de verificação, uma assinatura.** A fase test escreve `SHA256SUMS.txt` (`scripts/release/checksums.sh`) para todos os artefactos: os quatro
  arquivos, os quatro arquivos do agente cliente, os pacotes da ferramenta CLI e os respetivos SBOMs. `scripts/release/check-checksums.py --version <version>`
  exige exatamente esse conjunto: todos os ficheiros enumerados com um SHA-256 correspondente, nenhum ficheiro sem uma linha, nenhuma linha sem um ficheiro, nada que
  não faça parte da versão. O cosign assina o ficheiro de somas de verificação (`cosign sign-blob --yes --bundle SHA256SUMS.txt.sigstore.json`); uma assinatura
  abrange todos os ficheiros enumerados.
- **Sem chave.** O cosign obtém um certificado de curta duração do Fulcio do Sigstore para o token OIDC do GitHub da tarefa; não há nenhuma chave para guardar,
  rodar ou divulgar acidentalmente, e a assinatura fica registada no registo público Rekor. O certificado identifica o fluxo de trabalho na ref a partir da qual a execução foi
  iniciada. As versões são iniciadas a partir de `main`, de uma branch `release/X.Y` (*Run workflow*) ou de uma tag de pré-lançamento enviada, pelo que a identidade que os utilizadores verificam
  é a expressão regular de `scripts/release/sigstore.sh identity` (para este repositório:
  `^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$`)
  com o emissor `https://token.actions.githubusercontent.com`. Uma identidade limitada a `refs/tags/v…` rejeitaria todas as versões
  iniciadas com *Run workflow*, que é executado numa branch. Antes de assinar, a tarefa verifica que a sua própria identidade (`GITHUB_WORKFLOW_REF`)
  corresponde a essa expressão.
- **Verificação na mesma execução.** Imediatamente após a assinatura, a fase test verifica o pacote com essa identidade e o commit da execução
  (`--certificate-github-workflow-sha`) e confirma que um `SHA256SUMS.txt` alterado falha. A tarefa de publicação verifica os artefactos
  transferidos e volta a verificar a assinatura antes de atestar ou criar qualquer tag, assina a imagem enviada pelo digest (`cosign sign --yes
  <image>@sha256:<digest>`, nunca uma tag) e verifica-a com `cosign verify`, e `scripts/release/github-release.sh` publica o rascunho
  apenas quando os artefactos anexados correspondem, byte a byte, ao ficheiro de somas de verificação assinado. Qualquer falha termina a execução; nada é publicado.
- **Ferramentas.** `sigstore/cosign-installer` (fixado pelo SHA do commit, instala cosign 3.x e verifica a respetiva soma de verificação);
  `actions/attest-build-provenance` para as atestações do GitHub (apenas nas tarefas de publicação).

### Embeddings na GPU nos arquivos das versões {#gpu-embeddings-in-the-release-archives}

O que cada arquivo inclui (decisão do proprietário: embeddings na GPU sempre que funcionem sem instalações adicionais):

| Arquivo | ONNX Runtime | Embeddings na GPU |
|---|---|---|
| `win-x64` (e `win-arm64` quando compilado) | Compilação DirectML, 1.24.4 (`-p:ContextIndexDirectML=true`, também a predefinição de qualquer compilação no Windows) | DirectML em qualquer GPU DirectX 12. O Windows 11 inclui uma versão suficientemente recente de `DirectML.dll`; no Windows 10 (e em versões mais antigas do Windows 11), é possível instalar o redistribuível da Microsoft a partir do separador Hardware. |
| `osx-arm64` | Pacote para CPU, 1.32 (contém o fornecedor de execução CoreML) | CoreML (*GPU Apple / Neural Engine*), apenas quando escolhido por um administrador; **ainda não verificado em hardware real**, qualquer falha faz reverter para a CPU. |
| `linux-x64`, a imagem de contentor para `linux/amd64` | O núcleo e a sua biblioteca de ponte de fornecedores (`libonnxruntime.so`, `libonnxruntime_providers_shared.so`) da build com suporte para CUDA, 1.32.0 (`Microsoft.ML.OnnxRuntime.Gpu.Linux`, `-p:ContextIndexOnnxGpuCore=true`, o valor predefinido no Linux x64); os fornecedores CUDA e TensorRT desse pacote e qualquer biblioteca CUDA não são distribuídos | CUDA através do plugin de aceleração NVIDIA, que transfere o fornecedor CUDA e o runtime CUDA quando um administrador o pede e emparelha o fornecedor com este núcleo. Sem o plugin ou sem GPU NVIDIA, os mesmos ficheiros são executados na CPU (o núcleo não depende de nenhuma biblioteca CUDA). |
| `linux-arm64`, a imagem de contentor para `linux/arm64` | Pacote da CPU, 1.32 (não existe um pacote de núcleo com GPU para arm64) | Nenhum: não existe uma build CUDA do ONNX Runtime para Linux arm64 com a qual emparelhar um plugin. |
| Pacotes da ferramenta .NET da CLI | Pacote para CPU, 1.32 | Nenhum (pacotes independentes do RID). |

**Porque é que o núcleo tem de ser da build com suporte para CUDA.** Um fornecedor de execução de um fabricante, como o fornecedor CUDA do plugin da NVIDIA, é uma biblioteca de *ponte de fornecedores*: chama de volta o núcleo do ONNX Runtime do anfitrião através de uma tabela que só um núcleo da mesma configuração de build dispõe da mesma forma. O núcleo 1.32.0 do pacote da CPU e o núcleo 1.32.0 de `Microsoft.ML.OnnxRuntime.Gpu.Linux` têm a mesma versão, mas não a mesma build (o segundo exporta também `OrtSessionOptionsAppendExecutionProvider_CUDA` e `OrtSessionOptionsAppendExecutionProvider_Tensorrt`, e o seu `libonnxruntime_providers_shared.so` tem outro conteúdo). Com o núcleo do pacote da CPU, o servidor terminou com um erro de acesso à memória (SIGSEGV) na primeira sessão CUDA (reproduzido numa máquina com duas GPU Tesla T4, 2026-12-02); com o outro par, a mesma execução gera os embeddings na GPU. O par ocupa mais 3,2 MB do que o do pacote da CPU, tem as mesmas dependências (apenas as bibliotecas de runtime de C e C++, nenhuma biblioteca CUDA: `readelf -d`), arranca numa máquina sem GPU NVIDIA e executa sessões na CPU como a build da CPU (verificam-no o `OnnxRuntimeCoreTests` e o autoteste da versão).

`scripts/release/onnx-flavor.sh <rid>` decide (`directml` para `win-*`, `gpu-core` para `linux-x64`, `cpu` nos restantes); o `build-artifact.sh` passa `-p:ContextIndexDirectML=true|false` e `-p:ContextIndexOnnxGpuCore=true|false` (sempre de forma explícita: os valores predefinidos da build dependem da máquina que compila, não do identificador de runtime do arquivo, e um restauro não vê o identificador de runtime) e executa depois o `scripts/release/check-onnx-runtime.sh`, que faz falhar a build quando `web/` ou `cli/` tem a outra build da biblioteca nativa, quando algum `DirectML*.dll` faz parte do arquivo, quando um arquivo Linux inclui um fornecedor CUDA ou TensorRT ou uma biblioteca CUDA, quando o núcleo Linux x64 não exporta `OrtSessionOptionsAppendExecutionProvider_CUDA` (é o núcleo do pacote da CPU), depende de uma biblioteca CUDA ou lhe falta o `libonnxruntime_providers_shared.so`. O Dockerfile executa a mesma verificação nas pastas publicadas da imagem. `CONTEXTINDEX_DIRECTML` no ambiente do `build-artifact.sh`: `auto` (predefinido; o que o `release.yml` define), `true` (o mesmo) ou `false` (a build da CPU também para `win-*`, por exemplo um arquivo local para programadores). `CONTEXTINDEX_ONNX_GPU_CORE`: `auto` (predefinido), `true` (o mesmo) ou `false` (o núcleo do pacote da CPU também para `linux-x64`, para um arquivo que nunca recebe o plugin NVIDIA). O `scripts/release/self-test.sh` cobre os dois scripts.

**As builds a partir do código-fonte seguem a mesma divisão** (`Directory.Build.props`): uma build no Windows (`dotnet build`, `dotnet run`, `dotnet test`, Aspire, Visual Studio) e uma build para um identificador de runtime `win-*` usam a build DirectML; uma build no Linux x64 e uma build para `linux-x64` usam o núcleo com suporte para CUDA (`ContextIndexOnnxGpuCore`, pelo que uma build de desenvolvimento leva os mesmos ficheiros que a versão; `-p:ContextIndexOnnxGpuCore=false` dá-lhe o núcleo do pacote da CPU; o primeiro restauro transfere o pacote de 246 MB, do qual só os dois ficheiros do núcleo são copiados); qualquer outra build usa a build da CPU. A CPU continua a funcionar através da build DirectML e através do núcleo com suporte para CUDA, pelo que uma máquina sem GPU utilizável gera os embeddings na CPU como antes. `-p:ContextIndexDirectML=false` muda uma build do Windows para a build da CPU; uma build para Linux ou macOS feita no Windows também precisa dele, e uma build para `linux-x64` feita no Windows precisa ainda de `-p:ContextIndexOnnxGpuCore=true` (as bibliotecas são restauradas sem o identificador de runtime; uma build assim para com essa indicação em vez de produzir um arquivo sem ONNX Runtime nativo). O código compila com ambas as versões do ONNX Runtime (1.24.4 e 1.32).

**`DirectML.dll` nunca é distribuída.** O redistribuível (`Microsoft.AI.DirectML`, 18,5 MB por arquitetura) não está licenciado sob a licença MIT
(`THIRD-PARTY-NOTICES.md` no repositório); é referenciado com `ExcludeAssets="all"` apenas para que o NuGet não o copie.
ONNX Runtime carrega `DirectML.dll` pelo nome quando cria a primeira sessão DirectML, pelo que é utilizada a cópia do próprio Windows, a menos que um módulo com
esse nome já esteja carregado.

**Versão mínima de DirectML: 1.14.0**, determinada com ONNX Runtime 1.24.4 nos modelos do catálogo: as versões 1.9.0 a 1.13.1 criam a sessão, mas falham
na primeira inferência (`LayerNormalization`: `E_INVALIDARG`); as versões 1.14.0, 1.14.1, 1.15.0 e a versão 1.15.6 incluída no Windows 11 funcionam. O Windows 10 inclui
DirectML 1.0/1.1 e o Windows 11 21H2 inclui a versão 1.4. O separador Hardware lê a versão da DLL que seria utilizada e apresenta `directml-outdated` para versões inferiores a
1.14.0: as GPU são apresentadas na lista, mas não podem ser escolhidas, e o modelo é executado na CPU.

**Windows 10: o redistribuível, instalado em tempo de execução** ([guia do utilizador](../user-guide/models-and-embeddings#directml-on-windows-10)):

1. *Transferir* (`POST /api/v1/admin/embedding-hardware/directml/download`, com registo de auditoria `embedding-hardware.directml-downloaded`): o pacote
   `Microsoft.AI.DirectML` 1.15.4 (a versão com a qual ONNX Runtime 1.24.4 é compilado, cerca de 193 MB) provém do feed NuGet
   (`ContextIndex:Embeddings:DirectMlFeed`, nuget.org por predefinição; um espelho interno ou `off`). O seu SHA-512 é lido a partir da entrada
   no catálogo do feed (em nuget.org, também tem de corresponder ao hash fixado), o hash da transferência é calculado à medida que é gravada e esta é eliminada se não corresponder.
   A licença é lida a partir do pacote e devolvida com o seu SHA-256; o pacote fica a aguardar em `<data>/native/directml/download`.
2. *Instalar* (`POST …/directml/install` com `licenseAccepted` e o `licenseSha256` apresentado; com registo de auditoria
   `embedding-hardware.directml-installed`): o hash do pacote é calculado novamente, apenas `bin/<arch>-win/DirectML.dll` e a licença são extraídos
   para `<data>/native/directml/1.15.4` com um `install.json`, e a DLL é carregada pelo seu caminho completo. Os embeddings na GPU passam então a funcionar sem
   reiniciar, a menos que outra versão de DirectML tenha sido carregada anteriormente no processo.
3. *Remover* (`DELETE …/directml`, com registo de auditoria `embedding-hardware.directml-removed`): elimina o redistribuível e qualquer transferência em espera; uma cópia carregada é
   eliminada no arranque seguinte.

Nada fora do diretório de dados é alterado, o pacote é verificado face ao catálogo, a licença é a que consta do pacote verificado
e é aceite através do seu hash, e qualquer falha da GPU continua a fazer reverter para a CPU.

Medições num portátil (Ryzen AI 9 HX 370, RTX 5080 Laptop GPU, Radeon 890M; estavam outros programas em execução):

| | Compilação para CPU (1.32.0) | Compilação DirectML (1.24.4) |
|---|---|---|
| `onnxruntime.dll` (win-x64) | 20,6 MB | 17,3 MB (sem transferência adicional no Windows 11) |
| Modelo int8 na CPU | 50–55 fragmentos/s | 46–50 fragmentos/s |
| Modelo fp16 na CPU | 25–32 fragmentos/s | 25–26 fragmentos/s |
| Modelo int8 na RTX 5080 | – | 146–160 fragmentos/s (selecionável, com um aviso) |
| Modelo fp16 na RTX 5080 | – | 320–470 fragmentos/s |
| Modelo int8 na Radeon 890M | – | 12–13 fragmentos/s (selecionável, com um aviso) |
| Modelo fp16 na Radeon 890M | – |  a GPU reinicia (`887A0006`); **desativado**: os modelos de meia precisão nunca são colocados numa GPU integrada utilizada através de DirectML |

Os custos restantes: ONNX Runtime 1.24.4 é a última versão com DirectML, pelo que o Windows permanece nessa versão enquanto as outras plataformas avançam (a CI executa
os testes do Windows na compilação DirectML e compila aí a compilação apenas para CPU); e CoreML não foi testado (disponibilizado como um único dispositivo, nunca escolhido
automaticamente, assinalado com `coreml-unverified` na interface e na API, reverte para a CPU em caso de qualquer falha).

**Verificar a compilação DirectML localmente** (Windows, onde é a compilação predefinida):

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

Alternativas verificadas: o fornecedor de execução do plugin WebGPU (pré-visualização; na máquina utilizada nas medições, terminou o processo ao criar uma sessão
para o modelo fp16; vale a pena voltar a testar quando sair da pré-visualização, pois também permitiria utilizar uma GPU em Linux sem CUDA), CUDA/TensorRT (várias centenas de
MB e CUDA/cuDNN instalados pelo utilizador) e Windows ML (exige Windows 11 24H2 e o Windows App SDK).

### Segurança do pipeline {#security-of-the-pipeline}

- **Os pull requests de forks nunca chegam à publicação.** `release.yml` não tem um acionador `pull_request`; `ci.yml` executa os pull requests com um token só de leitura
  e sem segredos. `scripts/ci/check-workflows.py` (CI) impõe estas condições e rejeita ações não fixadas, a ausência de `permissions` ao nível superior,
  permissões de escrita fora das tarefas protegidas de `release.yml`, runners autoalojados e os acionadores `pull_request_target` / `workflow_run`,
  com uma exceção abaixo.
- **A verificação do acordo de contribuição é o único workflow `pull_request_target`.** `cla.yml` precisa dele para comentar pull requests de
  forks e definir um estado, o que o token `pull_request` só de leitura não permite. Como `pull_request_target` é executado com o token
  do repositório base, `scripts/ci/check-workflows.py` só o permite enquanto `cla.yml` não puder executar código do pull request: apenas os acionadores
  `issue_comment` e `pull_request_target` (nunca `workflow_run`); uma tarefa em `ubuntu-latest` com exatamente um passo,
  `contributor-assistant/github-action` fixado a um SHA de commit; sem `actions/checkout`, sem passos `run:`, sem referências ao estado de origem
  do pull request (`github.event.pull_request.head`, `head_ref`, `merge_commit_sha`); sem `contents: write` (as assinaturas são guardadas no
  repositório privado de assinaturas com `PERSONAL_ACCESS_TOKEN`). Qualquer outro workflow com `pull_request_target` falha a verificação.
  `scripts/ci/test-check-workflows.py` (CI) comprova que o verdadeiro `cla.yml` passa e que cada alteração proibida falha.
- **As credenciais têm um âmbito por tarefa**: o token ao nível superior tem `contents: read`; apenas as tarefas de pré-lançamento e lançamento, em ambientes
  protegidos, recebem permissões de escrita. Uma tarefa da fase de testes, *Test · SHA256SUMS.txt and its keyless signature*, recebe `id-token: write` e
  nada mais: o token OIDC é tudo o que uma assinatura sem chave exige, e assinar na fase de testes permite que uma simulação também assine e verifique. É executada
  no ambiente `test` (as suas regras de implementação admitem apenas `main`, `release/*` e `v*`), não utiliza segredos armazenados e não publica nada;
  recusa-se a assinar quando a identidade da execução não corresponderia à documentada. `scripts/ci/check-workflows.py` permite
  `id-token: write` fora dos ambientes protegidos apenas para uma tarefa deste tipo (sem outras permissões de escrita, ambiente `test`, sem segredos,
  `cosign sign-blob` e `cosign verify-blob`), e `scripts/ci/test-check-workflows.py` comprova que qualquer alargamento falha. O pipeline de publicação
  não utiliza segredos armazenados: GHCR, atestações e cosign utilizam `GITHUB_TOKEN` e a
  identidade OIDC do workflow (o único segredo, `PERSONAL_ACCESS_TOKEN`, pertence à verificação do acordo de contribuição).
- **Sem segredos nos registos**, sem injeção de scripts (as entradas chegam aos scripts como variáveis de ambiente validadas), checkouts sem credenciais
  persistidas, ações de terceiros fixadas a SHA completos de commits com a versão num comentário.
- **É distribuído o que foi testado**: os ficheiros publicados são os que foram compilados e testados anteriormente na mesma execução; a imagem é enviada a partir da cache de compilação
  da fase de testes e verificada novamente antes de ser atestada e assinada.
- **Cadeia de fornecimento**: as imagens base e a imagem PostgreSQL de `compose.release.postgres.yaml` são fixadas por digest;
  `scripts/ci/check-vulnerable-packages.sh` faz falhar a CI perante avisos de segurança NuGet de gravidade elevada ou crítica; PDFsharp-MigraDoc permanece na linha MIT 6.2.x
  (6.5 e posteriores são AGPL), e o Dependabot ignora as versões mais recentes.

| Workflow | Acionador | Finalidade |
|---|---|---|
| `ci.yml` | push para `main` / `feature/**`, pull requests, manual, `workflow_call` | Compilação e todos os conjuntos de testes em quatro plataformas, imagem Docker e Compose, política de workflows, pacotes vulneráveis, autoteste dos scripts de lançamento, empacotamento do SDK, pacotes da ferramenta CLI (empacotar, verificar, instalar a partir dos pacotes e executar; na tarefa *Dependencies, release scripts, plugin SDK package*). Também funciona como verificação de CI obrigatória da fase de testes. |
| `codeql.yml` | push e pull requests para `main`, semanalmente | CodeQL C#; os resultados só são enviados para a análise de código quando `CODE_SCANNING_ENABLED` é `true`; caso contrário, são guardados como o artefacto `codeql-csharp-sarif`. |
| `release.yml` | *Run workflow*, push de uma tag de pré-lançamento | O pipeline de publicação. |
| `cla.yml` | pull requests, comentários | A [verificação do CCA](#the-cca-check). |
| `rerun-capacity.yml` | a cada 15 minutos (em `main`), manual | Volta a executar os jobs de CI e de lançamento que o GitHub cancelou porque nenhum runner alojado os assumiu (*The job was not acquired by Runner…*): apenas execuções de push, de tag e manuais deste repositório, apenas quando cada job falhado é um desses cancelamentos, no máximo três vezes por execução; tem apenas `actions: write` e nenhum segredo. |
| Dependabot | semanalmente | NuGet, GitHub Actions, digests de Dockerfile e Compose (apenas pull requests). |

Não existe nenhum workflow de compilação noturna ou com outro agendamento, nem está previsto.

## Configuração única do repositório {#one-time-setup}

Para o proprietário do repositório, na interface web do GitHub (*Settings* exige a função de administrador). Até ao passo 7, todas as execuções do pipeline de publicação permanecem
simulações.

1. **Conjunto de regras de branches** `all-branches-pull-requests-only` (*Settings → Rules → Rulesets → New branch ruleset*), *Active*, lista de exceções vazia, destinos *Include all branches*
   e *Exclude by pattern* `dependabot/**`, `docs-screenshots` (as imagens do gerador de capturas de ecrã, substituídas em
   cada regeneração) e `maintainer/**` (as branches de trabalho dos responsáveis pela manutenção; continuam a chegar a `main` apenas
   através de um pull request com todas as verificações obrigatórias).
   Regras: *Restrict deletions*; *Require a pull request before merging* com *Required approvals* **0 enquanto existir um único responsável pela manutenção** (o GitHub nunca permite que os autores aprovem o seu próprio pull
   request), **1** assim que existir um segundo (nessa altura, também *Dismiss stale approvals*, *Require approval of the most recent reviewable push*, *Require
   conversation resolution*); *Require status checks to pass* com *Require branches to be up to date* e as verificações
   `Build & test (ubuntu-latest)`, `Build & test (windows-latest)`, `Build & test (ubuntu-24.04-arm)`,
   `Integration tests (windows-latest, part 2 of 3)`, `Integration tests (windows-latest, part 3 of 3)`,
   `Dependencies, release scripts, plugin SDK package`, `Docker image + Compose (SQLite and PostgreSQL)`, `Aspire AppHost (PostgreSQL
   profile)` e `cca` (a [verificação do CCA](#the-cca-check)), cada uma do GitHub Actions; *Block force pushes*. Não exija
   `Build & test (macos-latest)` (o macOS só é executado para pushes para `main`, para o controlo de publicação e para execuções manuais,
   nunca para um pull request, pelo que uma verificação macOS obrigatória bloquearia todos os pull requests) nem `CodeQL (C#)` (só é
   executado para pull requests destinados a `main`).
   Uma lista de exceções vazia significa que as regras se aplicam a todos, incluindo o proprietário. Se o único responsável pela manutenção ficar bloqueado, adicione o proprietário *for pull requests
   only*, nunca *Always*.
2. **Conjunto de regras de tags** `release-tags` para `v*`: *Restrict updates*, *Restrict deletions*, *Block force pushes*; deixe *Restrict creations*
   desmarcado (o pipeline cria tags com `GITHUB_TOKEN`). Exceção: o proprietário, *Always*, apenas para eliminar uma tag criada por engano que nunca tenha sido
   publicada.
3. **Definições de Actions**: *Workflow permissions* **Read repository contents and packages permissions**; *Allow GitHub Actions to create and approve pull requests* desmarcado; a aprovação mais rigorosa para workflows de pull requests de forks de colaboradores externos; apenas runners alojados pelo GitHub.
   Um runner autoalojado mantém o estado entre tarefas, pelo que um único pull request malicioso poderia deixar algo para uma tarefa de lançamento
   posterior; os runners alojados pelo GitHub são descartados após cada tarefa.
   O GitHub bloqueia `pull_request_target` em repositórios públicos, a menos que uma política de eventos do Actions o permita: adicione a
   política de repositório *Allow pull_request_target for the CCA check only* (REST: `POST /repos/{owner}/{repo}/actions/policies`) com
   o caminho do workflow `.github/workflows/cla.yml` e os eventos permitidos `issue_comment` e `pull_request_target`. Nenhum outro
   workflow pode usar `pull_request_target` (`scripts/ci/check-workflows.py`), e sem a política a verificação do CCA nunca arranca.
4. **Segurança do código**: alertas e atualizações de segurança do Dependabot, deteção de segredos com proteção de push, análise de código; depois, a variável
   do repositório `CODE_SCANNING_ENABLED` = `true`.
5. **Ambientes** `test` (sem revisores), `prerelease` e `release` (revisores obrigatórios: o proprietário e, mais tarde, os responsáveis pela manutenção; *Prevent
   self-review* desativado enquanto existir um único responsável pela manutenção; os administradores **não** podem contornar as regras), cada um limitado às branches `main` e
   `release/*` e à tag `v*`. Crie-os **antes** do passo 7: o GitHub cria silenciosamente um ambiente desprotegido quando um workflow faz referência a
   um ambiente que não existe.
6. **Simulação**: *Run workflow*, `prerelease`, a próxima versão beta, *Dry run* selecionado; a fase de testes tem de ficar verde.
7. **Ativar a publicação**: a variável do repositório `RELEASE_PUBLISHING_ENABLED` = `true`.
8. **Primeira beta** ([Publicar uma beta](#publishing-a-beta)): `v0.9.0-beta.1`.
9. **GHCR** após a primeira beta: torne público o pacote `ghcr.io/<owner>/contextindex`, associe-o ao repositório e atribua ao
   repositório a permissão *Write* em *Manage Actions access*.
10. Opcional: **Versões imutáveis** (*Settings → General → Releases*, onde disponível).
11. **Verificação do CCA**: o segredo `PERSONAL_ACCESS_TOKEN` para `cla.yml` ([acima](#the-cca-check)).

## Comunicar vulnerabilidades {#reporting-vulnerabilities}

Comunique vulnerabilidades em privado aos responsáveis pela manutenção (consulte a política de segurança do repositório) em vez de abrir uma issue pública.

## Páginas relacionadas {#related-pages}

- [Testes](./testing.md)
- [Migrações da base de dados](./database-migrations.md)
- [Atualização](../installation/upgrading.md)
- [Atualizações](../administration/updates.mdx)
