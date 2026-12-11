---
title: Σύνδεση πράκτορα προγραμματισμού
description: Η σελίδα Ενοποιήσεις & MCP και έτοιμες προς αντιγραφή ρυθμίσεις MCP για Claude Code, Claude Desktop, Codex CLI, VS Code με GitHub Copilot, Cursor και άλλους πελάτες, τοπικά (stdio) και απομακρυσμένα (HTTP), και πώς να δοκιμάσετε τη σύνδεση.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Αυτή η σελίδα δείχνει πώς να συνδέσετε έναν πελάτη MCP στο ContextIndex. Η διεπαφή ιστού δημιουργεί τις ρυθμίσεις για εσάς στη
σελίδα **Ενοποιήσεις & MCP**, συμπληρωμένες με τη διεύθυνση και τον κατάλογο δεδομένων της εγκατάστασής σας· αυτή η σελίδα εξηγεί εκείνη τη σελίδα
και παρέχει τα ίδια αποσπάσματα για κάθε πελάτη, καθώς και για πελάτες που δεν παρατίθενται εκεί.

Πριν ξεκινήσετε, επιλέξτε μεταξύ **τοπικής σύνδεσης (stdio)** και **απομακρυσμένης σύνδεσης (HTTP)**· η σελίδα [MCP](./index.md#local-or-remote) τις συγκρίνει.

## Η σελίδα Ενοποιήσεις & MCP {#the-integrations-mcp-page}

Ανοίξτε την από την πλαϊνή πλοήγηση στην ενότητα <span class="ci-ui" data-key="NavDevelopers">Προγραμματιστές</span> → <span class="ci-ui" data-key="NavIntegrations">Ενοποιήσεις &amp; MCP</span>
(διεύθυνση `/developers`). Κάθε συνδεδεμένος χρήστης μπορεί να την ανοίξει. Ο τίτλος της είναι <span class="ci-ui" data-key="ConnectAgentsTitle">Συνδέστε τους πράκτορες προγραμματισμού σας</span>.

| Τμήμα | Τι εμφανίζει |
|---|---|
| Σήμανση <span class="ci-ui" data-key="AllToolsReadOnly">Όλα τα εργαλεία είναι μόνο για ανάγνωση για τα αποθετήριά σας</span> | Εμφανίζεται όταν κάθε εργαλείο της λίστας φέρει την επισήμανση μόνο για ανάγνωση: πάντα για τα ενσωματωμένα εργαλεία· κρύβεται όσο ένα ενεργοποιημένο πρόσθετο παρέχει ένα εργαλείο που αλλάζει δεδομένα. |
| Καρτέλες <span class="ci-ui" data-key="LocalStdioTab">Τοπικά · stdio</span> και <span class="ci-ui" data-key="RemoteHttpTab">Απομακρυσμένα · HTTP</span> | Οι δύο τρόποι μεταφοράς, καθένας με τρία αριθμημένα βήματα. |
| <span class="ci-ui" data-key="Client">Πελάτης</span> | Επιλέγει τον πελάτη του οποίου οι ρυθμίσεις εμφανίζονται στα βήματα. Τοπικά: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui" data-key="AnyMcpClientJson">Οποιοσδήποτε πελάτης MCP (JSON)</span>, <span class="ci-ui" data-key="FromSource">Από τον πηγαίο κώδικα (dotnet run)</span>. Απομακρυσμένα: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui">VS Code</span>, <span class="ci-ui">Cursor</span>. |
| <span class="ci-ui" data-key="YourCredentials">Τα διαπιστευτήριά σας</span> | Τα ενεργά κλειδιά API σας (έως πέντε, με τα πιο πρόσφατα χρησιμοποιημένα πρώτα), με όνομα, δημόσιο πρόθεμα, πεδίο εφαρμογής έργων και τελευταία χρήση· σύνδεσμοι προς τη <span class="ci-ui" data-key="ManageApiKeys">Διαχείριση κλειδιών API</span> και, για διαχειριστές, τους <span class="ci-ui" data-key="OAuthClients">Πελάτες OAuth</span>. Οι μυστικές τιμές δεν εμφανίζονται ποτέ εδώ. |
| <span class="ci-ui" data-key="AuditChannelApi">HTTP API</span> | Η <span class="ci-ui" data-key="DevApiBaseUrl">Βασική διεύθυνση URL</span> του REST API (`…/api/v1`), η <span class="ci-ui" data-key="DevApiDocsUrl">Διαδραστική τεκμηρίωση</span> (`…/api/docs`) και τα κουμπιά <span class="ci-ui" data-key="NavApiDocs">Τεκμηρίωση API</span> και <span class="ci-ui">OpenAPI (JSON)</span>. |
| <span class="ci-ui" data-key="McpTools">Εργαλεία MCP</span> | Κάθε εργαλείο που καταχωρίζει ο διακομιστής, με σύντομη περιγραφή και τη σήμανση <span class="ci-ui" data-key="ReadOnly">μόνο για ανάγνωση</span>, και στη συνέχεια οι οδηγίες του διακομιστή. Η λίστα διαβάζεται από τον ίδιο τον διακομιστή, οπότε αντιστοιχεί πάντα σε ό,τι βλέπουν οι πράκτορες. |
| <span class="ci-ui" data-key="HttpApiExamples">Παραδείγματα HTTP API</span> | Παραδείγματα `curl` και C# για αναζήτηση, ένα έγγραφο και ανάλυση επιπτώσεων. |

Κάθε απόσπασμα διαθέτει κουμπί αντιγραφής. Οι διευθύνσεις χρησιμοποιούν το `ContextIndex:PublicBaseUrl` όταν έχει οριστεί, διαφορετικά τη διεύθυνση με την οποία ανοίξατε τη
σελίδα: ανοίξτε τη σελίδα μέσω του URL που θα χρησιμοποιούν οι πράκτορές σας (όχι μέσω `localhost` σε διακομιστή).

### Τοπικά · stdio {#local-stdio-tab}

<span class="ci-ui" data-key="LocalMcpHint">Εκτελεί το ContextIndex ως διακομιστή MCP stdio σε αυτόν τον υπολογιστή. Δεν απαιτείται πρόσβαση στο δίκτυο ούτε κλειδί API.</span>

1. **<span class="ci-ui" data-key="StepUseCli">Χρήση του ContextIndex CLI</span>**: <span class="ci-ui" data-key="StepUseCliHint">Ο διακομιστής MCP εκτελείται ως εντολή "mcp" του CLI, στον υπολογιστή όπου εκτελείται ο πράκτοράς σας.</span> Το μπλοκ κώδικα <span class="ci-ui" data-key="CliLocation">ContextIndex CLI σε αυτόν τον διακομιστή</span> εμφανίζει την
   πλήρη διαδρομή του `contextindex(.exe)` όταν το CLI έχει εγκατασταθεί μαζί με τον web host (δίπλα του, στον υποφάκελό του `cli/` ή στον φάκελο `cli/`
   δίπλα στο `web/` του αρχείου διανομής της έκδοσης), διαφορετικά μόνο το `contextindex` (την εντολή στο `PATH`, όπως παρέχεται από το εργαλείο .NET και την
   εικόνα κοντέινερ), με μια σημείωση που εξηγεί πώς να εγκαταστήσετε το CLI.
2. **<span class="ci-ui" data-key="StepRegisterServer">Καταχωρίστε τον διακομιστή στον πελάτη σας</span>**: οι ρυθμίσεις του επιλεγμένου πελάτη (παρακάτω).
3. **<span class="ci-ui" data-key="AiVerify">Επαλήθευση</span>**: <span class="ci-ui" data-key="StepVerifyHint">Ζητήστε από τον πράκτορά σας να εμφανίσει τα έργα του ContextIndex (get_project_information). Η κλήση εμφανίζεται στα στατιστικά αιτημάτων MCP.</span>

Κάτω από τα βήματα: <span class="ci-ui">Ο τοπικός διακομιστής διαβάζει το ευρετήριο στο &lt;κατάλογος δεδομένων&gt; (μόνο για ανάγνωση, όλα τα έργα).</span> Τα
αποσπάσματα μεταβιβάζουν αυτόν τον κατάλογο δεδομένων στον διακομιστή ως `ContextIndex__DataDirectory`, ώστε ο πράκτορας να διαβάζει το ίδιο ευρετήριο με τη διεπαφή
ιστού.

### Απομακρυσμένα · HTTP {#remote-http-tab}

<span class="ci-ui" data-key="RemoteMcpHint">Τελικό σημείο Streamable HTTP για βοηθούς AI σε άλλους υπολογιστές. Πιστοποιηθείτε με προσωπικό κλειδί API.</span>

- <span class="ci-ui" data-key="Endpoint">Τελικό σημείο</span>: η διεύθυνση MCP, `<base URL>/mcp`, με <span class="ci-ui" data-key="CopyUrl">Αντιγραφή URL</span>.
- Όταν το τελικό σημείο είναι απενεργοποιημένο, εμφανίζεται η προειδοποίηση <span class="ci-msg" data-key="RemoteMcpDisabled">Το απομακρυσμένο τελικό σημείο MCP είναι απενεργοποιημένο
  (ContextIndex:RemoteMcp:Enabled = false).</span>

1. **<span class="ci-ui" data-key="GsActionCreateApiKey">Δημιουργία κλειδιού API</span>**: <span class="ci-ui" data-key="RemoteMcpKeyHint">Αντικαταστήστε το cix_YOUR_API_KEY με ένα κλειδί από τη σελίδα κλειδιών API ή διατηρήστε το σε μεταβλητή περιβάλλοντος.</span> Το κουμπί <span class="ci-ui" data-key="CreateApiKey">Δημιουργία κλειδιού API</span> ανοίγει τη σελίδα
   [Πρόσβαση API](../user-guide/api-access.mdx). Όταν ο διακομιστής OAuth είναι ενεργοποιημένος (η προεπιλογή), ακολουθεί η υπόδειξη
   <span class="ci-ui" data-key="OAuthAlternative">Οι πελάτες που υποστηρίζουν OAuth μπορούν να συνδεθούν αντί να χρησιμοποιούν κλειδί.</span> Αρκεί ένα κλειδί με πρόσβαση <span class="ci-ui" data-key="ApiKeyAccessRead">Μόνο ανάγνωση</span>: η πρόσβαση εγγραφής και διαχείρισης δεν έχει καμία επίδραση μέσω MCP.
2. **<span class="ci-ui" data-key="StepRegisterServer">Καταχωρίστε τον διακομιστή στον πελάτη σας</span>**: οι ρυθμίσεις του επιλεγμένου πελάτη (παρακάτω).
3. **<span class="ci-ui" data-key="AiVerify">Επαλήθευση</span>**: όπως παραπάνω.

## Claude Code {#claude-code}

**Τοπικά.** Η σελίδα δημιουργεί αυτήν την εντολή (το `<data directory>` είναι ο κατάλογος δεδομένων σας· οι διαδρομές με κενά περικλείονται σε εισαγωγικά):

```bash
claude mcp add --transport stdio contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

Αν το `contextindex` δεν βρίσκεται στο `PATH`, χρησιμοποιήστε την πλήρη διαδρομή του CLI (στα αρχεία διανομής των εκδόσεων:
`<install folder>/cli/contextindex`, στα Windows `cli\contextindex.exe`).

**Απομακρυσμένα με κλειδί API.** Η σελίδα δημιουργεί μια εντολή και το αντίστοιχο αρχείο έργου:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp --header "Authorization: Bearer cix_YOUR_API_KEY"
```

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${CONTEXTINDEX_API_KEY}"
      }
    }
  }
}
```

Η παραλλαγή `.mcp.json` διαβάζει το κλειδί από τη μεταβλητή περιβάλλοντος `CONTEXTINDEX_API_KEY`, ώστε το αρχείο να μπορεί να συμπεριληφθεί σε commit στο
αποθετήριο χωρίς τη μυστική τιμή.

**Απομακρυσμένα με OAuth.** Παραλείψτε την κεφαλίδα:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp
```

Στη συνέχεια, εκτελέστε το `/mcp` στο Claude Code και επιλέξτε έλεγχο ταυτότητας: το πρόγραμμα περιήγησης ανοίγει τη σελίδα σύνδεσης του ContextIndex και τη
[σελίδα συγκατάθεσης](./remote-mcp.md#consent). Αυτό απαιτεί καταχωρισμένο πελάτη OAuth ή δυναμική καταχώριση πελάτη· δείτε την ενότητα
[Απομακρυσμένο MCP μέσω HTTP](./remote-mcp.md#oauth).

## Claude Desktop και άλλοι πελάτες JSON {#json-clients}

Ο τοπικός πελάτης <span class="ci-ui" data-key="AnyMcpClientJson">Οποιοσδήποτε πελάτης MCP (JSON)</span> δημιουργεί τη μορφή `mcpServers` που διαβάζουν το Claude Desktop
(`claude_desktop_config.json`), το Claude Code (`.mcp.json`), το Cursor (`.cursor/mcp.json`), το Windsurf και οι περισσότεροι άλλοι πελάτες:

```json title=".mcp.json · claude_desktop_config.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": [
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

Στο JSON, οι ανάστροφες κάθετοι των διαδρομών Windows διπλασιάζονται: `"C:\\Users\\<you>\\AppData\\Local\\ContextIndex"`.

## Codex CLI {#codex-cli}

Το Codex CLI διατηρεί τους διακομιστές MCP του στο `~/.codex/config.toml` (σε αξιόπιστο έργο και στο `.codex/config.toml`· η επέκταση Codex για IDE
διαβάζει το ίδιο αρχείο). Η σελίδα Ενοποιήσεις & MCP διαθέτει μια προρύθμιση **Codex CLI** και στις δύο καρτέλες: ένα μπλοκ <span class="ci-ui" data-key="CodexCommand">Codex CLI (γραμμή
εντολών)</span> με την εντολή `codex mcp add`, η οποία γράφει την καταχώριση για εσάς, και την ίδια καταχώριση ως πίνακα `~/.codex/config.toml`
για επικόλληση. <span class="ci-ui" data-key="CodexConfigHint">Το Codex διαβάζει το ~/.codex/config.toml και, σε έργο που εμπιστεύεστε, επίσης το .codex/config.toml· η επέκταση Codex για IDE χρησιμοποιεί το ίδιο αρχείο. Προσθέστε εκεί τον πίνακα ή εκτελέστε την παραπάνω εντολή, που τον γράφει για εσάς.</span>

**Τοπικά (stdio).** Η εντολή είναι το CLI που έχει εγκατασταθεί μαζί με τον web host (επίσης στο `cli/` δίπλα στο `web/` στο αρχείο διανομής της έκδοσης), ή το `contextindex` στο `PATH` (το `cli/` του αρχείου διανομής ή το
[εργαλείο .NET](../cli/index.md#net-tool))· ο κατάλογος δεδομένων είναι αυτός της συγκεκριμένης εγκατάστασης:

```bash
codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

```toml title="~/.codex/config.toml (local)"
[mcp_servers.contextindex]
command = "contextindex"
args = ["mcp"]

[mcp_servers.contextindex.env]
ContextIndex__DataDirectory = "<data directory>"
```

Οι διαδρομές Windows γράφονται ως κυριολεκτικές συμβολοσειρές TOML μέσα σε μονά εισαγωγικά, όπως τις γράφει η εντολή `codex mcp add`:
`command = 'C:\ContextIndex\cli\contextindex.exe'`. Το Codex περιμένει 10 δευτερόλεπτα για να ξεκινήσει ένας διακομιστής stdio· σε αργό υπολογιστή προσθέστε
`startup_timeout_sec = 30` στην καταχώριση (δείτε [Προβλήματα σύνδεσης MCP](../troubleshooting/mcp-connection.md)).

**Απομακρυσμένα (Streamable HTTP).** Το Codex διαβάζει το κλειδί API από μια μεταβλητή περιβάλλοντος και το στέλνει ως bearer token:

```bash
codex mcp add contextindex --url https://contextindex.example.org/mcp --bearer-token-env-var CONTEXTINDEX_API_KEY
```

```toml title="~/.codex/config.toml (remote)"
[mcp_servers.contextindex]
url = "https://contextindex.example.org/mcp"
bearer_token_env_var = "CONTEXTINDEX_API_KEY"
```

<span class="ci-ui" data-key="CodexRemoteKeyHint">Το Codex διαβάζει το κλειδί API από τη μεταβλητή περιβάλλοντος CONTEXTINDEX_API_KEY και το στέλνει ως bearer token, οπότε το κλειδί δεν αποθηκεύεται ποτέ στο config.toml. Ορίστε τη μεταβλητή στο περιβάλλον που εκκινεί το Codex.</span> Η μεταβλητή περιέχει ένα κλειδί `cix_…` από τη σελίδα
[Πρόσβαση API](../user-guide/api-access.mdx).

Τα ονόματα των επιλογών μπορεί να αλλάζουν μεταξύ εκδόσεων του Codex· η εντολή `codex mcp --help` παραθέτει εκείνα της δικής σας έκδοσης.

## VS Code και GitHub Copilot {#vs-code}

Η λειτουργία πράκτορα του GitHub Copilot στο VS Code διαβάζει τους διακομιστές MCP από το `.vscode/mcp.json` (μορφή `servers`, όχι `mcpServers`).

**Απομακρυσμένα.** Η σελίδα δημιουργεί ρυθμίσεις που ζητούν το κλειδί μία φορά και το αποθηκεύουν στον χώρο αποθήκευσης μυστικών του VS Code:

```json title=".vscode/mcp.json"
{
  "inputs": [
    {
      "type": "promptString",
      "id": "contextindex-api-key",
      "description": "ContextIndex API key (cix_...)",
      "password": true
    }
  ],
  "servers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${input:contextindex-api-key}"
      }
    }
  }
}
```

Για OAuth, παραλείψτε τα `inputs` και `headers`· στη συνέχεια, το VS Code προσφέρει τη δυνατότητα σύνδεσης.

**Τοπικά** (χωρίς προρύθμιση στη σελίδα· ο ίδιος διακομιστής στη μορφή του VS Code):

```json title=".vscode/mcp.json"
{
  "servers": {
    "contextindex": {
      "type": "stdio",
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "<data directory>" }
    }
  }
}
```

Μετά την αποθήκευση, ξεκινήστε τον διακομιστή από το αρχείο (το VS Code εμφανίζει το **Έναρξη** πάνω από την καταχώριση) ή από τη λίστα εργαλείων της συνομιλίας του Copilot.

## Cursor {#cursor}

**Απομακρυσμένα.** Δημιουργείται από τη σελίδα:

```json title=".cursor/mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer cix_YOUR_API_KEY"
      }
    }
  }
}
```

Αντικαταστήστε το `cix_YOUR_API_KEY` με το κλειδί σας. Μη συμπεριλάβετε το αρχείο σε commit με πραγματικό κλειδί· χρησιμοποιήστε το καθολικό `~/.cursor/mcp.json` αντί για το
αρχείο του έργου, αν και άλλοι χρησιμοποιούν το ίδιο αποθετήριο.

**Τοπικά:** η παραπάνω [μορφή JSON](#json-clients), στο `.cursor/mcp.json`.

## Από αντίγραφο του πηγαίου κώδικα {#from-source}

Ο τοπικός πελάτης <span class="ci-ui" data-key="FromSource">Από τον πηγαίο κώδικα (dotnet run)</span> εκτελεί το CLI από έναν κλώνο του αποθετηρίου· η σελίδα
τον επισημαίνει ως <span class="ci-ui" data-key="McpJsonFromSource">Από αντίγραφο του πηγαίου κώδικα</span>. Η διαδρομή `src/ContextIndex.Cli` είναι σχετική: ξεκινήστε τον πράκτορα στον
ριζικό κατάλογο του αποθετηρίου ή αντικαταστήστε τη με απόλυτη διαδρομή.

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "src/ContextIndex.Cli",
        "--",
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

Η εντολή `dotnet run` εκτελεί πρώτα τη δόμηση του CLI, γεγονός που καθυστερεί την πρώτη εκκίνηση· οι πράκτορες με μικρό χρονικό όριο εκκίνησης ενδέχεται να εγκαταλείψουν την προσπάθεια. Αντί γι’ αυτό, δημοσιεύστε το μία φορά
(`dotnet publish src/ContextIndex.Cli -c Release -o <dir>`) και χρησιμοποιήστε το `<dir>/contextindex mcp`. Δείτε επίσης
[Εκτέλεση του ContextIndex από το Visual Studio](../developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server).

## ContextIndex σε Docker {#docker}

Η εικόνα κοντέινερ περιέχει το CLI (`contextindex` στο `PATH` μέσα στο κοντέινερ). Ένας πράκτορας στο σύστημα που φιλοξενεί το Docker έχει δύο
επιλογές:

- **Απομακρυσμένα (συνιστάται):** συνδεθείτε στο `http://<host>:<port>/mcp` με κλειδί API, όπως παραπάνω.
- **Τοπικά μέσω του κοντέινερ:** αφήστε τον πράκτορα να ξεκινήσει τον διακομιστή stdio μέσα στο κοντέινερ που εκτελείται. Το `-T` απενεργοποιεί το τερματικό,
  το οποίο θα αλλοίωνε το πρωτόκολλο· εκτελέστε την εντολή στον φάκελο του αρχείου Compose:

  ```json
  {
    "mcpServers": {
      "contextindex": {
        "command": "docker",
        "args": ["compose", "exec", "-T", "contextindex", "contextindex", "mcp"]
      }
    }
  }
  ```

## Ποιος κατάλογος δεδομένων; {#data-directory}

Ο τοπικός διακομιστής διαβάζει το ευρετήριο στον κατάλογο δεδομένων του. Χωρίς το `ContextIndex__DataDirectory`, χρησιμοποιεί τη μεταβλητή
`CONTEXTINDEX_DATA` ή την προεπιλογή της πλατφόρμας:

| Πλατφόρμα | Προεπιλεγμένος κατάλογος δεδομένων |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, διαφορετικά `~/.local/share/contextindex` |

Αν ο web host χρησιμοποιεί το PostgreSQL, ο τοπικός διακομιστής χρειάζεται τις ίδιες ρυθμίσεις βάσης δεδομένων (`ContextIndex__Database__Provider` και
`ContextIndex__Database__ConnectionString`, ή το `database.json` του καταλόγου δεδομένων). Δείτε
[Ο κατάλογος δεδομένων](../administration/data-directory.md).

## Δοκιμάστε τη σύνδεση {#test-the-connection}

1. **Ζητήστε από τον πράκτορα** να παραθέσει τα έργα του ContextIndex. Καλεί το `get_project_information` και απαντά με τα έργα σας. Στο
   Claude Code, το `/mcp` εμφανίζει τον διακομιστή ως συνδεδεμένο με τα εργαλεία του (η [αναφορά εργαλείων](./tools.md) τα παραθέτει)· το `claude mcp list` ελέγχει κάθε διακομιστή.
2. **Δείτε τα στατιστικά.** Η κλήση εμφανίζεται στην ενότητα <span class="ci-ui" data-key="Monitoring">Παρακολούθηση</span> → <span class="ci-ui" data-key="NavMcpAnalytics">Αναλυτικά στοιχεία MCP</span> (διαχειριστές), με τον μηχανισμό μεταφοράς `stdio` ή `http`· δείτε τα [Αναλυτικά στοιχεία MCP](../user-guide/mcp-analytics.mdx).
3. **Δοκιμάστε τον τοπικό διακομιστή χειροκίνητα.** Πρέπει να ξεκινήσει χωρίς σφάλμα και να περιμένει είσοδο:

   ```bash
   contextindex mcp
   ```

   Αν προκύψει σφάλμα, εμφανίζεται στο stderr και η εντολή τερματίζεται (δείτε [Προβλήματα και λύσεις](#problems-and-solutions)). Διακόψτε την με Ctrl+C.
4. **Δοκιμάστε το απομακρυσμένο τελικό σημείο με curl.** Ένα μεμονωμένο αίτημα χωρίς την κεφαλίδα `MCP-Protocol-Version` λειτουργεί χωρίς `initialize`. Ένα σενάριο που στέλνει αυτή την κεφαλίδα πρέπει να αρχικοποιηθεί πρώτα και να κρατήσει το `Mcp-Session-Id` του· δείτε [Πελάτες HTTP με σενάρια](./remote-mcp.md#scripted-clients):

   ```bash
   curl -s https://contextindex.example.org/mcp \
     -H "Authorization: Bearer cix_YOUR_API_KEY" \
     -H "Content-Type: application/json" \
     -H "Accept: application/json, text/event-stream" \
     -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
   ```

   Η απάντηση είναι μια ροή συμβάντων: `event: message` και κατόπιν `data: {"result":{"tools":[…]}, …}`.
5. Το **MCP Inspector**, το εργαλείο δοκιμών του πρωτοκόλλου, λειτουργεί επίσης και με τους δύο μηχανισμούς μεταφοράς (`npx @modelcontextprotocol/inspector`): επιλέξτε
   *Streamable HTTP* με το URL και μια κεφαλίδα `Authorization`, ή *STDIO* με την εντολή `contextindex` και το όρισμα `mcp`.

## Προβλήματα και λύσεις {#problems-and-solutions}

| Πρόβλημα | Αιτία | Λύση |
|---|---|---|
| Ο τοπικός διακομιστής τερματίζεται αμέσως με το μήνυμα <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Ο κατάλογος δεδομένων ή η βάση δεδομένων είναι κενά, ή ο διακομιστής αναζητά σε άλλον κατάλογο δεδομένων. | Ελέγξτε το `ContextIndex__DataDirectory`. Εκκινήστε μία φορά τον web host ή εκτελέστε `contextindex migrate`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Το CLI είναι νεότερο από τη βάση δεδομένων (για παράδειγμα, μετά από ενημέρωση μόνο του CLI). | Εκκινήστε μία φορά τον νέο web host (αναβαθμίζει τη βάση δεδομένων) ή εκτελέστε `contextindex migrate`· δείτε το [contextindex migrate](../cli/migrate.md). |
| Ο πράκτορας δεν παραθέτει κανένα έργο | Τα έργα είναι απενεργοποιημένα, δεν έχουν ευρετηριαστεί ακόμη ή ο διακομιστής διαβάζει άλλον κατάλογο δεδομένων (για παράδειγμα, το `%LOCALAPPDATA%` άλλου χρήστη). | Συγκρίνετε τη διαδρομή στο <span class="ci-ui">Ο τοπικός διακομιστής διαβάζει το ευρετήριο στο …</span> με το `env` της διαμόρφωσής σας. |
| Ο πράκτορας αναφέρει υπέρβαση χρονικού ορίου κατά την εκκίνηση | Το `dotnet run` εκτελεί πρώτα τη δόμηση του έργου. | Χρησιμοποιήστε ένα δημοσιευμένο CLI (δείτε [Από αντίγραφο του πηγαίου κώδικα](#from-source)). |
| `command not found` / `'contextindex' is not recognized` | Το CLI δεν βρίσκεται στο `PATH` του πράκτορα. | Χρησιμοποιήστε την πλήρη διαδρομή του `contextindex(.exe)`. |
| Απομακρυσμένη σύνδεση: `401 Unauthorized` | Το κλειδί API λείπει, είναι λανθασμένο, έχει λήξει ή έχει ανακληθεί, ή το Token OAuth έχει λήξει. | Δημιουργήστε ένα νέο κλειδί· ελέγξτε ότι η κεφαλίδα είναι ακριβώς `Authorization: Bearer cix_…` ή `X-Api-Key: cix_…`. Δείτε το [Απομακρυσμένο MCP μέσω HTTP](./remote-mcp.md#errors). |
| Απομακρυσμένη σύνδεση: `429 Too Many Requests` | Έχει εξαντληθεί το όριο ρυθμού του κλειδιού ή του χρήστη. | Περιμένετε όσα δευτερόλεπτα ορίζει το `Retry-After`· δείτε τα [Όρια ρυθμού](./remote-mcp.md#rate-limits). |
| Απομακρυσμένη σύνδεση: `404` στο `/mcp` | Το τελικό σημείο είναι απενεργοποιημένο (`ContextIndex:RemoteMcp:Enabled=false`) ή ένας διακομιστής μεσολάβησης δεν προωθεί τη διαδρομή. | Ενεργοποιήστε το ή διορθώστε τη διαδρομή του διακομιστή μεσολάβησης. |
| Απομακρυσμένη σύνδεση: `406 Not Acceptable` | Το πρόγραμμα-πελάτης (ή ένα εργαλείο δοκιμών) δεν δέχεται `text/event-stream`. | Στείλτε `Accept: application/json, text/event-stream`. |
| Τα αποσπάσματα περιέχουν `http://localhost:…` σε έναν διακομιστή | Η σελίδα ανοίχτηκε μέσω `localhost`. | Ορίστε το `ContextIndex:PublicBaseUrl` ή ανοίξτε τη σελίδα μέσω της δημόσιας διεύθυνσης. |

## Σχετικές σελίδες {#related-pages}

- [MCP](./index.md): τοπική και απομακρυσμένη σύνδεση, τι δεν κάνει ποτέ ο διακομιστής.
- [Απομακρυσμένο MCP μέσω HTTP](./remote-mcp.md): κλειδιά API, OAuth, όρια και σφάλματα.
- [Αναφορά εργαλείων](./tools.md).
- [Πρόσβαση API](../user-guide/api-access.mdx): δημιουργία και ανάκληση κλειδιών API.
- [contextindex mcp](../cli/mcp.md).
