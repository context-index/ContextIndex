---
title: "PostgreSQL με pgvector"
description: "Χρησιμοποιήστε έναν διακομιστή PostgreSQL για τη βάση δεδομένων διαχείρισης και τις βάσεις δεδομένων έργων: απαιτήσεις διακομιστή, ο ρόλος παροχής με CREATEDB, ο προαιρετικός ρόλος εκτέλεσης, pgvector στο template1, TLS, ο προϋπολογισμός συνδέσεων και ο τρόπος σύνδεσης του ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Το ContextIndex μπορεί να διατηρεί τα δεδομένα του σε έναν διακομιστή PostgreSQL αντί σε αρχεία SQLite. Αυτή είναι η συνιστώμενη ρύθμιση για διακομιστές ομάδων, για πολλούς
ταυτόχρονους χρήστες και για πολύ μεγάλα έργα: τα διανύσματα παραμένουν στη βάση δεδομένων με ένα ευρετήριο HNSW (pgvector) αντί να φορτώνονται
στη μνήμη. Η αναζήτηση με λέξεις-κλειδιά εντοπίζει και κατατάσσει τα αποτελέσματα ακριβώς όπως στο SQLite ([Αναζήτηση με λέξεις-κλειδιά στο
PostgreSQL](../administration/database#keyword-search-on-postgresql)), επομένως ένα έργο δίνει τα ίδια αποτελέσματα και στις δύο.

Το PostgreSQL χρησιμοποιείται σε δύο ανεξάρτητα σημεία:

| Τι | Πού επιλέγεται | Σημειώσεις |
|---|---|---|
| **Βάση δεδομένων διαχείρισης** (χρήστες, ρυθμίσεις, έργα, εκτελέσεις) | Στη [ρύθμιση πρώτης εκτέλεσης](../getting-started/first-run-setup#postgresql), μέσω διαμόρφωσης ή αργότερα στη σελίδα Διαχείριση → Βάση δεδομένων | Μία βάση δεδομένων, με προεπιλεγμένο όνομα `contextindex`. Η μεταγενέστερη αλλαγή της ξεκινά με κενή βάση δεδομένων. |
| **Βάσεις δεδομένων έργων** (μία ανά έργο) | Ο αποθηκευμένος διακομιστής στη σελίδα **Διαχείριση → Συνδέσεις βάσεων δεδομένων**· ανά έργο στον οδηγό έργων ή με την επιλογή *Αλλαγή βάσης δεδομένων* | Κάθε έργο αποκτά τη δική του βάση δεδομένων `ci_<project-id>_<hash>` σε αυτόν τον διακομιστή. |

Μπορείτε να τις συνδυάσετε: μια βάση δεδομένων διαχείρισης SQLite με βάσεις δεδομένων έργων PostgreSQL ή το αντίστροφο. Η ρύθμιση πρώτης εκτέλεσης
αποθηκεύει τον διακομιστή που δηλώθηκε και στη σελίδα Συνδέσεις βάσεων δεδομένων, ώστε τα νέα έργα να μπορούν να τον χρησιμοποιήσουν αμέσως.

## Απαιτήσεις διακομιστή {#server-requirements}

| Απαίτηση | Γιατί | Ελέγχεται από |
|---|---|---|
| PostgreSQL **13 ή νεότερη** | Απαιτούμενες δυνατότητες του σχήματος | <span class="ci-ui" data-key="CheckServerVersion">Έκδοση PostgreSQL</span> |
| Η επέκταση **pgvector** εγκατεστημένη στον διακομιστή | Διανύσματα και το ευρετήριό τους HNSW | <span class="ci-ui" data-key="CheckPgvectorAvailable">Το pgvector είναι διαθέσιμο</span> |
| Το pgvector ενεργοποιημένο στο `template1` (ή υπερχρήστης ή το pgvector χαρακτηρισμένο ως έμπιστο) | Μια νέα βάση δεδομένων έργου πρέπει να μπορεί να ενεργοποιήσει το pgvector· το pgvector δεν είναι έμπιστη επέκταση | <span class="ci-ui" data-key="CheckPgvectorInstallable">pgvector σε νέες βάσεις δεδομένων</span> |
| Ένας ρόλος με **CREATEDB** (ο χρήστης παροχής) | Κάθε έργο αποκτά τη δική του βάση δεδομένων, η οποία δημιουργείται από αυτόν τον ρόλο και ανήκει σε αυτόν | <span class="ci-ui" data-key="CheckCreateDatabase">Δικαίωμα δημιουργίας βάσης δεδομένων</span> |
| Επαρκείς συνδέσεις (`max_connections`) | Κάθε διεργασία ContextIndex διατηρεί δεξαμενές συνδέσεων | Η ενότητα *Συνδέσεις* της σελίδας Συνδέσεις βάσεων δεδομένων |

Η εγκατάσταση του pgvector σε Windows, Debian/Ubuntu, Red Hat, macOS, Docker και διαχειριζόμενες υπηρεσίες cloud περιγράφεται βήμα προς βήμα στη σελίδα
[Το pgvector δεν είναι διαθέσιμο](../troubleshooting/pgvector-not-available#install-pgvector).

## 1. Εγκατάσταση PostgreSQL και pgvector {#1-install-postgresql-and-pgvector}

| Πλατφόρμα | PostgreSQL | pgvector |
|---|---|---|
| Debian, Ubuntu | `sudo apt install postgresql-17` από το [αποθετήριο PostgreSQL APT](https://wiki.postgresql.org/wiki/Apt) | `sudo apt install postgresql-17-pgvector` |
| Red Hat, Rocky, Alma, Fedora | το [αποθετήριο PostgreSQL Yum](https://www.postgresql.org/download/linux/redhat/) | `sudo dnf install pgvector_17` |
| Windows | το πρόγραμμα εγκατάστασης της EDB | μεταγλωττίστε το με τα εργαλεία Visual Studio C++ ([βήματα](../troubleshooting/pgvector-not-available#windows-edb-installer)) |
| macOS | Homebrew ή Postgres.app | `brew install pgvector`· το Postgres.app το περιλαμβάνει |
| Docker | η εικόνα `pgvector/pgvector:pg17` (ή άλλη κύρια έκδοση) | περιλαμβάνεται· το αρχείο επικάλυψης Compose του ContextIndex προετοιμάζει τα πάντα ([Docker](./docker#postgresql-composereleasepostgresyaml)) |
| Διαχειριζόμενη υπηρεσία cloud | το PostgreSQL 13+ του παρόχου | ενεργοποιήστε την επέκταση `vector` στις ρυθμίσεις του παρόχου |

Αντικαταστήστε το `17` με τη δική σας κύρια έκδοση. Λειτουργεί οποιαδήποτε έκδοση από τη 13 και μετά· χρησιμοποιήστε μια τρέχουσα έκδοση.

## 2. Δημιουργία των ρόλων {#2-create-the-roles}

Συνδεθείτε ως υπερχρήστης (για παράδειγμα με `sudo -u postgres psql`) και εκτελέστε:

```sql
-- The provisioning user: creates and owns the project databases and their schema. Not a superuser.
CREATE ROLE contextindex LOGIN CREATEDB PASSWORD 'choose-a-long-password';

-- Optional, recommended: the runtime user for all reads and writes. No CREATEDB.
CREATE ROLE contextindex_runtime LOGIN PASSWORD 'choose-another-long-password';

-- pgvector for every database created from now on (new databases are copies of template1).
\c template1
CREATE EXTENSION IF NOT EXISTS vector;
```

| Ρόλος | Δικαιώματα | Χρησιμοποιείται για |
|---|---|---|
| Χρήστης παροχής (`contextindex`) | `LOGIN CREATEDB` | Δημιουργία βάσεων δεδομένων έργων, κατοχή τους, μετεγκατάσταση του σχήματός τους (σχήμα γνώσης, ευρετήριο HNSW ανά μοντέλο ενσωματώσεων). Όταν το PostgreSQL χρησιμοποιείται ως βάση δεδομένων διαχείρισης, είναι επίσης κάτοχος αυτής της βάσης δεδομένων. |
| Χρήστης εκτέλεσης (`contextindex_runtime`, προαιρετικός) | Μόνο `LOGIN` | Όλες τις αναγνώσεις και εγγραφές των βάσεων δεδομένων έργων. Το ContextIndex του παραχωρεί, για κάθε νέα βάση δεδομένων έργου, `CONNECT` (ανακαλείται από το `PUBLIC`), `SELECT, INSERT, UPDATE, DELETE` στους πίνακες και `USAGE, SELECT` στις ακολουθίες, επίσης ως προεπιλεγμένα δικαιώματα. Χωρίς DDL. |

Χωρίς χρήστη εκτέλεσης, ο χρήστης παροχής κάνει τα πάντα. Ένας υπερχρήστης λειτουργεί επίσης ως χρήστης παροχής, αλλά τότε ο έλεγχος εμφανίζει
<span class="ci-ui">Ο 'postgres' είναι υπερχρήστης (ένας ρόλος μόνο με CREATEDB είναι επαρκής και ασφαλέστερος).</span> Το ContextIndex δεν παραχωρεί ποτέ
`CREATEDB` ή δικαιώματα υπερχρήστη σε κανέναν.

## 3. Επιτρέψτε τη σύνδεση {#3-allow-the-connection}

Όταν το ContextIndex εκτελείται σε διαφορετικό υπολογιστή από το PostgreSQL:

```ini title="postgresql.conf"
listen_addresses = '*'          # or the server's address
ssl = on                        # with ssl_cert_file and ssl_key_file
```

```text title="pg_hba.conf"
# TYPE   DATABASE  USER                               ADDRESS          METHOD
hostssl  all       contextindex,contextindex_runtime  10.0.0.20/32     scram-sha-256
```

Το `all` είναι απαραίτητο επειδή κάθε έργο δημιουργεί μια νέα βάση δεδομένων (`ci_…`), ενώ οι έλεγχοι συνδέονται επίσης στη βάση δεδομένων συντήρησης
`postgres` και στο `template1`. Στη συνέχεια, επαναφορτώστε τη διαμόρφωση του PostgreSQL (`SELECT pg_reload_conf();`).

## 4. TLS {#4-tls}

| Λειτουργία | Σημασία |
|---|---|
| <span class="ci-ui" data-key="TlsRequire">Απαίτηση</span> | Κρυπτογραφημένη σύνδεση. Με επικύρωση πιστοποιητικού <span class="ci-ui" data-key="ValidateFull">Αρχή έκδοσης πιστοποιητικών και όνομα host</span> (η προεπιλογή), <span class="ci-ui" data-key="ValidateCa">Αρχή έκδοσης πιστοποιητικών</span> ή <span class="ci-ui" data-key="ValidateNone">Καμία (μόνο κρυπτογράφηση)</span>. |
| <span class="ci-ui" data-key="TlsPrefer">Προτίμηση (TLS όταν προσφέρεται)</span> | Κρυπτογραφημένη σύνδεση όταν ο διακομιστής προσφέρει TLS· το πιστοποιητικό δεν επικυρώνεται. |
| <span class="ci-ui" data-key="TlsDisable">Απενεργοποίηση (χωρίς κρυπτογράφηση)</span> | Χωρίς TLS. Μόνο στον ίδιο υπολογιστή ή μέσα σε δίκτυο Docker. |

Για ένα πιστοποιητικό διακομιστή από τη δική σας αρχή έκδοσης πιστοποιητικών, τοποθετήστε το πιστοποιητικό ρίζας (`.crt`, `.pem` ή `.cer`) στον
φάκελο `certificates` του [καταλόγου δεδομένων](../administration/data-directory) και επιλέξτε το ως <span class="ci-ui" data-key="RootCertificate">Πιστοποιητικό ρίζας</span>.
Διαφορετικά, χρησιμοποιείται η αποθήκη πιστοποιητικών του λειτουργικού συστήματος. Η ρύθμιση πρώτης εκτέλεσης προσφέρει τις τρεις λειτουργίες με πλήρη επικύρωση
μέσω της αποθήκης πιστοποιητικών του λειτουργικού συστήματος· μπορείτε να επιλέξετε πιστοποιητικό ρίζας αργότερα στη σελίδα Συνδέσεις βάσεων δεδομένων.

## 5. Σύνδεση του ContextIndex {#5-connect-contextindex}

### Στη ρύθμιση πρώτης εκτέλεσης {#in-the-first-run-setup}

Επιλέξτε <span class="ci-ui" data-key="SetupUsePostgres">Χρήση PostgreSQL αντί αυτού</span>, εισαγάγετε το όνομα host, τη θύρα, τον χρήστη παροχής, τον κωδικό πρόσβασής του, το όνομα της βάσης δεδομένων
διαχείρισης και τη λειτουργία TLS και επιλέξτε <span class="ci-ui" data-key="SetupUsePostgresSubmit">Έλεγχος και χρήση PostgreSQL</span>. Κάθε πεδίο και έλεγχος εξηγείται στη σελίδα
[Ρύθμιση πρώτης εκτέλεσης](../getting-started/first-run-setup#postgresql).

### Μέσω διαμόρφωσης {#by-configuration}

Για αυτοματοποιημένες αναπτύξεις ή αναπτύξεις σε κοντέινερ, ορίστε τη βάση δεδομένων διαχείρισης στο περιβάλλον:

```bash
ContextIndex__Database__Provider=PostgreSql
ContextIndex__Database__ConnectionString="Host=db.example.org;Port=5432;Database=contextindex;Username=contextindex;Password=<password>;SSL Mode=VerifyFull;Maximum Pool Size=20"
```

Η συμβολοσειρά σύνδεσης χρησιμοποιεί τη μορφή Npgsql. Η βάση δεδομένων δημιουργείται από τις μετεγκαταστάσεις κατά την πρώτη εκκίνηση, εάν δεν υπάρχει.
Η διαμόρφωση υπερισχύει τότε της σελίδας ρύθμισης και της σελίδας Διαχείριση → Βάση δεδομένων. Διατηρείτε τον κωδικό πρόσβασης σε μεταβλητές περιβάλλοντος ή σε
αποθήκη μυστικών και όχι σε αρχείο μέσα στο αποθετήριο. Το CLI διαβάζει τις ίδιες μεταβλητές περιβάλλοντος.

### Βάσεις δεδομένων έργων: Συνδέσεις βάσεων δεδομένων {#project-databases-database-connections}

Στη σελίδα **Διαχείριση → Συνδέσεις βάσεων δεδομένων**, η μοναδική σύνδεση PostgreSQL της εγκατάστασης έχει τα εξής πεδία:

| Πεδίο | Προεπιλογή | Σημασία |
|---|---|---|
| <span class="ci-ui" data-key="HostOrIp">Όνομα host ή διεύθυνση IP</span> | – | Ο διακομιστής |
| <span class="ci-ui" data-key="Port">Θύρα</span> | 5432 | 1 έως 65535 |
| <span class="ci-ui" data-key="ProvisioningUser">Χρήστης παροχής</span> | – | <span class="ci-ui" data-key="ProvisioningUserHint">Χρειάζεται CREATEDB· είναι κάτοχος των βάσεων δεδομένων έργων και του σχήματός τους.</span> |
| <span class="ci-ui" data-key="Password">Κωδικός πρόσβασης</span> | – | <span class="ci-ui" data-key="PasswordRequiredHint">Αποθηκεύεται κρυπτογραφημένος· δεν εμφανίζεται ποτέ ξανά.</span> Κενό κατά την επεξεργασία: διατηρείται ο αποθηκευμένος κωδικός πρόσβασης. |
| <span class="ci-ui" data-key="RuntimeUser">Χρήστης εκτέλεσης (συνιστάται)</span> | κενό | <span class="ci-ui" data-key="RuntimeUserHint">Περιορισμένος ρόλος χωρίς CREATEDB για όλες τις αναγνώσεις και εγγραφές· κενό = ο χρήστης παροχής.</span> |
| <span class="ci-ui" data-key="RuntimePassword">Κωδικός πρόσβασης εκτέλεσης</span> | – | Ενεργοποιείται όταν εισάγεται χρήστης εκτέλεσης |
| <span class="ci-ui" data-key="TlsMode">Λειτουργία SSL/TLS</span> | Απαίτηση | <span class="ci-ui" data-key="TlsModeHint">Απαιτήστε TLS για διακομιστές που προσπελάζονται μέσω δικτύου.</span> |
| <span class="ci-ui" data-key="CertificateValidation">Επικύρωση πιστοποιητικού</span> | Αρχή έκδοσης πιστοποιητικών και όνομα host | Μόνο με Απαίτηση |
| <span class="ci-ui" data-key="RootCertificate">Πιστοποιητικό ρίζας</span> | Αποθήκη πιστοποιητικών του λειτουργικού συστήματος | Αρχεία του φακέλου `certificates` |
| <span class="ci-ui" data-key="ConnectionTimeout">Χρονικό όριο σύνδεσης</span> | 15 s | 1 έως 300 s |
| <span class="ci-ui" data-key="MaintenanceDatabase">Βάση δεδομένων συντήρησης</span> | `postgres` | <span class="ci-ui" data-key="MaintenanceDatabaseHint">Χρησιμοποιείται για ελέγχους σε επίπεδο διακομιστή και για CREATE DATABASE (συνήθως postgres).</span> |

Η επιλογή <span class="ci-ui" data-key="TestConnection">Δοκιμή σύνδεσης</span> εκτελεί έντεκα ελέγχους και δεν αλλάζει τίποτα στον διακομιστή. Η επιλογή <span class="ci-ui" data-key="AllowProvisioningProbe">Εξουσιοδότηση
δοκιμής παροχής</span> δημιουργεί επιπλέον μια προσωρινή βάση δεδομένων `ci_probe_…`, ενεργοποιεί το pgvector, χρησιμοποιεί έναν πίνακα (ως χρήστης εκτέλεσης)
και την αφαιρεί ξανά. Η επιλογή <span class="ci-ui" data-key="SaveChanges">Αποθήκευση αλλαγών</span> (στη γραμμή αποθήκευσης που εμφανίζεται μετά από μια αλλαγή) εκτελεί πρώτα δοκιμή και αρνείται να αποθηκεύσει χρήστη παροχής χωρίς CREATEDB.
Κάθε έλεγχος και μήνυμα με τη λύση του: [Οι έλεγχοι σύνδεσης PostgreSQL αποτυγχάνουν](../troubleshooting/postgresql-connection). Η ίδια η σελίδα:
[Συνδέσεις βάσεων δεδομένων](../administration/database-connections).

Στη συνέχεια, επιλέξτε το PostgreSQL ως προεπιλογή για τα νέα έργα στην ενότητα *Νέα έργα* της ίδιας σελίδας ή ανά έργο στον οδηγό
έργων (<span class="ci-ui" data-key="KnowledgeDatabase">Βάση δεδομένων γνώσης</span>).

## Ο προϋπολογισμός συνδέσεων {#the-connection-budget}

Κάθε διεργασία ContextIndex (ο web host, κάθε εντολή CLI και κάθε τοπικός διακομιστής MCP) έχει τις δικές της δεξαμενές συνδέσεων:

| Δεξαμενή συνδέσεων | Προεπιλεγμένο μέγεθος |
|---|---|
| Βάση δεδομένων διαχείρισης | Το προεπιλεγμένο **Maximum Pool Size του Npgsql, 100**, εκτός εάν ορίζεται άλλο στη συμβολοσειρά σύνδεσης |
| Βάσεις δεδομένων έργων | `PostgresMaxOpenDatabases` (14) × (`PostgresMaxPoolSizePerDatabase` (5) + 1 για τον κάτοχο του σχήματος όταν υπάρχει χρήστης εκτέλεσης) = **84** ανά διεργασία (70 χωρίς χρήστη εκτέλεσης) |

Το PostgreSQL δέχεται 100 συνδέσεις από προεπιλογή (`max_connections`), από τις οποίες οι 3 προορίζονται για υπερχρήστες. Πολλές διεργασίες μπορούν να υπερβούν
αυτό το όριο· τότε οι νέες συνδέσεις αποτυγχάνουν με `sorry, too many clients already`. Η σελίδα Συνδέσεις βάσεων δεδομένων εμφανίζει τη δυσμενέστερη περίπτωση για τη ρύθμισή σας στην
ενότητα *Συνδέσεις* (<span class="ci-ui" data-key="DbConnBudgetExceeded">Ο διακομιστής μπορεί να ξεμείνει από συνδέσεις</span>), μαζί με όσα πρέπει να αλλάξετε:

- ορίστε `Maximum Pool Size=20` (ή παρόμοια τιμή) στη συμβολοσειρά σύνδεσης της βάσης δεδομένων διαχείρισης·
- μειώστε το `ContextIndex:Storage:PostgresMaxPoolSizePerDatabase` ή το `ContextIndex:Storage:PostgresMaxOpenDatabases`·
- αυξήστε το `max_connections` στον διακομιστή (το αρχείο επικάλυψης Docker Compose ορίζει 200) ή τοποθετήστε μπροστά του έναν διαχειριστή δεξαμενών συνδέσεων όπως το PgBouncer·
- εκτελείτε λιγότερες διεργασίες ContextIndex ταυτόχρονα στον ίδιο διακομιστή.

## Αναβαθμίσεις και αντίγραφα ασφαλείας {#upgrades-and-backups}

- Το ContextIndex **δεν δημιουργεί αντίγραφα ασφαλείας των βάσεων δεδομένων PostgreSQL**. Δημιουργήστε αντίγραφα ασφαλείας με `pg_dump` (ή με τα αντίγραφα ασφαλείας της πλατφόρμας σας ή με ανάκτηση σε συγκεκριμένη
  χρονική στιγμή): της βάσης δεδομένων διαχείρισης και κάθε βάσης δεδομένων έργου (`ci_…`).
- Από προεπιλογή, ο web host **αρνείται** να αναβαθμίσει το σχήμα μιας βάσης δεδομένων PostgreSQL. Δημιουργήστε αντίγραφο ασφαλείας και, στη συνέχεια, εκτελέστε
  `contextindex migrate --confirm-backup` με τη νέα έκδοση. Δείτε [Αναβάθμιση](./upgrading#postgresql-direct-installation-or-server).
- Η **έκδοση 2 του σχήματος γνώσης** (αναζήτηση με λέξεις-κλειδιά που εντοπίζει και κατατάσσει τα αποτελέσματα ακριβώς όπως το SQLite) χρειάζεται επίσης αυτή την επιβεβαιωμένη αναβάθμιση:
  `contextindex migrate --confirm-backup`. Το βήμα προσθέτει μόνο δύο στήλες· τα υπάρχοντα τμήματα συμπληρώνονται στο παρασκήνιο και η
  αναζήτηση λειτουργεί καθ’ όλη τη διάρκεια. Δείτε [Αναζήτηση με λέξεις-κλειδιά στο PostgreSQL](../administration/database#keyword-search-on-postgresql).
- Η κλειδοθήκη στον κατάλογο δεδομένων αποκρυπτογραφεί τους αποθηκευμένους κωδικούς πρόσβασης: δημιουργήστε αντίγραφο ασφαλείας της μαζί με τις εξαγωγές των βάσεων δεδομένων. Δείτε
  [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./backup-and-restore#postgresql).

## Σχετικές σελίδες {#related-pages}

- [Το pgvector δεν είναι διαθέσιμο](../troubleshooting/pgvector-not-available)
- [Οι έλεγχοι σύνδεσης PostgreSQL αποτυγχάνουν](../troubleshooting/postgresql-connection)
- [Docker και Docker Compose](./docker)
- [Συνδέσεις βάσεων δεδομένων](../administration/database-connections) και [Βάση δεδομένων](../administration/database)
