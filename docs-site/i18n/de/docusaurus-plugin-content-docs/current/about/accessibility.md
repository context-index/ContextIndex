---
title: Erklärung zur Barrierefreiheit
description: Wie barrierefrei die Weboberfläche von ContextIndex ist. Der Standard (WCAG 2.2 Stufe AA, die die von eCH-0059 verlangte WCAG 2.1 Stufe AA einschliesst), die erreichte Konformität, die bekannten Lücken und ihre geplanten Korrekturen, wie die Prüfung gemacht wurde und wie du eine Barriere meldest.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex soll für alle funktionieren, die es verwalten oder nutzen, auch nur mit der Tastatur, mit einem Screenreader, einer
Bildschirmlupe oder in einer Sprache, die von rechts nach links geschrieben wird. Diese Erklärung sagt, wie weit die Weboberfläche heute
dahin kommt, ohne etwas schönzureden.

## Standard und Geltungsbereich {#scope}

Das Ziel ist **WCAG 2.2 Stufe AA**. Diese Stufe umfasst jedes Kriterium von WCAG 2.1 Stufe AA, der Stufe, auf die der Schweizer
Standard für Barrierefreiheit **eCH-0059** (Version 3) und die europäische Norm EN 301 549 verweisen, und fügt sechs Kriterien der
Stufen A und AA hinzu.

Die Erklärung gilt für die Weboberfläche von ContextIndex in dem Stand, den diese Version der Dokumentation beschreibt: die Seiten
der Anwendung (Arbeitsbereich, Überwachung, KI, Entwickler und Administration) mit ihren Reitern, Dialogen und Seitenleisten, die
Anmeldeseiten und die Ersteinrichtung, im hellen Design von ContextIndex und im dunklen Design des Plugins
[Dark Mode](../plugins/dark-mode.mdx). Geprüft wurde die Oberfläche auf Englisch und auf Arabisch (von rechts nach links); die
anderen sieben Sprachen verwenden dieselben Seiten und dasselbe Layout und wurden nicht einzeln geprüft. Nicht abgedeckt sind:

- Seiten und Einstellungen, die [Plugins](../administration/plugins) der Oberfläche hinzufügen (geprüft wurde nur der Rahmen darum,
  mit einem Beispiel-Plugin);
- die interaktive API-Referenz unter `/api/docs`, eine Komponente eines Drittanbieters;
- diese Dokumentationswebsite, die Befehlszeile und die Schnittstellen MCP und HTTP.

## Stand der Konformität {#conformance-status}

**ContextIndex ist teilweise konform mit WCAG 2.2 Stufe AA.** *Teilweise konform* heisst, dass einige Teile der Oberfläche die
Kriterien noch nicht vollständig erfüllen. Die bekannten stehen unter [Bekannte Lücken](#known-gaps). Nicht jedes Kriterium wurde
geprüft (siehe [So wurde geprüft](#how-it-was-tested)), deshalb ist das keine Zusage, dass alles andere konform ist.

Was die Prüfung untersucht und für funktionierend befunden hat:

- **Tastatur:** Die wichtigsten Abläufe funktionieren allein mit der Tastatur: der Weg durch die Seitenleiste, das Menü schmaler
  Fenster, das Speichern und Verwerfen von Einstellungen, Dialoge und Seitenleisten, die globale Suche, das Benutzermenü und der
  Plugin-Store. Das erste <kbd>Tab</kbd> vom Anfang einer Seite erreicht <span class="ci-ui" data-key="SkipToContent">Zum Inhalt springen</span>. Nach einem Seitenwechsel geht der Fokus auf die
  Überschrift der neuen Seite oder bleibt auf dem benutzten Menüeintrag. <kbd>Esc</kbd> schliesst Dialoge, Seitenleisten, Menüs und
  die globale Suche, und der Fokus kehrt zu dem Bedienelement zurück, das sie geöffnet hat. Solange das Menü eines schmalen Fensters
  offen ist, ist die Seite dahinter nicht erreichbar. Nach dem Speichern oder Verwerfen von Einstellungen kehrt der Fokus dorthin
  zurück, wo du warst. Die Tasten findest du unter [Tastatur](../user-guide/interface#keyboard).
- **Struktur:** Jede Seite hat eine Hauptüberschrift, Landmarks für die Navigation, die obere Leiste und den Hauptinhalt sowie die
  Sprache und Schreibrichtung der gewählten Oberflächensprache (`lang` und auf Arabisch `dir="rtl"`).
- **Namen und Zustände:** Schaltflächen, die nur ein Symbol zeigen, haben einen zugänglichen Namen, Formularfelder haben
  Beschriftungen, und Hinweise und Fehlermeldungen sind mit ihren Feldern verknüpft. Toasts, Fortschritt und Suchergebnisse werden über
  Live-Regionen angesagt.
- **Farbe:** Der Text erreicht in beiden Designs den geforderten Kontrast, und die Ränder der Formularfelder und die Fokusanzeigen
  erreichen in beiden Designs auf jeder Fläche mindestens 3:1. Ein Zustand wird nie nur durch Farbe gezeigt, und Links im Fliesstext
  sind unterstrichen.
- **Zoom und kleine Bildschirme:** Die Seiten brechen bei 640 und 320 CSS-Pixeln (ein 1280 Pixel breites Fenster mit 200 % und
  400 % Zoom) um, ohne seitlich zu scrollen; breite Tabellen und Code scrollen in ihrem eigenen Feld.
- **Bewegung:** Animationen folgen der Einstellung *Bewegung reduzieren* des Betriebssystems; damit bewegt sich nichts dauerhaft
  ([Animationen und reduzierte Bewegung](../user-guide/interface#reduced-motion)).
- **Von rechts nach links:** Auf Arabisch ist das Layout gespiegelt (die Seitenleiste rechts, gespiegelte Pfeile), während Code, Pfade
  und Zahlen von links nach rechts bleiben.
- **Die Kriterien, die WCAG 2.2 hinzugefügt hat:**
  - *2.4.11 Fokus nicht verdeckt:* Die fixierte obere Leiste und die fixierte Speicherleiste verdecken nie das Bedienelement, das den
    Fokus hat; die Seite lässt für beide Platz, wenn sie dorthin scrollt.
  - *2.5.7 Ziehbewegungen:* Nichts muss gezogen werden. Auch die Zeichenfläche des Graphen lässt sich ohne Ziehen bewegen: Klicke auf
    einen Knoten und benutze die Zoom-Schaltflächen, die den gewählten Knoten in die Mitte holen; <span class="ci-ui" data-key="FitToView">An Ansicht anpassen</span> zeigt den ganzen Graphen.
  - *2.5.8 Zielgrösse:* Schaltflächen und Felder sind mindestens 32 Pixel hoch; kleinere Links und das (i) einer Erklärung sind
    mindestens 24 Pixel gross oder halten diesen Abstand zu ihren Nachbarn.
  - *3.2.6 Konsistente Hilfe:* Die Hilfe und die Dokumentation sind immer am selben Ort, in der oberen Leiste und im Benutzermenü.
  - *3.3.7 Redundante Eingabe:* Die Ersteinrichtung und die Schritte für ein neues Projekt behalten, was du eingegeben hast, wenn du
    zurückgehst; nur das neue Passwort wird zweimal abgefragt, um es zu bestätigen.
  - *3.3.8 Barrierefreie Authentifizierung:* Die Anmeldung verlangt kein Rätsel und keinen Gedächtnistest. Passwortmanager können den
    Benutzernamen, das Passwort und den Einmalcode ausfüllen, Einfügen ist erlaubt, und Passkeys und Anmeldelinks per E-Mail brauchen
    gar kein Passwort.

## Bekannte Lücken {#known-gaps}

| Barriere | WCAG-Kriterium | Geplante Korrektur |
|---|---|---|
| Noch kein Mensch ist die Oberfläche mit Screenreadern (NVDA, JAWS, VoiceOver, TalkBack) oder anderen Hilfstechnologien durchgegangen, und Menschen mit Behinderungen haben sie nicht getestet. Automatische Prüfungen und eine Durchsicht des Quellcodes finden nicht jede Barriere. | Alle | Ein Test mit Screenreadern und mit Nutzerinnen und Nutzern vor der ersten öffentlichen Version. |
| Nicht systematisch geprüft: Textabstände, Inhalte, die beim Überfahren oder bei Fokus erscheinen, Zeitbegrenzungen, die Formulierung von Textalternativen, Überschriften und Korrekturvorschlägen, das Vergrössern nur des Texts sowie die Tastaturbedienung ausserhalb der wichtigsten Abläufe (zum Beispiel im interaktiven Graphen). | Unter anderem 1.4.12, 1.4.13, 2.2.1, 2.1.1 | Teil des Tests mit Screenreadern und mit Nutzerinnen und Nutzern. |

Der Teil „Index“ der ContextIndex-Wortmarke in der Seitenleiste ist in der Markenfarbe gesetzt, im hellen Design unter 4,5:1. Das ist
keine Lücke: WCAG nimmt Text aus, der Teil eines Logos ist, und der Link um die Wortmarke hat einen eigenen zugänglichen Namen.

## So wurde geprüft {#how-it-was-tested}

Die Prüfung fand erstmals am 28. November 2026 statt, wurde am 3. Dezember 2026 erweitert und wiederholt und am **11. Dezember 2026**
an der Entwicklungsversion von ContextIndex auf die Kriterien von WCAG 2.2 ausgeweitet. Die Prüfung besteht ganz aus automatischen Tests in einem echten Browser und einer Durchsicht des
Quellcodes; einen manuellen Test durch einen Menschen enthält sie nicht.

- **Regeln:** [axe-core](https://github.com/dequelabs/axe-core) 4.13 mit den Regeln der Stufen A und AA von WCAG 2.0, 2.1 und 2.2, in
  Chromium über Playwright ausgeführt, auf 78 Seitenadressen (69 nach der Anmeldung als Administrator, 9 ohne Anmeldung) und jedem
  weiteren Reiter der Seiten mit Reitern, der Ersteinrichtung, dem zweiten Anmeldeschritt mit Authenticator-App, der Zustimmungsseite
  für Anwendungen, einer Chat-Unterhaltung mit Antwort, dem Plugin-Store mit Plugins und seiner Detailansicht, zwei Dialogen, der
  Seitenleiste der Benachrichtigungen, der globalen Suche und dem Benutzermenü. Jeweils auf Englisch und Arabisch (einige
  Zwischenschritte nur auf Englisch), im hellen und im dunklen Design. Das dunkle Design wurde mit einem Ersatz geprüft, der die
  Farbwerte des Plugins Dark Mode hat.
- **Prüfungen im Browser** für das, was axe nicht entscheiden kann: Sprache und Richtung der Seiten, der Link zum Überspringen und die
  Landmarks, ein sichtbarer Fokus auf den ersten 40 Bedienelementen, die die Tastatur auf drei Seiten erreicht, dort keine
  Tastaturfalle, <kbd>Esc</kbd> und die Rückkehr des Fokus bei Dialogen und Popups, die oben genannten Tastaturabläufe, kein
  seitliches Scrollen bei 640 und 320 CSS-Pixeln auf jeder Seite und jedem Reiter und keine dauerhafte Bewegung bei reduzierter
  Bewegung.
- **Durchsicht des Quellcodes** der gemeinsamen Komponenten (Dialoge, Menüs, Formularfelder, Toasts, Fortschrittsbalken, Diagramme,
  Tabellen) und des Stylesheets für die Schreibrichtung von rechts nach links sowie Berechnung des Kontrasts der Farb-Tokens. Die
  Kriterien von WCAG 2.2, die axe nicht entscheiden kann (Fokus nicht verdeckt, Ziehen, konsistente Hilfe, redundante Eingabe,
  barrierefreie Authentifizierung), wurden im Quellcode geprüft: die fixierten Leisten, jede Ziehinteraktion, die Hilfelinks des
  Anwendungsrahmens, die Schritte der mehrstufigen Formulare und die Anmeldeseiten.

Die Befunde stehen im Prüfdokument des Repositorys (`docs/ACCESSIBILITY-AUDIT.md`).

## Barrierefreiheit selbst prüfen {#check-yourself}

**WCAG** (die Web Content Accessibility Guidelines des W3C) ist der internationale Standard, der Websoftware für Menschen mit
eingeschränktem Sehvermögen, für Menschen, die nur die Tastatur benutzen, für farbenblinde Menschen und für Menschen mit Screenreader
nutzbar macht. Der Schweizer Standard eCH-0059 baut darauf auf. Die meisten Barrieren findest du ohne besondere Werkzeuge:

1. **Nur die Tastatur:** Leg die Maus weg. <kbd>Tab</kbd> und <kbd>Shift</kbd>+<kbd>Tab</kbd> wechseln zwischen den Bedienelementen,
   <kbd>Enter</kbd> öffnet oder betätigt sie, <kbd>Esc</kbd> schliesst Dialoge und Menüs. Ein sichtbarer Fokusrahmen muss immer zeigen,
   wo du bist, und du darfst nirgends hängen bleiben.
2. **Screenreader:** Unter Windows startest du die Sprachausgabe mit <kbd>Ctrl</kbd>+<kbd>Win</kbd>+<kbd>Enter</kbd>, unter macOS
   VoiceOver mit <kbd>Cmd</kbd>+<kbd>F5</kbd>, unter Linux Orca. Jede Schaltfläche, jedes Feld und jede Meldung sollte mit einem
   sinnvollen Namen vorgelesen werden.
3. **Zoom und schmale Fenster:** Zoome auf 200 % (<kbd>Ctrl</kbd> oder <kbd>Cmd</kbd> und <kbd>+</kbd>) oder mach das Fenster sehr
   schmal (320 Pixel). Nichts darf verschwinden, abgeschnitten werden oder sich überlappen.
4. **Automatische Prüfung:** Installiere die kostenlose Browsererweiterung *axe DevTools*, öffne ihren Tab in den Entwicklertools des
   Browsers und wähle *Scan all of my page*. Die Erweiterung findet fehlende Namen, zu wenig Kontrast und ungültiges ARIA.

**Für Entwicklerinnen und Entwickler:** Die automatische Prüfung läuft mit den End-to-End-Tests:

```bash
dotnet test --project tests/ContextIndex.E2ETests -c Release --filter-class "ContextIndex.E2ETests.Tests.Accessibility*"
```

Ein neuer schwerer oder kritischer Verstoss von axe-core lässt die Tests fehlschlagen, ebenso eine Seite, die bei 200 % oder 400 %
Zoom seitlich scrollt oder sich bei reduzierter Bewegung weiter bewegt. Bekannte axe-Verstösse, die geprüft und vorerst akzeptiert
wurden, stehen in `tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json`, jeweils mit der Regel, der Seite, dem Element, dem
Grund und der geplanten Korrektur. Die Änderung, die einen Verstoss behebt, entfernt seinen Eintrag, so wird die Liste nur kürzer.

Wenn du eine Barriere findest, melde sie wie unter [Rückmeldung und Kontakt](#feedback) beschrieben.

## Rückmeldung und Kontakt {#feedback}

Wenn dir etwas in ContextIndex schwerfällt oder du es gar nicht nutzen kannst, sag es uns. Eröffne ein Issue im
[Repository von ContextIndex](https://github.com/context-index/ContextIndex/issues) und füge das Label `accessibility` hinzu. Beschreibe
die Seite, was du tun wolltest, was passiert ist, und deinen Browser und deine Hilfstechnologie (zum Beispiel *Firefox mit NVDA*). Eine
Barriere, die eine Aufgabe verhindert, wird wie jeder andere Fehler behoben, der eine Aufgabe verhindert.

## Verwandte Seiten {#related}

- [Die Oberfläche](../user-guide/interface): die Teile, die alle Seiten teilen, die Tastatur und das Layout auf dem Telefon
- [Lokalisierung](../developer-guide/localization): die neun Sprachen und das Layout von rechts nach links
- [Designsystem](../developer-guide/design-system): die Farb-Tokens und die Komponenten
