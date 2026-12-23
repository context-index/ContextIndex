---
title: Anhänge
description: "PDF-, Word-, PowerPoint-, Excel-Dateien und Bilder in deiner Dokumentation: wie ContextIndex sie mit Ankern für Seiten, Folien und Tabellenblätter indiziert, in Suchergebnissen und Chat-Antworten zeigt und wie du sie in der Vorschau öffnest und herunterlädst."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

# Anhänge

Dokumentationsordner enthalten selten nur Markdown: Es gibt PDF-Handbücher, Foliensätze, Tabellen und Screenshots, und Markdown-Seiten
zeigen Bilder und verlinken Dateien. ContextIndex indiziert auch diese **Anhänge**:

- der **Text** von PDF-Dateien (Seite für Seite), Word-Dateien (Absätze, Überschriften und Tabellen), PowerPoint-Dateien (Folientext und Notizen) und
  Excel-Dateien (die Zeilen jedes Tabellenblatts) ist durchsuchbar wie jedes Dokument, und jede Passage kennt ihre **Seite, Folie oder ihr Tabellenblatt**;
- **Bilder** (PNG, JPEG, GIF, WebP, BMP) werden mit Dateiname, Grösse und Abmessungen erfasst und mit den **Alternativtexten** der Seiten, die
  sie zeigen;
- eine Markdown- oder HTML-Seite, die ein Bild zeigt (`![Order flow](img/flow.png)`, `<img>`) oder eine Datei verlinkt (`[slides](deck.pptx)`,
  `[handbook](manual.pdf#page=3)`), wird im Wissensgraphen mit diesem Anhang verknüpft.

Wenn du also im Chat fragst *„Zeig mir das Diagramm des Bestellablaufs“* oder nach einem Satz aus einem PDF-Handbuch suchst, bringt die Antwort den
Anhang mit: Du kannst ihn im Browser öffnen oder herunterladen.

Texterkennung in Bildern und gescannten PDF-Seiten (OCR) gehört nicht dazu: Ein gescanntes PDF wird nur mit seinem
Namen und seiner Seitenstruktur indiziert (sein Lauf führt es mit dem Hinweis auf, dass es keine Textebene hat).

Arabischer, hebräischer, persischer und Urdu-Text in PDF-Dateien wird in Lesereihenfolge indexiert. Ein PDF speichert eine solche Zeile meist so,
wie sie gezeichnet wird, von links nach rechts; ContextIndex stellt die Reihenfolge wieder her und wandelt arabische Präsentationsformen in normale
Buchstaben um, damit eine Suche ihre Wörter findet.

## Wie PDF-Dateien gelesen werden {#pdf-reader}

ContextIndex liest jede PDF-Datei mit dem PDF-Leser von ContextIndex Engine, in einem eigenen, kurzlebigen Prozess mit Grenzen für Speicher
(1 GB), Zeit (das Zeitlimit pro Datei), Seiten (10000) und Text (8 Millionen Zeichen). Eine beschädigte oder bösartige Datei kann den Server
deshalb nicht anhalten: Die Datei wird als <span class="ci-ui" data-key="FileLimitReason_unreadable">Unlesbar</span> mit der Grenze oder dem
Problem aufgeführt (zum Beispiel ein Seitenbaum oder Zeichnungen, die tiefer verschachtelt sind, als der Leser ihnen folgt), und die nächste
Datei wird gelesen. Im Chat angehängte Dateien werden immer so gelesen.

Indexierte Ordner teilen sich diese Prozesse: Ein Prozess liest bis zu 100 Dateien nacheinander und endet danach, spätestens nach 5 Minuten,
deshalb wird ein Ordner mit vielen kleinen PDF-Dateien in unseren Messungen mindestens so schnell indexiert wie mit dem vorherigen Leser im
Serverprozess. Eine im Chat angehängte Datei bekommt immer einen neuen eigenen Prozess, der keine andere Datei liest. Im Vergleich zu diesem
Leser:

- Eine PDF-Datei mit mehr als 10000 Seiten oder 8 Millionen Zeichen Text wird nicht indexiert (der vorherige Leser indexierte ihren ersten
  Teil).
- Seiten ohne Text (gescannte Seiten) sind kein eigener Teil; die Seitenzahl des Anhangs ist die seiner letzten Seite mit Text. Autor, Thema
  und PDF-Version der Datei werden nicht erfasst.
- Eine Datei mit einer beschädigten Seite wird als unlesbar übersprungen (der vorherige Leser liess nur diese Seite aus).

Schaltest du <span class="ci-ui" data-key="AttachmentPdfEngineReader">PDF-Dateien in einem eigenen Prozess lesen</span> aus, liest der
vorherige Leser die indexierten Ordner wieder, ohne diesen Schutz; er bleibt in diesem Release erhalten und wird danach entfernt. Eine
Änderung liest alle indexierten PDF-Dateien einmal neu ein.

## Wie Word-, PowerPoint- und Excel-Dateien gelesen werden {#office-reader}

ContextIndex liest diese Dateien mit den Lesern von ContextIndex Engine. Diese gehen eine Datei Stück für Stück durch und lehnen sie ab, wenn ihr Inhalt mehr
als 256 Ebenen tief verschachtelt ist oder eine Grenze überschreitet: Die Datei wird als
<span class="ci-ui" data-key="FileLimitReason_unreadable">Unlesbar</span> mit der Grenze aufgeführt, und die nächste Datei wird gelesen. Im Chat
angehängte Dateien werden immer so gelesen. Im Vergleich zu den vorherigen Lesern:

- **Word:** Auch der Text von Fussnoten (nach dem Absatz, der auf sie verweist), von Inhaltssteuerelementen und von Tabellen in Tabellen wird
  indexiert. Kommentare und gelöschter Text werden wie bisher nicht indexiert.
- **PowerPoint:** Eine Tabellenzeile ist eine Zeile, ihre Zellwerte sind durch ` | ` getrennt. Die Notizen folgen dem Text der Folie ohne die
  Beschriftung `Notes:`. Folien ohne Text sind kein eigener Teil.
- **Excel:** Ausgeblendete Tabellenblätter werden wie bisher indexiert. Diagrammblätter sind kein eigener Teil und werden nicht mitgezählt.
- Eine Datei mit mehr als 8 Millionen Zeichen Text oder 2 Millionen Zellen wird nicht indexiert (die vorherigen Leser indexierten ihren ersten
  Teil). Autor und Thema der Datei werden nicht erfasst.

Schaltest du <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Office-Dateien mit ContextIndex Engine lesen</span> aus, lesen die vorherigen
Leser die indexierten Ordner wieder; sie bleiben in diesem Release erhalten und werden danach entfernt. Eine Änderung liest alle indexierten
Word-, PowerPoint- und Excel-Dateien einmal neu ein.

## Was indiziert wird {#what-is-indexed}

| Typ | Dateien | Indiziert | Anker einer Passage | Standardmässige maximale Grösse |
|---|---|---|---|---|
| PDF | `.pdf` | Der Text jeder Seite in Lesereihenfolge | `Page 3` | 100 MB |
| Word | `.docx` | Absätze, Überschriften (als Abschnitte), Tabellen und Fussnoten | der Überschriftenpfad (`Installation > Requirements`) | 50 MB |
| PowerPoint | `.pptx` | Titel, Text und Notizen jeder Folie | `Slide 4 › Title` | 200 MB |
| Excel | `.xlsx` | Die Zeilen jedes Tabellenblatts (Zellwerte getrennt durch ` \| `) | `Sheet Revenue` | 50 MB |
| Bilder | `.png` `.jpg` `.jpeg` `.gif` `.webp` `.bmp` | Name, Format, Grösse, Abmessungen; die Alternativtexte der Seiten, die sie zeigen | – | 25 MB |

Anhänge werden in **Dokumentations-** und **gemischten** Ordnern indiziert. Codeordner indizieren sie nicht, es sei denn, ein Administrator schaltet
*Auch in Codeordnern* ein (Codeordner enthalten die Icons und Assets von Anwendungen). Ein Ordner mit eigener Erweiterungsliste indiziert genau diese
Erweiterungen, Anhänge eingeschlossen.

Der extrahierte Text ist das Dokument des Anhangs: Öffne es aus einem Suchergebnis, um es Seite für Seite zu lesen. Jede Seite, Folie oder jedes
Tabellenblatt beginnt mit einer Zeile wie `Page 3`, `Slide 4 › Title` oder `Sheet Revenue`, sodass immer erkennbar ist, wo eine Passage steht, für dich wie für KI-Agenten.

## In Suchergebnissen und Chat-Antworten {#in-search-and-chat}

- Ein **Suchergebnis**, das eine Passage eines Anhangs ist, zeigt den Anhang: sein Icon (oder das Bild selbst), seinen Namen, die Seite, Folie oder
  das Tabellenblatt, seine Grösse und die Aktionen <span class="ci-ui" data-key="AttachmentOpen">Öffnen</span> (Bilder und PDF-Dateien auf der Seite der Passage) und
  <span class="ci-ui" data-key="AttachmentDownload">Herunterladen</span>.
- Ein Ergebnis einer Markdown- oder HTML-Seite listet <span class="ci-ui" data-key="AttachmentReferences" data-quote="partial">Bilder und Dateien in dieser Passage</span> auf:
  die Bilder, die die Passage zeigt, und die Dateien, die sie verlinkt, jeweils mit Vorschau und Download. Eine Datei, die nicht indiziert ist (fehlend, ihr Typ
  ausgeschaltet, ausserhalb der indizierten Ordner), wird mit ihrem Pfad aufgeführt.
- Im **KI-Chat** tragen die Quellen einer Antwort dieselben Karten, und unter der Antwort sammelt
  <span class="ci-ui" data-key="ChatAnswerAttachments">Anhänge der Quellen</span> die Anhänge der zitierten Quellen: die PDF-Seiten und Folien, auf
  denen die Antwort beruht, und die Bilder, die die zitierten Seiten zeigen.

Downloads und Vorschauen verwenden deine eigene Sitzung und werden wie jede Quelle pro Projekt geprüft: Du siehst nur Anhänge von Projekten, die du lesen darfst.

## Die Dokumentseite eines Anhangs {#document-page}

Beim Öffnen eines Anhangs erscheint über seinem Text der Abschnitt <span class="ci-ui" data-key="AttachmentSection">Anhang</span>: bei Bildern das Bild
selbst, die Karte der Datei mit Öffnen und Herunterladen sowie <span class="ci-ui" data-key="AttachmentIssueLink">Download-Link erstellen</span>.
Die Seitenleiste listet die Seiten auf, die ihn zeigen oder verlinken (<span class="ci-ui" data-key="AttachmentReferencedBy">Gezeigt oder verlinkt in</span>), mit
dem Alternativtext oder Linktext, den sie verwenden.

<Screenshot
  name="search/attachment"
  pending
  alt="Die Dokumentseite eines Bildes aus der FastAPI-Dokumentation: das Bild, die Karte der Datei mit Öffnen und Herunterladen und die Seiten, die es zeigen"
  marks={[
    {n: 1, region: 'preview'},
    {n: 2, region: 'card'},
    {n: 3, region: 'referenced-by'},
  ]}
/>

1. Das Bild selbst (nur bei Bildern); wähle es aus, um es in einem neuen Tab zu öffnen.
2. Die Karte der Datei: Name, Typ und Grösse, <span class="ci-ui" data-key="AttachmentOpen">Öffnen</span> und
   <span class="ci-ui" data-key="AttachmentDownload">Herunterladen</span>.
3. <span class="ci-ui" data-key="AttachmentReferencedBy">Gezeigt oder verlinkt in</span>: jede Seite, die das Bild zeigt oder die Datei verlinkt, mit
   der Zeile und dem Alternativtext oder Linktext.

## Download-Links {#download-links}

Ein Download-Link öffnet die Datei ohne Anmeldung, zum Beispiel um sie an den Browser einer Kollegin oder an einen KI-Agenten weiterzugeben:

- er ist einige Minuten gültig (Einstellungen: standardmässig 10, 1 bis 60);
- er ist an den Benutzer gebunden, der ihn ausgestellt hat — er funktioniert nicht mehr, sobald dieser Benutzer das Projekt nicht mehr lesen darf — und an die
  indizierte Version der Datei: Wurde die Datei inzwischen mit anderem Inhalt neu indiziert, fordere einen neuen Link an;
- jeder ausgestellte Link wird protokolliert (`attachment.download-link-issued`), ebenso jeder Download (`attachment.downloaded`); Inline-Vorschauen von
  Bildern und PDF-Dateien werden nicht protokolliert, wie das Öffnen eines Dokuments.

Auf der Dokumentseite zeigt <span class="ci-ui" data-key="AttachmentIssueLink">Download-Link erstellen</span> den neuen Link mit seiner Ablaufzeit, und <span class="ci-ui" data-key="AttachmentCopyLink">Link kopieren</span> kopiert die vollständige Adresse.

<Screenshot
  name="search/attachment-link"
  pending
  alt="Ein neuer Download-Link mit Ablaufzeit und der Schaltfläche zum Kopieren"
/>

Dieselben Aktionen gibt es auch ausserhalb der Benutzeroberfläche:

| | HTTP-API | CLI | MCP |
|---|---|---|---|
| Details (Format, Seiten, verweisende Seiten) | `GET /api/v1/documents/{id}/attachment` | `contextindex documents attachment <id>` | `get_document` (`attachment`) |
| Die Originaldatei | `GET /api/v1/documents/{id}/file` (`?inline=true` für die Vorschau) | `contextindex documents download <id> [--output file]` | – |
| Ein Download-Link | `POST /api/v1/documents/{id}/download-link` | `contextindex documents download-link <id>` | `get_document` (`downloadLink`) |
| Download mit einem Link | `GET /api/v1/attachments/download?token=…` (keine Anmeldedaten) | – | – |

MCP gibt nie die rohen Bytes einer Datei zurück: `get_document` eines Anhangs liefert seinen extrahierten Text, was er ist (`attachment`: Format,
Medientyp, Grösse, Seiten oder Folien, Bildabmessungen) und einen kurzlebigen `downloadLink`. Der Link ist absolut, wenn der Server seine Adresse kennt
(`ContextIndex:PublicBaseUrl` oder die Anfrage der Remote-MCP-Sitzung); beim lokalen stdio-MCP-Server ist er relativ zum Webserver.

## Einstellungen {#settings}

Administration → Einstellungen → <span class="ci-ui" data-key="Attachments">Anhänge</span>:

| Einstellung | Standard | Bereich |
|---|---|---|
| <span class="ci-ui" data-key="AttachmentsEnabled">Anhänge indizieren</span> | ein | aus entfernt die indizierten Anhänge im nächsten Lauf |
| PDF-, Word-, PowerPoint-, Excel-Dateien, Bilder: ein/aus und <span class="ci-ui" data-key="AttachmentMaxSize">Maximale Grösse</span> | ein; 100, 50, 200, 50, 25 MB | 1 MB bis 4 GB |
| <span class="ci-ui" data-key="AttachmentsInCodeFolders">Auch in Codeordnern</span> | aus | |
| <span class="ci-ui" data-key="AttachmentPdfEngineReader">PDF-Dateien in einem eigenen Prozess lesen</span> | ein | |
| <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Office-Dateien mit ContextIndex Engine lesen</span> | ein | |
| <span class="ci-ui" data-key="AttachmentTimeout">Zeitlimit pro Datei</span> | 120 s | 10 bis 1800 s |
| <span class="ci-ui" data-key="AttachmentLinkMinutes">Download-Links gültig für</span> | 10 min | 1 bis 60 min |

Die maximale Dateigrösse von Server, Projekt und Ordner ([Grosse Dateien](large-files.md)) gilt ebenfalls: Ein Anhang wird indiziert, wenn er
unter beiden Limits liegt. Jede Änderung der Einstellungen wird protokolliert (`settings.updated`). Über die Befehlszeile:
`contextindex settings set --set attachmentPdfMaxMb=200 --set attachmentExcelEnabled=false`.

## Dateien, die nicht indiziert werden {#skipped-files}

Ein Anhang wird nie stillschweigend übersprungen. Jeder wird auf der Seite des Laufs und im Qualitäts-Tab des Projekts mit seinem Grund aufgeführt:

| Grund | Bedeutung |
|---|---|
| <span class="ci-ui" data-key="FileLimitReason_encrypted">Passwortgeschützt</span> | Eine PDF- oder Office-Datei, die ein Passwort braucht (ihr Inhalt ist verschlüsselt). |
| <span class="ci-ui" data-key="FileLimitReason_unreadable">Unlesbar</span> | Eine beschädigte oder abgeschnittene Datei, eine Datei, die nicht ist, was ihre Erweiterung sagt, ein verdächtiger Container (eine Office-Datei, die sich auf mehr als 1 GB entpacken würde oder ein extremes Kompressionsverhältnis hat: eine *Zip-Bombe*) oder eine Extraktion, die länger als das Zeitlimit gedauert hat. |
| <span class="ci-ui" data-key="FileLimitReason_attachment-size">Anhang zu gross</span> | Grösser als die maximale Grösse seines Typs. |

Sehr lange Anhänge werden teilweise indiziert: höchstens 5000 Seiten, Folien oder Tabellenblätter pro Datei; der Lauf führt solche Dateien mit
dem angewendeten Limit auf. Eine Datei mit mehr als 8 Millionen Zeichen Text oder 2 Millionen Tabellenzellen wird nicht indiziert (die
vorherigen Leser indizieren ihren ersten Teil). Dateien werden als Stream gelesen (eine Kopie in einer
temporären Datei, wenn die Quelle keinen wahlfreien Zugriff erlaubt, zum Beispiel bei einem grossen Git-Blob), sodass der Speicherbedarf unabhängig von
ihrer Grösse begrenzt bleibt.
