---
title: Administration & Konfiguration
description: Wer ContextIndex administriert, was in der Anwendung und was in der Konfiguration eingestellt wird und alle Administrationsseiten.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Dieser Abschnitt richtet sich an die Personen, die ContextIndex betreiben: auf einem Laptop ist das der Benutzer selbst, auf einem Teamserver sind es die Administratoren.

## Wer administrieren darf {#who-may-administer}

Nur Benutzer mit der Rolle **Administrator** sehen die Seiten dieses Abschnitts und die administrativen Seiten des Benutzerhandbuchs (die
Dashboards, die Modelle, die Plugins, die OAuth-Clients). Der erste Administrator wird bei der
[Ersteinrichtung](./getting-started/first-run-setup) erstellt; weitere Administratoren werden unter [Benutzer & Zugriff](./administration/users-and-access) oder durch
eine Gruppe des Identitätsanbieters festgelegt ([Single Sign-on](./administration/single-sign-on)). Die Administrationsseiten erfordern eine angemeldete Sitzung im Browser. Über die
HTTP-API kann nur ein API-Schlüssel mit dem Scope `admin` administrieren, dessen Besitzer Administrator ist ([Schlüssel-Scopes](./http-api/authentication#key-scopes));
andere API-Schlüssel und OAuth-Token nie.

## In der Anwendung oder in der Konfiguration? {#application-or-configuration}

| | In der Anwendung eingestellt | In der Konfiguration eingestellt |
|---|---|---|
| Wo | Auf den Seiten dieses Abschnitts, in der Verwaltungsdatenbank gespeichert | `appsettings.json`, Umgebungsvariablen `ContextIndex__…`, Befehlszeile |
| Wer | Administratoren, während ContextIndex läuft; Änderungen werden im Audit-Protokoll erfasst | Der Betreiber, bevor der Server startet |
| Was | Standardwerte für Indizierung und Suche, Aufbewahrung, Benutzer und Berechtigungen, Benachrichtigungskanäle, Überwachungsschwellen, Datenbankverbindungen, Plugin-Freigaben, die Update-Prüfung, der Schalter für die Nutzungsstatistik, der KI-Chat | Betriebsmodus, Datenverzeichnis, Datenbank, öffentliche Adresse, Proxys, Single Sign-on, was heruntergeladen oder zugänglich gemacht werden darf, Ratenlimits |
| Referenz | Die Seite zur jeweiligen Ansicht | [Konfigurationsreferenz](./administration/configuration-reference) |

Wo beides vorhanden ist, gibt die Konfiguration die Richtlinie vor und die Anwendung erlaubt die Auswahl innerhalb dieses Rahmens: `ContextIndex:Chat:Allowed=false` deaktiviert
den Chat-Schalter, `ContextIndex:Updates:Allowed=false` die Update-Prüfung und ein konfigurierter Wert für `ContextIndex:Database:Provider` die Datenbankauswahl
auf der Seite [Datenbank](./administration/database).

## Die Seiten {#the-pages}

{/* ContextIndex Cloud (administration/contextindex-cloud) is not listed here on purpose; see docs-site/sidebars.ts. */}

| Seite | Zweck |
|---|---|
| [Local- und Central-Modus](./administration/deployment-modes) | Ein einzelner Rechner oder ein Teamserver. |
| [Als Dienst ausführen](./administration/running-as-a-service) | ContextIndex mit dem Computer starten (Windows-Dienst, systemd, launchd). |
| [Benutzer & Zugriff](./administration/users-and-access) | Konten, Rollen und Projektberechtigungen. |
| [Anmeldemethoden](./administration/sign-in-methods) | Zweite Faktoren, Passkeys, Anmeldelinks und SMS, und wer sie verwenden muss. |
| [Passwortwiederherstellung](./administration/password-recovery) | Wiederherstellungscodes, Links zum Zurücksetzen per E-Mail und das Zurücksetzen durch einen Administrator. |
| [Single Sign-on](./administration/single-sign-on) | Anmeldung mit dem Identitätsanbieter des Unternehmens (OpenID Connect). |
| [OAuth-Clients](./administration/oauth-clients) | MCP-Clients, die sich mit OAuth anmelden. |
| [Sicherheit & Audit](./administration/security-and-audit) | Das Audit-Protokoll. |
| [Diagnose](./administration/diagnostics) | Systemzustand, Konfiguration und das Diagnosepaket. |
| [Überwachungseinstellungen](./administration/monitoring) | Erfassung, Aufbewahrung, Warnschwellen und Budgets der Überwachung. |
| [Observability](./administration/observability) | Metriken, Traces und Protokolle für OpenTelemetry und Prometheus. |
| [Protokolle](./administration/logs) | Das Serverprotokoll: Filter, Einträge, Export und Löschen. |
| [Benachrichtigungen](./administration/notifications) | E-Mail-, Telegram- und Webhook-Kanäle und welche Ereignisse darüber übermittelt werden. |
| [Datenbank](./administration/database) | Die Verwaltungsdatenbank. |
| [Datenbankverbindungen](./administration/database-connections) | Der PostgreSQL-Server für Projektdatenbanken. |
| [Vektorsuche](./administration/vector-search) | Die eingebaute Vektorsuche und wie du das Backend pro Projekt wählst. |
| [Einstellungen](./administration/settings) | Standardwerte für Indizierung, Suche, Dateitypen, Anhänge, Graphen und Aufbewahrung. |
| [Indizierungsleistung](./administration/indexing-performance) | Worker, Batches und der Embedding-Scheduler der Indizierungsläufe. |
| [Ressourcenlimits](./administration/resource-limits) | Wie viel vom Prozessor, von den GPUs und den NPUs ContextIndex nutzen darf. |
| [Plugins](./administration/plugins) | Freigegebene Plugins, Herausgeber, Pakete, Erweiterungspunkte und GPU-Beschleunigung. |
| [Bereich Plugins](./plugins) | Die Plugins von ContextIndex, je eine Seite: Beschleunigungspakete und Dark Mode. |
| [Updates](./administration/updates) | Die optionale Update-Prüfung. |
| [Anonyme Nutzungsstatistik](./administration/usage-statistics) | Was gesendet wird, die Vorschau und der Schalter. |
| [Konfigurationsreferenz](./administration/configuration-reference) | Jeder Konfigurationsschlüssel. |
| [Das Datenverzeichnis](./administration/data-directory) | Wo die Daten liegen, der Schlüsselbund, Sicherungen. |
| [Sicherheitshärtung](./administration/security-hardening) | Die Checkliste für einen Teamserver. |
