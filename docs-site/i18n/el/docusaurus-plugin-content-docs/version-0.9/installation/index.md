---
title: "Εγκατάσταση"
description: "Επιλέξτε πώς θα εγκαταστήσετε το ContextIndex: αρχείο έκδοσης ανά πλατφόρμα, Docker, SQLite ή PostgreSQL· τι εγκαθίσταται και πού."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Το ContextIndex εγκαθίσταται με ένα εγγενές πακέτο εγκατάστασης (Windows, macOS, Debian, Ubuntu, Fedora, RHEL), με την εξαγωγή ενός συμπιεσμένου αρχείου ή με
την εκκίνηση ενός κοντέινερ. Το συμπιεσμένο αρχείο δεν απαιτεί πρόγραμμα εγκατάστασης, καταχώριση στο μητρώο ή αλλαγή σε όλο το σύστημα: το πρόγραμμα είναι ένας φάκελος και
όλα όσα αποθηκεύει βρίσκονται στον **κατάλογο δεδομένων** του.

## Επιλέξτε την εγκατάστασή σας {#choose-your-installation}

| Περίπτωση | Εγκατάσταση | Βάση δεδομένων | Λειτουργία |
|---|---|---|---|
| Ο προσωπικός σας υπολογιστής με Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) | Τοπικός |
| Ο προσωπικός σας σταθμός εργασίας με Linux | [Linux](./installation/linux) | SQLite | Τοπική |
| Ένας Mac με Apple Silicon | [macOS](./installation/macos) | SQLite | Τοπική |
| Μια γρήγορη δοκιμή ή τα κοντέινερ αποτελούν τη συνήθη πρακτική σας | [Docker](./installation/docker) | SQLite | Τοπική |
| Ένας διακομιστής για μια ομάδα | [Linux](./installation/linux) με υπηρεσία systemd ή [Docker](./installation/docker) με το αρχείο επικάλυψης PostgreSQL | [PostgreSQL με pgvector](./installation/postgresql) | [Κεντρική](./administration/deployment-modes) |

Όλες οι εγκαταστάσεις έχουν τις ίδιες δυνατότητες. Η επιτάχυνση GPU της τοπικής Συνομιλίας AI είναι διαθέσιμη μόνο στα συμπιεσμένα αρχεία έκδοσης για
Windows x64 και Linux x64 (δείτε [Απαιτήσεις συστήματος](./getting-started/system-requirements#gpu-optional))· στα Windows ARM64 εκτελείται
στη CPU. Τα Mac με Intel λαμβάνουν μόνο τον [πράκτορα πελάτη](./installation/client-agent), όχι τον διακομιστή
([Windows ARM64 και Mac με Intel](./getting-started/system-requirements#windows-arm64-and-intel-macs)).

## Τι εγκαθίσταται και πού {#what-is-installed-where}

| Μέρος | Τοποθεσία | Αντικαθίσταται κατά την αναβάθμιση |
|---|---|---|
| Το πρόγραμμα: `web/` (web host) και `cli/` (εργαλείο γραμμής εντολών και τοπικός διακομιστής MCP) | Ο φάκελος στον οποίο εξάγετε το συμπιεσμένο αρχείο ή η εικόνα του κοντέινερ | ναι: νέος φάκελος ανά έκδοση |
| Τα δεδομένα: βάσεις δεδομένων, κλειδοθήκη, μοντέλα, κατοπτρισμοί Git, πρόσθετα, αντίγραφα ασφαλείας | Ο [κατάλογος δεδομένων](./administration/data-directory) | όχι: παραμένουν και αναβαθμίζονται στην ίδια θέση |
| Βάσεις δεδομένων PostgreSQL (μόνο με το PostgreSQL) | Ο διακομιστής PostgreSQL σας | όχι: αναβαθμίζονται με την εντολή `contextindex migrate --confirm-backup` |

Ο προεπιλεγμένος κατάλογος δεδομένων:

| Πλατφόρμα | Κατάλογος δεδομένων |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, διαφορετικά `~/.local/share/contextindex` |
| Docker | `/data` μέσα στο κοντέινερ (ο τόμος `contextindex-data`) |

Η προεπιλογή εξαρτάται από τον **λογαριασμό χρήστη** που εκτελεί το ContextIndex. Για να χρησιμοποιήσετε άλλον φάκελο, ορίστε τη μεταβλητή περιβάλλοντος
`ContextIndex__DataDirectory` (ή `CONTEXTINDEX_DATA`) για τον web host **και** για το CLI και τον διακομιστή MCP ή περάστε το `--data <folder>`
στο CLI.

## Πακέτα εγκατάστασης {#installer-packages}

Για **ένα μηχάνημα που εκτελεί το ContextIndex συνεχώς**, το πακέτο εγκατάστασης είναι ο απλούστερος τρόπος: εγκαθιστά το πρόγραμμα, προσθέτει
την εντολή `contextindex` στο `PATH` και καταχωρίζει και ξεκινά την υπηρεσία (`contextindex service install`). Κάθε έκδοση περιλαμβάνει αυτά τα
πακέτα δίπλα στα συμπιεσμένα αρχεία:

| Αρχείο | Για | Εγκαθίσταται στο |
|---|---|---|
| `contextindex-<version>-win-x64.msi`, `contextindex-<version>-win-arm64.msi` | Windows x64, Windows ARM64 | `C:\Program Files\ContextIndex` |
| `contextindex-<version>-osx-arm64.pkg` | macOS σε Apple Silicon | `/usr/local/contextindex` |
| `contextindex-<version>-linux-x64.deb`, `contextindex-<version>-linux-arm64.deb` | Debian και Ubuntu | `/opt/contextindex` |
| `contextindex-<version>-linux-x64.rpm`, `contextindex-<version>-linux-arm64.rpm` | Fedora, RHEL και συμβατές διανομές | `/opt/contextindex` |

Όλα τα πακέτα αναφέρονται στο `SHA256SUMS.txt` ([Επαλήθευση λήψης](./installation/verify-download)). Οι εντολές και ό,τι κάνει κάθε πακέτο
περιγράφονται στις σελίδες των πλατφορμών: [Windows](./installation/windows#installer-package), [macOS](./installation/macos#installer-package),
[Linux](./installation/linux#installer-package). Η υπηρεσία έχει **δικό της κατάλογο δεδομένων**, όχι τον κατάλογο του λογαριασμού χρήστη σας, και
η αφαίρεση ενός πακέτου δεν τον διαγράφει ποτέ. Για προσωπική χρήση με τον δικό σας λογαριασμό, όπου το ContextIndex διατηρεί τον κατάλογο δεδομένων σας (και, στα
Windows, την GPU), το συμπιεσμένο αρχείο παραμένει η καλύτερη επιλογή. Οι εγκαταστάσεις με πακέτο αναβαθμίζονται με τον διαχειριστή πακέτων ή με ένα νεότερο
πρόγραμμα εγκατάστασης ([Αναβάθμιση](./installation/upgrading#installer-packages)). Ο ενημερωτής της εφαρμογής δεν τις αντικαθιστά.

## Το συμπιεσμένο αρχείο έκδοσης {#the-release-archive}

Κάθε έκδοση περιλαμβάνει τα εξής αρχεία:

| Αρχείο | Περιεχόμενο |
|---|---|
| `contextindex-<version>-win-x64.zip` | Windows x64 |
| `contextindex-<version>-win-arm64.zip` | Windows ARM64 |
| `contextindex-<version>-linux-x64.tar.gz` | Linux x64 (glibc) |
| `contextindex-<version>-linux-arm64.tar.gz` | Linux ARM64 |
| `contextindex-<version>-osx-arm64.tar.gz` | macOS σε Apple Silicon |
| `contextindex-<version>-docker.zip` | Τα [αρχεία εκκίνησης](./installation/docker#start-file) και τα αρχεία Compose για Docker με PostgreSQL |
| `SHA256SUMS.txt` | Το άθροισμα ελέγχου SHA-256 κάθε αρχείου της έκδοσης |
| `SHA256SUMS.txt.sigstore.json` | Η υπογραφή Sigstore χωρίς κλειδί του `SHA256SUMS.txt` |
| `*.spdx.json` | Κατάλογοι συστατικών λογισμικού (SPDX 2.3) |
| `ContextIndex.Cli.<version>.nupkg`, `ContextIndex.Cli.<rid>.<version>.nupkg` | Το CLI ως εργαλείο .NET: ένα πακέτο παραπομπής και ένα πακέτο ανά πλατφόρμα (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`). Προαιρετικό, για συστήματα με το .NET 11 SDK· δείτε [Αναφορά CLI](../cli/index.md#net-tool) |

Ένα συμπιεσμένο αρχείο περιέχει έναν φάκελο:

```text
contextindex-<version>-<platform>/
├── web/                    the web host: ContextIndex.Web(.exe), appsettings.json, the native libraries
├── cli/                    the CLI and local MCP server: contextindex(.exe)
├── LICENSE.md
├── THIRD-PARTY-NOTICES.md
├── README.md
├── CHANGELOG.md
└── VERSION
```

Τα συμπιεσμένα αρχεία είναι **αυτοτελή** (περιλαμβάνουν το περιβάλλον εκτέλεσης .NET 11· δεν χρειάζεται να εγκατασταθεί τίποτε άλλο) και **δεν αποτελούνται από ένα μόνο αρχείο**: οι
εγγενείς βιβλιοθήκες και τα πρόσθετα φορτώνονται από τον φάκελο, οπότε διατηρήστε όλα τα περιεχόμενά του μαζί.

### Επαλήθευση της λήψης {#verify-the-download}

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
```

Το `SHA256SUMS.txt` υπογράφεται χωρίς κλειδί με το Sigstore από τη διαδικασία έκδοσης και κάθε αρχείο διαθέτει βεβαίωση προέλευσης build.
Η σελίδα [Επαλήθευση λήψης](./installation/verify-download) περιλαμβάνει τις εντολές για Windows, macOS και Linux, τον έλεγχο υπογραφής με το cosign, το
εργαλείο .NET και την εικόνα Docker:

```bash
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex
```

:::note[Υπογραφή κώδικα]

Τα δυαδικά αρχεία macOS φέρουν υπογραφή ad-hoc, χωρίς επικύρωση από την Apple: το macOS τα αποκλείει μέχρι να αφαιρέσετε το χαρακτηριστικό καραντίνας (δείτε
[macOS](./installation/macos#gatekeeper-and-quarantine)). Τα δυαδικά αρχεία Windows δεν φέρουν υπογραφή Authenticode: το Windows SmartScreen ενδέχεται να εμφανίσει προειδοποίηση όταν τα
εκκινήσετε για πρώτη φορά (δείτε [Windows](./installation/windows#smartscreen)). Και οι δύο προειδοποιήσεις εξηγούνται στη σελίδα
[Επαλήθευση λήψης](./installation/verify-download#windows-smartscreen).

:::

## Τα βήματα κάθε εγκατάστασης {#the-steps-of-every-installation}

1. Εγκαταστήστε το πρόγραμμα (εξαγάγετε το συμπιεσμένο αρχείο ή λάβετε την εικόνα).
2. Εκκινήστε τον web host και ανοίξτε το `http://127.0.0.1:5184`.
3. Ολοκληρώστε την [αρχική ρύθμιση](./getting-started/first-run-setup): επιλέξτε τη βάση δεδομένων και δημιουργήστε τον διαχειριστή.
4. Προαιρετικά: λάβετε το μοντέλο ενσωματώσεων (Τεχνητή νοημοσύνη → Μοντέλα & ενσωματώσεις) για σημασιολογική αναζήτηση.
5. Προσθέστε έργα, ευρετηριάστε τα και συνδέστε τους πράκτορες προγραμματισμού σας ([Γρήγορη εκκίνηση](./getting-started/quick-start)).
6. Για μόνιμη χρήση: εκτελέστε το ContextIndex [ως υπηρεσία](./administration/running-as-a-service) (`contextindex service install` σε
   Windows και Linux) ή κατά τη σύνδεση και προγραμματίστε τη δημιουργία [αντιγράφων ασφαλείας](./installation/backup-and-restore).

## Σελίδες αυτής της ενότητας {#pages-of-this-section}

- [Windows](./installation/windows), [Linux](./installation/linux), [macOS](./installation/macos): το συμπιεσμένο αρχείο έκδοσης, η εκκίνηση, η εκτέλεση στο παρασκήνιο, το τείχος προστασίας,
  τα προγράμματα οδήγησης GPU.
- [Docker και Docker Compose](./installation/docker): η εικόνα, τα αρχεία Compose, οι μεταβλητές `.env`, το αρχείο επικάλυψης PostgreSQL.
- [Επαλήθευση λήψης](./installation/verify-download): αθροίσματα ελέγχου, η υπογραφή χωρίς κλειδί, η προέλευση build, το SmartScreen και το Gatekeeper.
- [SQLite](./installation/sqlite) και [PostgreSQL με pgvector](./installation/postgresql): οι βάσεις δεδομένων.
- [Αναβάθμιση](./installation/upgrading), [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./installation/backup-and-restore), [Απεγκατάσταση](./installation/uninstall).
