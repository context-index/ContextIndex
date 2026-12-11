---
title: Declaração de acessibilidade
description: Até que ponto a interface web do ContextIndex é acessível. A norma (WCAG 2.2 nível AA, que inclui o nível AA das WCAG 2.1 exigido pela eCH-0059), a conformidade alcançada, as lacunas conhecidas e as correções previstas, como a auditoria foi feita e como comunicar uma barreira.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

O ContextIndex deve funcionar para todas as pessoas que o administram ou utilizam, também só com o teclado, com um leitor de ecrã, com
uma lupa ou numa língua que se escreve da direita para a esquerda. Esta declaração diz até onde a interface web chega hoje, sem
embelezar nada.

## Norma e âmbito {#scope}

O objetivo é o **nível AA das WCAG 2.2**. Inclui todos os critérios do nível AA das WCAG 2.1, o nível a que remetem a norma suíça de
acessibilidade **eCH-0059** (versão 3) e a norma europeia EN 301 549, e acrescenta seis critérios nos níveis A e AA.

A declaração abrange a interface web do ContextIndex tal como é descrita nesta versão da documentação: as páginas da aplicação (área
de trabalho, monitorização, IA, programadores e administração) com os respetivos separadores, caixas de diálogo e painéis laterais,
as páginas de início de sessão e a configuração inicial, no tema claro do ContextIndex e no tema escuro do plugin
[Dark Mode](../plugins/dark-mode.mdx). A interface foi testada em inglês e em árabe (da direita para a esquerda); os outros sete
idiomas usam as mesmas páginas e a mesma disposição e não foram testados um a um. Não estão incluídos:

- as páginas e definições que os [plugins](../administration/plugins) acrescentam à interface (só foi verificada a moldura à volta,
  com um plugin de exemplo);
- a referência interativa da API em `/api/docs`, um componente de terceiros;
- este site de documentação, a linha de comandos e as interfaces MCP e HTTP.

## Estado de conformidade {#conformance-status}

**O ContextIndex está parcialmente em conformidade com o nível AA das WCAG 2.2.** *Parcialmente em conformidade* significa que algumas
partes da interface ainda não cumprem totalmente. As que conhecemos estão em [Lacunas conhecidas](#known-gaps). Nem todos os critérios
foram testados (ver [Como foi testado](#how-it-was-tested)), pelo que não afirmamos que tudo o resto está em conformidade.

O que a auditoria verificou e encontrou a funcionar:

- **Teclado:** os percursos principais funcionam só com o teclado: a navegação na barra lateral, o menu das janelas estreitas, guardar
  e descartar definições, caixas de diálogo e painéis laterais, a pesquisa global, o menu do utilizador e a loja de plugins. O primeiro
  <kbd>Tab</kbd> a partir do topo de uma página chega a <span class="ci-ui" data-key="SkipToContent">Saltar para o conteúdo</span>. Depois de mudar de página, o foco passa para o título da nova página ou
  fica na entrada de menu usada. <kbd>Esc</kbd> fecha caixas de diálogo, painéis laterais, menus e a pesquisa global, e o foco volta ao
  controlo que os abriu. Enquanto o menu de uma janela estreita está aberto, não é possível chegar à página que está por trás. Depois
  de guardar ou descartar definições, o foco volta ao sítio onde estavas. As teclas estão descritas em
  [Teclado](../user-guide/interface#keyboard).
- **Estrutura:** cada página tem um título principal, pontos de referência para a navegação, a barra superior e o conteúdo principal, e
  o idioma e o sentido de escrita do idioma escolhido (`lang`, e `dir="rtl"` em árabe).
- **Nomes e estados:** os botões só com ícone têm um nome acessível, os campos de formulário têm etiquetas, e as ajudas e mensagens de
  erro estão ligadas aos respetivos campos. Avisos, progresso e resultados de pesquisa são anunciados por regiões dinâmicas.
- **Cor:** o texto atinge o contraste exigido em ambos os temas, e os contornos dos controlos e os indicadores de foco atingem pelo
  menos 3:1 sobre todas as superfícies em ambos os temas. Um estado nunca é indicado só pela cor, e as ligações dentro do texto estão
  sublinhadas.
- **Zoom e ecrãs pequenos:** as páginas reorganizam-se a 640 e 320 píxeis CSS (uma janela de 1280 píxeis com zoom de 200 % e 400 %)
  sem deslocamento horizontal; tabelas largas e código deslocam-se dentro da própria caixa.
- **Movimento:** as animações seguem a definição *reduzir movimento* do sistema operativo; com ela, nada continua a mexer-se
  ([Animações e movimento reduzido](../user-guide/interface#reduced-motion)).
- **Da direita para a esquerda:** em árabe a disposição é espelhada (barra lateral à direita, setas invertidas), enquanto o código, os
  caminhos e os números continuam da esquerda para a direita.
- **Os critérios que as WCAG 2.2 acrescentaram:**
  - *2.4.11 Foco não obscurecido:* a barra superior fixa e a barra para guardar fixa nunca tapam o controlo que tem o foco; a página
    reserva espaço para ambas quando se desloca até ele.
  - *2.5.7 Movimentos de arrastamento:* nada exige arrastar. A área do grafo também pode ser movida sem arrastar: clique num nó e use
    os botões de zoom, que trazem o nó selecionado para o centro; <span class="ci-ui" data-key="FitToView">Ajustar à vista</span> mostra o grafo inteiro.
  - *2.5.8 Tamanho do alvo:* os botões e os campos têm pelo menos 32 píxeis de altura; as ligações mais pequenas e o (i) de uma
    explicação têm pelo menos 24 píxeis ou mantêm essa distância em relação aos vizinhos.
  - *3.2.6 Ajuda consistente:* a ajuda e a documentação estão sempre no mesmo sítio, na barra superior e no menu do utilizador.
  - *3.3.7 Introdução redundante:* a configuração inicial e os passos de um novo projeto mantêm o que introduziu quando volta atrás;
    só a nova palavra-passe é pedida duas vezes, para a confirmar.
  - *3.3.8 Autenticação acessível:* iniciar sessão não exige quebra-cabeças nem testes de memória. Os gestores de palavras-passe podem
    preencher o nome de utilizador, a palavra-passe e o código de utilização única, colar é permitido, e as chaves de acesso e as
    ligações de início de sessão por e-mail não precisam de nenhuma palavra-passe.

## Lacunas conhecidas {#known-gaps}

| Barreira | Critério WCAG | Correção prevista |
|---|---|---|
| Nenhuma pessoa percorreu ainda a interface com leitores de ecrã (NVDA, JAWS, VoiceOver, TalkBack) ou outras tecnologias de apoio, e pessoas com deficiência não a testaram. As verificações automáticas e a revisão do código-fonte não encontram todas as barreiras. | Todos | Um teste com leitores de ecrã e com utilizadores antes da primeira versão pública. |
| Não testados de forma sistemática: o espaçamento do texto, o conteúdo que aparece ao passar o ponteiro ou ao receber o foco, os limites de tempo, a redação das alternativas textuais, dos títulos e das sugestões de erro, a ampliação só do texto e a utilização por teclado fora dos percursos principais (por exemplo no grafo interativo). | Entre outros 1.4.12, 1.4.13, 2.2.1, 2.1.1 | Incluído no teste com leitores de ecrã e com utilizadores. |

A parte «Index» do logótipo ContextIndex na barra lateral usa a cor da marca, abaixo de 4,5:1 no tema claro. Não é uma lacuna: as
WCAG isentam o texto que faz parte de um logótipo, e a ligação à volta dele tem o seu próprio nome acessível.

## Como foi testado {#how-it-was-tested}

A auditoria foi feita pela primeira vez a 28 de novembro de 2026, alargada e repetida a 3 de dezembro de 2026, e alargada aos critérios
das WCAG 2.2 a **11 de dezembro de 2026** na versão de desenvolvimento do ContextIndex. Consiste inteiramente em testes automáticos num navegador real e numa revisão do código-fonte; não
inclui nenhum teste manual feito por uma pessoa.

- **Regras:** [axe-core](https://github.com/dequelabs/axe-core) 4.13 com as regras dos níveis A e AA das WCAG 2.0, 2.1 e 2.2, executado
  no Chromium através do Playwright em 78 endereços de página (69 com sessão de administrador, 9 sem sessão) e em cada separador
  adicional das páginas com separadores, a configuração inicial, o segundo passo de início de sessão com uma aplicação de
  autenticação, a página de consentimento para aplicações, uma conversa com resposta, a loja de plugins com plugins e o seu painel de
  detalhe, duas caixas de diálogo, o painel de notificações, a pesquisa global e o menu do utilizador. Sempre em inglês e em árabe
  (alguns passos intermédios só em inglês), no tema claro e no tema escuro. O tema escuro foi testado com um substituto que tem os
  valores de cor do plugin Dark Mode.
- **Verificações no navegador** do que o axe não consegue decidir: idioma e direção das páginas, a ligação para saltar para o conteúdo
  e os pontos de referência, um foco visível nos primeiros 40 controlos que o teclado alcança em três páginas, sem armadilhas de
  teclado, <kbd>Esc</kbd> e o regresso do foco em caixas de diálogo e janelas de contexto, os percursos por teclado referidos acima,
  nenhum deslocamento horizontal a 640 e 320 píxeis CSS em cada página e separador, e nenhum movimento contínuo com movimento reduzido.
- **Revisão do código-fonte** dos componentes partilhados (diálogos, menus, campos, avisos, barras de progresso, gráficos, tabelas) e
  da folha de estilos da direita para a esquerda, e cálculo do contraste dos tokens de cor. Os critérios das WCAG 2.2 que o axe não
  consegue decidir (foco não obscurecido, arrastamento, ajuda consistente, introdução redundante, autenticação acessível) foram
  verificados no código-fonte: as barras fixas, cada interação de arrastamento, as ligações de ajuda da moldura da aplicação, os passos
  dos formulários com vários passos e as páginas de início de sessão.

Os resultados estão no documento de auditoria do repositório (`docs/ACCESSIBILITY-AUDIT.md`).

## Verificar a acessibilidade por si próprio {#check-yourself}

As **WCAG** (Web Content Accessibility Guidelines do W3C) são a norma internacional que torna o software web utilizável por pessoas com
baixa visão, por quem usa apenas o teclado, por pessoas daltónicas e por utilizadores de leitores de ecrã. A norma suíça eCH-0059 baseia-se
nelas. A maior parte das barreiras encontra-se sem ferramentas especiais:

1. **Só o teclado:** ponha o rato de lado. <kbd>Tab</kbd> e <kbd>Shift</kbd>+<kbd>Tab</kbd> passam de um controlo para o outro,
   <kbd>Enter</kbd> abre ou ativa, <kbd>Esc</kbd> fecha caixas de diálogo e menus. Uma moldura de foco visível tem de mostrar sempre onde
   está, e nunca pode ficar preso.
2. **Leitor de ecrã:** no Windows, inicie o Narrador com <kbd>Ctrl</kbd>+<kbd>Win</kbd>+<kbd>Enter</kbd>; no macOS, o VoiceOver com
   <kbd>Cmd</kbd>+<kbd>F5</kbd>; no Linux, o Orca. Cada botão, campo e mensagem deve ser lido com um nome que faça sentido.
3. **Zoom e janelas estreitas:** amplie para 200 % (<kbd>Ctrl</kbd> ou <kbd>Cmd</kbd> e <kbd>+</kbd>) ou torne a janela muito estreita
   (320 píxeis). Nada pode desaparecer, ficar cortado ou sobrepor-se.
4. **Análise automática:** instale a extensão gratuita para o navegador *axe DevTools*, abra o seu separador nas ferramentas de
   programador do navegador e escolha *Scan all of my page*. Encontra nomes em falta, contraste insuficiente e ARIA inválido.

**Para programadores:** a auditoria automática corre com os testes de ponta a ponta:

```bash
dotnet test --project tests/ContextIndex.E2ETests -c Release --filter-class "ContextIndex.E2ETests.Tests.Accessibility*"
```

Uma nova violação grave ou crítica do axe-core faz falhar os testes, tal como uma página que se desloca na horizontal com zoom de
200 % ou 400 % ou que continua a mexer-se com movimento reduzido. As violações conhecidas do axe, analisadas e aceites por agora,
estão em `tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json`, cada uma com a regra, a página, o elemento, o motivo e a
correção prevista; a alteração que corrige uma remove a respetiva entrada, pelo que a lista só pode encurtar.

Se encontrar uma barreira, comunique-a como descrito em [Comentários e contacto](#feedback).

## Comentários e contacto {#feedback}

Se alguma coisa no ContextIndex lhe for difícil ou impossível de usar, diga-nos. Abra uma issue no
[repositório do ContextIndex](https://github.com/context-index/ContextIndex/issues) e acrescente a etiqueta `accessibility`. Descreva a
página, o que tentou fazer, o que aconteceu, e o seu navegador e a sua tecnologia de apoio (por exemplo, *Firefox com NVDA*). Uma
barreira que impede uma tarefa é corrigida como qualquer outro erro que impede uma tarefa.

## Páginas relacionadas {#related}

- [A interface](../user-guide/interface): as partes comuns a todas as páginas, o teclado e o esquema no telemóvel
- [Localização](../developer-guide/localization): as nove línguas e o esquema da direita para a esquerda
- [Sistema de design](../developer-guide/design-system): os tokens de cor e os componentes
