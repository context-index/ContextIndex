---
title: "Requisitos do sistema"
description: "Sistemas operativos, processador, memória e disco para indexação e modelos de IA locais, aceleração opcional por GPU e bases de dados, com valores medidos."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

O ContextIndex funciona numa máquina de desenvolvimento comum. Apenas é necessário o próprio programa: não é preciso instalar o .NET (os arquivos da versão
incluem o runtime), nem ter um servidor de base de dados, uma GPU, Docker ou um serviço na nuvem. Esta página apresenta os requisitos de cada componente, com
os valores medidos durante o desenvolvimento.

## Visão geral {#at-a-glance}

| | Mínimo | Recomendado |
|---|---|---|
| Sistema operativo | Windows x64 ou ARM64, Linux x64 ou ARM64, macOS em Apple Silicon (ver [abaixo](#operating-systems)) | Windows 10/11 x64 ou uma distribuição Linux x64 atual |
| Processador | Qualquer processador x64 ou ARM64 | 8 núcleos ou mais para repositórios grandes e o chat de IA local |
| Memória (RAM) | 4 GB para indexação e pesquisa | 16 GB com o chat de IA local (modelos 4B) |
| Disco | Cerca de 1 GB para o programa, o modelo de embedding predefinido e projetos pequenos | Vários GB por repositório grande, mais os modelos de chat (0,5 a 5 GB cada) |
| GPU | Nenhuma | Uma GPU com Vulkan 1.2 e um controlador atual acelera o chat de IA local 5 a 6 vezes |
| Base de dados | Nenhuma (o SQLite está integrado) | PostgreSQL 13 ou posterior com pgvector para servidores de equipa e projetos muito grandes |
| Navegador | Um navegador atual | – |

## Sistemas operativos {#operating-systems}

| Plataforma | Pacote de distribuição | Estado |
|---|---|---|
| Windows x64 | `win-x64` (`.zip`) | Verificado: compilação completa e conjuntos de testes |
| Linux x64 (glibc) | `linux-x64` (`.tar.gz`) | Verificado no Ubuntu 26.04 |
| Linux ARM64 | `linux-arm64` (`.tar.gz`) | Compilado e testado em integração contínua |
| macOS em Apple Silicon | `osx-arm64` (`.tar.gz`) | Compilado e testado em integração contínua |
| Windows ARM64 | `win-arm64` (`.zip`) | Compilado, instalado e iniciado em integração contínua (Windows 11 em ARM); [limitações](#windows-arm64-and-intel-macs) |
| macOS em Intel | Nenhum: apenas o [agente cliente](../installation/client-agent.md) (`osx-x64`) | O servidor não é executado em Macs Intel; [porquê](#windows-arm64-and-intel-macs) |
| Docker | Imagem para `linux/amd64` e `linux/arm64` | Compilada e testada em integração contínua |

O Linux com musl (como o Alpine) não tem um arquivo da versão. Pode ser compilado a partir do código-fonte com `dotnet publish -r <runtime>` e o SDK
do .NET 11; não é testado.

### Windows ARM64 e Macs Intel {#windows-arm64-and-intel-macs}

| | Windows ARM64 (`win-arm64`) | macOS em Intel (`osx-x64`) |
|---|---|---|
| Servidor e CLI | Sim: arquivo, MSI e CLI como ferramenta .NET | Não |
| Embeddings (ONNX) | GPU através de DirectML, como no Windows x64, ou a CPU | - |
| Chat de IA local (llama.cpp) | Apenas CPU: o llama.cpp não tem uma compilação Vulkan para ARM64 | - |
| Agente cliente | Arquivo, MSI e ferramenta .NET | Arquivo, pkg e ferramenta .NET |

O **Windows ARM64** tem todas as funcionalidades: indexação, pesquisa, as ferramentas MCP, embeddings e o chat de IA local. Apenas o chat de IA
local é executado na CPU. O painel indica-o: em **IA → Modelos de IA locais**, o estado da GPU mostra que a aceleração por GPU não está disponível
neste sistema e que os modelos são executados na CPU. O Windows em ARM também executa o arquivo `win-x64` através de emulação; o arquivo nativo
`win-arm64` é mais rápido e usa menos memória.

Os **Macs Intel** recebem apenas o agente cliente. O ONNX Runtime, que calcula os embeddings, não tem nenhuma compilação para Macs Intel posterior à
versão 1.23.2, e o ContextIndex não distribui um ONNX Runtime antigo sem atualizações de segurança. O agente não precisa do ONNX Runtime: apenas
carrega ficheiros, e é o servidor que os indexa. Execute o servidor noutro computador (Windows, Linux, um Mac com Apple Silicon ou Docker) e ligue o
Mac Intel com o [agente cliente](../installation/client-agent.md).

Os arquivos da versão são **autónomos**: contêm o runtime do .NET 11. Uma compilação a partir do código-fonte que não seja autónoma requer
o runtime do ASP.NET Core 11 na máquina. A [CLI como ferramenta .NET](../cli/index.md#net-tool), opcional, também depende da framework:
requer o SDK do .NET 11 (que inclui os runtimes do .NET 11 e do ASP.NET Core 11 sobre os quais é executada) e está disponível para `win-x64`, `win-arm64`,
`linux-x64`, `linux-arm64` e `osx-arm64`.

No Linux, são utilizadas algumas bibliotecas do sistema:

| Biblioteca | Necessária para | Pacote (Debian/Ubuntu) |
|---|---|---|
| ICU | Globalização do .NET (sempre) | `libicu*` (instalado em quase todas as distribuições) |
| Runtime do OpenMP | Chat de IA local (opcional) | `libgomp1` |
| Carregador Vulkan e um controlador de GPU | Aceleração por GPU do chat de IA local (opcional) | `libvulkan1` e Mesa ou o controlador da NVIDIA |
| Git | Indexação com suporte para Git: branches, commits, alterações sem commit, refs Git e espelhos remotos (opcional, recomendado) | `git` |

O Git também é opcional no Windows e no macOS. Sem ele, as pastas são lidas como pastas simples: a página apresenta
<span class="ci-ui" data-key="GitNotAvailableHint">Instale o Git e torne-o disponível no PATH para indexar refs Git e mostrar informações do repositório.</span>

## Processador {#processor}

Não há um conjunto mínimo de instruções exigido. O runtime de IA local seleciona a variante mais rápida para a CPU no arranque (AVX-512, AVX2, AVX ou nenhuma em x64;
ARM64 tem a sua própria compilação).

Como é utilizado o processador:

- A **indexação** utiliza, no máximo, uma parte das threads do processador, por predefinição **50 %** (definição <span class="ci-ui" data-key="IndexingMaxCpuPercent">Limite de CPU da indexação</span>
  em Administração → Definições, 10 a 100 %). A pesquisa, o chat e a interface não são limitados, pelo que a máquina mantém
  a capacidade de resposta enquanto um repositório grande é indexado.
- A **geração de embeddings** (cálculo dos vetores para pesquisa semântica) é limitada pela CPU e executa um worker por núcleo físico dentro desse limite.
- O **chat de IA local** utiliza, por predefinição, metade dos processadores lógicos quando existem mais de 4 (definição *Threads*).
- **Em inatividade**, o anfitrião web utiliza cerca de 1 % da CPU.

## Memória {#memory}

### Indexação e pesquisa {#indexing-and-search}

Medições com um repositório grande (dotnet/efcore: 6 386 ficheiros, 5 530 indexados; SQLite; AMD Ryzen AI 9 HX 370 com 12 núcleos):

| Operação | Tempo | Pico de memória do processo |
|---|---|---|
| Indexação completa, sem modelo de embedding | 180 a 220 s | 2,0 GB |
| Execução incremental, sem alterações | 11 a 13 s | 0,36 GB |
| Execução incremental, 10 ficheiros C# alterados | 18 s | 1,2 GB |
| Geração de embeddings com o modelo predefinido (multilingual-e5-small int8) na CPU | ≈ 56 fragmentos/s | 0,8 GB |

Como ponto de partida para um servidor: **2 vCPU e 4 GB de RAM** para dezenas de milhares de documentos e cerca de 20 utilizadores em simultâneo. Trata-se de uma
estimativa, não de uma medição a essa escala; faça medições com as suas próprias origens antes de dimensionar um servidor de equipa.

No SQLite, os vetores de um projeto são carregados para a memória na primeira pesquisa semântica: cerca de um quarto do seu tamanho em float (int8),
por exemplo, ≈ 90 MB para 117 000 vetores de 768 dimensões. São libertados após 15 minutos sem pesquisas semânticas, ou após um
minuto sob pressão de memória. Para projetos muito grandes, é preferível utilizar [PostgreSQL com pgvector](../installation/postgresql), que mantém os
vetores na base de dados.

### Chat de IA local (opcional) {#local-ai-chat-optional}

Um modelo de linguagem precisa de memória para o seu ficheiro e para a sua cache de contexto, **além da** utilizada pelo ContextIndex. As estimativas para o contexto predefinido de
8 192 tokens:

| Modelo (catálogo) | Parâmetros | Transferência | Memória com contexto de 8k |
|---|---|---|---|
| Qwen2.5 0.5B Instruct Q4_K_M | 0,5 B | 0,46 GB | ≈ 1,0 GB |
| IBM Granite 3.3 2B Instruct Q4_K_M | 2,5 B | 1,44 GB | ≈ 2,5 GB |
| Qwen3-VL 2B Instruct Q4_K_M | 2 B | 1,45 GB | ≈ 2,8 GB |
| Qwen3 1.7B Q8_0 | 1,7 B | 1,71 GB | ≈ 3,0 GB |
| IBM Granite 4.0 Micro Q4_K_M | 3 B | 1,96 GB | ≈ 3,0 GB |
| Gemma 3 4B Instruct Q4_K_M | 3,9 B | 2,32 GB | ≈ 3,1 GB |
| Phi-4-mini Instruct Q4_K_M | 3,8 B | 2,32 GB | ≈ 3,8 GB |
| Qwen3 4B Q4_K_M (recomendado) | 4,0 B | 2,33 GB | ≈ 3,9 GB |
| Qwen3 8B Q4_K_M | 8,2 B | 4,68 GB | ≈ 6,2 GB |
| Qwen3-VL 8B Instruct Q4_K_M | 8 B | 5,38 GB | ≈ 6,9 GB |

- **16 GB de RAM** é um mínimo confortável para os modelos 4B em conjunto com o próprio ContextIndex; o Qwen3 8B precisa de 16 GB ou mais.
- Cada conversa paralela adicional de um modelo precisa de mais uma cache de contexto (por exemplo, 0,75 GB para o Qwen3 1.7B com 8 192 tokens).
- O ContextIndex verifica a memória antes de carregar um modelo. Por predefinição, os modelos carregados podem utilizar **75 %** da memória (definição <span class="ci-ui" data-key="AiRtBudget">Orçamento de memória para modelos</span>,
  20 a 95 %), com um máximo de 2 modelos carregados ao mesmo tempo. Num contentor, conta o limite de memória do contentor,
  não a memória do anfitrião.
- O catálogo de modelos assinala cada modelo com <span class="ci-ui" data-key="AiFits">Adequado a esta máquina</span>, <span class="ci-ui" data-key="AiTight">Memória no limite</span>
  (mais de 75 % da memória disponível) ou <span class="ci-ui" data-key="AiTooLarge">Demasiado grande para esta máquina</span>.

## GPU (opcional) {#gpu-optional}

Uma GPU **nunca é necessária**. O ContextIndex utiliza uma em dois componentes:

| Componente | Suporte para GPU | Sem GPU |
|---|---|---|
| **Chat de IA local** (llama.cpp) | Windows x64, Linux x64 · Vulkan / macOS (Apple Silicon) · Metal. [Suporte de GPU por sistema operativo](../plugins/gpu-support.mdx) | CPU |
| **Embeddings** (ONNX) | Windows (x64 e ARM64) · DirectML / macOS (Apple Silicon) · CoreML / Linux (glibc) · WebGPU (Vulkan). [Suporte de GPU por sistema operativo](../plugins/gpu-support.mdx) | CPU |

Medições com um portátil de referência (AMD Ryzen AI 9 HX 370, 32 GB, NVIDIA GeForce RTX 5080 Laptop GPU com 16 GB):

| Modelo | Geração na CPU | Geração na GPU | Memória de vídeo |
|---|---|---|---|
| Qwen3 1.7B Q8_0 | 25 a 28 tokens/s | 144 a 156 tokens/s | 2,5 GB |
| Qwen3 4B Q4_K_M | 21 a 23 tokens/s | 116 tokens/s | 3,3 GB |
| Qwen3 8B Q4_K_M | 12 a 13 tokens/s | 61 a 63 tokens/s | 5,4 GB |

- As **GPU integradas** partilham a memória do sistema. Só são utilizadas quando nenhuma GPU dedicada pode ser utilizada, ou quando as seleciona, e apenas
  se um breve autoteste mostrar que atingem pelo menos 90 % da velocidade da CPU. Algumas GPU integradas são mais lentas do que a CPU ou falham devido ao
  controlador; nesse caso, o ContextIndex continua a utilizar a CPU e indica o motivo.
- As **GPU pequenas** (2 a 4 GB) executam parte de um modelo quando pelo menos metade das suas camadas cabe na memória de vídeo livre.
- A primeira resposta após instalar o ContextIndex ou um novo controlador é mais lenta uma única vez (cerca de 13 s medidos), enquanto o controlador compila os seus
  shaders.

Quando a GPU não é utilizada apesar de estar instalada, consulte [A GPU não é utilizada](../troubleshooting/gpu-not-used).

## Disco {#disk}

| Elemento | Tamanho |
|---|---|
| O programa (arquivo da versão, extraído) | Aplicação .NET autónoma com as bibliotecas nativas da sua plataforma. O runtime de IA local acrescenta 6 MB (macOS ARM64) a 30 MB (Linux x64); o backend Vulkan para GPU acrescenta 52 MB (Windows x64) ou 55 MB (Linux x64). |
| Modelo de embedding predefinido (multilingual-e5-small, int8) | Cerca de 135 MB para transferir |
| Outros modelos de embedding do catálogo | 217 MB (EmbeddingGemma 300M) a 2,4 GB (Qwen3-Embedding 0.6B) |
| Modelos de chat | 0,46 GB a 4,68 GB cada (ver a tabela acima) |
| Índice de um projeto | Depende das origens e do modelo de embedding. Medições: dotnet/efcore com 5 530 documentos e 72 340 fragmentos (vetores de 384 dimensões) = base de dados SQLite de **853 MB**; um projeto com 16 000 documentos e 117 000 fragmentos (vetores de 768 dimensões) = **1,4 GB** |
| Cópias de segurança | Uma cópia de segurança antes de cada atualização da base de dados e a cada `contextindex backup`: uma cópia completa das bases de dados SQLite. As cópias de segurança nunca são eliminadas automaticamente. |

Tudo é guardado no [diretório de dados](../administration/data-directory). Certifique-se de que a unidade tem espaço para os índices, os
modelos e pelo menos mais uma cópia das bases de dados: uma atualização não é executada sem uma cópia de segurança verificada, e a mensagem indica quanto
espaço falta.

## Bases de dados {#databases}

| | SQLite (predefinição) | PostgreSQL com pgvector |
|---|---|---|
| Instalação | Nenhuma: integrado | PostgreSQL **13 ou posterior** com a extensão **pgvector** |
| Função | – | Uma função com **CREATEDB** (cada projeto tem a sua própria base de dados) |
| Adequado para | Uma máquina; projetos até cerca de 50 000 fragmentos ou 1 GB por base de dados de projeto | Servidores de equipa, muitos utilizadores, projetos muito grandes |

O ContextIndex recomenda PostgreSQL para um projeto SQLite que ultrapasse 50 000 fragmentos ou 1 GB (apresenta esta recomendação na página do projeto e
notifica os administradores uma vez). Consulte [SQLite](../installation/sqlite) e [PostgreSQL com pgvector](../installation/postgresql).

## Rede {#network}

- O **modo Local** (a predefinição) escuta apenas em `127.0.0.1:5184`: nada fica acessível a partir de outros computadores e não é necessária nenhuma regra de
  firewall.
- **Um servidor de equipa** é executado no modo Central por trás de um proxy inverso com HTTPS. A interface web mantém uma ligação ativa (WebSocket);
  o proxy tem de permitir a passagem dos pedidos de atualização para WebSocket.
- As **transferências** de modelos requerem acesso HTTPS a `huggingface.co` e à sua CDN (`*.hf.co`), ou a um espelho configurado por um administrador.
  Os modelos também podem ser copiados manualmente para máquinas sem acesso à Internet.

## Páginas relacionadas {#related-pages}

- [Início rápido](./quick-start)
- [Instalação](../installation/)
- [Modelos de IA locais](../user-guide/local-ai-models)
- [A GPU não é utilizada](../troubleshooting/gpu-not-used)
