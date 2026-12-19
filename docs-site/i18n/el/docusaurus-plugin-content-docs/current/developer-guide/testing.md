---
title: "Δοκιμές"
description: "Τα τέσσερα σύνολα δοκιμών, πώς να τα εκτελέσετε και να τα φιλτράρετε, όλες οι μεταβλητές περιβάλλοντος για προαιρετική ενεργοποίηση, η πολιτική για ασταθείς δοκιμές, οι συμβάσεις για αξιόπιστες δοκιμές και πού βρίσκονται οι δοκιμές παλινδρόμησης ασφάλειας."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Το ContextIndex διαθέτει τέσσερα σύνολα δοκιμών, όλα με **xUnit v3** και **Microsoft.Testing.Platform** (`global.json`). Για κάθε αλλαγή εκτελούνται και τα τέσσερα
πριν φτάσει στο `main` ([Συνεισφορά](./contributing.md#workflow)). Τα πρώτα βήματα (δόμηση, εγκατάσταση του Chromium, η μεταβλητή του PostgreSQL)
περιγράφονται στη σελίδα [Εκτέλεση από το Visual Studio](./visual-studio#tests)· αυτή η σελίδα αποτελεί την αναφορά.

## Τα τέσσερα σύνολα δοκιμών {#the-four-suites}

| Σύνολο δοκιμών | Τι ελέγχει | Σημειώσεις |
|---|---|---|
| `tests/ContextIndex.UnitTests` | Τους αναλυτές (C#, SQL, Markdown, Mermaid, HTML, Dart, τον αναλυτή δομής κώδικα, τη διαμόρφωση, τα αρχεία δήλωσης), τη διαχείριση εκδόσεων, μικρές βοηθητικές λειτουργίες ασφάλειας | **Δεν πρέπει να αναφέρεται στο EF Core**: οι δοκιμές του αναλυτή C# βασίζονται στην αδυναμία επίλυσης των τύπων του EF Core. Επομένως, οι γρήγορες δοκιμές των λειτουργικών μονάδων βρίσκονται στις δοκιμές ενοποίησης (`Modules/`). |
| `tests/ContextIndex.IntegrationTests` | Λειτουργικές μονάδες, αναζήτηση και συνάφεια, τους χώρους αποθήκευσης γνώσης σε SQLite και PostgreSQL, MCP (και τον πραγματικό διακομιστή stdio), Git, πρόσθετα, OAuth, ασφάλεια, το έγγραφο OpenAPI, αναβαθμίσεις και μετεγκαταστάσεις, συνομιλία, ειδοποιήσεις, παρακολούθηση, στατιστικά χρήσης | Εκκινεί το CLI ως θυγατρική διεργασία· η εφαρμογή web εκτελείται στην ίδια διεργασία (`WebTestFactory`). Οι φάκελοι ονομάζονται σύμφωνα με την περιοχή (`Mcp/`, `Git/`, `Upgrades/`, `Relevance/`, `Performance/`, …). |
| `tests/ContextIndex.Web.Tests` | Στοιχεία Blazor με bUnit, τα αρχεία πόρων και των εννέα γλωσσών | Γρήγορες δοκιμές, χωρίς πρόγραμμα περιήγησης. |
| `tests/ContextIndex.E2ETests` | Την πραγματική εφαρμογή web σε Chromium χωρίς γραφικό περιβάλλον, με Playwright για .NET | Κάθε κλάση δοκιμών εκκινεί τον δικό της διακομιστή (τη σύνθεση παραγωγής σε ελεύθερη θύρα loopback, έναν προσωρινό κατάλογο δεδομένων, ντετερμινιστικές ενσωματώσεις δοκιμών εκτός αν μια δοκιμή χρειάζεται το πραγματικό μοντέλο)· κάθε δοκιμή αποκτά νέο περιβάλλον προγράμματος περιήγησης. Εκτελεί συλλογές δοκιμών παράλληλα με έως 4 νήματα (`xunit.runner.json`). |

Το `tests/ContextIndex.TestIdentityProvider` είναι ένας προσομοιωμένος πάροχος OpenID Connect που χρησιμοποιείται από τις δοκιμές σύνδεσης και για τη χειροκίνητη δοκιμή
της ενιαίας σύνδεσης ([Εκτέλεση από το Visual Studio](./visual-studio#contextindextestidentityprovider))· δεν αποτελεί σύνολο δοκιμών.

## Εκτέλεση των δοκιμών {#running-the-tests}

```bash
dotnet build ContextIndex.sln -c Release
dotnet test --project tests/ContextIndex.UnitTests -c Release --no-build
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build
dotnet test --project tests/ContextIndex.Web.Tests -c Release --no-build
dotnet test --project tests/ContextIndex.E2ETests -c Release --no-build
```

Όλα μαζί: `pwsh ./scripts/verify.ps1` (Windows PowerShell 5.1: `powershell -ExecutionPolicy Bypass -File scripts\verify.ps1`) ή
`bash scripts/verify.sh`. Τα σενάρια επαναφέρουν τα εργαλεία, εκτελούν δόμηση Release και εκτελούν τα σύνολα δοκιμών· σταματούν με μια υπόδειξη όταν το Chromium για
το Playwright δεν είναι εγκατεστημένο. Το `CONTEXTINDEX_SKIP_E2E=1` παραλείπει τις δοκιμές προγράμματος περιήγησης.

Τα φίλτρα είναι επιλογές του Microsoft.Testing.Platform, μετά το `--`:

```bash
dotnet test --project tests/ContextIndex.E2ETests -- --filter-class "*SearchTests"
dotnet test --project tests/ContextIndex.E2ETests -- --filter-method "*Folders*"
dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-not-trait "Category=Performance"
```

Οι δοκιμές απόδοσης φέρουν το χαρακτηριστικό `Category=Performance`· εξαιρέστε τες σε σύστημα με υψηλό φόρτο.

### Τι εκτελεί το CI {#what-ci-runs}

Το `.github/workflows/ci.yml` εκτελεί δόμηση Release και εκτελεί τα τέσσερα σύνολα δοκιμών σε `ubuntu-latest`, `windows-latest`, `macos-latest` (Apple Silicon)
και `ubuntu-24.04-arm`. Μόνο στο `ubuntu-latest` επιπλέον:

- εκκινεί μια υπηρεσία `pgvector/pgvector:pg17` και ορίζει τα `CONTEXTINDEX_TEST_POSTGRES` και `CONTEXTINDEX_TEST_POSTGRES_ADMIN`, ώστε να
  εκτελούνται οι δοκιμές του PostgreSQL·
- κάνει λήψη του προεπιλεγμένου μοντέλου ενσωματώσεων με το `contextindex models download` και ορίζει το `CONTEXTINDEX_TEST_MODEL_DIR`, ώστε να εκτελούνται οι δοκιμές
  με το πραγματικό μοντέλο·
- ελέγχει ότι δεν περιλαμβάνονται σε commit δεδομένα χρόνου εκτέλεσης ή μυστικά.

Μια αποτυχημένη δοκιμή προγράμματος περιήγησης μεταφορτώνει τα στιγμιότυπα οθόνης και τα ίχνη της ως τεχνούργημα `playwright-artifacts-<os>`. Το GitHub Actions εκτελείται μόλις
το αποθετήριο γίνει δημόσιο· μέχρι τότε η ίδια επαλήθευση εκτελείται τοπικά ([Συνεισφορά](./contributing.md#workflow)).

## Προαιρετικές δοκιμές και οι μεταβλητές τους {#opt-in-variables}

Οι δοκιμές που χρειάζονται κάτι που δεν διαθέτει το προεπιλεγμένο σύστημα **παραλείπονται με αιτιολογία** όταν δεν έχει οριστεί η μεταβλητή τους (για παράδειγμα
<span class="ci-msg">Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL (with pgvector) connection string to run this test.</span>). Μια
δοκιμή που παραλείφθηκε δεν είναι επιτυχής δοκιμή: αναφέρετε στο pull request ποια προαιρετικά σύνολα δοκιμών εκτελέστηκαν.

### Δοκιμές PostgreSQL {#postgresql-tests}

| Μεταβλητή | Αποτέλεσμα |
|---|---|
| `CONTEXTINDEX_TEST_POSTGRES` | Μια συμβολοσειρά σύνδεσης PostgreSQL (χρήστης με CREATEDB που μπορεί να ενεργοποιήσει το pgvector). Εκτελεί επίσης στο PostgreSQL τις δοκιμές του χώρου αποθήκευσης PostgreSQL, τις δοκιμές αναβάθμισης PostgreSQL και ολόκληρη τη διοχέτευση (`EndToEndIndexingTests`, `CrossProjectImpactTests`, ταυτόχρονη ευρετηρίαση και αναζήτηση)· στο σύνολο E2E, τη δοκιμή επιλογής βάσης δεδομένων. Κάθε κλάση δοκιμών δημιουργεί τη δική της βάση δεδομένων `ci_test_<random>` και τη διαγράφει στη συνέχεια. |
| `CONTEXTINDEX_TEST_POSTGRES_ADMIN` | Μια σύνδεση **υπερχρήστη** σε διακομιστή με έλεγχο ταυτότητας μέσω κωδικού πρόσβασης για τις δοκιμές του συνδέσμου και των ρόλων (δημιουργούν και διαγράφουν τους δικούς τους ρόλους) και το `DockerInitScriptTests`. |
| `CONTEXTINDEX_TEST_POSTGRES_ROOT_CERT` | Προαιρετικό: το πιστοποιητικό ρίζας για τους ελέγχους TLS των δοκιμών του συνδέσμου. |
| `CONTEXTINDEX_TEST_EVAL_POSTGRES=1` | Εκτελεί την αξιολόγηση ποιότητας ανάκτησης και στο PostgreSQL (με το `CONTEXTINDEX_TEST_MODEL_DIR`). |

Ένας τοπικός διακομιστής: `docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=<password> pgvector/pgvector:pg17`. Ποτέ μην ορίζετε αυτές τις μεταβλητές ώστε να δείχνουν σε
βάση δεδομένων με πραγματικά δεδομένα.

### Μοντέλα ενσωματώσεων και συνάφεια {#embedding-models-and-relevance}

| Μεταβλητή | Αποτέλεσμα |
|---|---|
| `CONTEXTINDEX_TEST_MODEL_DIR` | Ένας φάκελος με τα `model.onnx` και `tokenizer.json` του multilingual-e5-small. Εκτελεί τις δοκιμές του πραγματικού μοντέλου ενσωματώσεων, τους ελέγχους ορίων ποιότητας ανάκτησης και, στο σύνολο E2E, τη δοκιμή λήψης μοντέλου (παρέχεται από τοπικό κατοπτρικό διακομιστή μέσω του `ContextIndex:Models:DownloadBaseUrl`, χωρίς διαδίκτυο). |
| `CONTEXTINDEX_TEST_MODELS_ROOT` | Ένας φάκελος με έναν υποφάκελο ανά αναγνωριστικό μοντέλου καταλόγου: αναγνωριστικά αναφοράς του tokenizer και διανύσματα αναφοράς των άλλων μοντέλων του καταλόγου. |
| `CONTEXTINDEX_TEST_COMPARE_MODELS` | Αναγνωριστικά μοντέλων καταλόγου διαχωρισμένα με κόμματα για τη σύγκριση μοντέλων (`EmbeddingModelComparisonTests`)· απαιτεί τα `CONTEXTINDEX_TEST_MODELS_ROOT` και `CONTEXTINDEX_TEST_EFCORE_DIR`. Μόνο μέτρηση, χωρίς όρια· γράφει τα `eval-<id>.json` και `throughput.txt` στο `CONTEXTINDEX_TEST_EVAL_REPORT_DIR` (προεπιλογή: ο προσωρινός κατάλογος). Εκτελέστε κάθε μέθοδο δοκιμής χωριστά για ουσιαστική μέτρηση της ρυθμαπόδοσης. |
| `CONTEXTINDEX_TEST_EFCORE_DIR` | Ένα checkout του `https://github.com/dotnet/efcore` (οι αριθμοί καταγράφηκαν στο commit `f1dcd5a7bea8d821c39f3784fbd95e4e9a81a98c`): το σώμα δεδομένων του ελέγχου ποιότητας ανάκτησης (`RetrievalQualityTests`, με το `CONTEXTINDEX_TEST_MODEL_DIR`· τα Recall@10 και MRR@10 πρέπει να παραμένουν εντός μίας μονάδας από το `TestData/retrieval-eval/baseline.json`) και της σύγκρισης μοντέλων. Η ευρετηρίασή του διαρκεί λίγα λεπτά. |
| `CONTEXTINDEX_TEST_EVAL_REPORT` | Ένα αρχείο για την αναφορά ανά ερώτημα της αξιολόγησης ποιότητας ανάκτησης. |
| `CONTEXTINDEX_TEST_COMPARE_PRECISION=1` | Συγκρίνει αριθμητικές ακρίβειες μοντέλων (με το `CONTEXTINDEX_TEST_FP16_MODEL_DIR` για το μοντέλο fp16). |
| `CONTEXTINDEX_TEST_EMBEDDINGS_ACCELERATION` | Το υλικό του ενσωματωμένου παρόχου ONNX στις δοκιμές συνάφειας: `Auto` (προεπιλογή), `Cpu` ή `DirectML`. |
| `CONTEXTINDEX_MEASURE_SEARCH_QUALITY=1` | Εκτελεί τη μέτρηση ποιότητας αναζήτησης. |

### Μοντέλα για Συνομιλία AI και GPU {#ai-chat-models-and-gpu}

| Μεταβλητή | Αποτέλεσμα |
|---|---|
| `CONTEXTINDEX_TEST_CHAT_MODEL` | Ένα αρχείο GGUF (για παράδειγμα το `qwen2.5-0.5b-instruct-q4_k_m.gguf` του καταλόγου): πραγματική τοπική παραγωγή στις δοκιμές ενοποίησης και E2E. Το `CONTEXTINDEX_TEST_CHAT_TRANSCRIPT` γράφει την απομαγνητοφώνηση της συνομιλίας σε αρχείο. |
| `CONTEXTINDEX_TEST_REASONING_MODELS_DIR` | Ένας φάκελος με μοντέλα συνομιλίας του καταλόγου για τις δοκιμές του πραγματικού βοηθού· το `CONTEXTINDEX_TEST_REASONING_MODEL` επιλέγει το μοντέλο (προεπιλογή `qwen3-4b-q4km`, `qwen3-1.7b-q8` για τη δοκιμή στιγμιότυπου οθόνης κατάστασης GPU). |
| `CONTEXTINDEX_TEST_GPU=1` | Εκτελεί τις δοκιμές με πραγματική GPU. Τα `CONTEXTINDEX_TEST_GPU_MODE` (`auto` από προεπιλογή ή `off`), `CONTEXTINDEX_TEST_GPU_LAYERS`, `CONTEXTINDEX_TEST_GPU_FORCE=1` και `CONTEXTINDEX_TEST_GPU_RESULTS` (ένα αρχείο για τα αποτελέσματα JSON) τις εξειδικεύουν. |
| `CONTEXTINDEX_TEST_GPU_PLACEMENT=1` | Εκτελεί τις δοκιμές τοποθέτησης μοντέλων· το `CONTEXTINDEX_TEST_SECOND_MODEL` ορίζει το δεύτερο μοντέλο (προεπιλογή `qwen3-4b-q4km`). |
| `CONTEXTINDEX_TEST_PINNED_MODELS_DIR` | Ένας φάκελος με τα αρχεία Qwen3 4B και Gemma 3 4B του καταλόγου: σταθερή ανάθεση συσκευής ανά μοντέλο. |
| `CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR` | Ένας φάκελος με τα αρχεία Qwen3 1.7B και Gemma 3 4B του καταλόγου: δύο μοντέλα και παράλληλες συνομιλίες. |
| `CONTEXTINDEX_TEST_VISION_MODELS_DIR` | Ένας φάκελος με τα αρχεία Qwen3-VL 2B του καταλόγου (μοντέλο και προβολέας)· μαζί με το `CONTEXTINDEX_TEST_VISION_IMAGE` (ένα PNG που δείχνει τον αριθμό 4417): ένα πραγματικό μοντέλο διαβάζει μια συνημμένη εικόνα. Με `CONTEXTINDEX_TEST_VISION_CPU=1` εκτελείται χωρίς την GPU. |
| `CONTEXTINDEX_TEST_LOAD_PROGRESS=1` | Οι δοκιμές προόδου φόρτωσης μοντέλου (`CONTEXTINDEX_TEST_LOAD_PROGRESS_RESULTS` για τα αποτελέσματα). |

Αυτές οι δοκιμές δεν κάνουν καμία λήψη: τοποθετήστε εσείς τα αρχεία μοντέλων εκεί (για παράδειγμα με το CLI, [`contextindex models`](../cli/models.md), ή
τη σελίδα *Τοπικά μοντέλα AI* μιας πρόχειρης εγκατάστασης).

### Μετρήσεις, συγκριτικές δοκιμές απόδοσης και στιγμιότυπα οθόνης {#measurements-benchmarks-and-screenshots}

| Μεταβλητή | Αποτέλεσμα |
|---|---|
| `CONTEXTINDEX_BENCHMARK` | Πλήθη έργων για τη συγκριτική δοκιμή απόδοσης πολλαπλών έργων, για παράδειγμα `1,10,30`· τα `CONTEXTINDEX_BENCHMARK_STORAGE`, `…_LAYOUT`, `…_DATABASE`, `…_CONNECTOR` και `…_OUT` επιλέγουν τη διαμόρφωση και το αρχείο αναφοράς. |
| `CONTEXTINDEX_TEST_VECTOR_DB`, `CONTEXTINDEX_TEST_VECTOR_PROJECT` | Μέτρηση μνήμης διανυσμάτων σε υπάρχουσα βάση δεδομένων έργου SQLite. |
| `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS=1` | Εκτελεί τις δοκιμές καταπόνησης των περιβαλλόντων φόρτωσης των προσθέτων (`PluginLoadContextStressTests`: 200 ενεργοποιήσεις και έξι host δοκιμών σε μία διεργασία)· η `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS_ROUNDS` αλλάζει τον αριθμό των ενεργοποιήσεων. |
| `CONTEXTINDEX_OVERHEAD_REPORT` | Ένα αρχείο για την αναφορά επιβάρυνσης από την παρακολούθηση. |
| `CONTEXTINDEX_PERF_REPORT` | Ένα αρχείο για την αναφορά απόδοσης του εξερευνητή γράφων. |
| `CONTEXTINDEX_API_EXAMPLES` | Ένα αρχείο για τα καταγεγραμμένα παραδείγματα του API αποθήκευσης. |
| `CONTEXTINDEX_E2E_SCREENSHOTS` | Ένας φάκελος: εκτελεί τις δοκιμές στιγμιότυπων οθόνης του συνόλου E2E. Το `CONTEXTINDEX_GS_SCREENSHOTS` κάνει το ίδιο για την καθολική αναζήτηση. |
| `CONTEXTINDEX_E2E_HEADED=1` | Εμφανίζει το πρόγραμμα περιήγησης κατά την εκτέλεση των δοκιμών E2E. |
| `CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1` | Καταγράφει τις τιμές κατακερματισμού των μετεγκαταστάσεων ([Μετεγκαταστάσεις βάσης δεδομένων](./database-migrations.md#the-recorded-migration-history)). |

Τα στιγμιότυπα οθόνης της τεκμηρίωσης δεν είναι δοκιμές: προέρχονται από τη γεννήτρια στο `tools/showcase` ([Τεκμηρίωση και
στιγμιότυπα οθόνης](./documentation.md)).

## Σύνταξη αξιόπιστων δοκιμών {#writing-reliable-tests}

- **Απομόνωση.** Κάθε δοκιμή διαθέτει τα δικά της δεδομένα: έναν προσωρινό κατάλογο δεδομένων, τη δική της βάση δεδομένων PostgreSQL (`ci_test_<random>`), τον δικό της διακομιστή
  στο σύνολο E2E. Ποτέ μην εξαρτάστε από τη σειρά των δοκιμών ή από τον κατάλογο δεδομένων του προγραμματιστή. Καθαρίζετε ό,τι δημιουργείτε (βάσεις δεδομένων, ρόλους,
  αρχεία), ακόμη και όταν η δοκιμή αποτυγχάνει.
- **Χωρίς σταθερές καθυστερήσεις.** Στις δοκιμές προγράμματος περιήγησης, περιμένετε με ελέγχους συνθηκών του Playwright (`Expect(…).ToHaveTextAsync`), ποτέ με `Task.Delay`.
  Το `GotoAsync` της υποδομής E2E περιμένει την ενεργοποίηση της διαδραστικότητας του Blazor (`#ci-interactive[data-interactive=true]`). Στις δοκιμές ενοποίησης
  περιμένετε να ικανοποιηθεί μια συνθήκη με χρονικό όριο, αντί να περιμένετε να περάσει ένα χρονικό διάστημα.
- **Επιλογείς.** Προτιμήστε επιλογείς ρόλου και ετικέτας (`GetByRole`, `GetByLabel`) με τα αγγλικά κείμενα του περιβάλλοντος χρήστη· προσθέστε γνωρίσματα `data-testid` για
  δομικά στοιχεία που δεν έχουν προσβάσιμο όνομα.
- **Το σύνολο E2E αποτυγχάνει σε μη αναμενόμενα σφάλματα κονσόλας, αποτυχημένα αιτήματα ή την εμφάνιση του πλαισίου σφάλματος του Blazor.** Διορθώστε την αιτία αντί να φιλτράρετε
  το μήνυμα.
- **Ντετερμινιστικές ενσωματώσεις.** Οι δοκιμές E2E και οι περισσότερες δοκιμές ενοποίησης χρησιμοποιούν ντετερμινιστικές ενσωματώσεις δοκιμών· μόνο οι δοκιμές που επισημαίνονται για το πραγματικό μοντέλο
  χρειάζονται το `CONTEXTINDEX_TEST_MODEL_DIR`.
- **Τα όρια για τους ελέγχους χρονισμού** είναι ελαστικά (συστήματα CI με υψηλό φόρτο)· οι μετρούμενες τιμές ανήκουν σε μια μεταβλητή αναφοράς, όχι στον
  έλεγχο συνθήκης.
- **Οι δοκιμές αναλυτών** ελέγχουν ακριβείς αριθμούς γραμμών και βεβαιότητα· όταν αλλάζει ένας αναλυτής, αυξήστε το `Version` του ([Αναλυτές και
  γλώσσες](./analyzers.md#where-the-code-is)).
- **Οι αποτυχίες δοκιμών προγράμματος περιήγησης** γράφουν ένα στιγμιότυπο οθόνης ολόκληρης της σελίδας και ένα ίχνος Playwright στο
  `tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright-artifacts/`· ανοίξτε ένα ίχνος με το
  `pwsh tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright.ps1 show-trace <file>.trace.zip`.

## Ασταθείς δοκιμές {#flaky-tests}

Μια δοκιμή που αποτυγχάνει μερικές φορές χωρίς αλλαγή στον κώδικα υποδηλώνει σφάλμα, είτε στη δοκιμή είτε στο προϊόν. Η πολιτική:

1. **Αντιμετωπίστε αρχικά κάθε αποτυχία ως πραγματική.** Διαβάστε την αποτυχία, το στιγμιότυπο οθόνης και το ίχνος πριν εκτελέσετε ξανά οτιδήποτε.
2. **Εκτελέστε ξανά τη δοκιμή που αποτυγχάνει μεμονωμένα** (`--filter-class` / `--filter-method`). Αν επιτυγχάνει μεμονωμένα και αποτυγχάνει μόνο μαζί με άλλες ή
   υπό φορτίο, είναι ασταθής: υπάρχει μια παραδοχή χρονισμού, κοινόχρηστη κατάσταση ή αναμονή που λείπει.
3. **Αναφέρετέ την.** Η περιγραφή του pull request παραθέτει τις επανεκτελέσεις γνωστών ασταθών δοκιμών μαζί με το πλήθος τους (το πρότυπο το ζητά στην ενότητα
   *Επαλήθευση*). Ανοίξτε ένα ζήτημα για κάθε νέα ασταθή δοκιμή.
4. **Διορθώστε την αιτία** (μια αναμονή που λείπει, έναν κοινόχρηστο πόρο, μια συνθήκη ανταγωνισμού στο προϊόν). Μην προσθέτετε επαναλήψεις, μεγαλύτερες σταθερές καθυστερήσεις ή γενικευμένες
   παραλείψεις· μια δοκιμή που δεν μπορεί να διορθωθεί άμεσα παραλείπεται μόνο με ρητή αιτιολόγηση που κατονομάζει το ζήτημα.
5. Μια αποτυχία που αναπαράγεται μεμονωμένα είναι πραγματική αποτυχία: εμποδίζει τη συγχώνευση.

## Δοκιμές παλινδρόμησης ασφάλειας {#security-regression-tests}

Δοκιμές ενοποίησης στο `tests/ContextIndex.IntegrationTests`, εκτός αν κατονομάζεται η σουίτα:

| Περιοχή | Κλάσεις δοκιμών |
|---|---|
| Τοπικοί λογαριασμοί, πολιτική κωδικών πρόσβασης, κλείδωμα, ανάκτηση μέσω CLI | `AuthenticationSecurityTests`, `CentralModeAuthenticationTests`, `CliAccountRecoveryTests` |
| Ρύθμιση πρώτης εκτέλεσης | `SetupSecurityTests` |
| Συνεδρίες, cookie, CSRF, προστασία από πλαστογράφηση αιτημάτων | `SessionSecurityTests`, `HttpHardeningTests`, `CentralModeHardeningTests`, `AuthenticationSecurityTests` |
| Εξουσιοδότηση, απομόνωση έργων, επανέλεγχοι διαχειριστή | `ProjectIsolationTests`, `AuthorizationMatrixTests`, `WebSecurityTests`, `LinkAndPathExposureTests`, `Reports/ReportTests`, UnitTests `Security/AccessScopeTests` |
| Κλειδιά API | `ApiKeySecurityTests`, `WebSecurityTests` |
| Διακομιστής OAuth, εξωτερικό OpenID Connect | `OAuth/OAuthAuthorizationServerTests`, `OAuth/OAuthDynamicRegistrationTests`, `OAuth/ExternalOidcSignInTests` |
| Κεφαλίδες, CSP, HSTS, φιλτράρισμα ονομάτων host, προωθημένες κεφαλίδες | `HttpHardeningTests`, `CentralModeHardeningTests`, `ExplicitAllowedHostsTests`, `SetupSecurityTests`, E2E `ContentSecurityPolicyTests` |
| Περιορισμός ρυθμού, όρια αιτημάτων | `RateLimitingTests`, `AnonymousRateLimitingTests`, `HttpHardeningTests`, `ProjectIsolationTests` |
| Αφαίρεση ευαίσθητων πληροφοριών από σφάλματα | `ErrorSanitizingTests`, UnitTests `Security/SafeErrorsTests` |
| Πολιτική πηγών, ενίσχυση ασφάλειας του Git, πηγές μόνο για ανάγνωση, ανοιγμένα αρχεία | `SourcePolicyTests`, `Git/GitHardeningTests`, `Git/GitSourceTests`, `IndexingRobustnessTests`, `Indexing/IndexingLeaseAndReadOnlyTests`, UnitTests `Security/OpenedFilesTests` |
| Εργαλεία MCP μόνο για ανάγνωση | `Mcp/McpHttpProtocolTests`, `Mcp/McpStdioProtocolTests` |
| Πρόσθετα | `PluginLoaderTests`, `PluginIntegrityTests`, `Indexing/SecureDefaultsTests` |
| Προστασία κλειδοθήκης, μυστικά στα αρχεία καταγραφής, έλεγχος | `DataProtectionKeyTests`, `OAuth/SecretLoggingTests`, `Audit/AuditCoverageTests`, `Audit/ConfigurationAuditTests` |
| Εξερχόμενες συνδέσεις (μοντέλα, ενσωματώσεις) | `OutboundConnectionTests`, `Indexing/SecureDefaultsTests` |
| Συνομιλία AI: απομόνωση, εξουσιοδότηση, παραπομπές, έγχυση προτροπών, απόκρυψη ευαίσθητων πληροφοριών, λήψεις, συγκατάθεση για απομακρυσμένα τελικά σημεία | `Chat/ChatPipelineTests`, `Chat/ChatDownloadTests`, `Chat/ChatRagUnitTests`, `Chat/ChatConcurrencyTests`, `OpenApi/OpenApiDocumentTests`, Web.Tests `ChatUiTests` |
| Συνομιλία AI: τρόποι απάντησης, απόδοση σε πηγές, αναζήτηση στον ιστό, μνήμη | `Chat/ChatModesTests`, `Chat/ChatWebSearchTests`, `Chat/ChatAttributionTests`, `OutboundConnectionTests` |
| Δέσμες ενεργειών ρόλων του PostgreSQL για Docker | `PostgreSql/DockerInitScriptTests` |
| Αρχεία που περιλαμβάνονται σε commit (χωρίς δεδομένα εκτέλεσης, μυστικά ή σημειώσεις AI· η ροή εργασίας CCA κατονομάζει την έκδοση και την τιμή κατακερματισμού της συμφωνίας) | `RepositoryHygieneTests` |

Μια αλλαγή σε μία από αυτές τις περιοχές προσθέτει ή επεκτείνει μια δοκιμή στις αναφερόμενες κλάσεις.

## Σχετικές σελίδες {#related-pages}

- [Εκτέλεση από το Visual Studio: δοκιμές](./visual-studio#tests)
- [Μετεγκαταστάσεις βάσης δεδομένων: δοκιμή αναβαθμίσεων](./database-migrations.md#testing-upgrades)
- [Συνεισφορά και εκδόσεις](./contributing.md)
- [Τοπικοποίηση](./localization.md): οι δοκιμές πόρων
