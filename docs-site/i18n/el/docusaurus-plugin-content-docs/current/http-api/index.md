---
title: HTTP API
description: Το HTTP API με διαχείριση εκδόσεων στο /api/v1, η διαδραστική αναφορά του στο /api/docs, το έγγραφο OpenAPI, οι ομάδες τελικών σημείων, οι συμβάσεις και συνήθη παραδείγματα.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Το ContextIndex διαθέτει ένα JSON HTTP API στο **`/api/v1`**. Η διεπαφή ιστού, τα script, οι εργασίες CI και άλλα εργαλεία χρησιμοποιούν το ίδιο API: αναζήτηση,
έγγραφα, γράφο γνώσης, ανάλυση επιπτώσεων, πληροφορίες έργων και κατάσταση ευρετηρίασης για όλους όσοι έχουν πρόσβαση ανάγνωσης· διαχείριση
έργων, συνομιλία, παρακολούθηση, ειδοποιήσεις και διαχείριση για συνδεδεμένους χρήστες.

Αυτή η ενότητα εξηγεί πώς να χρησιμοποιείτε το API. Η αναφορά για κάθε τελικό σημείο, παράμετρο και απόκριση βρίσκεται σε δύο σημεία: στην
[Αναφορά API](./http-api/reference) αυτού του ιστοτόπου, η οποία δημιουργείται από το έγγραφο OpenAPI αυτής της έκδοσης, και στη διαδραστική
αναφορά στη **δική σας εγκατάσταση**, στο `/api/docs`, η οποία δημιουργείται από τον κώδικα ακριβώς της έκδοσης που εκτελείτε.

| Σελίδα | Περιεχόμενο |
|---|---|
| Αυτή η σελίδα | Πού βρίσκεται η αναφορά, οι ομάδες τελικών σημείων, οι συμβάσεις, παραδείγματα |
| [Πιστοποίηση](./authentication.md) | Συνεδρία προγράμματος περιήγησης, κλειδιά API, token πρόσβασης OAuth, η κεφαλίδα CSRF, ποια τελικά σημεία απαιτούν ποιον ρόλο |
| [Σφάλματα](./errors.md) | Η μορφή λεπτομερειών προβλήματος και κάθε πρόβλημα, κατάσταση και κωδικός με την αιτία και τη λύση τους |
| [Διαχείριση εκδόσεων και όρια](./versioning.md) | Πολιτική εκδόσεων, όρια ρυθμού αιτημάτων, μεγέθη σελίδων και όρια μεγέθους αιτημάτων |
| [Αναφορά API](./http-api/reference) | Κάθε τελικό σημείο με την πρόσβαση, τις παραμέτρους, τα σώματα αιτημάτων και αποκρίσεων, τους κωδικούς κατάστασης και ένα παράδειγμα `curl` |

## Η διαδραστική αναφορά: /api/docs {#the-interactive-reference-apidocs}

Ανοίξτε το **`http(s)://<your host>/api/docs`** στο πρόγραμμα περιήγησης, για παράδειγμα το `http://127.0.0.1:5184/api/docs` σε μια τοπική εγκατάσταση. Στη
διεπαφή ιστού, η καταχώριση <span class="ci-ui" data-key="NavApiDocs">Τεκμηρίωση API</span> στην πλαϊνή πλοήγηση και το ομώνυμο κουμπί στη
σελίδα <span class="ci-ui" data-key="NavDevelopers">Προγραμματιστές</span> την ανοίγουν σε νέα καρτέλα.

| Ιδιότητα | Συμπεριφορά |
|---|---|
| Ποιος μπορεί να την ανοίξει | Μόνο συνδεδεμένες συνεδρίες προγράμματος περιήγησης. Ένα αίτημα με κλειδί API ή token OAuth λαμβάνει `403`. |
| Τι εμφανίζει | Κάθε λειτουργία του `/api/v1`, ομαδοποιημένη ανά ετικέτα, με περιγραφές, προεπιλογές, επιτρεπόμενες τιμές, όρια, αποκρίσεις προβλημάτων και ρεαλιστικά παραδείγματα με ονόματα για παραμέτρους και σώματα JSON (ο επιλογέας παραδειγμάτων συμπληρώνει το αίτημα). |
| Δοκιμή αιτημάτων | Τα αιτήματα αποστέλλονται από την ίδια τη σελίδα. Όσο είστε συνδεδεμένοι, το πρόγραμμα περιήγησης επισυνάπτει αυτόματα το cookie συνεδρίας σας: το σχήμα *Cookie* δεν απαιτεί εισαγωγή στοιχείων. Για να δοκιμάσετε ένα αίτημα με κλειδί API, επιλέξτε **Bearer** στον πίνακα πιστοποίησης (είναι προεπιλεγμένο) και επικολλήστε το `cix_…`· αν αφήσετε κενό το πεδίο Bearer, το αίτημα χρησιμοποιεί τη συνεδρία σας. Κανένα στοιχείο που εισάγετε δεν αποθηκεύεται στο πρόγραμμα περιήγησης. |
| Λειτουργίες που αλλάζουν την κατάσταση | Παραθέτουν την απαιτούμενη κεφαλίδα `X-Requested-With: ContextIndex`, προσυμπληρωμένη (βλ. [την κεφαλίδα CSRF](./authentication.md#the-csrf-header)). |
| Εκτός σύνδεσης | Η σελίδα δεν φορτώνει τίποτα εκτός του διακομιστή σας: ούτε τηλεμετρία, ούτε πράκτορα AI, ούτε ενοποίηση MCP, ούτε γραμματοσειρές ιστού. |

### Γλώσσα της αναφοράς {#language-of-the-reference}

Η αναφορά ακολουθεί τη **γλώσσα της διεπαφής χρήστη** που επιλέξατε στο ContextIndex (ο επιλογέας γλώσσας την αποθηκεύει στο cookie τοπικών ρυθμίσεων):

- η ίδια η διεπαφή της αναφοράς (κουμπιά, πίνακες) εμφανίζεται σε αυτή τη γλώσσα, από δεξιά προς τα αριστερά για τα αραβικά·
- οι περιγραφές του API (εισαγωγή, ονόματα ομάδων, συνόψεις, περιγραφές παραμέτρων και σχημάτων, τίτλοι παραδειγμάτων) μεταφράζονται:
  η σελίδα φορτώνει το έγγραφο ως `/openapi/v1.json?lang=<code>` (`de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`).

Τα στοιχεία που προορίζονται για μηχανική επεξεργασία δεν μεταφράζονται ποτέ: οι διαδρομές, τα αναγνωριστικά λειτουργιών, τα ονόματα ετικετών, τα ονόματα σχημάτων, οι τιμές απαριθμήσεων, τα ονόματα παραμέτρων και τα παραδείγματα JSON
είναι ίδια σε κάθε γλώσσα. Χωρίς `lang` (ή με `lang=en` ή άγνωστο κωδικό), το έγγραφο είναι στα αγγλικά, ώστε οι γεννήτριες
κώδικα να λαμβάνουν πάντα το ίδιο αρχείο.

:::note[Τα μηνύματα σφάλματος είναι στα αγγλικά]

Τα μηνύματα στις αποκρίσεις σφαλμάτων του API και του MCP είναι στα αγγλικά σε κάθε γλώσσα· δεν εξαρτώνται από το `Accept-Language`. Η διεπαφή ιστού
εμφανίζει τα ίδια μηνύματα της υπηρεσίας μεταφρασμένα.

:::

## Το έγγραφο OpenAPI {#the-openapi-document}

| | |
|---|---|
| URL | `/openapi/v1.json` (προαιρετικά `?lang=<code>` για μεταφρασμένες περιγραφές) |
| Μορφή | OpenAPI **3.1** |
| Πρόσβαση | Οποιοσδήποτε καλών με πιστοποίηση: συνεδρία προγράμματος περιήγησης, κλειδί API ή token πρόσβασης OAuth. Τα ανώνυμα αιτήματα λαμβάνουν `401`. |
| Πεδίο κάλυψης | Μόνο το HTTP API στο `/api/v1`. Τα τελικά σημεία φορμών του προγράμματος περιήγησης στα `/account` και `/culture`, το τελικό σημείο MCP `/mcp` και τα τελικά σημεία OAuth στο `/connect` δεν περιλαμβάνονται σε αυτό. |

Στη σελίδα <span class="ci-ui" data-key="NavDevelopers">Προγραμματιστές</span>, το κουμπί <span class="ci-ui">OpenAPI (JSON)</span> το ανοίγει στο πρόγραμμα περιήγησης. Πραγματοποιήστε λήψη
του για χρήση σε γεννήτρια πελάτη:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" -o contextindex-openapi.json http://127.0.0.1:5184/openapi/v1.json
```

Το έγγραφο δηλώνει τρία σχήματα ασφάλειας και κάθε λειτουργία παραθέτει τα σχήματα που δέχεται:

| Σχήμα | Τύπος | Γίνεται αποδεκτό από |
|---|---|---|
| `ApiKey` | κεφαλίδα `X-Api-Key` | Τελικά σημεία Γνώσης και Εξερευνητή γράφων· τελικά σημεία διαχείρισης έργων και διαχείρισης με κλειδί που έχει το εύρος `write` ή `admin` |
| `Bearer` | `Authorization: Bearer cix_…` (τα token πρόσβασης OAuth χρησιμοποιούν την ίδια κεφαλίδα) | Τελικά σημεία Γνώσης και Εξερευνητή γράφων· τελικά σημεία διαχείρισης έργων και διαχείρισης με κλειδί που έχει το εύρος `write` ή `admin` |
| `Cookie` | το cookie συνεδρίας του προγράμματος περιήγησης `ContextIndex.Auth` | Κάθε προστατευμένο τελικό σημείο· το μοναδικό σχήμα των τελικών σημείων που απαιτούν διαδραστική συνεδρία |

Το `GET /api/v1/health` δεν έχει απαίτηση ασφάλειας. Κάθε λειτουργία αναφέρει επίσης ποιος μπορεί να την καλέσει και το όριο ρυθμού αιτημάτων της στις επεκτάσεις
`x-contextindex-access` και `x-contextindex-rate-limit` (βλ. [Πρόσβαση στο έγγραφο OpenAPI](./http-api/reference#openapi-extensions)).

## Ομάδες τελικών σημείων {#endpoint-groups}

Οι ομάδες είναι οι ετικέτες της αναφοράς. «Ανάγνωση» σημαίνει οποιονδήποτε καλούντα με πιστοποίηση και πρόσβαση ανάγνωσης στο έργο (συνεδρία προγράμματος περιήγησης, κλειδί API
ή token OAuth)· «Συνεδρία» σημαίνει συνδεδεμένη συνεδρία προγράμματος περιήγησης ή κλειδί API με το εύρος `write`. Λεπτομέρειες ανά ρόλο: [Πιστοποίηση](./authentication.md#who-may-call-what).

| Ομάδα (ετικέτα) | Διαδρομές | Πρόσβαση | Χρήση |
|---|---|---|---|
| [Σύστημα](./http-api/reference/system) | `GET /api/v1/health` | Ανώνυμη | Έλεγχος ενεργής λειτουργίας: `{"status": "ok", "product": "ContextIndex", "version": "…"}` |
| [Γνώση](./http-api/reference/knowledge) | `/api/v1/search`, `/documents/{id}`, `/projects`, `/projects/{projectId}`, `/projects/{projectId}/document`, `/projects/{projectId}/documents`, `/projects/{projectId}/hierarchy`, `/entities`, `/entities/details`, `/tables/{name}`, `/graph/trace`, `/graph/impact`, `/graph/mermaid`, `/indexing/status` | Ανάγνωση | Αναζήτηση, ανάγνωση εγγράφων, εύρεση οντοτήτων, λεπτομέρειες πινάκων, ίχνη εξαρτήσεων, ανάλυση επιπτώσεων, διαγράμματα Mermaid, στατιστικά έργων και κατάσταση ευρετηρίασης |
| [Εξερευνητής γράφων](./http-api/reference/graph-explorer) | `/api/v1/graph/explorer/files`, `/architecture`, `/knowledge`, `/cross-project`, `/{view}/mermaid` | Ανάγνωση | Οι γράφοι περιορισμένης έκτασης του [Εξερευνητή γράφων](../user-guide/graph-explorer.mdx) |
| [Διαχείριση έργων](./http-api/reference/project-management) | `/api/v1/manage/projects…` | Συνεδρία | Δημιουργία, αλλαγή και διαγραφή έργων, προσθήκη εκτελέσεων ευρετηρίασης στην ουρά, κατάσταση Git των φακέλων |
| [Ευρετηρίαση](./http-api/reference/indexing) | `/api/v1/manage/runs…` | Συνεδρία | Πρόσφατες εκτελέσεις, ακύρωση εκτέλεσης, διαγνωστικά ευρετηρίασης |
| [Βάσεις δεδομένων έργων](./http-api/reference/project-databases) | `/api/v1/manage/projects/{projectId}/storage…`, `/api/v1/admin/storage…` | Συνεδρία | Η βάση δεδομένων ενός έργου: κατάσταση, έλεγχος σύνδεσης, μεταφορά της σε άλλη βάση δεδομένων |
| [Κλειδιά API](./http-api/reference/api-keys) | `/api/v1/account/api-keys` | Συνεδρία | Δημιουργία, προβολή λίστας και ανάκληση των δικών σας κλειδιών API |
| [Αναφορές](./http-api/reference/reports) | `/api/v1/reports/statistics`, `/summary.html`, `/summary.pdf` | Συνεδρία | Στατιστικά και συνοπτική αναφορά |
| [Συνομιλία](./http-api/reference/chat) | `/api/v1/chat…` | Συνεδρία | Συνομιλίες AI (οι απαντήσεις μεταδίδονται ως ροή `text/event-stream`), μνήμη, η δική σας χρήση συνομιλίας |
| [Παρακολούθηση](./http-api/reference/monitoring) | `/api/v1/monitoring…` | Συνεδρία | Προειδοποιήσεις, αναλυτικά στοιχεία ευρετηρίασης, ποιότητα γνώσης, αρχεία καταγραφής εκτελέσεων |
| [Οι ειδοποιήσεις μου](./http-api/reference/my-notifications) | `/api/v1/account/notifications…` | Συνεδρία | Οι δικές σας προτιμήσεις ειδοποιήσεων, Telegram και προσωπικό webhook |
| [Διαχείριση](./http-api/reference/administration) | `/api/v1/admin/settings`, `/users`, `/permissions`, `/audit`, `/source-policy`, `/models`, `/embedding-profiles`, `/project-embeddings`, `/plugins`, `/updates`, `/usage-statistics`, `/oauth-clients` | Συνεδρία Διαχειριστή | Ρυθμίσεις συστήματος, χρήστες και δικαιώματα, αρχείο ελέγχου, μοντέλα ενσωματώσεων, πρόσθετα, ενημερώσεις, στατιστικά χρήσης, Πελάτες OAuth |
| [Διαχείριση συνομιλιών](./http-api/reference/chat-administration) | `/api/v1/admin/chat…` | Συνεδρία Διαχειριστή | Μοντέλα συνομιλίας, λήψεις, περιβάλλον εκτέλεσης, ρυθμίσεις, αναλυτικά στοιχεία |
| [Διαχείριση παρακολούθησης](./http-api/reference/monitoring-administration) | `/api/v1/admin/monitoring…` | Συνεδρία Διαχειριστή | Πίνακας ελέγχου, πόροι, αναλυτικά στοιχεία αιτημάτων και MCP, ποιότητα αναζήτησης, πακέτο διαγνωστικών, διατήρηση |
| [Διαχείριση ειδοποιήσεων](./http-api/reference/notification-administration) | `/api/v1/admin/notifications…` | Συνεδρία Διαχειριστή | Κανάλια, webhook, παραδόσεις |
| [Σύνδεσμοι βάσεων δεδομένων](./http-api/reference/database-connectors) | `/api/v1/admin/database-connectors…` | Συνεδρία Διαχειριστή | Η Σύνδεση PostgreSQL για βάσεις δεδομένων έργων |
| [Βάση δεδομένων διαχείρισης](./http-api/reference/management-database) | `/api/v1/admin/database…` | Συνεδρία Διαχειριστή | Η βάση δεδομένων χρηστών, ρυθμίσεων και έργων |
| [Πρόσθετα](./http-api/reference/plugins) | `/api/v1/ui-contributions…` | Ανάγνωση, Συνεδρία | Σελίδες, ενότητες, κάρτες, στοιχεία της επάνω γραμμής, ρυθμίσεις και θέματα από πρόσθετα: περιεχόμενο, κουμπιά και ρυθμίσεις |

Τα τελικά σημεία OAuth 2.1 (`/.well-known/…`, `/connect/authorize`, `/connect/token`, `/connect/revoke`, `/connect/register`) εξυπηρετούν πελάτες MCP·
περιγράφονται στο [Απομακρυσμένο MCP μέσω HTTP](../mcp/remote-mcp.md).

## Συμβάσεις {#conventions}

- **JSON.** Τα αιτήματα και οι αποκρίσεις είναι σε JSON με ονόματα `camelCase`· οι απαριθμήσεις είναι συμβολοσειρές (`"Queued"`, `"keyword"`)· οι ιδιότητες των οποίων η τιμή
  είναι `null` παραλείπονται από τις αποκρίσεις. Αποστέλλετε σώματα με `Content-Type: application/json` (διαφορετικά `415`).
- **Άλλες μορφές:** Τα `/api/v1/graph/mermaid` και `/graph/explorer/{view}/mermaid` επιστρέφουν `text/plain`, το `/reports/summary.html` HTML,
  το `/reports/summary.pdf` ένα PDF, τα τελικά σημεία `*.csv` CSV και η απάντηση συνομιλίας `text/event-stream`.
- **Σφάλματα**: λεπτομέρειες προβλήματος κατά RFC 9457 (`application/problem+json`) σε κάθε περιβάλλον: βλ. [Σφάλματα](./errors.md).
- **Χωρίς προσωρινή αποθήκευση.** Οι αποκρίσεις των `/api`, `/mcp` και `/connect` φέρουν `Cache-Control: no-store`.
- **Εξουσιοδότηση ανά έργο.** Για κάθε έργο ελέγχεται χωριστά η εξουσιοδότηση και η ανάγνωση γίνεται από τη δική του βάση δεδομένων. Ένα έργο που δεν μπορείτε να διαβάσετε
  συμπεριφέρεται σαν να μην υπάρχει (`404`), ενώ μια αναζήτηση σε πολλά έργα επιστρέφει μόνο αποτελέσματα από έργα με πρόσβαση ανάγνωσης.
- **Λειτουργίες μεγάλης διάρκειας** (ευρετηρίαση, μεταφορές βάσεων δεδομένων, λήψεις μοντέλων) ξεκινούν μια εργασία στο παρασκήνιο και επιστρέφουν `202 Accepted`· παρακολουθήστε την εργασία μέσω
  του τελικού σημείου κατάστασής της.
- **Επαναλαμβανόμενες παράμετροι.** Παράμετροι όπως οι `project` και `kind` μπορούν να επαναλαμβάνονται (`project=shop&project=erp`), με έως 50 τιμές η καθεμία.

### Σελιδοποίηση {#pagination}

Χρησιμοποιούνται τρεις τρόποι σελιδοποίησης. Σε όλους γίνεται επικύρωση: οι τιμές κάτω από το ελάχιστο προκαλούν `400`, ενώ οι τιμές πάνω από το τεκμηριωμένο μέγιστο
**μειώνονται** σε αυτό (χωρίς σφάλμα).

| Τρόπος | Παράμετροι | Χρησιμοποιείται από | Απόκριση |
|---|---|---|---|
| Σελίδες | `page` (από 1) και `pageSize` | `/search` (10 ανά σελίδα, έως τη ρύθμιση συστήματος `SearchMaxPageSize`, 50 από προεπιλογή), `/entities` (25, έως 100) | `page`, `pageSize`, `totalResults`, `hasMore` (αναζήτηση)· `items`, `hasMore` (οντότητες) |
| Μετατόπιση | `offset` (από 0) και `limit` | `/projects/{projectId}/documents` (100, έως 500), `/manage/runs/diagnostics` (100), οι λίστες εκτελέσεων και τα αρχεία καταγραφής της παρακολούθησης | τα στοιχεία, με `total` όπου το τελικό σημείο το παρέχει |
| Γραμμές | `startLine`, `endLine`, `maxLines` | `/documents/{id}` και `/projects/{projectId}/document` (400 γραμμές, έως 2.000) | `startLine`, `endLine`, `totalLines`, `truncated`, `nextStartLine` |

Όλες οι προεπιλογές και οι μέγιστες τιμές: [Διαχείριση εκδόσεων και όρια](./versioning.md#page-sizes).

## Παραδείγματα {#examples}

Τα παραδείγματα χρησιμοποιούν ένα κλειδί API στη μεταβλητή περιβάλλοντος `CONTEXTINDEX_KEY` και μια τοπική εγκατάσταση στη διεύθυνση `http://127.0.0.1:5184`. Δημιουργήστε το
κλειδί στην ενότητα <span class="ci-ui" data-key="NavApiAccess">Πρόσβαση API</span> στη διεπαφή ιστού (δείτε [Πρόσβαση API](../user-guide/api-access.mdx))· η μυστική τιμή εμφανίζεται
μία φορά.

### Αναζήτηση {#example-search}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" \
  "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
```

```powershell
$headers = @{ "X-Api-Key" = $env:CONTEXTINDEX_KEY }
$r = Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
$r.results | Select-Object citation, excerpt
```

Η απόκριση (σε συντομευμένη μορφή):

```json
{
  "query": "orders cancelled", "modeRequested": "hybrid", "modeUsed": "keyword", "page": 1, "pageSize": 5,
  "totalResults": 2, "hasMore": false, "projectsSearched": ["shop-docs"],
  "results": [
    { "documentId": 1099511627777, "projectId": "shop-docs", "projectName": "Shop documentation", "storage": "sqlite",
      "source": "docs", "path": "orders.md", "title": "Orders", "kind": "markdown", "headingPath": "Orders > Cancellation",
      "startLine": 5, "endLine": 7, "excerpt": "An order can be cancelled until it is shipped.", "score": 0.6811,
      "matchedBy": "keyword", "citation": "shop-docs/docs/orders.md:5-7", "alsoFoundIn": [] }
  ],
  "relatedEntities": [ { "key": "table:sales.orders", "kind": "table", "name": "orders", "projectId": "shop-docs" } ],
  "warnings": [], "projects": [ { "id": "shop-docs", "name": "Shop documentation", "storage": "sqlite", "status": "searched" } ],
  "failedProjects": [], "partial": false
}
```

- Το `mode` είναι `hybrid` (προεπιλογή), `keyword` ή `semantic`. Το `modeUsed` δηλώνει τι χρησιμοποιήθηκε πραγματικά: χωρίς μοντέλο ενσωματώσεων, η υβριδική
  αναζήτηση μεταπίπτει σε αναζήτηση με λέξεις-κλειδιά.
- Χωρίς `project`, η αναζήτηση εκτελείται σε όλα τα έργα για τα οποία έχετε δικαίωμα ανάγνωσης, το καθένα στη δική του βάση δεδομένων. Όταν δεν είναι δυνατή η ανάγνωση της βάσης δεδομένων ενός έργου, η
  αναζήτηση εξακολουθεί να επιστρέφει απόκριση: το έργο αυτό παρατίθεται στο `failedProjects`, η καταχώρισή του στο `projects` έχει `"status": "failed"` και το `partial` είναι
  `true`.
- Πρόσθετα φίλτρα: `kind` (είδη εγγράφων, μπορεί να επαναληφθεί), `branch`, `pathPrefix`, `approvedOnly`, `committedOnly`, `includeLinked`,
  `collapseDuplicates`.
- Όσο είναι επιλεγμένο ένα πρόσθετο αναταξινόμησης αναζήτησης για τα έργα, το `reranking` δείχνει αν αναδιέταξε τα πρώτα αποτελέσματα (`status`
  `applied`, `fallback` ή `skipped`, με `reranker`, `name`, `candidates`, `durationMs` και `reason`)· τα αναταξινομημένα αποτελέσματα φέρουν
  `reranked` και `rerankScore`. Δείτε [Αναταξινόμηση](./user-guide/search#reranking).

### Ανάγνωση εγγράφου {#example-document}

Με αναγνωριστικό (από αποτέλεσμα αναζήτησης) ή με έργο και διαδρομή:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/documents/1099511627777?startLine=1&maxLines=200"
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/projects/shop-docs/document?path=docs/orders.md"
```

Το `path` είναι `<source folder name>/<relative path>` ή μόνο η σχετική διαδρομή. Η απόκριση περιλαμβάνει τα `document` (μεταδεδομένα), `content` και τα
πεδία σελιδοποίησης· όταν το `truncated` είναι `true`, ζητήστε το επόμενο μέρος με `startLine=<nextStartLine>`. Το `outline=true` επιστρέφει τη διάρθρωση
του εγγράφου.

### Ανάλυση επιπτώσεων {#example-impact}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&diagram=true"
```

```powershell
Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&depth=3"
```

Το `key` είναι ένα κλειδί οντότητας (`table:sales.orders`) ή ένα όνομα· βρείτε κλειδιά με `GET /api/v1/entities?name=orders`. Ένα όνομα που αντιστοιχεί σε πολλές
οντότητες επιστρέφει `409` με τις υποψήφιες οντότητες στο `candidates` για να επιλέξετε (δείτε [Σφάλματα](./errors.md#ambiguous-entity)). Από προεπιλογή χρησιμοποιούνται επαληθευμένες και τεκμηριωμένες
σχέσεις· το `minimumCertainty=inferred` (ή το `includeInferred=true`) προσθέτει σχέσεις που έχουν συναχθεί. Το `diagram=true` προσθέτει ένα διάγραμμα
Mermaid.

### Έναρξη ευρετηρίασης {#example-indexing}

Η προσθήκη μιας εκτέλεσης ευρετηρίασης στην ουρά είναι λειτουργία **διαχείρισης**: απαιτεί δικαίωμα διαχείρισης για το έργο, με συνδεδεμένη συνεδρία προγράμματος περιήγησης
και την κεφαλίδα CSRF ή με κλειδί API που έχει το εύρος `write` (ένα κλειδί μόνο για ανάγνωση λαμβάνει `403`). Για ευρετηρίαση χωρίς επίβλεψη, χρησιμοποιήστε ένα τέτοιο κλειδί, το χρονοδιάγραμμα ευρετηρίασης του έργου ή τη γραμμή εντολών
([contextindex index](../cli/index-command.md)).

Ένα script μπορεί να συνδεθεί όπως το πρόγραμμα περιήγησης (με τοπικό λογαριασμό· δεν είναι δυνατό με ενιαία σύνδεση):

```powershell
$base = "http://127.0.0.1:5184"
$login = Invoke-WebRequest "$base/account/login" -SessionVariable session
$token = ($login.InputFields | Where-Object name -eq "__RequestVerificationToken").value
Invoke-WebRequest "$base/account/login" -WebSession $session -Method Post -Body @{
  "__RequestVerificationToken" = $token; userName = "admin"; password = $env:CONTEXTINDEX_PASSWORD } | Out-Null

$run = Invoke-RestMethod "$base/api/v1/manage/projects/shop-docs/index" -WebSession $session -Method Post `
  -Headers @{ "X-Requested-With" = "ContextIndex" } -ContentType "application/json" -Body '{"fullRebuild": false}'
$run.status   # Queued
```

Η απόκριση είναι `202 Accepted` με την εκτέλεση (`id`, `status` `Queued`, `trigger` `Api`). Το `{"fullRebuild": true}` ανακατασκευάζει ολόκληρο το
ευρετήριο. Παρακολουθήστε την εκτέλεση με `GET /api/v1/indexing/status?projectId=shop-docs` (και με κλειδί API) ή
`GET /api/v1/manage/runs?projectId=shop-docs`.

Η κεφαλίδα `Location` της απόκρισης παραπέμπει στο `GET /api/v1/monitoring/indexing/runs/{runId}`: την κατάσταση της εκτέλεσης, τους χρόνους και την πρόοδο σε πραγματικό
χρόνο, με συνεδρία προγράμματος περιήγησης ή κλειδί με το εύρος `write` (όπως η *επανάληψη επεξεργασίας αποτυχημένων αρχείων*). Η δημιουργία έργου (`POST /api/v1/manage/projects`) επιστρέφει απόκριση με
`Location` `GET /api/v1/manage/projects/{id}`, η δημιουργία ερωτήματος αναφοράς με `GET /api/v1/admin/monitoring/reference-queries/{id}` και η δημιουργία
webhook συστήματος με `GET /api/v1/admin/notifications/webhooks/{id}`· όλα αυτά επιστρέφουν απόκριση.

### C# {#example-csharp}

```csharp
using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5184") };
http.DefaultRequestHeaders.Add("X-Api-Key", Environment.GetEnvironmentVariable("CONTEXTINDEX_KEY"));
var search = await http.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=hybrid&pageSize=5");
foreach (var hit in search.GetProperty("results").EnumerateArray())
    Console.WriteLine($"{hit.GetProperty("citation")}  {hit.GetProperty("excerpt")}");
```

## Σχετικές σελίδες {#related-pages}

- [Πιστοποίηση](./authentication.md), [Σφάλματα](./errors.md), [Διαχείριση εκδόσεων και όρια](./versioning.md).
- [Πρόσβαση API](../user-guide/api-access.mdx): δημιουργία κλειδιών API στη διεπαφή ιστού.
- [MCP](../mcp/index.md): η ίδια γνώση για πράκτορες προγραμματισμού μέσω του Model Context Protocol.
- [Αναφορά CLI](../cli/index.md): ευρετηρίαση και αναζήτηση από τη γραμμή εντολών.
