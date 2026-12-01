---
title: "contextindex migrate"
description: "Εμφάνιση και εφαρμογή μετεγκαταστάσεων σχήματος της βάσης δεδομένων διαχείρισης και των βάσεων δεδομένων έργων: κατάσταση, αντίγραφο ασφαλείας πριν από την αναβάθμιση, --confirm-backup για το PostgreSQL και όλα τα μηνύματα."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Η `contextindex migrate` είναι η ρητή εντολή αναβάθμισης του διαχειριστή. Προσαρμόζει τη **βάση δεδομένων διαχείρισης** και κάθε ενεργή
**βάση δεδομένων έργου** στο σχήμα αυτής της έκδοσης του ContextIndex. Η `contextindex migrate status` εμφανίζει μόνο πληροφορίες και δεν αλλάζει τίποτα.

```text
contextindex migrate status
contextindex migrate [--confirm-backup] [--skip-backup]
```

| Επιλογή | Αποτέλεσμα |
|---|---|
| `status` (ή `--status`) | Εμφάνιση της κατάστασης του σχήματος χωρίς καμία αλλαγή. |
| `--confirm-backup` | PostgreSQL: επιβεβαιώνετε ότι δημιουργήθηκαν αντίγραφα ασφαλείας της βάσης δεδομένων διαχείρισης και κάθε βάσης δεδομένων έργου PostgreSQL (`pg_dump -Fc`). Απαιτείται για την αναβάθμιση μιας υπάρχουσας βάσης δεδομένων PostgreSQL. |
| `--skip-backup` | SQLite: αναβάθμιση της βάσης δεδομένων διαχείρισης **χωρίς** το επαληθευμένο αντίγραφο ασφαλείας πριν από την αναβάθμιση. Δεν συνιστάται. |

## Ποιος αλλάζει το σχήμα {#who-changes-the-schema}

Μόνο δύο διεργασίες αλλάζουν ποτέ ένα σχήμα: η **εφαρμογή ιστού** (σύμφωνα με το `ContextIndex:Database:Migrations:AutomaticUpgrade`) και
η **`contextindex migrate`**.

| Διεργασία | Νέα, κενή βάση δεδομένων | Υπάρχουσα βάση δεδομένων, παλαιότερο σχήμα | Βάση δεδομένων από νεότερη έκδοση |
|---|---|---|---|
| Εφαρμογή ιστού, `AutomaticUpgrade=Safe` (προεπιλογή) | δημιουργείται | SQLite: αναβαθμίζεται μετά από επαληθευμένο αντίγραφο ασφαλείας. PostgreSQL: απορρίπτεται με οδηγίες | απορρίπτεται |
| Εφαρμογή ιστού, `AutomaticUpgrade=Always` | δημιουργείται | αναβαθμίζεται· PostgreSQL χωρίς αντίγραφο ασφαλείας από το ContextIndex (καταγράφεται) | απορρίπτεται |
| Εφαρμογή ιστού, `AutomaticUpgrade=Never` | απορρίπτεται | απορρίπτεται | απορρίπτεται |
| `contextindex migrate` | δημιουργείται | SQLite: αναβαθμίζεται μετά από επαληθευμένο αντίγραφο ασφαλείας (`--skip-backup` για παράλειψη). PostgreSQL: απαιτείται `--confirm-backup` | απορρίπτεται |
| Άλλες εντολές CLI | δημιουργείται | απορρίπτεται: εκτελέστε `contextindex migrate` | απορρίπτεται |
| `contextindex mcp` | απορρίπτεται | απορρίπτεται | απορρίπτεται |

Χρησιμοποιήστε τη `migrate` όταν η εφαρμογή ιστού δεν επιτρέπεται να εκτελέσει μόνη της την αναβάθμιση: PostgreSQL με την προεπιλεγμένη τιμή `Safe`, εγκαταστάσεις με
`AutomaticUpgrade=Never` και κεντρικές αναπτύξεις όπου η μετεγκατάσταση εκτελείται μία φορά, ως ξεχωριστό βήμα, πριν από την εκκίνηση των νέων web host.

## migrate status {#migrate-status}

```text
ContextIndex 0.9.0
Management database (Sqlite): up to date
  applied migrations: 20, latest known: 20261122170304_UsageBuckets
Project databases: 1 active, knowledge schema version of this build: 1
```

| Γραμμή | Σημασία |
|---|---|
| `Management database (<provider>): …` | `up to date`, `upgrade required`, `new (not initialized)` ή `NEWER than this version`. |
| `applied migrations: n, latest known: <id>` | Πόσες μετεγκαταστάσεις έχουν εφαρμοστεί στη βάση δεδομένων και ποια είναι η νεότερη μετεγκατάσταση που γνωρίζει αυτή η έκδοση. |
| `pending: …` | Μετεγκαταστάσεις που θα εφάρμοζε αυτή η έκδοση. |
| `unknown (from a newer version): …` | Μετεγκαταστάσεις που εφάρμοσε μια νεότερη έκδοση του ContextIndex. Αυτή η έκδοση απορρίπτει τη βάση δεδομένων. |
| `Project databases: n active, knowledge schema version of this build: v` | Εμφανίζεται όταν η βάση δεδομένων διαχείρισης είναι ενημερωμένη. Από κάτω εμφανίζεται κάθε βάση δεδομένων έργου της οποίας η καταγεγραμμένη έκδοση σχήματος γνώσης διαφέρει: `<project> (<provider>): recorded schema version <v>`. |

Κωδικός εξόδου: `0` ή **`2`** όταν η βάση δεδομένων προέρχεται από νεότερη έκδοση, ώστε ένα σενάριο ανάπτυξης να μπορεί να σταματήσει πριν εκκινήσει μια παλιά
έκδοση με μια νέα βάση δεδομένων.

## migrate {#migrate}

Τι κάνει μια εκτέλεση:

1. **Ελέγχει** το σχήμα: εφαρμοσμένες, εκκρεμείς και άγνωστες μετεγκαταστάσεις. Οι άγνωστες μετεγκαταστάσεις διακόπτουν την εκτέλεση: δεν επιχειρείται ποτέ υποβάθμιση.
2. Αποκτά το **κλείδωμα σχήματος**: στο SQLite, ένα αποκλειστικό αρχείο κλειδώματος `<database file>.schema.lock`· στο PostgreSQL, ένα συμβουλευτικό κλείδωμα συνεδρίας. Αν μια άλλη
   διεργασία αλλάζει ταυτόχρονα το σχήμα, αναμένει την ολοκλήρωσή της έως και `ContextIndex:Database:Migrations:LockTimeoutSeconds`
   (προεπιλογή `120`)· στη συνέχεια, το σχήμα είναι συνήθως ενημερωμένο και δεν απομένει καμία ενέργεια.
3. **SQLite: δημιουργεί ένα επαληθευμένο αντίγραφο ασφαλείας** της βάσης δεδομένων διαχείρισης, του `keys/` και του `database.json` στο
   `<backups>/<timestamp>-pre-upgrade-<version>/`, εκτός αν έχει οριστεί `--skip-backup`. Χωρίς επαληθευμένο αντίγραφο ασφαλείας, η αναβάθμιση δεν εκτελείται (ούτε
   όταν ο δίσκος είναι υπερβολικά γεμάτος· το μήνυμα αναφέρει πόσος χώρος απαιτείται). Το **PostgreSQL** απαιτεί αντ' αυτού `--confirm-backup`.
4. Αφαιρεί ένα **παρωχημένο κλείδωμα μετεγκατάστασης EF Core** που άφησε πίσω της μια αναβάθμιση που διακόπηκε (είναι ασφαλές, επειδή το βήμα 2 αποδεικνύει ότι δεν
   εκτελείται άλλη μετεγκατάσταση).
5. **Εφαρμόζει τις μετεγκαταστάσεις**, καθεμία στη δική της συναλλαγή, και ελέγχει το αποτέλεσμα.
6. **Βάσεις δεδομένων έργων**: ελέγχει κάθε ενεργή βάση δεδομένων έργου και αναβαθμίζει όσες έχουν παλαιότερο σχήμα γνώσης (τα αρχεία SQLite
   μετά από επαληθευμένη αντιγραφή στο `<data>/projects/backups/`, τις βάσεις δεδομένων PostgreSQL μόνο με `--confirm-backup`). Κάθε αναβάθμιση εκτελείται σε μία
   συναλλαγή υπό κλείδωμα.

Έξοδος:

```text
Verified backup: /srv/contextindex/backups/20261122T211956Z-pre-upgrade-0.9.0
Applied 2 migration(s): 20261122005153_SearchQualityDays, 20261122170304_UsageBuckets
All project databases are at knowledge schema version 4.
```

ή, όταν δεν εκκρεμεί τίποτα, <span class="ci-msg">The management database is up to date.</span> Οι προειδοποιήσεις εμφανίζονται στο stderr ως
`warning: …`, για παράδειγμα <span class="ci-msg">warning: The pre-upgrade backup was skipped (--skip-backup).</span>,
<span class="ci-msg">warning: ContextIndex did not back up the PostgreSQL database before upgrading it (backup confirmed by the
operator).</span> και <span class="ci-msg">warning: Removed a stale EF Core migration lock left behind by an interrupted
upgrade.</span>

Κωδικοί εξόδου: `0` όταν όλα είναι ενημερωμένα· `1` όταν δεν ήταν δυνατός ο έλεγχος ή η αναβάθμιση μιας βάσης δεδομένων έργου· `2` όταν η βάση δεδομένων
διαχείρισης απορρίφθηκε ή δεν ήταν δυνατή η αναβάθμισή της.

## Μηνύματα {#messages}

| Μήνυμα | Αιτία | Λύση |
|---|---|---|
| <span class="ci-msg">error: Pending migrations: &lt;list&gt;. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | Αναβάθμιση PostgreSQL χωρίς `--confirm-backup`. | Δημιουργήστε αντίγραφο ασφαλείας κάθε βάσης δεδομένων και, στη συνέχεια, εκτελέστε `contextindex migrate --confirm-backup`. |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: it contains migrations this version (&lt;version&gt;) does not know (&lt;list&gt;). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Μια παλαιότερη έκδοση χρησιμοποιεί μια βάση δεδομένων στην οποία έχουν εφαρμοστεί μετεγκαταστάσεις. | Χρησιμοποιήστε τη νεότερη έκδοση ή επαναφέρετε το αντίγραφο ασφαλείας πριν από την αναβάθμιση ([Δημιουργία αντιγράφων ασφαλείας και επαναφορά](../installation/backup-and-restore.md)). |
| <span class="ci-msg">error: The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | Η σύνδεση παραπέμπει στη βάση δεδομένων μιας άλλης εφαρμογής. | Ελέγξτε το `ContextIndex__Database__ConnectionString`. |
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | Δεν υπάρχει αρκετός χώρος για το αντίγραφο ασφαλείας του SQLite. | Ελευθερώστε χώρο ή ορίστε το `ContextIndex__Database__Migrations__BackupDirectory` ώστε να παραπέμπει σε άλλον δίσκο. |
| <span class="ci-msg">error: project '&lt;id&gt;' (&lt;provider&gt;): &lt;reason&gt;</span> και <span class="ci-msg">&lt;n&gt; project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.</span> | Μια βάση δεδομένων έργου δεν είναι προσβάσιμη, προέρχεται από νεότερη έκδοση, έχει υποστεί βλάβη ή χρησιμοποιεί PostgreSQL χωρίς `--confirm-backup`. | Διορθώστε την αιτία (σύνδεση, επιβεβαίωση αντιγράφου ασφαλείας) και εκτελέστε ξανά τη `migrate`. Τα άλλα έργα λειτουργούν. |

## Τυπικές διαδικασίες {#typical-procedures}

**SQLite, απευθείας εγκατάσταση.** Η εφαρμογή ιστού εκτελεί μόνη της την αναβάθμιση κατά την εκκίνηση. Για να την εκτελέσετε εκ των προτέρων, σταματήστε την εφαρμογή ιστού και, στη συνέχεια:

```bash
contextindex migrate status
contextindex migrate
```

**PostgreSQL.** Σταματήστε κάθε διεργασία ContextIndex, δημιουργήστε αντίγραφα ασφαλείας της βάσης δεδομένων διαχείρισης και κάθε βάσης δεδομένων έργου και, στη συνέχεια, εκτελέστε τη migrate της νέας
έκδοσης:

```bash
pg_dump -Fc -f contextindex.dump contextindex
pg_dump -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07      # every project database
contextindex backup --management-only                               # keys/ and database.json
contextindex migrate --confirm-backup
```

**Docker με PostgreSQL** (το CLI της εικόνας, με τη νέα εικόνα):

```bash
docker compose -f compose.release.yaml -f compose.release.postgres.yaml run --rm --entrypoint contextindex contextindex migrate --confirm-backup
```

**Κεντρικές αναπτύξεις**: εκτελέστε την `contextindex migrate --confirm-backup` μία φορά, ως ξεχωριστό βήμα (ένα Kubernetes Job, ένα βήμα ανάπτυξης
με τη νέα εικόνα), και ορίστε `ContextIndex__Database__Migrations__AutomaticUpgrade=Never` στους web host, ώστε καμία εγκατάσταση
να μην αλλάζει το σχήμα κατά τη διάρκεια μιας κυλιόμενης ενημέρωσης.

Οι πλήρεις διαδικασίες, η επαναφορά και οι κανόνες για αναβαθμίσεις που διακόπηκαν περιγράφονται στη σελίδα [Αναβάθμιση](../installation/upgrading.md).

:::warning[Η επαναφορά έκδοσης δεν αναιρεί τις μετεγκαταστάσεις]

Μια παλαιότερη έκδοση απορρίπτει μια βάση δεδομένων στην οποία έχουν εφαρμοστεί μετεγκαταστάσεις. Για να επιστρέψετε σε προηγούμενη έκδοση, πρέπει να επαναφέρετε το αντίγραφο ασφαλείας που δημιουργήθηκε πριν από την αναβάθμιση και, στη συνέχεια, να εκκινήσετε την παλιά
έκδοση.

:::

## Σχετικές σελίδες {#related-pages}

- [Αναβάθμιση](../installation/upgrading.md) και [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](../installation/backup-and-restore.md).
- [contextindex backup](./backup.md).
- [Μετεγκαταστάσεις βάσεων δεδομένων](../developer-guide/database-migrations.md): προσθήκη μετεγκατάστασης (για συνεισφέροντες).
- [Αναφορά CLI](./index.md#schema-rules): οι κανόνες σχήματος των άλλων εντολών.
