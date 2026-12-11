---
title: "contextindex backup"
description: "Επαληθευμένα αντίγραφα ασφαλείας των βάσεων δεδομένων SQLite κατά τη λειτουργία, του συνόλου κλειδιών και του database.json, το αρχείο καταγραφής περιεχομένων και ο έλεγχος αντιγράφου ασφαλείας με το backup verify."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Το `contextindex backup` δημιουργεί ένα **επαληθευμένο, συνεπές αντίγραφο** όσων χρειάζεται το ContextIndex για την ανάκτηση μιας εγκατάστασης: της βάσης δεδομένων διαχείρισης SQLite,
των βάσεων δεδομένων έργων SQLite, του συνόλου κλειδιών Data Protection και του `database.json`. Το `contextindex backup verify`
ελέγχει ένα τέτοιο αντίγραφο ασφαλείας αργότερα.

```text
contextindex backup [--output <dir>] [--management-only]
contextindex backup verify <backup-directory>
```

| Επιλογή | Προεπιλογή | Αποτέλεσμα |
|---|---|---|
| `--output <dir>` | `ContextIndex:Database:Migrations:BackupDirectory`, διαφορετικά `<data>/backups` | Ο φάκελος στον οποίο δημιουργείται ο φάκελος του αντιγράφου ασφαλείας. |
| `--management-only` | ανενεργό | Εξαιρεί τις βάσεις δεδομένων έργων SQLite (`<data>/projects/*.db`). Η βάση δεδομένων διαχείρισης, το `keys/` και το `database.json` εξακολουθούν να αντιγράφονται. |

Η εφαρμογή ιστού μπορεί να συνεχίσει να λειτουργεί: οι βάσεις δεδομένων αντιγράφονται κατά τη λειτουργία με το `VACUUM INTO` του SQLite, το οποίο εγγράφει ένα συνεπές στιγμιότυπο.

## Τι περιλαμβάνει ένα αντίγραφο ασφαλείας {#what-is-in-a-backup}

Έναν φάκελο `<timestamp>-manual` (για παράδειγμα `20261122T211956Z-manual`· ένα δεύτερο αντίγραφο ασφαλείας στο ίδιο δευτερόλεπτο λαμβάνει το επίθημα `-2`) με:

| Διαδρομή | Περιεχόμενο |
|---|---|
| `management/contextindex.db` | Η βάση δεδομένων διαχείρισης SQLite (χρήστες, δικαιώματα, έργα, ρυθμίσεις, έλεγχος, …). Δεν περιλαμβάνεται όταν χρησιμοποιείται το PostgreSQL. |
| `projects/*.db` | Οι βάσεις δεδομένων έργων SQLite (δεν περιλαμβάνονται με το `--management-only`). |
| `keys/` | Το σύνολο κλειδιών Data Protection. Αποκρυπτογραφεί το `database.json`, τους κωδικούς πρόσβασης των συνδέσεων και τα κλειδιά υπογραφής OAuth. |
| `database.json` | Η αποθηκευμένη επιλογή βάσης δεδομένων, εάν υπάρχει. |
| `manifest.json` | Η έκδοση μορφής, η ώρα, η έκδοση προϊόντος, η αιτία (`manual`), ο πάροχος, το αν περιλαμβάνεται η βάση δεδομένων διαχείρισης, οι εφαρμοσμένες μετεγκαταστάσεις και κάθε αρχείο με το SHA-256 και το μέγεθός του. Επίσης, οι σημειώσεις. |

Δεν περιλαμβάνονται: μοντέλα, πρόσθετα, Κατοπτρισμοί Git και αναφορές (μπορούν να ληφθούν ξανά ή να αναπαραχθούν), τα αρχεία καταγραφής (`<data>/logs`), καθώς και **βάσεις δεδομένων PostgreSQL**.

Τρόπος δημιουργίας: το αντίγραφο ασφαλείας εγγράφεται στο `<name>.partial`, με πρόσβαση μόνο για τον τρέχοντα χρήστη, και μετονομάζεται μόνο αφού επαληθευτεί κάθε αντίγραφο
(`PRAGMA integrity_check` και έλεγχος ότι το ιστορικό μετεγκαταστάσεων του αντιγράφου είναι ίδιο με εκείνο της βάσης δεδομένων). Έτσι, ένα αντίγραφο ασφαλείας του οποίου η δημιουργία διακόπηκε
δεν εκλαμβάνεται ποτέ ως ολοκληρωμένο. Πριν ξεκινήσει η διαδικασία, ελέγχεται ο ελεύθερος χώρος.

Έξοδος:

```text
Backup created and verified: /srv/contextindex/backups/20261122T211956Z-manual
  3 file(s); management database included: yes; SQLite project databases: 1
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

Ακολουθούν σημειώσεις από το αρχείο καταγραφής περιεχομένων ως γραμμές `note: …`:

| Σημείωση | Πότε |
|---|---|
| <span class="ci-msg">note: The PostgreSQL management database and PostgreSQL project databases are NOT included. Back them up with pg_dump.</span> | Η βάση δεδομένων διαχείρισης είναι PostgreSQL. |
| <span class="ci-msg">note: No key ring (keys/) existed.</span> | Δεν υπήρχε ακόμη φάκελος `keys/`. |

:::danger[Ένα αντίγραφο ασφαλείας είναι εξίσου ευαίσθητο με τον κατάλογο δεδομένων]

Το σύνολο κλειδιών αποκρυπτογραφεί αποθηκευμένα μυστικά. Διατηρείτε τα αντίγραφα ασφαλείας εξίσου προστατευμένα με τον ίδιο τον κατάλογο δεδομένων και πάντα μαζί με τα αντίγραφα
των βάσεων δεδομένων: μια βάση δεδομένων χωρίς το αντίστοιχο `keys/` δεν μπορεί να αποκρυπτογραφήσει το `database.json`, τους κωδικούς πρόσβασης των συνδέσεων ή τα κλειδιά OAuth. Τα αντίγραφα ασφαλείας
δεν διαγράφονται ποτέ αυτόματα· αφαιρέστε εσείς τα παλιά (`<data>/backups`, `<data>/projects/backups`).

:::

### Με το PostgreSQL {#with-postgresql}

Το ContextIndex δεν μπορεί να δημιουργήσει από μόνο του αντίγραφα ασφαλείας του PostgreSQL. Χρησιμοποιήστε το `pg_dump` (ή τα αντίγραφα ασφαλείας και την ανάκτηση σε συγκεκριμένη χρονική στιγμή της πλατφόρμας σας) για τη
βάση δεδομένων διαχείρισης και κάθε βάση δεδομένων έργου και εκτελέστε το `contextindex backup --management-only` για το `keys/` και το `database.json`:

```bash
pg_dump -Fc -f contextindex.dump contextindex
contextindex backup --management-only
```

## backup verify {#backup-verify}

Ελέγχει ένα αντίγραφο ασφαλείας σε σχέση με το αρχείο καταγραφής περιεχομένων του: ότι κάθε αρχείο υπάρχει και έχει το καταγεγραμμένο SHA-256, ότι κάθε αντίγραφο SQLite περνά τον έλεγχο
ακεραιότητας και ότι το αντίγραφο της βάσης δεδομένων διαχείρισης έχει το ιστορικό μετεγκαταστάσεων που έχει καταγραφεί στο αρχείο καταγραφής περιεχομένων. Λειτουργεί με την έκδοση που δημιούργησε το
αντίγραφο ασφαλείας και με νεότερες εκδόσεις, ώστε να μπορείτε να ελέγξετε ένα αντίγραφο ασφαλείας πριν το επαναφέρετε.

```text
Backup verified: 3 file(s), created 2026-11-22 21:19:56Z by ContextIndex 0.9.0 (manual).
```

| Μήνυμα | Κωδικός εξόδου | Αιτία |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex backup verify &lt;backup-directory&gt;</span> | `2` | Δεν δόθηκε φάκελος. |
| <span class="ci-msg">error: &lt;dir&gt; is not a ContextIndex backup (no manifest.json).</span> | `2` | Λανθασμένος φάκελος (καθορίστε τον ίδιο τον φάκελο του αντιγράφου ασφαλείας, όχι το `backups/`) ή ημιτελής φάκελος `.partial`. |
| <span class="ci-msg">error: The backup manifest is empty.</span> | `2` | Κατεστραμμένο αρχείο καταγραφής περιεχομένων. |
| <span class="ci-msg">error: The backup is incomplete: &lt;file&gt; is missing.</span> | `2` | Ένα αρχείο διαγράφηκε. |
| <span class="ci-msg">error: &lt;file&gt; was modified after the backup was made.</span> | `2` | Η τιμή κατακερματισμού διαφέρει. |
| <span class="ci-msg">error: The management database copy does not match the migration history recorded in the manifest.</span> | `2` | Το αντίγραφο της βάσης δεδομένων αντικαταστάθηκε ή καταστράφηκε. |

## Σφάλματα αντιγράφων ασφαλείας {#backup-errors}

| Μήνυμα | Λύση |
|---|---|
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | Ελευθερώστε χώρο ή χρησιμοποιήστε το `--output` σε άλλον δίσκο. |
| <span class="ci-msg">error: The backup copy does not contain the same migration history as the database.</span> | Δεν ήταν δυνατή η επαλήθευση του αντιγράφου· δεν διατηρήθηκε τίποτα. Εκτελέστε ξανά την εντολή· ελέγξτε τον δίσκο. |

## Παραδείγματα {#examples}

```bash
contextindex backup
contextindex backup --output /mnt/backup/contextindex
contextindex backup verify /mnt/backup/contextindex/20261122T211956Z-manual
```

PowerShell:

```powershell
contextindex backup --output E:\Backups\ContextIndex
contextindex backup verify E:\Backups\ContextIndex\20261122T211956Z-manual
```

Docker (το αντίγραφο ασφαλείας αποθηκεύεται στον τόμο δεδομένων):

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
```

Η επαναφορά γίνεται με αντιγραφή αρχείων, αφού διακοπούν όλες οι διεργασίες· τα βήματα βρίσκονται στη σελίδα [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](../installation/backup-and-restore.md).

## Σχετικές σελίδες {#related-pages}

- [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](../installation/backup-and-restore.md) και [Αναβάθμιση](../installation/upgrading.md).
- [contextindex migrate](./migrate.md): το αυτόματο αντίγραφο ασφαλείας πριν από την αναβάθμιση.
- [Ο κατάλογος δεδομένων](../administration/data-directory.md).
