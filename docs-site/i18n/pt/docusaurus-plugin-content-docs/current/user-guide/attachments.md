---
title: Anexos
description: "Ficheiros PDF, Word, PowerPoint, Excel e imagens na documentação: como o ContextIndex os indexa com âncoras de página, diapositivo e folha, os mostra nos resultados da pesquisa e nas respostas do chat e permite pré-visualizá-los e transferi-los."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

# Anexos

As pastas de documentação raramente contêm apenas Markdown: há manuais em PDF, apresentações, folhas de cálculo e capturas de ecrã, e as
páginas Markdown mostram imagens e ligam ficheiros. O ContextIndex também indexa estes **anexos**:

- o **texto** dos ficheiros PDF (página a página), Word (parágrafos, títulos e tabelas), PowerPoint (texto dos diapositivos e notas do orador) e
  Excel (as linhas de cada folha) é pesquisável como qualquer documento, e cada passagem conhece a respetiva **página, diapositivo ou folha**;
- as **imagens** (PNG, JPEG, GIF, WebP, BMP) são registadas com o nome do ficheiro, o tamanho e as dimensões, e com os **textos alternativos**
  das páginas que as mostram;
- uma página Markdown ou HTML que mostra uma imagem (`![Order flow](img/flow.png)`, `<img>`) ou liga um ficheiro (`[slides](deck.pptx)`,
  `[handbook](manual.pdf#page=3)`) fica ligada a esse anexo no grafo de conhecimento.

Assim, quando pede ao chat *«mostra-me o diagrama do fluxo de encomendas»* ou pesquisa uma frase de um manual em PDF, a resposta traz o anexo
consigo: podes abri-lo no navegador ou transferi-lo.

O reconhecimento de texto em imagens e em páginas PDF digitalizadas (OCR) não faz parte disto: um PDF digitalizado é
indexado apenas com o nome e a estrutura de páginas (a respetiva execução indica-o com a nota de que não tem camada de texto).

O texto árabe, hebraico, persa e urdu dos ficheiros PDF é indexado pela ordem de leitura. Um PDF guarda normalmente uma linha assim tal como é
desenhada, da esquerda para a direita; o ContextIndex repõe a ordem e converte as formas de apresentação árabes em letras normais, para que uma
pesquisa encontre as suas palavras.

## Como são lidos os ficheiros PDF {#pdf-reader}

O ContextIndex lê cada ficheiro PDF com o leitor de PDF do ContextIndex Engine, num processo próprio de curta duração com limites de memória
(1 GB), tempo (o limite de tempo por ficheiro), páginas (10000) e texto (8 milhões de caracteres). Por isso, um ficheiro danificado ou
malicioso não consegue parar o servidor: o ficheiro é listado como <span class="ci-ui" data-key="FileLimitReason_unreadable">Ilegível</span>
com o limite ou o problema (por exemplo, uma árvore de páginas ou desenhos aninhados a uma profundidade maior do que a que o leitor segue) e é
lido o ficheiro seguinte. Os ficheiros anexados no chat são sempre lidos desta forma.

As pastas indexadas partilham estes processos: um processo lê até 100 ficheiros, um após o outro, e termina depois deles, o mais tardar ao
fim de 5 minutos, pelo que, nas nossas medições, uma pasta com muitos ficheiros PDF pequenos é indexada pelo menos tão depressa como com o
leitor anterior dentro do processo do servidor. Um ficheiro anexado no chat recebe sempre um processo novo próprio, que não lê nenhum outro
ficheiro. Em comparação com esse leitor:

- Um ficheiro PDF com mais de 10000 páginas ou 8 milhões de caracteres de texto não é indexado (o leitor anterior indexava a sua primeira
  parte).
- As páginas sem texto (páginas digitalizadas) não são uma parte própria; o número de páginas do anexo é o da sua última página com texto.
  O autor, o assunto e a versão PDF do ficheiro não são registados.
- Um ficheiro com uma página danificada é ignorado como ilegível (o leitor anterior omitia apenas essa página).

Desativar <span class="ci-ui" data-key="AttachmentPdfEngineReader">Ler os ficheiros PDF num processo separado</span> repõe o leitor anterior
para as pastas indexadas, sem esta proteção; mantém-se nesta versão e depois é removido. Uma alteração volta a ler uma vez todos os ficheiros
PDF indexados.

## Como são lidos os ficheiros Word, PowerPoint e Excel {#office-reader}

O ContextIndex lê estes ficheiros com os leitores do ContextIndex Engine. Estes percorrem um ficheiro parte a parte e recusam-no se o conteúdo estiver
aninhado a mais de 256 níveis ou exceder um limite: o ficheiro é listado como
<span class="ci-ui" data-key="FileLimitReason_unreadable">Ilegível</span> com o limite e é lido o ficheiro seguinte. Os ficheiros anexados no
chat são sempre lidos desta forma. Em comparação com os leitores anteriores:

- **Word:** também é indexado o texto das notas de rodapé (depois do parágrafo que remete para elas), dos controlos de conteúdo e das tabelas
  dentro de tabelas. Os comentários e o texto eliminado não são indexados, tal como antes.
- **PowerPoint:** uma linha de tabela é uma única linha, com os valores das células separados por ` | `. As notas do orador seguem o texto do
  diapositivo sem a etiqueta `Notes:`. Os diapositivos sem texto não são uma parte própria.
- **Excel:** as folhas ocultas são indexadas, tal como antes. As folhas de gráfico não são uma parte própria e não são contadas.
- Um ficheiro com mais de 8 milhões de caracteres de texto ou 2 milhões de células não é indexado (os leitores anteriores indexavam a sua
  primeira parte). O autor e o assunto do ficheiro não são registados.

Desativar <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Ler os ficheiros do Office com o ContextIndex Engine</span> repõe os leitores
anteriores para as pastas indexadas; mantêm-se nesta versão e depois são removidos. Uma alteração volta a ler uma vez todos os ficheiros Word,
PowerPoint e Excel indexados.

## O que é indexado {#what-is-indexed}

| Tipo | Ficheiros | Indexado | Âncora de uma passagem | Tamanho máximo predefinido |
|---|---|---|---|---|
| PDF | `.pdf` | O texto de cada página pela ordem de leitura | `Page 3` | 100 MB |
| Word | `.docx` | Parágrafos, títulos (como secções), tabelas e notas de rodapé | o caminho de títulos (`Installation > Requirements`) | 50 MB |
| PowerPoint | `.pptx` | Título, texto e notas do orador de cada diapositivo | `Slide 4 › Title` | 200 MB |
| Excel | `.xlsx` | As linhas de cada folha (valores das células separados por ` \| `) | `Sheet Revenue` | 50 MB |
| Imagens | `.png` `.jpg` `.jpeg` `.gif` `.webp` `.bmp` | Nome, formato, tamanho, dimensões; os textos alternativos das páginas que as mostram | – | 25 MB |

Os anexos são indexados nas pastas de **documentação** e **mistas**. As pastas de código não os indexam, a menos que um administrador ative
*Também em pastas de código* (as pastas de código contêm os ícones e os recursos das aplicações). Uma pasta com a sua própria lista de extensões
indexa exatamente essas extensões, incluindo os anexos.

O texto extraído é o documento do anexo: abre-o a partir de um resultado da pesquisa para o ler página a página. Cada página, diapositivo ou
folha começa com uma linha como `Page 3`, `Slide 4 › Title` ou `Sheet Revenue`, para que o utilizador e os agentes de IA vejam sempre onde está
uma passagem.

## Nos resultados da pesquisa e nas respostas do chat {#in-search-and-chat}

- Um **resultado da pesquisa** que é uma passagem de um anexo mostra o anexo: o respetivo ícone (ou a própria imagem), o nome, a página,
  diapositivo ou folha, o tamanho e as ações <span class="ci-ui" data-key="AttachmentOpen">Abrir</span> (imagens, e ficheiros PDF na página da
  passagem) e <span class="ci-ui" data-key="AttachmentDownload">Transferir</span>.
- Um resultado de uma página Markdown ou HTML lista <span class="ci-ui" data-key="AttachmentReferences" data-quote="partial">Imagens e ficheiros desta passagem</span>:
  as imagens que a passagem mostra e os ficheiros que liga, cada um com pré-visualização e transferência. Um ficheiro que não está indexado (em
  falta, com o tipo desativado, fora das pastas indexadas) é listado pelo respetivo caminho.
- No **chat de IA**, as fontes de uma resposta têm os mesmos cartões e, abaixo da resposta,
  <span class="ci-ui" data-key="ChatAnswerAttachments">Anexos das fontes</span> reúne os anexos das fontes citadas: as páginas PDF e os
  diapositivos em que a resposta se baseia, e as imagens que as páginas citadas mostram.

As transferências e as pré-visualizações utilizam a sua própria sessão e são verificadas por projeto como qualquer fonte: só vês anexos de
projetos que podes ler.

## A página de documento de um anexo {#document-page}

Abrir um anexo mostra a secção <span class="ci-ui" data-key="AttachmentSection">Anexo</span> acima do respetivo texto: a própria imagem, no caso
das imagens, o cartão do ficheiro com abrir e transferir, e <span class="ci-ui" data-key="AttachmentIssueLink">Criar ligação de transferência</span>.
O painel lateral lista as páginas que o mostram ou ligam (<span class="ci-ui" data-key="AttachmentReferencedBy">Mostrado ou ligado em</span>) com
o texto alternativo ou o texto de ligação que utilizam.

<Screenshot
  name="search/attachment"
  pending
  alt="A página de documento de uma imagem da documentação do FastAPI: a imagem, o cartão do ficheiro com abrir e transferir e as páginas que a mostram"
  marks={[
    {n: 1, region: 'preview'},
    {n: 2, region: 'card'},
    {n: 3, region: 'referenced-by'},
  ]}
/>

1. A própria imagem (apenas para imagens); seleciona-a para a abrir num novo separador.
2. O cartão do ficheiro: nome, tipo e tamanho, <span class="ci-ui" data-key="AttachmentOpen">Abrir</span> e
   <span class="ci-ui" data-key="AttachmentDownload">Transferir</span>.
3. <span class="ci-ui" data-key="AttachmentReferencedBy">Mostrado ou ligado em</span>: todas as páginas que mostram a imagem ou ligam o
   ficheiro, com a linha e o texto alternativo ou o texto de ligação.

## Ligações de transferência {#download-links}

Uma ligação de transferência abre o ficheiro sem iniciar sessão, por exemplo para o passar ao navegador de um colega ou a um agente de IA:

- é válida durante alguns minutos (definições: 10 por predefinição, de 1 a 60);
- está associada ao utilizador que a emitiu — deixa de funcionar quando esse utilizador já não pode ler o projeto — e à versão indexada do
  ficheiro: depois de o ficheiro ser novamente indexado com outro conteúdo, pede uma nova ligação;
- cada ligação emitida é auditada (`attachment.download-link-issued`), tal como cada transferência (`attachment.downloaded`); as
  pré-visualizações no navegador de imagens e ficheiros PDF não são auditadas, tal como abrir um documento.

Na página do documento, <span class="ci-ui" data-key="AttachmentIssueLink">Criar ligação de transferência</span> mostra a nova ligação com a hora em que expira, e <span class="ci-ui" data-key="AttachmentCopyLink">Copiar ligação</span> copia o endereço completo.

<Screenshot
  name="search/attachment-link"
  pending
  alt="Uma nova ligação de transferência com a expiração e o botão para a copiar"
/>

As mesmas ações estão disponíveis fora da interface de utilizador:

| | API HTTP | CLI | MCP |
|---|---|---|---|
| Detalhes (formato, páginas, páginas que o referenciam) | `GET /api/v1/documents/{id}/attachment` | `contextindex documents attachment <id>` | `get_document` (`attachment`) |
| O ficheiro original | `GET /api/v1/documents/{id}/file` (`?inline=true` para pré-visualizar) | `contextindex documents download <id> [--output file]` | – |
| Uma ligação de transferência | `POST /api/v1/documents/{id}/download-link` | `contextindex documents download-link <id>` | `get_document` (`downloadLink`) |
| Transferência com uma ligação | `GET /api/v1/attachments/download?token=…` (sem credenciais) | – | – |

O MCP nunca devolve os bytes em bruto de um ficheiro: `get_document` de um anexo devolve o respetivo texto extraído, o que é (`attachment`:
formato, tipo MIME, tamanho, páginas ou diapositivos, dimensões da imagem) e um `downloadLink` de curta duração. A ligação é absoluta quando o
servidor conhece o respetivo endereço (`ContextIndex:PublicBaseUrl`, ou o pedido da sessão MCP remota); com o servidor MCP local por stdio é
relativa ao servidor web.

## Definições {#settings}

Administração → Definições → <span class="ci-ui" data-key="Attachments">Anexos</span>:

| Definição | Predefinição | Intervalo |
|---|---|---|
| <span class="ci-ui" data-key="AttachmentsEnabled">Indexar anexos</span> | ativado | desativar remove os anexos indexados na próxima execução |
| Ficheiros PDF, Word, PowerPoint, Excel, imagens: ativado/desativado e <span class="ci-ui" data-key="AttachmentMaxSize">Tamanho máximo</span> | ativado; 100, 50, 200, 50, 25 MB | De 1 MB a 4 GB |
| <span class="ci-ui" data-key="AttachmentsInCodeFolders">Também em pastas de código</span> | desativado | |
| <span class="ci-ui" data-key="AttachmentPdfEngineReader">Ler os ficheiros PDF num processo separado</span> | ativado | |
| <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Ler os ficheiros do Office com o ContextIndex Engine</span> | ativado | |
| <span class="ci-ui" data-key="AttachmentTimeout">Limite de tempo por ficheiro</span> | 120 s | De 10 a 1800 s |
| <span class="ci-ui" data-key="AttachmentLinkMinutes">Validade das ligações de transferência</span> | 10 min | De 1 a 60 min |

O tamanho máximo do ficheiro do servidor, do projeto e da pasta ([Ficheiros grandes](large-files.md)) também se aplica: um anexo é indexado
quando está abaixo de ambos os limites. Cada alteração das definições é auditada (`settings.updated`). A partir da linha de comandos:
`contextindex settings set --set attachmentPdfMaxMb=200 --set attachmentExcelEnabled=false`.

## Ficheiros que não são indexados {#skipped-files}

Um anexo nunca é ignorado em silêncio. Cada um é listado na página da execução e no separador de qualidade do projeto com o respetivo motivo:

| Motivo | Significado |
|---|---|
| <span class="ci-ui" data-key="FileLimitReason_encrypted">Protegido por palavra-passe</span> | Um ficheiro PDF ou do Office que exige uma palavra-passe (o respetivo conteúdo está encriptado). |
| <span class="ci-ui" data-key="FileLimitReason_unreadable">Ilegível</span> | Um ficheiro danificado ou truncado, um ficheiro que não é o que a extensão indica, um contentor suspeito (um ficheiro do Office que se descomprimiria em mais de 1 GB, ou com uma taxa de compressão extrema: uma *bomba zip*), ou uma extração que demorou mais do que o limite de tempo. |
| <span class="ci-ui" data-key="FileLimitReason_attachment-size">Anexo demasiado grande</span> | Maior do que o tamanho máximo do respetivo tipo. |

Os anexos muito longos são indexados em parte: no máximo 5000 páginas, diapositivos ou folhas por ficheiro; a execução lista esses ficheiros com
o limite que se aplicou. Um ficheiro com mais de 8 milhões de caracteres de texto ou 2 milhões de células de folha de cálculo não é indexado (os
leitores anteriores indexam a sua primeira parte). Os ficheiros são lidos como fluxo (uma
cópia num ficheiro temporário quando a origem não permite posicionamento aleatório, por exemplo um blob Git grande), pelo que a memória se
mantém limitada seja qual for o tamanho.
