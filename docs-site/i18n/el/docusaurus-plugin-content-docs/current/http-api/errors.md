---
title: Σφάλματα
description: Η μορφή λεπτομερειών προβλήματος (RFC 9457) κάθε σφάλματος του HTTP API, οι κωδικοί προβλημάτων, τα σφάλματα επικύρωσης, ο περιορισμός ρυθμού αιτημάτων, τα όρια μεγέθους και η αιτία και η λύση για καθένα από αυτά.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Κάθε σφάλμα του `/api/...` είναι ένα αντικείμενο **λεπτομερειών προβλήματος** (RFC 9457, παλαιότερα RFC 7807) με τύπο περιεχομένου
`application/problem+json`, σε κάθε περιβάλλον, συμπεριλαμβανομένου του Development. Οι αποκρίσεις δεν περιέχουν ποτέ ίχνη στοίβας, SQL, εσωτερικές λεπτομέρειες
του συστήματος αρχείων του διακομιστή, κεφαλίδες αιτημάτων ή cookie: τα μη αναμενόμενα σφάλματα καταγράφονται στον διακομιστή και απαντώνται με ένα γενικό μήνυμα.

## Η μορφή {#the-format}

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found",
  "status": 404,
  "detail": "The document was not found or you do not have access to it.",
  "traceId": "00-af04fd4b3ac6e222689bbb080e2995f4-f07eb072d99f86e4-02"
}
```

| Μέλος | Σημασία |
|---|---|
| `type` | Ένας σύνδεσμος προς την κατάσταση HTTP στο RFC 9110 (για το `429`: RFC 6585, `https://tools.ietf.org/html/rfc6585#section-4`· `about:blank` για κατάσταση χωρίς τέτοιο σύνδεσμο). Περιγράφει την κατάσταση, όχι το πρόβλημα του ContextIndex. |
| `title` | Μια σύντομη, σταθερή σύνοψη του είδους του προβλήματος, για παράδειγμα `Invalid request`, `Forbidden`, `Conflict`· διαφορετικά, η φράση αιτιολόγησης της κατάστασης. |
| `status` | Ο κωδικός κατάστασης HTTP, επαναλαμβανόμενος. |
| `detail` | Τι ακριβώς πήγε στραβά, στα Αγγλικά. Εμφανίστε το στον χρήστη. Ένα πρόβλημα χωρίς δικό του μήνυμα λαμβάνει μια πρόταση για την κατάστασή του, για παράδειγμα <span class="ci-msg">The request conflicts with the current state of the resource.</span> |
| `traceId` | Το αναγνωριστικό ίχνους W3C του αιτήματος. Αναφέρετέ το όταν αναφέρετε ένα πρόβλημα: η καταχώριση αρχείου καταγραφής του αιτήματος στον διακομιστή φέρει το ίδιο αναγνωριστικό. |
| `errors` | Μόνο για προβλήματα επικύρωσης: ένα αντικείμενο με μία καταχώριση ανά πεδίο που παραβιάζει τους κανόνες, καθεμία από τις οποίες είναι μια λίστα μηνυμάτων. |
| `code` | Μόνο για προβλήματα που ένα πρόγραμμα-πελάτης πρέπει να χειρίζεται μέσω κώδικα: ένα σταθερό αναγνωριστικό, βλ. [Κωδικοί προβλημάτων](#problem-codes). |
| Πρόσθετα μέλη | Ορισμένα προβλήματα προσθέτουν δεδομένα: `candidates`, `reasons`, `role`, `fix`, `fallbackProvider`, `projectId`, `releasesUrl`. |

Κάθε πρόβλημα που γράφει ο διακομιστής έχει `type`, `title`, `status` και `detail`, καθώς και `traceId`: ο διακομιστής συμπληρώνει τα μέλη που λείπουν από ένα πρόβλημα
πριν από την αποστολή του. Βασίστε τα προγράμματα-πελάτες στα `status` και, όπου υπάρχει, στο `code`. Τα `title` και `detail` προορίζονται για ανθρώπους: το `detail` μπορεί να αλλάζει μεταξύ εκδόσεων.

:::note[Μηνύματα στα Αγγλικά]

Τα μηνύματα σφαλμάτων του API και του MCP είναι στα Αγγλικά σε κάθε γλώσσα του περιβάλλοντος χρήστη και για κάθε τιμή του `Accept-Language`. Το περιβάλλον ιστού εμφανίζει τα ίδια μηνύματα
των υπηρεσιών μεταφρασμένα.

:::

## Σφάλματα επικύρωσης (400) {#validation-errors}

Οι παράμετροι επικυρώνονται πριν εκτελεστεί το τελικό σημείο. Ένα πρόβλημα επικύρωσης κατονομάζει κάθε πεδίο που παραβιάζει τους κανόνες στο `errors`, και το `detail` επαναλαμβάνει το
πρώτο ως `field: message`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Invalid request", "status": 400,
  "detail": "mode: 'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic.",
  "errors": { "mode": ["'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic."] },
  "traceId": "00-…"
}
```

| Μήνυμα (στο `errors`) | Αιτία | Λύση |
|---|---|---|
| Το μήνυμα της ίδιας της παραμέτρου, για παράδειγμα <span class="ci-msg">The search text is required.</span> (`q`)· διαφορετικά <span class="ci-msg">This parameter is required.</span> | Μια υποχρεωτική παράμετρος λείπει ή είναι κενή (`q`, `key`, `path`, `repository`, …) | Στείλτε την παράμετρο. |
| <span class="ci-msg">'\{value}' is not allowed. Allowed values: \{list}.</span> | Μια τιμή εκτός ενός κλειστού συνόλου (`mode`, `direction`, `minimumCertainty`, `storage`, `format`, `range`, `groupBy`, …), με σύγκριση χωρίς διάκριση πεζών-κεφαλαίων | Χρησιμοποιήστε μία από τις τιμές που παρατίθενται. |
| <span class="ci-msg">Must be at least \{n}.</span> | Ένας αριθμός κάτω από την ελάχιστη τιμή του (`page=0`, `offset=-1`, `pageSize=0`) | Χρησιμοποιήστε έναν αριθμό ίσο ή μεγαλύτερο από την ελάχιστη τιμή. Οι τιμές **πάνω** από μια μέγιστη τιμή δεν αποτελούν σφάλμα: μειώνονται στο όριο. |
| <span class="ci-msg">At most \{n} characters are allowed.</span> | Ένα κείμενο μεγαλύτερο από το μέγιστο επιτρεπόμενο μήκος του (για παράδειγμα `q` με περισσότερους από 1.000 χαρακτήρες) | Συντομεύστε το κείμενο. |
| <span class="ci-msg">'\{value}' is not valid here: expected \{what}.</span> | Μια τιμή που δεν μπορεί να διαβαστεί ως ο τύπος της παραμέτρου: `page=abc` (<span class="ci-msg">expected a whole number</span>), `sourceId=not-a-guid` (<span class="ci-msg">expected a GUID such as 3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90</span>), ημερομηνία (<span class="ci-msg">expected a date and time such as 2026-11-22T08:30:00Z</span>), `true`/`false` | Στείλτε την τιμή στην αναμενόμενη μορφή. Για κλειστά σύνολα, το μήνυμα παραθέτει τις επιτρεπτές τιμές. |

Ένα διαφορετικό `400` χωρίς `errors`, με τίτλο `Invalid request`:

| Λεπτομέρεια | Αιτία | Λύση |
|---|---|---|
| <span class="ci-msg">At most 50 values are allowed for '\{name}'.</span> | Μια επαναλαμβανόμενη παράμετρος (`project`, `kind`, `relationKind`, …) στάλθηκε περισσότερες από 50 φορές | Στείλτε έως 50 τιμές ή παραλείψτε το φίλτρο για να χρησιμοποιήσετε όλες τις τιμές. |

### Σώματα αιτημάτων {#request-bodies}

| Κατάσταση | Μήνυμα | Αιτία | Λύση |
|---|---|---|---|
| 400 | <span class="ci-msg">body: The request body is not valid JSON (line 1, position 14).</span> | Συντακτικό σφάλμα JSON· η θέση το υποδεικνύει | Διορθώστε το JSON. |
| 400 | <span class="ci-msg">expiresInDays: Expected a whole number (line 1, position 32).</span> | Μια τιμή λανθασμένου τύπου· το πεδίο κατονομάζεται (τα εμφωλευμένα πεδία ως `options.temperature`, τα στοιχεία λίστας ως `folders[0].path`). Ο αναμενόμενος τύπος είναι ένας από τους εξής: ακέραιος αριθμός, αριθμός, true ή false, τιμή κειμένου (συμβολοσειρά JSON), GUID, ημερομηνία και ώρα, λίστα (Πίνακας JSON), αντικείμενο ή απαρίθμηση (<span class="ci-msg">one of: …</span>). | Στείλτε την τιμή με τον σωστό τύπο JSON. |
| 400 | <span class="ci-msg">This property is required.</span> (για κάθε ιδιότητα που λείπει) | Λείπουν υποχρεωτικές ιδιότητες του σώματος | Προσθέστε τις. |
| 400 | <span class="ci-msg">body: A JSON request body is required.</span> | Το τελικό σημείο χρειάζεται σώμα και δεν στάλθηκε κανένα | Στείλτε σώμα JSON (`{}` όπου όλα είναι προαιρετικά). |
| 415 | <span class="ci-msg">Send the request body as JSON with the header Content-Type: application/json.</span> (τίτλος `Unsupported media type`) | Το σώμα στάλθηκε με άλλον τύπο περιεχομένου | Ορίστε `Content-Type: application/json`. |

### Κανόνες που ελέγχονται από τις υπηρεσίες {#service-validation}

Οι κανόνες που εξαρτώνται από περισσότερες από μία τιμές ή από αποθηκευμένα δεδομένα (ένας φάκελος έργου εκτός των επιτρεπόμενων ριζικών καταλόγων, ένα άγνωστο προφίλ ενσωματώσεων,
μη έγκυρες ρυθμίσεις συστήματος, ένα όνομα κλειδιού API) ελέγχονται από την υπηρεσία. Είναι σφάλματα `400` με τίτλο `Validation failed` και `errors`
με κλειδιά τις ιδιότητες, για παράδειγμα `Folders[docs].Path` για έναν φάκελο έργου ή `SearchDefaultPageSize` για μια ρύθμιση συστήματος. Ένας κανόνας
μεταξύ δύο τιμών αναφέρεται στην τιμή που τον παραβιάζει. Όπως και στα άλλα προβλήματα επικύρωσης, το `detail` επαναλαμβάνει το πρώτο σφάλμα ως
`field: message`· το `errors` περιέχει όλα τα σφάλματα.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed", "status": 400,
  "detail": "Folders[docs].Path: An absolute folder path is required.",
  "errors": { "Folders[docs].Path": ["An absolute folder path is required."] },
  "traceId": "00-…"
}
```

Ένας κανόνας υπηρεσίας που κατονομάζει μια παράμετρο ερωτήματος (για παράδειγμα <span class="ci-msg">'from' must be before 'to'.</span>) είναι πρόβλημα επικύρωσης
για αυτή την παράμετρο (τίτλος `Invalid request`).

## Πιστοποίηση και εξουσιοδότηση {#authentication-and-authorization}

| Κατάσταση | Τίτλος | Λεπτομέρεια | Αιτία | Λύση |
|---|---|---|---|---|
| 401 | `Unauthorized` | <span class="ci-msg">Authentication is required: sign in to the web UI (browser session) or send an API key as 'Authorization: Bearer cix_...'.</span> | Απουσία διαπιστευτηρίου ή άγνωστο, ληγμένο ή ανακληθέν κλειδί API, ή ο κάτοχος του κλειδιού είναι απενεργοποιημένος, ή μη έγκυρο token OAuth | Στείλτε ένα έγκυρο κλειδί· δημιουργήστε ένα νέο αν έχει λήξει. |
| 403 | `Forbidden` | <span class="ci-msg">You are authenticated but not allowed to do this: the endpoint needs another role or project permission, an API key with the write or admin scope (beyond knowledge reads), or a browser session.</span> | Κλειδί API χωρίς το απαιτούμενο εύρος, ή token OAuth, σε τελικό σημείο διαχείρισης έργων, συνομιλίας, παρακολούθησης ή διαχείρισης συστήματος, ή απουσία ρόλου | Χρησιμοποιήστε κλειδί με το απαιτούμενο [εύρος](./authentication.md#key-scopes) ή συνεδρία προγράμματος περιήγησης με τον απαιτούμενο ρόλο, βλ. [Ποιος μπορεί να καλεί τι](./authentication.md#who-may-call-what). |
| 403 | `Forbidden` | <span class="ci-msg" data-key="AdministratorRequired">Απαιτείται δικαίωμα διαχειριστή.</span> | Ένα τελικό σημείο διαχείρισης που καλείται από χρήστη που δεν είναι διαχειριστής (επανελέγχεται στη βάση δεδομένων σε κάθε αίτημα) | Απευθυνθείτε σε έναν διαχειριστή. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="CannotManageProject">Δεν μπορείτε να διαχειριστείτε αυτό το έργο.</span> ή <span class="ci-msg">You cannot manage project '\{0}'.</span> | Αλλαγή, ευρετηρίαση ή ακύρωση εκτελέσεων ενός έργου χωρίς το δικαίωμα διαχείρισης | Ζητήστε το δικαίωμα Διαχείριση για το έργο. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="Svc_ProjectCreateAdminOnly">Μόνο οι διαχειριστές μπορούν να δημιουργούν έργα.</span> | Δημιουργία έργου χωρίς τον ρόλο διαχειριστή | Απευθυνθείτε σε έναν διαχειριστή. |
| 403 | `CSRF check failed` | <span class="ci-msg">Missing X-Requested-With: ContextIndex header.</span> | Ένα αίτημα που αλλάζει την κατάσταση με το cookie συνεδρίας αλλά χωρίς την κεφαλίδα CSRF | Προσθέστε `X-Requested-With: ContextIndex`, βλ. [την κεφαλίδα CSRF](./authentication.md#the-csrf-header). |

Άλλα μηνύματα `403` προέρχονται από τις υπηρεσίες, για παράδειγμα τα μηνύματα κλειδιών API στην ενότητα [Πιστοποίηση](./authentication.md#creating-a-key).

## Δεν βρέθηκε και μη επιτρεπόμενη μέθοδος {#not-found}

| Κατάσταση | Λεπτομέρεια | Αιτία | Λύση |
|---|---|---|---|
| 404 | <span class="ci-msg">No API endpoint matches \{METHOD} \{path}. See /api/docs for the available endpoints.</span> | Η διαδρομή δεν υπάρχει (τυπογραφικό λάθος, απουσία του `/v1` ή τελικό σημείο άλλης έκδοσης) | Ελέγξτε τη διαδρομή στο `/api/docs`. |
| 404 | <span class="ci-msg">The resource does not exist or is not accessible.</span>, ή ένα συγκεκριμένο μήνυμα όπως <span class="ci-msg" data-key="DocumentNotFound">Το έγγραφο δεν βρέθηκε ή δεν έχετε πρόσβαση σε αυτό.</span>, <span class="ci-msg">Project '\{id}' was not found.</span>, <span class="ci-msg">No indexed entity matches '\{key}'.</span> | Το αντικείμενο δεν υπάρχει **ή** δεν έχετε δικαίωμα να το διαβάσετε (οι δύο περιπτώσεις είναι σκόπιμα μη διακρίσιμες) | Ελέγξτε το αναγνωριστικό ή το κλειδί· ζητήστε πρόσβαση ανάγνωσης στο έργο. Τα αναγνωριστικά εγγράφων αλλάζουν όταν ένα έργο μεταφέρεται σε άλλη βάση δεδομένων. |
| 405 | <span class="ci-msg">\{METHOD} is not supported by \{path}. Allowed: \{methods}.</span> (τίτλος `Method not allowed`) | Λανθασμένη μέθοδος HTTP | Χρησιμοποιήστε μία από τις επιτρεπόμενες μεθόδους. |
| 405 | <span class="ci-msg">\{METHOD} is not supported: this MCP endpoint uses Streamable HTTP without sessions (no Mcp-Session-Id), so there is no server-initiated stream to open and no session to terminate. Send JSON-RPC messages with POST.</span> (τίτλος `Method not allowed`, κεφαλίδα `Allow: POST`) | `GET /mcp` ή `DELETE /mcp` (βλ. [MCP](../mcp/index.md#protocol-versions)) | Στείλτε μηνύματα JSON-RPC με `POST`. |

## Συγκρούσεις (409) {#conflicts}

Ένα `409` σημαίνει ότι το αίτημα είναι έγκυρο αλλά η τρέχουσα κατάσταση δεν το επιτρέπει. Τα περισσότερα έχουν τον τίτλο `Conflict` και ένα `detail` που σας λέει τι να
κάνετε, για παράδειγμα <span class="ci-msg" data-key="RunNotPausable">Η εκτέλεση δεν τρέχει ούτε βρίσκεται σε αναμονή.</span>, <span class="ci-msg" data-key="Svc_UpdateDownloadRunning">Εκτελείται ήδη μια λήψη.</span>,
<span class="ci-msg">No download is running.</span>, <span class="ci-msg" data-key="AlertsDisabledByConfiguration">Οι ειδοποιήσεις είναι απενεργοποιημένες από τη διαμόρφωση.</span>, ένα μοντέλο που
απαντά, ένα υπάρχον προφίλ σύνδεσης
(<span class="ci-msg">A postgresql connection profile already exists. Edit or replace it; a second profile is not allowed.</span>) ή ένας
διακομιστής που εξακολουθεί να χρησιμοποιείται από έργα. Περιμένετε ή αλλάξτε πρώτα την κατάσταση, όπως αναφέρει το μήνυμα.

### Αμφίσημη οντότητα {#ambiguous-entity}

`title`: `Ambiguous entity`. Ένα όνομα που δίνεται ως `key` ή `focus` (ανίχνευση διαδρομών στον γράφο, επιπτώσεις, λεπτομέρειες οντότητας, εξερευνητής) αντιστοιχεί σε πολλές οντότητες.
Το πρόβλημα περιλαμβάνει το `candidates`, τις οντότητες που αντιστοιχούν μαζί με τα κλειδιά τους:

```json
{ "title": "Ambiguous entity", "status": 409, "detail": "…", "candidates": [ { "key": "table:sales.orders", "…": "…" }, { "key": "class:Shop.Orders", "…": "…" } ] }
```

Επαναλάβετε το αίτημα με το πλήρες `key` της υποψήφιας οντότητας που εννοείτε.

## Κωδικοί προβλημάτων {#problem-codes}

Τα προβλήματα στα οποία ένας πελάτης πρέπει να αντιδρά μέσω κώδικα περιλαμβάνουν ένα `code`. Αυτή είναι η πλήρης λίστα:

| Κωδικός | Κατάσταση | Τίτλος | Πού | Σημασία και πρόσθετα μέλη | Λύση |
|---|---|---|---|---|---|
| `storage-unavailable` | 409 | `Project database unavailable` | `POST /api/v1/manage/projects` | Η επιλεγμένη βάση δεδομένων (PostgreSQL) δεν μπορεί να δημιουργήσει τη βάση δεδομένων του νέου έργου. Δεν δημιουργήθηκε τίποτα. `reasons`: οι λόγοι· `fallbackProvider`: `"sqlite"` όταν μπορεί να χρησιμοποιηθεί το SQLite. | Διορθώστε τη σύνδεση PostgreSQL ([Συνδέσεις βάσεων δεδομένων](../administration/database-connections.mdx)) ή επαναλάβετε με `storage=sqlite&fallbackConfirmed=true&fallbackReason=…` για να δημιουργήσετε το έργο στο SQLite (καταγράφεται στο αρχείο ελέγχου). |
| `project-database-unavailable` | 503 | `Project database unavailable` | Οποιοδήποτε τελικό σημείο χρειάζεται τη βάση δεδομένων ενός έργου | Η βάση δεδομένων του έργου δεν είναι προσβάσιμη αυτήν τη στιγμή. `projectId`: το έργο. | Ελέγξτε τον διακομιστή βάσης δεδομένων και τη βάση δεδομένων του έργου στη [Βάση δεδομένων](../administration/database.mdx)· δοκιμάστε ξανά. Μια ομοσπονδιακή αναζήτηση δεν αποτυγχάνει: αναφέρει το έργο στο `failedProjects`. |
| `create-database-privilege-missing` | 409 | `Database creation privilege missing` | Αποθήκευση προφίλ σύνδεσης PostgreSQL, ορισμός του PostgreSQL ως προεπιλογής για νέα έργα, επιλογή βάσης δεδομένων διαχείρισης PostgreSQL | Ο ρόλος PostgreSQL δεν μπορεί να δημιουργεί βάσεις δεδομένων (CREATEDB), κάτι που απαιτείται για κάθε βάση δεδομένων έργου. `role`: ο ρόλος· `fix`: η εντολή που πρέπει να εκτελεστεί, για παράδειγμα `ALTER ROLE "contextindex" CREATEDB;`· `reasons`: τα προβλήματα που εμποδίζουν την ενέργεια. Η λεπτομέρεια αναφέρει <span class="ci-msg">'\{role}' cannot create databases. Each project can get its own PostgreSQL database, so this role needs CREATEDB. Grant it with: ALTER ROLE "\{role}" CREATEDB;</span> μετά το <span class="ci-msg">The PostgreSQL connection was not saved.</span> ή το <span class="ci-msg">PostgreSQL cannot be the default for new projects.</span> | Ένας διαχειριστής βάσης δεδομένων εκτελεί την εντολή `fix`· κατόπιν επαναλάβετε. Δείτε την ενότητα [Το pgvector δεν είναι διαθέσιμο](../troubleshooting/pgvector-not-available) για την προετοιμασία του διακομιστή. |
| `plugin-install-unavailable` | 409 | `Plugin installation not available` | `POST /api/v1/admin/plugins/packages` | <span class="ci-msg">Installing plugin packages is turned off on this server (ContextIndex:Plugins:PackageInstallAvailable).</span> `releasesUrl`: η σελίδα εκδόσεων, εκτός αν οι σύνδεσμοι υποστήριξης είναι απενεργοποιημένοι. | Ένας διαχειριστής απενεργοποίησε την εγκατάσταση· ενεργοποιήστε την ξανά με `ContextIndex:Plugins:PackageInstallAvailable = true` ([Πρόσθετα](../administration/plugins.mdx#installing-a-plugin)). |
| `usage-statistics-disabled` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">Usage statistics are turned off.</span> | Ενεργοποιήστε πρώτα τα στατιστικά χρήσης ή μην τα στείλετε. |
| `usage-statistics-no-endpoint` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">No usage statistics receiver is configured (ContextIndex:UsageStatistics:Endpoint).</span> | Ρυθμίστε τον παραλήπτη· δείτε την [Αναφορά διαμόρφωσης](../administration/configuration-reference.mdx). |

### Κωδικοί σφαλμάτων στη ροή συνομιλίας {#chat-stream-codes}

Η απάντηση συνομιλίας (`POST /api/v1/chat/conversations/{id}/messages`) μεταδίδεται ως ροή `text/event-stream`. Τα σφάλματα **πριν** ξεκινήσει η ροή
(κενή ερώτηση, άγνωστη συνομιλία, απενεργοποιημένη συνομιλία, μη διαθέσιμο μοντέλο, απάντηση που βρίσκεται ήδη σε εξέλιξη) είναι
τυπικές αποκρίσεις προβλημάτων (`400`, `404`, `409`). Τα σφάλματα **κατά τη διάρκεια** της απάντησης φτάνουν ως συμβάν `error` με ένα `code`:

| Κωδικός | Σημασία |
|---|---|
| `busy` | Πάρα πολλές απαντήσεις βρίσκονται σε εξέλιξη ή σε αναμονή. |
| `timeout` | Η απάντηση χρειάστηκε υπερβολικά πολύ χρόνο. |
| `model-unavailable` | Το μοντέλο της συνομιλίας δεν μπορεί να χρησιμοποιηθεί. |
| `model-not-loaded` | Το μοντέλο δεν είναι φορτωμένο και η αυτόματη φόρτωση είναι απενεργοποιημένη. |
| `model-no-room` | Το μοντέλο δεν χωρά: όριο μνήμης ή αριθμού φορτωμένων μοντέλων. |
| `model-load-failed` | Η φόρτωση του μοντέλου απέτυχε (με τον λόγο). |
| `model-ejected` | Ένας διαχειριστής αποφόρτωσε το μοντέλο. |
| `failed` | Οποιοδήποτε άλλο σφάλμα (το μήνυμα είναι γενικό· οι λεπτομέρειες βρίσκονται στο αρχείο καταγραφής του διακομιστή). |

Για τα `model-not-loaded`, `model-no-room` και `model-load-failed`, το συμβάν παραθέτει επίσης `alternatives`: μοντέλα που μπορούν να απαντήσουν τώρα. Δείτε τη
[Συνομιλία AI](../user-guide/ai-chat.mdx).

## Πολύ μεγάλο (413) {#too-large}

| Λεπτομέρεια | Πού | Λύση |
|---|---|---|
| <span class="ci-msg">The request body must not exceed 16384 bytes.</span> (τίτλος `Request too large`) | Διαχείριση πρόσθετων (`/api/v1/admin/plugins`, σώματα JSON) | Στείλτε μικρότερο σώμα αιτήματος. |
| <span class="ci-msg">The request body must not exceed 64 KB.</span> | Αρχεία αδειών χρήσης πρόσθετων (`PUT /api/v1/admin/plugins/licenses/{pluginId}`) | Βεβαιωθείτε ότι μεταφορτώνετε το αρχείο άδειας χρήσης. |
| <span class="ci-msg">The package must not exceed \{n} MB.</span> | Πακέτα πρόσθετων (`ContextIndex:Plugins:MaxPackageSizeMegabytes`, προεπιλογή 64) | Χρησιμοποιήστε μικρότερο πακέτο ή αυξήστε το όριο. |
| <span class="ci-msg">The request body is too large.</span> (τίτλος `Payload too large`) | Οποιοδήποτε άλλο τελικό σημείο, όταν ξεπερνιέται το γενικό όριο μεγέθους αιτήματος του διακομιστή | Στείλτε λιγότερα δεδομένα ανά αίτημα. |

Όλα τα όρια: [Διαχείριση εκδόσεων και όρια](./versioning.md#request-size-limits).

## Πάρα πολλά αιτήματα (429) {#too-many-requests}

```text
HTTP/1.1 429 Too Many Requests
Retry-After: 60
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc6585#section-4","title":"Too many requests","status":429,"detail":"Too many requests. Wait before retrying.","traceId":"00-…"}
```

Ο καλών εξάντλησε το όριο ρυθμού του. Το `Retry-After` είναι ο αριθμός δευτερολέπτων αναμονής. Περιμένετε αυτό το διάστημα και κατόπιν δοκιμάστε ξανά· μην επαναλαμβάνετε την προσπάθεια σε βρόχο.
Οι καλούντες API, MCP και OAuth λαμβάνουν αυτό το σώμα προβλήματος· μια απορριφθείσα φόρμα σύνδεσης εμφανίζει τη σελίδα σφάλματος. Τα όρια και ο τρόπος αλλαγής τους:
[Όρια ρυθμού](./versioning.md#rate-limits).

## Σφάλματα διακομιστή (500, 503) {#server-errors}

| Κατάσταση | Λεπτομέρεια | Αιτία | Λύση |
|---|---|---|---|
| 500 | <span class="ci-msg">The request could not be completed. The error has been logged.</span> (τίτλος `Unexpected error`) | Απροσδόκητο σφάλμα στον διακομιστή. Οι λεπτομέρειές του βρίσκονται μόνο στο αρχείο καταγραφής του διακομιστή. | Δοκιμάστε ξανά μία φορά. Αν επαναληφθεί, αναζητήστε το `traceId` στο αρχείο καταγραφής του διακομιστή ή στο πακέτο [Διαγνωστικά](../administration/diagnostics.mdx) και αναφέρετε το πρόβλημα. |
| 503 | δείτε το `project-database-unavailable` | Η βάση δεδομένων ενός έργου δεν είναι προσβάσιμη | Δείτε τους [Κωδικούς προβλημάτων](#problem-codes). |

## Σφάλματα εκτός της μορφής προβλημάτων {#other-errors}

- **`400 Bad Request` για άγνωστο όνομα host.** Στην τοπική λειτουργία ο διακομιστής απαντά μόνο σε αιτήματα που απευθύνονται στα `localhost`, `127.0.0.1`
  ή `[::1]` (προστασία από DNS rebinding). Ένα αίτημα προς άλλο όνομα (για παράδειγμα το όνομα του συστήματος) λαμβάνει ένα απλό `400`. Ρυθμίστε το
  `AllowedHosts` με τα ονόματα που χρησιμοποιείτε ή χρησιμοποιήστε την κεντρική λειτουργία: δείτε τις [Λειτουργίες ανάπτυξης](../administration/deployment-modes.mdx).
- **Τα τελικά σημεία OAuth** (`/connect/token`, `/connect/authorize`) απαντούν με αποκρίσεις σφαλμάτων OAuth (`error`, `error_description`), όπως
  απαιτούν οι προδιαγραφές OAuth.

## Σχετικές σελίδες {#related-pages}

- [HTTP API](./index.md), [Πιστοποίηση](./authentication.md), [Διαχείριση εκδόσεων και όρια](./versioning.md).
- [Διαγνωστικά](../administration/diagnostics.mdx): το πακέτο διαγνωστικών για αναφορές προβλημάτων.
