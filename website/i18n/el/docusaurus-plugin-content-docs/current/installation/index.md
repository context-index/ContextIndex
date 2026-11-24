---
title: "Εγκατάσταση"
description: "Επιλέξτε πώς θα εγκαταστήσετε το ContextIndex: αρχείο έκδοσης ανά πλατφόρμα, Docker, SQLite ή PostgreSQL· τι εγκαθίσταται και πού."
---

Το ContextIndex εγκαθίσταται με την εξαγωγή ενός συμπιεσμένου αρχείου ή με την εκκίνηση ενός container. Δεν υπάρχει πρόγραμμα εγκατάστασης, καταχώριση στο μητρώο ή
αλλαγή σε όλο το σύστημα: το πρόγραμμα είναι ένας φάκελος και όλα όσα αποθηκεύει βρίσκονται στον **Κατάλογο δεδομένων** του.

## Επιλέξτε την εγκατάστασή σας {#choose-your-installation}

| Περίπτωση | Εγκατάσταση | Βάση δεδομένων | Τρόπος λειτουργίας |
|---|---|---|---|
| Ο προσωπικός σας υπολογιστής με Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) | Τοπικός |
| Ο προσωπικός σας σταθμός εργασίας με Linux | [Linux](./installation/linux) | SQLite | Τοπικός |
| Ένας Mac με Apple Silicon | [macOS](./installation/macos) | SQLite | Τοπικός |
| Μια γρήγορη δοκιμή ή τα container αποτελούν τη συνήθη πρακτική σας | [Docker](./installation/docker) | SQLite | Τοπικός |
| Ένας διακομιστής για μια ομάδα | [Linux](./installation/linux) με υπηρεσία systemd ή [Docker](./installation/docker) με το πρόσθετο αρχείο ρυθμίσεων PostgreSQL | [PostgreSQL με pgvector](./installation/postgresql) | [Κεντρικός](./administration/deployment-modes) |

Όλες οι εγκαταστάσεις έχουν τις ίδιες δυνατότητες. Η Επιτάχυνση GPU της τοπικής Συνομιλίας AI είναι διαθέσιμη μόνο στα συμπιεσμένα αρχεία έκδοσης για
Windows x64 και Linux x64 (δείτε [Απαιτήσεις συστήματος](./getting-started/system-requirements#gpu-optional)).

## Τι εγκαθίσταται και πού {#what-is-installed-where}

| Μέρος | Τοποθεσία | Αντικαθίσταται κατά την αναβάθμιση |
|---|---|---|
| Το πρόγραμμα: `web/` (σύστημα φιλοξενίας ιστού) και `cli/` (εργαλείο γραμμής εντολών και τοπικός διακομιστής MCP) | Ο φάκελος στον οποίο εξάγετε το συμπιεσμένο αρχείο ή η εικόνα του container | ναι: νέος φάκελος ανά έκδοση |
| Τα δεδομένα: βάσεις δεδομένων, συλλογή κλειδιών, μοντέλα, Κατοπτρισμοί Git, πρόσθετα, αντίγραφα ασφαλείας | Ο [Κατάλογος δεδομένων](./administration/data-directory) | όχι: παραμένουν και αναβαθμίζονται στην ίδια θέση |
| Βάσεις δεδομένων PostgreSQL (μόνο με την PostgreSQL) | Ο διακομιστής PostgreSQL σας | όχι: αναβαθμίζονται με την εντολή `contextindex migrate --confirm-backup` |

Ο προεπιλεγμένος κατάλογος δεδομένων:

| Πλατφόρμα | Κατάλογος δεδομένων |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, διαφορετικά `~/.local/share/contextindex` |
| Docker | `/data` μέσα στο container (ο τόμος `contextindex-data`) |

Η προεπιλογή εξαρτάται από τον **λογαριασμό χρήστη** που εκτελεί το ContextIndex. Για να χρησιμοποιήσετε άλλον φάκελο, ορίστε τη μεταβλητή περιβάλλοντος
`ContextIndex__DataDirectory` (ή `CONTEXTINDEX_DATA`) για το σύστημα φιλοξενίας ιστού **και** για το CLI και τον διακομιστή MCP ή περάστε το `--data <folder>`
στο CLI.

## Το συμπιεσμένο αρχείο έκδοσης {#the-release-archive}

Κάθε έκδοση περιλαμβάνει τα εξής αρχεία:

| Αρχείο | Περιεχόμενο |
|---|---|
| `contextindex-<version>-win-x64.zip` | Windows x64 |
| `contextindex-<version>-linux-x64.tar.gz` | Linux x64 (glibc) |
| `contextindex-<version>-linux-arm64.tar.gz` | Linux ARM64 |
| `contextindex-<version>-osx-arm64.tar.gz` | macOS σε Apple Silicon |
| `SHA256SUMS.txt` | Το άθροισμα ελέγχου SHA-256 κάθε αρχείου της έκδοσης |
| `SHA256SUMS.txt.sigstore.json` | Η υπογραφή Sigstore χωρίς κλειδί του `SHA256SUMS.txt` |
| `*.spdx.json` | Κατάλογοι συστατικών λογισμικού (SPDX 2.3) |
| `ContextIndex.Cli.<version>.nupkg`, `ContextIndex.Cli.<rid>.<version>.nupkg` | Το CLI ως εργαλείο .NET: ένα πακέτο παραπομπής και ένα πακέτο ανά πλατφόρμα (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`). Προαιρετικό, για συστήματα με το .NET 11 SDK· δείτε [Αναφορά CLI](../cli/index.md#net-tool) |
| `ContextIndex.Plugins.Sdk.<version>.nupkg` | Το SDK προσθέτων (μόνο για προγραμματιστές προσθέτων) |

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

Το `SHA256SUMS.txt` υπογράφεται χωρίς κλειδί με το Sigstore από τη διοχέτευση έκδοσης και κάθε αρχείο διαθέτει βεβαίωση προέλευσης build.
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
2. Εκκινήστε το σύστημα φιλοξενίας ιστού και ανοίξτε το `http://127.0.0.1:5184`.
3. Ολοκληρώστε την [αρχική ρύθμιση](./getting-started/first-run-setup): επιλέξτε τη βάση δεδομένων και δημιουργήστε τον διαχειριστή.
4. Προαιρετικά: λάβετε το μοντέλο ενσωματώσεων (Τεχνητή νοημοσύνη → Μοντέλα & ενσωματώσεις) για σημασιολογική αναζήτηση.
5. Προσθέστε έργα, ευρετηριάστε τα και συνδέστε τους πράκτορες προγραμματισμού σας ([Γρήγορη εκκίνηση](./getting-started/quick-start)).
6. Για μόνιμη χρήση: εκτελέστε το ContextIndex [ως υπηρεσία](./administration/running-as-a-service) (`contextindex service install` σε
   Windows και Linux) ή κατά τη σύνδεση και προγραμματίστε τη δημιουργία [αντιγράφων ασφαλείας](./installation/backup-and-restore).

## Σελίδες αυτής της ενότητας {#pages-of-this-section}

- [Windows](./installation/windows), [Linux](./installation/linux), [macOS](./installation/macos): το συμπιεσμένο αρχείο έκδοσης, η εκκίνηση, η εκτέλεση στο παρασκήνιο, το τείχος προστασίας,
  τα προγράμματα οδήγησης GPU.
- [Docker και Docker Compose](./installation/docker): η εικόνα, τα αρχεία Compose, οι μεταβλητές `.env`, το πρόσθετο αρχείο ρυθμίσεων PostgreSQL.
- [Επαλήθευση λήψης](./installation/verify-download): αθροίσματα ελέγχου, η υπογραφή χωρίς κλειδί, η προέλευση build, το SmartScreen και το Gatekeeper.
- [SQLite](./installation/sqlite) και [PostgreSQL με pgvector](./installation/postgresql): οι βάσεις δεδομένων.
- [Αναβάθμιση](./installation/upgrading), [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./installation/backup-and-restore), [Απεγκατάσταση](./installation/uninstall).
