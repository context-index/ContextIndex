---
title: "Απεγκατάσταση"
description: "Αφαιρέστε το ContextIndex: διακόψτε τη λειτουργία του, αφαιρέστε το πρόγραμμα και αποφασίστε τι θα γίνει με τον κατάλογο δεδομένων, τα μοντέλα, τα αντίγραφα ασφαλείας, τις βάσεις δεδομένων PostgreSQL και τους τόμους Docker."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Η απεγκατάσταση του ContextIndex αποτελείται από δύο ανεξάρτητα μέρη: την αφαίρεση του **προγράμματος** (ενός φακέλου ή ενός κοντέινερ) και, αν θέλετε, την αφαίρεση των
**δεδομένων** (του καταλόγου δεδομένων, των βάσεων δεδομένων PostgreSQL, των τόμων Docker). Το πρόγραμμα μπορεί να αφαιρεθεί οποιαδήποτε στιγμή χωρίς απώλεια δεδομένων: μια
μεταγενέστερη εγκατάσταση με τον ίδιο κατάλογο δεδομένων συνεχίζει από εκεί που σταματήσατε. **Οι φάκελοι πηγών σας δεν τροποποιούνται ποτέ**: το ContextIndex
τους διάβαζε μόνο.

:::tip[Δημιουργήστε πρώτα αντίγραφο ασφαλείας αν ενδέχεται να επιστρέψετε]

Η εντολή `contextindex backup` αποθηκεύει τους χρήστες, τις ρυθμίσεις, τα έργα και την κλειδοθήκη. Δείτε τη σελίδα [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./backup-and-restore).

:::

## 1. Διακόψτε τη λειτουργία του ContextIndex {#1-stop-contextindex}

| Εγκατάσταση | Διακοπή λειτουργίας και κατάργηση της αυτόματης εκκίνησης |
|---|---|
| Χειροκίνητη εκκίνηση | Κλείστε το παράθυρο της κονσόλας ή πατήστε <kbd>Ctrl</kbd>+<kbd>C</kbd>. |
| Προγραμματισμένη εργασία Windows | `Stop-ScheduledTask ContextIndex; Unregister-ScheduledTask ContextIndex -Confirm:$false` (και `'ContextIndex backup'` αν την έχετε δημιουργήσει) |
| Υπηρεσία Windows | `contextindex service uninstall` σε τερματικό με αυξημένα δικαιώματα (διακόπτει και αφαιρεί την υπηρεσία· ο κατάλογος δεδομένων `C:\ProgramData\ContextIndex` διατηρείται). Για υπηρεσία που ρυθμίστηκε με πρόγραμμα περιτύλιξης: αφαιρέστε την με τα εργαλεία του προγράμματος περιτύλιξης. |
| Υπηρεσία χρήστη Linux | `systemctl --user disable --now contextindex; rm ~/.config/systemd/user/contextindex.service` |
| Υπηρεσία συστήματος Linux | `sudo contextindex service uninstall`, ή χειροκίνητα `sudo systemctl disable --now contextindex; sudo rm /etc/systemd/system/contextindex.service; sudo systemctl daemon-reload`. Ο χρήστης υπηρεσίας `contextindex` και ο κατάλογος `/var/lib/contextindex` παραμένουν: εκτελέστε `sudo userdel contextindex` και διαγράψτε τον κατάλογο δεδομένων όπως περιγράφεται παρακάτω. |
| Πράκτορας εκκίνησης macOS | `launchctl bootout gui/$(id -u)/org.contextindex.web; rm ~/Library/LaunchAgents/org.contextindex.web.plist` |
| Δαίμονας launchd macOS | `sudo contextindex service uninstall`, ή χειροκίνητα `sudo launchctl bootout system/local.contextindex; sudo rm /Library/LaunchDaemons/local.contextindex.plist`. Ο χρήστης υπηρεσίας `_contextindex`, ο κατάλογος `/Library/Application Support/ContextIndex` και ο κατάλογος `/Library/Logs/ContextIndex` παραμένουν: εκτελέστε `sudo dscl . -delete /Users/_contextindex; sudo dscl . -delete /Groups/_contextindex` και διαγράψτε τον κατάλογο δεδομένων όπως περιγράφεται παρακάτω. |
| Docker | `docker compose -f compose.release.yaml down` (προσθέστε το αρχείο επικάλυψης του PostgreSQL αν το χρησιμοποιείτε) |

Αφαιρέστε επίσης το ContextIndex από τη διαμόρφωση MCP των πρακτόρων προγραμματισμού σας (για το Claude Code: `claude mcp remove contextindex`), διαφορετικά θα
προσπαθούν να εκκινήσουν το `contextindex mcp`.

## 2. Αφαιρέστε το πρόγραμμα {#2-remove-the-program}

Διαγράψτε τον φάκελο στον οποίο αποσυμπιέσατε το συμπιεσμένο αρχείο (όλες τις εκδόσεις):

| Πλατφόρμα | Συνήθης φάκελος |
|---|---|
| Windows | `%LOCALAPPDATA%\Programs\ContextIndex\` |
| Linux | `~/.local/opt/contextindex-<version>-<platform>/`, ή `/opt/contextindex/` για διακομιστή |
| macOS | `~/Applications/ContextIndex/` |

Στη συνέχεια αφαιρέστε ό,τι προσθέσατε για αυτό: την καταχώριση του φακέλου `cli` στη μεταβλητή `PATH` (Windows: *Επεξεργασία μεταβλητών περιβάλλοντος για τον λογαριασμό σας*), τον
συμβολικό σύνδεσμο `~/.local/bin/contextindex`, τις μεταβλητές περιβάλλοντος `ContextIndex__*`, τον κατάλογο `/etc/contextindex/` και τον χρήστη υπηρεσίας
(`sudo userdel contextindex`) σε διακομιστή.

Το ContextIndex δεν γράφει καταχωρίσεις στο μητρώο, δεν εγκαθιστά προγράμματα οδήγησης και δεν προσθέτει υπηρεσίες συστήματος από μόνο του. Docker: αφαιρέστε την εικόνα με
`docker image rm ghcr.io/context-index/contextindex:<version>`.

## 3. Αφαιρέστε τα δεδομένα (προαιρετικό) {#3-remove-the-data-optional}

:::danger[Αυτή η ενέργεια δεν μπορεί να αναιρεθεί]

Η αφαίρεση του καταλόγου δεδομένων διαγράφει όλους τους χρήστες, τα κλειδιά API, τις ρυθμίσεις, τα έργα, τα ευρετήρια, τα μοντέλα που έχουν ληφθεί και τα **αντίγραφα ασφαλείας** που είναι αποθηκευμένα σε
αυτόν, καθώς και την κλειδοθήκη που τα αποκρυπτογραφεί. Τα αντίγραφα ασφαλείας που είναι αποθηκευμένα αλλού δεν μπορούν να αποκρυπτογραφηθούν χωρίς αντίγραφο αυτής της κλειδοθήκης.

:::

### Ο κατάλογος δεδομένων {#the-data-directory}

| Πλατφόρμα | Προεπιλεγμένος κατάλογος δεδομένων |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex` ή `~/.local/share/contextindex` (`/var/lib/contextindex` για τη διάταξη διακομιστή) |
| Αλλού | Όπου παρέπεμπε η μεταβλητή `ContextIndex__DataDirectory` ή `CONTEXTINDEX_DATA` |

Η εντολή `contextindex info` εμφανίζει τον κατάλογο δεδομένων πριν αφαιρέσετε το πρόγραμμα. Τι περιέχει:

| Φάκελος ή αρχείο | Περιεχόμενο | Μέγεθος |
|---|---|---|
| `contextindex.db` (+ `-wal`, `-shm`) | Βάση δεδομένων διαχείρισης (SQLite) | μικρό έως μεσαίο |
| `projects/` | Βάσεις έργων SQLite και τα αντίγραφά τους πριν από την αναβάθμιση | το μεγαλύτερο μέρος: έως αρκετά GB ανά μεγάλο έργο |
| `models/`, `chat-models/` | Μοντέλα ενσωματώσεων (135 MB έως 2,4 GB το καθένα) και μοντέλα συνομιλίας (0,5 έως 4,7 GB το καθένα) | μεγάλο |
| `backups/` | Αντίγραφα ασφαλείας από το `contextindex backup` και πριν από αναβαθμίσεις | ένα αντίγραφο των βάσεων δεδομένων το καθένα |
| `keys/`, `database.json` | Κλειδοθήκη και επιλογή βάσης δεδομένων | πολύ μικρό |
| `logs/` | Η [αποθήκη καταγραφών](../administration/observability#local-log-store): αρχείο καταγραφής εφαρμογής και ασφαλείας | μεγαλώνει εκτός αν οριστούν όρια |
| `git-mirrors/`, `plugins/`, `plugin-data/`, `plugin-native/`, `reports/`, `updates/`, `certificates/`, `locks/` | Κατοπτρικά αντίγραφα απομακρυσμένων αποθετηρίων, πρόσθετα, αναφορές, συμπιεσμένα αρχεία ενημερώσεων που έχουν ληφθεί, πιστοποιητικά, αρχεία κλειδώματος | ποικίλλει |

Ορισμένες τοποθεσίες μπορούν να ρυθμιστούν εκτός του καταλόγου δεδομένων· ελέγξτε τη διαμόρφωσή σας για τα `ContextIndex:Chat:ModelsDirectory`,
`ContextIndex:Storage:SqliteDirectory`, `ContextIndex:Database:Migrations:BackupDirectory`, `ContextIndex:Updates:DownloadDirectory` και
`ContextIndex:Plugins:Directory`.

```powershell
# Windows
Remove-Item -Recurse -Force "$env:LOCALAPPDATA\ContextIndex"
```

```bash
# Linux (personal installation) / macOS
rm -rf ~/.local/share/contextindex
rm -rf ~/Library/Application\ Support/ContextIndex
```

**Μόνο τα μοντέλα:** για να ελευθερώσετε χώρο διατηρώντας όλα τα υπόλοιπα, διαγράψτε τα μοντέλα από τις σελίδες Τεχνητή νοημοσύνη → Μοντέλα & ενσωματώσεις και Τεχνητή νοημοσύνη → Τοπικά μοντέλα AI
(ή με `contextindex models delete <model>`)· μπορείτε να τα λάβετε ξανά.

### Βάσεις δεδομένων PostgreSQL {#postgresql-databases}

Με το PostgreSQL, τα δεδομένα βρίσκονται στον διακομιστή, όχι στον κατάλογο δεδομένων. Εμφανίστε τη λίστα των βάσεων δεδομένων αυτής της εγκατάστασης:

```sql
SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%';
```

Το `contextindex` είναι το προεπιλεγμένο όνομα της βάσης δεδομένων διαχείρισης (το δικό σας ενδέχεται να διαφέρει)· οι `ci_<project>_<hash>` είναι οι βάσεις δεδομένων των έργων,
συμπεριλαμβανομένων των βάσεων δεδομένων διαγραμμένων έργων, τις οποίες το ContextIndex διατηρεί μέχρι να τις αφαιρέσει ένας διαχειριστής. Διαγράψτε τις ως υπερχρήστης ή
ως ιδιοκτήτης τους, καθώς και τους ρόλους αν δεν τους χρησιμοποιεί κανείς άλλος:

```sql
DROP DATABASE "ci_orders_3f2a9c1b07";     -- once per project database
DROP DATABASE contextindex;
DROP ROLE contextindex_runtime;           -- if you created a runtime role
DROP ROLE contextindex;
```

Ελέγξτε πρώτα ότι οι βάσεις δεδομένων `ci_` ανήκουν σε αυτή την εγκατάσταση: πολλές εγκαταστάσεις μπορούν να μοιράζονται έναν διακομιστή.

### Τόμοι Docker {#docker-volumes}

```bash
docker compose -f compose.release.yaml down --volumes                                         # SQLite: data and models
docker compose -f compose.release.yaml -f compose.release.postgres.yaml down --volumes        # also the PostgreSQL volume
```

Η επιλογή `--volumes` αφαιρεί τους επώνυμους τόμους του έργου Compose (`contextindex-data`, `contextindex-models`, `contextindex-postgres`).
Χωρίς αυτήν, η εντολή `down` τους διατηρεί και μια μεταγενέστερη εντολή `up` συνεχίζει με τα ίδια δεδομένα.

## Άλλα ίχνη {#other-traces}

| Τι | Πού | Αφαίρεση |
|---|---|---|
| Τα cookie του προγράμματος περιήγησης και οι αποθηκευμένες ρυθμίσεις για το `127.0.0.1:5184` | Το πρόγραμμα περιήγησής σας | Διαγράψτε τα δεδομένα του ιστοτόπου στο πρόγραμμα περιήγησης, αν θέλετε. |
| Διαμόρφωση πελάτη MCP | `.mcp.json`, `.vscode/mcp.json`, `.cursor/mcp.json`, `claude_desktop_config.json`, ρυθμίσεις του Claude Code | Αφαιρέστε την καταχώριση `contextindex`. |
| Κλειδιά API και tokens OAuth που δόθηκαν σε πράκτορες σε άλλα συστήματα | Η διαμόρφωσή τους | Αφαιρέστε τα· χωρίς τον διακομιστή, ούτως ή άλλως δεν λειτουργούν πλέον. |
| Αρχεία καταγραφής | `<data>/logs/` (αφαιρείται με τον κατάλογο δεδομένων, εκτός αν επιλέχθηκε άλλος φάκελος), η κονσόλα, το journal του systemd, το `~/Library/Logs/ContextIndex.log` (αν το έχετε ρυθμίσει), το αρχείο καταγραφής του Docker | Διαγράψτε το αρχείο καταγραφής αν έχετε δημιουργήσει κάποιο. |

## Σχετικές σελίδες {#related-pages}

- [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./backup-and-restore)
- [Ο κατάλογος δεδομένων](../administration/data-directory)
