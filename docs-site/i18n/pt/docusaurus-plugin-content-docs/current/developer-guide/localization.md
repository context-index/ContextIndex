---
title: "Localização"
description: "Os nove idiomas da interface: ficheiros de recursos, como é escolhido o idioma, árabe da direita para a esquerda, formatos, tipos de letra, adição de textos e idiomas e os testes que os verificam."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

A interface web está disponível em nove idiomas. Esta página explica onde se encontram os textos, como é atribuído um idioma a um pedido, o que
a disposição da direita para a esquerda implica para a marcação e os estilos e como adicionar um texto ou um idioma completo sem fazer falhar os testes.

A HTTP API, as ferramentas MCP e os registos mantêm-se em **inglês** deliberadamente: as suas mensagens são estáveis e pesquisáveis. A interface apresenta
as mesmas mensagens dos serviços traduzidas (consulta [Mensagens dos serviços](#service-messages)).

## Os nove idiomas {#the-nine-languages}

A lista é `UiLanguages.All` em `src/ContextIndex.Web/UiLanguages.cs`, pela ordem do seletor de idioma. O middleware de
localização dos pedidos, o endpoint `/culture/set` e o seletor leem todos esta lista.

| Código | Idioma (nome nativo) | Bandeira no seletor | Direção | Notas |
|---|---|---|---|---|
| `en` | English | Estados Unidos (`us.svg`) | da esquerda para a direita | Predefinição e alternativa de recurso (os recursos neutros) |
| `de` | Deutsch | Suíça (`ch.svg`) | da esquerda para a direita | Tratamento informal «du», ortografia do alemão-padrão suíço |
| `ar` | العربية | Síria (`sy.svg`, a bandeira atual adotada em 2025) | **da direita para a esquerda** | Árabe-padrão moderno |
| `tr` | Türkçe | Turquia (`tr.svg`) | da esquerda para a direita | |
| `fr` | Français | França (`fr.svg`) | da esquerda para a direita | |
| `es` | Español | Espanha (`es.svg`) | da esquerda para a direita | Espanha |
| `it` | Italiano | Itália (`it.svg`) | da esquerda para a direita | |
| `pt` | Português | Portugal (`pt.svg`) | da esquerda para a direita | Português europeu |
| `el` | Ελληνικά | Grécia (`gr.svg`) | da esquerda para a direita | |

:::note[Traduções assistidas por máquina]

O inglês e o alemão são mantidos pelo projeto. Os restantes idiomas foram traduzidos com assistência de IA e são verificados
automaticamente (conjunto completo de chaves, marcadores de posição, ausência de valores vazios) e através da revisão da interface, mas ainda não por falantes nativos.
São bem-vindas correções de falantes nativos: altera `SharedResource.<code>.resx` num pull request (consulta
[Contribuir](./contributing.md)).

:::

## Onde se encontram os textos {#where-the-texts-live}

Todos os ficheiros de recursos estão em `src/ContextIndex.Web/Resources/`. O inglês é o ficheiro de recursos neutro (sem sufixo de idioma); cada um dos restantes
idiomas tem um ficheiro por conjunto de recursos.

| Conjunto de recursos | Ficheiros | Lido através de | Contém |
|---|---|---|---|
| `SharedResource` | `SharedResource.resx` e `SharedResource.<code>.resx` (oito ficheiros) | `IStringLocalizer<SharedResource>` (o `L[...]` dos componentes) | Todos os textos da interface e as traduções `Svc_<Code>` das mensagens dos serviços |
| `ApiDocs` | `ApiDocs.resx` e `ApiDocs.<code>.resx` (oito ficheiros) | `ApiDocsLocalizer` | O texto legível por humanos do documento OpenAPI para a referência da API em `/api/docs` |
| `ScalarUi` | `ScalarUi.resx`, `ScalarUi.it.resx`, `ScalarUi.tr.resx`, `ScalarUi.el.resx` | `ApiReferenceLocalization` | Os textos da interface da referência da API (Scalar) para os idiomas que o Scalar não inclui |

Quando falta uma chave num idioma, é utilizado o texto em inglês, em todas as culturas do idioma (`pt-PT` e `pt-BR` usam `pt`,
`de-CH` usa `de`).
Cada alteração acrescenta os seus textos nos nove idiomas na mesma alteração. Uma chave que só existe em inglês é uma **tradução pendente**: por
predefinição, os testes indicam as chaves pendentes (o seu número e as primeiras) em vez de falharem. A CI executa-os com
`CONTEXTINDEX_STRICT_TRANSLATIONS=1`, em que uma tradução pendente falha, pelo que nenhuma chega a `main` nem a uma versão publicada (consulta [Testes](#tests)).

### Nomes das chaves {#key-names}

As chaves usam PascalCase e começam geralmente com o prefixo da respetiva área, para que os textos relacionados fiquem agrupados na ordenação. Os prefixos mais comuns:
`Ai` (modelos de IA locais), `Chat`, `Ntf` (notificações), `Plugin`, `Mon` (monitorização), `Gx` (explorador de grafos), `Model`, `Project`,
`Upd` (atualizações), `Diag` (diagnóstico), `Db`, `Database` e `Storage`, `Rn` (notas de versão), `Gs` (pesquisa global), `Nav`
(navegação), `Setup` e `Svc_` para as mensagens dos serviços. Escolhe o prefixo da página ou do componente a que o texto pertence.

### Contagens e plurais {#counts-and-plurals}

Um texto com uma contagem usa um argumento de plural ao estilo ICU, para apresentar «1 projeto» e «2 projetos», e o árabe ter as suas seis formas:

```xml
<value>{0, plural, one {# project} other {# projects}}</value>                         <!-- en -->
<value>{0, plural, zero {# مشروع} one {مشروع واحد} two {مشروعان} few {# مشاريع} many {# مشروعًا} other {# مشروع}}</value>  <!-- ar -->
```

- `IStringLocalizer<SharedResource>` é `PluralStringLocalizer` (`AddUiLocalization()`): `L["ProjectCount", n]` escolhe a forma segundo
  as regras de plural do idioma da interface (`Localization/PluralFormat.cs`, CLDR). O inglês, o alemão, o turco, o espanhol, o italiano, o português
  europeu e o grego têm `one` (exatamente 1) e `other`; o francês tem `one` (0 e 1) e `other`; o árabe tem `zero`, `one`, `two`,
  `few` (3–10), `many` (11–99) e `other`. Uma forma exata `=0 {…}` tem prioridade sobre as categorias.
- `#` é a contagem tal como foi passada (formatada como `{0}`); uma forma pode conter outros marcadores de posição (`{1}`). Usa um argumento por
  substantivo contado: `{0, plural, …} · {1, plural, …}`. O argumento pode ser um número ou um número já formatado («1,234»).
- Cada idioma fornece exatamente as suas categorias e cada forma apresenta `#` (o árabe pode escrever zero, um e dois por extenso: «مشروع واحد»,
  «مشروعان»). Faz a concordância dos verbos e dos adjetivos dentro da forma («1 ficheiro falhou» / «2 ficheiros falharam»). Nunca escrevas «(s)».
- As notificações usam as mesmas regras no idioma do destinatário (`ResxNotificationTextLocalizer`). As mensagens dos serviços (`Svc_*`) mantêm
  exatamente o texto em inglês do servidor, porque é usado na correspondência para encontrar a tradução. Os textos que outro módulo formata por si próprio
  (o relatório de diagnóstico, `DiagRpt*`) mantêm-se como cadeias de formatação simples.

### Mensagens dos serviços {#service-messages}

Os erros de validação e de domínio dos serviços são modelos de texto em inglês em `ContextIndex.Core.Text.ServiceMessages`, por exemplo
`A project with id '{0}' already exists.` A HTTP API devolve-os em inglês. A interface traduz-os com
`ServiceMessageLocalizer`: a mensagem é comparada com os modelos em inglês e o recurso `Svc_<Code>` (neste caso,
`Svc_ProjectIdExists`) é formatado com os argumentos capturados. Uma mensagem sem modelo ou sem recurso é apresentada
sem alterações. Por isso, um novo modelo em `ServiceMessages` precisa de `Svc_<Code>` nos nove ficheiros `SharedResource`.

## Como é atribuído um idioma a um pedido {#how-a-request-gets-its-language}

`ContextIndexWebHost` chama `UseRequestLocalization` com o inglês como cultura predefinida e os nove idiomas como culturas
suportadas, e com um único fornecedor de cultura do pedido: o cookie de cultura `.AspNetCore.Culture` definido pelo seletor de idioma. Sem
o cookie, a interface está em inglês. Nem o cabeçalho `Accept-Language` do navegador nem `?culture=` / `?ui-culture=` na cadeia de
consulta alteram o idioma, pelo que um navegador configurado para alemão apresenta inglês até o utilizador escolher um idioma. O pacote de diagnóstico
também segue o cookie; não tem parâmetros de cultura.

Uma cultura que não seja uma das nove (por exemplo, `ja`) recorre ao inglês; uma cultura regional usa o respetivo idioma (`de-CH` usa
`de`, `ar-SY` usa `ar`).

### O seletor de idioma {#the-language-picker}

O seletor (`Components/UI/LanguageSwitch.razor`) encontra-se na barra superior e nas páginas de início de sessão, configuração e consentimento. Cada idioma é uma
ligação para `/culture/set?culture=<code>&returnUrl=…` (`Security/AccountEndpoints.cs`), que:

- guarda o cookie de cultura `.AspNetCore.Culture` durante **um ano** (HttpOnly, `SameSite=Lax`, marcado como essencial);
- para um utilizador com sessão iniciada, guarda também o idioma como **idioma das notificações** do utilizador: as notificações por correio eletrónico, Telegram e webhook
  são escritas no último idioma que o utilizador escolheu;
- regressa a `returnUrl` (apenas endereços locais). Um código desconhecido não altera nada.

O seletor é um elemento expansível `<details>`: o botão apresenta a bandeira atual e o código curto (`EN`, `AR` …) e tem o nome
«Idioma: English» (`LanguagePickerLabel`) para os leitores de ecrã; a lista apresenta a bandeira e o nome nativo de cada idioma. Funciona
sem scripts; `wwwroot/js/ci.js` acrescenta suporte para as teclas de seta, Home/End, Escape e o fecho ao clicar fora. As bandeiras são decorativas
(`alt=""`), SVG alojados localmente provenientes de [flag-icons](https://github.com/lipis/flag-icons) (MIT, `wwwroot/lib/flag-icons`, indicados em
`THIRD-PARTY-NOTICES.md`), porque o Windows não apresenta emojis de bandeiras.

### As atualizações em tempo real mantêm a cultura do utilizador {#live-updates-keep-the-users-culture}

A cultura acompanha o contexto de execução. Caso contrário, um evento emitido por uma thread em segundo plano (o progresso do indexador, a recolha de amostras do sistema, uma
transferência, um temporizador, uma alteração de outro utilizador) faria com que uma página fosse apresentada com a cultura dessa thread: o idioma e o formato de hora
do servidor em vez dos do utilizador. `CircuitCulture` captura as culturas do circuito quando um componente é criado, e
`CultureAwareComponentBase` e `CultureAwareLayoutComponentBase` (em `Components/UI`) aplicam-nas em cada `InvokeAsync`. As páginas obtêm
este comportamento através de `AppComponentBase`. Deriva os novos componentes que apresentam eventos em segundo plano de uma destas bases
(`CircuitCultureTests`).

## Formatos {#formats}

As datas e os números usam a cultura de formatação do idioma da interface (`UiLanguages.FormattingCulture`). O árabe é a exceção para
dados técnicos: algarismos latinos (0-9), `.` como separador decimal e `,` como separador de grupos, o calendário gregoriano, datas numéricas
`dd/MM/yyyy` (`20/11/2026`) e horas no formato de 24 horas (`HH:mm`, `HH:mm:ss`) sem caracteres de controlo bidirecional. A interface
apresenta sobretudo tamanhos, latências, versões, números de linha e carimbos de data/hora que os utilizadores comparam com registos, código e outras ferramentas.

## Da direita para a esquerda (árabe) {#right-to-left-arabic}

`Components/App.razor` apresenta `<html lang="@UiLanguages.Current.Code" dir="@UiLanguages.Current.Direction">`, pelo que as páginas em árabe têm
`dir="rtl"`. A disposição espelha-se automaticamente desde que os estilos sigam estas regras:

- **Apenas propriedades lógicas.** `margin-inline-start/end`, `padding-inline`, `inset-inline-start/end`, `border-inline-start/end`,
  `text-align: start/end`, `float: inline-end`, nunca `left`/`right` para a disposição. A grelha da estrutura coloca então a barra lateral à direita,
  e os painéis deslizantes, menus, notificações transitórias e listas pendentes abrem do lado espelhado. Os valores físicos são mantidos apenas onde a geometria não deve
  ser espelhada (números de linha do código, a área do grafo, áreas de traçado dos gráficos, uma sugestão centrada).
- **Os ícones direcionais são espelhados.** `Icon` acrescenta `ci-icon-flip` às setas, divisas, ícones de recolher/expandir, enviar e terminar sessão
  (`Icons.IsDirectional`), e `css/rtl.css` espelha-os. Usa `ci-flip-rtl` para setas de texto que apontam «para a frente». O separador do
  percurso de navegação também é espelhado.
- **Ilhas da esquerda para a direita.** O código (`code`, `pre`, `kbd`, `samp`, blocos de código e o visualizador de código-fonte), os valores monoespaçados (`ci-mono`:
  caminhos, identificadores, chaves, versões), os números em tabelas (`ci-num`), o indicador de recursos, a área de desenho do grafo e as áreas de traçado dos gráficos mantêm-se
  da esquerda para a direita (`direction: ltr; unicode-bidi: isolate`). Acrescenta `ci-ltr` a outros elementos que não devam ser reordenados. Os excertos
  de pesquisa e as linhas dos documentos usam `unicode-bidi: plaintext`, para que cada linha assuma a direção do seu próprio texto.
- **Sem espaçamento entre letras** no texto árabe: separaria as letras ligadas. `css/rtl.css` define `letter-spacing: 0` para
  tudo exceto código e `ci-mono`, e linhas ligeiramente mais altas. O logótipo tipográfico «ContextIndex» mantém-se em caracteres latinos e conserva o seu espaçamento.
- **Os gráficos e os grafos** mantêm os eixos e a disposição da esquerda para a direita; as legendas, barras de ferramentas e etiquetas seguem a página.

`css/rtl.css` contém apenas o que as propriedades lógicas não conseguem expressar. É carregado após os estilos com âmbito limitado aos componentes.

## Tipos de letra {#fonts}

Os tipos de letra estão alojados localmente em `src/ContextIndex.Web/wwwroot/fonts` (SIL Open Font License 1.1, ficheiros de licença `OFL-*.txt`); a
interface não carrega nada de um serviço de tipos de letra. `css/fonts.css` declara-os com um `unicode-range`, pelo que o navegador transfere um subconjunto
apenas quando uma página contém os respetivos caracteres.

| Tipo de letra | Subconjuntos | Utilização |
|---|---|---|
| Inter | Latim, latim alargado (turco), grego | Texto da interface (`--ci-font-ui`) |
| JetBrains Mono | Latim, latim alargado, grego | Código e valores monoespaçados (`--ci-font-mono`); a lista de tipos de letra inclui Noto Sans Arabic imediatamente a seguir, para que o texto árabe dentro de um elemento monoespaçado mantenha as letras ligadas, enquanto as letras latinas e os algarismos se mantêm monoespaçados |
| Noto Sans Arabic | Árabe | Texto árabe |
| Space Grotesk | Latim, latim alargado | O logótipo tipográfico e o texto de destaque (`--ci-font-display`) |

Os outros sistemas de escrita recorrem aos tipos de letra do sistema. O texto que não é código nem um identificador (contagens, etiquetas) usa o tipo de letra da interface; usa
`font-variant-numeric: tabular-nums` onde os algarismos têm de ficar alinhados.

## Regras de tradução {#translation-rules}

- Mantém exatamente os marcadores de posição `{0}`, `{1}` … (reordena-os para obter uma ordem natural das palavras), os nomes de produtos e protocolos, os identificadores de código,
  as chaves de configuração, os nomes de ficheiros, os URL, os `<tokens>` e as teclas (`Ctrl+K`, `Enter`).
- **Alemão**: o tratamento informal («du», «dein», «dir»; imperativos como «Wähle», «Speichere»; «du» em minúsculas) e a ortografia
  suíça: nunca «ß» («Grösse», «schliessen»). As formas «Sie», «Ihr» e «Ihnen» com maiúscula não são permitidas em lado nenhum: uma frase que comece
  com «Sie» no sentido de «eles/elas» deve antes nomear o sujeito («Diese Ordner werden …»), para não poder ser interpretada como tratamento formal.
- **Todos os idiomas tratam o utilizador de forma informal**, no painel, na referência da API e da CLI, na documentação, no site, na loja
  e nos e-mails: alemão «du», italiano «tu», francês «tu», espanhol «tú», português «tu», grego «εσύ», turco «sen»; o árabe continua a ser
  o árabe-padrão moderno na segunda pessoa do singular masculino. As formas aprovadas constam da entrada `you` do glossário:
  - **Italiano**: «tu» (imperativos como «Seleziona», «puoi», «tuo»); as etiquetas e instruções nas páginas de administração podem usar o
    infinitivo impessoal. Nunca «Lei», «Suo» nem o imperativo formal («Selezioni»).
  - **Espanhol**: «tú» (imperativos «Elige», «Introduce», «Haz clic», «Consulta»; «puedes», «tu proyecto»; na negativa «No cierres»;
    «¿Quieres…?», «Asegúrate», «Inténtalo»). Nunca «usted», «Elija», «Haga clic», «¿Desea…?», «Asegúrese». «Su» mantém-se quando significa
    «seu», «sua» ou «deles».
  - **Francês**: «tu» («Sélectionne», «tu peux», «ton projet»), nunca «vous», «votre» nem imperativos em «-ez».
  - **Português** (europeu): «tu» («Seleciona», «podes», «o teu projeto», «Tens a certeza?»), nunca «você», «o seu»
    referido ao leitor nem o imperativo da terceira pessoa («Selecione»).
  - **Grego**: «εσύ» («Επίλεξε», «μπορείς», «το έργο σου»), nunca «εσείς», «σας» nem «Επιλέξτε».
  - **Turco**: «sen» («Seç», «seçebilirsin», «projen»), nunca «siz», «-iniz» nem imperativos em «-in». Nunca acrescentes um
    sufixo de caso a um marcador de posição; reformula a frase.
  - **Árabe**: botões com nomes verbais (حذف، حفظ). `pt` usa vocabulário do português europeu.

  Todos os idiomas estão convertidos e usam um só registo em todos os textos, para que nenhuma página misture os dois. `FormOfAddressTests`
  falha perante um indicador formal em qualquer texto da interface, texto da referência da API e da CLI e página de documentação de cada idioma
  da lista `FormOfAddressTests.Converted` (de, it, es, fr, el, pt, tr; um idioma novo entra na lista com a sua conversão, e
  `CONTEXTINDEX_ADDRESS_LANGUAGES=<code>` verifica-o durante a conversão) e conta os indicadores que restam por idioma
  (`Formal_markers_left_per_language`, também escrito no ficheiro indicado por `CONTEXTINDEX_ADDRESS_REPORT`).
  Também lê os textos que estão fora desses ficheiros: o explorador da API (`ScalarUi`), o menu do tabuleiro (`tray-strings.json`) e os textos de política de grupo (`.adml`) do agente cliente, bem como os README com um parágrafo por idioma. As palavras que também são
  formas da terceira pessoa («puede», «su», «pode») não são indicadores: verifica-as lendo a frase.
- Os textos que o utilizador envia a um assistente de IA (prompts sugeridos no chat, o prompt gerado para o pgvector) podem dirigir-se ao assistente
  de forma informal.
- Pontuação do idioma: espanhol `¿…?`, grego `;` como ponto de interrogação, árabe `؟ ؛ ،`, francês com espaço inseparável antes de
  `: ; ? !` nos textos da interface, «…» onde o inglês o utiliza.
- Mantém a terminologia das traduções existentes (projeto, pasta de origem, execução de indexação, entidade, evidência, fragmento, embedding …).
  O **árabe** tem as suas próprias regras de estilo, abaixo.

### Estilo do árabe {#arabic-style}

A interface em árabe deve ler-se como se tivesse sido escrita em árabe, e não traduzida palavra a palavra a partir do inglês:

- **«Code»** é «الكود البرمجي» na primeira menção num texto e «الكود» a seguir; **«source code»** é «الكود المصدري».
  Nunca «شيفرة» em nenhuma forma (الشيفرة، الشيفرة البرمجية، الشيفرة المصدرية، شيفرته): `TranslationStyleTests` falha quando a encontra. As etiquetas
  muito curtas, onde o espaço é reduzido, podem usar apenas «الكود» ou «كود» (o chip de tipo «كود», o botão «نسخ الكود», `{0} كود`).
  «الكود» é masculino: os adjetivos, os verbos e os pronomes concordam com ele («الكود المصدري متاح»، «الكود البرمجي والتوثيق
  المفهرسَين»، «كوده المصدري»).
- **Sem possessivos literais.** Não traduzas «your» de forma mecânica: nada de «الخاص بك / الخاصة بك», «كودك», «شيفرتك»,
  «وكيلك». Omite o possessivo quando o contexto é claro («ربط وكلاء البرمجة»، «أضف أول مشروع»، «اسم المستخدم»); mantém um pronome
  sufixo apenas quando a posse importa (os teus projetos por oposição aos projetos de outros utilizadores: «مشاريعك»، «محادثاتك»، «كلمة مرورك»).
- **Frases verbais.** Nas mensagens, prefere um verbo a «تم + nome verbal»: «حُفظت الإعدادات»، «أُنشئ المشروع»، «أُبطل المفتاح»
  em vez de «تم حفظ / تم إنشاء / تم إبطال». Prefere um verbo ou uma oração relativa a «بواسطة» («يستخدمه» para «Used by»,
  «طلبه» para «Requested by»).
- **Conectores naturais.** Liga as afirmações relacionadas com «و» «ف» «لذا» «إذ» «لكن» em vez de as enfileirar com dois pontos e
  pontos e vírgulas; evita «كـ» para «as» («بوصفه»، «في صورة»), «بشكل + adjetivo» (usa o advérbio: «تطابقًا تامًا»، «على نحو سليم»)
  e «بدون» (usa «دون»).
- **As etiquetas são curtas.** Os botões e os itens de menu são nomes verbais («حذف»، «حفظ»، «تعيينه افتراضيًا»); os chips de estado são adjetivos
  que concordam com o que descrevem («ناجح»، «فاشل»، «ملغى»; uma tarefa ou uma base de dados: «مكتملة»، «فاشلة»). Não acrescentes palavras de que um
  botão não precisa.
- Apenas **árabe-padrão moderno**, sem formas coloquiais; a segunda pessoa do singular masculino quando se dirige ao utilizador.
- **Termos coerentes**: «الرسم البياني للمعرفة / للملفات» (e não «رسم المعرفة البياني»)، «الملف التعريفي» para todos os perfis, incluindo o do próprio
  utilizador (nunca «الملف الشخصي» nem «ملفك الشخصي»)، «دلو الرموز (token bucket)» na primeira menção do limite de pedidos e «دلو الرموز»
  a seguir، «حلقة المفاتيح» para o anel de chaves do Data Protection، «عن بُعد» para o acesso MCP e HTTP remoto («MCP عن بُعد»، «عن بُعد · HTTP»)، «تشغيل الفهرسة» / «تشغيلات الفهرسة» para as execuções de indexação، «متقاعدة» para uma
  base de dados retirada، «الوحدات النصية» para os tokens de LLM e de embeddings (as contagens são textos com plurais, «وحدة نصية/ث» para as taxas; «الرموز» mantém-se para os
  símbolos do código, «رمز الوصول» / «رمز الإعداد» para os tokens de segurança)، «البناء» para uma build e «الإصدار» para uma versão، «عوامل التصفية» para os filtros، «الإحصاءات»، «المعلمات» para os parâmetros.
- Mantém todas as formas do plural gramaticais (um e dois por extenso, o nome contado no caso de que a frase precisa) e reordena os
  marcadores de posição para obter uma ordem natural das palavras. Uma contagem numa mensagem de serviço (`Svc_…`) ou no relatório de diagnóstico (`DiagRpt…`) não pode ser um
  texto com plurais: formula-a de modo que qualquer número se leia corretamente («المهلة المحددة (بالثواني: {0})»، «إجابات قيد الكتابة عددها {0}»).

## Adicionar ou alterar um texto {#adding-or-changing-a-text}

1. Adiciona ou altera o texto em inglês em `SharedResource.resx`, com uma chave que tenha o prefixo da respetiva área.
2. Tradu-lo na mesma alteração para cada `SharedResource.<code>.resx` (lê primeiro `media translations context <key>` e respeita o glossário,
   `tools/media/README.md`). Os testes falham quando falta a chave num idioma (a CI executa-os com `CONTEXTINDEX_STRICT_TRANSLATIONS=1`) ou quando
   um idioma tem uma chave a mais, um valor vazio ou marcadores de posição diferentes. Um teste que verifica o texto em todos os idiomas ignora os
   idiomas em que uma chave mais antiga ainda está pendente:
   `PendingTranslations.SkipIfUiTextPending(code, "Key")` (`tests/Shared/PendingTranslations.cs`).
3. Usa o texto no componente através de `L["Key"]` ou `L["Key", argument]` (`@inject IStringLocalizer<SharedResource> L`). Nunca
   escrevas texto em inglês na marcação: `LocalizationTests` falha quando o encontra (os nomes de produtos e protocolos constam de uma pequena lista de permissões). `TranslationStyleTests`
   falha quando uma tradução mantém prosa em inglês, um idioma mistura formas de tratamento (`FormOfAddressTests`: um idioma convertido usa
   uma forma de tratamento formal), o espanhol, o grego ou o árabe não usam os seus próprios
   pontos de interrogação (no árabe, também a vírgula e o ponto e vírgula), ou o árabe usa «شيفرة» em vez de «الكود» (consulta
   [Estilo do árabe](#arabic-style)).
4. Executa as verificações dos recursos:

   ```bash
   dotnet test --project tests/ContextIndex.Web.Tests -c Release -- --filter-class "ContextIndex.Web.Tests.LanguageTests"
   ```

Um texto da **referência da API** (um resumo ou uma descrição de endpoint, uma descrição de parâmetro ou de esquema) mantém-se em inglês no código
(resumos de endpoints, `ApiParameterCatalog`, `ApiRequestExamples`, `OpenApiDocumentation`, `OpenApiSecurity`). A sua chave em
`ApiDocs.resx` é derivada do texto em inglês (as primeiras palavras mais um hash, `ApiDocsLocalizer.KeyOf`), pelo que alterar o texto em inglês
altera a chave; `ApiDocs.resx` lista todos os textos em inglês sob as respetivas chaves, e `ApiDocsLocalizationTests` identifica os textos que precisam de
tradução. Consulta [A referência da API](#the-api-reference).

## Adicionar um idioma {#adding-a-language}

1. Copia `SharedResource.resx` para `SharedResource.<code>.resx` (código de duas letras) e traduz todos os valores. Faz o mesmo para
   `ApiDocs.resx` e para `ScalarUi.resx` se o Scalar não incluir o idioma.
2. Adiciona o idioma a `UiLanguages.All` (código, nome nativo, ficheiro da bandeira, direção da direita para a esquerda) e copia o SVG da respetiva bandeira sem alterações de
   flag-icons para `wwwroot/lib/flag-icons/flags/4x3/` (regista o seu SHA-256 em `THIRD-PARTY-NOTICES.md`).
3. Se o sistema de escrita não estiver abrangido pelos tipos de letra alojados localmente (latim, grego, árabe), adiciona um subconjunto de um tipo de letra web com licença OFL a `wwwroot/fonts`, uma
   declaração `@font-face` com o respetivo `unicode-range` a `css/fonts.css` e a família às listas de tipos de letra em `css/tokens.css`; regista a
   licença.
4. Para um idioma da direita para a esquerda, verifica as [regras da direita para a esquerda](#right-to-left-arabic) e amplia `css/rtl.css` se necessário.
   As exceções de formatação (algarismos, calendário) devem ser colocadas em `UiLanguages.FormattingCulture`.
5. Atualiza as expectativas de `LanguageTests` (a lista de idiomas, os nomes nativos e as bandeiras) e executa os testes web e E2E.
6. O site de documentação tem a sua própria lista de idiomas (`LOCALES` em `docs-site/docusaurus.config.ts`); consulta
   [Traduzir páginas](./documentation.md#translating-pages).

## A referência da API {#the-api-reference}

A referência da API em `/api/docs` (Scalar) segue o idioma da interface do pedido (`ApiReferenceLocalization`):

- **O conteúdo**: a página carrega o documento OpenAPI como `/openapi/v1.json?lang=<code>`. `ApiDocsLocalizer` traduz o
  texto legível por humanos (introdução, nomes de apresentação das etiquetas, resumos e descrições das operações, descrições de parâmetros e esquemas,
  resumos de exemplos, descrições de respostas e de esquemas de segurança). As partes relevantes para processamento por máquina (caminhos, identificadores de operações, nomes de etiquetas, nomes
  de esquemas, valores de enumerações, nomes de parâmetros, exemplos JSON) nunca mudam; as etiquetas mantêm os seus nomes e recebem um `x-displayName`.
- **O documento simples mantém-se em inglês**: `/openapi/v1.json` sem `lang` (ou com `lang=en` ou um código não suportado) está em inglês, e
  nem o cookie de cultura nem `Accept-Language` o alteram, para que os geradores de código recebam um documento estável.
- **A própria interface do Scalar**: o Scalar inclui inglês, alemão, francês, espanhol, português e árabe (da direita para a esquerda). Para
  italiano, turco e grego, todos os textos da interface provêm de `ScalarUi.<code>.resx` (as chaves são os caminhos de tradução do Scalar;
  `ScalarUi.resx` lista os textos em inglês da versão do Scalar incluída). Os textos que uma versão mais recente do Scalar acrescentar recorrem ao inglês
  até serem traduzidos.

## Testes {#tests}

| Classe de testes | Conjunto de testes | Verificações |
|---|---|---|
| `LanguageTests` | Web (bUnit) | Nove idiomas com bandeiras, nomes nativos e um ficheiro de recursos para cada um; para cada idioma, nenhuma chave que o inglês não tenha (uma chave que falte ao idioma fica pendente), sem valores vazios e com os mesmos marcadores de posição; todas as cadeias de formatação são apresentadas com argumentos de exemplo (sem `FormatException`; os textos com plurais também com as contagens 0, 1, 2, 3, 11, 100 e 1234); todos os textos com plurais fornecem exatamente as categorias do respetivo idioma; todas as mensagens dos serviços são traduzidas; o alemão usa «du» e a ortografia suíça; as chaves em falta recorrem ao inglês; o árabe usa formatação com algarismos latinos e o calendário gregoriano; o seletor lista todos os idiomas e apresenta o atual; `<html>` tem o idioma e a direção; os ícones direcionais são espelhados; os tipos de letra abrangem grego e árabe |
| `FormOfAddressTests` | Web (bUnit) | Cada idioma convertido (`Converted`, mais `CONTEXTINDEX_ADDRESS_LANGUAGES`) não usa nenhum indicador formal nos textos da interface, nos textos da referência da API e da CLI e nas páginas de documentação; os indicadores de cada idioma encontram as formas formais e deixam as informais; os indicadores que restam em cada idioma são contados |
| `LocalizationTests` | Web (bUnit) | As mensagens dos serviços têm recursos com os mesmos marcadores de posição e são apresentadas na cultura da interface; a marcação dos componentes não contém inglês escrito diretamente no código |
| `PageAndResourceTests` | Web (bUnit) | Todas as chaves usadas num componente existem em inglês (noutro idioma, uma chave em falta fica pendente) |
| `ApiDocsResourceTests` | Web (bUnit) | `ApiDocs.*.resx` nos nove idiomas sem chaves a mais (uma em falta fica pendente), com trechos de código, marcadores de posição e linhas Markdown correspondentes; ortografia suíça no alemão; interface do Scalar incorporada ou fornecida para cada idioma |
| `CircuitCultureTests` | Web (bUnit) | As atualizações em tempo real provenientes de threads em segundo plano são apresentadas com as culturas do circuito |
| `PendingTranslationTests` | Web (bUnit) | Uma chave que só o inglês tem (um dado de teste) é mostrada em inglês em todas as culturas (incluindo as regionais, como `pt-PT`, e as não suportadas), também como texto com plurais, nunca como a sua chave; os testes indicam-na, e o modo estrito (`CONTEXTINDEX_STRICT_TRANSLATIONS=1`) falha com ela |
| `ApiDocsLocalizationTests` | Integração | O documento OpenAPI traduzido para cada idioma; o documento simples mantém-se em inglês |
| `LanguageE2ETests` (ficheiro `Tests/LanguageTests.cs`) | E2E (Playwright) | Todos os idiomas podem ser escolhidos e a escolha é memorizada; o seletor funciona com o teclado e na página de início de sessão; o árabe é disposto da direita para a esquerda a 1440 px e 390 px (barra lateral à direita, painel deslizante a partir da direita nos telemóveis, sem deslocamento horizontal, conteúdo monoespaçado da esquerda para a direita); o grego, o turco e o árabe usam os tipos de letra alojados localmente |

## Páginas relacionadas {#related-pages}

- [Sistema de design](./design-system.md): tokens, componentes e regras da interface.
- [Documentação e capturas de ecrã](./documentation.md): o site de documentação e as suas traduções.
- [Testes](./testing.md): executar os conjuntos de testes.
- [Contribuições e versões](./contributing.md).
