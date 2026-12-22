---
title: "Αναβάθμιση"
description: "Αναβαθμίστε το ContextIndex σε νέα έκδοση: από την εφαρμογή ή χειροκίνητα, η πολιτική μετεγκατάστασης, τα αντίγραφα ασφαλείας, η διαδικασία για κάθε τύπο εγκατάστασης, η μεταφορά ρόλων του PostgreSQL στο Docker, η επαναφορά προηγούμενης έκδοσης, οι αναβαθμίσεις που διακόπηκαν και κάθε μήνυμα άρνησης."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Μια αναβάθμιση αντικαθιστά το **πρόγραμμα** και διατηρεί τα **δεδομένα**. Η νέα έκδοση αναβαθμίζει το σχήμα των βάσεων δεδομένων όταν χρειάζεται,
αλλά ποτέ χωρίς αντίγραφο ασφαλείας: τα αντίγραφα ασφαλείας των βάσεων δεδομένων SQLite δημιουργούνται και επαληθεύονται αυτόματα, ενώ για τις βάσεις δεδομένων PostgreSQL πρέπει να δημιουργήσετε εσείς
πρώτα αντίγραφα ασφαλείας. Δεν επιχειρείται ποτέ υποβάθμιση: μια παλαιότερη έκδοση αρνείται να χρησιμοποιήσει μια βάση δεδομένων που έχει αναβαθμιστεί από νεότερη έκδοση.

## Πριν από κάθε αναβάθμιση {#before-every-upgrade}

1. **Διαβάστε τις σημειώσεις έκδοσης** (`CHANGELOG.md` στο αρχείο διανομής ή **Σημειώσεις έκδοσης** στην πλοήγηση του περιβάλλοντος χρήστη) για βήματα που πρέπει να εκτελεστούν χειροκίνητα.
2. **Δείτε τι θα αλλάξει:** με το CLI της **νέας** έκδοσης,

   ```bash
   contextindex migrate status
   ```

   ```text
   ContextIndex <version>
   Management database (Sqlite): upgrade required
     applied migrations: <n>, latest known: <migration>
     pending: <migration>, <migration>
   ```

   Η κατάσταση είναι μία από τις `up to date`, `upgrade required`, `new (not initialized)` ή `NEWER than this version` (στην τελευταία περίπτωση ο κωδικός εξόδου είναι
   2: η βάση δεδομένων ανήκει σε νεότερη έκδοση). Όταν η βάση δεδομένων διαχείρισης είναι ενημερωμένη, η εντολή εμφανίζει επίσης τις βάσεις δεδομένων
   έργων με παλαιά έκδοση του σχήματος γνώσης.
3. **Δημιουργήστε αντίγραφα ασφαλείας**: `contextindex backup` για το SQLite· `pg_dump` για το PostgreSQL. Δείτε την ενότητα [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./backup-and-restore).

## Η πολιτική μετεγκατάστασης {#the-migration-policy}

Μόνο δύο διεργασίες αλλάζουν ένα σχήμα: ο **web host** κατά την εκκίνησή του και το `contextindex migrate`. Κάθε άλλη εντολή, καθώς και ο τοπικός διακομιστής MCP,
αρνείται να λειτουργήσει με βάση δεδομένων που έχει παλαιό σχήμα.

| Διεργασία | Νέα, κενή βάση δεδομένων | Υπάρχουσα βάση δεδομένων, παλαιότερο σχήμα | Βάση δεδομένων νεότερης έκδοσης |
|---|---|---|---|
| Web host, `AutomaticUpgrade=Safe` (προεπιλογή) | δημιουργείται | SQLite: αναβαθμίζεται μετά από επαληθευμένο αντίγραφο ασφαλείας. PostgreSQL: **άρνηση** με οδηγίες | άρνηση |
| Web host, `AutomaticUpgrade=Always` | δημιουργείται | αναβαθμίζεται· PostgreSQL χωρίς αντίγραφο ασφαλείας από το ContextIndex (δική σας ευθύνη, καταγράφεται) | άρνηση |
| Web host, `AutomaticUpgrade=Never` | άρνηση (εκτελέστε `migrate`) | άρνηση (εκτελέστε `migrate`) | άρνηση |
| `contextindex migrate` | δημιουργείται | SQLite: αναβαθμίζεται μετά από επαληθευμένο αντίγραφο ασφαλείας (`--skip-backup` για παράλειψη). PostgreSQL: απαιτεί `--confirm-backup` | άρνηση |
| Άλλες εντολές CLI (`index`, `search`, `projects`, `setup-admin`, `models`, `info`, …) | δημιουργείται | **άρνηση** | άρνηση |
| Τοπικός διακομιστής MCP (`contextindex mcp`) | **άρνηση** | **άρνηση** | άρνηση |

Το κλειδί είναι `ContextIndex:Database:Migrations:AutomaticUpgrade` (μεταβλητή περιβάλλοντος
`ContextIndex__Database__Migrations__AutomaticUpgrade`). Δύο ακόμη κλειδιά της ίδιας ενότητας: `BackupDirectory` (προεπιλογή
`<data>/backups`) και `LockTimeoutSeconds` (προεπιλογή `120`, ο χρόνος που περιμένει μια διεργασία ενώ μια άλλη αλλάζει το σχήμα).

**Πώς εκτελείται μια αναβάθμιση:**

1. Διαβάζεται η κατάσταση του σχήματος. Μετεγκαταστάσεις άγνωστες σε αυτήν την έκδοση (που έχουν γραφτεί από νεότερη έκδοση) σταματούν κάθε διεργασία.
2. Αποκτάται ένα κλείδωμα (SQLite: αρχείο κλειδώματος `<database>.schema.lock`· PostgreSQL: συμβουλευτικό κλείδωμα). Οι άλλες διεργασίες περιμένουν.
3. SQLite: ένα συνεπές αντίγραφο της βάσης δεδομένων, της κλειδοθήκης και του `database.json` γράφεται στο
   `<backups>/<timestamp>-pre-upgrade-<version>/`, αρχικά ως `.partial`, και μετονομάζεται αφού επαληθευτεί (έλεγχος ακεραιότητας και ιστορικό
   μετεγκαταστάσεων). **Χωρίς επαληθευμένο αντίγραφο ασφαλείας η αναβάθμιση δεν εκτελείται**, ακόμη και όταν ο ελεύθερος χώρος στον δίσκο δεν επαρκεί· το σφάλμα αναφέρει πόσος χώρος
   χρειάζεται.
4. Αφαιρείται τυχόν κλείδωμα μετεγκατάστασης που έχει απομείνει από προηγούμενη αναβάθμιση η οποία τερματίστηκε αναγκαστικά.
5. Εφαρμόζονται οι μετεγκαταστάσεις, καθεμία στη δική της συναλλαγή, και ελέγχεται το αποτέλεσμα.

Οι **βάσεις δεδομένων έργων** ακολουθούν τους ίδιους κανόνες όταν ανοίγονται: ένα παλαιότερο σχήμα γνώσης αναβαθμίζεται μόνο από τον web host ή το
`contextindex migrate` (τα αρχεία SQLite μετά από αντιγραφή στο `<data>/projects/backups/`, οι βάσεις δεδομένων PostgreSQL μόνο με `--confirm-backup` ή
`AutomaticUpgrade=Always`), καθεμία σε μία συναλλαγή. Μια βάση δεδομένων έργου νεότερης έκδοσης καθιστά μη διαθέσιμο μόνο το συγκεκριμένο έργο· δεν
τροποποιείται ποτέ.

### Έκδοση 5 του σχήματος γνώσης: σχέσεις προς συνδεδεμένα έργα {#knowledge-schema-version-5}

Η έκδοση 5 του σχήματος γνώσης είναι η τρέχουσα. Προσθέτει τη στήλη `target_project_id` στις σχέσεις κάθε βάσης δεδομένων έργου (και των
κοινόχρηστων πινάκων γνώσης της βάσης δεδομένων διαχείρισης): οι αναλυτές μπορούν να ονομάζουν το συνδεδεμένο έργο στο οποίο δείχνει μια σχέση
(API πρόσθετων 1.7, [αναλυτές](../developer-guide/analyzers#dropped-relations)). Στις υπάρχουσες σχέσεις η στήλη μένει κενή και οι σχέσεις δεν αλλάζουν.

Οι βάσεις δεδομένων έργου SQLite αναβαθμίζονται χωρίς αντίγραφο ασφαλείας και οι βάσεις PostgreSQL χωρίς `--confirm-backup`. Η βάση δεδομένων
διαχείρισης λαμβάνει μια μετεγκατάσταση (`KnowledgeSchemaV5`) που ακολουθεί τους [συνήθεις κανόνες](#the-migration-policy).

### Έκδοση 4 του σχήματος γνώσης: ταχύτερες αναζητήσεις σε μεγάλα έργα {#knowledge-schema-version-4}

Η έκδοση 4 του σχήματος γνώσης προσθέτει σε κάθε βάση δεδομένων έργου (και στους κοινόχρηστους πίνακες γνώσης της
βάσης δεδομένων διαχείρισης) ευρετήρια που χρειάζονται τα μεγάλα έργα για γρήγορες αναζητήσεις:

- `ix_kn_entities_name_rank` (SQLite και PostgreSQL): οι αναζητήσεις οντοτήτων με βάση το όνομα (`find_entities`, η αναζήτηση οντοτήτων
  του API, του CLI και της συνομιλίας) αντιστοιχίζουν και κατατάσσουν τους υποψηφίους τους μέσα στο ευρετήριο και διαβάζουν μόνο τις
  οντότητες που επιστρέφουν. Σε ένα έργο με 900.000 οντότητες, μια αναζήτηση δεν διαβάζει πλέον κάθε οντότητα.
- `ix_kn_chunks_document_hash` (SQLite): μια σημασιολογική ή υβριδική αναζήτηση με φίλτρα εγγράφων (είδη, πρόθεμα διαδρομής, κλάδος)
  βρίσκει τα τμήματα που περνούν τα φίλτρα χωρίς να διαβάσει το κείμενό τους.
- `ix_kn_entities_name_trgm` (PostgreSQL, όπου μπορεί να δημιουργηθεί η επέκταση `pg_trgm`· είναι μία από τις τυπικές λειτουργικές
  μονάδες contrib του PostgreSQL): οι αναζητήσεις υποσυμβολοσειρών σε ονόματα οντοτήτων χρησιμοποιούν ευρετήριο τριγραμμάτων. Χωρίς την
  επέκταση ή χωρίς το δικαίωμα δημιουργίας της, το βήμα ολοκληρώνεται κανονικά και οι αναζητήσεις ονομάτων σαρώνουν τα ονόματα όπως πριν.

Το βήμα **προσθέτει μόνο ευρετήρια** και δεν αλλάζει δεδομένα: οι βάσεις SQLite αναβαθμίζονται χωρίς αντίγραφο ασφαλείας και οι βάσεις
δεδομένων έργων PostgreSQL χωρίς `--confirm-backup` (και με την προεπιλογή `AutomaticUpgrade=Safe`). Τα ευρετήρια δημιουργούνται μία
φορά, όταν η νέα έκδοση ανοίγει μια βάση δεδομένων έργου: δευτερόλεπτα σε μικρά έργα, περίπου ένα λεπτό σε ένα έργο με
500.000 τμήματα. Μέχρι να αναβαθμιστεί μια βάση δεδομένων (ο διακομιστής MCP μέσω stdio δεν αναβαθμίζει ποτέ), οι αναζητήσεις
λειτουργούν όπως πριν, απλώς πιο αργά.

### Έκδοση 3 του σχήματος γνώσης: ταχύτερα στατιστικά έργων {#knowledge-schema-version-3}

Η έκδοση 3 του σχήματος γνώσης προσθέτει δύο ευρετήρια σε κάθε βάση δεδομένων έργου (και στους κοινόχρηστους πίνακες
γνώσης της βάσης δεδομένων διαχείρισης), και τα στατιστικά των έργων (έγγραφα ανά είδος με το μέγεθός τους, σχέσεις ανά βεβαιότητα)
διαβάζονται από αυτά αντί από τις γραμμές των πινάκων: σε ένα έργο με ένα εκατομμύριο σχέσεις, η σελίδα *Ευρετηρίαση*, η Επισκόπηση και
οι λίστες έργων δεν περιμένουν πλέον δεκάδες δευτερόλεπτα για αυτούς τους αριθμούς.

- Το βήμα **προσθέτει μόνο ευρετήρια** και δεν αλλάζει δεδομένα: οι βάσεις SQLite αναβαθμίζονται χωρίς αντίγραφο ασφαλείας και οι βάσεις
  δεδομένων έργων PostgreSQL χωρίς `--confirm-backup` (και με την προεπιλογή `AutomaticUpgrade=Safe`).
- Τα ευρετήρια δημιουργούνται μία φορά, όταν η νέα έκδοση ανοίγει μια βάση δεδομένων έργου: δευτερόλεπτα σε μικρά έργα, περίπου μισό
  λεπτό σε ένα έργο με ένα εκατομμύριο σχέσεις. Στο μεταξύ οι αναζητήσεις και τα στατιστικά αυτού του έργου περιμένουν.

### Έκδοση 2 του σχήματος γνώσης: αναζήτηση με λέξεις-κλειδιά στο PostgreSQL {#knowledge-schema-version-2}

Η έκδοση 2 του σχήματος γνώσης αλλάζει μόνο τις βάσεις δεδομένων έργων **PostgreSQL** (και τους κοινόχρηστους πίνακες γνώσης μιας
βάσης δεδομένων διαχείρισης PostgreSQL): η αναζήτηση με λέξεις-κλειδιά σε αυτές διαχωρίζει πλέον το κείμενο σε token και κατατάσσει τα αποτελέσματα ακριβώς όπως το SQLite (token του FTS5 και BM25), δείτε την ενότητα
[Αναζήτηση με λέξεις-κλειδιά στο PostgreSQL](../administration/database#keyword-search-on-postgresql).

- Το **PostgreSQL** χρειάζεται τη συνήθη επιβεβαιωμένη αναβάθμιση: δημιουργήστε αντίγραφα ασφαλείας και έπειτα εκτελέστε `contextindex migrate --confirm-backup` (ή
  ορίστε `AutomaticUpgrade=Always`), όπως περιγράφεται [παρακάτω](#postgresql-direct-installation-or-server). Μέχρι τότε, ο web host αρνείται να χρησιμοποιήσει τις παλαιότερες
  βάσεις δεδομένων και η προηγούμενη έκδοση συνεχίζει να λειτουργεί.
- Το βήμα **προσθέτει μόνο δύο στήλες**, επομένως είναι γρήγορο και δεν διατηρεί κλείδωμα για μεγάλο χρονικό διάστημα. Στη συνέχεια, ο διακομιστής συμπληρώνει τα υπάρχοντα τμήματα στο
  παρασκήνιο, 1.000 ανά συναλλαγή, και δημιουργεί το νέο ευρετήριο ταυτόχρονα με τις άλλες λειτουργίες. Η αναζήτηση λειτουργεί σε όλη τη διάρκεια: η αναζήτηση με λέξεις-κλειδιά συνεχίζει να χρησιμοποιεί την
  προηγούμενη στήλη μέχρι να ολοκληρωθεί η συμπλήρωση. Αν η συμπλήρωση διακοπεί, συνεχίζεται με τα τμήματα που παραμένουν κενά.
- Οι βάσεις δεδομένων **SQLite** καταγράφουν την έκδοση 2 χωρίς καμία αλλαγή και χωρίς αντίγραφο ασφαλείας.
- Δεν χρειάζεται καμία επέκταση πέρα από το pgvector.

### Αλλαγές αναλυτών: Tree-sitter {#tree-sitter-re-analysis}

Μια αναβάθμιση με νέα έκδοση αναλυτή αναλύει ξανά τα αρχεία του συγκεκριμένου αναλυτή κατά την επόμενη εκτέλεση ευρετηρίασης ενός έργου (η έκδοση του αναλυτή αποτελεί
μέρος του αποτυπώματος κάθε εγγράφου)· δεν απαιτείται καμία χειροκίνητη ενέργεια και τα κλειδιά των οντοτήτων παραμένουν ίδια, οπότε οι σύνδεσμοι, οι αποθηκευμένες αναζητήσεις και οι πελάτες MCP
συνεχίζουν να λειτουργούν.

- **Tree-sitter (πρώτη έκδοση):** Τα αρχεία TypeScript, JavaScript, Python, Java και Go αναλύονται με συντακτικά δέντρα και οι κλήσεις τους
  προστίθενται στον γράφο ([Αναλυτές: Tree-sitter](../developer-guide/analyzers#tree-sitter)). Η επόμενη εκτέλεση ευρετηρίασης αναλύει αυτά τα αρχεία άλλη μία φορά
  και δημιουργεί τον γράφο κλήσεων κάθε φακέλου πηγών· οι τοπικές συναρτήσεις που αναφέρονταν εσφαλμένα σε επίπεδο αρχείου εξαφανίζονται. Δεν αναλύεται ξανά τίποτε άλλο.
- **Tree-sitter για όλες τις γλώσσες** (αναλυτές `tree-sitter` και `tree-sitter-calls` 1.1.0, δομικός αναλυτής `code` 1.1.0): Τα αρχεία Rust,
  PHP, Ruby, C, C++, Scala, τα σενάρια κελύφους και τα σενάρια των στοιχείων Vue και Svelte αναλύονται επίσης με συντακτικά δέντρα, ενώ οι
  Haskell (`.hs`) και Julia (`.jl`) προστίθενται ως νέες γλώσσες. Η επόμενη εκτέλεση ευρετηρίασης ενός έργου αναλύει κάθε αρχείο κώδικα άλλη μία φορά, ακόμη και τα αρχεία των
  γλωσσών που εξακολουθούν να αναλύονται δομικά (Kotlin, Swift, PowerShell, Lua, ...: διορθώσεις για εμφωλευμένους γενικούς τύπους και επισημειώσεις)· τα αρχεία ρυθμίσεων,
  η τεκμηρίωση, τα αρχεία C#, SQL και Dart διατηρούν το αποτύπωμά τους. Οι δηλώσεις που εντοπίζονταν μόνο λόγω σφαλμάτων στα μοτίβα γραμμών (μέσα σε
  συμβολοσειρές, τοπικές συναρτήσεις) εξαφανίζονται και εμφανίζονται μέθοδοι που τα μοτίβα δεν εντόπιζαν. Η αναθεώρηση 5 των προεπιλογών προσθέτει τα `.hs` και `.jl` στις αποθηκευμένες
  επεκτάσεις αρχείων κώδικα μία φορά (μια λίστα που αποθήκευσε διαχειριστής με αυτήν την έκδοση δεν αλλάζει ξανά), ώστε η επόμενη εκτέλεση ευρετηρίασης ενός φακέλου κώδικα να
  ευρετηριάζει και τα αρχεία Haskell και Julia που περιέχει. Τα συμπιεσμένα αρχεία διανομής αυξάνονται κατά περίπου 4 έως 5 MB ανά πλατφόρμα για τις εννέα νέες γραμματικές.
- **Για να διατηρήσετε την προηγούμενη ανάλυση**, ορίστε `CONTEXTINDEX_TREE_SITTER=0` για τον web host και το CLI (η επόμενη εκτέλεση ευρετηρίασης αναλύει τότε αυτά τα
  αρχεία άλλη μία φορά, δομικά). Η σελίδα *Διαχείριση → Πρόσθετα → Υποστηριζόμενες γλώσσες* εμφανίζει το επίπεδο που ισχύει
  ([Πρόσθετα](../administration/plugins#supported-languages)).

## Από την εφαρμογή {#from-the-application}

Μια άμεση εγκατάσταση (μια αποσυμπιεσμένη αρχειοθήκη έκδοσης, ως υπηρεσία Windows, υπηρεσία systemd, δαίμονας ή πράκτορας launchd, ή σε κονσόλα) μπορεί
να εγκαταστήσει μόνη της μια νεότερη έκδοση: **Διαχείριση → Ενημερώσεις**, <span class="ci-ui" data-key="UpdInstButton">Εγκατάσταση ενημέρωσης</span> και έπειτα
<span class="ci-ui" data-key="UpdInstRestart">Επανεκκίνηση και εγκατάσταση</span> (ή `contextindex updates install <version>` και `contextindex updates install-restart`).
Ακολουθεί τους ίδιους κανόνες με τη χειροκίνητη διαδικασία παρακάτω, αυτοματοποιημένα:

| Χειροκίνητο βήμα | Εγκατάσταση από την εφαρμογή |
|---|---|
| Επαλήθευση της λήψης | SHA-256 ως προς το `SHA256SUMS.txt` και τη σύνοψη του GitHub, έπειτα δοκιμαστική εκκίνηση και των δύο νέων προγραμμάτων σε αυτόν τον υπολογιστή. |
| Εγκατάσταση δίπλα στην παλιά έκδοση, ποτέ πάνω της | Εξαγωγή στο `<folder>.update-<version>` δίπλα στην εγκατάσταση (δομή με σύνδεσμο σε Linux/macOS: `contextindex-<version>-<rid>` και ο σύνδεσμος `current`). |
| Αντίγραφο ασφαλείας | Η νέα έκδοση δημιουργεί (επαληθευμένο) αντίγραφο ασφαλείας του SQLite πριν από την αναβάθμιση· το PostgreSQL χρειάζεται το δικό σας `pg_dump` και την επιβεβαίωση <span class="ci-ui" data-key="UpdInstConfirmBackup">Έχω δημιουργήσει αντίγραφο ασφαλείας κάθε βάσης δεδομένων PostgreSQL (pg_dump)</span>. |
| Διακοπή, ρύθμιση της υπηρεσίας ώστε να δείχνει στον νέο φάκελο, εκκίνηση | Μία επανεκκίνηση: οι φάκελοι εναλλάσσονται ενώ δεν εκτελείται καμία διεργασία του ContextIndex (Windows: ένα βοηθητικό σενάριο PowerShell αφού τερματιστεί η διεργασία)· η διαχείριση υπηρεσιών (κωδικός εξόδου 75) ή το ίδιο το ContextIndex εκκινεί τη νέα έκδοση. |
| Διατήρηση του παλιού φακέλου ως δρόμου επιστροφής | Διατηρείται ως `<folder>.previous-<version>`· **αυτόματη επαναφορά** όταν η νέα έκδοση δεν ξεκινά, συμπεριλαμβανομένης της βάσης δεδομένων SQLite που αναβάθμισε. |

Τι χρειάζεται και τι δεν κάνει ποτέ μόνο του: ο λογαριασμός του διακομιστή πρέπει να μπορεί να δημιουργεί και να μετονομάζει φακέλους δίπλα
στην εγκατάσταση και η διαχείριση υπηρεσιών πρέπει να επανεκκινεί τη διεργασία. Η προεπιλεγμένη θωρακισμένη μονάδα systemd διατηρεί το `/opt`
μόνο για ανάγνωση και μια υπηρεσία Windows στο `C:\Program Files` δεν μπορεί να γράψει εκεί, οπότε η σελίδα εξηγεί τι λείπει και εμφανίζει τις
εντολές που μπορεί να εκτελέσει ένας διαχειριστής ή τις χειροκίνητες εντολές παρακάτω. Το ContextIndex δεν αλλάζει ποτέ μόνο του δικαιώματα ή
υπηρεσίες. Λεπτομέρειες, κάθε κατάσταση και μήνυμα: [Ενημερώσεις: Εγκατάσταση ενημέρωσης](../administration/updates#installing-an-update).

Τα κοντέινερ δεν ενημερώνονται ποτέ από την εφαρμογή: δείτε το [Docker](#docker) παρακάτω.

## Πακέτα εγκατάστασης (MSI, pkg, deb, rpm) {#installer-packages}

Τα αρχεία προγράμματος μιας εγκατάστασης που έγινε με πακέτο εγκατάστασης ανήκουν στον διαχειριστή πακέτων. Ο ενημερωτής της εφαρμογής
δεν τα αντικαθιστά: το **Διαχείριση → Ενημερώσεις** εμφανίζει αντί γι' αυτό την εντολή ([Ενημερώσεις](../administration/updates)).

**1. Δημιουργήστε αντίγραφο ασφαλείας.** Το πακέτο δεν αλλάζει ποτέ τον κατάλογο δεδομένων της υπηρεσίας, αλλά το αντίγραφο ασφαλείας είναι ο δρόμος σας για επιστροφή
([Αντίγραφα ασφαλείας και επαναφορά](./backup-and-restore)).

**2. Κατεβάστε** το πακέτο της νέας έκδοσης και ελέγξτε το ([Επαλήθευση λήψης](./verify-download)).

**3. Εγκαταστήστε το** με την ίδια εντολή όπως στην πρώτη εγκατάσταση:

```powershell
# Windows (elevated PowerShell)
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
```

```bash
# macOS
sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
# Debian, Ubuntu
sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb
# Fedora, RHEL and compatible
sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm
```

Το πρόγραμμα εγκατάστασης αντικαθιστά το πρόγραμμα και ξεκινά ξανά την υπηρεσία (μια υπηρεσία που έχετε σταματήσει παραμένει σταματημένη σε Debian, Ubuntu και συστήματα RPM). Στην
έκδοση πακέτου των συστημάτων Debian και RPM μια προέκδοση όπως η `0.9.0-beta.4` γράφεται `0.9.0~beta.4`· το πακέτο των Windows την αντιστοιχίζει στο `0.9.201`.

**4. Ελέγξτε.** Ο νέος web host αναβαθμίζει τις βάσεις δεδομένων κατά την εκκίνηση ([η πολιτική μετεγκατάστασης](#the-migration-policy))· το `contextindex migrate status`
δείχνει την κατάσταση εκ των προτέρων.

Ένα παλαιότερο πακέτο σημαίνει υποβάθμιση: το MSI την αρνείται και μια παλαιότερη έκδοση αρνείται μια βάση δεδομένων που έχει αναβαθμίσει νεότερη έκδοση
(επαναφέρετε πρώτα το αντίγραφο ασφαλείας, δείτε [Επαναφορά έκδοσης](#rollback)).

## Άμεση εγκατάσταση με SQLite {#direct-installation-with-sqlite}

Αυτή είναι η προεπιλεγμένη τοπική εγκατάσταση (Windows, Linux, macOS).

1. **Σταματήστε** το ContextIndex: τον web host και κάθε εντολή `contextindex` ή διακομιστή MCP που χρησιμοποιεί τον ίδιο κατάλογο δεδομένων (κλείστε τη συνεδρία του
   πράκτορα προγραμματισμού σας).
2. **Δημιουργήστε αντίγραφο ασφαλείας** (συνιστάται· ο web host δημιουργεί επίσης το δικό του αντίγραφο ασφαλείας πριν από την αναβάθμιση): `contextindex backup`.
3. **Εγκαταστήστε τη νέα έκδοση δίπλα στην παλαιά**: αποσυμπιέστε το αρχείο διανομής σε νέο φάκελο. Μην το αποσυμπιέζετε ποτέ πάνω στην εγκατάσταση που
   εκτελείται.
4. **Κατευθύνετε τα πάντα στον νέο φάκελο**: την προγραμματισμένη εργασία, την υπηρεσία Windows (`sc.exe config ContextIndex binPath= …`, δείτε την ενότητα
   [Εκτέλεση ως υπηρεσία](../administration/running-as-a-service.md#windows-service)), τον σύνδεσμο `current` της μονάδας systemd ή τον πράκτορα εκκίνησης· την καταχώριση `PATH` ή τον συμβολικό σύνδεσμο του
   CLI· την εντολή στις ρυθμίσεις του πελάτη MCP σας. Αν χρησιμοποιείτε το CLI ως [εργαλείο .NET](../cli/index.md#net-tool), ενημερώστε το στην
   ίδια έκδοση από τα πακέτα της νέας έκδοσης (τα οποία έχετε λάβει σε ξεχωριστό φάκελο):
   `dotnet tool update -g ContextIndex.Cli --version <new version> --source <folder>`. Το εργαλείο και ο web host πρέπει να έχουν την ίδια έκδοση:
   ένα παλαιότερο ή νεότερο CLI αρνείται να χρησιμοποιήσει τη βάση δεδομένων.
5. **Εκκινήστε τον νέο web host.** Δημιουργεί αντίγραφα ασφαλείας, επαληθεύει και αναβαθμίζει τις βάσεις δεδομένων και καταγράφει αυτές τις ενέργειες:

   ```text
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Verified pre-upgrade backup: <data>/backups/<yyyyMMddTHHmmssZ>-pre-upgrade-<version>
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Applying <n> database migration(s): <migration>, …
   ```

   Εναλλακτικά, εκτελέστε πρώτα `contextindex migrate` με το νέο CLI και έπειτα εκκινήστε τον web host.
6. Διατηρήστε τον παλαιό φάκελο μέχρι να βεβαιωθείτε· σας επιτρέπει να επιστρέψετε στην προηγούμενη έκδοση (δείτε την ενότητα [Επαναφορά προηγούμενης έκδοσης](#rollback)).

Σε Linux με τη διάταξη της [εγκατάστασης διακομιστή](./linux#3-install-as-a-server-systemd-system-service):

```bash
sudo tar -xzf contextindex-<new>-linux-x64.tar.gz -C /opt/contextindex
sudo systemctl stop contextindex
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex backup
sudo ln -sfn /opt/contextindex/contextindex-<new>-linux-x64 /opt/contextindex/current
sudo systemctl start contextindex
sudo journalctl -u contextindex -f
```

## PostgreSQL: άμεση εγκατάσταση ή διακομιστής {#postgresql-direct-installation-or-server}

Το ContextIndex δεν μπορεί να δημιουργήσει αντίγραφα ασφαλείας του PostgreSQL. Επομένως, ο web host **δεν** αναβαθμίζει από προεπιλογή μια βάση δεδομένων PostgreSQL· αρνείται να εκκινήσει
και σας ενημερώνει τι πρέπει να κάνετε, ενώ η προηγούμενη έκδοση συνεχίζει να λειτουργεί με την αμετάβλητη βάση δεδομένων.

1. **Σταματήστε όλες τις διεργασίες ContextIndex** που χρησιμοποιούν τη βάση δεδομένων.
2. **Δημιουργήστε αντίγραφα ασφαλείας** της βάσης δεδομένων διαχείρισης και κάθε βάσης δεδομένων έργου. Τα ονόματά τους παρατίθενται στη διαδρομή Διαχείριση → Συνδέσεις βάσεων δεδομένων
   → Βάσεις δεδομένων έργων ή με την εντολή:

   ```bash
   psql -U contextindex -d postgres -Atc "select datname from pg_database where datname like 'ci_%'"
   pg_dump -U contextindex -Fc -f contextindex.dump contextindex
   pg_dump -U contextindex -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07     # once per project database
   ```

   Δημιουργήστε επίσης αντίγραφα ασφαλείας της κλειδοθήκης και του `database.json`: η εντολή `contextindex backup --management-only` αντιγράφει και τα δύο και επισημαίνει ότι τα δεδομένα του PostgreSQL
   δεν περιλαμβάνονται.
3. **Αναβαθμίστε** με το CLI της νέας έκδοσης:

   ```bash
   contextindex migrate --confirm-backup
   ```

4. **Εκκινήστε** τον νέο web host.

Για διαχειριζόμενες βάσεις δεδομένων με ανάκτηση σε συγκεκριμένη χρονική στιγμή, μπορείτε να ορίσετε `ContextIndex__Database__Migrations__AutomaticUpgrade=Always` αντί για το βήμα 3.

### Πολλές εγκαταστάσεις ή συστήματα ενορχήστρωσης {#several-instances-or-orchestrators}

- Εκτελέστε τη μετεγκατάσταση **μία φορά**, ως ξεχωριστό βήμα πριν από τη διάθεση των νέων web host (για παράδειγμα, μια εργασία Kubernetes ή ένα βήμα ανάπτυξης
  με τη νέα εικόνα που εκτελεί `contextindex migrate --confirm-backup`) και ορίστε `AutomaticUpgrade=Never` στους web host.
- Κατά τη διάρκεια μιας κυλιόμενης ενημέρωσης, οι παλαιές και οι νέες εγκαταστάσεις μοιράζονται για λίγο τη βάση δεδομένων. Μια έκδοση της οποίας η μετεγκατάσταση δεν είναι συμβατή με προηγούμενες εκδόσεις το αναφέρει
  στις σημειώσεις έκδοσής της· σε αυτήν την περίπτωση, σταματήστε όλες τις παλαιές εγκαταστάσεις πριν από τη μετεγκατάσταση.
- **Η επαναφορά προηγούμενης εικόνας δεν επαναφέρει τη βάση δεδομένων.** Επαναφέρετε το αντίγραφο ασφαλείας και έπειτα εκκινήστε την παλαιά έκδοση.

## Docker {#docker}

Η εικόνα είναι η έκδοση: αναβαθμίστε λαμβάνοντας τη νέα ετικέτα και δημιουργώντας ξανά το κοντέινερ (οι τόμοι διατηρούνται). Το ContextIndex
δεν αλλάζει ποτέ τα αρχεία μέσα σε ένα κοντέινερ: θα χάνονταν όταν το κοντέινερ δημιουργηθεί ξανά και η παλιά εικόνα θα εκτελούνταν ξανά χωρίς
να γίνει αντιληπτό. Η σελίδα **Ενημερώσεις** εμφανίζει αυτές τις εντολές για την έκδοσή σας με κουμπί αντιγραφής. Μην δημιουργείτε ποτέ ξανά το
κοντέινερ με **παλαιότερη** ετικέτα μετά από αναβάθμιση: η παλαιότερη έκδοση απορρίπτει την αναβαθμισμένη βάση δεδομένων· επαναφέρετε πρώτα το
αντίγραφο ασφαλείας που δημιουργήθηκε πριν από την αναβάθμιση ([Επαναφορά προηγούμενης έκδοσης](#rollback)).

### SQLite (`compose.release.yaml`) {#sqlite-composereleaseyaml}

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup   # optional manual backup into the data volume
# set CONTEXTINDEX_VERSION in .env to the new version (an explicit version, never "latest")
docker compose -f compose.release.yaml pull
docker compose -f compose.release.yaml up -d                                   # recreates the container; the volumes are kept
docker compose -f compose.release.yaml logs contextindex                       # shows the backup and the applied migrations
```

### PostgreSQL (`compose.release.yaml` + `compose.release.postgres.yaml`) {#postgresql-composereleaseyaml--composereleasepostgresyaml}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F stop contextindex
# back up every database (the superuser is postgres on volumes created with the current files, contextindex on older ones)
docker compose $F exec -T postgres psql -U postgres -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex-pre-upgrade.dump   # repeat for every ci_* database
# set CONTEXTINDEX_VERSION in .env to the new version
docker compose $F pull
docker compose $F run --rm --entrypoint contextindex contextindex migrate --confirm-backup
docker compose $F up -d
```

Αποθηκεύστε τα αρχεία εξαγωγής εκτός των τόμων Docker.

### Docker χωρίς Compose {#docker-run}

Ένα κοντέινερ που ξεκίνησε με `docker run` ([Γρήγορη εκκίνηση](./docker#quick-start)) δημιουργείται ξανά με τη νέα ετικέτα και τις **ίδιες** επιλογές όπως πριν (θύρες, τόμοι, περιβάλλον)· αλλάζει μόνο η ετικέτα:

```bash
docker pull ghcr.io/context-index/contextindex:<version>
docker exec contextindex contextindex backup                # optional manual backup into the data volume
docker stop contextindex && docker rm contextindex          # the volumes are kept
# start it again with the SAME options as before (ports, volumes, environment), only the tag changes
docker run -d --name contextindex --restart unless-stopped -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data -v contextindex-models:/data/models --read-only --tmpfs /tmp \
  ghcr.io/context-index/contextindex:<version>
docker logs -f contextindex                                 # shows the backup and the applied migrations
```

### PostgreSQL σε Docker: μετάβαση σε αποκλειστικό ρόλο εφαρμογής {#postgresql-in-docker-switch-to-a-dedicated-application-role}

Τα τρέχοντα αρχεία επικάλυψης Compose δημιουργούν έναν **αποκλειστικό ρόλο εφαρμογής** κατά την αρχικοποίηση ενός τόμου PostgreSQL (βλ.
[Docker](./docker#what-the-init-script-creates)): το ContextIndex συνδέεται ως `contextindex` με `CREATEDB` αλλά χωρίς δικαιώματα υπερχρήστη,
και ο υπερχρήστης `postgres` έχει δικό του κωδικό πρόσβασης (`CONTEXTINDEX_DB_SUPERUSER_PASSWORD`).

Οι τόμοι που δημιουργήθηκαν **πριν** από αυτή την αλλαγή συνεχίζουν να λειτουργούν, αλλά σε αυτούς το ContextIndex εξακολουθεί να συνδέεται ως ο υπερχρήστης `contextindex` (ο
υπερχρήστης αρχικής εκκίνησης της εικόνας· το PostgreSQL δεν μπορεί να του αφαιρέσει το δικαίωμα υπερχρήστη και τα script αρχικοποίησης δεν εκτελούνται ποτέ σε υπάρχοντα τόμο). Ο
έλεγχος <span class="ci-ui" data-key="CheckCreateDatabase">Δικαίωμα δημιουργίας βάσης δεδομένων</span> της αποθηκευμένης σύνδεσης εμφανίζει τότε το μήνυμα
<span class="ci-ui">Ο 'contextindex' είναι υπερχρήστης (ένας ρόλος μόνο με CREATEDB είναι επαρκής και ασφαλέστερος).</span> Για να μεταφέρετε έναν τέτοιο τόμο σε
ξεχωριστό ρόλο εφαρμογής, για παράδειγμα `contextindex_app`:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"     # from source: F="-f compose.yaml -f compose.postgres.yaml"
docker compose $F stop contextindex
# 1. Back up every database first (pg_dump as above, with -U contextindex).
# 2. The application role (a new, different password) and pgvector in template1, as the existing superuser:
docker compose $F exec -T -e APP_PASSWORD='<new application password>' postgres psql -U contextindex -d postgres -v ON_ERROR_STOP=1 <<'SQL'
\getenv app_password APP_PASSWORD
CREATE ROLE contextindex_app LOGIN CREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'app_password';
\connect template1
CREATE EXTENSION IF NOT EXISTS vector;
SQL
# 3. Hand the management database and every project database (ci_*) to it, with everything ContextIndex created in them.
#    With a runtime role in the saved PostgreSQL connection add: -v runtime_user=<runtime role>
for db in $(docker compose $F exec -T postgres psql -U contextindex -d postgres -Atc "SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%'"); do
  docker compose $F exec -T postgres psql -U contextindex -d "$db" -v ON_ERROR_STOP=1 -v new_owner=contextindex_app < docker/postgres/transfer-ownership.sql
done
```

Στη συνέχεια:

1. Ορίστε στο `.env`: `CONTEXTINDEX_DB_USER=contextindex_app`, `CONTEXTINDEX_DB_PASSWORD=<new application password>` και
   `CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<the previous CONTEXTINDEX_DB_PASSWORD>` (ο υπερχρήστης `contextindex` διατηρεί τον κωδικό πρόσβασής του· η
   μεταβλητή διαβάζεται μόνο κατά την αρχικοποίηση ενός τόμου).
2. Εκκινήστε ξανά: `docker compose $F up -d`.
3. Επεξεργαστείτε την αποθηκευμένη σύνδεση PostgreSQL (**Διαχείριση → Συνδέσεις βάσεων δεδομένων**): <span class="ci-ui" data-key="ProvisioningUser">Χρήστης παροχής</span>
   `contextindex_app` με τον νέο κωδικό πρόσβασης και, στη συνέχεια, <span class="ci-ui" data-key="RetestConnection">Επανέλεγχος αποθηκευμένης σύνδεσης</span>. Όλοι οι έλεγχοι ολοκληρώνονται επιτυχώς και η
   σημείωση για τον υπερχρήστη δεν εμφανίζεται πλέον.
4. Προαιρετικά, αλλάξτε τον κωδικό πρόσβασης του υπερχρήστη (`ALTER ROLE contextindex PASSWORD '…'`), καθώς το ContextIndex τον γνώριζε μέχρι τώρα.

Το `docker/postgres/transfer-ownership.sql` μεταβιβάζει την κυριότητα της βάσης δεδομένων, των πινάκων, των προβολών, των ακολουθιών, των συναρτήσεων, των τύπων και των σχημάτων της (όχι των
αντικειμένων επεκτάσεων όπως το pgvector) και μπορεί να εκτελεστεί ξανά με ασφάλεια.

## Επαναφορά προηγούμενης έκδοσης {#rollback}

Η επαναφορά αποκαθιστά την κατάσταση πριν από την αναβάθμιση· οι αλλαγές που έγιναν μετά την αναβάθμιση χάνονται. Η παλιά έκδοση απορρίπτει μια αναβαθμισμένη
βάση δεδομένων (<span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span>), επομένως προηγείται η επαναφορά του αντιγράφου
ασφαλείας.

**SQLite (απευθείας εγκατάσταση ή Docker):** διακόψτε όλες τις διεργασίες και, στη συνέχεια, επαναφέρετε τα δεδομένα από τον φάκελο αντιγράφων ασφαλείας
(`<data>/backups/<timestamp>-pre-upgrade-<version>`):

```bash
contextindex backup verify <backup-folder>          # hashes and SQLite integrity; works with the new or the old version
cp <backup-folder>/management/contextindex.db <data>/contextindex.db
rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
cp -r <backup-folder>/keys/. <data>/keys/            # only if the key ring changed or was lost
cp <backup-folder>/database.json <data>/             # if present
# project databases from a manual backup: cp <backup-folder>/projects/*.db <data>/projects/ (and remove their -wal/-shm files)
```

Οι βάσεις δεδομένων έργων που αναβαθμίστηκαν αργότερα έχουν δικά τους αντίγραφα στο `<data>/projects/backups/<name>.v<version>.<timestamp>.db`. Στη συνέχεια, εκκινήστε την
παλιά έκδοση (Docker: επαναφέρετε το `CONTEXTINDEX_VERSION` στην προηγούμενη τιμή και εκτελέστε `docker compose up -d`).

**PostgreSQL:** διακόψτε όλες τις διεργασίες, επαναφέρετε τα αρχεία εξαγωγής (`pg_restore --clean --if-exists -d contextindex contextindex.dump`, αντίστοιχα για
κάθε βάση δεδομένων έργου), επαναφέρετε τα `keys/` και `database.json` εάν χρειάζεται και, στη συνέχεια, εκκινήστε την παλιά έκδοση.

## Αναβαθμίσεις που διακόπηκαν {#interrupted-upgrades}

| Διακοπή | Κατάσταση | Τι να κάνετε |
|---|---|---|
| Κατά τη δημιουργία του αντιγράφου ασφαλείας | Ένας φάκελος `<name>.partial` στον φάκελο αντιγράφων ασφαλείας· η βάση δεδομένων δεν έχει τροποποιηθεί | Εκκινήστε ξανά· διαγράψτε τον φάκελο `.partial`. |
| Μετά τη δημιουργία του αντιγράφου ασφαλείας, κατά τη μετεγκατάσταση | Κάθε μετεγκατάσταση είναι μια συναλλαγή: η βάση δεδομένων βρίσκεται στην τελευταία ολοκληρωμένη μετεγκατάσταση | Εκκινήστε ξανά· το παρωχημένο κλείδωμα μετεγκατάστασης αφαιρείται αυτόματα και δημιουργείται νέο αντίγραφο ασφαλείας. |
| Κατά την αναβάθμιση βάσης δεδομένων έργου | Η συναλλαγή αναιρέθηκε: η προηγούμενη έκδοση παραμένει άθικτη | Εκκινήστε ξανά. |
| Η διεργασία τερματίστηκε βίαια ενώ διατηρούσε το κλείδωμα σχήματος | Το λειτουργικό σύστημα ή ο διακομιστής αποδεσμεύει το κλείδωμα | Εκκινήστε ξανά. |

## Μηνύματα {#messages}

| Μήνυμα | Πού εμφανίζεται | Λύση |
|---|---|---|
| <span class="ci-msg">The PostgreSQL management database needs an upgrade to this ContextIndex version (…; pending migrations: …). ContextIndex cannot back up PostgreSQL itself: back up the database (pg_dump -Fc), then run 'contextindex migrate --confirm-backup' (Docker: docker compose run --rm --entrypoint contextindex contextindex migrate --confirm-backup), or set ContextIndex:Database:Migrations:AutomaticUpgrade=Always if backups are guaranteed otherwise. The previous version keeps working with the unchanged database.</span> | Web host κατά την εκκίνηση | [Διαδικασία για PostgreSQL](#postgresql-direct-installation-or-server) |
| <span class="ci-msg">Pending migrations: …. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | `contextindex migrate` | Δημιουργήστε αντίγραφα ασφαλείας και, στη συνέχεια, προσθέστε `--confirm-backup`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host) first.</span> | Άλλες εντολές CLI | Εκτελέστε `contextindex migrate` ή εκκινήστε τον web host μία φορά. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Τοπικός διακομιστής MCP | Συνήθως: ο πράκτορας εξακολουθεί να εκκινεί το **νέο** CLI ενώ εκτελείται ο web host της παλιάς έκδοσης ή το αντίστροφο. Εκκινήστε τον νέο web host μία φορά. |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Τοπικός διακομιστής MCP | Ο διακομιστής MCP χρησιμοποιεί διαφορετικό κατάλογο δεδομένων από τον web host (ορίστε το `ContextIndex__DataDirectory` στη διαμόρφωση MCP) ή το ContextIndex δεν έχει εκκινηθεί ποτέ. |
| <span class="ci-msg">The database schema needs an upgrade (pending migrations: …), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.</span> | Web host με `AutomaticUpgrade=Never` | Εκτελέστε `contextindex migrate`. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: it contains migrations this version (…) does not know (…). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Κάθε διεργασία παλαιότερης έκδοσης | Χρησιμοποιήστε τη νεότερη έκδοση ή [κάντε επαναφορά](#rollback). |
| <span class="ci-msg">The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | Κάθε διεργασία | Η σύνδεση παραπέμπει σε βάση δεδομένων άλλης εφαρμογής. Χρησιμοποιήστε μια κενή βάση δεδομένων. |
| `error: project '…' (…): …` και `… project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.` | `contextindex migrate` | Παρουσιάστηκε αποτυχία στις αναφερόμενες βάσεις δεδομένων έργων (μη προσβάσιμες, νεότερες, μη έγκυρες): δείτε το μήνυμα για καθεμία. |

## Σημειώσεις έκδοσης για την αλλαγή του περιβάλλοντος εκτέλεσης {#release-notes-of-the-runtime-change}

Το ContextIndex εκτελείται σε **.NET 11** (προηγουμένως εκτελούνταν σε .NET 10). Τα αρχεία της έκδοσης περιέχουν το περιβάλλον εκτέλεσης, επομένως δεν αλλάζει τίποτα στο
σύστημά σας. Η εικόνα του κοντέινερ μεταφέρθηκε από το Ubuntu 24.04 στο Ubuntu 26.04 (`mcr.microsoft.com/dotnet/aspnet:11.0`) και εξακολουθεί να εκτελείται με UID
1654 στη θύρα 8080 με `/data`· οι τόμοι και τα αρχεία `.env` δεν χρειάζονται αλλαγή. Οι δομήσεις από τον πηγαίο κώδικα απαιτούν το .NET 11 SDK.

## Σχετικές σελίδες {#related-pages}

- [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./backup-and-restore)
- [contextindex migrate](../cli/migrate) και [contextindex backup](../cli/backup)
- [Ενημερώσεις](../administration/updates): ο έλεγχος ενημερώσεων στη διεπαφή
