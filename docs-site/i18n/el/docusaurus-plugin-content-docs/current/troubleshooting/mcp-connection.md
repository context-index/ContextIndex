---
title: "Ο πράκτορας προγραμματισμού δεν μπορεί να χρησιμοποιήσει το ContextIndex"
description: "Ο διακομιστής MCP δεν ξεκινά, ο πράκτορας δεν βλέπει εργαλεία ή έργα, βλέπει παλιά δεδομένα ή η σύνδεση στο απομακρυσμένο MCP απορρίπτεται: αιτίες και λύσεις για stdio και HTTP."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Οι πράκτορες προγραμματισμού αποκτούν πρόσβαση στο ContextIndex με δύο τρόπους: ξεκινούν οι ίδιοι τον **τοπικό διακομιστή MCP** (`contextindex mcp`, stdio) ή
συνδέονται στο **απομακρυσμένο τελικό σημείο MCP** ενός συστήματος που εκτελεί τον web host (`http(s)://<host>/mcp`). Ανατρέξτε στη σελίδα [Σύνδεση πελάτη](../mcp/connect-a-client)
για τη ρύθμιση.

## Τοπικά (stdio) {#local-stdio}

| Σύμπτωμα ή μήνυμα | Αιτία | Λύση |
|---|---|---|
| Ο πράκτορας αναφέρει ότι ο διακομιστής απέτυχε να ξεκινήσει, *command not found* ή *ENOENT* | Η εντολή δεν βρίσκεται στο `PATH` της διεργασίας του πράκτορα. Τα αρχεία των εκδόσεων περιλαμβάνουν το CLI στον φάκελο `cli/`, δίπλα στον `web/`· τα αποσπάσματα στις **Ενοποιήσεις & MCP** εμφανίζουν τότε μόνο το `contextindex`. | Χρησιμοποιήστε την **απόλυτη διαδρομή** του `cli/contextindex` (`cli\contextindex.exe` στα Windows) στη ρύθμιση παραμέτρων. |
| Codex CLI: ο διακομιστής δεν ξεκινά εγκαίρως (λήξη χρονικού ορίου εκκίνησης στο αρχείο καταγραφής του Codex ή στη λίστα `/mcp`), παρότι η εντολή λειτουργεί όταν εκτελείται χειροκίνητα | Το Codex περιμένει 10 δευτερόλεπτα για να ξεκινήσει ένας διακομιστής stdio. Η πρώτη εκκίνηση του CLI σε αργό σύστημα, με δίσκο χωρίς δεδομένα στην κρυφή μνήμη ή μέσω `dotnet run` από ένα τοπικό αντίγραφο του πηγαίου κώδικα μπορεί να διαρκέσει περισσότερο. | Προσθέστε το `startup_timeout_sec = 30` στον πίνακα `[mcp_servers.contextindex]` του `~/.codex/config.toml`· για ένα τοπικό αντίγραφο του πηγαίου κώδικα, εκτελέστε μία φορά build ή publish του CLI εκ των προτέρων. |
| Το `contextindex` είναι το εργαλείο .NET και απορρίπτει τη βάση δεδομένων (παλαιότερο ή νεότερο σχήμα) | Το εργαλείο ενημερώθηκε ή εγκαταστάθηκε σε διαφορετική έκδοση από τον web host. | `dotnet tool update -g ContextIndex.Cli --version <web host version> --source <folder>` ([Εργαλείο .NET](../cli/index.md#net-tool)). |
| macOS: ο διακομιστής τερματίζεται κατά την εκκίνηση | Χαρακτηριστικό καραντίνας στα ληφθέντα αρχεία. | `xattr -dr com.apple.quarantine <folder>` ([macOS](../installation/macos#gatekeeper-and-quarantine)). |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Ο διακομιστής MCP αναζητά έναν κατάλογο δεδομένων στον οποίο δεν έχει εκτελεστεί ποτέ το ContextIndex, συνήθως επειδή ο web host χρησιμοποιεί άλλον (άλλος λογαριασμός, υπηρεσία, `ContextIndex__DataDirectory`). | Ορίστε τον κατάλογο δεδομένων του web host: `--env ContextIndex__DataDirectory=<folder>` (Claude Code) ή `"env": { "ContextIndex__DataDirectory": "<folder>" }`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Ο πράκτορας εκκινεί ένα CLI νεότερο από τον web host που εκτελέστηκε τελευταία. | Εκκινήστε τον νέο web host μία φορά (εκτελεί την αναβάθμιση) ή ρυθμίστε τον πράκτορα ώστε να χρησιμοποιεί το CLI της ίδιας έκδοσης. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span> | Ο πράκτορας εκκινεί ένα παλαιότερο CLI. | Ρυθμίστε τον ώστε να χρησιμοποιεί τον φάκελο `cli` της νέας έκδοσης. |
| Τα εργαλεία λειτουργούν, αλλά δεν εμφανίζονται έργα | Χρησιμοποιείται άλλος κατάλογος δεδομένων (δείτε παραπάνω) ή η βάση δεδομένων ορίζεται μέσω ρύθμισης μόνο για τον web host (`appsettings.json`), την οποία το CLI δεν διαβάζει. | Ορίστε τη βάση δεδομένων μέσω μεταβλητών περιβάλλοντος (`ContextIndex__Database__Provider`, `ContextIndex__Database__ConnectionString`) και στη ρύθμιση παραμέτρων MCP. |
| Τα αποτελέσματα δεν είναι ενημερωμένα | Ο διακομιστής MCP εκτελεί μόνο ανάγνωση· δεν εκτελεί ευρετηρίαση. | Διατηρήστε τον web host σε λειτουργία (εκτελεί ευρετηρίαση σύμφωνα με το χρονοδιάγραμμά του) ή εκτελέστε το `contextindex index`. |
| Η σημασιολογική αναζήτηση δεν επιστρέφει αποτελέσματα, ενώ η αναζήτηση με λέξεις-κλειδιά λειτουργεί | Δεν έχει εγκατασταθεί μοντέλο ενσωματώσεων ή εκκρεμεί η δημιουργία των ενσωματώσεων του έργου. | Πραγματοποιήστε λήψη του μοντέλου (Τεχνητή νοημοσύνη → Μοντέλα & ενσωματώσεις) και αφήστε να ολοκληρωθεί η ευρετηρίαση του έργου. |

Δοκιμάστε την εντολή χειροκίνητα, στο ίδιο περιβάλλον με τον πράκτορα:

```bash
/path/to/cli/contextindex info          # shows the data directory, the database and the projects
```

## Απομακρυσμένα (HTTP) {#remote-http}

| Απόκριση | Αιτία | Λύση |
|---|---|---|
| `401` με `WWW-Authenticate: Bearer resource_metadata="…"` | Δεν υπάρχουν διαπιστευτήρια. Οι πελάτες με υποστήριξη OAuth ξεκινούν εδώ τη σύνδεση. | Στείλτε ένα κλειδί API (`Authorization: Bearer cix_…`) ή επιτρέψτε στον πελάτη να συνδεθεί μέσω OAuth. |
| `401` *Authentication is required: …* | Το κλειδί API είναι λανθασμένο, έχει λήξει, έχει ανακληθεί ή ο κάτοχός του έχει απενεργοποιηθεί. | Δημιουργήστε ένα νέο κλειδί στην ενότητα **Προγραμματιστές → Πρόσβαση API**. |
| `invalid_token`: *The access token is invalid, expired or revoked.* | Το token OAuth έληξε ή ανακλήθηκε (άλλαξε ο κωδικός πρόσβασης, ο ρόλος ή ο λογαριασμός). | Συνδεθείτε ξανά στον πελάτη. |
| `400` *HTTPS is required.* | Χρήση OAuth μέσω απλού HTTP από άλλον υπολογιστή. | Χρησιμοποιήστε HTTPS. |
| `503` *The OAuth authorization server is unavailable: in central mode its issuer and resource must not be taken from the request's Host header. …* | Κεντρική λειτουργία χωρίς `PublicBaseUrl` ή ρητά ορισμένο `AllowedHosts`. | Ορίστε το `ContextIndex:PublicBaseUrl`. |
| Το `/mcp` δεν αποκρίνεται ως τελικό σημείο MCP (εμφανίζεται σελίδα ή *not found*) | Το απομακρυσμένο MCP είναι απενεργοποιημένο (`ContextIndex:RemoteMcp:Enabled=false`). | Ενεργοποιήστε το ή χρησιμοποιήστε τον τοπικό διακομιστή. |
| <span class="ci-msg">The tool '…' changes data: the API key or token needs the scope 'mcp:write'.</span> | Ένα εργαλείο MCP πρόσθετου που αλλάζει δεδομένα κλήθηκε χωρίς αυτό το πεδίο εφαρμογής· τα πεδία `write` και `admin` δεν μετρούν στο `/mcp`. | Δημιουργήστε κλειδί API με <span class="ci-ui" data-key="ApiKeyMcpWrite">Τα εργαλεία MCP των πρόσθετων μπορούν να αλλάζουν δεδομένα (mcp:write)</span> ή συνδεθείτε ξανά μέσω OAuth και δώστε συγκατάθεση. |
| `429` *Too many requests. Wait before retrying.* | Το όριο ανά κλειδί (240 αιτήματα ανά λεπτό από προεπιλογή). | Μειώστε τον ρυθμό των αιτημάτων ή αυξήστε το `ContextIndex:RateLimiting:ApiRequestsPerMinute`. |
| Η σύνδεση αποτυγχάνει πριν ληφθεί οποιαδήποτε απόκριση | Η διεύθυνση είναι λανθασμένη, ο διακομιστής βρίσκεται σε τοπική λειτουργία σε άλλο σύστημα ή ένας διακομιστής μεσολάβησης εμποδίζει τη σύνδεση. | Ελέγξτε το URL σε ένα πρόγραμμα περιήγησης: `https://<host>/health`. |

Περισσότερα για τα κλειδιά, τα token και τη σύνδεση: [Προβλήματα σύνδεσης](./sign-in-problems#api-keys-and-mcp-clients-are-refused).

## Σχετικές σελίδες {#related-pages}

- [Σύνδεση πελάτη](../mcp/connect-a-client), [Απομακρυσμένο MCP](../mcp/remote-mcp)
- [Γρήγορη εκκίνηση → Συνδέστε τον πράκτορα προγραμματισμού σας](../getting-started/quick-start#7-connect-your-coding-agent-mcp)
