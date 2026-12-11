---
title: Απομακρυσμένο MCP μέσω HTTP
description: Το τελικό σημείο /mcp του web host – κλειδιά API, ο ενσωματωμένος διακομιστής εξουσιοδότησης OAuth 2.1 με ανακάλυψη, PKCE, συγκατάθεση και δυναμική καταχώριση πελατών, όρια ρυθμού, αναλυτικά στοιχεία, ρυθμίσεις και κάθε σφάλμα.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Ένας ενεργός web host του ContextIndex παρέχει MCP μέσω **Streamable HTTP** στο `/mcp`, για πράκτορες σε άλλα συστήματα, σε κοντέινερ ή για
μια ολόκληρη ομάδα. Σε κάθε αίτημα γίνεται έλεγχος ταυτότητας, εφαρμόζεται όριο ρυθμού και η πρόσβαση περιορίζεται στα έργα του χρήστη που το υποβάλλει. Αυτή η σελίδα καλύπτει τον τρόπο
ελέγχου ταυτότητας των καλούντων, τα όρια και τη σημασία κάθε σφάλματος.

## Το τελικό σημείο {#the-endpoint}

| | |
|---|---|
| Διεύθυνση | `<base URL>/mcp`, για παράδειγμα `https://contextindex.example.org/mcp`. Το <span class="ci-ui" data-key="Endpoint">Τελικό σημείο</span> στη σελίδα [Ενοποιήσεις &amp; MCP](./connect-a-client.md#remote-http-tab) εμφανίζει τη δική σας διεύθυνση. |
| Μέθοδοι | `POST` · `GET` · `DELETE` |
| Κεφαλίδες αιτήματος | `Content-Type: application/json`, `Accept: application/json, text/event-stream` και τα διαπιστευτήρια |
| Απόκριση | `text/event-stream` με ένα συμβάν `message` ανά αίτημα |
| Διακόπτης | `ContextIndex:RemoteMcp:Enabled` (προεπιλογή `true`). Όταν είναι `false`, το `/mcp` δεν υπάρχει και η σελίδα Προγραμματιστές εμφανίζει μια προειδοποίηση. |

Το βασικό URL είναι το `ContextIndex:PublicBaseUrl` όταν έχει οριστεί, διαφορετικά χρησιμοποιούνται το σχήμα και το όνομα host του αιτήματος. Πίσω από έναν αντίστροφο διακομιστή μεσολάβησης, ορίστε
το `PublicBaseUrl` (και τους έμπιστους διακομιστές μεσολάβησης), ώστε τα μεταδεδομένα OAuth και τα παραγόμενα αποσπάσματα να αναφέρουν τη δημόσια διεύθυνση· δείτε τις
[Λειτουργίες ανάπτυξης](../administration/deployment-modes.mdx).

## Ποιοι μπορούν να το καλούν {#authentication}

| Διαπιστευτήριο | Τρόπος αποστολής | Αποτέλεσμα |
|---|---|---|
| **Κλειδί API** | `Authorization: Bearer cix_…` ή `X-Api-Key: cix_…` | Η πρόσβαση ανάγνωσης του κατόχου του κλειδιού, προαιρετικά περιορισμένη στα έργα του κλειδιού |
| **Token πρόσβασης OAuth** | `Authorization: Bearer <token>` | Η πρόσβαση ανάγνωσης του συνδεδεμένου χρήστη, μετά τη συγκατάθεση |
| Συνεδρία προγράμματος περιήγησης | Το cookie συνεδρίας της διεπαφής ιστού | Η πρόσβαση ανάγνωσης του χρήστη (χρήσιμο μόνο για εργαλεία που βασίζονται σε πρόγραμμα περιήγησης και έχουν την ίδια προέλευση) |

Όλα παρέχουν πρόσβαση **μόνο για ανάγνωση** στο `/mcp`: τα ενσωματωμένα εργαλεία μόνο διαβάζουν και τα κλειδιά API και τα tokens OAuth δεν παρέχουν ποτέ δικαιώματα διαχειριστή ή υπευθύνου
διαχείρισης, ακόμη και όταν ανήκουν σε διαχειριστή. Οι αλλαγές δικαιωμάτων (παραχωρήσεις, ρόλοι, απενεργοποιημένος λογαριασμός) τίθενται σε ισχύ εντός 20
δευτερολέπτων.

Η μόνη εξαίρεση είναι το πεδίο πρόσβασης `mcp:write` (μια ρύθμιση του κλειδιού API ή ένα πεδίο OAuth στο οποίο συγκατατίθεται ο
χρήστης): επιτρέπει στα **εργαλεία MCP των πρόσθετων** που αλλάζουν δεδομένα να ενεργούν στα έργα που μπορεί να διαχειρίζεται ο χρήστης,
αφού ένας διαχειριστής ενεργοποιήσει αυτά τα εργαλεία στα [Σημεία επέκτασης](../administration/plugins.mdx#extension-points). Κάθε τέτοια
κλήση καταγράφεται στον έλεγχο.

### Κλειδιά API {#api-keys}

Τα κλειδιά API είναι τα απλούστερα διαπιστευτήρια για πράκτορες. Κάθε χρήστης δημιουργεί τα δικά του στη σελίδα
[Πρόσβαση API](../user-guide/api-access.mdx) (πλαϊνή πλοήγηση <span class="ci-ui" data-key="NavDevelopers">Προγραμματιστές</span> → <span class="ci-ui" data-key="NavApiAccess">Πρόσβαση API</span>), ή με `POST /api/v1/account/api-keys` από μια συνεδρία προγράμματος περιήγησης.

| Ιδιότητα | Κανόνας |
|---|---|
| Μορφή | `cix_` ακολουθούμενο από 43 τυχαίους χαρακτήρες (32 τυχαία byte, Base64 URL). Αποθηκεύεται μόνο ένας κατακερματισμός SHA-256. |
| Εμφάνιση | **Μία φορά**, κατά τη δημιουργία του κλειδιού. Στη συνέχεια είναι ορατό μόνο το δημόσιο πρόθεμά του (οι πρώτοι 12 χαρακτήρες). |
| Όνομα | 1 έως 100 χαρακτήρες. |
| Λήξη | 1 έως 3650 ημέρες ή ποτέ. Τα κλειδιά που έχουν λήξει απορρίπτονται. |
| Έργα | Όλα τα έργα που μπορεί να διαβάσει ο κάτοχος ή μια επιλογή από αυτά. Ο κάτοχος πρέπει να μπορεί να διαβάσει κάθε επιλεγμένο έργο. |
| Κάτοχος | Η απενεργοποίηση, το κλείδωμα ή η διαγραφή του κατόχου καθιστά το κλειδί μη χρησιμοποιήσιμο. |
| Ανάκληση | Άμεση, στη σελίδα Πρόσβαση API ή με `DELETE /api/v1/account/api-keys/{id}`· οι διαχειριστές μπορούν να ανακαλέσουν το κλειδί οποιουδήποτε χρήστη. |
| Τελευταία χρήση | Καταγράφεται το πολύ μία φορά κάθε 5 λεπτά· εμφανίζεται στις σελίδες Πρόσβαση API και Ενοποιήσεις &amp; MCP. |

Οι δύο μορφές κεφαλίδας είναι ισοδύναμες. Το `Authorization: Bearer` πρέπει να γράφεται ακριβώς έτσι, με το κλειδί να ξεκινά με `cix_`·
οποιαδήποτε άλλη τιμή στο `Authorization: Bearer` αντιμετωπίζεται ως token OAuth.

:::warning[Κρατήστε τα κλειδιά εκτός αποθετηρίων]

Τα αρχεία ρυθμίσεων όπως τα `.mcp.json` ή `.cursor/mcp.json` συχνά περιλαμβάνονται σε commit. Αναφερθείτε στο κλειδί μέσω μιας μεταβλητής περιβάλλοντος
(`${CONTEXTINDEX_API_KEY}` στο Claude Code, `${input:…}` στο VS Code) ή διατηρήστε το αρχείο εκτός του αποθετηρίου. Ένα κλειδί που έχει διαρρεύσει ανακαλείται
στη σελίδα Πρόσβαση API· δεν χρειάζεται να αλλάξει τίποτε άλλο.

:::

### OAuth {#oauth}

Το ContextIndex περιλαμβάνει έναν **διακομιστή εξουσιοδότησης OAuth 2.1** (OpenIddict) που ακολουθεί την προδιαγραφή εξουσιοδότησης MCP. Οι πελάτες
που υποστηρίζουν MCP OAuth (Claude Code, VS Code και άλλοι) χρειάζονται μόνο το URL: ανακαλύπτουν τον διακομιστή, συνδέουν τον χρήστη μέσω του
προγράμματος περιήγησης και ανανεώνουν μόνοι τους τα tokens τους. Κανένα κλειδί δεν αντιγράφεται με μη αυτόματο τρόπο. Ο διακομιστής είναι ενεργοποιημένος από προεπιλογή (`ContextIndex:OAuth:Enabled`).

#### Πώς συνδέεται ένας πελάτης {#oauth-flow}

1. Ο πελάτης καλεί το `/mcp` χωρίς token και λαμβάνει `401` με
   `WWW-Authenticate: Bearer resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.
2. Διαβάζει τα **μεταδεδομένα προστατευμένου πόρου** (RFC 9728) σε αυτή τη διεύθυνση (παρέχονται επίσης στο
   `/.well-known/oauth-protected-resource`):

   ```json
   {
     "resource": "https://contextindex.example.org/mcp",
     "authorization_servers": ["https://contextindex.example.org/"],
     "bearer_methods_supported": ["header"],
     "scopes_supported": ["contextindex.read", "mcp:write"],
     "resource_name": "ContextIndex",
     "resource_documentation": "https://contextindex.example.org/developers"
   }
   ```

3. Διαβάζει τα **μεταδεδομένα διακομιστή εξουσιοδότησης** στο `/.well-known/oauth-authorization-server` (ή στο
   `/.well-known/openid-configuration`): τον εκδότη, τα τελικά σημεία, το `code_challenge_methods_supported: ["S256"]`, τα πεδία πρόσβασης και, όταν είναι ενεργή η δυναμική
   καταχώριση, το `registration_endpoint`. Κάθε πελάτης είναι δημόσιος (PKCE, χωρίς μυστικό), επομένως τα `token_endpoint_auth_methods_supported`
   και `revocation_endpoint_auth_methods_supported` περιλαμβάνουν μόνο το `none`.
4. Καταχωρίζεται, αν δεν διαθέτει ακόμη Client ID και είναι ενεργή η [δυναμική καταχώριση](#dynamic-client-registration).
5. Ανοίγει το πρόγραμμα περιήγησης στο `/connect/authorize` με τη **ροή κωδικού εξουσιοδότησης και PKCE** (μόνο `S256`), τα πεδία πρόσβασης και
   το `resource=<base URL>/mcp` (RFC 8707).
6. Ο χρήστης συνδέεται στο ContextIndex (με τοπικό λογαριασμό ή εταιρική ενιαία σύνδεση) και απαντά στη [σελίδα συγκατάθεσης](#consent).
7. Ο πελάτης εξαργυρώνει τον κωδικό στο `/connect/token` και λαμβάνει ένα token πρόσβασης και, με το `offline_access`, ένα token ανανέωσης.
8. Καλεί το `/mcp` με `Authorization: Bearer <access token>`.

#### Τελικά σημεία {#oauth-endpoints}

| Τελικό σημείο | Σκοπός |
|---|---|
| `/.well-known/oauth-protected-resource/mcp`, `/.well-known/oauth-protected-resource` | Μεταδεδομένα προστατευμένου πόρου (RFC 9728) |
| `/.well-known/oauth-authorization-server`, `/.well-known/openid-configuration` | Μεταδεδομένα διακομιστή εξουσιοδότησης |
| `/.well-known/jwks` | Δημόσια κλειδιά υπογραφής |
| `/connect/authorize` | Εξουσιοδότηση (GET ή POST)· συνδέει τον χρήστη και εμφανίζει τη σελίδα συγκατάθεσης |
| `/connect/token` | Τελικό σημείο token: μόνο τύποι παραχώρησης `authorization_code` και `refresh_token` |
| `/connect/revoke` | Ανάκληση token (RFC 7009) |
| `/connect/register` | Δυναμική καταχώριση πελατών (RFC 7591)· επιστρέφει `404` αν δεν έχει ενεργοποιηθεί |

#### Πεδία πρόσβασης {#scopes}

| Πεδίο πρόσβασης | Εμφάνιση στη σελίδα συγκατάθεσης | Σημασία |
|---|---|---|
| `contextindex.read` | <span class="ci-ui" data-key="OAuthScopeRead">αναζήτηση και ανάγνωση της γνώσης των έργων σας</span> | Το πεδίο ανάγνωσης. Παραχωρείται πάντα, ακόμη και όταν ο πελάτης δεν το ζητά. Απαιτείται σε κάθε token. |
| `mcp:write` | <span class="ci-ui" data-key="OAuthScopeMcpWrite">αλλαγή δεδομένων στα έργα που διαχειρίζεστε μέσω εργαλείων MCP πρόσθετων</span> | Μόνο όταν ζητηθεί και εγκριθεί. Μόνο στο `/mcp`, για εργαλεία MCP πρόσθετων που αλλάζουν δεδομένα· το HTTP API παραμένει μόνο για ανάγνωση. |
| `openid` | <span class="ci-ui" data-key="OAuthScopeOpenId">επιβεβαίωση της ταυτότητάς σας</span> | Σύνδεση μέσω OpenID Connect |
| `profile` | <span class="ci-ui" data-key="OAuthScopeProfile">το όνομα χρήστη σας</span> | Το όνομα χρήστη στο token ταυτότητας |
| `offline_access` | <span class="ci-ui" data-key="OAuthScopeOffline">διατήρηση της σύνδεσης μέχρι την ανάκληση (refresh tokens)</span> | Εκδίδει ένα token ανανέωσης |

Τα υπόλοιπα πεδία πρόσβασης που ζητούνται αγνοούνται. Και οι πελάτες που καταχωρίστηκαν πριν υπάρξει το `mcp:write` μπορούν να το ζητήσουν: το ContextIndex προσθέτει το πεδίο
σε κάθε πελάτη κατά την εκκίνηση (καταγράφεται ως `oauth.client-updated`)· ο χρήστης αποφασίζει πάντα στη σελίδα συγκατάθεσης.

#### Η σελίδα συγκατάθεσης {#consent}

Μετά τη σύνδεση, ο χρήστης βλέπει τη σελίδα <span class="ci-ui" data-key="OAuthConsentTitle">Εξουσιοδότηση εφαρμογής</span>:

- <span class="ci-ui">Η εφαρμογή &lt;client name&gt; ζητά πρόσβαση στο ContextIndex ως &lt;user&gt;.</span>
- <span class="ci-ui">Client ID &lt;id&gt;· θα επιστρέψετε στη διεύθυνση &lt;address&gt;.</span>: ελέγξτε ότι η διεύθυνση είναι αυτή του
  εργαλείου σας (για έναν τοπικό πράκτορα, `http://127.0.0.1:…` ή `http://localhost:…`).
- Για πελάτες που καταχωρίστηκαν μόνοι τους, μια προειδοποίηση: <span class="ci-ui" data-key="OAuthConsentDynamicWarning">Αυτή η εφαρμογή καταχωρίστηκε μόνη της και δεν έχει ελεγχθεί από διαχειριστή. Συνεχίστε μόνο αν ξεκινήσατε εσείς αυτήν τη σύνδεση.</span>
- Τα ζητούμενα πεδία πρόσβασης με τη σημασία τους (παραπάνω πίνακας).
- <span class="ci-ui" data-key="OAuthConsentReadOnly">Η πρόσβαση είναι μόνο για ανάγνωση: η εφαρμογή μπορεί να αναζητά και να διαβάζει τα έργα στα οποία έχετε πρόσβαση, αλλά δεν μπορεί ποτέ να αλλάξει
  δεδομένα ή να διαχειριστεί το ContextIndex. Η πρόσβαση λήγει όταν αλλάξετε τον κωδικό πρόσβασής σας ή όταν ένας διαχειριστής αφαιρέσει την εφαρμογή.</span>
  Όταν ο πελάτης ζητά `mcp:write`, τη θέση του παίρνει μια προειδοποίηση: <span class="ci-ui" data-key="OAuthConsentMcpWrite">Η εφαρμογή ζητά επίσης να αλλάζει
  δεδομένα: τα εργαλεία MCP των πρόσθετων μπορούν να δημιουργούν, να αλλάζουν ή να διαγράφουν περιεχόμενο εκ μέρους σας στα έργα που
  μπορείτε να διαχειρίζεστε. Κάθε κλήση καταγράφεται στο αρχείο ελέγχου. Εγκρίνετε μόνο εφαρμογές που εμπιστεύεστε.</span>
- Τα κουμπιά <span class="ci-ui" data-key="OAuthConsentDeny">Άρνηση</span> και <span class="ci-ui" data-key="OAuthConsentApprove">Να επιτραπεί πρόσβαση μόνο για ανάγνωση</span> (με `mcp:write`: <span class="ci-ui" data-key="OAuthConsentApproveWrite">Να επιτραπεί η πρόσβαση</span>).

Η απόφαση αποθηκεύεται ανά χρήστη, πελάτη και πεδία πρόσβασης: στην επόμενη σύνδεση του ίδιου πελάτη η σελίδα παραλείπεται, εκτός αν ο πελάτης
ζητήσει πεδίο που δεν έχει εγκριθεί ακόμη (όπως το `mcp:write`), ζητήσει ξανά τη σελίδα (`prompt=consent`) ή έχει καταχωριστεί μόνος του (οι πελάτες που καταχωρίστηκαν μόνοι τους ζητούν πάντα συγκατάθεση). Η επιλογή <span class="ci-ui" data-key="OAuthConsentDeny">Άρνηση</span> επιστρέφει το
σφάλμα OAuth `access_denied` στον πελάτη. Όταν το αίτημα είναι εσφαλμένο ή ο πελάτης είναι άγνωστος, η σελίδα εμφανίζει
<span class="ci-msg" data-key="OAuthConsentInvalid">Αυτό το αίτημα εξουσιοδότησης δεν είναι έγκυρο ή η εφαρμογή δεν είναι καταχωρισμένη.</span>

#### Tokens {#tokens}

| | Διάρκεια ισχύος | Ρύθμιση |
|---|---|---|
| Κωδικός εξουσιοδότησης | 2 λεπτά | – |
| Token πρόσβασης | 60 λεπτά | `ContextIndex:OAuth:AccessTokenLifetimeMinutes` (5–1440) |
| Token ανανέωσης | 14 ημέρες, ανανεώνεται σε κάθε χρήση | `ContextIndex:OAuth:RefreshTokenLifetimeDays` (1–365) |

- Τα tokens πρόσβασης είναι **δεσμευμένα στον πόρο** `<base URL>/mcp` (το κοινό για το οποίο προορίζονται) και περιλαμβάνουν το `contextindex.read`. Λειτουργούν στο `/mcp`
  και στα τελικά σημεία ανάγνωσης του [HTTP API](../http-api/authentication.md), ποτέ σε τελικά σημεία διαχείρισης ή διοίκησης.
- Σε κάθε αίτημα ελέγχεται ξανά ο χρήστης. **Η απενεργοποίηση, το κλείδωμα ή η διαγραφή του λογαριασμού, η αλλαγή κωδικού πρόσβασης ή η αλλαγή ρόλου** ακυρώνει ταυτόχρονα όλα
  τα tokens και τα tokens ανανέωσης του χρήστη (το token περιλαμβάνει ένα αποτύπωμα της σφραγίδας ασφαλείας του λογαριασμού).
- **Η διαγραφή του πελάτη** στην ενότητα <span class="ci-ui" data-key="OAuthClients">Πελάτες OAuth</span> ανακαλεί τις συγκαταθέσεις του και όλα τα tokens του.
- Οι πελάτες μπορούν να ανακαλούν τα δικά τους tokens στο `/connect/revoke`.
- Τα tokens υπογράφονται και κρυπτογραφούνται με κλειδιά RSA που το ContextIndex δημιουργεί μία φορά και αποθηκεύει στο `<data directory>/keys/oauth-*.key`,
  κρυπτογραφημένα με ASP.NET Core Data Protection. Οι υπεύθυνοι λειτουργίας μπορούν να παρέχουν πιστοποιητικά PKCS#12 αντί αυτών (`ContextIndex:OAuth:SigningCertificatePath`,
  `EncryptionCertificatePath` και τους κωδικούς πρόσβασής τους).

#### Καταχωρισμένοι πελάτες {#registered-clients}

Ένας διαχειριστής καταχωρίζει πελάτες OAuth στην ενότητα <span class="ci-ui" data-key="NavDevelopers">Προγραμματιστές</span> → <span class="ci-ui" data-key="OAuthClients">Πελάτες OAuth</span>
(`/admin/oauth-clients`, δείτε [Πελάτες OAuth](../administration/oauth-clients.mdx)) ή με `POST /api/v1/admin/oauth-clients`. Οι πελάτες
είναι **δημόσιοι** (χωρίς μυστικό), πρέπει να χρησιμοποιούν PKCE και μπορούν να χρησιμοποιούν μόνο τους τύπους παραχώρησης κωδικού εξουσιοδότησης και token ανανέωσης.

| Πεδίο | Κανόνας και μήνυμα |
|---|---|
| Client ID | Προαιρετικό· όταν είναι κενό, δημιουργείται ως `mcp-` συν 20 δεκαεξαδικούς χαρακτήρες. <span class="ci-msg">The client ID must be 3-100 characters (letters, digits, '.', '_', ':', '-').</span> Διπλότυπο: <span class="ci-msg">An OAuth client with ID '…' already exists.</span> |
| Εμφανιζόμενο όνομα | <span class="ci-msg">A display name of 1-100 characters is required.</span> Εμφανίζεται στη σελίδα συγκατάθεσης. |
| URI ανακατεύθυνσης | 1 έως 10 (<span class="ci-msg">At least one redirect URI is required.</span>, <span class="ci-msg">At most 10 redirect URIs are allowed.</span>). Κάθε URI πρέπει να είναι απόλυτο (<span class="ci-msg">'…' is not an absolute URI.</span>), χωρίς τμήμα αναφοράς ή στοιχεία χρήστη (<span class="ci-msg">'…' must not contain a fragment or user info.</span>), και να χρησιμοποιεί `https`, `http://127.0.0.1`, `http://[::1]`, `http://localhost` ή ένα σχήμα ιδιωτικής χρήσης με αντίστροφη ονομασία τομέα, όπως `com.example.app:/oauth` (διαφορετικά <span class="ci-msg">'…' is not allowed: use https, http://127.0.0.1, http://[::1] or http://localhost, or a reverse-domain private-use scheme.</span>). |

:::tip[URI ανακατεύθυνσης loopback χωρίς θύρα]

Οι πράκτορες γραμμής εντολών ακούν σε μια τυχαία τοπική θύρα για την ανακατεύθυνση. Καταχωρίστε τη διεύθυνση loopback **χωρίς θύρα**, για παράδειγμα
`http://127.0.0.1/callback` ή `http://localhost/callback`: ένα τέτοιο URI δέχεται οποιαδήποτε θύρα (RFC 8252). Δώστε στον πράκτορα το Client ID αν
δεν μπορεί να καταχωριστεί μόνος του.

:::

#### Δυναμική εγγραφή πελατών {#dynamic-client-registration}

Πολλοί πελάτες MCP εγγράφονται μόνοι τους (RFC 7591) αντί να ζητούν ένα αναγνωριστικό πελάτη. Αυτή η δυνατότητα είναι **απενεργοποιημένη από προεπιλογή**: οι διαχειριστές εγγράφουν
τους πελάτες ρητά. Ενεργοποιήστε την με `ContextIndex:RemoteMcp:AllowDynamicClientRegistration=true`. Στη συνέχεια:

- Το `POST /connect/register` δέχεται ένα έγγραφο μεταδεδομένων πελάτη σε JSON και απαντά με `201` και τα `client_id`, `client_id_issued_at`,
  `client_name`, `redirect_uris`, `grant_types`, `response_types`, `token_endpoint_auth_method: "none"` και `scope`·
- γίνονται δεκτοί μόνο δημόσιοι πελάτες (`token_endpoint_auth_method` με τιμή `none` ή χωρίς το πεδίο), οι παραχωρήσεις `authorization_code` και `refresh_token`, ο
  τύπος απόκρισης `code` και URI ανακατεύθυνσης loopback ή HTTPS (χωρίς σχήματα ιδιωτικής χρήσης)· το προεπιλεγμένο όνομα είναι `MCP client`
  και περικόπτεται στους 100 χαρακτήρες·
- οι εγγραφές περιορίζονται ανά διεύθυνση πελάτη όπως οι συνδέσεις (10 ανά 5 λεπτά από προεπιλογή), καταγράφονται στο αρχείο ελέγχου, επισημαίνονται ως αυτοεγγεγραμμένες στη
  λίστα πελατών και η σελίδα συγκατάθεσής τους εμφανίζει πάντα την προειδοποίηση.

Τα σφάλματα είναι έγγραφα σφάλματος OAuth με κατάσταση `400`:

| `error` | `error_description` |
|---|---|
| `invalid_client_metadata` | <span class="ci-msg">The request body must be a JSON client metadata document.</span> · <span class="ci-msg">Client metadata is required.</span> · <span class="ci-msg">Only public clients (token_endpoint_auth_method=none) can be registered.</span> · <span class="ci-msg">Only the authorization_code and refresh_token grant types are supported.</span> · <span class="ci-msg">Only the code response type is supported.</span> |
| `invalid_redirect_uri` | Τα μηνύματα URI ανακατεύθυνσης του παραπάνω πίνακα |

#### Απαιτήσεις των τελικών σημείων OAuth {#oauth-requirements}

- **HTTPS.** Τα `/connect/*` και `/.well-known/*` απαντούν μέσω απλού HTTP μόνο σε πελάτες loopback (τοπική λειτουργία, συστήματα προγραμματιστών) ή όταν
  `ContextIndex:AllowInsecureHttp=true` (το TLS τερματίζεται σε αντίστροφο διακομιστή μεσολάβησης). Διαφορετικά: `400` με
  `{"error":"invalid_request","error_description":"HTTPS is required."}`.
- **Σταθερή δημόσια διεύθυνση στην κεντρική λειτουργία.** Στην κεντρική λειτουργία, χωρίς `ContextIndex:PublicBaseUrl` και χωρίς ρητό
  `AllowedHosts`, ο εκδότης θα προερχόταν από την κεφαλίδα `Host` που επιλέγει οποιοσδήποτε πελάτης. Τα τελικά σημεία OAuth απαντούν τότε με `503` και
  `temporarily_unavailable` και <span class="ci-msg">The OAuth authorization server is unavailable: in central mode its issuer and
  resource must not be taken from the request's Host header. Configure ContextIndex:PublicBaseUrl (or explicit AllowedHosts) and
  restart the server.</span> Το ίδιο κείμενο καταγράφεται ως προειδοποίηση κατά την εκκίνηση.

## Όρια ρυθμού {#rate-limits}

| Τι | Όριο | Διαμέριση | Ρυθμίσεις |
|---|---|---|---|
| `/mcp` και HTTP API | Κάδος token: αναπληρώνεται με 240 αιτήματα ανά λεπτό, επιτρέπει αιχμές έως 240 αιτημάτων (ενός ολόκληρου λεπτού), έως 20 αιτήματα αναμένουν σε ουρά | Κλειδί API, διαφορετικά χρήστης, διαφορετικά διεύθυνση πελάτη | `ContextIndex:RemoteMcp:RequestsPerMinute` ή `ContextIndex:RateLimiting:ApiRequestsPerMinute`, `ApiBurst` (προεπιλογή: τα αιτήματα ανά λεπτό), `ApiQueueLimit` (20) |
| `/connect/authorize`, `/connect/token`, `/connect/revoke` | 60 ανά λεπτό | Διεύθυνση πελάτη | – |
| `/connect/register` (και σύνδεση) | 10 ανά 5 λεπτά | Διεύθυνση πελάτη | `ContextIndex:RateLimiting:AuthPermitLimit`, `AuthWindow` |

Ένα απορριφθέν αίτημα λαμβάνει `429 Too Many Requests` με `Retry-After` (δευτερόλεπτα) και ένα έγγραφο προβλήματος: τίτλος
<span class="ci-msg">Too many requests</span>, λεπτομέρεια <span class="ci-msg">Too many requests. Wait before retrying.</span> Ο τοπικός
διακομιστής stdio δεν έχει όριο ρυθμού. Ανατρέξτε στη σελίδα [Διαχείριση εκδόσεων και όρια](../http-api/versioning.md) για την πλευρά του HTTP API.

## Αναλυτικά στοιχεία {#analytics}

Κάθε κλήση εργαλείου, και στους δύο τρόπους μεταφοράς, καταγράφεται για τα [Αναλυτικά στοιχεία MCP](../user-guide/mcp-analytics.mdx): όνομα εργαλείου, μεταφορά (`http` ή
`stdio`), έκβαση (επιτυχία, σφάλμα, ακύρωση), διάρκεια, μεγέθη ορισμάτων και αποτελέσματος και εκτιμώμενος αριθμός token του αποτελέσματος
(χαρακτήρες ÷ 4), καθώς και το έργο όταν η κλήση κατονομάζει ακριβώς ένα. Ο καλών αναγνωρίζεται μόνο από το διαπιστευτήριο που χρησιμοποιήθηκε για τον έλεγχο ταυτότητας:
αναγνωριστικό χρήστη, **αναγνωριστικό** κλειδιού API, Id πελάτη OAuth και μέθοδος ελέγχου ταυτότητας. **Τα ορίσματα και τα αποτελέσματα δεν αποθηκεύονται ποτέ.**

Το όνομα `clientInfo` που δηλώνει ένας πελάτης για τον εαυτό του διατηρείται ως μη έμπιστη ετικέτα όσο είναι ενεργή η επιλογή <span class="ci-ui" data-key="StoreMcpClientLabels">Αποθήκευση ετικετών πελατών
MCP</span> (Ρυθμίσεις παρακολούθησης· εκτυπώσιμοι χαρακτήρες ASCII, έως 64 χαρακτήρες). Τα Απορριφθέντα αιτήματα MCP (401/403) προκαλούν προειδοποιητική
ειδοποίηση όταν υπάρχουν τουλάχιστον 20 σε 15 λεπτά (`mcpAuthFailureWarningCount`).

## Πελάτες HTTP με σενάρια {#scripted-clients}

Οι πελάτες MCP, όπως το Claude Code και το VS Code, αρχικοποιούν μόνοι τους τη συνεδρία τους. Ένα σενάριο ή ένα μικρό πρόγραμμα που καλεί
απευθείας το `/mcp` πρέπει να κάνει το ίδιο. Για πελάτες που αρχικοποιούνται, το `/mcp` λειτουργεί με συνεδρίες: ένα αίτημα που φέρει την
κεφαλίδα `MCP-Protocol-Version` χωρίς έγκυρο `Mcp-Session-Id` λαμβάνει `400`, επειδή μόνο ένα αίτημα `initialize` μπορεί να ανοίξει συνεδρία.

1. **Στείλτε πρώτα `initialize`.** Μην στείλετε `Mcp-Session-Id` μαζί του. Η απάντηση περιέχει μια κεφαλίδα `Mcp-Session-Id`: κρατήστε την τιμή της.
2. **Στείλτε `notifications/initialized`** με την κεφαλίδα συνεδρίας και μετά τα αιτήματά σας.
3. **Στείλτε `Mcp-Session-Id` και `MCP-Protocol-Version` σε κάθε επόμενο αίτημα.** Χρησιμοποιήστε την έκδοση πρωτοκόλλου που στείλατε στο `initialize`.
4. **Με `404`, η συνεδρία έχει λήξει** (ή ο διακομιστής επανεκκινήθηκε): εκτελέστε ξανά το `initialize` και χρησιμοποιήστε το νέο αναγνωριστικό συνεδρίας.

Ένα αίτημα χωρίς `MCP-Protocol-Version` και χωρίς συνεδρία γίνεται δεκτό για τις κλήσεις `tools/list`, `tools/call` και `ping`, οπότε το
`curl` μιας γραμμής από το [Σύνδεση πράκτορα προγραμματισμού](./connect-a-client.md) εξακολουθεί να λειτουργεί. Τα σενάρια που στέλνουν την κεφαλίδα πρέπει να αρχικοποιούνται.

```bash
# 1. Initialize; the Mcp-Session-Id header of the response identifies the session
curl -s -D headers.txt https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"my-script","version":"1.0"}}}'
SESSION=$(grep -i '^mcp-session-id:' headers.txt | cut -d' ' -f2 | tr -d '\r')

# 2. Confirm the initialization, then call a tool with the session header
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","method":"notifications/initialized"}'
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":2,"method":"tools/list"}'
```

```python
import requests

URL = "https://contextindex.example.org/mcp"
PROTOCOL = "2025-06-18"
HEADERS = {
    "Authorization": "Bearer cix_YOUR_API_KEY",
    "Content-Type": "application/json",
    "Accept": "application/json, text/event-stream",
}

def post(payload, session=None):
    headers = dict(HEADERS)
    if session:
        headers["Mcp-Session-Id"] = session
        headers["MCP-Protocol-Version"] = PROTOCOL
    response = requests.post(URL, headers=headers, json=payload, timeout=30)
    response.raise_for_status()  # 400 and 404 raise here; see the table below
    return response

init = post({"jsonrpc": "2.0", "id": 1, "method": "initialize",
              "params": {"protocolVersion": PROTOCOL, "capabilities": {},
                         "clientInfo": {"name": "my-script", "version": "1.0"}}})
session = init.headers["Mcp-Session-Id"]
post({"jsonrpc": "2.0", "method": "notifications/initialized"}, session)
print(post({"jsonrpc": "2.0", "id": 2, "method": "tools/list"}, session).text)  # an event stream
```

Η απάντηση είναι ροή συμβάντων, όπως περιγράφεται στο [Σύνδεση πράκτορα προγραμματισμού](./connect-a-client.md). Κλείστε μια συνεδρία
που δεν χρειάζεστε πια με `DELETE /mcp` και την κεφαλίδα `Mcp-Session-Id`.

## Σφάλματα {#errors}

Τα προβλήματα με το ίδιο το αίτημα εκφράζονται ως καταστάσεις HTTP· τα προβλήματα μέσα σε μια κλήση εργαλείου είναι **αποτελέσματα εργαλείου** με `isError: true` (ανατρέξτε στην
[αναφορά εργαλείων](./tools.md#errors)).

| Κατάσταση | Πότε | Τι να κάνετε |
|---|---|---|
| `401` με `WWW-Authenticate: Bearer resource_metadata="…"` | Δεν υπάρχουν διαπιστευτήρια | Στείλτε ένα κλειδί API ή αφήστε τον πελάτη να εκτελέσει τη ροή OAuth. |
| `401` με `error="invalid_token"`, `error_description="The access token is invalid, expired or revoked."` | Ένα Token OAuth που έχει λήξει, έχει ανακληθεί, έχει εκδοθεί για άλλον πόρο, δεν διαθέτει `contextindex.read` ή του οποίου ο χρήστης έχει αλλάξει | Ο πελάτης ανανεώνει το token ή συνδέεται ξανά. |
| `401` με `WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."` | Άγνωστο, ληγμένο ή ανακληθέν κλειδί API ή ο κάτοχος του κλειδιού είναι απενεργοποιημένος | Δημιουργήστε ένα νέο κλειδί. |
| `404` | `RemoteMcp:Enabled=false` ή ένας διακομιστής μεσολάβησης δεν προωθεί το `/mcp` | Ενεργοποιήστε το ή διορθώστε τον διακομιστή μεσολάβησης. |
| `400` με το κείμενο `Bad Request: A new session can only be created by an initialize request.` | Αίτημα με `MCP-Protocol-Version` χωρίς έγκυρο `Mcp-Session-Id`, όπως αυτό ενός σεναρίου που δεν αρχικοποιήθηκε | Στείλτε πρώτα `initialize`· δείτε [Πελάτες HTTP με σενάρια](#scripted-clients). |
| `404` αφού έχει εκδοθεί συνεδρία | Η συνεδρία έληξε ή ο διακομιστής επανεκκινήθηκε | Αρχικοποιήστε ξανά· δείτε [Πελάτες HTTP με σενάρια](#scripted-clients). |
| `406` | Από την κεφαλίδα `Accept` λείπει το `application/json` ή το `text/event-stream` | Στείλτε και τα δύο. |
| `429` | Όριο ρυθμού | Περιμένετε `Retry-After` δευτερόλεπτα. |
| `400` / `503` στο `/connect/*` | Απαίτηση HTTPS ή `PublicBaseUrl` | Ανατρέξτε στις [Απαιτήσεις των τελικών σημείων OAuth](#oauth-requirements). |

## Διαμόρφωση {#configuration}

| Κλειδί | Προεπιλογή | Αποτέλεσμα |
|---|---|---|
| `ContextIndex:RemoteMcp:Enabled` | `true` | Εξυπηρέτηση του `/mcp`. |
| `ContextIndex:RemoteMcp:RequestsPerMinute` | `240` | Ρυθμός του κάδου token για API και MCP. |
| `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` | `false` | Επιτρέπεται η αυτοεγγραφή κατά RFC 7591 στο `/connect/register`. |
| `ContextIndex:OAuth:Enabled` | `true` | Ο ενσωματωμένος διακομιστής εξουσιοδότησης και τα tokens OAuth στο `/mcp` και στο API ανάγνωσης. |
| `ContextIndex:OAuth:AccessTokenLifetimeMinutes` | `60` | 5–1440. |
| `ContextIndex:OAuth:RefreshTokenLifetimeDays` | `14` | 1–365. |
| `ContextIndex:OAuth:SigningCertificatePath` / `…Password`, `EncryptionCertificatePath` / `…Password` | – | Πιστοποιητικά PKCS#12 αντί για τα παραγόμενα κλειδιά. |
| `ContextIndex:PublicBaseUrl` | – | Δημόσια διεύθυνση· καθορίζει σταθερά τον εκδότη και τον πόρο `<PublicBaseUrl>/mcp`. Απαιτείται για το OAuth στην κεντρική λειτουργία, εκτός αν έχει οριστεί ρητά το `AllowedHosts`. |
| `ContextIndex:AllowInsecureHttp` | `false` | Αποδοχή απλού HTTP στα τελικά σημεία OAuth (TLS σε διακομιστή μεσολάβησης). |

Στις μεταβλητές περιβάλλοντος, το `:` γίνεται `__` (για παράδειγμα `ContextIndex__RemoteMcp__AllowDynamicClientRegistration=true`). Όλα τα κλειδιά:
[Αναφορά διαμόρφωσης](../administration/configuration-reference.mdx).

## Σχετικές σελίδες {#related-pages}

- [Σύνδεση ενός πράκτορα προγραμματισμού](./connect-a-client.md).
- [Αναφορά εργαλείων](./tools.md).
- [Πρόσβαση API](../user-guide/api-access.mdx) και [Πελάτες OAuth](../administration/oauth-clients.mdx).
- [Έλεγχος ταυτότητας HTTP API](../http-api/authentication.md).
- [Ενίσχυση ασφάλειας](../administration/security-hardening.md).
