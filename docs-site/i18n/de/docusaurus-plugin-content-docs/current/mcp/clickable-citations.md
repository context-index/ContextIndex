---
title: Anklickbare Quellen in Programmierassistenten
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

import Screenshot from '@site/src/components/Screenshot';

Bitte Claude Code oder Codex CLI um nummerierte Quellen und öffne den Link mit Dateiname und Zeile in der Terminalantwort. In Cursor oder VS Code Copilot öffnest du den Link im Chat. Terminal oder Editor bestimmen, wie sich die Datei öffnet und ob der Sprung zur Zeile funktioniert. Clients mit MCP-Ressourcenansicht können die indexierte Passage direkt öffnen.

Gibt der Client Arbeitsordner frei, ordnet ContextIndex die Quelle einer Arbeitskopie zu. Fehlen Repository-Metadaten, kann ein eindeutiger Ordnername genügen. Ohne Treffer führt der Dashboard-Link zu den indexierten Zeilen. Für Dashboard-Links über stdio legst du `ContextIndex:PublicBaseUrl` fest.

Wähle im Profil die lokale Datei, das Dashboard oder beides (Standard). HTTP verwendet deine gespeicherte Auswahl. Stdio bietet beides an. Der Prompt `cite_sources` fordert nummerierte Markdown-Links an.

<Screenshot name="profile/citation-links" alt="Quellenlinks in Programmierassistenten" />

Bei stdio bedeutet `changedSinceIndexing`, dass sich der Commit und die zitierten Zeilen geändert haben. Bei `deletedLocally` entfällt der lokale Link. HTTP meldet `unverified`, da die Arbeitskopie auf dem Client liegt.

[Client verbinden](./connect-a-client.md)
