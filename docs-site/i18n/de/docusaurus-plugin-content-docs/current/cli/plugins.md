---
title: "contextindex plugins"
description: "Plugin-Pakete über die Kommandozeile auflisten, installieren, aktualisieren und deinstallieren, mit derselben Validierung, Signaturrichtlinie und demselben Audit-Protokoll wie unter Administration → Plugins."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex plugins` führt die Paketoperationen von *Administration → Plugins* für Betreiber mit Zugriff auf den Server aus: mit
derselben Validierung, derselben Signaturrichtlinie und demselben Audit-Protokoll. Das ist nützlich, wenn Pakete per Skript bereitgestellt
werden oder Uploads über den Browser nicht gewünscht sind.

```text
contextindex plugins [list]
contextindex plugins install <package.cipkg>
contextindex plugins uninstall <plugin-id>
```

Jeder andere Unterbefehl oder ein fehlendes Argument gibt <span class="ci-msg">error: Usage: contextindex plugins list | install
&lt;package.cipkg&gt; | uninstall &lt;plugin-id&gt;</span> aus (Exitcode `2`).

:::danger[Plugins werden mit den Berechtigungen von ContextIndex ausgeführt]

ContextIndex akzeptiert nur Plugins, die von ContextIndex signiert wurden. Bevor das Plugin startet, prüft ein Administrator die angeforderten Berechtigungen und gibt die Installation oder das Update frei. Unsignierte Plugins sind nur in der Umgebung `Development` zulässig.

:::

## plugins list {#plugins-list}

```text
Plugin loading: enabled; directory: /srv/contextindex/plugins
Installation id: fc535d39-c8b6-4e56-88a7-157cc5ab74f3
acme.proto  1.2.0  not-approved  publisher: trusted ContextIndex  acme.proto/Acme.Proto.dll
```

- Zeile 1: Gibt an, ob das Laden von Plugins aktiviert ist. Falls nicht, zeigt die Zeile die Variable, die es aktiviert. Danach folgt das Plugin-Verzeichnis.
- `Installation id`: Die ID dieser Installation, an die lizenzierte Plugins gebunden sind.
- Eine Zeile pro Plugin-Paket: Plugin-ID, Version, **Status**, Herausgeberprüfung und Pfad im Plugin-Verzeichnis.
- Ohne Pakete: <span class="ci-msg">No plugins installed.</span>

| Status | Bedeutung |
|---|---|
| `blocked-by-configuration` | Das Laden von Plugins ist ausgeschaltet (`ContextIndex:Plugins:Enabled = false`). |
| `not-approved` | Installiert, wartet auf die Freigabe durch einen Administrator. |
| `changed` | Eine Datei weicht von der freigegebenen Datei ab: Prüfe sie und gib sie erneut frei. |
| `approved` | Freigegeben, aber noch nicht geladen. |
| `active` | Geladen und in Ausführung. |
| `failed` | Das Laden oder die Registrierung ist fehlgeschlagen; die Web-App zeigt den Grund an. |
| `requires-restart` | Die Aktivierung oder Deaktivierung wird nach einem Neustart wirksam. |
| `update-available` | Eine neue Version ist installiert; die aktive Version läuft weiter, bis die neue freigegeben wird. |

| Herausgeber | Bedeutung |
|---|---|
| `trusted <publisher>` | Mit einem vertrauenswürdigen Herausgeberschlüssel signiert. |
| `untrusted` | Signiert, aber mit einem Schlüssel, dem diese Installation nicht vertraut. |
| `unsigned` | Keine Signatur. |
| `invalid` | Die Signatur stimmt nicht mit dem Paket überein. |
| `no manifest` | Kein Paket mit Manifest (zum Beispiel eine einzelne Assembly). |

## plugins install {#plugins-install}

Installiert ein `.cipkg`-Paket oder **aktualisiert** ein installiertes Plugin auf die Version des Pakets.

| Argument / Option | Wirkung |
|---|---|
| `<package.cipkg>` | Pfad der Paketdatei (relative Pfade werden vom aktuellen Ordner aus aufgelöst). |

Das Paket wird genauso geprüft wie ein Upload in der Web-App: Grössenlimit, Manifest, SHA-256 jeder Datei im Abgleich mit dem Manifest,
eine Plugin-Assembly im Stammverzeichnis des Pakets mit einer konstanten ID, die mit dem Manifest übereinstimmt, Kompatibilität mit
dieser ContextIndex-Version und die Herausgebersignatur. Anschliessend werden die Dateien nach `<plugins>/<plugin-id>/` verschoben.
Eine laufende Web-App zeigt das Paket sofort an, ohne Neustart.

Ausgabe bei Erfolg:

```text
installed: acme.proto 1.2.0
Publisher: trusted 'ContextIndex', key 1a2b …
SHA-256: 3f…
Acme Proto 1.2.0 was installed. Review and approve it to activate it.
Approve it under Administration → Plugins; it runs only after the approval.
```

Das erste Wort gibt das Ergebnis an: `installed`, `updated` (mit `(was <version>)`) oder `unchanged`
(<span class="ci-msg">This exact package is already installed.</span>). Bei einem Update eines aktiven Plugins lautet die Meldung
<span class="ci-msg">Version &lt;new&gt; was installed. Version &lt;old&gt; stays active until you approve the update; approving switches
without a restart.</span> Warnungen folgen auf stderr, zum Beispiel <span class="ci-msg">warning: Another copy of this plugin is in the
plugins directory (&lt;path&gt;); remove it so that only one version can be approved.</span>

### Installationsfehler {#install-errors}

Alle mit Exitcode `2`; ein abgelehntes Paket wird im Audit-Protokoll erfasst.

| Meldung | Ursache und Lösung |
|---|---|
| <span class="ci-msg">error: '&lt;path&gt;' does not exist.</span> | Falscher Dateipfad. |
| <span class="ci-msg">… The package signature is invalid - the package was modified after it was signed or the signature is damaged: …</span> | Das Paket wurde verändert oder beschädigt. Beziehe es erneut vom Herausgeber. |
| <span class="ci-msg">… The plugin is not compatible with this ContextIndex: …</span> | Das Plugin benötigt eine andere Plugin-API- oder ContextIndex-Version. |
| <span class="ci-msg">… The package is empty.</span> / <span class="ci-msg">The package is larger than &lt;n&gt; MB (ContextIndex:Plugins:MaxPackageSizeMegabytes).</span> | Eine beschädigte oder zu grosse Datei. |
| <span class="ci-msg">… The manifest lists '&lt;file&gt;', which is not in the package.</span>, <span class="ci-msg">'&lt;file&gt;' does not match the SHA-256 in the manifest.</span>, <span class="ci-msg">'&lt;file&gt;' is in the package but not listed in the manifest's files.</span> | Das Paket stimmt nicht mit seinem Manifest überein. |
| <span class="ci-msg">… The package contains no assembly with a public IContextIndexPlugin implementation.</span> und die anderen Assembly-Prüfungen | Kein gültiges Plugin-Paket; kontaktiere den Herausgeber. |
| <span class="ci-msg">… The folder for this plugin id already exists in the plugins directory and does not contain this plugin. Remove it first.</span> | Ein fremder Ordner mit der ID des Plugins ist im Weg. |

## plugins uninstall {#plugins-uninstall}

Widerruft die Freigaben des Plugins, deaktiviert es und verschiebt seinen Ordner aus dem Plugin-Verzeichnis. Seine Lizenz und seine
geschützten Daten bleiben erhalten, sodass eine erneute Installation ein lizenziertes Plugin wiederherstellt.

| Ausgabe | Bedeutung |
|---|---|
| <span class="ci-msg">The plugin was removed and deactivated without a restart. Its license and protected data are kept.</span> | Erledigt. |
| <span class="ci-msg">The plugin was removed. It contributes source connectors or embedding providers and stays active until ContextIndex is restarted.</span> | Starte die Web-App neu, um es zu entladen. |

| Fehler (Exitcode `2`) | Ursache |
|---|---|
| <span class="ci-msg">error: No installed plugin has this id.</span> | Falsche ID; `plugins list` zeigt die IDs an. |
| <span class="ci-msg">error: This plugin lies directly in the plugins directory (not in its own folder); remove its files manually.</span> | Ein von Hand in das Stammverzeichnis kopiertes Plugin. |
| <span class="ci-msg">error: The folder '&lt;folder&gt;' also contains other plugins (&lt;path&gt;); remove the files manually.</span> | Mehrere Plugins teilen sich einen Ordner. |

## Berechtigungen und Zugangsdaten {#permissions-and-credentials}

Die Berechtigungen, die ein Plugin deklariert (Plugin-API 1.6: Netzwerk-Hosts, Netzwerk-Endpunkte, Zugangsdaten, sensible Fähigkeiten), mit denselben
Prüfungen und demselben Audit-Protokoll wie unter *Administration → Plugins* ([Berechtigungen](../administration/plugins.mdx#permissions)). Die Befehle
laufen lokal auf dem Datenverzeichnis oder, mit `--server`, gegen einen laufenden Server.

```text
contextindex plugins permissions [plugin-id] [--json]
contextindex plugins permission-grant <plugin-id> <permission-id[,permission-id…]|all> [--address <url>|network:@<name>=<url>,…]
contextindex plugins permission-deny <plugin-id> <permission-id[,permission-id…]|all> [--yes]
contextindex plugins credential-set <plugin-id> <name>
contextindex plugins credential-remove <plugin-id> <name> [--yes]
contextindex plugins approve <plugin-id> --grant <ids|all> [--deny <ids>] [--address <url>]
```

| Befehl | Was er tut |
|---|---|
| `permissions` | Ein Block pro Plugin: seine Zusammenfassung (`none`, `granted`, `limited`, `pending`, `denied`), dann eine Zeile pro Berechtigung mit ihrem Zustand, ihrer ID (`network:<host>`, `network:@<endpoint>`, `credential:<name>`, `capability:<name>`), den Schemas und Ports oder der Adresse des Endpunkts, ob für Zugangsdaten ein Wert gespeichert ist (nie der Wert selbst) und dem Zweck. |
| `permission-grant` | Erlaubt Berechtigungen; ein Netzwerk-Endpunkt braucht seine Adresse (`--address http://search.internal:8080`; führe den Befehl mit einer anderen Adresse erneut aus, um ihn zu verlegen). Ein Plugin, dessen erforderliche Berechtigungen nun alle erlaubt sind, wird aktiviert, sofern es freigegeben ist. |
| `permission-deny` | Verweigert Berechtigungen (fragt zuerst nach); eine verweigerte erforderliche Berechtigung hält das Plugin deaktiviert. |
| `credential-set` | Gibt Zugangsdaten ein oder ersetzt sie: Der Wert kommt aus einer Eingabeaufforderung (ohne Echo) oder aus `CONTEXTINDEX_SECRET`, wird auf dem Server verschlüsselt und nie ausgegeben. |
| `credential-remove` | Entfernt gespeicherte Zugangsdaten (fragt zuerst nach). |
| `approve --grant/--deny/--address` | Entscheidet über die Berechtigungen zusammen mit der Freigabe; jede offene Berechtigung braucht eine Entscheidung. |

Fehler erscheinen als `error: …` mit einem Exit-Code ungleich null, zum Beispiel `error: Grant or deny every permission the plugin asks for: …`
oder `error: Enter the address of network:@search (Search service) to grant it.` Siehe [Plugins](../administration/plugins).

## Lizenzen und Plätze {#licenses-and-seats}

Die Lizenzaktionen von *Administration → Plugins* ([Lizenzen](../administration/plugins.mdx#licenses)) mit denselben Prüfungen und demselben
Audit-Log (Akteur ist `cli:<Betriebssystembenutzer>`). Die Befehle laufen lokal auf dem Datenverzeichnis oder, mit `--server`, gegen einen
laufenden Server ([CLI-Referenz](./reference.mdx#plugins)). Plätze werden online aktiviert: Die Maschine, die aktiviert, braucht eine
Internetverbindung (im Remote-Modus der Server).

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
# Nur Offline-Aktivierung (ContextIndex:Plugins:Licensing:AllowOfflineActivation und eine für die Offline-Nutzung ausgestellte Lizenz):
contextindex plugins seat-claim <plugin-id> <seat>
contextindex plugins seat-request <plugin-id> --email <e-mail> --out <file.ciseatreq> [--seat n] [--replaces <receipt.ciseatrcpt>]
contextindex plugins seat-import <plugin-id> <seat.ciseat>
```

| Befehl | Was er tut |
|---|---|
| `licenses` | Eine Zeile pro installierter Lizenz: Plugin, Zustand (`valid`, `expiring-soon`, `grace`, `expired`, `seat-not-activated`, `email-mismatch`, `hardware-changed`, …), Lizenz-ID, Lizenznehmer, Ablauf mit den verbleibenden Tagen, Plätze und der Platz dieser Installation. |
| `license` | Eine Lizenz: Zustand und Grund, Laufzeit, Kunden-E-Mail und ob sie zu einem Konto passt (`MISMATCH: …` mit Grund), Plugins, Herkunft, wie Plätze aktiviert werden, Plätze, dieser Platz, die Hardwarebindung (`HARDWARE CHANGED`, wenn der Platz an andere Hardware gebunden ist), Zertifikate und Quittungen. `--json` gibt dasselbe Dokument aus wie die HTTP-API. |
| `license-set` | Installiert, ersetzt oder **verlängert** eine Lizenz; eine Verlängerung gilt ohne Neuinstallation des Plugins. |
| `license-settings` | Zeigt oder ändert die Ablaufwarnung (Tage) und die Regel für den E-Mail-Abgleich; zeigt, ob die Offline-Aktivierung auf diesem Server erlaubt ist (eine Servereinstellung, die sich hier nicht ändern lässt). |
| `seat-activate-online` | Aktiviert einen Platz über den Lizenzdienst, den die Lizenz nennt (einen reservierten Platz mit `--seat`): Die Anforderung enthält nur Hashes der Hardwarekomponenten dieser Maschine; das Platzzertifikat wird geprüft und importiert. Ohne Verbindung: `error: No connection to the license service …` nach den Wiederholungen. |
| `seat-transfer` | Überträgt den Platz dieser Installation, der an andere Hardware gebunden ist (`hardware-changed`), online auf diese Maschine; der Herausgeber begrenzt die Übertragungen pro Zeitraum. |
| `seat-deactivate` | Gibt den Platz dieser Maschine frei (fragt zuerst nach; `--yes` für Skripte), schreibt die signierte Quittung und meldet die Freigabe dem Lizenzdienst, sofern die Lizenz einen nennt (`--no-online`: nicht). |
| `seat-receipt` | Schreibt eine früher erstellte Quittung erneut. |
| `seat-claim`, `seat-request`, `seat-import` | Nur Offline-Aktivierung, nach Absprache mit dem Herausgeber: einen reservierten Platz lokal aktivieren, eine mit dem Installationsschlüssel signierte Aktivierungsanforderung schreiben (`--replaces` hängt die Quittung eines freigegebenen Platzes an), das Platzzertifikat importieren. Andernfalls abgelehnt: `error: Offline activation is switched off on this server: …`. |

Fehler (keine Lizenz, eine E-Mail ohne Konto, ein Zertifikat für eine andere Installation, eine Ablehnung des Lizenzdienstes mit seinem
Code) erscheinen als `error: …` mit einem Exit-Code ungleich null.

## Beispiele {#examples}

```bash
contextindex plugins install ./acme-proto-1.2.0.cipkg
contextindex plugins list
contextindex plugins uninstall acme.proto
```

PowerShell:

```powershell
contextindex plugins install .\acme-proto-1.2.0.cipkg
```

## Verwandte Seiten {#related-pages}

- [Plugins](../administration/plugins.mdx)
- [CLI-Referenz](./index.md).