---
title: "Plugins"
description: "Die Plugins von ContextIndex, je eine Seite: was jedes hinzufügt, ob es kostenlos ist, was es braucht, wie du es aus dem Plugin-Katalog installierst, seine Einstellungen und was gemessen wurde."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex funktioniert ohne jedes Plugin. Die **Plugins von ContextIndex** fügen Hardware-Beschleunigung
und das dunkle Design hinzu. ContextIndex veröffentlicht sie selbst, signiert
sie mit seinem Herausgeberschlüssel und bringt sie mit jeder Version von ContextIndex unter genau derselben Version heraus
([Versionsgleichschritt](../administration/plugins.mdx#version-lockstep)).

Wie Plugins geladen, freigegeben, lizenziert und mit den Erweiterungspunkten verbunden werden, ist das Plugin-System selbst; es ist unter
Administration beschrieben: [Plugins](../administration/plugins.mdx), [Plugin-Daten](../administration/plugin-data.mdx) und
[Plugin-Seiten, Karten und Designs](../administration/plugin-ui.mdx).

Den nächsten Schritt für ein installiertes Plugin siehst du mit `contextindex plugins status <plugin-id>`.

Öffne den Namen eines Plugins, um Übersicht, Berechtigungen, Lizenz, Daten und technische Details zu sehen.

Suche nach Name, Herausgeber oder Beitrag. Mit den Filtern findest du Plugins mit Handlungsbedarf. Öffne den nächsten Schritt in der Zeile. Über die Upload-Schaltfläche installierst du ein Paket.

## Die Plugins {#the-plugins}

| Plugin | Was es hinzufügt |
|---|---|
| [NVIDIA-Beschleunigung](./nvidia-acceleration.mdx) | CUDA und TensorRT for RTX von NVIDIA für Embedding-Modelle, den CUDA-Build von llama.cpp für Chatmodelle. |
| [AMD-Beschleunigung](./amd-acceleration.mdx) | MIGraphX von AMD für Embedding-Modelle auf Radeon-GPUs. |
| [Intel-Beschleunigung](./intel-acceleration.mdx) | OpenVINO von Intel für Embedding-Modelle auf Intel-GPUs. |
| [Dark Mode](./dark-mode.mdx) | Das dunkle Design von ContextIndex. |

[GPU-Unterstützung nach Betriebssystem](./gpu-support.mdx) · [Leistungsbericht](https://performance.contextindex.ch/de/)

Jede Seite beginnt mit derselben Übersicht (**Auf einen Blick**): Kompatibilität, Installieren, Einstellungen, Messungen und
Nutzungsstatistik.

## Aus dem Plugin-Katalog installieren {#install}

1. Öffne [<span class="ci-ui" data-key="PluginStoreTitle">Plugin-Store</span>](../administration/plugin-store.mdx) und suche das Plugin nach Name oder ID. Prüfe, ob dein Server die Paketanforderungen erfüllt.
2. Wähle <span class="ci-ui" data-key="PluginCatalogInstall">Installieren</span>. Lies vor dem Download die [Bedingungen für kostenlose Plugins](../administration/plugins.mdx#free-plugin-terms), falls sie angezeigt werden.
3. Prüfe Herausgeber, Berechtigungen und Paket und wähle dann <span class="ci-ui" data-key="PluginApprove">Freigeben</span>. Füge für ein Plugin, das eine eigene Lizenz braucht, die [Lizenz](../administration/plugins.mdx#licenses) hinzu.
4. Schalte unter <span class="ci-ui" data-key="PluginFeatures">Funktionen</span> die Beiträge ein, die auf der Seite des Plugins stehen.

Dasselbe geht mit einem hochgeladenen Paket und mit der CLI (`contextindex plugins catalog-plugins`,
`contextindex plugins catalog-install <plugin-id>`); siehe [CLI: plugins](../cli/plugins.md).

## Kostenlose Plugins und Lizenzen {#pricing}

- **Kostenlose Plugins** (die Beschleunigungs-Plugins und Dark Mode) kosten nichts. Vor der Installation bestätigst du die
  [Bedingungen für kostenlose Plugins](../administration/plugins.mdx#free-plugin-terms); deine Bestätigung ist mit dem Installationseintrag gespeichert.
  Jedes bekommt automatisch eine [kostenlose Lizenz für diesen Computer](../administration/plugins.mdx#free-licence), kommerzielle Nutzung inklusive;
  ohne sie bleibt es inaktiv.
- **Andere Plugins** brauchen eine eigene Lizenz; manche bieten eine kostenlose **Personal**-Lizenz für die nicht-kommerzielle Nutzung an.
- Ohne nutzbare Lizenz arbeitet ein solches Plugin nicht: ContextIndex verhält sich wie ohne das Plugin.

## Nutzungsstatistik {#usage-statistics}

Wenn die anonyme Nutzungsstatistik eingeschaltet ist, zählen die Plugins von ContextIndex ihre Nutzung als `feature:plugin.<plugin>.*`:
nur Zählungen und Klassen, nie Namen, Texte, Pfade oder Benutzer ([Plugin-Zähler](../administration/usage-statistics.mdx#plugin-meters)).

Nach der Freigabe siehst du, ob das Plugin bereit ist, eine Lizenz braucht oder einen Neustart erfordert. Unter «Technisch» kannst du vor der Freigabe die Hashwerte prüfen.

Du kannst nach installierten Paketen oder verfügbaren Updates filtern. Prüfe das Paket nach der Installation direkt im Seitenbereich und gib es dort frei.

[Code-Erweiterungen](../administration/settings.mdx#analyzer-registry) · [Hardware](../user-guide/local-ai-models.mdx#gpu-acceleration) · [Vektorräume](../user-guide/projects.mdx#vector-spaces)
