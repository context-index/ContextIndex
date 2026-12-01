---
title: "contextindex info και version"
description: "Τι εμφανίζει η εντολή contextindex info για μια εγκατάσταση και οι δύο μορφές της εντολής version."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

## info {#info}

Η εντολή `contextindex info` εμφανίζει τα στοιχεία της εγκατάστασης που βλέπει αυτή η κλήση CLI, ως JSON στην τυπική έξοδο. Είναι η πρώτη εντολή που πρέπει να εκτελέσετε
όταν το CLI, ο διακομιστής MCP και η εφαρμογή ιστού φαίνεται να διαφωνούν: δείχνει ποιον κατάλογο δεδομένων και ποια βάση δεδομένων χρησιμοποιεί
πραγματικά το CLI.

```text
contextindex info [--json] [--data <data-directory>]
```

Το JSON είναι η μοναδική μορφή· μπορείτε να δώσετε την επιλογή `--json` για να το δηλώσετε ρητά (τα σενάρια που τη χρησιμοποιούν συνεχίζουν να λειτουργούν). Όλα τα ονόματα ιδιοτήτων είναι σε
camelCase.

```json
{
  "version": "0.9.0-dev+4be403cf29bb",
  "channel": "dev",
  "commit": "4be403cf29bb1f767a1f6c7edcdb452a9f5295aa",
  "buildTime": "2026-11-22T20:41:12Z",
  "buildTimeApproximate": true,
  "runtime": ".NET 11.0.0",
  "runtimeIdentifier": "linux-x64",
  "pluginApi": 1,
  "dataDirectory": "/home/ada/.local/share/contextindex",
  "database": "Sqlite",
  "databaseSource": "default",
  "connection": "Data Source=/home/ada/.local/share/contextindex/contextindex.db;Foreign Keys=True",
  "projects": 1,
  "models": [
    { "id": "multilingual-e5-small", "displayName": "multilingual-e5-small (int8, 384 dimensions)", "installed": true },
    { "id": "multilingual-e5-small-fp16", "displayName": "multilingual-e5-small (fp16, 384 dimensions, GPU)", "installed": false }
  ]
}
```

(Η λίστα `models` εμφανίζεται εδώ συντομευμένη· περιέχει μία καταχώριση ανά μοντέλο του καταλόγου.)

| Πεδίο | Σημασία |
|---|---|
| `version` | Η έκδοση του προϊόντος, όπως ακριβώς είναι (το `+` μιας έκδοσης ανάπτυξης δεν αποδίδεται πλέον με την ακολουθία διαφυγής `\u002B`). |
| `channel` | `stable`, `prerelease` ή `dev` (build ανάπτυξης). |
| `commit` | Το commit του Git από το οποίο δημιουργήθηκε το build. |
| `buildTime` | Πότε δημιουργήθηκε το build (UTC, ISO 8601). |
| `buildTimeApproximate` | `true` όταν το build δεν κατέγραψε ώρα και το `buildTime` είναι η χρονική σήμανση του αρχείου του συγκροτήματος (build ανάπτυξης)· τότε η εντολή `contextindex version` εμφανίζει `(file time)`. |
| `runtime` | Το περιβάλλον εκτέλεσης .NET, για παράδειγμα `.NET 11.0.0`. |
| `runtimeIdentifier` | Το αναγνωριστικό περιβάλλοντος εκτέλεσης του build: `win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`, … |
| `pluginApi` | Η έκδοση του API προσθέτων ως προς την οποία ελέγχονται τα πρόσθετα. |
| `dataDirectory` | Ο κατάλογος δεδομένων που χρησιμοποιείται (δείτε [τον κατάλογο δεδομένων](./index.md#the-data-directory)). |
| `database` | `Sqlite` ή `PostgreSql`. |
| `databaseSource` | Από πού προέρχεται η επιλογή: `configuration` (μεταβλητές περιβάλλοντος), `database.json` (αποθηκεύεται από τη ρύθμιση πρώτης εκτέλεσης ή από τη *Διαχείριση → Βάση δεδομένων*) ή `default` (SQLite στον κατάλογο δεδομένων). |
| `connection` | Η συμβολοσειρά σύνδεσης της βάσης δεδομένων διαχείρισης, με τον κωδικό πρόσβασης **αποκρυμμένο**. |
| `projects` | Αριθμός έργων. |
| `models` | Κάθε μοντέλο ενσωματώσεων του καταλόγου με τα `id`, `displayName` και την ένδειξη αν είναι `installed` σε αυτόν τον κατάλογο δεδομένων. |

Τα πεδία από `buildTime` έως `pluginApi` είναι τα στοιχεία που εμφανίζει η εντολή `contextindex version`, επομένως η `info` αρκεί από μόνη της για να περιγράψει μια εγκατάσταση σε μια αναφορά
σφάλματος. Οι παλαιότερες εκδόσεις δεν τα περιλάμβαναν, έγραφαν `"Id"` δίπλα στο `"installed"` και απέδιδαν το `+` της έκδοσης με ακολουθία διαφυγής.

Η `info` χρειάζεται μια βάση δεδομένων που μπορεί να ανοίξει: αν το σχήμα είναι παρωχημένο, σταματά με το [μήνυμα σχήματος](./index.md#schema-rules)· χρησιμοποιήστε
τότε την εντολή `contextindex migrate status`.

:::tip[Σύγκριση με την εφαρμογή ιστού]

Εκτελέστε την `info` στο ίδιο περιβάλλον με τη διεργασία που ελέγχετε, για παράδειγμα με τις μεταβλητές της
ρύθμισης παραμέτρων του πελάτη MCP ή μέσα στο κοντέινερ (`docker compose exec contextindex contextindex info`). Αν τα `dataDirectory` ή `connection`
διαφέρουν από αυτά στη *Διαχείριση → Βάση δεδομένων* της εφαρμογής ιστού, το CLI ή ο διακομιστής MCP χρησιμοποιεί άλλα δεδομένα.

:::

## version {#version}

```text
contextindex version
contextindex --version
```

Η εντολή `contextindex version` εμφανίζει τρεις γραμμές:

```text
ContextIndex 0.9.0-dev+4be403cf29bb (dev, commit 4be403cf29bb, built 2026-11-22T20:41:12Z (file time))
Runtime: .NET 11.0.0 (win-x64)
Plugin API: 1
```

- Γραμμή 1: έκδοση, κανάλι, συντομευμένο αναγνωριστικό commit και ώρα δημιουργίας του build. Το `(file time)` σημαίνει ότι η ώρα δημιουργίας του build είναι η χρονική σήμανση του αρχείου του συγκροτήματος,
  επειδή το build δεν κατέγραψε ώρα (build ανάπτυξης).
- `Runtime`: το περιβάλλον εκτέλεσης .NET και το αναγνωριστικό περιβάλλοντος εκτέλεσης του build.
- `Plugin API`: η έκδοση του API προσθέτων ως προς την οποία ελέγχονται τα πρόσθετα.

Η `contextindex --version` (χωρίς εντολή) εμφανίζει **μόνο τον αριθμό έκδοσης**, για χρήση σε σενάρια:

```text
0.9.0-dev+4be403cf29bb
```

Καμία από τις δύο δεν χρειάζεται κατάλογο δεδομένων ή βάση δεδομένων· και οι δύο τερματίζονται με κωδικό εξόδου `0`. Η έκδοση είναι ίδια σε κάθε τμήμα μιας εγκατάστασης:
η εφαρμογή ιστού, το HTTP API, και οι δύο μεταφορές MCP και το CLI αναφέρουν την ίδια τιμή.

## Σχετικές σελίδες {#related-pages}

- [Αναφορά CLI](./index.md): ρύθμιση παραμέτρων, κατάλογος δεδομένων και βάση δεδομένων.
- [contextindex migrate](./migrate.md): η κατάσταση του σχήματος.
- [Ενημερώσεις](../administration/updates.mdx): νέες εκδόσεις.
