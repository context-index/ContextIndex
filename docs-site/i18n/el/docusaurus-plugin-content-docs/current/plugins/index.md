---
title: "Πρόσθετα"
description: "Τα πρόσθετα του ContextIndex, μία σελίδα για το καθένα: τι προσθέτει το καθένα, αν είναι δωρεάν, τι χρειάζεται, πώς εγκαθίσταται από τον κατάλογο προσθέτων, οι ρυθμίσεις του και τι μετρήθηκε."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Το ContextIndex λειτουργεί χωρίς κανένα πρόσθετο. Τα **πρόσθετα του ContextIndex** προσθέτουν επιτάχυνση υλικού
και το σκοτεινό θέμα. Δημοσιεύονται από το ContextIndex, υπογράφονται με
το κλειδί εκδότη του και κυκλοφορούν με κάθε έκδοση του ContextIndex με ακριβώς τον ίδιο αριθμό έκδοσης
([συγχρονισμός εκδόσεων](../administration/plugins.mdx#version-lockstep)).

Το πώς φορτώνονται, εγκρίνονται, αδειοδοτούνται και συνδέονται τα πρόσθετα με τα σημεία επέκτασης είναι το ίδιο το σύστημα προσθέτων, που
περιγράφεται στη Διαχείριση: [Πρόσθετα](../administration/plugins.mdx), [Δεδομένα προσθέτων](../administration/plugin-data.mdx) και
[Σελίδες, κάρτες και θέματα προσθέτων](../administration/plugin-ui.mdx).

Για να δεις το επόμενο βήμα για ένα εγκατεστημένο πρόσθετο, εκτέλεσε την εντολή `contextindex plugins status <plugin-id>`.

Άνοιξε το όνομα ενός πρόσθετου για να δεις την επισκόπηση, τα δικαιώματα, την άδεια χρήσης, τα δεδομένα και τα τεχνικά στοιχεία.

Αναζήτησε με όνομα, εκδότη ή συνεισφορά. Με τα φίλτρα βρίσκεις τα πρόσθετα που χρειάζονται προσοχή. Άνοιξε την επόμενη ενέργεια στη γραμμή. Για εγκατάσταση πακέτου χρησιμοποίησε το κουμπί μεταφόρτωσης.

## Τα πρόσθετα {#the-plugins}

| Πρόσθετο | Τι προσθέτει |
|---|---|
| [Επιτάχυνση NVIDIA](./nvidia-acceleration.mdx) | CUDA και TensorRT for RTX της NVIDIA για μοντέλα embedding, η έκδοση CUDA του llama.cpp για μοντέλα συνομιλίας. |
| [Επιτάχυνση AMD](./amd-acceleration.mdx) | Το MIGraphX της AMD για μοντέλα embedding σε GPU Radeon. |
| [Επιτάχυνση Intel](./intel-acceleration.mdx) | Το OpenVINO της Intel για μοντέλα embedding σε GPU Intel. |
| [Dark Mode](./dark-mode.mdx) | Το σκοτεινό θέμα του ContextIndex. |

[Υποστήριξη GPU ανά λειτουργικό σύστημα](./gpu-support.mdx) · [Αναφορά επιδόσεων](https://performance.contextindex.ch/el/)

Κάθε σελίδα αρχίζει με την ίδια επισκόπηση (**Με μια ματιά**): συμβατότητα, εγκατάσταση, ρυθμίσεις, μετρήσεις και στατιστικά
χρήσης.

## Εγκατάσταση από τον κατάλογο προσθέτων {#install}

1. Ανοίξτε το [<span class="ci-ui" data-key="PluginStoreTitle">Κατάστημα προσθέτων</span>](../administration/plugin-store.mdx) και αναζητήστε το πρόσθετο με το όνομα ή το αναγνωριστικό του. Ελέγξτε αν ο διακομιστής πληροί τις απαιτήσεις του πακέτου.
2. Επιλέξτε <span class="ci-ui" data-key="PluginCatalogInstall">Εγκατάσταση</span>. Πριν από τη λήψη, διαβάστε τους [όρους για δωρεάν πρόσθετα](../administration/plugins.mdx#free-plugin-terms), αν εμφανίζονται.
3. Ελέγξτε τον εκδότη, τα δικαιώματα και το πακέτο και επιλέξτε <span class="ci-ui" data-key="PluginApprove">Έγκριση</span>. Για ένα πρόσθετο που χρειάζεται δική του άδεια, προσθέστε την [άδεια](../administration/plugins.mdx#licenses).
4. Στην ενότητα <span class="ci-ui" data-key="PluginFeatures">Λειτουργίες</span>, ενεργοποιήστε τις λειτουργίες που αναφέρει η σελίδα του προσθέτου.

Το ίδιο λειτουργεί με ένα μεταφορτωμένο πακέτο και με το CLI (`contextindex plugins catalog-plugins`,
`contextindex plugins catalog-install <plugin-id>`)· δείτε [CLI: plugins](../cli/plugins.md).

## Δωρεάν πρόσθετα και άδειες {#pricing}

- Τα **δωρεάν πρόσθετα** (τα πρόσθετα επιτάχυνσης και το Dark Mode) δεν κοστίζουν τίποτα. Πριν από την εγκατάσταση επιβεβαιώνετε τους
  [όρους δωρεάν προσθέτων](../administration/plugins.mdx#free-plugin-terms)· η επιβεβαίωσή σας αποθηκεύεται με την εγγραφή εγκατάστασης.
  Λαμβάνουν αυτόματα μια [δωρεάν άδεια για αυτόν τον υπολογιστή](../administration/plugins.mdx#free-licence), που καλύπτει και την εμπορική
  χρήση· χωρίς αυτήν παραμένουν ανενεργά.
- Τα **άλλα πρόσθετα** χρειάζονται δική τους άδεια· ορισμένα προσφέρουν δωρεάν άδεια **Personal** για μη εμπορική χρήση.
- Χωρίς χρησιμοποιήσιμη άδεια ένα τέτοιο πρόσθετο δεν κάνει τίποτα: το ContextIndex συμπεριφέρεται σαν να μην υπάρχει.

## Στατιστικά χρήσης {#usage-statistics}

Όταν τα ανώνυμα στατιστικά χρήσης είναι ενεργά, τα πρόσθετα του ContextIndex μετρούν τη χρήση τους ως `feature:plugin.<plugin>.*`: μόνο
μετρήσεις και κλάσεις, ποτέ ονόματα, κείμενα, διαδρομές ή χρήστες ([Μετρητές προσθέτων](../administration/usage-statistics.mdx#plugin-meters)).

Μετά την έγκριση η κατάσταση δείχνει αν το πρόσθετο είναι έτοιμο ή χρειάζεται άδεια χρήσης ή επανεκκίνηση.

Φιλτράρετε με βάση τα εγκατεστημένα πακέτα ή τις διαθέσιμες ενημερώσεις. Μετά την εγκατάσταση ελέγξτε και εγκρίνετε το πακέτο στο ίδιο πλαϊνό πλαίσιο.

[Επεκτάσεις κώδικα](../administration/settings.mdx#analyzer-registry) · [Υλικό](../user-guide/local-ai-models.mdx#gpu-acceleration) · [Διανυσματικοί χώροι](../user-guide/projects.mdx#vector-spaces)
