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
- **Anonymous usage statistics:** counts and classes only, never names, paths, queries, prompts or content, and no click tracking
  (feature usage is aggregated per period and allow-listed); shown in full before they are sent and switchable off, also separately for the
  feature usage ([USAGE-STATISTICS.md](USAGE-STATISTICS.md)).
- **Offline by default:** no other telemetry, no external AI APIs. The only outbound connections are an administrator-initiated model
  download (pinned revision, SHA-256 verified), configured Git remotes, the configured OIDC provider and - only after an administrator
  enabled it or pressed *Check now* - the update check against GitHub Releases and the verified download of a release archive
  (HTTPS, allow-listed hosts, no connections to non-public addresses, no installation data sent; [UPDATES.md](UPDATES.md);
  `ContextIndex:Updates:Allowed=false` disables it). Embedding endpoints are loopback-only unless explicitly allowed per profile. The optional
  chat web search is off until an administrator enables it with an audited consent: then only the questions of users who switch it on go to
  the configured SearXNG instance, and result pages are read from public internet addresses only ([CHAT.md](CHAT.md#web-search);
  `ContextIndex:Chat:WebSearchAllowed=false` removes it).
- **Least privilege:** API keys and OAuth access tokens are read-only; administration requires an interactive (cookie) session with the
  Administrator role, re-checked against the database on every administrative request; project access is deny-by-default and
  enforced in every query (unknown and unauthorized projects are indistinguishable). Relationships that were resolved into a
  linked project the caller cannot read are shown as unresolved references, and folder paths/remote URLs are only shown to
  callers who can manage the project.

## Authentication

- Local accounts with ASP.NET Core Identity (PBKDF2 password hashing, 12-character minimum, lockout after 5 failures for 15 minutes).
  Direct sign-ins from the local machine in local mode are rate limited but never lock the account; `contextindex unlock <user>`
  and `contextindex reset-password <user>` (CLI, needs access to the data directory) clear a lockout, and so do a password reset and the *Unlock* action by
  an administrator under Administration → Users & Access (both audited).
- Cookies: HttpOnly, SameSite=Lax, Secure in central mode, 8 h sliding expiration. The security stamp is re-validated every minute
  (`ContextIndex:Security:SessionRevalidationInterval`) for cookies and open UI circuits, so disabling, demoting or resetting a
  user ends their sessions within that interval, and so does a user changing their own password (every session of the account,
  the current one included, and its OAuth tokens; API keys stay valid). Login, logout and setup forms use antiforgery tokens. Cookie-authenticated
  state-changing API calls additionally require `X-Requested-With: ContextIndex` (only API-key and bearer-token requests are exempt).
- First-run setup is possible only while no user exists and always needs the one-time **setup token**, also in a browser on the
  same machine (see [First-run setup](#first-run-setup)). In local mode requests for host names other than `localhost`, `127.0.0.1`
  and `[::1]` are rejected (DNS-rebinding protection, see `AllowedHosts` in CONFIGURATION.md). Setup is serialized and unique at
  database level, so concurrent attempts create exactly one administrator.
- Forgotten passwords: recovery codes (offline) for every local account, a reset link by e-mail only where e-mail works, an
  administrator, or `contextindex reset-password` on the server (see [Forgotten passwords](#forgotten-passwords)).
- Second factors (authenticator app, passkey, code by e-mail or SMS), passkeys without a password and sign-in links, with an
  administrator policy (see [Sign-in methods](#sign-in-methods)).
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

## First-run setup

- While no user exists the setup page (`/account/setup`) asks for the **setup token**: 20 random characters (100 bits) in four groups,
  valid **30 minutes** (`ContextIndex:Setup:TokenLifetime`, 1 minute to 24 hours). It is required for every setup, local or remote: a
  local browser can be any process of any user on the machine, and a reverse proxy on the same host makes remote clients look local.
  There is deliberately no switch to turn the token off: the token is printed where the operator already looks, and unattended
  installations use `contextindex setup-admin`, which needs access to the data directory instead.
- The web host issues a token when it starts (after the in-process restart of the first-run database choice it shows the same one again)
  and prints it in a framed banner on the console (coloured on a terminal; plain text when the output is redirected: journald, a log
  file, `docker logs`) and as a warning in the application log (journald, Windows Event Log: Application, source ContextIndex). It is
  never shown on a web page. The setup page says where to find it and shows until when it is valid, or that it expired.
- **Request a new token** on the setup page issues a new token (console and log only), at most once a minute; the previous token stops
  working. `contextindex setup-token` shows the state, `contextindex setup-token --new` issues a new token and prints it (run it as the
  account that runs the server, e.g. `sudo -u contextindex contextindex setup-token --new`).
- Only a SHA-256 hash and the issue and expiry times are stored, in `<data>/setup-token.json` (mode 0600 outside Windows; on Windows an
  ACL without inheritance for the owner, SYSTEM, Administrators and the accounts the data directory grants access to explicitly, such as
  the service account). Candidates are compared in constant time. The setup forms are limited per client address (the sign-in limit)
  and protected by antiforgery tokens. A token accepted once is remembered for the other setup forms in an encrypted, HttpOnly,
  `SameSite=Strict` cookie that is checked against the stored hash on every use.
- The token file is deleted as soon as the first administrator exists; the setup endpoints refuse every request from then on.
- Audited: `setup.token-issued` (server start, setup page, CLI; never the value), `setup.token-issue-refused`, `setup.token-rejected`
  (wrong, missing or expired token), `setup.administrator-created`, `setup.completed`, `setup.email-skipped`.

## Forgotten passwords

- **Recovery codes.** Every local account has 10 one-time codes (`xxxxx-xxxxx`, 50 random bits each from a 32-character alphabet
  without 0, 1, l and o). The first administrator gets them in the setup (step 2) or from `contextindex setup-admin`; users created by an
  administrator, users whose codes an administrator regenerated or whose password was reset (UI or `contextindex reset-password`) and
  local accounts that existed before recovery codes save a new set at their next sign-in. Until they confirm *I have saved my recovery
  codes* that browser session reaches only the codes page and sign-out: pages redirect there, the HTTP API and MCP answer 403 for the
  session (API keys and OAuth tokens are not affected). Each visit of the page shows a new set; the confirmation names the set it
  saves. The codes can be copied, downloaded as a .txt file and printed.
- Codes are stored only as password hashes (ASP.NET Core Identity's PBKDF2 hasher, salted per code) and verified in constant time; every
  attempt checks all stored codes (unknown accounts the same number of dummy hashes), so neither the answer nor its time reveals whether
  an account exists, how many codes it has left or which code matched. A code works once (claimed atomically). Wrong codes are limited
  to 5 per account name in 15 minutes and by the sign-in rate limit per client address. The new password follows the password rules,
  checked before the code. Using a code sets the password, ends a lockout and every session of the account (security stamp), and is
  audited as `user.recovery-code-used` (never the code); administrators are notified like for other account changes. After the last
  code the user gets a new set at the next sign-in.
- Users regenerate their codes in their profile with the current password (wrong passwords count like those of password changes);
  the profile shows how many unused codes are left and warns at two or fewer. Administrators regenerate a user's codes under
  Administration → Users & Access. Accounts of an identity provider have no codes: they reset their password at the provider.
- **Reset link by e-mail.** "Forgot password?" appears on the sign-in page only while the e-mail channel is on, its last test message
  with the current SMTP settings (server, port, security, user, sender; a new SMTP password counts as untested) succeeded, an
  administrator has not switched *Password reset by e-mail* off, and a public address for links is known (`ContextIndex:PublicBaseUrl`
  or the notification settings; in local mode a direct loopback request uses its own address). Where it is unavailable, administrators
  see why under Users & Access, with a link to the e-mail settings.
- A request (user name or e-mail address) always gets the same answer and is handled in the background, so the response time does not
  depend on the account either. Only enabled local accounts with an e-mail address get a link, at most 3 per account and hour, in the
  user's notification language. The link carries an ASP.NET Core Identity reset token: valid 30 minutes and bound to the account's
  security stamp, so it works once and stops working after any other password change. It is sent directly, not through the
  notification outbox, so it is never stored in the delivery log. A reset ends every session and a lockout. Audited:
  `user.password-reset-requested` (sent, not sent, limited or unavailable), `user.password-reset-link-failed`,
  `user.password-reset-by-email`.
- Further audit entries: `user.recovery-codes-generated` (shown once; with the channel), `user.recovery-codes-saved`,
  `user.recovery-codes-save-failed`, `user.recovery-codes-regenerated` (by the user or an administrator),
  `user.recovery-codes-regenerate-failed`, `user.recovery-codes-invalidated`, `user.recovery-code-failed`, `user.email-changed`,
  `notifications.email-tested`, and `notifications.settings-updated` with the changed e-mail settings as `old -> new`.

## Sign-in methods

Local accounts can add a second factor after the password and sign in without a password; administrators decide what is allowed and
required under Administration → **Sign-in methods** (`/admin/sign-in`). Accounts of an identity provider (OIDC) have none of these: their
profile says the sign-in is managed by the provider. API keys and OAuth tokens of MCP clients are not affected by any of it.

| Method | Kind | Default | Needs |
|---|---|---|---|
| Authenticator app (TOTP) | second factor | allowed | nothing (works offline) |
| Passkey (WebAuthn / FIDO2) | sign-in without password, or second factor | allowed | HTTPS with a host name, or `http://localhost` |
| Code by e-mail | second factor | allowed | working e-mail (the condition of the e-mail password reset) |
| Sign-in link by e-mail | sign-in without password (first factor) | **off** | working e-mail and a public address |
| Code by SMS | second factor | **off** | an SMS provider whose last test SMS succeeded |

### The second step

- After the password (or a sign-in link) an account that has a second factor of an allowed kind gets a **second step**
  (`/account/two-factor`): a short-lived ticket (Identity's two-factor cookie, 10 minutes, bound to the security stamp) instead of a session.
  The page offers the account's factors (passkey, authenticator app, code by e-mail or SMS per verified address or number) and always a
  **recovery code** instead; a recovery code used here is used up like in a password reset, and after the last one a new set follows the
  sign-in. A factor whose channel is broken (SMTP down) is still offered and reports the failure, so a broken mail server never turns the
  second step off.
- Wrong codes (and failed passkey checks) are limited to **5 per account in 15 minutes**, together with the codes that confirm a new
  method; then the ticket ends and the sign-in starts over after the waiting time. The sign-in rate limit per client address applies to every
  form. Unknown accounts and wrong passwords get the same answer as before; the second step is reached only with the correct password.
- **Remember this device for N days** is offered when an administrator sets N (0 = off, the default; at most 90). The device cookie is
  per account, HttpOnly, `SameSite=Strict`, encrypted with Data Protection and holds the user, the security stamp and the time; it is
  ignored when the administrator lowers N or turns it off, after a password reset or an administrator reset (stamp), and after the user
  forgets their remembered devices or removes a second factor.
- A passkey with user verification (screen lock, PIN, biometrics) is a complete sign-in: signing in with a passkey asks no further factor.
  A sign-in link is a first factor only.

### Managing methods (profile → Security)

- Users add, list, rename and remove their methods in the **Security** section of the profile. Every change needs a confirmation of
  identity: a sign-in within the last 10 minutes, the **current password** (limited like password changes) or a **passkey**; the
  confirmation is valid 10 minutes (a random token, only its hash kept in memory, bound to the user). A user cannot remove the last
  second factor the policy requires.
- New authenticator apps, e-mail addresses and phone numbers become methods only after their first code is confirmed. Up to 10 methods
  per kind. *Forget remembered devices* asks every remembered device for a second factor again.

### Policy (Administration → Sign-in methods)

- **Who needs a second factor:** optional (default), administrators, or everyone. Local accounts without a required factor of an
  allowed kind are guided at their next sign-in, like the forced recovery-code save: that browser session reaches only
  `/account/two-factor/setup` (authenticator app, passkey, code by e-mail) and sign-out; pages redirect there and the HTTP API, MCP and the
  interactive circuit answer 403 for the session. For administrators **SMS never counts**: they need an authenticator app, a passkey or
  codes by e-mail, an administrator cannot add SMS as their only factor and cannot remove their last factor besides SMS.
- **Allowed methods** (authenticator app, passkeys, code by e-mail, code by SMS, sign-in links). SMS can never be the only allowed second
  factor. Disallowing a kind stops its use at once (set-up methods of that kind are no longer offered).
- Every saved change is audited as `sign-in.policy-updated` with each change as `old → new`.

### Authenticator apps (TOTP)

- RFC 6238 with HMAC-SHA1, 6 digits, 30-second steps (Otp.NET); the QR code (`otpauth://`) is generated on the server and never cached,
  the key is also shown for manual entry. Codes of the previous, current and next step are accepted (±30 seconds of clock drift), all
  three are compared in constant time, and the accepted step is stored atomically, so a code works **once**.
- The 160-bit key is stored **encrypted with Data Protection** (`ContextIndex.SignIn.AuthenticatorKey.v1`); it is never shown again,
  never audited, and works without any network connection.

### Passkeys

- ASP.NET Core Identity's passkey support (WebAuthn Level 3): Identity creates the options and verifies challenge, origin, relying party,
  signature, user verification (**required**) and the sign counter; the credentials are stored in `AspNetUserPasskeys` (public keys only).
  Discoverable credentials are preferred, so passkeys sign in **without a user name** where the authenticator supports them; the same
  passkeys serve as second factor. Several per user.
- The ceremony state (challenge) is kept in memory for 5 minutes and used once; the browser holds only a random handle (HttpOnly,
  `SameSite=Strict`). The JSON endpoints under `/account/passkeys/*` require `X-Requested-With: ContextIndex` (no cross-site forms).
- Browsers offer passkeys only in a **secure context with a host name**: HTTPS, or `http://localhost`. On an IP address (the local-mode
  default `http://127.0.0.1:5184`) or plain http the pages explain what to use instead (e.g. `http://localhost:5184`) and the sign-in page
  shows no passkey button. Behind a reverse proxy set the relying party id and origins (`ContextIndex:Passkeys`, see CONFIGURATION.md).
  Changing the relying party id later makes the registered passkeys unusable.

### Codes by e-mail

- 6 random digits, valid **10 minutes**, used once, at most 5 guesses per code; only a salted SHA-256 hash is kept, in memory. A new code
  replaces the previous one; sending is limited to one per 30 seconds and 5 per 15 minutes per method. Sent with the e-mail channel's
  HTML layout in the user's language, directly (never through the notification outbox or its delivery log). Offered only while e-mail
  works: the channel is set up and its last test message with the current settings succeeded. The address is confirmed with a code before
  it becomes a method.

### Sign-in links

- Off by default. The request page (`/account/sign-in-link`) answers the same whether an account exists or not; requests are handled in the
  background. Enabled local accounts with an e-mail address get a link valid **15 minutes**, used once, at most 3 per account in 15
  minutes. The link is **bound to the browser that asked for it**: that browser gets a random 256-bit nonce in an HttpOnly cookie, and only
  the hashes of link and nonce are kept, so a forwarded or intercepted link does not work elsewhere (and stays valid in the right browser).
- Opening a link only shows a *Continue* button (mail scanners that fetch links use nothing up); the link is the first factor, so a second
  factor that is set up is still asked.

### Codes by SMS

- **The weakest factor** (SIM swapping, interception, provider access): off by default, never the only allowed second factor and never an
  administrator's only factor. Use it only where nothing better is possible.
- Providers: **Twilio** (Programmable Messaging API: account SID, sender number or messaging service SID, auth token) or any **HTTP
  gateway** (URL template and optional body template with `{to}` and `{message}`, POST or GET, JSON or form, an optional authorization
  header). The Twilio auth token and the header value are stored encrypted with Data Protection and never shown or audited. **Send test
  SMS** records the result; codes by SMS are offered only while the last test with the current settings succeeded (a changed setting or
  secret needs a new test). Phone numbers are E.164 and confirmed with a code. Codes work like codes by e-mail.

### Administration and recovery

- Users & Access shows each local account's methods (passkeys, authenticator apps, e-mail and SMS codes) and **Reset sign-in methods**:
  every second factor and passkey is removed, the sessions and remembered devices end (security stamp), the user saves new recovery codes
  at the next sign-in (the rule for credentials reset by an administrator) and sets up a second factor again if one is required.
  `contextindex reset-sign-in-methods <user>` does the same on the server (needs access to the data directory) when nobody can sign in.
- Audited with who, when, channel and client address (from the audit context; never a code, key, token or secret), every refusal with its
  reason: `login.*` (`login.succeeded` names the factors, e.g. `password + totp`, `passkey`, `sign-in link + sms`,
  `password + remembered device`), `user.reauthenticated`, `user.sign-in-method-*` (changes as `old → new`), `user.sign-in-methods-reset`
  and `sign-in.*` - see the [list of audited actions](#audit). Policy changes, provider secrets and resets notify administrators like other
  administrative changes.
- Pending codes, confirmations, link tokens and passkey challenges live in the memory of the web host: a restart ends them (request a new
  code or link). Several web hosts behind a load balancer need sticky sessions for the sign-in pages.

## Authorization

Roles: **Administrator** (everything), **Maintainer** (manage projects granted with *Manage*), **Reader** (read granted projects).
Grants can target users, roles or external groups, per project or for all projects (`*`). A user's role is the ceiling of every
grant that reaches them, whether it names the user, one of their roles or one of their identity-provider groups: Administrators manage
every project, Maintainers manage the projects they have a *Manage* grant for, and for a Reader a *Manage* grant counts as *Read*.
Example: the group `ops` has a *Manage* grant on project `shop`; a member whose role is Maintainer manages `shop`, a member whose role
is Reader reads it and cannot change it. Several grants combine to the highest one (a *Read* grant to one group never narrows a
*Manage* grant to the user or another group), and the ceiling applies to each of them in the access resolver that the HTTP API, MCP
and the UI all use. Administration → Users & Access shows the effective level of every grant a role caps, notes on a group's
*Manage* grant that only members whose role allows it manage, and warns in the grant form; `GET /api/v1/admin/permissions` returns
the same as `effectiveLevel`, `ceiling` (`None`, `Role` or `MemberRole`) and `ceilingRole`. To let someone manage, make their role
Maintainer (a grant alone never does): for a local account under Administration → Users & Access; for a company sign-in account the
role follows the identity-provider groups at every sign-in, so add the person to a group listed in `ContextIndex:Oidc:MaintainerGroups`
(or list their group there). Administrators always manage every project, and at least one enabled administrator always remains (the
last one cannot be disabled, demoted or deleted), so no project is ever left without someone who can manage it.

API keys and OAuth tokens never satisfy the interactive, management or administration policies; their project access is the
owner's user and role grants (group grants from an external sign-in apply to the interactive session only).

The **global search** of the top bar ([design system](design-system.md#global-search)) authorizes every result group like the page it
opens, with the permissions re-resolved from the database each time it opens: projects, code and symbols of readable projects only
(the same federated search and entity lookup as the pages, results outside the readable set discarded), the user's own conversations
(questions only, never answers, administrators included) and own API keys (names, never hashes; administrators see all keys);
administrator pages, settings and the model, plugin, user, OAuth client and audit groups are never searched for other users, so their
names do not appear. *Index project X* re-checks the manage permission before it queues the run.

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

**Database connectors and project databases.** The PostgreSQL connection profile (one per connector type) and everything that
changes where knowledge is stored — connection tests, provisioning defaults, database changes, rollbacks and removals — require an
interactive administrator session (re-checked in the database); API keys (also an administrator's), OAuth access tokens, read-only
MCP keys and maintainers are refused, and no MCP tool accepts connection strings or touches storage. Connector passwords (provisioning
and runtime role) are encrypted with the Data Protection key ring, never returned, displayed again, logged, audited or exported in
diagnostics; connection strings exist only in server memory. A restricted runtime role (no `CREATEDB`, no DDL, `CONNECT` revoked from
`PUBLIC`) is used for all reads and writes of PostgreSQL project databases. Connection tests do not modify the server unless the
administrator explicitly authorizes the provisioning test. Project databases are isolated: each project's knowledge is only read
from its own database, every requested project of a federated search is authorized individually, and results of other projects are
discarded before a response is built. See [DATABASE.md](DATABASE.md).

Deleting a project cancels its indexing, and removes its index data, runs, diagnostics, permissions and API-key project scopes (keys
that were scoped only to that project are revoked); the audit log is kept. Indexing of a project is serialized across processes
(web host and CLI) with a lock file in `<data>/locks`.

## Audit

**Every action that changes state is audited**, whoever performs it (users, administrators, the system and its scheduler) and however it
arrives (user interface, HTTP API, MCP, CLI). Security-relevant reads are audited too: exports and downloads of data (audit log, diagnostics
package, request analytics, indexing logs, chat memory and usage, reports). Each entry records:

- **who:** the user's name and id; the credential when it is not a sign-in session (`apikey:<id>`, `oauth:<client id>`); `system` for the
  scheduler, background services and startup; `cli:<operating-system user>` for the command-line tool;
- **when:** the time in UTC;
- **how:** the channel (`ui`, `api`, `mcp`, `cli`, `system`) and the client address where available;
- **what:** the action (`area.action`, past tense) and its target;
- **change:** old → new values (`Setting: old → new`, list items as `+added`/`-removed`); secrets are never written (only `***` or
  whether they were set), user info in URLs is removed, and a last masking step replaces the value of every secret-like name
  (password, secret, token, API key, private key, credentials, connection string) whatever the writer passed;
- **result:** success or failure, with the reason of a failure.

Content is never audited: no code, search queries, chat questions, answers, titles or memory text (only that a memory or a title changed). The
setup token and every recovery code and password reset action are audited as well (see [Forgotten passwords](#forgotten-passwords)); no
token, code or password is ever written.

How it works: entry points set the actor once (`AuditContext`: the HTTP pipeline per request, the Blazor circuit per UI event, the CLI per
command); services write the entries with their old → new values (`AuditChanges`); every state-changing HTTP endpoint is marked
`.Audited("area.action")`, and when a request wrote no entry (a refused or failed request, a service without its own entry) the endpoint
guard writes that action with the caller, the route values and the outcome. Refused administrative requests are audited as
`access.denied`.

**Coverage guard** (`Audit/AuditGuardTests`): the test enumerates every endpoint of the running application and fails when a POST, PUT,
PATCH or DELETE endpoint has neither `.Audited(...)` nor an allow-list entry with its reason (read-only previews and checks, the OAuth
protocol endpoints that audit every outcome themselves, the MCP transport, the conversation "viewed" marker). It also checks that the
security-relevant downloads are audited, that every MCP tool is read-only, that every CLI command is audited or explained (`service`
registers the web host with the operating system and opens no database), that every action written anywhere in the code is in the catalog
(`AuditActions`) and that the list below matches the catalog.

**Not audited** (no change of shared data or permissions): reads (search, documents, graph, statistics), per-user display state (the
"viewed" marker of a conversation, "what's new" notices), telemetry and request analytics (they are their own records), monitoring rollups,
the health monitor of database connections, the notifications that alerts raise or resolve (they are the record), and the creation of a new,
empty management database (the setup that follows is audited).

**Viewing and export:** *Administration → Audit log* filters by actor, action, area, channel, target and time (UTC days) and shows old → new
values; API: `GET /api/v1/admin/audit` (same filters, `X-Total-Count`), `GET /api/v1/admin/audit/export?format=csv|json` (audited as
`audit.exported`). Entries are also written to the structured application log.

**Retention:** audit entries are never deleted automatically by default (`AuditRetentionDays` = 0). Turning the deletion on, or
shortening it, needs a second confirmation (a confirmation dialog in the UI, `confirmAuditCleanup=true` in the API); the change is audited
(`settings.updated`) and every cleanup as well (`audit.purged`, with the number of entries and the cutoff). Installations upgraded from a
version that deleted entries after 365 days keep them from now on.

### Audited actions

The list is generated from `AuditActions` (`CONTEXTINDEX_UPDATE_AUDIT_DOCS=1` with `AuditGuardTests` rewrites it).

<!-- audit-actions:start -->

**login**

| Action | Records |
|---|---|
| `login.succeeded` | A user signed in (the factors: password, passkey or sign-in link, and the second factor or a remembered device). |
| `login.failed` | A sign-in failed (unknown user, wrong password, disabled account, a passkey that could not be verified). |
| `login.first-factor-succeeded` | The password or a sign-in link was correct; the second step follows. |
| `login.second-factor-failed` | The second step failed (wrong, used or expired code, a passkey that could not be verified, too many attempts); never the code. |
| `login.second-factor-cancelled` | A user cancelled the second step (signed in as someone else). |
| `login.recovery-code-used` | A recovery code replaced the second factor in a sign-in (the code is never recorded). |
| `login.code-sent` | A sign-in code was sent by e-mail or SMS (masked address or number), or not sent and why; never the code. |
| `login.link-requested` | A sign-in link by e-mail was requested; sent, not sent or limited per account (the link is never recorded). |
| `login.link-failed` | A sign-in link was refused (unknown, used or expired, or opened in another browser than the one that asked for it). |
| `login.locked-out` | An account was locked after repeated failed sign-ins. |
| `login.signed-out` | A user signed out. |
| `login.external-succeeded` | A user signed in through the external identity provider. |
| `login.external-failed` | An external sign-in failed. |
| `login.external-denied` | An external sign-in was refused (account disabled or not allowed). |
| `login.external-rejected` | An external sign-in was rejected (issuer or claims not accepted). |

**access**

| Action | Records |
|---|---|
| `access.denied` | An administrative endpoint refused a caller without administrator permission. |

**setup**

| Action | Records |
|---|---|
| `setup.administrator-created` | The first administrator was created during setup. |
| `setup.completed` | The first-run setup was completed. |
| `setup.token-issued` | A one-time setup token was issued (web host start or contextindex setup-token --new); the token is never recorded. |
| `setup.token-issue-refused` | Issuing a new setup token was refused. |
| `setup.token-rejected` | A setup request with a missing, wrong or expired setup token was rejected. |
| `setup.email-skipped` | The e-mail step of the first-run setup was skipped. |

**user**

| Action | Records |
|---|---|
| `user.created` | A user was created (role). |
| `user.updated` | A user was changed (display name, e-mail, role, enabled: old → new). |
| `user.deleted` | A user was deleted. |
| `user.password-reset` | An administrator or the CLI reset a user's password. |
| `user.password-changed` | A user changed their own password. |
| `user.password-change-failed` | A user's own password change failed (wrong current password or policy). |
| `user.unlocked` | A locked account was unlocked. |
| `user.provisioned-external` | A user was created on first external sign-in. |
| `user.external-issuer-bound` | An existing user was bound to the external identity provider. |
| `user.language-changed` | A user changed the language of the interface and of their notifications. |
| `user.email-changed` | A user's e-mail address was changed. |
| `user.password-reset-requested` | A password reset by e-mail was requested (the link is never recorded). |
| `user.password-reset-by-email` | A password was reset with an e-mailed link. |
| `user.password-reset-link-failed` | A password reset link was refused (invalid, expired or already used). |
| `user.recovery-code-used` | A password was reset with a recovery code (the code is never recorded). |
| `user.recovery-code-failed` | A recovery code was refused. |
| `user.recovery-codes-generated` | Recovery codes were generated. |
| `user.recovery-codes-saved` | A user confirmed that the recovery codes are saved. |
| `user.recovery-codes-save-failed` | Confirming the saved recovery codes failed. |
| `user.recovery-codes-regenerated` | A user's recovery codes were regenerated (the old ones no longer work). |
| `user.recovery-codes-regenerate-failed` | Regenerating recovery codes failed. |
| `user.recovery-codes-invalidated` | A user's recovery codes were invalidated. |
| `user.reauthenticated` | A user confirmed their identity (current password or passkey) for changes of their sign-in methods. |
| `user.reauthentication-failed` | Confirming the identity failed (wrong current password, too many attempts, a passkey that could not be verified). |
| `user.verification-code-sent` | A code to confirm a new e-mail address or phone number for sign-in codes was sent (masked); never the code. |
| `user.sign-in-method-added` | A user added a sign-in method (passkey, authenticator app, codes by e-mail or SMS: kind, name, masked target); never a key. |
| `user.sign-in-method-add-failed` | Adding a sign-in method was refused (wrong first code, no confirmation of identity, not allowed, verification failed). |
| `user.sign-in-method-renamed` | A sign-in method was renamed (name: old → new). |
| `user.sign-in-method-removed` | A sign-in method was removed (methods: old → new); remembered devices are forgotten. |
| `user.sign-in-method-change-failed` | Renaming or removing a sign-in method was refused (e.g. the last second factor the policy requires). |
| `user.remembered-devices-forgotten` | A user made every remembered device ask for the second factor again. |
| `user.sign-in-methods-reset` | An administrator or the CLI removed every second factor and passkey of a user (methods: old → none); sessions end. |

**permission**

| Action | Records |
|---|---|
| `permission.granted` | A project permission was granted or changed (old → new level). |
| `permission.revoked` | A project permission was revoked. |

**apikey**

| Action | Records |
|---|---|
| `apikey.created` | An API key was created (projects, expiry); the secret is never recorded. |
| `apikey.revoked` | An API key was revoked. |

**sign-in**

| Action | Records |
|---|---|
| `sign-in.policy-updated` | The sign-in policy was changed (second factor requirement, allowed methods, remembered devices, SMS provider: old → new). |
| `sign-in.secret-stored` | An SMS provider secret (Twilio auth token, gateway header value) was stored; the value is never recorded. |
| `sign-in.secret-removed` | An SMS provider secret was removed. |
| `sign-in.sms-tested` | A test SMS was sent with the provider settings (masked number), with the outcome. |

**oauth**

| Action | Records |
|---|---|
| `oauth.client-created` | An administrator registered an OAuth client. |
| `oauth.client-registered` | A client registered itself (dynamic client registration). |
| `oauth.client-updated` | An OAuth client was changed (old → new). |
| `oauth.client-deleted` | An OAuth client was deleted. |
| `oauth.consent-granted` | A user allowed an OAuth client to access ContextIndex. |
| `oauth.consent-denied` | A user denied an OAuth client's request. |
| `oauth.code-issued` | An authorization code was issued. |
| `oauth.token-issued` | An access token was issued. |
| `oauth.token-rejected` | A token request was rejected. |
| `oauth.token-revoked` | A token was revoked. |

**project**

| Action | Records |
|---|---|
| `project.created` | A project was created (folders, schedule, embedding profile, storage). |
| `project.updated` | A project was changed (name, description, folders, links, schedule, filters, embedding profile: old → new). |
| `project.deleted` | A project and its index data were deleted (source files are never touched). |
| `project.access-removed` | The permission grants of a deleted project were removed. |
| `project.embedding-changed` | The embedding profile of a project was changed (old → new). |
| `project.embedding-bulk-changed` | The embedding profile of several projects was changed at once. |
| `project.storage.provisioned` | The database of a project was created. |
| `project.storage.fallback-confirmed` | SQLite was confirmed as the fallback when PostgreSQL could not provision a project database. |
| `project.storage.shared` | A project was placed in the shared database. |
| `project.storage.retired` | The database of a project was retired. |
| `project.storage.change-started` | A change of a project's database was started. |
| `project.storage.changed` | A change of a project's database completed. |
| `project.storage.change-failed` | A change of a project's database failed (the project stays on its previous database). |
| `project.storage.reverted` | A project was switched back to its previous database. |
| `project.storage.database-deleted` | A retired project database was deleted. |
| `project.storage.shared-copy-removed` | The copy of a project in the shared database was removed. |

**indexing**

| Action | Records |
|---|---|
| `indexing.run-queued` | An indexing run was queued (trigger: manual, API, schedule, watcher, startup, configuration change, CLI; full rebuild; retry of failed files). |
| `indexing.run-cancelled` | An indexing run was cancelled. |
| `indexing.run-finished` | An indexing run finished (status, trigger, files, duration). |
| `indexing.log-exported` | *(read)* The log of an indexing run was exported (JSON or CSV). |

**reference-query**

| Action | Records |
|---|---|
| `reference-query.created` | A reference query for the search quality evaluation was added. |
| `reference-query.deleted` | A reference query was deleted. |
| `reference-query.evaluated` | The reference queries were evaluated and the results stored. |

**monitoring-settings**

| Action | Records |
|---|---|
| `monitoring-settings.updated` | The monitoring settings were changed (old → new). |

**monitoring**

| Action | Records |
|---|---|
| `monitoring.retention-completed` | An administrator deleted monitoring data older than the retention periods. |
| `monitoring.alerts-evaluated` | An administrator evaluated the alert rules (may raise or resolve notifications). |
| `monitoring.requests-exported` | *(read)* The API or MCP request analytics were exported (CSV or JSON). |

**diagnostics**

| Action | Records |
|---|---|
| `diagnostics.exported` | *(read)* The diagnostics package was downloaded. |

**observability**

| Action | Records |
|---|---|
| `observability.settings-updated` | The telemetry export or log store settings were changed (old → new; header values are never recorded). |
| `observability.headers-stored` | OTLP headers (API keys) were stored encrypted; only their names are recorded. |
| `observability.headers-removed` | The stored OTLP headers were removed. |
| `observability.short-interval-confirmed` | An export interval below 5 seconds was confirmed (old → new). |
| `observability.connection-tested` | A test signal was sent to an OTLP endpoint (endpoint, protocol, result per signal). |

**logs**

| Action | Records |
|---|---|
| `logs.auto-delete-enabled` | Automatic deletion of log files was enabled (retention or delete-oldest at a size cap; confirmed twice). |
| `logs.exported` | *(read)* Log entries were exported (JSON Lines or CSV; the filters are named, text filters are not repeated). |
| `logs.downloaded` | *(read)* Whole log files of a day range were downloaded as ZIP. |
| `logs.emailed` | Log entries or files were sent by e-mail as a ZIP (recipient, size, filters). |
| `logs.deleted` | Application log files were deleted (range, files, entries; confirmed twice). |
| `logs.security-deleted` | Security log files were deleted (range, files, entries and the hash of the last deleted entry; confirmed twice). |

**reports**

| Action | Records |
|---|---|
| `reports.summary-exported` | *(read)* The summary report was downloaded (HTML or PDF). |

**maintenance**

| Action | Records |
|---|---|
| `maintenance.retention-completed` | The daily maintenance deleted data older than the retention periods (counts per kind; audit entries are never deleted automatically). |

**audit**

| Action | Records |
|---|---|
| `audit.exported` | *(read)* The audit log was exported (CSV or JSON). |
| `audit.purged` | An administrator deleted audit entries older than a date (opt-in, confirmed twice). |

**settings**

| Action | Records |
|---|---|
| `settings.updated` | The system settings were changed (old → new). |

**storage**

| Action | Records |
|---|---|
| `storage.defaults-updated` | The default database of new projects was changed (old → new). |

**database**

| Action | Records |
|---|---|
| `database.selection-saved` | The management database was selected (takes effect after a restart). |
| `database.selection-refused` | A management database selection was refused. |
| `database.connection-tested` | A management database connection was tested (setup or administration). |
| `database.schema-upgraded` | The management database schema was upgraded (startup or CLI migrate). |

**database-connector**

| Action | Records |
|---|---|
| `database-connector.created` | A PostgreSQL connector was created. |
| `database-connector.updated` | A PostgreSQL connector was changed (old → new; the password only as changed). |
| `database-connector.removed` | A PostgreSQL connector was removed. |
| `database-connector.save-refused` | Saving a PostgreSQL connector was refused. |
| `database-connector.tested` | A PostgreSQL connector was tested. |
| `database-connector.tested-with-probe` | A PostgreSQL connector was tested including a provisioning probe. |

**backup**

| Action | Records |
|---|---|
| `backup.created` | A backup of the installation was created (manual or before an upgrade). |

**model**

| Action | Records |
|---|---|
| `model.license-accepted` | The license of an embedding model was accepted. |
| `model.download-started` | The download of an embedding model was started. |
| `model.download-completed` | An embedding model was downloaded and verified. |
| `model.download-failed` | An embedding model download failed. |
| `model.verified` | The files of an embedding model were verified. |
| `model.deleted` | The files of an embedding model were deleted. |
| `model.hf-license-accepted` | The license of an embedding model from Hugging Face was accepted (repository, license). |
| `model.hf-download-started` | The download of an embedding model from Hugging Face was started (repository, pinned commit, ONNX file, size). |
| `model.hf-download-cancelled` | A download of an embedding model from Hugging Face was cancelled (verified and partial files kept for a resume). |
| `model.hf-download-discarded` | A download of an embedding model from Hugging Face was cancelled and its partial files deleted. |
| `model.hf-download-failed` | A download of an embedding model from Hugging Face failed (checksum, size, network, or the trial inference after the installation). |
| `model.hf-installed` | An embedding model from Hugging Face was downloaded, verified, installed and passed the trial inference. |
| `model.hf-deleted` | An embedding model installed from Hugging Face was deleted. |

**embedding-profile**

| Action | Records |
|---|---|
| `embedding-profile.created` | An embedding profile was created. |
| `embedding-profile.updated` | An embedding profile was changed (old → new). |
| `embedding-profile.deleted` | An embedding profile was deleted. |
| `embedding-profile.tested` | An embedding profile was tested against its provider. |
| `embedding-profile.reembed-queued` | Re-embedding with a profile was queued for its projects. |

**embedding-hardware**

| Action | Records |
|---|---|
| `embedding-hardware.default-changed` | The default hardware of local embedding models was changed (automatic, CPU or a GPU: old → new). |
| `embedding-hardware.profile-changed` | The hardware of one local embedding profile was changed (the default, automatic, CPU or a GPU: old → new). |
| `embedding-hardware.directml-downloaded` | The DirectML redistributable (Microsoft.AI.DirectML) was downloaded from the NuGet feed and checked against the catalog's SHA-512 (or the check failed). |
| `embedding-hardware.directml-installed` | The DirectML redistributable was installed into the data directory after its licence was accepted (package, hash, licence hash). |
| `embedding-hardware.directml-removed` | The DirectML redistributable (or its waiting download) was removed from the data directory. |
| `embedding-hardware.fell-back` | A local embedding model could not use the GPU it was given (missing, too little memory, loading or the GPU failed) and runs elsewhere. |

**chat**

| Action | Records |
|---|---|
| `chat.conversation-created` | A chat conversation was created (model, scope). |
| `chat.conversation-updated` | A conversation's settings were changed (model, projects, web search, reasoning, options: old → new; a new title only as changed). |
| `chat.conversation-deleted` | A conversation was deleted. |
| `chat.conversations-deleted` | A user deleted all their conversations. |
| `chat.question-asked` | A question was sent or an answer regenerated (model, no text). |
| `chat.answer-stopped` | A running answer was stopped. |
| `chat.consent-granted` | A user allowed the chat to search additional projects (always or once). |
| `chat.consent-declined` | A user declined a chat project-access request. |
| `chat.feedback-saved` | A user rated an answer (rating only). |
| `chat.memory-updated` | The memory of a conversation or of the user was changed or cleared (no text). |
| `chat.memory-proposal-accepted` | A proposed memory entry was accepted. |
| `chat.memory-proposal-dismissed` | A proposed memory entry was dismissed. |
| `chat.memory-exported` | *(read)* The memory of a conversation or of the user was exported. |
| `chat.usage-exported` | *(read)* A user exported their chat usage (CSV). |
| `chat.analytics-exported` | *(read)* An administrator exported the chat analytics (CSV). |
| `chat.settings-changed` | The chat settings were changed (old → new). |
| `chat.remote-endpoints-consented` | An administrator consented to send questions and excerpts to model endpoints on other machines. |
| `chat.web-search-consented` | An administrator consented to send questions to the web search provider. |
| `chat.web-search-tested` | The web search provider was tested. |
| `chat.secret-stored` | A chat secret (Hugging Face token, OpenAI key) was stored; the value is never recorded. |
| `chat.secret-removed` | A chat secret was removed. |
| `chat.gpu-retried` | An administrator retried the GPU after a failure. |
| `chat.model-license-accepted` | The license of a chat model was accepted. |
| `chat.model-download-started` | The download of a chat model was started. |
| `chat.model-download-cancelled` | A chat model download was cancelled (partial file kept). |
| `chat.model-download-discarded` | A chat model download was cancelled and its partial file deleted. |
| `chat.model-download-failed` | A chat model download failed. |
| `chat.model-installed` | A chat model was downloaded and verified. |
| `chat.model-deleted` | An installed chat model was deleted. |
| `chat.model-verified` | A chat model file was verified. |
| `chat.model-loaded` | A chat model was loaded. |
| `chat.model-auto-loaded` | A chat model was loaded automatically. |
| `chat.model-reloaded` | A chat model was reloaded. |
| `chat.model-load-failed` | Loading a chat model failed. |
| `chat.model-unloaded` | A chat model was unloaded (by an administrator, idle timeout, energy-saving schedule or to make room). |
| `chat.model-eject-requested` | Ejecting a chat model was requested while answers were running. |
| `chat.model-device-pinned` | A chat model was pinned to a device (old → new). |
| `chat.model-device-pin-fell-back` | A pinned device could not be used; the model was placed automatically. |
| `chat.model-placement-fell-back` | The preferred placement of a chat model could not be used. |
| `chat.model-placement-strategy-changed` | The placement strategy of chat models was changed. |

**plugin**

| Action | Records |
|---|---|
| `plugin.approved` | A plugin was approved. |
| `plugin.revoked` | A plugin approval was revoked. |
| `plugin.loaded` | A plugin was loaded. |
| `plugin.load-failed` | Loading a plugin failed. |
| `plugin.unloaded` | A plugin was unloaded. |
| `plugin.restart-required` | A plugin change takes effect after a restart. |
| `plugin.update-rolled-back` | A plugin update was rolled back. |
| `plugin.rescanned` | The plugin directory was rescanned. |
| `plugin.reindex-requested` | Re-indexing of all projects was requested after a plugin change. |
| `plugin.package.installed` | A plugin package was installed. |
| `plugin.package.updated` | A plugin package was updated. |
| `plugin.package.unchanged` | A plugin package upload contained the installed version. |
| `plugin.package.rejected` | A plugin package was rejected (signature, policy or content). |
| `plugin.package.uninstalled` | A plugin package was uninstalled. |
| `plugin.license.uploaded` | A plugin license was uploaded. |
| `plugin.license.removed` | A plugin license was removed. |
| `plugin.publisher-key.added` | A publisher key was trusted. |
| `plugin.publisher-key.removed` | A publisher key was removed. |
| `plugin.package-policy.changed` | The plugin package policy (unsigned packages) was changed (old → new). |

**notifications**

| Action | Records |
|---|---|
| `notifications.settings-updated` | The notification channels and policies were changed (old → new; secrets only as changed). |
| `notifications.secret-stored` | A notification secret (SMTP password, bot token) was stored; the value is never recorded. |
| `notifications.secret-removed` | A notification secret was removed. |
| `notifications.test-sent` | A test notification was sent (Telegram, webhook or a user's own channel; failures with the reason; the SMTP test is notifications.email-tested). |
| `notifications.email-tested` | The SMTP settings were tested with a message (setup or administration), with the outcome. |
| `notifications.webhook-created` | A webhook was created (system or personal). |
| `notifications.webhook-updated` | A webhook was changed (old → new; the secret only as changed). |
| `notifications.webhook-deleted` | A webhook was deleted. |
| `notifications.telegram-set` | An administrator set a user's Telegram chat. |
| `notifications.telegram-removed` | A Telegram chat was disconnected. |
| `notifications.telegram-code-created` | A user created a Telegram link code. |
| `notifications.telegram-linked` | A user connected their Telegram chat. |
| `notifications.preferences-saved` | A user changed their notification subscriptions (old → new). |
| `notifications.preferences-reset` | A user reset their notification subscriptions to the defaults. |
| `notifications.my-settings-saved` | A user changed their notification settings (quiet hours, time zone, language: old → new). |
| `notifications.acknowledged` | A notification was acknowledged. |
| `notifications.delivery-retried` | An administrator retried a failed delivery. |
| `notifications.delivery-failed` | A notification delivery failed permanently (channel, reason). |
| `notifications.deliveries-pruned` | Old notification deliveries were deleted. |

**updates**

| Action | Records |
|---|---|
| `updates.checked` | The update check ran (by an administrator or the scheduler). |
| `updates.settings-changed` | The update settings were changed (old → new). |
| `updates.download-started` | The download of a release was started. |
| `updates.download-verified` | A downloaded release was verified. |
| `updates.download-failed` | A release download failed. |
| `updates.download-cancelled` | A release download was cancelled. |
| `updates.download-cancel-requested` | An administrator requested cancelling the release download. |

**usage-statistics**

| Action | Records |
|---|---|
| `usage-statistics.enabled` | Anonymous usage statistics were switched on. |
| `usage-statistics.disabled` | Anonymous usage statistics were switched off. |
| `usage-statistics.sent` | The usage statistics report was sent. |
| `usage-statistics.deleted` | The local usage statistics data was deleted. |
| `usage-statistics.feature-usage-enabled` | Counting which features are used was switched on in the usage statistics. |
| `usage-statistics.feature-usage-disabled` | Counting which features are used was switched off in the usage statistics. |
| `usage-statistics.registered` | The installation registered with the usage statistics receiver. |
| `usage-statistics.registration-failed` | Registering with the usage statistics receiver failed. |
| `usage-statistics.send-failed` | Sending the usage statistics report failed. |
| `usage-statistics.pruned` | Usage statistics data older than its retention was deleted. |

Renamed actions (older entries keep the old name; filters find both): `logout` → `login.signed-out`, `chat.gpu-retry` → `chat.gpu-retried`, `chat.web-search-test` → `chat.web-search-tested`, `chat.remote-endpoints-consent` → `chat.remote-endpoints-consented`, `chat.web-search-consent` → `chat.web-search-consented`, `embedding-profile.reembed` → `embedding-profile.reembed-queued`, `monitoring.retention-run` → `monitoring.retention-completed`, `chat.model-placement-strategy` → `chat.model-placement-strategy-changed`, `chat.model-placement-fallback` → `chat.model-placement-fell-back`, `chat.model-device-pin-fallback` → `chat.model-device-pin-fell-back`, `user.recovery_code_used` → `user.recovery-code-used`.

<!-- audit-actions:end -->

## Monitoring data

Monitoring ([OBSERVABILITY.md](OBSERVABILITY.md)) is local by default: metrics are stored in the application database and only
exported when an OTLP endpoint is configured.

- **Access.** Every monitoring endpoint requires a signed-in browser session; API keys and OAuth tokens never receive monitoring
  data. System-wide and per-user analytics (resources, request and MCP analytics, search quality, models, budgets, dashboard,
  diagnostics package, settings) are for administrators only, re-checked in the database on every request. Project-level data
  (indexing statistics, run logs and exports, knowledge quality, project usage without per-user or per-key breakdown, project
  notifications) follows project read permission; retrying failed files and acknowledging project notifications need *Manage*.
  Absolute server paths in run logs are redacted for callers who cannot manage the project and always in exports and the
  diagnostics package (relative document paths stay visible, as in search results).
- **What is never stored.** Raw URLs and query strings (only route templates such as `GET /api/v1/projects/{projectId}`;
  unmatched routes as `(unmatched)`), request and response bodies, MCP tool arguments and results, API key secrets, tokens,
  cookies, IP addresses and user agents. Callers are recorded by internal user id, API key **id** and OAuth client id only, taken
  from the authenticated principal, never from request headers; the MCP `clientInfo` name is stored only as an untrusted label
  (can be disabled) and never used for decisions. Query texts are not recorded unless *Record query text* is enabled; then they
  are cleared after `queryTextRetentionDays`.
- **Bounded data.** At most `MaxSeriesPerMinute` dimension combinations per minute (further ones are merged), project ids only
  when well-formed, and retention for every monitoring table (applied daily).
- **Diagnostics package.** Contains no secrets, tokens, connection strings, embedding endpoints, document contents, query texts
  or server paths; downloads are audited (`diagnostics.exported`).

## Plugins

See [PLUGINS.md](PLUGINS.md). Plugins run in-process with ContextIndex's permissions, so loading code is guarded by two independent
decisions: the deployment enables plugin loading (`ContextIndex:Plugins:Enabled`, configuration only; the UI cannot switch it on,
so a hijacked administrator session alone cannot introduce plugin execution on an instance that never allowed it), and an
administrator approves one exact package, either in the configuration (`ApprovedSha256`, read-only in the UI) or under
*Administration → Plugins* / `POST /api/v1/admin/plugins/approvals` (stored in `ci_plugin_approvals`).

- **No code before approval.** Discovery reads files and parses assembly metadata (`System.Reflection.Metadata`); the plugin id,
  name and version shown for review come from metadata, never from running the plugin. A plugin therefore cannot approve itself.
- **Bound to hashes, not names.** An approval covers the SHA-256 of the main assembly and a manifest hash over every dependency file
  of the package (`.dll`, `.so`, `.dylib`, `.pdb`). Any changed, added or removed file shows the plugin as *changed since approval*
  and it is not loaded until approved again. The approve request must carry the hashes the administrator reviewed and the typed
  plugin id; a file that changed in between is rejected (409).
- **TOCTOU-safe loading.** Files are read once, hashed and loaded from those bytes (`LoadFromStream`); the hash is verified again
  immediately before loading. Dependencies are loaded only when their hash is approved and only from inside the plugins directory;
  native libraries are copied from the verified bytes into `<data>/plugin-native` and loaded from that copy.
- **Confinement.** Only `.dll` files inside the plugins directory are main-assembly candidates; reparse points (symbolic links,
  junctions) are skipped, API requests name plugins by their discovered relative path (anything else is 404), and file sizes and
  counts are bounded.
- **Access control.** UI actions re-check administrator permission from the database before each operation; the API requires an
  interactive administrator session (API keys and OAuth tokens get 403), re-resolves permissions per request, requires the CSRF
  header for changes, is rate limited per user (`RateLimiting:PluginAdminRequestsPerMinute`) and accepts bodies up to 16 KB.
- **Isolation.** Each plugin has its own collectible load context sharing only `ContextIndex.Core` with the host; load and
  registration failures are recorded (status *failed*) and never stop the host; analyzer calls run with timeouts and circuit breakers.
  A plugin cannot replace a built-in analyzer (ids of built-in analyzers win) or another active plugin's analyzers.
- **Audit.** `plugin.approved`, `plugin.revoked`, `plugin.loaded` (also at startup, actor `system`), `plugin.load-failed`,
  `plugin.unloaded`, `plugin.restart-required`, `plugin.rescanned` and `plugin.reindex-requested`.
- **Package integrity and limits** (details in [PLUGIN-SDK.md](PLUGIN-SDK.md#integrity-trust-and-limits)): the approval also covers
  `*.deps.json`, `*.runtimeconfig.json`, the manifest and marker files, every file is re-hashed right before activation, incompatible or
  invalid manifests and undeclared capabilities stop activation, and registration is time-bounded (not aborted). An approval is a decision
  about exact files, not about the publisher; plugins remain trusted in-process code.
- **Packages (`.cipkg`).** Uploads are limited in size (`Plugins:MaxPackageSizeMegabytes`) and streamed to a staging folder; the archive
  is rejected for zip-slip paths (absolute, drive letters, `..`), backslashes, alternate data streams, control/reserved characters,
  Windows device names, hidden entries, symbolic links/devices/reparse points, duplicates, file types outside the allow-list, entry
  count/size limits and zip bombs; manifest, host compatibility, the single plugin assembly and its constant id are checked before the
  package is moved into place atomically (directory renames). Installing never runs code; updates keep the running version until the new
  hashes are approved. Rejections and every change are audited (`plugin.package.*`).
- **Publisher signatures.** ECDSA P-256/P-384 signatures over the hashes of every package file are verified against the trust store
  (administrator-added keys with out-of-band fingerprint confirmation, configured keys, an official key slot that is empty in source
  builds). Unsigned and untrusted packages are refused unless an administrator allows them (`plugin.package-policy.changed`;
  `Plugins:Signing:RequireTrustedSignature` forbids it); invalid signatures are always refused, also at approval time.
- **Licenses.** Plugin license files, the installation id and the per-plugin protected store (Data Protection, file + database) are
  described in [LICENSING.md](LICENSING.md), including the threat model: license enforcement lives inside closed-source plugins and can
  be raised in cost, not made unbreakable, on a machine the user controls. License uploads and removals are audited
  (`plugin.license.*`); plugin-reported status text is sanitized before display.
- **No API-key administration.** Package, publisher, policy and license endpoints share the plugin API's rules: interactive
  administrator sessions only, CSRF header, per-user rate limit; MCP and API keys (also an administrator's) get 403.

## Releases, updates and schema migrations

- **Releases** are made by the staged Release pipeline from commits of `main` (or a `release/X.Y` hotfix branch) only: a test stage, then
  publication only with `RELEASE_PUBLISHING_ENABLED` and an approval in the protected `prerelease` or `release` environment; a stable
  release is built from the same commit as a published, verified beta and tested again. Fork pull requests cannot reach the publishing
  jobs, and no self-hosted runners are used. Artifacts carry SHA-256 checksums, SPDX SBOMs and GitHub build-provenance attestations, images a
  keyless cosign signature ([RELEASING.md](RELEASING.md)). Workflow actions are pinned to commit SHAs with least-privilege tokens. Windows and macOS
  binaries are not code-signed/notarized.
- **Update check and downloads** are administrator-only (interactive sessions; API keys and OAuth tokens never), off until enabled, send no
  installation data, accept HTTPS from allow-listed hosts only, refuse connections to non-public addresses (SSRF), verify SHA-256 and size,
  and never install or execute anything. Release notes are rendered without HTML. Build provenance of a downloaded archive is not verified in
  the application (use `gh attestation verify`). See [UPDATES.md](UPDATES.md).
- **Schema migrations** run only in the web host (per policy) or `contextindex migrate`, which needs local access to the data directory and
  database credentials; no HTTP, MCP or API-key caller can trigger them. Backups contain the Data Protection key ring and are stored with
  owner-only permissions (Unix) in the data directory; they are never part of diagnostics packages. See [UPGRADING.md](UPGRADING.md).

## AI chat and local models

- **Off by default.** The chat is enabled by an administrator; while it is off nothing loads a model or the native llama.cpp runtime.
  Operators can forbid it entirely (`ContextIndex:Chat:Allowed=false`). MCP stays read-only and exposes neither chat nor model administration.
- **Who:** signed-in browser sessions only (API keys and OAuth tokens are read-only and cannot chat). Conversations are private to their
  owner; administrators cannot read other users' conversations. Model downloads, deletion, loading, settings and secrets are
  administrator-only (re-checked against the database per request) and audited (`chat.*` audit actions; license acceptance included).
- **Data:** every question is authorized against the user's current project permissions; retrieval only reads the authorized projects and
  re-checks every passage; answers based on projects the user lost access to are hidden and never sent to a model again. Conversations are
  deleted after the retention period (default 90 days without activity) or by their owner.
- **Prompt injection:** retrieved passages are untrusted data, delimited with a per-request nonce, with tag-like text and chat-template control
  tokens defused; the model has no tools and cannot change sources. Secret-like values in passages are redacted; no credentials or settings
  are ever put into prompts. Answers are untrusted: rendered without HTML, links and images as text, citations validated against the evidence
  (unknown ids flagged), generated code never executed.
- **Network:** nothing is sent anywhere by default. Model downloads use HTTPS with a host allow-list per redirect hop, refuse non-public
  addresses, verify size, SHA-256 and the GGUF header, install atomically and never execute repository content; the optional Hugging Face token
  is encrypted at rest and sent to `huggingface.co` only. Ollama/OpenAI-compatible endpoints must be on loopback unless an administrator allows
  remote endpoints with an explicit, audited consent (HTTPS required). See [CHAT.md](CHAT.md).
- **Web search (optional):** off by default; enabling requires an administrator's audited consent. Only the user's question (secret-like
  values replaced) is sent to the search provider - never project content, memory or earlier answers; users see a notice whenever it is on.
  Result pages are fetched with SSRF protection: http(s) on ports 80/443 only (plain HTTP only when allowed), no credentials in URLs,
  loopback/private/link-local/CGNAT/multicast and other non-public addresses refused after DNS resolution (DNS rebinding included),
  redirects checked hop by hop (at most 3), size, time and content-type limits, no cookies. Page text is reduced to plain text, redacted and
  delimited as untrusted data like project passages.
- **Memory notes:** user-controlled Markdown per conversation (and, only when an administrator allows it, per user); nothing is stored
  silently ("remember that …" only proposes a note), secret-like values are replaced on save, notes are private to their owner and
  deleted with the conversation.
- **Source attribution:** every answer paragraph shows whether it is supported by project passages, web results or memory notes - or only
  by the model's knowledge ("not verified"); citations of sources that were not given to the model are flagged and never count.

## Notifications

Details: [NOTIFICATIONS.md](NOTIFICATIONS.md#security).

- Webhook targets are checked against an SSRF guard (https only by default; no loopback, private, link-local, CGNAT or documentation
  addresses unless an administrator allows internal targets; never unspecified, multicast or broadcast) when saved, before every request
  and on the connected address itself; no redirects, no proxy, a timeout and a 64 KiB response limit.
- SMTP password, Telegram bot token, webhook URLs, secret headers and signing keys are encrypted with the Data Protection key ring,
  write-only in UI and API, never logged, stripped from delivery errors, and changed with an audit entry without the value.
- Who receives what is decided on the server: users only get types an administrator opened to them, and only events about projects they
  can read or about themselves; reserved channels and mandatory types are enforced in the service. Messages never contain project
  content or secrets. Webhook receivers can verify the `X-ContextIndex-Signature` HMAC-SHA256.

## Security test coverage

Regression tests per area (integration tests in `tests/ContextIndex.IntegrationTests` unless noted):

| Area | Test classes |
| --- | --- |
| Local accounts, password policy, lockout, CLI recovery | `AuthenticationSecurityTests`, `CentralModeAuthenticationTests`, `CliAccountRecoveryTests` |
| First-run setup | `SetupSecurityTests` |
| Sign-in methods (second step, TOTP, passkeys, e-mail and SMS codes, sign-in links, policy, reset) | `SignIn/AuthenticatorSignInTests`, `SignIn/PasskeyEndpointTests`, `SignIn/CodeAndLinkSignInTests`, `UnitTests/Security/SignInMethodTests`, `E2ETests/SignInMethodTests` (Chromium virtual authenticator) |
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
| Key ring protection, secrets in logs, audit | `DataProtectionKeyTests`, `OAuth/SecretLoggingTests`, `Audit/AuditCoverageTests`, `Audit/AuditGuardTests` (coverage guard), `Audit/ConfigurationAuditTests` |
| Outbound connections (models, embeddings) | `OutboundConnectionTests`, `Indexing/SecureDefaultsTests` |
| Project deletion, indexing lease | `IndexingRobustnessTests`, `Indexing/IndexingLeaseAndReadOnlyTests` |
| AI chat: isolation, authorization, citations, prompt injection, redaction, downloads (SSRF, redirects, path traversal, checksums, resume), remote-endpoint consent | `Chat/ChatPipelineTests`, `Chat/ChatDownloadTests`, `Chat/ChatRagUnitTests`, `Chat/ChatConcurrencyTests`, `OpenApi/OpenApiDocumentTests`, `Web.Tests/ChatUiTests` |
| AI chat: answer modes, attribution, web search (query privacy, SSRF, redirects, content types, limits, injection in web pages, consent), activated models, memory | `Chat/ChatModesTests`, `Chat/ChatWebSearchTests`, `Chat/ChatAttributionTests`, `OutboundConnectionTests` |
| Committed files | `RepositoryHygieneTests` |

## Reporting vulnerabilities

Please report vulnerabilities privately to the maintainers (see the repository's security policy) instead of opening a public issue.
