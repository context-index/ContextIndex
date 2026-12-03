---
title: "Problemas de indexação"
description: "Execuções de indexação que falham, terminam com erros, bloqueiam, ficam em fila ou deixam ficheiros por indexar: onde consultar as causas, todas as mensagens relativas à política de origens, ao Git, à leitura de ficheiros, aos embeddings e às bases de dados, e o que fazer."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Uma execução de indexação lê as pastas de origem de um projeto, analisa os ficheiros alterados, estabelece as relações e calcula os embeddings. Esta
página explica como descobrir por que motivo uma execução não teve o resultado esperado e o que significa cada mensagem.

## Onde consultar {#where-to-look}

| Local | O que mostra |
|---|---|
| **Monitorização → Tarefas de indexação** | <span class="ci-ui" data-key="IndexingNow">A indexar agora</span> (progresso em tempo real: ficheiros, embeddings, erros), <span class="ci-ui" data-key="ProjectStatus">Estado do projeto</span>, <span class="ci-ui" data-key="RunHistory">Fila e histórico de execuções</span> (<span class="ci-ui" data-key="RunHistoryHint">Clique numa execução para mostrar o respetivo diagnóstico.</span>) e <span class="ci-ui" data-key="DiagnosticsTitle">Diagnóstico da indexação</span>. |
| A página do projeto | <span class="ci-ui" data-key="RecentRuns">Execuções recentes</span>, <span class="ci-ui" data-key="IndexNow">Indexar agora</span>, <span class="ci-ui" data-key="FullRebuild">Reconstrução completa</span>, avisos sobre as pastas. |
| A Vista geral | Itens que requerem atenção, como <span class="ci-ui">A última execução de indexação falhou · …</span>, <span class="ci-ui">… ficheiros com falha · …</span>, <span class="ci-ui">… ainda não foi indexado</span>, <span class="ci-ui">… fragmentos a aguardar embeddings</span>, com <span class="ci-ui" data-key="OpenJobAndRetry">Abrir tarefa e tentar novamente</span>. |
| Notificações | <span class="ci-ui">A indexação de … falhou</span>, <span class="ci-ui">… com falha</span>, <span class="ci-ui">O índice de … está desatualizado</span>, <span class="ci-ui">Modelo de embedding '…' indisponível</span>. |
| O registo do servidor | Problemas de monitorização de ficheiros, disponibilidade do Git e tudo o que não está associado a uma execução específica. |

:::tip[Os diagnósticos de informação estão ocultos por predefinição]

A lista de diagnósticos começa com <span class="ci-ui" data-key="MinimumSeverity">Gravidade mínima</span> = aviso. Os ficheiros ignorados (binários, gerados) são diagnósticos
de *informação*: selecione uma execução no histórico (a lista passa então a mostrar informação) ou defina a gravidade mínima como
<span class="ci-ui" data-key="SeverityInfo">Informação</span>.

:::

## Estados das execuções {#run-statuses}

| Estado | Significado | O que fazer |
|---|---|---|
| <span class="ci-ui" data-key="JobQueued">Em fila</span> | A aguardar: outra execução do mesmo projeto, demasiadas execuções em simultâneo ou outro processo está a indexar o projeto. | Aguarde. Consulte [Fica em fila](#stays-queued). |
| <span class="ci-ui" data-key="JobRunning">Em execução</span> | <span class="ci-ui" data-key="DeletionRunning">Em curso</span>; a fase indica em que ponto: <span class="ci-ui" data-key="Phase_scanning">Análise de pastas</span>, <span class="ci-ui" data-key="Phase_indexing">Indexação de ficheiros</span>, <span class="ci-ui" data-key="Phase_analyzing-corpus">Análise de código</span>, <span class="ci-ui" data-key="PhaseLinkMs">Ligação</span>, <span class="ci-ui" data-key="LuEmbedding">A calcular vetores</span>. | – |
| <span class="ci-ui" data-key="RunStatus_Succeeded">Concluída com êxito</span> | Tudo foi lido; podem existir avisos. | – |
| <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Concluída com erros</span> | É possível pesquisar no projeto, mas ocorreu uma falha em pelo menos um ficheiro ou pasta. Uma pasta rejeitada pela política de origens ou inexistente no disco também resulta neste estado, muitas vezes com *0 failed* no resumo. | Abra o diagnóstico da execução; a execução seguinte tenta novamente os ficheiros que falharam. |
| <span class="ci-ui" data-key="AccelerationState_failed">Falhou</span> | A execução parou com um erro (apresentado como erro da execução e como diagnóstico da etapa *run*). | Leia o erro; corrija-o; <span class="ci-ui" data-key="IndexNow">Indexar agora</span>. |
| <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">Cancelada</span> | Cancelada por um utilizador (*Cancelled.* ou *Cancelled before start.* no caso de uma execução em fila) ou porque o projeto foi eliminado. | – |
| <span class="ci-ui" data-key="ChatStatusInterrupted">Interrompida</span> | O ContextIndex parou durante a execução (*Interrupted by an application restart.*). | Nada: a execução seguinte continua de forma incremental; com <span class="ci-ui" data-key="IndexOnStartup">Indexar no arranque</span>, inicia-se automaticamente. |

O resumo de uma execução apresenta, por exemplo, `12 added, 3 changed, 0 renamed, 1 deleted, 5,402 unchanged, 0 failed; 17 unresolved
relations; 340 chunks embedded` (com `, … pending` quando ainda faltam embeddings).

## Pastas que não são indexadas {#folders-that-are-not-indexed}

### A política de origens {#the-source-policy}

Cada execução verifica se cada pasta cumpre a política de origens do servidor. Uma pasta que a viole é ignorada, o seu índice existente é mantido e
a execução comunica um erro:

`Folder '<name>' is not indexed: <reason>`

| Motivo | Causa | Solução |
|---|---|---|
| *the folder overlaps the ContextIndex data directory, which is never indexed.* | A pasta é o diretório de dados, está dentro dele ou é um dos seus diretórios ascendentes. | Escolha uma pasta fora do diretório de dados. |
| *the folder overlaps a protected location of the ContextIndex installation, which is never indexed.* | A pasta do programa, uma base de dados fora do diretório de dados, cópias de segurança ou certificados. | Escolha outra pasta. |
| *central deployments index only folders under ContextIndex:AllowedSourceRoots, and no roots are configured.* | Modo Central sem raízes de origem. | Um administrador configura `ContextIndex:AllowedSourceRoots` e reinicia o servidor. |
| *the folder is not inside an allowed source root (ContextIndex:AllowedSourceRoots).* | A pasta está fora de todas as raízes configuradas. | Adicione uma raiz (por exemplo, `ContextIndex__AllowedSourceRoots__1=/srv/docs`) e reinicie, ou mova a pasta. |
| *the folder is a link whose target is outside the allowed source roots (ContextIndex:AllowedSourceRoots).* | Uma ligação simbólica ou junção aponta para fora das raízes. | Registe o destino dentro de uma raiz ou adicione o destino como raiz. |
| *network (UNC) paths are only accepted under an explicitly allowed UNC root (ContextIndex:AllowedSourceRoots).* | `\\server\share\…` sem uma raiz correspondente. | Adicione a partilha como raiz (`ContextIndex__AllowedSourceRoots__2=\\fileserver\docs`). |
| *the folder is not on a local fixed drive and no source roots (ContextIndex:AllowedSourceRoots) are configured.* | Windows, modo Local: uma unidade de rede, ótica ou desconhecida. | Adicione a unidade ou pasta como raiz, ou copie as origens para uma unidade local. |
| *the remote host is not allowed (ContextIndex:Git:AllowedRemoteHosts).* | Um espelho remoto num anfitrião que não consta da lista. | Adicione o anfitrião a `ContextIndex:Git:AllowedRemoteHosts`. |
| *device paths (\\?\…, \\.\…) are not accepted. …* | Um caminho de dispositivo do Windows. | Introduza um caminho de unidade (`C:\…`) ou um caminho UNC. |
| *the path cannot be resolved by the server: a symbolic link or junction in it is broken or not accessible. …* | Uma ligação inválida no caminho. | Corrija a ligação ou registe diretamente o seu destino. |

As raízes são lidas no arranque: reinicie depois de as alterar. **Administração → Diagnóstico → Política de pastas de origem** apresenta todas as
pastas registadas que violam a política (<span class="ci-ui">… pastas registadas violam a política de origens e não são
indexadas</span>), juntamente com a entrada de configuração que as permitiria. As localizações que nenhuma configuração pode permitir apresentam
<span class="ci-ui" data-key="SourcePolicyNotFixable">A configuração não pode permitir esta localização: altere o caminho da pasta ou remova a pasta.</span>

### A pasta não existe ou não pode ser lida {#the-folder-is-missing-or-unreadable}

| Mensagem | Causa | Solução |
|---|---|---|
| `No source connector can read folder '<name>'.` | A pasta já não existe no servidor (foi eliminada ou mudou de nome, uma unidade ou partilha não está montada, um volume Docker não está montado) ou o seu modo Git precisa do Git e este não está instalado. | Restaure ou monte a pasta, corrija o caminho ou instale o Git. O índice existente da pasta é mantido. |
| `Scanning '<name>' failed after <n> attempt(s): <message>` | A listagem da pasta falhou após as novas tentativas (3 por predefinição). | Leia a mensagem interna (abaixo). |
| `Cannot read directory '<path>': Access to the path '…' is denied.` (aviso) | Sem permissão de leitura de uma subpasta. | Conceda acesso de leitura à conta que executa o ContextIndex. Enquanto uma análise estiver incompleta, os ficheiros em falta **não** são removidos do índice: `The scan was incomplete; <n> missing file(s) were kept in the index for safety.` |
| `Could not read file: …` (erro, com o número de tentativas) | Não foi possível ler um ficheiro, por exemplo, por estar bloqueado por outro programa ou por falta de permissão. A versão anterior continua disponível para pesquisa. | Corrija a permissão; a execução seguinte tenta novamente. |
| `The project has no enabled source folders.` | Todas as pastas estão desativadas ou não existe nenhuma. | Adicione ou ative uma pasta (<span class="ci-ui" data-key="NoFoldersHint">Adicione, pelo menos, uma pasta de origem para indexar este projeto.</span>). |

Ao guardar uma pasta, o caminho é verificado: <span class="ci-msg" data-key="SourcePathDoesNotExist">A pasta não existe ou não está acessível ao servidor.</span>
Lembre-se de que o caminho está **no servidor** (em Docker: o caminho no contentor, `/sources/...`). O ContextIndex não analisa a pasta
antes de guardar: <span class="ci-ui" data-key="NoDryRunHint">O ContextIndex não analisa as pastas antes de guardar: o número de ficheiros, os ficheiros ignorados e os erros são
indicados pela primeira execução de indexação.</span>

### Git {#git}

| Mensagem | Causa | Solução |
|---|---|---|
| `Git is not installed or not on PATH.` ou, no registo, `Git is not available; Git-aware indexing falls back to file-system enumeration.` | O Git não está instalado. As pastas da árvore de trabalho são lidas como pastas simples; as pastas com uma ref Git ou um espelho remoto não podem ser lidas. | Instale o Git e adicione-o ao `PATH` da conta que executa o ContextIndex (também para serviços e agentes de lançamento). |
| Sem indicadores de branch, commit ou alterações sem commit num repositório | O Git recusa o repositório porque pertence a outro utilizador (*dubious ownership*); a pasta é lida como ficheiros simples. | Execute o ContextIndex como proprietário ou, para repositórios fidedignos, defina `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true`. |
| `Git ref '<ref>' was not found: …` | A branch, tag ou commit não existe (ou o Git recusou o repositório; consulte acima). | Corrija a ref; obtenha-a para o repositório. |
| `'<path>' is no longer a Git working tree.` | A pasta `.git` foi removida ou movida. | Corrija o repositório ou defina o modo Git como <span class="ci-ui" data-key="GitModeNone">Apenas sistema de ficheiros</span>. |
| `Cloning the remote mirror failed: …` | URL incorreto, sem rede ou falha de autenticação. O ContextIndex nunca pede credenciais (sem pedidos interativos, sem agente SSH). | Utilize um URL sem credenciais incorporadas, configure uma chave SSH com `ContextIndex:Git:SshCommand` (por exemplo, `ssh -i /keys/deploy -o IdentitiesOnly=yes -o BatchMode=yes`) e permita o anfitrião. |
| `Fetching the remote mirror failed; indexing the last fetched state: …` (aviso) | Desta vez, não foi possível aceder ao repositório remoto. | É indexado o último estado obtido; corrija a rede ou as credenciais. |
| `git … exceeded <n> s.` | O Git demorou mais de 5 minutos (listagem) ou 30 minutos (clonagem ou obtenção). | Verifique o repositório e a rede; repositórios muito grandes podem precisar de uma primeira clonagem manual. |
| `Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.` | Duas pastas são worktrees ou branches diferentes do mesmo repositório e a definição <span class="ci-ui" data-key="WorktreeMixingPolicy">Mistura de worktrees/branches de um repositório num projeto</span> bloqueia essa combinação (predefinição no modo Central). | Coloque cada worktree no seu próprio projeto, indexe a outra branch como um instantâneo (modo Git <span class="ci-ui" data-key="GitModeRef">Branch / tag / commit</span>) ou desative uma pasta. |

## Ficheiros em falta no índice {#files-that-are-missing-from-the-index}

A maioria das exclusões é intencional e não gera mensagens. Verifique-as por esta ordem:

| Motivo | Detalhes | O que alterar |
|---|---|---|
| A extensão não está incluída | Pastas de documentação: `.md .markdown .txt .html .htm .mmd .mermaid .svg` e `.sql`. Pastas de código: as extensões de código e configuração das linguagens suportadas, mais `.md .markdown .txt`. `.xml`, `.pdf`, `.docx`, `.rst` e `.adoc` não estão incluídas por predefinição. A lista <span class="ci-ui" data-key="IncludeExtensions">Incluir extensões</span> de uma pasta substitui completamente as predefinições. | Administração → Definições: <span class="ci-ui" data-key="DocumentationExtensions">Extensões de ficheiros de documentação</span>, <span class="ci-ui" data-key="CodeExtensions">Extensões de ficheiros de código</span>; ou a lista da pasta; ou o tipo de pasta <span class="ci-ui" data-key="KindMixed">Misto</span>. |
| Um padrão de exclusão corresponde | Os <span class="ci-ui" data-key="GlobalExcludePatterns">Padrões de exclusão globais</span> excluem `.git/ .vs/ .idea/ .vscode/ bin/ obj/ node_modules/ build/ dist/ out/ target/ coverage/ vendor/ .venv/ __pycache__/` e outros, além de ficheiros gerados e de bloqueio (`*.min.js`, `*.g.cs`, `*.Designer.cs`, `*.lock`, `package-lock.json`, `go.sum`, …). | Remova o padrão em Definições ou verifique os <span class="ci-ui" data-key="ExcludePatterns">Padrões de exclusão</span> da pasta. |
| `.gitignore` | Com <span class="ci-ui" data-key="RespectGitIgnore">Respeitar .gitignore</span> (ativado por predefinição), os ficheiros ignorados pelo Git não são indexados. Os ficheiros controlados pelo Git são indexados mesmo quando correspondem a `.gitignore`. | Desative a opção para a pasta se precisar dos ficheiros ignorados. |
| Demasiado grande | Os ficheiros maiores do que o <span class="ci-ui" data-key="MaxFileSizeKb">Tamanho máximo do ficheiro (KB)</span> efetivo (o da pasta ou, na falta deste, o do projeto ou, por fim, a predefinição do servidor de 256 MB; no máximo 4 GB) são ignorados e indicados: um diagnóstico de aviso *Skipped: … is larger than the maximum file size of …* e uma entrada em <span class="ci-ui" data-key="FileLimitsTitle">Ficheiros ignorados e limitados</span> na página da execução e no separador de qualidade do projeto. Um ficheiro que ultrapasse o limite é removido do índice na execução seguinte. | <span class="ci-ui">Aumentar para …</span> ao lado da pasta (um clique, registado na auditoria), ou os limites na página do projeto e em Definições. Consulte [Ficheiros grandes](../user-guide/large-files.md). |
| Um ficheiro com segredos | `.env` e `.env.*` (exceto modelos como `.env.example`), chaves e certificados (`.pem`, `.key`, `.pfx`, `.p12`, …), ficheiros de credenciais (`credentials.json`, `.npmrc`, `.pypirc`, `nuget.config`, `kubeconfig`, …), tudo o que estiver em `.ssh/ .gnupg/ .aws/ .azure/ .kube/ .m2/` e ficheiros de configuração com *secret* no nome **nunca** são indexados. | Não configurável, por conceção. |
| Binário ou gerado | *Skipped binary file.* (um byte NUL ou muitos caracteres de controlo no início) e *Skipped generated file.* (marcadores como `<auto-generated`, `@generated`, `Code generated by`, `DO NOT EDIT`) são diagnósticos de informação, listados com o respetivo motivo em <span class="ci-ui" data-key="FileLimitsTitle">Ficheiros ignorados e limitados</span>. O tipo é detetado pelo conteúdo, nunca pelo tamanho. | Não configurável. |
| Uma ligação simbólica | As ligações e os pontos de reanálise dentro de uma pasta não são seguidos. Os submódulos Git são ignorados. | Registe o destino da ligação ou o submódulo como uma pasta própria. |
| Ainda não indexado | O agendamento é <span class="ci-ui" data-key="IndexingModeManual">Manual</span> ou o intervalo seguinte ainda não chegou. | <span class="ci-ui" data-key="IndexNow">Indexar agora</span>. |

Os ficheiros de texto que não são UTF-8 válidos são lidos como Windows-1252 e listados com o motivo *Codificação*. Padrões em número excessivo ou inválidos são comunicados como
`Invalid pattern '<pattern>': <reason>`.

## A pesquisa semântica não encontra nada de novo {#semantic-search-finds-nothing-new}

Os embeddings são calculados depois de os ficheiros serem indexados. Os problemas nesta fase nunca fazem a execução falhar; a pesquisa por palavras-chave funciona e os fragmentos ficam
*pendentes*:

| Mensagem (diagnóstico ou notificação) | Causa | Solução |
|---|---|---|
| `Semantic search is disabled for this project (no embedding profile).` | O projeto não tem um perfil de embedding. | Escolha um perfil para o projeto. |
| `Embedding model unavailable: Model files for '<model>' are not installed. …` | O modelo nunca foi transferido ou foi eliminado. | Transfira-o em IA → Modelos e embeddings, ou com `contextindex models download <model>`. Os projetos são indexados novamente de forma automática após a transferência. |
| `Embedding failed: …` | O modelo falhou num lote (por exemplo, por falta de memória). | Leia a mensagem; reduza a restante carga; indexe novamente. |
| `<endpoint> is not reachable or the model '<model>' is not available: …` | Um servidor externo de embeddings (Ollama ou compatível com OpenAI) está indisponível. | Inicie-o ou altere o perfil. |
| <span class="ci-ui">Modelo de embedding '…' indisponível</span>: *A pesquisa semântica recorre à pesquisa por palavras-chave e os novos fragmentos não recebem embeddings.* | O mesmo, como notificação. | Como acima. |

Alterar o modelo ou perfil de um projeto volta a gerar os embeddings de todo o projeto na execução seguinte (<span class="ci-ui" data-key="EmbeddingProfileHint">Alterar o modelo volta a gerar os embeddings do
projeto na próxima execução de indexação.</span>); os vetores de modelos diferentes nunca são misturados.

## Fica em fila {#stays-queued}

| Causa | Como a reconhecer | Solução |
|---|---|---|
| Outro processo está a indexar o projeto | A CLI (`contextindex index`) ou outro anfitrião web com o mesmo diretório de dados detém o bloqueio do projeto. A execução aguarda e tenta novamente a cada 15 s (registo: `Project … is being indexed by another process; run … waits`). | Aguarde pelo outro processo ou pare-o. |
| Demasiadas execuções em simultâneo | Apenas um número limitado de projetos é indexado em paralelo (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`). | Aguarde ou aumente o limite. |
| A pasta `locks` não permite escrita | A execução aguarda indefinidamente, como se outro processo detivesse um bloqueio. | Conceda à conta acesso de escrita a `<data>/locks`. |

O bloqueio é um ficheiro por projeto em `<data>/locks`. O sistema operativo liberta-o quando um processo termina, pelo que um processo que falhe nunca
deixa um bloqueio obsoleto.

## Uma execução demora muito ou parece bloquear {#a-run-takes-very-long-or-seems-to-hang}

Não existe um limite de tempo para uma execução completa, mas as suas partes têm limites: um analisador para após 60 s por ficheiro
(`Analyzer '<id>' timed out after 60 s.`) e é colocado em pausa durante o resto da execução após 25 falhas consecutivas
(`Analyzer '<id>' is disabled for this run after repeated failures.`, apresentado como <span class="ci-ui" data-key="CircuitOpen">Em pausa (falhas repetidas)</span>);
os comandos Git param após 5 ou 30 minutos.

- **A primeira execução de um repositório grande** demora minutos (medido: cerca de 3 minutos para 5 500 ficheiros sem embeddings), mais o tempo de geração dos
  embeddings. As execuções posteriores leem apenas as alterações.
- **O limite de CPU**: a indexação utiliza, no máximo, o <span class="ci-ui" data-key="IndexingMaxCpuPercent">Limite de CPU da indexação</span> (por predefinição, 50 % das threads do processador,
  Administração → Definições). Aumente-o para uma indexação mais rápida numa máquina em que não trabalhe.
- **Soluções C# grandes**: o código C# muito grande é analisado apenas ao nível da sintaxe (`C# corpus too large for semantic analysis …`), o que é mais rápido.
- **Cancele** uma execução com <span class="ci-ui" data-key="CancelRun">Cancelar execução</span> no histórico de execuções; esta para no ficheiro seguinte.

## Faltam relações com um projeto ligado {#linked-project-relations}

Um plugin de análise pode criar relações para um projeto ligado. Quando não consegue, o diagnóstico da execução indica o motivo
([relações descartadas](../developer-guide/analyzers#dropped-relations)):

| Diagnóstico | Causa | Solução |
|---|---|---|
| <span class="ci-msg" data-key="Svc_RelationTargetProjectRejected">A relação foi ignorada porque o identificador «…» do projeto de destino é inválido ou o projeto não está ligado diretamente ao projeto de origem.</span> | O analisador indicou um projeto que não está ligado a este. | Ligue o projeto ou corrija o analisador. |
| <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissing">… relação(ões) descartada(s): a chave de destino não existe no projeto ligado.</span> <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissingBy">… relação(ões) de «…» descartada(s): a chave de destino não existe no projeto ligado.</span> | O projeto ligado não tem a chave ou ainda não está indexado. | Indexe o projeto ligado e depois novamente este. |

## Bases de dados {#databases}

| Mensagem | Causa | Solução |
|---|---|---|
| `SqliteException: SQLite Error 13: 'database or disk is full'.` | A unidade do diretório de dados está cheia. | Liberte espaço (as cópias de segurança antigas em `<data>/backups` nunca são eliminadas automaticamente). |
| `SQLite Error 5: 'database is locked'.` | Outro programa mantém o ficheiro da base de dados bloqueado (ferramenta de cópia de segurança, antivírus, cliente de sincronização). | Exclua o diretório de dados desses programas. |
| `The PostgreSQL knowledge database of project '<id>' is unavailable. It was not replaced by another database; check the database server and the connection profile.` | Não é possível aceder ao servidor PostgreSQL ou a ligação guardada está incorreta. | [As verificações da ligação PostgreSQL falham](./postgresql-connection). |
| `The PostgreSQL database of project '<id>' cannot be opened: no PostgreSQL connection profile is configured.` | A ligação em Ligações de base de dados foi removida. | Guarde-a novamente. |
| `Too many PostgreSQL project databases are in use at the same time; try again shortly (ContextIndex:Storage:PostgresMaxOpenDatabases).` | Todos os lugares disponíveis para bases de dados estiveram ocupados durante um minuto. | Tente novamente; aumente o limite dentro do [orçamento de ligações](../installation/postgresql#the-connection-budget). |
| `The knowledge database <db> has schema version <n>, written by a newer ContextIndex version; …` | A base de dados do projeto foi atualizada por uma versão mais recente. | Volte a utilizar a versão mais recente ou restaure a cópia de segurança. |
| `… needs an upgrade to version <n>. This process does not upgrade databases: start the web host or run 'contextindex migrate'.` | A CLI encontrou uma base de dados de projeto antiga. | Inicie o anfitrião web uma vez ou execute `contextindex migrate`. |

## A CLI: `contextindex index` {#the-cli-contextindex-index}

| Saída | Código de saída | Significado |
|---|---|---|
| `Indexing <id>...` e depois `<id>: Succeeded — …` | 0 | Concluído (`CompletedWithErrors` também termina com 0). |
| `<id>: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.` | 1 | O anfitrião web está a indexar o projeto neste momento; os restantes projetos continuam. |
| `<id>: Failed — …` ou `Cancelled` | 1 | Consulte a mensagem. |
| `error: No projects to index. Create one with 'contextindex projects add'.` | 2 | Nenhum projeto (ativado) neste diretório de dados: verifique `--data` / `ContextIndex__DataDirectory`. |
| `error: …` | 2 | Um erro de configuração ou de base de dados, por exemplo, um esquema antigo (execute `contextindex migrate`). |

As execuções da CLI aparecem no histórico de execuções da interface web, mas sem progresso em tempo real. Quando o anfitrião web arranca enquanto uma execução da CLI
ainda está em curso, marca essa execução como Interrompida.

## O modo Monitorizar não reage {#watch-mode-does-not-react}

- Apenas são monitorizadas as pastas com o modo Git Automático, Árvore de trabalho ou Apenas sistema de ficheiros; **as refs Git e os espelhos remotos nunca são monitorizados**
  (seguem o intervalo).
- As alterações em `.git/` e os ficheiros com extensões que não estão incluídas são ignorados.
- Uma pasta que não possa ser monitorizada é assinalada na página do projeto e gera uma notificação; consulte [abaixo](#watch-failed).
- As unidades de rede e os bind mounts do Docker em Windows e macOS podem não fornecer eventos de alteração. Utilize aí o modo Intervalo.

### Falha na monitorização de alterações {#watch-failed}

Uma pasta de um projeto em modo de monitorização que não possa ser monitorizada, ou cuja monitorização pare com um erro, já não passa despercebida (as versões
anteriores apenas escreviam o problema no registo e as alterações deixavam de ser indexadas sem qualquer indicação):

- A **página do projeto** apresenta o aviso <span class="ci-ui" data-key="WatchProblemTitle">As alterações não estão a ser monitorizadas.</span> com o motivo, por exemplo,
  <span class="ci-msg">A pasta '…' não pode ser monitorizada: foi atingido o limite de monitorizações de ficheiros do sistema operativo (Linux: aumente
  fs.inotify.max_user_watches e fs.inotify.max_user_instances). Até ser monitorizada, as alterações são indexadas com execuções manuais.</span>, ou
  <span class="ci-msg">A pasta '…' não pode ser monitorizada: …</span> e <span class="ci-msg">A monitorização de alterações da pasta '…'
  parou: …</span> com o erro do sistema operativo.
- A **notificação** <span class="ci-ui">Falha ao monitorizar as alterações de …</span> (tipo `indexing.watch_failed`, aviso, para os leitores do
  projeto): <span class="ci-ui">… O projeto está em modo de monitorização: inicie a indexação manualmente para incluir as alterações até a monitorização voltar a
  funcionar.</span> É resolvida automaticamente assim que a pasta voltar a ser monitorizada.
- Uma monitorização que tenha parado é configurada novamente no ciclo seguinte do agendador, pelo que um problema temporário se resolve por si.

Até lá, inicie execuções manualmente (<span class="ci-ui" data-key="IndexNow">Indexar agora</span>) ou altere o projeto para o modo *Intervalo*. Em **Linux**, a
causa habitual em repositórios grandes é o limite de inotify do kernel: cada pasta monitorizada precisa de uma monitorização e cada processo de monitorização precisa de uma
instância. Verifique e aumente os limites (como root):

```bash
sysctl fs.inotify.max_user_watches fs.inotify.max_user_instances      # the current values
sudo sysctl -w fs.inotify.max_user_watches=524288 fs.inotify.max_user_instances=512
printf 'fs.inotify.max_user_watches=524288\nfs.inotify.max_user_instances=512\n' | sudo tee /etc/sysctl.d/90-contextindex.conf
```

Os limites são contabilizados por utilizador, pelo que o utilizador do serviço e os restantes programas do mesmo utilizador (IDEs, ferramentas de sincronização de ficheiros) os partilham. Num contentor,
são os limites do anfitrião.

## Um índice desatualizado {#a-stale-index}

<span class="ci-ui">O índice de … está desatualizado</span>: nenhuma execução concluída com êxito há mais de 72 horas (configurável) num projeto que não esteja em modo
Manual. A faixa <span class="ci-ui">… pode estar desatualizado</span> significa que as origens foram alteradas após a última indexação concluída com êxito. Consulte as
últimas execuções do projeto para conhecer o motivo.

## Páginas relacionadas {#related-pages}

- [Tarefas de indexação](../user-guide/indexing-jobs)
- [Projetos](../user-guide/projects)
- [Definições](../administration/settings)
- [A GPU não é utilizada](./gpu-not-used), [As verificações da ligação PostgreSQL falham](./postgresql-connection)
