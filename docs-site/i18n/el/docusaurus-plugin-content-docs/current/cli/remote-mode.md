---
title: "Απομακρυσμένη λειτουργία και κλειδιά API"
description: "Εκτελέστε το contextindex έναντι του HTTP API ενός διακομιστή που εκτελείται, με ένα κλειδί API: --server, CONTEXTINDEX_API_KEY, εύρη κλειδιών, έκδοση κλειδιών στον διακομιστή και ποιες εντολές απαιτούν διακομιστή που εκτελείται."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Στην **απομακρυσμένη λειτουργία** μια εντολή καλεί το HTTP API ενός διακομιστή ContextIndex που εκτελείται, αντί να λειτουργεί η ίδια στον κατάλογο δεδομένων. Χρησιμοποιήστε τη
από άλλον υπολογιστή, από pipelines CI και scripts, καθώς και για οτιδήποτε κρατά στη μνήμη ένας διακομιστής που εκτελείται: τις συσκευές των φορτωμένων
μοντέλων, το περιβάλλον εκτέλεσης της συνομιλίας, τις εκτελέσεις ευρετηρίασης, τον χώρο αποθήκευσης καταγραφών, την πολιτική σύνδεσης, τα κανάλια ειδοποιήσεων και την παρακολούθηση.

```bash
export CONTEXTINDEX_SERVER=https://contextindex.example.org
export CONTEXTINDEX_API_KEY=cix_...            # or: --api-key-file ~/.config/contextindex/key
contextindex projects list
contextindex embedding hardware pin multilingual-e5-small gpu:nvidia-0
contextindex runs show 3f2c... --watch
```

## Επιλογή λειτουργίας {#choosing-the-mode}

| Τι δίνετε | Λειτουργία |
|---|---|
| Τίποτα | **Τοπική**: ο κατάλογος δεδομένων (`--data`, `ContextIndex__DataDirectory` ή η προεπιλογή) και η βάση δεδομένων του. |
| `--server <url>` ή `CONTEXTINDEX_SERVER` | **Απομακρυσμένη** για κάθε εντολή που διαθέτει απομακρυσμένη λειτουργία. Οι εντολές που είναι μόνο τοπικές (`migrate`, `backup`, `setup-admin`, `setup-token`, `service`, `mcp`, `info`, `version`, `support`) αγνοούν το `CONTEXTINDEX_SERVER` και απορρίπτουν το `--server`. |

Τα `--server` και `--data` αλληλοαποκλείονται. Μια εντολή που είναι μόνο απομακρυσμένη, χωρίς διακομιστή, σταματά με
<span class="ci-msg">error: '&lt;command&gt;' changes or reads the live state of a running server: pass --server &lt;url&gt; (or set
CONTEXTINDEX_SERVER) and an API key (CONTEXTINDEX_API_KEY or --api-key-file &lt;file&gt;).</span> Η αναφορά δείχνει τη λειτουργία κάθε
εντολής: [αναφορά εντολών](./reference.mdx).

## Το κλειδί API {#the-api-key}

Το κλειδί προέρχεται από το **`CONTEXTINDEX_API_KEY`** ή από ένα αρχείο που δίνεται με το **`--api-key-file <file>`** (το αρχείο περιέχει μόνο το κλειδί). Σκόπιμα
δεν υπάρχει επιλογή με το ίδιο το κλειδί: θα κατέληγε στο ιστορικό του κελύφους και στη λίστα διεργασιών. Φροντίστε το αρχείο να είναι αναγνώσιμο μόνο
από εσάς (`chmod 600`). Το CLI το στέλνει ως `Authorization: Bearer cix_…`· τα αιτήματα με κλειδί δεν χρειάζονται κεφαλίδα CSRF.

Το κλειδί καθορίζει τι επιτρέπεται να κάνουν οι απομακρυσμένες εντολές, ποτέ περισσότερα από όσα επιτρέπεται να κάνει ο κάτοχός του στη διεπαφή ιστού:

| Εύρος | Απομακρυσμένες εντολές |
|---|---|
| `read` (κάθε κλειδί) | `search`, `documents …`, `entities …`, `tables show`, `graph …`, `projects stats`, `projects structure`, `indexing status` |
| `write` | Επιπλέον οι μη διαχειριστικές ενέργειες του κατόχου: `projects show/update/enable/disable/folders/links/git`, `index`, `runs …`, `chat …`, `account …`, `alerts …`, `reports …`, `monitoring project/quality/usage` |
| `admin` | Επιπλέον η διαχείριση συστήματος: `users …`, `permissions …`, `sign-in …`, `settings …`, `models …`, `embedding …`, `chat models …`, `monitoring …`, `logs …`, `audit …`, `notifications …`, `updates …`, `plugins …`, `projects add/remove`, `api-keys create` για άλλους χρήστες. Μόνο κλειδιά διαχειριστών. |

Τα εύρη εξηγούνται στη σελίδα [Έλεγχος ταυτότητας](../http-api/authentication.md#key-scopes). Ένα κλειδί που απορρίπτεται τερματίζει την εντολή με κωδικό εξόδου `4`:
<span class="ci-msg">error: Forbidden (403): … An API key needs the write scope for management and the admin scope for administration
(contextindex api-keys create --scope ...).</span>

## Έκδοση κλειδιών {#api-keys}

| Πού | Πώς |
|---|---|
| Διεπαφή ιστού | *Πρόσβαση API* (το μενού του λογαριασμού σας): όνομα, έργα, λήξη και **Πρόσβαση**: μόνο ανάγνωση, ανάγνωση και εγγραφή ή διαχείριση συστήματος. |
| Στον διακομιστή (τοπική λειτουργία) | `contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90`. Η τοπική λειτουργία μπορεί να εκδώσει κλειδί για οποιονδήποτε υπάρχοντα χρήστη, όπως το `reset-password` μπορεί να επαναφέρει οποιονδήποτε κωδικό πρόσβασης: όποιος μπορεί να εκτελέσει το CLI στον κατάλογο δεδομένων έχει ήδη πλήρη εμπιστοσύνη. Γι' αυτό η τοπική λειτουργία ζητά και τα τρία: `--user`, `--scope` και `--expires-in-days` (ή `--no-expiry`). |
| Απομακρυσμένα | Το `contextindex api-keys create --name ci --scope write` δημιουργεί κλειδί για τον κάτοχο του ίδιου του κλειδιού· με το εύρος `admin` και για άλλους χρήστες (`--user`), ποτέ με περισσότερα εύρη από το κλειδί που καλεί. |

Το μυστικό εκτυπώνεται **μία φορά**, μόνο του στην τυπική έξοδο (τα υπόλοιπα πηγαίνουν στην τυπική έξοδο σφαλμάτων), ώστε να μπορεί να αποθηκευτεί:

```bash
contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90 > ci.key
chmod 600 ci.key
contextindex projects list --server https://contextindex.example.org --api-key-file ci.key
```

Το `api-keys list` εμφανίζει id, πρόθεμα, κάτοχο, εύρη, έργα, λήξη και τελευταία χρήση· το `api-keys revoke <id or prefix>` ανακαλεί ένα κλειδί αμέσως.
Κάθε δημιουργία και ανάκληση κλειδιού καταγράφεται στο αρχείο ελέγχου (`apikey.created` με τα εύρη, τον κάτοχο και τη λήξη· `apikey.revoked`).

## Ποιος είναι ο εκτελών {#actor}

| Λειτουργία | Εκτελών στο αρχείο ελέγχου | Κανάλι |
|---|---|---|
| Τοπική | `cli:<operating-system user>` | `cli` |
| Απομακρυσμένη | Ο κάτοχος του κλειδιού API (με το id του κλειδιού) | `api` |

Κάθε εντολή που αλλάζει την κατάσταση γράφει την ίδια εγγραφή ελέγχου με την ίδια ενέργεια στη διεπαφή ιστού· η αναφορά τις παραθέτει ανά εντολή.

## Σφάλματα και κωδικοί εξόδου {#errors}

Οι απαντήσεις προβλήματος του διακομιστή γίνονται μία γραμμή `error:` με το μήνυμα του διακομιστή και τα πεδία ενός σφάλματος επικύρωσης, για παράδειγμα
<span class="ci-msg">error: Validation failed. name: A name of 1-100 characters is required. (400)</span>. Κωδικοί εξόδου: `2` για αιτήματα που
απορρίφθηκαν (`400`, `404`, `409`), `3` όταν ο διακομιστής δεν είναι προσβάσιμος ή απαντά `5xx` ή `429`, `4` για `401` και `403`
([όλοι οι κωδικοί εξόδου](./index.md#exit-codes)).

## Σχετικές σελίδες {#related-pages}

- [Αναφορά CLI](./index.md) και η [αναφορά εντολών](./reference.mdx).
- [Έλεγχος ταυτότητας](../http-api/authentication.md): συνεδρίες, κλειδιά API, εύρη και ποιος επιτρέπεται να καλεί τι.
- `docs/CLI-API-PARITY.md` στον πηγαίο κώδικα: κάθε ενέργεια της διεπαφής ιστού με το τελικό σημείο και την εντολή της.
