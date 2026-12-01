---
title: "contextindex projects"
description: "Δημιουργήστε, εμφανίστε, ενημερώστε και αφαιρέστε έργα από τη γραμμή εντολών: η προδιαγραφή φακέλου και η ανίχνευση του είδους του, φάκελοι, σύνδεσμοι, χρονοδιαγράμματα, μηνύματα επικύρωσης και παραδείγματα."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Η εντολή `contextindex projects` διαχειρίζεται έργα χωρίς την εφαρμογή ιστού: για ρυθμίσεις μέσω σεναρίων, κοντέινερ και διακομιστές χωρίς πρόγραμμα περιήγησης. Διαθέτει
κάθε ρύθμιση των σελίδων έργων: όνομα, περιγραφή, χρονοδιάγραμμα, ενεργοποίηση, φακέλους με τους κανόνες αρχείων τους, συνδέσμους, το μοντέλο
ενσωματώσεων και τη βάση δεδομένων του έργου. Τοπικά λειτουργεί στον κατάλογο δεδομένων (μια εφαρμογή ιστού που εκτελείται ενημερώνεται αμέσως για την αλλαγή)· με το
`--server` χρησιμοποιεί το HTTP API ([Απομακρυσμένη λειτουργία](./remote-mode.md)).

```text
contextindex projects list | show <id> | stats <id>
contextindex projects add <id> [--name <name>] [--description <text>] [--schedule Manual|Interval|Watch|Inherit] [--interval-minutes <n>]
                         [--folder <spec> ...] [--storage sqlite|postgresql|shared] [--embedding-model <id>] [--index]
contextindex projects update <id> [--name …] [--description …] [--schedule …] [--interval-minutes …] [--enabled true|false]
                         [--embedding-profile <id>|default] [--embedding-model <id>]
contextindex projects enable <id> | disable <id> | remove <id>
contextindex projects folders list|add|update|remove …    contextindex projects links list|add|remove …
contextindex projects git <id> | structure <id>            contextindex projects embedding … | storage …   (remote)
```

Η εντολή `contextindex projects` χωρίς υποεντολή ισοδυναμεί με `projects list`. Κάθε υποεντολή με τις επιλογές της:
[αναφορά εντολών](./reference.mdx#projects).

## projects list {#projects-list}

Εμφανίζει κάθε έργο με τους φακέλους του:

```text
shop  Shop system  (enabled, Inherit)
    - docs: /srv/sources/shop-system [Mixed, git Auto]
    - mirror:  [Mixed, git RemoteMirror main, remote https://git.example.org/platform.git]
```

Γραμμή 1: αναγνωριστικό, όνομα, `enabled` ή `disabled` και το χρονοδιάγραμμα (`Inherit`, `Manual`, `Interval` ή `Watch`). Για κάθε φάκελο: όνομα, διαδρομή,
είδος (`Documentation`, `Code`, `Mixed`), λειτουργία Git (`Auto`, `WorkingTree`, `Ref`, `RemoteMirror`, `None`), το ref όταν έχει οριστεί
και, για ένα απομακρυσμένο κατοπτρικό αντίγραφο, το απομακρυσμένο URL του. Χωρίς έργα: καμία έξοδος, κωδικός εξόδου `0`.

## projects add {#projects-add}

Δημιουργεί ένα έργο στον προεπιλεγμένο χώρο αποθήκευσης έργων της εγκατάστασης (*Διαχείριση → Βάση δεδομένων*).

| Όρισμα / επιλογή | Προεπιλογή | Αποτέλεσμα |
|---|---|---|
| `<id>` | απαιτείται | Το αναγνωριστικό έργου: 1–63 πεζά λατινικά γράμματα, ψηφία, `-` ή `_`, με αρχικό χαρακτήρα γράμμα ή ψηφίο. Τα κεφαλαία μετατρέπονται σε πεζά (το `Shop` γίνεται `shop`). Δεν μπορεί να αλλάξει αργότερα. |
| `--name <name>` | το αναγνωριστικό | Το εμφανιζόμενο όνομα, 1–120 χαρακτήρες. |
| `--schedule <mode>` | `Inherit` | `Inherit` (το προεπιλεγμένο χρονοδιάγραμμα των ρυθμίσεων), `Manual`, `Interval` ή `Watch`. Δεν γίνεται διάκριση πεζών-κεφαλαίων· μια άγνωστη τιμή μετατρέπεται σε `Inherit` χωρίς μήνυμα. Με το `Interval`, το διάστημα είναι το προεπιλεγμένο διάστημα των ρυθμίσεων· αλλάξτε το στην εφαρμογή ιστού. |
| `--folder <spec>` | καμία | Ένας φάκελος πηγών· επαναλάβετε την επιλογή για περισσότερους φακέλους (έως 64). Μπορείτε να δημιουργήσετε ένα έργο χωρίς φακέλους και να το συμπληρώσετε στην εφαρμογή ιστού. |

### Η προδιαγραφή φακέλου {#the-folder-specification}

```text
name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
```

| Τμήμα | Προεπιλογή | Σημασία |
|---|---|---|
| `name=path` | απαιτείται, πρώτο | Το όνομα φακέλου (1–63 πεζά λατινικά γράμματα, ψηφία, `-` ή `_`, μοναδικό στο έργο· τα κεφαλαία μετατρέπονται σε πεζά) και η **απόλυτη** διαδρομή του όπως τη βλέπει αυτός ο υπολογιστής (ή το κοντέινερ). Για ένα απομακρυσμένο κατοπτρικό αντίγραφο αφήστε τη διαδρομή κενή: `mirror=`. |
| `kind=` | από τα αρχεία, δείτε παρακάτω | `documentation`, `code` ή `mixed`. |
| `ref=` | – | Ένας κλάδος, μια ετικέτα ή ένα commit: ευρετηριάζει αυτό το ref από αντικείμενα Git, με λειτουργία Git `Ref`, ποτέ από το δέντρο εργασίας. |
| `remote=` | – | Το URL ενός απομακρυσμένου αποθετηρίου (`https://`, `ssh://` ή `git@host:path`, χωρίς διαπιστευτήρια): το ContextIndex διατηρεί ένα ιδιωτικό κατοπτρικό αντίγραφο στον κατάλογο δεδομένων και ευρετηριάζει το ref, με λειτουργία Git `RemoteMirror`. Απαιτεί `ref=` (πριν ή μετά από αυτό). |
| `scope=` | `local` | `local` ή `approved`. Οι εγκεκριμένες πηγές είναι αυτές που λαμβάνουν οι πράκτορες με `approvedOnly=true`. |
| `git=` | προκύπτει από τα υπόλοιπα τμήματα, δείτε παρακάτω | Ρητός ορισμός της λειτουργίας Git: `Auto`, `WorkingTree`, `Ref`, `RemoteMirror` ή `None` (απλό σύστημα αρχείων ακόμη και μέσα σε αποθετήριο). |

Τα τμήματα διαχωρίζονται με `;`, τα κενά γύρω τους αφαιρούνται και στις τιμές δεν γίνεται διάκριση πεζών-κεφαλαίων (εκτός από τα ονόματα, τις διαδρομές, τα ref και τα
URL). Το `name=path` προηγείται· **τα υπόλοιπα τμήματα μπορούν να εμφανίζονται με οποιαδήποτε σειρά**, το καθένα το πολύ μία φορά. Η λειτουργία Git προκύπτει από τα τμήματα,
όχι από τη σειρά τους:

1. `git=` όταν δίνεται·
2. διαφορετικά `RemoteMirror` όταν υπάρχει `remote=`·
3. διαφορετικά `Ref` όταν υπάρχει `ref=`·
4. διαφορετικά `Auto`.

Επομένως, τα `ref=main;remote=<url>` και `remote=<url>;ref=main` ορίζουν το ίδιο απομακρυσμένο κατοπτρικό αντίγραφο. (Οι προηγούμενες εκδόσεις εφάρμοζαν τα τμήματα από αριστερά προς τα
δεξιά και το τελευταίο από τα `ref=` και `remote=` καθόριζε τη λειτουργία.) Τα μοτίβα συμπερίληψης και εξαίρεσης, το μέγιστο μέγεθος αρχείου και ο χειρισμός του `.gitignore`
διατηρούν τις προεπιλογές τους· αλλάξτε τα στην εφαρμογή ιστού.

Σε περίπτωση επιτυχίας: <span class="ci-msg">Project '&lt;id&gt;' created with &lt;n&gt; folder(s).</span> Το έργο δεν έχει ευρετηριαστεί ακόμη: εκτελέστε
[`contextindex index <id>`](./index-command.md) ή αφήστε την ευρετηρίαση να εκτελεστεί μέσω του χρονοδιαγράμματός του στην εφαρμογή ιστού.

### Το είδος του φακέλου {#the-folder-kind}

Το είδος καθορίζει ποια αρχεία ευρετηριάζονται: ένας φάκελος τεκμηρίωσης ευρετηριάζει τις επεκτάσεις τεκμηρίωσης (και το `.sql`), ένας φάκελος κώδικα τις
επεκτάσεις κώδικα (και τα αρχεία README), ένας μικτός φάκελος και τα δύο. Χωρίς `kind=`, το CLI εξετάζει τον φάκελο (έως 5.000 αρχεία, παραλείποντας
κρυφούς φακέλους, `node_modules`, `bin`, `obj`, `build` και παρόμοιους) και επιλέγει:

| Εύρημα | Είδος |
|---|---|
| Κυρίως αρχεία κώδικα (αρχεία τεκμηρίωσης κάτω από 20 %) | `code` |
| Κυρίως αρχεία τεκμηρίωσης (αρχεία κώδικα κάτω από 20 %) | `documentation` |
| Πραγματικό μερίδιο και των δύο ή κανενός | `mixed` |
| Απομακρυσμένο κατοπτρικό αντίγραφο (`remote=`) | `mixed` |

Αναφέρει τι επέλεξε στην τυπική έξοδο σφαλμάτων, για παράδειγμα <span class="ci-msg">note: Folder 'src': kind=code (412 code files, 9
documentation files; add ;kind=... to choose).</span> Ένας φάκελος που δεν μπορεί να διαβαστεί σε αυτόν τον υπολογιστή (για παράδειγμα μια διαδρομή διακομιστή στην απομακρυσμένη
λειτουργία) χρειάζεται `kind=`: <span class="ci-msg">error: Folder 'docs': '/srv/docs' cannot be read here to choose its kind; add ;kind=code,
;kind=documentation or ;kind=mixed.</span>

### Μηνύματα επικύρωσης {#validation-messages}

Τα σφάλματα επικύρωσης ξεκινούν με <span class="ci-msg">error: Validation failed:</span> και ακολουθούν ζεύγη `field: message`, διαχωρισμένα με
`;`. Κωδικός εξόδου `2`.

| Μήνυμα | Αιτία |
|---|---|
| <span class="ci-msg">Id: Use 1-63 lowercase letters, digits, '-' or '_' (starting with a letter or digit).</span> | Το αναγνωριστικό περιέχει κενά ή άλλους χαρακτήρες, ξεκινά με `-` ή `_` ή είναι πολύ μεγάλο. |
| <span class="ci-msg">Id: A project with id '&lt;id&gt;' already exists.</span> | Το αναγνωριστικό χρησιμοποιείται ήδη. |
| <span class="ci-msg">Name: A name of 1-120 characters is required.</span> | Το `--name` είναι κενό ή πολύ μεγάλο. |
| <span class="ci-msg">Folders: A project can have at most 64 source folders.</span> | Υπερβολικά πολλές επιλογές `--folder`. |
| <span class="ci-msg">Folders: Folder name '&lt;name&gt;' is used twice.</span> | Δύο φάκελοι με το ίδιο όνομα. |
| <span class="ci-msg">Folders: The folder '&lt;path&gt;' is configured more than once with the same mode.</span> | Η ίδια διαδρομή δύο φορές με την ίδια λειτουργία Git και το ίδιο ref. |
| <span class="ci-msg">Folders[&lt;name&gt;].Name: Use 1-63 lowercase letters, digits, '-' or '_'.</span> | Μη έγκυρο όνομα φακέλου. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The path must be absolute (as seen by the server).</span> | Σχετική διαδρομή όπως `./docs`. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The folder does not exist or is not accessible to the server.</span> | Λανθασμένη διαδρομή ή έλλειψη δικαιωμάτων για τον χρήστη που εκτελεί το CLI. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required when indexing a Git ref.</span> | `git=Ref` χωρίς `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required for remote mirrors.</span> | `remote=` χωρίς `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: The Git ref contains unsupported characters.</span> | Ένα ref που ξεκινά με `-`, περιέχει `..` ή έχει άλλη μη ασφαλή μορφή. |
| <span class="ci-msg">Folders[&lt;name&gt;].RemoteUrl: A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required.</span> | Μη υποστηριζόμενο URL ή URL που περιέχει κωδικό πρόσβασης. |

Άλλα σφάλματα:

| Μήνυμα | Αιτία |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects add &lt;id&gt; [--name &lt;text&gt;] …</span> | Δεν δόθηκε αναγνωριστικό. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;' must start with name=path (name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode]).</span> | Το πρώτο τμήμα μιας τιμής `--folder` δεν περιέχει `=` ή όνομα. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;part&gt;' must look like key=value (…).</span> | Ένα μεταγενέστερο τμήμα χωρίς `=` ή χωρίς τιμή (οι προηγούμενες εκδόσεις τερματίζονταν απροσδόκητα σε αυτό το σημείο). |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;key&gt;=' is given twice.</span> | Ένα τμήμα εμφανίζεται δύο φορές. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': unknown part '&lt;key&gt;='. Use kind=, ref=, remote=, scope= or git= (…).</span> | Ένα τμήμα με ορθογραφικό λάθος. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;value&gt;' is not a valid kind= value. Use one of: documentation, code, mixed.</span> | Άγνωστη τιμή `kind=`· το ίδιο ισχύει για τα `scope=` (`local, approved`) και `git=` (`Auto, WorkingTree, Ref, RemoteMirror, None`). |
| Ένα μήνυμα πολιτικής πηγών, για παράδειγμα <span class="ci-msg">Network (UNC) paths are only accepted under an explicitly allowed UNC root. …</span> | Η διαδρομή βρίσκεται εκτός των επιτρεπόμενων ριζών πηγών (`ContextIndex__AllowedSourceRoots__*`), είναι διαδρομή συσκευής, σπασμένος σύνδεσμος ή ο ίδιος ο κατάλογος δεδομένων, ή ο απομακρυσμένος host δεν επιτρέπεται (`ContextIndex__Git__AllowedRemoteHosts__*`). Το μήνυμα αναφέρει την καταχώριση διαμόρφωσης που θα το επέτρεπε. Δείτε την [Ενίσχυση ασφάλειας](../administration/security-hardening.md). |

## projects remove {#projects-remove}

```text
contextindex projects remove <id>
```

Διαγράφει το έργο και τα δεδομένα του ευρετηρίου του και το αφαιρεί από τα δικαιώματα, τα εύρη των κλειδιών API, τους συνδέσμους έργων, τις εκτελέσεις και τα διαγνωστικά. Η
βάση δεδομένων του έργου χαρακτηρίζεται **Αποσυρμένη**, χωρίς να διαγράφεται: το αρχείο ή η βάση δεδομένων PostgreSQL διατηρείται μέχρι ένας διαχειριστής να την αφαιρέσει από τη διαδρομή
*Διαχείριση → Συνδέσεις βάσεων δεδομένων*. **Τα αρχεία πηγών και τα αποθετήρια δεν τροποποιούνται ποτέ.** Έξοδος:
<span class="ci-msg">Removed (index data deleted; source files untouched).</span> Όπως η διεπαφή ιστού, ζητά πρώτα επιβεβαίωση
(<span class="ci-msg">Delete project '&lt;id&gt;' and its index data (the source files stay)? [y/N]</span>)· τα scripts χωρίς τερματικό
προσθέτουν `--yes`. Η διαγραφή καταγράφεται στο αρχείο ελέγχου.

| Μήνυμα | Αιτία |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects remove &lt;id&gt;</span> | Δεν δόθηκε αναγνωριστικό. |
| <span class="ci-msg">error: Delete project '&lt;id&gt;' and its index data (the source files stay)? Repeat with --yes to confirm (no terminal to ask on).</span> | Δεν υπάρχει τερματικό ούτε `--yes`. |
| <span class="ci-msg">error: Project '&lt;id&gt;' was not found.</span> | Λανθασμένο αναγνωριστικό. |

## Παραδείγματα {#examples}

bash:

```bash
contextindex projects add shop --name "Shop system" \
  --folder "docs=/srv/sources/shop/docs;kind=documentation" \
  --folder "api=/srv/sources/shop/src;kind=code;ref=main;scope=approved"
contextindex projects add platform --schedule Interval \
  --folder "mirror=;kind=mixed;ref=main;remote=https://git.example.org/platform.git"
contextindex projects list
contextindex projects update shop --description "Shop system: docs and API" --schedule Watch
contextindex projects folders update shop api --exclude "**/generated/**"
contextindex projects remove shop --yes
```

PowerShell (χαρακτήρας backtick για αλλαγές γραμμής):

```powershell
contextindex projects add shop --name "Shop system" `
  --folder "docs=C:\Sources\shop\docs;kind=documentation" `
  --folder "api=C:\Sources\shop\src;kind=code;ref=main;scope=approved"
```

Docker (διαδρομές όπως έχουν προσαρτηθεί στο κοντέινερ):

```bash
docker compose exec contextindex contextindex projects add shop --folder "docs=/sources/shop;kind=mixed"
```

## Σχετικές σελίδες {#related-pages}

- [Έργα](../user-guide/projects.mdx) στον οδηγό χρήστη: όλες οι ρυθμίσεις έργου.
- [contextindex index](./index-command.md).
- [Αναφορά CLI](./index.md): διαμόρφωση και κωδικοί εξόδου.
