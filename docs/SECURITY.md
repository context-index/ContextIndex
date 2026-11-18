# Security

## Principles

- **Read-only sources:** connectors only read files and Git objects; Git commands run with argument arrays (no shell), timeouts,
  no prompts, `core.fsmonitor=false`, and honor Git's repository-ownership checks. Remote repositories are mirrored only into the
  data directory.
- **Offline by default:** no telemetry, no external AI APIs. The only outbound connections are an administrator-initiated model
  download (pinned revision, SHA-256 verified), configured Git remotes and the configured OIDC provider. Embedding endpoints are
  loopback-only unless explicitly allowed per profile.
- **Least privilege:** API keys are read-only; administration requires an interactive session with the
  Administrator role; project access is enforced in every query (unknown and unauthorized projects are indistinguishable).

## Authentication

- Local accounts with ASP.NET Core Identity (PBKDF2 password hashing, 12-character minimum, lockout after 5 failures for 15 minutes).
- Cookies: HttpOnly, SameSite=Lax, Secure in central mode, 8 h sliding expiration. Login, logout and setup forms use antiforgery
  tokens. Cookie-authenticated state-changing API calls additionally require `X-Requested-With: ContextIndex`.
- First-run setup is possible only while no user exists, from the local machine or with a one-time token printed to the server log.
- External OpenID Connect sign-in (authorization code + PKCE) with group-to-role mapping.
- API keys: 256-bit random secrets (`cix_` prefix), stored as SHA-256, optional expiry and project restriction, revocable,
  last-use tracking. Effective access = key restriction ∩ the owner's current permissions.

## Authorization

Roles: **Administrator** (everything), **Maintainer** (manage projects granted with *Manage*), **Reader** (read granted projects).
Grants can target users, roles or external groups, per project or for all projects (`*`).

## Hardening

Rate limiting (sign-in/setup: 10 per 5 minutes per IP; API/MCP: token bucket per user/key), security headers (CSP,
`X-Frame-Options: DENY`, `nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy`), `Cache-Control: no-store` for API/MCP,
HSTS in central mode, loopback-only binding in local mode, problem-details errors without stack traces in production.

## Audit

Security-relevant events (sign-in success/failure/lockout, setup, user/permission changes, API key creation/revocation, project
changes, system settings and embedding-profile changes) are written to the audit log (UI: *Administration → Audit log*,
API: `GET /api/v1/admin/audit`) and to the structured application log. Configuration entries (`settings.updated`,
`embedding-profile.created`/`.updated`) record who made the change and what changed (`Setting: old → new`, list items as
`+added`/`-removed`), whether made in the UI or through the HTTP API. Credentials in endpoint URLs are redacted; unchanged
saves are not logged.

## Plugins

See [PLUGINS.md](PLUGINS.md): disabled by default, hash approval required, isolated load contexts, failures contained.

## Reporting vulnerabilities

Please report vulnerabilities privately to the maintainers (see the repository's security policy) instead of opening a public issue.
