---
title: "contextindex projects"
description: "Παραθέστε, δημιουργήστε και αφαιρέστε έργα από τη γραμμή εντολών: προδιαγραφή φακέλου, χρονοδιαγράμματα, μηνύματα επικύρωσης και παραδείγματα."
---

Η εντολή `contextindex projects` διαχειρίζεται έργα χωρίς την εφαρμογή ιστού: για ρυθμίσεις μέσω σεναρίων, περιέκτες και διακομιστές χωρίς πρόγραμμα περιήγησης. Η
εφαρμογή ιστού εμφανίζει αμέσως τα έργα που δημιουργούνται εδώ και προσφέρει όλες τις ρυθμίσεις που δεν διαθέτει το CLI (περιγραφές, συνδέσμους, επεκτάσεις,
εξαιρέσεις, αποθήκευση, δικαιώματα).

```text
contextindex projects list
contextindex projects add <id> [--name <name>] [--schedule Manual|Interval|Watch|Inherit] --folder <spec> [--folder <spec> ...]
contextindex projects remove <id>
```

Η εντολή `contextindex projects` χωρίς υποεντολή ισοδυναμεί με `projects list`. Κάθε άλλη υποεντολή αποτυγχάνει με
<span class="ci-msg">σφάλμα: Άγνωστη υποεντολή projects. Χρησιμοποιήστε list, add ή remove.</span> (κωδικός εξόδου `2`).

## projects list {#projects-list}

Εμφανίζει κάθε έργο με τους φακέλους του:

```text
shop  Shop system  (enabled, Inherit)
    - docs: /srv/sources/shop-system [Mixed, git Auto]
    - mirror:  [Mixed, git RemoteMirror main, remote https://git.example.org/platform.git]
```

Γραμμή 1: αναγνωριστικό, όνομα, `enabled` ή `disabled` και το χρονοδιάγραμμα (`Inherit`, `Manual`, `Interval` ή `Watch`). Για κάθε φάκελο: όνομα, διαδρομή,
είδος (`Documentation`, `Code`, `Mixed`), Λειτουργία Git (`Auto`, `WorkingTree`, `Ref`, `RemoteMirror`, `None`), το ref όταν έχει οριστεί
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
| `name=path` | απαιτείται, πρώτο | Το Όνομα φακέλου (1–63 πεζά λατινικά γράμματα, ψηφία, `-` ή `_`, μοναδικό στο έργο· τα κεφαλαία μετατρέπονται σε πεζά) και η **απόλυτη** διαδρομή του όπως τη βλέπει αυτό το σύστημα (ή ο περιέκτης). Για ένα απομακρυσμένο κατοπτρικό αντίγραφο αφήστε τη διαδρομή κενή: `mirror=`. |
| `kind=` | `documentation` | `documentation`, `code` ή `mixed`. |
| `ref=` | – | Ένας κλάδος, μια ετικέτα ή ένα commit: ευρετηριάζει αυτό το ref από αντικείμενα Git, με Λειτουργία Git `Ref`, ποτέ από το δέντρο εργασίας. |
| `remote=` | – | Το URL ενός απομακρυσμένου αποθετηρίου (`https://`, `ssh://` ή `git@host:path`, χωρίς διαπιστευτήρια): το ContextIndex διατηρεί ένα ιδιωτικό κατοπτρικό αντίγραφο στον κατάλογο δεδομένων και ευρετηριάζει το ref, με Λειτουργία Git `RemoteMirror`. Απαιτεί `ref=` (πριν ή μετά από αυτό). |
| `scope=` | `local` | `local` ή `approved`. Οι εγκεκριμένες πηγές είναι αυτές που λαμβάνουν οι πράκτορες με `approvedOnly=true`. |
| `git=` | προκύπτει από τα υπόλοιπα τμήματα, δείτε παρακάτω | Ρητός ορισμός για τη Λειτουργία Git: `Auto`, `WorkingTree`, `Ref`, `RemoteMirror` ή `None` (απλό σύστημα αρχείων ακόμη και μέσα σε αποθετήριο). |

Τα τμήματα διαχωρίζονται με `;`, τα κενά γύρω τους αφαιρούνται και στις τιμές δεν γίνεται διάκριση πεζών-κεφαλαίων (εκτός από τα ονόματα, τις διαδρομές, τα ref και τα
URL). Το `name=path` προηγείται· **τα υπόλοιπα τμήματα μπορούν να εμφανίζονται με οποιαδήποτε σειρά**, το καθένα το πολύ μία φορά. Η Λειτουργία Git προκύπτει από τα τμήματα,
όχι από τη σειρά τους:

1. `git=` όταν δίνεται·
2. διαφορετικά `RemoteMirror` όταν υπάρχει `remote=`·
3. διαφορετικά `Ref` όταν υπάρχει `ref=`·
4. διαφορετικά `Auto`.

Επομένως, τα `ref=main;remote=<url>` και `remote=<url>;ref=main` ορίζουν το ίδιο απομακρυσμένο κατοπτρικό αντίγραφο. (Οι προηγούμενες εκδόσεις εφάρμοζαν τα τμήματα από αριστερά προς τα
δεξιά και το τελευταίο από τα `ref=` και `remote=` καθόριζε τη λειτουργία.) Τα μοτίβα συμπερίληψης και εξαίρεσης, το μέγιστο μέγεθος αρχείου και ο χειρισμός του `.gitignore`
διατηρούν τις προεπιλογές τους· αλλάξτε τα στην εφαρμογή ιστού.

Σε περίπτωση επιτυχίας: <span class="ci-msg">Το έργο «&lt;id&gt;» δημιουργήθηκε με &lt;n&gt; φάκελο(-ους).</span> Το έργο δεν έχει ευρετηριαστεί ακόμη: εκτελέστε
[`contextindex index <id>`](./index-command.md) ή αφήστε την ευρετηρίαση να εκτελεστεί μέσω του χρονοδιαγράμματός του στην εφαρμογή ιστού.

### Μηνύματα επικύρωσης {#validation-messages}

Τα σφάλματα επικύρωσης ξεκινούν με <span class="ci-msg">σφάλμα: Η επικύρωση απέτυχε:</span> και ακολουθούν ζεύγη `field: message`, διαχωρισμένα με
`;`. Κωδικός εξόδου `2`.

| Μήνυμα | Αιτία |
|---|---|
| <span class="ci-msg">Id: Χρησιμοποιήστε 1-63 πεζά λατινικά γράμματα, ψηφία, '-' ή '_' (με αρχικό χαρακτήρα γράμμα ή ψηφίο).</span> | Το αναγνωριστικό περιέχει κενά ή άλλους χαρακτήρες, ξεκινά με `-` ή `_` ή είναι πολύ μεγάλο. |
| <span class="ci-msg">Id: Υπάρχει ήδη έργο με αναγνωριστικό «&lt;id&gt;».</span> | Το αναγνωριστικό χρησιμοποιείται ήδη. |
| <span class="ci-msg">Name: Απαιτείται όνομα 1-120 χαρακτήρων.</span> | Το `--name` είναι κενό ή πολύ μεγάλο. |
| <span class="ci-msg">Folders: Ένα έργο μπορεί να έχει έως 64 φακέλους πηγών.</span> | Υπερβολικά πολλές επιλογές `--folder`. |
| <span class="ci-msg">Folders: Το όνομα φακέλου «&lt;name&gt;» χρησιμοποιείται δύο φορές.</span> | Δύο φάκελοι με το ίδιο όνομα. |
| <span class="ci-msg">Folders: Ο φάκελος «&lt;path&gt;» έχει ρυθμιστεί περισσότερες από μία φορές με την ίδια λειτουργία.</span> | Η ίδια διαδρομή δύο φορές με την ίδια λειτουργία Git και το ίδιο ref. |
| <span class="ci-msg">Folders[&lt;name&gt;].Name: Χρησιμοποιήστε 1-63 πεζά λατινικά γράμματα, ψηφία, '-' ή '_'.</span> | Μη έγκυρο όνομα φακέλου. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: Η διαδρομή πρέπει να είναι απόλυτη (όπως τη βλέπει ο διακομιστής).</span> | Σχετική διαδρομή όπως `./docs`. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: Ο φάκελος δεν υπάρχει ή δεν είναι προσβάσιμος από τον διακομιστή.</span> | Λανθασμένη διαδρομή ή έλλειψη δικαιωμάτων για τον χρήστη που εκτελεί το CLI. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: Απαιτείται κλάδος, ετικέτα ή commit κατά την ευρετηρίαση ενός Git ref.</span> | `git=Ref` χωρίς `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: Απαιτείται κλάδος, ετικέτα ή commit για απομακρυσμένα κατοπτρικά αντίγραφα.</span> | `remote=` χωρίς `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: Το Git ref περιέχει μη υποστηριζόμενους χαρακτήρες.</span> | Ένα ref που ξεκινά με `-`, περιέχει `..` ή έχει άλλη μη ασφαλή μορφή. |
| <span class="ci-msg">Folders[&lt;name&gt;].RemoteUrl: Απαιτείται URL απομακρυσμένου αποθετηρίου (https://host/path, ssh://host/path ή git@host:path) χωρίς ενσωματωμένα διαπιστευτήρια.</span> | Μη υποστηριζόμενο URL ή URL που περιέχει κωδικό πρόσβασης. |

Άλλα σφάλματα:

| Μήνυμα | Αιτία |
|---|---|
| <span class="ci-msg">σφάλμα: Χρήση: contextindex projects add &lt;id&gt; [--name N] [--schedule Manual\|Interval\|Watch\|Inherit] --folder name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode] ...</span> | Δεν δόθηκε αναγνωριστικό. |
| <span class="ci-msg">σφάλμα: Ο φάκελος «&lt;spec&gt;» πρέπει να ξεκινά με name=path (name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode]).</span> | Το πρώτο τμήμα μιας τιμής `--folder` δεν περιέχει `=` ή όνομα. |
| <span class="ci-msg">σφάλμα: Φάκελος «&lt;spec&gt;»: το «&lt;part&gt;» πρέπει να έχει τη μορφή key=value (…).</span> | Ένα μεταγενέστερο τμήμα χωρίς `=` ή χωρίς τιμή (οι προηγούμενες εκδόσεις τερματίζονταν απροσδόκητα σε αυτό το σημείο). |
| <span class="ci-msg">σφάλμα: Φάκελος «&lt;spec&gt;»: το «&lt;key&gt;=» δίνεται δύο φορές.</span> | Ένα τμήμα εμφανίζεται δύο φορές. |
| <span class="ci-msg">σφάλμα: Φάκελος «&lt;spec&gt;»: άγνωστο τμήμα «&lt;key&gt;=». Χρησιμοποιήστε kind=, ref=, remote=, scope= ή git= (…).</span> | Ένα τμήμα με ορθογραφικό λάθος. |
| <span class="ci-msg">σφάλμα: Φάκελος «&lt;spec&gt;»: το «&lt;value&gt;» δεν είναι έγκυρη τιμή kind=. Χρησιμοποιήστε μία από τις τιμές: documentation, code, mixed.</span> | Άγνωστη τιμή `kind=`· το ίδιο ισχύει για τα `scope=` (`local, approved`) και `git=` (`Auto, WorkingTree, Ref, RemoteMirror, None`). |
| Ένα μήνυμα πολιτικής πηγών, για παράδειγμα <span class="ci-msg">Οι διαδρομές δικτύου (UNC) γίνονται αποδεκτές μόνο κάτω από μια ρητά επιτρεπόμενη ρίζα UNC. …</span> | Η διαδρομή βρίσκεται εκτός των επιτρεπόμενων ριζών πηγών (`ContextIndex__AllowedSourceRoots__*`), είναι διαδρομή συσκευής, μη έγκυρος σύνδεσμος ή ο ίδιος ο κατάλογος δεδομένων, ή το απομακρυσμένο σύστημα δεν επιτρέπεται (`ContextIndex__Git__AllowedRemoteHosts__*`). Το μήνυμα αναφέρει την καταχώριση ρύθμισης που θα το επέτρεπε. Δείτε την [Ενίσχυση ασφάλειας](../administration/security-hardening.md). |

## projects remove {#projects-remove}

```text
contextindex projects remove <id>
```

Διαγράφει το έργο και τα δεδομένα του ευρετηρίου του και το αφαιρεί από τα δικαιώματα, τα πεδία εφαρμογής κλειδιών API, τους συνδέσμους έργων, τις εκτελέσεις και τα διαγνωστικά. Η
βάση δεδομένων του έργου χαρακτηρίζεται **Αποσυρμένη**, χωρίς να διαγράφεται: το αρχείο ή η βάση δεδομένων PostgreSQL διατηρείται μέχρι ένας διαχειριστής να την αφαιρέσει από τη διαδρομή
*Διαχείριση → Συνδέσεις βάσεων δεδομένων*. **Τα αρχεία πηγών και τα αποθετήρια δεν τροποποιούνται ποτέ.** Έξοδος:
<span class="ci-msg">Αφαιρέθηκε (τα δεδομένα ευρετηρίου διαγράφηκαν· τα αρχεία πηγών παρέμειναν ανέπαφα).</span> Δεν εμφανίζεται προτροπή επιβεβαίωσης· η διαγραφή
καταγράφεται στο αρχείο ελέγχου.

| Μήνυμα | Αιτία |
|---|---|
| <span class="ci-msg">σφάλμα: Χρήση: contextindex projects remove &lt;id&gt;</span> | Δεν δόθηκε αναγνωριστικό. |
| <span class="ci-msg">σφάλμα: Το έργο «&lt;id&gt;» δεν βρέθηκε.</span> | Λανθασμένο αναγνωριστικό. |

## Παραδείγματα {#examples}

bash:

```bash
contextindex projects add shop --name "Shop system" \
  --folder "docs=/srv/sources/shop/docs;kind=documentation" \
  --folder "api=/srv/sources/shop/src;kind=code;ref=main;scope=approved"
contextindex projects add platform --schedule Interval \
  --folder "mirror=;kind=mixed;ref=main;remote=https://git.example.org/platform.git"
contextindex projects list
contextindex projects remove shop
```

PowerShell (χαρακτήρας backtick για αλλαγές γραμμής):

```powershell
contextindex projects add shop --name "Shop system" `
  --folder "docs=D:\Sources\shop\docs;kind=documentation" `
  --folder "api=D:\Sources\shop\src;kind=code;ref=main;scope=approved"
```

Docker (διαδρομές όπως έχουν προσαρτηθεί στον περιέκτη):

```bash
docker compose exec contextindex contextindex projects add shop --folder "docs=/sources/shop;kind=mixed"
```

## Σχετικές σελίδες {#related-pages}

- [Έργα](../user-guide/projects.mdx) στον οδηγό χρήστη: όλες οι ρυθμίσεις έργου.
- [contextindex index](./index-command.md).
- [Αναφορά CLI](./index.md): ρυθμίσεις και κωδικοί εξόδου.
