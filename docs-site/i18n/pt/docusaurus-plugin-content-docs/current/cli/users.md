---
title: "Utilizadores: setup-admin, setup-token, reset-password, reset-sign-in-methods, unlock"
description: "Crie o primeiro administrador sem um navegador, emita um novo token de configuração, reponha uma palavra-passe esquecida ou métodos de início de sessão perdidos e remova um bloqueio de início de sessão a partir da linha de comandos."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Estes comandos gerem contas locais com acesso direto ao diretório de dados: para instalações sem interface gráfica, configurações por scripts e
para o dia em que um administrador fica sem acesso. Destinam-se a **contas locais** (nome de utilizador e palavra-passe); os utilizadores que iniciam sessão com
o SSO da empresa são geridos pelo fornecedor de identidade.

```text
contextindex setup-admin [user] [--display-name <name>] [--email <address>]
contextindex setup-token [--new]
contextindex reset-password <user>
contextindex reset-sign-in-methods <user>
contextindex unlock <user>
```

`reset-password`, `unlock` e `reset-sign-in-methods` existem também como comandos `users …` ([referência de comandos](./reference.mdx#users)), que
funcionam igualmente com um servidor em execução.

Como todos os comandos, aceitam `--data <folder>` para indicar o diretório de dados ([Referência da CLI](./index.md)). Execute-os com a conta que
executa o anfitrião web, usando o respetivo diretório de dados: caso contrário, alteram outra instalação, possivelmente vazia.

## Palavras-passe {#passwords}

`setup-admin` e `reset-password` obtêm a palavra-passe da variável de ambiente **`CONTEXTINDEX_ADMIN_PASSWORD`** quando esta está
definida; caso contrário, pedem-na no terminal sem a apresentar (Backspace funciona, Enter termina a introdução).

- Pedidos de introdução: <span class="ci-msg">Administrator password (min. 12 characters):</span> e <span class="ci-msg">New password (min. 12
  characters):</span>. A palavra-passe é pedida **uma vez**; não há confirmação, por isso escreva com cuidado.
- Quando a entrada é redirecionada (um script, um pipe, `docker compose exec -T`), não há pedido de introdução e o comando termina com
  <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span>
- As regras da palavra-passe são as mesmas da aplicação web: pelo menos **12 caracteres** com pelo menos **4 caracteres diferentes**; não
  são exigidas classes de caracteres. Pode usar uma frase-passe longa.

:::warning[Mantenha a palavra-passe fora do histórico e dos registos]

Uma variável de ambiente definida na linha de comandos fica no histórico da shell. Prefira o pedido de introdução em sessões interativas; nos scripts,
leia o valor de um cofre de segredos e remova a variável depois.

:::

## setup-admin {#setup-admin}

Cria o **primeiro administrador** de uma instalação que ainda não tem utilizadores: a mesma conta criada no passo da conta da
[configuração inicial](../getting-started/first-run-setup).

| Argumento / opção | Predefinição | Efeito |
|---|---|---|
| `user` | `admin` | O nome de utilizador do administrador. |
| `--display-name <name>` | o nome de utilizador | O nome apresentado na interface. |
| `--email <address>` | nenhum | Endereço de e-mail opcional. Quando indicado, é guardado como confirmado. |

Em caso de êxito: <span class="ci-msg">Administrator '&lt;user&gt;' created.</span> (e a linha de registo
<span class="ci-msg">First-run setup completed: administrator '&lt;user&gt;' created</span>), seguido dos **10
códigos de recuperação** do administrador, apresentados apenas desta vez:

```text
Administrator 'admin' created.

Recovery codes (shown only now - save them somewhere safe, e.g. a password manager or a printout):

   1. k7m2q-xr4td
   2. …
  10. …

If you forget your password, you can reset it only with one of these codes (each works once; sign-in page:
'Use a recovery code'), by another administrator, or on the server with 'contextindex reset-password'.
A reset link by e-mail exists only when e-mail (SMTP) is set up under Administration > Notifications.
```

Depois, a aplicação web apresenta a página de início de sessão em vez da página de configuração; o token de configuração deixa de ser necessário. Nos scripts, guarde os códigos
no seu cofre de segredos em vez de num registo de compilação.

:::info[O que a configuração no navegador também teria pedido]

`setup-admin` cria apenas a conta. As outras opções da configuração inicial mantêm as predefinições: a base de dados é a que a CLI
[usa sempre](./index.md#the-database) (definida pela configuração; senão, guardada em `database.json`; senão, SQLite no diretório de dados), e as restantes definições são
alteradas mais tarde em *Administração*. Para usar PostgreSQL desde o início, defina `ContextIndex__Database__Provider` e
`ContextIndex__Database__ConnectionString` tanto para a CLI como para a aplicação web antes de executar `setup-admin`.

:::

| Mensagem | Código de saída | Causa e solução |
|---|---|---|
| <span class="ci-msg">error: An administrator already exists.</span> | `2` | A instalação já tem utilizadores. Inicie sessão ou use `reset-password`. |
| <span class="ci-msg">error: Validation failed: password: Passwords must be at least 12 characters.</span> | `2` | Palavra-passe demasiado curta. As outras regras da palavra-passe são comunicadas da mesma forma, por exemplo <span class="ci-msg">Passwords must use at least 4 different characters.</span> |
| <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span> | `2` | Não há terminal para o pedido de introdução. |

Docker, sem terminal:

```bash
docker compose exec -T -e CONTEXTINDEX_ADMIN_PASSWORD='<password>' contextindex contextindex setup-admin admin
```

Com terminal (pede a palavra-passe):

```bash
docker compose exec contextindex contextindex setup-admin admin --display-name "Ada Admin" --email ada@example.org
```

## setup-token {#setup-token}

Apresenta ou renova o **token de configuração** de utilização única de uma instalação nova ([Configuração inicial](../getting-started/first-run-setup#the-setup-token)).
Útil quando o token no registo expirou ou o registo não está acessível.

| Comando | Efeito |
|---|---|
| `contextindex setup-token` | Indica se um token é válido: <span class="ci-msg">A setup token is valid until ….</span>, <span class="ci-msg">The last setup token has expired.</span> ou <span class="ci-msg">No setup token has been issued yet.</span>, e onde o servidor o apresenta. Apenas o hash é guardado, pelo que o próprio token não pode voltar a ser apresentado. |
| `contextindex setup-token --new` | Emite um novo token e apresenta-o no mesmo painel emoldurado que o servidor (com o endereço de configuração quando `ContextIndex:PublicBaseUrl` está definido). O token anterior deixa de funcionar. Registado na auditoria como `setup.token-issued` (nunca o valor). |

```bash
sudo -u contextindex contextindex setup-token --new --data /var/lib/contextindex   # Linux service
docker compose exec contextindex contextindex setup-token --new                    # Docker
```

| Mensagem | Código de saída | Causa |
|---|---|---|
| <span class="ci-msg">error: Setup is complete: an administrator exists, so no setup token is needed or accepted.</span> | `2` | A configuração está concluída; inicie sessão. |

## reset-password {#reset-password}

Define uma nova palavra-passe para um utilizador local, **remove um bloqueio** e repõe o contador de tentativas falhadas de início de sessão. As sessões existentes do utilizador são
terminadas (o carimbo de segurança muda), e a reposição fica registada no registo de auditoria (`user.password-reset`, autor `cli`).

Saída: <span class="ci-msg">Password reset; the account is unlocked and existing sessions are signed out.</span> Para uma conta local,
também <span class="ci-msg">At the next sign-in the user saves a new set of recovery codes (the old ones no longer work).</span> Os segundos
fatores e as chaves de acesso mantêm-se; consulte [reset-sign-in-methods](#reset-sign-in-methods).

| Mensagem | Código de saída | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-password &lt;user&gt;</span> | `2` | Falta o nome de utilizador. |
| <span class="ci-msg">error: User not found.</span> | `2` | Não existe nenhum utilizador com este nome de utilizador (o nome de utilizador, não o nome a apresentar nem o e-mail). |
| <span class="ci-msg">error: Passwords must be at least 12 characters.</span> | `2` | A nova palavra-passe infringe uma regra de palavra-passe (várias regras são apresentadas numa única linha). |

```bash
contextindex reset-password admin
```

PowerShell 7, com a palavra-passe obtida a partir de um pedido de introdução da shell com entrada mascarada (por exemplo, numa sessão remota sem consola para a
CLI):

```powershell
$env:CONTEXTINDEX_ADMIN_PASSWORD = Read-Host -Prompt "New password" -MaskInput
contextindex reset-password admin
Remove-Item Env:CONTEXTINDEX_ADMIN_PASSWORD
```

## reset-sign-in-methods {#reset-sign-in-methods}

O último recurso quando um utilizador perdeu todos os segundos fatores (telemóvel, chave de segurança) **e** os códigos de recuperação, e nenhum administrador pode fazê-lo na
interface ([Repor os métodos de início de sessão](../administration/users-and-access#reset-sign-in-methods)). Remove todas as chaves de acesso e todos os segundos
fatores de uma conta local, termina as suas sessões e remove os dispositivos memorizados; no início de sessão seguinte, o utilizador guarda novos códigos de recuperação e configura
novamente um segundo fator, caso seja obrigatório. A palavra-passe não é alterada. Registado na auditoria como `user.sign-in-methods-reset`.

Saída: <span class="ci-msg">The second factors and passkeys of '&lt;user&gt;' were removed; existing sessions are signed out.</span>
<span class="ci-msg">At the next sign-in the user saves a new set of recovery codes and sets up a second factor again if one is
required.</span>

| Mensagem | Código de saída | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-sign-in-methods &lt;user&gt;</span> | `2` | Falta o nome de utilizador. |
| <span class="ci-msg">error: User not found.</span> | `2` | Nome de utilizador incorreto. |
| <span class="ci-msg">error: The account signs in with an identity provider; its sign-in methods are managed there.</span> | `2` | Uma conta de início de sessão único. |

## unlock {#unlock}

Remove um **bloqueio de início de sessão** sem alterar a palavra-passe. Após 5 tentativas falhadas de início de sessão, uma conta fica bloqueada durante 15 minutos; `unlock`
termina esse bloqueio de imediato e repõe o contador. Registado no registo de auditoria como `user.unlocked`. Na interface web, os administradores fazem o
mesmo com o botão [Desbloquear](../administration/users-and-access.mdx#unlock-an-account) de uma conta bloqueada.

Saída: <span class="ci-msg">User '&lt;user&gt;' unlocked.</span> O comando também é bem-sucedido quando a conta não estava bloqueada.

| Mensagem | Código de saída | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex unlock &lt;user&gt;</span> | `2` | Falta o nome de utilizador. |
| <span class="ci-msg">error: User not found.</span> | `2` | Nome de utilizador incorreto. |

`unlock` não ativa uma conta **desativada**; um administrador ativa-a em *Administração → Utilizadores e acesso*.

## Quem pode executar estes comandos {#who-may-run-these-commands}

Qualquer pessoa que possa executar a CLI com acesso ao diretório de dados e à base de dados. É assim por conceção: os comandos são a via de recuperação
quando nenhum administrador consegue iniciar sessão. Proteja o diretório de dados (e as credenciais do PostgreSQL) em conformidade; consulte
[Segurança e auditoria](../administration/security-and-audit.mdx).

## Páginas relacionadas {#related-pages}

- [Configuração inicial](../getting-started/first-run-setup).
- [Recuperação da palavra-passe](../administration/password-recovery.mdx): todas as formas de recuperar o acesso a uma conta.
- [Utilizadores e acesso](../administration/users-and-access.mdx).
- [Problemas de início de sessão](../troubleshooting/sign-in-problems.mdx).
- [Referência da CLI](./index.md): diretório de dados, base de dados e códigos de saída.
