---
title: "contextindex models"
description: "Προβολή, λήψη, επαλήθευση και διαγραφή των τοπικών μοντέλων ενσωματώσεων από τη γραμμή εντολών, με αποδοχή άδειας χρήσης, κατοπτρικούς διακομιστές και εγκατάσταση εκτός σύνδεσης."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Η εντολή `contextindex models` διαχειρίζεται τα **μοντέλα ενσωματώσεων** του καταλόγου: τα μοντέλα που μετατρέπουν το κείμενο σε διανύσματα για σημασιολογική και
υβριδική αναζήτηση. Εκτελούνται τοπικά με το ενσωματωμένο περιβάλλον εκτέλεσης ONNX. Είναι το αντίστοιχο της ενότητας *Τεχνητή νοημοσύνη → Μοντέλα &
ενσωματώσεις* στη γραμμή εντολών.

```text
contextindex models [list]
contextindex models download [model] [--accept-license]
contextindex models verify [model]
contextindex models delete [model]
```

Το `[model]` είναι ένα αναγνωριστικό καταλόγου· χωρίς αυτό, κάθε υποεντολή χρησιμοποιεί το προεπιλεγμένο μοντέλο **`multilingual-e5-small`**. Η εντολή `contextindex models`
χωρίς ορίσματα ισοδυναμεί με την `models list`.

:::note[Μόνο μοντέλα ενσωματώσεων]

Τα μοντέλα συνομιλίας της ενότητας Συνομιλία AI (αρχεία GGUF για το llama.cpp) δεν διαχειρίζονται μέσω του CLI: κάντε λήψη και αντιστοιχίστε τα στην εφαρμογή ιστού, στην ενότητα
[Τοπικά μοντέλα AI](../user-guide/local-ai-models).

:::

## models list {#models-list}

```text
multilingual-e5-small  not installed  129 MB  multilingual-e5-small (int8, 384 dimensions)  [Fast; MIT]
multilingual-e5-small-fp16  not installed  240 MB  multilingual-e5-small (fp16, 384 dimensions, GPU)  [None; MIT]
embeddinggemma-300m  not installed  207 MB  EmbeddingGemma 300M (4-bit, 768 dimensions)  [BestQuality; Gemma Terms of Use, needs --accept-license]
qwen3-embedding-0.6b  not installed  2300 MB  Qwen3-Embedding 0.6B (fp32, 1024 dimensions)  [Large; Apache-2.0]
bge-m3  not installed  2178 MB  BGE-M3 (fp32, 1024 dimensions)  [Large; MIT]
snowflake-arctic-embed-l-v2.0  not installed  559 MB  Snowflake Arctic Embed L v2.0 (int8, 1024 dimensions)  [Large; Apache-2.0]
```

Κάθε γραμμή περιέχει: αναγνωριστικό, `installed` ή `not installed` (σε αυτόν τον κατάλογο δεδομένων), μέγεθος λήψης σε MB, εμφανιζόμενο όνομα και, σε αγκύλες,
σύσταση και άδεια χρήσης. Οι συστάσεις είναι `Fast` (το μικρότερο και ταχύτερο, το προεπιλεγμένο), `BestQuality` (η υψηλότερη μετρημένη
ποιότητα, και για πηγαίο κώδικα), `Large` (υψηλή ποιότητα, μεγάλο μέγεθος λήψης και αργή εκτέλεση στη CPU) και `None`. Τα μοντέλα με τη σήμανση
`needs --accept-license` έχουν όρους άδειας χρήσης που πρέπει να αποδεχτείτε πριν από τη λήψη. Το ποιο μοντέλο ταιριάζει σε κάθε έργο εξηγείται
στη σελίδα [Μοντέλα και ενσωματώσεις](../user-guide/models-and-embeddings.mdx).

## models download {#models-download}

Κάνει λήψη των αρχείων του μοντέλου, ελέγχει κάθε αρχείο ως προς το **SHA-256** και το μέγεθος που έχουν οριστεί στον κατάλογο και τα εγκαθιστά στο
`<data>/models/<model>`. Η πρόοδος εμφανίζεται ως ποσοστό στο stderr. Σε περίπτωση επιτυχίας:
<span class="ci-msg">Model '&lt;model&gt;' installed and verified. A running server embeds pending chunks with its next indexing run.</span>

- Τα αρχεία εγγράφονται σε έναν προσωρινό φάκελο δίπλα στον φάκελο προορισμού και μετακινούνται στην τελική τους θέση μόνο αφού επαληθευτούν όλα. Μια αποτυχημένη
  ή διακοπείσα λήψη αφήνει την εγκατεστημένη έκδοση (αν υπάρχει) αμετάβλητη· τα υπολείμματα προηγούμενων προσπαθειών αφαιρούνται κατά την επόμενη
  λήψη.
- Πριν επαληθευτεί ένα αρχείο, δεν εγγράφονται δεδομένα πέρα από το μέγεθός του στον κατάλογο (συν ένα μικρό περιθώριο).
- Η επανάληψη της λήψης αντικαθιστά τα εγκατεστημένα αρχεία.
- Μια εφαρμογή ιστού που εκτελείται στον ίδιο κατάλογο δεδομένων χρησιμοποιεί το μοντέλο στην επόμενη εκτέλεση ευρετηρίασης. Τότε δημιουργούνται ενσωματώσεις για τα υπάρχοντα τμήματα των έργων που χρησιμοποιούν το
  μοντέλο (ή μέσω της εντολής [`contextindex index`](./index-command.md)).

### Αποδοχή άδειας χρήσης {#license-acceptance}

Τα μοντέλα με όρους άδειας χρήσης (προς το παρόν το **EmbeddingGemma**, με τους Gemma Terms of Use) απαιτούν `--accept-license`. Χωρίς αυτό:

<span class="ci-msg">error: 'embeddinggemma-300m' is licensed under the Gemma Terms of Use (https://ai.google.dev/gemma/terms). Read the
terms and repeat with --accept-license to accept them.</span> (κωδικός εξόδου `2`)

Με το `--accept-license`, η αποδοχή εγγράφεται στο αρχείο ελέγχου (`model.license-accepted`, δρων `cli`, με την άδεια χρήσης και το
URL της) πριν ξεκινήσει η λήψη.

### Κατοπτρικοί διακομιστές και εγκατάσταση εκτός σύνδεσης {#mirrors-and-offline-installation}

Από προεπιλογή, τα αρχεία προέρχονται από το αρχικό αποθετήριο του μοντέλου στο Hugging Face. Για εταιρικά δίκτυα, ορίστε το
`ContextIndex__Models__DownloadBaseUrl` σε έναν κατοπτρικό διακομιστή συμβατό με το Hugging Face (με την ίδια διάταξη διαδρομών,
`{base}/{organization}/{repository}/resolve/{revision}/{file}`). Ο έλεγχος SHA-256 εφαρμόζεται και στις δύο περιπτώσεις.

Χωρίς καμία πρόσβαση στο δίκτυο, αντιγράψτε τα αρχεία του μοντέλου (για το προεπιλεγμένο μοντέλο, τα `model.onnx` και `tokenizer.json`) στο
`<data>/models/<model>` και εκτελέστε την εντολή `contextindex models verify <model>`.

### Σφάλματα {#download-errors}

| Μήνυμα | Κωδικός εξόδου | Αιτία και λύση |
|---|---|---|
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` | Δεν είναι αναγνωριστικό καταλόγου. Η εντολή `contextindex models list` εμφανίζει τα αναγνωριστικά. |
| <span class="ci-msg">error: Checksum mismatch for &lt;file&gt;: expected &lt;sha256&gt;, got &lt;sha256&gt;.</span> | `2` | Η λήψη (ή ο κατοπτρικός διακομιστής) παρείχε διαφορετικά byte. Δεν εγκαταστάθηκε τίποτα· δοκιμάστε ξανά και ελέγξτε τον κατοπτρικό διακομιστή. |
| <span class="ci-msg">error: &lt;file&gt; is larger than expected (…).</span> | `2` | Ο διακομιστής έστειλε περισσότερα δεδομένα από όσα επιτρέπει ο κατάλογος. Δεν εγκαταστάθηκε τίποτα. |
| `Unhandled exception. System.Net.Http.HttpRequestException: …` | άλλος | Δεν υπάρχει σύνδεση με τον διακομιστή λήψης (εκτός σύνδεσης, διακομιστής μεσολάβησης, τείχος προστασίας, λανθασμένο URL κατοπτρικού διακομιστή). Ελέγξτε το δίκτυο ή χρησιμοποιήστε έναν κατοπτρικό διακομιστή ή την εγκατάσταση εκτός σύνδεσης. |

## models verify {#models-verify}

Ελέγχει ότι κάθε αρχείο ενός εγκατεστημένου μοντέλου υπάρχει και έχει το αναμενόμενο SHA-256.

| Έξοδος | Κωδικός εξόδου |
|---|---|
| <span class="ci-msg">All model files are present and verified.</span> | `0` |
| <span class="ci-msg">&lt;file&gt; is missing in &lt;data&gt;/models/&lt;model&gt;.</span> | `1` |
| <span class="ci-msg">&lt;file&gt; has an unexpected checksum.</span> | `1` |
| <span class="ci-msg">Unknown catalog model; custom models are not verified.</span> | `1` |

## models delete {#models-delete}

Διαγράφει τον φάκελο του μοντέλου στο `<data>/models`.

| Έξοδος | Κωδικός εξόδου |
|---|---|
| <span class="ci-msg">Model '&lt;model&gt;' deleted. Its vectors are removed by maintenance once no profile uses it.</span> | `0` |
| <span class="ci-msg">Model '&lt;model&gt;' is not installed.</span> | `1` |
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` |

Τα έργα των οποίων το προφίλ ενσωματώσεων χρησιμοποιεί ένα διαγραμμένο μοντέλο καταφεύγουν στην αναζήτηση με λέξεις-κλειδιά (με προειδοποίηση) μέχρι να εγκατασταθεί
ξανά το μοντέλο. Τα αποθηκευμένα διανύσματα διατηρούνται μέχρι να πάψει να χρησιμοποιεί το μοντέλο οποιοδήποτε προφίλ ενσωματώσεων.

## Παραδείγματα {#examples}

```bash
contextindex models                                        # list
contextindex models download                               # the default model (129 MB)
contextindex models download qwen3-embedding-0.6b
contextindex models download embeddinggemma-300m --accept-license
contextindex models verify multilingual-e5-small
```

Docker:

```bash
docker compose exec contextindex contextindex models download
```

## Σχετικές σελίδες {#related-pages}

- [Μοντέλα και ενσωματώσεις](../user-guide/models-and-embeddings.mdx): επιλογή μοντέλου, προφίλ και εκ νέου δημιουργία ενσωματώσεων.
- [Τοπικά μοντέλα AI](../user-guide/local-ai-models): τα μοντέλα συνομιλίας.
- [contextindex search](./search.md) και [contextindex index](./index-command.md).
