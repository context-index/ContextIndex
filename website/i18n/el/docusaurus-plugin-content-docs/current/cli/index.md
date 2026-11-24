---
title: "Αναφορά CLI"
description: "Η εντολή contextindex: από πού προέρχεται, πώς εντοπίζει τον κατάλογο δεδομένων και τη βάση δεδομένων, οι επιλογές της, η έξοδός της και οι κωδικοί εξόδου της."
---

Το `contextindex` είναι το εργαλείο γραμμής εντολών του ContextIndex. Εκτελεί τον τοπικό διακομιστή MCP για πράκτορες προγραμματισμού, ευρετηριάζει έργα και εκτελεί αναζητήσεις
σε αυτά, δημιουργεί τον πρώτο διαχειριστή, ανακτά λογαριασμούς, διαχειρίζεται μοντέλα ενσωματώσεων και πρόσθετα, εκτελεί μετεγκαταστάσεις των βάσεων δεδομένων και
δημιουργεί επαληθευμένα αντίγραφα ασφαλείας.

Το CLI λειτουργεί **εντός της διεργασίας, απευθείας στον κατάλογο δεδομένων και στη βάση δεδομένων**. Δεν επικοινωνεί με μια εκτελούμενη εφαρμογή ιστού μέσω HTTP και
δεν χρειάζεται κλειδί API ή σύνδεση: όποιος μπορεί να το εκτελέσει έχοντας πρόσβαση στον κατάλογο δεδομένων ενεργεί ως τοπικός διαχειριστής. Μια εφαρμογή ιστού που εκτελείται
ταυτόχρονα στον ίδιο κατάλογο δεδομένων βλέπει τις αλλαγές (έργα, μοντέλα, πρόσθετα), και τα δύο δεν ευρετηριάζουν ποτέ το ίδιο έργο
ταυτόχρονα (δείτε [Εκτέλεση παράλληλα με την εφαρμογή ιστού](#running-next-to-the-web-app)).

## Εντολές {#commands}

| Εντολή | Τι κάνει | Σελίδα |
|---|---|---|
| `mcp` | Ο τοπικός διακομιστής MCP μόνο για ανάγνωση μέσω stdin/stdout για πράκτορες προγραμματισμού | [contextindex mcp](./mcp.md) |
| `index [project ...] [--full]` | Ευρετηριάζει έργα σε αυτή τη διεργασία | [contextindex index](./index-command.md) |
| `search <query> [--project id] [--mode …] [--limit n]` | Εκτελεί αναζήτηση στο ευρετήριο | [contextindex search](./search.md) |
| `projects list`, `projects add`, `projects remove` | Παραθέτει, δημιουργεί και αφαιρεί έργα | [contextindex projects](./projects.md) |
| `setup-admin`, `reset-password`, `unlock` | Δημιουργεί τον πρώτο διαχειριστή, επαναφέρει έναν κωδικό πρόσβασης, αίρει έναν αποκλεισμό | [Χρήστες](./users.md) |
| `models list`, `download`, `verify`, `delete` | Διαχειρίζεται τα τοπικά μοντέλα ενσωματώσεων | [contextindex models](./models.md) |
| `plugins list`, `install`, `uninstall` | Διαχειρίζεται πακέτα προσθέτων | [contextindex plugins](./plugins.md) |
| `migrate [status]` | Εμφανίζει ή εφαρμόζει μετεγκαταστάσεις σχήματος | [contextindex migrate](./migrate.md) |
| `backup`, `backup verify` | Δημιουργεί και ελέγχει επαληθευμένα αντίγραφα ασφαλείας | [contextindex backup](./backup.md) |
| `info`, `version`, `--version` | Στοιχεία εγκατάστασης και έκδοση | [info και version](./info.md) |
| `service install`, `uninstall`, `status` | Εκτελεί τον διακομιστή ιστού ως υπηρεσία Windows ή υπηρεσία systemd | [contextindex service](./service.md) |
| `help`, `--help`, `-h` | Εκτυπώνει το κείμενο χρήσης | [παρακάτω](#usage-text) |

## Από πού μπορείτε να το αποκτήσετε {#where-to-get-it}

| Εγκατάσταση | Το CLI | Εκτέλεση ως |
|---|---|---|
| Αρχειοθήκη έκδοσης (Windows, Linux, macOS) | Ο φάκελος `cli/` της αρχειοθήκης, δίπλα στο `web/`. Αυτοτελές: δεν απαιτείται εγκατάσταση του .NET. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| Εργαλείο .NET (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | Τα πακέτα `ContextIndex.Cli*.nupkg` της έκδοσης, τα οποία εγκαθίστανται με το `dotnet tool install` ([παρακάτω](#net-tool)). Εξαρτάται από το framework: απαιτεί το .NET 11 SDK. | `contextindex` (στο `PATH` μετά από καθολική εγκατάσταση) |
| Εικόνα Docker | Περιλαμβάνεται στο `/app/cli`, με ένα πρόγραμμα περιτύλιξης `contextindex` στο `PATH` του κοντέινερ | `docker compose exec contextindex contextindex <command>` |
| Από τον πηγαίο κώδικα | Το έργο `src/ContextIndex.Cli` (όνομα assembly `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Δική σας δόμηση | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (εξαρτάται από το framework: απαιτεί το περιβάλλον εκτέλεσης ASP.NET Core 11) | `<dir>/contextindex` |

### Ως εργαλείο .NET {#net-tool}

Όπου είναι εγκατεστημένο το .NET 11 SDK (συστήματα προγραμματιστών), το CLI μπορεί να εγκατασταθεί ως εργαλείο .NET, με την εντολή `contextindex`. Είναι το
ίδιο πρόγραμμα με εκείνο του `cli/` των αρχειοθηκών, αλλά εξαρτάται από το framework: εκτελείται στα περιβάλλοντα εκτέλεσης .NET 11 και ASP.NET Core 11 του SDK, και
το `dotnet tool update` το αντικαθιστά.

Κάθε έκδοση περιλαμβάνει πέντε πακέτα: το `ContextIndex.Cli.<version>.nupkg` (το πακέτο που καθορίζετε κατά την εγκατάσταση) και ένα πακέτο ανά
πλατφόρμα, το `ContextIndex.Cli.<rid>.<version>.nupkg` για `win-x64`, `linux-x64`, `linux-arm64` και `osx-arm64`, μόνο με τις
εγγενείς βιβλιοθήκες της συγκεκριμένης πλατφόρμας (ONNX Runtime, SQLite). Το `dotnet tool install` επιλέγει το κατάλληλο, επομένως κατεβάστε και τα πέντε (ή τουλάχιστον το
πρώτο και εκείνο της πλατφόρμας σας) σε έναν φάκελο και επαληθεύστε τα (`sha256sum -c SHA256SUMS.txt --ignore-missing` και την υπογραφή του `SHA256SUMS.txt`,
[Επαλήθευση λήψης](../installation/verify-download.md#net-tool)).

| Εργασία | Εντολή |
|---|---|
| Εγκατάσταση | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (οι προεκδόσεις απαιτούν την ακριβή τιμή του `--version`) |
| Ενημέρωση | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| Έλεγχος | `contextindex --version` |
| Απεγκατάσταση | `dotnet tool uninstall -g ContextIndex.Cli` |

Χρησιμοποιήστε το **`--source <folder>`**: εγκαθιστά μόνο από τα πακέτα που έχετε κατεβάσει, λειτουργεί χωρίς σύνδεση και δεν μπορεί να επιλέξει πακέτο με το ίδιο
όνομα από άλλη πηγή πακέτων. Το `--add-source <folder>` λειτουργεί επίσης, αλλά υποβάλλει ερωτήματα και στις διαμορφωμένες πηγές πακέτων, όπως το nuget.org· τα πακέτα
δεν δημοσιεύονται εκεί. Το `--tool-path <dir>` αντί του `-g` εγκαθιστά σε φάκελο της επιλογής σας.

Το εργαλείο χρησιμοποιεί τον ίδιο κατάλογο δεδομένων με τον διακομιστή ιστού και το CLI της αρχειοθήκης (`--data`, `ContextIndex__DataDirectory` ή την προεπιλογή
της πλατφόρμας). Διατηρείτε το εργαλείο και τον διακομιστή ιστού στην **ίδια έκδοση**: οι συνήθεις εντολές και ο διακομιστής MCP μέσω stdio δεν αναβαθμίζουν ποτέ ένα
υπάρχον σχήμα βάσης δεδομένων και απορρίπτουν ένα νεότερο ([Κανόνες σχήματος](#schema-rules), [Αναβάθμιση](../installation/upgrading.md)). Για άλλες
πλατφόρμες (για παράδειγμα `win-arm64` ή Alpine/musl) δεν υπάρχει πακέτο εργαλείου· χρησιμοποιήστε τις αρχειοθήκες ή εκτελέστε δόμηση από τον πηγαίο κώδικα.

:::tip[Προσθέστε το στο PATH]

Οι πράκτορες προγραμματισμού εκκινούν μόνοι τους το `contextindex mcp`. Δώστε τους είτε την πλήρη διαδρομή του εκτελέσιμου είτε προσθέστε τον φάκελο `cli` της
εγκατάστασης στο `PATH`, ώστε η απλή εντολή `contextindex` να λειτουργεί σε κάθε κέλυφος.

:::

Στην εικόνα Docker, το πρόγραμμα περιτύλιξης εκτελεί το `dotnet /app/cli/contextindex.dll` με το περιβάλλον του κοντέινερ. Ο κατάλογος δεδομένων εκεί
είναι το `/data` (`ContextIndex__DataDirectory=/data`), επομένως μια εντολή στο κοντέινερ λειτουργεί στα ίδια δεδομένα με την εφαρμογή ιστού:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Χρήση {#usage}

```text
contextindex <command> [arguments] [--data <data-directory>]
```

### Ορίσματα και επιλογές {#arguments-and-options}

Ο αναλυτής είναι σκόπιμα μικρός και δεν έχει εξαρτήσεις:

- Η **πρώτη** λέξη που δεν αρχίζει με `--` είναι η εντολή· κάθε επόμενη τέτοια λέξη είναι όρισμα θέσης (για παράδειγμα τα
  αναγνωριστικά έργων του `index` ή οι λέξεις ενός ερωτήματος `search`).
- Τα `--name value` και `--name=value` ορίζουν μια επιλογή. Μια επιλογή είναι **σημαία** (χωρίς τιμή) μόνο όταν είναι μία από τις `--full`, `--help`,
  `--accept-license`, `--version`, `--status`, `--confirm-backup`, `--skip-backup`, `--management-only`, `--allow-unverified`,
  `--json` και `--no-start`. Κάθε άλλη επιλογή λαμβάνει την επόμενη λέξη ως τιμή της, εκτός αν αυτή η λέξη αρχίζει με `--`.
- Μια επιλογή που δίνεται δύο φορές διατηρεί την **τελευταία** τιμή της. Εξαίρεση αποτελεί το `--folder` του `projects add`: μπορεί να επαναληφθεί.
- **Οι άγνωστες επιλογές είναι σφάλματα.** Κάθε εντολή δέχεται μόνο τις δικές της επιλογές (μαζί με τα `--data` και `--help`). Οποιαδήποτε άλλη επιλογή, καθώς και μια
  επιλογή χωρίς την τιμή της (`--project` στο τέλος, `--data` χωρίς κατάλογο), σταματά την εντολή πριν εκτελέσει οποιαδήποτε ενέργεια, με
  το κείμενο χρήσης και κωδικό εξόδου `2`:
  <span class="ci-msg">σφάλμα: Άγνωστη επιλογή «--projct» για το «search». Οι επιλογές του: --project, --mode, --limit.</span>,
  <span class="ci-msg">σφάλμα: Άγνωστη επιλογή «--full»: το «mcp» δεν έχει επιλογές.</span> ή
  <span class="ci-msg">σφάλμα: Η επιλογή «--project» χρειάζεται μια τιμή.</span> Οι προηγούμενες εκδόσεις αγνοούσαν τις άγνωστες επιλογές, οπότε
  το `contextindex index --project shop` ευρετηρίαζε κάθε έργο.
- Το `--help` (ή το `-h`) μετά από μια εντολή εκτυπώνει επίσης το κείμενο χρήσης, με κωδικό εξόδου `0`.
- Οι επιλογές μπορούν να βρίσκονται οπουδήποτε, πριν ή μετά την εντολή και τα ορίσματά της.

| Εντολή | Οι επιλογές της |
|---|---|
| `mcp`, `reset-password`, `unlock`, `version` | καμία |
| `index` | `--full` |
| `search` | `--project`, `--mode`, `--limit` |
| `projects` | `--name`, `--schedule`, `--folder` |
| `setup-admin` | `--display-name`, `--email` |
| `models` | `--accept-license` |
| `plugins` | `--allow-unverified` |
| `migrate` | `--status`, `--confirm-backup`, `--skip-backup` |
| `backup` | `--output`, `--management-only` |
| `info` | `--json` |
| `service` | `--web`, `--name`, `--account`, `--user`, `--no-start` |

:::warning[Περικλείετε διαδρομές και ερωτήματα σε εισαγωγικά]

Περικλείετε σε εισαγωγικά τις τιμές που περιέχουν κενά, λατινικά ερωτηματικά ή χαρακτήρες κελύφους, για παράδειγμα `--folder "docs=C:\My docs;kind=documentation"`. Στο
PowerShell και στο bash, ένα `;` εκτός εισαγωγικών τερματίζει την εντολή.

:::

### Καθολική επιλογή {#global-option}

| Επιλογή | Αποτέλεσμα |
|---|---|
| `--data <dir>` | Ο κατάλογος δεδομένων για αυτή την κλήση. Υπερισχύει των `ContextIndex__DataDirectory` και `CONTEXTINDEX_DATA`. |

### Κείμενο χρήσης {#usage-text}

Τα `contextindex help`, `contextindex --help` και `contextindex -h` εκτυπώνουν το παρακάτω κείμενο χρήσης και τερματίζονται με κωδικό εξόδου `0`.
Το `contextindex` χωρίς εντολή το εκτυπώνει επίσης, αλλά τερματίζεται με κωδικό εξόδου `1`. Μια άγνωστη εντολή εκτυπώνει
<span class="ci-msg">σφάλμα: Άγνωστη εντολή «&lt;command&gt;».</span> και στη συνέχεια το κείμενο χρήσης, με κωδικό εξόδου `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [--data <data-directory>]

Commands:
  mcp                                   Run the local read-only MCP server on stdio (for coding agents).
  index [project ...] [--full]          Index projects in-process (all enabled projects by default).
  search <query> [--project id] [--mode hybrid|keyword|semantic] [--limit n]
  projects list
  projects add <id> [--name N] [--schedule Manual|Interval|Watch|Inherit]
               --folder name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
                                        Repeat --folder for more folders. After name=path the parts may come in any
                                        order: ref= indexes a branch, tag or commit; remote= (with ref=) a mirror of a
                                        remote repository (path empty: name=); git= sets the Git mode explicitly
                                        (Auto|WorkingTree|Ref|RemoteMirror|None).
  projects remove <id>                  Remove a project and its index data (source files are never touched).
  setup-admin [user] [--display-name N] [--email E]   Create the first administrator (password via prompt
                                        or CONTEXTINDEX_ADMIN_PASSWORD).
  reset-password <user>                 Reset a user's password (also unlocks the account).
  unlock <user>                         Clear a sign-in lockout.
  models list|download|verify|delete [model] [--accept-license]
                                        Manage local embedding models (default: multilingual-e5-small). Models with
                                        license terms (EmbeddingGemma: Gemma Terms of Use) need --accept-license.
  plugins list                          List plugin packages with status and publisher verification.
  plugins install <package.cipkg> [--allow-unverified]
                                        Install or update a plugin package (validated and signature-checked like an
                                        upload in the UI; a running server picks it up without a restart). It runs
                                        only after an administrator approved it (Administration > Plugins).
  plugins uninstall <plugin-id>         Revoke, deactivate and remove an installed plugin package.
  migrate [status] [--confirm-backup] [--skip-backup]
                                        Show or apply pending schema migrations of the management database and the
                                        project databases (SQLite: verified backup first; PostgreSQL: back up with
                                        pg_dump, then confirm with --confirm-backup). See docs/UPGRADING.md.
  backup [--output dir] [--management-only]
                                        Verified backup of the SQLite databases, the key ring and database.json.
  backup verify <dir>                   Check a backup against its manifest (hashes, SQLite integrity).
  info [--json]                         Show version, build, runtime, data directory, database and model status as
                                        JSON (the only format; --json may be given explicitly).
  service install|uninstall|status      Run the web host as a Windows service or systemd service ('contextindex service'
                                        shows the options). See docs/DEPLOYMENT.md, "Running as a service".
  version | --version                   Show the version (--version prints only the version number).

Configuration: --data or ContextIndex__DataDirectory; database: ContextIndex__Database__Provider (Sqlite|PostgreSql)
and ContextIndex__Database__ConnectionString.

Exit codes: 0 success; 1 see the command (e.g. a project failed to index); 2 the command could not run (an "error:" line
says why); 3 a server could not be reached or did not answer in time (database server, model download host).
```

## Διαμόρφωση {#configuration}

Το CLI διαβάζει τη διαμόρφωσή του μόνο από **μεταβλητές περιβάλλοντος** και το `--data`. **Δεν** διαβάζει το `appsettings.json` (ούτε
το δικό του ούτε της εφαρμογής ιστού) και δεν δέχεται παρακάμψεις `--Section:Key=value`. Οι ρυθμίσεις που έχει τοποθετήσει ένας διαχειριστής στο
`appsettings.json` της εφαρμογής ιστού πρέπει να επαναληφθούν ως μεταβλητές περιβάλλοντος για το CLI· διαφορετικά, το CLI χρησιμοποιεί τις προεπιλογές του.

Οι μεταβλητές περιβάλλοντος χρησιμοποιούν τη συνήθη μορφή του .NET: το `ContextIndex__Database__Provider` αντιστοιχεί στο κλειδί `ContextIndex:Database:Provider`. Κάθε
κλειδί της [αναφοράς διαμόρφωσης](../administration/configuration-reference.mdx) μπορεί να οριστεί με αυτόν τον τρόπο. Οι σημαντικότερες για
το CLI είναι οι εξής:

| Μεταβλητή | Χρήση |
|---|---|
| `ContextIndex__DataDirectory` | Ο κατάλογος δεδομένων (παρακάμπτεται από το `--data`). Οι `%VARIABLES%` που περιέχει αντικαθίστανται με τις τιμές τους. |
| `CONTEXTINDEX_DATA` | Ο κατάλογος δεδομένων όταν δεν έχει οριστεί ούτε το `--data` ούτε το `ContextIndex__DataDirectory`. |
| `ContextIndex__Database__Provider` | `Sqlite` ή `PostgreSql`. Ο ορισμός της (ή μιας συμβολοσειράς σύνδεσης) καθιστά τη βάση δεδομένων «ορισμένη μέσω διαμόρφωσης». |
| `ContextIndex__Database__ConnectionString` | Η βάση δεδομένων διαχείρισης. Απαιτείται για το `PostgreSql`· χωρίς αυτήν, το CLI σταματά με το μήνυμα <span class="ci-msg">Απαιτείται μια συμβολοσειρά σύνδεσης για την PostgreSQL (ContextIndex__Database__ConnectionString).</span> |
| `ContextIndex__Database__Migrations__BackupDirectory` | Πού αποθηκεύονται τα αντίγραφα ασφαλείας του `backup` και τα αντίγραφα ασφαλείας πριν από την αναβάθμιση του `migrate` (προεπιλογή `<data>/backups`). |
| `ContextIndex__Database__Migrations__LockTimeoutSeconds` | Πόσο περιμένει το `migrate` για μια άλλη διεργασία που αλλάζει το σχήμα (προεπιλογή `120`). |
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | Το πιστοποιητικό PFX που κρυπτογραφεί τη συλλογή κλειδιών κατά την αποθήκευση. Πρέπει να είναι το ίδιο με εκείνο της εφαρμογής ιστού. |
| `ContextIndex__Plugins__Enabled` | Πρέπει να είναι `true` για το `plugins install`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | Οι επιτρεπόμενοι ριζικοί κατάλογοι πηγών βάσει των οποίων το `projects add` ελέγχει τους φακέλους. |
| `ContextIndex__Models__DownloadBaseUrl` | Ένας κατοπτρικός διακομιστής για το `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | Ο κωδικός πρόσβασης για τα `setup-admin` και `reset-password`, χωρίς προτροπή εισαγωγής. |
| `Logging__LogLevel__ContextIndex` | Περισσότερη έξοδος καταγραφής, για παράδειγμα `Information` ή `Debug` (προεπιλογή: μόνο προειδοποιήσεις και σφάλματα). |

### Ο κατάλογος δεδομένων {#the-data-directory}

Επιλέγεται με την εξής σειρά:

1. `--data <dir>`;
2. `ContextIndex__DataDirectory`;
3. `CONTEXTINDEX_DATA`;
4. η προεπιλογή της πλατφόρμας: Windows `%LOCALAPPDATA%\ContextIndex`, macOS `~/Library/Application Support/ContextIndex`, Linux
   `$XDG_DATA_HOME/contextindex`, διαφορετικά `~/.local/share/contextindex`.

Η προεπιλογή εξαρτάται από τον **χρήστη** που εκτελεί την εντολή. Όταν η εφαρμογή ιστού εκτελείται ως υπηρεσία με άλλον λογαριασμό ή με κατάλογο
δεδομένων που έχει οριστεί στις ρυθμίσεις της, δώστε στο CLI τον ίδιο κατάλογο με το `--data` ή το `ContextIndex__DataDirectory`. Δείτε
[Ο κατάλογος δεδομένων](../administration/data-directory.md) για τα περιεχόμενα του φακέλου.

### Η βάση δεδομένων {#the-database}

Το CLI χρησιμοποιεί την ίδια βάση δεδομένων με την εφαρμογή ιστού, η οποία επιλέγεται με την εξής σειρά:

1. **Ρυθμίσεις**: έχουν οριστεί τα `ContextIndex__Database__Provider` και/ή `ContextIndex__Database__ConnectionString`;
2. **`database.json`** στον κατάλογο δεδομένων: η επιλογή που αποθηκεύτηκε κατά την αρχική ρύθμιση ή στην ενότητα *Διαχείριση → Βάση δεδομένων*. Η
   συμβολοσειρά σύνδεσής της κρυπτογραφείται με τη δέσμη κλειδιών στο `<data>/keys`;
3. **Προεπιλογή**: SQLite στο `<data>/contextindex.db`.

Το `contextindex info` εμφανίζει ποια από τις τρεις περιπτώσεις ισχύει (`databaseSource`: `configuration`, `database.json` ή `default`).

:::warning[Ίδιος λογαριασμός, ίδια κλειδιά]

Το CLI αποκρυπτογραφεί το `database.json` με τη δέσμη κλειδιών της εγκατάστασης. Στα Windows τα κλειδιά προστατεύονται με DPAPI για τον **λογαριασμό
χρήστη** που τα δημιούργησε (εκτός αν έχει ρυθμιστεί πιστοποιητικό): εκτελέστε το CLI με τον λογαριασμό της υπηρεσίας της εφαρμογής ιστού, διαφορετικά
η δέσμη κλειδιών δεν μπορεί να διαβαστεί. Στο Linux και στο macOS, ρυθμίστε το ίδιο `ContextIndex__DataProtection__CertificatePath` όπως και για την εφαρμογή
ιστού.

:::

### Κανόνες σχήματος {#schema-rules}

Οι περισσότερες εντολές μπορούν να **δημιουργήσουν** μια νέα, κενή βάση δεδομένων, αλλά ποτέ να **αναβαθμίσουν** μια υπάρχουσα. Αν η βάση δεδομένων έχει εγγραφεί από παλαιότερη
έκδοση, σταματούν με το μήνυμα <span class="ci-msg">Το σχήμα της βάσης δεδομένων είναι παλαιότερο από αυτήν την έκδοση του ContextIndex (&lt;version&gt;· εκκρεμείς
μετεγκαταστάσεις: &lt;list&gt;). Οι συνήθεις εντολές δεν αναβαθμίζουν ποτέ μια υπάρχουσα βάση δεδομένων: εκτελέστε πρώτα το 'contextindex migrate' (ή εκκινήστε το σύστημα φιλοξενίας ιστού).</span> Μια βάση δεδομένων από **νεότερη** έκδοση απορρίπτεται από κάθε εντολή. Μόνο το `migrate` (και η εφαρμογή ιστού) πραγματοποιεί αναβάθμιση·
τα `migrate status` και `backup` λειτουργούν σε παλιές, νέες και μη αρχικοποιημένες ακόμη βάσεις δεδομένων. Το `mcp` δεν δημιουργεί ούτε τροποποιεί ποτέ βάση δεδομένων. Λεπτομέρειες
στη σελίδα [contextindex migrate](./migrate.md).

## Έξοδος {#output}

- Τα αποτελέσματα αποστέλλονται στην **τυπική έξοδο**: απλό κείμενο, ένα στοιχείο ανά γραμμή, και JSON για το `info`.
- Οι **προειδοποιήσεις** (γραμμές που ξεκινούν με `warning: `), τα **σφάλματα** (`error: `), η πρόοδος (`models download`), οι προτροπές και όλες οι καταγραφές αποστέλλονται στην
  **τυπική έξοδο σφαλμάτων**. Επομένως, η ανακατεύθυνση της τυπικής εξόδου καταγράφει μόνο τα αποτελέσματα.
- Επίπεδο καταγραφής: προειδοποιήσεις και σφάλματα από προεπιλογή. Περισσότερες λεπτομέρειες: `Logging__LogLevel__ContextIndex=Information`.
- Τα κείμενα είναι στα αγγλικά· το CLI δεν χρησιμοποιεί τις γλώσσες του περιβάλλοντος χρήστη.

## Κωδικοί εξόδου {#exit-codes}

| Κωδικός | Σημασία |
|---|---|
| `0` | Επιτυχία. Επίσης: `help`, `--help`, `-h`· αναζήτηση χωρίς αποτελέσματα· `index` όταν κάθε έργο ολοκληρώθηκε με κατάσταση *Succeeded* ή *CompletedWithErrors*. |
| `1` | Δεν δόθηκε εντολή (εμφανίζεται το κείμενο χρήσης). `index`: τουλάχιστον ένα έργο απέτυχε, ακυρώθηκε ή ευρετηριαζόταν από άλλη διεργασία. `models verify`: ένα αρχείο λείπει ή έχει λανθασμένο άθροισμα ελέγχου. `models delete`: το μοντέλο δεν είναι εγκατεστημένο. `migrate`: δεν ήταν δυνατός ο έλεγχος ή η αναβάθμιση μιας βάσης δεδομένων έργου. |
| `2` | Δεν ήταν δυνατή η εκτέλεση της εντολής· μια γραμμή `error: …` εξηγεί την αιτία (άγνωστη εντολή, άγνωστη επιλογή ή επιλογή χωρίς την τιμή της, όρισμα που λείπει, σφάλμα επικύρωσης, άγνωστος χρήστης ή μοντέλο, απόρριψη μετεγκατάστασης, αποτυχία δημιουργίας αντιγράφου ασφαλείας, άλλο σφάλμα βάσης δεδομένων, κατάσταση σφάλματος HTTP από σύστημα λήψεων, …). `migrate status`: η βάση δεδομένων προέρχεται από νεότερη έκδοση. |
| `3` | **Δεν ήταν δυνατή η επικοινωνία με έναν διακομιστή** ή δεν απάντησε εγκαίρως: ο διακομιστής της βάσης δεδομένων PostgreSQL ή το σύστημα λήψης μοντέλων. Μια γραμμή `error:` αναφέρει με ποιο σύστημα δεν ήταν δυνατή η επικοινωνία και τι πρέπει να ελέγξετε, για παράδειγμα <span class="ci-msg">error: Δεν είναι δυνατή η επικοινωνία με τον διακομιστή της βάσης δεδομένων: …. Ελέγξτε ότι ο διακομιστής εκτελείται και είναι προσβάσιμος, καθώς και τις ρυθμίσεις σύνδεσης (ContextIndex__Database__ConnectionString ή database.json στον κατάλογο δεδομένων) και, στη συνέχεια, δοκιμάστε ξανά.</span> ή <span class="ci-msg">error: Σφάλμα δικτύου: …. Ελέγξτε τη σύνδεση δικτύου και τις ρυθμίσεις διακομιστή μεσολάβησης (HTTPS_PROXY) και, στη συνέχεια, δοκιμάστε ξανά.</span> Μια νέα προσπάθεια αργότερα μπορεί να βοηθήσει. |
| `service status` | `3`: εγκατεστημένη αλλά δεν εκτελείται· `4`: δεν είναι εγκατεστημένη (δείτε [contextindex service](./service.md#exit-codes)). |

Τα σφάλματα δικτύου δεν καταλήγουν πλέον σε μη χειριζόμενη εξαίρεση με ίχνος στοίβας. Τα script μπορούν να βασίζονται στο `0` για επιτυχία, να επαναλαμβάνουν την προσπάθεια στο `3` και να διαβάζουν
την έξοδο για οποιονδήποτε άλλο κωδικό.

## Παράλληλη εκτέλεση με την εφαρμογή ιστού {#running-next-to-the-web-app}

- Η **Ευρετηρίαση** αποκτά το ίδιο κλείδωμα ανά έργο με την εφαρμογή ιστού (ένα αρχείο στο `<data>/locks`), οπότε ένα έργο δεν ευρετηριάζεται ποτέ από δύο
  διεργασίες ταυτόχρονα. Το `contextindex index` παραλείπει ένα έργο που ευρετηριάζεται από την εφαρμογή ιστού και το αναφέρει.
- Οι αλλαγές σε **έργα, μοντέλα και πρόσθετα** που πραγματοποιούνται από το CLI γίνονται ορατές στην εφαρμογή ιστού που εκτελείται: ένα μοντέλο που έχει ληφθεί χρησιμοποιείται στην επόμενη
  εκτέλεση ευρετηρίασής της, ενώ ένα εγκατεστημένο πακέτο προσθέτου εμφανίζεται στην ενότητα *Διαχείριση → Πρόσθετα* χωρίς επανεκκίνηση.
- Οι **αλλαγές σχήματος** εκτελούνται διαδοχικά μέσω κλειδώματος (SQLite: `<database file>.schema.lock`· PostgreSQL: συμβουλευτικό κλείδωμα).
- Με την **PostgreSQL**, κάθε διεργασία CLI έχει τις δικές της δεξαμενές συνδέσεων. Αφήστε περιθώριο για αυτές στο `max_connections` του διακομιστή.
- Οι αλλαγές λογαριασμών (`unlock`, `reset-password`), οι αποδοχές αδειών χρήσης μοντέλων και οι αλλαγές πακέτων προσθέτων εγγράφονται στο αρχείο ελέγχου
  με το `cli` ως εκτελούντα.

## Σχετικές σελίδες {#related-pages}

- [Εκτέλεση του ContextIndex από το Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): εκτέλεση του CLI
  από τη λύση.
- [Σύνδεση ενός πράκτορα προγραμματισμού](../mcp/connect-a-client.md): ρυθμίσεις πελάτη για το `contextindex mcp`.
- [Αναφορά ρυθμίσεων](../administration/configuration-reference.mdx).
- [Αναβάθμιση](../installation/upgrading.md) και [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](../installation/backup-and-restore.md).
