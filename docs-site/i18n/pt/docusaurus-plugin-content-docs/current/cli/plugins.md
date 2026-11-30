---
title: "contextindex plugins"
description: "Listar, instalar, atualizar e desinstalar pacotes de plugins a partir da linha de comandos, com a mesma validação, política de assinaturas e registo de auditoria de Administração → Plugins."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex plugins` executa as operações de pacotes de *Administração → Plugins* para operadores com acesso ao servidor: a
mesma validação, a mesma política de assinaturas e o mesmo registo de auditoria. É útil quando os pacotes são implementados por scripts ou quando
não se pretende carregar ficheiros através do navegador.

```text
contextindex plugins [list]
contextindex plugins install <package.cipkg>
contextindex plugins uninstall <plugin-id>
```

Qualquer outro subcomando, ou a falta de um argumento, apresenta <span class="ci-msg">error: Usage: contextindex plugins list | install
&lt;package.cipkg&gt; | uninstall &lt;plugin-id&gt;</span> (código de saída `2`).

:::danger[Os plugins são executados com as permissões do ContextIndex]

O ContextIndex só aceita extensões assinadas pelo ContextIndex. Um administrador verifica as permissões pedidas e aprova a instalação ou a atualização antes de a extensão ser executada. As extensões sem assinatura só são permitidas no ambiente `Development`.

:::

## plugins list {#plugins-list}

```text
Plugin loading: enabled; directory: /srv/contextindex/plugins
Installation id: fc535d39-c8b6-4e56-88a7-157cc5ab74f3
acme.proto  1.2.0  not-approved  publisher: trusted ContextIndex  acme.proto/Acme.Proto.dll
```

- Linha 1: indica se o carregamento de plugins está ativado. Quando não está, a linha mostra a variável que o ativa. Segue-se o diretório de plugins.
- `Installation id`: o identificador desta instalação, ao qual os plugins licenciados estão associados.
- Uma linha por pacote de plugin: identificador do plugin, versão, **estado**, verificação do editor e caminho no diretório de plugins.
- Sem pacotes: <span class="ci-msg">No plugins installed.</span>

| Estado | Significado |
|---|---|
| `blocked-by-configuration` | O carregamento de plugins está desativado (`ContextIndex:Plugins:Enabled = false`). |
| `not-approved` | Instalado, a aguardar a aprovação de um administrador. |
| `changed` | Um ficheiro difere do que foi aprovado: reveja e aprove novamente. |
| `approved` | Aprovado, mas ainda não carregado. |
| `active` | Carregado e em execução. |
| `failed` | O carregamento ou o registo falhou; a aplicação web mostra o motivo. |
| `requires-restart` | A ativação ou desativação produz efeito após um reinício. |
| `update-available` | Está instalada uma nova versão; a versão ativa continua em execução até a nova versão ser aprovada. |

| Editor | Significado |
|---|---|
| `trusted <publisher>` | Assinado com uma chave de editor fidedigna. |
| `untrusted` | Assinado, mas com uma chave em que esta instalação não confia. |
| `unsigned` | Sem assinatura. |
| `invalid` | A assinatura não corresponde ao pacote. |
| `no manifest` | Não é um pacote com manifesto (por exemplo, um assembly avulso). |

## plugins install {#plugins-install}

Instala um pacote `.cipkg` ou **atualiza** um plugin instalado para a versão do pacote.

| Argumento / opção | Efeito |
|---|---|
| `<package.cipkg>` | Caminho do ficheiro do pacote (os caminhos relativos são resolvidos em relação à pasta atual). |

O pacote é verificado exatamente como um carregamento na aplicação web: limite de tamanho, manifesto, SHA-256 de cada ficheiro face ao manifesto,
um único assembly de plugin na raiz do pacote com um identificador constante que corresponde ao manifesto, compatibilidade com este ContextIndex e
assinatura do editor. Em seguida, os ficheiros são movidos para `<plugins>/<plugin-id>/`. Uma aplicação web em execução mostra o pacote imediatamente, sem
reiniciar.

Saída em caso de êxito:

```text
installed: acme.proto 1.2.0
Publisher: trusted 'ContextIndex', key 1a2b …
SHA-256: 3f…
Acme Proto 1.2.0 was installed. Review and approve it to activate it.
Approve it under Administration → Plugins; it runs only after the approval.
```

A primeira palavra indica o resultado: `installed`, `updated` (com `(was <version>)`) ou `unchanged`
(<span class="ci-msg">This exact package is already installed.</span>). Numa atualização de um plugin ativo, a mensagem é
<span class="ci-msg">Version &lt;new&gt; was installed. Version &lt;old&gt; stays active until you approve the update; approving switches
without a restart.</span> Seguem-se os avisos em stderr, por exemplo <span class="ci-msg">warning: Another copy of this plugin is in the
plugins directory (&lt;path&gt;); remove it so that only one version can be approved.</span>

### Erros de instalação {#install-errors}

Todos com código de saída `2`; um pacote rejeitado é registado no registo de auditoria.

| Mensagem | Causa e solução |
|---|---|
| <span class="ci-msg">error: '&lt;path&gt;' does not exist.</span> | Caminho de ficheiro incorreto. |
| <span class="ci-msg">… The package signature is invalid - the package was modified after it was signed or the signature is damaged: …</span> | O pacote foi alterado ou está danificado. Obtenha-o novamente junto do editor. |
| <span class="ci-msg">… The plugin is not compatible with this ContextIndex: …</span> | O plugin necessita de outra versão da API de plugins ou do ContextIndex. |
| <span class="ci-msg">… The package is empty.</span> / <span class="ci-msg">The package is larger than &lt;n&gt; MB (ContextIndex:Plugins:MaxPackageSizeMegabytes).</span> | Um ficheiro danificado ou demasiado grande. |
| <span class="ci-msg">… The manifest lists '&lt;file&gt;', which is not in the package.</span>, <span class="ci-msg">'&lt;file&gt;' does not match the SHA-256 in the manifest.</span>, <span class="ci-msg">'&lt;file&gt;' is in the package but not listed in the manifest's files.</span> | O pacote não corresponde ao respetivo manifesto. |
| <span class="ci-msg">… The package contains no assembly with a public IContextIndexPlugin implementation.</span> e as restantes verificações de assemblies | Não é um pacote de plugin válido; contacte o editor. |
| <span class="ci-msg">… The folder for this plugin id already exists in the plugins directory and does not contain this plugin. Remove it first.</span> | Uma pasta alheia com o identificador do plugin está a impedir a instalação. |

## plugins uninstall {#plugins-uninstall}

Revoga as aprovações do plugin, desativa-o e move a respetiva pasta para fora do diretório de plugins. A licença e os dados protegidos são
mantidos, pelo que a reinstalação restaura um plugin licenciado.

| Saída | Significado |
|---|---|
| <span class="ci-msg">The plugin was removed and deactivated without a restart. Its license and protected data are kept.</span> | Concluído. |
| <span class="ci-msg">The plugin was removed. It contributes source connectors or embedding providers and stays active until ContextIndex is restarted.</span> | Reinicie a aplicação web para o descarregar da memória. |

| Erro (código de saída `2`) | Causa |
|---|---|
| <span class="ci-msg">error: No installed plugin has this id.</span> | Identificador incorreto; `plugins list` mostra os identificadores. |
| <span class="ci-msg">error: This plugin lies directly in the plugins directory (not in its own folder); remove its files manually.</span> | Um plugin copiado manualmente para a raiz do diretório. |
| <span class="ci-msg">error: The folder '&lt;folder&gt;' also contains other plugins (&lt;path&gt;); remove the files manually.</span> | Vários plugins partilham uma pasta. |

## Permissões e credenciais {#permissions-and-credentials}

As permissões que um plugin declara (API de plugins 1.6: hosts de rede, pontos de extremidade de rede, credenciais, capacidades sensíveis), com as
mesmas verificações e o mesmo registo de auditoria que *Administração → Plugins* ([Permissões](../administration/plugins.mdx#permissions)). São
executadas localmente sobre o diretório de dados ou, com `--server`, contra um servidor em execução.

```text
contextindex plugins permissions [plugin-id] [--json]
contextindex plugins permission-grant <plugin-id> <permission-id[,permission-id…]|all> [--address <url>|network:@<name>=<url>,…]
contextindex plugins permission-deny <plugin-id> <permission-id[,permission-id…]|all> [--yes]
contextindex plugins credential-set <plugin-id> <name>
contextindex plugins credential-remove <plugin-id> <name> [--yes]
contextindex plugins approve <plugin-id> --grant <ids|all> [--deny <ids>] [--address <url>]
```

| Comando | O que faz |
|---|---|
| `permissions` | Um bloco por plugin: o resumo (`none`, `granted`, `limited`, `pending`, `denied`) e, em seguida, uma linha por permissão com o estado, o id (`network:<host>`, `network:@<endpoint>`, `credential:<name>`, `capability:<name>`), os esquemas e portas ou o endereço do ponto de extremidade, se existe um valor guardado para uma credencial (nunca o valor) e a finalidade. |
| `permission-grant` | Concede permissões; um ponto de extremidade de rede precisa do respetivo endereço (`--address http://search.internal:8080`; execute-o novamente com outro endereço para o mudar). Um plugin cujas permissões obrigatórias estejam agora todas concedidas é ativado se estiver aprovado. |
| `permission-deny` | Recusa permissões (pede confirmação primeiro); uma permissão obrigatória recusada mantém o plugin desativado. |
| `credential-set` | Introduz ou substitui uma credencial: o valor vem de um pedido interativo (sem eco) ou de `CONTEXTINDEX_SECRET`, é cifrado no servidor e nunca é impresso. |
| `credential-remove` | Remove uma credencial guardada (pede confirmação primeiro). |
| `approve --grant/--deny/--address` | Decide as permissões em conjunto com a aprovação; cada permissão pendente precisa de uma decisão. |

Os erros são apresentados como `error: …` com um código de saída diferente de zero, por exemplo `error: Grant or deny every permission the plugin asks for: …`
ou `error: Enter the address of network:@search (Search service) to grant it.` Consulte [Extensões](../administration/plugins).

## Licenças e lugares {#licenses-and-seats}

As ações de licença de *Administração → Plugins* ([Licenças](../administration/plugins.mdx#licenses)), com as mesmas verificações e o mesmo
registo de auditoria (o ator é `cli:<utilizador do sistema operativo>`). São executadas localmente sobre o diretório de dados ou, com
`--server`, num servidor em execução ([referência da CLI](./reference.mdx#plugins)). Os lugares são ativados online: a máquina que ativa precisa
de uma ligação à Internet (no modo remoto, o servidor).

```text
contextindex plugins licenses
contextindex plugins license <plugin-id> [--json]
contextindex plugins license-set <plugin-id> <license.cilic>
contextindex plugins license-remove <plugin-id>
contextindex plugins license-settings [--warning-days n] [--email-rule any-administrator|specific-user] [--user <user-id>]
contextindex plugins seat-activate-online <plugin-id> --email <e-mail> [--seat n]
contextindex plugins seat-transfer <plugin-id> --email <e-mail>
contextindex plugins seat-deactivate <plugin-id> --out <file.ciseatrcpt> [--certificate <id>] [--reason <text>] [--online | --no-online] [--yes]
contextindex plugins seat-receipt <plugin-id> <receipt-id> --out <file.ciseatrcpt>
# Offline activation only (ContextIndex:Plugins:Licensing:AllowOfflineActivation and a license issued for offline use):
contextindex plugins seat-claim <plugin-id> <seat>
contextindex plugins seat-request <plugin-id> --email <e-mail> --out <file.ciseatreq> [--seat n] [--replaces <receipt.ciseatrcpt>]
contextindex plugins seat-import <plugin-id> <seat.ciseat>
```

| Comando | O que faz |
|---|---|
| `licenses` | Uma linha por licença instalada: plugin, estado (`valid`, `expiring-soon`, `grace`, `expired`, `seat-not-activated`, `email-mismatch`, `hardware-changed`, …), identificador da licença, titular, expiração com os dias restantes, lugares e o lugar desta instalação. |
| `license` | Uma licença: estado e motivo, vigência, e-mail do cliente e se corresponde a uma conta (`MISMATCH: …` com o motivo), plugins, linhagem, como os lugares são ativados, lugares, este lugar, a associação ao hardware (`HARDWARE CHANGED` quando o lugar está associado a outro hardware), certificados e recibos. `--json` imprime o mesmo documento que a API HTTP. |
| `license-set` | Instala, substitui ou **renova** uma licença; uma renovação aplica-se sem reinstalar o plugin. |
| `license-settings` | Mostra ou altera o aviso de expiração (dias) e a regra de correspondência de e-mails; mostra se a ativação sem ligação é permitida neste servidor (uma definição do servidor que não é alterada aqui). |
| `seat-activate-online` | Ativa um lugar através do serviço de licenças indicado na licença (um lugar reservado, com `--seat`): o pedido contém apenas hashes dos componentes de hardware desta máquina; o certificado de lugar é verificado e importado. Sem ligação: `error: No connection to the license service …` após as novas tentativas. |
| `seat-transfer` | Transfere online para esta máquina o lugar desta instalação que está associado a outro hardware (`hardware-changed`); o editor limita as transferências por período. |
| `seat-deactivate` | Liberta o lugar desta máquina (pede confirmação primeiro; `--yes` para scripts), escreve o recibo assinado e comunica-o ao serviço de licenças quando a licença indica um (`--no-online`: não comunica). |
| `seat-receipt` | Volta a escrever um recibo criado anteriormente. |
| `seat-claim`, `seat-request`, `seat-import` | Apenas ativação sem ligação, mediante acordo com o editor: ativam localmente um lugar reservado, escrevem um pedido de ativação assinado com a chave da instalação (`--replaces` anexa o recibo de um lugar libertado) e importam o certificado de lugar. Caso contrário, são recusados: `error: Offline activation is switched off on this server: …`. |

Os erros (nenhuma licença, um e-mail sem conta, um certificado para outra instalação, uma recusa do serviço de licenças com o respetivo código)
são apresentados como `error: …` com um código de saída diferente de zero.

## Exemplos {#examples}

```bash
contextindex plugins install ./acme-proto-1.2.0.cipkg
contextindex plugins list
contextindex plugins uninstall acme.proto
```

PowerShell:

```powershell
contextindex plugins install .\acme-proto-1.2.0.cipkg
```

## Páginas relacionadas {#related-pages}

- [Plugins](../administration/plugins.mdx)
- [Referência da CLI](./index.md).