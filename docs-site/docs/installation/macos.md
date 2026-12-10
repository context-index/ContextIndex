---
title: "Install on macOS"
description: "Install ContextIndex from the release archive on a Mac with Apple Silicon: download, verification, Gatekeeper and quarantine, starting at login with launchd, and the data directory."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

This page installs the release archive on a **Mac with Apple Silicon** (M1 or later). For a **Mac with an Intel processor**, take the
`osx-x64` files instead of `osx-arm64` (archive and package); every step is the same. `uname -m` prints `arm64` on Apple Silicon and
`x86_64` on Intel.

## Requirements {#requirements}

- macOS on Apple Silicon (`osx-arm64`) or on Intel (`osx-x64`).
- No .NET installation: the archive contains the runtime.
- Optional: Git for Git-aware indexing. macOS offers to install the Command Line Tools the first time you run `git`
  (`xcode-select --install`), or use Homebrew (`brew install git`).

The local AI chat runs on the CPU on macOS (Apple Silicon's CPU is fast; ContextIndex offloads to GPUs only through Vulkan, not Metal). See
[System requirements](../getting-started/system-requirements#gpu-optional). Embedding models can use CoreML on Apple Silicon
(*Apple GPU / Neural Engine*) when an administrator chooses it under
[Models & Embeddings → Hardware](../user-guide/models-and-embeddings#hardware); this is not verified on real hardware yet, and any
failure falls back to the CPU. On an Intel Mac, embeddings and the local AI chat run on the CPU only
([Windows ARM64 and Intel Macs](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

## Installer package {#installer-package}

The **pkg** installs ContextIndex for all users and runs it as a launchd daemon that starts with the computer. It is the right choice
for one Mac that serves ContextIndex all the time. Steps 1 to 4 below describe the archive, which stays the choice for use under your
own account.

1. Download `contextindex-0.9.0-beta.3-osx-arm64.pkg` and `SHA256SUMS.txt` from the project's GitHub Releases page and check the file
   ([Verify a download](./verify-download)):

   ```bash
   grep '  contextindex-0.9.0-beta.3-osx-arm64.pkg$' SHA256SUMS.txt | shasum -a 256 -c
   ```

2. Install it in Terminal (or open the file in Finder and follow the installer):

   ```bash
   sudo installer -pkg contextindex-0.9.0-beta.3-osx-arm64.pkg -target /
   ```

3. Open **http://127.0.0.1:5184** and complete the [first-run setup](../getting-started/first-run-setup). It asks for a one-time setup
   token, which the service writes to its log file:

   ```bash
   sudo tail -f /Library/Logs/ContextIndex/contextindex.log
   ```

**Gatekeeper.** The package is **not signed** with a Developer ID yet (and not notarized). When a browser downloaded it, macOS blocks
it with a message like *"contextindex-… .pkg" Not Opened* when you open it in Finder. After you have checked the download with
`SHA256SUMS.txt`, allow it under *System Settings → Privacy & Security → Open Anyway*, or remove the quarantine mark first:

```bash
xattr -d com.apple.quarantine contextindex-0.9.0-beta.3-osx-arm64.pkg
```

Files downloaded with `curl` or `gh release download` carry no quarantine mark. More: [Verify a download](./verify-download#macos-gatekeeper).

| What | Where |
|---|---|
| The program | `/usr/local/contextindex` (the contents of the archive) |
| The CLI | The link `/usr/local/bin/contextindex` |
| The service | The launchd daemon `local.contextindex` (`/Library/LaunchDaemons/local.contextindex.plist`), run by a hidden system user; started at the end of the installation and at every boot |
| The data directory | `/Library/Application Support/ContextIndex`, not your `~/Library/Application Support/ContextIndex` |
| The log and the setup token | `/Library/Logs/ContextIndex/contextindex.log` |
| The package receipt | `ch.contextindex.contextindex` (`pkgutil --pkg-info ch.contextindex.contextindex`) |

The details of the daemon are on [Running as a service](../administration/running-as-a-service.md#macos-launchd).

**Upgrade:** install the pkg of the new version. Its preinstall step removes the old version with its service first, so no old file
stays next to the new ones; the data directory is never touched. [Upgrading](./upgrading#installer-packages) has the steps.

**Remove:** macOS packages have no uninstaller, so the package ships one:

```bash
sudo /usr/local/contextindex/uninstall.sh
```

It removes the service, `/usr/local/contextindex`, the link and the package receipt. The data directory is kept.

## 1. Download and verify {#1-download-and-verify}

Download `contextindex-<version>-osx-arm64.tar.gz` and `SHA256SUMS.txt` from the project's GitHub Releases page, then:

```bash
grep '  contextindex-<version>-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-<version>-osx-arm64.tar.gz: OK
```

Recommended: check the signature of `SHA256SUMS.txt` with cosign ([Verify a download](./verify-download#signature)).

## 2. Extract {#2-extract}

```bash
mkdir -p ~/Applications/ContextIndex
tar -xzf contextindex-<version>-osx-arm64.tar.gz -C ~/Applications/ContextIndex
```

### Gatekeeper and quarantine {#gatekeeper-and-quarantine}

The binaries are ad-hoc signed but **not notarized**. Files downloaded with a browser carry the quarantine attribute, and Gatekeeper
refuses to run them (*"ContextIndex.Web" cannot be opened because the developer cannot be verified*, or the native libraries fail to
load). After checking the download with `SHA256SUMS.txt`, remove the attribute from the whole folder:

```bash
xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
```

Remove it from the folder, not only from the executable: the native libraries (ONNX runtime, llama.cpp) are loaded from it too.
Archives downloaded with `curl` or `gh release download` carry no quarantine attribute.

## 3. Start {#3-start}

```bash
~/Applications/ContextIndex/contextindex-<version>-osx-arm64/web/ContextIndex.Web
```

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /Users/<you>/Library/Application Support/ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Open **http://127.0.0.1:5184** and complete the [first-run setup](../getting-started/first-run-setup). <kbd>Ctrl</kbd>+<kbd>C</kbd>
in the terminal stops ContextIndex.

Put the CLI on your `PATH` for the terminal and your coding agents:

```bash
mkdir -p ~/.local/bin
ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
# add ~/.local/bin to PATH in ~/.zshrc if it is not there: export PATH="$HOME/.local/bin:$PATH"
contextindex info
```

More, also for apps started from the Dock and for *command not found*: [Installing the CLI](../cli/install.md#macos).

## 4. Start at login (launchd) {#4-start-at-login-launchd}

ContextIndex has no menu bar item and no login item of its own. A launch agent starts it when you log in and restarts it if it stops.
(The archive's sample `contrib/launchd/local.contextindex.plist` is a system-wide daemon, described on
[Running as a service](../administration/running-as-a-service.md#macos-launchd).) For the folder of this page, write the agent like
this:

```xml title="~/Library/LaunchAgents/org.contextindex.web.plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>org.contextindex.web</string>
  <key>ProgramArguments</key>
  <array>
    <string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web/ContextIndex.Web</string>
  </array>
  <key>WorkingDirectory</key><string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web</string>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><dict><key>SuccessfulExit</key><false/></dict>
  <key>StandardOutPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
  <key>StandardErrorPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
</dict>
</plist>
```

Replace `YOU` and `VERSION`, then:

```bash
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/org.contextindex.web.plist
launchctl kickstart -k gui/$(id -u)/org.contextindex.web     # restart
launchctl bootout gui/$(id -u)/org.contextindex.web          # stop and unload
tail -f ~/Library/Logs/ContextIndex.log                       # the log
```

The agent runs as you, so it uses your data directory and can read your repositories. launchd stops it with `SIGTERM`, and the host
shuts down gracefully (running indexing runs end as *Interrupted*); add `<key>ExitTimeOut</key><integer>45</integer>` to give it the
full 30 seconds. To start ContextIndex with the computer, without a login and as a separate system user, install it as a launchd
daemon instead: `sudo contextindex service install` ([Running as a service](../administration/running-as-a-service.md#macos-launchd)).

launchd starts programs with a minimal `PATH`. If Git was installed with Homebrew, add an `EnvironmentVariables` entry with
`PATH` = `/opt/homebrew/bin:/usr/bin:/bin` to the plist, or Git-aware indexing falls back to plain folders. Configuration keys go
into the same `EnvironmentVariables` dictionary, for example `ContextIndex__DataDirectory`.

## Folders and permissions {#folders-and-permissions}

| Path | Content |
|---|---|
| `~/Applications/ContextIndex/contextindex-<version>-osx-arm64/` | The program |
| `~/Library/Application Support/ContextIndex/` | The [data directory](../administration/data-directory) |

macOS protects some folders (Desktop, Documents, Downloads, iCloud Drive, external volumes). When ContextIndex indexes sources there,
macOS may ask the terminal (or, for a launch agent, ContextIndex) for access the first time; without access the folder cannot be read
and the indexing run reports it. Repositories in another folder, such as `~/src`, are not affected.

On macOS the key ring in the data directory is stored unencrypted unless a certificate is configured
(`ContextIndex__DataProtection__CertificatePath`); ContextIndex restricts the data directory to your user (`0700`).

## Troubleshooting {#troubleshooting}

| Symptom | Cause | Solution |
|---|---|---|
| *cannot be opened because the developer cannot be verified*, or *library load disallowed by system policy* | Quarantine attribute | `xattr -dr com.apple.quarantine <folder>` ([above](#gatekeeper-and-quarantine)) |
| *address already in use* | Port 5184 is taken. | Stop the other process or start with `--urls http://127.0.0.1:5185`. |
| A folder in Documents or Desktop is not indexed | macOS privacy protection | Allow access under System Settings → Privacy & Security → Files and Folders (or Full Disk Access), or move the sources. |
| The local AI chat is slower than on a PC with a GPU | No GPU acceleration on macOS | Expected; choose a smaller model. |

More: [Troubleshooting](../troubleshooting/).

## Related pages {#related-pages}

- [Quick start](../getting-started/quick-start)
- [Upgrading](./upgrading), [Backup and restore](./backup-and-restore), [Uninstall](./uninstall)
