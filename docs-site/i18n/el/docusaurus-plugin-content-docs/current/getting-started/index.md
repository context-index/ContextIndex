---
title: "Τα πρώτα βήματα"
description: "Ξεκινήστε εδώ: τι κάνει το ContextIndex, τι χρειάζεται ο υπολογιστής σας και η διαδρομή από τη λήψη έως την πρώτη αναζήτηση και τον πρώτο συνδεδεμένο πράκτορα προγραμματισμού."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Αυτή η ενότητα σας καθοδηγεί από το μηδέν σε μια λειτουργική εγκατάσταση: έχει γίνει ευρετηρίαση ενός έργου, έχετε πραγματοποιήσει αναζήτηση σε αυτό και ο πράκτορας προγραμματισμού σας
υποβάλλει ερωτήματα στο ContextIndex αντί να διαβάζει τα αρχεία σας ένα προς ένα.

## Η διαδρομή {#the-path}

| Βήμα | Σελίδα | Χρόνος |
|---|---|---|
| 1. Κατανοήστε τι είναι το ContextIndex και τι κάνει με τα αρχεία σας | [Τι είναι το ContextIndex;](./getting-started/what-is-contextindex) | 3 λεπτά |
| 2. Ελέγξτε ότι ο υπολογιστής σας είναι κατάλληλος | [Απαιτήσεις συστήματος](./getting-started/system-requirements) | 2 λεπτά |
| 3. Κάντε λήψη, εκκινήστε, δημιουργήστε τον διαχειριστή, ευρετηριάστε ένα έργο, πραγματοποιήστε αναζήτηση, συνδέστε έναν πράκτορα | [Γρήγορη εκκίνηση](./getting-started/quick-start) | 5 έως 10 λεπτά συν τον χρόνο ευρετηρίασης |
| 4. Η σελίδα ρύθμισης αναλυτικά: SQLite ή PostgreSQL, το token ρύθμισης | [Ρύθμιση πρώτης εκτέλεσης](./getting-started/first-run-setup) | όταν χρειάζεται |
| 5. Μάθετε τους όρους που χρησιμοποιούνται παντού: έργα, φάκελοι πηγών, τμήματα, ενσωματώσεις, οντότητες | [Έννοιες και γλωσσάρι](./getting-started/concepts) | 5 λεπτά |

## Ποια εγκατάσταση; {#which-installation}

| Περίπτωση | Εγκατάσταση | Βάση δεδομένων |
|---|---|---|
| Ο προσωπικός σας υπολογιστής Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) (προεπιλογή) |
| Ο προσωπικός σας σταθμός εργασίας Linux | [Linux](./installation/linux) | SQLite |
| Ένα Mac με Apple Silicon | [macOS](./installation/macos) | SQLite |
| Κοντέινερ ή μια γρήγορη δοκιμή χωρίς να εγκαταστήσετε τίποτα | [Docker](./installation/docker) | SQLite ή PostgreSQL με το overlay |
| Ένας διακομιστής για μια ομάδα | [Linux](./installation/linux) ή [Docker](./installation/docker), κεντρική λειτουργία | [PostgreSQL με pgvector](./installation/postgresql) |

Όλες οι εγκαταστάσεις προσφέρουν τις ίδιες δυνατότητες. Μόνο η επιτάχυνση GPU της τοπικής Συνομιλίας AI εξαρτάται από την πλατφόρμα (Windows και Linux σε
x64· δείτε τις [Απαιτήσεις συστήματος](./getting-started/system-requirements#gpu-optional)).

## Μετά την εκκίνηση {#after-the-start}

- [Ο οδηγός χρήσης](./user-guide) εξηγεί κάθε οθόνη της διεπαφής ιστού.
- [Διαχείριση & ρυθμίσεις](./administration) καλύπτει χρήστες, σύνδεση, βάσεις δεδομένων, ρυθμίσεις και ασφάλεια.
- [Αντιμετώπιση προβλημάτων](./troubleshooting) παραθέτει προβλήματα ανά μήνυμα και σύμπτωμα.
