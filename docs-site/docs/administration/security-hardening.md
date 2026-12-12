---
title: Security hardening
description: A checklist for running ContextIndex as a team server – TLS and proxies, sign-in, sources, least-privilege database roles, secrets and the key ring, outbound connections, plugins, monitoring and audit.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex is secure by default on one machine: in Local mode it listens on `127.0.0.1` only, makes no outbound connection except the update check
(one request per day to the GitHub Releases API without installation data, on by default and easy to turn off) unless an
administrator asks for one, and stores its secrets encrypted. A **team server** (Central mode) is reachable by others, so it needs a
few deliberate decisions. This page is the checklist; the linked pages explain each part.

## What ContextIndex does by itself {#built-in}

| Area | Built-in protection |
|---|---|
| Network | Local mode binds to `127.0.0.1:5184` and accepts only the `Host` names `localhost`, `127.0.0.1` and `[::1]` (protection against DNS rebinding). Central mode adds HSTS, secure cookies and forwarded headers from trusted proxies only. |
| Responses | Security headers on every page: a Content-Security-Policy, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy`; `Cache-Control: no-store` for the API and MCP; errors without stack traces. |
| Accounts | Passwords of at least 12 characters, hashed with PBKDF2; an account is locked for 15 minutes after 5 failed sign-ins (direct sign-ins from the local machine in Local mode are rate limited but never lock). Sessions last 8 hours, sliding, and are checked against the user database every minute (`ContextIndex:Security:SessionRevalidationInterval`), so disabling or demoting a user ends their sessions within that time. Optional second factors (authenticator app, passkey, code by e-mail or SMS) and passwordless passkeys and sign-in links, with a policy that can require a second factor ([Sign-in methods](./sign-in-methods)). |
| First run | Every first-run setup needs a one-time setup token that is printed only in the server's console and log, valid 30 minutes, stored as a hash, and deleted when the first administrator exists. There is no switch to turn it off ([Password recovery](./password-recovery#the-setup-token)). |
| Forgotten passwords | 10 one-time recovery codes per local account (stored as hashes), a reset link by e-mail only while e-mail demonstrably works, administrator resets and the command line on the server. Answers never tell whether an account exists ([Password recovery](./password-recovery)). |
| Rate limits | Sign-in, setup, recovery codes, password reset, the second step and sign-in links: 10 attempts per 5 minutes and address; wrong recovery codes and second-step codes additionally 5 per account in 15 minutes. API and MCP: a token bucket per API key, user or address (240 per minute by default). Searches, impact analyses and reports in the UI: 4 at a time per user. Rejected requests get `429` with `Retry-After`. |
| Access | Project access is denied unless granted and checked in every query; unknown and forbidden projects look the same. API keys are read-only unless a `write` or `admin` scope was chosen for them (HTTP API only; `admin` only for an administrator); OAuth tokens are read-only. `mcp:write` lets only plugin MCP tools change data. |
| Sources | Only administrators choose what is read; source folders must lie under the allowed roots; the data directory is always refused. Git runs without a shell, prompts or credential helpers and never runs repository filters or hooks. |
| Secrets | Passwords of database connections, channel secrets and OAuth keys are encrypted with the Data Protection key ring, never shown again, never logged and never part of diagnostics packages. |
| Outbound | No external AI services. Outbound connections happen only for actions of an administrator (model downloads with pinned checksums, Git remotes, the chat's web search once enabled), for the [update check](./updates#update-check) while it is on (on by default: one request per day to the GitHub Releases API without installation data), for the configured identity provider and notification channels, and for the [anonymous usage statistics](./usage-statistics) while they are on (counts only; the page shows the exact report). |

## Checklist for a team server {#checklist}

### Network and TLS {#network-and-tls}

- Run in **Central mode**: `ContextIndex__DeploymentMode=Central` ([Local and Central mode](./deployment-modes)).
- Serve **HTTPS** only. Terminate TLS at a reverse proxy (nginx, Traefik, IIS, a cloud load balancer) or give Kestrel a certificate
  (`Kestrel:Certificates:Default:Path`).
- Behind a proxy, list it in `ContextIndex__TrustedProxies__0` or `ContextIndex__TrustedNetworks__0` (CIDR). Set
  `ContextIndex__AllowInsecureHttp=true` **only** when the proxy talks plain HTTP to ContextIndex on a private network.
- Set `ContextIndex__PublicBaseUrl` to the external address. It fixes the OAuth issuer and the MCP resource; without it they are taken
  from the request's `Host` header.
- Set `AllowedHosts` to the server's names (for example `contextindex.example.org`) so requests for other host names are refused.
- Do not expose the server to the internet unless you need to; a VPN or an internal network is the safer default.

### Sign-in and access {#sign-in-and-access}

- Use the company identity provider ([Single sign-on](./single-sign-on)) and map groups to roles (`AdministratorGroups`,
  `MaintainerGroups`). Keep `AutoProvisionUsers` on only if every member of the directory may sign in as a Reader.
- Keep the number of administrators small, give maintainers *Manage* only on their projects, and grant *Read* per project or group
  rather than for all projects ([Users & Access](./users-and-access)).
- For local accounts, require a second factor at least for administrators under [Sign-in methods](./sign-in-methods); prefer passkeys and
  authenticator apps, leave SMS off unless nothing better is possible. Serve HTTPS with a host name so passkeys work, and set the relying
  party id (`PublicBaseUrl` or `ContextIndex:Passkeys`) before users register passkeys.
- Set up and test e-mail ([Notifications](./notifications#e-mail-smtp)) so users can reset forgotten passwords themselves, and keep at
  least two administrators who have saved their recovery codes ([Password recovery](./password-recovery)).
- Complete the first-run setup right after installing: until then the setup token in the server log is the key to the installation.
- Keep `ContextIndex:Oidc:MaxSessionLifetime` short enough that removed group memberships take effect (default one day).
- Leave `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` off and register MCP clients explicitly
  ([OAuth clients](./oauth-clients)).
- Ask users to give API keys an expiry and a project restriction, and to keep them read only unless a script must change something
  ([API Access](../user-guide/api-access)).
- Switch the [client agent](./client-agents) on only for the users who need it (allowed roles, groups or users of its policy). Its device
  tokens work only on the agent protocol, are checked against the database on every request, rotate every 7 days and revoke the device
  when a superseded token is reused. Revoke the devices of a lost computer at once; deleting a user revokes all of the user's devices.

### Sources {#sources}

- Configure `ContextIndex:AllowedSourceRoots`: in Central mode no source folder is accepted until roots are set. Use dedicated
  folders of clones, not home directories.
- For remote mirrors, restrict hosts with `ContextIndex:Git:AllowedRemoteHosts` and use a deploy key through
  `ContextIndex:Git:SshCommand` (`ssh -i /keys/deploy_key -o IdentitiesOnly=yes -o BatchMode=yes`), never a personal key.
- Run ContextIndex as the owner of the repositories rather than setting `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES`.
- Keep the worktree policy at *Automatic*: it blocks projects that mix worktrees of one repository in Central mode
  ([Settings](./settings#indexing-defaults)).
- Client agent: put the content store (`ContextIndex:ClientAgents:StorageDirectory`) on an encrypted volume and back it up with the data directory; it holds the synced source code of every employee. Each user has an area of their own, named by a keyed hash of the user id, and no request reveals what another user stores ([Client agent sync protocol](../developer-guide/client-agent-protocol#isolation)).

### Databases {#databases}

- Use PostgreSQL for a team server, with a role of its own for ContextIndex rather than the superuser.
- For project databases use a provisioning role with `CREATEDB` (no superuser) and a separate **runtime role** without it
  ([Database connections](./database-connections)). ContextIndex reads and writes project databases only with the runtime role.
- Encrypt the connection to the database server: <span class="ci-ui" data-key="TlsMode">SSL/TLS mode</span> *Require* with
  <span class="ci-ui" data-key="CertificateValidation">Certificate validation</span> *Certificate authority and host name*, and the server's root certificate in
  `<data>/certificates` when it is not in the system's trust store.
- Keep the connection string in an environment variable or a secret store, never in `appsettings.json` under version control.
- Keep `ContextIndex:Database:Migrations:AutomaticUpgrade` at `Safe`, so a PostgreSQL schema is upgraded only after you confirm a
  backup.

### Secrets and the key ring {#secrets-and-the-key-ring}

- Restrict the [data directory](./data-directory) to the service account: it holds the database, the mirrors and the key ring.
- On Linux and macOS configure `ContextIndex:DataProtection:CertificatePath` (PFX) so the key ring is encrypted at rest. On Windows
  DPAPI protects it for the service account; keep that account when you migrate.
- Optionally give the OAuth server certificates of its own (`ContextIndex:OAuth:SigningCertificatePath`,
  `…:EncryptionCertificatePath`).
- Back up `keys/` together with the databases, and keep backups as safe as the server itself: they contain the key ring.

### Outbound connections {#outbound-connections}

- Air-gapped or regulated environments: `ContextIndex:Updates:Allowed=false` (the update check is on by default), `ContextIndex:Chat:WebSearchAllowed=false`, the
  usage statistics off ([Anonymous usage statistics](./usage-statistics), or `ContextIndex:UsageStatistics:Endpoint` set to an empty
  value), and `ContextIndex:Models:DownloadBaseUrl` and `ContextIndex:Chat:DownloadBaseUrl` pointing at an internal mirror.
- Restrict model downloads to hosts you trust (`ContextIndex:Chat:AllowedDownloadHosts`).
- Use HTTPS endpoints for webhooks and TLS for SMTP ([Notifications](./notifications)).
- ONNX Runtime, which runs the local embedding models, collects usage data for Microsoft by default in its official builds. ContextIndex switches this off before ONNX Runtime starts on Linux and macOS and in Windows builds with the CPU runtime. The default Windows build (DirectML) has no such switch: its start-up event (runtime version, CPU, memory) is still written to Windows event tracing; later events are switched off.

### Plugins {#plugins}

- Turn `ContextIndex:Plugins:Enabled` off (`false`) if you need no plugin: plugins run inside the ContextIndex process with its rights. Only plugins an administrator approved are loaded.
- Approve plugins by hash, and set `ContextIndex:Plugins:Signing:RequireTrustedSignature=true` with the keys of your publishers
  ([Plugins](./plugins)).

### Monitoring and audit {#monitoring-and-audit}

- Configure a notification channel for administrators and keep the security events (sign-in lockouts, administrative changes)
  enabled ([Notifications](./notifications)).
- Review the [audit log](./security-and-audit) regularly and set *Audit retention* to your policy
  ([Settings](./settings#privacy-and-retention)).
- Keep *Record search query text* off unless you need it: queries can contain sensitive terms.
- Keep ContextIndex up to date: keep the update check on (the default) or follow the releases ([Updates](./updates)).

## Related pages {#related-pages}

- [Local and Central mode](./deployment-modes).
- [Configuration reference](./configuration-reference).
- [The data directory](./data-directory).
- [Security & Audit](./security-and-audit).
