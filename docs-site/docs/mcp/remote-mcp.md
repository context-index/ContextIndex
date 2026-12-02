---
title: Remote MCP over HTTP
description: The /mcp endpoint of the web host – API keys, the embedded OAuth 2.1 authorization server with discovery, PKCE, consent and dynamic client registration, rate limits, analytics, configuration and every error.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

A running ContextIndex web host serves MCP over **Streamable HTTP** at `/mcp`, for agents on other machines, in containers or for a
whole team. Every request is authenticated, rate limited and limited to the projects of the user behind it. This page covers how
callers authenticate, what the limits are and what each error means.

## The endpoint {#the-endpoint}

| | |
|---|---|
| Address | `<base URL>/mcp`, for example `https://contextindex.example.org/mcp`. The <span class="ci-ui" data-key="Endpoint">Endpoint</span> on the [Integrations &amp; MCP](./connect-a-client.md#remote-http-tab) page shows yours. |
| Methods | `POST` · `GET` · `DELETE` |
| Request headers | `Content-Type: application/json`, `Accept: application/json, text/event-stream`, and the credentials |
| Response | `text/event-stream` with one `message` event per request |
| Switch | `ContextIndex:RemoteMcp:Enabled` (default `true`). When `false`, `/mcp` does not exist and the Developers page shows a warning. |

The base URL is `ContextIndex:PublicBaseUrl` when it is set, otherwise the scheme and host of the request. Behind a reverse proxy, set
`PublicBaseUrl` (and the trusted proxies) so that OAuth metadata and generated snippets name the public address; see
[Deployment modes](../administration/deployment-modes.mdx).

## Who may call it {#authentication}

| Credential | How it is sent | Result |
|---|---|---|
| **API key** | `Authorization: Bearer cix_…` or `X-Api-Key: cix_…` | The key owner's read access, optionally limited to the key's projects |
| **OAuth access token** | `Authorization: Bearer <token>` | The signed-in user's read access, after consent |
| Browser session | The session cookie of the web interface | The user's read access (useful only for browser-based tools on the same origin) |

All of them are **read-only** on `/mcp`: the built-in tools only read, and API keys and OAuth tokens never carry administrator rights or
the right to manage a project (a Manage grant), not even when they belong to an administrator. The one exception is the scope
`mcp:write` (an API key setting or an OAuth scope the user consents to): it lets **MCP tools of plugins** that change data act within the
projects the user may manage, once an administrator has switched those tools on under
[Extension points](../administration/plugins.mdx#extension-points). Every such call is audited. Permission changes (grants, roles, a disabled account) take effect within 20
seconds.

### API keys {#api-keys}

API keys are the simplest credential for agents. Each user creates their own on the page
[API Access](../user-guide/api-access.mdx) (side navigation <span class="ci-ui" data-key="NavDevelopers">Developers</span> → <span class="ci-ui" data-key="NavApiAccess">API
Access</span>), or with `POST /api/v1/account/api-keys` from a browser session.

| Property | Rule |
|---|---|
| Format | `cix_` followed by 43 random characters (32 random bytes, Base64 URL). Only a SHA-256 hash is stored. |
| Shown | **Once**, when the key is created. Afterwards only its public prefix (the first 12 characters) is visible. |
| Name | 1 to 100 characters. |
| Expiry | 1 to 3650 days, or never. Expired keys are rejected. |
| Projects | All projects the owner can read, or a selection of them. The owner must be able to read every selected project. |
| Owner | Disabling, locking or deleting the owner makes the key unusable. |
| Revocation | Immediate, on the API Access page or with `DELETE /api/v1/account/api-keys/{id}`; administrators can revoke anyone's key. |
| Last use | Recorded at most every 5 minutes; shown on the API Access and Integrations &amp; MCP pages. |

Both header forms are equivalent. `Authorization: Bearer` must be spelled exactly like that, with the key starting with `cix_`;
everything else in `Authorization: Bearer` is treated as an OAuth token.

:::warning[Keep keys out of repositories]

Configuration files such as `.mcp.json` or `.cursor/mcp.json` are often committed. Reference the key through an environment variable
(`${CONTEXTINDEX_API_KEY}` in Claude Code, `${input:…}` in VS Code) or keep the file outside the repository. A leaked key is revoked
on the API Access page; nothing else needs to change.

:::

### OAuth {#oauth}

ContextIndex contains an **OAuth 2.1 authorization server** (OpenIddict) that follows the MCP authorization specification. Clients
that support MCP OAuth (Claude Code, VS Code and others) need only the URL: they discover the server, sign the user in through the
browser and refresh their tokens themselves. No key is copied by hand. The server is on by default (`ContextIndex:OAuth:Enabled`).

#### How a client signs in {#oauth-flow}

1. The client calls `/mcp` without a token and receives `401` with
   `WWW-Authenticate: Bearer resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.
2. It reads the **protected resource metadata** (RFC 9728) at that address (also served at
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

3. It reads the **authorization server metadata** at `/.well-known/oauth-authorization-server` (or
   `/.well-known/openid-configuration`): issuer, endpoints, `code_challenge_methods_supported: ["S256"]`, the scopes and, when dynamic
   registration is on, `registration_endpoint`. Every client is public (PKCE, no secret), so `token_endpoint_auth_methods_supported`
   and `revocation_endpoint_auth_methods_supported` list only `none`.
4. It registers itself, if it has no client ID yet and [dynamic registration](#dynamic-client-registration) is on.
5. It opens the browser at `/connect/authorize` with the **authorization code flow and PKCE** (`S256` only), the scopes and
   `resource=<base URL>/mcp` (RFC 8707).
6. The user signs in to ContextIndex (local account or company single sign-on) and answers the [consent page](#consent).
7. The client redeems the code at `/connect/token` and receives an access token and, with `offline_access`, a refresh token.
8. It calls `/mcp` with `Authorization: Bearer <access token>`.

#### Endpoints {#oauth-endpoints}

| Endpoint | Purpose |
|---|---|
| `/.well-known/oauth-protected-resource/mcp`, `/.well-known/oauth-protected-resource` | Protected resource metadata (RFC 9728) |
| `/.well-known/oauth-authorization-server`, `/.well-known/openid-configuration` | Authorization server metadata |
| `/.well-known/jwks` | Public signing keys |
| `/connect/authorize` | Authorization (GET or POST); signs the user in and shows the consent page |
| `/connect/token` | Token endpoint: grants `authorization_code` and `refresh_token` only |
| `/connect/revoke` | Token revocation (RFC 7009) |
| `/connect/register` | Dynamic client registration (RFC 7591); answers `404` unless it is switched on |

#### Scopes {#scopes}

| Scope | Shown on the consent page as | Meaning |
|---|---|---|
| `contextindex.read` | <span class="ci-ui" data-key="OAuthScopeRead">search and read knowledge of your projects</span> | The read scope. Always granted, also when the client does not ask for it. Required on every token. |
| `mcp:write` | <span class="ci-ui" data-key="OAuthScopeMcpWrite">change data in the projects you manage through plugin MCP tools</span> | Only when requested and consented. On `/mcp` only, for plugin MCP tools that change data; the HTTP API stays read-only. |
| `openid` | <span class="ci-ui" data-key="OAuthScopeOpenId">confirm your identity</span> | OpenID Connect sign-in |
| `profile` | <span class="ci-ui" data-key="OAuthScopeProfile">your user name</span> | The user name in the identity token |
| `offline_access` | <span class="ci-ui" data-key="OAuthScopeOffline">stay connected until revoked (refresh tokens)</span> | Issues a refresh token |

Other requested scopes are ignored. Clients registered before `mcp:write` existed may request it too: ContextIndex adds the scope to
every client when it starts (audited as `oauth.client-updated`); the user still decides on the consent page.

#### The consent page {#consent}

After signing in, the user sees <span class="ci-ui" data-key="OAuthConsentTitle">Authorize application</span>:

- <span class="ci-ui">&lt;client name&gt; requests access to ContextIndex as &lt;user&gt;.</span>
- <span class="ci-ui">Client ID &lt;id&gt;; you will be returned to &lt;address&gt;.</span>: check that the address is the one of your
  tool (for a local agent, `http://127.0.0.1:…` or `http://localhost:…`).
- For self-registered clients, a warning: <span class="ci-ui" data-key="OAuthConsentDynamicWarning">This application registered itself and was not reviewed by an
  administrator. Only continue if you started this sign-in yourself.</span>
- The requested scopes with their meaning (table above).
- <span class="ci-ui" data-key="OAuthConsentReadOnly">Access is read-only: the application can search and read the projects you can access, but can never change
  data or administer ContextIndex. It ends when you change your password or an administrator removes the application.</span>
  When the client asks for `mcp:write`, a warning replaces it: <span class="ci-ui" data-key="OAuthConsentMcpWrite">The application also asks to change data: MCP tools
  of plugins may create, change or delete content in the projects you may manage, on your behalf. Every call is recorded in the audit
  log. Approve only applications you trust.</span>
- The buttons <span class="ci-ui" data-key="OAuthConsentDeny">Deny</span> and <span class="ci-ui" data-key="OAuthConsentApprove">Allow read-only access</span> (with `mcp:write`:
  <span class="ci-ui" data-key="OAuthConsentApproveWrite">Allow access</span>).

The decision is remembered per user, client and scopes: the next sign-in of the same client skips the page, unless it asks for a scope
not consented yet (such as `mcp:write`), asks for the page again (`prompt=consent`) or registered itself (self-registered clients always ask). <span class="ci-ui" data-key="OAuthConsentDeny">Deny</span> returns the
OAuth error `access_denied` to the client. When the request is broken or the client is unknown, the page shows
<span class="ci-msg" data-key="OAuthConsentInvalid">This authorization request is invalid or the application is not registered.</span>

#### Tokens {#tokens}

| | Lifetime | Setting |
|---|---|---|
| Authorization code | 2 minutes | – |
| Access token | 60 minutes | `ContextIndex:OAuth:AccessTokenLifetimeMinutes` (5–1440) |
| Refresh token | 14 days, renewed on every use | `ContextIndex:OAuth:RefreshTokenLifetimeDays` (1–365) |

- Access tokens are **bound to the resource** `<base URL>/mcp` (their audience) and carry `contextindex.read`. They work on `/mcp`
  and on the read endpoints of the [HTTP API](../http-api/authentication.md), never on management or administration endpoints.
- Every request re-checks the user. **Disabling, locking or deleting the account, a password change or a role change** invalidates all
  of the user's tokens and refresh tokens at once (the token carries a fingerprint of the account's security stamp).
- **Deleting the client** under <span class="ci-ui" data-key="OAuthClients">OAuth clients</span> revokes its consents and all its tokens.
- Clients can revoke their own tokens at `/connect/revoke`.
- Tokens are signed and encrypted with RSA keys that ContextIndex generates once and stores in `<data directory>/keys/oauth-*.key`,
  encrypted with ASP.NET Core Data Protection. Operators can supply PKCS#12 certificates instead (`ContextIndex:OAuth:SigningCertificatePath`,
  `EncryptionCertificatePath` and their passwords).

#### Registered clients {#registered-clients}

An administrator registers OAuth clients under <span class="ci-ui" data-key="NavDevelopers">Developers</span> → <span class="ci-ui" data-key="OAuthClients">OAuth clients</span>
(`/admin/oauth-clients`, see [OAuth clients](../administration/oauth-clients.mdx)) or with `POST /api/v1/admin/oauth-clients`. Clients
are **public** (no secret), must use PKCE and may only use the authorization code and refresh token grants.

| Field | Rule and message |
|---|---|
| Client ID | Optional; generated as `mcp-` plus 20 hex characters when empty. <span class="ci-msg">The client ID must be 3-100 characters (letters, digits, '.', '_', ':', '-').</span> Duplicate: <span class="ci-msg">An OAuth client with ID '…' already exists.</span> |
| Display name | <span class="ci-msg">A display name of 1-100 characters is required.</span> It is shown on the consent page. |
| Redirect URIs | 1 to 10 (<span class="ci-msg">At least one redirect URI is required.</span>, <span class="ci-msg">At most 10 redirect URIs are allowed.</span>). Each must be absolute (<span class="ci-msg">'…' is not an absolute URI.</span>) without fragment or user info (<span class="ci-msg">'…' must not contain a fragment or user info.</span>), and use `https`, `http://127.0.0.1`, `http://[::1]`, `http://localhost` or a reverse-domain private-use scheme such as `com.example.app:/oauth` (otherwise <span class="ci-msg">'…' is not allowed: use https, http://127.0.0.1, http://[::1] or http://localhost, or a reverse-domain private-use scheme.</span>). |

:::tip[Loopback redirect URIs without a port]

Command-line agents listen on a random local port for the redirect. Register the loopback address **without a port**, for example
`http://127.0.0.1/callback` or `http://localhost/callback`: such a URI accepts any port (RFC 8252). Give the agent the client ID if it
cannot register itself.

:::

#### Dynamic client registration {#dynamic-client-registration}

Many MCP clients register themselves (RFC 7591) instead of asking for a client ID. This is **off by default**: administrators register
clients explicitly. Switch it on with `ContextIndex:RemoteMcp:AllowDynamicClientRegistration=true`. Then:

- `POST /connect/register` accepts a JSON client metadata document and answers `201` with `client_id`, `client_id_issued_at`,
  `client_name`, `redirect_uris`, `grant_types`, `response_types`, `token_endpoint_auth_method: "none"` and `scope`;
- only public clients (`token_endpoint_auth_method` `none` or missing), the grants `authorization_code` and `refresh_token`, the
  response type `code`, and loopback or HTTPS redirect URIs are accepted (no private-use schemes); the name defaults to `MCP client`
  and is cut to 100 characters;
- registrations are limited per client address like sign-ins (10 per 5 minutes by default), audited, marked as self-registered in
  the client list, and their consent page always shows the warning.

Errors are OAuth error documents with status `400`:

| `error` | `error_description` |
|---|---|
| `invalid_client_metadata` | <span class="ci-msg">The request body must be a JSON client metadata document.</span> · <span class="ci-msg">Client metadata is required.</span> · <span class="ci-msg">Only public clients (token_endpoint_auth_method=none) can be registered.</span> · <span class="ci-msg">Only the authorization_code and refresh_token grant types are supported.</span> · <span class="ci-msg">Only the code response type is supported.</span> |
| `invalid_redirect_uri` | The redirect URI messages of the table above |

#### Requirements of the OAuth endpoints {#oauth-requirements}

- **HTTPS.** `/connect/*` and `/.well-known/*` answer plain HTTP only from loopback clients (local mode, developer machines) or when
  `ContextIndex:AllowInsecureHttp=true` (TLS ends at a reverse proxy). Otherwise: `400` with
  `{"error":"invalid_request","error_description":"HTTPS is required."}`.
- **A fixed public address in central mode.** In central mode without `ContextIndex:PublicBaseUrl` and without explicit
  `AllowedHosts`, the issuer would come from the `Host` header that any client chooses. The OAuth endpoints then answer `503` with
  `temporarily_unavailable` and <span class="ci-msg">The OAuth authorization server is unavailable: in central mode its issuer and
  resource must not be taken from the request's Host header. Configure ContextIndex:PublicBaseUrl (or explicit AllowedHosts) and
  restart the server.</span> The same text is logged as a warning at startup.

## Rate limits {#rate-limits}

| What | Limit | Partition | Settings |
|---|---|---|---|
| `/mcp` and the HTTP API | Token bucket: refilled with 240 requests per minute, bursts up to 240 (a whole minute), up to 20 requests wait in a queue | API key, else user, else client address | `ContextIndex:RemoteMcp:RequestsPerMinute`, or `ContextIndex:RateLimiting:ApiRequestsPerMinute`, `ApiBurst` (default: the requests per minute), `ApiQueueLimit` (20) |
| `/connect/authorize`, `/connect/token`, `/connect/revoke` | 60 per minute | Client address | – |
| `/connect/register` (and sign-in) | 10 per 5 minutes | Client address | `ContextIndex:RateLimiting:AuthPermitLimit`, `AuthWindow` |

A rejected request gets `429 Too Many Requests` with `Retry-After` (seconds) and a problem document: title
<span class="ci-msg">Too many requests</span>, detail <span class="ci-msg">Too many requests. Wait before retrying.</span> The local
stdio server has no rate limit. See [Versioning and limits](../http-api/versioning.md) for the HTTP API side.

## Analytics {#analytics}

Every tool call, on both transports, is recorded for [MCP analytics](../user-guide/mcp-analytics.mdx): tool name, transport (`http` or
`stdio`), outcome (success, error, cancelled), duration, the sizes of arguments and result and an estimated token count of the result
(characters ÷ 4), and the project when the call names exactly one. The caller is identified only from the authenticated credential:
user id, API key **id**, OAuth client id and the authentication method. **Arguments and results are never stored.**

The `clientInfo` name that a client reports about itself is kept as an untrusted label while <span class="ci-ui" data-key="StoreMcpClientLabels">Store MCP client
labels</span> is on (Monitoring settings; printable ASCII, at most 64 characters). Rejected MCP requests (401/403) raise a warning
notification when there are at least 20 in 15 minutes (`mcpAuthFailureWarningCount`).

## Scripted HTTP clients {#scripted-clients}

MCP clients such as Claude Code and VS Code initialize their session by themselves. A script or a small program that calls `/mcp`
directly must do the same. `/mcp` runs stateful for clients that initialize: a request that carries the `MCP-Protocol-Version`
header but no valid `Mcp-Session-Id` is answered with `400`, because only an `initialize` request may open a session.

1. **Send `initialize` first.** Do not send `Mcp-Session-Id` with it. The response carries an `Mcp-Session-Id` header: keep its value.
2. **Send `notifications/initialized`** with the session header, then your requests.
3. **Send `Mcp-Session-Id` and `MCP-Protocol-Version` on every later request.** Use the protocol version that you sent in `initialize`.
4. **On `404`, the session has expired** (or the server restarted): run `initialize` again and use the new session ID.

A request without `MCP-Protocol-Version` and without a session is accepted for the calls `tools/list`, `tools/call` and `ping`, so the
one-line `curl` of [Connect a coding agent](./connect-a-client.md) still works. Scripts that send the header must initialize.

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

The answer is an event stream, as in [Connect a coding agent](./connect-a-client.md). Close a session you no longer need with
`DELETE /mcp` and the `Mcp-Session-Id` header.

## Errors {#errors}

Problems with the request itself are HTTP statuses; problems inside a tool call are **tool results** with `isError: true` (see the
[tool reference](./tools.md#errors)).

| Status | When | What to do |
|---|---|---|
| `401` with `WWW-Authenticate: Bearer resource_metadata="…"` | No credentials | Send an API key, or let the client run the OAuth flow. |
| `401` with `error="invalid_token"`, `error_description="The access token is invalid, expired or revoked."` | An OAuth token that is expired, revoked, issued for another resource, without `contextindex.read`, or whose user changed | The client refreshes the token or signs in again. |
| `401` with `WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."` | An unknown, expired or revoked API key, or the key owner is disabled | Create a new key. |
| `404` | `RemoteMcp:Enabled=false`, or a proxy does not forward `/mcp` | Switch it on or fix the proxy. |
| `400` with the text `Bad Request: A new session can only be created by an initialize request.` | A request with `MCP-Protocol-Version` but without a valid `Mcp-Session-Id`, which a script sends when it did not initialize | Send `initialize` first; see [Scripted HTTP clients](#scripted-clients). |
| `404` after a session was issued | The session expired or the server restarted | Initialize again; see [Scripted HTTP clients](#scripted-clients). |
| `406` | The `Accept` header lacks `application/json` or `text/event-stream` | Send both. |
| `429` | Rate limit | Wait `Retry-After` seconds. |
| `400` / `503` on `/connect/*` | HTTPS or `PublicBaseUrl` requirement | See [Requirements of the OAuth endpoints](#oauth-requirements). |

## Configuration {#configuration}

| Key | Default | Effect |
|---|---|---|
| `ContextIndex:RemoteMcp:Enabled` | `true` | Serve `/mcp`. |
| `ContextIndex:RemoteMcp:RequestsPerMinute` | `240` | Rate of the API and MCP token bucket. |
| `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` | `false` | Allow RFC 7591 self-registration at `/connect/register`. |
| `ContextIndex:OAuth:Enabled` | `true` | The embedded authorization server and OAuth tokens on `/mcp` and the read API. |
| `ContextIndex:OAuth:AccessTokenLifetimeMinutes` | `60` | 5–1440. |
| `ContextIndex:OAuth:RefreshTokenLifetimeDays` | `14` | 1–365. |
| `ContextIndex:OAuth:SigningCertificatePath` / `…Password`, `EncryptionCertificatePath` / `…Password` | – | PKCS#12 certificates instead of the generated keys. |
| `ContextIndex:PublicBaseUrl` | – | Public address; fixes the issuer and the resource `<PublicBaseUrl>/mcp`. Required for OAuth in central mode unless `AllowedHosts` is explicit. |
| `ContextIndex:AllowInsecureHttp` | `false` | Accept plain HTTP on the OAuth endpoints (TLS at a proxy). |

As environment variables, `:` becomes `__` (for example `ContextIndex__RemoteMcp__AllowDynamicClientRegistration=true`). All keys:
[Configuration reference](../administration/configuration-reference.mdx).

## Related pages {#related-pages}

- [Connect a coding agent](./connect-a-client.md).
- [Tool reference](./tools.md).
- [API Access](../user-guide/api-access.mdx) and [OAuth clients](../administration/oauth-clients.mdx).
- [HTTP API authentication](../http-api/authentication.md).
- [Security hardening](../administration/security-hardening.md).
