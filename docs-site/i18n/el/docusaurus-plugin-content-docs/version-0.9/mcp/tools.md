---
title: Αναφορά εργαλείων
description: Κάθε εργαλείο MCP του ContextIndex με τα ορίσματά του (τύπος, προεπιλογή, όρια), τα πεδία αποτελεσμάτων και τα μηνύματα σφάλματός του, καθώς και τα κλειδιά οντοτήτων, τη βεβαιότητα και τα κοινά φίλτρα τεκμηρίων των εργαλείων γράφων.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Το ContextIndex καταχωρίζει τα **ενσωματωμένα εργαλεία** που παρατίθενται παρακάτω· όλα είναι μόνο για ανάγνωση. Είναι τα ίδια στον τοπικό διακομιστή stdio και
στο απομακρυσμένο τελικό σημείο `/mcp`, και η σελίδα [Ενοποιήσεις &amp; MCP](./connect-a-client.md#the-integrations-mcp-page) τα παραθέτει στην ενότητα
<span class="ci-ui" data-key="McpTools">Εργαλεία MCP</span>. Τα εργαλεία προσθέτων παρατίθενται δίπλα τους μόνο όσο ένας διαχειριστής έχει ενεργοποιήσει έναν
πάροχο με άδεια· δείτε τα [Εργαλεία προσθέτων](#plugin-tools).
Αυτή η σελίδα περιγράφει κάθε όρισμα και κάθε πεδίο αποτελέσματος όπως τα υλοποιεί ο διακομιστής. Οι περιγραφές των εργαλείων σε εισαγωγικά είναι αυτές
που λαμβάνουν οι πράκτορες μέσω του `tools/list`.

Όταν ένας αναλυτής ορίζει συνδεδεμένο έργο, το `get_entity_relationships` περιλαμβάνει το `otherProjectId` στην επιλυμένη σχέση και οι ακμές του γραφήματος περιλαμβάνουν το `targetProjectId`. Αυτά τα πεδία προσδιορίζουν το έργο όταν το ίδιο κλειδί υπάρχει σε πολλά έργα. Η εξερεύνηση γραφήματος και το `get_cross_project_map` εμφανίζουν τον επιλυμένο προορισμό όταν έχεις πρόσβαση ανάγνωσης και στα δύο έργα.

## Με μια ματιά {#at-a-glance}

| Εργαλείο | Απαντήσεις | Τυπική ερώτηση |
|---|---|---|
| [`search_documentation`](#search_documentation) | Ενότητες της τεκμηρίωσης του ContextIndex, με συνδέσμους προς τις σελίδες | «Πώς προσθέτω ένα έργο στον πίνακα ελέγχου;» |
| [`search_knowledge`](#search_knowledge) | Αποσπάσματα τεκμηρίωσης και κώδικα, με παραπομπές | «Πού αλλάζει η κατάσταση της παραγγελίας;» |
| [`get_document`](#get_document) | Το κείμενο ενός εγγράφου, ανά εύρος γραμμών | «Εμφανίστε τις γραμμές 40–80 του schema.sql.» |
| [`get_json_value`](#get_json_value) | Μία τιμή ενός εγγράφου JSON με JSON Pointer, χωρίς ανάγνωση του αρχείου | «Ποιο είναι το αποτέλεσμα της περίπτωσης 12 στο evidence.json;» |
| [`get_document_hierarchy`](#get_document_hierarchy) | Το αριθμημένο δέντρο τεκμηρίωσης (1, 1.1, 1.1.2 …) | «Τι περιλαμβάνεται στο κεφάλαιο 1.2;» |
| [`get_table_details`](#get_table_details) | Στήλες, κλειδιά, ευρετήρια, εναύσματα, χρήσεις ενός πίνακα ή μιας προβολής | «Ποια είναι η δομή του πίνακα Orders και ποιος γράφει σε αυτόν;» |
| [`find_entities`](#find_entities) | Οντότητες κατά όνομα: πίνακες, κλάσεις, μέθοδοι, τελικά σημεία, λειτουργίες … | «Υπάρχει κλάση με το όνομα PaymentService;» |
| [`get_entity_relationships`](#get_entity_relationships) | Οι ορισμοί και οι άμεσες σχέσεις μιας οντότητας | «Τι καλεί το OrderService και τι το καλεί;» |
| [`trace_dependencies`](#trace_dependencies) | Γράφος εξαρτήσεων πολλών επιπέδων | «Από τι εξαρτάται η ολοκλήρωση αγοράς, σε βάθος τριών επιπέδων;» |
| [`analyze_impact`](#analyze_impact) | Τι μπορεί να επηρεαστεί από μια αλλαγή, ομαδοποιημένο κατά είδος | «Τι παύει να λειτουργεί αν αλλάξω τον πίνακα Orders;» |
| [`get_impact_diagram`](#get_impact_diagram) | Διάγραμμα ροής Mermaid των σχέσεων | «Σχεδιάστε τι χρησιμοποιεί το Orders.» |
| [`get_project_structure`](#get_project_structure) | Υποέργα, λύσεις, εξαρτήσεις, σημεία εισόδου, δοκιμές, δέντρο φακέλων | «Ποια έργα περιλαμβάνονται στη λύση;» |
| [`get_project_information`](#get_project_information) | Έργα, φάκελοι πηγών, κατάσταση Git, σύνδεσμοι, στατιστικά | «Ποια έργα έχουν ευρετηριαστεί;» |
| [`get_indexing_status`](#get_indexing_status) | Αν το ευρετήριο είναι ενημερωμένο, η ενεργή εκτέλεση ανά στάδιο και εργάτη με εκτιμώμενο χρόνο, εκτελέσεις σε παύση και πρόσφατες εκτελέσεις, κατάσταση του ευρετηρίου διανυσμάτων, προβλήματα | «Είναι ενημερωμένο το ευρετήριο;» |
| [`get_architecture_map`](#get_architecture_map) | Μονάδες, υπηρεσίες, ελεγκτές, πρόσβαση σε δεδομένα και η μεταξύ τους επικοινωνία | «Εμφανίστε την αρχιτεκτονική του backend.» |
| [`get_file_dependencies`](#get_file_dependencies) | Από τι εξαρτάται ένα αρχείο και τι εξαρτάται από αυτό | «Ποιος χρησιμοποιεί το Orders.cs;» |
| [`get_cross_project_map`](#get_cross_project_map) | Σχέσεις μεταξύ έργων | «Πώς συνδέονται η εφαρμογή για κινητά και το API;» |
| [`get_token_usage_summary`](#get_token_usage_summary) | Τα tokens που επέστρεψε το ευρετήριο και τα tokens που θα διάβαζε ένας πελάτης χωρίς αυτό, ανά ημέρα και κανάλι | «Πόσα tokens εξοικονόμησε το ευρετήριο αυτόν τον μήνα;» |
| [`get_build_state`](#get_build_state) | Αν αυτός ο host είναι επίσημη έκδοση, έκδοση ανάπτυξης ή τροποποιημένη έκδοση | «Είναι αυτή επίσημη έκδοση;» |
| [`list_ui_contributions`](#list_ui_contributions) | Οι σελίδες, οι ενότητες, οι κάρτες και οι ρυθμίσεις που προσθέτουν τα πρόσθετα στη διεπαφή | «Ποιες σελίδες προσθέτει το πρόσθετο insights;» |
| [`list_plugin_data`](#list_plugin_data) | Τι αποθήκευσαν τα πρόσθετα στον χώρο αποθήκευσης δεδομένων τους, ανά πρόσθετο ή ανά καταχώριση | «Πόσα δεδομένα έχει αποθηκεύσει κάθε πρόσθετο;» |
| [`export_plugin_data`](#export_plugin_data) | Οι αποθηκευμένες καταχωρίσεις ενός πρόσθετου με τις τιμές τους | «Εξαγάγετε ό,τι αποθήκευσε το πρόσθετο review για αυτό το έργο.» |

## Προτροπή και πόροι {#prompt-and-resources}

Εκτός από τα εργαλεία, ο διακομιστής παρέχει μία **προτροπή** και **πόρους** για τα αποσπάσματα στα οποία παραπέμπει. Και τα δύο είναι πάντα ενεργά, στον
διακομιστή stdio και στο `/mcp`· δεν υπάρχει ρύθμιση για αυτά. Δείτε τις [Παραπομπές με συνδέσμους στους βοηθούς προγραμματισμού](./clickable-citations.md) για το
πώς τα εμφανίζουν οι πελάτες.

- **Προτροπή `cite_sources`** («Απάντηση με αριθμημένες πηγές με συνδέσμους.», χωρίς ορίσματα). Το `prompts/list` την παραθέτει και το `prompts/get`
  επιστρέφει ένα μήνυμα που ζητά από τον πράκτορα να παραθέτει αριθμημένες πηγές με τη σειρά των τεκμηρίων, με τους παρεχόμενους συνδέσμους Markdown `file:line` που ανοίγουν με κλικ,
  προτιμώντας το τοπικό αρχείο όταν είναι διαθέσιμο και, στη συνέχεια, τον ευρετηριασμένο πίνακα ελέγχου. Η ίδια πρόταση αποτελεί μέρος των
  [οδηγιών του διακομιστή](./index.md#what-the-server-tells-the-agent).
- **Πρότυπο πόρων** `contextindex://project/{projectId}/file/{+path}` (όνομα `Indexed file`, `text/plain`), που παρατίθεται από το
  `resources/templates/list`. Το `resources/read` δέχεται ένα τέτοιο URI με προαιρετικό τμήμα γραμμών (`#L12` ή `#L12-L40`) και επιστρέφει το
  ευρετηριασμένο κείμενο αυτών των γραμμών (το πολύ περίπου 4 MB· διαφορετικά <span class="ci-msg">This indexed passage is too large. Request a smaller line
  range.</span>). Τα άγνωστα, μη αναγνώσιμα ή αλλαγμένα αποσπάσματα απαντούν με το σφάλμα πρωτοκόλλου <span class="ci-msg">Indexed file not found.</span> Τα
  δικαιώματα έργων του καλούντος ισχύουν όπως και για τα εργαλεία. Δεν υπάρχει σταθερή λίστα πόρων: τα URI προέρχονται από τις παραπομπές.
- **Παραπομπές στα αποτελέσματα εργαλείων.** Δείτε [Πώς επιστρέφονται τα αποτελέσματα](#result-format).

## Πώς επιστρέφονται τα αποτελέσματα {#result-format}

- Κάθε κλήση επιστρέφει **ένα μπλοκ περιεχομένου κειμένου** με ένα έγγραφο JSON (ονόματα σε camelCase, τιμές απαρίθμησης με πεζά γράμματα). Τα πεδία των οποίων η τιμή
  είναι `null` παραλείπονται. Το `get_impact_diagram` αποτελεί εξαίρεση: το κείμενό του είναι η ίδια η πηγή Mermaid.
- Τα εργαλεία που επιστρέφουν τεκμήρια (`search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`,
  `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`,
  `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) προσθέτουν στο έγγραφο JSON έναν αριθμημένο πίνακα `citations` και
  επιστρέφουν το ίδιο έγγραφο ως `structuredContent` (για το `get_impact_diagram`: `mermaid` και `citations`). Κάθε παραπομπή έχει `id`,
  `projectId`, `source`, `path`, `startLine`, `endLine`, `citation`, το `resourceUri` του αποσπάσματος και, όταν είναι διαθέσιμα, `dashboardUrl`,
  `localUri` (ένα αντίστοιχο αντίγραφο εργασίας ανάμεσα στους φακέλους εργασίας του πελάτη), `freshness`, `excerpt` και έναν έτοιμο σύνδεσμο Markdown
  (`markdown`). Οι πρώτες 20 παραπομπές ακολουθούν επίσης το κείμενο ως μπλοκ `resource_link`. Ποιοι σύνδεσμοι εμφανίζονται εξαρτάται από την επιλογή του χρήστη
  στο προφίλ (τοπικό αρχείο, πίνακας ελέγχου ή και τα δύο)· δείτε τις [Παραπομπές με συνδέσμους](./clickable-citations.md). Τα υπόλοιπα εργαλεία επιστρέφουν μόνο
  το κείμενο JSON. Δεν υπάρχει `outputSchema`.
- Κάθε τοποθεσία περιλαμβάνει το έργο, τον φάκελο πηγών (`source`), τη διαδρομή ως προς αυτόν τον φάκελο και γραμμές με αρίθμηση από το 1. Τα αποτελέσματα αναζήτησης
  περιλαμβάνουν επίσης μια έτοιμη παραπομπή `citation` (`project/source/path:start-end`).
- Τα αποτελέσματα περιλαμβάνουν μόνο έργα που επιτρέπεται να διαβάσει ο καλών (όλα τα ενεργοποιημένα έργα για τον τοπικό διακομιστή stdio).

## Κοινές έννοιες {#common-concepts}

### Κλειδιά και ονόματα οντοτήτων {#entity-keys}

Τα εργαλεία γράφων δέχονται ένα `entity` (ή `table`): είτε ένα **Κλειδί** όπως επιστρέφεται από άλλα εργαλεία είτε ένα **Όνομα**.

| Είσοδος | Παράδειγμα | Επίλυση |
|---|---|---|
| Κλειδί | `table:sales.orders`, `type:shop.backend.order`, `endpoint:get /api/orders/{id}`, `feature:order management`, `module:billing` | Ακριβές κλειδί. Τα κλειδιά SQL κανονικοποιούνται (`table:dbo.Orders` → `table:dbo.orders`). Τα κλειδιά μπορεί να περιέχουν κενά. |
| Όνομα | `Orders`, `OrderService` | Αντιστοίχιση ονόματος χωρίς διάκριση πεζών-κεφαλαίων. Αν δεν βρεθεί αντιστοιχία, το όνομα δοκιμάζεται ως κλειδί πίνακα, προβολής, τύπου και λειτουργίας. |
| Πλήρως προσδιορισμένο όνομα | `dbo.Orders`, `sales.Orders` | Αντιστοίχιση με το τελευταίο τμήμα και, στη συνέχεια, σύγκριση με το τελικό μέρος του πλήρως προσδιορισμένου ονόματος. |

Τα έγγραφα και οι ενότητες δεν επιλύονται κατά όνομα. Όταν ένα όνομα αντιστοιχεί σε πολλές οντότητες και καμία δεν αποτελεί σαφώς τον ισχυρότερο ορισμό, η
κλήση αποτυγχάνει και επιστρέφει τις υποψήφιες οντότητες, για παράδειγμα:
<span class="ci-msg">'Orders' matches 2 entities. Use one of the keys. Candidates: table:archive.orders (table, schema.sql:3), table:sales.orders (table, schema.sql:9)</span>
(έως 25 υποψήφιες οντότητες). Καλέστε ξανά με ένα από τα κλειδιά ή περιορίστε το `projectIds`. Ένα κλειδί ή όνομα οντότητας πρέπει να έχει από 1 έως 512 χαρακτήρες.

### Βεβαιότητα {#certainty}

| Τιμή | Σημασία |
|---|---|
| `verified` | Αποδεδειγμένο από αναλυτή ή μεταγλωττιστή (περιορισμός DDL, επιλυμένο σύμβολο Roslyn, δηλωτικό build) |
| `documented` | Δηλώνεται ρητά στην τεκμηρίωση (δομημένοι πίνακες, διαγράμματα, μεταδεδομένα κεφαλίδας, τεκμηριωμένο DDL, σύνδεσμοι) |
| `inferred` | Ευρετικό συμπέρασμα (αντιστοίχιση ονόματος, αναφορά σε κείμενο, σύμβαση ονοματοδοσίας): μόνο πιθανή σχέση |
| `unknown` | Απροσδιόριστος στόχος ή φύση: ανεπίλυτες ή αμφίσημες αναφορές |

Από προεπιλογή, τα εργαλεία γράφων χρησιμοποιούν **Επαληθευμένες και τεκμηριωμένες** πληροφορίες. Το `includeInferred=true` προσθέτει όσες προκύπτουν από συμπεράσματα·
το `minimumCertainty` (`verified`, `documented` ή `inferred`) ορίζει ρητά τη χαμηλότερη αποδεκτή βεβαιότητα και **υπερισχύει** του `includeInferred`.
Το `minimumCertainty=verified` διατηρεί μόνο πληροφορίες αποδεδειγμένες από κώδικα ή DDL· οι πληροφορίες που εξαιρούνται καταμετρώνται στις σημειώσεις πληρότητας. Κάθε
αποτέλεσμα γράφου δηλώνει τι χρησιμοποίησε στο `includedCertainty` (για παράδειγμα `verified,documented`).

Οι σχέσεις περιλαμβάνουν επίσης ένα `resolution`: `exact`, `name` (επίλυση μόνο κατά όνομα), `ambiguous`, `unresolved`, `external` ή `pending`.

### Φίλτρα τεκμηρίων {#common-filters}

Τα περισσότερα εργαλεία δέχονται τα ίδια τρία φίλτρα. Εφαρμόζονται στα **έγγραφα τεκμηρίων** μιας πληροφορίας: οι οντότητες και οι σχέσεις αποθηκεύονται
μία φορά για κάθε έγγραφο στο οποίο βρέθηκαν, και μια πληροφορία λαμβάνεται υπόψη όταν τουλάχιστον ένα από τα έγγραφα τεκμηρίων της πληροί τα κριτήρια. Επομένως, μια σχέση που βρέθηκε σε ένα
αρχείο με commit και σε ένα αντίγραφο χωρίς commit πληροί το `committedOnly` μέσω του αρχείου με commit, και επιστρέφονται μόνο τα τεκμήρια
αυτού του αρχείου.

| Όρισμα | Τύπος | Προεπιλογή | Επίδραση |
|---|---|---|---|
| `branch` | string | – | Μόνο πληροφορίες με τεκμήρια από έγγραφα που ευρετηριάστηκαν από αυτόν τον κλάδο Git. |
| `approvedOnly` | boolean | `false` | Μόνο πληροφορίες με τεκμήρια από εγκεκριμένους (κεντρικούς) φακέλους πηγών· εξαιρούνται τα τοπικά αντίγραφα εργασίας. |
| `committedOnly` | boolean | `false` | Μόνο πληροφορίες με τεκμήρια από περιεχόμενο με commit· εξαιρούνται οι τοπικές αλλαγές χωρίς commit. |

Κάθε τοποθεσία τεκμηρίων (`evidence`, `location`, `primaryLocation`) περιλαμβάνει τα `scope` (`local` ή `approved`), `branch`, `commit` και
`uncommitted`. Τα αποτελέσματα των οποίων τα τεκμήρια είναι **αποκλειστικά** χωρίς commit επισημαίνονται με `uncommittedOnly: true`, τα αποτελέσματα με αποκλειστικά τοπικά τεκμήρια
με `localOnly: true`, και τα στοιχεία επιπτώσεων που προσεγγίζονται μόνο μέσω τέτοιων σχέσεων με `pathUncommitted: true`. Χωρίς φίλτρα, περιλαμβάνονται και
επισημαίνονται οι τοπικές πληροφορίες και οι πληροφορίες χωρίς commit, ώστε ο προγραμματιστής να βλέπει την επίδραση του αντιγράφου εργασίας του· οι πράκτορες που πρέπει να βασίζονται σε ελεγμένη
γνώση περνούν `approvedOnly=true` ή/και `committedOnly=true`.

### Κοινά αντικείμενα αποτελεσμάτων {#shared-objects}

**Τοποθεσία** (`primaryLocation`, `location`, `evidence`): `documentId`, `projectId`, `source`, `path`, `startLine`, `endLine`,
`certainty`, `scope`, `branch`, `commit`, `uncommitted`.

**Σύνοψη οντότητας** (στα `find_entities`, `get_entity_relationships`, `get_table_details`): `key`, `kind`, `name`, `qualifiedName`,
`projects`, `primaryLocation`, `definitions` (αριθμός ορισμών), `certainty` (η ισχυρότερη), `uncommittedOnly`, `localOnly`.

**Ορισμός**: `location`, `signature`, `description`, `properties` (για παράδειγμα `{"schema": "sales"}`), `origin`.

**Σχέση** (στα `get_entity_relationships`, `get_table_details`): `kind` (για παράδειγμα `foreign_key`, `calls`, `reads`, `writes`,
`maps_to`, `on_table`), `direction` (`outgoing` ή `incoming`), `otherKey`, `otherName`, `otherKind`, `certainty`, `resolution`,
`evidence`, `description`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Κόμβος γράφου** (στα `trace_dependencies`, `analyze_impact`): `key`, `kind`, `name`, `projects`, `distance` (βήματα από την αρχή),
`resolved`, `location`, `uncommittedOnly`, `localOnly`.

**Ακμή γράφου**: `from`, `to`, `kind`, `certainty`, `resolution`, `evidence`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Πληρότητα** (εργαλεία γράφων): `truncated`, `unresolvedReferences`, `ambiguousReferences`, `excludedInferredEdges`, `cyclesDetected`,
`notes` (επεξηγήσεις σε απλή γλώσσα, όπως <span class="ci-msg">The node limit was reached; the result is truncated.</span>) και
`isComplete` (true όταν τίποτα δεν έχει περικοπεί, παραμείνει ανεπίλυτο ή αμφίσημο).

**Γράφος εξερευνητή** (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`):

| Πεδίο | Περιεχόμενο |
|---|---|
| `view` | `architecture`, `files` ή `cross-project` |
| `nodes[]` | `id` (σταθερό εντός της προβολής, για παράδειγμα `m:shop/backend`· περάστε το στο `expand`), `kind`, `category`, `label`, `key`, `projectId`, `parent`, `isGroup`, `collapsed`, `memberCount`, `counts` (μέλη κατά είδος), `summary`, `role`, `roleCertainty`, `certainty`, `location`, `resolved`, `focus`, `distance`, `expandable`, `storage`, `status`, `uncommittedOnly`, `localOnly`, `properties` |
| `edges[]` | `id`, `source`, `target`, `kind`, `certainty`, `verified`, `inferredOnly`, `resolution`, `count` (σχέσεις που συγκεντρώνονται στην ακμή), `aggregated`, `crossProject`, `crossBoundary` (μεταξύ μονάδων ή έργων), `inCycle`, `declared`, `uncommittedOnly`, `localOnly`, `evidence[]` (`location`, `fromKey`, `toKey`, `fromName`, `toName`, `kind`, `certainty`, `resolution`, `origin`, `description`) |
| `focusId` | Ο κόμβος του αρχείου ή του έργου στο οποίο έχει γίνει εστίαση |
| `cycles` | Λίστες αναγνωριστικών κόμβων που σχηματίζουν κύκλο |
| `completeness` | `truncated`, `nodeLimit`, `edgeLimit`, `omittedNodes`, `omittedEdges`, `filteredNodes`, `depthLimitReached`, `scanLimitReached`, `unresolvedReferences`, `excludedInferred`, `cyclesDetected`, `notes`, `isComplete` |
| `includedCertainty` | Τα επίπεδα βεβαιότητας που χρησιμοποιήθηκαν |
| `projects`, `failedProjects`, `partial` | Τα έργα που περιλαμβάνονται (`id`, `name`, `storage`, `status`: `searched` ή `failed`), εκείνα των οποίων η βάση δεδομένων παρουσίασε αστοχία και αν το αποτέλεσμα είναι μερικό |
| `nodeKinds`, `relationKinds`, `branches` | Τα είδη και οι κλάδοι που υπάρχουν (για φιλτράρισμα) |
| `elapsedMs`, `generation` | Η διάρκεια και η γενιά του ευρετηρίου από την οποία δημιουργήθηκε το αποτέλεσμα |

### Όρια {#limits}

| Όριο | Προεπιλογή | Μέγιστο | Ρύθμιση |
|---|---|---|---|
| Αποτελέσματα αναζήτησης ανά σελίδα | 10 | 50 | `SearchDefaultPageSize`, `SearchMaxPageSize` |
| Αποτελέσματα αναζήτησης διαθέσιμα μέσω σελιδοποίησης | – | τα πρώτα 1000 | – |
| `find_entities` ανά σελίδα | 25 | 100 | – |
| Βάθος γράφου (`trace_dependencies`, `analyze_impact`, `get_impact_diagram`) | 3 | 8 | `GraphDefaultDepth`, `GraphMaxDepth` |
| Κόμβοι γράφου (`trace_dependencies`, `analyze_impact`) | 100 | 1000 | `GraphDefaultNodeLimit`, `GraphMaxNodeLimit` |
| Κόμβοι εξερευνητή (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) | 150 | 1000 (`GraphMaxNodeLimit`) | ακμές: τέσσερις ανά κόμβο |
| `get_entity_relationships` ανά κατεύθυνση | 50 | 500 | – |
| Γραμμές `get_document` ανά κλήση | 400 | 2000 | – |
| Κόμβοι / βάθος `get_document_hierarchy` | 300 / 6 | 5000 / 20 | – |
| Υποέργα και φάκελοι `get_project_structure` | 200 | 1000 | – |

Οι τιμές που υπερβαίνουν το μέγιστο μειώνονται σε αυτό (χωρίς σφάλμα)· οι τιμές κάτω από 1 αυξάνονται σε 1. Οι ρυθμίσεις είναι ρυθμίσεις συστήματος που διαχειρίζονται οι
διαχειριστές (βλ. [Ρυθμίσεις](../administration/settings.mdx)).

## search_documentation {#search_documentation}

> Search ContextIndex's own documentation (the version of this server): how ContextIndex and its dashboard work, their
> pages, settings and features, installation, MCP, API and CLI. Use it first for every question about ContextIndex
> itself and give the page url with the answer; when no result covers the question, say that the documentation does not
> cover it instead of guessing. It never searches the user's projects (use search_knowledge for those).

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `query` | συμβολοσειρά | **Υποχρεωτικό** | Οι λέξεις προς αναζήτηση. Το όνομα του προϊόντος και οι ερωτηματικές λέξεις αγνοούνται. |
| `language` | συμβολοσειρά | `en` | `en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el` ή `ar`. Ένας άγνωστος κωδικός σημαίνει αγγλικά· σε γλώσσα χωρίς αποτελέσματα απαντούν οι αγγλικές σελίδες. |
| `limit` | ακέραιος | `5` | Περιορίζεται σε 1–10. |

**Αποτέλεσμα.** `query`, `results[]` (`title`, `url`, `text`) και, όταν δεν ταιριάζει τίποτα, `note`. Οι σελίδες είναι η τεκμηρίωση της έκδοσης του διακομιστή και περιλαμβάνονται σε αυτόν: δεν διαβάζεται κανένα έργο και δεν απαιτείται ούτε μοντέλο ούτε δίκτυο. Το `url` δείχνει στον ιστότοπο τεκμηρίωσης (`ContextIndex:Documentation:BaseUrl`) και είναι κενό όταν οι σύνδεσμοι τεκμηρίωσης είναι απενεργοποιημένοι.

## search_knowledge {#search_knowledge}

> Αναζητήστε ευρετηριασμένη τεκμηρίωση και πηγαίο κώδικα (υβριδική αναζήτηση με λέξεις-κλειδιά + σημασιολογική αναζήτηση από προεπιλογή) σε ένα, περισσότερα ή όλα τα προσβάσιμα έργα, ακόμη και
> όταν χρησιμοποιούν διαφορετικές βάσεις δεδομένων. Κάθε αποτέλεσμα αναφέρει το έργο προέλευσής του (projectId, projectName), την πηγή, τη διαδρομή, τους ακριβείς αριθμούς
> γραμμών και μια παραπομπή· το failedProjects παραθέτει τα έργα στις βάσεις δεδομένων των οποίων δεν ήταν δυνατή η αναζήτηση (μερικό αποτέλεσμα)· το reranking (υπάρχει όταν
> έχει διαμορφωθεί αναταξινομητής αναζήτησης) δείχνει αν αναδιέταξε τα πρώτα αποτελέσματα (status applied, fallback ή skipped· τα αναταξινομημένα αποτελέσματα
> φέρουν reranked και rerankScore). Χρησιμοποιήστε το get_document για το πλήρες κείμενο. Τα ερωτήματα μπορούν να είναι σε οποιαδήποτε γλώσσα υποστηρίζει το μοντέλο ενσωματώσεων (π.χ. Αγγλικά, Γερμανικά, Γαλλικά, Ιταλικά).

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `query` | συμβολοσειρά | **Υποχρεωτικό** | 1 έως 1000 χαρακτήρες (με αφαίρεση των κενών στην αρχή και στο τέλος). |
| `projectIds` | συμβολοσειρά[] | όλα τα έργα με δικαίωμα ανάγνωσης | Άγνωστα ή απενεργοποιημένα αναγνωριστικά, ή αναγνωριστικά έργων χωρίς δικαίωμα ανάγνωσης, προκαλούν αποτυχία της κλήσης. |
| `mode` | συμβολοσειρά | `hybrid` | `hybrid`, `keyword` ή `semantic`. |
| `page` | ακέραιος | `1` | Με αρίθμηση από το 1. |
| `pageSize` | ακέραιος | `10` | Περιορίζεται στο εύρος 1–50 (το διαμορφωμένο μέγιστο). |
| `documentKinds` | συμβολοσειρά[] | – | Είδη εγγράφων όπως `markdown`, `text`, `html`, `csharp`, `sql`, `typescript`, `yaml` ή μια ομάδα: `documentation` (επίσης `docs`: Markdown, κείμενο, HTML, SVG, Mermaid), `code` (κάθε γλώσσα προγραμματισμού εκτός από την SQL), `schema` (`sql`), `configuration` (επίσης `config`). Χωρίς διάκριση πεζών-κεφαλαίων. Το είδος προκύπτει από το αρχείο, όχι από τον φάκελο: ένα αρχείο Markdown σε φάκελο που ευρετηριάζεται ως κώδικας είναι `markdown` και ανήκει στο `documentation`. |
| `branch` | συμβολοσειρά | – | Μόνο έγγραφα που έχουν ευρετηριαστεί από αυτόν τον κλάδο Git. |
| `pathPrefix` | συμβολοσειρά | – | Μόνο διαδρομές που αρχίζουν με αυτό το πρόθεμα (`docs/` ή `source/docs/`· γίνονται δεκτές οι ανάστροφες κάθετοι). |
| `includeLinkedProjects` | λογική τιμή | `false` | Αναζήτηση και στα έργα που συνδέονται από τα επιλεγμένα. |
| `approvedOnly` | λογική τιμή | `false` | Μόνο εγκεκριμένες (κεντρικές) πηγές. |
| `committedOnly` | λογική τιμή | `false` | Εξαίρεση εγγράφων με τοπικές αλλαγές που δεν έχουν καταχωριστεί σε commit. |
| `collapseDuplicates` | λογική τιμή | `false` | Συγχώνευση πανομοιότυπων αποσπασμάτων που βρίσκονται σε περισσότερα έργα σε ένα αποτέλεσμα· οι υπόλοιπες θέσεις παρατίθενται στο `alsoFoundIn`. |

**Αποτέλεσμα.** `query`, `modeRequested`, `modeUsed`, `page`, `pageSize`, `totalResults`, `hasMore`, `projectsSearched`, `results[]`,
`relatedEntities[]`, `warnings[]`, `elapsedMs`, `projects[]` (`id`, `name`, `storage`, `status`: `searched` ή `failed`, `error`),
`failedProjects[]` (`projectId`, `reason`), `partial` και, μόνο όσο είναι επιλεγμένος αναταξινομητής αναζήτησης για τα έργα, `reranking`
(`status`: `applied`, `fallback` ή `skipped`· `reranker`, `name`, `candidates`, `durationMs`, `reason`· δείτε
[Αναταξινόμηση](../user-guide/search#reranking)).

Κάθε αποτέλεσμα: `documentId`, `chunkId`, `projectId`, `projectName`, `storage` (`sqlite`, `postgresql`, `shared-sqlite` ή
`shared-postgresql`), `source`, `path`, `title`, `kind`, `headingPath`, `startLine`, `endLine`, `excerpt` (έως 8 γραμμές),
`excerptStartLine`, `excerptEndLine`, `score`, `matchedBy` (`keyword`, `semantic` ή `hybrid` και για τα δύο), `branch`, `commit`,
`uncommitted`, `scope`, `otherMatchesInDocument`, `citation`, `alsoFoundIn[]` (`projectId`, `source`, `path`, `startLine`,
`documentId`) και, αφού ένας αναταξινομητής το αναδιέταξε, `reranked` (`true`) και `rerankScore` (η βαθμολογία του αναταξινομητή· το `score` παραμένει
η συγχωνευμένη συνάφεια). `relatedEntities[]`: `key`, `kind`, `name`, `projectId`, `documentId`, `location` (`path:line`), `relations`.

```json
{
  "query": "order status", "modeRequested": "keyword", "modeUsed": "keyword",
  "page": 1, "pageSize": 2, "totalResults": 4, "hasMore": true, "projectsSearched": ["shop"],
  "results": [{
    "documentId": 1099511627778, "chunkId": 1099511627789, "projectId": "shop", "projectName": "Shop system",
    "storage": "sqlite", "source": "database", "path": "schema.sql", "kind": "sql",
    "headingPath": "CREATE PROCEDURE sales.usp_CloseOrder", "startLine": 45, "endLine": 50,
    "excerpt": "BEGIN\n    UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;\n…",
    "excerptStartLine": 47, "excerptEndLine": 50, "matchedBy": "keyword", "scope": "local",
    "citation": "shop/database/schema.sql:45-50", "alsoFoundIn": []
  }]
}
```

Το `modeUsed` διαφέρει από το `modeRequested` όταν η υβριδική αναζήτηση δεν διαθέτει διανύσματα για τα επιλεγμένα έργα: η αναζήτηση εκτελείται μόνο με λέξεις-κλειδιά και
το `warnings` αναφέρει <span class="ci-msg">Semantic search is unavailable for the selected projects; results are keyword-only.</span> Άλλες
προειδοποιήσεις αναφέρουν έργα χωρίς μοντέλο ενσωματώσεων, ένα μη διαθέσιμο μοντέλο ή έργα των οποίων η βάση δεδομένων παρουσίασε αποτυχία (τα αποτελέσματά τους λείπουν
και το `partial` είναι true). Χωρίς έργα με δικαίωμα ανάγνωσης, το αποτέλεσμα είναι κενό με την προειδοποίηση <span class="ci-msg">No readable projects match
the request.</span>

## get_document {#get_document}

> Διαβάστε ένα ευρετηριασμένο έγγραφο (με documentId ή projectId + path) με σελιδοποίηση βάσει εύρους γραμμών. Το περιεχόμενο επιστρέφεται ακριβώς όπως ευρετηριάστηκε, με
> τη γραμμή έναρξής του να αριθμείται από το 1. Για ένα συνημμένο (αρχείο PDF, Word, PowerPoint, Excel ή εικόνα) το content είναι το εξαγόμενο
> κείμενό του (τα τμήματα ξεκινούν με γραμμές όπως 'Page 3', 'Slide 4 › Title', 'Sheet Revenue')· το attachment περιγράφει το αρχείο (μορφή,
> μέγεθος, σελίδες ή διαφάνειες, διαστάσεις εικόνας) και το downloadLink είναι ένας σύνδεσμος σύντομης διάρκειας προς το αρχικό αρχείο (δεν
> επιστρέφονται ακατέργαστα bytes· ο σύνδεσμος καταγράφεται στο αρχείο ελέγχου και λήγει μετά από λίγα λεπτά).

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `documentId` | ακέραιος | – | Από ένα αποτέλεσμα αναζήτησης. Είτε αυτό είτε το `projectId` μαζί με το `path`. |
| `projectId` | συμβολοσειρά | – | Μαζί με το `path`. |
| `path` | συμβολοσειρά | – | Σχετική με τον φάκελο πηγών, προαιρετικά με πρόθεμα το όνομα της πηγής (`docs/orders.md`). |
| `startLine` | ακέραιος | `1` | Πρώτη γραμμή (με αρίθμηση από το 1). |
| `endLine` | ακέραιος | – | Τελευταία γραμμή. |
| `maxLines` | ακέραιος | `400` | Περιορίζεται στο εύρος 1–2000. |
| `includeOutline` | λογική τιμή | `false` | Προσθήκη της διάρθρωσης των επικεφαλίδων. |

**Αποτέλεσμα.** `document` (`documentId`, `projectId`, `source`, `path`, `title`, `kind`, `numbering`, `language`, `lineCount`, `sizeBytes`,
`branch`, `commit`, `uncommitted`, `scope`, `indexedAt`, `modifiedAt`, `analysisStatus`), `startLine`, `endLine`, `totalLines`,
`truncated`, `nextStartLine` (όταν υπάρχει περικοπή: η γραμμή που θα ζητήσετε στη συνέχεια), `content` και, κατόπιν αιτήματος, `outline[]` (`numbering`, `title`,
`level`, `startLine`, `endLine`). Για τα συνημμένα επίσης `attachment` (`documentId`, `format`, `type`, `mediaType`, `sizeBytes`, `title`,
`parts`, `partKind`, `width`, `height`, `previewable`, `downloadUrl`, `previewUrl`) και `downloadLink` (`url`, `absoluteUrl`, `expiresAt`,
`fileName`, `mediaType`, `sizeBytes`): δείτε [Συνημμένα](../user-guide/attachments.md#download-links). Κάθε σύνδεσμος που εκδίδεται καταγράφεται
στο αρχείο ελέγχου (`attachment.download-link-issued`). Τα αποτελέσματα αναζήτησης (`search_knowledge`) φέρουν `attachment` για αποσπάσματα
συνημμένων και `attachments[]` για τις εικόνες και τα αρχεία που εμφανίζει ή στα οποία παραπέμπει ένα απόσπασμα Markdown ή HTML.

Σφάλματα: <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> ·
<span class="ci-msg" data-key="DocumentNotFound">Το έγγραφο δεν βρέθηκε ή δεν έχετε πρόσβαση σε αυτό.</span>

## get_json_value {#get_json_value}

> Ανάγνωση μίας τιμής ενός ευρετηριασμένου εγγράφου JSON με JSON Pointer (RFC 6901, π.χ. /cases/12/result) χωρίς ανάγνωση ολόκληρου του αρχείου: το κείμενο
> JSON της όπως ευρετηριάστηκε (περικομμένο στο maxCharacters), ο τύπος, το εύρος γραμμών, το μέγεθος, το hash της τιμής και οι δείκτες των πρώτων μελών ή
> στοιχείων της για περαιτέρω εμβάθυνση. Τα αποτελέσματα αναζήτησης αρχείων JSON φέρουν τον δείκτη κάθε τμήματος ως διαδρομή επικεφαλίδων· οι οντότητες
> τιμών JSON (είδος json_value) τον φέρουν ως πλήρες όνομά τους.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `pointer` | συμβολοσειρά | `""` | `/cases/12/result`· σε ένα κλειδί, το `~1` είναι κάθετος και το `~0` περισπωμένη (tilde)· κενό: ολόκληρο το έγγραφο. |
| `documentId` | ακέραιος | – | Από ένα αποτέλεσμα αναζήτησης. Είτε αυτό είτε το `projectId` μαζί με το `path`. |
| `projectId` | συμβολοσειρά | – | Μαζί με το `path`. |
| `path` | συμβολοσειρά | – | Σχετική με τον φάκελο πηγών, προαιρετικά με πρόθεμα το όνομα της πηγής (`docs/evidence.json`). |
| `maxCharacters` | ακέραιος | `20000` | Περιορίζεται στο εύρος 100–200000. |
| `maxChildren` | ακέραιος | `50` | Περιορίζεται στο εύρος 0–500. |

**Αποτέλεσμα.** `document` (όπως στο `get_document`) και `value`: `pointer`, `found`, `kind` (`object`, `array`, `string`, `number`,
`boolean`, `null`), `startLine`, `endLine`, `json`, `truncated`, `sizeBytes`, `childCount`, `children[]` (δείκτες), `childrenTruncated`,
`hash` (16 δεκαεξαδικά ψηφία· το ίδιο με το `valueHash` της οντότητας) και, όταν δεν βρέθηκε τίποτα, `error` (ο δείκτης δεν υπάρχει ή το JSON
δεν είναι έγκυρο πριν από αυτόν). Η τιμή διαβάζεται από το ευρετήριο ως ροή: ένα αρχείο JSON 45 MB δεν φορτώνεται ποτέ ολόκληρο. Μόνο για ανάγνωση.

Σφάλματα: <span class="ci-msg">A JSON Pointer is empty or starts with '/', e.g. /cases/12/result.</span> ·
<span class="ci-msg" data-key="DocumentNotFound">Το έγγραφο δεν βρέθηκε ή δεν έχετε πρόσβαση σε αυτό.</span>

## get_document_hierarchy {#get_document_hierarchy}

> Ιεραρχία τεκμηρίωσης που προκύπτει από αριθμημένες επικεφαλίδες (π.χ. 1.2.3) και τη δομή των εγγράφων, με εντοπισμό γονικών ενοτήτων που λείπουν ή είναι αμφίσημες.
> Δεν είναι γράφος εξαρτήσεων κώδικα.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `projectId` | συμβολοσειρά | **Υποχρεωτικό** | |
| `documentId` | ακέραιος | – | Μόνο ένα έγγραφο (τότε συμπεριλαμβάνονται και οι επικεφαλίδες χωρίς αρίθμηση). |
| `numberingPrefix` | συμβολοσειρά | – | Μόνο το υποδέντρο αυτής της αρίθμησης, για παράδειγμα `1.2`. |
| `includeUnnumbered` | λογική τιμή | `false` | Συμπερίληψη επικεφαλίδων χωρίς αρίθμηση. |
| `maxDepth` | ακέραιος | `6` | Περιορίζεται στο εύρος 1–20. |
| `maxNodes` | ακέραιος | `300` | Περιορίζεται στο εύρος 1–5000. |

**Αποτέλεσμα.** `projectId`, `roots[]`, `issues[]`, `totalSections`, `returnedNodes`, `truncated` και η `note` <span class="ci-msg">Documentation
hierarchy derived from heading numbering and document structure. It is not a code dependency graph.</span> Κάθε κόμβος: `sectionId`,
`documentId`, `path`, `numbering`, `title`, `level`, `startLine`, `endLine`, `parentResolution` (`structural` = ίδιο έγγραφο,
`same-directory`, `source` = ίδιος φάκελος πηγών, `none` = ρίζα ή απουσία γονικής ενότητας), `issues` και `children[]`. Κάθε ζήτημα: `type` (για
παράδειγμα `missing-parent`), `sectionId`, `path`, `numbering`, `message` (<span class="ci-msg">No section numbered 1 exists for
1.1.</span>, <span class="ci-msg">Parent 1.2 of 1.2.3 is ambiguous (2 candidates).</span>), `candidates`.

## get_table_details {#get_table_details}

> Συγκεντρωτικές λεπτομέρειες πίνακα/προβολής βάσης δεδομένων: στήλες, πρωτεύοντα/ξένα κλειδιά, ευρετήρια, εναύσματα, κώδικας και SQL που διαβάζουν ή γράφουν σε αυτόν, και
> τεκμηρίωση — καθένα με στοιχεία προέλευσης πηγής (πεδίο εφαρμογής, κλάδος, commit, αλλαγές που δεν έχουν καταχωριστεί σε commit) και βεβαιότητα.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `table` | συμβολοσειρά | **Υποχρεωτικό** | Όνομα ή κλειδί: `Orders`, `dbo.Orders`, `table:dbo.orders`. |
| `projectIds` | συμβολοσειρά[] | όλα τα έργα με δικαίωμα ανάγνωσης | |
| `includeInferred` | λογική τιμή | `false` | Συμπερίληψη πιθανών χρήσεων, όπως αναφορές στο κείμενο. |
| `minimumCertainty` | συμβολοσειρά | – | Δείτε [Βεβαιότητα](#certainty). |
| `branch`, `approvedOnly`, `committedOnly` | | | Δείτε [Φίλτρα τεκμηρίων](#common-filters). |

**Αποτέλεσμα.** `table` (σύνοψη οντότητας), `definitions[]`, `columns[]` (`name`, `dataType`, `nullable`, `primaryKey`, `foreignKey`,
`references` – το κλειδί της στήλης στην οποία γίνεται αναφορά, `description`, `sources` όπως `database/schema.sql:10 (verified, uncommitted)`),
`foreignKeys[]`, `referencedBy[]`, `indexes[]`, `triggers[]`, `usedBy[]` (κώδικας και SQL που διαβάζουν ή γράφουν στον πίνακα), `documentation[]`
(όλα ως σχέσεις) και `notes[]` (για παράδειγμα, ότι εξαιρέθηκαν οι χρήσεις που προέκυψαν από συμπεράσματα).

## find_entities {#find_entities}

> Βρείτε τεχνικές οντότητες (πίνακες, στήλες, εναύσματα, διαδικασίες, κλάσεις, μεθόδους, τελικά σημεία, λειτουργίες, υπηρεσίες, ...) βάσει ονόματος.
> Οι θέσεις περιλαμβάνουν πεδίο εφαρμογής (τοπικό/εγκεκριμένο), κλάδο, commit και ένδειξη αλλαγών που δεν έχουν καταχωριστεί σε commit· οι οντότητες που ορίζονται μόνο σε αρχεία με αλλαγές που δεν έχουν καταχωριστεί σε commit επισημαίνονται ως
> uncommittedOnly.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `name` | συμβολοσειρά | **Υποχρεωτικό** | Ένα όνομα ή μέρος ονόματος (χωρίς διάκριση πεζών-κεφαλαίων). Ένα απλό όνομα (`Dictionary`, `TryInsert`) αντιστοιχίζεται με ονόματα οντοτήτων· ένα πλήρως προσδιορισμένο όνομα με `.`, `:` ή `/` (`Collections.Generic.Dictionary`, `sales.orders`, `table:sales.orders`) αντιστοιχίζεται επίσης με κλειδιά οντοτήτων, για παράδειγμα με τα μέλη ενός τύπου που ταιριάζει. |
| `kinds` | συμβολοσειρά[] | όλα | Για παράδειγμα `table`, `view`, `trigger`, `procedure`, `class`, `interface`, `method`, `endpoint`, `feature`, `service`. |
| `projectIds` | συμβολοσειρά[] | όλα τα έργα με δικαίωμα ανάγνωσης | |
| `exact` | λογική τιμή | `false` | Ακριβής αντιστοίχιση ονόματος, χωρίς διάκριση πεζών-κεφαλαίων. |
| `page` | ακέραιος | `1` | |
| `pageSize` | ακέραιος | `25` | Περιορίζεται στο εύρος 1–100. |
| `branch`, `approvedOnly`, `committedOnly` | | | Δείτε [Φίλτρα τεκμηρίων](#common-filters). |

**Αποτέλεσμα.** `page`, `pageSize`, `hasMore` και `entities[]` (συνόψεις οντοτήτων). Η απουσία αντιστοίχισης επιστρέφει κενή λίστα, όχι σφάλμα. Η σειρά:

1. Πώς ταιριάζει το όνομα: πρώτα το ίδιο όνομα, μετά ονόματα που αρχίζουν με αυτό, μετά ονόματα που το περιέχουν (και έπειτα, για πλήρως
   προσδιορισμένα ονόματα, αντιστοιχίσεις μόνο στο κλειδί).
2. Ορισμοί επώνυμων στοιχείων (εφαρμογές, υπηρεσίες, λειτουργικές μονάδες, τελικά σημεία, τύποι, πίνακες, προβολές, διαδικασίες) πριν από
   τα μέλη (μέθοδοι, κατασκευαστές, ιδιότητες, πεδία, στήλες), με τα έγγραφα και τις ενότητες τελευταία.
3. Η ακριβής γραφή (`Span` πριν από ένα πεδίο `span`).
4. Πού βρίσκεται ο ορισμός, με βάση τη διαδρομή: η υλοποίηση πριν από τον παραγόμενο κώδικα (`*.g.cs`, `*.Designer.cs`, `*.pb.go`,
   `generated/`), τις πηγές συγκροτημάτων αναφοράς (ένας φάκελος `ref/`), τα δείγματα (`samples/`, `examples/`, `benchmarks/`) και τις
   δοκιμές.
5. Ορατότητα (public πριν από internal και private), βεβαιότητα, το συντομότερο όνομα και έπειτα είδος και όνομα.

Μια οντότητα που ορίζεται σε πολλά αρχεία (ένας τύπος που δηλώνεται σε πηγή συγκροτήματος αναφοράς και υλοποιείται στο `src/`, μια μερική
κλάση) είναι μία καταχώριση· το `primaryLocation` της είναι ο ισχυρότερος ορισμός και, μεταξύ εξίσου βέβαιων ορισμών, η υλοποίηση.

## get_entity_relationships {#get_entity_relationships}

> Οι ορισμοί μιας οντότητας και οι άμεσες εισερχόμενες/εξερχόμενες σχέσεις της, με βεβαιότητα (επαληθευμένη, τεκμηριωμένη, συναγόμενη, άγνωστη) και
> θέσεις τεκμηρίων (πεδίο εφαρμογής, κλάδος, commit, αλλαγές που δεν έχουν καταχωριστεί σε commit). Μόνο επαληθευμένες και τεκμηριωμένες, εκτός εάν οριστεί includeInferred ή
> minimumCertainty=inferred.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `entity` | συμβολοσειρά | **Υποχρεωτικό** | Κλειδί ή όνομα· δείτε [Κλειδιά οντοτήτων](#entity-keys). |
| `projectIds` | συμβολοσειρά[] | όλα τα έργα με δικαίωμα ανάγνωσης | |
| `includeInferred` | λογική τιμή | `false` | Όταν ενεργοποιείται, παρατίθενται και οι ανεπίλυτες αναφορές. |
| `limit` | ακέραιος | `50` | Σχέσεις ανά κατεύθυνση, με περιορισμό στο εύρος 1–500. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Δείτε παραπάνω. |

**Αποτέλεσμα.** `entity` (σύνοψη), `definitions[]`, `outgoing[]`, `incoming[]` (σχέσεις), `children[]` (περιεχόμενες οντότητες, όπως οι
στήλες ενός πίνακα), `truncated` (περισσότερες σχέσεις από το `limit`) και `notes[]`.

## trace_dependencies {#trace_dependencies}

> Διάσχιση εξαρτήσεων πολλαπλών επιπέδων από μια οντότητα: προς τα κατάντη (από τι εξαρτάται), προς τα ανάντη (τι εξαρτάται από αυτήν) ή και προς τις δύο κατευθύνσεις. Οριοθετημένη,
> ντετερμινιστική, με εντοπισμό κύκλων και σημειώσεις πληρότητας. Οι ακμές που υποστηρίζονται μόνο από τοπικές αλλαγές που δεν έχουν καταχωριστεί σε commit επισημαίνονται ως
> uncommittedOnly.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `entity` | συμβολοσειρά | **Υποχρεωτικό** | Κλειδί ή όνομα. |
| `direction` | συμβολοσειρά | `downstream` | `downstream` (επίσης `outgoing`), `upstream` (επίσης `incoming`, `reverse`) ή `both`. |
| `depth` | ακέραιος | `3` | Περιορίζεται στο εύρος 1–8. |
| `relationKinds` | συμβολοσειρά[] | όλα | Για παράδειγμα `calls`, `reads`, `writes`, `foreign_key`, `references`, `depends_on`. |
| `includeInferred` | λογική τιμή | `false` | |
| `includeUnresolved` | λογική τιμή | `false` | Προσθήκη ανεπίλυτων αναφορών ως κόμβων. |
| `maxNodes` | ακέραιος | `100` | Περιορίζεται στο εύρος 1–1000. |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Δείτε παραπάνω. |

**Αποτέλεσμα.** `root` (κόμβος), `direction`, `depth` (όπως εφαρμόστηκε), `nodes[]`, `edges[]`, `cycles[]` (λίστες κλειδιών), `unresolvedEdges[]`
(έως 100), `completeness` και `includedCertainty`. Το `trace_dependencies` στο `module:<name>` ακολουθεί τις σχέσεις `depends_on` μεταξύ υποέργων.

## analyze_impact {#analyze_impact}

> Ποιες εφαρμογές, υπηρεσίες, κλάσεις, τελικά σημεία, πίνακες, εναύσματα, διαδικασίες, λειτουργίες και έγγραφα ενδέχεται να επηρεαστούν από την αλλαγή μιας
> οντότητας. Ομαδοποιημένα ανά είδος, με διαδρομές εξαρτήσεων, βεβαιότητα βάσει του ασθενέστερου κρίκου, τεκμήρια και ρητή αξιολόγηση πληρότητας. Οι συναγόμενες
> σχέσεις περιλαμβάνονται μόνο κατόπιν αιτήματος· τα στοιχεία που προσεγγίζονται μόνο μέσω τοπικών αλλαγών χωρίς commit επισημαίνονται ως pathUncommitted.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `entity` | string | **Υποχρεωτικό** | Κλειδί ή όνομα, για παράδειγμα `table:dbo.orders` ή `Orders`. |
| `projectIds` | string[] | όλα τα αναγνώσιμα | |
| `depth` | integer | `3` | Περιορίζεται στο εύρος 1–8. |
| `includeInferred` | boolean | `false` | |
| `maxNodes` | integer | `100` | Επηρεαζόμενες οντότητες, περιορίζεται στο εύρος 1–1000. |
| `includeDiagram` | boolean | `false` | Επιστρέφει επίσης ένα διάγραμμα Mermaid στο `mermaid`. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Δείτε παραπάνω. |

Μια αλλαγή σε μια οντότητα αλλάζει και τα μέρη της: η ανάλυση ξεκινά από την οντότητα **και** τα μέρη που περιέχει (τις στήλες ενός πίνακα, τα
μέλη μιας κλάσης), τα οποία παρατίθενται στο `includedParts`.

**Αποτέλεσμα.** `target` (κόμβος), `includedParts[]`, `affectedProjects[]`, `groups[]` (`kind`, `count`, `items[]`), `unresolvedEdges[]`,
`cycles[]`, `completeness`, `includedCertainty`, `mermaid` (κατόπιν αιτήματος) και το `disclaimer` <span class="ci-msg">Derived from indexed,
source-backed evidence only. Absence of a result does not prove absence of a dependency.</span> Κάθε στοιχείο: `entity` (κόμβος), `distance`,
`pathCertainty` (η χαμηλότερη βεβαιότητα κατά μήκος της διαδρομής), `pathUncommitted`, `explanation` (η αλυσίδα εξαρτήσεων με λόγια) και `path[]`
(ακμές).

## get_impact_diagram {#get_impact_diagram}

> Διάγραμμα ροής Mermaid του γράφου σχέσεων μιας οντότητας (συνεχής γραμμή = επαληθευμένη/τεκμηριωμένη, διακεκομμένη γραμμή = συναγόμενη/ανεπίλυτη).

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `entity` | string | **Υποχρεωτικό** | Κλειδί ή όνομα. |
| `direction` | string | `upstream` | `upstream`, `downstream` ή `both` (προσέξτε τη διαφορετική προεπιλογή). |
| `depth` | integer | `3` | Περιορίζεται στο εύρος 1–8. |
| `includeInferred` | boolean | `false` | |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Δείτε παραπάνω. |

**Αποτέλεσμα.** Κείμενο πηγής Mermaid (όχι JSON), για παράδειγμα:

```text
flowchart LR
    n0[("table: Orders")]
    n1(["feature: Order Management"])
    n4[["procedure: usp_CloseOrder"]]
    n1 -->|"reads"| n0
    n4 -->|"writes"| n0
    classDef root fill:#1f6feb,color:#fff,stroke:#0b3d91;
```

## get_project_structure {#get_project_structure}

> Η δομή ενός έργου: τα υποέργα του (τα έργα μιας λύσης .NET, τα πακέτα ενός χώρου εργασίας npm/pnpm/yarn, τα πακέτα Dart/Flutter,
> οι λειτουργικές μονάδες Go, τα crates Cargo, οι λειτουργικές μονάδες Maven/Gradle, τα πακέτα Python) με τύπο (web, worker, console, desktop, app, library,
> test), πλαίσιο προορισμού, διαδρομή και πλήθος αρχείων· εξαρτήσεις μεταξύ έργων (dependsOn/usedBy)· σημεία εισόδου· έργα δοκιμών·
> λύσεις και χώροι εργασίας με τα μέλη τους και τους φακέλους λύσης· ένα συνοπτικό δέντρο φακέλων με τα ευρετηριασμένα αρχεία ανά είδος· και τους φακέλους
> πηγών που έχουν ρυθμιστεί στο ContextIndex. […] Τα δεδομένα προέρχονται από τα ευρετηριασμένα αρχεία δήλωσης δόμησης (.sln/.slnx, .csproj, package.json,
> pubspec.yaml, go.mod/go.work, Cargo.toml, pom.xml, settings.gradle, pyproject.toml) και είναι επαληθευμένα. Περιορισμένο σε μέγεθος και οικονομικό ως προς τα token·
> προσθέστε includePackages για να συμπεριλάβετε τα εξωτερικά πακέτα με τις εκδόσεις τους.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `projectId` | string | κάθε αναγνώσιμο έργο (έως 10) | Αναγνωριστικό ή όνομα. |
| `depth` | integer | `2` | Βάθος του δέντρου φακέλων, 0–4· το `0` το παραλείπει. |
| `includePackages` | boolean | `false` | Παραθέτει τα εξωτερικά πακέτα κάθε υποέργου με τις εκδόσεις τους (διαφορετικά μόνο το πλήθος τους). |
| `maxNodes` | integer | `200` | Υποέργα και κόμβοι φακέλων ανά έργο, 1–1000. |

**Αποτέλεσμα.** `projects[]` και `notes[]` (για παράδειγμα <span class="ci-msg">Only the first 10 of 12 readable projects are described; pass
projectId for another one.</span>). Ανά έργο: `projectId`, `projectName`, `subProjectCount`, `solutions[]` (`key`, `name`, `kind`:
`solution` ή `workspace`, `ecosystem`, `manifest`, `members` – μέλη της λύσης ως `folder/name`), `subProjects[]`, `dependencies[]`
(`from`, `to`, `external`), `entryPoints[]` (`name`, `type`, `certainty`: επαληθευμένη από το αρχείο δήλωσης ή συναγόμενη από μια συνάρτηση `main` ή
κλάση `Program`, `location`), `testProjects[]`, `folderTree[]` (`path`, `depth`, `files`, `kinds`, `subProject`), `sourceFolders[]`
(`name`, `kind`, `enabled`, `gitMode`, `gitRef`, `path` – μόνο για υπευθύνους διαχείρισης, `lastIndexedAt`), `indexedFiles`, `truncated`, `notes[]`.

Κάθε υποέργο: `key`, `name`, `ecosystem`, `type` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`, `library`, `test`),
`frameworks`, `sdk`, `outputType`, `assemblyName`, `language`, `version`, `description`, `path`, `manifest`, `manifestLine`,
`certainty`, `files`, `filesByKind`, `dependsOn[]`, `usedBy[]`, `packageCount` και, με το `includePackages`, `packages[]` (`name`,
`version`, `scope`).

:::tip[Ερωτήσεις για τη δομή]

Οι ερωτήσεις «Έχει το X υποέργα;», «ποια έργα περιλαμβάνονται στη λύση;», «ποιες είναι οι λειτουργικές μονάδες;», «τι εξαρτάται από το Y;» και «πώς είναι
οργανωμένο το X;» απαντώνται από το `get_project_structure`. Το `get_project_information` παραθέτει τους **φακέλους πηγών που έχουν ρυθμιστεί στο
ContextIndex**, οι οποίοι δεν είναι τα υποέργα του έργου. Το `get_architecture_map` εμφανίζει τα ίδια υποέργα ως κόμβους `module` σε έναν
γράφο μαζί με υπηρεσίες, ελεγκτές και πρόσβαση σε δεδομένα.

:::

## get_project_information {#get_project_information}

> Χωρίς projectId: παραθέτει τα προσβάσιμα έργα με στατιστικά. Με projectId: φακέλους πηγών, κλάδο/commit Git, συνδέσεις με άλλα
> έργα, στατιστικά εγγράφων/οντοτήτων/σχέσεων, μοντέλο ενσωματώσεων και μια σύντομη σύνοψη subProjects (ονόματα και τύπους των
> υποέργων που βρέθηκαν στα αρχεία δήλωσης δόμησης). Οι ρυθμισμένοι φάκελοι πηγών δεν είναι τα υποέργα του έργου: για υποέργα,
> λύσεις, λειτουργικές μονάδες, εξαρτήσεις μεταξύ τους και τη δομή φακέλων καλέστε το get_project_structure.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `projectId` | string | – | Χωρίς αυτό: λίστα όλων των αναγνώσιμων έργων. |

**Αποτέλεσμα.** Μια λίστα έργων, ή ένα έργο, με: `id`, `name`, `enabled`, `indexingMode`, `folders[]` (`id`, `name`, `kind`,
`enabled`, `path` – μόνο για υπευθύνους διαχείρισης, `gitMode`, `gitRef`, `scope`, `lastIndexedAt`, `lastIndexedBranch`, `lastIndexedCommit`),
`linkedProjects[]`, `documents`, `chunks`, `entities`, `relations`, `unresolvedRelations`, `embeddedChunks`, `documentsByKind`,
`entitiesByKind`, `relationsByCertainty`, `lastIndexedAt`, `lastRunStatus` και `storage`. Με το `projectId` επίσης `embeddingModel` και
`subProjects` (`count`, `items[]` με `name`, `type`, `ecosystem` και ένα `hint` για κλήση του `get_project_structure`).

## get_indexing_status {#get_indexing_status}

> Κατάσταση ευρετηρίασης (μόνο ανάγνωση): αν το ευρετήριο κάθε έργου είναι ενημερωμένο· η ενεργή εκτέλεση με συνολική πρόοδο και εκτιμώμενο χρόνο ολοκλήρωσης, τα
> ταυτόχρονα στάδιά της (scan, parse, write, corpus, link, embed, vector-index), καθένα με μετρητές, ρυθμό, εκτιμώμενο χρόνο και πρόοδο ανά εργάτη· εκτελέσεις σε παύση·
> τελευταίες (επιτυχείς) εκτελέσεις· ενσωματώσεις σε εκκρεμότητα· ανεπίλυτες σχέσεις· πρόσφατα προβλήματα· με projectId επίσης η κατάσταση του ευρετηρίου διανυσμάτων
> (PostgreSQL: deferred/building/ready, οι αναζητήσεις είναι ακριβείς μέχρι να γίνει ready).

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `projectId` | string | όλα τα αναγνώσιμα έργα | |

**Αποτέλεσμα.** `projects[]` με `projectId`, `running`, `upToDate` (τίποτα σε εκτέλεση, στην ουρά ή σε παύση, η τελευταία εκτέλεση ολοκληρώθηκε και κάθε
τμήμα έχει διάνυσμα), `progress` (η ενεργή εκτέλεση: `phase`, `overallPercent`, `etaSeconds`, `filesProcessed`/`filesTotal`,
`embeddingsDone`/`embeddingsTotal` και `stages[]` με `stage`, `state`, `done`, `total`, `perSecond`, `etaSeconds`, `queueDepth`,
`unit` και `workers[]` (`id`, `label`, `state`, `done`, `perSecond`, `current`, `device`)), `pausedRun`, `vectorIndexes[]` (μόνο με
`projectId`: `modelKey`, `dimensions`, `state`, `vectors`), `lastRun`, `lastSuccessfulRun`, `queuedRuns`, `documents`, `chunks`,
`embeddedChunks`, `unresolvedRelations` και `recentProblems[]` (`id`, `runId`, `stage`, `component`, `severity`, `message`, `attempts`,
`createdAt`), και `recentRuns[]` (οι τελευταίες 10). Μια εκτέλεση: `id`, `projectId`, `status`, `trigger`, `fullRebuild`, `queuedAt`, `startedAt`,
`finishedAt`, `durationSeconds`, `filesDiscovered`, `filesAdded`, `filesChanged`, `filesUnchanged`, `filesDeleted`, `filesRenamed`,
`filesFailed`, `filesSkipped`, `chunksEmbedded`, `embeddingsPending`, `entitiesExtracted`, `relationsExtracted`, `summary`, `requestedBy`,
`phase`, `filesProcessed`, `embeddingsTotal`, `progressUpdatedAt` (η πρόοδος που αποθήκευσε η εκτέλεση όσο εργαζόταν) και `timings` (διάρκεια σταδίων σε χιλιοστά του δευτερολέπτου, byte που διαβάστηκαν, χρόνος και ποσοστό CPU, μέγιστη μνήμη ενεργού συνόλου, αρχεία και ενσωματώσεις ανά δευτερόλεπτο).

## get_architecture_map {#get_architecture_map}

> Χάρτης αρχιτεκτονικής ενός ή περισσότερων έργων ως γράφος: εφαρμογές, λειτουργικές μονάδες (φάκελοι ανώτατου επιπέδου και τα υποέργα από τα αρχεία δήλωσης
> δόμησης), υπηρεσίες, διεργασίες παρασκηνίου, ελεγκτές API με τα τελικά σημεία τους, σημεία εισόδου, πρόσβαση σε δεδομένα, αντικείμενα βάσης δεδομένων και λειτουργίες, με
> την επικοινωνία μεταξύ τους (συγκεντρωτικές σχέσεις με πλήθος και τεκμήρια). Οι ρόλοι επισημαίνονται ως επαληθευμένοι (επιλυμένος βασικός
> τύπος πλαισίου), τεκμηριωμένοι ή συναγόμενοι (σύμβαση ονομασίας)· το crossBoundary επισημαίνει την επικοινωνία μεταξύ λειτουργικών μονάδων ή έργων. Περιορισμένο σε μέγεθος· οι μεγάλες
> λειτουργικές μονάδες συμπτύσσονται (δώστε τα αναγνωριστικά τους στο expand). Για μια συνοπτική λίστα υποέργων, των εξαρτήσεών τους, των σημείων εισόδου και των δοκιμών χρησιμοποιήστε το
> get_project_structure.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `projectIds` | string[] | όλα τα αναγνώσιμα | |
| `expand` | string[] | – | Αναγνωριστικά κόμβων λειτουργικών μονάδων ή ομάδων προς ανάπτυξη, από προηγούμενο αποτέλεσμα (για παράδειγμα `m:shop/backend`). |
| `maxNodes` | integer | `150` | Περιορίζεται στο εύρος 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Δείτε παραπάνω. |

**Αποτέλεσμα.** Ένας [γράφος εξερεύνησης](#shared-objects) με `view: "architecture"`. Οι κόμβοι λειτουργικών μονάδων περιλαμβάνουν `role`, `roleCertainty`
(`verified`, `documented` ή `inferred`) και `properties.boundary` (`folder` για φακέλους ανώτατου επιπέδου).

## get_file_dependencies {#get_file_dependencies}

> Οι εξαρτήσεις ενός αρχείου σε επίπεδο αρχείων: τα αρχεία από τα οποία εξαρτάται (εισαγωγές, αναφορές, κλήσεις, κληρονομικότητα, αντιστοιχίσεις, σύνδεσμοι τεκμηρίωσης),
> τα αντικείμενα βάσης δεδομένων από τα οποία διαβάζει ή στα οποία γράφει, και τα αρχεία και συνδεδεμένα έργα που εξαρτώνται από αυτό. Κάθε ακμή συγκεντρώνει σχέσεις οντοτήτων
> με το πλήθος τους και τα ισχυρότερα τεκμήριά της (διαδρομή, γραμμές, βεβαιότητα).

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `projectId` | string | **Υποχρεωτικό** | |
| `path` | string | **Υποχρεωτικό** | `source/path`, μια διαδρομή ή ένα κλειδί εγγράφου. |
| `direction` | string | `both` | `both`, `outgoing` (επίσης `downstream`) ή `incoming` (επίσης `upstream`). Διαφορετικά: <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">Το direction πρέπει να είναι both, outgoing ή incoming.</span> |
| `maxNodes` | integer | `150` | Περιορίζεται στο εύρος 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Δείτε παραπάνω. |

**Αποτέλεσμα.** Ένας [γράφος εξερεύνησης](#shared-objects) με `view: "files"` και `focusId` (ο κόμβος του αρχείου, για παράδειγμα
`f:shop/backend/Orders.cs`). Οι φάκελοι πηγών εμφανίζονται ως κόμβοι ομάδων.

## get_cross_project_map {#get_cross_project_map}

> Χάρτης μεταξύ έργων: τα αναγνώσιμα έργα (καθένα στη δική του βάση δεδομένων), οι συνδέσεις έργων που έχουν ρυθμιστεί μεταξύ τους και οι σχέσεις που
> επέλυσε ο μηχανισμός σύνδεσης από ένα έργο σε άλλο, συγκεντρωμένες ανά ζεύγος έργων και είδος. Με το focusProjectId οι σχέσεις μεταξύ έργων
> του συγκεκριμένου έργου παρατίθενται ανά οντότητα. Οι οντότητες διαφορετικών έργων δεν συγχωνεύονται ποτέ· οι επιλύσεις που βασίζονται μόνο στο όνομα και οι
> αντιστοιχίσεις συμβολαίων τελικών σημείων είναι συναγόμενες.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `projectIds` | string[] | όλα τα αναγνώσιμα | |
| `focusProjectId` | string | – | Παραθέτει τις σχέσεις μεταξύ έργων του συγκεκριμένου έργου ανά οντότητα. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Δείτε παραπάνω. |

**Αποτέλεσμα.** Ένας [γράφος εξερεύνησης](#shared-objects) με `view: "cross-project"`· οι κόμβοι έργων περιλαμβάνουν `storage`, `status` και `counts`
(`documents`, `entities`, `relations`). Με ένα μόνο αναγνώσιμο έργο, μια σημείωση αναφέρει <span class="ci-msg">Only one project is readable
or selected: there are no cross-project relations to show.</span>

## get_token_usage_summary {#get_token_usage_summary}

> Σύνοψη χρήσης tokens (μόνο ανάγνωση): για μια περίοδο, πόσες αναζητήσεις, κλήσεις εργαλείων, απαντήσεις συνομιλίας και αναγνώσεις API
> επέστρεψαν πλαίσιο, τα tokens που επέστρεψαν, τα tokens που θα διάβαζε ένας πελάτης χωρίς το ευρετήριο (τα πλήρη αρχεία των αποτελεσμάτων,
> μια συντηρητική εκτίμηση) και τα tokens που εξοικονομήθηκαν, ανά ημέρα και ανά κανάλι. Η δική σας χρήση· οι διαχειριστές βλέπουν όλη την
> εγκατάσταση και μπορούν να φιλτράρουν ανά έργο. Μόνο πλήθη: δεν αποθηκεύεται κανένα ερώτημα, απόσπασμα ή όνομα αρχείου.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `range` | string | `30d` | `7d`, `30d`, `90d`, `365d` ή `all` (από την παλαιότερη ημέρα με δεδομένα) |
| `projectId` | string | όλα τα έργα | μόνο διαχειριστές |

**Αποτέλεσμα.** `range`, `from`, `to` (ημέρες UTC), `enabled` (αν η συλλογή είναι ενεργή), `rawRetentionDays`, `oldestDay`, `ownOnly`,
`totals` (`calls`, `returnedTokens`, `naiveTokens`, `naiveCalls`, `naiveReturnedTokens`, `savedTokens`, `savedPercent`, `results`,
`durationMs`, `estimatedCalls`), `byDay[]` (`day`, `calls`, `returnedTokens`, `naiveTokens`, `savedTokens`), `byChannel[]` (`channel`,
`totals`), `estimationMethod` και `estimationVersion`· για τους διαχειριστές επίσης `overhead` (το μετρημένο κόστος της συλλογής).
Τα `returnedTokens` είναι χαρακτήρες / 4 (εκτίμηση), εκτός από τις απαντήσεις συνομιλίας, τις οποίες μέτρησε το μοντέλο συνομιλίας. Δείτε την
[Ανάλυση tokens](../user-guide/token-analytics) για τον τρόπο υπολογισμού των αριθμών και για το τι αποθηκεύεται. Οι κλήσεις αυτού του
εργαλείου δεν καταγράφονται οι ίδιες.

## get_build_state {#get_build_state}

> Ανάγνωση της κατάστασης έκδοσης αυτού του host του ContextIndex (επίσημη, ανάπτυξης ή τροποποιημένη).

Χωρίς ορίσματα. **Αποτέλεσμα.** Το κείμενο `official`, `development` ή `modified` (όχι JSON). Την ίδια κατάσταση εμφανίζουν τα
`GET /api/v1/admin/diagnostics` και `contextindex diagnostics`· τα πρόσθετα μπορούν να απαιτούν επίσημη έκδοση, δείτε τα
[Πρόσθετα](../administration/plugins.mdx).

## list_ui_contributions {#list_ui_contributions}

> Η διεπαφή χρήστη που προσθέτουν τα πρόσθετα στο ContextIndex (σημείο επέκτασης ui-contributions): σελίδες, ενότητες και κάρτες σε υπάρχουσες σελίδες, στοιχεία
> της επάνω γραμμής, ενότητες ρυθμίσεων και θέματα, με τα κλειδιά, τα είδη, τις υποδοχές και τα σταθερά αναγνωριστικά UI τους. Οι διαχειριστές βλέπουν επίσης τις συνεισφορές που
> απέκρυψε ένας διαχειριστής και όσες δεν είναι διαθέσιμες αυτή τη στιγμή (με την αιτία). Μόνο για ανάγνωση: η απόκρυψη και η εμφάνιση γίνονται στη διαχείριση,
> στο API ή στο CLI. Κενό χωρίς επιλεγμένο πρόσθετο με άδεια.

Χωρίς ορίσματα. **Αποτέλεσμα.** Μια λίστα με `key`, `point`, `pluginId`, `pluginName`, `id`, `kind`, `title`, `description`, `slot`, `audience`,
`icon`, `uiId`, `route`, `order`, `hidden`, `available` και `problem`. Δείτε τις [Σελίδες, κάρτες και θέματα προσθέτων](../administration/plugin-ui.mdx).

## list_plugin_data {#list_plugin_data}

> Παράθεση όσων αποθήκευσαν τα πρόσθετα στον χώρο αποθήκευσης δεδομένων τους (API προσθέτων 1.6), μόνο για ανάγνωση. Χωρίς pluginId: ανά πρόσθετο το πλήθος
> καταχωρίσεων, το μέγεθος, τα έργα και αν μπορεί να γράφει (το writable είναι false μετά τη λήξη της άδειάς του: τα δεδομένα παραμένουν αναγνώσιμα). Με pluginId: οι
> καταχωρίσεις (έργο, συλλογή, κλειδί, είδος, μέγεθος, SHA-256, έκδοση, ETag, ετικέτες, χρόνοι· ποτέ οι τιμές) σε σελίδες (δώστε το next ως after).
> Οι διαχειριστές βλέπουν κάθε καταχώριση, οι άλλοι καλούντες τις καταχωρίσεις των έργων που επιτρέπεται να διαβάζουν. Διαβάστε τις τιμές με το export_plugin_data.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `pluginId` | string | – | Χωρίς αυτό: η χρήση κάθε πρόσθετου. |
| `projectId` | string | – | Μόνο οι καταχωρίσεις αυτού του έργου. |
| `collection` | string | – | Μόνο αυτή η συλλογή. |
| `keyPrefix` | string | – | Μόνο κλειδιά που αρχίζουν με αυτό το κείμενο. |
| `tag` | string | – | Μόνο καταχωρίσεις με αυτή την ετικέτα. |
| `limit` | integer | `50` | το πολύ 500 καταχωρίσεις ανά σελίδα |
| `after` | string | – | Η τιμή `next` της προηγούμενης σελίδας |

Δείτε τα [Δεδομένα πρόσθετων](../administration/plugin-data.mdx).

## export_plugin_data {#export_plugin_data}

> Εξαγωγή των αποθηκευμένων καταχωρίσεων ενός πρόσθετου με τις τιμές τους (API προσθέτων 1.6), μόνο για ανάγνωση και με καταγραφή ελέγχου: τιμές JSON ως JSON (json), δυαδικές τιμές ως
> Base64 (base64), με έργο, συλλογή, κλειδί, έκδοση, ETag, ετικέτες και χρόνους. Το πολύ limit καταχωρίσεις και περίπου ένα megabyte τιμών ανά
> κλήση (valuesTruncated: ορισμένες τιμές παραλείφθηκαν· ζητήστε λιγότερες καταχωρίσεις)· δώστε το next ως after για την επόμενη σελίδα. Λειτουργεί μετά τη λήξη της
> άδειας ενός πρόσθετου. Οι διαχειριστές βλέπουν κάθε καταχώριση, οι άλλοι καλούντες τις καταχωρίσεις των έργων που επιτρέπεται να διαβάζουν.

| Όρισμα | Τύπος | Προεπιλογή | Κανόνες |
|---|---|---|---|
| `pluginId` | string | **Υποχρεωτικό** | Το αναγνωριστικό του πρόσθετου στο manifest του |
| `projectId`, `collection`, `keyPrefix`, `tag` | string | – | Τα ίδια φίλτρα με το `list_plugin_data` |
| `limit` | integer | `100` | το πολύ 500 καταχωρίσεις ανά σελίδα |
| `after` | string | – | Η τιμή `next` της προηγούμενης σελίδας |

**Αποτέλεσμα.** `pluginId`, `entries[]` (`projectId`, `collection`, `key`, `kind`, `contentType`, `tags`, `version`, `eTag`, `size`, `sha256`,
`createdAt`, `updatedAt`, `expiresAt`, `createdBy`, `updatedBy` και η τιμή ως `json` ή `base64`), `next` και `valuesTruncated`.

## Εργαλεία προσθέτων {#plugin-tools}

Τα πρόσθετα του σημείου επέκτασης `mcp-tools` μπορούν να προσθέτουν δικά τους εργαλεία. Εμφανίζονται στο `tools/list` μόνο όσο ένας διαχειριστής έχει επιλέξει
τον πάροχο στα [Σημεία επέκτασης](../administration/plugins.mdx#extension-points) και η άδειά του το επιτρέπει· ένα πρόσθετο δεν μπορεί να αντικαταστήσει ένα
ενσωματωμένο εργαλείο. Τα εργαλεία προσθέτων που μόνο διαβάζουν είναι διαθέσιμα σε κάθε καλούντα. Τα εργαλεία προσθέτων που αλλάζουν δεδομένα παρατίθενται και μπορούν να κληθούν μόνο
στο `/mcp`, με κλειδί API ή token OAuth που φέρει το εύρος `mcp:write`, και ενεργούν εντός των έργων που επιτρέπεται να διαχειρίζεται ο χρήστης· ο τοπικός
διακομιστής stdio δεν τα παρέχει ποτέ. Κάθε κλήση εργαλείου πρόσθετου καταγράφεται στο αρχείο ελέγχου (`plugin.mcp-tool-called`, `plugin.mcp-tool-denied`). Δείτε
[Ποιοι μπορούν να το καλούν](./remote-mcp.md#authentication).

## Σφάλματα {#errors}

Τα μη έγκυρα ορίσματα και η έλλειψη γνώσης επιστρέφονται ως **αποτελέσματα εργαλείων με `isError: true`**, όχι ως σφάλματα πρωτοκόλλου. Το κείμενο είναι
`An error occurred invoking '<tool>': <message>`, για παράδειγμα
<span class="ci-msg">An error occurred invoking 'search_knowledge': Mode must be hybrid, keyword or semantic.</span>

| Μήνυμα | Αιτία |
|---|---|
| <span class="ci-msg">Καμία ευρετηριασμένη οντότητα δεν ταιριάζει με '…'.</span> | Δεν υπάρχει οντότητα με αυτό το κλειδί ή όνομα (στα έργα με πρόσβαση ανάγνωσης, μετά την εφαρμογή των φίλτρων). |
| <span class="ci-msg">'…' matches N entities. Use one of the keys. Candidates: …</span> | Αμφίσημο όνομα· δείτε τα [Κλειδιά οντοτήτων](#entity-keys). |
| <span class="ci-msg">An entity key or name of 1-512 characters is required.</span> | Κενό ή υπερβολικά μεγάλο `entity`. |
| <span class="ci-msg">Project '…' was not found or you do not have access to it.</span> | Άγνωστο ή απενεργοποιημένο έργο ή έργο χωρίς πρόσβαση ανάγνωσης. |
| <span class="ci-msg">The query must contain 1-1000 characters.</span> | Κενό ή υπερβολικά μεγάλο `query`. |
| <span class="ci-msg">Mode must be hybrid, keyword or semantic.</span> | Μη έγκυρο `mode`. |
| <span class="ci-msg">Pagination is limited to the first 1000 results; refine the query.</span> | Το `page` υπερβαίνει το όριο. |
| <span class="ci-msg">direction must be downstream, upstream or both.</span> | Μη έγκυρο `direction` (`trace_dependencies`, `get_impact_diagram`). |
| <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">Το direction πρέπει να είναι both, outgoing ή incoming.</span> | Μη έγκυρο `direction` (`get_file_dependencies`). |
| <span class="ci-msg" data-key="Svc_MinimumCertaintyInvalid">Το minimumCertainty πρέπει να είναι verified, documented ή inferred.</span> | Μη έγκυρο `minimumCertainty`. |
| <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> | `get_document` χωρίς καθορισμένο έγγραφο. |
| <span class="ci-msg" data-key="DocumentNotFound">Το έγγραφο δεν βρέθηκε ή δεν έχετε πρόσβαση σε αυτό.</span> | Άγνωστο έγγραφο ή έγγραφο χωρίς πρόσβαση ανάγνωσης. |
| <span class="ci-msg">Authentication is required.</span> | Ο λογαριασμός του καλούντος κατέστη μη χρησιμοποιήσιμος (για παράδειγμα, κλειδώθηκε), ενώ το διαπιστευτήριο εξακολουθούσε να γίνεται αποδεκτό. |
| <span class="ci-msg">The request could not be completed. The error has been logged.</span> | Μη αναμενόμενο σφάλμα διακομιστή· οι λεπτομέρειες βρίσκονται μόνο στο αρχείο καταγραφής του διακομιστή. |

**Πώς καταγράφονται και προσμετρώνται τα σφάλματα.** Αυτά τα σφάλματα προκαλούνται από το αίτημα (άγνωστο έργο, έγγραφο ή οντότητα, έλλειψη πρόσβασης,
μη έγκυρα ορίσματα ή ορίσματα που λείπουν). Ο διακομιστής τα καταγράφει ως μία γραμμή επιπέδου **Πληροφορίες** χωρίς ίχνος στοίβας, ώστε ένας πελάτης που ζητά ένα
έγγραφο που δεν υπάρχει να μη γεμίζει τη σελίδα [Αρχεία καταγραφής](../administration/logs), την εξαγωγή αρχείων καταγραφής, τις ειδοποιήσεις ή τους μετρητές σφαλμάτων με
σφάλματα. Τα [Αναλυτικά στοιχεία MCP](../user-guide/mcp-analytics) τα προσμετρούν ως αποτυχημένες κλήσεις με τον κωδικό κατάστασης που χρησιμοποιεί το HTTP API για το ίδιο σφάλμα
(400, 401, 403, 404 ή 409). Μόνο τα μη αναμενόμενα σφάλματα διακομιστή καταγράφονται στο επίπεδο **Σφάλμα** με το ίχνος στοίβας· προσμετρώνται με κωδικό κατάστασης 500 και ο
πελάτης λαμβάνει το γενικό μήνυμα <span class="ci-msg">The request could not be completed. The error has been logged.</span>

Μια ακυρωμένη κλήση (ο πελάτης στέλνει `notifications/cancelled` ή κλείνει τη σύνδεση) διακόπτει την εργασία στον διακομιστή και καταγράφεται ως
ακυρωμένη στα αναλυτικά στοιχεία.

## Αλλαγές σε σχέση με το πρωτότυπο {#changes-from-the-prototype}

Οι πράκτορες ή οι προτροπές που γράφτηκαν για τον χειροκίνητα υλοποιημένο διακομιστή stdio του πρωτοτύπου (πριν από την έκδοση 1) χρησιμοποιούν διαφορετικά ονόματα:

| Πρωτότυπο | Τρέχουσα έκδοση |
|---|---|
| `trace_relations` (`entityId`· άμεσες, τεκμηριωμένες υποψήφιες σχέσεις) | `get_entity_relationships` (άμεσες σχέσεις με βεβαιότητα και τεκμήρια) ή `trace_dependencies` (πολλαπλών επιπέδων) |
| `get_index_statistics` | `get_project_information` (στατιστικά) και `get_indexing_status` (εκτελέσεις, ενσωματώσεις σε εκκρεμότητα, προβλήματα) |
| `allProjects=true` στο `search_knowledge` | Παραλείψτε το `projectIds`: γίνεται αναζήτηση σε κάθε έργο με πρόσβαση ανάγνωσης |
| `projectId` στα `search_knowledge` / `find_entities`, με αυτόματη προσθήκη σχετικών έργων | `projectIds` (πίνακας)· συνδεδεμένα έργα μόνο με `includeLinkedProjects=true` |
| `includeCandidates` στα `analyze_impact` / `get_impact_diagram` | `includeInferred` |
| `entityId` (`<project>:table:<name>`) | `entity`: ένα κλειδί (`table:sales.orders`) ή ένα όνομα· περιορίστε τα έργα με το `projectIds` |
| `limit` | `pageSize` + `page` (αναζήτηση, `find_entities`), `maxNodes` (εργαλεία γράφων), `limit` (`get_entity_relationships`) |
| `get_document` με `id` / `full` | `documentId` ή `projectId` + `path`, με `startLine` / `endLine` / `maxLines` |
| Σφάλματα ως `{ "error": … }` με `isError: false` | Σφάλματα ως αποτελέσματα εργαλείων με `isError: true` |

## Σχετικές σελίδες {#related-pages}

- [MCP](./index.md) και [Σύνδεση πράκτορα προγραμματισμού](./connect-a-client.md).
- [Απομακρυσμένο MCP μέσω HTTP](./remote-mcp.md): έλεγχος ταυτότητας, όρια και σφάλματα HTTP.
- [Έννοιες](../getting-started/concepts.md): έργα, πηγές, οντότητες και σχέσεις.
- [HTTP API](../http-api/index.md): η ίδια γνώση μέσω REST.
