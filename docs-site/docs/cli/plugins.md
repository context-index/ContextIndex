---
title: "contextindex plugins"
description: "List, install, update and uninstall plugin packages from the command line, with the same validation, signature policy and audit log as Administration → Plugins."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex plugins` performs the package operations of *Administration → Plugins* for operators with access to the server: the
same validation, the same signature policy and the same audit log. It is useful when packages are deployed by scripts, or when
uploads through the browser are not wanted.

```text
contextindex plugins [list]
contextindex plugins install <package.cipkg>
contextindex plugins uninstall <plugin-id>
```

Any other sub-command, or a missing argument, prints <span class="ci-msg">error: Usage: contextindex plugins list | install
&lt;package.cipkg&gt; | uninstall &lt;plugin-id&gt;</span> (exit code `2`).

:::danger[Plugins run with ContextIndex's permissions]

ContextIndex only accepts plugins signed by ContextIndex. An administrator reviews the requested permissions and approves the installation or update before the plugin runs. Unsigned plugins are available only in the Development environment.

:::

## plugins list {#plugins-list}

```text
Plugin loading: enabled; directory: /srv/contextindex/plugins
Installation id: fc535d39-c8b6-4e56-88a7-157cc5ab74f3
acme.proto  1.2.0  not-approved  publisher: trusted ContextIndex  acme.proto/Acme.Proto.dll
```

- Line 1: whether plugin loading is enabled. When it is not, the line shows the variable that enables it. Then the plugins directory.
- `Installation id`: the id of this installation, which licensed plugins are bound to.
- One line per plugin package: plugin id, version, **status**, publisher verification and the path in the plugins directory.
- Without packages: <span class="ci-msg">No plugins installed.</span>

| Status | Meaning |
|---|---|
| `blocked-by-configuration` | Plugin loading is switched off (`ContextIndex:Plugins:Enabled = false`). |
| `not-approved` | Installed, waiting for an administrator's approval. |
| `changed` | A file differs from the approved one: review and approve again. |
| `approved` | Approved but not loaded yet. |
| `active` | Loaded and running. |
| `failed` | Loading or registration failed; the web app shows the reason. |
| `requires-restart` | The activation or deactivation takes effect after a restart. |
| `update-available` | A new version is installed; the active version keeps running until the new one is approved. |

| Publisher | Meaning |
|---|---|
| `trusted <publisher>` | Signed with a trusted publisher key. |
| `untrusted` | Signed, but with a key that this installation does not trust. |
| `unsigned` | No signature. |
| `invalid` | The signature does not match the package. |
| `no manifest` | Not a package with a manifest (for example a loose assembly). |

## plugins install {#plugins-install}

Installs a `.cipkg` package, or **updates** an installed plugin to the package's version.

| Argument / option | Effect |
|---|---|
| `<package.cipkg>` | Path of the package file (relative paths are resolved against the current folder). |

The package is checked exactly like an upload in the web app: size limit, manifest, the SHA-256 of every file against the manifest,
one plugin assembly at the package root with a constant id that matches the manifest, compatibility with this ContextIndex, and the
publisher signature. Then the files are moved into `<plugins>/<plugin-id>/`. A running web app shows the package immediately, without
a restart.

Output on success:

```text
installed: acme.proto 1.2.0
Publisher: trusted 'ContextIndex', key 1a2b …
SHA-256: 3f…
Acme Proto 1.2.0 was installed. Review and approve it to activate it.
Approve it under Administration → Plugins; it runs only after the approval.
```

The first word is the outcome: `installed`, `updated` (with `(was <version>)`) or `unchanged`
(<span class="ci-msg">This exact package is already installed.</span>). For an update of an active plugin the message is
<span class="ci-msg">Version &lt;new&gt; was installed. Version &lt;old&gt; stays active until you approve the update; approving switches
without a restart.</span> Warnings follow on stderr, for example <span class="ci-msg">warning: Another copy of this plugin is in the
plugins directory (&lt;path&gt;); remove it so that only one version can be approved.</span>

### Install errors {#install-errors}

All with exit code `2`; a rejected package is recorded in the audit log.

| Message | Cause and solution |
|---|---|
| <span class="ci-msg">error: '&lt;path&gt;' does not exist.</span> | Wrong file path. |
| <span class="ci-msg">… The package signature is invalid - the package was modified after it was signed or the signature is damaged: …</span> | The package was changed or damaged. Get it again from the publisher. |
| <span class="ci-msg">… The plugin is not compatible with this ContextIndex: …</span> | The plugin needs another plugin API or ContextIndex version. |
| <span class="ci-msg">… The package is empty.</span> / <span class="ci-msg">The package is larger than &lt;n&gt; MB (ContextIndex:Plugins:MaxPackageSizeMegabytes).</span> | A broken or too large file. |
| <span class="ci-msg">… The manifest lists '&lt;file&gt;', which is not in the package.</span>, <span class="ci-msg">'&lt;file&gt;' does not match the SHA-256 in the manifest.</span>, <span class="ci-msg">'&lt;file&gt;' is in the package but not listed in the manifest's files.</span> | The package does not match its manifest. |
| <span class="ci-msg">… The package contains no assembly with a public IContextIndexPlugin implementation.</span> and the other assembly checks | Not a valid plugin package; contact the publisher. |
| <span class="ci-msg">… The folder for this plugin id already exists in the plugins directory and does not contain this plugin. Remove it first.</span> | A foreign folder with the plugin's id is in the way. |

## plugins uninstall {#plugins-uninstall}

Revokes the plugin's approvals, deactivates it and moves its folder out of the plugins directory. Its license and protected data are
kept, so reinstalling restores a licensed plugin.

| Output | Meaning |
|---|---|
| <span class="ci-msg">The plugin was removed and deactivated without a restart. Its license and protected data are kept.</span> | Done. |
| <span class="ci-msg">The plugin was removed. It contributes source connectors or embedding providers and stays active until ContextIndex is restarted.</span> | Restart the web app to unload it. |

| Error (exit code `2`) | Cause |
|---|---|
| <span class="ci-msg">error: No installed plugin has this id.</span> | Wrong id; `plugins list` shows the ids. |
| <span class="ci-msg">error: This plugin lies directly in the plugins directory (not in its own folder); remove its files manually.</span> | A plugin copied by hand into the directory root. |
| <span class="ci-msg">error: The folder '&lt;folder&gt;' also contains other plugins (&lt;path&gt;); remove the files manually.</span> | Several plugins share a folder. |

## Permissions and credentials {#permissions-and-credentials}

The permissions a plugin declares (plugin API 1.6: network hosts, network endpoints, credentials, sensitive capabilities), with the same
checks and audit log as *Administration → Plugins* ([Permissions](../administration/plugins.mdx#permissions)). They run locally on the data
directory or, with `--server`, against a running server.

```text
contextindex plugins permissions [plugin-id] [--json]
contextindex plugins permission-grant <plugin-id> <permission-id[,permission-id…]|all> [--address <url>|network:@<name>=<url>,…]
contextindex plugins permission-deny <plugin-id> <permission-id[,permission-id…]|all> [--yes]
contextindex plugins credential-set <plugin-id> <name>
contextindex plugins credential-remove <plugin-id> <name> [--yes]
contextindex plugins approve <plugin-id> --grant <ids|all> [--deny <ids>] [--address <url>]
```

| Command | What it does |
|---|---|
| `permissions` | One block per plugin: its summary (`none`, `granted`, `limited`, `pending`, `denied`), then one line per permission with its state, id (`network:<host>`, `network:@<endpoint>`, `credential:<name>`, `capability:<name>`), the schemes and ports or the endpoint's address, whether a credential value is stored (never the value) and the purpose. |
| `permission-grant` | Grants permissions; a network endpoint needs its address (`--address http://search.internal:8080`; run it again with another address to move it). A plugin whose required permissions are now all granted is activated when it is approved. |
| `permission-deny` | Denies permissions (asks first); a denied required permission keeps the plugin disabled. |
| `credential-set` | Enters or replaces a credential: the value comes from a prompt (not echoed) or from `CONTEXTINDEX_SECRET`, is encrypted on the server and never printed. |
| `credential-remove` | Removes a stored credential (asks first). |
| `approve --grant/--deny/--address` | Decides the permissions together with the approval; every pending permission needs a decision. |

Errors are printed as `error: …` with a non-zero exit code, for example `error: Grant or deny every permission the plugin asks for: …`
or `error: Enter the address of network:@search (Search service) to grant it.` See [Plugins](../administration/plugins).

## Licenses and seats {#licenses-and-seats}

The license actions of *Administration → Plugins* ([Licenses](../administration/plugins.mdx#licenses)), with the same checks and the
same audit log (the actor is `cli:<operating-system user>`). They run locally on the data directory or, with `--server`, against a
running server ([CLI reference](./reference.mdx#plugins)). Seats are activated online: the machine that activates needs an internet
connection (the server in remote mode).

```text
contextindex plugins licenses
contextindex plugins license <plugin-id> [--json]
contextindex plugins license-set <plugin-id> <license.cilic>
contextindex plugins license-remove <plugin-id>
contextindex plugins license-settings [--warning-days n] [--email-rule any-administrator|specific-user] [--user <user-id>]
contextindex plugins seat-activate-online <plugin-id> --email <e-mail> [--seat n]
contextindex plugins seat-transfer <plugin-id> --email <e-mail>
contextindex plugins seat-deactivate <plugin-id> --out <file.ciseatrcpt> [--certificate <id>] [--reason <text>] [--online | --no-online] [--yes]
contextindex plugins seat-receipt <plugin-id> <receipt-id> --out <file.ciseatrcpt>
# Offline activation only (ContextIndex:Plugins:Licensing:AllowOfflineActivation and a license issued for offline use):
contextindex plugins seat-claim <plugin-id> <seat>
contextindex plugins seat-request <plugin-id> --email <e-mail> --out <file.ciseatreq> [--seat n] [--replaces <receipt.ciseatrcpt>]
contextindex plugins seat-import <plugin-id> <seat.ciseat>
```

| Command | What it does |
|---|---|
| `licenses` | One line per installed license: plugin, state (`valid`, `expiring-soon`, `grace`, `expired`, `seat-not-activated`, `email-mismatch`, `hardware-changed`, …), license id, licensee, expiry with the days left, seats and the seat of this installation. |
| `license` | One license: state and reason, term, customer e-mail and whether it matches an account (`MISMATCH: …` with the reason), plugins, lineage, how seats are activated, seats, this seat, the hardware binding (`HARDWARE CHANGED` when the seat is bound to other hardware), certificates and receipts. `--json` prints the same document as the HTTP API. |
| `license-set` | Installs, replaces or **renews** a license; a renewal applies without reinstalling the plugin. |
| `license-settings` | Shows or changes the expiry warning (days) and the e-mail matching rule; shows whether offline activation is allowed on this server (a server setting, not changed here). |
| `seat-activate-online` | Activates a seat through the license service the license names (a reserved seat with `--seat`): the request carries only hashes of this machine's hardware components; the seat certificate is checked and imported. Without a connection: `error: No connection to the license service …` after the retries. |
| `seat-transfer` | Moves this installation's seat that is bound to other hardware (`hardware-changed`) to this machine, online; the publisher limits transfers per period. |
| `seat-deactivate` | Releases the seat of this machine (asks first; `--yes` for scripts), writes the signed receipt and reports it to the license service when the license names one (`--no-online`: not). |
| `seat-receipt` | Writes a receipt created earlier again. |
| `seat-claim`, `seat-request`, `seat-import` | Offline activation only, by arrangement with the publisher: activate a reserved seat locally, write an activation request signed with the installation key (`--replaces` attaches the receipt of a released seat), import the seat certificate. Refused otherwise: `error: Offline activation is switched off on this server: …`. |

Errors (no license, an e-mail without an account, a certificate for another installation, a refusal of the license service with its code)
are printed as `error: …` with a non-zero exit code.

## Examples {#examples}

```bash
contextindex plugins install ./acme-proto-1.2.0.cipkg
contextindex plugins list
contextindex plugins uninstall acme.proto
```

PowerShell:

```powershell
contextindex plugins install .\acme-proto-1.2.0.cipkg
```

## Related pages {#related-pages}

- [Plugins](../administration/plugins.mdx)
- [CLI reference](./index.md).