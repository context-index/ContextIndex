---
title: "Δημιουργία αντιγράφων ασφαλείας και επαναφορά"
description: "Τι πρέπει να περιλαμβάνουν τα αντίγραφα ασφαλείας, contextindex backup και backup verify, εξαγωγές PostgreSQL, τόμοι Docker, προγραμματισμένα αντίγραφα ασφαλείας και επαναφορά στο ίδιο ή σε άλλο μηχάνημα."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Η γνώση του ContextIndex μπορεί πάντα να ανακατασκευαστεί από τις πηγές με νέα ευρετηρίαση. Αυτό που δεν μπορεί να ανακατασκευαστεί είναι οι **χρήστες, τα δικαιώματα,
τα κλειδιά API, οι ρυθμίσεις, οι ορισμοί έργων, το αρχείο ελέγχου** και τα **κλειδιά** που κρυπτογραφούν τους κωδικούς πρόσβασης. Δημιουργήστε αντίγραφα ασφαλείας τους.

## Τι να συμπεριλάβετε στα αντίγραφα ασφαλείας {#what-to-back-up}

| Μέρος | Τοποθεσία | Στο `contextindex backup` |
|---|---|---|
| Βάση δεδομένων διαχείρισης (χρήστες, δικαιώματα, έργα, ρυθμίσεις, έλεγχος, …) | SQLite `<data>/contextindex.db` ή βάση δεδομένων PostgreSQL | SQLite: **Ναι**. PostgreSQL: **Όχι**, χρησιμοποιήστε το `pg_dump` |
| Βάσεις δεδομένων γνώσης έργων | SQLite `<data>/projects/*.db` ή βάσεις δεδομένων PostgreSQL `ci_<project>_<hash>` | SQLite: **Ναι**. PostgreSQL: **Όχι** |
| Κλειδοθήκη | `<data>/keys/` | **Ναι**. Αποκρυπτογραφεί το `database.json`, τους αποθηκευμένους κωδικούς πρόσβασης βάσεων δεδομένων, τα κλειδιά υπογραφής OAuth και τα cookie σύνδεσης. |
| Επιλογή βάσης δεδομένων | `<data>/database.json` (κρυπτογραφημένη συμβολοσειρά σύνδεσης) | **Ναι** |
| Μοντέλα ενσωματώσεων και συνομιλίας | `<data>/models`, `<data>/chat-models` | Όχι: μπορούν να ληφθούν ξανά |
| Συνημμένα συνομιλίας | `<data>/chat-attachments` | Όχι: αντιγράψτε τον φάκελο οι ίδιοι αν πρέπει να τα κρατήσετε |
| Πρόσθετα, κατοπτρισμοί Git, αναφορές | `<data>/plugins`, `git-mirrors`, `reports` | Όχι: μπορούν να αναδημιουργηθούν |
| Δεδομένα προσθέτων (ρολόι άδειας χρήσης και άλλες τιμές προσθέτων· ένα δεύτερο αντίγραφο βρίσκεται στη βάση δεδομένων διαχείρισης) | `<data>/plugin-data` | Όχι |
| Αρχεία καταγραφής ([αποθήκη καταγραφών](../administration/observability#local-log-store)) | `<data>/logs` ή ο φάκελος που επιλέχθηκε στην Παρατηρησιμότητα | όχι: αντιγράψτε τα εσείς, αν πρέπει να τα κρατήσετε |
| Το πιστοποιητικό PFX της κλειδοθήκης, εάν έχετε ρυθμίσει κάποιο (Linux, macOS) | Όπου παραπέμπει το `ContextIndex:DataProtection:CertificatePath` | Όχι: φυλάξτε το μαζί με τα αντίγραφα ασφαλείας |
| Οι ρυθμίσεις παραμέτρων σας (μεταβλητές περιβάλλοντος, `appsettings.json`, `.env`) | Εκτός του καταλόγου δεδομένων | Όχι |

:::danger[Φυλάξτε την κλειδοθήκη μαζί με τις βάσεις δεδομένων]

Ένα αντίγραφο ασφαλείας χωρίς τον αντίστοιχο φάκελο `keys/` δεν μπορεί να αποκρυπτογραφήσει το `database.json`, τους αποθηκευμένους κωδικούς πρόσβασης βάσεων δεδομένων ή τα κλειδιά OAuth. Ένα αντίγραφο ασφαλείας
**με** την κλειδοθήκη είναι εξίσου ευαίσθητο με τον ίδιο τον κατάλογο δεδομένων: αποθηκεύστε το κρυπτογραφημένο και με περιορισμένη πρόσβαση. Τα αντίγραφα ασφαλείας δεν περιλαμβάνονται ποτέ
στα πακέτα διαγνωστικών.

:::

## `contextindex backup` {#contextindex-backup}

```bash
contextindex backup [--output <folder>] [--management-only]
```

Δημιουργεί ένα **συνεπές αντίγραφο κατά τη λειτουργία**: ο web host μπορεί να συνεχίσει να εκτελείται. Οι βάσεις δεδομένων SQLite αντιγράφονται με το `VACUUM INTO` (καθαρό αντίγραφο μιας
βάσης δεδομένων που χρησιμοποιείται), η κλειδοθήκη και το `database.json` αντιγράφονται και κάθε αρχείο καταγράφεται με την τιμή SHA-256 και το μέγεθός του στο `manifest.json`,
μαζί με την έκδοση του προϊόντος, τις εφαρμοσμένες μετεγκαταστάσεις και σημειώσεις όπως *Οι βάσεις δεδομένων PostgreSQL ΔΕΝ περιλαμβάνονται*. Το αντίγραφο ασφαλείας
εγγράφεται ως `<name>.partial` και μετονομάζεται μόνο αφού επαληθευτεί.

```text
$ contextindex backup
Backup created and verified: /home/me/.local/share/contextindex/backups/20261122T081500Z-manual
  14 file(s); management database included: yes; SQLite project databases: 6
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

| Επιλογή | Αποτέλεσμα |
|---|---|
| `--output <folder>` | Η τοποθεσία όπου δημιουργείται ο φάκελος του αντιγράφου ασφαλείας. Προεπιλογή: `<data>/backups` (ή `ContextIndex:Database:Migrations:BackupDirectory`). |
| `--management-only` | Μόνο η βάση δεδομένων διαχείρισης, η κλειδοθήκη και το `database.json`, χωρίς βάσεις δεδομένων έργων. Με PostgreSQL: η κλειδοθήκη και το `database.json`, με τη σημείωση ότι τα δεδομένα PostgreSQL δεν περιλαμβάνονται. |

Ένας φάκελος αντιγράφου ασφαλείας έχει την εξής μορφή:

```text
20261122T081500Z-manual/
├── management/contextindex.db
├── projects/<project-id>-<hash>.db   (one per SQLite project database)
├── keys/
├── database.json                      (if present)
└── manifest.json
```

Τα αντίγραφα ασφαλείας πριν από μια αναβάθμιση δημιουργούνται αυτόματα και ονομάζονται `<timestamp>-pre-upgrade-<version>`. Τα αντίγραφα ασφαλείας **δεν διαγράφονται ποτέ
αυτόματα**: αφαιρέστε εσείς τα παλιά από τα `<data>/backups` και `<data>/projects/backups`.

Εκτελέστε το CLI με τον **ίδιο κατάλογο δεδομένων και τον ίδιο λογαριασμό** με τον web host (δείτε [Linux](./linux#3-install-as-a-server-systemd-system-service)
και [Windows](./windows#run-as-a-windows-service))· διαφορετικά δημιουργεί αντίγραφο ασφαλείας ενός άλλου, ενδεχομένως κενού, καταλόγου δεδομένων.

### Επαλήθευση αντιγράφου ασφαλείας {#verify-a-backup}

```bash
contextindex backup verify <backup-folder>
# Backup verified: 14 file(s), created 2026-11-22 08:15:00Z by ContextIndex <version> (manual).
```

Ελέγχει κάθε τιμή κατακερματισμού, την ακεραιότητα των αρχείων SQLite και το καταγεγραμμένο ιστορικό μετεγκαταστάσεων. Επαληθεύστε τα αντίγραφα αφού τα μεταφέρετε σε
άλλο μέσο αποθήκευσης.

### Προγραμματισμένα αντίγραφα ασφαλείας {#scheduled-backups}

**Linux (cron, ως ο χρήστης της υπηρεσίας):**

```bash
# /etc/cron.d/contextindex-backup: every night at 02:30
30 2 * * * contextindex env ContextIndex__DataDirectory=/var/lib/contextindex /opt/contextindex/current/cli/contextindex backup --output /srv/backups/contextindex
```

**Windows (Χρονοδιάγραμμα εργασιών, ως ο χρήστης που εκτελεί το ContextIndex):**

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe"
$action  = New-ScheduledTaskAction -Execute $cli -Argument 'backup --output C:\Backups\ContextIndex'
$trigger = New-ScheduledTaskTrigger -Daily -At 2:30am
Register-ScheduledTask -TaskName 'ContextIndex backup' -Action $action -Trigger $trigger
```

Διαγράψτε τους παλιούς φακέλους αντιγράφων ασφαλείας σύμφωνα με τη συνήθη πολιτική διατήρησής σας και αντιγράψτε τους σε άλλο μηχάνημα ή μέσο.

## PostgreSQL {#postgresql}

Το ContextIndex δεν δημιουργεί αντίγραφα ασφαλείας βάσεων δεδομένων PostgreSQL. Δημιουργήστε αντίγραφα ασφαλείας της βάσης δεδομένων διαχείρισης **και κάθε βάσης δεδομένων έργου** με το `pg_dump` ή
χρησιμοποιήστε τα αντίγραφα ασφαλείας της πλατφόρμας σας ή την ανάκτηση σε συγκεκριμένη χρονική στιγμή:

```bash
# the databases of this installation
psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
# one dump per database (custom format)
for db in $(psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"); do
  pg_dump -U contextindex -Fc -f "$db.dump" "$db"
done
# and the key ring and database.json of the data directory
contextindex backup --management-only
```

Τα ονόματα των βάσεων δεδομένων έργων παρατίθενται επίσης στην ενότητα Διαχείριση → Συνδέσεις βάσεων δεδομένων → Βάσεις δεδομένων έργων.

## Docker {#docker}

**SQLite** (`compose.release.yaml`): το αντίγραφο ασφαλείας εγγράφεται στον τόμο δεδομένων· αντιγράψτε το εκτός του τόμου:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
docker compose -f compose.release.yaml cp contextindex:/data/backups ./contextindex-backups
```

**Αρχείο επικάλυψης PostgreSQL:** εξαγάγετε τις βάσεις δεδομένων από το κοντέινερ `postgres` (ο υπερχρήστης είναι `postgres` στους τόμους που δημιουργήθηκαν με τα
τρέχοντα αρχεία και `contextindex` στους παλαιότερους) και δημιουργήστε αντίγραφο ασφαλείας της κλειδοθήκης του τόμου δεδομένων:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex.dump    # and every ci_* database
docker compose $F exec contextindex contextindex backup --management-only
docker compose $F cp contextindex:/data/backups ./contextindex-backups
```

**Ολόκληροι τόμοι** (για παράδειγμα πριν από μια αλλαγή με υψηλό κίνδυνο), με τα κοντέινερ σταματημένα:

```bash
docker compose -f compose.release.yaml stop
docker run --rm -v <project>_contextindex-data:/data -v "$PWD":/backup alpine tar -czf /backup/contextindex-data.tgz -C /data .
docker compose -f compose.release.yaml start
```

Το `docker volume ls` εμφανίζει τα ακριβή ονόματα των τόμων (το Compose προσθέτει ως πρόθεμα το όνομα του έργου, συνήθως το όνομα του φακέλου).

## Επαναφορά {#restore}

### Στο ίδιο μηχάνημα (SQLite) {#on-the-same-machine-sqlite}

1. Σταματήστε κάθε διεργασία ContextIndex (τον web host, το CLI, τους διακομιστές MCP των πρακτόρων προγραμματισμού σας).
2. Επαληθεύστε το αντίγραφο ασφαλείας: `contextindex backup verify <backup-folder>`.
3. Αντιγράψτε τα αρχεία πίσω στην αρχική τους θέση και αφαιρέστε τα παλιά αρχεία WAL:

   ```bash
   cp <backup-folder>/management/contextindex.db <data>/contextindex.db
   rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
   cp <backup-folder>/projects/*.db <data>/projects/          # remove their -wal and -shm files in <data>/projects as well
   cp -r <backup-folder>/keys/. <data>/keys/
   cp <backup-folder>/database.json <data>/                    # if present
   ```

4. Εκκινήστε την **ίδια έκδοση** που δημιούργησε το αντίγραφο ασφαλείας (ή μια νεότερη· μια παλαιότερη έκδοση αρνείται να χρησιμοποιήσει νεότερη βάση δεδομένων).

Οι αλλαγές που έγιναν μετά το αντίγραφο ασφαλείας χάνονται. Τα έργα που έχουν αλλάξει έκτοτε ενημερώνονται κατά την επόμενη εκτέλεση ευρετηρίασής τους.

### PostgreSQL {#postgresql-restore}

Σταματήστε κάθε διεργασία και, στη συνέχεια, επαναφέρετε κάθε εξαγωγή, για παράδειγμα:

```bash
pg_restore -U contextindex --clean --if-exists -d contextindex contextindex.dump
pg_restore -U contextindex --clean --if-exists -d ci_orders_3f2a9c1b07 ci_orders_3f2a9c1b07.dump
```

Για μια βάση δεδομένων που δεν υπάρχει πλέον, δημιουργήστε την πρώτα, με κάτοχο τον χρήστη παροχής:
`createdb -U contextindex ci_orders_3f2a9c1b07` (το pgvector προέρχεται από το `template1`). Επαναφέρετε τα `keys/` και `database.json` από το
αντίγραφο ασφαλείας `--management-only`, εάν χρειάζεται, και, στη συνέχεια, εκκινήστε το ContextIndex.

### Σε άλλο μηχάνημα {#restore-on-another-machine}

1. Εγκαταστήστε την ίδια έκδοση του ContextIndex (ή μια νεότερη).
2. Επαναφέρετε τον κατάλογο δεδομένων όπως περιγράφεται παραπάνω, στον κατάλογο δεδομένων του νέου μηχανήματος (ή ορίστε το `ContextIndex__DataDirectory` στον φάκελο που
   επαναφέρατε).
3. Επαναφέρετε τις ρυθμίσεις παραμέτρων σας (μεταβλητές περιβάλλοντος, `.env`) και, σε Linux και macOS, το πιστοποιητικό PFX της κλειδοθήκης.
4. Ελέγξτε τους **φακέλους πηγών**: οι διαδρομές τους αποθηκεύονται όπως ήταν στο παλιό μηχάνημα. Εάν οι πηγές βρίσκονται πλέον αλλού, αλλάξτε τις
   διαδρομές των φακέλων στα έργα (μόνο διαχειριστές) και, στη συνέχεια, κάντε ευρετηρίαση.

:::warning[Windows: η κλειδοθήκη ανήκει στον λογαριασμό]

Στα Windows η κλειδοθήκη προστατεύεται με το DPAPI για τον λογαριασμό χρήστη που εκτελεί το ContextIndex. Σε άλλο μηχάνημα ή με άλλον
λογαριασμό δεν μπορεί να αποκρυπτογραφηθεί: όλοι πρέπει να συνδεθούν ξανά και δεν μπορούν να διαβαστούν οι αποθηκευμένοι κωδικοί πρόσβασης βάσεων δεδομένων και ένα κρυπτογραφημένο `database.json` (μια
βάση δεδομένων διαχείρισης PostgreSQL που επιλέχθηκε κατά τη ρύθμιση). Στη συνέχεια, εισαγάγετε ξανά τη σύνδεση PostgreSQL (ή ορίστε τη μέσω
ρυθμίσεων παραμέτρων) και αποθηκεύστε ξανά τον κωδικό πρόσβασης στην ενότητα Συνδέσεις βάσεων δεδομένων. Σε Linux και macOS, χρησιμοποιήστε ένα πιστοποιητικό PFX
(`ContextIndex:DataProtection:CertificatePath`) για να καταστήσετε την κλειδοθήκη φορητή και κρυπτογραφημένη.

:::

## Δοκιμάστε τα αντίγραφα ασφαλείας σας {#test-your-backups}

Επαναφέρετε κατά διαστήματα ένα αντίγραφο ασφαλείας σε ένα δοκιμαστικό μηχάνημα (ή σε έναν προσωρινό κατάλογο δεδομένων με το `--data`) και συνδεθείτε. Ένα αντίγραφο ασφαλείας που δεν έχει
επαναφερθεί ποτέ είναι μια ελπίδα, όχι ένα αντίγραφο ασφαλείας.

```bash
contextindex info --data /tmp/ci-restore-test     # after copying a backup into /tmp/ci-restore-test
```

## Σχετικές σελίδες {#related-pages}

- [Αναβάθμιση](./upgrading)
- [contextindex backup](../cli/backup)
- [Ο κατάλογος δεδομένων](../administration/data-directory)
- [Απεγκατάσταση](./uninstall)
