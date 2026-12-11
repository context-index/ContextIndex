---
title: MCP remoto a través de HTTP
description: El endpoint /mcp del host web – claves de API, el servidor de autorización OAuth 2.1 integrado con descubrimiento, PKCE, consentimiento y registro dinámico de clientes, límites de solicitudes, análisis, configuración y todos los errores.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Un host web de ContextIndex en ejecución ofrece MCP mediante **Streamable HTTP** en `/mcp`, para agentes en otros equipos, en contenedores o para
todo un equipo. Cada solicitud se autentica, está sujeta a límites de solicitudes y se restringe a los proyectos del usuario que la realiza. Esta página explica cómo
se autentican los clientes, cuáles son los límites y qué significa cada error.

## El endpoint {#the-endpoint}

| | |
|---|---|
| Dirección | `<base URL>/mcp`, por ejemplo, `https://contextindex.example.org/mcp`. El <span class="ci-ui" data-key="Endpoint">Endpoint</span> de la página [Integraciones y MCP](./connect-a-client.md#remote-http-tab) muestra el suyo. |
| Métodos | `POST` · `GET` · `DELETE` |
| Encabezados de la solicitud | `Content-Type: application/json`, `Accept: application/json, text/event-stream` y las credenciales |
| Respuesta | `text/event-stream` con un evento `message` por solicitud |
| Activación | `ContextIndex:RemoteMcp:Enabled` (valor predeterminado: `true`). Cuando es `false`, `/mcp` no existe y la página Desarrolladores muestra una advertencia. |

La URL base es `ContextIndex:PublicBaseUrl` cuando está definida; en caso contrario, se utilizan el esquema y el host de la solicitud. Si utiliza un proxy inverso, configure
`PublicBaseUrl` (y los proxies de confianza) para que los metadatos de OAuth y los fragmentos generados indiquen la dirección pública; consulte
[Modos de implementación](../administration/deployment-modes.mdx).

## Quién puede utilizarlo {#authentication}

| Credencial | Cómo se envía | Resultado |
|---|---|---|
| **Clave de API** | `Authorization: Bearer cix_…` o `X-Api-Key: cix_…` | El acceso de lectura del propietario de la clave, limitado opcionalmente a los proyectos de la clave |
| **Token de acceso OAuth** | `Authorization: Bearer <token>` | El acceso de lectura del usuario que ha iniciado sesión, tras dar su consentimiento |
| Sesión del navegador | La cookie de sesión de la interfaz web | El acceso de lectura del usuario (solo es útil para herramientas basadas en navegador del mismo origen) |

Todas estas credenciales son de **solo lectura** en `/mcp`: las herramientas integradas solo leen, y las claves de API y los tokens OAuth nunca otorgan permisos de administrador ni el derecho a administrar
un proyecto (una concesión de administración), ni siquiera cuando pertenecen a un administrador. Los cambios de permisos (concesiones, roles, una cuenta deshabilitada) surten efecto en un plazo de 20
segundos.

La única excepción es el ámbito `mcp:write` (un ajuste de la clave de API o un ámbito OAuth que el usuario acepta): permite que las
**herramientas MCP de los plugins** que cambian datos actúen en los proyectos que el usuario puede administrar, una vez que un
administrador ha activado esas herramientas en [Puntos de extensión](../administration/plugins.mdx#extension-points). Cada una de esas
llamadas se audita.

### Claves de API {#api-keys}

Las claves de API son la credencial más sencilla para los agentes. Cada usuario crea las suyas en la página
[Acceso a la API](../user-guide/api-access.mdx) (navegación lateral <span class="ci-ui" data-key="NavDevelopers">Desarrolladores</span> → <span class="ci-ui" data-key="NavApiAccess">Acceso a la API</span>), o mediante `POST /api/v1/account/api-keys` desde una sesión del navegador.

| Propiedad | Regla |
|---|---|
| Formato | `cix_` seguido de 43 caracteres aleatorios (32 bytes aleatorios, Base64 URL). Solo se almacena un hash SHA-256. |
| Visualización | **Una sola vez**, al crear la clave. Después solo es visible su prefijo público (los primeros 12 caracteres). |
| Nombre | De 1 a 100 caracteres. |
| Caducidad | De 1 a 3650 días, o nunca. Se rechazan las claves caducadas. |
| Proyectos | Todos los proyectos que el propietario puede leer, o una selección de ellos. El propietario debe poder leer todos los proyectos seleccionados. |
| Propietario | Si se deshabilita, bloquea o elimina al propietario, la clave queda inutilizable. |
| Revocación | Inmediata, en la página Acceso a la API o mediante `DELETE /api/v1/account/api-keys/{id}`; los administradores pueden revocar la clave de cualquier usuario. |
| Último uso | Se registra como máximo una vez cada 5 minutos; se muestra en las páginas Acceso a la API e Integraciones y MCP. |

Ambas formas del encabezado son equivalentes. `Authorization: Bearer` debe escribirse exactamente así, con la clave comenzando por `cix_`;
cualquier otro valor en `Authorization: Bearer` se trata como un token OAuth.

:::warning[No incluya claves en los repositorios]

Los archivos de configuración como `.mcp.json` o `.cursor/mcp.json` suelen incluirse en los commits. Haga referencia a la clave mediante una variable de entorno
(`${CONTEXTINDEX_API_KEY}` en Claude Code, `${input:…}` en VS Code) o mantenga el archivo fuera del repositorio. Si se filtra una clave, revóquela
en la página Acceso a la API; no es necesario cambiar nada más.

:::

### OAuth {#oauth}

ContextIndex incluye un **servidor de autorización OAuth 2.1** (OpenIddict) que sigue la especificación de autorización de MCP. Los clientes
compatibles con OAuth de MCP (Claude Code, VS Code y otros) solo necesitan la URL: descubren el servidor, permiten al usuario iniciar sesión a través del
navegador y actualizan sus tokens por sí mismos. No hay que copiar ninguna clave manualmente. El servidor está activado de forma predeterminada (`ContextIndex:OAuth:Enabled`).

#### Cómo inicia sesión un cliente {#oauth-flow}

1. El cliente realiza una solicitud a `/mcp` sin token y recibe `401` con
   `WWW-Authenticate: Bearer resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.
2. Lee los **metadatos del recurso protegido** (RFC 9728) en esa dirección (también disponibles en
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

3. Lee los **metadatos del servidor de autorización** en `/.well-known/oauth-authorization-server` (o
   `/.well-known/openid-configuration`): el emisor, los endpoints, `code_challenge_methods_supported: ["S256"]`, los ámbitos y, cuando el registro
   dinámico está activado, `registration_endpoint`. Todos los clientes son públicos (PKCE, sin secreto), por lo que `token_endpoint_auth_methods_supported`
   y `revocation_endpoint_auth_methods_supported` solo incluyen `none`.
4. Se registra si aún no tiene un ID de cliente y el [registro dinámico](#dynamic-client-registration) está activado.
5. Abre el navegador en `/connect/authorize` con el **flujo de código de autorización y PKCE** (solo `S256`), los ámbitos y
   `resource=<base URL>/mcp` (RFC 8707).
6. El usuario inicia sesión en ContextIndex (con una cuenta local o mediante el inicio de sesión único de la empresa) y responde en la [página de consentimiento](#consent).
7. El cliente canjea el código en `/connect/token` y recibe un token de acceso y, con `offline_access`, un token de actualización.
8. Realiza solicitudes a `/mcp` con `Authorization: Bearer <access token>`.

#### Endpoints {#oauth-endpoints}

| Endpoint | Finalidad |
|---|---|
| `/.well-known/oauth-protected-resource/mcp`, `/.well-known/oauth-protected-resource` | Metadatos del recurso protegido (RFC 9728) |
| `/.well-known/oauth-authorization-server`, `/.well-known/openid-configuration` | Metadatos del servidor de autorización |
| `/.well-known/jwks` | Claves públicas de firma |
| `/connect/authorize` | Autorización (GET o POST); permite al usuario iniciar sesión y muestra la página de consentimiento |
| `/connect/token` | Endpoint de tokens: solo admite los tipos de concesión `authorization_code` y `refresh_token` |
| `/connect/revoke` | Revocación de tokens (RFC 7009) |
| `/connect/register` | Registro dinámico de clientes (RFC 7591); responde con `404` salvo que esté activado |

#### Ámbitos {#scopes}

| Ámbito | Se muestra en la página de consentimiento como | Significado |
|---|---|---|
| `contextindex.read` | <span class="ci-ui" data-key="OAuthScopeRead">buscar y leer el conocimiento de sus proyectos</span> | El ámbito de lectura. Siempre se concede, incluso cuando el cliente no lo solicita. Es obligatorio en todos los tokens. |
| `mcp:write` | <span class="ci-ui" data-key="OAuthScopeMcpWrite">cambiar datos en los proyectos que usted administra mediante las herramientas MCP de los plugins</span> | Solo si se solicita y se acepta. Solo en `/mcp`, para las herramientas MCP de los plugins que cambian datos; la API HTTP sigue siendo de solo lectura. |
| `openid` | <span class="ci-ui" data-key="OAuthScopeOpenId">confirmar su identidad</span> | Inicio de sesión con OpenID Connect |
| `profile` | <span class="ci-ui" data-key="OAuthScopeProfile">su nombre de usuario</span> | El nombre de usuario en el token de identidad |
| `offline_access` | <span class="ci-ui" data-key="OAuthScopeOffline">permanecer conectado hasta que se revoque (tokens de actualización)</span> | Emite un token de actualización |

Se ignoran los demás ámbitos solicitados. Los clientes registrados antes de que existiera `mcp:write` también pueden solicitarlo: ContextIndex añade el ámbito a
todos los clientes al iniciarse (auditado como `oauth.client-updated`); el usuario sigue decidiendo en la página de consentimiento.

#### La página de consentimiento {#consent}

Tras iniciar sesión, el usuario ve <span class="ci-ui" data-key="OAuthConsentTitle">Autorizar aplicación</span>:

- <span class="ci-ui">&lt;nombre del cliente&gt; solicita acceso a ContextIndex como &lt;usuario&gt;.</span>
- <span class="ci-ui">ID de cliente &lt;id&gt;; se le redirigirá a &lt;dirección&gt;.</span>: compruebe que la dirección sea la de su
  herramienta (para un agente local, `http://127.0.0.1:…` o `http://localhost:…`).
- Para los clientes que se han registrado por sí mismos, una advertencia: <span class="ci-ui" data-key="OAuthConsentDynamicWarning">Esta aplicación se registró por sí misma y ningún administrador la ha
  revisado. Continúe solo si usted mismo inició este inicio de sesión.</span>
- Los ámbitos solicitados con su significado (tabla anterior).
- <span class="ci-ui" data-key="OAuthConsentReadOnly">El acceso es de solo lectura: la aplicación puede buscar y leer los proyectos a los que usted tiene acceso, pero nunca puede cambiar
  datos ni administrar ContextIndex. Finaliza cuando usted cambie su contraseña o un administrador elimine la aplicación.</span>
  Cuando el cliente solicita `mcp:write`, lo sustituye una advertencia: <span class="ci-ui" data-key="OAuthConsentMcpWrite">La aplicación también pide cambiar datos: las
  herramientas MCP de los plugins pueden crear, cambiar o eliminar contenido en su nombre en los proyectos que usted puede administrar. Cada
  llamada queda registrada en el registro de auditoría. Apruebe solo aplicaciones de confianza.</span>
- Los botones <span class="ci-ui" data-key="OAuthConsentDeny">Denegar</span> y <span class="ci-ui" data-key="OAuthConsentApprove">Permitir acceso de solo lectura</span> (con `mcp:write`: <span class="ci-ui" data-key="OAuthConsentApproveWrite">Permitir el acceso</span>).

La decisión se recuerda para cada combinación de usuario y cliente: el siguiente inicio de sesión del mismo cliente omite la página, salvo que el cliente la solicite
de nuevo (`prompt=consent`) o se haya registrado por sí mismo (los clientes que se han registrado por sí mismos siempre la solicitan). <span class="ci-ui" data-key="OAuthConsentDeny">Denegar</span> devuelve el
error OAuth `access_denied` al cliente. Cuando la solicitud no es válida o el cliente es desconocido, la página muestra
<span class="ci-msg" data-key="OAuthConsentInvalid">Esta solicitud de autorización no es válida o la aplicación no está registrada.</span>

La decisión se aplica a los ámbitos aceptados: si un cliente solicita un ámbito que aún no se ha aceptado (como `mcp:write`), la página
vuelve a mostrarse.

#### Tokens {#tokens}

| | Duración | Ajuste |
|---|---|---|
| Código de autorización | 2 minutos | – |
| Token de acceso | 60 minutos | `ContextIndex:OAuth:AccessTokenLifetimeMinutes` (5–1440) |
| Token de actualización | 14 días, se renueva con cada uso | `ContextIndex:OAuth:RefreshTokenLifetimeDays` (1–365) |

- Los tokens de acceso están **vinculados al recurso** `<base URL>/mcp` (su audiencia) e incluyen `contextindex.read`. Funcionan en `/mcp`
  y en los endpoints de lectura de la [API HTTP](../http-api/authentication.md), nunca en los endpoints de gestión o administración.
- Cada solicitud vuelve a comprobar el usuario. **Deshabilitar, bloquear o eliminar la cuenta, cambiar la contraseña o cambiar un rol** invalida todos
  los tokens y tokens de actualización del usuario a la vez (el token contiene una huella de la marca de seguridad de la cuenta).
- **Eliminar el cliente** en <span class="ci-ui" data-key="OAuthClients">Clientes OAuth</span> revoca sus consentimientos y todos sus tokens.
- Los clientes pueden revocar sus propios tokens en `/connect/revoke`.
- Los tokens se firman y cifran con claves RSA que ContextIndex genera una sola vez y almacena en `<data directory>/keys/oauth-*.key`,
  cifradas con ASP.NET Core Data Protection. Los operadores pueden proporcionar certificados PKCS#12 en su lugar (`ContextIndex:OAuth:SigningCertificatePath`,
  `EncryptionCertificatePath` y sus contraseñas).

#### Clientes registrados {#registered-clients}

Un administrador registra los clientes OAuth en <span class="ci-ui" data-key="NavDevelopers">Desarrolladores</span> → <span class="ci-ui" data-key="OAuthClients">Clientes OAuth</span>
(`/admin/oauth-clients`, consulte [Clientes OAuth](../administration/oauth-clients.mdx)) o mediante `POST /api/v1/admin/oauth-clients`. Los clientes
son **públicos** (sin secreto), deben usar PKCE y solo pueden usar los tipos de concesión de código de autorización y de token de actualización.

| Campo | Regla y mensaje |
|---|---|
| ID de cliente | Opcional; si está vacío, se genera como `mcp-` seguido de 20 caracteres hexadecimales. <span class="ci-msg">The client ID must be 3-100 characters (letters, digits, '.', '_', ':', '-').</span> Duplicada: <span class="ci-msg">An OAuth client with ID '…' already exists.</span> |
| Nombre para mostrar | <span class="ci-msg">A display name of 1-100 characters is required.</span> Se muestra en la página de consentimiento. |
| URI de redirección | De 1 a 10 (<span class="ci-msg">At least one redirect URI is required.</span>, <span class="ci-msg">At most 10 redirect URIs are allowed.</span>). Cada una debe ser absoluta (<span class="ci-msg">'…' is not an absolute URI.</span>), no debe contener un fragmento ni información de usuario (<span class="ci-msg">'…' must not contain a fragment or user info.</span>) y debe usar `https`, `http://127.0.0.1`, `http://[::1]`, `http://localhost` o un esquema de uso privado basado en un dominio inverso, como `com.example.app:/oauth` (en caso contrario, <span class="ci-msg">'…' is not allowed: use https, http://127.0.0.1, http://[::1] or http://localhost, or a reverse-domain private-use scheme.</span>). |

:::tip[URI de redirección de bucle local sin puerto]

Los agentes de línea de comandos escuchan en un puerto local aleatorio para recibir la redirección. Registre la dirección de bucle local **sin puerto**, por ejemplo,
`http://127.0.0.1/callback` o `http://localhost/callback`: una URI de este tipo acepta cualquier puerto (RFC 8252). Proporcione al agente el ID de cliente si
no puede registrarse por sí mismo.

:::

#### Registro dinámico de clientes {#dynamic-client-registration}

Muchos clientes MCP se registran por sí mismos (RFC 7591) en lugar de solicitar un ID de cliente. Esta función está **desactivada de forma predeterminada**: los administradores registran
los clientes de forma explícita. Actívela con `ContextIndex:RemoteMcp:AllowDynamicClientRegistration=true`. Entonces:

- `POST /connect/register` acepta un documento JSON de metadatos del cliente y responde con `201` e incluye `client_id`, `client_id_issued_at`,
  `client_name`, `redirect_uris`, `grant_types`, `response_types`, `token_endpoint_auth_method: "none"` y `scope`;
- solo se aceptan clientes públicos (`token_endpoint_auth_method` con valor `none` o ausente), los tipos de concesión `authorization_code` y `refresh_token`, el
  tipo de respuesta `code` y URI de redirección de bucle local o HTTPS (no se admiten esquemas de uso privado); el nombre predeterminado es `MCP client`
  y se trunca a 100 caracteres;
- los registros se limitan por dirección del cliente como los inicios de sesión (10 cada 5 minutos de forma predeterminada), se auditan, se marcan como registrados por sí mismos en
  la lista de clientes y su página de consentimiento siempre muestra la advertencia.

Los errores son documentos de error OAuth con estado `400`:

| `error` | `error_description` |
|---|---|
| `invalid_client_metadata` | <span class="ci-msg">The request body must be a JSON client metadata document.</span> · <span class="ci-msg">Client metadata is required.</span> · <span class="ci-msg">Only public clients (token_endpoint_auth_method=none) can be registered.</span> · <span class="ci-msg">Only the authorization_code and refresh_token grant types are supported.</span> · <span class="ci-msg">Only the code response type is supported.</span> |
| `invalid_redirect_uri` | Los mensajes sobre URI de redirección de la tabla anterior |

#### Requisitos de los endpoints de OAuth {#oauth-requirements}

- **HTTPS.** `/connect/*` y `/.well-known/*` solo responden mediante HTTP sin cifrar a clientes de bucle local (modo local, equipos de desarrollo) o cuando
  `ContextIndex:AllowInsecureHttp=true` (TLS termina en un proxy inverso). En caso contrario: `400` con
  `{"error":"invalid_request","error_description":"HTTPS is required."}`.
- **Una dirección pública fija en modo central.** En modo central, sin `ContextIndex:PublicBaseUrl` y sin un valor explícito de
  `AllowedHosts`, el emisor se obtendría del encabezado `Host`, que cualquier cliente puede elegir. En ese caso, los endpoints de OAuth responden con `503`,
  `temporarily_unavailable` y <span class="ci-msg">The OAuth authorization server is unavailable: in central mode its issuer and resource
  must not be taken from the request's Host header. Configure ContextIndex:PublicBaseUrl (or explicit AllowedHosts) and restart the server.</span> El mismo texto se registra como advertencia al iniciar.

## Límites de solicitudes {#rate-limits}

| Qué | Límite | Partición | Configuración |
|---|---|---|---|
| `/mcp` y la API HTTP | Cubeta de tokens: se repone a razón de 240 solicitudes por minuto, con ráfagas de hasta 240 (un minuto completo); hasta 20 solicitudes esperan en una cola | Clave de API; si no la hay, usuario; si no lo hay, dirección del cliente | `ContextIndex:RemoteMcp:RequestsPerMinute`, o `ContextIndex:RateLimiting:ApiRequestsPerMinute`, `ApiBurst` (valor predeterminado: las solicitudes por minuto), `ApiQueueLimit` (20) |
| `/connect/authorize`, `/connect/token`, `/connect/revoke` | 60 por minuto | Dirección del cliente | – |
| `/connect/register` (e inicio de sesión) | 10 cada 5 minutos | Dirección del cliente | `ContextIndex:RateLimiting:AuthPermitLimit`, `AuthWindow` |

Una solicitud rechazada recibe `429 Too Many Requests` con `Retry-After` (segundos) y un documento de problema: título
<span class="ci-msg">Too many requests</span>, detalle <span class="ci-msg">Too many requests. Wait before retrying.</span> El servidor
stdio local no tiene límite de solicitudes. Consulte [Versionado y límites](../http-api/versioning.md) para obtener información sobre la API HTTP.

## Análisis {#analytics}

Cada llamada a una herramienta, en ambos transportes, se registra para el [Análisis de MCP](../user-guide/mcp-analytics.mdx): nombre de la herramienta, transporte (`http` o
`stdio`), resultado (éxito, error, cancelación), duración, tamaños de los argumentos y del resultado, una estimación del número de tokens del resultado
(caracteres ÷ 4) y el proyecto cuando la llamada especifica exactamente uno. El cliente que realiza la llamada se identifica únicamente a partir de la credencial autenticada:
ID de usuario, **ID** de la clave de API, ID de cliente OAuth y método de autenticación. **Los argumentos y los resultados nunca se almacenan.**

El nombre de `clientInfo` que un cliente comunica sobre sí mismo se conserva como una etiqueta no fiable mientras <span class="ci-ui" data-key="StoreMcpClientLabels">Almacenar etiquetas de clientes MCP</span> está activado (Configuración de supervisión; ASCII imprimible, como máximo 64 caracteres). Las solicitudes MCP rechazadas (401/403) generan una
notificación de advertencia cuando hay al menos 20 en 15 minutos (`mcpAuthFailureWarningCount`).

## Clientes HTTP con script {#scripted-clients}

Los clientes MCP como Claude Code y VS Code inicializan su sesión por sí mismos. Un script o un programa pequeño que llame a `/mcp`
directamente debe hacer lo mismo. `/mcp` trabaja con sesiones para los clientes que se inicializan: una solicitud que lleva el
encabezado `MCP-Protocol-Version` pero no un `Mcp-Session-Id` válido recibe `400`, porque solo una solicitud `initialize` puede abrir una sesión.

1. **Envíe primero `initialize`.** No envíe `Mcp-Session-Id` con ella. La respuesta trae un encabezado `Mcp-Session-Id`: guarde su valor.
2. **Envíe `notifications/initialized`** con el encabezado de sesión y después sus solicitudes.
3. **Envíe `Mcp-Session-Id` y `MCP-Protocol-Version` en cada solicitud posterior.** Use la versión del protocolo que envió en `initialize`.
4. **Ante un `404`, la sesión ha caducado** (o el servidor se reinició): ejecute `initialize` de nuevo y use el nuevo ID de sesión.

Una solicitud sin `MCP-Protocol-Version` y sin sesión se acepta para las llamadas `tools/list`, `tools/call` y `ping`, por lo que el `curl`
de una línea de [Conectar un agente de programación](./connect-a-client.md) sigue funcionando. Los scripts que envían el encabezado deben inicializarse.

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

La respuesta es un flujo de eventos, como se describe en [Conectar un agente de programación](./connect-a-client.md). Cierre una sesión que
ya no necesite con `DELETE /mcp` y el encabezado `Mcp-Session-Id`.

## Errores {#errors}

Los problemas de la propia solicitud se indican mediante estados HTTP; los problemas dentro de una llamada a una herramienta son **resultados de la herramienta** con `isError: true` (consulte la
[referencia de herramientas](./tools.md#errors)).

| Estado | Cuándo | Qué hacer |
|---|---|---|
| `401` con `WWW-Authenticate: Bearer resource_metadata="…"` | No hay credenciales | Envíe una clave de API o deje que el cliente ejecute el flujo de OAuth. |
| `401` con `error="invalid_token"`, `error_description="The access token is invalid, expired or revoked."` | Un token OAuth caducado, revocado, emitido para otro recurso, sin `contextindex.read` o cuyo usuario ha cambiado | El cliente actualiza el token o vuelve a iniciar sesión. |
| `401` con `WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."` | Una clave de API desconocida, caducada o revocada, o el propietario de la clave está deshabilitado | Cree una clave nueva. |
| `404` | `RemoteMcp:Enabled=false`, o un proxy no reenvía `/mcp` | Actívelo o corrija el proxy. |
| `400` con el texto `Bad Request: A new session can only be created by an initialize request.` | Una solicitud con `MCP-Protocol-Version` pero sin `Mcp-Session-Id` válido, como la que envía un script que no se inicializó | Envíe `initialize` primero; vea [Clientes HTTP con script](#scripted-clients). |
| `404` después de emitir una sesión | La sesión caducó o el servidor se reinició | Inicialice de nuevo; vea [Clientes HTTP con script](#scripted-clients). |
| `406` | El encabezado `Accept` no incluye `application/json` o `text/event-stream` | Envíe ambos. |
| `429` | Límite de solicitudes | Espere `Retry-After` segundos. |
| `400` / `503` en `/connect/*` | Requisito de HTTPS o de `PublicBaseUrl` | Consulte [Requisitos de los endpoints de OAuth](#oauth-requirements). |

## Configuración {#configuration}

| Clave | Predeterminado | Efecto |
|---|---|---|
| `ContextIndex:RemoteMcp:Enabled` | `true` | Ofrece `/mcp`. |
| `ContextIndex:RemoteMcp:RequestsPerMinute` | `240` | Tasa de reposición del cubeta de tokens de la API y de MCP. |
| `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` | `false` | Permite el autorregistro según RFC 7591 en `/connect/register`. |
| `ContextIndex:OAuth:Enabled` | `true` | El servidor de autorización integrado y los tokens OAuth en `/mcp` y la API de lectura. |
| `ContextIndex:OAuth:AccessTokenLifetimeMinutes` | `60` | 5–1440. |
| `ContextIndex:OAuth:RefreshTokenLifetimeDays` | `14` | 1–365. |
| `ContextIndex:OAuth:SigningCertificatePath` / `…Password`, `EncryptionCertificatePath` / `…Password` | – | Certificados PKCS#12 en lugar de las claves generadas. |
| `ContextIndex:PublicBaseUrl` | – | Dirección pública; fija el emisor y el recurso `<PublicBaseUrl>/mcp`. Obligatoria para OAuth en modo central, salvo que `AllowedHosts` tenga un valor explícito. |
| `ContextIndex:AllowInsecureHttp` | `false` | Acepta HTTP sin cifrar en los endpoints de OAuth (TLS en un proxy). |

Como variables de entorno, `:` se convierte en `__` (por ejemplo, `ContextIndex__RemoteMcp__AllowDynamicClientRegistration=true`). Todas las claves:
[Referencia de configuración](../administration/configuration-reference.mdx).

## Páginas relacionadas {#related-pages}

- [Conectar un agente de programación](./connect-a-client.md).
- [Referencia de herramientas](./tools.md).
- [Acceso a la API](../user-guide/api-access.mdx) y [Clientes OAuth](../administration/oauth-clients.mdx).
- [Autenticación de la API HTTP](../http-api/authentication.md).
- [Refuerzo de la seguridad](../administration/security-hardening.md).
