---
title: "Systemanforderungen"
description: "Betriebssysteme, Prozessor, Arbeitsspeicher und Speicherplatz für Indizierung und lokale KI-Modelle, optionale GPU-Beschleunigung und Datenbanken, mit gemessenen Werten."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex läuft auf einem gewöhnlichen Entwicklerrechner. Ausser dem Programm selbst ist nichts erforderlich: keine .NET-Installation (die Release-Archive
enthalten die Laufzeit), kein Datenbankserver, keine GPU, kein Docker und kein Cloud-Dienst. Diese Seite listet die Anforderungen der einzelnen Komponenten auf,
mit den während der Entwicklung gemessenen Werten.

## Auf einen Blick {#at-a-glance}

| | Minimum | Empfohlen |
|---|---|---|
| Betriebssystem | Windows x64 oder ARM64, Linux x64 oder ARM64, macOS auf Apple Silicon (siehe [unten](#operating-systems)) | Windows 10/11 x64 oder eine aktuelle Linux-x64-Distribution |
| Prozessor | Beliebiger x64- oder ARM64-Prozessor | 8 Kerne oder mehr für grosse Repositorys und den lokalen KI-Chat |
| Arbeitsspeicher (RAM) | 4 GB für Indizierung und Suche | 16 GB mit dem lokalen KI-Chat (4B-Modelle) |
| Speicherplatz | Etwa 1 GB für das Programm, das standardmässige Embedding-Modell und kleine Projekte | Mehrere GB pro grossem Repository, dazu die Chat-Modelle (je 0.5 bis 5 GB) |
| GPU | Keine | Eine GPU mit Vulkan 1.2 und einem aktuellen Treiber beschleunigt den lokalen KI-Chat um das 5- bis 6-Fache |
| Datenbank | Keine (SQLite ist integriert) | PostgreSQL 13 oder neuer mit pgvector für Teamserver und sehr grosse Projekte |
| Browser | Ein aktueller Browser | – |

## Betriebssysteme {#operating-systems}

| Plattform | Release-Archiv | Status |
|---|---|---|
| Windows x64 | `win-x64` (`.zip`) | Verifiziert: vollständiger Build und vollständige Testsuiten |
| Linux x64 (glibc) | `linux-x64` (`.tar.gz`) | Unter Ubuntu 26.04 verifiziert |
| Linux ARM64 | `linux-arm64` (`.tar.gz`) | In der kontinuierlichen Integration erstellt und getestet |
| macOS auf Apple Silicon | `osx-arm64` (`.tar.gz`) | In der kontinuierlichen Integration erstellt und getestet |
| Windows ARM64 | `win-arm64` (`.zip`) | In der kontinuierlichen Integration erstellt, installiert und gestartet (Windows 11 auf ARM); [Einschränkungen](#windows-arm64-and-intel-macs) |
| macOS auf Intel | Keines: nur der [Client-Agent](../installation/client-agent.md) (`osx-x64`) | Der Server läuft nicht auf Intel-Macs; [Gründe](#windows-arm64-and-intel-macs) |
| Docker | Image für `linux/amd64` und `linux/arm64` | In der kontinuierlichen Integration erstellt und getestet |

Für Linux mit musl (wie Alpine) gibt es kein Release-Archiv. Es lässt sich mit `dotnet publish -r <runtime>` und dem .NET 11 SDK aus dem
Quellcode erstellen; getestet wird es nicht.

### Windows ARM64 und Intel-Macs {#windows-arm64-and-intel-macs}

| | Windows ARM64 (`win-arm64`) | macOS auf Intel (`osx-x64`) |
|---|---|---|
| Server und CLI | Ja: Archiv, MSI und CLI als .NET-Tool | Nein |
| Embeddings (ONNX) | GPU über DirectML wie unter Windows x64, oder die CPU | - |
| Lokaler KI-Chat (llama.cpp) | Nur CPU: Für ARM64 gibt es keinen Vulkan-Build von llama.cpp | - |
| Client-Agent | Archiv, MSI und .NET-Tool | Archiv, pkg und .NET-Tool |

**Windows ARM64** bietet alle Funktionen: Indizierung, Suche, die MCP-Tools, Embeddings und den lokalen KI-Chat. Nur der lokale KI-Chat läuft
auf der CPU. Das Dashboard weist darauf hin: Unter **KI → Lokale KI-Modelle** zeigt der GPU-Status, dass auf diesem System keine
GPU-Beschleunigung verfügbar ist und die Modelle auf der CPU laufen. Windows auf ARM führt per Emulation auch das `win-x64`-Archiv aus; das native
`win-arm64`-Archiv ist schneller und braucht weniger Arbeitsspeicher.

**Intel-Macs** erhalten nur den Client-Agent. Für ONNX Runtime, das die Embeddings berechnet, gibt es nach Version 1.23.2 keinen Build für Intel-Macs
mehr, und ContextIndex liefert keine alte ONNX Runtime ohne Sicherheitsupdates aus. Der Agent braucht keine ONNX Runtime: Er lädt nur Dateien hoch,
und der Server indiziert sie. Betreibe den Server auf einem anderen Rechner (Windows, Linux, ein Mac mit Apple Silicon oder Docker) und verbinde den
Intel-Mac über den [Client-Agent](../installation/client-agent.md).

Die Release-Archive sind **eigenständig**: Diese enthalten die .NET-11-Laufzeit. Ein Build aus dem Quellcode, der nicht eigenständig ist, benötigt
die ASP.NET-Core-11-Laufzeit auf dem Rechner. Die optionale [CLI als .NET-Tool](../cli/index.md#net-tool) ist ebenfalls frameworkabhängig:
Diese benötigt das .NET 11 SDK (das die Laufzeiten von .NET 11 und ASP.NET Core 11 enthält, auf denen sie läuft) und ist für `win-x64`, `win-arm64`,
`linux-x64`, `linux-arm64` und `osx-arm64` verfügbar.

Unter Linux werden einige Systembibliotheken verwendet:

| Bibliothek | Benötigt für | Paket (Debian/Ubuntu) |
|---|---|---|
| ICU | .NET-Globalisierung (immer) | `libicu*` (auf fast jeder Distribution installiert) |
| OpenMP-Laufzeit | Lokaler KI-Chat (optional) | `libgomp1` |
| Vulkan-Loader und ein GPU-Treiber | GPU-Beschleunigung des lokalen KI-Chats (optional) | `libvulkan1` und Mesa oder der NVIDIA-Treiber |
| Git | Indizierung mit Git-Unterstützung: Branches, Commits, nicht committete Änderungen, Git-Referenzen und Remote-Spiegel (optional, empfohlen) | `git` |

Git ist auch unter Windows und macOS optional. Ohne Git werden Ordner als gewöhnliche Ordner eingelesen; die Seite zeigt
<span class="ci-ui" data-key="GitNotAvailableHint">Installiere Git und stelle es im PATH bereit, um Git-Referenzen zu indizieren und Repository-Informationen anzuzeigen.</span>

## Prozessor {#processor}

Es gibt keinen mindestens erforderlichen Befehlssatz. Die lokale KI-Laufzeit wählt beim Start die schnellste CPU-Variante (AVX-512, AVX2, AVX oder keine davon auf x64;
ARM64 hat einen eigenen Build).

So wird der Prozessor genutzt:

- Die **Indizierung** nutzt höchstens einen Anteil der Prozessor-Threads, standardmässig **50 %** (Einstellung <span class="ci-ui" data-key="IndexingMaxCpuPercent">CPU-Limit für die
  Indizierung</span> unter Administration → Einstellungen, 10 bis 100 %). Suche, Chat und Oberfläche sind nicht begrenzt, damit der Rechner
  während der Indizierung eines grossen Repositorys reaktionsfähig bleibt.
- Die **Embedding-Berechnung** (Berechnung der Vektoren für die semantische Suche) ist CPU-gebunden und nutzt innerhalb dieses Limits einen Worker pro physischem Kern.
- Der **lokale KI-Chat** nutzt standardmässig die Hälfte der logischen Prozessoren, wenn es mehr als 4 gibt (Einstellung *Threads*).
- **Im Leerlauf** nutzt der Webhost etwa 1 % CPU.

## Arbeitsspeicher {#memory}

### Indizierung und Suche {#indexing-and-search}

Gemessen mit einem grossen Repository (dotnet/efcore: 6,386 Dateien, 5,530 indiziert; SQLite; AMD Ryzen AI 9 HX 370 mit 12 Kernen):

| Vorgang | Zeit | Maximaler Speicherbedarf des Prozesses |
|---|---|---|
| Vollständige Indizierung ohne Embedding-Modell | 180 bis 220 s | 2.0 GB |
| Inkrementeller Lauf, keine Änderungen | 11 bis 13 s | 0.36 GB |
| Inkrementeller Lauf, 10 geänderte C#-Dateien | 18 s | 1.2 GB |
| Embedding-Berechnung mit dem Standardmodell (multilingual-e5-small int8) auf der CPU | ≈ 56 chunks/s | 0.8 GB |

Als Ausgangspunkt für einen Server: **2 vCPU und 4 GB RAM** für Zehntausende Dokumente und etwa 20 gleichzeitige Benutzer. Dies ist eine
Schätzung, keine Messung in dieser Grössenordnung; miss mit deinen eigenen Quellen, bevor du einen Teamserver dimensionierst.

Bei SQLite werden die Vektoren eines Projekts bei der ersten semantischen Suche in den Arbeitsspeicher geladen: etwa ein Viertel ihrer Grösse im Float-Format (int8),
zum Beispiel ≈ 90 MB für 117,000 Vektoren mit 768 Dimensionen. Nach 15 Minuten ohne semantische Suche oder nach einer
Minute bei Speicherknappheit werden diese freigegeben. Sehr grosse Projekte sind auf [PostgreSQL mit pgvector](../installation/postgresql) besser aufgehoben, das die
Vektoren in der Datenbank hält.

### Lokaler KI-Chat (optional) {#local-ai-chat-optional}

Ein Sprachmodell benötigt Speicher für seine Datei und seinen Kontext-Cache, **zusätzlich zu** ContextIndex. Die Schätzwerte beim Standardkontext von
8,192 Tokens:

| Modell (Katalog) | Parameter | Download | Speicher bei 8k Kontext |
|---|---|---|---|
| Qwen2.5 0.5B Instruct Q4_K_M | 0.5 B | 0.46 GB | ≈ 1.0 GB |
| IBM Granite 3.3 2B Instruct Q4_K_M | 2.5 B | 1.44 GB | ≈ 2.5 GB |
| Qwen3-VL 2B Instruct Q4_K_M | 2 B | 1.45 GB | ≈ 2.8 GB |
| Qwen3 1.7B Q8_0 | 1.7 B | 1.71 GB | ≈ 3.0 GB |
| IBM Granite 4.0 Micro Q4_K_M | 3 B | 1.96 GB | ≈ 3.0 GB |
| Gemma 3 4B Instruct Q4_K_M | 3.9 B | 2.32 GB | ≈ 3.1 GB |
| Phi-4-mini Instruct Q4_K_M | 3.8 B | 2.32 GB | ≈ 3.8 GB |
| Qwen3 4B Q4_K_M (empfohlen) | 4.0 B | 2.33 GB | ≈ 3.9 GB |
| Qwen3 8B Q4_K_M | 8.2 B | 4.68 GB | ≈ 6.2 GB |
| Qwen3-VL 8B Instruct Q4_K_M | 8 B | 5.38 GB | ≈ 6.9 GB |

- **16 GB RAM** sind ein komfortables Minimum für die 4B-Modelle neben ContextIndex selbst; Qwen3 8B benötigt 16 GB oder mehr.
- Jeder zusätzliche parallele Chat eines Modells benötigt einen weiteren Kontext-Cache (zum Beispiel 0.75 GB für Qwen3 1.7B bei 8,192 Tokens).
- ContextIndex prüft den Arbeitsspeicher, bevor es ein Modell lädt. Standardmässig dürfen geladene Modelle **75 %** des Arbeitsspeichers nutzen (Einstellung <span class="ci-ui" data-key="AiRtBudget">Speicherbudget
  für Modelle</span>, 20 bis 95 %), höchstens 2 Modelle werden gleichzeitig geladen. In einem Container zählt dessen Speicherlimit,
  nicht der Arbeitsspeicher des Hosts.
- Der Modellkatalog kennzeichnet jedes Modell mit <span class="ci-ui" data-key="AiFits">Passt zu diesem Rechner</span>, <span class="ci-ui" data-key="AiTight">Knapp beim Speicher</span>
  (mehr als 75 % des verfügbaren Arbeitsspeichers) oder <span class="ci-ui" data-key="AiTooLarge">Zu gross für diesen Rechner</span>.

## GPU (optional) {#gpu-optional}

Eine GPU ist **nie erforderlich**. ContextIndex nutzt eine GPU an zwei Stellen:

| Komponente | GPU-Unterstützung | Ohne GPU |
|---|---|---|
| **Lokaler KI-Chat** (llama.cpp) | Windows x64, Linux x64 · Vulkan / macOS (Apple Silicon) · Metal. [GPU-Unterstützung nach Betriebssystem](../plugins/gpu-support.mdx) | CPU |
| **Embeddings** (ONNX) | Windows (x64 und ARM64) · DirectML / macOS (Apple Silicon) · CoreML / Linux (glibc) · WebGPU (Vulkan). [GPU-Unterstützung nach Betriebssystem](../plugins/gpu-support.mdx) | CPU |

Gemessen mit einem Referenz-Laptop (AMD Ryzen AI 9 HX 370, 32 GB, NVIDIA GeForce RTX 5080 Laptop GPU mit 16 GB):

| Modell | Generierung auf der CPU | Generierung auf der GPU | Grafikspeicher |
|---|---|---|---|
| Qwen3 1.7B Q8_0 | 25 bis 28 tokens/s | 144 bis 156 tokens/s | 2.5 GB |
| Qwen3 4B Q4_K_M | 21 bis 23 tokens/s | 116 tokens/s | 3.3 GB |
| Qwen3 8B Q4_K_M | 12 bis 13 tokens/s | 61 bis 63 tokens/s | 5.4 GB |

- **Integrierte GPUs** teilen sich den Arbeitsspeicher mit dem System. Diese werden nur genutzt, wenn keine dedizierte GPU nutzbar ist oder wenn du sie auswählst, und nur,
  wenn ein kurzer Selbsttest zeigt, dass sie mindestens 90 % so schnell wie die CPU sind. Manche integrierten GPUs sind langsamer als die CPU oder funktionieren mit ihrem
  Treiber nicht; ContextIndex bleibt dann auf der CPU und nennt den Grund.
- **Kleine GPUs** (2 bis 4 GB) führen einen Teil eines Modells aus, wenn mindestens die Hälfte seiner Schichten in den freien Grafikspeicher passt.
- Die erste Antwort nach der Installation von ContextIndex oder eines neuen Treibers ist einmalig langsamer (etwa 13 s gemessen), während der Treiber seine
  Shader kompiliert.

Wenn die GPU nicht genutzt wird, obwohl eine installiert ist, siehe [Die GPU wird nicht verwendet](../troubleshooting/gpu-not-used).

## Speicherplatz {#disk}

| Was | Grösse |
|---|---|
| Das Programm (Release-Archiv, entpackt) | Eigenständige .NET-Anwendung mit den nativen Bibliotheken ihrer Plattform. Die lokale KI-Laufzeit benötigt zusätzlich 6 MB (macOS ARM64) bis 30 MB (Linux x64); das Vulkan-GPU-Backend benötigt zusätzlich 52 MB (Windows x64) oder 55 MB (Linux x64). |
| Standardmässiges Embedding-Modell (multilingual-e5-small, int8) | Etwa 135 MB Download |
| Andere Embedding-Modelle des Katalogs | 217 MB (EmbeddingGemma 300M) bis 2.4 GB (Qwen3-Embedding 0.6B) |
| Chat-Modelle | Je 0.46 GB bis 4.68 GB (siehe Tabelle oben) |
| Index eines Projekts | Hängt von den Quellen und dem Embedding-Modell ab. Gemessen: dotnet/efcore mit 5,530 Dokumenten und 72,340 Chunks (384-dimensionale Vektoren) = **853 MB** SQLite-Datenbank; ein Projekt mit 16,000 Dokumenten und 117,000 Chunks (768-dimensionale Vektoren) = **1.4 GB** |
| Sicherungen | Eine Sicherung vor jedem Datenbank-Upgrade und bei jedem `contextindex backup`: eine vollständige Kopie der SQLite-Datenbanken. Sicherungen werden nie automatisch gelöscht. |

Alles wird im [Datenverzeichnis](../administration/data-directory) gespeichert. Stelle sicher, dass auf dessen Laufwerk Platz für die Indizes, die
Modelle und mindestens eine weitere Kopie der Datenbanken vorhanden ist: Ein Upgrade wird ohne verifizierte Sicherung nicht ausgeführt, und die Meldung gibt an, wie viel
Speicherplatz fehlt.

## Datenbanken {#databases}

| | SQLite (Standard) | PostgreSQL mit pgvector |
|---|---|---|
| Installation | Keine: integriert | PostgreSQL **13 oder neuer** mit der Erweiterung **pgvector** |
| Rolle | – | Eine Rolle mit **CREATEDB** (jedes Projekt erhält eine eigene Datenbank) |
| Geeignet für | Einen Rechner; Projekte mit bis zu etwa 50,000 Chunks oder 1 GB pro Projektdatenbank | Teamserver, viele Benutzer, sehr grosse Projekte |

ContextIndex empfiehlt PostgreSQL für ein SQLite-Projekt, das über 50,000 Chunks oder 1 GB hinauswächst (es zeigt dies auf der Projektseite an und
benachrichtigt Administratoren einmalig). Siehe [SQLite](../installation/sqlite) und [PostgreSQL mit pgvector](../installation/postgresql).

## Netzwerk {#network}

- Der **Local-Modus** (der Standard) lauscht nur auf `127.0.0.1:5184`: Von anderen Rechnern aus ist nichts erreichbar, eine Firewall-Regel ist
  nicht erforderlich.
- **Ein Teamserver** läuft im Central-Modus hinter einem Reverse-Proxy mit HTTPS. Die Weboberfläche hält eine dauerhafte Verbindung (WebSocket);
  der Proxy muss WebSocket-Upgrades durchlassen.
- **Downloads** von Modellen benötigen HTTPS-Zugriff auf `huggingface.co` und dessen CDN (`*.hf.co`) oder einen von einem Administrator konfigurierten Spiegel.
  Modelle lassen sich auf Rechnern ohne Internetzugang auch manuell hineinkopieren.

## Verwandte Seiten {#related-pages}

- [Schnellstart](./quick-start)
- [Installation](../installation/)
- [Lokale KI-Modelle](../user-guide/local-ai-models)
- [Die GPU wird nicht verwendet](../troubleshooting/gpu-not-used)
