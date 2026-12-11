---
title: "contextindex projects"
description: "Projekte über die Befehlszeile erstellen, anzeigen, ändern und entfernen: die Ordnerspezifikation und ihre Erkennung der Ordnerart, Ordner, Verknüpfungen, Zeitpläne, Validierungsmeldungen und Beispiele."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex projects` verwaltet Projekte ohne die Web-App: für skriptgesteuerte Einrichtungen, Container und Server ohne Browser. Es
bietet jede Einstellung der Projektseiten: Name, Beschreibung, Zeitplan, Aktivierungsstatus, Ordner mit ihren Dateiregeln, Verknüpfungen, das Embedding-Modell
und die Projektdatenbank. Lokal arbeitet es auf dem Datenverzeichnis (eine laufende Web-App wird sofort über die Änderung informiert); mit
`--server` verwendet es die HTTP-API ([Remote-Modus](./remote-mode.md)).

```text
contextindex projects list | show <id> | stats <id>
contextindex projects add <id> [--name <name>] [--description <text>] [--schedule Manual|Interval|Watch|Inherit] [--interval-minutes <n>]
                         [--folder <spec> ...] [--storage sqlite|postgresql|shared] [--embedding-model <id>] [--index]
contextindex projects update <id> [--name …] [--description …] [--schedule …] [--interval-minutes …] [--enabled true|false]
                         [--embedding-profile <id>|default] [--embedding-model <id>]
contextindex projects enable <id> | disable <id> | remove <id>
contextindex projects folders list|add|update|remove …    contextindex projects links list|add|remove …
contextindex projects git <id> | structure <id>            contextindex projects embedding … | storage …   (remote)
```

`contextindex projects` ohne Unterbefehl entspricht `projects list`. Jeder Unterbefehl mit seinen Optionen:
[Befehlsreferenz](./reference.mdx#projects).

## projects list {#projects-list}

Gibt jedes Projekt mit seinen Ordnern aus:

```text
shop  Shop system  (enabled, Inherit)
    - docs: /srv/sources/shop-system [Mixed, git Auto]
    - mirror:  [Mixed, git RemoteMirror main, remote https://git.example.org/platform.git]
```

Zeile 1: ID, Name, `enabled` oder `disabled` und der Zeitplan (`Inherit`, `Manual`, `Interval` oder `Watch`). Für jeden Ordner: Name, Pfad,
Art (`Documentation`, `Code`, `Mixed`), Git-Modus (`Auto`, `WorkingTree`, `Ref`, `RemoteMirror`, `None`), die Ref, falls eine festgelegt ist,
und bei einem Remote-Spiegel dessen Remote-URL. Keine Projekte: keine Ausgabe, Exitcode `0`.

## projects add {#projects-add}

Erstellt ein Projekt im Standardprojektspeicher der Installation (*Administration → Datenbank*).

| Argument / Option | Standardwert | Wirkung |
|---|---|---|
| `<id>` | erforderlich | Die Projekt-ID: 1–63 Kleinbuchstaben, Ziffern, `-` oder `_`, beginnend mit einem Buchstaben oder einer Ziffer. Grossbuchstaben werden in Kleinbuchstaben umgewandelt (`Shop` wird zu `shop`). Die ID kann später nicht geändert werden. |
| `--name <name>` | die ID | Der Anzeigename, 1–120 Zeichen. |
| `--schedule <mode>` | `Inherit` | `Inherit` (der Standardzeitplan aus den Einstellungen), `Manual`, `Interval` oder `Watch`. Gross- und Kleinschreibung wird nicht berücksichtigt; ein unbekannter Wert wird ohne Meldung zu `Inherit`. Bei `Interval` gilt das Standardintervall aus den Einstellungen; ändere es in der Web-App. |
| `--folder <spec>` | keiner | Ein Quellordner; wiederhole die Option für weitere Ordner (höchstens 64). Ein Projekt kann ohne Ordner erstellt und in der Web-App vervollständigt werden. |

### Die Ordnerspezifikation {#the-folder-specification}

```text
name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
```

| Bestandteil | Standardwert | Bedeutung |
|---|---|---|
| `name=path` | erforderlich, an erster Stelle | Der Ordnername (1–63 Kleinbuchstaben, Ziffern, `-` oder `_`, innerhalb des Projekts eindeutig; Grossbuchstaben werden in Kleinbuchstaben umgewandelt) und sein **absoluter** Pfad aus Sicht dieses Rechners (oder des Containers). Lass bei einem Remote-Spiegel den Pfad leer: `mirror=`. |
| `kind=` | aus den Dateien, siehe unten | `documentation`, `code` oder `mixed`. |
| `ref=` | – | Ein Branch, Tag oder Commit: Diese Ref wird aus Git-Objekten indiziert (Git-Modus `Ref`), niemals aus dem Arbeitsbaum. |
| `remote=` | – | Eine Remote-Repository-URL (`https://`, `ssh://` oder `git@host:path`, ohne Zugangsdaten): ContextIndex verwaltet einen privaten Spiegel im Datenverzeichnis und indiziert die Ref (Git-Modus `RemoteMirror`). Erfordert ein `ref=` (davor oder danach). |
| `scope=` | `local` | `local` oder `approved`. Freigegebene Quellen erhalten Agenten mit `approvedOnly=true`. |
| `git=` | abgeleitet, siehe unten | Der explizite Git-Modus: `Auto`, `WorkingTree`, `Ref`, `RemoteMirror` oder `None` (reines Dateisystem, auch innerhalb eines Repositorys). |

Die Bestandteile werden durch `;` getrennt, Leerzeichen davor und danach werden entfernt, und bei den Werten wird Gross- und Kleinschreibung nicht berücksichtigt
(ausser bei Namen, Pfaden, Refs und URLs). `name=path` steht an erster Stelle; **die anderen Bestandteile können in beliebiger Reihenfolge folgen**, jeweils höchstens einmal. Der Git-Modus ergibt sich aus den Bestandteilen,
nicht aus ihrer Reihenfolge:

1. `git=`, wenn angegeben;
2. andernfalls `RemoteMirror`, wenn ein `remote=` vorhanden ist;
3. andernfalls `Ref`, wenn ein `ref=` vorhanden ist;
4. andernfalls `Auto`.

Somit bezeichnen `ref=main;remote=<url>` und `remote=<url>;ref=main` denselben Remote-Spiegel. (Frühere Versionen wendeten die Bestandteile von links nach
rechts an, und der letzte der beiden Bestandteile `ref=` und `remote=` bestimmte den Modus.) Einschluss- und Ausschlussmuster, die maximale Dateigrösse und die Behandlung von `.gitignore`
behalten ihre Standardwerte; ändere sie in der Web-App.

Bei Erfolg: <span class="ci-msg">Project '&lt;id&gt;' created with &lt;n&gt; folder(s).</span> Das Projekt ist noch nicht indiziert: Führe
[`contextindex index <id>`](./index-command.md) aus oder lass es gemäss seinem Zeitplan in der Web-App indizieren.

### Die Ordnerart {#the-folder-kind}

Die Art entscheidet, welche Dateien indiziert werden: Ein Dokumentationsordner indiziert die Dokumentationserweiterungen (und `.sql`), ein Codeordner die
Codeerweiterungen (und README-Dateien), ein gemischter Ordner beide. Ohne `kind=` untersucht die CLI den Ordner (bis zu 5.000 Dateien, wobei sie
versteckte Ordner, `node_modules`, `bin`, `obj`, `build` und ähnliche überspringt) und wählt:

| Gefunden | Art |
|---|---|
| Überwiegend Codedateien (Dokumentationsdateien unter 20 %) | `code` |
| Überwiegend Dokumentationsdateien (Codedateien unter 20 %) | `documentation` |
| Ein echter Anteil von beidem oder keines von beidem | `mixed` |
| Ein Remote-Spiegel (`remote=`) | `mixed` |

Die CLI meldet ihre Wahl auf der Standardfehlerausgabe, zum Beispiel <span class="ci-msg">note: Folder 'src': kind=code (412 code files, 9
documentation files; add ;kind=... to choose).</span> Ein Ordner, der auf diesem Rechner nicht gelesen werden kann (zum Beispiel ein Serverpfad im Remote-Modus),
benötigt `kind=`: <span class="ci-msg">error: Folder 'docs': '/srv/docs' cannot be read here to choose its kind; add ;kind=code,
;kind=documentation or ;kind=mixed.</span>

### Validierungsmeldungen {#validation-messages}

Validierungsfehler beginnen mit <span class="ci-msg">error: Validation failed:</span>, gefolgt von `field: message`-Paaren, getrennt durch
`;`. Exitcode `2`.

| Meldung | Ursache |
|---|---|
| <span class="ci-msg">Id: Use 1-63 lowercase letters, digits, '-' or '_' (starting with a letter or digit).</span> | Die ID enthält Leerzeichen oder andere Zeichen, beginnt mit `-` oder `_` oder ist zu lang. |
| <span class="ci-msg">Id: A project with id '&lt;id&gt;' already exists.</span> | Die ID ist bereits vergeben. |
| <span class="ci-msg">Name: A name of 1-120 characters is required.</span> | `--name` ist leer oder zu lang. |
| <span class="ci-msg">Folders: A project can have at most 64 source folders.</span> | Zu viele `--folder`-Optionen. |
| <span class="ci-msg">Folders: Folder name '&lt;name&gt;' is used twice.</span> | Zwei Ordner mit demselben Namen. |
| <span class="ci-msg">Folders: The folder '&lt;path&gt;' is configured more than once with the same mode.</span> | Derselbe Pfad ist zweimal mit demselben Git-Modus und derselben Ref angegeben. |
| <span class="ci-msg">Folders[&lt;name&gt;].Name: Use 1-63 lowercase letters, digits, '-' or '_'.</span> | Ungültiger Ordnername. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The path must be absolute (as seen by the server).</span> | Ein relativer Pfad wie `./docs`. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The folder does not exist or is not accessible to the server.</span> | Falscher Pfad oder fehlende Berechtigung für den Benutzer, der die CLI ausführt. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required when indexing a Git ref.</span> | `git=Ref` ohne `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required for remote mirrors.</span> | `remote=` ohne `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: The Git ref contains unsupported characters.</span> | Eine Ref, die mit `-` beginnt, `..` enthält oder eine andere unsichere Form aufweist. |
| <span class="ci-msg">Folders[&lt;name&gt;].RemoteUrl: A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required.</span> | Eine nicht unterstützte URL oder eine URL mit einem Passwort darin. |

Weitere Fehler:

| Meldung | Ursache |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects add &lt;id&gt; [--name &lt;text&gt;] …</span> | Keine ID. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;' must start with name=path (name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode]).</span> | Der erste Bestandteil eines `--folder`-Werts enthält kein `=` oder keinen Namen. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;part&gt;' must look like key=value (…).</span> | Ein späterer Bestandteil ohne `=` oder ohne Wert (frühere Versionen stürzten hier ab). |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;key&gt;=' is given twice.</span> | Ein Bestandteil kommt zweimal vor. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': unknown part '&lt;key&gt;='. Use kind=, ref=, remote=, scope= or git= (…).</span> | Ein falsch geschriebener Bestandteil. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;value&gt;' is not a valid kind= value. Use one of: documentation, code, mixed.</span> | Ein unbekannter `kind=`-Wert; dasselbe gilt für `scope=` (`local, approved`) und `git=` (`Auto, WorkingTree, Ref, RemoteMirror, None`). |
| Eine Meldung zur Quellrichtlinie, zum Beispiel <span class="ci-msg">Network (UNC) paths are only accepted under an explicitly allowed UNC root. …</span> | Der Pfad liegt ausserhalb der erlaubten Quell-Stammordner (`ContextIndex__AllowedSourceRoots__*`), ist ein Gerätepfad, eine ungültige Verknüpfung oder das Datenverzeichnis selbst, oder der Remote-Host ist nicht erlaubt (`ContextIndex__Git__AllowedRemoteHosts__*`). Die Meldung nennt den Konfigurationseintrag, der den Zugriff erlauben würde. Siehe [Sicherheitshärtung](../administration/security-hardening.md). |

## projects remove {#projects-remove}

```text
contextindex projects remove <id>
```

Löscht das Projekt und seine Indexdaten und entfernt es aus Berechtigungen, Geltungsbereichen von API-Schlüsseln, Projektverknüpfungen, Läufen und Diagnosedaten. Seine
Projektdatenbank wird **ausser Betrieb genommen**, nicht gelöscht: Die Datei oder PostgreSQL-Datenbank bleibt erhalten, bis ein Administrator sie unter
*Administration → Datenbankverbindungen* entfernt. **Quelldateien und Repositorys werden niemals angetastet.** Ausgabe:
<span class="ci-msg">Removed (index data deleted; source files untouched).</span> Wie die Weboberfläche fragt der Befehl zuerst nach
(<span class="ci-msg">Delete project '&lt;id&gt;' and its index data (the source files stay)? [y/N]</span>); Skripte ohne Terminal
geben `--yes` an. Die Löschung wird im Audit-Protokoll erfasst.

| Meldung | Ursache |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects remove &lt;id&gt;</span> | Keine ID. |
| <span class="ci-msg">error: Delete project '&lt;id&gt;' and its index data (the source files stay)? Repeat with --yes to confirm (no terminal to ask on).</span> | Kein Terminal und kein `--yes`. |
| <span class="ci-msg">error: Project '&lt;id&gt;' was not found.</span> | Falsche ID. |

## Beispiele {#examples}

bash:

```bash
contextindex projects add shop --name "Shop system" \
  --folder "docs=/srv/sources/shop/docs;kind=documentation" \
  --folder "api=/srv/sources/shop/src;kind=code;ref=main;scope=approved"
contextindex projects add platform --schedule Interval \
  --folder "mirror=;kind=mixed;ref=main;remote=https://git.example.org/platform.git"
contextindex projects list
contextindex projects update shop --description "Shop system: docs and API" --schedule Watch
contextindex projects folders update shop api --exclude "**/generated/**"
contextindex projects remove shop --yes
```

PowerShell (Backtick für Zeilenumbrüche):

```powershell
contextindex projects add shop --name "Shop system" `
  --folder "docs=C:\Sources\shop\docs;kind=documentation" `
  --folder "api=C:\Sources\shop\src;kind=code;ref=main;scope=approved"
```

Docker (Pfade wie im Container eingebunden):

```bash
docker compose exec contextindex contextindex projects add shop --folder "docs=/sources/shop;kind=mixed"
```

## Verwandte Seiten {#related-pages}

- [Projekte](../user-guide/projects.mdx) im Benutzerhandbuch: alle Projekteinstellungen.
- [contextindex index](./index-command.md).
- [CLI-Referenz](./index.md): Konfiguration und Exitcodes.
