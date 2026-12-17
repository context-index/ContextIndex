---
title: "Client agent packages for macOS and Linux"
description: "Install the client agent with the macOS package or the Debian and RPM packages, run it in the background for every user, and roll it out with an MDM (Jamf Pro, Intune) or a fleet tool (Ansible)."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Besides the archives described in [Client agent](./client-agent), every release has installer packages of the client agent for
macOS and Linux. They install the agent for every user of the computer, start it in the background in each user's session, and read a
**machine configuration** that IT sets once for all users. Each user still connects the computer to their own account; nothing a
package installs can read another user's folders.

| Platform | Package | Installs |
|---|---|---|
| macOS (Apple silicon; Intel: `osx-x64`) | `contextindex-agent-<version>-osx-arm64.pkg`, `…-osx-x64.pkg` | `/usr/local/contextindex-agent/`, the command `/usr/local/bin/contextindex-agent`, the LaunchAgent `/Library/LaunchAgents/local.contextindex.agent.plist` |
| Debian, Ubuntu (x64, ARM64) | `contextindex-agent-<version>-linux-x64.deb`, `…-linux-arm64.deb` | `/usr/bin/contextindex-agent`, the systemd user unit `contextindex-agent.service`, `/etc/contextindex-agent/agent.json` |
| Fedora, RHEL, AlmaLinux, Rocky Linux (x64, ARM64) | `contextindex-agent-<version>-linux-x64.rpm`, `…-linux-arm64.rpm` | the same as the Debian package |

Check the download against the release's `SHA256SUMS.txt` first ([Verify a download](./verify-download)). The packages need
administrator rights to install; the agent itself always runs as the signed-in user, never as root.

## macOS {#macos}

On an Intel Mac, take `contextindex-agent-<version>-osx-x64.pkg`; everything else is the same.

```bash
sudo installer -pkg contextindex-agent-<version>-osx-arm64.pkg -target /
contextindex-agent --version
```

The package is not signed with an Apple Developer ID and the executable is signed ad hoc. `sudo installer`, an MDM and `curl`
downloads install it without a question. A package downloaded with a browser and opened in the Finder is blocked by Gatekeeper the
first time: open it with right-click > **Open**, or remove the quarantine mark first with
`xattr -d com.apple.quarantine contextindex-agent-<version>-osx-arm64.pkg` ([macOS Gatekeeper](./verify-download#macos-gatekeeper)).

After the installation the agent runs in every user's session (it starts at sign-in, and at once for the users signed in during the
installation). Until a user connects the computer, it waits for the enrollment. Each user then runs once:

```bash
contextindex-agent enroll https://contextindex.example.org     # asks for the enrollment code from the dashboard
contextindex-agent add ~/src/my-app
```

**Settings file next to the package.** When a file named `contextindex-agent.json` lies in the same folder as the package, the
installation takes its settings into the machine configuration. It uses the format of `agent.json` (see
[Settings](#settings)); an optional `enrollmentCode` connects the computer for the user signed in at the screen during the
installation and is never written to a file. A code works once and only for the account it was created for, so use it for a
single computer, never in a file you hand out to several people:

```json
{ "server": "https://contextindex.example.org", "enrollmentCode": "XXXX-XXXX-XXXX" }
```

**Uninstall.** Run `contextindex-agent logout` as each user first if the device should also disappear from the server (or revoke it in
the dashboard later), then:

```bash
sudo /usr/local/contextindex-agent/uninstall.sh                                  # keeps the machine configuration
sudo /usr/local/contextindex-agent/uninstall.sh --remove-machine-configuration   # also deletes it
```

The uninstall script never deletes a user's data: the enrollment, the state and the logs stay in each home folder (the paths are in
[Client agent](./client-agent#settings)).

## Debian and Ubuntu {#debian}

```bash
sudo apt install ./contextindex-agent-<version>-linux-x64.deb
contextindex-agent --version
```

## Fedora, RHEL and compatible distributions {#rpm}

```bash
sudo dnf install ./contextindex-agent-<version>-linux-x64.rpm
contextindex-agent --version
```

### What the Linux packages do {#linux-background}

- The systemd user unit `contextindex-agent.service` (in `/usr/lib/systemd/user`) is **enabled for every user** on the first
  installation (`systemctl --global enable`). It starts at each user's next sign-in, and at once for the users signed in during the
  installation. It runs with the user's rights and writes its log to the journal and to `~/.local/state/contextindex-agent/logs`.
- To keep the agent from starting for everyone, run `sudo systemctl --global disable contextindex-agent.service`; upgrades keep that
  decision. A single user turns it off with `systemctl --user disable --now contextindex-agent.service`.
- The agent also syncs while a user is signed out only with lingering (`sudo loginctl enable-linger <user>`).
- `/etc/contextindex-agent/agent.json` is a configuration file of the package: upgrades never overwrite your changes.
- Upgrades restart the running agents on the new executable. Removing the package (`apt remove`, `dnf remove`) stops them and removes
  the executable and the unit; `apt purge` also deletes `/etc/contextindex-agent`. No package step touches a user's data.

## Tray icon on Linux and macOS {#tray-icon}

The packages add the XDG autostart entry `/etc/xdg/autostart/contextindex-agent-tray.desktop`, so the [tray icon](./client-agent#tray-icon)
appears at the next desktop sign-in; `autostart install` writes the same entry for the installed executable. A user switches it off with a
file of that name in `~/.config/autostart/` that contains `Hidden=true`. The icon needs GTK 3 and `libayatana-appindicator3` (or
`libappindicator3`); GNOME shows it only with an AppIndicator extension. Without these, and on servers, the agent works as before and
`contextindex-agent tray` says why there is no icon. On macOS the agent's background start shows the icon in the menu bar.

## Settings for every user {#settings}

The machine configuration holds the settings IT decides for all users; the format is that of `agent.json`:

```json
{
  "server": "https://contextindex.example.org",
  "proxy": "http://proxy.example.org:8080",
  "tls": { "extraRootCertificate": "/etc/ssl/certs/company-root-ca.pem" },
  "extraExcludePatterns": ["*.log", "tmp/"],
  "locked": true
}
```

| Setting | Meaning |
|---|---|
| `server` | The server address `enroll` uses when the user gives none. |
| `deviceName` | The device name shown in the dashboard (default: the computer name). |
| `proxy` | An explicit proxy instead of the system proxy. |
| `tls.extraRootCertificate` | A root certificate trusted in addition to the system's (a proxy that inspects TLS, a private certificate authority). |
| `extraExcludePatterns` | Patterns excluded in addition to the server's rules (the agent can only be stricter than the server). |
| `debounceSeconds`, `rescanMinutes`, `heartbeatMinutes` | Timing of the background sync. |
| `locked` | `true`: these settings win over the users' own settings, the environment and command-line options. |

The file is `/Library/Application Support/ContextIndex Agent/agent.json` on macOS and `/etc/contextindex-agent/agent.json` on
Linux. Every user can read it, so it must not contain secrets (no enrollment codes, no proxy passwords). Write it with your
deployment tool, or with `sudo contextindex-agent configure --scope machine --server https://contextindex.example.org`.
`contextindex-agent configure` shows each user which value wins and where it comes from.

## Roll out with an MDM (macOS) {#mdm}

1. **Package.** Upload `contextindex-agent-<version>-osx-arm64.pkg` to your MDM as an installer package: in Jamf Pro as a package
   in a policy, in Microsoft Intune as a macOS app (PKG), in Kandji or Mosyle as a custom app. MDM installations are not blocked
   by Gatekeeper.
2. **Settings.** Deploy a configuration profile for the preference domain `com.contextindex.agent`. The repository has a sample:
   [`contrib/mdm/com.contextindex.agent.mobileconfig`](https://github.com/context-index/ContextIndex/blob/main/contrib/mdm/com.contextindex.agent.mobileconfig)
   (set your server address and new `PayloadUUID` values with `uuidgen`). In Jamf Pro you can instead upload only the settings under
   **Application & Custom Settings**, in Intune as a **Preference file** for the domain `com.contextindex.agent`. The keys are
   those of the table above. Settings from a profile are enforced: they win over every other source, like a locked machine
   configuration.
3. **Enrollment.** Each user connects the computer once with `contextindex-agent enroll` and a code from the dashboard
   (<span class="ci-ui" data-key="NavClientAgent">Client agent</span>); the server address comes from the profile. An enrollment code
   belongs to one user and works once, so never put one into a profile or a shared settings file.

**Privacy permissions.** Folders in Desktop, Documents and Downloads are protected by macOS: the agent may need the user's permission,
and because it is signed ad hoc, a privacy (PPPC) profile cannot allow it in advance, and macOS may ask again after an update.
Recommend keeping the synced folders elsewhere, for example in `~/src` or `~/Projects`.

## Roll out with a fleet tool (Linux) {#fleet}

Install the package from your own repository or file share, write the machine configuration, and leave enrollment to each user. An
Ansible example:

```yaml
- name: ContextIndex client agent
  hosts: workstations
  become: true
  tasks:
    - name: Package (Debian and Ubuntu; use ansible.builtin.dnf for the RPM)
      ansible.builtin.apt:
        deb: "https://files.example.org/contextindex/contextindex-agent-{{ version }}-linux-x64.deb"
    - name: Machine configuration for every user
      ansible.builtin.copy:
        dest: /etc/contextindex-agent/agent.json
        mode: "0644"
        content: |
          { "server": "https://contextindex.example.org", "locked": true }
```

Puppet, Salt or Chef do the same: the package resource, then the file `/etc/contextindex-agent/agent.json`. Images built without a
running systemd get the unit enabled as well; it starts at the first sign-in.

## Troubleshooting {#troubleshooting}

| Symptom | What to do |
|---|---|
| macOS: *"contextindex-agent-….pkg" cannot be opened* | Open the package with right-click > **Open**, or remove the quarantine mark with `xattr` (see [macOS](#macos)). |
| macOS: the settings file was not taken | It must be named exactly `contextindex-agent.json` and lie next to the package. The installer log says why: `grep contextindex-agent /var/log/install.log`. |
| The agent does not run in the background | macOS: `launchctl print gui/$(id -u)/local.contextindex.agent`. Linux: `systemctl --user status contextindex-agent.service` and `systemctl --global is-enabled contextindex-agent.service`. |
| A setting has no effect | `contextindex-agent configure` shows each value with its source: a locked machine configuration or an MDM profile wins over the user's own settings. |
| The device is still listed after uninstalling | Removing the package keeps the enrollment on the server. Revoke the device in the dashboard, or run `contextindex-agent logout` before uninstalling. |
