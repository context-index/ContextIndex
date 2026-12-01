---
title: "contextindex projects"
description: "Criar, mostrar, atualizar e remover projetos a partir da linha de comandos: a especificação de pastas e a deteção do respetivo tipo, pastas, ligações, agendamentos, mensagens de validação e exemplos."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex projects` gere projetos sem a aplicação web: para configurações por script, contentores e servidores sem navegador. Tem
todas as definições das páginas de projeto: nome, descrição, agendamento, estado de ativação, pastas com as respetivas regras de ficheiros, ligações, o modelo
de embedding e a base de dados do projeto. Localmente, trabalha sobre o diretório de dados (uma aplicação web em execução é informada da alteração de imediato); com
`--server`, usa a HTTP API ([Modo remoto](./remote-mode.md)).

```text
contextindex projects list | show <id> | stats <id>
contextindex projects add <id> [--name <name>] [--description <text>] [--schedule Manual|Interval|Watch|Inherit] [--interval-minutes <n>]
                         [--folder <spec> ...] [--storage sqlite|postgresql|shared] [--embedding-model <id>] [--index]
contextindex projects update <id> [--name …] [--description …] [--schedule …] [--interval-minutes …] [--enabled true|false]
                         [--embedding-profile <id>|default] [--embedding-model <id>]
contextindex projects enable <id> | disable <id> | remove <id>
contextindex projects folders list|add|update|remove …    contextindex projects links list|add|remove …
contextindex projects git <id> | structure <id>            contextindex projects embedding … | storage …   (remote)
```

`contextindex projects` sem subcomando equivale a `projects list`. Todos os subcomandos com as respetivas opções:
[referência de comandos](./reference.mdx#projects).

## projects list {#projects-list}

Apresenta todos os projetos com as respetivas pastas:

```text
shop  Shop system  (enabled, Inherit)
    - docs: /srv/sources/shop-system [Mixed, git Auto]
    - mirror:  [Mixed, git RemoteMirror main, remote https://git.example.org/platform.git]
```

Linha 1: id, nome, `enabled` ou `disabled` e o agendamento (`Inherit`, `Manual`, `Interval` ou `Watch`). Cada pasta: nome, caminho,
tipo (`Documentation`, `Code`, `Mixed`), modo Git (`Auto`, `WorkingTree`, `Ref`, `RemoteMirror`, `None`), a referência, quando definida,
e, para um espelho remoto, o respetivo URL remoto. Sem projetos: sem saída, código de saída `0`.

## projects add {#projects-add}

Cria um projeto no armazenamento de projetos predefinido da instalação (*Administração → Base de dados*).

| Argumento / opção | Predefinição | Efeito |
|---|---|---|
| `<id>` | obrigatório | O id do projeto: 1–63 letras minúsculas, dígitos, `-` ou `_`, começando por uma letra ou um dígito. As maiúsculas são convertidas em minúsculas (`Shop` torna-se `shop`). Não pode ser alterado posteriormente. |
| `--name <name>` | o id | O nome a apresentar, com 1–120 caracteres. |
| `--schedule <mode>` | `Inherit` | `Inherit` (o agendamento predefinido nas definições), `Manual`, `Interval` ou `Watch`. Não distingue maiúsculas de minúsculas; um valor desconhecido torna-se `Inherit` sem qualquer mensagem. Com `Interval`, o intervalo é o intervalo predefinido nas definições; altere-o na aplicação web. |
| `--folder <spec>` | nenhuma | Uma pasta de origem; repita a opção para adicionar mais pastas (no máximo 64). Pode criar um projeto sem pastas e completá-lo na aplicação web. |

### A especificação da pasta {#the-folder-specification}

```text
name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
```

| Parte | Predefinição | Significado |
|---|---|---|
| `name=path` | obrigatória, em primeiro lugar | O nome da pasta (1–63 letras minúsculas, dígitos, `-` ou `_`, único no projeto; as maiúsculas são convertidas em minúsculas) e o respetivo caminho **absoluto** tal como é visto por esta máquina (ou pelo contentor). Para um espelho remoto, deixe o caminho vazio: `mirror=`. |
| `kind=` | a partir dos ficheiros, ver abaixo | `documentation`, `code` ou `mixed`. |
| `ref=` | – | Uma branch, tag ou commit: indexa essa referência a partir dos objetos Git (modo Git `Ref`), nunca a árvore de trabalho. |
| `remote=` | – | Um URL de repositório remoto (`https://`, `ssh://` ou `git@host:path`, sem credenciais): o ContextIndex mantém um espelho privado no diretório de dados e indexa a referência (modo Git `RemoteMirror`). Requer um `ref=` (antes ou depois desta parte). |
| `scope=` | `local` | `local` ou `approved`. As origens aprovadas são as que os agentes recebem com `approvedOnly=true`. |
| `git=` | deduzido, ver abaixo | O modo Git explícito: `Auto`, `WorkingTree`, `Ref`, `RemoteMirror` ou `None` (sistema de ficheiros simples, mesmo dentro de um repositório). |

As partes são separadas por `;`, os espaços em redor são removidos e os valores não distinguem maiúsculas de minúsculas (exceto nomes, caminhos, referências e
URLs). `name=path` vem em primeiro lugar; **as outras partes podem surgir em qualquer ordem**, cada uma no máximo uma vez. O modo Git é deduzido das partes, não
da sua ordem:

1. `git=`, quando indicado;
2. caso contrário, `RemoteMirror`, quando existe um `remote=`;
3. caso contrário, `Ref`, quando existe um `ref=`;
4. caso contrário, `Auto`.

Assim, `ref=main;remote=<url>` e `remote=<url>;ref=main` correspondem ao mesmo espelho remoto. (As versões anteriores aplicavam as partes da esquerda para a
direita, e a última das partes `ref=` e `remote=` determinava o modo.) Os padrões de inclusão e exclusão, o tamanho máximo dos ficheiros e o tratamento de `.gitignore`
mantêm as respetivas predefinições; altere-os na aplicação web.

Em caso de sucesso: <span class="ci-msg">Project '&lt;id&gt;' created with &lt;n&gt; folder(s).</span> O projeto ainda não está indexado: execute
[`contextindex index <id>`](./index-command.md) ou deixe que o respetivo agendamento o faça na aplicação web.

### O tipo de pasta {#the-folder-kind}

O tipo decide que ficheiros são indexados: uma pasta de documentação indexa as extensões de documentação (e `.sql`), uma pasta de código as
extensões de código (e os ficheiros README), uma pasta mista ambas. Sem `kind=`, a CLI analisa a pasta (até 5000 ficheiros, ignorando as
pastas ocultas, `node_modules`, `bin`, `obj`, `build` e semelhantes) e escolhe:

| Encontrado | Tipo |
|---|---|
| Sobretudo ficheiros de código (ficheiros de documentação abaixo de 20 %) | `code` |
| Sobretudo ficheiros de documentação (ficheiros de código abaixo de 20 %) | `documentation` |
| Uma parte real de ambos, ou de nenhum | `mixed` |
| Um espelho remoto (`remote=`) | `mixed` |

Indica o que escolheu na saída de erro padrão, por exemplo <span class="ci-msg">note: Folder 'src': kind=code (412 code files, 9
documentation files; add ;kind=... to choose).</span> Uma pasta que não pode ser lida nesta máquina (por exemplo, um caminho do servidor no modo
remoto) precisa de `kind=`: <span class="ci-msg">error: Folder 'docs': '/srv/docs' cannot be read here to choose its kind; add ;kind=code,
;kind=documentation or ;kind=mixed.</span>

### Mensagens de validação {#validation-messages}

Os erros de validação começam com <span class="ci-msg">error: Validation failed:</span>, seguido de pares `field: message`, separados por
`;`. Código de saída `2`.

| Mensagem | Causa |
|---|---|
| <span class="ci-msg">Id: Use 1-63 lowercase letters, digits, '-' or '_' (starting with a letter or digit).</span> | O id contém espaços ou outros caracteres, começa por `-` ou `_`, ou é demasiado longo. |
| <span class="ci-msg">Id: A project with id '&lt;id&gt;' already exists.</span> | O id já está em uso. |
| <span class="ci-msg">Name: A name of 1-120 characters is required.</span> | `--name` está vazio ou é demasiado longo. |
| <span class="ci-msg">Folders: A project can have at most 64 source folders.</span> | Demasiadas opções `--folder`. |
| <span class="ci-msg">Folders: Folder name '&lt;name&gt;' is used twice.</span> | Duas pastas com o mesmo nome. |
| <span class="ci-msg">Folders: The folder '&lt;path&gt;' is configured more than once with the same mode.</span> | O mesmo caminho indicado duas vezes com o mesmo modo Git e a mesma referência. |
| <span class="ci-msg">Folders[&lt;name&gt;].Name: Use 1-63 lowercase letters, digits, '-' or '_'.</span> | Nome de pasta inválido. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The path must be absolute (as seen by the server).</span> | Um caminho relativo, como `./docs`. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The folder does not exist or is not accessible to the server.</span> | Caminho incorreto ou falta de permissões para o utilizador que executa a CLI. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required when indexing a Git ref.</span> | `git=Ref` sem `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required for remote mirrors.</span> | `remote=` sem `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: The Git ref contains unsupported characters.</span> | Uma referência que começa por `-`, contém `..` ou outra forma insegura. |
| <span class="ci-msg">Folders[&lt;name&gt;].RemoteUrl: A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required.</span> | Um URL não suportado ou que contém uma palavra-passe. |

Outros erros:

| Mensagem | Causa |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects add &lt;id&gt; [--name &lt;text&gt;] …</span> | Falta o id. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;' must start with name=path (name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode]).</span> | A primeira parte de um valor de `--folder` não tem `=` ou não tem nome. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;part&gt;' must look like key=value (…).</span> | Uma parte posterior sem `=` ou sem valor (as versões anteriores terminavam com erro neste ponto). |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;key&gt;=' is given twice.</span> | Uma parte aparece duas vezes. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': unknown part '&lt;key&gt;='. Use kind=, ref=, remote=, scope= or git= (…).</span> | Uma parte escrita incorretamente. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;value&gt;' is not a valid kind= value. Use one of: documentation, code, mixed.</span> | Um valor de `kind=` desconhecido; o mesmo aplica-se a `scope=` (`local, approved`) e a `git=` (`Auto, WorkingTree, Ref, RemoteMirror, None`). |
| Uma mensagem da política de origens, por exemplo <span class="ci-msg">Network (UNC) paths are only accepted under an explicitly allowed UNC root. …</span> | O caminho está fora das raízes de origem permitidas (`ContextIndex__AllowedSourceRoots__*`), é um caminho de dispositivo, uma ligação quebrada ou o próprio diretório de dados, ou o anfitrião remoto não é permitido (`ContextIndex__Git__AllowedRemoteHosts__*`). A mensagem indica a entrada de configuração que o permitiria. Consulte [Reforço da segurança](../administration/security-hardening.md). |

## projects remove {#projects-remove}

```text
contextindex projects remove <id>
```

Elimina o projeto e os dados do respetivo índice e remove-o das permissões, dos âmbitos das chaves de API, das ligações de projetos, das execuções e do diagnóstico. A
base de dados do projeto é **retirada de serviço**, não eliminada: o ficheiro ou a base de dados PostgreSQL é mantido até que um administrador o remova em
*Administração → Ligações de base de dados*. **Os ficheiros de origem e os repositórios nunca são alterados.** Saída:
<span class="ci-msg">Removed (index data deleted; source files untouched).</span> Tal como a interface web, pergunta primeiro
(<span class="ci-msg">Delete project '&lt;id&gt;' and its index data (the source files stay)? [y/N]</span>); os scripts sem um terminal
acrescentam `--yes`. A eliminação é registada no registo de auditoria.

| Mensagem | Causa |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects remove &lt;id&gt;</span> | Falta o id. |
| <span class="ci-msg">error: Delete project '&lt;id&gt;' and its index data (the source files stay)? Repeat with --yes to confirm (no terminal to ask on).</span> | Sem terminal e sem `--yes`. |
| <span class="ci-msg">error: Project '&lt;id&gt;' was not found.</span> | Id incorreto. |

## Exemplos {#examples}

bash:

```bash
contextindex projects add shop --name "Shop system" \
  --folder "docs=/srv/sources/shop/docs;kind=documentation" \
  --folder "api=/srv/sources/shop/src;kind=code;ref=main;scope=approved"
contextindex projects add platform --schedule Interval \
  --folder "mirror=;kind=mixed;ref=main;remote=https://git.example.org/platform.git"
contextindex projects list
contextindex projects update shop --description "Shop system: docs and API" --schedule Watch
contextindex projects folders update shop api --exclude "**/generated/**"
contextindex projects remove shop --yes
```

PowerShell (acento grave para quebras de linha):

```powershell
contextindex projects add shop --name "Shop system" `
  --folder "docs=C:\Sources\shop\docs;kind=documentation" `
  --folder "api=C:\Sources\shop\src;kind=code;ref=main;scope=approved"
```

Docker (caminhos tal como estão montados no contentor):

```bash
docker compose exec contextindex contextindex projects add shop --folder "docs=/sources/shop;kind=mixed"
```

## Páginas relacionadas {#related-pages}

- [Projetos](../user-guide/projects.mdx) no guia do utilizador: todas as definições de projeto.
- [contextindex index](./index-command.md).
- [Referência da CLI](./index.md): configuração e códigos de saída.
