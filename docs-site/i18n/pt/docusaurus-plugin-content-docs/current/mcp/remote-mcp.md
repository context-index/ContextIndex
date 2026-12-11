---
title: MCP remoto por HTTP
description: O endpoint /mcp do anfitrião web – chaves de API, o servidor de autorização OAuth 2.1 integrado com descoberta, PKCE, consentimento e registo dinâmico de clientes, limites de pedidos, análise, configuração e todos os erros.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Um anfitrião web do ContextIndex em execução disponibiliza MCP por **Streamable HTTP** em `/mcp`, para agentes noutras máquinas, em contentores ou para uma
equipa inteira. Cada pedido é autenticado, está sujeito a limites de pedidos e está limitado aos projetos do utilizador que o efetua. Esta página explica como
os clientes se autenticam, quais são os limites e o que significa cada erro.

## O endpoint {#the-endpoint}

| | |
|---|---|
| Endereço | `<base URL>/mcp`, por exemplo `https://contextindex.example.org/mcp`. O <span class="ci-ui" data-key="Endpoint">Endpoint</span> na página [Integrações e MCP](./connect-a-client.md#remote-http-tab) mostra o seu. |
| Métodos | `POST` · `GET` · `DELETE` |
| Cabeçalhos do pedido | `Content-Type: application/json`, `Accept: application/json, text/event-stream` e as credenciais |
| Resposta | `text/event-stream` com um evento `message` por pedido |
| Opção | `ContextIndex:RemoteMcp:Enabled` (predefinição: `true`). Quando é `false`, `/mcp` não existe e a página Programadores mostra um aviso. |

O URL base é `ContextIndex:PublicBaseUrl` quando está definido; caso contrário, é o esquema e o anfitrião do pedido. Atrás de um proxy inverso, defina
`PublicBaseUrl` (e os proxies de confiança) para que os metadados OAuth e os excertos gerados indiquem o endereço público; consulte
[Modos de implementação](../administration/deployment-modes.mdx).

## Quem pode utilizá-lo {#authentication}

| Credencial | Como é enviada | Resultado |
|---|---|---|
| **Chave de API** | `Authorization: Bearer cix_…` ou `X-Api-Key: cix_…` | O acesso de leitura do proprietário da chave, opcionalmente limitado aos projetos da chave |
| **Token de acesso OAuth** | `Authorization: Bearer <token>` | O acesso de leitura do utilizador com sessão iniciada, após consentimento |
| Sessão do navegador | O cookie de sessão da interface web | O acesso de leitura do utilizador (útil apenas para ferramentas baseadas no navegador com a mesma origem) |

Todas estas credenciais dão acesso **só de leitura** em `/mcp`: as ferramentas integradas apenas leem e as chaves de API e os tokens OAuth nunca conferem direitos de administrador nem o direito de gerir um
projeto (uma concessão de permissão para Gerir), mesmo quando pertencem a um administrador. As alterações de permissões (concessões, funções, uma conta desativada) produzem efeito no prazo de 20
segundos.

A única exceção é o âmbito `mcp:write` (uma definição da chave de API ou um âmbito OAuth que o utilizador aceita): permite que as
**ferramentas MCP dos plugins** que alteram dados atuem nos projetos que o utilizador pode gerir, depois de um administrador ter ativado
essas ferramentas em [Pontos de extensão](../administration/plugins.mdx#extension-points). Cada uma dessas chamadas é auditada.

### Chaves de API {#api-keys}

As chaves de API são a credencial mais simples para agentes. Cada utilizador cria as suas na página
[Acesso à API](../user-guide/api-access.mdx) (navegação lateral <span class="ci-ui" data-key="NavDevelopers">Programadores</span> → <span class="ci-ui" data-key="NavApiAccess">Acesso à API</span>), ou com `POST /api/v1/account/api-keys` a partir de uma sessão do navegador.

| Propriedade | Regra |
|---|---|
| Formato | `cix_` seguido de 43 caracteres aleatórios (32 bytes aleatórios, Base64 URL). Apenas é guardado um hash SHA-256. |
| Apresentação | **Uma vez**, quando a chave é criada. Depois, apenas o seu prefixo público (os primeiros 12 caracteres) fica visível. |
| Nome | 1 a 100 caracteres. |
| Validade | 1 a 3650 dias, ou sem prazo. As chaves expiradas são rejeitadas. |
| Projetos | Todos os projetos que o proprietário pode ler, ou uma seleção destes. O proprietário tem de poder ler todos os projetos selecionados. |
| Proprietário | Desativar, bloquear ou eliminar o proprietário torna a chave inutilizável. |
| Revogação | Imediata, na página Acesso à API ou com `DELETE /api/v1/account/api-keys/{id}`; os administradores podem revogar a chave de qualquer utilizador. |
| Última utilização | Registada, no máximo, a cada 5 minutos; apresentada nas páginas Acesso à API e Integrações e MCP. |

As duas formas de cabeçalho são equivalentes. `Authorization: Bearer` tem de ser escrito exatamente assim, com a chave a começar por `cix_`;
qualquer outro valor em `Authorization: Bearer` é tratado como um token OAuth.

:::warning[Mantenha as chaves fora dos repositórios]

Os ficheiros de configuração, como `.mcp.json` ou `.cursor/mcp.json`, são frequentemente incluídos em commits. Faça referência à chave através de uma variável de ambiente
(`${CONTEXTINDEX_API_KEY}` no Claude Code, `${input:…}` no VS Code) ou mantenha o ficheiro fora do repositório. Uma chave exposta é revogada
na página Acesso à API; não é necessário alterar mais nada.

:::

### OAuth {#oauth}

O ContextIndex contém um **servidor de autorização OAuth 2.1** (OpenIddict) que segue a especificação de autorização MCP. Os clientes
que suportam OAuth para MCP (Claude Code, VS Code e outros) só precisam do URL: descobrem o servidor, permitem ao utilizador iniciar sessão através do
navegador e atualizam os seus tokens automaticamente. Nenhuma chave é copiada manualmente. O servidor está ativado por predefinição (`ContextIndex:OAuth:Enabled`).

#### Como um cliente inicia sessão {#oauth-flow}

1. O cliente chama `/mcp` sem um token e recebe `401` com
   `WWW-Authenticate: Bearer resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.
2. Lê os **metadados do recurso protegido** (RFC 9728) nesse endereço (também disponibilizados em
   `/.well-known/oauth-protected-resource`):

   ```json
   {
     "resource": "https://contextindex.example.org/mcp",
     "authorization_servers": ["https://contextindex.example.org/"],
     "bearer_methods_supported": ["header"],
     "scopes_supported": ["contextindex.read", "mcp:write"],
     "resource_name": "ContextIndex",
     "resource_documentation": "https://contextindex.example.org/developers"
   }
   ```

3. Lê os **metadados do servidor de autorização** em `/.well-known/oauth-authorization-server` (ou
   `/.well-known/openid-configuration`): emissor, endpoints, `code_challenge_methods_supported: ["S256"]`, os âmbitos e, quando o registo
   dinâmico está ativado, `registration_endpoint`. Todos os clientes são públicos (PKCE, sem segredo), pelo que `token_endpoint_auth_methods_supported`
   e `revocation_endpoint_auth_methods_supported` indicam apenas `none`.
4. Regista-se, se ainda não tiver um ID de cliente e o [registo dinâmico](#dynamic-client-registration) estiver ativado.
5. Abre o navegador em `/connect/authorize` com o **fluxo de código de autorização e PKCE** (apenas `S256`), os âmbitos e
   `resource=<base URL>/mcp` (RFC 8707).
6. O utilizador inicia sessão no ContextIndex (conta local ou início de sessão único da empresa) e responde na [página de consentimento](#consent).
7. O cliente troca o código em `/connect/token` e recebe um token de acesso e, com `offline_access`, um token de atualização.
8. Chama `/mcp` com `Authorization: Bearer <access token>`.

#### Endpoints {#oauth-endpoints}

| Endpoint | Finalidade |
|---|---|
| `/.well-known/oauth-protected-resource/mcp`, `/.well-known/oauth-protected-resource` | Metadados do recurso protegido (RFC 9728) |
| `/.well-known/oauth-authorization-server`, `/.well-known/openid-configuration` | Metadados do servidor de autorização |
| `/.well-known/jwks` | Chaves públicas de assinatura |
| `/connect/authorize` | Autorização (GET ou POST); permite ao utilizador iniciar sessão e mostra a página de consentimento |
| `/connect/token` | Endpoint de tokens: apenas as concessões `authorization_code` e `refresh_token` |
| `/connect/revoke` | Revogação de tokens (RFC 7009) |
| `/connect/register` | Registo dinâmico de clientes (RFC 7591); devolve `404` se não estiver ativado |

#### Âmbitos {#scopes}

| Âmbito | Apresentado na página de consentimento como | Significado |
|---|---|---|
| `contextindex.read` | <span class="ci-ui" data-key="OAuthScopeRead">pesquisar e ler o conhecimento dos seus projetos</span> | O âmbito de leitura. Sempre concedido, mesmo quando o cliente não o pede. Obrigatório em todos os tokens. |
| `mcp:write` | <span class="ci-ui" data-key="OAuthScopeMcpWrite">alterar dados nos projetos que gere através das ferramentas MCP dos plugins</span> | Apenas quando pedido e aceite. Apenas em `/mcp`, para as ferramentas MCP dos plugins que alteram dados; a API HTTP continua só de leitura. |
| `openid` | <span class="ci-ui" data-key="OAuthScopeOpenId">confirmar a sua identidade</span> | Início de sessão OpenID Connect |
| `profile` | <span class="ci-ui" data-key="OAuthScopeProfile">o seu nome de utilizador</span> | O nome de utilizador no token de identidade |
| `offline_access` | <span class="ci-ui" data-key="OAuthScopeOffline">manter a ligação até ser revogada (tokens de atualização)</span> | Emite um token de atualização |

Os outros âmbitos pedidos são ignorados. Os clientes registados antes de existir `mcp:write` também o podem pedir: o ContextIndex acrescenta o âmbito a todos os
clientes ao iniciar (auditado como `oauth.client-updated`); o utilizador continua a decidir na página de consentimento.

#### A página de consentimento {#consent}

Após iniciar sessão, o utilizador vê <span class="ci-ui" data-key="OAuthConsentTitle">Autorizar aplicação</span>:

- <span class="ci-ui">&lt;client name&gt; pede acesso ao ContextIndex como &lt;user&gt;.</span>
- <span class="ci-ui">ID de cliente &lt;id&gt;; será redirecionado para &lt;address&gt;.</span>: confirme que o endereço é o da sua
  ferramenta (para um agente local, `http://127.0.0.1:…` ou `http://localhost:…`).
- Para clientes que se registaram a si próprios, um aviso: <span class="ci-ui" data-key="OAuthConsentDynamicWarning">Esta aplicação registou-se a si própria e não foi revista por um
  administrador. Continue apenas se tiver sido o próprio a iniciar este início de sessão.</span>
- Os âmbitos pedidos e o seu significado (tabela acima).
- <span class="ci-ui" data-key="OAuthConsentReadOnly">O acesso é só de leitura: a aplicação pode pesquisar e ler os projetos a que tem acesso, mas nunca pode alterar dados nem administrar o ContextIndex. O acesso termina quando alterar a sua palavra-passe ou quando um administrador remover a aplicação.</span>
  Quando o cliente pede `mcp:write`, substitui-o um aviso: <span class="ci-ui" data-key="OAuthConsentMcpWrite">A aplicação também pede para alterar dados: as ferramentas
  MCP dos plugins podem criar, alterar ou eliminar conteúdo em seu nome nos projetos que pode gerir. Cada chamada fica registada no registo
  de auditoria. Aprove apenas aplicações em que confia.</span>
- Os botões <span class="ci-ui" data-key="OAuthConsentDeny">Recusar</span> e <span class="ci-ui" data-key="OAuthConsentApprove">Permitir acesso só de leitura</span> (com `mcp:write`: <span class="ci-ui" data-key="OAuthConsentApproveWrite">Permitir o acesso</span>).

A decisão é memorizada por utilizador e cliente: o início de sessão seguinte do mesmo cliente ignora a página, a menos que o cliente a peça
novamente (`prompt=consent`) ou se tenha registado a si próprio (os clientes que se registaram a si próprios pedem sempre consentimento). <span class="ci-ui" data-key="OAuthConsentDeny">Recusar</span> devolve o
erro OAuth `access_denied` ao cliente. Quando o pedido é inválido ou o cliente é desconhecido, a página mostra
<span class="ci-msg" data-key="OAuthConsentInvalid">Este pedido de autorização é inválido ou a aplicação não está registada.</span>

A decisão aplica-se aos âmbitos aceites: se um cliente pedir um âmbito ainda não aceite (como `mcp:write`), a página volta a ser
apresentada.

#### Tokens {#tokens}

| | Validade | Definição |
|---|---|---|
| Código de autorização | 2 minutos | – |
| Token de acesso | 60 minutos | `ContextIndex:OAuth:AccessTokenLifetimeMinutes` (5–1440) |
| Token de atualização | 14 dias, renovados a cada utilização | `ContextIndex:OAuth:RefreshTokenLifetimeDays` (1–365) |

- Os tokens de acesso estão **associados ao recurso** `<base URL>/mcp` (o seu destinatário) e incluem `contextindex.read`. Funcionam em `/mcp`
  e nos endpoints de leitura da [HTTP API](../http-api/authentication.md), nunca nos endpoints de gestão ou administração.
- Cada pedido volta a verificar o utilizador. **Desativar, bloquear ou eliminar a conta, alterar a palavra-passe ou alterar uma função** invalida todos
  os tokens de acesso e de atualização do utilizador de uma só vez (o token contém uma impressão digital do carimbo de segurança da conta).
- **Eliminar o cliente** em <span class="ci-ui" data-key="OAuthClients">Clientes OAuth</span> revoga os seus consentimentos e todos os seus tokens.
- Os clientes podem revogar os seus próprios tokens em `/connect/revoke`.
- Os tokens são assinados e encriptados com chaves RSA que o ContextIndex gera uma única vez e guarda em `<data directory>/keys/oauth-*.key`,
  encriptadas com ASP.NET Core Data Protection. Os operadores podem fornecer certificados PKCS#12 em alternativa (`ContextIndex:OAuth:SigningCertificatePath`,
  `EncryptionCertificatePath` e as respetivas palavras-passe).

#### Clientes registados {#registered-clients}

Um administrador regista clientes OAuth em <span class="ci-ui" data-key="NavDevelopers">Programadores</span> → <span class="ci-ui" data-key="OAuthClients">Clientes OAuth</span>
(`/admin/oauth-clients`, consulte [Clientes OAuth](../administration/oauth-clients.mdx)) ou com `POST /api/v1/admin/oauth-clients`. Os clientes
são **públicos** (sem segredo), têm de usar PKCE e só podem usar as concessões de código de autorização e de token de atualização.

| Campo | Regra e mensagem |
|---|---|
| ID de cliente | Opcional; gerado como `mcp-` seguido de 20 caracteres hexadecimais quando está vazio. <span class="ci-msg">The client ID must be 3-100 characters (letters, digits, '.', '_', ':', '-').</span> Duplicado: <span class="ci-msg">An OAuth client with ID '…' already exists.</span> |
| Nome a apresentar | <span class="ci-msg">A display name of 1-100 characters is required.</span> É apresentado na página de consentimento. |
| URIs de redirecionamento | 1 a 10 (<span class="ci-msg">At least one redirect URI is required.</span>, <span class="ci-msg">At most 10 redirect URIs are allowed.</span>). Cada um tem de ser absoluto (<span class="ci-msg">'…' is not an absolute URI.</span>), sem fragmento nem informações de utilizador (<span class="ci-msg">'…' must not contain a fragment or user info.</span>), e usar `https`, `http://127.0.0.1`, `http://[::1]`, `http://localhost` ou um esquema de utilização privada com domínio invertido, como `com.example.app:/oauth` (caso contrário, <span class="ci-msg">'…' is not allowed: use https, http://127.0.0.1, http://[::1] or http://localhost, or a reverse-domain private-use scheme.</span>). |

:::tip[URIs de redirecionamento de loopback sem porta]

Os agentes de linha de comandos ficam à escuta numa porta local aleatória para receber o redirecionamento. Registe o endereço de loopback **sem porta**, por exemplo
`http://127.0.0.1/callback` ou `http://localhost/callback`: um URI deste tipo aceita qualquer porta (RFC 8252). Forneça ao agente o ID de cliente se este
não se conseguir registar a si próprio.

:::

#### Registo dinâmico de clientes {#dynamic-client-registration}

Muitos clientes MCP registam-se a si próprios (RFC 7591) em vez de pedirem um ID de cliente. Esta opção está **desativada por predefinição**: os administradores registam
os clientes explicitamente. Ative-a com `ContextIndex:RemoteMcp:AllowDynamicClientRegistration=true`. Nesse caso:

- `POST /connect/register` aceita um documento JSON de metadados do cliente e devolve `201` com `client_id`, `client_id_issued_at`,
  `client_name`, `redirect_uris`, `grant_types`, `response_types`, `token_endpoint_auth_method: "none"` e `scope`;
- apenas são aceites clientes públicos (`token_endpoint_auth_method` com o valor `none` ou ausente), as concessões `authorization_code` e `refresh_token`, o
  tipo de resposta `code` e URIs de redirecionamento de loopback ou HTTPS (sem esquemas de utilização privada); o nome predefinido é `MCP client`
  e é truncado a 100 caracteres;
- os registos são limitados por endereço de cliente, tal como os inícios de sessão (10 a cada 5 minutos por predefinição), sujeitos a auditoria e assinalados na
  lista de clientes como tendo sido efetuados pelo próprio cliente, e a respetiva página de consentimento mostra sempre o aviso.

Os erros são documentos de erro OAuth com o estado `400`:

| `error` | `error_description` |
|---|---|
| `invalid_client_metadata` | <span class="ci-msg">The request body must be a JSON client metadata document.</span> · <span class="ci-msg">Client metadata is required.</span> · <span class="ci-msg">Only public clients (token_endpoint_auth_method=none) can be registered.</span> · <span class="ci-msg">Only the authorization_code and refresh_token grant types are supported.</span> · <span class="ci-msg">Only the code response type is supported.</span> |
| `invalid_redirect_uri` | As mensagens relativas aos URIs de redirecionamento da tabela acima |

#### Requisitos dos endpoints OAuth {#oauth-requirements}

- **HTTPS.** `/connect/*` e `/.well-known/*` só respondem por HTTP simples a clientes de loopback (modo Local, máquinas de programadores) ou quando
  `ContextIndex:AllowInsecureHttp=true` (o TLS termina num proxy inverso). Caso contrário: `400` com
  `{"error":"invalid_request","error_description":"HTTPS is required."}`.
- **Um endereço público fixo no modo Central.** No modo Central, sem `ContextIndex:PublicBaseUrl` e sem
  `AllowedHosts` explícito, o emissor seria obtido do cabeçalho `Host`, escolhido por qualquer cliente. Nesse caso, os endpoints OAuth devolvem `503` com
  `temporarily_unavailable` e <span class="ci-msg">The OAuth authorization server is unavailable: in central mode its issuer and
  resource must not be taken from the request's Host header. Configure ContextIndex:PublicBaseUrl (or explicit AllowedHosts) and
  restart the server.</span> O mesmo texto é registado como aviso no arranque.

## Limites de pedidos {#rate-limits}

| O quê | Limite | Partição | Definições |
|---|---|---|---|
| `/mcp` e a HTTP API | Balde de tokens: reabastecido com 240 pedidos por minuto, picos de até 240 (um minuto inteiro), até 20 pedidos aguardam numa fila | Chave de API; caso contrário, utilizador; caso contrário, endereço do cliente | `ContextIndex:RemoteMcp:RequestsPerMinute`, ou `ContextIndex:RateLimiting:ApiRequestsPerMinute`, `ApiBurst` (predefinição: os pedidos por minuto), `ApiQueueLimit` (20) |
| `/connect/authorize`, `/connect/token`, `/connect/revoke` | 60 por minuto | Endereço do cliente | – |
| `/connect/register` (e início de sessão) | 10 a cada 5 minutos | Endereço do cliente | `ContextIndex:RateLimiting:AuthPermitLimit`, `AuthWindow` |

Um pedido rejeitado recebe `429 Too Many Requests` com `Retry-After` (segundos) e um documento de problema: título
<span class="ci-msg">Too many requests</span>, detalhe <span class="ci-msg">Too many requests. Wait before retrying.</span> O servidor
stdio local não tem limite de pedidos. Consulte [Versionamento e limites](../http-api/versioning.md) para a parte relativa à HTTP API.

## Análise {#analytics}

Cada chamada de ferramenta, em ambos os transportes, é registada para a [Análise de MCP](../user-guide/mcp-analytics.mdx): nome da ferramenta, transporte (`http` ou
`stdio`), resultado (sucesso, erro, cancelada), duração, tamanhos dos argumentos e do resultado e uma estimativa do número de tokens do resultado
(caracteres ÷ 4), e o projeto quando a chamada identifica exatamente um. O autor da chamada é identificado apenas a partir da credencial autenticada:
ID de utilizador, **ID** da chave de API, ID de cliente OAuth e método de autenticação. **Os argumentos e os resultados nunca são guardados.**

O nome `clientInfo` que um cliente comunica sobre si próprio é mantido como uma etiqueta não fidedigna enquanto <span class="ci-ui" data-key="StoreMcpClientLabels">Armazenar etiquetas de clientes MCP</span>
estiver ativado (Definições de monitorização; ASCII imprimível, no máximo 64 caracteres). Os pedidos MCP rejeitados (401/403) geram uma notificação
de aviso quando há pelo menos 20 em 15 minutos (`mcpAuthFailureWarningCount`).

## Clientes HTTP com script {#scripted-clients}

Os clientes MCP como o Claude Code e o VS Code iniciam a sessão por conta própria. Um script ou um programa pequeno que chame o `/mcp`
diretamente deve fazer o mesmo. Para clientes que se inicializam, o `/mcp` usa sessões: um pedido que traz o cabeçalho
`MCP-Protocol-Version` sem um `Mcp-Session-Id` válido recebe `400`, porque só um pedido `initialize` pode abrir uma sessão.

1. **Envie primeiro `initialize`.** Não envie `Mcp-Session-Id` com ele. A resposta traz um cabeçalho `Mcp-Session-Id`: guarde o seu valor.
2. **Envie `notifications/initialized`** com o cabeçalho de sessão e, depois, os seus pedidos.
3. **Envie `Mcp-Session-Id` e `MCP-Protocol-Version` em cada pedido seguinte.** Use a versão do protocolo que enviou em `initialize`.
4. **Com `404`, a sessão expirou** (ou o servidor foi reiniciado): execute `initialize` novamente e use o novo ID de sessão.

Um pedido sem `MCP-Protocol-Version` e sem sessão é aceite para as chamadas `tools/list`, `tools/call` e `ping`, por isso o `curl` de uma
linha de [Ligar um agente de programação](./connect-a-client.md) continua a funcionar. Os scripts que enviam o cabeçalho têm de se inicializar.

```bash
# 1. Initialize; the Mcp-Session-Id header of the response identifies the session
curl -s -D headers.txt https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"my-script","version":"1.0"}}}'
SESSION=$(grep -i '^mcp-session-id:' headers.txt | cut -d' ' -f2 | tr -d '\r')

# 2. Confirm the initialization, then call a tool with the session header
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","method":"notifications/initialized"}'
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":2,"method":"tools/list"}'
```

```python
import requests

URL = "https://contextindex.example.org/mcp"
PROTOCOL = "2025-06-18"
HEADERS = {
    "Authorization": "Bearer cix_YOUR_API_KEY",
    "Content-Type": "application/json",
    "Accept": "application/json, text/event-stream",
}

def post(payload, session=None):
    headers = dict(HEADERS)
    if session:
        headers["Mcp-Session-Id"] = session
        headers["MCP-Protocol-Version"] = PROTOCOL
    response = requests.post(URL, headers=headers, json=payload, timeout=30)
    response.raise_for_status()  # 400 and 404 raise here; see the table below
    return response

init = post({"jsonrpc": "2.0", "id": 1, "method": "initialize",
              "params": {"protocolVersion": PROTOCOL, "capabilities": {},
                         "clientInfo": {"name": "my-script", "version": "1.0"}}})
session = init.headers["Mcp-Session-Id"]
post({"jsonrpc": "2.0", "method": "notifications/initialized"}, session)
print(post({"jsonrpc": "2.0", "id": 2, "method": "tools/list"}, session).text)  # an event stream
```

A resposta é um fluxo de eventos, como descrito em [Ligar um agente de programação](./connect-a-client.md). Feche uma sessão de que já
não precise com `DELETE /mcp` e o cabeçalho `Mcp-Session-Id`.

## Erros {#errors}

Os problemas com o próprio pedido são estados HTTP; os problemas dentro de uma chamada de ferramenta são **resultados da ferramenta** com `isError: true` (consulte a
[referência das ferramentas](./tools.md#errors)).

| Estado | Quando | O que fazer |
|---|---|---|
| `401` com `WWW-Authenticate: Bearer resource_metadata="…"` | Sem credenciais | Envie uma chave de API ou deixe o cliente executar o fluxo OAuth. |
| `401` com `error="invalid_token"`, `error_description="The access token is invalid, expired or revoked."` | Um token OAuth expirado, revogado, emitido para outro recurso, sem `contextindex.read`, ou cujo utilizador sofreu alterações | O cliente atualiza o token ou inicia sessão novamente. |
| `401` com `WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."` | Uma chave de API desconhecida, expirada ou revogada, ou o proprietário da chave está desativado | Crie uma nova chave. |
| `404` | `RemoteMcp:Enabled=false`, ou um proxy não encaminha `/mcp` | Ative-o ou corrija o proxy. |
| `400` com o texto `Bad Request: A new session can only be created by an initialize request.` | Um pedido com `MCP-Protocol-Version` mas sem `Mcp-Session-Id` válido, como o de um script que não se inicializou | Envie `initialize` primeiro; veja [Clientes HTTP com script](#scripted-clients). |
| `404` depois de uma sessão ter sido emitida | A sessão expirou ou o servidor foi reiniciado | Inicialize novamente; veja [Clientes HTTP com script](#scripted-clients). |
| `406` | O cabeçalho `Accept` não contém `application/json` ou `text/event-stream` | Envie ambos. |
| `429` | Limite de pedidos | Aguarde o número de segundos indicado em `Retry-After`. |
| `400` / `503` em `/connect/*` | Requisito de HTTPS ou de `PublicBaseUrl` | Consulte [Requisitos dos endpoints OAuth](#oauth-requirements). |

## Configuração {#configuration}

| Chave | Predefinição | Efeito |
|---|---|---|
| `ContextIndex:RemoteMcp:Enabled` | `true` | Disponibiliza `/mcp`. |
| `ContextIndex:RemoteMcp:RequestsPerMinute` | `240` | Taxa de reabastecimento do balde de tokens da API e do MCP. |
| `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` | `false` | Permite o registo pelo próprio cliente segundo a RFC 7591 em `/connect/register`. |
| `ContextIndex:OAuth:Enabled` | `true` | O servidor de autorização integrado e os tokens OAuth em `/mcp` e na API de leitura. |
| `ContextIndex:OAuth:AccessTokenLifetimeMinutes` | `60` | 5–1440. |
| `ContextIndex:OAuth:RefreshTokenLifetimeDays` | `14` | 1–365. |
| `ContextIndex:OAuth:SigningCertificatePath` / `…Password`, `EncryptionCertificatePath` / `…Password` | – | Certificados PKCS#12 em vez das chaves geradas. |
| `ContextIndex:PublicBaseUrl` | – | Endereço público; fixa o emissor e o recurso `<PublicBaseUrl>/mcp`. Obrigatório para OAuth no modo Central, a menos que `AllowedHosts` seja explícito. |
| `ContextIndex:AllowInsecureHttp` | `false` | Aceita HTTP simples nos endpoints OAuth (TLS num proxy). |

Nas variáveis de ambiente, `:` passa a `__` (por exemplo `ContextIndex__RemoteMcp__AllowDynamicClientRegistration=true`). Todas as chaves:
[Referência de configuração](../administration/configuration-reference.mdx).

## Páginas relacionadas {#related-pages}

- [Ligar um agente de programação](./connect-a-client.md).
- [Referência das ferramentas](./tools.md).
- [Acesso à API](../user-guide/api-access.mdx) e [Clientes OAuth](../administration/oauth-clients.mdx).
- [Autenticação da HTTP API](../http-api/authentication.md).
- [Reforço da segurança](../administration/security-hardening.md).
