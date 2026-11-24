---
title: Autenticação
description: Como a HTTP API reconhece quem faz o pedido (sessão do navegador, chave de API, token de acesso OAuth), o cabeçalho CSRF, as funções exigidas por cada endpoint e a diferença entre 401 e 403.
---

Todos os endpoints de `/api/v1`, exceto `GET /api/v1/health`, exigem autenticação de quem faz o pedido. O ContextIndex aceita três tipos de credenciais.
O que se pode fazer depende do tipo de credencial **e** da função e das permissões de projeto do utilizador.

| Credencial | Como é enviada | O que permite fazer |
|---|---|---|
| [Sessão do navegador](#browser-session) | O cookie `ContextIndex.Auth` obtido ao iniciar sessão em `/account/login` | Tudo o que a função e as permissões de projeto do utilizador permitem. Os pedidos que alteram o estado também precisam do [cabeçalho CSRF](#the-csrf-header). |
| [Chave de API](#api-keys) | `X-Api-Key: cix_…` ou `Authorization: Bearer cix_…` | **Apenas leitura**: endpoints de conhecimento e do explorador de grafos, o documento OpenAPI e `/mcp`, para os projetos do proprietário (opcionalmente, um subconjunto). Nunca gestão ou administração, mesmo que a chave pertença a um administrador. |
| [Token de acesso OAuth](#oauth-access-tokens) | `Authorization: Bearer <access token>` | **Apenas leitura**: os mesmos endpoints que uma chave de API, para os projetos do utilizador. Emitido para clientes MCP pelo servidor de autorização integrado. |

## Como é escolhida a credencial {#how-the-credential-is-chosen}

O servidor analisa cada pedido por esta ordem:

1. Um cabeçalho `X-Api-Key` ou um cabeçalho `Authorization` que começa por `Bearer cix_`: o pedido é validado como uma **chave de API**.
   `X-Api-Key` tem prioridade quando ambos estão presentes.
2. Caso contrário, quando o servidor OAuth está ativado (`ContextIndex:OAuth:Enabled`, predefinição `true`) e o pedido contém
   `Authorization: Bearer <token>` com um token não vazio: o token é validado como um **token de acesso OAuth**.
3. Caso contrário, é utilizado o **cookie de sessão**. `Authorization: Bearer` com um token vazio não constitui uma credencial: um cliente com o campo do token
   vazio continua a funcionar com a sessão do navegador (é neste comportamento que se baseia a referência da API em `/api/docs`).

Uma credencial presente mas inválida não é ignorada silenciosamente: o pedido recebe a resposta `401`.

## Sessão do navegador {#browser-session}

Iniciar sessão na interface web (conta local em `/account/login` ou início de sessão único) cria o cookie de sessão.

| Propriedade | Valor |
|---|---|
| Nome | `ContextIndex.Auth` |
| Sinalizadores | `HttpOnly`, `SameSite=Lax`; `Secure` sempre no modo Central (a menos que `ContextIndex:AllowInsecureHttp` seja `true`), nos restantes casos quando o pedido utiliza HTTPS |
| Validade | 8 horas, renovável (cada utilização prolonga-a); um cookie de sessão, que não é guardado depois de fechar o navegador |
| Revalidação | Aproximadamente a cada minuto (`ContextIndex:Security:SessionRevalidationInterval`, predefinição `00:01:00`): uma conta desativada ou bloqueada, uma palavra-passe alterada ou um carimbo de segurança reposto terminam a sessão. Um utilizador que altere a própria palavra-passe termina desta forma todas as sessões da conta, incluindo a atual, e os respetivos tokens OAuth; as chaves de API continuam a funcionar. |

Apenas as sessões do navegador permitem aceder aos endpoints **interativos** (gestão, conversa, monitorização, notificações, administração). As chaves de API e os
tokens OAuth nunca o permitem, independentemente da função do respetivo utilizador.

Nas chamadas não autenticadas a `/api`, `/mcp` e `/openapi`, o servidor nunca redireciona para a página de início de sessão. Todas as respostas `401` incluem um
desafio `WWW-Authenticate: Bearer` (RFC 9110), independentemente da parte do servidor que as produziu. Sem credenciais:

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="Use an API key (X-Api-Key or Authorization: Bearer cix_...)"
```

Com uma chave de API (`X-Api-Key` ou `Authorization: Bearer cix_...`) desconhecida, expirada ou revogada, ou cujo proprietário esteja desativado:

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."
```

Um token de acesso OAuth inválido em `/mcp` recebe o desafio OAuth com `resource_metadata` ([Tokens de acesso OAuth](#oauth-access-tokens)).

Um script que precise de um endpoint de gestão pode iniciar sessão como o navegador (consulte o exemplo
[Desencadear a indexação](./index.md#example-indexing)). Prefira chaves de API sempre que o acesso de leitura for suficiente.

## O cabeçalho CSRF {#the-csrf-header}

Os pedidos autenticados por cookie que alteram algo (todos os métodos exceto `GET`, `HEAD` e `OPTIONS`) nos endpoints de gestão, conversa,
monitorização, notificações, base de dados do projeto e administração têm de incluir:

```text
X-Requested-With: ContextIndex
```

Os navegadores não podem enviar este cabeçalho ao servidor de outro site sem um pedido preliminar CORS, e o ContextIndex não ativa CORS, pelo que uma
página web de outro site não pode fazer com que o seu navegador altere dados no ContextIndex. Os pedidos autenticados com uma chave de API ou um token OAuth estão isentos (um
navegador nunca os anexa por iniciativa própria), mas, de qualquer forma, não podem aceder a estes endpoints.

Sem o cabeçalho, a resposta é `403`:

```json
{ "title": "CSRF check failed", "status": 403, "detail": "Missing X-Requested-With: ContextIndex header." }
```

A referência da API em `/api/docs` preenche previamente o cabeçalho para as operações que alteram o estado.

## Chaves de API {#api-keys}

As chaves de API destinam-se a scripts, tarefas de CI e clientes MCP que apenas fazem leituras. Crie-as e revogue-as em <span class="ci-ui">Acesso à API</span> na
interface web (consulte [Acesso à API](../user-guide/api-access.mdx)) ou através da própria API.

### Formato e armazenamento {#key-format}

- Uma chave é composta por `cix_` seguido de 43 caracteres (32 bytes aleatórios, Base64url): por exemplo, `cix_EXAMPLEonlyNotARealKey000000000000000000000`.
- O **segredo é mostrado uma única vez**, na resposta que o cria. O ContextIndex guarda apenas o respetivo hash SHA-256 e o **prefixo** (os
  primeiros 12 caracteres, `cix_EXAMPLEo`), que é apresentado nas listas para distinguir as chaves.
- Cada chave tem um proprietário (o utilizador que a criou, ou outro utilizador quando é criada por um administrador), um nome, uma expiração opcional e uma
  lista opcional de projetos.

### Enviar uma chave {#sending-a-key}

```bash
curl -H "X-Api-Key: cix_…" http://127.0.0.1:5184/api/v1/projects
curl -H "Authorization: Bearer cix_…" http://127.0.0.1:5184/api/v1/projects
```

Ambos os cabeçalhos são equivalentes. Em `Authorization`, escreva `Bearer` exatamente desta forma (B maiúsculo, um espaço) antes da chave.

### O que uma chave pode ler {#what-a-key-can-read}

- Uma chave permite **sempre apenas leitura**: pode aceder aos endpoints de conhecimento e do explorador de grafos, a `/openapi/v1.json` e a `/mcp`. Todos os outros
  endpoints respondem com `403`, mesmo que a chave pertença a um administrador.
- Sem uma lista de projetos, a chave lê o que o respetivo proprietário pode ler **agora**. Com uma lista de projetos, lê a **interseção** da lista
  com o acesso atual do proprietário: remover uma permissão ao proprietário também a remove à chave. As alterações de permissões entram em vigor
  em cerca de 20 segundos.
- Uma chave de um utilizador desativado deixa de funcionar.

### Criar uma chave através da API {#creating-a-key}

`POST /api/v1/account/api-keys` com uma sessão do navegador e o cabeçalho CSRF:

```json
{ "name": "CI pipeline", "projectIds": ["shop-docs"], "expiresInDays": 90 }
```

`projectIds` e `expiresInDays` são opcionais (sem lista: o acesso do proprietário; sem expiração: válida até ser revogada). A resposta contém o
segredo:

```json
{ "id": "dc0029b5-1898-4ca1-9d62-4a2e93e4ef55", "name": "CI pipeline", "prefix": "cix_EXAMPLEo",
  "secret": "cix_EXAMPLEonlyNotARealKey000000000000000000000", "expiresAt": "2027-02-20T21:18:44+00:00", "projectIds": ["shop-docs"] }
```

| Mensagem | Estado | Causa | Solução |
|---|---|---|---|
| <span class="ci-msg">É necessário um nome com 1-100 caracteres.</span> | 400 (campo `name`) | Nome vazio ou com mais de 100 caracteres | Atribua um nome curto à chave. |
| <span class="ci-msg">A expiração tem de estar entre 1 e 3650 dias.</span> | 400 (campo `expiresInDays`) | `expiresInDays` inferior a 1 ou superior a 3650 | Utilize um valor entre 1 e 3650, ou omita-o para não definir expiração. |
| <span class="ci-msg">Projeto(s) desconhecido(s): \{0}</span> | 400 (campo `projectIds`) | Um identificador de projeto na lista não existe | Utilize os identificadores de projeto apresentados em <span class="ci-ui">Projetos</span>. |
| <span class="ci-msg">Só pode limitar chaves a projetos que pode ler.</span> | 403 | A lista contém um projeto que não pode ler | Remova-o ou peça acesso de leitura a um administrador. |
| <span class="ci-msg">As chaves de API só podem ser criadas por utilizadores com sessão iniciada.</span> | 403 | O pedido foi feito com uma chave de API ou um token OAuth | Crie chaves com uma sessão do navegador. |
| <span class="ci-msg">Só os administradores podem criar chaves para outros utilizadores.</span> | 403 | Criação de uma chave para outro utilizador sem a função de administrador | Peça a um administrador. |

### Listar e revogar {#listing-and-revoking}

| Pedido | Efeito |
|---|---|
| `GET /api/v1/account/api-keys` | As suas chaves: `id`, `name`, `prefix`, `ownerUserId`, `projectIds`, `createdAt`, `expiresAt`, `lastUsedAt` (atualizado, no máximo, a cada 5 minutos), `revokedAt`. Nunca o segredo nem o respetivo hash. |
| `GET /api/v1/account/api-keys?all=true` | Administradores: as chaves de todos os utilizadores. |
| `DELETE /api/v1/account/api-keys/{id}` | Revoga a chave imediatamente (`204`). As suas próprias chaves; os administradores podem revogar qualquer chave. Revogar uma chave já revogada também devolve `204`. |

Mensagens de revogação: <span class="ci-msg">Chave de API não encontrada.</span> (`404`), <span class="ci-msg">Não pode revogar esta chave.</span>
(`403`, a chave pertence a outro utilizador e não tem a função de administrador).

As chaves desconhecidas, expiradas e revogadas recebem a resposta `401`, tal como uma credencial em falta. A criação e a revogação de chaves são registadas no registo
de auditoria (`apikey.created`, `apikey.revoked`).

## Tokens de acesso OAuth {#oauth-access-tokens}

Os clientes MCP que suportam OAuth (por exemplo, Claude Code ou VS Code) obtêm tokens de acesso do servidor de autorização OAuth 2.1
integrado no ContextIndex; o utilizador inicia sessão e confirma o acesso uma vez. O fluxo, o registo de clientes e os endpoints estão descritos
em [MCP remoto por HTTP](../mcp/remote-mcp.md).

Os mesmos tokens são aceites pelos endpoints de conhecimento e do explorador de grafos da HTTP API:

```bash
curl -H "Authorization: Bearer <access token>" http://127.0.0.1:5184/api/v1/search?q=orders
```

Um token é aceite quando:

- a sua assinatura, encriptação, validade e emissor são válidos e o token não foi revogado;
- o seu destinatário é o recurso MCP deste servidor, `<base URL>/mcp` (`ContextIndex:PublicBaseUrl` quando definido, caso contrário derivado do
  pedido);
- tem o âmbito `contextindex.read`;
- o respetivo utilizador ainda existe, está ativado, não está bloqueado e não alterou as credenciais desde a emissão do token.

Os tokens permitem sempre apenas leitura (não contêm funções) e têm uma validade predefinida de 60 minutos (`ContextIndex:OAuth:AccessTokenLifetimeMinutes`);
os tokens de atualização têm uma validade de 14 dias (`ContextIndex:OAuth:RefreshTokenLifetimeDays`). Um token rejeitado recebe `401` com
`WWW-Authenticate: Bearer error="invalid_token", error_description="The access token is invalid, expired or revoked.", resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.

## Funções e permissões de projeto {#roles-and-project-permissions}

| Função | Significado |
|---|---|
| Administrador | Todos os projetos, toda a administração. Verificada novamente na base de dados em cada pedido de administração, pelo que um administrador despromovido ou desativado perde o acesso de imediato. |
| Responsável pela manutenção | Lê os projetos aos quais lhe foi concedido acesso e gere (definições, pastas, indexação) os projetos aos quais lhe foi concedido acesso com **Gerir**. |
| Leitor | Lê os projetos aos quais lhe foi concedido acesso. |

As permissões são concedidas por projeto ou para todos os projetos, a utilizadores, funções ou grupos do fornecedor de identidade: consulte
[Utilizadores e acesso](../administration/users-and-access.mdx). Os utilizadores sem a função de administrador veem apenas os projetos aos quais lhes foi concedido acesso (acesso negado por predefinição). A função
limita todas as permissões concedidas, independentemente da forma como chegam ao utilizador: para um Leitor, uma permissão **Gerir**, incluindo uma concedida a um grupo, conta como **Ler**
([A função limita todas as permissões concedidas](../administration/users-and-access.mdx#the-role-caps-every-grant)).

## Quem pode chamar cada endpoint {#who-may-call-what}

| Endpoints | Sessão do navegador | Chave de API | Token OAuth |
|---|---|---|---|
| `GET /api/v1/health` | sim (anónimo) | sim | sim |
| Conhecimento, explorador de grafos, `/openapi/v1.json` | projetos com acesso de leitura | projetos com acesso de leitura, limitados pela lista de projetos da chave | projetos com acesso de leitura |
| `/api/docs` (a página de referência) | sim | 403 | 403 |
| `GET /api/v1/manage/projects`, `GET /api/v1/manage/projects/{id}` | projetos que pode ver (caminhos das pastas apenas para projetos que pode gerir) | 403 | 403 |
| `POST` e `DELETE /api/v1/manage/projects…` (criar, eliminar) | administradores | 403 | 403 |
| `PUT /api/v1/manage/projects/{id}`, `…/index`, `…/git`, `/api/v1/manage/runs…` | projetos que pode gerir | 403 | 403 |
| `/api/v1/manage/projects/{projectId}/storage` (estado, verificação) | projetos que pode gerir | 403 | 403 |
| `…/storage/plan`, `/change`, `/revert`, `/purge-shared-copy` | administradores | 403 | 403 |
| `/api/v1/account/api-keys` | chaves próprias; administradores, todas as chaves | 403 | 403 |
| `/api/v1/reports…` | projetos com acesso de leitura | 403 | 403 |
| `/api/v1/chat…` | apenas conversas próprias (os outros utilizadores, incluindo administradores, recebem `404`) | 403 | 403 |
| `/api/v1/monitoring…` | projetos com acesso de leitura; confirmar alertas de projeto exige permissão de gestão, alertas do sistema exigem a função de administrador | 403 | 403 |
| `/api/v1/account/notifications…` | apenas o próprio utilizador | 403 | 403 |
| `/api/v1/admin/…` | administradores | 403 | 403 |

## 401 ou 403 {#401-or-403}

| Estado | Significado | Causas típicas |
|---|---|---|
| `401 Unauthorized` | Nenhuma credencial válida | Sem cabeçalho nem sessão; uma chave de API mal escrita, expirada ou revogada; o proprietário da chave está desativado; um token OAuth expirado ou revogado |
| `403 Forbidden` | Credencial válida, sem permissão | Uma chave de API ou um token OAuth num endpoint de gestão ou administração; falta de uma função ou permissão de projeto; falta do cabeçalho CSRF |
| `404 Not Found` | Também utilizado para projetos e documentos que não pode ler | Para não revelar a existência de outros projetos |

Os detalhes dos problemas e os respetivos textos estão listados em [Erros](./errors.md#authentication-and-authorization).

## Páginas relacionadas {#related-pages}

- [HTTP API](./index.md), [Erros](./errors.md), [Versionamento e limites](./versioning.md).
- [Acesso à API](../user-guide/api-access.mdx): chaves de API na interface web.
- [MCP remoto por HTTP](../mcp/remote-mcp.md): OAuth para clientes MCP.
- [Utilizadores e acesso](../administration/users-and-access.mdx) e [Clientes OAuth](../administration/oauth-clients.mdx).
- [Reforço da segurança](../administration/security-hardening.md).
