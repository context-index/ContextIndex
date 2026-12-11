---
title: "Χρήστες: setup-admin, setup-token, reset-password, reset-sign-in-methods, unlock"
description: "Δημιουργήστε τον πρώτο διαχειριστή χωρίς πρόγραμμα περιήγησης, εκδώστε νέο token ρύθμισης, επαναφέρετε έναν ξεχασμένο κωδικό πρόσβασης ή χαμένες μεθόδους σύνδεσης και καταργήστε ένα κλείδωμα σύνδεσης από τη γραμμή εντολών."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Αυτές οι εντολές διαχειρίζονται τοπικούς λογαριασμούς με άμεση πρόσβαση στον κατάλογο δεδομένων: για εγκαταστάσεις χωρίς γραφικό περιβάλλον, ρυθμίσεις μέσω script και
την ημέρα που ένας διαχειριστής αποκλείεται από τη σύνδεση. Προορίζονται για **τοπικούς λογαριασμούς** (όνομα χρήστη και κωδικός πρόσβασης)· οι χρήστες που συνδέονται με
εταιρικό SSO διαχειρίζονται από τον πάροχο ταυτότητας.

```text
contextindex setup-admin [user] [--display-name <name>] [--email <address>]
contextindex setup-token [--new]
contextindex reset-password <user>
contextindex reset-sign-in-methods <user>
contextindex unlock <user>
```

Οι `reset-password`, `unlock` και `reset-sign-in-methods` υπάρχουν και ως εντολές `users …` ([αναφορά εντολών](./reference.mdx#users)), που
λειτουργούν και με διακομιστή που εκτελείται.

Όπως κάθε εντολή, δέχονται το `--data <folder>` για τον κατάλογο δεδομένων ([Αναφορά CLI](./index.md)). Εκτελέστε τις με τον λογαριασμό που
εκτελεί τον web host, με τον αντίστοιχο κατάλογο δεδομένων: διαφορετικά, τροποποιούν μια άλλη, ενδεχομένως κενή, εγκατάσταση.

## Κωδικοί πρόσβασης {#passwords}

Οι `setup-admin` και `reset-password` λαμβάνουν τον κωδικό πρόσβασης από τη μεταβλητή περιβάλλοντος **`CONTEXTINDEX_ADMIN_PASSWORD`** όταν είναι
ορισμένη, διαφορετικά τον ζητούν στο τερματικό χωρίς να εμφανίζουν τους χαρακτήρες που πληκτρολογείτε (το Backspace λειτουργεί, το Enter ολοκληρώνει την εισαγωγή).

- Προτροπές: <span class="ci-msg">Administrator password (min. 12 characters):</span> και <span class="ci-msg">New password (min. 12
  characters):</span>. Ο κωδικός πρόσβασης ζητείται **μία φορά**· δεν υπάρχει επιβεβαίωση, επομένως πληκτρολογήστε προσεκτικά.
- Όταν η είσοδος ανακατευθύνεται (script, διοχέτευση, `docker compose exec -T`), δεν εμφανίζεται προτροπή και η εντολή σταματά με
  <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span>
- Οι κανόνες για τον κωδικό πρόσβασης είναι ίδιοι με της εφαρμογής web: τουλάχιστον **12 χαρακτήρες** με τουλάχιστον **4 διαφορετικούς χαρακτήρες**· δεν
  απαιτούνται συγκεκριμένες κατηγορίες χαρακτήρων. Μια μεγάλη φράση πρόσβασης είναι αποδεκτή.

:::warning[Κρατήστε τον κωδικό πρόσβασης εκτός ιστορικού και αρχείων καταγραφής]

Μια μεταβλητή περιβάλλοντος που ορίζεται στη γραμμή εντολών καταλήγει στο ιστορικό του κελύφους. Προτιμήστε την προτροπή στις διαδραστικές συνεδρίες· στα script,
διαβάστε την τιμή από έναν χώρο αποθήκευσης μυστικών και καταργήστε τον ορισμό της στη συνέχεια.

:::

## setup-admin {#setup-admin}

Δημιουργεί τον **πρώτο διαχειριστή** μιας εγκατάστασης που δεν έχει ακόμη χρήστες: τον ίδιο λογαριασμό με αυτόν που δημιουργείται στο βήμα λογαριασμού της
[ρύθμισης πρώτης εκτέλεσης](../getting-started/first-run-setup).

| Όρισμα / επιλογή | Προεπιλογή | Αποτέλεσμα |
|---|---|---|
| `user` | `admin` | Το όνομα χρήστη του διαχειριστή. |
| `--display-name <name>` | το όνομα χρήστη | Το όνομα που εμφανίζεται στη διεπαφή. |
| `--email <address>` | καμία | Προαιρετική διεύθυνση email. Όταν παρέχεται, αποθηκεύεται ως επιβεβαιωμένη. |

Σε περίπτωση επιτυχίας: <span class="ci-msg">Administrator '&lt;user&gt;' created.</span> (και η γραμμή αρχείου καταγραφής
<span class="ci-msg">First-run setup completed: administrator '&lt;user&gt;' created</span>), και στη συνέχεια οι **10
κωδικοί ανάκτησης** του διαχειριστή, οι οποίοι εκτυπώνονται μόνο αυτή τη φορά:

```text
Administrator 'admin' created.

Recovery codes (shown only now - save them somewhere safe, e.g. a password manager or a printout):

   1. k7m2q-xr4td
   2. …
  10. …

If you forget your password, you can reset it only with one of these codes (each works once; sign-in page:
'Use a recovery code'), by another administrator, or on the server with 'contextindex reset-password'.
A reset link by e-mail exists only when e-mail (SMTP) is set up under Administration > Notifications.
```

Στη συνέχεια, η εφαρμογή web εμφανίζει τη σελίδα σύνδεσης αντί για τη σελίδα ρύθμισης· το token ρύθμισης δεν χρειάζεται πλέον. Στα script, αποθηκεύστε τους κωδικούς
στον χώρο αποθήκευσης μυστικών σας αντί για ένα αρχείο καταγραφής build.

:::info[Τι θα ζητούσε επίσης η ρύθμιση μέσω προγράμματος περιήγησης]

Η `setup-admin` δημιουργεί μόνο τον λογαριασμό. Οι υπόλοιπες επιλογές της ρύθμισης πρώτης εκτέλεσης διατηρούν τις προεπιλογές τους: η βάση δεδομένων είναι αυτή που
το CLI [χρησιμοποιεί πάντα](./index.md#the-database) (ορισμένη από τις ρυθμίσεις, αλλιώς αποθηκευμένη στο `database.json`, αλλιώς SQLite στον κατάλογο δεδομένων) και οι υπόλοιπες ρυθμίσεις
αλλάζουν αργότερα στη *Διαχείριση*. Για να χρησιμοποιήσετε το PostgreSQL από την αρχή, ορίστε τα `ContextIndex__Database__Provider` και
`ContextIndex__Database__ConnectionString` τόσο για το CLI όσο και για την εφαρμογή web πριν εκτελέσετε την `setup-admin`.

:::

| Μήνυμα | Κωδικός εξόδου | Αιτία και λύση |
|---|---|---|
| <span class="ci-msg">error: An administrator already exists.</span> | `2` | Η εγκατάσταση έχει ήδη χρήστες. Συνδεθείτε ή χρησιμοποιήστε την `reset-password`. |
| <span class="ci-msg">error: Validation failed: password: Passwords must be at least 12 characters.</span> | `2` | Ο κωδικός πρόσβασης είναι πολύ μικρός. Οι υπόλοιποι κανόνες κωδικών πρόσβασης αναφέρονται με τον ίδιο τρόπο, για παράδειγμα <span class="ci-msg">Passwords must use at least 4 different characters.</span> |
| <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span> | `2` | Δεν υπάρχει τερματικό για την προτροπή. |

Docker, χωρίς τερματικό:

```bash
docker compose exec -T -e CONTEXTINDEX_ADMIN_PASSWORD='<password>' contextindex contextindex setup-admin admin
```

Με τερματικό (ζητά τον κωδικό πρόσβασης):

```bash
docker compose exec contextindex contextindex setup-admin admin --display-name "Ada Admin" --email ada@example.org
```

## setup-token {#setup-token}

Εμφανίζει ή ανανεώνει το **Token ρύθμισης** μίας χρήσης μιας νέας εγκατάστασης ([Ρύθμιση πρώτης εκτέλεσης](../getting-started/first-run-setup#the-setup-token)).
Χρήσιμο όταν το token στο αρχείο καταγραφής έχει λήξει ή το αρχείο καταγραφής δεν είναι προσβάσιμο.

| Εντολή | Αποτέλεσμα |
|---|---|
| `contextindex setup-token` | Αναφέρει αν ένα token είναι έγκυρο: <span class="ci-msg">A setup token is valid until ….</span>, <span class="ci-msg">The last setup token has expired.</span> ή <span class="ci-msg">No setup token has been issued yet.</span>, και πού το εκτυπώνει ο διακομιστής. Αποθηκεύεται μόνο η τιμή κατακερματισμού, επομένως το ίδιο το token δεν μπορεί να εμφανιστεί ξανά. |
| `contextindex setup-token --new` | Εκδίδει ένα νέο token και το εκτυπώνει στο ίδιο πλαίσιο αναγγελίας με τον διακομιστή (με τη διεύθυνση ρύθμισης όταν έχει οριστεί το `ContextIndex:PublicBaseUrl`). Το προηγούμενο token παύει να λειτουργεί. Καταγράφεται στο αρχείο ελέγχου ως `setup.token-issued` (ποτέ η τιμή του). |

```bash
sudo -u contextindex contextindex setup-token --new --data /var/lib/contextindex   # Linux service
docker compose exec contextindex contextindex setup-token --new                    # Docker
```

| Μήνυμα | Κωδικός εξόδου | Αιτία |
|---|---|---|
| <span class="ci-msg">error: Setup is complete: an administrator exists, so no setup token is needed or accepted.</span> | `2` | Η ρύθμιση έχει ολοκληρωθεί· συνδεθείτε. |

## reset-password {#reset-password}

Ορίζει νέο κωδικό πρόσβασης για έναν τοπικό χρήστη, **καταργεί ένα κλείδωμα** και μηδενίζει τον μετρητή αποτυχημένων συνδέσεων. Οι υπάρχουσες συνεδρίες του χρήστη
αποσυνδέονται (η σφραγίδα ασφαλείας αλλάζει) και η επαναφορά καταγράφεται στο αρχείο ελέγχου (`user.password-reset`, εκτελών `cli`).

Έξοδος: <span class="ci-msg">Password reset; the account is unlocked and existing sessions are signed out.</span> Για έναν τοπικό λογαριασμό,
επίσης <span class="ci-msg">At the next sign-in the user saves a new set of recovery codes (the old ones no longer work).</span> Οι δεύτεροι
παράγοντες και τα κλειδιά πρόσβασης διατηρούνται· δείτε την [reset-sign-in-methods](#reset-sign-in-methods).

| Μήνυμα | Κωδικός εξόδου | Αιτία |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-password &lt;user&gt;</span> | `2` | Δεν δόθηκε όνομα χρήστη. |
| <span class="ci-msg">error: User not found.</span> | `2` | Δεν υπάρχει χρήστης με αυτό το όνομα χρήστη (το όνομα χρήστη, όχι το εμφανιζόμενο όνομα ή το email). |
| <span class="ci-msg">error: Passwords must be at least 12 characters.</span> | `2` | Ο νέος κωδικός πρόσβασης παραβιάζει έναν κανόνα κωδικών πρόσβασης (πολλοί κανόνες παρατίθενται σε μία γραμμή). |

```bash
contextindex reset-password admin
```

PowerShell 7, με τον κωδικό πρόσβασης από προτροπή του κελύφους που αποκρύπτει τους χαρακτήρες (για παράδειγμα, σε απομακρυσμένη συνεδρία χωρίς κονσόλα για το
CLI):

```powershell
$env:CONTEXTINDEX_ADMIN_PASSWORD = Read-Host -Prompt "New password" -MaskInput
contextindex reset-password admin
Remove-Item Env:CONTEXTINDEX_ADMIN_PASSWORD
```

## reset-sign-in-methods {#reset-sign-in-methods}

Η έσχατη λύση όταν ένας χρήστης έχει χάσει κάθε δεύτερο παράγοντα (τηλέφωνο, κλειδί ασφαλείας) **και** τους κωδικούς ανάκτησης, και κανένας διαχειριστής δεν μπορεί να εκτελέσει την ενέργεια στη
διεπαφή ([Επαναφορά μεθόδων σύνδεσης](../administration/users-and-access#reset-sign-in-methods)). Αφαιρεί κάθε κλειδί πρόσβασης και δεύτερο
παράγοντα ενός τοπικού λογαριασμού, τερματίζει τις συνεδρίες του και καταργεί τις απομνημονευμένες συσκευές· στην επόμενη σύνδεση ο χρήστης αποθηκεύει νέους κωδικούς ανάκτησης και ρυθμίζει
ξανά έναν δεύτερο παράγοντα, αν απαιτείται. Ο κωδικός πρόσβασης δεν αλλάζει. Καταγράφεται στο αρχείο ελέγχου ως `user.sign-in-methods-reset`.

Έξοδος: <span class="ci-msg">The second factors and passkeys of '&lt;user&gt;' were removed; existing sessions are signed out.</span>
<span class="ci-msg">At the next sign-in the user saves a new set of recovery codes and sets up a second factor again if one is
required.</span>

| Μήνυμα | Κωδικός εξόδου | Αιτία |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-sign-in-methods &lt;user&gt;</span> | `2` | Δεν δόθηκε όνομα χρήστη. |
| <span class="ci-msg">error: User not found.</span> | `2` | Λανθασμένο όνομα χρήστη. |
| <span class="ci-msg">error: The account signs in with an identity provider; its sign-in methods are managed there.</span> | `2` | Λογαριασμός ενιαίας σύνδεσης. |

## unlock {#unlock}

Καταργεί ένα **κλείδωμα σύνδεσης** χωρίς να αλλάζει τον κωδικό πρόσβασης. Μετά από 5 αποτυχημένες συνδέσεις, ένας λογαριασμός κλειδώνεται για 15 λεπτά· η `unlock`
τερματίζει αμέσως το κλείδωμα και μηδενίζει τον μετρητή. Καταγράφεται στο αρχείο ελέγχου ως `user.unlocked`. Στη διεπαφή web, οι διαχειριστές κάνουν το
ίδιο με το κουμπί [Ξεκλείδωμα](../administration/users-and-access.mdx#unlock-an-account) ενός κλειδωμένου λογαριασμού.

Έξοδος: <span class="ci-msg">User '&lt;user&gt;' unlocked.</span> Η εντολή εκτελείται επιτυχώς ακόμη και όταν ο λογαριασμός δεν ήταν κλειδωμένος.

| Μήνυμα | Κωδικός εξόδου | Αιτία |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex unlock &lt;user&gt;</span> | `2` | Δεν δόθηκε όνομα χρήστη. |
| <span class="ci-msg">error: User not found.</span> | `2` | Λανθασμένο όνομα χρήστη. |

Η `unlock` δεν ενεργοποιεί έναν λογαριασμό με κατάσταση **Απενεργοποιημένο**· ένας διαχειριστής τον ενεργοποιεί από τη *Διαχείριση → Χρήστες & πρόσβαση*.

## Ποιοι μπορούν να εκτελούν αυτές τις εντολές {#who-may-run-these-commands}

Οποιοσδήποτε μπορεί να εκτελέσει το CLI με πρόσβαση στον κατάλογο δεδομένων και στη βάση δεδομένων. Αυτό είναι σκόπιμο: οι εντολές αποτελούν την οδό ανάκτησης
όταν κανένας διαχειριστής δεν μπορεί να συνδεθεί. Προστατεύστε ανάλογα τον κατάλογο δεδομένων (και τα διαπιστευτήρια του PostgreSQL)· δείτε την
[Ασφάλεια και έλεγχος](../administration/security-and-audit.mdx).

## Σχετικές σελίδες {#related-pages}

- [Ρύθμιση πρώτης εκτέλεσης](../getting-started/first-run-setup).
- [Ανάκτηση κωδικού πρόσβασης](../administration/password-recovery.mdx): όλοι οι τρόποι για να αποκτήσετε ξανά πρόσβαση σε έναν λογαριασμό.
- [Χρήστες και πρόσβαση](../administration/users-and-access.mdx).
- [Προβλήματα σύνδεσης](../troubleshooting/sign-in-problems.mdx).
- [Αναφορά CLI](./index.md): κατάλογος δεδομένων, βάση δεδομένων και κωδικοί εξόδου.
