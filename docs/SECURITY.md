# Security

## Principles

- **Read-only sources:** connectors only read files and Git objects; Git commands run with argument arrays (no shell), timeouts,
  no prompts, `core.fsmonitor=false`, `GIT_CONFIG_NOSYSTEM`/`GIT_ATTR_NOSYSTEM`, and honor Git's repository-ownership checks.
  ContextIndex never runs `git status`/`git diff` on indexed repositories (they can execute repository-configured clean/process
  filters); uncommitted changes are detected from `ls-files`/`ls-tree` and in-process blob hashing. Remote repositories are
  mirrored only into the data directory.
- **Source locations:** only administrators choose what is read (folder path, Git mode, remote URL, file extensions). Paths
  must lie under `ContextIndex:AllowedSourceRoots` (central mode: required; local mode: any local fixed path when empty). The
  data directory (keys, database, mirrors), its parent folders and its subfolders are always refused; UNC and device paths are
  refused unless they lie under an explicitly allowed UNC root; symbolic links and junctions are resolved before the check;
  environment variables are not expanded. The policy is checked again on every indexing run.
- **Remote mirrors:** `https://`, `ssh://` and `user@host:path` only (no `file://`, local paths, `git://`, `ext::`), no
  credentials in the URL, optional host allow-list (`ContextIndex:Git:AllowedRemoteHosts`). Clone/fetch run without credential
  helpers, without HTTP redirects, with only the https/ssh transports and with `GIT_SSH_COMMAND` defaulting to
  `ssh -o BatchMode=yes -o IdentityAgent=none` (no SSH agent of the service account).
- **Offline by default:** no telemetry, no external AI APIs. The only outbound connections are an administrator-initiated model
  download (pinned revision, SHA-256 verified), configured Git remotes and the configured OIDC provider. Embedding endpoints are
  loopback-only unless explicitly allowed per profile.
- **Least privilege:** API keys are read-only; administration requires an interactive (cookie) session with the
  Administrator role, re-checked against the database on every administrative request; project access is deny-by-default and
  enforced in every query (unknown and unauthorized projects are indistinguishable). Relationships that were resolved into a
  linked project the caller cannot read are shown as unresolved references, and folder paths/remote URLs are only shown to
  callers who can manage the project.

## Authentication

- Local accounts with ASP.NET Core Identity (PBKDF2 password hashing, 12-character minimum, lockout after 5 failures for 15 minutes).
  Direct sign-ins from the local machine in local mode are rate limited but never lock the account; `contextindex unlock <user>`
  and `contextindex reset-password <user>` (CLI, needs access to the data directory) clear a lockout.
- Cookies: HttpOnly, SameSite=Lax, Secure in central mode, 8 h sliding expiration. The security stamp is re-validated every minute
  (`ContextIndex:Security:SessionRevalidationInterval`) for cookies and open UI circuits, so disabling, demoting or resetting a
  user ends their sessions within that interval. Login, logout and setup forms use antiforgery tokens. Cookie-authenticated
  state-changing API calls additionally require `X-Requested-With: ContextIndex` (only API-key and bearer-token requests are exempt).
- First-run setup is possible only while no user exists, from the local machine or with a one-time token printed to the server log.
  "Local machine" means a loopback client address **and** a loopback `Host` header (`localhost`, `127.0.0.1`, `[::1]`) without
  forwarding headers; in local mode requests for other host names are rejected (DNS-rebinding protection, see `AllowedHosts` in
  CONFIGURATION.md). Setup is serialized and unique at database level, so concurrent attempts create exactly one administrator.
- External OpenID Connect sign-in (authorization code + PKCE) with group-to-role mapping.
- API keys: 256-bit random secrets (`cix_` prefix), stored as SHA-256, optional expiry and project restriction, revocable,
  last-use tracking. Effective access = key restriction ∩ the owner's current permissions.

## Authorization

Roles: **Administrator** (everything), **Maintainer** (manage projects granted with *Manage*), **Reader** (read granted projects).
Grants can target users, roles or external groups, per project or for all projects (`*`).

## Hardening

Rate limiting (sign-in/setup: 10 per 5 minutes per IP; API/MCP: token bucket per API key, then per user, then per client
address — evaluated after authentication; UI queries: per-user concurrency limit), security headers (CSP,
`X-Frame-Options: DENY`, `nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy`), `Cache-Control: no-store` for API/MCP,
HSTS in central mode, loopback-only binding in local mode, problem-details errors without stack traces in production.
Unexpected (framework) exception messages are logged but never returned to API, MCP or UI callers. Analyzer plugins run with
timeouts on the thread pool, regular expressions have a default match timeout, and invalid `.gitignore`/exclusion patterns are
reported instead of breaking a scan.

Data Protection keys (cookies, antiforgery, encrypted settings) live in `<data>/keys` and are encrypted at rest with DPAPI on
Windows, or with a certificate configured via `ContextIndex:DataProtection:CertificatePath`. On Linux/macOS without a certificate
they are stored unencrypted: restrict the data directory to the service account (it also contains the database and mirrors).

Deleting a project cancels its indexing, and removes its index data, runs, diagnostics, permissions and API-key project scopes (keys
that were scoped only to that project are revoked); the audit log is kept. Indexing of a project is serialized across processes
(web host and CLI) with a lock file in `<data>/locks`.

## Audit

Security-relevant events (sign-in success/failure/lockout, setup, user/permission changes, API key creation/revocation, project
changes) are written to the audit log (UI: *Administration → Audit log*) and to the structured application log.

## Plugins

See [PLUGINS.md](PLUGINS.md): disabled by default, hash approval required for the plugin and each of its dependencies,
loaded from the verified bytes, isolated load contexts, failures contained.

## Reporting vulnerabilities

Please report vulnerabilities privately to the maintainers (see the repository's security policy) instead of opening a public issue.
