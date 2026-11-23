---
title: "Users: setup-admin, reset-password, unlock"
description: "Create the first administrator without a browser, reset a forgotten password and clear a sign-in lockout from the command line."
---

Three commands manage local accounts with direct access to the data directory: for headless installations, scripted setups and
the day an administrator is locked out. They are meant for **local accounts** (user name and password); users who sign in with
company SSO are managed by the identity provider.

```text
contextindex setup-admin [user] [--display-name <name>] [--email <address>]
contextindex reset-password <user>
contextindex unlock <user>
```

## Passwords {#passwords}

`setup-admin` and `reset-password` take the password from the environment variable **`CONTEXTINDEX_ADMIN_PASSWORD`** when it is
set, otherwise they ask for it on the terminal without echoing it (Backspace works, Enter ends the input).

- Prompts: <span class="ci-msg">Administrator password (min. 12 characters):</span> and <span class="ci-msg">New password (min. 12
  characters):</span>. The password is asked **once**; there is no confirmation, so type carefully.
- When input is redirected (a script, a pipe, `docker compose exec -T`), there is no prompt and the command stops with
  <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span>
- The password rules are the same as in the web app: at least **12 characters** with at least **4 different characters**; no
  character classes are required. A long passphrase is fine.

:::warning[Keep the password out of history and logs]

An environment variable set on the command line ends up in the shell history. Prefer the prompt in interactive sessions; in scripts,
read the value from a secret store, and unset it afterwards.

:::

## setup-admin {#setup-admin}

Creates the **first administrator** of an installation that has no users yet: the same account as the account step of the
[first-run setup](../getting-started/first-run-setup).

| Argument / option | Default | Effect |
|---|---|---|
| `user` | `admin` | The user name of the administrator. |
| `--display-name <name>` | the user name | The name shown in the interface. |
| `--email <address>` | none | Optional e-mail address. When given, it is stored as confirmed. |

On success: <span class="ci-msg">Administrator '&lt;user&gt;' created.</span> (and the log line
<span class="ci-msg">First-run setup completed: administrator '&lt;user&gt;' created</span>). Afterwards the web app shows the sign-in
page instead of the setup page.

:::info[What the browser setup would also have asked]

`setup-admin` creates only the account. The other choices of the first-run setup keep their defaults: the database is the one the
[configuration](./index.md#the-database) selects (SQLite in the data directory unless configured), and the remaining settings are
changed later under *Administration*. To use PostgreSQL from the start, set `ContextIndex__Database__Provider` and
`ContextIndex__Database__ConnectionString` for both the CLI and the web app before running `setup-admin`.

:::

| Message | Exit code | Cause and solution |
|---|---|---|
| <span class="ci-msg">error: An administrator already exists.</span> | `2` | The installation already has users. Sign in, or use `reset-password`. |
| <span class="ci-msg">error: Validation failed: password: Passwords must be at least 12 characters.</span> | `2` | Password too short. Other password rules are reported the same way, for example <span class="ci-msg">Passwords must use at least 4 different characters.</span> |
| <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span> | `2` | No terminal for the prompt. |

Docker, without a terminal:

```bash
docker compose exec -T -e CONTEXTINDEX_ADMIN_PASSWORD='<password>' contextindex contextindex setup-admin admin
```

With a terminal (asks for the password):

```bash
docker compose exec contextindex contextindex setup-admin admin --display-name "Ada Admin" --email ada@example.org
```

## reset-password {#reset-password}

Sets a new password for a local user, **clears a lockout** and resets the failed sign-in counter. Existing sessions of the user are
signed out (the security stamp changes), and the reset is recorded in the audit log (`user.password-reset`, actor `cli`).

Output: <span class="ci-msg">Password reset; the account is unlocked and existing sessions are signed out.</span>

| Message | Exit code | Cause |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-password &lt;user&gt;</span> | `2` | No user name. |
| <span class="ci-msg">error: User not found.</span> | `2` | No user with this user name (the user name, not the display name or e-mail). |
| <span class="ci-msg">error: Passwords must be at least 12 characters.</span> | `2` | The new password breaks a password rule (several rules are listed in one line). |

```bash
contextindex reset-password admin
```

PowerShell 7, with the password from a masked prompt of the shell (for example in a remote session without a console for the
CLI):

```powershell
$env:CONTEXTINDEX_ADMIN_PASSWORD = Read-Host -Prompt "New password" -MaskInput
contextindex reset-password admin
Remove-Item Env:CONTEXTINDEX_ADMIN_PASSWORD
```

## unlock {#unlock}

Clears a **sign-in lockout** without changing the password. After 5 failed sign-ins an account is locked for 15 minutes; `unlock`
ends that at once and resets the counter. Recorded in the audit log as `user.unlocked`. In the web interface, administrators do the
same with the [Unlock](../administration/users-and-access.mdx#unlock-an-account) button of a locked-out account.

Output: <span class="ci-msg">User '&lt;user&gt;' unlocked.</span> The command succeeds also when the account was not locked.

| Message | Exit code | Cause |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex unlock &lt;user&gt;</span> | `2` | No user name. |
| <span class="ci-msg">error: User not found.</span> | `2` | Wrong user name. |

`unlock` does not enable a **disabled** account; an administrator enables it under *Administration → Users & Access*.

## Who may run these commands {#who-may-run-these-commands}

Anyone who can run the CLI with access to the data directory and the database. That is by design: the commands are the recovery path
when no administrator can sign in. Protect the data directory (and the PostgreSQL credentials) accordingly; see
[Security and audit](../administration/security-and-audit.mdx).

## Related pages {#related-pages}

- [First-run setup](../getting-started/first-run-setup).
- [Users and access](../administration/users-and-access.mdx).
- [Sign-in problems](../troubleshooting/sign-in-problems.mdx).
- [CLI reference](./index.md): data directory, database and exit codes.
