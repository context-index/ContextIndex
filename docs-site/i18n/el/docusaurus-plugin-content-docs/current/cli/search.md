---
title: "contextindex search"
description: "Αναζήτηση στο ευρετήριο από τη γραμμή εντολών: λειτουργίες, φίλτρο έργου, αριθμός αποτελεσμάτων, μορφή εξόδου και προειδοποιήσεις."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Η εντολή `contextindex search` εκτελεί την ίδια αναζήτηση με τη σελίδα αναζήτησης της εφαρμογής ιστού και το `GET /api/v1/search`, απευθείας στο τοπικό ευρετήριο. Είναι
χρήσιμη για τον έλεγχο ενός ευρετηρίου σε τερματικό ή σε δέσμη ενεργειών χωρίς σύνδεση.

```text
contextindex search <query> [--project <id>] [--mode hybrid|keyword|semantic] [--limit <n>] [--data <data-directory>]
```

| Όρισμα / επιλογή | Προεπιλογή | Αποτέλεσμα |
|---|---|---|
| `<query>` | υποχρεωτικό | Το κείμενο αναζήτησης. Πολλές λέξεις σχηματίζουν ένα ερώτημα (η εντολή `search order status` αναζητά το "order status")· βάλτε το σε εισαγωγικά για να διατηρήσετε τους χαρακτήρες του κελύφους. |
| `--project <id>` | όλα τα έργα | Αναζήτηση σε ένα έργο. Το CLI διαβάζει όλα τα έργα (λειτουργεί ως τοπικός αναγνώστης). |
| `--mode <mode>` | `hybrid` | `hybrid` (συνδυασμός λέξεων-κλειδιών και ενσωματώσεων), `keyword` (μόνο πλήρες κείμενο) ή `semantic` (μόνο ενσωματώσεις). |
| `--limit <n>` | `10` | Αποτελέσματα προς εκτύπωση: το μέγεθος της πρώτης σελίδας, περιορισμένο στο εύρος από 1 έως το ρυθμισμένο μέγιστο μέγεθος σελίδας (*Ρυθμίσεις*, προεπιλογή `50`). Αν η τιμή δεν είναι αριθμός: `10`. |

Εκτυπώνεται μόνο η πρώτη σελίδα· δεν υπάρχει επιλογή σελιδοποίησης. Τα φίλτρα της εφαρμογής ιστού και του API (είδη, κλάδος, πρόθεμα διαδρομής,
μόνο εγκεκριμένα, μόνο όσα έχουν καταχωριστεί σε commit) δεν είναι διαθέσιμα εδώ.

## Έξοδος {#output}

```text
4 result(s), mode keyword, 629 ms

[1.000] shop:docs/database/schema.sql:47-50  (keyword) sales.Customers
    BEGIN
        UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;
        SELECT Id, Status FROM sales.Orders WHERE Id = @OrderId;
    END;

[0.989] shop:docs/backend/Orders.cs:6-13  (keyword) Order
    [Table("Orders", Schema = "sales")]
    public sealed class Order
    …
```

- Η πρώτη γραμμή: ο **συνολικός** αριθμός αντιστοιχίσεων (όχι μόνο όσων εκτυπώνονται), η λειτουργία που ήταν **Σε χρήση** και ο χρόνος σε
  χιλιοστά του δευτερολέπτου. Όσο είναι επιλεγμένο ένα πρόσθετο αναταξινόμησης αναζήτησης, τελειώνει με `, reranked by <name>` ή, όταν ο αναταξινομητής
  δεν χρησιμοποιήθηκε αυτή τη φορά, με `, fused order (reranker <name>: <reason>)` (`timeout`, `failed`, `refused`, `invalid-output`). Δείτε
  [Αναταξινόμηση](../user-guide/search#reranking).
- Κάθε αποτέλεσμα: `[score] project:source/path:start-end  (matched by) title`, ακολουθούμενο από έως **έξι γραμμές** του αποσπάσματος, με εσοχή
  τεσσάρων διαστημάτων. Το `source` είναι το όνομα του φακέλου πηγών και το `start-end` το εύρος γραμμών του αποσπάσματος. Η ένδειξη «Αντιστοίχιση με» είναι `keyword`,
  `semantic` ή `hybrid` όταν και οι δύο μέθοδοι εντόπισαν το απόσπασμα.
- Οι προειδοποιήσεις εκτυπώνονται στο stderr ως γραμμές `warning: …` πριν από τα αποτελέσματα.

Η λειτουργία που χρησιμοποιείται μπορεί να διαφέρει από τη ζητούμενη: όταν δεν υπάρχουν διαθέσιμες ενσωματώσεις για τα έργα στα οποία γίνεται αναζήτηση, η υβριδική αναζήτηση μεταπίπτει
σε αναζήτηση με λέξεις-κλειδιά.

## Προειδοποιήσεις {#warnings}

| Προειδοποίηση (stderr) | Αιτία | Λύση |
|---|---|---|
| <span class="ci-msg">warning: No readable projects match the request.</span> | Δεν υπάρχουν έργα ή το `--project` ορίζει ένα αναγνωριστικό που δεν υπάρχει. | `contextindex projects list`. |
| <span class="ci-msg">warning: Embedding model '&lt;profile&gt;' is unavailable: Model files for '&lt;model&gt;' are not installed. Download them under Administration &gt; Embedding models or run 'contextindex models download &lt;model&gt;', or copy model.onnx, tokenizer.json into &lt;data&gt;/models/&lt;model&gt;.</span> | Το μοντέλο ενσωματώσεων του έργου δεν βρίσκεται σε αυτόν τον κατάλογο δεδομένων. | [`contextindex models download`](./models.md) και, στη συνέχεια, [`contextindex index`](./index-command.md) για τη δημιουργία ενσωματώσεων για τα τμήματα που εκκρεμούν. |
| <span class="ci-msg">warning: Semantic search is unavailable for the selected projects; results are keyword-only.</span> | Ακολουθεί την παραπάνω προειδοποίηση στην υβριδική λειτουργία. | Όπως παραπάνω. Στη λειτουργία `semantic`, η αναζήτηση επιστρέφει αντί αυτού 0 αποτελέσματα. |

## Σφάλματα {#errors}

| Μήνυμα | Κωδικός εξόδου | Αιτία |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex search &lt;query&gt; [--project id] [--mode hybrid\|keyword\|semantic]</span> | `2` | Δεν δόθηκε ερώτημα. |
| <span class="ci-msg">error: Mode must be hybrid, keyword or semantic.</span> | `2` | Διαφορετική τιμή για το `--mode`. |

Μια αναζήτηση χωρίς αποτελέσματα δεν αποτελεί σφάλμα: κωδικός εξόδου `0`.

## Παραδείγματα {#examples}

```bash
contextindex search "token validation"
contextindex search "order status" --project shop --mode keyword --limit 3
contextindex search "Kündigung Vertrag" --mode semantic        # multilingual embeddings
```

Το PowerShell δεν απαιτεί διαφορετική σύνταξη· βάλτε το ερώτημα σε εισαγωγικά με τον ίδιο τρόπο.

## Σχετικές σελίδες {#related-pages}

- [Αναζήτηση](../user-guide/search.mdx) στον οδηγό χρήστη: λειτουργίες, φίλτρα και κατάταξη.
- [Μοντέλα και ενσωματώσεις](../user-guide/models-and-embeddings.mdx).
- [contextindex index](./index-command.md) και [contextindex models](./models.md).
