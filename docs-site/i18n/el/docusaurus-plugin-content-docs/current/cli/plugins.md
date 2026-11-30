---
title: "contextindex plugins"
description: "Παραθέστε, εγκαταστήστε, ενημερώστε και απεγκαταστήστε πακέτα προσθέτων από τη γραμμή εντολών, με την ίδια επικύρωση, πολιτική υπογραφών και αρχείο ελέγχου όπως στη Διαχείριση → Πρόσθετα."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Η εντολή `contextindex plugins` εκτελεί τις λειτουργίες πακέτων της ενότητας *Διαχείριση → Πρόσθετα* για χειριστές με πρόσβαση στον διακομιστή: την
ίδια επικύρωση, την ίδια πολιτική υπογραφών και το ίδιο αρχείο ελέγχου. Είναι χρήσιμη όταν η ανάπτυξη πακέτων γίνεται μέσω σεναρίων ή όταν
δεν είναι επιθυμητές οι μεταφορτώσεις μέσω του προγράμματος περιήγησης.

```text
contextindex plugins [list]
contextindex plugins install <package.cipkg>
contextindex plugins uninstall <plugin-id>
```

Οποιαδήποτε άλλη υποεντολή ή η απουσία ορίσματος εμφανίζει το μήνυμα <span class="ci-msg">error: Usage: contextindex plugins list | install
&lt;package.cipkg&gt; | uninstall &lt;plugin-id&gt;</span> (κωδικός εξόδου `2`).

:::danger[Τα πρόσθετα εκτελούνται με τα δικαιώματα του ContextIndex]

Το ContextIndex δέχεται μόνο πρόσθετα που έχει υπογράψει το ContextIndex. Ο διαχειριστής ελέγχει τα δικαιώματα και εγκρίνει την εγκατάσταση ή την ενημέρωση πριν εκτελεστεί το πρόσθετο. Τα ανυπόγραφα πρόσθετα επιτρέπονται μόνο στο περιβάλλον `Development`.

:::

## plugins list {#plugins-list}

```text
Plugin loading: enabled; directory: /srv/contextindex/plugins
Installation id: fc535d39-c8b6-4e56-88a7-157cc5ab74f3
acme.proto  1.2.0  not-approved  publisher: trusted ContextIndex  acme.proto/Acme.Proto.dll
```

- Γραμμή 1: αν είναι ενεργοποιημένη η φόρτωση προσθέτων. Όταν δεν είναι, η γραμμή εμφανίζει τη μεταβλητή που την ενεργοποιεί. Στη συνέχεια εμφανίζεται ο κατάλογος προσθέτων.
- `Installation id`: το αναγνωριστικό αυτής της εγκατάστασης, με το οποίο συνδέονται τα αδειοδοτημένα πρόσθετα.
- Μία γραμμή ανά πακέτο προσθέτου: αναγνωριστικό προσθέτου, έκδοση, **Κατάσταση**, επαλήθευση εκδότη και διαδρομή στον κατάλογο προσθέτων.
- Χωρίς πακέτα: <span class="ci-msg">No plugins installed.</span>

| Κατάσταση | Σημασία |
|---|---|
| `blocked-by-configuration` | Η φόρτωση προσθέτων είναι απενεργοποιημένη (`ContextIndex:Plugins:Enabled = false`). |
| `not-approved` | Εγκατεστημένο, σε αναμονή έγκρισης από διαχειριστή. |
| `changed` | Ένα αρχείο διαφέρει από το εγκεκριμένο: ελέγξτε το και εγκρίνετέ το ξανά. |
| `approved` | Εγκεκριμένο, αλλά δεν έχει φορτωθεί ακόμη. |
| `active` | Έχει φορτωθεί και εκτελείται. |
| `failed` | Η φόρτωση ή η καταχώριση απέτυχε· η εφαρμογή ιστού εμφανίζει την αιτία. |
| `requires-restart` | Η ενεργοποίηση ή η απενεργοποίηση τίθεται σε ισχύ μετά από επανεκκίνηση. |
| `update-available` | Έχει εγκατασταθεί νέα έκδοση· η ενεργή έκδοση συνεχίζει να εκτελείται μέχρι να εγκριθεί η νέα. |

| Εκδότης | Σημασία |
|---|---|
| `trusted <publisher>` | Υπογεγραμμένο με έμπιστο κλειδί εκδότη. |
| `untrusted` | Υπογεγραμμένο, αλλά με κλειδί που αυτή η εγκατάσταση δεν εμπιστεύεται. |
| `unsigned` | Χωρίς υπογραφή. |
| `invalid` | Η υπογραφή δεν αντιστοιχεί στο πακέτο. |
| `no manifest` | Δεν είναι πακέτο με αρχείο δήλωσης (για παράδειγμα, ένα μεμονωμένο συγκρότημα). |

## plugins install {#plugins-install}

Εγκαθιστά ένα πακέτο `.cipkg` ή **ενημερώνει** ένα εγκατεστημένο πρόσθετο στην έκδοση του πακέτου.

| Όρισμα / επιλογή | Αποτέλεσμα |
|---|---|
| `<package.cipkg>` | Διαδρομή του αρχείου πακέτου (οι σχετικές διαδρομές επιλύονται ως προς τον τρέχοντα φάκελο). |

Το πακέτο ελέγχεται ακριβώς όπως μια μεταφόρτωση στην εφαρμογή ιστού: όριο μεγέθους, αρχείο δήλωσης, το SHA-256 κάθε αρχείου σε αντιπαραβολή με το αρχείο δήλωσης,
ένα συγκρότημα προσθέτου στη ρίζα του πακέτου με σταθερό αναγνωριστικό που αντιστοιχεί στο αρχείο δήλωσης, συμβατότητα με αυτό το ContextIndex και η
υπογραφή του εκδότη. Στη συνέχεια, τα αρχεία μετακινούνται στο `<plugins>/<plugin-id>/`. Μια εφαρμογή ιστού που εκτελείται εμφανίζει το πακέτο αμέσως, χωρίς
επανεκκίνηση.

Έξοδος σε περίπτωση επιτυχίας:

```text
installed: acme.proto 1.2.0
Publisher: trusted 'ContextIndex', key 1a2b …
SHA-256: 3f…
Acme Proto 1.2.0 was installed. Review and approve it to activate it.
Approve it under Administration → Plugins; it runs only after the approval.
```

Η πρώτη λέξη είναι το αποτέλεσμα: `installed`, `updated` (με `(was <version>)`) ή `unchanged`
(<span class="ci-msg">This exact package is already installed.</span>). Για την ενημέρωση ενός ενεργού προσθέτου, το μήνυμα είναι
<span class="ci-msg">Version &lt;new&gt; was installed. Version &lt;old&gt; stays active until you approve the update; approving switches
without a restart.</span> Ακολουθούν προειδοποιήσεις στο stderr, για παράδειγμα <span class="ci-msg">warning: Another copy of this plugin is in the
plugins directory (&lt;path&gt;); remove it so that only one version can be approved.</span>

### Σφάλματα εγκατάστασης {#install-errors}

Όλα με κωδικό εξόδου `2`· ένα πακέτο που απορρίπτεται καταγράφεται στο αρχείο ελέγχου.

| Μήνυμα | Αιτία και λύση |
|---|---|
| <span class="ci-msg">error: '&lt;path&gt;' does not exist.</span> | Λανθασμένη διαδρομή αρχείου. |
| <span class="ci-msg">… The package signature is invalid - the package was modified after it was signed or the signature is damaged: …</span> | Το πακέτο άλλαξε ή υπέστη αλλοίωση. Λάβετέ το ξανά από τον εκδότη. |
| <span class="ci-msg">… The plugin is not compatible with this ContextIndex: …</span> | Το πρόσθετο χρειάζεται διαφορετικό API προσθέτων ή διαφορετική έκδοση του ContextIndex. |
| <span class="ci-msg">… The package is empty.</span> / <span class="ci-msg">The package is larger than &lt;n&gt; MB (ContextIndex:Plugins:MaxPackageSizeMegabytes).</span> | Κατεστραμμένο ή υπερβολικά μεγάλο αρχείο. |
| <span class="ci-msg">… The manifest lists '&lt;file&gt;', which is not in the package.</span>, <span class="ci-msg">'&lt;file&gt;' does not match the SHA-256 in the manifest.</span>, <span class="ci-msg">'&lt;file&gt;' is in the package but not listed in the manifest's files.</span> | Το πακέτο δεν αντιστοιχεί στο αρχείο δήλωσής του. |
| <span class="ci-msg">… The package contains no assembly with a public IContextIndexPlugin implementation.</span> και οι υπόλοιποι έλεγχοι συγκροτημάτων | Μη έγκυρο πακέτο προσθέτου· επικοινωνήστε με τον εκδότη. |
| <span class="ci-msg">… The folder for this plugin id already exists in the plugins directory and does not contain this plugin. Remove it first.</span> | Ένας ξένος φάκελος με το αναγνωριστικό του προσθέτου εμποδίζει την εγκατάσταση. |

## plugins uninstall {#plugins-uninstall}

Ανακαλεί τις εγκρίσεις του προσθέτου, το απενεργοποιεί και μετακινεί τον φάκελό του έξω από τον κατάλογο προσθέτων. Η άδεια χρήσης και τα προστατευμένα δεδομένα του
διατηρούνται, ώστε η επανεγκατάσταση να επαναφέρει ένα αδειοδοτημένο πρόσθετο.

| Έξοδος | Σημασία |
|---|---|
| <span class="ci-msg">The plugin was removed and deactivated without a restart. Its license and protected data are kept.</span> | Ολοκληρώθηκε. |
| <span class="ci-msg">The plugin was removed. It contributes source connectors or embedding providers and stays active until ContextIndex is restarted.</span> | Επανεκκινήστε την εφαρμογή ιστού για να το αποφορτώσετε. |

| Σφάλμα (κωδικός εξόδου `2`) | Αιτία |
|---|---|
| <span class="ci-msg">error: No installed plugin has this id.</span> | Λανθασμένο αναγνωριστικό· η εντολή `plugins list` εμφανίζει τα αναγνωριστικά. |
| <span class="ci-msg">error: This plugin lies directly in the plugins directory (not in its own folder); remove its files manually.</span> | Πρόσθετο που αντιγράφηκε χειροκίνητα στη ρίζα του καταλόγου. |
| <span class="ci-msg">error: The folder '&lt;folder&gt;' also contains other plugins (&lt;path&gt;); remove the files manually.</span> | Πολλά πρόσθετα μοιράζονται έναν φάκελο. |

## Δικαιώματα και διαπιστευτήρια {#permissions-and-credentials}

Τα δικαιώματα που δηλώνει ένα πρόσθετο (API προσθέτων 1.6: κεντρικοί υπολογιστές δικτύου, τελικά σημεία δικτύου, διαπιστευτήρια, ευαίσθητες δυνατότητες),
με τους ίδιους ελέγχους και το ίδιο αρχείο ελέγχου με τη *Διαχείριση → Πρόσθετα* ([Δικαιώματα](../administration/plugins.mdx#permissions)). Εκτελούνται
τοπικά στον κατάλογο δεδομένων ή, με το `--server`, σε διακομιστή που εκτελείται.

```text
contextindex plugins permissions [plugin-id] [--json]
contextindex plugins permission-grant <plugin-id> <permission-id[,permission-id…]|all> [--address <url>|network:@<name>=<url>,…]
contextindex plugins permission-deny <plugin-id> <permission-id[,permission-id…]|all> [--yes]
contextindex plugins credential-set <plugin-id> <name>
contextindex plugins credential-remove <plugin-id> <name> [--yes]
contextindex plugins approve <plugin-id> --grant <ids|all> [--deny <ids>] [--address <url>]
```

| Εντολή | Τι κάνει |
|---|---|
| `permissions` | Ένα μπλοκ ανά πρόσθετο: η σύνοψή του (`none`, `granted`, `limited`, `pending`, `denied`) και έπειτα μία γραμμή ανά δικαίωμα με την κατάστασή του, το αναγνωριστικό του (`network:<host>`, `network:@<endpoint>`, `credential:<name>`, `capability:<name>`), τα σχήματα και τις θύρες ή τη διεύθυνση του τελικού σημείου, αν έχει αποθηκευτεί τιμή για ένα διαπιστευτήριο (ποτέ την ίδια την τιμή) και τον σκοπό. |
| `permission-grant` | Εγκρίνει δικαιώματα· ένα τελικό σημείο δικτύου χρειάζεται τη διεύθυνσή του (`--address http://search.internal:8080`· εκτελέστε την ξανά με άλλη διεύθυνση για να το μεταφέρετε). Ένα πρόσθετο του οποίου όλα τα υποχρεωτικά δικαιώματα έχουν πλέον εγκριθεί ενεργοποιείται όταν είναι εγκεκριμένο. |
| `permission-deny` | Απορρίπτει δικαιώματα (ζητά πρώτα επιβεβαίωση)· ένα απορριφθέν υποχρεωτικό δικαίωμα κρατά το πρόσθετο απενεργοποιημένο. |
| `credential-set` | Καταχωρίζει ή αντικαθιστά ένα διαπιστευτήριο: η τιμή προέρχεται από μια προτροπή (χωρίς εμφάνιση των χαρακτήρων) ή από το `CONTEXTINDEX_SECRET`, κρυπτογραφείται στον διακομιστή και δεν εκτυπώνεται ποτέ. |
| `credential-remove` | Αφαιρεί ένα αποθηκευμένο διαπιστευτήριο (ζητά πρώτα επιβεβαίωση). |
| `approve --grant/--deny/--address` | Αποφασίζει για τα δικαιώματα μαζί με την έγκριση· κάθε δικαίωμα σε εκκρεμότητα χρειάζεται απόφαση. |

Τα σφάλματα εμφανίζονται ως `error: …` με μη μηδενικό κωδικό εξόδου, για παράδειγμα `error: Grant or deny every permission the plugin asks for: …`
ή `error: Enter the address of network:@search (Search service) to grant it.` Δείτε [Πρόσθετα](../administration/plugins).

## Άδειες και θέσεις {#licenses-and-seats}

Οι ενέργειες αδειών της *Διαχείρισης → Πρόσθετα* ([Άδειες](../administration/plugins.mdx#licenses)), με τους ίδιους ελέγχους και το ίδιο
αρχείο ελέγχου (ο φορέας είναι `cli:<χρήστης λειτουργικού συστήματος>`). Εκτελούνται τοπικά στον κατάλογο δεδομένων ή, με το `--server`,
σε διακομιστή που εκτελείται ([Αναφορά CLI](./reference.mdx#plugins)). Οι θέσεις ενεργοποιούνται online: το μηχάνημα που κάνει την
ενεργοποίηση χρειάζεται σύνδεση στο Διαδίκτυο (στην απομακρυσμένη λειτουργία, ο διακομιστής).

```text
contextindex plugins licenses
contextindex plugins license <plugin-id> [--json]
contextindex plugins license-set <plugin-id> <license.cilic>
contextindex plugins license-remove <plugin-id>
contextindex plugins license-settings [--warning-days n] [--email-rule any-administrator|specific-user] [--user <user-id>]
contextindex plugins seat-activate-online <plugin-id> --email <e-mail> [--seat n]
contextindex plugins seat-transfer <plugin-id> --email <e-mail>
contextindex plugins seat-deactivate <plugin-id> --out <file.ciseatrcpt> [--certificate <id>] [--reason <text>] [--online | --no-online] [--yes]
contextindex plugins seat-receipt <plugin-id> <receipt-id> --out <file.ciseatrcpt>
# Μόνο για ενεργοποίηση χωρίς σύνδεση (ContextIndex:Plugins:Licensing:AllowOfflineActivation και άδεια που εκδόθηκε για χρήση χωρίς σύνδεση):
contextindex plugins seat-claim <plugin-id> <seat>
contextindex plugins seat-request <plugin-id> --email <e-mail> --out <file.ciseatreq> [--seat n] [--replaces <receipt.ciseatrcpt>]
contextindex plugins seat-import <plugin-id> <seat.ciseat>
```

| Εντολή | Τι κάνει |
|---|---|
| `licenses` | Μία γραμμή ανά εγκατεστημένη άδεια: πρόσθετο, κατάσταση (`valid`, `expiring-soon`, `grace`, `expired`, `seat-not-activated`, `email-mismatch`, `hardware-changed`, …), αναγνωριστικό άδειας, κάτοχος, λήξη με τις ημέρες που απομένουν, θέσεις και η θέση αυτής της εγκατάστασης. |
| `license` | Μία άδεια: κατάσταση και αιτία, διάρκεια, e-mail πελάτη και αν αντιστοιχεί σε λογαριασμό (`MISMATCH: …` με την αιτία), πρόσθετα, γενεαλογία, πώς ενεργοποιούνται οι θέσεις, θέσεις, αυτή η θέση, η δέσμευση υλικού (`HARDWARE CHANGED` όταν η θέση είναι δεσμευμένη σε άλλο υλικό), πιστοποιητικά και αποδείξεις. Το `--json` τυπώνει το ίδιο έγγραφο με το HTTP API. |
| `license-set` | Εγκαθιστά, αντικαθιστά ή **ανανεώνει** μια άδεια· μια ανανέωση εφαρμόζεται χωρίς επανεγκατάσταση του πρόσθετου. |
| `license-settings` | Εμφανίζει ή αλλάζει την προειδοποίηση λήξης (ημέρες) και τον κανόνα αντιστοίχισης e-mail· δείχνει αν η ενεργοποίηση χωρίς σύνδεση επιτρέπεται σε αυτόν τον διακομιστή (ρύθμιση διακομιστή που δεν αλλάζει από εδώ). |
| `seat-activate-online` | Ενεργοποιεί μια θέση μέσω της υπηρεσίας αδειών που ορίζει η άδεια (μια δεσμευμένη θέση με `--seat`): το αίτημα περιέχει μόνο κατακερματισμούς των εξαρτημάτων υλικού αυτού του μηχανήματος· το πιστοποιητικό θέσης ελέγχεται και εισάγεται. Χωρίς σύνδεση: `error: No connection to the license service …` μετά τις επαναλήψεις. |
| `seat-transfer` | Μεταφέρει online σε αυτό το μηχάνημα τη θέση αυτής της εγκατάστασης που είναι δεσμευμένη σε άλλο υλικό (`hardware-changed`)· ο εκδότης περιορίζει τις μεταφορές ανά περίοδο. |
| `seat-deactivate` | Αποδεσμεύει τη θέση αυτού του μηχανήματος (ζητά πρώτα επιβεβαίωση· `--yes` για σενάρια), γράφει την υπογεγραμμένη απόδειξη και την αναφέρει στην υπηρεσία αδειών όταν η άδεια ορίζει μία (`--no-online`: όχι). |
| `seat-receipt` | Γράφει ξανά μια απόδειξη που δημιουργήθηκε νωρίτερα. |
| `seat-claim`, `seat-request`, `seat-import` | Μόνο για ενεργοποίηση χωρίς σύνδεση, κατόπιν συμφωνίας με τον εκδότη: ενεργοποιούν τοπικά μια δεσμευμένη θέση, γράφουν αίτημα ενεργοποίησης υπογεγραμμένο με το κλειδί της εγκατάστασης (το `--replaces` επισυνάπτει την απόδειξη μιας αποδεσμευμένης θέσης) και εισάγουν το πιστοποιητικό θέσης. Διαφορετικά απορρίπτονται: `error: Offline activation is switched off on this server: …`. |

Τα σφάλματα (καμία άδεια, ένα e-mail χωρίς λογαριασμό, ένα πιστοποιητικό για άλλη εγκατάσταση, μια απόρριψη της υπηρεσίας αδειών με τον
κωδικό της) εμφανίζονται ως `error: …` με μη μηδενικό κωδικό εξόδου.

## Παραδείγματα {#examples}

```bash
contextindex plugins install ./acme-proto-1.2.0.cipkg
contextindex plugins list
contextindex plugins uninstall acme.proto
```

PowerShell:

```powershell
contextindex plugins install .\acme-proto-1.2.0.cipkg
```

## Σχετικές σελίδες {#related-pages}

- [Πρόσθετα](../administration/plugins.mdx)
- [Αναφορά CLI](./index.md).