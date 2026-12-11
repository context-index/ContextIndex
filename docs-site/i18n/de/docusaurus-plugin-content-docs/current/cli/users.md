---
title: "Benutzer: setup-admin, setup-token, reset-password, reset-sign-in-methods, unlock"
description: "Erstelle den ersten Administrator ohne Browser, stelle ein neues Einrichtungs-Token aus, setze ein vergessenes Passwort oder verlorene Anmeldemethoden zurück und hebe eine Anmeldesperre über die Befehlszeile auf."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Diese Befehle verwalten lokale Konten mit direktem Zugriff auf das Datenverzeichnis: für Installationen ohne grafische Oberfläche, skriptgesteuerte Einrichtungen und
den Fall, dass ein Administrator ausgesperrt ist. Die Befehle sind für **lokale Konten** (Benutzername und Passwort) gedacht; Benutzer, die sich mit
dem SSO ihres Unternehmens anmelden, werden vom Identitätsanbieter verwaltet.

```text
contextindex setup-admin [user] [--display-name <name>] [--email <address>]
contextindex setup-token [--new]
contextindex reset-password <user>
contextindex reset-sign-in-methods <user>
contextindex unlock <user>
```

`reset-password`, `unlock` und `reset-sign-in-methods` gibt es auch als `users …`-Befehle ([Befehlsreferenz](./reference.mdx#users)), die
auch gegen einen laufenden Server arbeiten.

Wie alle Befehle akzeptieren sie `--data <folder>` für das Datenverzeichnis ([CLI-Referenz](./index.md)). Führe sie unter dem Konto aus, unter dem
der Webhost läuft, und verwende dessen Datenverzeichnis: Andernfalls ändern sie eine andere, möglicherweise leere Installation.

## Passwörter {#passwords}

`setup-admin` und `reset-password` übernehmen das Passwort aus der Umgebungsvariable **`CONTEXTINDEX_ADMIN_PASSWORD`**, wenn diese
gesetzt ist. Andernfalls fragen sie es im Terminal ab, ohne die Eingabe anzuzeigen (die Rücktaste funktioniert, die Eingabetaste beendet die Eingabe).

- Eingabeaufforderungen: <span class="ci-msg">Administrator password (min. 12 characters):</span> und <span class="ci-msg">New password (min. 12
  characters):</span>. Das Passwort wird **einmal** abgefragt; es gibt keine Bestätigung, gib es daher sorgfältig ein.
- Wenn die Eingabe umgeleitet wird (ein Skript, eine Pipe, `docker compose exec -T`), gibt es keine Eingabeaufforderung und der Befehl wird beendet mit
  <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span>
- Es gelten dieselben Passwortregeln wie in der Web-App: mindestens **12 Zeichen** mit mindestens **4 unterschiedlichen Zeichen**; bestimmte
  Zeichenklassen sind nicht erforderlich. Eine lange Passphrase ist geeignet.

:::warning[Halte das Passwort aus dem Verlauf und den Protokollen fern]

Eine Umgebungsvariable, die du auf der Befehlszeile setzt, landet im Shell-Verlauf. Verwende in interaktiven Sitzungen vorzugsweise die Eingabeaufforderung; lies in Skripten
den Wert aus einem Geheimnisspeicher und entferne die Umgebungsvariable anschliessend.

:::

## setup-admin {#setup-admin}

Erstellt den **ersten Administrator** einer Installation, die noch keine Benutzer hat: dasselbe Konto wie im Schritt zur Kontoerstellung bei der
[Ersteinrichtung](../getting-started/first-run-setup).

| Argument / Option | Standardwert | Wirkung |
|---|---|---|
| `user` | `admin` | Der Benutzername des Administrators. |
| `--display-name <name>` | der Benutzername | Der in der Oberfläche angezeigte Name. |
| `--email <address>` | keine | Optionale E-Mail-Adresse. Wenn angegeben, wird sie als bestätigt gespeichert. |

Bei Erfolg: <span class="ci-msg">Administrator '&lt;user&gt;' created.</span> (und die Protokollzeile
<span class="ci-msg">First-run setup completed: administrator '&lt;user&gt;' created</span>), gefolgt von den **10
Wiederherstellungscodes** des Administrators, die nur dieses eine Mal ausgegeben werden:

```text
Administrator 'admin' created.

Recovery codes (shown only now - save them somewhere safe, e.g. a password manager or a printout):

   1. k7m2q-xr4td
   2. …
  10. …

If you forget your password, you can reset it only with one of these codes (each works once; sign-in page:
'Use a recovery code'), by another administrator, or on the server with 'contextindex reset-password'.
A reset link by e-mail exists only when e-mail (SMTP) is set up under Administration > Notifications.
```

Danach zeigt die Web-App die Anmeldeseite anstelle der Einrichtungsseite; das Einrichtungs-Token wird nicht mehr benötigt. Speichere die Codes bei der Verwendung von Skripten
in deinem Geheimnisspeicher statt in einem Build-Protokoll.

:::info[Was die Einrichtung im Browser zusätzlich abgefragt hätte]

`setup-admin` erstellt nur das Konto. Die anderen Auswahlmöglichkeiten der Ersteinrichtung behalten ihre Standardwerte: Als Datenbank wird diejenige verwendet, die die CLI
[immer verwendet](./index.md#the-database) (per Konfiguration gesetzt, sonst in `database.json` gespeichert, sonst SQLite im Datenverzeichnis), und die übrigen Einstellungen
werden später unter *Administration* geändert. Um PostgreSQL von Anfang an zu verwenden, setze `ContextIndex__Database__Provider` und
`ContextIndex__Database__ConnectionString` sowohl für die CLI als auch für die Web-App, bevor du `setup-admin` ausführst.

:::

| Meldung | Exitcode | Ursache und Lösung |
|---|---|---|
| <span class="ci-msg">error: An administrator already exists.</span> | `2` | Die Installation hat bereits Benutzer. Melde dich an oder verwende `reset-password`. |
| <span class="ci-msg">error: Validation failed: password: Passwords must be at least 12 characters.</span> | `2` | Das Passwort ist zu kurz. Andere Passwortregeln werden auf dieselbe Weise gemeldet, zum Beispiel <span class="ci-msg">Passwords must use at least 4 different characters.</span> |
| <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span> | `2` | Kein Terminal für die Eingabeaufforderung vorhanden. |

Docker, ohne Terminal:

```bash
docker compose exec -T -e CONTEXTINDEX_ADMIN_PASSWORD='<password>' contextindex contextindex setup-admin admin
```

Mit Terminal (fragt nach dem Passwort):

```bash
docker compose exec contextindex contextindex setup-admin admin --display-name "Ada Admin" --email ada@example.org
```

## setup-token {#setup-token}

Zeigt den Status des einmaligen **Einrichtungs-Tokens** einer neuen Installation an oder erneuert es ([Ersteinrichtung](../getting-started/first-run-setup#the-setup-token)).
Nützlich, wenn das Token im Protokoll abgelaufen oder das Protokoll nicht zugänglich ist.

| Befehl | Wirkung |
|---|---|
| `contextindex setup-token` | Gibt an, ob ein Token gültig ist: <span class="ci-msg">A setup token is valid until ….</span>, <span class="ci-msg">The last setup token has expired.</span> oder <span class="ci-msg">No setup token has been issued yet.</span>, und wo der Server es ausgibt. Nur der Hash wird gespeichert, daher kann das Token selbst nicht erneut angezeigt werden. |
| `contextindex setup-token --new` | Stellt ein neues Token aus und gibt es im selben umrahmten Banner wie der Server aus (mit der Einrichtungsadresse, wenn `ContextIndex:PublicBaseUrl` gesetzt ist). Das vorherige Token verliert seine Gültigkeit. Wird als `setup.token-issued` im Audit-Protokoll erfasst (niemals der Wert). |

```bash
sudo -u contextindex contextindex setup-token --new --data /var/lib/contextindex   # Linux service
docker compose exec contextindex contextindex setup-token --new                    # Docker
```

| Meldung | Exitcode | Ursache |
|---|---|---|
| <span class="ci-msg">error: Setup is complete: an administrator exists, so no setup token is needed or accepted.</span> | `2` | Die Einrichtung ist abgeschlossen; melde dich stattdessen an. |

## reset-password {#reset-password}

Setzt ein neues Passwort für einen lokalen Benutzer, **hebt eine Sperre auf** und setzt den Zähler fehlgeschlagener Anmeldungen zurück. Bestehende Sitzungen des Benutzers werden
abgemeldet (der Sicherheitsstempel ändert sich), und das Zurücksetzen wird im Audit-Protokoll erfasst (`user.password-reset`, Akteur `cli`).

Ausgabe: <span class="ci-msg">Password reset; the account is unlocked and existing sessions are signed out.</span> Bei einem lokalen Konto
zusätzlich <span class="ci-msg">At the next sign-in the user saves a new set of recovery codes (the old ones no longer work).</span> Zweite
Faktoren und Passkeys bleiben erhalten; siehe [reset-sign-in-methods](#reset-sign-in-methods).

| Meldung | Exitcode | Ursache |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-password &lt;user&gt;</span> | `2` | Kein Benutzername angegeben. |
| <span class="ci-msg">error: User not found.</span> | `2` | Kein Benutzer mit diesem Benutzernamen vorhanden (gemeint ist der Benutzername, nicht der Anzeigename oder die E-Mail-Adresse). |
| <span class="ci-msg">error: Passwords must be at least 12 characters.</span> | `2` | Das neue Passwort verletzt eine Passwortregel (mehrere Regeln werden in einer Zeile aufgeführt). |

```bash
contextindex reset-password admin
```

PowerShell 7, mit dem Passwort aus einer maskierten Eingabeaufforderung der Shell (zum Beispiel in einer Remotesitzung ohne Konsole für die
CLI):

```powershell
$env:CONTEXTINDEX_ADMIN_PASSWORD = Read-Host -Prompt "New password" -MaskInput
contextindex reset-password admin
Remove-Item Env:CONTEXTINDEX_ADMIN_PASSWORD
```

## reset-sign-in-methods {#reset-sign-in-methods}

Der letzte Ausweg, wenn ein Benutzer alle zweiten Faktoren (Telefon, Sicherheitsschlüssel) **und** die Wiederherstellungscodes verloren hat und kein Administrator die Anmeldemethoden in
der Oberfläche zurücksetzen kann ([Anmeldemethoden zurücksetzen](../administration/users-and-access#reset-sign-in-methods)). Entfernt alle Passkeys und zweiten
Faktoren eines lokalen Kontos, beendet dessen Sitzungen und hebt die Gültigkeit gemerkter Geräte auf; bei der nächsten Anmeldung speichert der Benutzer neue Wiederherstellungscodes und richtet
erneut einen zweiten Faktor ein, falls einer erforderlich ist. Das Passwort wird nicht geändert. Wird als `user.sign-in-methods-reset` im Audit-Protokoll erfasst.

Ausgabe: <span class="ci-msg">The second factors and passkeys of '&lt;user&gt;' were removed; existing sessions are signed out.</span>
<span class="ci-msg">At the next sign-in the user saves a new set of recovery codes and sets up a second factor again if one is
required.</span>

| Meldung | Exitcode | Ursache |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-sign-in-methods &lt;user&gt;</span> | `2` | Kein Benutzername angegeben. |
| <span class="ci-msg">error: User not found.</span> | `2` | Falscher Benutzername. |
| <span class="ci-msg">error: The account signs in with an identity provider; its sign-in methods are managed there.</span> | `2` | Ein SSO-Konto. |

## unlock {#unlock}

Hebt eine **Anmeldesperre** auf, ohne das Passwort zu ändern. Nach 5 fehlgeschlagenen Anmeldungen wird ein Konto für 15 Minuten gesperrt; `unlock`
hebt diese Sperre sofort auf und setzt den Zähler zurück. Wird im Audit-Protokoll als `user.unlocked` erfasst. In der Weboberfläche führen Administratoren
dieselbe Aktion mit der Schaltfläche [Entsperren](../administration/users-and-access.mdx#unlock-an-account) eines gesperrten Kontos aus.

Ausgabe: <span class="ci-msg">User '&lt;user&gt;' unlocked.</span> Der Befehl ist auch dann erfolgreich, wenn das Konto nicht gesperrt war.

| Meldung | Exitcode | Ursache |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex unlock &lt;user&gt;</span> | `2` | Kein Benutzername angegeben. |
| <span class="ci-msg">error: User not found.</span> | `2` | Falscher Benutzername. |

`unlock` aktiviert kein **deaktiviertes** Konto; ein Administrator aktiviert es unter *Administration → Benutzer & Zugriff*.

## Wer diese Befehle ausführen darf {#who-may-run-these-commands}

Jeder, der die CLI mit Zugriff auf das Datenverzeichnis und die Datenbank ausführen kann. Das ist beabsichtigt: Die Befehle ermöglichen die Wiederherstellung,
wenn sich kein Administrator mehr anmelden kann. Schütze das Datenverzeichnis (und die PostgreSQL-Zugangsdaten) entsprechend; siehe
[Sicherheit und Audit](../administration/security-and-audit.mdx).

## Verwandte Seiten {#related-pages}

- [Ersteinrichtung](../getting-started/first-run-setup).
- [Passwortwiederherstellung](../administration/password-recovery.mdx): alle Wege zurück in ein Konto.
- [Benutzer & Zugriff](../administration/users-and-access.mdx).
- [Anmeldeprobleme](../troubleshooting/sign-in-problems.mdx).
- [CLI-Referenz](./index.md): Datenverzeichnis, Datenbank und Exitcodes.
