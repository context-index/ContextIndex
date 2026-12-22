<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
# ContextIndex client agent

`contextindex-agent` syncs folders of your computer to your personal area on a ContextIndex server. The server indexes them as
personal projects that only you can read, and your AI tools find them through the server's search and MCP tools.

It is one self-contained executable: no .NET installation is needed. Your administrator must switch the client agent on first
(Administration › Client agents).

## Quick start

1. Unpack the archive and put `contextindex-agent` (`contextindex-agent.exe` on Windows) in a folder on your `PATH`.
   - macOS: the executable is not notarized yet; allow it once with `xattr -d com.apple.quarantine contextindex-agent`.
   - Linux and macOS: keep it executable (`chmod +x contextindex-agent`).
2. Create an enrollment code in the dashboard: **Account › Client agent › Connect a computer**. The code works once and expires.
3. Connect this computer:

   ```
   contextindex-agent enroll https://contextindex.example.org --code ABCD-EFGH-JKMN
   ```

4. Add a folder and upload it:

   ```
   contextindex-agent add ~/src/my-app
   contextindex-agent sync          # once, or:
   contextindex-agent run           # keeps watching the folders until you stop it (Ctrl+C)
   ```

5. Check what happened: `contextindex-agent status`.
6. Optional: let Claude Code, VS Code and Cursor use the server: `contextindex-agent tools setup all --dry-run` shows what would
   change, `contextindex-agent tools setup all` does it.

Only the files the server would index are uploaded (`.gitignore`, the server's exclusions and size limit); files that look like they
contain secrets are skipped and reported, and nothing is uploaded twice. Your local path never leaves the computer.

## More

- `contextindex-agent --help` and `contextindex-agent <command> --help` list every command and option.
- Installation, enrollment, folders and troubleshooting: https://docs.contextindex.ch/docs/installation/client-agent
- Every command: https://docs.contextindex.ch/docs/cli/agent
- Verify the download: `sha256sum -c SHA256SUMS.txt --ignore-missing` next to the archive (the checksum file of the release is signed;
  see the release notes).
