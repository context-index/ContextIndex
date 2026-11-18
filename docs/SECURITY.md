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
- **Least privilege:** API keys and OAuth access tokens are read-only; administration requires an interactive (cookie) session with the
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
- External OpenID Connect sign-in (authorization code + PKCE) with group-to-role mapping. Provider errors, invalid state, nonce or
  correlation end on the sign-in page (audited). Accounts are linked only by provider subject (`sub`), never by user name or e-mail.
  The integration is verified automatically against a **simulated** OIDC provider (`tests/ContextIndex.TestIdentityProvider`),
  not against a real company IdP — validate your provider's claims (groups, `preferred_username`) before rollout.
- OAuth 2.1 authorization server for remote MCP clients (see [MCP.md](MCP.md#oauth-for-remote-mcp-clients)): authorization code
  flow with mandatory PKCE (S256 only), no implicit or password grants, public clients registered by administrators (dynamic
  registration off by default), exact redirect URI matching (loopback any-port per RFC 8252), explicit antiforgery-protected
  consent, rotating refresh tokens, revocation, authorization-code replay detection. Access tokens are encrypted and signed JWTs
  bound to the MCP resource (audience), carry only `contextindex.read`, and are re-validated against the user (enabled, not locked
  out, unchanged security stamp) and against the token/authorization store (revocation) on every request.
- Token keys: RSA keys generated once per installation and stored in `<data>/keys/oauth-*.key`, encrypted with ASP.NET Core Data
  Protection (whose key ring lives in the same folder — protect and back up that folder), or PKCS#12 certificates from
  configuration. Development certificates and ephemeral keys are never used.
- API keys: 256-bit random secrets (`cix_` prefix), stored as SHA-256, optional expiry and project restriction, revocable,
  last-use tracking. Effective access = key restriction ∩ the owner's current permissions.

## Authorization

Roles: **Administrator** (everything), **Maintainer** (manage projects granted with *Manage*), **Reader** (read granted projects).
Grants can target users, roles or external groups, per project or for all projects (`*`). API keys and OAuth tokens never satisfy
the interactive, management or administration policies; their project access is the owner's user and role grants (group grants
from an external sign-in apply to the interactive session only).

## Hardening

Rate limiting (sign-in/setup and dynamic client registration: 10 per 5 minutes per IP; OAuth authorize/token/revoke: 60 per
minute per IP — these per-address limits are evaluated before authentication, so requests the OAuth server rejects itself
count too; API/MCP: token bucket per API key, then per user, then per client address — evaluated after authentication;
UI queries: per-user concurrency limit; rejections are 429 with `Retry-After`, as problem details for API/MCP/OAuth), OAuth endpoints over HTTPS only (plain HTTP from loopback clients or with
`AllowInsecureHttp` behind a TLS proxy), CSP `form-action` extended only by the registered redirect origin of a pending
authorization request, security headers (CSP,
`X-Frame-Options: DENY`, `nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy`), `Cache-Control: no-store` for API/MCP,
HSTS in central mode, loopback-only binding in local mode, problem-details errors without stack traces in production.
Unexpected (framework) exception messages are logged but never returned to API, MCP or UI callers. Passwords, API keys,
OAuth codes, PKCE verifiers and tokens are never logged; OpenIddict's log categories are therefore capped at Warning
(it logs token requests at Information and tokens at Trace level). Analyzer plugins run with
timeouts on the thread pool, regular expressions have a default match timeout, and invalid `.gitignore`/exclusion patterns are
reported instead of breaking a scan.

Data Protection keys (cookies, antiforgery, encrypted settings) live in `<data>/keys` and are encrypted at rest with DPAPI on
Windows, or with a certificate configured via `ContextIndex:DataProtection:CertificatePath` (web host, command-line tool and
database bootstrap alike). On Linux/macOS without a certificate
they are stored unencrypted: restrict the data directory to the service account (it also contains the database and mirrors).

Deleting a project cancels its indexing, and removes its index data, runs, diagnostics, permissions and API-key project scopes (keys
that were scoped only to that project are revoked); the audit log is kept. Indexing of a project is serialized across processes
(web host and CLI) with a lock file in `<data>/locks`.

## Audit

Security-relevant events (sign-in success/failure/lockout, external sign-in failures, setup, user/permission changes, API key
creation/revocation, OAuth client changes, consent granted/denied, authorization codes and tokens issued, token revocation and
rejected refreshes, project changes, system settings and embedding-profile changes, model downloads, `contextindex unlock` and
`reset-password`) are written to the audit log
(UI: *Administration → Audit log*, API: `GET /api/v1/admin/audit`) and to the structured application log. Configuration entries
(`settings.updated`, `embedding-profile.created`/`.updated`) record who made the change and what changed (`Setting: old → new`,
list items as `+added`/`-removed`), whether made in the UI or through the HTTP API. Credentials in endpoint URLs are redacted;
unchanged saves are not logged.

## Plugins

See [PLUGINS.md](PLUGINS.md): disabled by default, hash approval required for the plugin and each of its dependencies,
loaded from the verified bytes, isolated load contexts, failures contained.

## Security test coverage

Regression tests per area (integration tests in `tests/ContextIndex.IntegrationTests` unless noted):

| Area | Test classes |
| --- | --- |
| Local accounts, password policy, lockout, CLI recovery | `AuthenticationSecurityTests`, `CentralModeAuthenticationTests`, `CliAccountRecoveryTests` |
| First-run setup | `SetupSecurityTests` |
| Sessions, cookies, CSRF, antiforgery | `SessionSecurityTests`, `HttpHardeningTests`, `CentralModeHardeningTests`, `AuthenticationSecurityTests` |
| Authorization, project isolation, admin re-checks | `ProjectIsolationTests`, `AuthorizationMatrixTests`, `WebSecurityTests`, `LinkAndPathExposureTests`, `Reports/ReportTests`, `UnitTests/Security/AccessScopeTests` |
| API keys | `ApiKeySecurityTests`, `WebSecurityTests` |
| OAuth server, external OIDC | `OAuth/OAuthAuthorizationServerTests`, `OAuth/OAuthDynamicRegistrationTests`, `OAuth/ExternalOidcSignInTests` |
| Headers, CSP, HSTS, host filtering, forwarded headers | `HttpHardeningTests`, `CentralModeHardeningTests`, `ExplicitAllowedHostsTests`, `SetupSecurityTests` |
| Rate limiting, request limits | `RateLimitingTests`, `AnonymousRateLimitingTests`, `HttpHardeningTests`, `ProjectIsolationTests` |
| Error sanitizing | `ErrorSanitizingTests`, `UnitTests/Security/SafeErrorsTests` |
| Source policy, Git hardening, read-only sources | `SourcePolicyTests`, `Git/GitHardeningTests`, `Git/GitSourceTests`, `IndexingRobustnessTests`, `Indexing/IndexingLeaseAndReadOnlyTests` |
| MCP read-only tools | `Mcp/McpHttpProtocolTests`, `Mcp/McpStdioProtocolTests` |
| Plugins | `PluginLoaderTests`, `PluginIntegrityTests`, `Indexing/SecureDefaultsTests` |
| Key ring protection, secrets in logs, audit | `DataProtectionKeyTests`, `OAuth/SecretLoggingTests`, `Audit/AuditCoverageTests`, `Audit/ConfigurationAuditTests` |
| Outbound connections (models, embeddings) | `OutboundConnectionTests`, `Indexing/SecureDefaultsTests` |
| Project deletion, indexing lease | `IndexingRobustnessTests`, `Indexing/IndexingLeaseAndReadOnlyTests` |
| Committed files | `RepositoryHygieneTests` |

## Reporting vulnerabilities

Please report vulnerabilities privately to the maintainers (see the repository's security policy) instead of opening a public issue.
