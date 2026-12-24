---
title: Authentication
description: How the HTTP API recognizes the caller (browser session, API key, OAuth access token), the CSRF header, which endpoints need which role, and 401 versus 403.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Every endpoint of `/api/v1` except `GET /api/v1/health` needs an authenticated caller. ContextIndex accepts three kinds of credentials.
What a caller may do depends on the kind of credential **and** on the user's role and project permissions.

| Credential | How it is sent | Can do |
|---|---|---|
| [Browser session](#browser-session) | The cookie `ContextIndex.Auth` from signing in at `/account/login` | Everything the user's role and project permissions allow. State-changing requests also need the [CSRF header](#the-csrf-header). |
| [API key](#api-keys) | `X-Api-Key: cix_…` or `Authorization: Bearer cix_…` | Depends on the key's [scopes](#key-scopes): `read` (every key) reads knowledge and graph explorer endpoints, the OpenAPI document and `/mcp`; `write` adds the owner's management, indexing, chat and notification endpoints; `admin` adds administration (administrators' keys only). Always at most what the owner may do, for the owner's projects (optionally fewer). |
| [OAuth access token](#oauth-access-tokens) | `Authorization: Bearer <access token>` | **Read only**: the same endpoints as an API key, for the user's projects. Issued to MCP clients by the built-in authorization server. |

## How the credential is chosen {#how-the-credential-is-chosen}

The server looks at each request in this order:

1. An `X-Api-Key` header, or an `Authorization` header that starts with `Bearer cix_`: the request is checked as an **API key**.
   `X-Api-Key` wins when both are present.
2. Otherwise, when the OAuth server is enabled (`ContextIndex:OAuth:Enabled`, default `true`) and the request has
   `Authorization: Bearer <token>` with a non-empty token: the token is checked as an **OAuth access token**.
3. Otherwise the **session cookie** is used. `Authorization: Bearer` with an empty token is no credential: a client with an empty token
   field still works with the browser session (this is what the API reference at `/api/docs` relies on).

A credential that is present but invalid is not silently ignored: the request is answered with `401`.

## Browser session {#browser-session}

Signing in to the web interface (local account at `/account/login`, or single sign-on) creates the session cookie.

| Property | Value |
|---|---|
| Name | `ContextIndex.Auth` |
| Flags | `HttpOnly`, `SameSite=Lax`; `Secure` always in Central mode (unless `ContextIndex:AllowInsecureHttp` is `true`), otherwise when the request uses HTTPS |
| Lifetime | 8 hours, sliding (each use extends it); a session cookie, not stored after the browser closes |
| Re-validation | About every minute (`ContextIndex:Security:SessionRevalidationInterval`, default `00:01:00`): a disabled or locked-out account, a changed password or reset security stamp ends the session. A user who changes their own password ends every session of the account this way, the current one included, and its OAuth tokens; API keys keep working. |

Browser sessions pass every endpoint their user may use. API keys pass the management, chat, monitoring and notification endpoints only
with the `write` scope and the administration endpoints only with the `admin` scope; OAuth tokens never do. The account's own
credentials (password, recovery codes, sign-in methods) are changed only in a browser session.

For unauthenticated calls to `/api`, `/mcp` and `/openapi` the server never redirects to the sign-in page. Every `401` carries a
`WWW-Authenticate: Bearer` challenge (RFC 9110), whichever part of the server produced it. Without credentials:

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="Use an API key (X-Api-Key or Authorization: Bearer cix_...)"
```

With an API key (`X-Api-Key` or `Authorization: Bearer cix_...`) that is unknown, expired or revoked, or whose owner is disabled:

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."
```

An invalid OAuth access token on `/mcp` gets the OAuth challenge with `resource_metadata` ([OAuth access tokens](#oauth-access-tokens)).

A script that needs a management endpoint can sign in like the browser (see the example
[Trigger indexing](./index.md#example-indexing)). Prefer API keys wherever read access is enough.

## The CSRF header {#the-csrf-header}

Cookie-authenticated requests that change something (every method except `GET`, `HEAD` and `OPTIONS`) on the management, chat,
monitoring, notification, project database and administration endpoints must carry:

```text
X-Requested-With: ContextIndex
```

Browsers cannot send this header to another site's server without a CORS preflight, and ContextIndex does not enable CORS, so a foreign
web page cannot make your browser change data in ContextIndex. Requests authenticated with an API key or an OAuth token are exempt (a
browser never attaches those by itself), but they cannot reach these endpoints anyway.

Without the header the answer is `403`:

```json
{ "title": "CSRF check failed", "status": 403, "detail": "Missing X-Requested-With: ContextIndex header." }
```

The API reference at `/api/docs` prefills the header for state-changing operations.

## API keys {#api-keys}

API keys are for scripts, CI jobs and MCP clients that only read. Create and revoke them under <span class="ci-ui" data-key="NavApiAccess">API Access</span> in
the web interface (see [API access](../user-guide/api-access.mdx)) or with the API itself.

### Format and storage {#key-format}

- A key is `cix_` followed by 43 characters (32 random bytes, Base64url): for example `cix_EXAMPLEonlyNotARealKey000000000000000000000`.
- The **secret is shown once**, in the response that creates it. ContextIndex stores only its SHA-256 hash and the **prefix** (the
  first 12 characters, `cix_EXAMPLEo`), which lists show to tell keys apart.
- Each key has an owner (the user who created it, or another user when an administrator creates it), a name, an optional expiry and an
  optional list of projects.

### Sending a key {#sending-a-key}

```bash
curl -H "X-Api-Key: cix_…" http://127.0.0.1:5184/api/v1/projects
curl -H "Authorization: Bearer cix_…" http://127.0.0.1:5184/api/v1/projects
```

Both headers are equivalent. In `Authorization`, write `Bearer` exactly like this (capital B, one space) before the key.

### What a key can do: scopes {#key-scopes}

| Scope | Adds | Who can have it |
|---|---|---|
| `read` | The knowledge and graph explorer endpoints, `/openapi/v1.json` and `/mcp`. Every key has it; a key created without scopes (every key created before scopes existed) is read-only. | Everyone |
| `write` | The owner's non-administrative actions over `/api/v1`: project management and indexing of the projects the owner may manage, runs, chat, monitoring of readable projects, the owner's notification settings and language. | Everyone (it never exceeds the owner's rights) |
| `admin` | Administration (`/api/v1/admin/…`, creating and deleting projects, creating keys for other users). Implies `write`. | Keys of administrators, without a project list |

- Scopes apply **only on the HTTP API**: on `/mcp` every key reads, whatever its scopes.
- Changes of database infrastructure (connectors, the management database, project databases) need, besides the `admin` scope, `ContextIndex:Api:AllowInfrastructureWithApiKeys=true` on the server (off by default); otherwise they answer `403`.
- A key never does more than its owner may do **now**: a demoted administrator's `admin` key loses administration at once, and a
  disabled owner's keys stop working.
- The owner's credentials are never reachable with a key: changing the password, recovery codes and sign-in methods needs a browser
  session.
- A request with an API key needs no CSRF header (browsers never send keys by themselves).

### What a key can read {#what-a-key-can-read}

- Without the `write` or `admin` scope a key is **read-only**: it reaches the knowledge and graph explorer endpoints,
  `/openapi/v1.json` and `/mcp`. Every other endpoint answers `403`, also for a key of an administrator.
- Without a project list, the key reads what its owner can read **now**. With a project list, it reads the **intersection** of the list
  and the owner's current access: removing a permission from the owner also removes it from the key. Permission changes take effect
  within about 20 seconds.
- A key of a disabled user stops working.

### Creating a key with the API {#creating-a-key}

`POST /api/v1/account/api-keys` with a browser session and the CSRF header (or with a key that has the `admin` scope):

```json
{ "name": "CI pipeline", "projectIds": ["shop-docs"], "expiresInDays": 90, "scopes": ["write"] }
```

`projectIds`, `expiresInDays` and `scopes` are optional (no list: the owner's access; no expiry: valid until revoked; no scopes:
read-only). Administrators may add `"ownerUserId"` to issue a key for another user. A key with the `admin` scope can create keys too,
never with more scopes than it has itself. On the server, `contextindex api-keys create --user <name> --scope write --expires-in-days 90`
issues a key without a browser ([CLI remote mode](../cli/remote-mode.md)). The response contains the secret:

```json
{ "id": "dc0029b5-1898-4ca1-9d62-4a2e93e4ef55", "name": "CI pipeline", "prefix": "cix_EXAMPLEo",
  "secret": "cix_EXAMPLEonlyNotARealKey000000000000000000000", "expiresAt": "2027-02-20T21:18:44+00:00", "projectIds": ["shop-docs"] }
```

| Message | Status | Cause | Solution |
|---|---|---|---|
| <span class="ci-msg" data-key="Svc_ApiKeyNameRequired">A name of 1-100 characters is required.</span> | 400 (field `name`) | Empty name or more than 100 characters | Give the key a short name. |
| <span class="ci-msg" data-key="Svc_ApiKeyExpiryRange">Expiry must be between 1 and 3650 days.</span> | 400 (field `expiresInDays`) | `expiresInDays` below 1 or above 3650 | Use 1 to 3650, or leave it out for no expiry. |
| <span class="ci-msg">Unknown project(s): \{0}</span> | 400 (field `projectIds`) | A project id in the list does not exist | Use the project ids shown under <span class="ci-ui" data-key="DiagRptProjects">Projects</span>. |
| <span class="ci-msg" data-key="Svc_ApiKeyProjectsNotReadable">You can only scope keys to projects you can read.</span> | 403 | The list contains a project you cannot read | Remove it, or ask an administrator for read access. |
| <span class="ci-msg" data-key="Svc_ApiKeySignInRequired">API keys can only be created by signed-in users.</span> | 403 | The request was made with an OAuth token or an API key without the `admin` scope | Create keys with a browser session or an `admin` key. |
| <span class="ci-msg">Unknown scope: use read, write or admin.</span> | 400 (field `scopes`) | A scope other than `read`, `write`, `admin` | Use those three. |
| <span class="ci-msg" data-key="Svc_ApiKeyAdminScopeNeedsAdministrator">Only keys of administrators can have the admin scope.</span> | 400 (field `scopes`) | The owner is not an administrator | Use `write`, or issue the key for an administrator. |
| <span class="ci-msg" data-key="Svc_ApiKeyAdminScopeAllProjects">Keys with the admin scope cannot be limited to projects.</span> | 400 (field `projectIds`) | `admin` together with a project list | Leave out the list. |
| <span class="ci-msg" data-key="Svc_ApiKeyScopeExceedsCaller">An API key cannot create a key with more scopes than it has itself.</span> | 403 | An `admin` key asked for more than it has | Ask for fewer scopes. |
| <span class="ci-msg" data-key="Svc_ApiKeyOtherUsersAdminOnly">Only administrators can create keys for other users.</span> | 403 | Creating a key for another user without the administrator role | Ask an administrator. |

### Listing and revoking {#listing-and-revoking}

| Request | Effect |
|---|---|
| `GET /api/v1/account/api-keys` | Your keys: `id`, `name`, `prefix`, `ownerUserId`, `projectIds`, `createdAt`, `expiresAt`, `lastUsedAt` (updated at most every 5 minutes), `revokedAt`. Never the secret or its hash. |
| `GET /api/v1/account/api-keys?all=true` | Administrators: the keys of all users. |
| `DELETE /api/v1/account/api-keys/{id}` | Revokes the key immediately (`204`). Your own keys; administrators any key. Revoking an already revoked key also answers `204`. |

Revoke messages: <span class="ci-msg" data-key="Svc_ApiKeyNotFound">API key not found.</span> (`404`), <span class="ci-msg" data-key="Svc_ApiKeyCannotRevoke">You cannot revoke this key.</span>
(`403`, the key belongs to another user and you are not an administrator).

Unknown, expired and revoked keys are answered with `401` like a missing credential. Creating and revoking keys is written to the audit
log (`apikey.created`, `apikey.revoked`).

## OAuth access tokens {#oauth-access-tokens}

MCP clients that support OAuth (for example Claude Code or VS Code) get access tokens from ContextIndex's built-in OAuth 2.1
authorization server; the user signs in and confirms the access once. The flow, the client registration and the endpoints are described
in [Remote MCP over HTTP](../mcp/remote-mcp.md).

The same tokens are accepted by the knowledge and graph explorer endpoints of the HTTP API:

```bash
curl -H "Authorization: Bearer <access token>" http://127.0.0.1:5184/api/v1/search?q=orders
```

A token is accepted when:

- its signature, encryption, lifetime and issuer are valid and it has not been revoked;
- its audience is the MCP resource of this server, `<base URL>/mcp` (`ContextIndex:PublicBaseUrl` when set, otherwise derived from the
  request);
- it has the scope `contextindex.read`;
- its user still exists, is enabled, is not locked out and has not changed credentials since the token was issued.

Tokens carry no roles and are read-only, except that the scope `mcp:write`, when the user consented to it, lets plugin MCP tools on `/mcp` change data ([Remote MCP](../mcp/remote-mcp.md#authentication)). Access tokens live 60 minutes by default (`ContextIndex:OAuth:AccessTokenLifetimeMinutes`);
refresh tokens 14 days (`ContextIndex:OAuth:RefreshTokenLifetimeDays`). A rejected token gets `401` with
`WWW-Authenticate: Bearer error="invalid_token", error_description="The access token is invalid, expired or revoked.", resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.

## Roles and project permissions {#roles-and-project-permissions}

| Role | Meaning |
|---|---|
| Administrator | All projects, all administration. Checked again in the database on every administration request, so a demoted or disabled administrator loses access at once. |
| Maintainer | Reads the projects granted to them and manages (settings, folders, indexing) the projects granted with **Manage**. |
| Reader | Reads the projects granted to them. |

Grants are made per project or for all projects, to users, roles or groups of the identity provider: see
[Users and access](../administration/users-and-access.mdx). Non-administrators see only granted projects (deny by default). The role
caps every grant, whichever way it reaches the user: for a Reader a **Manage** grant, also one to a group, counts as **Read**
([The role caps every grant](../administration/users-and-access.mdx#the-role-caps-every-grant)).

## Who may call what {#who-may-call-what}

| Endpoints | Browser session | API key (scope) | OAuth token |
|---|---|---|---|
| `GET /api/v1/health` | yes (anonymous) | yes | yes |
| Knowledge, graph explorer, `/openapi/v1.json` | readable projects | readable projects, limited by the key's project list | readable projects |
| `/api/docs` (the reference page) | yes | 403 | 403 |
| `GET /api/v1/manage/projects`, `GET /api/v1/manage/projects/{id}` | projects you can see (folder paths only for projects you can manage) | `write` | 403 |
| `POST` and `DELETE /api/v1/manage/projects…` (create, delete) | administrators | `admin` | 403 |
| `PUT /api/v1/manage/projects/{id}`, `…/index`, `…/git`, `/api/v1/manage/runs…` | projects you can manage | `write` | 403 |
| `/api/v1/manage/projects/{projectId}/storage` (status, check) | projects you can manage | `write` | 403 |
| `…/storage/plan`, `/change`, `/revert`, `/purge-shared-copy`, `/engine-index…` | administrators | `admin` | 403 |
| `/api/v1/account/api-keys` | own keys; administrators all keys | `write` (list, revoke); `admin` (create) | 403 |
| `/api/v1/reports…` | readable projects | `write` | 403 |
| `/api/v1/chat…` | own conversations only (other users, administrators included, get `404`) | `write` | 403 |
| `/api/v1/monitoring…` | readable projects; acknowledging project alerts needs manage, system alerts administrator | `write` | 403 |
| `/api/v1/account/notifications…`, `/api/v1/account/language` | yourself only | `write` | 403 |
| `/api/v1/admin/…` | administrators | `admin` | 403 |

## 401 or 403 {#401-or-403}

| Status | Meaning | Typical causes |
|---|---|---|
| `401 Unauthorized` | No valid credential | No header and no session; a mistyped, expired or revoked API key; the key's owner is disabled; an expired or revoked OAuth token |
| `403 Forbidden` | Valid credential, not allowed | An API key without the needed scope, or an OAuth token, on a management or administration endpoint; a missing role or project permission; a missing CSRF header |
| `404 Not Found` | Also used for projects and documents you cannot read | So that the existence of other projects is not revealed |

The problem details and their texts are listed on [Errors](./errors.md#authentication-and-authorization).

## Related pages {#related-pages}

- [HTTP API](./index.md), [Errors](./errors.md), [Versioning and limits](./versioning.md).
- [API access](../user-guide/api-access.mdx): API keys in the web interface.
- [Remote MCP over HTTP](../mcp/remote-mcp.md): OAuth for MCP clients.
- [Users and access](../administration/users-and-access.mdx) and [OAuth clients](../administration/oauth-clients.mdx).
- [Security hardening](../administration/security-hardening.md).
